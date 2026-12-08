namespace SoundNative;

// Carga de cancion (C155E8) llamada por play (C12D58): cabecera, tempo, canales/voces y creacion de pistas.
// Checkpoint 00006 (E2b). Fuente: data/decompilacion/snd_flujo.asm; analisis en
// Checkpoints/evidencia/00006-paso-03-analisis-play.txt. Ramas no ejecutadas en MAME con dependencias sin traducir -> NoTraducido.
public sealed partial class Driver
{
    static uint Swap(uint v) => v >> 16 | v << 16;

    /// <summary>lsr de 68000 con cuenta en registro (mod 64) sobre una word.</summary>
    static uint LsrW(uint v, uint n) { n &= 63; return n >= 16 ? 0 : (v & 0xFFFF) >> (int)n; }

    /// <summary>C155E8: carga la cancion D0 (b &gt;= 0x46 -&gt; 0): silencia, globales de cancion, cabecera (C156F6), pistas
    /// (C15A36), tempo/eventos iniciales (C13746) y nombre (C16160).</summary>
    void Sub_C155E8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC155E8); /* CIC00092 */
        if ((byte)D0 >= 0x46) D0 = 0;
        uint s0 = Wd(D0);                               // move.w D0,-(A7)
        Sub_C13C44();
        Sub_C157B2();
        D0 = SetW(D0, s0);
        D1 = SetW(D1, D0);
        if (Sub_C158AE()) return;                       // beq C15688 (rts)
        D7 = SetW(D7, D0);
        WL(0xD414, D1);
        if (Wd(D7) != RW(0xD40E))
        {
            WB(0xCFE7, 0);
            if (RB(0xD4B3) == 3) WB(0xD4B3, 0);
        }
        WB(0xCFE8, RB(0xCFE8) & 0x7F);
        WB(0xD50E, 0);
        Sub_C156D8();
        WW(0xD40E, D7);
        WW(0xD4CA, D7);
        WW(0xD410, D7);
        bool nz = Sub_C158F0();
        WB(0xD4FC, nz ? 0xFF : 0);                      // sne
        WB(0xD4BD, nz ? 0xFF : 0);
        if (nz) WB(0xCFE4, 1);
        Sub_C123AE();
        Sub_C156F6();
        WB(0xCFE3, D1);
        Sub_C11C28();
        Sub_C15516();
        D1 = SetW(D1, RW(0xD40E));
        Sub_C15A36();
        Sub_C13746();
        D0 = 1;
        WW(0xD482, D0);
        WW(0xD484, D0);
        WB(0xD024, 0x15);
        WB(0xD026, 0x6D);
        if (RB(0xD4FC) != 0)                            // C1568A
            throw new NoTraducido(0xC15690, "C155E8: cancion con pista extra $D0F6 ($D4FC != 0; C15A1E/C13E7C)");
        D1 = SetW(D1, RW(0xD40E));                      // C156C0
        Sub_C16160();
        Sub_C169CC();
        WW(0xD4C4, 0);
        WW(0xD07E, RW(0xD40E));
        Sub_C156E8();                                   // bra C156E8
    }

    /// <summary>C157B2: si $D4C0 != 0 guarda el estado de la cancion anterior (C157BA, no traducido).</summary>
    void Sub_C157B2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC157B2); /* CIC00092 */
        if (RB(0xD4C0) != 0) throw new NoTraducido(0xC157BA, "C157B2: $D4C0 != 0 (guardar cancion anterior)");
    }

    void Sub_C156D8() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC156D8); /* CIC00092 */ WW(0xD0AA, 0); WW(0xD0A8, 0); }

    /// <summary>C156E8 (bset #1 $D4B8) y cae en C156EE (bset #4 $D463).</summary>
    void Sub_C156E8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC156E8); /* CIC00092 */
        WB(0xD4B8, RB(0xD4B8) | 0x02);
        WB(0xD463, RB(0xD463) | 0x10);
    }

    /// <summary>C158F0: NZ = bit0 del byte 1 de la cabecera de la cancion $D40E. D1/A0 se preservan.</summary>
    bool Sub_C158F0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC158F0); /* CIC00092 */
        uint s1 = D1, sa0 = A0;
        D1 = SetW(D1, RW(0xD40E));                      // C158E0
        A0 = RL(0xD408);                                // C158E4
        D1 = SetW(D1, D1 << 1);
        D1 = SetW(D1, M.R16(A0 + 8 + Sx16(D1)));
        A0 += Sx16(D1);                                 // C158FE
        bool nz = (M.R8(A0 + 1) & 1) != 0;
        D1 = s1; A0 = sa0;
        return nz;
    }

    /// <summary>C123AE (parte ejecutada): $D8E6 = FF si $5E58 == 1, $D4FC != 0 y $CFE4 != 0; si no 0.</summary>
    void Sub_C123AE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC123AE); /* CIC00092 */
        byte f = 0;
        if (RW(0x5E58) == 1 && RB(0xD4FC) != 0) f = (byte)(RB(0xCFE4) != 0 ? 0xFF : 0);
        WB(0xD8E6, f);
    }

    /// <summary>C156F6: cabecera A3 de la cancion $D410: tempo ($D0BA, $D0DC/$D0DD, C13992), $D0E6, $CFE0, tablas $D4D0
    /// (C1366C), punteros de canal (C11CB6), asignacion de voces (C127C2) y flags de canal (C15966). D1 = bit1 de (1,A3).</summary>
    void Sub_C156F6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC156F6); /* CIC00092 */
        WB(0xD4B9, 0xFF);
        Sub_C156E8();
        D1 = SetW(D1, RW(0xD410));
        Sub_C158CC();
        A3 = A0 + Sx16(D1);
        Sub_C15A18();
        WW(0xD0BA, D0);
        Sub_C159F0();
        WB(0xD0DC, D0);
        WB(0xD0DD, D1);
        if (!Sub_C13992()) Sub_C1391A();
        D0 = M.R8(A3 + 0x1E);                           // C15940: moveq #0 ; move.b ($1e,A3),D0
        if ((M.R8(A3 + 1) & 1) != 0)
        {
            WB(0xD4F8, D0);
            WB(0xD0B7, M.R8(A3 + 0x1F));
            WB(0xD4F9, 0);
            if ((M.R8(A3 + 1) & 0x10) != 0) WB(0xD4F9, RB(0xD4F9) + 1);
        }
        else WW(0xD0E6, D0);
        WB(0xD4BD, 0);
        bool saltar = false;
        if (RB(0xD4FC) != 0)
        {
            WB(0xD4BD, RB(0xD4BD) | 0x80);              // tas
            if ((M.R8(A3 + 1) & 1) == 0) { WB(0xD4BD, 0); saltar = true; }
        }
        if (!saltar)
        {
            Sub_C15956();
            uint a3 = A3;
            WL(0xD466, M.R32(A3 + 0x16));
            WL(0xD46A, M.R32(A3 + 0x1A));
            Sub_C1366C();
            A3 = a3;
        }
        Sub_C11CB6();                                   // C15788
        byte e6 = RB(0xD8E6);
        WB(0xD8E6, (M.R8(A3 + 1) & 1) != 0 ? 0xFF : 0);
        A0 = A3 + 0x20;
        uint a3b = A3;
        Sub_C127C2();
        A3 = a3b;
        WB(0xD8E6, e6);
        Sub_C15966();
        D1 = 0;                                         // C15948
        if ((M.R8(A3 + 1) & 2) != 0) D1 = SetW(D1, D1 + 1);
    }

    /// <summary>C13992: divisor de tempo segun $CFE1; NZ si la division es exacta ($D0D8/$D0DA, C138EE, $D464 = $CFE0),
    /// Z si no ($D464 = 0). D2 se preserva.</summary>
    bool Sub_C13992()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13992); /* CIC00092 */
        D0 = RB(0xCFE1);
        uint s2 = D2;
        D2 = 0;
        D0 += 2;
        bool c = (D0 & 1) != 0;
        D0 >>= 1;
        D2 = SetW(D2, c ? 0x100u : 0x180u);
        uint n = D0 & 63;
        D2 = n >= 32 ? 0 : D2 >> (int)n;                // lsr.l D0,D2
        Sub_C13942();
        Divu(ref D0, D2, 0xC139B2);
        D0 = Swap(D0);
        bool ok;
        if (Wd(D0) != 0) { WB(0xD464, 0); ok = false; }
        else
        {
            WW(0xD0D8, D2);
            D0 = Swap(D0);
            WW(0xD0DA, D0);
            Sub_C13942();
            D0 = SetW(D0, D0 - RW(0xD0CA));
            Sub_C138EE();
            WB(0xD464, RB(0xCFE0));
            ok = true;                                  // andi #$fb,CCR
        }
        D2 = s2;
        return ok;
    }

    /// <summary>C138EE: con D0 = ticks: $D0E4/$D0E2 = division por $D0D8*$D0DA (redondeo hacia arriba en la parte alta).</summary>
    void Sub_C138EE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC138EE); /* CIC00092 */
        D1 = SetW(D1, RW(0xD0D8));
        D1 = Wd(D1) * RW(0xD0DA);                       // mulu.w
        D2 = D1;
        Divu(ref D0, D1, 0xC138F8);
        D0 = Swap(SetW(D0, 0));                         // clr.w D0 ; swap D0 -> resto
        if (Wd(D0) == 0) D2 = 0;
        else
        {
            D2 -= D0;
            Divu(ref D2, RW(0xD0D8), 0xC13908);
        }
        D2 = SetW(D2, D2 + 1);
        WW(0xD0E4, D2);
        D2 = Swap(D2);
        WW(0xD0E2, D2);
    }

    /// <summary>C1391A: tempo por defecto desde $D0DC: $CFE1 = 2*($D0DC-1), $D0DA/$D0D8 via C13936.</summary>
    void Sub_C1391A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1391A); /* CIC00092 */
        D0 = RB(0xD0DC);
        D1 = SetW(D1, D0);
        D1 = SetW(D1, D1 - 1);
        D1 = SetW(D1, D1 + D1);
        WB(0xCFE1, D1);
        Sub_C13936();
        WW(0xD0DA, D0);
        WW(0xD0D8, D1);
    }

    void Sub_C15956()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15956); /* CIC00092 */
        D0 = SetB(D0, (uint)(M.R8(A3 + 1) & 0x0C) >> 2);
        WB(0xCFE0, D0);
    }

    /// <summary>C1366C: tabla $D4D0 (2 grupos de 5 words) desde $D466 y $D46A (C13688). D4-D7/A3-A6 se preservan.</summary>
    void Sub_C1366C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1366C); /* CIC00092 */
        uint s4 = D4, s5 = D5, s6 = D6, s7 = D7, sa3 = A3, sa4 = A4, sa5 = A5, sa6 = A6;
        A2 = 0xFFFFD4D0;
        D2 = RL(0xD466);
        Sub_C13688();
        D2 = RL(0xD46A);
        Sub_C13688();
        D4 = s4; D5 = s5; D6 = s6; D7 = s7; A3 = sa3; A4 = sa4; A5 = sa5; A6 = sa6;
    }

    void Sub_C13688()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13688); /* CIC00092 */
        D4 = 0; D5 = 0; D7 = 0;
        D0 = SetW(D0, 0x7FF);                           // C136B4
        WW(0xD0DE, RW(0xD0DC));                         // C136B8
        if (RB(0xD4FC) != 0) throw new NoTraducido(0xC136C4, "C136B8: $D4FC != 0 (jsr C15B58)");
        D2 -= D7;
        M.W16(A2, D4); A2 += 2;
        M.W16(A2, D5); A2 += 2;
        Sub_C135F2();
        Divu(ref D2, D0, 0xC1369A);
        D2 = SetW(D2, D2 + 1);
        M.W16(A2, D2); A2 += 2;
        D2 = Swap(SetW(D2, 0));
        Divu(ref D2, D1, 0xC136A4);
        D2 = SetW(D2, D2 + 1);
        M.W16(A2, D2); A2 += 2;
        D2 = Swap(D2);
        D2 = SetW(D2, D2 + 1);
        M.W16(A2, D2); A2 += 2;
    }

    /// <summary>C135F2: D1.w = 0x180 &gt;&gt; $D0DE ; D0 = $D0DF * D1 (mulu.w).</summary>
    void Sub_C135F2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC135F2); /* CIC00092 */
        D0 = RB(0xD0DE);
        D1 = SetW(D1, LsrW(0x180, D0));
        D0 = SetB(D0, RB(0xD0DF));
        D0 = Wd(D0) * Wd(D1);
    }

    /// <summary>C11CB6: punteros de mascaras de canal $CF8C/$CF8E/$CF8A.</summary>
    void Sub_C11CB6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11CB6); /* CIC00092 */
        WW(0xCF8C, 0xCFAE);
        D0 = SetW(D0, 0xCF90);
        if (RB(0xD4FC) != 0 && RB(0xD8E6) == 0) D0 = SetW(D0, 0xCF9A);
        WW(0xCF8E, D0);
        if (RB(0xD5F4) == 0x17) D0 = SetW(D0, 0xCFA4);
        WW(0xCF8A, D0);
    }

    /// <summary>C15966: por canal 1..8 con voz asignada ($D936): voz +E = pieza $D40E, +27 = flags (bit7 de (2..9,A3),
    /// bit7 = canal sin datos en la cancion).</summary>
    void Sub_C15966()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15966); /* CIC00092 */
        D1 = SetW(D1, RW(0xD410));
        Sub_C158AE();
        D3 = D1;
        A2 = A3 + 2;
        D1 = 1;
        D2 = 0;
        if (RB(0xD4BD) != 0) D1 = SetW(D1, D1 + 8);
        Sub_C11C1A();
        D0 = 8;
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC1596E); CpuCiclos.Bloque(M, 0xC15980); CpuCiclos.Bloque(M, 0xC15984); } /* CIC00101 */
        do
        {
            uint s1 = D1, sa0 = A0;                     // movem.l D1/A0
            A0 = 0xFFFFD936;
            D1 = SetB(D1, M.R8(A0 - 1 + Sx16(D1)));
            Sub_C11C1A();
            bool z = (byte)D1 == 0;
            D1 = s1; A0 = sa0;
            if (CpuCiclos.Presupuesto && (!z)) { CpuCiclos.Bloque(M, 0xC15996); CpuCiclos.Bloque(M, 0xC1599E); CpuCiclos.Bloque(M, 0xC159AA); CpuCiclos.Bloque(M, 0xC159BA); CpuCiclos.Bloque(M, 0xC159C4); CpuCiclos.Bloque(M, 0xC159D0); CpuCiclos.Bloque(M, 0xC159D8); CpuCiclos.Bloque(M, 0xC159E0); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (z)) CpuCiclos.Bloque(M, 0xC15996, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC15986); /* CIC00101 */
            if (!z)
            {
                uint t0 = D0, ta0 = A0;
                D0 = SetW(D0, RW(0xD40E));
                Sub_C12A46();
                M.W16(A1 + 0xE, A0);
                D0 = t0; A0 = ta0;
                M.W8(A1 + 0x27, 0);
                bool inc;
                if ((short)Wd(D2) < 0) inc = true;
                else { inc = (M.R8(A2) & 0x80) != 0; A2++; }
                if (inc) M.W8(A1 + 0x27, (byte)(M.R8(A1 + 0x27) + 1));
                if (CpuCiclos.Presupuesto && (inc)) CpuCiclos.Bloque(M, 0xC159C0); /* CIC00101 */
                uint u0 = D0, u1 = D1;
                if (Wd(D1) > 8) D1 = SetW(D1, D1 - 8);
                D0 = SetW(D0, D1);
                D1 = D3;
                Sub_C158A0();
                if (D0 == 0) M.W8(A1 + 0x27, (byte)(M.R8(A1 + 0x27) | 0x80));
                if (CpuCiclos.Presupuesto && (D0 == 0)) CpuCiclos.Bloque(M, 0xC159DA); /* CIC00101 */
                D0 = u0; D1 = u1;
            }
            D1 = SetW(D1, D1 + 1);
            A1 += 0x38;
            if (CpuCiclos.Presupuesto && (Wd(D0) == 1)) { CpuCiclos.Bloque(M, 0xC159E4); CpuCiclos.Bloque(M, 0xC159EE); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) != 1)) CpuCiclos.Bloque(M, 0xC159E4, true); /* CIC00101 */
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0);
    }

    /// <summary>C1589C: A0 = ($D404) y cae en C158A0.</summary>
    bool Sub_C1589C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1589C); /* CIC00092 */
        A0 = RL(0xD404);
        return Sub_C158A0();
    }

    /// <summary>C158A0: D0 = long en A0+4+(D0.w*4 + D1) (offset de la pista D0 de la cancion D1). Devuelve Z.</summary>
    bool Sub_C158A0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC158A0); /* CIC00092 */
        D0 = Wd(D0) * 4;
        D0 += D1;
        D0 = M.R32(A0 + 4 + D0);
        return D0 == 0;
    }

    /// <summary>C11C28: $5E56 = voz del canal $CF54 (0 si $5E58 == 0).</summary>
    void Sub_C11C28()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11C28); /* CIC00092 */
        D1 = SetW(D1, RW(0xCF54));
        if (RW(0x5E58) == 0) D1 = 0;
        Sub_C11C0E();
        WW(0x5E56, A1);
    }

    /// <summary>C15A36: crea las pistas de la cancion D1 en $D0F4: canal 0 (control, (2) bit7) y canales 1..8 con voz
    /// asignada; los canales sin datos dejan su voz con (4) = FFFF. D1/A6 se preservan (word con extension de signo).</summary>
    void Sub_C15A36()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15A36); /* CIC00092 */
        uint s1 = Wd(D1), s6 = Wd(A6);
        A6 = 0xFFFFD0F4;
        Sub_C158AE();
        D3 = D1;
        D2 = 0;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC15A42); /* CIC00101 */
        do
        {
            D1 = SetW(D1, D2);
            if (CpuCiclos.Presupuesto && (Wd(D2) >= 8)) { CpuCiclos.Bloque(M, 0xC15AB8); CpuCiclos.Bloque(M, 0xC15AC0); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) < 8)) CpuCiclos.Bloque(M, 0xC15AB8, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) != 0 && M.R8(0xFFFFD936 - 1 + Sx16(D2)) != 0)) CpuCiclos.Bloque(M, 0xC15A4A); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) != 0 && M.R8(0xFFFFD936 - 1 + Sx16(D2)) == 0)) CpuCiclos.Bloque(M, 0xC15A4A, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) != 0)) CpuCiclos.Bloque(M, 0xC15A46); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) == 0)) CpuCiclos.Bloque(M, 0xC15A46, true); /* CIC00101 */
            if (Wd(D1) == 0 || M.R8(0xFFFFD936 - 1 + Sx16(D2)) != 0)
            {
                Sub_C14094();
                if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC15A54); CpuCiclos.Bloque(M, 0xC15A58); } /* CIC00101 */
                D1 = D3;
                D0 = SetW(D0, D2);
                if (!Sub_C1589C())
                {
                    D1 += D0;
                    D1 += 4;
                    if (CpuCiclos.Presupuesto && ((byte)D2 != 0)) { CpuCiclos.Bloque(M, 0xC15A7E); CpuCiclos.Bloque(M, 0xC15A8A); } /* CIC00101 */
                    if (CpuCiclos.Presupuesto && ((byte)D2 != 0)) CpuCiclos.Bloque(M, 0xC15A6A, true); /* CIC00101 */
                    if (CpuCiclos.Presupuesto && ((byte)D2 == 0)) { CpuCiclos.Bloque(M, 0xC15A6A); CpuCiclos.Bloque(M, 0xC15A70); } /* CIC00101 */
                    if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC15A60); CpuCiclos.Bloque(M, 0xC15A62); } /* CIC00101 */
                    Sub_C15484();
                    M.W8(A5 + 3, (byte)D2);
                    if ((byte)D2 == 0)
                    {
                        M.W8(A5 + 2, (byte)(M.R8(A5 + 2) | 0x80));
                        D0 = SetW(D0, s1);                 // move.w (A7),D0
                        M.W8(A5 + 3, (byte)D0);
                    }
                    else
                    {
                        if ((M.R8(A1 + 0x27) & 0x80) != 0) M.W8(A1 + 0x27, 1);
                        M.W8(A5 + 0xA, M.R8(0xFFFFD936 - 1 + Sx16(D2)));
                        M.W8(A5 + 0xB, RB(0xD40F));
                    }
                    A6 = Sx16(A5);
                    if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC15A9A); /* CIC00101 */
                }
                else if (Wd(D2) != 0)
                {
                    D1 = M.R8(0xFFFFD936 - 1 + Sx16(D2));
                    if (CpuCiclos.Presupuesto && ((byte)D1 == 0)) CpuCiclos.Bloque(M, 0xC15AA2, true); /* CIC00101 */
                    if (CpuCiclos.Presupuesto && ((byte)D1 != 0)) { CpuCiclos.Bloque(M, 0xC15AA2); CpuCiclos.Bloque(M, 0xC15AAE); CpuCiclos.Bloque(M, 0xC15AB2); } /* CIC00101 */
                    if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC15A9E); /* CIC00101 */
                    if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC15A60, true); /* CIC00101 */
                    if ((byte)D1 != 0)
                    {
                        Sub_C11C1A();
                        M.W16(A1 + 4, 0xFFFF);
                    }
                }
            }
            D2 = SetW(D2, D2 + 1);
        } while (Wd(D2) <= 8);
        D1 = Sx16(s1); A6 = Sx16(s6);
    }

    /// <summary>C13746: C1395E (D2 = 0), C138EE (D0 = 0) y C13E7C (posiciona las pistas en el tiempo 0).</summary>
    void Sub_C13746()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13746); /* CIC00092 */
        D2 = 0;
        Sub_C1395E();
        D0 = 0;
        Sub_C138EE();
        Sub_C13E7C();
    }

    /// <summary>C16160: copia 16 bytes (bit7 limpio, conservando el bit7 destino) del nombre de la cancion D1 a $D06C.</summary>
    void Sub_C16160()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC16160); /* CIC00092 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC16162); /* CIC00101 */
        D6 = SetW(D6, D1);                              // C16168
        Sub_C158CC();
        if (Wd(D1) != 0) A0 = A0 + 2 + Sx16(D1);
        else A0 = Wd(D6) < 0x46 ? 0xC06727u : 0xC06738u;
        A1 = 0xFFFFD06C;
        uint s0 = D0, s1 = D1;                          // C1619A
        D0 = 0x10;
        do
        {
            D1 = SetB(D1, M.R8(A0)); A0++;
            D1 = SetB(D1, D1 & 0x7F);
            M.W8(A1, (byte)((M.R8(A1) & 0x80) | (D1 & 0xFF))); A1++;
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0);
        D0 = s0; D1 = s1;
    }

    /// <summary>C169CC: $D480 = (long en ($D404)+offset de la cancion $D40E) ror 2 (word baja).</summary>
    void Sub_C169CC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC169CC); /* CIC00092 */
        D1 = RW(0xD40E);                                // C158AC -> C158D8
        Sub_C158AE();
        D0 = M.R32(A0 + D1);
        D1 = 2;
        D0 = D0 >> 2 | D0 << 30;
        WW(0xD480, D0);
    }
}
