namespace SoundNative;

// Secuenciador por tick (checkpoint 00014, E4 musica): reloj de piezas C12E3E (IRQ), mensaje 0x0E (C132BC) y sus handlers por
// la tabla $D098 (C14AAA / C14996 / C14A04), avance de pistas y duraciones de nota. Fuente: data/decompilacion/snd_flujo.asm;
// analisis en Checkpoints/evidencia/00014-paso-06-analisis-secuenciador.txt. Ramas no ejecutadas por MAME en los BGM medidos
// quedan como NoTraducido (las "xx" de la cobertura tras un salto tomado son prefetch del 68000, no ejecucion).
public sealed partial class Driver
{
    // ---------------- IRQ: reloj de piezas ----------------

    /// <summary>C12E3E (IRQ, si $CFE8 >= 0): por cada pieza de la lista $6DFC: (2) += (0) (tempo); cada 0x271 cuenta un pulso
    /// en (4); al llegar al limite (6) (o pasarlo) manda un mensaje 0x0E a FB3E: (4) = pulsos (o 1 si ya paso), (6) = pieza
    /// (15), (7) = resto; limpia el limite (6).</summary>
    /// <summary>00082 p4 (modelo medido, no ROM): tras 03 81, las piezas de la lista 6DFC con tempo y contadores (2)/(4)
    /// a cero (recien creadas por C12A62) quedan invisibles para C12E3E durante UsRetardoPieza.</summary>
    void MarcarPiezasNuevas()
    {
        for (uint a1 = 0x6DFC; M.R16(a1) != 0; a1 += 2)
        {
            uint a2 = Sx16(M.R16(a1));
            if (M.R16(a2) == 0 || M.R16(a2 + 2) != 0 || M.R16(a2 + 4) != 0) continue;
            PiezaVisibleDesde[a2] = M.TiempoUs + (CpuCiclos.Presupuesto && UsPresupuestoCarga >= 0 ? UsPresupuestoCarga : UsRetardoPieza);   // 00104 p9
            if (DbgR0381) Console.Error.WriteLine($"RPIEZA {M.TiempoUs} {a2 & 0xFFFF:X4} tempo {M.R16(a2):X}");
        }
    }

    void Sub_C12E3E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12E3E); /* CIC00092 */
        A1 = 0x6DFC;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12EA6); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E42, true); /* CIC00101 */
        for (;;)
        {
            if (M.R16(A1) == 0) return;
            A2 = Sx16(M.R16(A1)); A1 += 2;
            if (CpuCiclos.Presupuesto && (M.R16(A2) != 0)) CpuCiclos.Bloque(M, 0xC12E48); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R16(A2) == 0)) CpuCiclos.Bloque(M, 0xC12EA4); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R16(A2) == 0)) CpuCiclos.Bloque(M, 0xC12E48, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E42); /* CIC00101 */
            if (M.R16(A2) == 0) continue;
            if (RetardoPieza && PiezaVisibleDesde.TryGetValue(A2, out long vis))   // 00082 p4: modelo medido, ver Driver.cs
            {
                if (M.TiempoUs < vis) continue;
                PiezaVisibleDesde.Remove(A2);
            }
            D0 = SetW(D0, M.R16(A2 + 2));
            D0 = SetW(D0, D0 + M.R16(A2));
            M.W16(A2 + 2, D0);
            if (CpuCiclos.Presupuesto && (Wd(D0) >= 0x271)) CpuCiclos.Bloque(M, 0xC12E50); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) < 0x271)) CpuCiclos.Bloque(M, 0xC12EA4); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) < 0x271)) CpuCiclos.Bloque(M, 0xC12E50, true); /* CIC00101 */
            if (Wd(D0) < 0x271) continue;                   // sub.w #$271 / bcs
            D0 = SetW(D0, D0 - 0x271);
            M.W16(A2 + 2, D0);
            D2 = SetW(D2, M.R16(A2 + 4));
            D2 = SetW(D2, D2 + 1);
            D3 = SetW(D3, D2);
            if (CpuCiclos.Presupuesto && (Wd(D2) >= M.R16(A2 + 6))) CpuCiclos.Bloque(M, 0xC12E62); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) < M.R16(A2 + 6))) CpuCiclos.Bloque(M, 0xC12EA4); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) < M.R16(A2 + 6))) CpuCiclos.Bloque(M, 0xC12EA0); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D2) < M.R16(A2 + 6))) CpuCiclos.Bloque(M, 0xC12E62, true); /* CIC00101 */
            uint lim = M.R16(A2 + 6);
            if (Wd(D2) < lim) { M.W16(A2 + 4, D2); continue; }
            if (Wd(D2) == lim) D2 = 0; else D3 = 1;
            Trap3();
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12EA4); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12EA0); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E9A); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E7E); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E7C); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E76); /* CIC00101 */
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12E74); /* CIC00101 */
            M.W16(A5 + 2, 0xE);
            M.W16(A5 + 4, D3);
            M.W8(A5 + 6, M.R8(A2 + 0x15));
            M.W8(A5 + 7, (byte)D2);
            uint s1 = A1;
            A1 = 0xFFFFFB3E;
            Trap9();
            A1 = s1;
            M.W16(A2 + 6, 0);
            M.W16(A2 + 4, D2);
        }
    }

    // ---------------- tarea de mensajes: 0x0E ----------------

    /// <summary>C132BC: contexto de la pieza (6)&amp;7F (C12AB8); si (7) != 0 descuenta (4) de (4,pieza); handler de la tabla
    /// $D098 (C133B6); guarda el contexto (C12A56); junta otros 0x0E pendientes de la misma pieza en FB3E (hasta $D4A8) y los
    /// reprocesa como uno; al final (4,pieza) = 0 y (6,pieza) = $D4A8 (limite del reloj C12E3E).</summary>
    void Sub_C132BC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC132BC); /* CIC00092 */
        for (;;)
        {
            uint s5 = Wd(A5);
            D0 = 0;
            D0 = SetB(D0, M.R8(A5 + 6));
            D0 &= ~0x80u;
            Sub_C12AB8();
            A5 = Sx16(s5);
            if (M.R8(A5 + 7) != 0)
            {
                D0 = SetW(D0, M.R16(A5 + 4));
                uint r = (M.R16(A0 + 4) - Wd(D0)) & 0xFFFF;
                M.W16(A0 + 4, r);
                if ((short)r < 0) M.W16(A0 + 4, 0);
            }
            Sub_C133B6();
            Despachar0E(A0);
            Sub_C12A56();
            D0 = SetW(D0, RW(0xD40E));
            Sub_C12A46();
            D6 = 0;
            A2 = 0xFFFFFB3E;
            // C13316: barrido de la cola FB3E
            bool repetir = false;
            for (;;)
            {
                D0 = SetW(D0, M.R16(A2 + 0xE));
                if (Wd(D0) == 0) break;                     // C1339E
                A5 = Sx16(D0);
                if (Es0EDeLaPieza())
                {
                    M.W16(A2 + 0xE, M.R16(A5));
                    if (M.R16(A2 + 0xE) == 0) M.W16(A2 + 0x10, 0);
                    Sub_C1341A();
                    if (Wd(D6) != RW(0xD4A8)) { Sub_C1340A(); continue; }
                    repetir = true;
                    break;
                }
                // C13354: resto de la cola
                bool fin = false;
                for (;;)
                {
                    D0 = SetW(D0, M.R16(A5));
                    if (Wd(D0) == 0) { M.W16(A2 + 0x10, A5); fin = true; break; }   // C13382
                    A6 = Sx16(A5);
                    A5 = Sx16(D0);
                    if (!Es0EDeLaPieza()) continue;
                    M.W16(A6, M.R16(A5));
                    Sub_C1341A();
                    if (Wd(D6) == RW(0xD4A8))
                    {
                        if (M.R16(A5) == 0) M.W16(A2 + 0x10, A6);
                        repetir = true;
                        break;
                    }
                    Sub_C1340A();
                    A5 = Sx16(A6);
                }
                if (repetir) break;
                if (fin)
                {
                    if (Wd(D6) == 0) break;                 // C13386
                    throw new NoTraducido(0xC1338A, "C132BC: 0x0E pendientes juntados (D6 != 0) -> mensaje nuevo C133E4");
                }
            }
            if (repetir)
            {
                M.W16(A5 + 4, D6);                          // C1333A
                M.W8(A5 + 7, (byte)D6);
                continue;
            }
            M.W16(A0 + 4, 0);                               // C1339E
            M.W16(A0 + 6, RW(0xD4A8));
            A0 = 0xC133B4;
            return;
        }
    }

    /// <summary>C133CE: Z = mensaje A5 de tipo 0x0E de la pieza $D40F.</summary>
    bool Es0EDeLaPieza()
    {
        if (M.R16(A5 + 2) != 0xE) return false;
        D0 = SetB(D0, M.R8(A5 + 6));
        D0 &= ~0x80u;
        return (byte)D0 == RB(0xD40F);
    }

    /// <summary>C1341A: D6++ (RAREZA: si (4,A5) > 1 el original queda en un bucle de nop sin salida).</summary>
    void Sub_C1341A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1341A); /* CIC00092 */
        if (M.R16(A5 + 4) > 1) throw new NoTraducido(0xC13422, "C1341A: (4,A5) > 1 -> bucle de nop sin salida en el original");
        D6 = SetW(D6, D6 + 1);
    }

    /// <summary>C1340A: devuelve el nodo A5 a la lista libre $136 (como trap #4, usando A1).</summary>
    void Sub_C1340A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1340A); /* CIC00092 */
        A1 = Sx16(RW(0x136));
        WW(0x136, A5);
        M.W16(A5, A1);
        WB(0x14D, RB(0x14D) - 1);
    }

    /// <summary>C133B6: A0 = C10000 + word de la tabla ($D098) en el desplazamiento = tipo del mensaje (2,A5).</summary>
    void Sub_C133B6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC133B6); /* CIC00092 */
        A0 = RL(0xD098);
        D0 = 0;
        D0 = SetW(D0, M.R16(A5 + 2));
        D0 = SetW(D0, M.R16(A0 + Sx16(D0)));
        D0 += 0xC10000;
        A0 = D0;
    }

    void Despachar0E(uint h)
    {
        switch (h)
        {
            case 0xC14AAA: Sub_C14AAA(); break;
            case 0xC14996: Sub_C14996(); break;
            case 0xC14A04: Sub_C14A04(); break;
            default: throw new NoTraducido(h, "handler 0x0E de la tabla $D098");
        }
    }

    /// <summary>C12A56: guarda el contexto del secuenciador en la pieza $D40E (desde +8, cola de C12A6A en C12A7A).</summary>
    void Sub_C12A56()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12A56); /* CIC00092 */
        dCtx++;                                                     // 00065 diag FB3E
        D0 = SetW(D0, RW(0xD40E));
        Sub_C12A46();
        A0 += 8;
        Sub_C12A7A();
    }

    // ---------------- handlers 0x0E ----------------

    /// <summary>C14A94: $D4A6 = pulsos (4,A5); $D4CE -= pulsos (piso 0); libera el mensaje (trap #4).</summary>
    void Sub_C14A94()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14A94); /* CIC00092 */
        D0 = SetW(D0, M.R16(A5 + 4));
        WW(0xD4A6, D0);
        uint r = (RW(0xD4CE) - Wd(D0)) & 0xFFFF;
        WW(0xD4CE, r);
        if ((short)r < 0) WW(0xD4CE, 0);
        Trap4();
    }

    /// <summary>C14AAA (estado 347E): C14A94, C14B5A (duraciones), C14C4C (lista $D448) y C14AB4.</summary>
    void Sub_C14AAA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14AAA); /* CIC00092 */
        Sub_C14A94();
        Sub_C14B5A();
        Sub_C14C4C();
        if (RW(0xD448) == 0) WW(0xD524, 0);                // C14AB4
    }

    /// <summary>C14996 (estado 34A2): C14A94 y cuerpo comun C149BA.</summary>
    void Sub_C14996()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14996); /* CIC00092 */
        Sub_C14A94();
        if (RB(0xD4BA) != 0) throw new NoTraducido(0xC149A0, "C14996: $D4BA != 0 (limite $D466)");
        Cuerpo_C149BA();
    }

    /// <summary>C14A04 (estado 3532): C14A94; con $D463 bit2 -> C148EC (estado $D098 = $D09C y cuerpo C149BA).</summary>
    void Sub_C14A04()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14A04); /* CIC00092 */
        Sub_C14A94();
        if ((RB(0xD463) & 0x04) == 0) throw new NoTraducido(0xC14A12, "C14A04: $D463 bit2 = 0 (cuenta previa $D0CE)");
        A6 = 0xFFFFD3F8;                                    // C148EC
        WB(0xD463, RB(0xD463) & ~0x04);
        Sub_C156E8();
        WL(0xD098, RL(0xD09C));
        if (RW(0xD09A) == 0x34C6) throw new NoTraducido(0xC14908, "C148EC: estado 34C6");
        if (Sub_C0F9BA()) throw new NoTraducido(0xC1491A, "C148EC: $D508 != 0");
        if ((RB(0xD462) & 0x10) != 0) throw new NoTraducido(0xC1492C, "C148EC: $D462 bit4 (C14C44)");
        Cuerpo_C149BA();
    }

    /// <summary>C149BA: pistas y duraciones (C14AC0), C137F8, $D4A8 = min(espera, $D0E2, $D0CC) (C14B48), posicion C14CB8.</summary>
    void Cuerpo_C149BA()
    {
        Sub_C14AC0();
        Sub_C137F8();
        D0 = SetW(D0, RW(0xD0E2));
        Sub_C14B48();
        Sub_C14CB8();
        D0 = SetW(D0, RW(0xD0CC));
        Sub_C14B48();
        if (RB(0xD4BA) != 0) throw new NoTraducido(0xC149DE, "C149BA: $D4BA != 0 (limite $D466)");
    }

    /// <summary>C14AC0: C14B5A; $D4A8 = $D490; recorre las pistas $D0F4 (C14B0A a cada una; la cabecera de grupo (2) bit7
    /// se atiende al cerrar el grupo y, si tenia (2) bit5 y no bit3, re-lee sus eventos con C13F66).</summary>
    void Sub_C14AC0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14AC0); /* CIC00092 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC14AC4); /* CIC00101 */
        Sub_C14B5A();
        uint s = Wd(RW(0xD0F4));                            // move.w $D0F4,-(A7)
        WW(0xD4A8, RW(0xD490));
        for (;;)
        {
            A6 = Sx16(s);                                   // C14B00
            D0 = SetW(D0, A6);
            if (CpuCiclos.Presupuesto && (Wd(D0) == 0)) { CpuCiclos.Bloque(M, 0xC14B00); CpuCiclos.Bloque(M, 0xC14B06); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) != 0)) CpuCiclos.Bloque(M, 0xC14B00, true); /* CIC00101 */
            if (Wd(D0) == 0) return;
            for (;;)                                        // C14AD2
            {
                A6 = Sx16(M.R16(A6));
                if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0 && A6 == 0)) CpuCiclos.Bloque(M, 0xC14ADE); /* CIC00101 */
                if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0 && A6 != 0)) { CpuCiclos.Bloque(M, 0xC14ADE, true); CpuCiclos.Bloque(M, 0xC14AD0, true); } /* CIC00101 */
                if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0)) CpuCiclos.Bloque(M, 0xC14AD2); /* CIC00101 */
                if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) != 0)) CpuCiclos.Bloque(M, 0xC14AD2, true); /* CIC00101 */
                if ((M.R8(A6 + 2) & 0x80) != 0) break;      // RAREZA: mira (2,A6) antes de A6 == 0
                if (A6 == 0) break;
                Sub_C14B0A();
            }
            D0 = SetW(D0, A6);                              // C14AE4
            A6 = Sx16(s);
            s = Wd(D0);
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC14AE4); /* CIC00101 */
            Sub_C14B0A();
            byte f = M.R8(A6 + 2);
            if (CpuCiclos.Presupuesto && ((f & 0x20) != 0 && (f & 0x08) == 0)) { CpuCiclos.Bloque(M, 0xC14AF4); CpuCiclos.Bloque(M, 0xC14AFC); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((f & 0x20) != 0 && (f & 0x08) != 0)) CpuCiclos.Bloque(M, 0xC14AF4, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((f & 0x20) != 0)) CpuCiclos.Bloque(M, 0xC14AEC); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((f & 0x20) == 0)) CpuCiclos.Bloque(M, 0xC14AEC, true); /* CIC00101 */
            M.W8(A6 + 2, (byte)(f & ~0x20));
            if ((f & 0x20) != 0 && (M.R8(A6 + 2) & 0x08) == 0) Sub_C13F66();
        }
    }

    /// <summary>C14B0A: $D4BD = (2,A6) bit3; si la pista no esta parada ((2) bit5): (4) -= pulsos; a 0 -> C14046 (eventos);
    /// D0 = min((4), $D490) -> C14B48.</summary>
    void Sub_C14B0A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14B0A); /* CIC00092 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC14B1C); CpuCiclos.Bloque(M, 0xC14B2C); CpuCiclos.Bloque(M, 0xC14B2E); CpuCiclos.Bloque(M, 0xC14B34); CpuCiclos.Bloque(M, 0xC14B36); CpuCiclos.Bloque(M, 0xC14B44); } /* CIC00101 */
        dPista++;                                                   // 00065 diag FB3E
        WB(0xD4BD, (M.R8(A6 + 2) & 0x08) != 0 ? 0xFF : 0);
        if ((M.R8(A6 + 2) & 0x20) != 0) return;
        D0 = SetW(D0, RW(0xD4A6));
        uint r = (M.R16(A6 + 4) - Wd(D0)) & 0xFFFF;
        M.W16(A6 + 4, r);
        if (r == 0)
        {
            uint s6 = Wd(A6);
            Sub_C14046();
            A6 = Sx16(s6);
        }
        D0 = SetW(D0, M.R16(A6 + 4));
        if (Wd(D0) > RW(0xD490)) D0 = SetW(D0, RW(0xD490));
        Sub_C14B48();
    }

    /// <summary>C14B48: D0 (minimo 1) &lt; $D4A8 -> $D4A8 = D0.</summary>
    void Sub_C14B48()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14B48); /* CIC00092 */
        if (Wd(D0) == 0) D0 = SetW(D0, 1);
        if (Wd(D0) < RW(0xD4A8)) WW(0xD4A8, D0);
    }

    /// <summary>C14B5A: si $D490 != FFFF: $D490 -= pulsos; a 0: $D490 = $D48E, $D48E = FFFF y C14B9E baja las duraciones de
    /// las notas sonando (las vencidas -> nota OFF); despues $D490 = nuevo minimo $D48E.</summary>
    void Sub_C14B5A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14B5A); /* CIC00092 */
        if (RW(0xD490) == 0xFFFF) return;
        D0 = SetW(D0, RW(0xD4A6));
        uint r = (RW(0xD490) - Wd(D0)) & 0xFFFF;
        WW(0xD490, r);
        if (r != 0) return;
        WW(0xD490, RW(0xD48E));
        WW(0xD48E, 0xFFFF);
        D0 = SetW(D0, 0x2700);                              // SR = 2700
        WB(0xD4BD, 0);
        Sub_C14B9E();
        if (RB(0xD4FC) != 0)
        {
            WB(0xD4BD, RB(0xD4BD) | 0x80);                  // tas
            Sub_C14B9E();
        }
        WW(0xD490, RW(0xD48E));
        D0 = SetW(D0, 0);                                   // SR = 0
    }

    /// <summary>C14B9E: C14BB8 en cada pista de $D0F4 sin (2) bit7.</summary>
    void Sub_C14B9E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14B9E); /* CIC00092 */
        A6 = Sx16(RW(0xD0F4));
        do
        {
            if ((M.R8(A6 + 2) & 0x80) == 0) Sub_C14BB8();
            A6 = Sx16(M.R16(A6));
        } while (A6 != 0);
    }

    /// <summary>C14BB8: notas de la voz de la pista A6 (lista (24,voz)): (2,nodo) -= $D490; vencida (o (2) negativo) ->
    /// desengancha y C141CE (nota OFF); si no, $D48E = min.</summary>
    void Sub_C14BB8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14BB8); /* CIC00092 */
        dVozNota++;                                                 // 00065 diag FB3E
        uint s1 = Wd(D1);
        Sub_C14094();
        A4 = Sx16(A1);
        A2 = A4 + 0x24;
        A5 = Sx16(M.R16(A2));
        while (A5 != 0)
        {
            D7 = SetW(D7, M.R16(A5));
            D0 = SetW(D0, M.R16(A5 + 2));
            bool off = (short)Wd(D0) < 0;
            if (!off)
            {
                if (Wd(D0) < RW(0xD490)) throw new NoTraducido(0xC14BDC, "C14BB8: duracion < $D490 (trap #0 error C1)");
                D0 = SetW(D0, D0 - RW(0xD490));
                M.W16(A5 + 2, D0);
                off = Wd(D0) == 0;
            }
            if (off)
            {
                M.W16(A2, D7);                              // C14BEC
                uint s7 = D7, s2 = A2, s4 = A4, s5 = A5;
                Sub_C141CE();
                D7 = s7; A2 = s2; A4 = s4; A5 = s5;
            }
            else
            {
                if (Wd(D0) < RW(0xD48E)) WW(0xD48E, D0);
                A2 = A5;
            }
            A5 = Sx16(D7);                                  // C14C0A
        }
        D1 = SetW(D1, s1);
    }

    /// <summary>C14C4C: lista $D448 (vacia en los BGM medidos).</summary>
    void Sub_C14C4C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14C4C); /* CIC00092 */
        A4 = 0xFFFFD448;
        A5 = Sx16(RW(0xD448));
        if (A5 != 0) throw new NoTraducido(0xC14C5A, "C14C4C: lista $D448 no vacia");
    }

    /// <summary>C137F8: cuenta $D0E2 (recarga $D0D8) y $D0E4 (recarga $D0DA); con $D464 = 1/2 manda mensaje C a FB54.</summary>
    void Sub_C137F8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC137F8); /* CIC00092 */
        D0 = SetW(D0, RW(0xD4A6));
        uint r = (RW(0xD0E2) - Wd(D0)) & 0xFFFF;
        WW(0xD0E2, r);
        if ((short)r > 0) return;
        WW(0xD0E2, RW(0xD0D8));
        D2 = 0;
        r = (RW(0xD0E4) - 1u) & 0xFFFF;
        WW(0xD0E4, r);
        if ((short)r <= 0) { WW(0xD0E4, RW(0xD0DA)); D2 |= 1; }
        bool ir = RB(0xD464) == 2
            ? (RW(0xD09A) == 0x34C6 && (RB(0xD462) & 1) == 0) || RW(0xD09A) == 0x3532
            : RB(0xD464) == 1;
        if (ir) throw new NoTraducido(0xC13842, $"C137F8: $D464 = {RB(0xD464)} estado {RW(0xD09A):X4} (mensaje C a FB54)");
    }

    // ---------------- evento E9: fin de pista ----------------

    /// <summary>C1460A (evento E9, tabla C14082 +E): fin de la pista A6. Cabecera de grupo ((2) bit7): suelta sus notas (C13DB0),
    /// si la cancion no repite (C158F0 Z) C146BA, y reposiciona el grupo (C13EE2 desde $D0F4). Despues (2) bit5 = parada y
    /// $D463 bits 0 (fin del bucle de eventos) y 6 (no guardar posicion).</summary>
    void Sub_C1460A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1460A); /* CIC00092 */
        dFin++;                                                     // 00065 diag FB3E
        if (Wd(A6) == RW(0xD0F6)) throw new NoTraducido(0xC1466C, "C1460A: fin de la pista extra $D0F6");
        if ((M.R8(A6 + 2) & 0x80) == 0)
        {
            if ((M.R8(A6 + 2) & 0x10) != 0) throw new NoTraducido(0xC14644, "C1460A: pista con (2) bit4");
        }
        else
        {
            D0 = 0;
            D0 = SetB(D0, M.R8(A6 + 3));
            Sub_C13DB0();
            if (!Sub_C158F0()) Sub_C146BA();
            D7 = SetW(D7, A6);                              // C1462E
            A6 = Sx16(RW(0xD0F4));
            Sub_C13EE2();
            A6 = Sx16(D7);
        }
        M.W8(A6 + 2, (byte)(M.R8(A6 + 2) | 0x20));          // C14658
        WB(0xD463, RB(0xD463) | 0x01);
        WB(0xD463, RB(0xD463) | 0x40);
    }

    /// <summary>C13DB0: $D4BD = 0 y C13DB4 (soltar las notas de todas las pistas).</summary>
    void Sub_C13DB0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13DB0); /* CIC00092 */
        WB(0xD4BD, 0);
        Sub_C13DB4();
    }

    /// <summary>C146BA: fin de cancion sin repeticion: si no hay contexto $CFE3 y $D0F0 &lt; 0: $D463 bit0 y C14718 (mensaje 0x16
    /// orden 3 sub 1 procesado en el acto: C13AF8). A6 se preserva.</summary>
    void Sub_C146BA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC146BA); /* CIC00092 */
        dFin++;                                                     // 00065 diag FB3E
        uint s6 = A6;
        if (RW(0xD09A) == 0x34C6) throw new NoTraducido(0xC146C4, "C146BA: estado 34C6");
        if (RB(0xCFE3) == 0 && (short)RW(0xD0F0) < 0)
        {
            WB(0xD463, RB(0xD463) | 0x01);
            Trap3();                                        // C14718
            M.W16(A5 + 2, 0x16);
            M.W8(A5 + 4, 3);
            M.W8(A5 + 6, 1);
            Sub_C13AF8();
        }
        A6 = s6;
    }

    /// <summary>C13AF8: fin de la cancion: C13FB4, libera el mensaje (C13E6A), $D0F0 = FFFF (C155BA), $D07E = pieza, C14AB4,
    /// C13C44 y C156E8.</summary>
    void Sub_C13AF8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13AF8); /* CIC00092 */
        Sub_C13FB4();
        Sub_C13E6A();
        WW(0xD0F0, 0xFFFF);                                 // C155BA
        WB(0xD4B8, RB(0xD4B8) | 0x80);                      // C156E2 tas
        WB(0xD463, RB(0xD463) | 0x10);                      // C156EE
        WW(0xD07E, RW(0xD40E));
        if (RW(0xD448) == 0) WW(0xD524, 0);                // C14AB4
        Sub_C13C44();
        Sub_C156E8();
    }

    /// <summary>C13FB4: $D462 bit0 = 0; estado de parada segun $D098: 347E/34EA quedan; 3532 -> 34EA si $D09E = 350E, si no
    /// 347E; 34A2 -> 347E; otro -> 34EA (con C156E8 si cambia); $D4CE = 0.</summary>
    void Sub_C13FB4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13FB4); /* CIC00092 */
        WB(0xD462, RB(0xD462) & ~0x01);
        D0 = RL(0xD098);
        uint w = Wd(D0);
        if (w != 0x347E && w != 0x34EA)
        {
            bool a347E = w == 0x3532 ? RW(0xD09E) != 0x350E : w == 0x34A2;
            D0 = SetW(D0, a347E ? 0x347Eu : 0x34EAu);
            Sub_C156E8();
        }
        WW(0xD09A, D0);
        WW(0xD4CE, 0);
    }

    // ---------------- evento D9: cambio de programa ----------------

    /// <summary>C144DC (evento D9, tabla C14082 +6): C144E2; despues C140D0 (C140AC espera + C15360).</summary>
    void Sub_C144DC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC144DC); /* CIC00092 */
        Sub_C144E2();
        Sub_C140AC();
        Sub_C15360();
    }

    /// <summary>C144E2: programa (15,A4) de la pista A6: (33,voz) = bit7 | programa; bits $CFB8/$CFBC de la pista; C1440C
    /// (marca de posicion) y C0ED7E con D3 = programa, D2 = canal (A,A6) | 80. Nada si la pista tiene (2) bit6.</summary>
    void Sub_C144E2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC144E2); /* CIC00092 */
        uint s7 = D7;
        D3 = 0x10;
        if (Sub_C1442E()) { D7 = s7; return; }
        D0 = SetB(D0, M.R8(A4 + 0x15));
        M.W8(A1 + 0x33, (byte)(M.R8(A1 + 0x33) & 0x80));
        M.W8(A1 + 0x33, (byte)(M.R8(A1 + 0x33) | (byte)D0));
        uint p0 = Wd(D0);                                  // move.w D0,-(A7)
        uint m1 = D1, m7 = D7;
        D4 = RL(0xCFB8);
        D0 = RL(0xCFBC);
        if (RB(0xD4BD) != 0) D7 = SetW(D7, D7 + 0xF);
        D7 += 1;
        D4 = SetB(D4, (D4 & (1u << (int)(D7 & 31))) != 0 ? 0xFFu : 0);
        bool z = (D0 & (1u << (int)(D7 & 31))) == 0;
        D1 = m1; D7 = m7;
        if (!z) Sub_C1454E();
        D2 = 0;                                             // C14522
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC144EA); CpuCiclos.Bloque(M, 0xC144EC); CpuCiclos.Bloque(M, 0xC14512); CpuCiclos.Bloque(M, 0xC14522); CpuCiclos.Bloque(M, 0xC14536); CpuCiclos.Bloque(M, 0xC1453E); CpuCiclos.Bloque(M, 0xC1454A); } /* CIC00101 */
        D2 = SetB(D2, M.R8(A6 + 3));
        D3 = SetW(D3, p0);
        WB(0xD4B9, RB(0xD4B9) | 0x80);                      // (tst.b D4 muerto: bset pisa Z)
        Sub_C1440C();
        if (RB(0xD4BD) != 0) D2 = SetW(D2, D2 + 8);         // RAREZA: suma muerta (D2.b se pisa abajo)
        D2 = SetB(D2, M.R8(A6 + 0xA));
        D2 |= 0x80;
        Sub_C0ED7E();
        D7 = s7;
    }

    /// <summary>C1454E: si la pista D1 (+F con $D4BD) tiene bit en $CFBC: trap #2 (= trap #3 con C = 0: nodo), $D4B9 bit6, C1440C,
    /// mensaje 0x10 ((6) = programa (33,A1) &amp; 7F, (4) = pista (+8 con $D4BD)) a $FB96 con trap #12 (= trap #4: se libera sin
    /// usar, como en C141CE). D0/D1/D4/A0/A1 se preservan; A5 queda en el nodo.</summary>
    void Sub_C1454E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1454E); /* CIC00092 */
        uint s0 = D0, s1 = D1, s4 = D4, sa0 = A0, sa1 = A1;
        D0 = RL(0xCFBC);                                    // C143BC
        uint b = D1;
        if (RB(0xD4BD) != 0) b = SetW(b, b + 0xF);
        if ((D0 & (1u << (int)(b & 31))) != 0)
        {
            Trap3();                                        // trap #2 (C10BBC: andi #FFFE,(A7) + trap #3)
            WB(0xD4B9, RB(0xD4B9) | 0x40);
            Sub_C1440C();
            M.W16(A5 + 2, 0x10);
            D4 = SetB(D4, M.R8(A1 + 0x33));
            D4 = SetB(D4, D4 & 0x7F);
            M.W8(A5 + 6, (byte)D4);                         // C143F6
            uint d1 = D1;
            if (RB(0xD4BD) != 0) d1 += 8;
            M.W8(A5 + 4, (byte)d1);
            A1 = 0xFFFFFB96;
            Eventos.Add(new Evento("liberado", A1 & 0xFFFF, A5 & 0xFFFF, Hex(A5, 8)));
            Trap4();                                        // trap #12
        }
        D0 = s0; D1 = s1; D4 = s4; A0 = sa0; A1 = sa1;
    }

    /// <summary>C1442E: D1 = pista (3,A6), C14094 (A1 = voz), D7 = D1 - 1; true = (2,A6) bit6 (bne del llamador).</summary>
    bool Sub_C1442E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1442E); /* CIC00092 */
        D1 = 0;
        D1 = SetB(D1, M.R8(A6 + 3));
        Sub_C14094();
        D7 = SetW(D7, D1);
        D7 = SetW(D7, D7 - 1);
        return (M.R8(A6 + 2) & 0x40) != 0;
    }

    /// <summary>C1440C: si la posicion (C149F8) avanzo mas de 0x18 desde $D0D4: $D0D4 = posicion y C156E8. D0/D1 se preservan.</summary>
    void Sub_C1440C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1440C); /* CIC00092 */
        uint s0 = D0, s1 = D1;
        D0 = 0;                                             // C149F8
        D0 = SetW(D0, RW(0xD4A6));
        D0 += RL(0xD0D0);
        D1 = D0 - RL(0xD0D4);
        if (Wd(D1) > 0x18) { WL(0xD0D4, D0); Sub_C156E8(); }
        D0 = s0; D1 = s1;
    }

    // ---------------- evento B0..D8: control de voz (00015) ----------------

    /// <summary>C142CA (evento B0..D8, tabla C14082 +4): C142D0; despues C140D0 (C140AC espera + C15360).</summary>
    void Sub_C142CA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC142CA); /* CIC00092 */
        Sub_C142D0();
        Sub_C140AC();
        Sub_C15360();
    }

    /// <summary>C142D0: nada si (2,A6) bit6. (14,A4) *= 2; C14308 (D1 pista, D3 control*2, D4 valor, D5 = D1 - 1);
    /// D3 = 12 -> $D4B9 bit5 + C1440C; D3 = 10 -> $D4B9 bit2 + C1440C; C14330.</summary>
    void Sub_C142D0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC142D0); /* CIC00092 */
        if ((M.R8(A6 + 2) & 0x40) != 0) return;
        D0 = SetB(D0, M.R8(A4 + 0x14));
        D0 = SetB(D0, D0 + D0);
        M.W8(A4 + 0x14, (byte)D0);
        D1 = 0; D3 = D1; D4 = D3;                                   // C14308
        D1 = SetB(D1, M.R8(A6 + 3));
        D3 = SetB(D3, M.R8(A4 + 0x14));
        D4 = SetB(D4, M.R8(A4 + 0x15));
        D5 = SetW(D5, D1);
        D5 = SetW(D5, D5 - 1);
        if (Wd(D3) == 0x12) { WB(0xD4B9, RB(0xD4B9) | 0x20); Sub_C1440C(); }
        if (Wd(D3) == 0x10) { WB(0xD4B9, RB(0xD4B9) | 0x04); Sub_C1440C(); }
        Sub_C14330();
    }

    /// <summary>C14320 (desde C13CD0 C13D46/C13E00): A4 = $D44A; D3 = 12: D4 += 40 (C14330 lo resta al guardar); C14330.</summary>
    void Sub_C14320()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14320); /* CIC00092 */
        A4 = 0xFFFFD44A;
        if (Wd(D3) == 0x12) D4 = SetB(D4, D4 + 0x40);
        Sub_C14330();
    }

    /// <summary>C14330: A1 = voz de la pista D1 (C14094); parametro (A+D3,A1) = D4 (D3 = 12: D4 - 40). Con $D4FC != 0 y $D4BD = 0:
    /// (6,A1).l bit D3/2 = (parametro != defecto C13556, C13CA4). (31,A1) = 4: $54C6+A+D3 = D4. D3 = C (y $D50E = 0): mensaje tipo A
    /// a $FB54 (trap #9). Bit de la pista en $CFBC: mensaje a $FB96 por trap #12 (= trap #4: se libera sin usar).</summary>
    void Sub_C14330()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14330); /* CIC00092 */
        Sub_C14094();
        if (Wd(D3) == 0x12)
        {
            D4 = SetB(D4, D4 - 0x40);
            M.W8(A1 + 0xA + Sx16(D3), (byte)D4);
            D4 = SetB(D4, D4 + 0x40);
        }
        else M.W8(A1 + 0xA + Sx16(D3), (byte)D4);
        if (RB(0xD4FC) != 0 && RB(0xD4BD) == 0)
        {
            uint s4 = Wd(D4);                                       // move.w D4,-(A7)
            A0 = 0xC13556;
            D0 = M.R32(A1 + 6);
            D2 = SetW(D2, Wd(D3) >> 1);
            bool igual = Sub_C13CA4();
            uint bit = 1u << (int)(D2 & 31);
            D0 = igual ? D0 & ~bit : D0 | bit;
            M.W32(A1 + 6, D0);
            D4 = SetW(D4, s4);
        }
        if (M.R8(A1 + 0x31) == 4)
        {
            A0 = 0x510E + 0x3B8;
            M.W8(A0 + 0xA + Sx16(D3), (byte)D4);
        }
        if ((byte)D3 == 0x0C && RB(0xD50E) == 0)
        {
            Trap3();
            Sub_C143D6();
            M.W8(A5 + 4, M.R8(A6 + 0xA));
            A1 = 0xFFFFFB54;
            Trap9();
        }
        if (Sub_C143BC())
        {
            Trap3();                                                // trap #2 (= trap #3 con C = 0)
            Sub_C143D6();
            A1 = 0xFFFFFB96;
            Eventos.Add(new Evento("liberado", A1 & 0xFFFF, A5 & 0xFFFF, Hex(A5, 8)));
            Trap4();                                                // trap #12
        }
    }

    /// <summary>C143BC: D0 = $CFBC.l; true = bit D1 (+F con $D4BD) puesto. D1 se preserva.</summary>
    bool Sub_C143BC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC143BC); /* CIC00092 */
        D0 = RL(0xCFBC);
        uint b = D1;
        if (RB(0xD4BD) != 0) b = SetW(b, b + 0xF);
        return (D0 & (1u << (int)(b & 31))) != 0;
    }

    /// <summary>C143D6: (2,A5) = 8 si D3 = 14, si no A con (5,A5) = D3; (7,A5) = bit D5; C143F6: (6,A5) = D4, (4,A5) = D1 (+8 con $D4BD).</summary>
    void Sub_C143D6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC143D6); /* CIC00092 */
        if ((byte)D3 == 0x14) M.W16(A5 + 2, 8);
        else { M.W16(A5 + 2, 0xA); M.W8(A5 + 5, (byte)D3); }
        M.W8(A5 + 7, 0);
        M.W8(A5 + 7, (byte)(1 << (int)(D5 & 7)));
        M.W8(A5 + 6, (byte)D4);
        uint d1 = D1;
        if (RB(0xD4BD) != 0) d1 += 8;
        M.W8(A5 + 4, (byte)d1);
    }

    /// <summary>C0EE2A (00124): programa D3 en canal 0 (sistema). D3 &lt; 7B: $D726 = D3. D3 &gt;= 7C: modo D3-7C en
    /// $D727/$D728 (salvo $D727 = 4; modos 2/3 con carry de C118FA/C11910 salen). Luego C0BE3E, C11DCE (D1 = 0),
    /// C0D2FC (D0 = 1), C11CEA ($5E58) y C0EE8E.</summary>
    void Sub_C0EE2A()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0EE2A); /* 00124 */
        if (RB(0xD5F4) != 0x14) throw new NoTraducido(0xC0EE36, "C0EE2A: $D5F4 != 14 (C0B880)");
        byte r = (byte)((byte)D3 - (byte)D4);
        D3 = SetB(D3, r);
        if ((sbyte)r < 0)
        {
            D3 = SetB(D3, D3 + D4);                                 // C0EE70
            WB(0xD726, D3);
        }
        else
        {
            D3 = SetW(D3, Wd(D3) - 1);
            if ((short)Wd(D3) >= 0 && RB(0xD727) != 4)
            {
                if ((byte)D3 == 2 && Sub_C118FA()) return;           // bcs C0EEA0
                if ((byte)D3 == 3 && Sub_C11910()) return;
                WB(0xD727, D3);
                WB(0xD728, D3);
            }
        }
        Sub_C0BE3E();                                               // C0EE76
        D1 = 0;
        Sub_C11DCE();
        D0 = 1;
        Sub_C0D2FC();
        D0 = SetW(D0, RW(0x5E58));
        Sub_C11CEA();
        if ((byte)D7 != 0) return;                                  // C0EE8E
        if (Wd(A4) == RW(0xD73C)) throw new NoTraducido(0xC0EE98, "C0EE2A: A4 == $D73C (C0C578)");
    }

    /// <summary>C0ED7E (firmware): cambio de programa D3 (bit7 = flag) en el canal D2 (bit7 = flag). Programas 64..7A: nada.
    /// &gt;= 7B: banco (5E1C+canal) = D3 - 7C. &lt; 64: instrumento D3 | (banco&amp;3)&lt;&lt;14 via C11DCE con $D8E6 = 0 y bit del
    /// canal en $D740 a 0.</summary>
    void Sub_C0ED7E()
    {
        D4 = 0x7B;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0EDBE); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0EDB4, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC0ED7E); CpuCiclos.Bloque(M, 0xC0ED96); CpuCiclos.Bloque(M, 0xC0ED9C); CpuCiclos.Bloque(M, 0xC0EDA6); } /* CIC00101 */
        bool f3 = (D3 & 0x80) != 0; D3 &= ~0x80u;
        D7 = SetB(D7, f3 ? 0xFFu : 0);
        D0 = D3;
        D7 = (D7 >> 16) | (D7 << 16);
        bool f2 = (D2 & 0x80) != 0; D2 &= ~0x80u;
        D7 = SetB(D7, f2 ? 0xFFu : 0);
        if ((sbyte)(byte)D0 >= 0x64 && (sbyte)(byte)D0 < 0x7B) return;
        D6 = RL(0xD740);
        if ((byte)D2 == 0) { Sub_C0EE2A(); return; }
        A0 = 0x5E1C + Sx16(D2);
        D1 = SetW(D1, D2);
        byte r = (byte)((byte)D3 - (byte)D4);
        D3 = SetB(D3, r);
        if ((sbyte)r >= 0)
        {
            if (r == 0) D6 |= 1u << (int)(D2 & 31);         // RAREZA: bset sobre D6 local sin guardar
            D3 = SetB(D3, D3 - 1);
            M.W8(A0, (byte)D3);
            return;
        }
        D3 = SetB(D3, D3 + D4);                             // C0EDC6
        bool estaba = (D6 & (1u << (int)(D2 & 31))) != 0;  // C0EDC8
        D6 &= ~(1u << (int)(D2 & 31));
        WL(0xD740, D6);
        D2 = SetW(D2, (uint)M.R8(A0) << 8);
        D2 = SetW(D2, D2 << 6);
        D0 = SetW(D0, D0 | Wd(D2));
        if ((byte)D7 != 0) M.W8(A0, 0);
        D7 = (D7 >> 16) | (D7 << 16);
        uint p1 = Wd(D1), p8 = RB(0xD8E6), p0 = Wd(D0);
        D3 = SetW(D3, D0);
        D0 = SetW(D0, 0x2700);                              // SR = 2700
        D0 = SetW(D0, D3);
        WB(0xD8E6, 0);
        Sub_C11DCE();
        if ((byte)D7 != 0) throw new NoTraducido(0xC0EE00, "C0ED7E: programa con bit7 (C122BE)");
        D7 = (D7 >> 16) | (D7 << 16);
        D0 = SetW(D0, 0);                                   // SR = 0
        D0 = SetW(D0, p0);
        WB(0xD8E6, p8);
        D1 = SetW(D1, p1);
        if (estaba) throw new NoTraducido(0xC0EE1C, "C0ED7E: canal con bit en $D740 (C12004)");
        if ((byte)D7 != 0) return;                          // C0EE8E
        if (Wd(A4) == RW(0xD73C)) throw new NoTraducido(0xC0EE98, "C0ED7E: A4 == $D73C (C0C578)");
    }

    /// <summary>C12B9E (00017 paso 6): pieza encadenada b = D0. Si existe, descuenta (27,b); al llegar a 0 guarda el contexto
    /// de $D40E (C12A56), toca b|80 (C12CE6: tas $6E1A + C12CEA) y restaura (C12AB8) o para (C12C30) segun $6E18.</summary>
    void Sub_C12B9E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12B9E); /* CIC00092 */
        if (Sub_C12CA2()) return;
        Sub_C12A46();
        byte c = (byte)(M.R8(A0 + 0x27) - 1);
        M.W8(A0 + 0x27, c);
        if (c != 0) { WB(0xCFE3, 1); return; }
        WL(0x6E14, M.R32(A0 + 0x20));
        WB(0x6E1B, M.R8(A0 + 0x25));
        uint pD40E = RW(0xD40E), pD5 = Wd(D5);
        Sub_C12A56();
        D0 = SetW(D0, pD5 | 0x80);
        WB(0x6E1A, RB(0x6E1A) | 0x80);                      // C12CE6 tas $6E1A
        Sub_C12CEA();
        D0 = SetW(D0, pD40E);
        if (RW(0x6E18) != 0) Sub_C12C30(); else Sub_C12AB8();
    }

    /// <summary>C14CB8: volumen (C153DC), posicion $D0D0 += pulsos, pulso $D0CC / compas $D0CA, fin de seccion.</summary>
    void Sub_C14CB8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14CB8); /* CIC00092 */
        Sub_C153DC();
        D0 = 0;
        D0 = SetW(D0, RW(0xD4A6));
        WL(0xD0D0, RL(0xD0D0) + D0);
        WW(0xD0B4, RW(0xD0B4) + Wd(D0));
        uint r = (RW(0xD0CC) - Wd(D0)) & 0xFFFF;
        WW(0xD0CC, r);
        if (r == 0)
        {
            WW(0xD0B4, 0);
            if (RW(0xFB14) != 0x202) WB(0xD463, RB(0xD463) | 0x10);   // C156EE
            WW(0xD0B2, RW(0xD0B2) + 1);
            Sub_C13942();
            WW(0xD0CC, D1);
        }
        D0 = SetW(D0, RW(0xD4A6));                          // C14CEC
        r = (RW(0xD0CA) - Wd(D0)) & 0xFFFF;
        WW(0xD0CA, r);
        if (r != 0) return;
        WW(0xD0B2, 0);
        WW(0xD0B0, RW(0xD0B0) + 1);
        WB(0xD462, RB(0xD462) & ~0x04);
        WB(0xD463, RB(0xD463) | 0x10);                      // C156EE
        D0 = SetW(D0, RW(0xD0BA));
        if (Wd(D0) == RW(0xD0B0))
        {
            WW(0xD0B0, 0);
            D0 = SetW(D0, RW(0xD40E));
            Sub_C12A46();
            D0 = SetB(D0, M.R8(A0 + 0x24));
            if ((byte)D0 != 0) { Sub_C12B9E(); Sub_C13DB0(); }     // C14D28 (00017 paso 7)
            if (Sub_C158F0()) throw new NoTraducido(0xC14D36, "C14CB8: fin de seccion con cabecera bit0 (repeticion $D0A4)");
            WL(0xD0D0, 0);                                  // C14D8C
            D0 = SetW(D0, RW(0xD0F0));
            if ((short)Wd(D0) >= 0) throw new NoTraducido(0xC14D96, "C14CB8: fin de seccion con $D0F0 >= 0 (C14DC8/C155E8)");
        }
        Sub_C13942();                                       // C14DA4
        WW(0xD0CA, D0);
        WW(0xD0CC, D1);
        if (RW(0xD0B0) == 0x3E7 && RW(0xD09A) == 0x34C6) throw new NoTraducido(0xC14DC0, "C14CB8: jmp ($D442)");
    }
}
