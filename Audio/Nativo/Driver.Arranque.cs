namespace SoundNative;

// Checkpoint 00034 (E3): reset del 68000 de sonido traducido desde snd_flujo.asm (C1089E..C109EE, C109F8, C10A28..C10A68).
// Lo que no se traduce queda como NoTraducido explicito (ver ArranqueTareas). Referencia: data/referencia-mame/boot
// (sonda tools/arranque/sonda_boot.lua: fotos de RAM A = antes de stop, B = IRQ, C = 2 frames despues).
public sealed partial class Driver
{
    /// <summary>C1089E..C109EE: reset hasta el stop #$2000 (foto A de la captura). Toque R: el test de RAM se cumple a la
    /// primera, las lecturas de DUART/ES5505 sin efecto en RAM no se modelan, la RAM 0x10000-0x3FFFF es espejo de 0x0000.</summary>
    public void Arranque()
    {
        M.W32(0, 0x7F); M.W32(4, 0xFFFFFF81);                    // C1089E test de RAM (A1 = 0; se cumple)
        Sub_C1088A();                                             // C108B8 (A7 = (C00000): pila no emulada)
        for (uint a = 0xD516; a < 0xD949; a++) M.W8(a, 0);        // C108BA
        WB(0xCF52, RB(0xCF52) + 1); WB(0xCF53, RB(0xCF53) + 1);   // C108C6 contadores de arranque en caliente
        if (RB(0xCF53) >= 7 || RB(0xCF52) >= 0xC) WB(0x144, 0xFF); // C108DA scc (se pierde en el clear siguiente)
        Array.Clear(M.Ram);                                       // C108DE clr.l 0..3FFFF (espejo 4x de 0x0000-0xFFFF)
        Sub_C1088A();                                             // C108EC
        WW(0x144, 0x42);                                          // C108EE
        WB(0xD527, 0xFF);                                         // C108F4 st
        Sub_C111F0(); Sub_C11B42(); Sub_C11A88(); Sub_C0C6CA(); Sub_C0CD2A();
        for (uint a = 0xFB12; a < 0xFB96; a++) WB(a, 0);          // C1090C
        A0 = 0xFB96; A1 = 0xC06FCE;                               // C10918 bloques de 0x1A (uno: FB96..FBAF)
        do
        {
            for (uint i = 0; i < 0x1A; i++) M.W8(Sx16(A0) + i, 0);
            M.W32(Sx16(A0), M.R32(A1)); A1 += 4;
            M.W16(Sx16(A0) + 0xA, M.R16(A1)); A1 += 2;
            M.W16(Sx16(A0) + 0x12, M.R16(A1)); A1 += 2;
            M.W32(Sx16(A0) + 0x16, M.R32(A1)); A1 += 4;
            A0 = Wd(A0 + 0x1A);
        } while (A0 < 0xFBB0);
        WB(0x14D, 0); WB(0x14E, 0);                               // C10946
        A0 = 0xEE8A; WW(0x136, A0);                               // C1094E lista libre de nodos de 8 bytes
        do { A1 = A0 + 8; WW(A0, A1); A0 = A1; WW(A1, 0); } while (A0 < 0xFB0A);
        Sub_C11C3C();                                             // C10966
        WB(0x14C, 0); WW(0x146, 0); WW(0x148, 0); WW(0x14A, 0x2700); WW(0x13A, 0);
        WB(0xD528, RB(0xD528) | 0x80);                            // C10980 tas
        Sub_C17AF4();                                             // C10984
        WB(0x155, 0);
        Sub_C1A468();                                             // C1098E
        Sub_C198AA();                                             // C10994 (ESP, 00028)
        D0 = 0; A6 = 0x200000;                                    // C1099A voz 0 del ES5505 detenida
        M.W16(A6 + 0x1E, D0); M.W16(A6, 0xFC02); M.W16(A6 + 2, 0x100);
        WL(0x100, 0xC109F8);                                      // vector de usuario $100 = continuacion del IRQ
        D1 = 0xFFFFFFFF;
        M.W32(A6 + 4, D0); M.W32(A6 + 8, D1); M.W32(A6 + 0x14, D0); M.W16(A6, 0xFC00);
        A0 = 0x280001;                                            // C109CA DUART: ACR, CTUR/CTLR = 09C4, IMR, OPR
        M.W8(A0 + 0x18, 0x40); M.W16Movep(A0 + 0xC, 0x9C4); M.W8(A0 + 8, 0x30);
        M.W8(A0 + 0xA, 0x08);                                     // (lectura de (1C,A0) previa sin efecto en RAM)
    }                                                             // C109EE stop #$2000 -> IRQ de la DUART

    /// <summary>C109F8 (primer IRQ, foto B) y C10A28..C10A46: segundo C17AF4. Devuelve antes de C10A4C (C10F26).</summary>
    public void ArranqueIrq()
    {
        WL(0x100, 0xC10EE2);                                      // C109F8
        A0 = 0x280001; M.W8(A0 + 0xA, 0); M.W8(A0 + 8, 0x60);     // (lectura de (1E,A0) sin efecto)
        A6 = 0x200000; M.W16(A6 + 0x1E, 0);
        D0 = M.R32(A6 + 0x14);                                    // C10A22; rte
        WB(0xD528, 0);                                            // C10A28
        D0 &= 0xFFFFFF;
        if (D0 < 0x4C00 || D0 > 0x5000) WB(0xD528, RB(0xD528) | 0x80);
        Sub_C17AF4();                                             // C10A46
    }

    /// <summary>C10A4C..C10A68: C10F26 (tick inicial) y tabla de tareas FB12 desde C06FDA, luego el planificador C10AD6.</summary>
    public void ArranqueTareas()
    {
        Sub_C10F26();                                             // C10A4C
        for (uint a0 = 0xC06FDA, a1 = 0xFB12; a0 < 0xC06FFE; a0 += 6, a1 += 0x16) // C10A50..C10A66 / C10A6A
        {
            WW(a1 + 0xC, M.R16(a0)); WL(a1 + 4, M.R32(a0 + 2));   // USP, PC inicial de la tarea
            WW(a1 + 8, 0); WB(a1 + 2, 0); WB(a1 + 3, 1);          // SR = 0000, pendiente (2 xor 3 != 0)
        }
        PlanificarInit();                                         // C10A68 bra C10AD6 (00037, Driver.Planificador.cs)
    }

    /// <summary>C10F26: tick inicial. Toque R: la pila propia D680 (A7 viejo + movem D0-D7/A1-A6) no se emula (registros
    /// del 68000 no modelados), igual que la pila del reset.</summary>
    void Sub_C10F26()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC10F26); /* CIC00092 */
        if (RB(0xD526) == 0) Sub_C10E22();                        // C10F32 (C10E22 cae en C10E74)
        Sub_C10F60();                                             // C10F3C
        Sub_C11026();                                             // C10F3E (00035 paso 4)
        // C10F44 C112FA = cmp.w D0,D0 (no-op)
        Sub_C1130C();                                             // C10F4A (00035 paso 5)
        Sub_C10E74();                                             // C10F56
        WB(0xD526, 0);                                            // C10F5A
    }

    /// <summary>C10E22: DUART canal A, ACR, contador (09C4, o 07D0 si D528 != 0), IMR = 60; cae en C10E74.</summary>
    void Sub_C10E22()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC10E22); /* CIC00092 */
        const uint a0 = 0x280001;
        M.W8(a0 + 0xA, 0);                                        // C10E24
        Sub_C10E86();
        M.W8(a0 + 4, 0x10); M.W8(a0, 0x13); M.W8(a0, 0x07); M.W8(a0 + 2, 0xEE);
        M.W8(a0 + 4, 0x01); M.W8(a0 + 4, 0x30); M.W8(a0 + 4, 0x08); M.W8(a0 + 0x18, 0x40);
        M.W16Movep(a0 + 0xC, (ushort)(RB(0xD528) == 0 ? 0x9C4 : 0x7D0)); // C10E5C
        M.W8(a0 + 8, 0x60);                                       // C10E6E
        Sub_C10E74();                                             // C10E74 (caida)
    }

    /// <summary>C10E74: CRA (+A) = 2B.</summary>
    void Sub_C10E74() => M.W8(0x280001 + 0xA, 0x2B);

    /// <summary>C10E86: lee SRA (+2); CRA (+4) = 40, 50; si bit 7 = 0: 20, 01. Toque R: la DUART no se lee (no modelada);
    /// SRA bit 7 = 0 como en MAME (boot.txt escribe 20/01 en C10EA4/C10EAA).</summary>
    void Sub_C10E86()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC10E86); /* CIC00092 */
        const uint a0 = 0x280001;
        byte sra = 0;
        M.W8(a0 + 4, 0x40); M.W8(a0 + 4, 0x50);
        if ((sra & 0x80) == 0) { M.W8(a0 + 4, 0x20); M.W8(a0 + 4, 0x01); }
    }

    /// <summary>C10F60: IMR (28000B) = 0 con SR = 0500 (SR no modelado).</summary>
    void Sub_C10F60() => M.W8(0x28000B, 0);

    /// <summary>C11026: si D526 == 0, canal B de la DUART y saludo serie al CPU principal (C10EAC C1117E C1040C C111A6).
    /// Toque R: las esperas C11068 (bucle nop, D3 iteraciones) no se modelan (60 fps sin ciclos; en MAME frames 24..47).</summary>
    void Sub_C11026()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11026); /* CIC00092 */
        if (RB(0xD526) != 0) return;
        Sub_C10EAC();
        WW(0xD6A4, 0xD684); WW(0xD6A6, 0xD684); WB(0xD6A8, 0);    // C1117E
        Sub_C111D0(0x80);                                         // C1119A (esperas 28B0A / 1F40)
        Sub_C1045C(); Sub_C111D0(0x94); Sub_C111D0(0xFF);         // C1040C (espera 411A)
        Sub_C10EAC(); WL(0xD518, 0xC105B8); Sub_C1045C();
        Sub_C111D0(0x93); Sub_C111D0(0x0C);                       // C111A6
        for (uint i = 0; i < 8; i++) Sub_C111D0(M.R8(0xC0818A + i));
        Sub_C111D0(0x81); Sub_C111D0(0x83);                       // C111CC cae en C111D0
    }

    /// <summary>C10EAC: canal B: CRB = 20 30 40 50 10, MRB = 13 0F, CSRB = EE, CRB = 05.</summary>
    void Sub_C10EAC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC10EAC); /* CIC00092 */
        foreach (byte v in new byte[] { 0x20, 0x30, 0x40, 0x50, 0x10 }) M.W8(0x280015, v);
        M.W8(0x280011, 0x13); M.W8(0x280011, 0x0F);
        M.W8(0x280001 + 0x12, 0xEE); M.W8(0x280001 + 0x14, 0x05);
    }

    /// <summary>C1045C: OP set/reset (+1E, +1C, +1E) = 80.</summary>
    void Sub_C1045C() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1045C); /* CIC00092 */ M.W8(0x280001 + 0x1E, 0x80); M.W8(0x280001 + 0x1C, 0x80); M.W8(0x280001 + 0x1E, 0x80); }

    /// <summary>C111D0: envio por canal B: CRB = 04, THRB = D0, espera SRB bit 3 (toque R: siempre listo), CRB = 08.</summary>
    void Sub_C111D0(byte d0) { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC111D0); /* CIC00092 */ M.W8(0x280001 + 0x14, 0x04); M.W8(0x280001 + 0x16, d0); M.W8(0x280001 + 0x14, 0x08); }

    /// <summary>C1130C: D90C = FFFF, D900.l = C112FE (C11318), luego C10E86.</summary>
    void Sub_C1130C() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1130C); /* CIC00092 */ WW(0xD90C, 0xFFFF); WL(0xD900, 0xC112FE); Sub_C10E86(); }

    /// <summary>C1088A: vectores ROM C00000..C00133 -> RAM 0..133.</summary>
    void Sub_C1088A() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1088A); /* CIC00092 */ for (uint a = 0; a < 0x134; a += 4) M.W32(a, M.R32(0xC00000 + a)); }

    /// <summary>C111F0: ROM C1A932 -> CA0E..CF51.</summary>
    void Sub_C111F0() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC111F0); /* CIC00092 */ uint s = 0xC1A932; for (uint a = 0xCA0E; a != 0xCF52; a++) M.W8(a, M.R8(s++)); }

    /// <summary>C11A88: ROM C00134 -> 015E..510D (words).</summary>
    void Sub_C11A88() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11A88); /* CIC00092 */ uint s = 0xC00134; for (uint a = 0x15E; a < 0x510E; a += 2, s += 2) M.W16(a, M.R16(s)); }

    /// <summary>C0C6CA: pares (direccion.w, valor.w) de ROM C085C8..C0860B; escribe el byte bajo.</summary>
    void Sub_C0C6CA()
    {
        for (uint s = 0xC085C8; s != 0xC0860C; s += 4) M.W8(Sx16(M.R16(s)), (byte)M.R16(s + 2));
    }

    /// <summary>C0CD2A: $CF6F = 1, $CF71 = 15 y C11C4A con D0 = 1 ($CF54/56/58 = 1, $CF8E = CF90).</summary>
    void Sub_C0CD2A()
    {
        D0 = 1; WB(0xCF6F, D0); WB(0xCF71, 0x15);
        WW(0xCF54, D0); WW(0xCF56, D0); WW(0xCF58, D0); WW(0xCF8E, 0xCF90);
    }

    /// <summary>C11B42: 57 voces de 0x38 bytes en 510E..5D85 (punteros en 5DAA..), C11BAA+C11BEC por voz, C11BEC en 5D86.</summary>
    void Sub_C11B42()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11B42); /* CIC00092 */
        WW(0x5E56, 0x510E);
        A1 = 0x510E; A0 = 0x5DAA;
        do
        {
            WW(A0, A1); A0 += 2;
            WL(A1, 0); WW(A1 + 4, 0xFFFF);
            Sub_C11BAA();
            A1 += 0x38;
        } while (A1 != 0x5D86);
        Sub_C11BEC();
    }

    /// <summary>C11BAA: campos de voz 24..36 y cae en C11BEC.</summary>
    void Sub_C11BAA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11BAA); /* CIC00092 */
        WB(A1 + 0x35, 0); WB(A1 + 0x32, 0); WB(A1 + 0x34, 0x15); WB(A1 + 0x36, 0x6C); WB(A1 + 0x26, 0x80);
        WB(A1 + 0x31, 4); WW(A1 + 0x24, 0); WB(A1 + 0x33, RB(A1 + 0x33) | 0x80);
        WB(A1 + 0x2C, 0x7F); WB(A1 + 0x2D, 0x80); WB(A1 + 0x30, 0x80); WB(A1 + 0x2E, 0); WB(A1 + 0x2F, 0);
        Sub_C11BEC();
    }

    /// <summary>C11BEC: campos 0A..1D de la voz A1 (A1 se preserva).</summary>
    void Sub_C11BEC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11BEC); /* CIC00092 */
        uint p = A1 + 0xA;
        WW(p, 0x4000); WL(p + 2, 0); WL(p + 6, 0); WW(p + 0xA, 0x7F00);
        WL(p + 0xC, 0); WL(p + 0x10, 0); WW(p + 0x14, 0); WW(p + 0x16, 0x7F00); WW(p + 0x18, 0);
    }

    /// <summary>C11C3C: D1 = 38..0: A1 = voz D1 (C11C0E) y clr.w (24,A1).</summary>
    void Sub_C11C3C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11C3C); /* CIC00092 */
        D1 = SetW(D1, 0x38);
        do { Sub_C11C0E(); WW(A1 + 0x24, 0); D1 = SetW(D1, D1 - 1); } while (Wd(D1) != 0xFFFF);
    }

    /// <summary>C17AF4: init del ES5505: 1E = 40, 10 = 0, ACT = 1F; voces 1F..0: 12 words de la tabla C17B5C (CR bit2 =
    /// voz != 0); espera (lecturas de 1C sin efecto); ACT = 14 si $D528 = 0.</summary>
    void Sub_C17AF4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17AF4); /* CIC00092 */
        A0 = 0x200000;
        M.W16(A0 + 0x1E, 0x40); M.W16(A0 + 0x10, 0); M.W16(A0 + 0x1A, 0x1F);
        D7 = SetW(D7, 0x1F);
        do
        {
            A1 = 0xC17B5C; A2 = A0;
            M.W16(A0 + 0x1E, Wd(D7));
            D0 = SetW(D0, M.R16(A1)); A1 += 2;
            D0 = (byte)D7 == 0 ? D0 & ~4u : D0 | 4u;
            M.W16(A2, D0); A2 += 2;
            for (int i = 0; i < 11; i++) { M.W16(A2, M.R16(A1)); A2 += 2; A1 += 2; }
            D7 = SetW(D7, D7 - 1);
        } while (Wd(D7) != 0xFFFF);
        if (RB(0xD528) == 0) M.W16(A0 + 0x1A, 0x14);
    }

    /// <summary>C1A468: $D8D6 = C1A474; C1A456: $D8DC = $D8E0 = C1A34C.</summary>
    void Sub_C1A468() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A468); /* CIC00092 */ WL(0xD8D6, 0xC1A474); WL(0xD8DC, 0xC1A34C); WL(0xD8E0, 0xC1A34C); }
}
