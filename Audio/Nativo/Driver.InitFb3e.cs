namespace SoundNative;

// 00069 paso 3: init de la tarea FB3E (C13272..C13296), traducida por DESENSAMBLADO (tmp/00054/dis_c08000_c20000.txt),
// SIN verificacion MAME (no hay traza de esta init). Rutinas completas; las no traducidas se marcan con NoTraducido.
public sealed partial class Driver
{
    /// <summary>C148EA: rts (C148EA es una sola instruccion 4E75; C148EC.. es otra rutina, el handler 3532 del secuenciador).</summary>
    void Sub_C148EA() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC148EA); /* CIC00092 */ }

    /// <summary>C1550A: (0,A5) = $D0F2 ; $D0F2 = A5 (encadena el nodo A5 en la lista libre $D0F2).</summary>
    void Sub_C1550A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1550A); /* CIC00092 */
        M.W16(A5, RW(0xD0F2));                                     // C1550A
        WW(0xD0F2, Wd(A5));                                         // C15510
    }

    /// <summary>C160B6: lista libre de nodos de pista: $D0F2 = 0; 0x40 nodos de 0x0C desde $D0F8 (C1550A); $D3F8 (2)/(4) = 0.</summary>
    void Sub_C160B6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC160B6); /* CIC00092 */
        D1 = 0;                                                     // C160B6 moveq #0,D1
        WW(0xD0F2, D1);                                             // C160B8
        A5 = 0xFFFFD0F8;                                            // C160BC lea $d0f8.w,A5
        D1 = SetW(D1, 0x40);                                        // C160C0 moveq #$40,D1
        do
        {
            Sub_C1550A();                                           // C160C2
            A5 += 0xC;                                              // C160C6
            D1 = SetW(D1, D1 - 1);                                  // C160CA subq.w #1
        } while (Wd(D1) != 0);                                      // C160CC bne
        A5 = 0xFFFFD3F8;                                            // C160CE movea.w #$d3f8,A5
        M.W16(A5 + 4, 0);                                           // C160D2
        M.W16(A5 + 2, 0);                                           // C160D6
    }

    /// <summary>C15ED8: C160B6; $D098 = $D09C = C1347E (estado del secuenciador); $D462 = $D463 = 0; $D0F4 = $D0F6 = 0; $D4F4 = 0.</summary>
    void Sub_C15ED8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15ED8); /* CIC00092 */
        Sub_C160B6();
        WL(0xD098, 0xC1347E);                                       // C15EDC
        WL(0xD09C, RL(0xD098));                                     // C15EE4
        WB(0xD462, 0); WB(0xD463, 0);                               // C15EEA / C15EEE
        WW(0xD0F4, 0); WW(0xD0F6, 0);                               // C15EF2 / C15EF6
        WB(0xD4F4, 0);                                              // C15EFA
    }

    /// <summary>C12A62: (20,A0) = 7FFF0000 y cae en C12A6A (guarda el contexto del secuenciador en la pieza A0).</summary>
    void Sub_C12A62()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12A62); /* CIC00092 */
        M.W32(A0 + 0x20, 0x7FFF0000);                               // C12A62
        Sub_C12A6A();                                               // C12A6A..C12AB6
    }

    /// <summary>C12B26: C160B6; limpia 5E5C..6E15; por cada pieza D2 = 0..62 existente (C158AE): C155E8 (contexto de la
    /// cancion D2), C12A62 en la cabecera A3, (26,A0) = 0, C12B74; A3 += 28 por pieza (trap #0 error 1 si pasa de 6DFC).</summary>
    void Sub_C12B26()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12B26); /* CIC00092 */
        Sub_C160B6();                                               // C12B26
        A3 = 0xFFFF6E16;                                            // C12B2A
        do { A3 -= 2; M.W16(A3, 0); } while (Wd(A3) != 0x5E5C);    // C12B2E clr.w -(A3) / cmpa.w #$5e5c
        D2 = 0;                                                     // C12B36
        do
        {
            D1 = SetW(D1, D2);                                      // C12B38
            if (!Sub_C158AE())                                      // C12B3A bsr C158AE / beq C12B5A (true = Z = no existe)
            {
                uint s2 = D2;                                       // C12B40 move.l D2,-(A7)
                D0 = SetW(D0, D2);                                  // C12B42
                uint s3 = A3;                                       // C12B44
                Sub_C155E8();                                       // C12B46
                A3 = s3;                                            // C12B4A
                A0 = Sx16(A3);                                      // C12B4C movea.w A3,A0
                Sub_C12A62();                                       // C12B4E
                M.W16(A0 + 0x26, 0);                                // C12B52 (A0 tras los post-incrementos de C12A6A)
                Sub_C12B74();                                       // C12B56
                D2 = s2;                                            // C12B58
            }
            A3 = Sx16(A3 + 0x28);                                   // C12B5A adda.w #$28
            if (Wd(A3) > 0x6DFC) throw new NoTraducido(0xC12B68, "C12B26: mas piezas que cabeceras (trap #0 error 1)");
            D2 = SetW(D2, D2 + 1);                                  // C12B6A
        } while (Wd(D2) < 0x63);                                    // C12B6C cmp.w #$63 / bcs
    }

    /// <summary>C15F00 (77 instr, termina en bra C12B26): limpia $CFEC..$D515 y $CFD6..$CFEA conservando $D404; valores por
    /// defecto del secuenciador (CFE3/CFE6/D50B/D4F9 = 1, CFDE/CFE1/CFE0/CFE2 = 2, CFDC = 7F, D0E6 = 78, CFEA = 64, D509/D50A = 4,
    /// D4F6 = 10, D01E = 3C40, D012 = 1...); C15ED8; zona de trabajo en $7000 (D494, D418, D404, D41C); $CFD8; $D0F0 = $D40E = FFFF;
    /// $D4AA = divu; C148EA; cabecera de canciones en ROM C20000 ($D404, $CFD8, $D408) y cae en C12B26.</summary>
    void Sub_C15F00()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC15F00); /* CIC00092 */
        uint d404 = RL(0xD404);                                     // C15F00 move.l $d404,-(A7)
        for (uint a = 0xCFEC; a != 0xD516; a++) WB(a, 0);           // C15F04..C15F10
        for (uint a = 0xCFD6; a != 0xCFEB; a++) WB(a, 0);           // C15F12..C15F1E
        WL(0xD404, d404);                                           // C15F20
        D0 = 1;                                                     // C15F24
        WB(0xCFE3, 1); WB(0xCFE6, 1); WB(0xD50B, 1); WB(0xD4F9, 1);
        D0 = 2;                                                     // C15F36
        WB(0xCFDE, 2); WB(0xCFE1, 2); WB(0xCFE0, 2); WB(0xCFE2, 2);
        WB(0xCFDC, 0x7F); WW(0xD0E6, 0x78); WB(0xCFEA, 0x64);       // C15F48..C15F54
        WB(0xD509, 4); WB(0xD50A, 4); WB(0xD4F6, 0x10);             // C15F5A..C15F66
        WL(0xD4A2, 0); WL(0xD49A, 0); WL(0xD49E, 0);                // C15F6C..C15F74
        WB(0xD4FC, 0); WB(0xD4FF, 0);                               // C15F78 / C15F7C
        WW(0xD01E, 0x3C40); WW(0xD012, 1);                          // C15F80 / C15F86
        Sub_C15ED8();                                               // C15F8C jsr
        A0 = 0xFFFFD07C; M.W8(A0, 0x9F);                            // C15F92 / C15F98
        WW(0xD08A, 0x3E7); WW(0xD0BE, 0x60); WW(0xD0C8, 0x60); WW(0xD088, 1);   // C15F9C..C15FAE
        A0 = 0x7000;                                                // C15FB4 movea.w #$7000
        A1 = 0x10000; A1 += 0xFFFF8000; A1 -= A0;                   // C15FB8..C15FC4 (= 0x1000)
        WL(0xD494, A1);                                             // C15FC6
        A1 -= 0xD0;                                                 // C15FCA
        WL(0xD418, A1);                                             // C15FD0
        M.W32(A0, A1);                                              // C15FD4 move.l A1,(A0)
        M.W32(A0 + 4, 0xFFFFD404);                                  // C15FD6
        WL(0xD404, A0);                                             // C15FDE
        A0 += A1;                                                   // C15FE2
        WL(0xD41C, A0);                                             // C15FE4
        WL(0xCFD8, 0x190); WL(0xCFD8, RL(0xCFD8) + 8);              // C15FE8 / C15FF0
        D0 = 0xFFFFFFFF;                                            // C15FF4 moveq #-1
        WW(0xD0F0, D0); WW(0xD40E, D0);                             // C15FF6 / C15FFA
        D0 = RL(0xD408);                                            // C15FFE
        A1 = RL(0xD404); A1 += RL(0xCFD8);                          // C16002 / C16006
        D0 -= A1; D0 -= 0x150; D0 -= 0x60;                          // C1600A..C16012
        uint q = D0 / 0x64, r = D0 % 0x64;                          // C16018 divu.w #$64,D0
        if (q <= 0xFFFF) D0 = (r << 16) | q;                        // desborde (V): D0 queda igual
        WW(0xD4AA, D0);                                             // C1601C
        Sub_C148EA();                                               // C16020
        D0 = 1;                                                     // C16024
        A0 = 0xC20000;                                              // C16026
        WL(0xD404, A0);                                             // C1602C
        D0 = M.R32(A0);                                             // C16030
        WL(0xCFD8, D0);                                             // C16032
        A1 = A0 + D0;                                               // C16036 lea (A0,D0.l),A1
        WL(0xD408, A1);                                             // C1603A
        Sub_C12B26();                                               // C1603E bra C12B26
    }

    /// <summary>C13272 (init de la tarea FB3E, 14 instr): $CFD4 = A7 (pila de la tarea, no emulada: toque R); bra C1327E:
    /// $D527 = 0; C15F00; C15ED8; C148EA; C12B26; C132A0 (rts); trap #6 (espera de mensaje). Al reanudar sigue en C13296
    /// (despacho C132A2), que el nativo hace en Tick (TomarMensajeFB3E).</summary>
    void InitTarea_C13272()
    {
        WB(0xD527, 0);                                              // C1327E clr.b $d527
        Sub_C15F00();                                               // C13282
        Sub_C15ED8();                                               // C13286
        Sub_C148EA();                                               // C1328A
        Sub_C12B26();                                               // C1328E
        Trap6(0xC13296);                                            // C13292 bsr C132A0 (rts) / C13294 trap #6
    }
}
