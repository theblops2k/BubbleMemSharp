namespace SoundNative;

// Key-on de voz de capa (C17B94..C1835E) y envolventes (C18C56..C18F02) del motor de voz (tarea FB54). Checkpoint 00011
// pasos 4-5. Fuente: snd_flujo.asm; arbol ejecutado en Checkpoints/evidencia/00011-paso-03-analisis-keyon-capa.txt.
// Ramas grandes no ejecutadas en MAME (ids 113/129/133/137) lanzan NoTraducido; ramas cortas no ejercitadas se traducen
// y se marcan "(no ejercitada)".
public sealed partial class Driver
{
    /// <summary>C17B94: key-on de la voz de capa A4 (A3 = capa del instrumento, A2 = canal, D5 = canal, D6 = capa).
    /// Campos de la voz, 3 envolventes (C18C56), LFO de afinacion (62..6A,A4), afinacion $D834 (C1832C), muestra (tabla
    /// $6E1C), portamento (C182F4), matriz de modulacion (tabla C17B74), chip (C17E5C) y paso a la lista $D84C.</summary>
    void Sub_C17B94()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17B94); /* CIC00092 */
        Gancho?.Invoke(0xC17B94);
        keyOnsCapaPasada++;                                         // toque R (00013): tiempo de CPU del key-on de capa
        uint a5 = A5;                                               // move.l A5,-(A7)
        Sub_C17964();
        D0 = SetW(D0, RW(0xD822));                                  // C17B9A
        M.W8(A4 + 4, (byte)D0);
        D0 = SetB(D0, D0 - 0x3C);
        M.W8(A4 + 0xA8, (byte)D0);
        D0 = SetB(D0, RB(0xD81A));
        M.W8(A4 + 8, (byte)D0);
        M.W8(A4 + 9, (byte)D0);
        M.W16(A4 + 0xA, RW(0xD82C));
        M.W16(A4 + 0x8C, RW(0xD82A));
        M.W16(A4 + 0xA6, 0);
        M.W16(A4 + 0xE, RW(0xD81C));
        D0 = SetB(D0, RB(0xD81E));
        M.W8(A4 + 5, (byte)D0);
        M.W8(A4 + 6, (byte)D5);
        M.W8(A4 + 7, (byte)D6);
        M.W32(A4 + 0x16, A3);
        M.W16(A4 + 0x10, A2);
        D0 = SetW(D0, RW(0xD83E));                                  // C17BE4
        A0 = 0xC08BEC;
        D0 = SetB(D0, M.R8(A0 + Sx16(Wd(D0))));
        M.W16(A4 + 0x8E, D0);
        D7 = 0;
        WB(0xD878, 0);
        // envolventes (C17BFC..C17C2C)
        A6 = A4 + 0x28; A5 = A3; A1 = A4 + 0x4A; Sub_C18C56();
        A6 = A4 + 0x30; A5 = A3 + 0x14; A1 = A4 + 0x56; Sub_C18C56();
        WB(0xD878, RB(0xD878) | 0x80);                              // tas $d878.w
        A6 = A4 + 0x38; A5 = A3 + 0x28; A1 = A4 + 0x62; Sub_C18C56();
        Sub_C179C2();
        // LFO de afinacion (C17C36..C17C70)
        A1 = A4 + 0x62;
        D0 = SetB(D0, M.R8(A3 + 0x6A));
        D0 = SetW(D0, D0 & 0xF0);
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
        A0 = 0xC08A5C;
        D0 = SetW(D0, M.R16(A0 - 0x80 + Sx16(Wd(D0))));
        D1 = SetB(D1, M.R8(A3 + 0x66));
        D1 = SetB(D1, D1 & 0x7F);
        D1 = SetW(D1, D1 << 8);
        D0 = Wd(D0) * Wd(D1);                                       // mulu.w D1,D0
        D0 = SetW(D0, 0);                                           // sub.w D0,D0
        M.W32(A1, D0); A1 += 4;
        M.W16(A1, D1); A1 += 2;
        A1 += 2;
        if ((M.R8(A3 + 0x66) & 0x80) == 0) M.W16(A1, RW(0xD880));   // C17C6A
        else M.W16(A1, 0);                                          // C17C70
        A1 += 2;
        Sub_C1832C();
        // muestra (C17C76..C17D04)
        D0 = 0;
        D0 = SetB(D0, M.R8(A3 + 0x6C));
        D0 = SetB(D0, D0 & 0x7F);
        M.W8(A4 + 0xA2, 0x0E);
        D2 = 0;
        D1 = 0xE;
        do
        {
            if ((sbyte)M.R8(A3 + Sx16(Wd(D1))) < 0) D2 |= 1u << (int)(D1 & 31);
            D1 = SetW(D1, D1 - 2);
        } while ((short)Wd(D1) >= 0);
        if (Wd(D2) == 0x5515)
        {
            D2 = 0;                                                 // C17C9C
            D1 = 0xE;
            do
            {
                if ((sbyte)M.R8(A3 + 0x14 + Sx16(Wd(D1))) < 0)
                {
                    D1 = SetW(D1, Wd(D1) >> 1);
                    D2 |= 1u << (int)(D1 & 31);
                    D1 = SetW(D1, Wd(D1) << 1);
                }
                D1 = SetW(D1, D1 - 2);
            } while ((short)Wd(D1) >= 0);
            A0 = 0x6E1C;
            D1 = 0;
            do
            {
                if (M.R8(A0) == (byte)D2) { M.W8(A4 + 0xA2, (byte)D1); A6 = Sx16(M.R16(A0 + 2)); }
                A0 += 8;
                D1 = SetW(D1, D1 + 1);
            } while (Wd(D1) < 0x10);
            D0 = Wd(D0) * 0xE;                                      // mulu.w #$e,D0
            A6 += Sx16(M.R16(A6 + 2 + Sx16(Wd(D0))));
        }
        else
        {
            // C17CD6 (no ejercitada): sin firma 5515 -> $D840 (si != 0, sin busqueda de zona) o tabla C1C1E0 + C1AE76
            D0 = SetW(D0, D0 + D0);
            if (RW(0xD840) != 0) { A6 = RL(0xD840); goto C17D06; }
            A0 = 0xC1C1E0;
            A6 = Sx16(M.R16(A0 + Sx16(Wd(D0))));
            A6 += 0xC1AE76;
        }
        D0 = SetB(D0, RB(0xD834));                                  // C17CF6
        while ((byte)D0 > M.R8(A6 + 5)) A6 += 0xE;
    C17D06:
        M.W32(A4 + 0x1A, A6);
        Sub_C182F4();
        M.W16(A4 + 0x7A, M.R16(A6));                                // C17D0E
        D0 = SetW(D0, M.R16(A4 + 0xA8));
        D1 = SetW(D1, (uint)(sbyte)M.R8(A3 + 0x4A));
        D1 = (uint)((short)Wd(D0) * (short)Wd(D1));
        D1 <<= 5;
        D1 = Swap(D1);
        M.W16(A4 + 0x7E, D1);
        D1 = SetW(D1, (uint)(sbyte)M.R8(A3 + 0x54));
        D1 = (uint)((short)Wd(D0) * (short)Wd(D1));
        D1 <<= 5;
        D1 = Swap(D1);
        M.W16(A4 + 0x84, D1);
        if ((M.R8(A3 + 0x44) & 0x80) != 0) M.W16(A4 + 0x86, 0);     // C17D3E (no ejercitada)
        else M.W16(A4 + 0x86, 0x800);
        Sub_C179C2();
        // matriz de modulacion (C17D50..C17DFC): tabla ROM C17B74
        D2 = 0; D0 = 0;
        A0 = 0xC17B74;
        M.W16(A4 + 0x6C, FuenteMod(M.R8(A3 + 0x64)));
        M.W16(A4 + 0x7C, FuenteMod(M.R8(A3 + 0x4E)));
        if ((M.R8(A3 + 0x52) & 0x80) == 0) D1 = SetW(D1, 0xD86A);   // C17D9E
        M.W16(A4 + 0x82, D1);
        M.W16(A4 + 0x8A, FuenteMod(M.R8(A3 + 0x60)));
        M.W16(A4 + 0x70, FuenteMod(M.R8(A3 + 0x44)));
        M.W16(A4 + 0x94, FuenteMod(M.R8(A3 + 0x6E)));
        if ((M.R8(A4 + 0xC) & 0x10) != 0) Sub_C17E08();             // voz robada en liberacion: key-on diferido a C18380
        else Sub_C17E5C();
        // lista: A4 pasa al final de $D84C (C17E3A..C17E54)
        A0 = Sx16(M.R16(A4 + 2));
        A1 = Sx16(M.R16(A4));
        M.W16(A0, A1);
        M.W16(A1 + 2, A0);
        A0 = Sx16(RW(0xD84E));
        A1 = Sx16(M.R16(A0));
        M.W16(A0, A4);
        M.W16(A4 + 2, A0);
        M.W16(A4, A1);
        M.W16(A1 + 2, A4);
        A5 = a5;                                                    // movea.l (A7)+,A5
    }

    /// <summary>C17D5A..: move.b (x,A3),D0; and #F; word de la tabla C17B74 (A0): negativa = direccion absoluta; bit0 = 1 ->
    /// A2 + w (canal); bit0 = 0 -> A4 + w (voz). Deja el resultado en D1.w.</summary>
    uint FuenteMod(byte campo)
    {
        D0 = SetB(D0, campo);
        D0 = SetW(D0, Wd(D0) & 0xF);
        D0 = SetW(D0, Wd(D0) + Wd(D0));
        D1 = SetW(D1, M.R16(A0 + Sx16(Wd(D0))));
        if ((short)Wd(D1) >= 0)
        {
            bool bit = (D1 & (1u << (int)(D2 & 31))) != 0;          // bclr D2,D1
            D1 &= ~(1u << (int)(D2 & 31));
            D1 = SetW(D1, Wd(D1) + Wd(bit ? A2 : A4));
        }
        return Wd(D1);
    }

    /// <summary>C17E08 (00016): key-on de capa sobre voz en liberacion ((C,A4) bit4, estado 0x12 de C17978): K1 -= $D866
    /// (C179C2), STOP1 (CR |= 2), banco de la voz = 0, ACC = ($6E20).l; el chip se programa despues en C18380.</summary>
    void Sub_C17E08()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17E08); /* CIC00092 */
        Sub_C179C2();
        Silenciar_C17E0E();
    }

    /// <summary>C17E0E..C17E2C = C194FA..C19518: ori.w #2,$200000; mulu (demora); D0 = 0; D1 = (D,A4)*2;
    /// banco ($300001 + D1) = 0; $200014 = ($6E20).l.</summary>
    void Silenciar_C17E0E()
    {
        M.W16(0x200000, (uint)(M.R16(0x200000) | 2));
        D0 = 0;
        D1 = (uint)M.R8(A4 + 0xD) << 1;
        M.W8(0x300001 + D1, (byte)D0);
        M.W32(0x200014, RL(0x6E20));
    }

    /// <summary>C179C2: K1 de la voz = (106,(22,A4)) - $D866 (tambien en RAM).</summary>
    void Sub_C179C2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC179C2); /* CIC00092 */
        A0 = Sx16(M.R16(A4 + 0x22));
        D0 = SetW(D0, M.R16(A0 + 0x106));
        D0 = SetW(D0, D0 - RW(0xD866));
        M.W16(A0 + 0x106, D0);
        M.W16(0x20000E, D0);
    }

    /// <summary>C1832C: afinacion de la capa -> $D834 = ($D82E si (48,A3) bit7, si no 3C00) + (3E,A3)*2 + (3C,A3)&lt;&lt;8,
    /// saturada a 0 (negativa) o 7F00 (desborde).</summary>
    void Sub_C1832C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1832C); /* CIC00092 */
        D0 = SetW(D0, (sbyte)M.R8(A3 + 0x48) < 0 ? RW(0xD82E) : 0x3C00u);
        D2 = SetB(D2, M.R8(A3 + 0x3E));
        D2 = SetW(D2, (uint)(sbyte)(byte)D2);
        D2 = SetW(D2, D2 + D2);
        D0 = SetW(D0, D0 + D2);
        D1 = SetB(D1, M.R8(A3 + 0x3C));
        D1 = SetW(D1, D1 << 8);
        int s = (short)Wd(D0) + (short)Wd(D1);                      // add.w D1,D0
        D0 = SetW(D0, (uint)s);
        if ((short)Wd(D0) < 0)
        {
            if (s >= -32768 && s <= 32767) D0 = 0;                  // bvc C18358: moveq #0
            else D0 = SetW(D0, 0x7F00);                             // (no ejercitada)
        }
        WW(0xD834, Wd(D0));
    }

    /// <summary>C182F4: portamento: (9C,A4) = $D834; $D836 = 0 -> (98) = 0, (9A) = $D834; si no (no ejercitada) (9A) = $D832
    /// y (98) = (($D834 - $D832) * C089DC[$D836]) * 2 &gt;&gt; 16.</summary>
    void Sub_C182F4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC182F4); /* CIC00092 */
        D3 = SetW(D3, RW(0xD834));
        M.W16(A4 + 0x9C, D3);
        D4 = SetW(D4, RW(0xD836));
        if (Wd(D4) == 0)
        {
            M.W16(A4 + 0x98, D4);
            M.W16(A4 + 0x9A, D3);
            return;
        }
        M.W16(A4 + 0x9A, RW(0xD832));                               // C1830C
        D3 = SetW(D3, D3 - RW(0xD832));
        D4 = SetW(D4, D4 + D4);
        A0 = 0xC089DC;
        D3 = (uint)((short)Wd(D3) * (short)M.R16(A0 + Sx16(Wd(D4))));
        D3 += D3;
        D3 = Swap(D3);
        M.W16(A4 + 0x98, D3);
    }

    /// <summary>C18C56: envolvente inicial (A6 = estado de 8 bytes, A5 = parametros de 0x14 bytes de la capa, A1 = fin del
    /// acumulador): escala de nivel (4,A6) por velocidad (C08C6C) y (12,A5); nivel inicial (-8,A1) y destino (-4,A1);
    /// escala por tecla (2,A6); tasa del primer tramo (C18CCE) y estado (A6) = 102 (o DA si cae del pico, C18D0A).</summary>
    void Sub_C18C56()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18C56); /* CIC00092 */
        A0 = 0xC08C6C;
        D0 = SetB(D0, M.R8(A5 + 0x10));
        D0 = SetW(D0, Wd(D0) & 0x30);
        D0 = SetW(D0, Wd(D0) << 3);
        D0 = SetB(D0, D0 + M.R8(A4 + 8));
        D1 = SetW(D1, 0x80);
        D1 = SetB(D1, D1 - M.R8(A0 + Sx16(Wd(D0))));
        D7 = SetB(D7, M.R8(A5 + 0x12));
        D7 = SetW(D7, Wd(D7) & 0xF0);
        D7 = SetB(D7, (uint)((byte)D7 >> 1));
        uint t = (byte)D7;
        D7 = SetB(D7, (uint)((byte)D7 >> 4));
        D7 = SetB(D7, D7 | t);
        D1 = Wd(D1) * Wd(D7);                                       // mulu.w D7,D1
        D0 = SetW(D0, 0x4000);
        D0 = SetW(D0, D0 - D1);
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 6));
        M.W16(A6 + 4, D0);
        D1 = SetB(D1, M.R8(A5));
        D1 = SetW(D1, Wd(D1) & 0x7F);
        D1 = Wd(D1) * Wd(D0);
        M.W16(A1 - 8, D1);
        D6 = SetB(D6, M.R8(A5 + 4));
        D6 = SetW(D6, Wd(D6) & 0x7F);
        D6 = Wd(D6) * Wd(D0);
        M.W16(A1 - 4, D6);
        D3 = SetB(D3, M.R8(A5 + 0x10));
        D3 = SetB(D3, (uint)((sbyte)(byte)(D3 << 4) >> 4));         // lsl.b #4 / asr.b #4
        D3 = SetW(D3, (uint)(sbyte)(byte)D3);
        D3 = (uint)((short)Wd(D3) * 0x12);
        D4 = 0;
        D4 = SetB(D4, M.R8(A4 + 4));
        D4 = SetW(D4, D4 - 0x40);
        D4 = (uint)((short)Wd(D4) * (short)Wd(D3));
        D4 = SetW(D4, (uint)((short)Wd(D4) >> 6));
        D4 = SetW(D4, (uint)-(int)Wd(D4));
        M.W16(A6 + 2, D4);
        Tramo_C18CCE();
    }

    /// <summary>C18CCE: tasa del tramo de ataque: D4 = (2,A5)&amp;7F - ((12,A5)&amp;F * 9 * vel) &gt;&gt; 7; con $D878 != 0 y caida
    /// mayor a 3000 desde el nivel inicial y D4 &gt; 14 -> C18D0A (estado DA); si no C18D40 (estado 102).</summary>
    void Tramo_C18CCE()
    {
        D4 = SetB(D4, M.R8(A5 + 2));
        D4 = SetW(D4, Wd(D4) & 0x7F);
        D0 = SetB(D0, M.R8(A5 + 0x12));
        D0 = SetW(D0, Wd(D0) & 0xF);
        D0 = SetB(D0, D0 << 3);
        uint t = (byte)D0;
        D0 = SetB(D0, (uint)((byte)D0 >> 3));
        D0 = SetB(D0, D0 | t);
        D7 = SetB(D7, M.R8(A4 + 8));
        D0 = (uint)((short)Wd(D0) * (short)Wd(D7));
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 7));
        D4 = SetW(D4, D4 - D0);
        if (RB(0xD878) != 0)
        {
            D0 = SetW(D0, D6);
            D0 = SetW(D0, D0 - M.R16(A1 - 8));
            if ((short)Wd(D0) > 0x3000 && (short)Wd(D4) > 0x14)
            {
                // C18D0A (no ejercitada)
                D4 = SetW(D4, D4 - 0xA);
                M.W16(A4 + 0x12, D4);
                D6 = SetW(D6, D6 - 0x1400);
                M.W16(A1 - 4, D6);
                Sub_C18EBE((short)Wd(D6) < 0);                      // flags del move.w D6,(-4,A1)
                M.W16(A6, 0xDA);
                FinTramo();
                return;
            }
        }
        Sub_C18EBE((short)Wd(D4) < 0);                              // C18D40 tst.w D4
        M.W16(A6, 0x102);
        FinTramo();
    }

    /// <summary>tst.l (-C,A1); bgt; eori.w #8000,(-4,A1): con tasa &lt;= 0 se invierte el bit de signo del destino.</summary>
    void FinTramo()
    {
        if ((int)M.R32(A1 - 0xC) <= 0) M.W16(A1 - 4, (uint)(M.R16(A1 - 4) ^ 0x8000));
    }

    /// <summary>C18EBE: tasa D4 (negativa -> 0, tope 63) por la tabla C089DC: D6 (destino) - (-8,A1) == 0 -> (-C).l =
    /// -tabla y (-6) = 7FFF; si no (-C).l = (D6 * tabla) * 2 y (-6) = 0; (-2) = 0. <paramref name="neg"/> = N del llamador.</summary>
    void Sub_C18EBE(bool neg)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18EBE); /* CIC00092 */
        if (neg) D4 = 0;
        else if (Wd(D4) > 0x63) D4 = SetW(D4, 0x63);
        D4 = SetW(D4, D4 + D4);
        A0 = 0xC089DC;
        D6 = SetW(D6, D6 - M.R16(A1 - 8));
        if (Wd(D6) == 0)
        {
            D6 = 0;
            D6 = SetW(D6, D6 - M.R16(A0 + Sx16(Wd(D4))));
            D6 = Sx16(D6);
            M.W16(A1 - 6, 0x7FFF);
        }
        else
        {
            D6 = (uint)((short)Wd(D6) * (short)M.R16(A0 + Sx16(Wd(D4))));
            D6 += D6;
            M.W16(A1 - 6, 0);
        }
        M.W16(A1 - 2, 0);
        M.W32(A1 - 0xC, D6);
    }

    /// <summary>C17E5C: programacion del chip en el key-on de capa: voz parada (CR|=3), K2/K1 = FFFF, ACC = muestra de la
    /// tabla $6E1C, regs 6..1 de la pagina alta = FFFF; modo D6; C187AA (LFO, filtro, volumen -> $D886); direcciones de la
    /// muestra (A6 = (1A,A4)), banco, CR/START/END/ACC; K2/K1 = $D886; un servicio inmediato (C18372) y LVOL/RVOL = $D88A.</summary>
    void Sub_C17E5C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17E5C); /* CIC00092 */
        A0 = 0x200000;
        M.W16(A0 + 0x1E, M.R16(A4 + 0xC));
        D0 = 0;
        M.W32(A0 + 0x10, D0);
        M.W16(A0, (uint)(M.R16(A0) | 3));                           // ori.w #3,(A0)
        D0 = 0xFFFFFFFF;
        M.W32(A0 + 0xC, D0);
        M.W16(A0, (uint)(M.R16(A0) | 0xC00));
        A1 = 0x6E1C;
        D1 = 0;
        D1 = SetB(D1, M.R8(A4 + 0xA2));
        D1 = SetW(D1, Wd(D1) << 3);
        D2 = M.R32(A1 + 4 + Sx16(Wd(D1)));
        M.W32(A0 + 0x14, D2);
        M.W16(A0 + 0x1E, (uint)(M.R16(A0 + 0x1E) | 0x20));          // ori.w #$20,($1e,A0)
        A1 = A0 + 0xE;
        D1 = SetW(D1, 5);
        do { A1 -= 2; M.W16(A1, D0); D1 = SetW(D1, D1 - 1); } while (Wd(D1) != 0xFFFF);
        D6 = SetB(D6, M.R8(A3 + 0x44));                             // C17EA4
        D6 = SetB(D6, D6 & 0xC0);
        D6 = SetW(D6, Wd(D6) << 4);
        A0 = Sx16(M.R16(A4 + 0x8C));
        D2 = SetB(D2, M.R8(A0 + 0x11));
        if ((byte)D2 >= 3)
        {
            // C17EBC (no ejercitada)
            if ((byte)D2 == 5) D2 = 3;
            else
            {
                D2 = SetB(D2, M.R8(A3 + 0x60));
                D2 = SetB(D2, D2 & 0x30);
                D2 = SetB(D2, (uint)((byte)D2 >> 4));
            }
        }
        D2 = SetW(D2, ((D2 & 0xFF) << 8) & 0x300);                  // C17ED0 move.b D2,-(A7) / move.w (A7)+,D2 / and #300
        D2 = SetW(D2, D2 + 0x100);
        D6 = SetW(D6, D6 | Wd(D2));
        Sub_C187AA();
        M.W8(A4 + 0x96, 0xFF);                                      // C17EE2
        A6 = M.R32(A4 + 0x1A);
        WW(0xD87A, 0);
        D0 = SetB(D0, M.R8(A3 + 0x6C));
        D0 = SetB(D0, D0 & 0x7F);
        if ((byte)D0 >= 0x54) { if (Zona54_C17F8A()) return; }    // C17EFC bcc C17F8A (00013 paso 5); true = C17FB6 -> C181D8
        else KeyOnNormal_C17F00();
        Chip_C1807E();
    }

    /// <summary>C17F8A: tecla de zona 54..6E: D3 = (2,A6) con la word baja &amp; FE00 (inicio alineado), D4 = (6,A6),
    /// D5 = (A,A6), D6.b = C0A734[(9,A6)]; sin arranque por velocidad ni modo inverso. Zona &gt;= 6F (C17FB6, bucle) y
    /// &gt;= 78 (C18010, tabla C1AE84) no ejercitadas en MAME: NoTraducido.</summary>
    bool Zona54_C17F8A()
    {
        if ((byte)D0 >= 0x78) { Zona78_C18010(); return false; }     // C17FB6 cmp #$78; bcc C18010
        if ((byte)D0 >= 0x6F)
        {
            // 00090 paso 4: C17FBE..C1800A (zona 6F..77): (96,A4)=FE, CR = 0B (bit2 segun pagina), (1E,A4) = (A,A6),
            // volumen 0x300001+2*pagina = (A2,A4)>>1; sin START/END/ACC; bra C181D8
            Gancho?.Invoke(0xC17FB6);
            M.W8(A4 + 0x96, 0xFE);
            D6 = SetB(D6, 0x0B);
            D7 = SetB(D7, M.R8(A4 + 0xD));
            A0 = 0x200000;
            M.W16(A0 + 0x1E, Wd(D7));
            D6 = (byte)D7 == 0 ? D6 & ~4u : D6 | 4u;
            M.W16(A0, Wd(D6));
            M.W32(A4 + 0x1E, M.R32(A6 + 0xA));
            D0 = SetB(D0, (uint)(M.R8(A4 + 0xA2) >> 1));
            D7 = 0; D7 = SetB(D7, M.R8(A4 + 0xD));
            M.W8(0x300001 + Sx16(Wd(D7) << 1), (byte)D0);
            Cola_C181D8();
            return true;
        }
        D3 = M.R32(A6 + 2);                                         // C17F92
        D3 = (D3 & 0xFFFF0000u) | (D3 & 0xFE00u);                   // and.w #$FE00,D3
        D4 = M.R32(A6 + 6);
        D5 = M.R32(A6 + 0xA);
        D0 = 0;
        D0 = SetB(D0, M.R8(A6 + 9));
        A0 = 0xC0A734;
        D6 = SetB(D6, M.R8(A0 + Sx16(Wd(D0))));                     // C17FAE; bra C1807E
        return false;
    }

    /// <summary>C18010..C1807C (00090 paso 4): zona &gt;= 78: D0=(72,A3), D1=min(D0+(70,A3),FA); D4/D5 de la tabla C1AE84
    /// (registros de 14 bytes, +2; marca 1DCAA07F = salto a la siguiente); bit7 de (6C,A3): inverso (D6=4B, D3=D5, D4+=800)
    /// o directo (D6=0B, D3=D4). Sigue en C1807E.</summary>
    void Zona78_C18010()
    {
        Gancho?.Invoke(0xC18010);
        D0 = 0; D0 = SetB(D0, M.R8(A3 + 0x72));
        D1 = 0; D1 = SetB(D1, M.R8(A3 + 0x70));
        D1 = SetW(D1, D1 + D0);
        if (Wd(D1) > 0xFA) D1 = SetW(D1, 0xFA);
        D0 = SetW(D0, (Wd(D0) * 0xE) & 0xFFFF);                      // mulu.w: long, pero <= FA*E cabe en word
        D0 &= 0xFFFF;
        D1 = (Wd(D1) * 0xEu);
        A0 = 0xC1AE84;
        D4 = M.R32(A0 + 2 + Sx16(Wd(D0)));
        if (D4 == 0x1DCAA07F)
        {
            D0 = SetW(D0, D0 + 0xE);
            D4 = M.R32(A0 + 2 + Sx16(Wd(D0)));
            if (Wd(D0) == Wd(D1)) D1 = SetW(D1, D1 + 0xE);
        }
        D5 = M.R32(A0 + 2 + Sx16(Wd(D1)));
        if (D5 == 0x1DCAA07F) D5 = M.R32(A0 + 0x14 + Sx16(Wd(D1)));
        if ((M.R8(A3 + 0x6C) & 0x80) != 0) { D6 = SetB(D6, 0x4B); D3 = D5; D4 += 0x800; }
        else { D6 = SetB(D6, 0x0B); D3 = D4; }
    }

    /// <summary>C17F00..C17F86: tecla de zona &lt; 54: fin/bucle de la muestra, arranque desplazado por velocidad
    /// ($D87A), modo inverso (bit7 de (6C,A3)) o modo C0A734[(9,A6)].</summary>
    void KeyOnNormal_C17F00()
    {
        D4 = M.R32(A6 + 6);                                         // C17F00
        D5 = M.R32(A6 + 0xA);
        D3 = D5;
        D3 -= M.R32(A6 + 2);
        D3 >>= 10;
        D0 = SetB(D0, M.R8(A3 + 0x70));
        D0 = SetW(D0, (uint)(sbyte)(byte)D0);
        D1 = 0;
        D1 = SetB(D1, M.R8(A4 + 8));
        D0 = (uint)((short)Wd(D0) * (short)Wd(D1));
        D1 = 0;
        D1 = SetB(D1, M.R8(A3 + 0x72));
        D1 = SetW(D1, Wd(D1) << 7);
        int s = (short)Wd(D0) + (short)Wd(D1);                      // add.w D1,D0; bgt
        D0 = SetW(D0, (uint)s);
        if (s > 0)
        {
            // C17F30 (no ejercitada): punto de arranque desplazado por velocidad
            WW(0xD87A, Wd(D0));
            int s2 = (short)Wd(D0) * 2;
            D0 = SetW(D0, (uint)s2);
            if (s2 > 32767) D0 = SetW(D0, 0x7FFF);                  // bvc
            D3 = (uint)((short)Wd(D3) * (short)Wd(D0));
            D3 = (uint)((int)D3 >> 5);
        }
        else D3 = 0;
        if ((M.R8(A3 + 0x6C) & 0x80) != 0)
        {
            // C17F48: reproduccion inversa (modo 43). Ejercitada por la traza 110 (00062 paso 5).
            Gancho?.Invoke(0xC17F48);                               // 00062 diagnostico (null por defecto)
            D6 = SetB(D6, 0x43);
            D4 = M.R32(A6 + 2);
            D2 = D4;
            D3 = (uint)-(int)D3;
            D3 += D5;
            if (D3 < D4) { D3 = D4 + 0x190; Gancho?.Invoke(0xC17F5A); }   // C17F5A: piso
        }
        else
        {
            D0 = 0;                                                 // C17F64
            D0 = SetB(D0, M.R8(A6 + 9));
            A0 = 0xC0A734;
            D6 = SetB(D6, M.R8(A0 + Sx16(Wd(D0))));
            D2 = M.R32(A6 + 2);
            D3 += D2;
            if (D3 > D5) { D3 = D5; D3 -= 0x64; }
        }
    }

    /// <summary>C180EA..C181D0 ($D87A != 0): busqueda de cruce por cero. Hasta 8 pasos: pagina |= $20, lee (C,A0) = reg 6 de
    /// pagina alta = O1(n-1) de la voz; si |O1| &lt; $800 termina; si no ACC += D1 y D1 /= 2 (signo segun $D87A y $D87C),
    /// guardando en A1 el ACC del menor |O1| ($D87E). Luego ACC = ($6E1C + (A2,A4)*8 + 4), D3 recortado a [D2,D5],
    /// C18372 con D3 = 0, (C,A0) = $D886 y ACC = D3. Los retardos dbra ($16/$19/$1C) no se modelan (sin ciclos); la lectura
    /// del chip devuelve lo que entregue el Bus (ver Bus.LeerEs5505).</summary>
    void BuscarCruce_C180EA()
    {
        D1 = 0x10000;                                               // C180EA
        if ((short)Wd(D0) > 0x4000) D1 = (uint)-(int)D1;            // C180F0 ble / C180F6 neg.l
        D0 = 7;                                                     // C180F8
        WW(0xD87E, 0x7FFF);
        D7 = SetW(D7, 0xFFFF);                                      // C18100/C18104 dbra $16 (retardo)
        M.W16(A0 + 0x1E, (uint)(M.R16(A0 + 0x1E) | 0x20));          // C18108
        D6 = SetW(D6, M.R16(A0 + 0xC));                             // C1810E
        bool sale = (short)Wd(D6) < 0 ? (short)Wd(D6) > -0x800 : (short)Wd(D6) < 0x800;
        while (!sale)
        {
            M.W16(A0 + 0x1E, (uint)(M.R16(A0 + 0x1E) & 0x1F));      // C1812A
            D3 += D1;
            M.W32(A0 + 0x14, D3);
            WW(0xD87C, D6);                                         // C18136
            if ((short)Wd(D6) < 0) D6 = SetW(D6, (uint)-(short)Wd(D6));
            if ((short)Wd(D6) < (short)RW(0xD87E))                  // C1813E bge
            {
                WW(0xD87E, D6);
                A1 = D3 - D1;
            }
            D1 = (uint)((int)D1 >> 1);                              // C18156
            D7 = SetW(D7, 0xFFFF);                                  // C18158 dbra $19/$1C (retardo)
            M.W16(A0 + 0x1E, (uint)(M.R16(A0 + 0x1E) | 0x20));      // C1815C
            D6 = SetW(D6, M.R16(A0 + 0xC));
            if ((short)Wd(D6) < 0)
            {
                if ((short)RW(0xD87C) >= 0) D1 = (uint)-(int)D1;    // C18168
                sale = (short)Wd(D6) > -0x800;
            }
            else
            {
                if ((short)RW(0xD87C) < 0) D1 = (uint)-(int)D1;     // C1817C
                sale = (short)Wd(D6) < 0x800;
            }
            if (sale) break;
            D0 = SetW(D0, Wd(D0) - 1);                              // C1818E dbra
            if (Wd(D0) == 0xFFFF) { D3 = A1; break; }               // C18192
        }
        M.W16(A0 + 0x1E, (uint)(M.R16(A0 + 0x1E) & 0x1F));          // C18194
        A1 = 0x6E1C;
        D1 = 0;
        D1 = SetB(D1, M.R8(A4 + 0xA2));
        D1 = SetW(D1, Wd(D1) << 3);
        M.W32(A0 + 0x14, M.R32(A1 + Sx16(Wd(D1)) + 4));             // C181A6
        if (D3 < D2) D3 = D2;                                       // C181AC bcc
        if (D3 > D5) D3 = D5;                                       // C181B2 bls
        uint pila = D3;                                             // C181B8
        D3 = 0;
        Sub_C18372();
        A0 = 0x200000;                                              // C181C0
        M.W32(A0 + 0xC, RL(0xD886));
        M.W32(A0 + 0x14, pila);                                     // C181CC
    }

    /// <summary>C1807E..C18228: banco por (A2,A4) bit0 -> bit 28 de las direcciones, registros del chip (CR, START, END,
    /// ACC), C181D2/C18372 y volumenes de rampa.</summary>
    void Chip_C1807E()
    {
        D0 = SetB(D0, M.R8(A4 + 0xA2));
        bool c = (D0 & 1) != 0;
        D0 = SetB(D0, (uint)((byte)D0 >> 1));
        if (c) { D2 |= 1u << 28; D3 |= 1u << 28; D4 |= 1u << 28; D5 |= 1u << 28; }
        if ((D3 & (1u << 29)) != 0) D6 |= 4;                        // C18096
        D3 = SetB(D3, 0);
        D7 = 0;
        D7 = SetB(D7, M.R8(A4 + 0xD));
        M.W8(0x300001 + Sx16(Wd(D7) << 1), (byte)D0);
        A0 = 0x200000;
        M.W16(A0 + 0x1E, D7);
        D6 = (byte)D7 == 0 ? D6 & ~4u : D6 | 4u;
        M.W16(A0, D6);
        M.W32(A0 + 4, D4);
        M.W32(A0 + 8, D5);
        M.W32(A0 + 0x14, D3);
        M.W16(A0, D6);
        D0 = SetW(D0, RW(0xD87A));
        if (Wd(D0) != 0) BuscarCruce_C180EA();
        else
        {
            M.W32(A0 + 0xC, RL(0xD886));                            // C181D2
            Cola_C181D8();
            return;
        }
        Cola_C181E4();
    }

    /// <summary>C181D8: D3 = 0, servicio C18372 y C181E4.</summary>
    void Cola_C181D8()
    {
        D3 = 0;                                                     // C181D8
        Sub_C18372();
        A0 = 0x200000;
        Cola_C181E4();
    }

    /// <summary>C181E4..C18226: bucle por (96,A4) != FF y volumenes de rampa.</summary>
    void Cola_C181E4()
    {
        if (M.R8(A4 + 0x96) != 0xFF)                                // C181E4
        {
            // C181EC (no ejercitada): bucle desde (1E,A4)
            D0 = M.R32(A4 + 0x1E);
            if ((int)D0 < 0)
            {
                M.W32(A0 + 4, D0);
                D0 = M.R32(A0 + 8);
                D0 = SetW(D0, D0 & 0xFE00);
                M.W32(A0 + 0x14, D0);
                M.W16(A0, (uint)(M.R16(A0) | 0x40));
            }
            else
            {
                M.W32(A0 + 8, D0);
                D0 = M.R32(A0 + 4);
                D0 = SetW(D0, D0 & 0xFE00);
                M.W32(A0 + 0x14, D0);
            }
            M.W16(A0, (uint)(M.R16(A0) & 0xFFDF));
        }
        M.W32(A0 + 0xC, RL(0xD886));                                // C1821C
        M.W32(A0 + 0x10, RL(0xD88A));
    }

    /// <summary>C18372: servicio de la voz A4 con D3 = (C,A4) (o 0 desde el key-on): bit4 -> liberacion (C18380);
    /// (7,A4) = 4 -> SFX (C1971C); si no -> voz de musica/capa (C183BE).</summary>
    void Sub_C18372()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18372); /* CIC00092 */
        A3 = M.R32(A4 + 0x16);
        A2 = Sx16(M.R16(A4 + 0x10));
        if ((D3 & 0x10) != 0) { Sub_C18380(); return; }
        if (M.R8(A4 + 7) != 4) { Sub_C183BE(); return; }
        Sub_C1971C();
    }

    /// <summary>C18380 (00016): servicio de voz con (C,A4) bit4. bit5 = 1 (estado 0x30 de C182B8, no ejercitado): pagina de la
    /// voz y STOP0 del CR = 1 -> C1789A (libera). bit5 = 0 (estado 0x12 del robo C17978 + key-on diferido C17E08): bclr #4,
    /// key-on completo C17E5C, CR &amp;= FFFC (arranca la voz) y bra C18360 (atiende la siguiente voz del anillo).</summary>
    void Sub_C18380()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18380); /* CIC00092 */
        if ((D3 & 0x20) != 0)
        {
            M.W16(0x20001E, M.R16(A4 + 0xC));
            if ((M.R8(0x200001) & 1) != 0) Sub_C1789A();            // bne C1789A
            return;
        }
        M.W8(A4 + 0xC, (byte)(M.R8(A4 + 0xC) & ~0x10));               // C1839E
        Sub_C17E5C();
        M.W16(0x200000, (uint)(M.R16(0x200000) & 0xFFFC));          // C183A8
        Sub_C18360();                                               // bra C18360
    }

    /// <summary>C18A5C (00014 paso 5): servicio ATRASADO de voz de musica (C18A2E): solo las tres envolventes de C183BE (la
    /// tercera puede terminar la voz: C1789A), deriva (A4+4A).w += C08AA4[(68,A3)] y limpieza de la rampa de software (22,A4);
    /// no escribe el chip. "add.l (A1),D0" inicial muerta (RAREZA). Rama (98,A4) != 0 no ejecutada por MAME en 153.</summary>
    void Sub_C18A5C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18A5C); /* CIC00092 */
        Gancho?.Invoke(0xC18A5C);                                   // 00090 p3 (diagnostico)
        D7 = 0;
        A1 = A4 + 0x3E;
        D0 += M.R32(A1);                                            // RAREZA: suma muerta
        WB(0xD878, 0);
        if (AcumularEnvolvente()) { A5 = A3; A6 = A4 + 0x28; Sub_C18C3A(); }
        if (AcumularEnvolvente()) { A5 = A3 + 0x14; A6 = A4 + 0x30; Sub_C18C3A(); }
        WB(0xD878, RB(0xD878) | 0x80);                              // tas $d878.w
        if (AcumularEnvolvente())
        {
            A5 = A3 + 0x28; A6 = A4 + 0x38;
            if (Sub_C18C3A()) { Sub_C1789A(); return; }             // bcc / bra C1789A
        }
        A1 += 6;                                                    // C18AB4
        D1 = 0;
        D1 = SetB(D1, M.R8(A3 + 0x68));
        A0 = 0xC08AA4;
        D1 = SetW(D1, D1 + D1);
        D1 = SetW(D1, M.R16(A0 + Sx16(Wd(D1))));
        D1 = SetW(D1, D1 + M.R16(A1));
        M.W16(A1, D1); A1 += 2;
        D1 = SetW(D1, M.R16(A4 + 0x98));
        if (Wd(D1) != 0)                                            // C18AD0 beq C18B0A
        {
            // 00090 paso 2: rampa de software (98,A4): (9A) += (98), tope (9C); bpl -> subida (C18AF0), si no bajada (C18AD4)
            Gancho?.Invoke(0xC18AD2);
            bool subida = (short)Wd(D1) >= 0;
            D1 = SetW(D1, D1 + M.R16(A4 + 0x9A));
            M.W16(A4 + 0x9A, Wd(D1));
            short v = (short)Wd(D1), tope = (short)M.R16(A4 + 0x9C);
            if (subida ? v >= tope : v < tope)                      // C18AFC blt / C18AE0 bge
            {
                M.W16(A4 + 0x98, 0);
                D1 = SetW(D1, M.R16(A4 + 0x9C));
                M.W16(A4 + 0x9A, Wd(D1));
            }
        }
        A0 = Sx16(M.R16(A4 + 0x22));                                // C18B0A
        M.W32(A0, 0);
        M.W32(A0 + 0x100, 0);
    }

    /// <summary>C183BE: servicio por tick de voz de musica/capa (pasos 8-9 de 00011).</summary>
    void Sub_C183BE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC183BE); /* CIC00092 */
        Gancho?.Invoke(0xC183BE);
        A0 = Sx16(M.R16(A4 + 0x8C));
        WW(0xD872, M.R16(A0 - 6));
        if (!((sbyte)(byte)D3 > 2) && M.R8(A0 + 0x11) == 4) WB(0xD8C6, 0x80);   // cmp.b #2,D3; bgt
        // velocidad viva (C183DC..C1840C)
        A1 = Sx16(M.R16(A4 + 0xA));
        D0 = SetB(D0, M.R8(A1));
        if ((sbyte)M.R8(A0 + 0x13) < 0 && M.R8(A2 + 0x16) != 0)
        {
            if ((sbyte)(byte)D0 < (sbyte)M.R8(A4 + 0xA6)) D0 = SetB(D0, M.R8(A4 + 0xA6));   // C183F0 (no ejercitada)
        }
        else if ((sbyte)(byte)D0 < (sbyte)M.R8(A4 + 0xA6))
        {
            // C18402 (no ejercitada): caida de 4 por tick hasta la velocidad actual
            int r = (sbyte)M.R8(A4 + 0xA6) - 4;
            D0 = r > 0 ? SetB(D0, (uint)r) : 0;
            M.W8(A4 + 0xA6, (byte)D0);
        }
        M.W8(A4 + 0xA4, (byte)D0);                                  // C18410
        D1 = SetB(D1, D0);
        int s = (sbyte)(byte)D0 + (sbyte)M.R8(A2 + 0xC);
        D0 = SetB(D0, (uint)s);
        if (s < -128 || s > 127) D0 = 0x7F;                         // bvc / moveq #$7f
        WB(0xD86E, D0);
        s = (sbyte)(byte)D1 + (sbyte)M.R8(A4 + 9);
        D1 = SetB(D1, (uint)s);
        if (s < -128 || s > 127)
        {
            D1 = SetB(D1, 0x7F);                                    // C18428 (no ejercitada)
            D0 = SetB(D0, M.R8(A4 + 9));
            D0 = SetB(D0, D0 - 1);
            M.W8(A4 + 9, (byte)D0);
        }
        WB(0xD870, D1);                                             // C18436
        D7 = 0;
        WB(0xD878, 0);
        // envolventes (C18440..C1848E)
        A1 = A4 + 0x3E;
        if (AcumularEnvolvente()) { A5 = A3; A6 = A4 + 0x28; Sub_C18C3A(); }
        if (AcumularEnvolvente()) { A5 = A3 + 0x14; A6 = A4 + 0x30; Sub_C18C3A(); }
        WB(0xD878, RB(0xD878) | 0x80);                              // tas $d878.w
        if (AcumularEnvolvente())
        {
            A5 = A3 + 0x28; A6 = A4 + 0x38;
            if (Sub_C18C3A()) { Sub_C1789A(); return; }             // bcc / bra C1789A
        }
        // afinacion (C18490..C185BE)
        Sub_C188D8();
        D1 = SetB(D1, M.R8(A3 + 0x42));
        D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        D0 = (uint)((short)Wd(D0) * (short)Wd(D1));
        A0 = 0xC0A46C;
        D1 = 0;
        D1 = SetB(D1, M.R8(A3 + 0x46));
        if ((sbyte)(byte)D1 < 0)
        {
            D1 = SetB(D1, (uint)-(int)(byte)D1);                    // C184AA (no ejercitada)
            D1 = SetW(D1, D1 + D1);
            D1 = SetW(D1, M.R16(A0 + Sx16(Wd(D1))));
            D1 = SetW(D1, (uint)-(int)Wd(D1));
        }
        else
        {
            D1 = SetW(D1, D1 + D1);
            D1 = SetW(D1, M.R16(A0 + Sx16(Wd(D1))));
        }
        A0 = Sx16(M.R16(A1)); A1 += 2;                              // C184BC
        D1 = (uint)((short)Wd(D1) * (short)M.R16(A0));
        D1 = (uint)((int)D1 >> 4);
        D0 += D1;
        D1 = SetW(D1, M.R16(A1)); A1 += 2;
        M.W16(A1, M.R16(A1) - 1u); bool cero = M.R16(A1) == 0; A1 += 2;   // subq.w #1,(A1)+
        if (cero)
        {
            D1 = 0;                                                 // C184CA: nuevo periodo del generador
            D1 = SetB(D1, M.R8(A3 + 0x64));
            D1 = SetB(D1, D1 & 0xF0);
            D1 = SetB(D1, (uint)((byte)D1 >> 1));
            uint t = (byte)D1;
            D1 = SetB(D1, (uint)((byte)D1 >> 4));
            D1 = SetB(D1, D1 | t);
            D1 = SetW(D1, (uint)-(int)Wd(D1));
            D1 = SetW(D1, Wd(D1) & 0x7F);
            M.W8(A4 + 0x75, (byte)D1);
            D1 = SetW(D1, RW(0xD880));
            WW(0xD882, RW(0xD882) + Wd(D1));
            D1 = SetW(D1, D1 + RW(0xD882));
            WW(0xD880, Wd(D1));
            M.W16(A4 + 0x72, D1);
        }
        D4 = SetW(D4, D1);                                          // C184FA
        D4 = SetW(D4, (uint)((short)Wd(D4) >> 4));
        s = (short)Wd(D4) + (short)M.R16(A1);
        D4 = SetW(D4, (uint)s);
        if (s > 32767) M.W16(A1, 0x7FFF);                           // bvc / bpl
        else if (s < -32768) M.W16(A1, 0x8000);
        else M.W16(A1, D4);
        A1 += 2;
        D1 = SetW(D1, M.R16(A4 + 0x42));                            // C18512
        D2 = SetB(D2, M.R8(A3 + 0xC));
        D2 = SetB(D2, D2 & 0x7F);
        D2 = SetW(D2, D2 << 8);
        D1 = SetW(D1, D1 - D2);
        D2 = SetB(D2, M.R8(A3 + 0x40));
        D2 = SetW(D2, (uint)(sbyte)(byte)D2);
        D1 = (uint)((short)Wd(D1) * (short)Wd(D2));
        D0 += D1;
        D1 = SetW(D1, M.R16(A1)); A1 += 2;
        D2 = 0;
        D2 = SetB(D2, RB(0xCF64));
        bool rueda = true;
        if (Wd(D2) > 0xC)
        {
            D2 = SetW(D2, D2 - 0xC);                                // C1853A (no ejercitada)
            D0 = SetB(D0, M.R8(A4 + 0xC));
            rueda = (byte)D0 == 2 || (byte)D0 == 0xC;
        }
        if (rueda)
        {
            D1 = SetW(D1, M.R16(A2 + 0xA));                         // C18552
            D1 = SetB(D1, M.R8(A2 + 0xA));
            D1 = SetB(D1, D1 << 1);
            if ((sbyte)(byte)D1 >= 0)
            {
                D1 = SetB(D1, 0);                                   // (no ejercitada)
                D1 = SetW(D1, D1 - 0x4000);
            }
            else
            {
                D1 = SetW(D1, D1 - 0x4080);
                D1 = SetB(D1, D1 + D1);
            }
            M.W16(A1 - 2, D1);
        }
        D1 = (uint)((short)Wd(D1) * (short)Wd(D2));                 // C18570
        D0 = (uint)((int)D0 >> 4);
        D0 += D1;
        D0 = (uint)((int)D0 >> 6);
        D0 = SetW(D0, D0 + RW(0xD816));
        D1 = SetW(D1, M.R16(A4 + 0x98));                            // portamento
        if (Wd(D1) != 0)
        {
            // C18582.. (no ejercitada)
            bool neg = (short)Wd(D1) < 0;
            D1 = SetW(D1, D1 + M.R16(A4 + 0x9A));
            M.W16(A4 + 0x9A, D1);
            short a = (short)Wd(D1), b = (short)M.R16(A4 + 0x9C);
            if (neg ? a < b : a >= b)
            {
                if (!neg) M.W16(A4 + 0x98, 0);
                D1 = SetW(D1, M.R16(A4 + 0x9C));
                M.W16(A4 + 0x9A, D1);
                if (neg) M.W16(A4 + 0x98, 0);
            }
        }
        else
        {
            D1 = SetW(D1, M.R16(A4 + 0x9C));                        // C185B2
            M.W16(A4 + 0x9A, D1);
        }
        D0 = SetW(D0, D0 + D1);                                     // C185BA
        D0 = SetW(D0, D0 + M.R16(A1)); A1 += 2;
        WW(0xD884, Wd(D0));
        // filtro 1 (C185C2..C1861E)
        D0 = SetB(D0, M.R8(A3 + 0x4C));
        D0 = SetW(D0, (uint)(sbyte)(byte)D0);
        D0 = (uint)((short)Wd(D0) * (short)M.R16(A4 + 0x4E));
        D1 = SetB(D1, M.R8(A3 + 0x50));
        D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        A0 = Sx16(M.R16(A1)); A1 += 2;
        D1 = (uint)((short)Wd(D1) * (short)M.R16(A0));
        D0 += D1;
        D0 <<= 4;
        D0 = Swap(D0);
        D0 = SetW(D0, D0 + M.R16(A1)); A1 += 2;
        D1 = SetB(D1, M.R8(A3 + 0x48));
        D1 = SetW(D1, Wd(D1) & 0x7F);
        D1 = SetW(D1, Wd(D1) << 3);
        D0 = SetW(D0, D0 + D1);
        D0 = Pinza7FE(D0);
        A5 = 0xC08E6C;                                              // C185FC
        D1 = SetW(D1, M.R16(A5 + Sx16(Wd(D0))));
        D1 = SetW(D1, D1 << 4);
        D7 = SetB(D7, RB(0xD89A));
        D0 = SetW(D0, M.R16(A1));
        M.W16(A1, D1); A1 += 2;
        D1 = Rampa4(D1, D0);
        A6 = Sx16(M.R16(A4 + 0x22));
        M.W16(A6 + 0x102, D1);
        M.W16(A6 + 0x106, D0);
        // filtro 2 (C18622..C1867A)
        D0 = SetB(D0, M.R8(A3 + 0x56));
        D0 = SetW(D0, (uint)(sbyte)(byte)D0);
        D0 = (uint)((short)Wd(D0) * (short)M.R16(A4 + 0x4E));
        D1 = SetB(D1, M.R8(A3 + 0x50));
        D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        A0 = Sx16(M.R16(A1)); A1 += 2;
        D1 = (uint)((short)Wd(D1) * (short)M.R16(A0));
        D0 += D1;
        D0 <<= 4;
        D0 = Swap(D0);
        D0 = SetW(D0, D0 + M.R16(A1)); A1 += 2;
        D1 = SetB(D1, M.R8(A3 + 0x52));
        D1 = SetW(D1, Wd(D1) & 0x7F);
        D1 = SetW(D1, Wd(D1) << 3);
        D0 = SetW(D0, D0 + D1);
        D0 = Pinza7FE(D0);
        D0 = SetW(D0, D0 + M.R16(A1)); A1 += 2;                     // C1865C
        D1 = SetW(D1, M.R16(A5 + Sx16(Wd(D0))));
        D1 = SetW(D1, D1 << 4);
        D0 = SetW(D0, M.R16(A1));
        M.W16(A1, D1); A1 += 2;
        D1 = Rampa4(D1, D0);
        if ((short)M.R16(A6 + 0x102) < 0) D1 = SetW(D1, D1 - 1);
        M.W16(A6 + 0x100, D1);
        M.W16(A6 + 0x104, D0);
        // volumen (C1867E..C1869A): rampa de software (nuevo - actual) >> $D89A
        Sub_C1893A();
        D1 = RampaVol(D1, M.R16(A6 + 4), D7);
        D2 = RampaVol(D2, M.R16(A6 + 6), D7);
        M.W16(A6 + 2, D2);
        if ((short)Wd(D2) < 0) D1 = SetW(D1, D1 - 1);
        M.W16(A6, D1);
        // chip (C1869C..C187A8)
        A6 = 0x200000;
        M.W16(A6 + 0x1E, M.R16(A4 + 0xC));
        D6 = SetW(D6, 0);
        A5 = M.R32(A4 + 0x1A);
        D1 = SetB(D1, M.R8(A5 + 9));
        if ((sbyte)(byte)D1 < 0)
        {
            // C186B6 (no ejercitada): fin de bucle por afinacion
            D0 = SetB(D0, M.R8(A3 + 0x70));
            D0 = SetW(D0, (uint)(sbyte)(byte)D0);
            A0 = Sx16(M.R16(A4 + 0x94));
            D0 = (uint)((short)Wd(D0) * (short)M.R16(A0));
            D0 = (uint)((int)D0 >> 7);
            s = (short)Wd(D0) + (short)(M.R8(A3 + 0x72) << 8);
            D0 = SetW(D0, (uint)s);
            if ((short)Wd(D0) < 0) D0 = s < -32768 || s > 32767 ? SetW(D0, 0x7FFF) : 0;
            D0 = (uint)((short)Wd(D0) * (short)M.R16(A5 + 2));
            D0 = Swap(D0);
            D6 = SetW(D6, D0);
            A0 = 0xC09E6C;
            D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
            D0 = SetW(D0, D0 & 0xFFFE);
            if ((short)Wd(D0) < 0)
            {
                D0 = SetW(D0, D0 + 0x600);
                D0 = SetW(D0, M.R16(A0 + Sx16(Wd(D0))));
                D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
            }
            else if (Wd(D0) < 0x600) D0 = SetW(D0, M.R16(A0 + Sx16(Wd(D0))));
            else
            {
                D0 = SetW(D0, D0 - 0x600);
                D0 = SetW(D0, M.R16(A0 + Sx16(Wd(D0))));
                D0 = SetW(D0, D0 << 1);
            }
            D1 = M.R32(A5 + 6);                                     // C18712
            D2 = M.R32(A5 + 0xA);
            D3 = D2;
            D2 -= D1;
            D2 >>= 4;
            D2 = Wd(D2) * Wd(D0);
            D2 >>= 6;
            D3 -= D2;
            M.W32(A6 + 4, D3);
        }
        else if ((M.R8(A6 + 1) & 1) != 0 && (M.R8(A6 + 1) & 2) == 0 && (M.R8(A3 + 0x38) & 0x80) == 0 && M.R8(A4 + 0x15) == 0)
        {
            Sub_C1789A();                                           // C1874A: muestra terminada -> fin de voz
            return;
        }
        D0 = SetW(D0, RW(0xD884));                                  // C1874E
        D0 = SetW(D0, D0 + D6);
        if ((short)Wd(D0) < 0)
        {
            if ((short)Wd(D0) < unchecked((short)0xB800)) D0 = SetW(D0, 0xB800);
            D1 = SetW(D1, 0);
            do { D1 = SetW(D1, D1 + 1); D0 = SetW(D0, D0 + 0xC00); } while ((short)Wd(D0) < 0);
            D0 = SetW(D0, Wd(D0) >> 1);
            D0 = SetW(D0, D0 & 0xFFFE);
            A0 = 0xC09E6C;
            D0 = SetW(D0, M.R16(A0 + Sx16(Wd(D0))));
            D0 = SetW(D0, Wd(D0) >> (int)(D1 & 63));
        }
        else
        {
            if ((short)Wd(D0) > 0x5400) D0 = SetW(D0, 0x5400);      // C1877E (no ejercitada)
            D1 = SetW(D1, 0xFFFF);
            do { D1 = SetW(D1, D1 + 1); D0 = SetW(D0, D0 - 0xC00); } while ((short)Wd(D0) >= 0);
            D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
            D0 = SetW(D0, D0 & 0xFFFE);
            A0 = 0xC0A46C;
            D0 = SetW(D0, M.R16(A0 + Sx16(Wd(D0))));
            D0 = SetW(D0, Wd(D0) << (int)(D1 & 63));
        }
        M.W16(A6 + 2, D0);                                          // C187A4: FC
    }

    /// <summary>move.l (A1)+,D0; add.l (A1),D0; move.l D0,(A1)+; cmp.l (A1)+,D0; bmi: tasa + nivel -&gt; nivel; true si alcanzo
    /// el destino (resultado de la resta no negativo).</summary>
    bool AcumularEnvolvente()
    {
        D0 = M.R32(A1); A1 += 4;
        D0 += M.R32(A1);
        M.W32(A1, D0); A1 += 4;
        bool alcanzado = (int)(D0 - M.R32(A1)) >= 0;
        A1 += 4;
        return alcanzado;
    }

    /// <summary>bpl -&gt; add.w D0,D0 con tope 7FE; si negativo moveq #0 (C185EA..C185F8 / C1864A..C18658).</summary>
    static uint Pinza7FE(uint d0)
    {
        if ((short)Wd(d0) < 0) return 0;
        d0 = SetW(d0, d0 + d0);
        return Wd(d0) > 0x7FE ? SetW(d0, 0x7FE) : d0;
    }

    /// <summary>sub.w D0,D1; roxr.w #1,D1 (X = prestamo); asr.w #1,D1: (nuevo - viejo) / 4 con 17 bits.</summary>
    static uint Rampa4(uint d1, uint d0)
    {
        bool x = Wd(d1) < Wd(d0);
        uint r = (Wd(d1) - Wd(d0)) & 0xFFFF;
        r = (r >> 1) | (x ? 0x8000u : 0);
        return SetW(d1, (uint)((short)r >> 1));
    }

    /// <summary>sub.w (n,A6),Dn; roxr.w #1,Dn; asr.w D7,Dn.</summary>
    static uint RampaVol(uint d, uint actual, uint d7)
    {
        bool x = Wd(d) < Wd(actual);
        uint r = (Wd(d) - Wd(actual)) & 0xFFFF;
        r = (r >> 1) | (x ? 0x8000u : 0);
        int n = (int)(d7 & 63);
        return SetW(d, (uint)((short)r >> Math.Min(n, 15)));
    }

    /// <summary>C18C3A: tramo de envolvente alcanzado: des-invierte el destino, nivel = destino y salta a C18C56 + (A6)
    /// (maquina de estados). Devuelve el bit C del 68000 al volver (true = envolvente terminada).</summary>
    bool Sub_C18C3A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18C3A); /* CIC00092 */
        FinTramo();                                                 // tst.l (-$c,A1); bgt; eori.w #$8000,(-$4,A1)
        M.W32(A1 - 8, M.R32(A1 - 4));
        uint estado = M.R16(A6);
        switch (estado)
        {
            case 0: Sub_C18C56(); return false;                     // (no ejercitada) reinicio
            case 0xDA:                                              // C18D30 (no ejercitada): caida tras el pico
                D6 = SetW(D6, M.R16(A1 - 8));
                D6 = SetW(D6, D6 + 0x1400);
                M.W16(A1 - 4, D6);
                D4 = SetW(D4, M.R16(A4 + 0x12));
                Sub_C18EBE((short)Wd(D4) < 0);                      // C18D40
                M.W16(A6, 0x102);
                FinTramo();
                return false;
            case 0x102:                                             // C18D58: decaimiento 1
                Tramo(8, 6, 0x134);
                return false;
            case 0x134:                                             // C18D8A: decaimiento 2
                Tramo(0xC, 0xA, 0x166);
                return false;
            case 0x166:                                             // C18DBC: sostenido
                if ((M.R8(A5 + 0x10) & 0x40) != 0) return Liberacion_C18E6A();
                if ((M.R8(A5 + 0x10) & 0x80) != 0)                  // C18DCE (00015): bucle de la envolvente
                {
                    D6 = SetB(D6, M.R8(A5 + 4));
                    D6 = SetW(D6, Wd(D6) & 0x7F);
                    D6 = Wd(D6) * M.R16(A6 + 4);
                    M.W16(A1 - 4, D6);
                    D4 = SetW(D4, D4 + M.R16(A6 + 2));              // RAREZA: suma muerta (C18CCE recarga D4)
                    if (RB(0xD878) != 0 && (M.R8(A3 + 0x6C) & 0x7F) < 0x54)
                        throw new NoTraducido(0xC18DF6, "C18DCE: $D878 != 0 (reescritura START del ES5505)");
                    Tramo_C18CCE();
                    return false;
                }
                M.W32(A1 - 0xC, 0);                                 // C18E30
                FinTramo();
                M.W16(A6, 1);
                return M.R8(A1 - 8) == 0;                           // ori #1,CCR si el nivel alto es 0
            case 0x246:                                             // C18E9C: fin de la liberacion
                M.W16(A1 - 0xC, 0);
                M.W16(A1 - 4, 0);
                FinTramo();
                M.W16(A6, 0x266);
                return true;
            case 0x266: return false;                               // C18EBC: rts (C = 0 del move.l)
            default: throw new NoTraducido(0xC18C56 + estado, $"estado de envolvente {estado:X} (salto a direccion no prevista)");
        }
    }

    /// <summary>C18D58/C18D8A: destino (-4,A1) = (nivel,A5)&amp;7F * (4,A6); tasa D4 = (tasa,A5)&amp;7F + (2,A6) (C18EBE con N del
    /// add.w); invierte destino si tasa &lt;= 0; estado siguiente.</summary>
    void Tramo(int nivel, int tasa, uint siguiente)
    {
        D6 = SetB(D6, M.R8(A5 + (uint)nivel));
        D6 = SetW(D6, Wd(D6) & 0x7F);
        D6 = Wd(D6) * M.R16(A6 + 4);
        M.W16(A1 - 4, D6);
        D4 = SetB(D4, M.R8(A5 + (uint)tasa));
        D4 = SetW(D4, Wd(D4) & 0x7F);
        D4 = SetW(D4, D4 + M.R16(A6 + 2));
        Sub_C18EBE((short)Wd(D4) < 0);
        FinTramo();
        M.W16(A6, siguiente);
    }

    /// <summary>C18E6A: liberacion: destino 0, tasa (E,A5)&amp;7F (C18EBE), estado 246; C = nivel alto == 0.</summary>
    bool Liberacion_C18E6A()
    {
        D6 = 0;
        M.W16(A1 - 4, D6);
        D4 = SetB(D4, M.R8(A5 + 0xE));
        D4 = SetW(D4, Wd(D4) & 0x7F);
        A0 = Sx16(M.R16(A4 + 0x8C));
        Sub_C18EBE(false);                                          // N del and.w #$7f
        FinTramo();
        M.W16(A6, 0x246);
        return M.R8(A1 - 8) == 0;
    }

    /// <summary>C18E54: liberacion de una envolvente (nota OFF): (10,A5) bit6 = 0 -> invierte destino si tasa &lt;= 0 y
    /// C18E6A; bit6 = 1 -> nada.</summary>
    void Sub_C18E54()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18E54); /* CIC00092 */
        if ((M.R8(A5 + 0x10) & 0x40) != 0) return;
        FinTramo();                                                 // C18E5E
        Liberacion_C18E6A();
    }

    /// <summary>C17904: nota OFF de voz de musica/capa: C18E54 sobre las 3 envolventes.</summary>
    void Liberar_C17904()
    {
        A6 = A4 + 0x28; A5 = A3; A1 = A4 + 0x4A; Sub_C18E54();
        A6 = A4 + 0x30; A5 = A3 + 0x14; A1 = A4 + 0x56; Sub_C18E54();
        A6 = A4 + 0x38; A5 = A3 + 0x28; A1 = A4 + 0x62; Sub_C18E54();
    }

    /// <summary>C187AA: $D86E = ((A,A4) apuntado + (C,A2)) / 2, $D872, (74,A4) = -(64,A3) nib alto*9/8 &amp; 7F, generador
    /// $D880/$D882 -> (72)/(76); LFO (C188D8); filtro (80,A4)/(106,(22)) y (88)/(104) por C08E6C; volumen L/R (C1893A) en
    /// (4)/(6,(22)); $D886..$D88C = filtro2, filtro1, L, R; PAGE = voz.</summary>
    void Sub_C187AA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC187AA); /* CIC00092 */
        A3 = M.R32(A4 + 0x16);
        A2 = Sx16(M.R16(A4 + 0x10));
        A0 = Sx16(M.R16(A4 + 0xA));
        D0 = SetB(D0, M.R8(A0));
        M.W8(A4 + 0xA4, (byte)D0);
        D0 = SetB(D0, D0 + M.R8(A2 + 0xC));
        D0 = SetB(D0, (uint)((byte)D0 >> 1));
        WB(0xD86E, D0);
        A0 = Sx16(M.R16(A4 + 0x8C));
        WW(0xD872, M.R16(A0 - 6));
        D0 = 0;
        D0 = SetB(D0, M.R8(A3 + 0x64));
        D0 = SetB(D0, D0 & 0xF0);
        D0 = SetB(D0, (uint)((byte)D0 >> 1));
        uint t = (byte)D0;
        D0 = SetB(D0, (uint)((byte)D0 >> 4));
        D0 = SetB(D0, D0 | t);
        D0 = SetW(D0, (uint)-(int)Wd(D0));
        D0 = SetW(D0, Wd(D0) & 0x7F);
        M.W16(A4 + 0x74, D0);
        D1 = SetW(D1, RW(0xD880));                                  // C187EC
        WW(0xD882, RW(0xD882) + Wd(D1));
        D1 = SetW(D1, D1 + RW(0xD882));
        WW(0xD880, Wd(D1));
        M.W16(A4 + 0x72, D1);
        M.W16(A4 + 0x76, D1);
        A1 = A4 + 0x62;
        Sub_C188D8();
        // filtro 1 (C1880C..C1885E)
        D0 = SetB(D0, M.R8(A3 + 0x4C));
        D0 = SetW(D0, (uint)(sbyte)(byte)D0);
        D0 = (uint)((short)Wd(D0) * (short)M.R16(A4 + 0x4E));
        D1 = SetB(D1, M.R8(A3 + 0x50));
        D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        A0 = Sx16(M.R16(A4 + 0x7C));
        D1 = (uint)((short)Wd(D1) * (short)M.R16(A0));
        D0 += D1;
        D0 <<= 4;
        D0 = Swap(D0);
        D0 = SetW(D0, D0 + M.R16(A4 + 0x7E));
        D1 = SetB(D1, M.R8(A3 + 0x48));
        D1 = SetW(D1, Wd(D1) & 0x7F);
        D1 = SetW(D1, Wd(D1) << 3);
        D0 = SetW(D0, D0 + D1);
        if ((short)Wd(D0) < 0) D0 = 0;                              // C1883A
        else
        {
            D0 = SetW(D0, D0 + D0);
            if (Wd(D0) > 0x7FE) D0 = SetW(D0, 0x7FE);
        }
        A1 = 0xC08E6C;                                              // C1884A
        D4 = SetW(D4, M.R16(A1 + Sx16(Wd(D0))));
        D4 = SetW(D4, D4 << 4);
        M.W16(A4 + 0x80, D4);
        A6 = Sx16(M.R16(A4 + 0x22));
        M.W16(A6 + 0x106, D4);
        // filtro 2 (C18862..C188AE)
        D0 = SetB(D0, M.R8(A3 + 0x56));
        D0 = SetW(D0, (uint)(sbyte)(byte)D0);
        D0 = (uint)((short)Wd(D0) * (short)M.R16(A4 + 0x4E));
        D1 = SetB(D1, M.R8(A3 + 0x50));
        D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        A0 = Sx16(M.R16(A4 + 0x82));
        D1 = (uint)((short)Wd(D1) * (short)M.R16(A0));
        D0 += D1;
        D0 <<= 4;
        D0 = Swap(D0);
        D0 = SetW(D0, D0 + M.R16(A4 + 0x84));
        D1 = SetB(D1, M.R8(A3 + 0x52));
        D1 = SetW(D1, Wd(D1) & 0x7F);
        D1 = SetW(D1, Wd(D1) << 3);
        D0 = SetW(D0, D0 + D1);
        if ((short)Wd(D0) < 0) D0 = 0;                              // C18890 (no ejercitada)
        else
        {
            D0 = SetW(D0, D0 + D0);
            if (Wd(D0) > 0x7FE) D0 = SetW(D0, 0x7FE);
        }
        D0 = SetW(D0, D0 + M.R16(A4 + 0x86));                       // C188A0
        D5 = SetW(D5, M.R16(A1 + Sx16(Wd(D0))));
        D5 = SetW(D5, D5 << 4);
        M.W16(A4 + 0x88, D5);
        M.W16(A6 + 0x104, D5);
        A1 = A4 + 0x8A;
        Sub_C1893A();
        M.W16(A6 + 4, D1);
        M.W16(A6 + 6, D2);
        A0 = 0xFFFFD886;
        M.W16(0x20001E, M.R16(A4 + 0xC));
        M.W16(A0, D5); M.W16(A0 + 2, D4); M.W16(A0 + 4, D1); M.W16(A0 + 6, D2); A0 += 8;
    }

    /// <summary>C188D8: LFO de afinacion (A1 = A4+62): fase (64) += (62) (al pasar (66): (62)=0, (64)=(66)); (6A) += C08AA4[(68,A3)];
    /// profundidad = C0A73C[((6A,A3)&amp;F)&lt;&lt;8 | hi(6A)] (byte alto del word de pila; el bajo queda de hi/lo(6A)); fuente
    /// (6C) -> (6E,A4) = ((64)+fuente saturada) * prof * 2 &gt;&gt; 16.</summary>
    void Sub_C188D8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC188D8); /* CIC00092 */
        D0 = SetW(D0, M.R16(A1)); A1 += 2;
        D0 = SetW(D0, D0 + M.R16(A1));
        M.W16(A1, D0); A1 += 2;
        bool menorIgual = Wd(D0) <= M.R16(A1); A1 += 2;             // cmp.w (A1)+,D0; bls
        if (!menorIgual)
        {
            M.W16(A4 + 0x62, 0);
            D0 = SetW(D0, M.R16(A4 + 0x66));
            M.W16(A4 + 0x64, D0);
        }
        A1 += 2;                                                    // C188F0
        D1 = 0;
        D1 = SetB(D1, M.R8(A3 + 0x68));
        A0 = 0xC08AA4;
        D1 = SetW(D1, D1 + D1);
        D1 = SetW(D1, M.R16(A0 + Sx16(Wd(D1))));
        D1 = SetW(D1, D1 + M.R16(A1));
        M.W16(A1, D1); A1 += 2;
        uint pila = Wd(D1);                                         // move.w D1,-(A7)
        D1 = SetB(D1, M.R8(A3 + 0x6A));
        D1 = SetW(D1, Wd(D1) & 0xF);
        D1 = SetW(D1, Wd(D1) << 8);
        D1 = SetB(D1, pila >> 8);                                   // move.b (A7)+,D1 (byte alto)
        A0 = 0xC0A73C;
        pila = (uint)(M.R8(A0 + Sx16(Wd(D1))) << 8) | (pila & 0xFF); // move.b (A0,D1.w),-(A7): byte bajo = el del word anterior
        A0 = Sx16(M.R16(A1)); A1 += 2;
        int s = (short)Wd(D0) + (short)M.R16(A0);                   // add.w (A0),D0
        D0 = SetW(D0, (uint)s);
        if ((short)Wd(D0) < 0)
        {
            if (s >= -32768 && s <= 32767) D0 = 0;                  // bvc C1892E: moveq #0
            else D0 = SetW(D0, 0x7FFF);
        }
        D0 = (uint)((short)Wd(D0) * (short)pila);                   // C18930 muls.w (A7)+,D0
        D0 += D0;
        D0 = Swap(D0);
        M.W16(A1, D0); A1 += 2;
    }

    /// <summary>C1893A: volumen L/R (formato log, tabla C08BEC) de voz de capa: fuente (8A,A4) (D86A -> FE; si no con
    /// (60,A3)/(62,A3)), (5E,A3), canal ((-12,(8C)) + 20), (8C) apuntado, (14,A2), (8E,A4), paneo por (6,(8C)) o (4E,A3),
    /// envolvente (5A,A4); -1B64, *30 + FF0 con saturacion -> D1 (L), D2 (R).</summary>
    void Sub_C1893A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1893A); /* CIC00092 */
        A5 = 0xC08BEC;
        A0 = Sx16(M.R16(A1)); A1 += 2;
        if (A0 == 0xFFFFD86A) D0 = SetW(D0, 0xFE);
        else
        {
            D1 = SetB(D1, M.R8(A3 + 0x60));                         // C1894E
            D1 = SetW(D1, Wd(D1) & 0xF);
            if (Wd(D1) == 0)
            {
                D0 = SetW(D0, M.R16(A0));
                D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
                D0 = SetW(D0, D0 + 0x4000);
            }
            else
            {
                D0 = SetW(D0, M.R16(A0));                           // C18962
                if ((short)Wd(D0) < 0) D0 = 0;                      // (no ejercitada)
            }
            D2 = SetB(D2, M.R8(A3 + 0x62));                         // C18968
            D2 = SetW(D2, (uint)(sbyte)(byte)D2);
            D0 = (uint)((short)Wd(D0) * (short)Wd(D2));
            D0 += D0;
            D0 = Swap(D0);
            if ((short)Wd(D2) >= 0) D0 = SetW(D0, D0 - D2);
            D0 = SetW(D0, D0 + 0x7F);
            D0 = SetW(D0, D0 + D0);
        }
        D1 = 0;                                                     // C18980
        D1 = SetB(D1, M.R8(A3 + 0x5E));
        bool b7 = (D1 & 0x80) != 0;
        D1 &= ~0x80u;
        if (b7) D0 = SetW(D0, D0 + 0x2B);
        D1 = SetB(D1, M.R8(A5 + Sx16(Wd(D1))));
        D0 = SetW(D0, D0 + Wd(D1));
        A0 = Sx16(M.R16(A1));
        A0 = Sx16(M.R16(A0 - 0x12));
        D1 = SetB(D1, M.R8(A0 + 0x20));
        D1 = SetB(D1, M.R8(A5 + Sx16(Wd(D1))));
        D0 = SetW(D0, D0 + Wd(D1));
        A0 = Sx16(M.R16(A1)); A1 += 2;
        D1 = SetB(D1, M.R8(A0));
        D1 = SetB(D1, M.R8(A5 + Sx16(Wd(D1))));
        D0 = SetW(D0, D0 + Wd(D1));
        D1 = SetB(D1, M.R8(A2 + 0x14));
        if ((byte)D1 != 0) D1 = SetB(D1, D1 + 0x7F);
        D0 = SetW(D0, D0 + Wd(D1));                                 // C189BA
        D0 = SetW(D0, D0 + M.R16(A1)); A1 += 2;
        D1 = SetB(D1, M.R8(A0 + 6));
        if (!((sbyte)(byte)D1 > unchecked((sbyte)0x81)))
        {
            D1 = SetB(D1, M.R8(A3 + 0x4E));
            D1 = SetB(D1, D1 & 0xF0);
        }
        D1 = SetB(D1, (uint)((sbyte)(byte)D1 >> 1));                 // C189D0 asr.b #1
        D1 = SetB(D1, D1 + 0x40);
        D2 = 0;
        D2 = SetB(D2, M.R8(A5 - 0x80 + Sx16(Wd(D1))));
        D1 = SetB(D1, (uint)-(int)(byte)D1);
        D1 = SetB(D1, D1 + 0x7F);
        D1 = SetB(D1, M.R8(A5 - 0x80 + Sx16(Wd(D1))));
        D1 = SetW(D1, D1 + D0);
        D2 = SetW(D2, D2 + D0);
        D1 = SetW(D1, D1 << 2);
        D2 = SetW(D2, D2 << 2);
        D0 = SetW(D0, M.R16(A4 + 0x5A));
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 5));
        D1 = SetW(D1, D1 + D0);
        D2 = SetW(D2, D2 + D0);
        D1 = VolLogCapa(D1);
        D2 = VolLogCapa(D2);
    }

    /// <summary>sub.w #1B64; bgt -> mulu.w #30 / add.w #FF0 (acarreo -> FFF0); si no FF0 (C189F8..C18A2C).</summary>
    static uint VolLogCapa(uint d)
    {
        int s = (short)Wd(d) - 0x1B64;
        d = SetW(d, (uint)s);
        if (s <= 0) return SetW(d, 0xFF0);
        d = Wd(d) * 0x30;
        uint r = Wd(d) + 0xFF0;
        return r > 0xFFFF ? SetW(d, 0xFFF0) : SetW(d, r);
    }
}
