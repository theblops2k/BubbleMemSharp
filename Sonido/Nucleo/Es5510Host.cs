// ES5510 (ESP), solo la interfaz host (fase 2 del audio). Bytes impares 260001-2601FF, registro n = (a - 0x260000) / 2.
// Protocolo visto en la traza MAME (C19D14-C19D72, prueba de lectura/escritura de GPR):
//   movep.l D2<<8 a 260001-07  -> n 0..2 = latch GPR (bits 23-16, 15-8, 7-0), n 3 = byte alto del latch INSTR
//   escribe D1 en 260141 (n 0xA0) -> GPR[D1] = latch      escribe D1 en 260101 (n 0x80) -> latch = GPR[D1]
//   movep.l 260001-07 -> D2, lsr.l #8 -> compara con lo escrito: en MAME las 33 comparaciones (GPR F5 y A0-BF
//   con FFFFFF) dan iguales, asi que el DSP devuelve lo escrito (24 bits).
//   btst #2 de 260025 (n 0x12, control host): en MAME el dbeq sale a la primera (bit 2 = 0) -> se lee 0.
// No hay ejecucion del DSP: los registros especiales (>= 0xC0) se guardan como GPR planos (talon).
// Fase 4: lo que escribe el programa (corrida propia de 20.000.000 pasos, decodificada):
//   n 0x1F (26003F) = FF (C198B2) y 02 (C19DE6, antes de cada carga); n 0x12 (260025) = 03, 02; n 0x18 (260031) = 63;
//   microprograma: 89 instrucciones (0x00-0x58) con su GPR por n 0xE0 (C19DB2), 160 borradas antes (C1991A);
//   GPR por n 0xA0: F4, F5, F8, F9, EA-F1, A0-BF (prueba), 7F (rampa 000B00 -> 7FFF00), 7C = 3B6000 y 7D = 716400 (repetidos).
//   Lee n 0x16 (26002D) y espera mientras sea >= 0x28 (PC del DSP): se lee 0 (pasa a la primera, igual que en la traza MAME).
// Salida: PASO DIRECTO (entrada ES5505 = salida). En MAME 0.289 el DSP no corre: estado CURPC = 0x59 fijo en los frames
//   600 y 601, y la referencia mame_ref_4200f.wav es ganancia pura del ES5505 (silencio exacto en 7,75-8,5 s, sin cola de eco).
//   Los GPR/instrucciones se guardan sin efecto en el sonido. n 0x09-0x11 (DIL/DOL/DADR) y RAM de demora: el programa no los usa.
namespace Sonido.Nucleo;

public sealed class Es5510Host
{
    public readonly uint[] Gpr = new uint[256];       // 24 bits
    public readonly ulong[] Instr = new ulong[160];   // 48 bits
    uint _latchGpr;
    ulong _latchInstr;
    public readonly byte[] Otros = new byte[256];     // control host y demas: se guardan, sin efecto
    public byte Control => Otros[0x12];               // 03 / 02 (sin efecto)
    public byte Dol => Otros[0x18];                   // 63 (sin efecto)
    public byte Halt => Otros[0x1F];                  // FF / 02 (sin efecto: el DSP no se ejecuta)

    /// <summary>Paso de la senal por el DSP: directo (ver cabecera).</summary>
    public static (int, int) Procesar(int izq, int der) => (izq, der);

    public byte Leer(int n)
    {
        if (n <= 2) return (byte)(_latchGpr >> (8 * (2 - n)));
        if (n <= 8) return (byte)(_latchInstr >> (8 * (8 - n)));
        return 0;   // control host (0x12) y demas: 0 (el programa solo prueba bit 2 = 0)
    }

    public void Escribir(int n, byte v)
    {
        if (n <= 2) { int s = 8 * (2 - n); _latchGpr = (_latchGpr & ~(0xFFu << s)) | ((uint)v << s); return; }
        if (n <= 8) { int s = 8 * (8 - n); _latchInstr = (_latchInstr & ~(0xFFUL << s)) | ((ulong)v << s); return; }
        switch (n)
        {
            case 0x80: if (v < 0xA0) _latchInstr = Instr[v]; _latchGpr = Gpr[v]; break;          // read select
            case 0xA0: Gpr[v] = _latchGpr & 0xFFFFFF; break;                                      // write GPR
            case 0xC0: if (v < 0xA0) Instr[v] = _latchInstr & 0xFFFFFFFFFFFF; break;              // write INSTR
            case 0xE0: if (v < 0xA0) Instr[v] = _latchInstr & 0xFFFFFFFFFFFF; Gpr[v] = _latchGpr & 0xFFFFFF; break;
            default: Otros[n] = v; break;
        }
    }
}
