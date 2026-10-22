// MC68681 DUART minimo (fase 2 del audio). Bytes impares 280001-28001F, registro n = (a - 0x280001) / 2.
// Solo lo que usa el programa de sonido (traza MAME Sonido/Mame/snd_trace.tr):
//   C10EAC: CRB 20,30,40,50,10 / MRB 13,0F / CSRB EE / CRB 05      C10E86: lee SRA (bit 7), CRA 40,50,20,01
//   C10E74: IMR 2B    C10F68: IMR 00    C19DDE: ROPBC 40 (salida, ignorada)
//   C109CA: IVR 40, CTUR:CTLR 09C4 (movep.w), ACR 30 (contador X1/16), lee 28001D (start), IMR 08, STOP
//   C10A00 (IRQ): IMR 00, lee 28001F (stop: borra ISR bit 3), ACR 60 (timer X1)
// Reloj X1 = 4 MHz y CPU = 15.238 MHz: 2500*16 ciclos de X1 = 10 ms = 152380 ciclos de CPU; MAME muestra 38089
// vueltas de STOP de 4 ciclos (152356) entre el start y la IRQ.
// IRQ: nivel 6 vectorizada con IVR (0x40 -> RAM 0x100 = C109F8), no autovector.
// Transmisores: escrituras a THR se descartan; con el transmisor habilitado TxRDY/TxEMT quedan en 1.
// Receptores: nunca hay datos (RxRDY = 0).
namespace Sonido.Nucleo;

public sealed class Duart68681
{
    public const long RelojX1 = 4_000_000, RelojCpu = 15_238_000;   // 16 MHz / 4 ; 30.476 MHz / 2

    sealed class Canal
    {
        public readonly byte[] Mr = new byte[2];
        public int PunteroMr;
        public bool TxOn, RxOn;
        public byte Sr => (byte)(TxOn ? 0x0C : 0x00);               // bit 2 TxRDY, bit 3 TxEMT

        public void Comando(byte v)
        {
            switch ((v >> 4) & 7)
            {
                case 1: PunteroMr = 0; break;      // reset puntero MR
                case 2: RxOn = false; break;       // reset receptor
                case 3: TxOn = false; break;       // reset transmisor
                default: break;                    // 4 reset error, 5 reset break change, 6/7 break: sin efecto
            }
            if ((v & 0x03) == 1) RxOn = true; else if ((v & 0x03) == 2) RxOn = false;
            if ((v & 0x0C) == 4) TxOn = true; else if ((v & 0x0C) == 8) TxOn = false;
        }
    }

    readonly Canal _a = new(), _b = new();
    public byte Acr, Imr, Ivr = 0x0F, Opcr, Opr;
    public ushort Ctur;           // valor de precarga (CTUR:CTLR)
    bool _listo;                  // ISR bit 3: contador/timer llego a cero
    bool _corriendo, _medioPeriodo;
    long _vence;                  // proximo evento en unidades ciclo_cpu * RelojX1
    long _ahora;                  // ultimo tiempo conocido (misma escala)
    public Func<long>? Ciclos;    // ciclos de CPU actuales (para arrancar el contador en el ciclo exacto del acceso)
    public readonly List<string> Eventos = new();
    public bool AnotarEventos = true;                    // false en el port (la lista crece 1000 por segundo)
    /// <summary>Ciclo de CPU del proximo evento del contador/timer (long.MaxValue si esta parado). Para saltar los STOP.</summary>
    public long ProximoCiclo => _corriendo ? (_vence + RelojX1 - 1) / RelojX1 : long.MaxValue;

    byte Isr => (byte)((_a.TxOn ? 0x01 : 0) | (_listo ? 0x08 : 0) | (_b.TxOn ? 0x10 : 0));
    public bool Irq => (Isr & Imr) != 0;

    long Ahora() => Ciclos != null ? Ciclos() * RelojX1 : _ahora;
    long Divisor => (Acr & 0x70) is 0x30 or 0x70 ? 16 : 1;      // X1/16 en modos 011 y 111
    bool ModoTimer => (Acr & 0x40) != 0;
    long Periodo => Math.Max(Ctur, (ushort)1) * Divisor * RelojCpu;   // en ciclos_cpu * RelojX1

    void Arrancar(long t) { _corriendo = true; _vence = t + Periodo; }

    /// <summary>Avanza el tiempo hasta 'ciclosCpu' y dispara los eventos vencidos del contador/timer.</summary>
    public void Avanzar(long ciclosCpu)
    {
        _ahora = ciclosCpu * RelojX1;
        while (_corriendo && _ahora >= _vence)
        {
            if (ModoTimer)
            {
                _medioPeriodo = !_medioPeriodo;
                if (!_medioPeriodo) _listo = true;            // bandera listo una vez por periodo completo
                _vence += Periodo;
            }
            else
            {
                _listo = true;                                  // modo contador: llega a cero, no se rearma (talon)
                _corriendo = false;
            }
            if (AnotarEventos) Eventos.Add($"ciclo {_vence / RelojX1} listo={_listo}");
        }
    }

    /// <summary>true tras cualquier Leer/Escribir (lo baja quien lo consulta): el estado de IRQ / proximo evento puede haber cambiado.</summary>
    public bool Tocado;

    public byte Leer(int n)
    {
        Tocado = true;
        switch (n)
        {
            case 0x0: { byte v = _a.Mr[_a.PunteroMr]; _a.PunteroMr = 1; return v; }
            case 0x1: return _a.Sr;
            case 0x5: return Isr;
            case 0x8: { byte v = _b.Mr[_b.PunteroMr]; _b.PunteroMr = 1; return v; }
            case 0x9: return _b.Sr;
            case 0xC: return Ivr;
            case 0xE: Arrancar(Ahora()); _medioPeriodo = false; return 0xFF;    // start counter
            case 0xF: _listo = false; if (!ModoTimer) _corriendo = false; return 0xFF;   // stop counter
            default: return 0x00;   // RHR, IPCR, CUR/CLR, IP: sin uso en el programa
        }
    }

    public void Escribir(int n, byte v)
    {
        Tocado = true;
        switch (n)
        {
            case 0x0: _a.Mr[_a.PunteroMr] = v; _a.PunteroMr = 1; break;
            case 0x2: _a.Comando(v); break;
            case 0x4:
            {
                byte viejo = Acr; Acr = v;
                if (((viejo ^ v) & 0x40) != 0)
                {
                    if (ModoTimer) { _medioPeriodo = false; Arrancar(Ahora()); }   // entra en modo timer: arranca solo
                    else _corriendo = false;
                }
                break;
            }
            case 0x5: Imr = v; break;
            case 0x6: Ctur = (ushort)((Ctur & 0x00FF) | (v << 8)); break;
            case 0x7: Ctur = (ushort)((Ctur & 0xFF00) | v); break;
            case 0x8: _b.Mr[_b.PunteroMr] = v; _b.PunteroMr = 1; break;
            case 0xA: _b.Comando(v); break;
            case 0xC: Ivr = v; break;
            case 0xD: Opcr = v; break;
            case 0xE: Opr |= v; break;
            case 0xF: Opr &= (byte)~v; break;
            default: break;         // CSRA/CSRB (baudios), THRA/THRB (datos descartados)
        }
    }
}
