// ES5505 (OTIS) del Taito EN, fase 3. Registros de 16 bits en 200000-20001F (reg n = (a-0x200000)/2), accedidos por
// bytes desde el bus (carril alto = direccion par). Paginas (reg 15): 00-1F voz, 20-3F estado de filtro de la voz,
// 40-7F prueba (planos). Comprobado contra MAME (Sonido/Mame/es5505_log_corto.txt, sondas de banco):
//   - Unidad de ACC/START/END: 29 bits = 20 enteros (direccion de palabra) + 9 fraccion. ACC sube FC/2 por muestra:
//     prueba del arranque (C109A2-C10A22): FC=0100, ACC=0, CR=FC00; 10 ms despues MAME lee ACC=0x00009500 =
//     298 muestras * 0x80. Muestra cada 16*(ACT+1) ciclos del reloj (15.238 MHz = el de la CPU); ACT=1F -> 512 ciclos.
//   - Voz parada (STOP0/STOP1): ACC quieto, pero el filtro sigue (prueba de ROM C0B4CE-C0B60C: voz 10 parada, escribe
//     ACC y O1(n-1)=7FFF, lee O1(n-1) = muestra exacta: 8000 0100 B700 4100 5700 = bytes de e21-03).
//   - CR leido = escrito con bits 12-15 en 1 (F107, FC07, F104->F105 al llegar al final).
//   - Banco 0x300000+2*voz (byte impar): base = (valor & 3) << 20 palabras; 4-7 espejan 0-3 (sonda MAME, voz 10).
//     Memoria: e21-03 = palabras 000000-1FFFFF, e21-04 = 200000-3FFFFF, byte de ROM en el byte alto (muestra con
//     signo de 8 bits << 8). Region MAME ":taito_en:ensoniq" 0x800000 bytes.
// De memoria de MAME (es5506.cpp), SIN verificar contra MAME: disposicion de CR (CA bits 8-9, LP bits 10-11, BS bit 2),
// coeficientes del filtro de 4 polos, tabla de volumen (4 bits exponente + 4 mantisa), bucles e IRQ, mascara de los
// bytes bajos de START/END (0xFFE0).
namespace Sonido.Nucleo;

public sealed class Es5505
{
    public const long Reloj = 15_238_000;            // 30.476 MHz / 2 (igual que la CPU de sonido)

    public sealed class Voz
    {
        public ushort Cr = 0x0003;                    // STOP0|STOP1 al reset
        public ushort Fc;
        public uint Start, End, Acc;                  // 29 bits (20.9)
        public ushort K1, K2;                         // 0xFFF0 de mascara
        public byte LVol, RVol;
        public int Grupo;                             // toque del port: 0 = musica, 1 = efecto (ver Ganancia)
        public int O1n1, O2n1, O2n2, O3n1, O3n2, O4n1;
        public ushort WSt, WEnd, LrEnd;
        public int Banco;                             // registro 0x300000 (5 bits)
        public int AccFrac;                           // bit 0 de FC acumulado (media unidad de ACC)
        public bool Parada => (Cr & 3) != 0;
        // Atajo exacto (no es del chip): voz parada con el filtro en punto fijo (una muestra no cambio O1n1..O4n1) y sin escrituras
        // que lo afecten desde entonces -> cada muestra da la misma salida de filtro SFija y el mismo estado; no se recalcula.
        public bool Fija;
        public int SFija;
    }

    public readonly Voz[] Voces = new Voz[32];
    public int Pagina, Act = 0x1F;
    public byte Irqv = 0x80;
    public readonly ushort[] Prueba = new ushort[16];
    readonly sbyte[] _rom;                            // 0x400000 palabras (byte alto)
    long _ciclosHechos;
    public long Muestras;                             // muestras generadas
    public Func<long>? Ciclos;                        // ciclos de CPU actuales
    public Action<int, int>? Salida;                  // (izq, der) por muestra, mezcla de los 4 canales
    public Action<int>? AlArrancar;                   // voz que pasa de parada a corriendo (escritura de CR)
    // Toque del port (no es del chip): cada voz pertenece a un grupo (Voz.Grupo: 0 = musica, 1 = efecto, lo pone quien maneje
    // AlArrancar) y su muestra se multiplica por Ganancia[grupo] (Q8: 256 = 1,0) antes de LVOL/RVOL. Con 256/256 no cambia nada.
    public readonly int[] Ganancia = { 256, 256 };
    public ushort UltimoAccLeido;                     // diagnostico: ultimo ACC (bajo) leido
    static readonly int[] Volumen = new int[256];

    static Es5505()
    {
        for (int i = 0; i < 256; i++)
        {
            int e = i >> 4, m = (i & 0x0F) | 0x10;
            Volumen[i] = (m << 11) >> (20 - e);
        }
    }

    public Es5505(byte[]? e2103, byte[]? e2104)
    {
        for (int i = 0; i < 32; i++) Voces[i] = new Voz();
        // Muestras de solo lectura: se comparten entre instancias con los mismos arreglos (el pre-render crea una placa por pista).
        lock (_cacheCerrojo)
        {
            if (_cacheRom != null && ReferenceEquals(_cacheE2103, e2103) && ReferenceEquals(_cacheE2104, e2104)) { _rom = _cacheRom; return; }
        }
        _rom = new sbyte[0x400000];
        if (e2103 != null) for (int i = 0; i < Math.Min(e2103.Length, 0x200000); i++) _rom[i] = (sbyte)e2103[i];
        if (e2104 != null) for (int i = 0; i < Math.Min(e2104.Length, 0x200000); i++) _rom[0x200000 + i] = (sbyte)e2104[i];
        lock (_cacheCerrojo) { _cacheE2103 = e2103; _cacheE2104 = e2104; _cacheRom = _rom; }
    }

    static readonly object _cacheCerrojo = new();
    static byte[]? _cacheE2103, _cacheE2104;
    static sbyte[]? _cacheRom;

    public int CiclosPorMuestra => 16 * (Act + 1);

    /// <summary>Genera las muestras pendientes hasta el ciclo dado.</summary>
    public void Sincronizar(long ciclos)
    {
        while (ciclos - _ciclosHechos >= CiclosPorMuestra) { _ciclosHechos += CiclosPorMuestra; GenerarMuestra(); }
    }

    void Sinc() { if (Ciclos != null) Sincronizar(Ciclos()); }

    int Muestra(Voz v, uint dir) => _rom[((v.Banco & 3) << 20) | (int)(dir & 0xFFFFF)] << 8;

    // Suma (izq, der) de las voces Fija: entero, asi que sumarlas aparte da lo mismo. Se rehace si cambia el conjunto de voces fijas,
    // el volumen (LVOL/RVOL) de una voz fija, ACT o Ganancia (_sucio).
    bool _sucio = true;
    long _fijIzq, _fijDer;
    int _g0 = 256, _g1 = 256;

    void Soltar(Voz v) { if (v.Fija) { v.Fija = false; _sucio = true; } }

    void GenerarMuestra()
    {
        Muestras++;
        if (Ganancia[0] != _g0 || Ganancia[1] != _g1) { _g0 = Ganancia[0]; _g1 = Ganancia[1]; _sucio = true; }
        if (_sucio)
        {
            _sucio = false;
            long fi = 0, fd = 0;
            for (int n = 0; n <= Act; n++)
            {
                var v = Voces[n];
                if (!v.Fija) continue;
                int s = v.SFija;
                int g = Ganancia[v.Grupo & 1];
                if (g != 256) s = (int)((long)s * g >> 8);
                fi += (long)s * Volumen[v.LVol] >> 11;
                fd += (long)s * Volumen[v.RVol] >> 11;
            }
            _fijIzq = fi; _fijDer = fd;
        }
        long izq = _fijIzq, der = _fijDer;
        for (int n = 0; n <= Act; n++)
        {
            var v = Voces[n];
            if (v.Fija) continue;                          // ya en _fijIzq/_fijDer (su Cr |= 1 de Start == End ya se aplico al fijarse)
            if (v.Start == v.End) v.Cr |= 1;
            uint dir = v.Acc >> 9;
            int frac = (int)(v.Acc & 0x1FF);
            int s1 = Muestra(v, dir), s2 = Muestra(v, dir + 1);
            int s = s1 + (((s2 - s1) * frac) >> 9);
            if (v.Parada)
            {
                int o1 = v.O1n1, o2 = v.O2n1, o3 = v.O2n2, o4 = v.O3n1, o5 = v.O3n2, o6 = v.O4n1;
                s = Filtrar(v, s);
                if (o1 == v.O1n1 && o2 == v.O2n1 && o3 == v.O2n2 && o4 == v.O3n1 && o5 == v.O3n2 && o6 == v.O4n1) { v.Fija = true; v.SFija = s; _sucio = true; }
            }
            else
            {
                s = Filtrar(v, s);
                Avanzar(v, n);
            }
            int g = Ganancia[v.Grupo & 1];                // toque del port: volumen por grupo (256 = sin cambio, igual que el chip)
            if (g != 256) s = (int)((long)s * g >> 8);
            izq += (long)s * Volumen[v.LVol] >> 11;
            der += (long)s * Volumen[v.RVol] >> 11;
        }
        Salida?.Invoke((int)izq, (int)der);
    }

    static int Filtrar(Voz v, int s)
    {
        long k1 = v.K1 >> 2, k2 = v.K2 >> 2;
        s = (int)((k1 * (s - v.O1n1)) >> 14) + v.O1n1; v.O1n1 = s;
        s = (int)((k1 * (s - v.O2n1)) >> 14) + v.O2n1; v.O2n2 = v.O2n1; v.O2n1 = s;
        switch ((v.Cr >> 10) & 3)
        {
            case 0:   // polos 3 y 4 pasa altos con K2
                s = s - v.O2n2 + (int)((k2 * v.O3n1) >> 15) + (v.O3n1 >> 1); v.O3n2 = v.O3n1; v.O3n1 = s;
                s = s - v.O3n2 + (int)((k2 * v.O4n1) >> 15) + (v.O4n1 >> 1); v.O4n1 = s;
                break;
            case 1:   // polo 3 pasa bajos K1, polo 4 pasa altos K2
                s = (int)((k1 * (s - v.O3n1)) >> 14) + v.O3n1; v.O3n2 = v.O3n1; v.O3n1 = s;
                s = s - v.O3n2 + (int)((k2 * v.O4n1) >> 15) + (v.O4n1 >> 1); v.O4n1 = s;
                break;
            case 2:   // polos 3 y 4 pasa bajos K2
                s = (int)((k2 * (s - v.O3n1)) >> 14) + v.O3n1; v.O3n2 = v.O3n1; v.O3n1 = s;
                s = (int)((k2 * (s - v.O4n1)) >> 14) + v.O4n1; v.O4n1 = s;
                break;
            default:  // polo 3 pasa bajos K1, polo 4 pasa bajos K2
                s = (int)((k1 * (s - v.O3n1)) >> 14) + v.O3n1; v.O3n2 = v.O3n1; v.O3n1 = s;
                s = (int)((k2 * (s - v.O4n1)) >> 14) + v.O4n1; v.O4n1 = s;
                break;
        }
        return s;
    }

    void Avanzar(Voz v, int n)
    {
        int total = v.AccFrac + v.Fc;                  // FC en medias unidades de ACC
        int paso = total >> 1;
        v.AccFrac = total & 1;
        bool atras = (v.Cr & 0x40) != 0;
        long a = atras ? (long)v.Acc - paso : (long)v.Acc + paso;
        bool fin = atras ? a < v.Start : a > v.End;
        if (fin)
        {
            if ((v.Cr & 0x20) != 0) { v.Cr |= 0x80; if ((Irqv & 0x80) != 0) Irqv = (byte)n; }
            switch ((v.Cr >> 3) & 3)
            {
                case 0: v.Cr |= 1; break;                                                     // sin bucle: STOP0
                case 1: a = atras ? v.End - (v.Start - a) : v.Start + (a - v.End); break;    // LPE: bucle adelante
                default: a = atras ? v.Start + (v.Start - a) : v.End - (a - v.End); v.Cr ^= 0x40; break;  // BLE: ida y vuelta
            }
        }
        v.Acc = (uint)a & 0x1FFFFFFF;
    }

    static ushort Mezclar(ushort viejo, ushort dato, ushort mascara) => (ushort)((viejo & ~mascara) | (dato & mascara));

    public byte Leer8(uint a)
    {
        ushort w = Leer16((int)((a - 0x200000) >> 1) & 15);
        return (a & 1) != 0 ? (byte)w : (byte)(w >> 8);
    }

    public void Escribir8(uint a, byte v)
    {
        bool impar = (a & 1) != 0;
        Escribir16((int)((a - 0x200000) >> 1) & 15, impar ? v : (ushort)(v << 8), impar ? (ushort)0x00FF : (ushort)0xFF00);
    }

    public void EscribirBanco8(uint a, byte v)
    {
        if ((a & 1) == 0) return;                      // MAME: mascara 00FF
        var voz = Voces[(a - 0x300000) >> 1 & 31]; voz.Banco = v & 0x1F; Soltar(voz);
    }

    public ushort Leer16(int r)
    {
        Sinc();
        var v = Voces[Pagina & 0x1F];
        if (r == 13) return (ushort)Act;
        if (r == 14)
        {
            byte q = Irqv;
            if ((q & 0x80) == 0) { Voces[q & 0x1F].Cr &= unchecked((ushort)~0x80); ActualizarIrq(); }
            return q;
        }
        if (r == 15) return (ushort)Pagina;
        if (r == 0) return (ushort)((v.Cr & 0x0FFF) | 0xF000);
        if (Pagina < 0x20)
            return r switch
            {
                1 => v.Fc,
                2 => (ushort)(v.Start >> 16), 3 => (ushort)v.Start,
                4 => (ushort)(v.End >> 16), 5 => (ushort)v.End,
                6 => v.K2, 7 => v.K1,
                8 => (ushort)(v.LVol << 8), 9 => (ushort)(v.RVol << 8),
                10 => (ushort)(v.Acc >> 16), 11 => UltimoAccLeido = (ushort)v.Acc,
                _ => 0,
            };
        if (Pagina < 0x40)
            return r switch
            {
                1 => (ushort)v.O4n1, 2 => (ushort)v.O3n1, 3 => (ushort)v.O3n2, 4 => (ushort)v.O2n1,
                5 => (ushort)v.O2n2, 6 => (ushort)v.O1n1, 7 => v.WSt, 8 => v.WEnd, 9 => v.LrEnd,
                _ => 0,   // POT, CHAN, ADC: sin conectar
            };
        return Prueba[r];
    }

    void ActualizarIrq()
    {
        Irqv = 0x80;
        for (int n = 0; n < 32; n++) if ((Voces[n].Cr & 0x80) != 0) { Irqv = (byte)n; break; }
    }

    public void Escribir16(int r, ushort d, ushort m)
    {
        Sinc();
        var v = Voces[Pagina & 0x1F];
        if (Pagina < 0x40 && r <= 11 && r != 8 && r != 9) Soltar(v);   // todo menos LVOL/RVOL (y 8/9 de la pagina de filtro: W_END/LR_END, sin efecto)
        switch (r)
        {
            case 13: Act = Mezclar((ushort)Act, d, m) & 0x1F; _sucio = true; return;
            case 14: return;
            case 15: Pagina = Mezclar((ushort)Pagina, d, m) & 0x7F; return;
            case 0: { bool antes = v.Parada; v.Cr = (ushort)(Mezclar(v.Cr, d, (ushort)(m & 0x0FFF))); if (antes && !v.Parada) { AlArrancar?.Invoke(Pagina & 0x1F); _sucio = true; } return; }
        }
        if (Pagina < 0x20)
        {
            switch (r)
            {
                case 1: v.Fc = Mezclar(v.Fc, d, m); break;
                case 2: v.Start = (v.Start & 0xFFFF) | (uint)(Mezclar((ushort)(v.Start >> 16), d, m) & 0x1FFF) << 16; break;
                case 3: v.Start = (v.Start & 0x1FFF0000) | (uint)(Mezclar((ushort)v.Start, d, m) & 0xFFE0); break;
                case 4: v.End = (v.End & 0xFFFF) | (uint)(Mezclar((ushort)(v.End >> 16), d, m) & 0x1FFF) << 16; break;
                case 5: v.End = (v.End & 0x1FFF0000) | (uint)(Mezclar((ushort)v.End, d, m) & 0xFFE0); break;
                case 6: v.K2 = (ushort)(Mezclar(v.K2, d, m) & 0xFFF0); break;
                case 7: v.K1 = (ushort)(Mezclar(v.K1, d, m) & 0xFFF0); break;
                case 8: if ((m & 0xFF00) != 0 && v.LVol != (byte)(d >> 8)) { v.LVol = (byte)(d >> 8); if (v.Fija) _sucio = true; } break;
                case 9: if ((m & 0xFF00) != 0 && v.RVol != (byte)(d >> 8)) { v.RVol = (byte)(d >> 8); if (v.Fija) _sucio = true; } break;
                case 10: v.Acc = (v.Acc & 0xFFFF) | (uint)(Mezclar((ushort)(v.Acc >> 16), d, m) & 0x1FFF) << 16; break;
                case 11: v.Acc = (v.Acc & 0x1FFF0000) | Mezclar((ushort)v.Acc, d, m); break;
            }
            return;
        }
        if (Pagina < 0x40)
        {
            switch (r)
            {
                case 1: v.O4n1 = (short)Mezclar((ushort)v.O4n1, d, m); break;
                case 2: v.O3n1 = (short)Mezclar((ushort)v.O3n1, d, m); break;
                case 3: v.O3n2 = (short)Mezclar((ushort)v.O3n2, d, m); break;
                case 4: v.O2n1 = (short)Mezclar((ushort)v.O2n1, d, m); break;
                case 5: v.O2n2 = (short)Mezclar((ushort)v.O2n2, d, m); break;
                case 6: v.O1n1 = (short)Mezclar((ushort)v.O1n1, d, m); break;
                case 7: v.WSt = Mezclar(v.WSt, d, m); break;
                case 8: v.WEnd = Mezclar(v.WEnd, d, m); break;
                case 9: v.LrEnd = Mezclar(v.LrEnd, d, m); break;
            }
            return;
        }
        Prueba[r] = Mezclar(Prueba[r], d, m);
    }
}
