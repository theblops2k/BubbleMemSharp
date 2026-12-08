using System.IO.Compression;

namespace SoundNative;

/// <summary>
/// Generador de muestras del ES5505 (checkpoint 00020, U2 = SI). Modelo determinista propio a partir del formato de registros
/// derivado en 00020 pasos 2-3 (no reutiliza codigo de OpenCode, U4). Reproduce las escrituras del driver registradas en
/// <see cref="Bus.Es5505"/> y <see cref="Bus.Banco"/> en orden de tiempo y genera muestras a Fs = 15238090/(16*(ACT+1)).
/// No realimenta al driver: el fin de voz que ve el 68000 sigue siendo <see cref="Es5505Chip"/>.
/// Salida: canal 0 seco + canales 1..3 procesados por el ESP ES5510 (<see cref="Es5510"/>, 00025; sin captura de arranque: paso directo).
/// </summary>
public sealed class Es5505Audio
{
    public const int Reloj = 15238090;
    const uint MascaraAcc = 0x7FFFFFFF;        // 20 bit entero + 11 bit fraccion
    const int BitsFrac = 11;

    sealed class Voz
    {
        public int Cr = 0xF003, K1, K2, LVol, RVol, Banco;
        public uint Fc, Start, End, Acc;
        public int O1n1, O2n1, O2n2, O3n1, O3n2, O4n1;
    }

    readonly short[] rom;                       // 4M palabras: e21-03 (bancos 0,1) + e21-04 (bancos 2,3), byte alto
    readonly Bus bus;
    readonly Voz[] v = new Voz[32];
    readonly ushort[] bancoReg = new ushort[32];
    int pagina, act = 0x1F, iEs, iBanco;
    long n;                                     // muestras generadas desde t0
    long t0Us;
    /// <summary>Activa los filtros K1/K2 de 4 polos (paso 6).</summary>
    public bool Filtros = true;
    /// <summary>Muestra (indice) en que cada voz paso a STOP0 por fin de muestra, -1 si no (coherencia con Es5505Chip).</summary>
    public readonly long[] FinMuestra = new long[32];

    /// <summary>Diagnostico: (CR, ACC, FC, END, banco, LVOL, RVOL) de una voz.</summary>
    public (int cr, uint acc, uint fc, uint end, int banco, int lvol, int rvol) Estado(int voz)
    { var x = v[voz]; return (x.Cr, x.Acc, x.Fc, x.End, x.Banco, x.LVol, x.RVol); }
    /// <summary>Lectura de muestra de ROM como la ve una voz (diagnostico).</summary>
    public int MuestraRom(int banco, uint ent) => rom[((banco << 20) + (int)(ent & 0xFFFFF)) & 0x3FFFFF];

    public int Frecuencia => Reloj / (16 * (act + 1));
    /// <summary>00026: Fs exacta (29761,895 Hz con 32 voces); Frecuencia entera pierde 0,003%. Usar en ventanas por tiempo.</summary>
    public double FrecuenciaExacta => (double)Reloj / (16 * (act + 1));
    public long Muestras => n;

    public Es5505Audio(Bus bus, short[] rom, long t0Us)
    {
        this.bus = bus; this.rom = rom; this.t0Us = t0Us;
        bus.Muestras = rom;                                             // 00023: modelo de lectura de O1 (Bus.LeerEs5505)
        for (int i = 0; i < 32; i++) v[i] = new Voz();
        Array.Fill(FinMuestra, -1);
        iEs = bus.Es5505.Count; iBanco = bus.Banco.Count;
        // 00024 D1: parte del estado vigente del chip en el Bus (arranque); Sembrar() lo puede reemplazar despues.
        for (int pg = 0; pg < 32; pg++) { if (bus.Es5505Host[pg * 16] == 0) continue; pagina = pg; for (int r = 0; r < 12; r++) Escribir(r, bus.Es5505Host[pg * 16 + r], 0xFFFF); }
        pagina = 0;
        // 00044: ESP programado por el arranque nativo (C198AA, C19982, C0F57A, C19C0A, ...) sobre la RAM del bus; sustituye a
        // la captura MAME esp-boot.txt (00025), que queda solo como referencia de pruebas (Es5510.DesdeCaptura).
        Esp = Driver.EspNativo(bus.Rom, bus.Ram);
    }

    /// <summary>00025: ES5510 de la bomba (null = paso directo de los canales 1..3, comportamiento de 00024).</summary>
    public Es5510? Esp;

    /// <summary>Carga e21-03 (palabras 0-1FFFFF) y e21-04 (200000-3FFFFF) como s16 con el byte en la parte alta.</summary>
    public static short[] CargarMuestras(string zip)
    {
        var r = new short[0x400000];
        using var z = ZipFile.OpenRead(zip);
        foreach (var (nombre, base_) in new[] { ("e21-03.rom", 0), ("e21-04.rom", 0x200000) })
        {
            var e = z.GetEntry(nombre) ?? throw new FileNotFoundException(nombre);
            using var s = e.Open(); var ms = new MemoryStream(); s.CopyTo(ms);
            var b = ms.ToArray();
            for (int i = 0; i < b.Length; i++) r[base_ + i] = (short)(b[i] << 8);
        }
        return r;
    }

    /// <summary>Estado inicial desde el snapshot de MAME (clave pagina*16+reg) y bancos (voz, valor).</summary>
    public void Sembrar(IEnumerable<KeyValuePair<int, ushort>> snap, IEnumerable<(int voz, ushort val)>? bancos = null)
    {
        foreach (var kv in snap)
        {
            int pg = kv.Key >> 4, reg = kv.Key & 15;
            if (reg == 15) continue;
            int pgAnt = pagina; pagina = pg; Escribir(reg, kv.Value, 0xFFFF); pagina = pgAnt;
        }
        if (bancos != null) foreach (var (vz, val) in bancos) { bancoReg[vz] = val; v[vz].Banco = val & 3; }
    }

    static uint Repl(uint x, uint mask, uint val) => (x & ~mask) | (val & mask);

    void Escribir(int reg, ushort d, ushort mk)
    {
        if (reg == 15) { if ((mk & 0xFF) != 0) pagina = d & 0x7F; return; }
        if (reg == 13) { if ((mk & 0xFF) != 0) act = d & 0x1F; return; }
        if (reg == 14) return;
        var x = v[pagina & 0x1F];
        bool lo = (mk & 0x00FF) != 0, hi = (mk & 0xFF00) != 0;
        if (reg == 0 && pagina < 0x40)
        {
            if (lo) x.Cr = (x.Cr & ~0xFF) | (d & 0xFF);
            if (hi) x.Cr = (x.Cr & ~0x0F00) | (d & 0x0F00);
            x.Cr |= 0xF000;
            return;
        }
        if (pagina >= 0x40) return;            // pagina de test: no usada
        if (pagina >= 0x20)
        {
            ref int o = ref x.O4n1;
            switch (reg)
            {
                case 1: o = ref x.O4n1; break;
                case 2: o = ref x.O3n1; break;
                case 3: o = ref x.O3n2; break;
                case 4: o = ref x.O2n1; break;
                case 5: o = ref x.O2n2; break;
                case 6: o = ref x.O1n1; break;
                default: return;
            }
            int w = o & 0xFFFF;
            if (lo) w = (w & 0xFF00) | (d & 0xFF);
            if (hi) w = (w & 0x00FF) | (d & 0xFF00);
            o = (short)w;
            return;
        }
        uint mHi = (lo ? 0x00FFu : 0) | (hi ? 0x1F00u : 0);
        switch (reg)
        {
            case 1: { uint m = (lo ? 0x00FEu : 0) | (hi ? 0xFF00u : 0); x.Fc = Repl(x.Fc, m << 1, (uint)d << 1); break; }
            case 2: x.Start = Repl(x.Start, mHi << 18, (uint)d << 18); break;
            case 3: x.Start = Repl(x.Start, ((lo ? 0x00E0u : 0) | (hi ? 0xFF00u : 0)) << 2, (uint)d << 2); break;
            case 4: x.End = Repl(x.End, mHi << 18, (uint)d << 18); break;
            case 5: x.End = Repl(x.End, ((lo ? 0x00E0u : 0) | (hi ? 0xFF00u : 0)) << 2, (uint)d << 2); break;
            case 6: if (lo) x.K2 = (x.K2 & ~0xF0) | (d & 0xF0); if (hi) x.K2 = (x.K2 & ~0xFF00) | (d & 0xFF00); break;
            case 7: if (lo) x.K1 = (x.K1 & ~0xF0) | (d & 0xF0); if (hi) x.K1 = (x.K1 & ~0xFF00) | (d & 0xFF00); break;
            case 8: if (hi) x.LVol = d >> 8; break;
            case 9: if (hi) x.RVol = d >> 8; break;
            case 10: x.Acc = Repl(x.Acc, mHi << 18, (uint)d << 18); break;
            case 11: x.Acc = Repl(x.Acc, ((lo ? 0x00FFu : 0) | (hi ? 0xFF00u : 0)) << 2, (uint)d << 2); break;
        }
    }

    /// <summary>Quita del Bus las escrituras ya aplicadas (para sesiones largas, p. ej. la GUI).</summary>
    public void Compactar()
    {
        bus.Es5505.RemoveRange(0, iEs); iEs = 0;
        bus.Banco.RemoveRange(0, iBanco); iBanco = 0;
    }

    long UsDeMuestra(long k) => t0Us + k * 1000000L * 16 * (act + 1) / Reloj;

    /// <summary>Genera las muestras hasta <paramref name="hastaUs"/> (estereo intercalado s16) aplicando las escrituras
    /// pendientes del Bus en su instante. Devuelve la cantidad de cuadros agregados a <paramref name="salida"/>.</summary>
    public int Render(long hastaUs, List<short> salida)
    {
        int cuadros = 0;
        while (true)
        {
            long tSig = UsDeMuestra(n);
            // aplicar escrituras con tiempo <= instante de la muestra siguiente, en orden de registro
            while (true)
            {
                bool hayE = iEs < bus.Es5505.Count && bus.Es5505[iEs].us <= tSig;
                bool hayB = iBanco < bus.Banco.Count && bus.Banco[iBanco].us <= tSig;
                if (!hayE && !hayB) break;
                if (hayE && (!hayB || bus.Es5505[iEs].us <= bus.Banco[iBanco].us))
                {
                    var w = bus.Es5505[iEs++];
                    Escribir((int)(w.a - 0x200000) >> 1, w.v, w.mk);
                }
                else
                {
                    var b = bus.Banco[iBanco++];
                    int vz = (int)(b.a - 0x300000) >> 1;
                    bancoReg[vz] = (b.a & 1) == 0 ? (ushort)((bancoReg[vz] & 0xFF) | b.v << 8) : (ushort)((bancoReg[vz] & 0xFF00) | b.v);
                    v[vz].Banco = bancoReg[vz] & 3;
                }
            }
            if (tSig > hastaUs) break;
            var (l, r) = Muestra();
            salida.Add(l); salida.Add(r);
            n++; cuadros++;
        }
        return cuadros;
    }

    /// <summary>00024: ganancia MB87078 (taito_en mb87078_gain_changed): indice = ~dato &amp; 0x3F (0.5 dB por paso, EN=1,
    /// C0=C32=0), percent = round(100*10^(-idx/40)), ganancia = percent/32. Dato de arranque 0x30 (snapshot "S V 04..07 30"
    /// de MAME, igual en todos los ids; el driver no lo cambia en las ventanas medidas).</summary>
    public static double GananciaMb87078(int dato) => (int)(Math.Pow(10, -0.5 * (~dato & 0x3F) / 20) * 100 + 0.5f) / 32.0;
    /// <summary>00024: ganancia total sobre suma/2^19: ES out (MB87078 canal 2/3) * 0.18 (ruta a pump) * pump out (MB87078)
    /// * 0.5 (pump -> taito_en) * 1.0 (speaker). ESP ES5510 = paso unitario (HIPOTESIS: medido 6.50 vs 6.45 en canales 1/2;
    /// canal 3 depende del programa del ESP, no modelado). Con 0x30: 1.3125*0.18*1.3125*0.5 = 0.15504.</summary>
    public double Ganancia = GananciaMb87078(0x30) * 0.18 * GananciaMb87078(0x30) * 0.5;
    /// <summary>00025: tramos de la cadena con ESP (MB87078 0x30 en ES out y en pump out).</summary>
    public double GananciaEsOut = GananciaMb87078(0x30), GananciaPumpOut = GananciaMb87078(0x30);
    readonly int[] canal = new int[8];
    /// <summary>00024 diagnostico: energia acumulada (L^2+R^2) por canal CA 0..3 antes de la mezcla.</summary>
    public readonly double[] EnergiaCanal = new double[4];

    (short, short) Muestra()
    {
        Array.Clear(canal);
        for (int i = 0; i <= act; i++) Voz1(i, v[i]);
        long l = 0, r = 0;
        Span<int> cc = stackalloc int[8];
        for (int c = 0; c < 4; c++)
        {
            int cl = Math.Clamp(canal[2 * c], -(1 << 19), (1 << 19) - 1), cr = Math.Clamp(canal[2 * c + 1], -(1 << 19), (1 << 19) - 1);
            EnergiaCanal[c] += (double)cl * cl + (double)cr * cr;
            cc[2 * c] = cl; cc[2 * c + 1] = cr;
            l += cl; r += cr;
        }
        double gl, gr;
        if (Esp != null)
        {
            // 00025 (esqpump.cpp): ser_w(n) = int16(s32(x * 32768)) con x = suma/2^19 * ES out gain * 0.18; salida
            // ser3l/ser3r / 32768 * pump out gain * 0.5; el canal 0 va seco (out2/3) con la misma cadena que 00024.
            double gIn = GananciaEsOut * 0.18 / 16.0;
            short In(int x) => unchecked((short)(int)(x * gIn));
            Esp.Muestra(In(cc[2]), In(cc[3]), In(cc[4]), In(cc[5]), In(cc[6]), In(cc[7]));
            double gOut = GananciaPumpOut * 0.5;
            gl = cc[0] / 16.0 * Ganancia + Esp.SalidaL * gOut;
            gr = cc[1] / 16.0 * Ganancia + Esp.SalidaR * gOut;
        }
        else { gl = l / 16.0 * Ganancia; gr = r / 16.0 * Ganancia; }   // 00024: paso directo
        return ((short)Math.Clamp(Math.Round(gl), short.MinValue, short.MaxValue), (short)Math.Clamp(Math.Round(gr), short.MinValue, short.MaxValue));
    }

    int Leer(Voz x, uint ent) => rom[((x.Banco << 20) + (int)(ent & 0xFFFFF)) & 0x3FFFFF];

    void Voz1(int i, Voz x)
    {
        if ((x.Cr & 3) != 0) return;
        uint acc = x.Acc & MascaraAcc;
        uint ent = acc >> BitsFrac;
        int s1 = Leer(x, ent), s2 = Leer(x, ent + 1);
        int fr = (int)(acc & ((1u << BitsFrac) - 1));
        int s = (s1 * ((1 << BitsFrac) - fr) + s2 * fr) >> BitsFrac;
        bool rev = (x.Cr & 0x40) != 0;
        acc = (rev ? acc - x.Fc : acc + x.Fc) & MascaraAcc;
        if (Filtros) s = Filtrar(x, s);
        int ca = (x.Cr >> 8) & 3;
        canal[2 * ca] += (int)(((long)s * Vol(x.LVol)) >> 11);
        canal[2 * ca + 1] += (int)(((long)s * Vol(x.RVol)) >> 11);
        x.Acc = FinDeMuestra(i, x, acc, rev);
    }

    /// <summary>Volumen 8 bit = exponente(4) | mantisa(4): ((m|16) &lt;&lt; 11) &gt;&gt; (16 - e).</summary>
    static int Vol(int b) => ((b & 0xF | 0x10) << 11) >> (16 - (b >> 4 & 0xF));

    uint FinDeMuestra(int i, Voz x, uint acc, bool rev)
    {
        bool lpe = (x.Cr & 0x08) != 0, ble = (x.Cr & 0x10) != 0;
        if (!rev && acc > x.End)
        {
            if ((x.Cr & 0x20) != 0) x.Cr |= 0x80;
            if (!lpe) { x.Cr |= 1; FinMuestra[i] = n; }
            else if (!ble) acc = (x.Start + (acc - x.End)) & MascaraAcc;
            else { acc = (x.End - (acc - x.End)) & MascaraAcc; x.Cr ^= 0x40; }
        }
        else if (rev && acc < x.Start)
        {
            if ((x.Cr & 0x20) != 0) x.Cr |= 0x80;
            if (!lpe) { x.Cr |= 1; FinMuestra[i] = n; }
            else if (!ble) acc = (x.End - (x.Start - acc)) & MascaraAcc;
            else { acc = (x.Start + (x.Start - acc)) & MascaraAcc; x.Cr ^= 0x40; }
        }
        return acc;
    }

    // Filtro de 4 polos: polos 1-2 pasabajos K1; 3-4 segun LP (bits 10-11 del CR): 0 = HP K2, HP K2; LP3 = LP K1, HP K2;
    // LP4 = LP K2, LP K2; LP3|LP4 = LP K1, LP K2. Coeficientes de 12 bit (registro >> 4).
    static int Lp(int x, int k, int prev) => (k >> 4) * (x - prev) / 4096 + prev;
    static int Hp(int x, int k, int prev1, int prevIn) => x - prevIn + (k >> 4) * prev1 / 8192 + prev1 / 2;

    static int Filtrar(Voz x, int s)
    {
        s = Lp(s, x.K1, x.O1n1); x.O1n1 = s;
        s = Lp(s, x.K1, x.O2n1); x.O2n2 = x.O2n1; x.O2n1 = s;
        switch ((x.Cr >> 10) & 3)
        {
            case 0:
                s = Hp(s, x.K2, x.O3n1, x.O2n2); x.O3n2 = x.O3n1; x.O3n1 = s;
                s = Hp(s, x.K2, x.O4n1, x.O3n2); x.O4n1 = s; break;
            case 1:
                s = Lp(s, x.K1, x.O3n1); x.O3n2 = x.O3n1; x.O3n1 = s;
                s = Hp(s, x.K2, x.O4n1, x.O3n2); x.O4n1 = s; break;
            case 2:
                s = Lp(s, x.K2, x.O3n1); x.O3n2 = x.O3n1; x.O3n1 = s;
                s = Lp(s, x.K2, x.O4n1); x.O4n1 = s; break;
            default:
                s = Lp(s, x.K1, x.O3n1); x.O3n2 = x.O3n1; x.O3n1 = s;
                s = Lp(s, x.K2, x.O4n1); x.O4n1 = s; break;
        }
        return s;
    }
}
