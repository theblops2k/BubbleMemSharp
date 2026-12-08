namespace SoundNative;

/// <summary>00028 (E7): interfaz host del 68000 de sonido con el ES5510 (0x260001, impares) traducida desde la ROM:
/// arranque C198AA, escritura verificada de GPR C19D14, espera/escritura C19D9A, cargador de programas C19982.
/// Toques R: (1) las esperas C19DAA (pc &lt; 0x28) y C19DB6 (bit 2 de host control = 0) se cumplen a la primera, como en
/// MAME, donde la bomba ejecuta el ESP entero entre dos accesos del 68000 (sin modelo de concurrencia ni ciclos);
/// (2) SR guardado en $D8B8 = <see cref="SrEsp"/> (el nativo no modela SR).</summary>
public sealed partial class Driver
{
    /// <summary>ES5510 destino de las escrituras host (null = se ignoran, solo se registran).</summary>
    public Es5510? Esp = new Es5510();

    /// <summary>Registro de escrituras host (desplazamiento desde 0x260000 como en sonda_esp.lua, byte).</summary>
    public readonly List<(int Off, byte Val)> EspEscrituras = new();

    /// <summary>SR del 68000 al entrar en C19D4C (toque R): 0x2700 en el arranque desde reset.</summary>
    public ushort SrEsp = 0x2700;

    const uint EspBase = 0x260001;

    /// <summary>00050: corrutina de FB28 que cede desde EspW al agotar <see cref="PresupuestoEsp"/> (null = sin reparto).</summary>
    public Corrutina? CorrutinaEsp;

    /// <summary>00050: escrituras ESP restantes en el tick; &lt; 0 = desactivado (comportamiento original).</summary>
    public int PresupuestoEsp = -1;

    /// <summary>00050 paso 8: ticks restantes de la espera de C19D74 (espejo de $FB3A); 0 = sin espera.</summary>
    public int EsperaEsp;

    /// <summary>00050 paso 1: estado del 68000 que se conserva entre cesion y reanudacion (D0-D7, A0-A6, SrEsp).</summary>
    public readonly record struct RegsEsp(uint[] R, ushort Sr);

    public RegsEsp GuardarRegsEsp() => new(new[] { D0, D1, D2, D3, D4, D5, D6, D7, A0, A1, A2, A3, A4, A5, A6 }, SrEsp);

    public void RestaurarRegsEsp(RegsEsp g)
    {
        var r = g.R;
        (D0, D1, D2, D3, D4, D5, D6, D7) = (r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7]);
        (A0, A1, A2, A3, A4, A5, A6) = (r[8], r[9], r[10], r[11], r[12], r[13], r[14]);
        SrEsp = g.Sr;
    }

    /// <summary>Acceso de prueba a EspW (00050 paso 4).</summary>
    public void EspWPrueba(uint addr, uint v) => EspW(addr, v);

    /// <summary>Punto unico de escritura host al ESP (Es5510.HostW solo se llama desde aqui en el driver).</summary>
    void EspW(uint addr, uint v)
    {
        if (PresupuestoEsp >= 0 && CorrutinaEsp is { EnCuerpo: true } co)
        {
            if (PresupuestoEsp == 0)
            {
                var g = GuardarRegsEsp();
                co.Ceder();                       // el tick consume el resto; al reanudar trae presupuesto nuevo
                RestaurarRegsEsp(g);
            }
            if (PresupuestoEsp > 0) PresupuestoEsp--;
        }
        int off = (int)((addr & 0xFFFFFF) - 0x260000) & ~1;
        EspEscrituras.Add((off, (byte)v));
        Esp?.HostW(off >> 1, (byte)v);
    }

    byte EspR(uint addr) => Esp?.HostR((int)(((addr & 0xFFFFFF) - 0x260000) >> 1)) ?? 0;

    /// <summary>movep.l Dn,(0,A0): bytes 31..24, 23..16, 15..8, 7..0 en A0, A0+2, A0+4, A0+6.</summary>
    void MovepLW(uint a, uint d) { EspW(a, d >> 24); EspW(a + 2, d >> 16); EspW(a + 4, d >> 8); EspW(a + 6, d); }

    uint MovepLR(uint a) => (uint)EspR(a) << 24 | (uint)EspR(a + 2) << 16 | (uint)EspR(a + 4) << 8 | EspR(a + 6);

    /// <summary>C19D92: A0 = 0x260001.</summary>
    void Sub_C19D92() => A0 = EspBase;

    /// <summary>C19D4C: guarda SR en $D8B8 y sube la mascara a 7.</summary>
    void Sub_C19D4C() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D4C); /* CIC00092 */ D0 = SetW(D0, SrEsp); WW(0xD8B8, D0); D0 = SetW(D0, D0 | 0x700); }

    /// <summary>C19D5A: SR = $D8B8.</summary>
    void Sub_C19D5A() => D0 = SetW(D0, RW(0xD8B8));

    /// <summary>C19DDE: DUART OP6 (bomba del ESP detenida), halt del ESP (reg 1F) y $D8C5 = FF (sin espera de PC).</summary>
    void Sub_C19DDE() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19DDE); /* CIC00092 */ M.W8(0x28001F, 0x40); EspW(0x26003F, 2); WB(0xD8C5, 0xFF); }   // 00034: + DUART OP6 (C19DDE)

    /// <summary>C19DD0: DUART OP6 off (bomba en marcha) y $D8C5 = 0.</summary>
    void Sub_C19DD0() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19DD0); /* CIC00092 */ M.W8(0x28001D, 0x40); WB(0xD8C5, 0); }   // 00034: + DUART OP6 (C19DD0)

    /// <summary>C19D9A: A0 = ESP; escribe D1.b en (A0,D4.w) tras esperar pc &lt; 0x28 (si $D8C5 = 0) y espera bit 2 de
    /// host control = 0 (dbeq 0x1F; 2 intentos; si no, trap #0 0x21). Toque R: ambas esperas se cumplen a la primera.</summary>
    void Sub_C19D9A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D9A); /* CIC00092 */
        Sub_C19D92();
        D0 = 0x0001001E;                                          // C19D9C moveq #1 / swap / move.w #$1E
        EspW(A0 + (uint)(short)(ushort)D4, D1);                   // C19DB2
    }

    /// <summary>C19D08: D1 = C0 (seleccion de lectura de reposo), D4 = 0x100, C19D9A.</summary>
    void Sub_C19D08() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D08); /* CIC00092 */ D1 = SetW(D1, 0xC0); D4 = SetW(D4, 0x100); Sub_C19D9A(); }

    /// <summary>C19D62: lectura de GPR D1 (seleccion 0x80) en D2 (24 bits) y vuelta a la seleccion C0.</summary>
    void Sub_C19D62()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D62); /* CIC00092 */
        Sub_C19D4C();
        D4 = SetW(D4, 0x100); Sub_C19D9A();
        D2 = MovepLR(A0) >> 8;                                    // C19D6A movep.l / lsr.l #8
        Sub_C19D5A();
        Sub_C19D08();
    }

    /// <summary>C19D14: escribe D2 (24 bits) en el GPR D1 y lo verifica leyendolo; hasta 10 intentos (trap #0 0x21).</summary>
    void Sub_C19D14()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D14); /* CIC00092 */
        if ((sbyte)RB(0x155) < 0) return;
        int intentos = 0xA;
        while (true)
        {
            Sub_C19D4C();
            Sub_C19D92();
            D2 <<= 8; MovepLW(A0, D2); D2 >>= 8;                   // C19D22..C19D28
            uint esperado = D2;
            D4 = SetW(D4, 0x140); Sub_C19D9A();
            Sub_C19D5A();
            uint d1 = D1; Sub_C19D62(); D1 = SetW(D1, d1);
            if (D2 == esperado) return;
            D2 = esperado;
            if (--intentos == 0) throw new NoTraducido(0xC19DC8, "ES5510: GPR no verifica tras 10 intentos (trap #0 0x21)");
        }
    }

    /// <summary>C19960: GPR F5 = -1.</summary>
    void Sub_C19960() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19960); /* CIC00092 */ D2 = 0xFFFFFFFF; D1 = SetW(D1, 0xF5); Sub_C19D14(); }

    /// <summary>C1996C: GPR D0.w .. D1.w-1 = D2 (via C19D14).</summary>
    void Sub_C1996C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1996C); /* CIC00092 */
        ushort fin = (ushort)D1;
        D1 = SetW(D1, D0);
        do { ushort d1 = (ushort)D1; Sub_C19D14(); D1 = SetW(D1, (uint)(d1 + 1)); } while ((ushort)D1 != fin);
    }

    /// <summary>C16CB2: D2.w = tabla C0A534[D2.w] y D2 &lt;&lt;= 8 (volumen -> escala).</summary>
    void Sub_C16CB2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC16CB2); /* CIC00092 */
        D2 = SetW(D2, D2 + D2);
        D2 = SetW(D2, M.R16(0xC0A534 + (uint)(short)(ushort)D2));
        D2 <<= 8;
    }

    /// <summary>C19CE8: D2 = escala de $D7C6 (C16CB2) &gt;&gt; 8.</summary>
    void Sub_C19CE8() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19CE8); /* CIC00092 */ D2 = SetW(D2, RW(0xD7C6)); Sub_C16CB2(); D2 >>= 8; }

    /// <summary>C19CE2 (y C19CE4): GPR D1 = 7F con D2 &lt;&lt; 8 (C19D14).</summary>
    void Sub_C19CE2() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19CE2); /* CIC00092 */ D1 = (uint)(sbyte)0x7F; D2 <<= 8; Sub_C19D14(); }

    /// <summary>C19CF6: bajada del GPR 7F desde la escala actual en pasos de 0x12F hasta 0.</summary>
    void Sub_C19CF6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19CF6); /* CIC00092 */
        Sub_C19CE8();
        D3 = SetW(D3, D2);
        do { D2 = SetW(D2, D3); Sub_C19CE2(); D3 = SetW(D3, D3 - 0x12F); } while ((short)(ushort)D3 >= 0);
        D2 = 0; Sub_C19CE2();
    }

    /// <summary>C19D74: ESP detenido (C19DDE), GPR F5 = -1, host control 3/2 y espera de 0x28 ticks (trap #8 + trap #7;
    /// toque R: el cargador nativo es sincronico y no duerme la tarea), luego cae en C19D92.</summary>
    void Sub_C19D74()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19D74); /* CIC00092 */
        Sub_C19DDE();
        Sub_C19960();
        Sub_C19D92();
        EspW(A0 + 0x24, 3);
        EspW(A0 + 0x24, 2);
        D0 = SetW(D0, 0x28);                                      // C19D88 trap #8: espera en TCB+0x12 ($FB3A)
        D0 = 0;                                                   // C19D8E moveq #0 / C19D90 trap #7: cede
        if (PresupuestoEsp >= 0 && CorrutinaEsp is { EnCuerpo: true } co)
        {
            EsperaEsp = 0x28; WW(0xFB3A, EsperaEsp);              // 00050 paso 8: PlanificarFrame lo baja 1 por tick
            var g = GuardarRegsEsp();
            while (EsperaEsp > 0) co.Ceder();
            RestaurarRegsEsp(g);                                  // reanuda en C19D92
        }
        Sub_C19D92();
    }

    /// <summary>C19A94: segun el tipo de grupo D3 (1..4) fija A4/A5 (bytes a escribir) y D4 (registro de escritura).
    /// Devuelve false (carry) si D3 no esta en 1..4.</summary>
    bool Sub_C19A94()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19A94); /* CIC00092 */
        byte d3 = (byte)D3;
        if (d3 < 1 || d3 > 4) return false;
        A4 = EspBase; A5 = A4 + 0x10; D4 = SetW(D4, 0x1C0);
        if (d3 == 2) { A4 += 6; D4 = SetW(D4, 0x180); }
        if (d3 == 3 || d3 == 4) { A5 = A4 + 4; D4 = SetW(D4, 0x140); }
        return true;
    }

    /// <summary>C199BA..C19A0A: bucle de carga de grupos desde el programa en $D8B4 (+8 de cabecera).</summary>
    void Sub_C199BA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC199BA); /* CIC00092 */
        A3 += 8;                                                  // C199BA addq.w #8,A3
        D3 = SetB(D3, M.R8(A3++));
        while ((byte)D3 != 0xFF)
        {
            D5 = SetB(D5, M.R8(A3++));
            D1 = SetB(D1, M.R8(A3++));
            D6 = SetW(D6, 0);
            if (!Sub_C19A94()) { D3 = SetB(D3, M.R8(A3++)); continue; }   // C199CE bcs C199BC
            do
            {
                A6 = A4;
                if ((byte)D3 == 4)
                {
                    D1 = SetB(D1, M.R8(A3++));
                    if ((byte)D1 == 0xF6 || (byte)D1 == 0xF7) WB(0xD8C4, RB(0xD8C4) + 1);
                }
                Sub_C19D4C();
                do { EspW(A6, M.R8(A3++)); A6 += 2; } while (A6 <= A5);
                Sub_C19D9A();
                Sub_C19D5A();
                D6 = SetB(D6, D6 + 1);
                D1 = SetB(D1, D1 + 1);
            } while ((byte)D6 != (byte)D5);
            D3 = SetB(D3, M.R8(A3++));
        }
    }

    /// <summary>C19982 (desde la tarea C0F4BC): carga el programa ESP D0 de la tabla C1C3A2 (C19998), inicializa la linea
    /// de retardo si hay F6/F7 (C19A0C, no traducido) y verifica leyendo (C19ADC); si falla recarga ($D8B2 &lt; 10).</summary>
    /// <summary>C19DF4 (jsr desde C18C26 cada 12 ranuras de FB80): jmp C10000|(2,$D78C). Con A34E salta por $D8DC, que solo
    /// toma C1A34C (rts) o el handler periodico que deja C1A326 (p.ej. C19E46, LFO 7A/7B). Devuelve false si el registro usa otro handler (C1A128, registro 10: no
    /// traducido, el llamador lo cuenta como omitido).</summary>
    public bool Sub_C19DF4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19DF4); /* CIC00092 */
        A3 = 0xFFFFC84A;
        D0 = M.R32(0xFFFFD78C);
        if (D0 == 0) return true;
        A4 = D0;
        uint h = M.R16(A4 + 2);
        D0 = 0xC10000 | h;
        if (h == 0) return true;
        if (h == 0xA128) { Sub_C1A128(); return true; }                 // 00045: tick del preset 10
        if (h != 0xA34E) return false;                                  // otros handlers: no traducidos
        A0 = M.R32(0xFFFFD8DC); HandlerEsp(A0);                         // C1A34E movea.l $D8DC,A0 / jmp (A0)
        return true;
    }

    /// <summary>C16AF2..C16B1C (tarea C16AA0, una vuelta): si $D80E != $D7C6 acerca $D7C6 en 1 y escribe el GPR 7F con
    /// C16CB2($D7C6) via C19D14 (volumen maestro del ESP).</summary>
    public void Sub_C16AF2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC16AF2); /* CIC00092 */
        D1 = SetW(D1, RW(0xD80E));
        if ((ushort)D1 == RW(0xD7C6)) return;
        D2 = SetW(D2, RW(0xD7C6));
        if ((short)(ushort)D2 >= (short)(ushort)D1) D2 = SetW(D2, D2 - 1); else D2 = SetW(D2, D2 + 1);
        WW(0xD7C6, D2);
        Sub_C16CB2();
        D1 = SetW(D1, 0x7F);
        Sub_C19D14();
    }

    /// <summary>Entrada publica: C19982 con D0 = indice de programa (registro de efecto (5,A4)).</summary>
    public void CargarProgramaEsp(int prog) { D0 = (uint)prog; Sub_C19982(); }

    /// <summary>Cuantas veces C19ADC recargo por diferencia ($D8B2 al terminar).</summary>
    public int RecargasEsp => RB(0xD8B2);

    public void Sub_C19982()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19982); /* CIC00092 */
        D0 = SetW(D0, D0 << 2);
        WW(0xD8C2, D0);
        A3 = M.R32(0xC1C3A2 + (uint)(short)(ushort)D0);
        // C19998
        M.W32(0xFFFFD8B4, A3);
        WB(0xD8C4, 0);
        Sub_C19CF6();
        Sub_C19D74();
        D0 = 0; D1 = SetW(D1, 0x90); D2 = 0;
        Sub_C1996C();
        A3 = M.R32(0xFFFFD8B4);
        WB(0xD8B2, 0);
        Sub_C199BA();
        // C19A0C
        Sub_C19A0C();
        Sub_C19ADC();
    }

    /// <summary>C19A0C/C19A22 (00045): por cada instruccion F6/F7 contada en $D8C4 carga una tabla de linea de retardo en la
    /// DRAM del ESP. Registros desde C1C3A2+4+$D8C2: {long puntero, word direccion DRAM} (solo el programa 10 tiene F6/F7:
    /// {C1C3DA,$1FBF},{C1C45E,$1F7E}); en el puntero, word longitud en bytes y luego las palabras. Escribe DOL ($18/$1A),
    /// DADR ($20/$22, $1E dispara) con RAM-sel $28=$7F; luego relee hacia atras con $28=$FF comparando DIL ($14/$12); en la
    /// primera diferencia reinicia desde C19A0C (con el $D8C4 ya decrementado).</summary>
    void Sub_C19A0C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19A0C); /* CIC00092 */
        while (true)
        {
            A0 = 0xC1C3A2 + 4 + (uint)(short)RW(0xD8C2);                // C19A0C..C19A16
            if (RB(0xD8C4) == 0) return;                                // C19A1E beq C19A92 (-> C19ADC)
            bool reintentar = false;
            do
            {
                A3 = M.R32(A0); A0 += 4;                                // C19A22 movea.l (A0)+,A3
                D1 = SetW(D1, M.R16(A0)); A0 += 2;                      // C19A24 move.w (A0)+,D1
                uint pila = A0;                                         // C19A26 move.l A0,-(A7)
                Sub_C19D92();
                EspW(A0 + 0x28, 0x7F);
                D0 = 0;
                EspW(A0 + 0x22, (byte)D0);
                do
                {
                    D2 = SetW(D2, M.R16(A3 + 2 + (uint)(short)(ushort)D0));   // C19A38
                    EspW(A0 + 0x18, (byte)(D2 >> 8)); EspW(A0 + 0x1A, (byte)D2); // movep.w D2,($18,A0)
                    EspW(A0 + 0x20, (byte)D1);
                    EspW(A0 + 0x1E, (byte)(D1 >> 8));
                    Sub_C19D92();
                    D1 = SetW(D1, D1 + 1);
                    D0 = SetW(D0, D0 + 2);
                } while ((ushort)D0 < M.R16(A3));                       // C19A52 cmp.w (A3),D0 / bcs
                EspW(A0 + 0x28, 0xFF);
                do
                {
                    D1 = SetW(D1, D1 - 1);                              // C19A5C
                    EspW(A0 + 0x20, (byte)D1);
                    EspW(A0 + 0x1E, (byte)(D1 >> 8));
                    Sub_C19D92();
                    D0 = SetW(D0, D0 - 2);
                    uint i = (uint)(short)(ushort)D0;
                    D7 = SetB(D7, M.R8(A3 + 3 + i));
                    if ((byte)D7 != EspR(A0 + 0x14)) { reintentar = true; break; }
                    D7 = SetB(D7, M.R8(A3 + 2 + i));
                    if ((byte)D7 != EspR(A0 + 0x12)) { reintentar = true; break; }
                } while ((ushort)D0 != 0);                              // C19A86 tst.w D0 / bne
                A0 = pila;                                              // movea.l (A7)+,A0
                if (reintentar) break;                                  // C19A84 bra C19A0C
                WB(0xD8C4, RB(0xD8C4) - 1);                             // C19A8C
            } while (RB(0xD8C4) != 0);
            if (!reintentar) return;
        }
    }

    /// <summary>C19ADC: verificacion del programa cargado (seleccion de lectura 0x80 + comparacion de bytes con mascaras
    /// por registro especial); en la primera diferencia recarga desde C199BA (hasta 10 veces, luego trap #3, no traducido).</summary>
    void Sub_C19ADC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19ADC); /* CIC00092 */
        A3 = M.R32(0xFFFFD8B4) + 8;
        D3 = SetB(D3, M.R8(A3++));
        while ((byte)D3 != 0xFF)
        {
            D5 = SetB(D5, M.R8(A3++));
            D1 = SetB(D1, M.R8(A3++));
            D6 = SetW(D6, 0);
            if (!Sub_C19A94()) { D3 = SetB(D3, M.R8(A3++)); continue; }
            do
            {
                A6 = A4;
                Sub_C19D4C();
                bool saltar = false;
                if ((byte)D3 == 4)
                {
                    D1 = SetB(D1, M.R8(A3++));
                    byte b = (byte)D1;
                    if (b == 0xF4 || b == 0xF8 || b == 0xE8 || b == 0xE9 || (b >= 0xEA && b <= 0xF3)) { A3 += 3; saltar = true; }
                }
                if (!saltar)
                {
                    D4 = SetW(D4, 0x100); Sub_C19D9A();
                    A0 = 0;
                    while (true)
                    {
                        D2 = SetB(D2, M.R8(A3++));
                        byte b = (byte)D1;
                        if ((byte)D3 == 4)
                        {
                            if (A0 == 0)
                            {
                                if (b == 0xF9) D2 |= 0x3F;
                                if (b == 0xFA) D2 |= 0x07;
                                if (b == 0xFB) D2 |= 0x03;
                            }
                            if (A0 == 1 && b >= 0xF9 && b <= 0xFB) { A3 += 1; break; }   // C19B78 addq.w #1,A3 / bra C19BF2
                            if (A0 == 2)
                            {
                                if (b < 0xF8 && b >= 0xF5) D2 |= 0x0F;
                                if (b == 0xF1 || b == 0xF0) D2 |= 0xFF;
                                if (b <= 0xEF && b >= 0xEA) D2 = SetB(D2, 0);
                            }
                            A0++;
                        }
                        if ((byte)D2 != EspR(A6))
                        {
                            Sub_C19D5A();
                            A3 = M.R32(0xFFFFD8B4);
                            WB(0xD8B2, RB(0xD8B2) + 1);
                            if (RB(0xD8B2) < 0xA) { Sub_C199BA(); return; }   // C19BC8 bcs C199BA (vuelve al llamador de C19982)
                            throw new NoTraducido(0xC19BCC, "ES5510: programa no verifica tras 10 cargas (trap #3)");
                        }
                        A6 += 2;
                        if (A6 > A5) break;
                    }
                }
                Sub_C19D5A();                                     // C19BF2
                D6 = SetB(D6, D6 + 1);
                D1 = SetB(D1, D1 + 1);
            } while ((byte)D6 != (byte)D5);
            D3 = SetB(D3, M.R8(A3++));
        }
        Sub_C19D08();                                             // C19C06 bra C19D08
    }

    /// <summary>C198AA (llamado por el reset en C10994): inicializacion del ESP.</summary>
    public void Sub_C198AA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC198AA); /* CIC00092 */
        Sub_C19DDE();
        Sub_C19D92();
        EspW(A0 + 0x3E, 0xFF);
        EspW(A0 + 0x1C0, 0x9F);
        Sub_C19D92();
        D0 = 0xFF00; MovepLW(A0, D0);
        EspW(A0 + 0x140, 0xF4);
        Sub_C19D92();
        Sub_C19960();
        Sub_C19D92();
        D0 = 0xF0000; MovepLW(A0, D0);
        EspW(A0 + 0x140, 0xF8);
        EspW(A0 + 0x24, 3);
        EspW(A0 + 0x24, 2);
        EspW(A0 + 0x30, 0x63);
        Sub_C19D92();
        D0 = 0;
        do { EspW(A0 + (uint)(short)(ushort)D0, 0xFF); D0 = SetW(D0, D0 + 2); } while ((ushort)D0 <= 0x10);
        D0 = SetW(D0, 0);
        do { Sub_C19D92(); EspW(A0 + 0x1C0, D0); D0 = SetW(D0, D0 + 1); } while ((ushort)D0 != 0xA0);
        D2 = 0xFFFFFFFF; D1 = SetW(D1, 0xC0);
        Sub_C1996C();
        Sub_C19D92();
        EspW(A0, 0xFF);
        EspW(A0 + 0x140, 0xF9);
        D0 = 0;
        do { EspW(A0 + (uint)(short)(ushort)D0, 0); D0 = SetW(D0, D0 + 2); } while ((ushort)D0 <= 4);
        D0 = SetB(D0, 0xEA);
        do { Sub_C19D92(); EspW(A0 + 0x140, D0); D0 = SetW(D0, D0 + 1); } while ((ushort)D0 <= 0xF1);
    }

    // ---- C19C0A: parametros del programa ESP tras la carga (GPR 7C/7D, 7A/7B, 76/77 y rampa 7F). Paso 00029-5. ----

    /// <summary>C19CD6/C19CDA/C19CDE (-> C19CE4): GPR D1 = D2 &lt;&lt; 8 (C19D14).</summary>
    void Sub_C19CE4(int gpr) { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19CE4); /* CIC00092 */ D1 = (uint)gpr; D2 <<= 8; Sub_C19D14(); }

    /// <summary>C19E24/C19E2A: GPR D1 = C0A634[(FE - D3.w)/2] &lt;&lt; 8 (D3 = indice*2; 7D/7B/77 = complemento de 7C/7A/76).</summary>
    void Sub_C19E24(int gpr)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E24); /* CIC00092 */
        D1 = (uint)gpr;
        D3 = SetW(D3, (uint)(-(short)(ushort)D3)); D3 = SetW(D3, D3 + 0xFE);
        D2 = SetW(D2, M.R16(0xC0A634 + (uint)(short)(ushort)D3));
        D2 <<= 8; Sub_C19D14();
    }

    /// <summary>add.w #paso,D3 + C19CCE (bvc / D3 = 7FFF si desborda con signo).</summary>
    void SumaSat(int paso)
    {
        short a = (short)(ushort)D3; int r = a + paso;
        D3 = SetW(D3, (uint)r);
        if (r > short.MaxValue || r < short.MinValue) D3 = SetW(D3, 0x7FFF);
    }

    /// <summary>C19C38-style rampa: D3 = FF40 (o FED1) y sube de a paso escribiendo el GPR hasta &gt;= destino; final = destino.</summary>
    void RampaGpr(int gpr, uint dest, uint ini, int paso)
    {
        D3 = SetW(D3, ini);
        do { SumaSat(paso); D2 = SetW(D2, D3); Sub_C19CE4(gpr); } while ((ushort)D3 < (ushort)RW(dest));
        D2 = SetW(D2, RW(dest)); Sub_C19CE4(gpr);
    }

    /// <summary>C19C0A: A6=C84A; d8bc/d8be/d8c0 = C0A634[(10,A6)/(12,A6)/$D8D0]; complementos 7D/7B/77; 7C/7A/76 = 0,
    /// C19DD0, rampas +C0 de 7C/7A/76 y rampa +12F de 7F hasta la escala de $D7C6 (C19CE8).</summary>
    public void Sub_C19C0A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19C0A); /* CIC00092 */
        const uint A6 = 0xC84A, T = 0xC0A634;
        D3 = 0; D3 = SetB(D3, RB(A6 + 0x10)); D3 = SetW(D3, D3 + D3); WW(0xD8BC, M.R16(T + (uint)(short)(ushort)D3));
        Sub_C19E24(0x7D); D2 = 0; Sub_C19CE4(0x7C);
        D3 = 0; D3 = SetB(D3, RB(A6 + 0x12)); D3 = SetW(D3, D3 + D3); WW(0xD8BE, M.R16(T + (uint)(short)(ushort)D3));
        Sub_C19E24(0x7B); D2 = 0; Sub_C19CE4(0x7A);
        D3 = 0; D3 = SetB(D3, RB(0xD8D0)); D3 = SetW(D3, D3 + D3); WW(0xD8C0, M.R16(T + (uint)(short)(ushort)D3));
        Sub_C19E24(0x77); D2 = 0; Sub_C19CE4(0x76);
        Sub_C19DD0();
        RampaGpr(0x7C, 0xD8BC, 0xFF40, 0xC0);
        RampaGpr(0x7A, 0xD8BE, 0xFF40, 0xC0);
        RampaGpr(0x76, 0xD8C0, 0xFF40, 0xC0);
        Sub_C19CE8(); WW(0xD8BA, D2);
        RampaGpr(0x7F, 0xD8BA, 0xFED1, 0x12F);
    }

    // ---- 00030: moduladores de parametros ESP (A3 = C84A, bytes pares = parametros del preset) ----

    /// <summary>C1A354: modulador LFO. <paramref name="sitio"/> = direccion de la instruccion bsr/jsr que llama
    /// (move.l (A7),D0 / subq.l #4). Si no es $D8E0: D0 = 0. Si lo es: D0 = C1A37E * ext((A,A3)), filtro
    /// $D8DA += (D0 - $D8DA) asr 3 y D0.w = $D8DA asr 7.</summary>
    void Sub_C1A354(uint sitio)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A354); /* CIC00092 */
        D0 = sitio;
        if (D0 != M.R32(0xFFFFD8E0)) { D0 = 0; return; }
        Sub_C1A37E();
        D1 = SetB(D1, M.R8(A3 + 0xA)); D1 = SetW(D1, (uint)(sbyte)(byte)D1);
        D0 = (uint)((short)(ushort)D0 * (short)(ushort)D1);
        D0 = SetW(D0, D0 - RW(0xD8DA));
        D0 = SetW(D0, (uint)((short)(ushort)D0 >> 3));
        D0 = SetW(D0, D0 + RW(0xD8DA));
        WW(0xD8DA, D0);
        D0 = SetW(D0, (uint)((short)(ushort)D0 >> 7));
    }

    /// <summary>C1A37E: forma de onda por (8,A3)&amp;F en C0AEF8: 0 = nada; positivo = byte de RAM $5D86+n (move.b sobre
    /// D0.w); negativo = rampa en $D8E4 (bit 7 de $D8C6 elige subir de a (n&amp;7F) hasta 3FF o bajar de a (n asr 8) hasta 0), asr 3.</summary>
    void Sub_C1A37E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A37E); /* CIC00092 */
        D0 = SetB(D0, M.R8(A3 + 8)); D0 = SetW(D0, D0 & 0xF); D0 = SetW(D0, D0 + D0);
        D0 = SetW(D0, M.R16(0xC0AEF8 + (uint)(short)(ushort)D0));
        short w = (short)(ushort)D0;
        if (w == 0) return;
        if (w > 0) { D0 = SetB(D0, M.R8(Sx16(0x5D86) + (uint)w)); return; }
        byte f = RB(0xD8C6); WB(0xD8C6, f & 0x7F);
        if ((f & 0x80) == 0)
        {
            D0 = SetW(D0, (uint)((short)(ushort)D0 >> 8)); D0 = SetW(D0, D0 + RW(0xD8E4));
            if ((short)(ushort)D0 < 0) D0 = 0;
        }
        else
        {
            D0 = SetW(D0, D0 & 0x7F); D0 = SetW(D0, D0 + RW(0xD8E4));
            if ((short)(ushort)D0 > 0x3FF) D0 = SetW(D0, 0x3FF);
        }
        WW(0xD8E4, D0);
        D0 = SetW(D0, (uint)((short)(ushort)D0 >> 3));
    }

    /// <summary>C1A29C: add.b D0,D2 y C1A29E: saturacion por N/V (N sin V = 0, N con V = 7F).</summary>
    void Sub_C1A29C() => Sub_C1A29E((byte)D2, (byte)D0);

    void Sub_C1A29E(byte a, byte b)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A29E); /* CIC00092 */
        int s = (sbyte)a + (sbyte)b; byte r = (byte)s;
        D2 = SetB(D2, r);
        if ((r & 0x80) == 0) return;
        if (s < -128 || s > 127) D2 = SetW(D2, 0x7F); else D2 = 0;
    }

    /// <summary>C1A286: D2 = sat((E,A3) + modulador).</summary>
    void Sub_C1A286() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A286); /* CIC00092 */ Sub_C1A354(0xC1A286); D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xE)); Sub_C1A29C(); }

    /// <summary>C1A292: D2 = sat((6,A3) + modulador).</summary>
    void Sub_C1A292() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A292); /* CIC00092 */ Sub_C1A354(0xC1A292); D2 = 0; D2 = SetB(D2, M.R8(A3 + 6)); Sub_C1A29C(); }

    /// <summary>C1A270: D2 = sat(((C,A3)&amp;F)*8 + ((C,A3)&amp;F)/2 + modulador).</summary>
    void Sub_C1A270()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A270); /* CIC00092 */
        Sub_C1A354(0xC1A270);
        D2 = SetB(D2, M.R8(A3 + 0xC)); D2 = SetW(D2, D2 & 0xF); D1 = SetW(D1, D2);
        D2 = SetW(D2, D2 << 3); D1 = SetW(D1, Wd(D1) >> 1); D2 = SetW(D2, D2 + D1);
        Sub_C1A29C();
    }

    /// <summary>C1A32A: idx = ((8,A3)&amp;F0) asr 3; $D8DE = (($D8D6)+4)->[idx], $D8E2 = ($D8D6)->[idx] (palabras bajas de
    /// $D8DC/$D8E0: handler periodico y sitio modulado).</summary>
    void Sub_C1A32A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A32A); /* CIC00092 */
        D0 = SetB(D0, M.R8(A3 + 8)); D0 = SetW(D0, D0 & 0xF0); D0 = SetW(D0, (uint)((short)(ushort)D0 >> 3));
        A0 = M.R32(0xFFFFD8D6); A1 = M.R32(A0 + 4); A0 = M.R32(A0);
        WW(0xD8DE, M.R16(A1 + (uint)(short)(ushort)D0));
        WW(0xD8E2, M.R16(A0 + (uint)(short)(ushort)D0));
    }

    /// <summary>C1A326: guarda $D8DC, C1A32A y el rts salta al handler periodico anterior (lo deja sin modular).</summary>
    void Sub_C1A326() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A326); /* CIC00092 */ uint prev = M.R32(0xFFFFD8DC); Sub_C1A32A(); HandlerEsp(prev); }

    /// <summary>C19E3C: D3 += D3, A2 = C0A634, C19E2A: GPR D1 = A2[D3/2] &lt;&lt; 8.</summary>
    void Sub_C19E3C(int gpr)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E3C); /* CIC00092 */
        D1 = (uint)gpr; D3 = SetW(D3, D3 + D3); A2 = 0xC0A634;
        D2 = SetW(D2, M.R16(A2 + (uint)(short)(ushort)D3)); D2 <<= 8; Sub_C19D14();
    }

    /// <summary>C19E12: idx = sat((10,A3) + LFO); 7C = T[idx], 7D = T[7F-idx] (T = C0A634, &lt;&lt; 8).</summary>
    void Sub_C19E12()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E12); /* CIC00092 */
        Sub_C1A354(0xC19E12); D2 = 0; D2 = SetB(D2, M.R8(A3 + 0x10)); Sub_C1A29C(); D3 = SetW(D3, D2);
        Sub_C19E3C(0x7C); Sub_C19E24(0x7D);
    }

    /// <summary>C19E46: igual con (12,A3) sobre 7A/7B.</summary>
    void Sub_C19E46()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E46); /* CIC00092 */
        Sub_C1A354(0xC19E46); D2 = 0; D2 = SetB(D2, M.R8(A3 + 0x12)); Sub_C1A29C(); D3 = SetW(D3, D2);
        Sub_C19E3C(0x7A); Sub_C19E24(0x7B);
    }

    /// <summary>C19E5A: idx = $D8D0 sobre 76/77 (sin modulador).</summary>
    void Sub_C19E5A() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E5A); /* CIC00092 */ D3 = 0; D3 = SetB(D3, RB(0xD8D0)); Sub_C19E3C(0x76); Sub_C19E24(0x77); }

    /// <summary>C19E68: D3 = C1A286*1D00 + C1A292&lt;&lt;8 - 12C00; 6E = C1A292&lt;&lt;8; 68..61 = constantes + D3.</summary>
    void Sub_C19E68()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19E68); /* CIC00092 */
        Sub_C1A286(); D3 = SetW(D3, D2); D3 = Wd(D3) * 0x1D00;
        Sub_C1A292(); D2 <<= 8; D3 += D2; D3 -= 0x12C00;
        D1 = 0x6E; Sub_C19D14();
        foreach (var (g, k) in new (int, uint)[] { (0x68, 0x12F00), (0x67, 0x21800), (0x66, 0x28F00), (0x65, 0x1FA00),
                     (0x64, 0x11D600), (0x63, 0x117D00), (0x62, 0x112400), (0x61, 0x10E800) })
        { D2 = k; D1 = (uint)g; D2 += D3; Sub_C19D14(); }
    }

    /// <summary>C19F4A: GPR (D1.b) = D2 (bsr C19D14).</summary>
    void Sub_C19F4A(uint gprByte) { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19F4A); /* CIC00092 */ D1 = SetB(D1, gprByte); Sub_C19D14(); }

    /// <summary>C19F9E: D3.w = -D2.w; D5 = (D3.w*D2.w + 3FFFFFFF) asr 7; D3 &lt;&lt;= 8; D2 &lt;&lt;= 8.</summary>
    void Sub_C19F9E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19F9E); /* CIC00092 */
        D3 = SetW(D3, D2); D3 = SetW(D3, (uint)(-(short)(ushort)D3));
        D5 = SetW(D5, D3); D5 = (uint)((short)(ushort)D5 * (short)(ushort)D2);
        D5 += 0x3FFFFFFF; D5 = (uint)((int)D5 >> 7);
        D3 <<= 8; D2 <<= 8;
    }

    /// <summary>C19ED8: v = sat((0,A3)+LFO); GPR (0,L) = v&lt;&lt;16; w = clamp(ext((B,L))+v, (13,L)..(12,L)) &lt;&lt; 8 -&gt; C19F9E
    /// en (1..3,L); si (4,L) != FF: (4,L) = swap(sat((2,A3)+v) - v). L = lista $D8D2.</summary>
    void Sub_C19ED8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19ED8); /* CIC00092 */
        Sub_C1A354(0xC19ED8); D2 = 0; D2 = SetB(D2, M.R8(A3)); Sub_C1A29C();
        D7 = D2; A1 = M.R32(0xFFFFD8D2);
        D2 = D2 << 16 | D2 >> 16; Sub_C19F4A(M.R8(A1));
        D2 = SetB(D2, M.R8(A1 + 0xB)); D2 = SetW(D2, (uint)(sbyte)(byte)D2); D2 = SetW(D2, D2 + D7);
        if ((short)(ushort)D2 < 0 || (byte)D2 < M.R8(A1 + 0x13)) D2 = SetB(D2, M.R8(A1 + 0x13));
        else if ((byte)D2 > M.R8(A1 + 0x12)) D2 = SetB(D2, M.R8(A1 + 0x12));
        D2 = SetW(D2, D2 << 8);
        Sub_C19F9E(); Sub_C19F4A(M.R8(A1 + 1));
        D2 = D3; Sub_C19F4A(M.R8(A1 + 2));
        D2 = D5; Sub_C19F4A(M.R8(A1 + 3));
        if (M.R8(A1 + 4) == 0xFF) return;
        D2 = SetB(D2, M.R8(A3 + 2)); Sub_C1A29E((byte)D2, (byte)D7);
        D2 = SetB(D2, D2 - D7); D2 = D2 << 16 | D2 >> 16;
        Sub_C19F4A(M.R8(A1 + 4));
    }

    /// <summary>C19F50: w = (E,A3)&lt;&lt;8 -&gt; C19F9E en (C..E,L); si (F,L) != FF: w = (E,A3)*CC -&gt; (F..11,L).</summary>
    void Sub_C19F50()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19F50); /* CIC00092 */
        A1 = M.R32(0xFFFFD8D2);
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xE)); D2 = SetW(D2, D2 << 8);
        Sub_C19F9E(); Sub_C19F4A(M.R8(A1 + 0xC));
        D2 = D3; Sub_C19F4A(M.R8(A1 + 0xD));
        D2 = D5; Sub_C19F4A(M.R8(A1 + 0xE));
        D1 = SetB(D1, M.R8(A1 + 0xF));
        if ((byte)D1 == 0xFF) return;
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xE)); D2 = Wd(D2) * 0xCC;
        Sub_C19F9E(); Sub_C19D14();
        D2 = D3; Sub_C19F4A(M.R8(A1 + 0x10));
        D2 = D5; Sub_C19F4A(M.R8(A1 + 0x11));
    }

    /// <summary>C19FB4: v = sat(((C,A3)&amp;F0)/2 + LFO) &lt;&lt; 16 en (5,L); 7FFFFF - v en (6,L).</summary>
    void Sub_C19FB4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19FB4); /* CIC00092 */
        A1 = M.R32(0xFFFFD8D2);
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xC)); D2 = SetW(D2, D2 & 0xF0); D2 = SetW(D2, Wd(D2) >> 1);
        Sub_C1A354(0xC19FC4); Sub_C1A29C();
        D2 = D2 << 16 | D2 >> 16; D3 = 0x7FFFFF - D2;
        Sub_C19F4A(M.R8(A1 + 5));
        D2 = D3; Sub_C19F4A(M.R8(A1 + 6));
    }

    /// <summary>C19FE6: (A,L) = C08AA4[(4,A3)].</summary>
    void Sub_C19FE6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC19FE6); /* CIC00092 */
        A1 = M.R32(0xFFFFD8D2);
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 4)); D2 = SetW(D2, D2 + D2);
        D2 = SetW(D2, M.R16(0xC08AA4 + (uint)(short)(ushort)D2)); Sub_C19F4A(M.R8(A1 + 0xA));
    }

    /// <summary>C1A002: (9,L) = (6,A3) &lt;&lt; 7.</summary>
    void Sub_C1A002()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A002); /* CIC00092 */
        A1 = M.R32(0xFFFFD8D2);
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 6)); D2 = SetW(D2, D2 << 7); Sub_C19F4A(M.R8(A1 + 9));
    }

    /// <summary>C1A014: n = (C,A3)&amp;F; v = swap(n*8 + n asr 1) (palabra baja = palabra alta previa de D2) en (8,L); 7FFFFF - v en (7,L).</summary>
    void Sub_C1A014()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A014); /* CIC00092 */
        A1 = M.R32(0xFFFFD8D2);
        D2 = SetB(D2, M.R8(A3 + 0xC)); D2 = SetW(D2, D2 & 0xF);
        D0 = SetW(D0, D2); D0 = SetW(D0, D0 << 3); D2 = SetW(D2, (uint)((short)(ushort)D2 >> 1)); D2 = SetW(D2, D2 + D0);
        D2 = D2 << 16 | D2 >> 16; D3 = D2;
        Sub_C19F4A(M.R8(A1 + 8));
        D2 = 0x7FFFFF - D3; Sub_C19F4A(M.R8(A1 + 7));
    }

    /// <summary>C1A3CE: idx = clamp(((4,A3)&amp;7F) + LFO, 0, 63); GPR w0 = C08AA4[idx]; si w1 != 0: GPR w1 = (v*w2) asr 8
    /// (lista de palabras en ($D8D6)+8).</summary>
    void Sub_C1A3CE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A3CE); /* CIC00092 */
        Sub_C1A354(0xC1A3CE);
        A2 = M.R32(0xFFFFD8D6) + 8;
        D1 = SetW(D1, M.R16(A2)); A2 += 2;
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 4)); D2 = SetW(D2, D2 & 0x7F); D2 = SetW(D2, D2 + D0);
        if ((short)(ushort)D2 < 0) D2 = 0;
        else if ((short)(ushort)D2 > 0x63) D2 = SetW(D2, 0x63);
        D2 = SetW(D2, D2 + D2); D2 = SetW(D2, M.R16(0xC08AA4 + (uint)(short)(ushort)D2));
        D7 = D2; Sub_C19D14();
        D1 = SetW(D1, M.R16(A2)); A2 += 2;
        if ((ushort)D1 == 0) return;
        D2 = D7; D2 = Wd(D2) * M.R16(A2); A2 += 2; D2 = (uint)((int)D2 >> 8);
        Sub_C19D14();
    }

    /// <summary>C1A41A (handler de parametro de los presets con tabla $D8D6, p.ej. preset 4 C1A50C; 00095): C1A354;
    /// D3 = ((4,A3)&amp;7F) + D0 acotado a 0..63, + 8; A2 = $D8D6 + 8; por par (D1 reg, D2 factor) hasta D1 = 0:
    /// D2 = (D2 mulu D3) asr.l 5 y C19D14 (via C1A414).</summary>
    void Sub_C1A41A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A41A); /* CIC00092 */
        Sub_C1A354(0xC1A41A);
        D3 = 0; D3 = SetB(D3, M.R8(A3 + 4)); D3 = SetW(D3, D3 & 0x7F); D3 = SetW(D3, D3 + D0);
        if ((short)(ushort)D3 < 0) D3 = 0;
        else if ((short)(ushort)D3 > 0x63) D3 = SetW(D3, 0x63);
        D3 = SetW(D3, D3 + 8);
        A2 = M.R32(0xFFFFD8D6) + 8;
        D1 = SetW(D1, M.R16(A2)); A2 += 2;
        while ((ushort)D1 != 0)
        {
            D2 = SetW(D2, M.R16(A2)); A2 += 2;
            D2 = Wd(D2) * Wd(D3); D2 = (uint)((int)D2 >> 5);
            Sub_C19D14();
            D1 = SetW(D1, M.R16(A2)); A2 += 2;
        }
    }

    /// <summary>C10FA8 (via C10FBE/C10FC6/C10FD6): puntero word -> ROM: alto = C0 si bajo &gt;= 50E4, si no C1.</summary>
    static uint BancoRom(uint r) => ((r & 0xFFFF) >= 0x50E4 ? 0x00C00000u : 0x00C10000u) | (r & 0xFFFF);

    /// <summary>C0F496: A5 = CCB2 + 4*(4,A4).</summary>
    void Sub_C0F496() { D0 = 0; D0 = SetB(D0, M.R8(A4 + 4)); D0 = Wd(D0) * 4; A5 = Sx16(0xCCB2) + Sx16(D0); }

    /// <summary>C0C540: A0 = banco((0,A0)); A3 = (A0 + 2*D0.w).w.</summary>
    void Sub_C0C540() { A0 = BancoRom(Sx16(M.R16(A0))); D0 = SetW(D0, D0 + D0); A3 = Sx16(M.R16(A0 + Sx16(D0))); }

    /// <summary>C0C550: A4 = (0,A3); si (3,A3) &gt; 1 (con signo): A4 = (banco(A4) + 2*D0.w).w.</summary>
    void Sub_C0C550()
    {
        A4 = Sx16(M.R16(A3));
        if ((sbyte)M.R8(A3 + 3) <= 1) return;
        D0 = SetW(D0, D0 + D0); A4 = BancoRom(A4); A4 = Sx16(M.R16(A4 + Sx16(D0)));
    }

    /// <summary>C0CCDE: carry si la palabra alta de A1 es 0 y banco(A1) en [C06FFE, C07EEE); deja D0 = swap(A1) y A1 = banco(A1).</summary>
    bool Sub_C0CCDE()
    {
        D0 = A1 << 16 | A1 >> 16;
        if ((D0 & 0xFFFF) != 0) return false;
        A1 = BancoRom(A1);
        if (A1 < 0xC06FFE) return false;
        return A1 < 0xC07EEE;
    }

    /// <summary>C0CDB8: carry si D6.w en [7D04, 7EEE).</summary>
    bool Sub_C0CDB8() => Wd(D6) >= 0x7D04 && Wd(D6) < 0x7EEE;

    /// <summary>C0F57A: recorrido del arbol de parametros del preset A4; llama (8,nodo) con A3 = C84A en nodos 7D04..7EED con
    /// bit 7 de (4,nodo) a 0. No toca D2..D5: D2 pasa de un handler al siguiente (C1A014 usa su palabra alta).</summary>
    public void Sub_C0F57A()
    {
        Sub_C0F496();
        uint guardA5 = A5 & 0xFFFF;                                  // move.w A5,-(A7)
        D7 = 0; A0 = Sx16(guardA5);
        do
        {
            D0 = SetW(D0, D7); Sub_C0C540();
            D6 = 0;
            do
            {
                D0 = SetW(D0, D6); Sub_C0C550();
                A1 = Sx16(A4);
                if (Sub_C0CCDE() && (M.R8(A1 + 4) & 0x80) == 0)
                {
                    uint s6 = D6 & 0xFFFF, s7 = D7 & 0xFFFF, s3 = A3 & 0xFFFF;  // movem.w D6-D7/A3,-(A7)
                    D6 = SetW(D6, A1);
                    if (Sub_C0CDB8())
                    {
                        D0 = 0x00C10000u | M.R16(A1 + 8);
                        if ((D0 & 0xFFFF) != 0 && (D0 & 0xFFFF) != 0x6A62) { A3 = 0xFFFFC84A; A1 = D0; TrazaRecorridoEsp?.Invoke(D2, D6 & 0xFFFF); HandlerEsp(D0); }
                    }
                    D6 = Sx16(s6); D7 = Sx16(s7); A3 = Sx16(s3);             // movem.w (A7)+ extiende signo
                }
                D6 = SetW(D6, D6 + 1);
            } while ((byte)D6 != M.R8(A3 + 3));
            D7 = SetW(D7, D7 + 1); A0 = Sx16(guardA5);
        } while ((byte)D7 != M.R8(A0 + 3));
        A5 = Sx16(guardA5);
    }

    /// <summary>00044: ES5510 tras el arranque, calculado con ArranqueEsp sobre una copia de la RAM dada (no la modifica).</summary>
    public static Es5510 EspNativo(byte[] rom, byte[] ram)
    {
        var b = new Bus(rom); Array.Copy(ram, b.Ram, 0x10000);
        var d = new Driver(b) { Esp = new Es5510() };
        d.ArranqueEsp();
        return d.Esp;
    }

    /// <summary>C1A054 (init de los presets 0 y 2, (0,preset)): $D8D2 = C1A040; bra C1A468 (00095).</summary>
    void Sub_C1A054() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A054); /* CIC00092 */ WL(0xD8D2, 0xC1A040); Sub_C1A468(); }

    /// <summary>C1A0B4 (init del preset 3): $D8D2 = C1A0A0; bra C1A468 (00095; mismo patron que C1A054/C1A074).</summary>
    void Sub_C1A0B4() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A0B4); /* CIC00092 */ WL(0xD8D2, 0xC1A0A0); Sub_C1A468(); }

    /// <summary>C1A456: $D8DC = $D8E0 = C1A34C; rts (cola comun de C1A094/C1A468/C1A500; 00095).</summary>
    void Sub_C1A456() { WL(0xD8DC, 0xC1A34C); WL(0xD8E0, 0xC1A34C); }

    /// <summary>C1A500 (init del preset 4): $D8D6 = C1A50C; bra C1A456 (no toca $D8D2; 00095).</summary>
    void Sub_C1A500() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A500); /* CIC00092 */ WL(0xD8D6, 0xC1A50C); Sub_C1A456(); }

    /// <summary>C1A4B4 (init del preset 5): $D8D6 = C1A4C0; bra C1A094 (00095).</summary>
    void Sub_C1A4B4() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A4B4); /* CIC00092 */ WL(0xD8D6, 0xC1A4C0); Sub_C1A094(); }

    /// <summary>C1A47C (init del preset 6): $D8D6 = C1A488; bra C1A094 (00095).</summary>
    void Sub_C1A47C() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A47C); /* CIC00092 */ WL(0xD8D6, 0xC1A488); Sub_C1A094(); }

    /// <summary>C1A498 (init del preset 7): $D8D6 = C1A4A4; bra C1A094 (00095).</summary>
    void Sub_C1A498() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A498); /* CIC00092 */ WL(0xD8D6, 0xC1A4A4); Sub_C1A094(); }

    /// <summary>C1A4D0 (init del preset 8): $D8D6 = C1A4DC; bra C1A456 (00095; mismo patron que C1A500).</summary>
    void Sub_C1A4D0() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A4D0); /* CIC00092 */ WL(0xD8D6, 0xC1A4DC); Sub_C1A456(); }

    /// <summary>C1A4E8 (init del preset 9): $D8D6 = C1A4F4; bra C1A094 (00095; mismo patron que C1A4B4).</summary>
    void Sub_C1A4E8() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A4E8); /* CIC00092 */ WL(0xD8D6, 0xC1A4F4); Sub_C1A094(); }

    /// <summary>C1A536 (init del preset 12): $D8D6 = C1A548; $D8D0.b = 7F; bra C1A0D4 (00095).</summary>
    void Sub_C1A536() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A536); /* CIC00092 */ WL(0xD8D6, 0xC1A548); WB(0xD8D0, 0x7F); Sub_C1A0D4(); }

    /// <summary>C1A0D4: $D8D2 = C1A0C0; bra C1A456 (00095).</summary>
    void Sub_C1A0D4() { WL(0xD8D2, 0xC1A0C0); Sub_C1A456(); }

    /// <summary>C1A0E0 (handler de parametro del preset 11, 00095): D2 = (4,A3).b mulu 7000; D1.b = 68; C19D14;
    /// D2 = (4,A3).b mulu 7000 + 700100; D1.b = 64; C19D14.</summary>
    void Sub_C1A0E0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A0E0); /* CIC00092 */
        D2 = (uint)M.R8(A3 + 4) * 0x7000u; D1 = SetB(D1, 0x68); Sub_C19D14();
        D2 = (uint)M.R8(A3 + 4) * 0x7000u + 0x700100u; D1 = SetB(D1, 0x64); Sub_C19D14();
    }

    /// <summary>C1A074 (init del preset 1, (0,preset)): $D8D2 = C1A060; bra C1A468.</summary>
    void Sub_C1A074() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A074); /* CIC00092 */ WL(0xD8D2, 0xC1A060); Sub_C1A468(); }

    /// <summary>C1A094: $D8D2 = C1A080; bra C1A456 ($D8DC = $D8E0 = C1A34C; no toca $D8D6).</summary>
    void Sub_C1A094() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A094); /* CIC00092 */ WL(0xD8D2, 0xC1A080); WL(0xD8DC, 0xC1A34C); WL(0xD8E0, 0xC1A34C); }

    /// <summary>C1A110 (init del preset 10): C1A094; $D8C8.b = (A,A3); $D8C9 = 0; $D8CA = 0; $D8CC = 1; cae en C1A128.</summary>
    void Sub_C1A110()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A110); /* CIC00092 */
        Sub_C1A094();
        WB(0xD8C8, M.R8(A3 + 0xA)); WB(0xD8C9, 0); WW(0xD8CA, 0); WW(0xD8CC, 1);
        Sub_C1A128();
    }

    /// <summary>C1A128 (tick del preset 10): D0 = C1A37E; D3 = (A,A3), D4 = (4,A3); modo (8,A3)&amp;30:
    /// 0 = interpolacion lineal; 10 = rampa hacia D4&lt;&lt;8 (+8C) o D3&lt;&lt;8 (-82) segun D0 &gt;= 40;
    /// 20/30 = flanco de D0 por 20 invierte la direccion $D8CC. Termina en C1A19E (GPR 8E).</summary>
    void Sub_C1A128()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A128); /* CIC00092 */
        Sub_C1A37E();
        Gancho?.Invoke(0xC1A128);                                       // 00059 diagnostico: D0 de C1A37E, A3
        D3 = 0; D3 = SetB(D3, M.R8(A3 + 0xA));
        D4 = 0; D4 = SetB(D4, M.R8(A3 + 4));
        D1 = SetB(D1, M.R8(A3 + 8)); D1 = SetW(D1, D1 & 0x30);
        if ((ushort)D1 == 0)
        {
            D4 = SetW(D4, D4 - D3);
            D0 = (uint)((short)(ushort)D0 * (short)(ushort)D4);       // muls.w D4,D0
            D0 += D0;                                                   // add.l D0,D0
            D3 = SetW(D3, D3 << 8);
            D0 = SetW(D0, D0 + D3);
            Sub_C1A19E(); return;
        }
        bool bajar;
        if ((byte)D1 == 0x10)
        {
            D1 = SetW(D1, RW(0xD8C8));
            bajar = (short)(ushort)D0 < 0x40;
        }
        else
        {
            D1 = SetW(D1, RW(0xD8C8));                                  // C1A17C
            if ((short)(ushort)D0 >= 0x20 && (short)RW(0xD8CA) < 0x20) WW(0xD8CC, (uint)(-(short)RW(0xD8CC)));
            WW(0xD8CA, D0);
            bajar = (short)RW(0xD8CC) < 0;
        }
        if (!bajar)
        {
            D4 = SetW(D4, D4 << 8);                                     // C1A15E
            if (!((short)(ushort)D1 > (short)(ushort)D4)) D1 = SetW(D1, D1 + 0x8C);
        }
        else
        {
            D3 = SetW(D3, D3 << 8);                                     // C1A16A
            if ((short)(ushort)D1 > (short)(ushort)D3) D1 = SetW(D1, D1 - 0x82);
        }
        WW(0xD8C8, D1);                                                 // C1A174
        D0 = SetW(D0, D1);
        Sub_C1A19E();
    }

    /// <summary>C1A19E: D2 = hi(D0.w * 7F00 con signo) + 80 (palabra, alta = 0); GPR 8E (C19D14).</summary>
    void Sub_C1A19E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A19E); /* CIC00092 */
        D2 = 0x7F00;
        D2 = (uint)((short)(ushort)D0 * 0x7F00);                       // muls.w D0,D2
        D2 = D2 >> 16;                                                   // clr.w / swap
        D2 = SetW(D2, D2 + 0x80);
        D1 = SetW(D1, 0x8E);
        Sub_C19D14();
    }

    /// <summary>C1A1D2: swap D2; bra C19D14 (GPR D1 = D2 con la palabra baja en la alta).</summary>
    void Sub_C1A1D2() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1D2); /* CIC00092 */ D2 = (D2 << 16) | (D2 >> 16); Sub_C19D14(); }

    /// <summary>C1A314: C1A286; D2.w = (D2.w - 40) &lt;&lt; 1; D1 = 8C; C1A1D2.</summary>
    void Sub_C1A314()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A314); /* CIC00092 */
        Sub_C1A286();
        D2 = SetW(D2, D2 - 0x40);
        D2 = SetW(D2, D2 << 1);
        D1 = SetW(D1, 0x8C);
        Sub_C1A1D2();
    }

    /// <summary>C1A2AC: v = C1A286 (D7.w); d = (v-40 &lt; 0 ? -(v-40) : v-40+1)*2; lim = 80-d; w = min(C1A292, lim) con signo;
    /// GPR 8D = w*1FD; D3 = v*3FB+100: GPR 68 = 67 = D3, GPR 64 = 63 = D3+1FD00 (todas por C19D14, sin swap).</summary>
    void Sub_C1A2AC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A2AC); /* CIC00092 */
        Sub_C1A286();
        D7 = SetW(D7, D2);
        D2 = SetW(D2, D2 - 0x40);
        if ((short)(ushort)D2 < 0) D2 = SetW(D2, (uint)(-(short)(ushort)D2));
        else D2 = SetW(D2, D2 + 1);
        D2 = SetW(D2, D2 + D2);
        D4 = SetW(D4, 0x80u - (ushort)D2);
        Sub_C1A292();
        if ((short)(ushort)D2 > (short)(ushort)D4) D2 = SetW(D2, D4);
        D2 = (uint)(ushort)D2 * 0x1FD;
        D1 = SetB(D1, 0x8D); Sub_C19D14();
        D2 = SetW(D2, D7);
        D2 = (uint)(ushort)D2 * 0x3FB + 0x100;
        D3 = D2;
        D1 = SetB(D1, 0x68); Sub_C19D14();
        D2 = D3; D1 = SetB(D1, 0x67); Sub_C19D14();
        D3 += 0x1FD00;
        D2 = D3; D1 = SetB(D1, 0x64); Sub_C19D14();
        D2 = D3; D1 = SetB(D1, 0x63); Sub_C19D14();
    }

    /// <summary>C1A30A: C1A292; D1.w = 8D; C1A1D2.</summary>
    void Sub_C1A30A() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A30A); /* CIC00092 */ Sub_C1A292(); D1 = SetW(D1, 0x8D); Sub_C1A1D2(); }

    /// <summary>C1A1D8: D2 = (0,A3); D1.b = 81; C1A1D2.</summary>
    void Sub_C1A1D8() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1D8); /* CIC00092 */ D2 = 0; D2 = SetB(D2, M.R8(A3)); D1 = SetB(D1, 0x81); Sub_C1A1D2(); }

    /// <summary>C1A1B4 (00095): C1A354; D2 = (2,A3).b; add.b D0,D2: si desborda (V) D2.w = 7F (N=1) o FF80 (N=0);
    /// D1.b = 86; C1A1D2.</summary>
    void Sub_C1A1B4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1B4); /* CIC00092 */
        Sub_C1A354(0xC1A1B4);
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 2));
        int suma = (sbyte)(byte)D2 + (sbyte)(byte)D0; byte r = (byte)(D2 + D0);
        D2 = SetB(D2, r);
        if (suma > 127 || suma < -128) D2 = SetW(D2, (r & 0x80) != 0 ? 0x7Fu : 0xFF80u);
        D1 = SetB(D1, 0x86); Sub_C1A1D2();
    }

    /// <summary>C1A1E4: D1.b = 8F; D2.b = (6,A3); C1A1F6.</summary>
    void Sub_C1A1E4() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1E4); /* CIC00092 */ D1 = SetB(D1, 0x8F); D2 = SetB(D2, M.R8(A3 + 6)); Sub_C1A1F6(); }

    /// <summary>C1A1EE: D1.w = 99; D2.b = (C,A3); C1A1F6.</summary>
    void Sub_C1A1EE() { if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1EE); /* CIC00092 */ D1 = SetW(D1, 0x99); D2 = SetB(D2, M.R8(A3 + 0xC)); Sub_C1A1F6(); }

    /// <summary>C1A1F6: D2.w &amp;= F; D2.l = D2.w*D2.w (mulu); D2.w += 6; C1A1D2.</summary>
    void Sub_C1A1F6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A1F6); /* CIC00092 */
        D2 = SetW(D2, Wd(D2) & 0xF); D2 = Wd(D2) * Wd(D2); D2 = SetW(D2, Wd(D2) + 6);
        Sub_C1A1D2();
    }

    /// <summary>D2 = 0; D2.b = (off,A3); D2.w &amp;= F0; asr.w #1; D1.w = gpr; C1A1D2 (C1A200 / C1A224).</summary>
    void Sub_AltoAsr1(uint gpr, uint off)
    {
        D1 = SetW(D1, gpr); D2 = 0; D2 = SetB(D2, M.R8(A3 + off));
        D2 = SetW(D2, Wd(D2) & 0xF0); D2 = SetW(D2, (uint)((short)(ushort)D2 >> 1));
        Sub_C1A1D2();
    }

    /// <summary>C1A212: D1.w = 92; D2 = ((E,A3) &amp; F) &lt;&lt; 3; C1A1D2.</summary>
    void Sub_C1A212()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A212); /* CIC00092 */
        D1 = SetW(D1, 0x92); D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xE));
        D2 = SetW(D2, Wd(D2) & 0xF); D2 = SetW(D2, Wd(D2) << 3);
        Sub_C1A1D2();
    }

    /// <summary>C1A236: n = ((C,A3)&amp;F0)&gt;&gt;4; D2 = (n*n+3) swap, asr.l #1; D1.w = 8F; C19D14.</summary>
    void Sub_C1A236()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A236); /* CIC00092 */
        D2 = 0; D2 = SetB(D2, M.R8(A3 + 0xC)); D2 = SetW(D2, Wd(D2) & 0xF0); D2 = SetW(D2, Wd(D2) >> 4);
        D2 = Wd(D2) * Wd(D2); D2 = SetW(D2, Wd(D2) + 3);
        D2 = (D2 << 16) | (D2 >> 16); D2 = (uint)((int)D2 >> 1);
        D1 = SetW(D1, 0x8F); Sub_C19D14();
    }

    /// <summary>C1A252: C1A270; $D8D0 = D2.b; D3.w = D2.w; C19E60 (76/77).</summary>
    void Sub_C1A252()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A252); /* CIC00092 */
        Sub_C1A270(); WB(0xD8D0, (byte)D2); D3 = SetW(D3, D2);
        Sub_C19E3C(0x76); Sub_C19E24(0x77);
    }

    /// <summary>C1A25E: C1A270; si (4,A3) &lt; 0, D2.b = -D2.b; D1.w = 88; C1A1D2.</summary>
    void Sub_C1A25E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1A25E); /* CIC00092 */
        Sub_C1A270();
        if ((sbyte)M.R8(A3 + 4) < 0) D2 = SetB(D2, (uint)(-(sbyte)(byte)D2));
        D1 = SetW(D1, 0x88); Sub_C1A1D2();
    }

    /// <summary>00044: parte ESP de la tarea C0F4CC..C0F53C sobre la RAM actual: C198AA, programa (5,preset) por C19982,
    /// init (0,preset) con A3 = C84A, recorrido C0F57A, C19C0A; despues rampa de volumen C16AF2 hasta $D80E y un tick
    /// C19DF4 (LFO). Sustituye a Es5510.DesdeCaptura (estado del chip tras el arranque).</summary>
    public void ArranqueEsp()
    {
        Sub_C198AA();
        uint preset = M.R32(0xFFFFD78C);
        if (preset == 0) return;
        A4 = preset; D0 = 0; D0 = SetB(D0, M.R8(A4 + 5));
        Sub_C19982();
        A4 = preset;
        D0 = 0x00C10000u | M.R16(A4);
        if ((D0 & 0xFFFF) != 0) { A3 = 0xFFFFC84A; HandlerEsp(D0); }
        A4 = preset; Sub_C0F57A();
        Sub_C19C0A();
        for (int i = 0; i < 0x200 && RW(0xD80E) != RW(0xD7C6); i++) Sub_C16AF2();
        Sub_C19DF4();
    }

    /// <summary>Solo pruebas: (D2, nodo) antes de cada jsr (A1) de C0F57A (sitio C0F5C6).</summary>
    public Action<uint, uint>? TrazaRecorridoEsp;

    /// <summary>Entrada de prueba a C0F57A con D2 y A4 (preset) dados.</summary>
    public uint RecorridoEsp(uint d2, uint a4) { D2 = d2; A4 = a4; Sub_C0F57A(); return D2; }

    /// <summary>Handler de parametro con A3 = C84A (entrada de C0F57A / C1A34E).</summary>
    public void HandlerEspC84A(uint addr) { A3 = 0xFFFFC84A; HandlerEsp(addr); }

    /// <summary>Llamada indirecta a un handler de parametro ESP (jsr (A1) de C0F57A, jmp ($D8DC) de C1A34E).</summary>
    public void HandlerEsp(uint addr)
    {
        switch (addr & 0xFFFFFF)
        {
            case 0xC1A34C: return;
            case 0xC19E12: Sub_C19E12(); return;
            case 0xC19E46: Sub_C19E46(); return;
            case 0xC19E5A: Sub_C19E5A(); return;
            case 0xC19E68: Sub_C19E68(); return;
            case 0xC19ED8: Sub_C19ED8(); return;
            case 0xC19F50: Sub_C19F50(); return;
            case 0xC19FB4: Sub_C19FB4(); return;
            case 0xC19FE6: Sub_C19FE6(); return;
            case 0xC1A002: Sub_C1A002(); return;
            case 0xC1A014: Sub_C1A014(); return;
            case 0xC1A326: Sub_C1A326(); return;
            case 0xC1A054: Sub_C1A054(); return;   // 00095
            case 0xC1A074: Sub_C1A074(); return;
            case 0xC1A0B4: Sub_C1A0B4(); return;   // 00095
            case 0xC1A500: Sub_C1A500(); return;   // 00095
            case 0xC1A4B4: Sub_C1A4B4(); return;   // 00095
            case 0xC1A47C: Sub_C1A47C(); return;   // 00095
            case 0xC1A498: Sub_C1A498(); return;   // 00095
            case 0xC1A4D0: Sub_C1A4D0(); return;   // 00095
            case 0xC1A4E8: Sub_C1A4E8(); return;   // 00095
            case 0xC1A536: Sub_C1A536(); return;   // 00095
            case 0xC1A0E0: Sub_C1A0E0(); return;   // 00095
            case 0xC1A094: Sub_C1A094(); return;
            case 0xC1A110: Sub_C1A110(); return;
            case 0xC1A128: Sub_C1A128(); return;
            case 0xC1A3CE: Sub_C1A3CE(); return;
            case 0xC1A41A: Sub_C1A41A(); return;   // 00095
            case 0xC1A314: Sub_C1A314(); return;
            case 0xC1A2AC: Sub_C1A2AC(); return;
            case 0xC1A30A: Sub_C1A30A(); return;
            case 0xC1A1B4: Sub_C1A1B4(); return;   // 00095
            case 0xC1A1D8: Sub_C1A1D8(); return;
            case 0xC1A1E4: Sub_C1A1E4(); return;
            case 0xC1A1EE: Sub_C1A1EE(); return;
            case 0xC1A200: Sub_AltoAsr1(0x91, 0xE); return;
            case 0xC1A212: Sub_C1A212(); return;
            case 0xC1A224: Sub_AltoAsr1(0x89, 6); return;
            case 0xC1A236: Sub_C1A236(); return;
            case 0xC1A252: Sub_C1A252(); return;
            case 0xC1A25E: Sub_C1A25E(); return;
            default: throw new NoTraducido(addr, "ES5510: handler de parametro");
        }
    }
}
