namespace SoundNative;

// Capas de instrumento ($D829 != 0) del motor de voz (tarea FB54). Checkpoint 00011.
// Fuente: snd_flujo.asm C16F0E..C16F44, C17222..C17236, C19162..C19258, C172E2..C1751C; analisis en
// Checkpoints/evidencia/00010-paso-06-impl-capas-tanda-1.txt. Ramas no ejecutadas en MAME lanzan NoTraducido.
public sealed partial class Driver
{
    const uint TcbFB54 = 0xFFFFFB54;

    /// <summary>TOQUE DEL PORT (R, 00013 paso 1): key-ons de capa (C17B94) en la pasada actual de FB54. En MAME cada uno
    /// gasta ~1,05 ms de CPU antes del trap #8, asi que el temporizador (12) empieza a descontar k ticks mas tarde.</summary>
    int keyOnsCapaPasada;
    /// <summary>Descuentos de (12,FB54) que C10DA0 omite (= keyOnsCapaPasada en el ultimo trap #8). Estado solo nativo.</summary>
    int ticksDiferidosFB54;

    /// <summary>Tarea FB54 dormida en el trap #5 de C16F30 (espera de temporizador O mensaje, (2)(3) = 81,81 medido en MAME,
    /// 00012 paso 1): el tick C10DA0 limpia (2) bit0 al vencer (12); el trap #9 (C10C80) entrega en (A) y limpia (2) bit7.
    /// El planificador C10ADA la reanuda cuando (2)^(3) != 0. Devuelve false si sigue dormida.</summary>
    bool ReanudarEsperaFB54()
    {
        if ((M.R8(TcbFB54 + 3) & 1) == 0) return true;              // no esta en el trap #5
        byte ev = (byte)(M.R8(TcbFB54 + 2) ^ M.R8(TcbFB54 + 3));
        if (ev == 0) return false;
        try
        {
            Reanudar_C16F32(ev);
            return Bucle_C16F0E();
        }
        catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0xFB54, e.Message)); return true; }
    }

    /// <summary>Reanudacion del trap #5: C10ADA/C10AF4 (D0.b = (2)^(3), clr.w (2), A5 = (A), clr (A)) y C16F32..C16F44
    /// ($D8A6 = (12); bit0 = vencido -> $D8A6 = 0; bit7 = mensaje A5 -> C16F46, cuyo handler vuelve a C16F0E).</summary>
    void Reanudar_C16F32(byte ev)
    {
        D0 = SetB(D0, ev);
        M.W16(TcbFB54 + 2, 0);                                      // C10AF4 clr.w (2,A2)
        A5 = Sx16(M.R16(TcbFB54 + 0xA));                            // C10AF8
        M.W16(TcbFB54 + 0xA, 0);
        WW(0xD8A6, M.R16(TcbFB54 + 0x12));                          // C16F32 $D8A6 = $FB66
        if ((D0 & 1) != 0) WW(0xD8A6, 0);                           // C16F38 temporizador vencido
        if ((sbyte)(byte)D0 < 0) Despachar_C16F46();                // C16F42 tst.b D0 / bmi C16F46
    }

    /// <summary>C16F0E: C177F6 (arranque de voces programadas); $D8A6 = 0 -> capa retrasada vencida (C191E8 + C172E2) y
    /// repite; &lt; 0 (lista $D8A0 vacia) -> trap #6 (devuelve true: esperar mensaje); &gt; 0 -> trap #8 (12,TCB) = $D8A6 y
    /// trap #5 D0 = 0, que cae en el trap #6 (C10BFE -> C10C1E sin rte: espera temporizador o mensaje). Si ya hay evento
    /// (mensaje encolado) se reanuda en el acto; si no devuelve false (dormida).</summary>
    bool Bucle_C16F0E()
    {
        for (;;)
        {
            Sub_C177F6();
            D0 = SetW(D0, RW(0xD8A6));                              // C16F12
            if (Wd(D0) == 0) { Sub_C191E8(); Sub_C172E2(); continue; }
            if ((short)Wd(D0) < 0) return true;                     // C16F24 trap #6
            M.W16(TcbFB54 + 0x12, Wd(D0));                          // C16F2A trap #8 (C10C72)
            ticksDiferidosFB54 = keyOnsCapaPasada;                  // toque R: tiempo de CPU de los key-ons de capa
            D0 = SetW(D0, 0);                                       // C16F2C trap #5 (C10BFE)
            M.W16(TcbFB54 + 0x14, Wd(D0));
            M.W8(TcbFB54 + 2, (byte)(M.R8(TcbFB54 + 2) | 1));
            if (Wd(D0) >= M.R16(TcbFB54 + 0x12)) M.W8(TcbFB54 + 2, (byte)(M.R8(TcbFB54 + 2) & 0xFE));
            M.W8(TcbFB54 + 3, (byte)(M.R8(TcbFB54 + 3) | 1));
            M.W8(TcbFB54 + 2, (byte)(M.R8(TcbFB54 + 2) | 0x80));   // C10C28 (trap #6) bset #7,(2)
            uint h = M.R16(TcbFB54 + 0xE);                          // C10C2C cola de mensajes
            if (h != 0)
            {
                M.W16(TcbFB54 + 0xA, h);
                M.W16(TcbFB54 + 0xE, M.R16(Sx16(h)));
                if (M.R16(TcbFB54 + 0xE) == 0) M.W16(TcbFB54 + 0x10, 0);
                M.W8(TcbFB54 + 2, (byte)(M.R8(TcbFB54 + 2) & 0x7F));
            }
            M.W8(TcbFB54 + 3, (byte)(M.R8(TcbFB54 + 3) | 0x80));   // C10C46 bset #7,(3)
            byte ev = (byte)(M.R8(TcbFB54 + 2) ^ M.R8(TcbFB54 + 3));
            if (ev == 0) return false;                              // dormida
            Reanudar_C16F32(ev);                                    // planificador: la reanuda en el acto
        }
    }

    /// <summary>C19162: capa con retardo D1 = (74,A3): nodo nuevo (trap #2) con $D81A (bit0 = (38,A3) bit6), $D81C,
    /// D5*4|D6, insertado en la lista delta $D8A0 ((6) = retardo hasta el siguiente; FB -> 7F00 y bit7 de (4)).</summary>
    void Sub_C19162()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19162); /* CIC00092 */
        uint a5 = A5;                                               // move.l A5,-(A7)
        Trap3();                                                    // trap #2 = C10BBC (C limpio) + asignador C10BC0
        D0 = SetW(D0, D5);
        D0 = SetW(D0, Wd(D0) << 2);
        D0 = SetW(D0, Wd(D0) | Wd(D6));
        M.W8(A5 + 4, RB(0xD81A));
        if ((M.R8(A3 + 0x38) & 0x40) != 0) M.W8(A5 + 4, (byte)(M.R8(A5 + 4) | 1));
        else M.W8(A5 + 4, (byte)(M.R8(A5 + 4) & 0xFE));
        M.W16(A5 + 2, RW(0xD81C));                                  // C1918C
        D1 = SetW(D1, Wd(D1) & 0xFF);
        if (Wd(D1) == 0xFB)
        {
            D1 = SetW(D1, 0x7F00);
            M.W8(A5 + 4, (byte)(M.R8(A5 + 4) | 0x80));
            M.W8(A5 + 4, (byte)(M.R8(A5 + 4) & 0xFE));
        }
        M.W8(A5 + 5, (byte)D0);                                     // C191AC
        A0 = 0xFFFFD8A0;
        for (;;)
        {
            uint d = M.R16(A0 + 6);                                 // C191BA sub.w (6,A0),D1
            uint r = (Wd(D1) - d) & 0xFFFF;
            bool borrow = Wd(D1) < d;
            D1 = SetW(D1, r);
            if (!borrow) { A0 = Sx16(M.R16(A0)); continue; }        // bcc C191B8
            if ((short)r < 0)                                       // bmi C191D6
            {
                M.W16(A0 + 6, (M.R16(A0 + 6) + Wd(D1)) & 0xFFFF);
                D1 = SetW(D1, (uint)-(int)Wd(D1));
                M.W16(A5 + 6, Wd(D1));
                M.W16(A5, M.R16(A0));
                M.W16(A0, A5);
            }
            else                                                    // C191C2: final de la lista ((6,A0) = FFFF)
            {
                D1 = SetW(D1, Wd(D1) + 0xFFFF);
                M.W16(A5 + 6, 0xFFFF);
                M.W16(A0 + 6, Wd(D1));
                M.W16(A0, A5);
                M.W16(A5, 0);
            }
            break;
        }
        A5 = a5;                                                    // C191E4
    }

    /// <summary>C191E8: saca la cabeza de $D8A0 ($D8A6 = su delta), restaura $D81C/$D81E/$D824 y sigue en C1921A.</summary>
    void Sub_C191E8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC191E8); /* CIC00092 */
        Gancho?.Invoke(0xC191E8);
        A5 = Sx16(RW(0xD8A0));
        WW(0xD8A6, M.R16(A5 + 6));
        WW(0xD8A0, M.R16(A5));
        D0 = SetW(D0, M.R16(A5 + 2));
        if ((short)Wd(D0) < 0)
        {
            A1 = Sx16(Wd(D0));
            WW(0xD81C, A1);
            WL(0xD81E, M.R32(A1 + 4));
            A1 += 6;
            WW(0xD824, A1);
        }
        else
        {
            WW(0xD81E, Wd(D0));                                     // C19210
            WW(0xD824, 0xD86A);
        }
        Sub_C1921A();
    }

    /// <summary>C1921A: $D81A = (4,A5) sin bit7; D5 = canal, D6 = capa; libera el nodo (trap #4); canal A2 por $D81E;
    /// C1725A; A3 = A5 + D6*0x76 (capa del instrumento).</summary>
    void Sub_C1921A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1921A); /* CIC00092 */
        WB(0xD81A, M.R8(A5 + 4) & 0x7Fu);
        D5 = M.R8(A5 + 5);
        D6 = D5;
        D5 = SetW(D5, Wd(D5) >> 2);
        D6 = SetW(D6, Wd(D6) & 3);
        Trap4();
        D0 = RB(0xD81E);
        D0 = SetW(D0, Wd(D0) + Wd(D0));
        A2 = Sx16(M.R16(0x5DAA + Sx16(Wd(D0))));
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
        Sub_C1725A();
        D0 = D6;
        D0 = (Wd(D0) * 0x76u);                                      // mulu.w #$76,D0
        A3 = A5 + Sx16(Wd(D0));
    }

    /// <summary>C172E2: capa D6 (A3) activa en $D829 -> filtro de velocidad $D81A contra (6E,A3) (nibble alto * 9/8 &amp; 7C;
    /// bit7 = sentido), volumen por tecla $D82E con la recta (58/5A/5C,A3) -> $D83E, modo $D83A = ((44,A3) &gt;&gt; 4) &amp; 3 y
    /// asignacion C1748E (modo 0) o C1753A.</summary>
    void Sub_C172E2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC172E2); /* CIC00092 */
        if ((RB(0xD829) & (1u << (int)(D6 & 7))) == 0) return;      // btst D6,$D829
        D0 = SetB(D0, M.R8(A3 + 0x6E));                             // C172EA
        bool neg = (sbyte)(byte)D0 < 0;
        D0 = SetW(D0, Wd(D0) & 0xF0);
        if (neg) D0 = SetB(D0, (uint)-(int)(byte)D0);               // C172F4 neg.b
        D1 = SetW(D1, Wd(D0));
        D1 = SetW(D1, (uint)((short)Wd(D1) >> 3));
        D0 = SetW(D0, Wd(D0) + Wd(D1));
        D0 = SetW(D0, Wd(D0) & 0x7C);
        sbyte c = (sbyte)(byte)D0, v = (sbyte)RB(0xD81A);
        if (neg ? c <= v : c > v) return;                           // C17304 ble / C1731A bgt -> rts
        D1 = RB(0xD82E);                                            // C1731C
        D3 = SetW(D3, 0x7F);
        D2 = SetB(D2, M.R8(A3 + 0x58));
        D2 = SetW(D2, (uint)(short)(sbyte)(byte)D2);                // ext.w
        byte k = (byte)D1, lo = M.R8(A3 + 0x5A), hi = M.R8(A3 + 0x5C);
        if ((short)Wd(D2) < 0)
        {
            if ((byte)D2 == 0x80)                                   // C1732E: solo dentro de [5A,5C]
            {
                if (k < lo || k > hi) return;                       // C17340 rts
            }
            else if (k > lo)                                        // C17344 (bls C1737A)
            {
                if (k >= hi) { D2 = SetB(D2, D2 + 0x7F); D3 = SetB(D3, D2); }   // C17350
                else                                                // C17358
                {
                    D2 = SetW(D2, (uint)-(int)Wd(D2));
                    D0 = 0;
                    D0 = SetB(D0, (uint)(hi - lo));
                    if ((sbyte)(byte)D0 > 0)                        // ble C173B0
                    {
                        D1 = SetB(D1, (uint)-(int)(byte)D1);
                        D1 = SetB(D1, D1 + hi);
                        Recta(D2);
                    }
                }
            }
        }
        else if (k < hi)                                            // C1737C (bcc C173B0)
        {
            if (k < lo) { D2 = SetB(D2, (uint)-(int)(byte)D2); D2 = SetW(D2, Wd(D2) + 0x7F); D3 = SetB(D3, D2); }  // C17388
            else                                                    // C17392
            {
                D0 = 0;
                D0 = SetB(D0, (uint)(hi - lo));
                if ((sbyte)(byte)D0 > 0)
                {
                    D1 = SetB(D1, D1 - lo);
                    Recta(D2);
                }
            }
        }
        WW(0xD83E, Wd(D3));                                         // C173B0
        D0 = 0;
        D0 = SetB(D0, M.R8(A3 + 0x44));
        D0 = SetB(D0, D0 & 0x30);
        D0 = SetW(D0, Wd(D0) >> 4);
        WB(0xD83A, D0);
        if ((byte)D0 != 0) throw new NoTraducido(0xC1753A, "capa con modo (44,A3) != 0 (asignacion C1753A)");
        if (RB(0xCF5C) >= 3 && Wd(A2) != 0x510E)
        {
            WB(0xD83A, 3);
            throw new NoTraducido(0xC1753A, "capa modo 3 ($CF5C >= 3, asignacion C1753A)");
        }
        Sub_C1748E();
    }

    /// <summary>swap D1; divu.w D0,D1; mulu.w D2,D1; swap D1; D3 -= D2; D3 += D1 (interpolacion de la recta de volumen).</summary>
    void Recta(uint d2)
    {
        D1 = (D1 << 16) | (D1 >> 16);
        uint q = D1 / Wd(D0);
        if (q > 0xFFFF) throw new NoTraducido(0xC17370, "divu con desborde en la recta de volumen de capa");
        D1 = ((D1 % Wd(D0)) << 16) | q;
        D1 = (D1 & 0xFFFF) * Wd(d2);
        D1 = (D1 << 16) | (D1 >> 16);
        D3 = SetW(D3, Wd(D3) - Wd(d2));
        D3 = SetW(D3, Wd(D3) + Wd(D1));
    }

    /// <summary>C1748E: voz para la capa en modo 0: lista $D850 (misma tecla/canal/capa; vacia en los ids medidos) o la
    /// primera libre de $D844; (97,A4) = (60,A3) &amp; C0; key-on de capa C17B94; (15,A4) = $D83A.</summary>
    void Sub_C1748E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1748E); /* CIC00092 */
        uint d5 = Wd(D5), d6 = Wd(D6);                              // movem.w D5-D6,-(A7)
        WW(0xD836, 0);
        D0 = SetW(D0, RW(0xD822));                                  // C17496
        D2 = 0; D7 = 0;
        A0 = 0xFFFFD850;
        A4 = A0;
        for (;;)                                                    // C174A4 (00015): voces liberadas de la misma tecla/canal/capa
        {
            A4 = Sx16(M.R16(A4));
            if (A4 == A0) break;
            if ((byte)D0 != M.R8(A4 + 4) || (byte)D5 != M.R8(A4 + 6) || (byte)D6 != M.R8(A4 + 7)) continue;
            D4 = 0;
            D4 = SetB(D4, M.R8(A5 + 0x180));
            Sub_C17936();
            if (Wd(D2) != 0)
            {
                D3 = SetW(D3, A4);
                A4 = Sx16(Wd(D2));
                D4 = SetW(D4, 0xA);
                Sub_C17936();
                D7 = SetW(D7, A4);
                A4 = Sx16(Wd(D3));
            }
            D2 = SetW(D2, A4);
        }
        A4 = Sx16(RW(0xD844));                                      // C174E0
        if (Sx16(M.R16(A4)) == A4)
        {
            if (Wd(D2) == 0)
            {
                if (!Sub_C17670())                                  // bcs C1751C: sin voz
                {
                    A4 = 0;
                    D5 = SetW(D5, d5); D6 = SetW(D6, d6);
                    D5 = Sx16(Wd(D5)); D6 = Sx16(Wd(D6));
                    return;
                }
            }
            else A4 = Sx16(Wd(D7) != 0 ? Wd(D7) : Wd(D2));          // C174F6
        }
        D0 = SetB(D0, M.R8(A3 + 0x60));                             // C17500
        D0 = SetW(D0, Wd(D0) & 0xC0);
        M.W8(A4 + 0x97, (byte)D0);
        Sub_C17B94();
        M.W8(A4 + 0x15, RB(0xD83A));
        D5 = SetW(D5, d5); D6 = SetW(D6, d6);                       // movem.w (A7)+,D5-D6 (ext.w a largo)
        D5 = Sx16(Wd(D5)); D6 = Sx16(Wd(D6));
    }
}
