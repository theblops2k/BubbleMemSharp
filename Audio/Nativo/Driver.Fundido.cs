namespace SoundNative;

/// <summary>00032 (E4): tarea 4 del kernel (TCB FB6A, PC inicial C16A98, tabla de tareas ROM C06FCE: FB12 C0B646, FB28 C0F4BC,
/// FB3E C13272, FB54 C16EF0, FB6A C16A98, FB80 C18B16). Bucle C16AA0: trap #8 (12,TCB) = 0x0C ; trap #7 D0 = 0 (despierta cada
/// 12 ticks) ; fundido de nivel de cada pieza activa de la lista $6DFC (comando 89: pieza.+20 += +22 hasta +1F) y volumen
/// maestro del ESP C16AF2. Fuente: data/decompilacion/snd_flujo.asm C16A98..C16B1C.</summary>
public sealed partial class Driver
{
    const uint TcbFB6A = 0xFFFFFB6A;

    /// <summary>FB6A lista para el planificador C10AC4 (mismo criterio que FB80: (2) bit0 = 0 y (3) bit0 = 1).</summary>
    bool ListaFB6A() => (M.R8(TcbFB6A + 2) & 1) == 0 && (M.R8(TcbFB6A + 3) & 1) != 0;

    /// <summary>Una vuelta de la tarea FB6A si el temporizador la desperto: C16AAC..C16B1C y re-armado C16AA0..C16AAA.</summary>
    public bool TareaFundido()
    {
        if (!ListaFB6A()) return false;
        A0 = 0x6DFC;                                                // C16AAC movea.w #$6dfc,A0
        while (M.R16(Sx16(A0)) != 0)                                // C16AB0 cmpi.w #0,(A0) ; beq C16AF2
        {
            A1 = Sx16(M.R16(Sx16(A0))); A0 += 2;                   // C16AB6 movea.w (A0)+,A1
            D0 = SetW(D0, M.R16(A1 + 0x22));                        // C16AB8
            if (Wd(D0) == 0) continue;                              // C16ABC beq C16AF0
            bool neg = (short)Wd(D0) < 0;                           // C16ABE bmi C16AD6
            D0 = SetW(D0, D0 + M.R16(A1 + 0x20));                   // C16AC0 / C16AD6 add.w ($20,A1),D0
            D0 = SetW(D0, (Wd(D0) >> 8) | (Wd(D0) << 8));           // ror.w #8,D0
            sbyte d = (sbyte)(byte)D0, f = (sbyte)M.R8(A1 + 0x1F);  // cmp.b ($1f,A1),D0
            if (neg ? d < f : d >= f)                               // C16ACA blt (positivo) / C16AE0 bge (negativo): no clampa
            {
                D0 = SetB(D0, M.R8(A1 + 0x1F));                     // move.b ($1f,A1),D0
                M.W16(A1 + 0x22, 0);                                // clr.w ($22,A1)
            }
            D0 = SetW(D0, (Wd(D0) << 8) | (Wd(D0) >> 8));           // C16AEA rol.w #8,D0
            M.W16(A1 + 0x20, Wd(D0));                               // C16AEC move.w D0,($20,A1)
        }
        Sub_C16AF2();                                               // C16AF2..C16B1A
        M.W16(TcbFB6A + 0x12, 0x0C);                                // C16AA0/C16AA4 trap #8 (C10C72)
        D0 = SetW(D0, 0);                                           // C16AA6/C16AAA trap #7 (C10C4E)
        M.W16(TcbFB6A + 0x14, 0);
        M.W8(TcbFB6A + 2, (byte)(M.R8(TcbFB6A + 2) | 1));
        if (Wd(D0) >= M.R16(TcbFB6A + 0x12)) M.W8(TcbFB6A + 2, (byte)(M.R8(TcbFB6A + 2) & 0xFE));
        M.W8(TcbFB6A + 3, (byte)(M.R8(TcbFB6A + 3) | 1));
        return true;
    }
}
