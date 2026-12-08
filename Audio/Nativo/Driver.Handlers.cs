namespace SoundNative;

// Handlers 0x80-0x90 de la tabla C1323E. Los no traducidos lanzan NoTraducido (evento "pendiente").
// 00033 paso 2: 85 (C1301A) con C12F3A/C131F8, C1314E (seek) y C137E4. Fuente: data/decompilacion/snd_flujo.asm 12549-12848.
public sealed partial class Driver
{
    /// <summary>85 b hi lo (C1301A): b (y encadenadas) a la posicion D3 = hi:lo pulsos. Activa -> C12AB8, si no play C12CE6;
    /// si (0,A0) != 0 corta las 8 pistas (C12F3A); seek C1314E; pieza $D40E: (0) = 0 y C12A56.</summary>
    void Cmd85_C1301A()
    {
        Sub_C12F08();
        uint b = Wd(D0);                                // move.w D0,-(A7)
        Sub_C12F08();
        D0 = SetW(D0, Wd(D0) << 8);
        D2 = SetW(D2, D0);
        Sub_C12F08();
        D3 = SetW(D3, D0);
        D3 = SetW(D3, D3 | Wd(D2));
        D0 = SetW(D0, b);
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            uint s1 = D1, sA0 = A0;                     // movem.l D1/A0,-(A7)
            if (Sub_C12E1E()) Sub_C12AB8();
            else { WB(0x6E1A, RB(0x6E1A) | 0x80); Sub_C12CEA(); }   // C12CE6: tas $6E1A
            if (M.R16(A0) != 0) Sub_C12F3A();
            D1 = s1; A0 = sA0;
            Sub_C1314E();
            D0 = SetW(D0, RW(0xD40E));
            Sub_C12A46();
            M.W16(A0, 0);
            Sub_C12A56();
        });
    }

    /// <summary>C12F3A: (0,A0) = 0 y C131F8: para cada pista 1..8 de $D0F4 (sin bit7 de cabecera, (3,A6) == D1) C14094 + C13B1E;
    /// $D48E = -1.</summary>
    void Sub_C12F3A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12F3A); /* CIC00092 */
        M.W16(A0, 0);
        D1 = 1;
        do
        {
            A6 = Sx16(RW(0xD0F4));
            for (;;)
            {
                if ((M.R8(A6 + 2) & 0x80) == 0 && (byte)D1 == M.R8(A6 + 3))
                {
                    Sub_C14094();
                    uint s1 = D1, sA1 = A1;
                    Sub_C13B1E();
                    D1 = s1; A1 = sA1;
                    break;
                }
                A6 = Sx16(M.R16(A6));
                if (A6 == 0) break;
            }
            D1 = SetW(D1, D1 + 1);
        } while (Wd(D1) <= 8);
        WL(0xD48E, 0xFFFFFFFF);
    }

    /// <summary>C1314E: seek de las pistas de $D0F4 a la posicion D3 (pulsos): recorre eventos con la tabla C131C6
    /// (C131E2: resta duraciones). Fin normal: $D0D0 = D3 + 1; fin de grupo con resto negativo: C13746.</summary>
    void Sub_C1314E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1314E); /* CIC00092 */
        D7 = D3;
        Sub_C13E86();
        D6 = 0;
        A6 = Sx16(RW(0xD0F4));
        if (A6 != 0) D6 = D7;
        Sub_C137E4();
        D7++;
        while (A6 != 0)
        {
            D6 = D7;
            A0 = RL(0xD404);
            D0 = M.R32(A6 + 6);
            A0 += D0;
            A1 = 0xC131C6;
            Sub_C14730();
            if ((M.R8(A6 + 2) & 0x80) != 0 && (short)Wd(D6) < 0) { Sub_C13746(); return; }
            M.W16(A6 + 4, D6);
            if ((short)Wd(D6) < 0) M.W8(A6 + 2, (byte)(M.R8(A6 + 2) | 0x20));
            D0 = RL(0xD404);
            D0 = 0u - D0;
            A0 += D0;
            M.W32(A6 + 6, A0);
            A6 = Sx16(M.R16(A6));
        }
        WL(0xD0D0, D7);
    }

    /// <summary>C137E4: D2 = D6 ; C1395E ; D0 = D6 ; C138EE ; D0 = 0 ; clr.b $154.</summary>
    void Sub_C137E4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC137E4); /* CIC00092 */
        D2 = D6;
        Sub_C1395E();
        D0 = D6;
        Sub_C138EE();
        D0 = 0;
        WB(0x154, 0);
    }

    /// <summary>C131E2 (tabla C131C6): D6 -= duracion (8,A4); si queda &lt;= 0, D6 = 1 - D6 y fin del bucle de eventos.</summary>
    void Sub_C131E2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC131E2); /* CIC00092 */
        D0 = M.R16(A4 + 8);
        D6 -= D0;
        if ((int)D6 > 0) return;
        Sub_C131EE();
    }

    /// <summary>C131EE (E9 en C131C6): D6 = -(D6 - 1) ; bset #0,$D463.</summary>
    void Sub_C131EE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC131EE); /* CIC00092 */
        D6 = 0u - (D6 - 1);
        WB(0xD463, RB(0xD463) | 0x01);
    }
}
