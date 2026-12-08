namespace SoundNative;

/// <summary>
/// 00053 paso 7: escaneo del directorio de la ROM de muestras (primera instruccion de la tarea FB12, C0B646 -> C0B4A4).
/// Llena la tabla $6E1C (16 entradas x 8 bytes: +0 D7 final, +1 entradas validas $D5E9, +2 inicio en el buffer, +4 direccion
/// final &lt;&lt; 8 o FFFFFA00) y copia las cabeceras leidas a partir de $6E9C. La lectura de palabras (C0B5D6) es un stub del paso 8.
/// </summary>
public sealed partial class Driver
{
    /// <summary>Entrada de prueba (arnes 00053): ejecuta C0B4A4 sobre la RAM del bus (la tarea FB12 aun no esta conectada).</summary>
    public void DirectorioMuestras() => Sub_C0B4A4();

    // C0B4A4: borra $6E1C..$6E9B; por banco 0..15: escribe banco>>1 en $300015 y escanea con C0B51E.
    void Sub_C0B4A4()
    {
        A2 = 0x6E1C; A4 = A2;                                       // movea.w #$6e1c,A2 / movea.l A2,A4
        D0 = SetW(D0, 0x80);
        do { M.W16(A4, 0); A4 += 2; D0 = SetW(D0, D0 - 2); } while ((D0 & 0xFFFF) != 0);  // C0B4AE clr.w (A4)+
        D0 = 0;
        do
        {
            M.W16(A2 + 2, A4);                                      // C0B4B6 move.w A4,(2,A2)
            M.W32(A2 + 4, 0xFFFFFA00);
            uint d0 = D0;                                           // movem.l D0,-(A7)
            D7 = SetW(D7, D0);
            WB(0xD5E9, 0);
            D0 = SetW(D0, (D0 & 0xFFFF) >> 1);
            M.W8(0x300015, (byte)D0);                               // C0B4CE banco de la voz 10
            Sub_C0B51E();
            M.W8(A2 + 1, RB(0xD5E9));
            D0 = d0;                                                // movem.l (A7)+,D0
            A4 = A5;
            M.W8(A2, (byte)D7);
            A2 += 8;
            D0 = SetW(D0, D0 + 1);
        } while ((D0 & 0xFFFF) < 0x10);                             // C0B4E8 cmp.w #$10,D0 / bcs
    }

    // C0B4F0: prepara la voz 10 para leer la ROM de muestras (FC=40, K1/K2=FFFF, CR=FC06) y deja la pagina 2A.
    void Sub_C0B4F0()
    {
        A6 = 0x200000;
        D6 = 0xFFFFFFFF;
        M.W16(A6 + 0x1E, 0x0A);
        M.W16(A6 + 0x02, 0x40);
        M.W32(A6 + 0x0C, D6);
        WL(0xC70E, D6);
        M.W16(A6, 0xFC06);
        M.W16(A6 + 0x1E, 0x2A);
        D1 = 8;                                                     // C0B516 moveq #8,D1
        D3 = SetW(D3, 0x7FFF);
    }

    // C0B51E: lee el directorio del banco en (A4..): palabra 0 (tipo), luego entradas hasta palabra 0, cada una validada
    // con divu #14 resto 0; cuenta validas en $D5E9, deja la direccion final en (4,A2) y $D404 = A5.
    void Sub_C0B51E()
    {
        A5 = Sx16(A4);                                              // movea.w A4,A5
        Sub_C0B4F0();
        D4 = 0; D5 = 0;
        Sub_C0B5D6();
        M.W16(A5, D0); A5 += 2;                                     // C0B52A move.w D0,(A5)+
        while (true)
        {
            Sub_C0B5C2();                                           // C0B52C
            if ((D0 & 0xFFFF) == 0) break;                          // beq C0B574
            D5 = SetW(D5, D0);
            if ((D0 & 0xFFFF) == 0) { Falla(); return; }            // C0B534 beq C0B554
            if ((sbyte)M.R8(A4) < 0) D0 = D0 + D0 + 4; else D0 += 8;
            if (!((D4 & 0xFFFF) < (D0 & 0xFFFF))) { Falla(); return; }   // C0B542 cmp.w D0,D4 / bcs C0B548
            uint q = D0 / 14, r = D0 % 14;                          // C0B548 divu.w #$e,D0
            if (q > 0xFFFF || r != 0) { Falla(); return; }          // bvs / resto != 0 -> C0B554
            WB(0xD5E9, RB(0xD5E9) + 1);                             // C0B55C
            if ((sbyte)M.R8(A4) < 0) { D5 = SetW(D5, D5 << 1); M.W16(A5 - 2, M.R16(A5 - 2) + 1u); }
            D0 = 0;                                                 // clr.w D0 / swap (resto 0)
            D6 = SetW(D6, 5);
            do { Sub_C0B5C2(); D6 = SetW(D6, D6 - 1); } while ((D6 & 0xFFFF) != 0xFFFF);   // C0B56C dbra
        }
        D0 = D4;                                                    // C0B574
        if ((D7 & 1) != 0) D0 += 0x100000;
        D0 = (D1 & 63) >= 32 ? 0 : D0 << (int)(D1 & 63);
        M.W32(A2 + 4, D0);
        if ((D5 & 0xFFFF) == 0) { Falla(); return; }               // C0B588
        do Sub_C0B5C2(); while ((D4 & 0xFFFF) != (D5 & 0xFFFF));   // C0B58C
        do Sub_C0B5B2(); while ((byte)D5 != 0x7F);                  // C0B592
        D4 = 0xFFFFE;
        Sub_C0B5D6();
        D7 = SetW(D7, D0);
        if ((sbyte)M.R8(A4) < 0) D7 = SetW(D7, (D7 & 0xFFFF) >> 8);
        WL(0xD404, A5);                                             // C0B5AC
    }

    // C0B554: directorio invalido.
    void Falla() { D7 = 0; WB(0xD5E9, 0); WL(0xD404, A5); }

    // C0B5B2: 3 palabras (la ultima a D5.b) y 4 mas.
    void Sub_C0B5B2()
    {
        D6 = SetW(D6, 2);
        do { Sub_C0B5C2(); D6 = SetW(D6, D6 - 1); } while ((D6 & 0xFFFF) != 0xFFFF);
        D5 = SetB(D5, D0);
        D6 = SetW(D6, 3);
        do { Sub_C0B5C2(); D6 = SetW(D6, D6 - 1); } while ((D6 & 0xFFFF) != 0xFFFF);
    }

    // C0B5C2: lee una palabra (en ROM de 8 bits, si (A4) bit 7: dos lecturas, byte bajo = byte alto de la segunda) y la guarda en (A5)+.
    void Sub_C0B5C2()
    {
        Sub_C0B5D6();
        if ((sbyte)M.R8(A4) < 0)
        {
            D2 = SetW(D2, D0);
            Sub_C0B5D6();
            D0 = SetW(D0, (D0 & 0xFFFF) >> 8);
            D2 = SetB(D2, D0);
            D0 = SetW(D0, D2);
        }
        M.W16(A5, D0); A5 += 2;
    }

    // C0B5D6 (00053 paso 8): ACC de la voz 10 = (D4 [+0x100000 si D7 bit 0]) << D1 en pag 0A ($14/$16), pag 2A, 11 veces
    // D3 en $0C, espera (dbra 0x100, sin efecto observable), D4 += 2 y lee $0C pag 2A (el Bus devuelve la muestra de ROM).
    // 15 escrituras ES5505 por llamada.
    void Sub_C0B5D6()
    {
        D0 = D4;
        if ((D7 & 1) != 0) D0 += 0x100000;                          // C0B5D8 btst #0,D7
        D0 = (D1 & 63) >= 32 ? 0 : D0 << (int)(D1 & 63);            // C0B5E4 lsl.l D1,D0
        M.W16(A6 + 0x1E, 0x0A);
        M.W32(A6 + 0x14, D0);
        M.W16(A6 + 0x1E, 0x2A);
        for (int i = 0; i < 11; i++) M.W16(A6 + 0x0C, D3 & 0xFFFF); // C0B5F8 dbra D0 (10..-1)
        D4 += 2;                                                    // C0B608
        D0 = M.R16(A6 + 0x0C);                                      // C0B60A moveq #0 / move.w ($c,A6),D0
    }
}
