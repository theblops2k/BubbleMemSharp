namespace SoundNative;

// Handlers 8D (programa/instrumento), 8E (nota ON), 8F (nota OFF), 90 y 8C (borde). Hasta el encolado en $FB54 (motor de
// voz, E3). Fuente: snd_flujo.asm (C130D2..C13146, C140D6..C1422A, C11A0A, C11DB0..C11E02, C12240, C12372, C12388);
// analisis en Checkpoints/evidencia/00005-paso-05-nota-on-off.txt.
public sealed partial class Driver
{
    // ---------------- instrumento (8D) ----------------

    /// <summary>C12372: canales 1..8 se desplazan +8 si $D8E6 != 0.</summary>
    void Sub_C12372()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12372); /* CIC00092 */
        if (Wd(D1) >= 1 && Wd(D1) <= 8 && RB(0xD8E6) != 0) D1 = SetW(D1, D1 + 8);
        if (CpuCiclos.Presupuesto && (RB(0xD8E6) != 0)) CpuCiclos.Bloque(M, 0xC1237E); /* CIC00101 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC12378); CpuCiclos.Bloque(M, 0xC12386); } /* CIC00101 */
    }

    /// <summary>C12388: indice de bit de canal para las mascaras $CFB8 (solo si $D8E6 != 0).</summary>
    void Sub_C12388()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12388); /* CIC00092 */
        if (RB(0xD8E6) == 0) return;
        if (Wd(D1) >= 9 && Wd(D1) <= 0x10) D1 = SetW(D1, D1 + 7);
        if (Wd(D1) >= 1 && Wd(D1) <= 8) D1 = SetW(D1, D1 + 0xF);
    }

    /// <summary>C11C0E: A1 = voz del canal D1 (con C12372), D1.w se preserva.</summary>
    void Sub_C11C0E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11C0E); /* CIC00092 */
        uint s1 = Wd(D1);
        Sub_C12372();
        Sub_C11C1A();
        D1 = SetW(D1, s1);
    }

    /// <summary>C11A0A: A0 = registro de instrumento para D0 = tipo(C000) | indice(FF). FFFF = sin cambio.</summary>
    void Sub_C11A0A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11A0A); /* CIC00092 */
        if (Wd(D0) == 0xFFFF) return;
        uint s0 = D0, s1 = D1;
        D1 = SetW(D1, D0);
        D0 = SetW(D0, D0 & 0xC000);
        uint tipo = Wd(D0);
        D0 = SetW(D0, D1);
        D0 = SetW(D0, D0 & 0xFF);
        D1 = 0;
        if (CpuCiclos.Presupuesto && (Wd(D0) >= 0x28 && Wd(D0) < 0x50)) CpuCiclos.Bloque(M, 0xC11A72); /* CIC00101 */
        if (tipo >= 0x8000)
        {
            A0 = 0xC7B050;
            if (tipo == 0xC000) A0 = 0xC760A0;
        }
        else
        {
            A0 = 0x15E;
            if (tipo == 0x4000) A0 = 0xC00134;
        }
        if (Wd(D0) >= 0x50)
        {
            A0 += 0x3FC0;
            D0 = SetW(D0, D0 - 0x50);
            if (Wd(D0) >= 0xA) { D0 = SetW(D0, D0 - 0xA); D1 = SetW(D1, D1 + 1); }
        }
        if (Wd(D0) >= 0x28) { D0 = SetW(D0, D0 - 0x28); D1 = SetW(D1, D1 + 1); }
        D0 = Wd(D0) * 0x198;
        if (CpuCiclos.Presupuesto && (tipo == 0x4000)) CpuCiclos.Bloque(M, 0xC11A4A); /* CIC00101 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC11A10); CpuCiclos.Bloque(M, 0xC11A40); CpuCiclos.Bloque(M, 0xC11A50); CpuCiclos.Bloque(M, 0xC11A6C); CpuCiclos.Bloque(M, 0xC11A78); CpuCiclos.Bloque(M, 0xC11A86); } /* CIC00101 */
        A0 += D0;
        A0 += D1;
        D0 = s0; D1 = s1;
    }

    /// <summary>C12240: recalcula 6 mascaras de 32 bits en $CFB8.. (bit = canal) segun los modos (32,A1)/(31,A1) de la voz.</summary>
    void Sub_C12240()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12240); /* CIC00092 */
        uint s0 = D0, s1 = D1, s2 = D2, sa1 = A1, sa2 = A2;
        Sub_C11C0E();
        Sub_C12388();
        int bit = (int)(D1 & 31);
        D0 = SetB(D0, M.R8(A1 + 0x32) & 0x30u);
        A2 = 0xFFFFCFB8;
        void Mascara(bool poner)
        {
            D2 = M.R32(A2) & ~(1u << bit);
            if (poner) D2 |= 1u << bit;
            M.W32(A2, D2);
            A2 += 4;
        }
        byte m = (byte)D0;
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC12248); CpuCiclos.Bloque(M, 0xC1224C); CpuCiclos.Bloque(M, 0xC12262); CpuCiclos.Bloque(M, 0xC12264); CpuCiclos.Bloque(M, 0xC12272); CpuCiclos.Bloque(M, 0xC12280); CpuCiclos.Bloque(M, 0xC12292); CpuCiclos.Bloque(M, 0xC122A8); CpuCiclos.Bloque(M, 0xC122B6); } /* CIC00101 */
        Mascara(m <= 0x10);
        Mascara(m != 0x10);
        if (CpuCiclos.Presupuesto && (m != 0x10)) CpuCiclos.Bloque(M, 0xC12270); /* CIC00101 */
        // bset y luego bclr si == 0x30
        D2 = M.R32(A2) | (1u << bit); if (m == 0x30) D2 &= ~(1u << bit); M.W32(A2, D2); A2 += 4;
        D0 = SetB(D0, M.R8(A1 + 0x31));
        Mascara((byte)D0 == 4);
        if (CpuCiclos.Presupuesto && ((byte)D0 == 4)) CpuCiclos.Bloque(M, 0xC12290); /* CIC00101 */
        D0 = SetB(D0, M.R8(A1 + 0x32) & 0xC0u);
        Mascara((byte)D0 == 0x80);
        Mascara((byte)D0 != 0);
        D0 = s0; D1 = s1; D2 = s2; A1 = sa1; A2 = sa2;
    }

    /// <summary>C11DB0: si $D8F9 == 0, marca el canal en la mascara $CFD0.</summary>
    void Sub_C11DB0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11DB0); /* CIC00092 */
        if (RB(0xD8F9) != 0) return;
        uint s0 = D0, s1 = D1;
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC11DB6); CpuCiclos.Bloque(M, 0xC11DBE); CpuCiclos.Bloque(M, 0xC11DCC); } /* CIC00101 */
        Sub_C12372();
        D0 = RL(0xCFD0) | (1u << (int)(D1 & 31));
        WL(0xCFD0, D0);
        D0 = s0; D1 = s1;
    }

    /// <summary>C11DCE (st $D8F9) + C11DD8: asigna a la voz del canal D1 el instrumento D0: (A1).l = registro, (4,A1) = D0.</summary>
    void Sub_C11DCE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11DCE); /* CIC00092 */
        WB(0xD8F9, 0xFF);
        Sub_C11DD8();
    }

    /// <summary>C11DD8: cuerpo de C11DCE sin tocar $D8F9 (tambien llamado desde C12968).</summary>
    void Sub_C11DD8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11DD8); /* CIC00092 */
        uint s0 = Wd(D0), s1 = Wd(D1);                  // movem.w D0-D1,-(A7)
        Sub_C12372();
        Sub_C11C1A();
        Sub_C11A0A();
        M.W32(A1, A0);
        M.W16(A1 + 4, D0);
        if (Wd(D0) != 0xFFFF)
        {
            uint b = D0 & 0xFF;
            Sub_C12240();
            D0 = SetB(D0, b);
            Sub_C11DB0();
        }
        D0 = Sx16(s0); D1 = Sx16(s1);                   // movem.w (A7)+,D0-D1 (extiende signo)
    }

    /// <summary>8D c s u v (C130DA): instrumento u&lt;&lt;8|v para la voz de la pista s de la pieza c.</summary>
    void Cmd8D_C130DA()
    {
        if (!Sub_C13072()) return;
        D0 = SetB(D0, D3);
        D0 = SetW(D0, D0 << 8);
        D0 = SetB(D0, D4);
        D1 = SetB(D1, M.R8(A6 + 0xA));
        Sub_C11DCE();
    }

    // ---------------- nota ON (8E) ----------------

    /// <summary>8E c s w x (C130EA): $D44A+14 = w, +15 = x, +0C = 0, +0E = 7FFF; C14094; D1 = (3,A6); C140D6.</summary>
    void Cmd8E_C130EA()
    {
        if (!Sub_C13072()) return;
        A4 = 0xFFFFD44A;
        M.W8(A4 + 0x14, (byte)D3);
        M.W8(A4 + 0x15, (byte)D4);
        M.W16(A4 + 0xC, 0);
        M.W16(A4 + 0xE, 0x7FFF);
        Sub_C14094();
        D1 = SetB(D1, M.R8(A6 + 3));
        Sub_C140D6();
    }

    /// <summary>C140D6: nodo de nota N en la lista (24,A1) de la voz y mensaje M (velocidad|80, tecla, N) a la cola $FB54.</summary>
    void Sub_C140D6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC140D6); /* CIC00092 */
        dOn++;                                                      // 00065 diag FB3E
        Trap3();
        D0 = SetW(D0, 0x2700);                           // Line-A: SR = 2700 (sin efecto en el nativo)
        A3 = Sx16(A5);
        M.W16(A3, M.R16(A1 + 0x24)); A3 += 2;
        M.W16(A1 + 0x24, A5);
        D0 = SetW(D0, M.R16(A4 + 0xC));
        D0 = SetW(D0, D0 & 0x3FF);
        if (Wd(D0) == 0) D0 = SetW(D0, M.R16(A4 + 0xE));
        D2 = SetW(D2, RW(0xD48E));
        D2 = SetW(D2, D2 - RW(0xD490));
        M.W16(A3, D0);
        M.W16(A3, M.R16(A3) + D2); A3 += 2;
        if (Wd(D0) < RW(0xD490))
        {
            // 00027: C14108 cmpi #-1; beq C14114 (D0 = D2 = 1) ; si no add.w D0,D2 y bra C14118 (D490 = duracion).
            // Antes se hacia siempre D0 = D2 = 1 (notas OFF tarde: C4 de 00017).
            if (RW(0xD490) != 0xFFFF) D2 = SetW(D2, D2 + D0);
            else { D0 = 1; D2 = 1; }
            WW(0xD48E, D2);
            WW(0xD490, D0);
        }
        M.W8(A3, M.R8(A6 + 0xA)); A3++;
        if (RB(0xD4BD) != 0) M.W8(A3 - 1, (byte)(M.R8(A3 - 1) + 8));
        D0 = SetB(D0, M.R8(A4 + 0x14));
        D0 = SetB(D0, D0 + 0x15);
        M.W8(A3, (byte)D0); A3++;
        M.W16(A3, 0);
        D7 = SetW(D7, D1);
        D7 = SetW(D7, D7 - 1);
        A3 -= 6;
        D0 = SetW(D0, 0);                                // Line-A: SR = 0
        Trap3();
        A5 += 2;
        M.W16(A5, 0); A5 += 2;
        M.W8(A5, M.R8(A4 + 0x15));
        M.W8(A5, (byte)(M.R8(A5) | 0x80)); A5++;
        M.W8(A5, M.R8(A3 + 5)); A5++;
        M.W16(A5, A3);
        A5 -= 6;
        A1 = 0xFFFFFB54;
        Trap9();
        WB(0xD463, RB(0xD463) | 8);
        D0 = RL(0xCFBC);
        if (Sub_C1418E()) return;                                   // beq C1418C
        Trap3();                                                    // C14170 trap #2 (= trap #3 con C = 0) (00124)
        A5 += 2;
        M.W16(A5, 0); A5 += 2;
        M.W16(A5, M.R16(A3 + 4)); A5 += 2;
        M.W8(A5, M.R8(A4 + 0x15)); A5++;
        M.W8(A5, 0);
        M.W8(A5, (byte)(1 << (int)(D7 & 7)));
        A5 -= 7;
        A1 = 0xFFFFFB96;
        Eventos.Add(new Evento("liberado", A1 & 0xFFFF, A5 & 0xFFFF, Hex(A5, 8)));
        Trap4();                                                    // trap #12
    }

    /// <summary>C1418E: Z = bit (D7 [+0xF si $D4BD] + 1) de D0 en 0.</summary>
    bool Sub_C1418E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1418E); /* CIC00092 */
        uint d7 = D7;
        if (RB(0xD4BD) != 0) d7 = SetW(d7, d7 + 0xF);
        d7 += 1;
        return (D0 & (1u << (int)(d7 & 31))) == 0;
    }

    // ---------------- nota OFF (8F) y 90 ----------------

    /// <summary>C1310E: C13072 + busca en la lista de notas (24,voz) el nodo con tecla (5) == w+0x15.
    /// true = encontrado (A5 = nodo, D7 = siguiente, A2 = cabeza de lista (24,A4)); el llamador sigue su continuacion.</summary>
    bool Sub_C1310E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1310E); /* CIC00092 */
        if (!Sub_C13072()) return false;
        D3 = SetB(D3, D3 + 0x15);
        Sub_C14094();
        A4 = Sx16(A1);
        A2 = A4 + 0x24;
        A5 = Sx16(M.R16(A2));
        while (A5 != 0)
        {
            D7 = SetW(D7, M.R16(A5));
            if ((byte)D3 == M.R8(A5 + 5)) return true;
            A5 = Sx16(D7);
        }
        return false;
    }

    /// <summary>8F c s w (C1313C): desengancha el nodo (RAREZA: escribe la CABEZA de la lista con el siguiente del nodo
    /// hallado, aunque no sea el primero) y C141CE (nota OFF).</summary>
    void Cmd8F_C1313C()
    {
        if (!Sub_C1310E()) return;
        M.W16(A2, D7);
        Sub_C141CE();
    }

    /// <summary>C141CE: nodo A5 tipo 2 (off); mensaje 0x40 a $FB96 (trap #12 = liberar: se descarta) y nodo a la cola $FB54.</summary>
    void Sub_C141CE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC141CE); /* CIC00092 */
        dOff++;                                                     // 00065 diag FB3E
        if (RB(0xD50E) != 0) throw new NoTraducido(0xC140D0, "nota OFF con $D50E != 0 (C140AC + C15360)");
        M.W16(A5 + 2, 2);
        A3 = Sx16(A5);
        D1 = 0;                                          // C1421A
        D0 = SetB(D0, M.R8(A3 + 4));
        D1 = SetB(D1, D0);
        D0 = SetW(D0, D0 & 0xF);
        D1 = SetW(D1, D1 & 0xF);
        Sub_C11C1A();
        D5 = SetB(D5, M.R8(A1 + 0x32));
        D5 = SetB(D5, (D5 & 0xFF) >> 4);
        if ((byte)D5 != 1)
        {
            Trap3();
            A5 += 2;
            M.W16(A5, M.R16(A3 + 2)); A5 += 2;
            M.W8(A5, M.R8(A3 + 4)); A5++;
            M.W8(A5, M.R8(A3 + 5)); A5++;
            M.W8(A5, 0x40); A5++;
            M.W8(A5, 0);
            M.W8(A5, (byte)(M.R8(A5) | 1 << (int)(D2 & 7)));
            A5 -= 7;
            A1 = 0xFFFFFB96;
            Eventos.Add(new Evento("liberado", A1 & 0xFFFF, A5 & 0xFFFF, Hex(A5, 8)));
            Trap4();                                     // trap #12: vector C10BEA (CONFIRMADO tabla RAM 0xB0)
        }
        A5 = Sx16(A3);
        A1 = 0xFFFFFB54;
        Trap9();
    }

    /// <summary>90 c s w v (C13146): RAREZA: move.b D4,(6,A3) con A3 = direccion de codigo de la continuacion (C13148):
    /// escribe en ROM 0xC1314E (sin efecto). El nodo de nota no cambia.</summary>
    void Cmd90_C13146()
    {
        if (!Sub_C1310E()) return;
        A3 = 0xC13148;
        M.W8(A3 + 6, (byte)D4);
    }

    /// <summary>8C c s v x (C130D2): D3 lsl 1 y bra C14330 (parametro v de la voz; 00015). No usado por el juego: sin referencia MAME.</summary>
    void Cmd8C_C130D2()
    {
        if (!Sub_C13072()) return;
        D3 = SetW(D3, D3 << 1);
        Sub_C14330();
    }
}
