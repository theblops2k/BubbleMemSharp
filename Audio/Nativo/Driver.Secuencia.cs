namespace SoundNative;

// Play/stop de pieza (handlers 80/81/82) y listas de pistas. Checkpoint 00006 (E2b).
// Fuente: data/decompilacion/snd_flujo.asm; analisis en Checkpoints/evidencia/00006-paso-02-analisis-stop.txt (stop) y
// 00006-paso-03-analisis-play.txt (play). Las ramas no ejecutadas en MAME que llaman al motor de voz (E3) lanzan NoTraducido.
public sealed partial class Driver
{
    // ---------------- handlers ----------------

    /// <summary>82 b (C12F1A): bsr C12F08 ; bra C12C30 (stop de b y encadenadas).</summary>
    void Cmd82_C12F1A()
    {
        Sub_C12F08();
        Sub_C12C30();
    }

    // ---------------- stop ----------------

    /// <summary>C12C30: stop de la pieza b (corrutina: b y sus encadenadas). Quita la pieza de la lista activa 0x6DFC y, si
    /// estaba, restaura su contexto, silencia los canales (C13C44) y libera sus pistas (C12B74).</summary>
    void Sub_C12C30() => Sub_C12DE6(() =>
    {
        uint d0w = Wd(D0);                              // move.w D0,-(A7)
        bool bit7 = (D0 & 0x80) != 0;
        D0 &= ~0x80u;                                   // bclr #7,D0 ; beq C12C56
        if (bit7 && !Sub_C12CA2())                      // bsr C12CA2 ; beq C12C56
        {
            if (!Sub_C12BEA()) { D0 = SetW(D0, d0w); return; }        // bne C12C9E
            if (M.R8(A0 + 0x26) == 0) { D0 = SetW(D0, d0w); return; } // tst.b (26,A0) ; beq C12C9E
            if (Wd(D2) == 0x64) { D0 = SetW(D0, d0w); return; }       // cmp.w #$64,D2 ; beq C12C9E
            M.W16(A0 + 0x26, 0);                        // clr.w ($26,A0): limpia +26 y +27
        }
        D3 = SetW(D3, D0);                              // C12C56
        Sub_C12A46();
        D1 = A0;
        D0 = SetW(D0, 0x2700);                          // SR = 2700 (Line-A C10D8C: sin efecto en el nativo)
        A1 = 0xFFFF6DFC;                                // movea.w #$6dfc,A1
        D2 = 0;
        while (M.R16(A1) != 0)                          // C12C6A
        {
            uint w = M.R16(A1); A1 += 2;                // cmp.w (A1)+,D1
            if (w != Wd(D1)) continue;
            D2 = SetW(D2, D2 + 1);
            uint v;                                     // C12C76: corre la cola una posicion (hasta copiar el 0)
            do { v = M.R16(A1); A1 += 2; M.W16(A1 - 4, v); } while (v != 0);
        }
        D0 = SetW(D0, 0);                               // SR = 0
        if (Wd(D2) != 0)
        {
            D0 = SetW(D0, D3);
            D1 = SetW(D1, D0);
            if (!Sub_C158AE())
            {
                Sub_C12AB8();
                Sub_C13C44();
                Sub_C12B74();
            }
        }
        D0 = SetW(D0, d0w);                             // move.w (A7)+,D0
    }, 0xC12C34);

    /// <summary>C12E1E: devuelve Z = la pieza D0 esta en la lista activa 0x6DFC (D1.w = 0 si la halla).</summary>
    bool Sub_C12E1E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12E1E); /* CIC00092 */
        uint d0 = Wd(D0);
        Sub_C12A46();
        D0 = SetW(D0, d0);
        D1 = A0;
        A1 = 0xFFFF6DFC;
        while (M.R16(A1) != 0)
        {
            uint w = M.R16(A1); A1 += 2;
            if (w == Wd(D1)) D1 = SetW(D1, 0);
        }
        return Wd(D1) == 0;
    }

    /// <summary>C13C44: $D4C1 = $D4BD = 0 ; C13C64 (otra vez con $D4BD bit7 si $D4FC) ; $D48E.l = FFFFFFFF.</summary>
    void Sub_C13C44()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13C44); /* CIC00092 */
        WB(0xD4C1, 0);
        WB(0xD4BD, 0);
        Sub_C13C64();
        if (RB(0xD4FC) != 0)
        {
            WB(0xD4BD, RB(0xD4BD) | 0x80);              // tas $d4bd.w
            Sub_C13C64();
        }
        WL(0xD48E, 0xFFFFFFFF);
    }

    /// <summary>C13C64: para los canales 1..8 busca en la lista $D0F4 la pista con (2) bit7 = 0 y (3) == canal y llama al motor
    /// de voz (C13B1E, E3); luego C13DB4. RAREZA: el primer nodo se examina sin mirar si $D0F4 es 0 (lee RAM 0x0002/0x0003).</summary>
    void Sub_C13C64()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13C64); /* CIC00092 */
        D1 = 1;
        for (;;)
        {
            A6 = Sx16(RW(0xD0F4));
            for (;;)
            {
                if ((M.R8(A6 + 2) & 0x80) == 0 && M.R8(A6 + 3) == (byte)D1)
                {
                    Sub_C14094();
                    uint s1 = D1, sa1 = A1;                 // movem.l D1/A1
                    Sub_C13B1E();
                    D1 = s1; A1 = sa1;
                    break;                                  // C13C94: canal siguiente
                }
                A6 = Sx16(M.R16(A6));
                if (A6 == 0) break;
            }
            D1 = SetW(D1, D1 + 1);
            if (Wd(D1) > 8) break;
        }
        Sub_C13DB4();
    }

    /// <summary>C13B1E: suelta todas las notas de la voz A1: recorre su lista (24,A1) y cada nodo con (2) &gt;= 0 se desengancha
    /// y pasa a nota OFF (C141CE); los nodos con (2) &lt; 0 (ya en OFF) se saltean. Corre con SR = 2700 (sin efecto en el nativo).
    /// D7 se preserva.</summary>
    void Sub_C13B1E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13B1E); /* CIC00092 */
        uint s7 = D7;
        D0 = SetW(D0, 0x2700);
        A2 = A1 + 0x24;
        for (;;)
        {
            uint w = M.R16(A2);                         // move.w (A2),-(A7) ; movea.w (A7)+,A5
            A5 = Sx16(w);
            if (w == 0) break;
            if ((short)M.R16(A5 + 2) < 0) { A2 = A5; continue; }
            M.W16(A2, M.R16(A5));
            uint t7 = D7, ta2 = A2, ta4 = A4, ta5 = A5;  // movem.l D7/A2/A4-A5
            Sub_C141CE();
            D7 = t7; A2 = ta2; A4 = ta4; A5 = ta5;
        }
        D7 = s7;
    }

    /// <summary>C13DB4: $D4B9 = FF ; para cada pista de $D0F4 con (2) bit7 = 0: C14094 + C13CCE (E3). A6 se preserva (word).</summary>
    void Sub_C13DB4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13DB4); /* CIC00092 */
        WB(0xD4B9, 0xFF);
        uint s6 = Wd(A6);
        A6 = Sx16(RW(0xD0F4));
        while (A6 != 0)
        {
            if ((M.R8(A6 + 2) & 0x80) == 0)
            {
                Sub_C14094();
                Sub_C13CCE();
            }
            A6 = Sx16(M.R16(A6));
        }
        A6 = Sx16(s6);
    }

    /// <summary>C13CCE: moveq #0,D0 + C13CD0 (restaura voz de la pista A6; A1 = su voz). C13CCA (desde C150AE) entra con D0 = 1.</summary>
    void Sub_C13CCE() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13CCE); /* CIC00092 */ D0 = 0; Sub_C13CD0(); }

    /// <summary>C13CD0 (checkpoint 00007): $D4B9 = FF; si el instrumento pedido (2A,A1) != actual (4,A1) lo reasigna (C11DCE);
    /// compara los parametros (A+D3,A1) con la tabla ROM C13556 (C13CA4): modo 0 -> C14320 (no traducido), modo 1 -> bit en
    /// (6,A1).l; en modo 0 sincroniza (20)<-(2C) [+C14584], (26)<-(2D), (33)<-(30) [+C1454E].</summary>
    void Sub_C13CD0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13CD0); /* CIC00092 */
        WB(0xD4B9, 0xFF);
        uint s1 = Wd(D1), modo = Wd(D0);                            // move.w D1,-(A7) ; move.w D0,-(A7)
        D0 = M.R16(A1 + 0x2A);
        if (Wd(D0) != M.R16(A1 + 4))
        {
            byte e6 = RB(0xD8E6);
            WB(0xD8E6, RB(0xD4BD));
            uint t1 = Wd(D1);
            D1 = SetB(D1, M.R8(A6 + 0xA));
            Sub_C11DCE();
            D1 = SetW(D1, t1);
            WB(0xD8E6, e6);
        }
        D0 = SetW(D0, modo);                                        // move.w (A7)+,D0
        bool bucle = modo != 0 || RB(0xD4FC) == 0 || RB(0xD4BD) != 0 || M.R32(A1 + 6) != 0;
        if (bucle)
        {
            A0 = 0xC13556;
            for (D3 = 0; Wd(D3) <= 0x14; D3 = SetW(D3, D3 + 2))
            {
                if (Wd(D3) == 4) continue;
                if (Sub_C13CA4()) continue;                         // beq C13D4E
                if (Wd(D0) != 0) { M.W32(A1 + 6, M.R32(A1 + 6) | 1u << (int)(Wd(D3) >> 1)); continue; }
                // C13D3E (00015): movem.l D0-D2/D7/A0-A5 ; D5 = D1 - 1 ; bsr C14320 ; movem.l (D3-D6 no se reponen)
                uint g0 = D0, g1 = D1, g2 = D2, g7 = D7, ga0 = A0, ga1 = A1, ga2 = A2, ga3 = A3, ga4 = A4, ga5 = A5;
                D5 = SetW(D5, D1);
                D5 = SetW(D5, D5 - 1);
                Sub_C14320();
                D0 = g0; D1 = g1; D2 = g2; D7 = g7; A0 = ga0; A1 = ga1; A2 = ga2; A3 = ga3; A4 = ga4; A5 = ga5;
            }
        }
        if (Wd(D0) == 0)
        {
            D0 = 0;                                                 // move.w $D512,D0 ; bsr C13CA0 (moveq #0,D0): carga muerta
            D0 = SetB(D0, M.R8(A1 + 0x2C));
            if ((byte)D0 != M.R8(A1 + 0x20))
            {
                M.W8(A1 + 0x20, (byte)D0);
                throw new NoTraducido(0xC14584, $"C13CD0: (20,A1) cambia a {(byte)D0:X2} -> C14584 (trap #2 + mensaje a $FB96)");
            }
            D0 = 0;                                                 // move.w $D514,D0 ; bsr C13CA0
            D0 = SetB(D0, M.R8(A1 + 0x2D));
            if ((byte)D0 != M.R8(A1 + 0x26)) M.W8(A1 + 0x26, (byte)D0);
            D0 = SetB(D0, M.R8(A1 + 0x30));
            if ((byte)D0 != M.R8(A1 + 0x33))
            {
                M.W8(A1 + 0x33, (byte)D0);
                Sub_C1454E();                                       // 00014
            }
        }
        D1 = SetW(D1, s1);
    }

    /// <summary>C13CA4: D4.b = C13556[D3] (o (2E,A1)->(1A,A1) si D3 = 0x10, (2F,A1)->(1C,A1) si D3 = 0x12); true = igual a (A+D3,A1).</summary>
    bool Sub_C13CA4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13CA4); /* CIC00092 */
        D4 = SetB(D4, M.R8(A0 + Sx16(D3)));
        if ((byte)D3 == 0x10) { D4 = SetB(D4, M.R8(A1 + 0x2E)); M.W8(A1 + 0x1A, (byte)D4); }
        if ((byte)D3 == 0x12) { D4 = SetB(D4, M.R8(A1 + 0x2F)); M.W8(A1 + 0x1C, (byte)D4); }
        return (byte)D4 == M.R8(A1 + 0xA + Sx16(D3));
    }

    /// <summary>C12B74: para cada pista de $D0F4 con (2) bit7 = 0: voz (4,A1) = FFFF ; luego C15516 (libera las pistas).</summary>
    void Sub_C12B74()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12B74); /* CIC00092 */
        A6 = Sx16(RW(0xD0F4));
        while (A6 != 0)
        {
            if ((M.R8(A6 + 2) & 0x80) == 0)
            {
                D1 = 0;
                Sub_C14094();
                M.W16(A1 + 4, 0xFFFF);
            }
            A6 = Sx16(M.R16(A6));
        }
        Sub_C15516();
    }

    // ---------------- nodos de pista ($D0F2 libre, $D0F4 pistas, $D0F6 pista extra) ----------------

    /// <summary>C15516: devuelve a la lista libre $D0F2 todos los nodos de $D0F4 y de $D0F6 (C15528/C15504).</summary>
    void Sub_C15516()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15516); /* CIC00092 */
        A6 = 0xFFFFD0F4;
        A5 = Sx16(RW(0xD0F4));
        Sub_C15528();
        A6 = 0xFFFFD0F6;
        A5 = Sx16(RW(0xD0F6));
        Sub_C15528();
    }

    void Sub_C15528()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15528); /* CIC00092 */
        while (A5 != 0)
        {
            M.W16(A6, M.R16(A5));                       // C15504
            M.W16(A5, RW(0xD0F2));
            WW(0xD0F2, A5);
            A5 = Sx16(M.R16(A6));
        }
    }

    /// <summary>C15492: A5 = nodo de la lista libre $D0F2 ((A5) = 0). Lista vacia: trap #0 error C2 (no traducido).</summary>
    void Sub_C15492()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15492); /* CIC00092 */
        D0 = SetW(D0, RW(0xD0F2));
        if (Wd(D0) == 0) throw new NoTraducido(0xC154AA, "C15492: sin nodos de pista libres (trap #0 error C2)");
        A5 = Sx16(D0);
        WW(0xD0F2, M.R16(A5));
        M.W16(A5, 0);
    }

    /// <summary>C15464: nodo nuevo A5 con (6) = D1.l, (4) = 0, (2) = 0.</summary>
    void Sub_C15464()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15464); /* CIC00092 */
        Sub_C15492();
        M.W32(A5 + 6, D1);
        M.W16(A5 + 4, 0);
        M.W16(A5 + 2, 0);
    }

    /// <summary>C15484: C15464 y enlaza el nodo A5 detras de A6.</summary>
    void Sub_C15484()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15484); /* CIC00092 */
        Sub_C15464();
        M.W16(A5, M.R16(A6));
        M.W16(A6, A5);
    }
}
