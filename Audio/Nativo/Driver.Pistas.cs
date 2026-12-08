namespace SoundNative;

// Play (C12CE0/C12CE6), asignacion de voces a canales (C127C2..C12968, C11CEA, C11EDC), interprete de eventos iniciales de
// pista (C13E7C..C1475A) y mensaje 0x16 al secuenciador (C15D6C -> C13A66). Checkpoint 00006 (E2b), paso 6.
// Fuente: data/decompilacion/snd_flujo.asm; analisis en Checkpoints/evidencia/00006-paso-03-analisis-play.txt.
public sealed partial class Driver
{
    // ---------------- handlers 80/81 ----------------

    /// <summary>80 b (C12F20): stop b (C12F1A) y play con $6E1A = 0 (C12CE0: clr.b $6E1A ; bra C12CEA).</summary>
    void Cmd80_C12F20()
    {
        Cmd82_C12F1A();
        WB(0x6E1A, 0);
        Sub_C12CEA();
    }

    /// <summary>81 b (C12F26): stop b y play con $6E1A bit7 (C12CE6: tas $6E1A).</summary>
    void Cmd81_C12F26()
    {
        Cmd82_C12F1A();
        WB(0x6E1A, RB(0x6E1A) | 0x80);
        Sub_C12CEA();
    }

    /// <summary>C12CEA: play de b y encadenadas (corrutina). bit7 de b = arrancar en la seccion marcada (C12BEA).</summary>
    void Sub_C12CEA() => Sub_C12DE6(() =>
    {
        WW(0x6E18, 0);
        bool bit7 = (D0 & 0x80) != 0;
        D0 &= ~0x80u;
        if (bit7 && !Sub_C12CA2())
        {
            Sub_C12A46();
            if (M.R8(A0 + 0x26) == 0) WL(0x6E14, 0x7FFF0000);
        C12D0E:
            M.W8(A0 + 0x26, (byte)(M.R8(A0 + 0x26) + 1));
        C12D12:
            D0 = SetW(D0, D5);
            if (!Sub_C12BEA())
            {
                if (Wd(D6) != 0) goto C12D0E;
                WB(0x6E18, 0xFF);                       // st $6e18.w
                throw new NoTraducido(0xC12D28, "C12CEA: seccion inexistente -> bra C12C30 con b|80 (stop anidado)");
            }
            if (Wd(D2) == 0x64)
            {
                M.W8(A0 + 0x26, (byte)(M.R8(A0 + 0x26) + 1));
                goto C12D12;
            }
            M.W8(A0 + 0x27, (byte)D2);
            if (Sub_C12E1E()) return;                   // ya activa: rts
            WW(0x6E18, D5);
        }
        // C12D48
        D1 = SetW(D1, D0);
        if (Sub_C158AE()) return;
        uint s0 = Wd(D0);
        WW(0xD0F4, 0);
        Sub_C155E8();
        WW(0xD09A, 0x347E);
        Trap3();
        M.W16(A5 + 2, 0x16);
        M.W8(A5 + 4, 1);
        M.W16(A5 + 6, 0);
        Sub_C15D6C();
        D0 = SetW(D0, s0);
        Sub_C12A46();
        M.W8(A0 + 0x24, RB(0x6E19));
        uint sa0 = Wd(A0);
        if (RB(0x6E1A) == 0) WW(0xD524, 0);
        if (RW(0x6E18) != 0)
        {
            M.W32(A0 + 0x20, RL(0x6E14));
            D1 = SetB(D1, RB(0x6E1B));
            if ((byte)D1 != 0)
            {
                M.W8(A0 + 0x25, (byte)D1);
                WB(0xD0E7, D1);
                if (RW(0xD524) != 0) WB(0xD525, D1);
            }
            Sub_C12A6A();
        }
        else
        {
            M.W8(A0 + 0x25, 0);
            M.W32(A0 + 0x20, 0x7FFF0000);               // C12A62 (cae en C12A6A)
            Sub_C12A6A();
        }
        A0 = Sx16(sa0);
        D0 = SetW(D0, 0x2700);                          // SR = 2700
        A1 = 0xFFFF6DFC;
        for (;;) { uint w = M.R16(A1); A1 += 2; if (w == 0) break; }
        if (A1 < 0xFFFF6E14) { A1 -= 2; M.W16(A1, A0); }
        D0 = SetW(D0, 0);                               // SR = 0
    }, 0xC12CEE);

    /// <summary>C12A6A: guarda el contexto del secuenciador en la pieza A0 (A0 avanza 0x1E).</summary>
    void Sub_C12A6A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12A6A); /* CIC00092 */
        void W(uint v) { M.W16(A0, v); A0 += 2; }
        W(RW(0xD524)); W(RW(0x13A)); W(RW(0x150)); W(RW(0x152));
        Sub_C12A7A();
    }

    /// <summary>C12A7A: cola de C12A6A (tambien de C12A56): estado, posicion, pistas, flags, pieza y esperas desde A0.</summary>
    void Sub_C12A7A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12A7A); /* CIC00092 */
        void W(uint v) { M.W16(A0, v); A0 += 2; }
        W(RW(0xD09A)); W(RW(0xD09E)); W(RW(0xD0A4));
        M.W32(A0, RL(0xD0D0)); A0 += 4;
        W(RW(0xD0F4));
        M.W8(A0, RB(0xD463)); A0++;
        D1 = SetB(D1, 0);
        D0 = SetB(D0, RB(0xCFE3));
        if ((byte)D0 != 0) D1 |= 0x80;
        D0 = SetB(D0, RB(0xD40F));
        D1 = SetB(D1, D1 | D0);
        M.W8(A0, (byte)D1); A0++;
        W(RW(0xD48E)); W(RW(0xD490)); W(RW(0xD4A8)); W(RW(0xD0E6));
    }

    // ---------------- asignacion de voces a canales ----------------

    /// <summary>C127C2: A0 = datos de canales de la cabecera (+20): asigna voces libres a los canales 1..8 ($D936), copia sus
    /// 14 bytes de parametros, mapa de canales en ($CF8E) y mascaras (C11CEA). D0-D4/D7/A1-A2/A5 se preservan.</summary>
    void Sub_C127C2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC127C2); /* CIC00092 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC127D8); CpuCiclos.Bloque(M, 0xC127E0); CpuCiclos.Bloque(M, 0xC127EA); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127F0); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FA); CpuCiclos.Bloque(M, 0xC127FE); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12800); CpuCiclos.Bloque(M, 0xC12804); CpuCiclos.Bloque(M, 0xC1280E); CpuCiclos.Bloque(M, 0xC12818); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC1281A); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC12826); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282A); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC1282E); CpuCiclos.Bloque(M, 0xC12834); CpuCiclos.Bloque(M, 0xC12838); CpuCiclos.Bloque(M, 0xC12848); CpuCiclos.Bloque(M, 0xC1284C); CpuCiclos.Bloque(M, 0xC12852); } /* CIC00101 */
        WB(0xD935, 0);
        if (RB(0xD4FC) != 0) { if (RB(0xD8E6) == 0) WB(0xD935, RB(0xD935) | 0x80); }
        else WB(0xD935, (short)RW(0xD0F0) >= 0 ? 0xFF : 0);   // spl
        uint s0 = D0, s1 = D1, s2 = D2, s3 = D3, s4 = D4, s7 = D7, sa1 = A1, sa2 = A2, sa5 = A5;
        D7 = 0xFFFFFFFF;
        Sub_C128A8();
        M.W32(A2, 0);
        byte flag = 0;
        D1 = 7;
        do
        {
            D0 = SetB(D0, M.R8(A0)); A0++;
            if ((byte)D0 > 8) D0 = 0;
            M.W8(A2, (byte)D0); A2++;
            if ((byte)D0 != 0) flag = 0xFF;
            D1 = SetW(D1, D1 - 1);
        } while (Wd(D1) != 0xFFFF);
        D0 = SetB(D0, flag);
        if (flag == 0) M.W8(A2 - 8, 1);
        WL(0xCFD0, 0);
        if (RB(0xD935) == 0)
        {
            D1 = 8;
            do
            {
                uint t1 = D1;
                A2 = 0xFFFFD936;
                D1 = SetB(D1, M.R8(A2 - 1 + Sx16(D1)));
                if ((byte)D1 != 0) { Sub_C11C1A(); Sub_C12858(); }
                D1 = t1;
                D1 = SetW(D1, D1 - 1);
            } while (Wd(D1) != 0);
        }
        Sub_C123AE();
        D0 = SetW(D0, RW(0x5E58));
        if (RB(0xD935) != 0) { WB(0xD8FA, 0xFF); Sub_C11CEA(); }  // C11CE6: st $d8fa y cae en C11CEA
        else { Sub_C11CEA(); WW(0xCF54, RW(0xD48A)); }
        D0 = s0; D1 = s1; D2 = s2; D3 = s3; D4 = s4; D7 = s7; A1 = sa1; A2 = sa2; A5 = sa5;
    }

    /// <summary>C12858: valores iniciales de la voz A1 desde sus parametros de canal (+2A..+30).</summary>
    void Sub_C12858()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12858); /* CIC00092 */
        M.W8(A1 + 0x20, M.R8(A1 + 0x2C));
        M.W8(A1 + 0x1A, M.R8(A1 + 0x2E));
        M.W8(A1 + 0x1C, M.R8(A1 + 0x2F));
        M.W8(A1 + 0x26, M.R8(A1 + 0x2D));
        M.W8(A1 + 0x33, M.R8(A1 + 0x30));
        M.W16(A1 + 4, M.R16(A1 + 0x2A));
    }

    /// <summary>C1287E: copia 11 bytes de la cabecera (+0x78 desde A0) a $C860 (bytes pares). A0 se preserva.</summary>
    void Sub_C1287E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1287E); /* CIC00092 */
        uint sa0 = A0;
        if ((short)RW(0xD0F0) < 0 && RB(0xD4F9) != 0 && RB(0xD935) != 0) { A0 = sa0; return; }
        A0 += 0x78;
        A2 = 0xFFFFC860;
        D0 = 0x14;
        D0 = SetW(D0, Wd(D0) >> 1);
        Sub_C1294A();
        A0 = sa0;
    }

    /// <summary>C1294A: D0.w+1 bytes entre (A0)+ y A2 (paso 2); D7 &lt; 0: A0 -&gt; A2, si no A2 -&gt; A0. A0/D3 se preservan.</summary>
    void Sub_C1294A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1294A); /* CIC00092 */
        uint sa0 = A0, s3 = Wd(D3);
        D3 = SetW(D3, 0);
        do
        {
            if ((short)Wd(D7) < 0) M.W8(A2, M.R8(A0));
            else M.W8(A0, M.R8(A2));
            A0++;
            A2 += 2;
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0xFFFF);
        D3 = SetW(D3, s3);
        A0 = sa0;
    }

    /// <summary>C128A8: para los canales 1..8 (A0 = 14 bytes por canal): busca una voz libre ((4) == FFFF, de 0x5D4E hacia
    /// abajo) y la asigna ($D936[c] = indice) con C12968. Deja A2 = ($CF8E).</summary>
    void Sub_C128A8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC128A8); /* CIC00092 */
        Sub_C1287E();
        D1 = 1;
        WB(0xD934, 8);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC128AA); /* CIC00101 */
        do
        {
            if ((short)Wd(D7) >= 0)
                throw new NoTraducido(0xC128F6, "C128A8: D7 >= 0 (copia inversa voz -> cabecera)");
            uint sa2 = A2;
            if (CpuCiclos.Presupuesto && (M.R16(A0) == 0xFFFF)) CpuCiclos.Bloque(M, 0xC128B6, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R16(A0) == 0xFFFF)) CpuCiclos.Bloque(M, 0xC128B2); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R16(A0) != 0xFFFF)) CpuCiclos.Bloque(M, 0xC128CA); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R16(A0) != 0xFFFF)) { CpuCiclos.Bloque(M, 0xC128B2); CpuCiclos.Bloque(M, 0xC128B6); } /* CIC00101 */
            A2 = 0xFFFFD936;
            M.W8(A2 - 1 + Sx16(D1), 0);
            bool z;
            if (M.R16(A0) == 0xFFFF) z = true;
            else
            {
                D0 = 0x38;
                A1 = 0xFFFF5D86;
                for (;;)
                {
                    A1 -= 0x38;
                    if (CpuCiclos.Presupuesto && (M.R16(A1 + 4) != 0xFFFF && Wd(D0) == 1)) CpuCiclos.Bloque(M, 0xC128DC); /* CIC00101 */
                    if (CpuCiclos.Presupuesto && (M.R16(A1 + 4) != 0xFFFF && Wd(D0) != 1)) CpuCiclos.Bloque(M, 0xC128DC, true); /* CIC00101 */
                    if (CpuCiclos.Presupuesto && (M.R16(A1 + 4) != 0xFFFF)) CpuCiclos.Bloque(M, 0xC128D0); /* CIC00101 */
                    if (CpuCiclos.Presupuesto && (M.R16(A1 + 4) == 0xFFFF)) CpuCiclos.Bloque(M, 0xC128D0, true); /* CIC00101 */
                    if (M.R16(A1 + 4) == 0xFFFF) break;
                    D0 = SetW(D0, D0 - 1);
                    if (Wd(D0) == 0) break;
                }
                M.W8(A2 - 1 + Sx16(D1), (byte)D0);
                if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC128E0); /* CIC00101 */
                z = (byte)D0 == 0;
            }
            A2 = sa2;
            if (CpuCiclos.Presupuesto && (!z && RB(0xD935) == 0)) { CpuCiclos.Bloque(M, 0xC12902); CpuCiclos.Bloque(M, 0xC12908); CpuCiclos.Bloque(M, 0xC12910); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (!z && RB(0xD935) != 0)) CpuCiclos.Bloque(M, 0xC12902, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (!z)) { CpuCiclos.Bloque(M, 0xC128E4); CpuCiclos.Bloque(M, 0xC128EA); CpuCiclos.Bloque(M, 0xC128F2); CpuCiclos.Bloque(M, 0xC128FE); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && (z)) CpuCiclos.Bloque(M, 0xC128E4, true); /* CIC00101 */
            if (!z)
            {
                uint t1 = D1;
                D1 = D0;
                Sub_C12968();
                D1 = t1;
                if ((short)Wd(D7) < 0 && RB(0xD935) == 0)
                {
                    uint u1 = D1, ua1 = A1;
                    Sub_C12372();
                    D1 = u1; A1 = ua1;
                }
            }
            A0 += 0xE;
            if (CpuCiclos.Presupuesto && ((byte)(D1 + 1) > RB(0xD934))) CpuCiclos.Bloque(M, 0xC12914); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((byte)(D1 + 1) <= RB(0xD934))) CpuCiclos.Bloque(M, 0xC12914, true); /* CIC00101 */
            D1 = SetW(D1, D1 + 1);
        } while ((byte)D1 <= RB(0xD934));
        A2 = Sx16(RW(0xCF8E));
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC12922); CpuCiclos.Bloque(M, 0xC12936); } /* CIC00101 */
        if (RB(0xD935) != 0 && (short)RW(0xD0F0) < 0) A2 = 0xFFFFCF9A;
    }

    /// <summary>C12968: voz D1 (A1) toma el instrumento (0,A0) (C11DD8), copia 14 bytes de canal a +2A..+37 (conserva +33) y
    /// recalcula mascaras (C12240).</summary>
    void Sub_C12968()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12968); /* CIC00092 */
        uint sa0 = A0;
        if ((short)Wd(D7) >= 0) M.W16(A1 + 0x2A, M.R16(A1 + 4));
        else
        {
            D0 = M.R16(A0);
            if (Wd(D0) == 0xFFFF) { A0 = sa0; return; }
            if (RB(0xD935) != 0)
                throw new NoTraducido(0xC12992, "C12968: $D935 != 0 (cambio de voz con notas: C141CE)");
            M.W16(A1 + 0x2A, D0);
            Sub_C11DD8();
        }
        A0 = sa0;
        byte b33 = M.R8(A1 + 0x33);
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC12970); CpuCiclos.Bloque(M, 0xC1297C); CpuCiclos.Bloque(M, 0xC129CE); CpuCiclos.Bloque(M, 0xC129D8); CpuCiclos.Bloque(M, 0xC129DC); CpuCiclos.Bloque(M, 0xC129E4); CpuCiclos.Bloque(M, 0xC129F4); } /* CIC00101 */
        A2 = A1 + 0x2A;
        D0 = 0xD;
        Sub_C12938();
        M.W8(A1 + 0x33, b33);
        Sub_C12240();
    }

    /// <summary>C12938: copia D0.w+1 bytes de A0 a A2 (D7 &gt;= 0: de A2 a A0). A0 se preserva.</summary>
    void Sub_C12938()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12938); /* CIC00092 */
        uint sa0 = A0;
        if ((short)Wd(D7) >= 0) (A0, A2) = (A2, A0);
        do
        {
            M.W8(A2, M.R8(A0)); A0++; A2++;
            if (CpuCiclos.Presupuesto && (Wd(D0) == 0)) CpuCiclos.Bloque(M, 0xC12940); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) != 0)) CpuCiclos.Bloque(M, 0xC12940, true); /* CIC00101 */
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0xFFFF);
        A0 = sa0;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12946); /* CIC00101 */
    }

    /// <summary>C11CEA: D0 = $5E58 pedido. Recalcula mascaras de los canales $5E58.. (C12240), C11E04 y, si $D8FA == 0,
    /// compacta el mapa de canales (C11EDC). D1-D6/A2-A6 se preservan.</summary>
    void Sub_C11CEA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11CEA); /* CIC00092 */
        uint s1 = D1, s2 = D2, s3 = D3, s4 = D4, s5 = D5, s6 = D6, sa2 = A2, sa3 = A3, sa4 = A4, sa5 = A5, sa6 = A6;
        uint top = (RW(0x5E58) ^ Wd(D0)) & 0xFFFF;
        if (top != 0) throw new NoTraducido(0xC11CF8, "C11CEA: cambio de $5E58 (C122F6)");
        Sub_C11CB6();
        D0 = 0;
        D1 = SetW(D1, RW(0x5E58));
        if (Wd(D1) != 0) D0 = SetW(D0, 7);
        do
        {
            if (top != 0) Sub_C11DB0();
            Sub_C12240();
            D1 = SetW(D1, D1 + 1);
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0xFFFF);
        Sub_C11E04();
        WB(0xD8F8, 0);
        if (RB(0xD8FA) != 0)
        {
            D1 = SetW(D1, RW(0xD48A));
            Sub_C11C0E();
            WB(0xD8FA, M.R16(A1 + 4) != 0xFFFF ? 0xFF : 0);
            if (RB(0xD5F4) == 0x15) WB(0xD8FA, 0);
        }
        if (RB(0xD8FA) == 0) Sub_C11EDC();
        WB(0xD8FA, 0);
        D1 = s1; D2 = s2; D3 = s3; D4 = s4; D5 = s5; D6 = s6; A2 = sa2; A3 = sa3; A4 = sa4; A5 = sa5; A6 = sa6;
    }

    /// <summary>C11E04: A4 = $CF86 ; D4/D5 = mascaras ; D3 = 0 ; A3 = ($CF8A) (mapa de canales).</summary>
    void Sub_C11E04()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11E04); /* CIC00092 */
        A4 = 0xFFFFCF86;
        D4 = SetW(D4, M.R16(A4));
        D5 = SetW(D5, M.R16(A4 + 2));
        D3 = 0;
        A3 = Sx16(RW(0xCF8A));
    }

    /// <summary>C11EDC: limpia $D8E8..$D8F7, mascaras de canales activos en $CF86/$CF88, compacta el mapa A3 (9 bytes),
    /// $D48A = primer canal, copia $510E+A..+18 a la voz $5E56 y $D722.</summary>
    void Sub_C11EDC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11EDC); /* CIC00092 */
        uint s1 = Wd(D1);
        D4 = 1; D5 = 0;
        A0 = 0xFFFFD8F8;
        do { A0 -= 4; M.W32(A0, 0); } while (A0 != 0xFFFFD8E8);
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC11EE6); CpuCiclos.Bloque(M, 0xC11EEE); } /* CIC00101 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC11EE6, true); CpuCiclos.Bloque(M, 0xC11EE6, true); CpuCiclos.Bloque(M, 0xC11EE6, true); } /* CIC00101 */
        D1 = 0; D3 = 0;
        do
        {
            D1 = SetB(D1, M.R8(A3 + Sx16(D3)));
            if (CpuCiclos.Presupuesto && (Wd(D3) + 1 > 8)) CpuCiclos.Bloque(M, 0xC11F00); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D3) + 1 <= 8)) CpuCiclos.Bloque(M, 0xC11F00, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((byte)D1 != 0)) { CpuCiclos.Bloque(M, 0xC11EF2); CpuCiclos.Bloque(M, 0xC11EF8); CpuCiclos.Bloque(M, 0xC11EFC); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((byte)D1 == 0)) CpuCiclos.Bloque(M, 0xC11EF2, true); /* CIC00101 */
            if ((byte)D1 != 0) { Sub_C11C0E(); Sub_C11F94(); }
            D3 = SetW(D3, D3 + 1);
        } while (Wd(D3) <= 8);
        uint s2 = D2;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC11F08); /* CIC00101 */
        D2 = RL(0xCFD0);
        A0 = Sx16(A3);
        D0 = 0;
        do
        {
            if (M.R8(A3 + Sx16(D0)) != 0)
            {
                D1 = SetB(D1, M.R8(A3 + Sx16(D0)));
                M.W8(A0, (byte)D1); A0++;
                uint bit = 1u << (int)(D1 & 31);
                bool estaba = (D2 & bit) != 0;
                D2 &= ~bit;
                if (estaba) throw new NoTraducido(0xC11F22, "C11EDC: canal pendiente en $CFD0 (C12372/C0ED46)");
            }
            D0 = SetW(D0, D0 + 1);
            if (CpuCiclos.Presupuesto && (Wd(D0) > 8)) CpuCiclos.Bloque(M, 0xC11F2E); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) <= 8)) CpuCiclos.Bloque(M, 0xC11F2E, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R8(A3 + Sx16(Wd(D0) - 1)) == 0)) CpuCiclos.Bloque(M, 0xC11F12, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (M.R8(A3 + Sx16(Wd(D0) - 1)) != 0)) { CpuCiclos.Bloque(M, 0xC11F12); CpuCiclos.Bloque(M, 0xC11F18); } /* CIC00101 */
        } while (Wd(D0) <= 8);
        A1 = Sx16(A0);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC11F36); /* CIC00101 */
        WL(0xCFD0, D2);
        D2 = s2;
        A1 -= Sx16(A3);
        D0 = SetW(D0, A1);
        D0 = SetW(D0, D0 - 8);
        D0 = SetW(D0, 0u - Wd(D0));
        do
        {
            M.W8(A0 + Sx16(D0), 0);
            if (CpuCiclos.Presupuesto && (Wd(D0) == 0)) CpuCiclos.Bloque(M, 0xC11F46); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (Wd(D0) != 0)) CpuCiclos.Bloque(M, 0xC11F46, true); /* CIC00101 */
            D0 = SetW(D0, D0 - 1);
        } while (Wd(D0) != 0xFFFF);
        M.W16(A4, D4);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC11F66, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC11F4E); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F66); CpuCiclos.Bloque(M, 0xC11F6C); CpuCiclos.Bloque(M, 0xC11F76); CpuCiclos.Bloque(M, 0xC11F90); } /* CIC00101 */
        M.W16(A4 + 2, D5);
        D1 = M.R8(A3);
        WW(0xD48A, D1);
        A1 = Sx16(RW(0x5E56));
        A0 = 0xFFFF510E;
        D0 = 0x18;
        while (Wd(D0) >= 0xA)
        {
            M.W16(A1 + Sx16(D0), M.R16(A0 + Sx16(D0)));
            D0 = SetW(D0, D0 - 2);
        }
        WL(0xD722, M.R32(A1));
        byte d0b = (byte)(M.R16(A1 + 2) == 0xC876 ? 0xFF : 0);   // cmpi.w #-$378a ; seq D0
        D0 = SetB(D0, d0b);
        byte t = (byte)(RB(0xD78A) != 0 ? 0xFF : 0);
        if ((t ^ d0b) != 0) throw new NoTraducido(0xC0F386, "C11EDC: instrumento de la voz $5E56 vs $D78A (C0F386)");
        D1 = SetW(D1, s1);
    }

    /// <summary>C11F94: con $D8F8 == 0: D4 |= bit canal ; D5 = bit canal si D3 != 0, si no lo limpia.</summary>
    void Sub_C11F94()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11F94); /* CIC00092 */
        if (RB(0xD8F8) != 0) throw new NoTraducido(0xC11F9A, "C11F94: $D8F8 != 0 (chequeo de voces C11050/C1103E)");
        uint bit = 1u << (int)(D1 & 31);
        D4 |= bit;
        D5 &= ~bit;
        if ((byte)D3 != 0) D5 |= bit;
    }

    // ---------------- posicion inicial de las pistas (eventos) ----------------

    /// <summary>C13E7C: $D512 = 0 ; C13E86 (punteros de pista al inicio) ; C13F66 (eventos del tiempo 0).</summary>
    void Sub_C13E7C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13E7C); /* CIC00092 */
        WL(0xD512, 0);
        Sub_C13E86();
        Sub_C13F66();
    }

    void Sub_C13E86()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13E86); /* CIC00092 */
        WB(0xD4BA, 0);
        WL(0xD0D0, 0);
        if (RW(0xD0F6) != 0) throw new NoTraducido(0xC13E94, "C13E86: pista extra $D0F6");
        D0 = SetW(D0, RW(0xD0F4));                      // C13EDA
        if (Wd(D0) == 0) return;
        A6 = Sx16(D0);
        Sub_C13EE2();
    }

    /// <summary>C13EE2: punteros de las pistas desde A6 hasta la siguiente cabecera de grupo ((2) bit7): (6) = inicio, (4) = 1,
    /// (2) bit5 = 0 (tambien desde C14634, fin de pista E9).</summary>
    void Sub_C13EE2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13EE2); /* CIC00092 */
        D1 = M.R8(A6 + 3);                              // C13EE2
        Sub_C158AE();
        D3 = D1;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC13EEC); /* CIC00101 */
        for (;;)
        {
            if ((M.R8(A6 + 2) & 0x10) != 0) throw new NoTraducido(0xC13EF6, "C13EE2: pista con (2) bit4");
            D0 = 0;
            if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC13F38); CpuCiclos.Bloque(M, 0xC13F3E); CpuCiclos.Bloque(M, 0xC13F40); CpuCiclos.Bloque(M, 0xC13F46); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0)) { CpuCiclos.Bloque(M, 0xC13F2A); CpuCiclos.Bloque(M, 0xC13F34); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0)) CpuCiclos.Bloque(M, 0xC13EEE, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) != 0)) { CpuCiclos.Bloque(M, 0xC13EEE, true); CpuCiclos.Bloque(M, 0xC13F2A, true); } /* CIC00101 */
            if ((M.R8(A6 + 2) & 0x80) == 0) D0 = SetB(D0, M.R8(A6 + 3));
            D1 = D3;
            Sub_C1589C();
            D1 += D0;
            D1 += 4;
            M.W32(A6 + 6, D1);
            M.W8(A6 + 2, (byte)(M.R8(A6 + 2) & ~0x20));
            M.W16(A6 + 4, 1);
            A6 = Sx16(M.R16(A6));                       // C13F52
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0 && A6 != 0)) CpuCiclos.Bloque(M, 0xC13F5E, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0 && A6 == 0)) CpuCiclos.Bloque(M, 0xC13F5E); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) == 0)) CpuCiclos.Bloque(M, 0xC13F52); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) != 0 || A6 == 0)) CpuCiclos.Bloque(M, 0xC13F64); /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((M.R8(A6 + 2) & 0x80) != 0)) CpuCiclos.Bloque(M, 0xC13F52, true); /* CIC00101 */
            if ((M.R8(A6 + 2) & 0x80) != 0) return;     // RAREZA: btst antes de mirar A6 == 0
            if (A6 == 0) return;
        }
    }

    void Sub_C13F66()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13F66); /* CIC00092 */
        A6 = Sx16(RW(0xD0F4));
        D0 = 0;
        bool z = true;
        for (;;)
        {
            if (!z) return;
            if (A6 == 0) return;
            Sub_C14046();
            if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC13F6C); CpuCiclos.Bloque(M, 0xC13F6E); CpuCiclos.Bloque(M, 0xC13F74); } /* CIC00101 */
            D0 = SetW(D0, M.R16(A6));
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC13F78); /* CIC00101 */
            if (Wd(D0) == 0) return;
            A6 = Sx16(D0);
            if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC13F7E); CpuCiclos.Bloque(M, 0xC13F94); } /* CIC00101 */
            D0 = SetB(D0, (uint)(M.R8(A6 + 2) & 0x18));
            if ((byte)D0 == 0x18 && M.R16(A6) == 0) return;
            z = (M.R8(A6 + 2) & 0x80) == 0;
        }
    }

    /// <summary>C14046: interpreta los eventos de la pista A6 desde su posicion (C14730, tabla C14082) y guarda la nueva.</summary>
    void Sub_C14046()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14046); /* CIC00092 */
        dEvento++;                                                  // 00065 diag FB3E
        WB(0xD463, RB(0xD463) & 0xBF);
        if ((M.R8(A6 + 2) & 0x20) != 0) return;
        A0 = RL(0xD404);
        D0 = M.R32(A6 + 6);
        A0 += D0;
        A1 = 0xC14082;
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC14054); /* CIC00101 */
        Sub_C14730();
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC1406A); /* CIC00101 */
        if ((RB(0xD463) & 0x40) != 0) return;
        D0 = RL(0xD404);
        D0 = 0u - D0;
        A0 += D0;
        M.W32(A6 + 6, A0);
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC14072); CpuCiclos.Bloque(M, 0xC14080); } /* CIC00101 */
    }

    void Sub_C14730()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14730); /* CIC00092 */
        A4 = 0xFFFFD44A;
        M.W32(A4 + 4, A0);
        M.W32(A4, A1);
        WB(0xD463, RB(0xD463) & ~0x01);
        do
        {
            A0 = M.R32(A4 + 4);
            Sub_C1475A();
            if (CpuCiclos.Presupuesto && ((RB(0xD463) & 0x01) != 0)) { CpuCiclos.Bloque(M, 0xC14742); CpuCiclos.Bloque(M, 0xC14748); } /* CIC00101 */
            if (CpuCiclos.Presupuesto && ((RB(0xD463) & 0x01) == 0)) { CpuCiclos.Bloque(M, 0xC14742, true); CpuCiclos.Bloque(M, 0xC14748, true); } /* CIC00101 */
            A4 = 0xFFFFD44A;
        } while ((RB(0xD463) & 0x01) == 0);
        A0 = M.R32(A4 + 4);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC14754); /* CIC00101 */
    }

    /// <summary>C1475A: decodifica un evento (salta words positivas hasta la marca negativa) y salta a su rutina en la tabla
    /// (A1) con D2 = indice en bytes. Traducidos: E6 (espera -&gt; C140AC), E7, E8, E9 y fin (C14858).</summary>
    void Sub_C1475A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1475A); /* CIC00092 */
        WB(0xD4BE, 0);
        do { D0 = SetW(D0, M.R16(A0)); A0 += 2; } while ((short)Wd(D0) >= 0);
        M.W16(A4 + 0xA, D0);
        if (CpuCiclos.Presupuesto && ((byte)Wd(D0) < 0x58)) CpuCiclos.Bloque(M, 0xC14762); /* CIC00101 */
        if (CpuCiclos.Presupuesto && ((byte)Wd(D0) >= 0x58)) CpuCiclos.Bloque(M, 0xC14762, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC1475E); /* CIC00101 */
        A2 = A4 + 0xC;
        A1 = M.R32(A4);
        M.W16(A4 + 8, 0);
        D0 = SetW(D0, D0 & 0xFF);
        byte b = (byte)D0;
        if (CpuCiclos.Presupuesto && (b == 0xE6)) CpuCiclos.Bloque(M, 0xC1480E); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xDD)) { CpuCiclos.Bloque(M, 0xC14804); CpuCiclos.Bloque(M, 0xC1480A); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xDD)) { CpuCiclos.Bloque(M, 0xC14784, true); CpuCiclos.Bloque(M, 0xC14794, true); CpuCiclos.Bloque(M, 0xC147A4, true); CpuCiclos.Bloque(M, 0xC147B4, true); CpuCiclos.Bloque(M, 0xC147C0, true); CpuCiclos.Bloque(M, 0xC147D2, true); CpuCiclos.Bloque(M, 0xC147DA, true); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xDA && b < 0xDD)) { CpuCiclos.Bloque(M, 0xC147C0); CpuCiclos.Bloque(M, 0xC14878); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xDA && b < 0xDD)) { CpuCiclos.Bloque(M, 0xC14784, true); CpuCiclos.Bloque(M, 0xC14794, true); CpuCiclos.Bloque(M, 0xC147A4, true); CpuCiclos.Bloque(M, 0xC147B4, true); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b == 0xD9)) { CpuCiclos.Bloque(M, 0xC147B4); CpuCiclos.Bloque(M, 0xC147BA); CpuCiclos.Bloque(M, 0xC14878); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b == 0xD9)) { CpuCiclos.Bloque(M, 0xC14784, true); CpuCiclos.Bloque(M, 0xC14794, true); CpuCiclos.Bloque(M, 0xC147A4, true); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xB0 && b < 0xD9)) { CpuCiclos.Bloque(M, 0xC14794); CpuCiclos.Bloque(M, 0xC1479A); CpuCiclos.Bloque(M, 0xC14874); CpuCiclos.Bloque(M, 0xC14878); } /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0xB0 && b < 0xD9)) CpuCiclos.Bloque(M, 0xC14784, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b >= 0x58 && b < 0xB0)) CpuCiclos.Bloque(M, 0xC14784); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b < 0x58)) { CpuCiclos.Bloque(M, 0xC1477C); CpuCiclos.Bloque(M, 0xC14780); } /* CIC00101 */
        if (b < 0xDD)                                   // 00014: notas y controles (C14776..C147DE)
        {
            if (b < 0x58) { Sub_C148B2(); goto C14884; }
            if (b == 0xDC) throw new NoTraducido(0xC147E0, "C1475A: evento DC (nota indirecta)");
            if (b < 0xB0) { D2 = 2; D0 = SetB(D0, D0 - 0x58); }
            else if (b < 0xD9) { D2 = 4; D0 = SetB(D0, D0 - 0xB0); }       // (la rama C147A4 < C8 es inalcanzable)
            else if (b < 0xDA) { D2 = 6; goto C14878; }
            else { WB(0xD4BE, 3); D2 = 0x10; goto C14878; }                 // DA, DB (C147C6)
            M.W8(A4 + 0x14, (byte)D0);                  // C14874
        C14878:
            D1 = SetW(D1, M.R16(A0)); A0 += 2;
            M.W16(A2, D1); A2 += 2;
            D1 = SetW(D1, D1 & 0x7F);
            M.W8(A4 + 0x15, (byte)D1);
        C14884:
            D0 = SetW(D0, M.R16(A4 + 0xA));
            D0 = SetW(D0, Wd(D0) >> 8);
            D0 = SetW(D0, D0 & 0x7F);
            M.W16(A4 + 8, D0);
            goto C14892;
        }
        if (b < 0xE6 || b > 0xE9)
        {
            if (A1 == 0xC16A5E) { WB(0xD463, RB(0xD463) | 0x01); return; }   // C14858
            do { D0 = SetW(D0, M.R16(A0)); A0 += 2; } while ((short)Wd(D0) >= 0);
            A0 -= 2;
            M.W32(A4 + 4, A0);
            return;
        }
        if (b == 0xE6)
        {
            D2 = 8;
            D1 = SetW(D1, M.R16(A0)); A0 += 2;
            M.W16(A2, D1); A2 += 2;
            D0 = SetW(D0, M.R16(A4 + 0xA));
            D0 = SetW(D0, D0 + D0);
            D0 = SetW(D0, D0 & 0x8000);
            D0 = SetW(D0, D0 | D1);
            M.W16(A4 + 8, D0);                          // C1488E
        }
        else if (b == 0xE7)
        {
            D2 = 0xA;
            M.W32(A2, M.R32(A0)); A0 += 4; A2 += 4;
            M.W32(A2, M.R32(A0)); A0 += 4; A2 += 4;
            WW(0xD412, 0xFFFF);
            D0 = SetW(D0, M.R16(A0));
            D0 = SetW(D0, D0 & 0xFF);
            if (Wd(D0) != 0xE9) { D0 = SetW(D0, M.R16(A0 + 2)); WW(0xD412, D0); }
        }
        else D2 = b == 0xE8 ? 0xCu : 0xEu;
    C14892:
        A2 = M.R32(A4 + 4);                             // C14892
        if (CpuCiclos.Presupuesto && (b == 0xE6)) CpuCiclos.Bloque(M, 0xC1488E); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (b < 0xDD)) { CpuCiclos.Bloque(M, 0xC14884); CpuCiclos.Bloque(M, 0xC1488E); } /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC14892); /* CIC00101 */
        M.W32(A4 + 4, A0);
        A0 -= A2;
        D0 = SetW(D0, A0);
        D0 = SetW(D0, Wd(D0) >> 1);
        M.W8(A4 + 0x17, (byte)D0);
        D2 = SetW(D2, M.R16(A1 + Sx16(D2)));
        D2 += 0xC10000;
        A1 = D2;
        if (A1 == 0xC140AC) Sub_C140AC();
        else if (A1 == 0xC140BC) Sub_C140BC();
        else if (A1 == 0xC144DC) Sub_C144DC();
        else if (A1 == 0xC142CA) Sub_C142CA();          // 00015: control B0..D8
        else if (A1 == 0xC1460A) Sub_C1460A();
        else if (A1 == 0xC131E2) Sub_C131E2();          // 00033: tabla C131C6 del seek (85)
        else if (A1 == 0xC131DE) { Sub_C142D0(); Sub_C131E2(); }
        else if (A1 == 0xC131D8) { Sub_C144E2(); Sub_C131E2(); }
        else if (A1 == 0xC131EE) Sub_C131EE();
        else if (A1 == 0xC148E8) { }                    // E7/E8 en el seek: rts
        else throw new NoTraducido(A1, $"C1475A: rutina del evento {b:X2} (tabla {M.R32(A4):X6})");
    }

    /// <summary>C148B2: nota: (14,A4) = tecla; word siguiente -> (A2)+; velocidad (15,A4) = ((w>>8)&amp;7C | (w>>13)) o 1;
    /// si la duracion (w &amp; 3FF) es 0, otra word (duracion larga) -> (A2)+.</summary>
    void Sub_C148B2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC148B2); /* CIC00092 */
        M.W8(A4 + 0x14, (byte)D0);
        D2 = 0;
        D1 = SetW(D1, M.R16(A0)); A0 += 2;
        D0 = SetW(D0, D1);
        M.W16(A2, D1); A2 += 2;
        D1 = SetW(D1, Wd(D1) >> 8);
        D1 = SetB(D1, D1 & 0x7C);
        if ((byte)D1 == 0) D1 = SetB(D1, D1 | 1);
        else D1 = SetB(D1, (D1 & 0xFF) >> 5 | (D1 & 0xFF));
        M.W8(A4 + 0x15, (byte)D1);
        D0 = SetW(D0, D0 & 0x3FF);
        if (Wd(D0) == 0) { D1 = SetW(D1, M.R16(A0)); A0 += 2; M.W16(A2, D1); A2 += 2; }
    }

    /// <summary>C140BC (evento nota, tabla C14082 +0): D1 = D0 = pista (3,A6) (D0.w - 1); C14094 (voz) y C140D6 (nodo +
    /// mensaje a FB54); despues C140AC (espera) y C15360.</summary>
    void Sub_C140BC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC140BC); /* CIC00092 */
        D1 = 0;
        D1 = SetB(D1, M.R8(A6 + 3));
        D0 = D1;
        D0 = SetW(D0, D0 - 1);
        if (RB(0xD50E) != 0) throw new NoTraducido(0xC140D0, "C140BC: $D50E != 0");
        Sub_C14094();
        Sub_C140D6();
        Sub_C140AC();                                   // C140D0
        Sub_C15360();
    }

    /// <summary>C15360: tras una nota; solo actua en el estado 34C6 (no traducido).</summary>
    void Sub_C15360()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15360); /* CIC00092 */
        D0 = SetB(D0, RB(0xD4B3));
        D1 = SetB(D1, M.R8(A5 + 3));
        bool ir = ((byte)D0 == 3 && (M.R8(A6 + 2) & 0x08) != 0 && (byte)D1 == RB(0xD48B))
               || (RB(0xD4BE) == 3 && (byte)D1 == RB(0xD48B))
               || (M.R8(A6 + 2) & 0x10) != 0;
        if (ir && RW(0xD09A) == 0x34C6) throw new NoTraducido(0xC1539A, "C15360: estado 34C6 (C13A20/C150B6)");
    }

    /// <summary>C140AC: espera de la pista: (4,A6) = (8,A4) ; si != 0 bset #0 $D463 (fin del bucle de eventos).</summary>
    void Sub_C140AC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC140AC); /* CIC00092 */
        M.W16(A6 + 4, M.R16(A4 + 8));
        if (M.R16(A4 + 8) != 0) WB(0xD463, RB(0xD463) | 0x01);
    }

    // ---------------- mensaje 0x16 al secuenciador ----------------

    /// <summary>C15D6C: procesa en el acto el mensaje A5 (tipo 0x16, (4) = orden, (6) = sub) y salta por la tabla ($D098)+1C.
    /// Traducido el caso observado: orden 1, sub 0 -&gt; C13A66.</summary>
    void Sub_C15D6C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15D6C); /* CIC00092 */
        if (M.R8(A5 + 4) == 4) throw new NoTraducido(0xC15D74, "C15D6C: orden 4");
        if (M.R8(A5 + 4) == 0) throw new NoTraducido(0xC15D9A, "C15D6C: orden 0");
        if (M.R8(A5 + 6) == 2) { Trap4(); return; }
        if (M.R8(A5 + 6) == 1 && RB(0xCFE8) != 0) throw new NoTraducido(0xC15E00, "C15D6C: sub 1 con $CFE8");
        if (Sub_C15E8A() && (RW(0xD09A) == 0x347E || RW(0xD09A) == 0x34EA)) M.W8(A5 + 4, 2);
        WB(0xD463, RB(0xD463) | 0x10);                  // C15E2C
        D0 = M.R8(A5 + 4);                              // C15E32
        if ((byte)D0 != 3 && (RB(0xD462) & 0x80) == 0 && (RB(0xD463) & 0x80) != 0)
        {
            WB(0xD4BB, RB(0xD4BB) + 1);
            WB(0xD463, RB(0xD463) & 0x7F);
            WW(0xFB50, 0);
        }
        if ((RB(0xD463) & 0x80) != 0)                   // C15E62
        {
            WB(0xD463, RB(0xD463) & 0x7F);              // C15E9A
            Sub_C156E8();
            Trap4();
            return;
        }
        D0 = SetW(D0, D0 << 1);
        A0 = RL(0xD098);
        D0 = SetW(D0, D0 + 0x1C);
        D1 = M.R16(A0 + Sx16(D0));
        D1 += 0xC10000;
        A0 = D1;
        if (A0 == 0xC13A66) Sub_C13A66();
        else if (A0 == 0xC13A22) Sub_C13A22();                      // 00068 lote A
        else throw new NoTraducido(A0, $"C15D6C: destino de mensaje 0x16 orden {M.R8(A5 + 4)}");
    }

    /// <summary>C15E8A: Z = (6,A5) == 1 y (4,A5) == 3.</summary>
    bool Sub_C15E8A() => M.R8(A5 + 6) == 1 && M.R8(A5 + 4) == 3;

    /// <summary>C13A22 (destino de la tabla del mensaje 0x16; 00068 lote A, traducido por desensamblado, SIN verificacion MAME):
    /// $D4BA &lt; 0 -> rts; si no: $D4BA = 0; si $D462 bit0: $CFD8 = $D426 y C148EA (no traducido); $D524 = 0; C13C44; trap #3
    /// (mensaje nuevo A5): (2) y (6) copiados del mensaje original, (4) = 3; C13AF8; continua como C13A68 con el A5 original.</summary>
    void Sub_C13A22()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13A22); /* CIC00092 */
        if ((sbyte)RB(0xD4BA) < 0) return;                         // C13A22 tst.b / bpl / rts
        if ((RB(0xD462) & 1) != 0) throw new NoTraducido(0xC13A3C, "C13A22: $D462 bit0 -> C148EA");
        WB(0xD4BA, 0);                                              // C13A2A
        WB(0xD462, RB(0xD462) & 0xFE);                              // C13A2E bclr #0 (bit en 0: beq C13A40)
        uint s5 = Wd(A5);                                           // C13A40 move.w A5,-(A7)
        WW(0xD524, 0);                                              // C13A42
        Sub_C13C44();                                               // C13A46
        Trap3();                                                    // C13A4A: A5 = mensaje nuevo
        A0 = Sx16(s5);                                              // C13A4C movea.w (A7),A0
        M.W16(A5 + 2, M.R16(A0 + 2));                               // C13A4E
        M.W8(A5 + 6, M.R8(A0 + 6));                                 // C13A54
        M.W8(A5 + 4, 3);                                            // C13A5A
        Sub_C13AF8();                                               // C13A60; bra C13A68
        Sub_C13E7C();                                               // C13A68
        A5 = Sx16(s5);                                              // C13A6C movea.w (A7)+,A5
        if (RW(0xD0F4) != 0)
        {
            Sub_C13F9E();
            D0 = RL(0xD098);
            Sub_C1385C();
        }
        Sub_C13E6A();                                               // C13A80
    }

    /// <summary>C13A66 (mensaje 0x16 orden 1 en estado 347E): posiciona pistas (C13E7C), pasa a 34A2 (C13F9E) y a 3532
    /// (C1385C) y libera el mensaje (C13E6A).</summary>
    void Sub_C13A66()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13A66); /* CIC00092 */
        uint s5 = Wd(A5);
        Sub_C13E7C();
        A5 = Sx16(s5);
        if (RW(0xD0F4) != 0)
        {
            Sub_C13F9E();
            D0 = RL(0xD098);
            Sub_C1385C();
        }
        Sub_C13E6A();
    }

    void Sub_C13F9E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13F9E); /* CIC00092 */
        D0 = RL(0xD098);
        D0 = SetW(D0, Wd(D0) == 0x347E ? 0x34A2u : 0x350Eu);
        Sub_C156E8();                                   // C13FEA
        WW(0xD09A, D0);
        WW(0xD4CE, 0);
    }

    /// <summary>C0F9BA: Z = ($D508 != 0) (tst.b + eori #4,CCR).</summary>
    bool Sub_C0F9BA() => RB(0xD508) != 0;

    /// <summary>C1385C: $D09C = D0 ; estado 3532 ; tempo (C1395E, C138EE) ; flags $D463/$D464 ; C153CC (volumen $D524).</summary>
    void Sub_C1385C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1385C); /* CIC00092 */
        WL(0xD09C, D0);
        WW(0xD09A, 0x3532);
        D2 = 0;
        Sub_C1395E();
        D0 = 0;
        Sub_C138EE();
        if (Sub_C0F9BA() && RW(0xD09E) == 0x34C6) goto C138C2;
        if (RB(0xCFE2) == 0 || RW(0xD09E) == 0x350E)
        {
            if (RW(0xD09E) != 0x34C6 || (RB(0xD462) & 0x02) == 0) goto C138C2;   // C138AA
            WB(0xD464, RB(0xCFE0));
            goto C138A0;
        }
        if (RB(0xCFE2) == 2 && (RB(0xD462) & 0x80) == 0) goto C138C2;
        throw new NoTraducido(0xC139EE, "C1385C: tempo con $CFE2 (C139EE)");
    C138A0:
        Sub_C13942();
        WW(0xD0CE, D0);
        goto C138CE;
    C138C2:
        WB(0xD463, RB(0xD463) | 0x04);
        WB(0xD464, RB(0xCFE0));
    C138CE:
        Sub_C156E8();
        WB(0x154, 0);
        Sub_C153CC();
    }

    /// <summary>C153CC: $150 = 0, $D4A8 = 1, $152 = 1 y cae en C153DC ($D524 = volumen de $D0E6 escalado, C1540E).</summary>
    void Sub_C153CC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC153CC); /* CIC00092 */
        WW(0x150, 0);
        WW(0xD4A8, 1);
        WW(0x152, 1);
        Sub_C153DC();
    }

    /// <summary>C153DC: $D524 = volumen de $D0E6 escalado (C1540E), salvo con $D50E; D0 se preserva.</summary>
    void Sub_C153DC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC153DC); /* CIC00092 */
        uint s0 = D0;
        if (RB(0xD50E) == 0)
        {
            D0 = SetW(D0, RW(0xD0E6));
            Sub_C1540E();
            if (Sub_C0F9BA() && (RW(0xD09A) == 0x34C6 || (RB(0xD462) & 0x10) != 0)) WW(0xD524, 0);
            else WW(0xD524, D0);
        }
        D0 = s0;
    }

    /// <summary>C1540E: D0.w = clamp(0x19..0xFA, D0 * (100 + ajuste $D4F8 si $D4FC) / 100).</summary>
    void Sub_C1540E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1540E); /* CIC00092 */
        uint s1 = D1;
        D1 = 0;
        if (RB(0xD4FC) != 0)
        {
            D1 = SetB(D1, RB(0xD4F8));
            D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        }
        D1 = SetW(D1, D1 + 0x64);
        D0 = Wd(D0) * Wd(D1);
        Divu(ref D0, 0x64, 0xC15424);
        if (Wd(D0) > 0xFA) D0 = SetW(D0, 0xFA);
        if (Wd(D0) < 0x19) D0 = SetW(D0, 0x19);
        D1 = s1;
    }

    /// <summary>C13E6A: libera el mensaje A5 (trap #4; si (6,A5) != 0, trap #12 con A1 = $FB96: mismo vector).</summary>
    void Sub_C13E6A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13E6A); /* CIC00092 */
        if (M.R8(A5 + 6) != 0) A1 = 0xFFFFFB96;
        Trap4();
    }
}
