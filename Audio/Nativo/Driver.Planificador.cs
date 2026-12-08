namespace SoundNative;

// Checkpoint 00037 (E3): planificador C10AD6 y traps #5..#8 del kernel de tareas (snd_flujo.asm C10AC4..C10B10, C10BFE..C10C7E)
// e init nativo de las tareas FB6A (C16A98) y FB80 (C18B16). Tabla ROM C06FDA: FB12 C0B646, FB28 C0F4BC, FB3E C13272,
// FB54 C16EF0, FB6A C16A98, FB80 C18B16. Toque R: registros del 68000 de la tarea (USP, pila, SR) no emulados; (C,TCB) y (8,TCB)
// conservan el valor de C10A6A y la reanudacion se modela con la PC guardada en (4,TCB) + metodo C# por PC.
public sealed partial class Driver
{
    /// <summary>Tareas cuyo init desde la PC de la tabla no esta traducido (se dejan pendientes sin correr).</summary>
    public readonly List<uint> TareasPendientes = new();

    /// <summary>C10AD6..C10B10: primera TCB FB12..FB80 con (2)^(3) != 0; clr.w (2), A5 = (A), clr.w (A), $134 = TCB.
    /// Devuelve la TCB elegida o 0 (stop #$2000: ninguna lista). omitir: TCB que no se consideran.</summary>
    public uint Planificador_C10AD6(Func<uint, bool>? omitir = null)
    {
        for (uint a2 = 0xFB12; a2 < 0xFB96; a2 += 0x16)
        {
            if (omitir?.Invoke(a2) == true) continue;
            if ((RB(a2 + 2) ^ RB(a2 + 3)) == 0) continue;        // C10ADA..C10AE4
            WW(a2 + 2, 0);                                        // C10AF4
            A5 = Sx16(RW(a2 + 0xA)); WW(a2 + 0xA, 0);             // C10AF8/C10AFC
            WW(0x134, a2);                                        // C10B00 (rte a (4,A2))
            return a2;
        }
        return 0;
    }

    /// <summary>C10AC4: guarda la PC de reanudacion en (4,$134) (USP/SR no emulados, toque R).</summary>
    void Ceder_C10AC4(uint pc) => WL(RW(0x134) + 4u, pc);

    /// <summary>trap #8 (C10C72): (12,$134) = D0.w; vuelve sin ceder.</summary>
    void Trap8() { if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 8); WW(RW(0x134) + 0x12u, Wd(D0)); }   // 00103 p3

    /// <summary>trap #7 (C10C4E): (14) = D0; espera de tiempo: (2) bit0 = D0 &lt; (12); (3) bit0 = 1; cede.</summary>
    void Trap7(uint pc)
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 7);   // 00103 p3
        uint a2 = RW(0x134);
        WW(a2 + 0x14, Wd(D0));
        WB(a2 + 2, RB(a2 + 2) | 1);
        if (Wd(D0) >= RW(a2 + 0x12)) WB(a2 + 2, RB(a2 + 2) & 0xFE);
        WB(a2 + 3, RB(a2 + 3) | 1);
        Ceder_C10AC4(pc);
    }

    /// <summary>trap #6 (C10C1E): espera de mensaje: (2) bit7 = 1; si la cola (E) no esta vacia la saca a (A) y limpia el bit;
    /// (3) bit7 = 1; cede.</summary>
    void Trap6(uint pc)
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 6);   // 00103 p3
        uint a2 = RW(0x134);
        WB(a2 + 2, RB(a2 + 2) | 0x80);
        uint q = RW(a2 + 0xE);
        if (q != 0)
        {
            WW(a2 + 0xA, q); WW(a2 + 0xE, RW(Sx16(q)));
            if (RW(a2 + 0xE) == 0) WW(a2 + 0x10, 0);
            WB(a2 + 2, RB(a2 + 2) & 0x7F);
        }
        WB(a2 + 3, RB(a2 + 3) | 0x80);
        Ceder_C10AC4(pc);
    }

    /// <summary>trap #5 (C10BFE): espera de tiempo O mensaje: parte de tiempo de trap #7 sin ceder y cae en trap #6.</summary>
    void Trap5(uint pc)
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 5);   // 00103 p3
        uint a2 = RW(0x134);
        WW(a2 + 0x14, Wd(D0));
        WB(a2 + 2, RB(a2 + 2) | 1);
        if (Wd(D0) >= RW(a2 + 0x12)) WB(a2 + 2, RB(a2 + 2) & 0xFE);
        WB(a2 + 3, RB(a2 + 3) | 1);
        Trap6(pc);
    }

    /// <summary>Corre la tarea elegida desde la PC de (4,TCB) hasta su primera cesion. false si la PC no esta traducida.</summary>
    bool CorrerDesdePc(uint tcb)
    {
        switch (RL(tcb + 4))
        {
            case 0xC16EF0: InitTarea_C16EF0(); return true;
            case 0xC16A98: InitTarea_C16A98(); return true;
            case 0xC18B16: InitTarea_C18B16(); return true;
            case 0xC13272: InitTarea_C13272(); return true;           // FB3E (00070 paso 3): init C13272..C13294 y trap #6
            case 0xC0B646: return Tarea_C0B646(tcb);                 // FB12 (00053 paso 9): solo C0B4A4; para en C0EEEA
            case 0xC0F4BC: Tarea_C0F4BC(); return true;              // FB28 (00047): registro ROM C06FDA, pila FD40
            case 0xC0F4AA: Reanudar_C0F4AA(); return true;           // FB28 tras trap #6 (mensaje)
            case 0xC0F4C4: Reanudar_C0F4C4(); return true;           // FB28 tras trap #7 0
            default: return false;
        }
    }

    // ---------------- 00047 (E7h): tarea FB28 C0F4BC (cola de presets ESP) ----------------
    // Modelo de continuaciones: cada metodo corre hasta la siguiente cesion (trap #6/#7) y guarda la PC de reanudacion en
    // (4,FB28). C0F4A8 se llama desde C0F4BC y C0F4CA con distinta direccion de retorno (pila de la tarea, no emulada):
    // se guarda en EsperaC0F4A8DesdeC0F4CA. La reanudacion por frame (C0F4AA / C0F4C4) se engancha en el paso 4.

    /// <summary>Direccion de retorno de la espera C0F4A8 en curso: false = C0F4BE (desde C0F4BC), true = C0F4CC (desde C0F4CA).</summary>
    bool EsperaC0F4A8DesdeC0F4CA;

    /// <summary>00053 paso 9: tarea FB12 C0B646. Primera instruccion jsr C0B4A4 (directorio de muestras, Driver.Muestras.cs).
    /// Punto de parada: las siguientes llamadas C0EEEA y C0CD22 no estan traducidas; la PC de la TCB queda en C0EEEA y se
    /// devuelve false (el planificador la registra en TareasPendientes y la omite), sin inventar logica ni escrituras.
    /// Toque R: en MAME el bucle se reparte en frames 47-59 (corre en el bucle principal entre ticks); aqui corre entero.</summary>
    bool Tarea_C0B646(uint tcb)
    {
        Sub_C0B4A4();
        WL(tcb + 4, 0xC0EEEA);
        return false;
    }

    /// <summary>C0F4BC: bsr C0F4A8 (trap #6, espera de mensaje en FB28; cede con PC C0F4AA).</summary>
    void Tarea_C0F4BC()
    {
        EsperaC0F4A8DesdeC0F4CA = false;
        Trap6(0xC0F4AA);
    }

    /// <summary>C0F4AA..C0F4BA (tras el trap #6 de C0F4A8): si $FB36 != 0 libera el nodo y vuelve a esperar; si no,
    /// D0 = (2,A5), trap #4 y retorna: a C0F4BE (trap #8 D0, trap #7 0, cede con PC C0F4C4) o a C0F4CC.</summary>
    void Reanudar_C0F4AA()
    {
        if (TrazaC0F536) Console.Error.WriteLine($"[C0F4AA] t={M.TiempoUs}us FB36={RW(0xFB36):X4} D790={RB(0xD790):X2}");
        if (RW(0xFB36) != 0) { Trap4(); Trap6(0xC0F4AA); return; }  // C0F4AA..C0F4B2
        D0 = SetW(D0, M.R16(A5 + 2));                               // C0F4B4
        Trap4();                                                    // C0F4B8
        if (EsperaC0F4A8DesdeC0F4CA) { Cuerpo_C0F4CC(); return; }
        Trap8();                                                    // C0F4BE
        D0 = 0; Trap7(0xC0F4C4);                                    // C0F4C0/C0F4C2
    }

    /// <summary>C0F4C4: si $FB36 != 0 (llego otro mensaje) C0F4CA bsr C0F4A8; si no, C0F4CC.</summary>
    void Reanudar_C0F4C4()
    {
        if (RW(0xFB36) != 0) { EsperaC0F4A8DesdeC0F4CA = true; Trap6(0xC0F4AA); return; }
        Cuerpo_C0F4CC();
    }

    /// <summary>C0F4CC..C0F576: C0F440; si C (preset ya cargado) solo C0F57A. Si no: $D790 = D1, $D78C = A4, C19982 con
    /// (5,A4) (A2/A4 preservados); si $FB36 != 0 -> $D790 = FF y vuelve a C0F4CA. Si $D792: copia (6..F,A4) a (A2+0x12..0)
    /// paso -2 y C0D342. Handler (0,A4) con A3 = C84A, C0F57A, C179DA si $CF82 o $D791, C19C0A. C0F546: si $D792 y
    /// $D5F4 en {16,17} y $D6CE == 8 encola C578 en FB12. $D791 = 0 y bra C0F4BC.</summary>
    void Cuerpo_C0F4CC()
    {
        if (TrazaC0F536) Console.Error.WriteLine($"[C0F4CC] t={M.TiempoUs}us D0={D0:X8} D790={RB(0xD790):X2}");
        if (Sub_C0F440()) Sub_C0F57A();                             // C0F4CC/C0F4D0 bcs C0F544
        else
        {
            WB(0xD790, D1);                                         // C0F4D2
            WL(0xD78C, A4);                                         // C0F4D6
            D0 = 0; D0 = SetB(D0, M.R8(A4 + 5));                    // C0F4DA
            uint a2 = A2, a4 = A4;                                  // C0F4E0 movem.l A2/A4
            Sub_C19982();
            A2 = a2; A4 = a4;
            if (RW(0xFB36) != 0)                                    // C0F4EE
            {
                if (TrazaC0F536) Console.Error.WriteLine($"[C0F4F4] t={M.TiempoUs}us FB36!=0");
                WB(0xD790, 0xFF);                                   // C0F4F4
                EsperaC0F4A8DesdeC0F4CA = true; Trap6(0xC0F4AA);    // C0F4F8 bra C0F4CA
                return;
            }
            if (RB(0xD792) != 0)                                    // C0F4FA
            {
                D1 = SetW(D1, 0x12);
                for (int d0 = 9; d0 >= 0; d0--)                     // C0F504 dbra
                {
                    M.W8(A2 + Sx16(D1), M.R8(A4 + 6 + (uint)d0));
                    D1 = SetW(D1, D1 - 2);
                }
                D0 = SetW(D0, 0xFFFF);
                Sub_C0D342();                                       // C0F510
            }
            D0 = 0x00C10000u | M.R16(A4);                           // C0F514/C0F51A
            if ((D0 & 0xFFFF) != 0) { A3 = 0xFFFFC84A; A2 = D0; HandlerEsp(D0); }  // C0F520 jsr (A2)
            Sub_C0F57A();                                           // C0F528
            if (TrazaC0F536) Console.Error.WriteLine($"[C0F52A] t={M.TiempoUs}us CF82={RB(0xCF82):X2} D791={RB(0xD791):X2} D891={RB(0xD891):X2}");
            if (RB(0xCF82) != 0 || RB(0xD791) != 0)                 // C0F52A..C0F536
            {
                if (TrazaC0F536) Console.Error.WriteLine($"[C0F536] t={M.TiempoUs}us CF82={RB(0xCF82):X2} D791={RB(0xD791):X2} D891={RB(0xD891):X2} D85A={RB(0xD85A):X2}");
                Sub_C179DA();
            }
            Sub_C19C0A();                                           // C0F53C
        }
        if (RB(0xD792) != 0)                                        // C0F546
        {
            byte d5f4 = RB(0xD5F4);
            if ((d5f4 == 0x16 || d5f4 == 0x17) && RW(0xD6CE) == 8)
            {
                Trap3();                                            // C0F564
                M.W16(A5 + 2, 0xC578);
                A1 = 0xFFFFFB12;
                Trap9();                                            // C0F570
            }
        }
        WB(0xD791, 0);                                              // C0F572
        Tarea_C0F4BC();                                             // C0F576 bra C0F4BC
    }

    /// <summary>C0D342: A0 = C84A; si $D78A copia a C9F8 (C0D322); si $5E58.w == 1: $D4C0 = FF y copia a C860.</summary>
    void Sub_C0D342()
    {
        A0 = 0xFFFFC84A;
        if (RB(0xD78A) != 0) { A1 = 0xFFFFC9F8; Sub_C0D322(); }
        A1 = 0xFFFFC860;
        if (RW(0x5E58) == 1) { WB(0xD4C0, 0xFF); Sub_C0D322(); }
    }

    /// <summary>C119FA (00124): D0.w = ($D727 &lt;&lt; 14) con byte bajo = $D726.</summary>
    void Sub_C119FA()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC119FA); /* 00124 */
        D0 = SetW(D0, (uint)(RB(0xD727) << 14));
        D0 = SetB(D0, RB(0xD726));
    }

    /// <summary>C118FA (00124): carry (true) si $D5E8 = 0 (C0D366). Con $D5E8 != 0 lee el puerto 2E0001 (C11894): no traducido.</summary>
    bool Sub_C118FA()
    {
        if (RB(0xD5E8) == 0) return true;
        throw new NoTraducido(0xC11900, "C118FA: $D5E8 != 0 (C11894 puerto 2E0001)");
    }

    /// <summary>C11910 (00124): C118FA; con carry sale con carry (resto depende de D6 de C11894).</summary>
    bool Sub_C11910()
    {
        if (Sub_C118FA()) return true;
        throw new NoTraducido(0xC11914, "C11910: sin carry de C118FA");
    }

    /// <summary>C0BE3E (00124): C119FA; $D727 = $D728; modo 2/3 consulta C118FA/C11910 (carry -> C0BECC no traducido); C119FA.</summary>
    void Sub_C0BE3E()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0BE3E); /* 00124 */
        Sub_C119FA();
        D0 = SetB(D0, RB(0xD728));
        WB(0xD727, D0);
        if ((byte)D0 == 2) { if (Sub_C118FA()) throw new NoTraducido(0xC0BECC, "C0BE3E: modo 2 con carry"); }
        else if ((byte)D0 == 3) { if (Sub_C11910()) throw new NoTraducido(0xC0BECC, "C0BE3E: modo 3 con carry"); }
        Sub_C119FA();
    }

    /// <summary>C0D2FC (00124): copia C84A -> C84B via C0D322, A0 += 182 y cae en C0D30E.</summary>
    void Sub_C0D2FC()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0D2FC); /* 00124 */
        uint a0 = A0;
        A0 = 0xFFFFC84A;
        A1 = A0 + 1;
        Sub_C0D322();
        A0 = a0 + 0x182;
        Sub_C0D30E();
    }

    /// <summary>C0D30E (00124): (movem.l D2-D7/A2-A6) A1 = C84A, C0D322 (A0 -> C84A), C0F42C.</summary>
    void Sub_C0D30E()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0D30E); /* 00124 */
        uint d2 = D2, d3 = D3, d4 = D4, d5 = D5, d6 = D6, d7 = D7, a2 = A2, a3 = A3, a4 = A4, a5 = A5, a6 = A6;
        A1 = 0xFFFFC84A;
        Sub_C0D322();
        Sub_C0F42C();
        D2 = d2; D3 = d3; D4 = d4; D5 = d5; D6 = d6; D7 = d7; A2 = a2; A3 = a3; A4 = a4; A5 = a5; A6 = a6;
    }

    /// <summary>C0F42C (00124): $D792 = 0; nodo (trap #3) con (2,A5) = D0.w, encolado en FB28 (trap #9).</summary>
    void Sub_C0F42C()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC0F42C); /* 00124 */
        WB(0xD792, 0);
        uint d0 = Wd(D0);
        Trap3();
        M.W16(A5 + 2, d0);
        A1 = 0xFFFFFB28;
        Trap9();
    }

    /// <summary>C0D322: (14,A1) = ((14,A1) &amp; E0) | ((14,A0) &amp; 1F); bytes pares (A0+12..0) -> (A1+12..0).</summary>
    void Sub_C0D322()
    {
        D1 = SetB(D1, M.R8(A0 + 0x14) & 0x1Fu);
        M.W8(A1 + 0x14, (byte)((M.R8(A1 + 0x14) & 0xE0) | (D1 & 0xFF)));
        for (int d1 = 0x12; d1 >= 0; d1 -= 2) M.W8(A1 + (uint)d1, M.R8(A0 + (uint)d1));
        D1 = SetW(D1, 0xFFFE);
    }

    /// <summary>Init de tareas por planificador: cada vuelta elige por prioridad fija; las PC no traducidas quedan en
    /// TareasPendientes y se omiten (toque R: su init no corre). Termina en el stop #$2000 (ninguna lista).</summary>
    /// <summary>Contador de vueltas de FB28 corridas por PlanificarFrame (diagnostico de pruebas).</summary>
    public int VueltasFb28 { get; private set; }

    /// <summary>00048 paso 5: planificacion por frame. Hasta 8 vueltas de C10AD6 solo para FB28 (FB3E y FB54 las atiende Tick).
    /// PC no traducida -> Evento "pendiente" y sale.</summary>
    void PlanificarFrame()
    {
        int r = 0;
        if (CorrutinaEsp is { Activa: true })
        {
            // Carga ESP de FB28 en curso: continua donde cedio EspW; FB28 no se vuelve a correr mientras siga viva.
            if (EsperaEsp > 0)
            {
                EsperaEsp--; WW(0xFB3A, EsperaEsp);                // trap #8: FB28 dormida, sin presupuesto ni replanificacion
                if (EsperaEsp > 0) return;
            }
            if (!ReanudarCorrutinaEsp(out _, 0xFB28)) return;
            r = 1;
        }
        for (; r < 8; r++)
        {
            uint t = Planificador_C10AD6(x => x != 0xFB28);
            if (t == 0) return;
            bool ok = false;
            if (ReparteEsp)
            {
                CorrutinaEsp?.Dispose(); EsperaEsp = 0;
                CorrutinaEsp = new Corrutina();
                CorrutinaEsp.Iniciar(() => { SrEsp = 0x0000; ok = CorrerDesdePc(t); });   // 00050 paso 9: bucle principal, IPL 0 ($D8B8 = 0000 en MAME f299-f306)
                if (!ReanudarCorrutinaEsp(out bool fin, t)) return;   // cedio: sigue en el proximo tick
                if (!fin) return;
            }
            else
            {
                try { ok = CorrerDesdePc(t); }
                catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0, e.Message)); return; }
                VueltasFb28++;
            }
            if (!ok) { Eventos.Add(new Evento("pendiente", RL(t + 4), 0, $"PC tarea {t:X4} no traducida")); return; }
        }
    }

    /// <summary>00050: escrituras ESP por tick. Origen: 1 tick = 996 us y ~15,3 us por escritura ESP en MAME
    /// (996 / 15,3 ~ 65; medido en 00049: ~65 escrituras por tick, f303..f305 ~ 1000 por frame de ~17 ticks).
    /// 00050 paso 10: corregido a 60. Log MAME (00046-paso-02-ram): carga f300 62,4 escr/1000 u, carga f305 59,96;
    /// con 60 $FB3A al final de f300/f301/f302 = 25/14/03 (igual a ram_f301..303) y 3760/3785 coincidencias;
    /// 59/61/62/63/65 dan 26/24/25/.. o peores coincidencias. Es un promedio: el coste real por escritura varia segun el bucle.</summary>
    public static readonly int EscriturasEspPorTick = int.TryParse(Environment.GetEnvironmentVariable("SN_ESP_POR_TICK"), out var ept) ? ept : 60;   // 00085 p9: barrido

    /// <summary>00050: true = la tarea FB28 corre en <see cref="CorrutinaEsp"/> con presupuesto por tick (EspW cede).</summary>
    public bool ReparteEsp = true;

    /// <summary>Recarga el presupuesto y reanuda la corrutina de FB28. Devuelve true si termino (dispuesta, presupuesto -1);
    /// false si cedio o fallo (NoTraducido -> Evento "pendiente"). La senal Descartada de Dispose no es NoTraducido.</summary>
    bool ReanudarCorrutinaEsp(out bool fin, uint t)
    {
        fin = false;
        PresupuestoEsp = CpuCiclos.PresupuestoEsp ? (int)Math.Max(0, (CpuCiclos.CiclosTick - CpuCiclos.CiclosTickActual) / CpuCiclos.CosteEscrituraEsp) : EscriturasEspPorTick;   // 00105 p2: escrituras que caben en lo que queda del tick
        bool sigue;
        ushort srIrq = SrEsp;                                     // 00050 paso 9: el SR del tick (IRQ) no hereda el de la corrutina
        try { sigue = !CorrutinaEsp!.Reanudar(); }
        catch (NoTraducido e)
        {
            Eventos.Add(new Evento("pendiente", e.Addr, 0, e.Message)); SrEsp = srIrq;
            CorrutinaEsp!.Dispose(); CorrutinaEsp = null; PresupuestoEsp = -1; EsperaEsp = 0;
            return false;
        }
        SrEsp = srIrq;
        if (sigue) { PresupuestoEsp = -1; return false; }
        CorrutinaEsp!.Dispose(); CorrutinaEsp = null; PresupuestoEsp = -1; EsperaEsp = 0;
        VueltasFb28++;
        fin = true;
        return true;
    }

    public void PlanificarInit()
    {
        var omit = new HashSet<uint>();
        for (int n = 0; n < 64; n++)
        {
            uint t = Planificador_C10AD6(omit.Contains);
            if (t == 0) return;
            if (!CorrerDesdePc(t)) { TareasPendientes.Add(RL(t + 4)); omit.Add(t); WB(t + 3, 1); }
        }
    }

    /// <summary>Tarea FB6A C16A98..C16AAA: $D80E = 7F, C16A84 ($5122 = 7F, $D812 = 4, $D818 = 1), trap #8 0C, trap #7 0.</summary>
    void InitTarea_C16A98()
    {
        WW(0xD80E, 0x7F);
        WB(0x5122, 0x7F); WW(0xD812, 4); WB(0xD818, 1);           // C16A84
        D0 = SetW(D0, 0xC); Trap8();                              // C16AA0
        D0 = SetW(D0, 0); Trap7(0xC16AAC);                        // C16AA6
    }

    /// <summary>Tarea FB54 C16EF0..C16F30: C179DA (voces), C19154 (lista $D8A0 vacia, $D8A6 = FFFF), $D86A = 0, $D86C = 7FFF,
    /// $D880 = 6E1, $D882 = A, y el bucle C16F0E hasta la primera cesion (trap #6 si $D8A6 &lt; 0; trap #8/#5 si &gt; 0).</summary>
    void InitTarea_C16EF0()
    {
        Sub_C179DA();
        WW(0xD8A0, 0); WW(0xD8A6, 0xFFFF);                         // C19154
        WW(0xD86A, 0); WW(0xD86C, 0x7FFF); WW(0xD880, 0x6E1); WW(0xD882, 0xA);
        for (;;)
        {
            Sub_C177F6();                                         // C16F0E
            D0 = SetW(D0, RW(0xD8A6));
            if (Wd(D0) == 0) { Sub_C191E8(); Sub_C172E2(); continue; }
            if ((short)Wd(D0) < 0) { Trap6(0xC16F26); return; }   // C16F24
            Trap8(); D0 = SetW(D0, 0); Trap5(0xC16F32); return;   // C16F2A/C16F30
        }
    }

    /// <summary>C179DA: cabecera $D844 (5 words autoenlazadas), $D868 = 1F/14 segun $D528, voces $D94A + n*AA (lista doble
    /// desde $D844, (22) = C60A + 8n, rampas a 0, $C80A+2n = n), anillo (24)/(26) con $D85A/$D970 y C17A88 por voz.</summary>
    static readonly bool TrazaC0F536 = Environment.GetEnvironmentVariable("SN_TRAZA_C0F536") == "1";   // 00079 p6

    /// <summary>00079 p4: re-init minima de ROM (sustituye a FB12 sin traducir): st $D790=FF (= C0B6B4), D0 = 1, C0F430
    /// (mensaje a FB28); el bucle FB28 traducido (C0F4BC..C0F576) llega a C0F536 -> C179DA si CF82 != 0.</summary>
    internal void ReinitRomFb12()
    {
        WB(0xD790, 0xFF);
        D0 = 1;
        Sub_C0F430();
    }

    internal int CuentaC179DA, D891EnC179DA = -1;   // 00079 p7: diagnostico (cuantas veces corrio C179DA y fase D891)
    internal void Sub_C179DA()   // 00076 p6: internal para el parche de sesion de SesionTest
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC179DA); /* CIC00092 */
        CuentaC179DA++; D891EnC179DA = RB(0xD891);
        A0 = 0xD844;
        for (int i = 0; i < 5; i++) { WW(A0, A0); WW(A0 + 2, A0); A0 += 4; }  // C179E2: move.w A0,(A0); move.w (A0)+,(A0)+
        WW(0xD868, RB(0xD528) != 0 ? 0x1F : 0x14);
        D7 = 0; A4 = 0xD94A; A5 = 0xC60A; A2 = 0xC80A;
        do
        {
            WW(A4 + 0xC, D7);                                     // C17A0C
            A1 = RW(0xD844); WW(0xD844, A4); WW(A4 + 2, 0xD844); WW(A4, A1); WW(A1 + 2, A4);
            WW(A4 + 0xA4, 0); WW(A4 + 0xA8, 0); WW(A4 + 0x22, A5);
            WL(A5 + 0x100, 0); WL(A5, 0); A5 += 4; WL(A5 + 0x100, 0); WL(A5, 0); A5 += 4;
            WW(A2, D7); A2 += 2;
            A4 += 0xAA; D7++;
        } while ((short)D7 <= (short)RW(0xD868));
        A4 = 0xD94A; WW(0xD85A, A4);                              // C17A48
        D7 = 0;
        do { A5 = A4; A4 = A5 + 0xAA; WW(A5 + 0x24, A4); WW(A4 + 0x26, A5); D7++; } while ((short)D7 < (short)RW(0xD868));
        WW(A4 + 0x24, RW(0xD85A)); WW(0xD970, A4);                // C17A68
        A4 = Sx16(0xD94A);
        for (int n = (short)RW(0xD868); n >= 0; n--) { Sub_C17A88(); A4 += 0xAA; }   // C17A7A dbra
    }

    /// <summary>Tarea FB80 C18B16..C18C06: D896..D89E, C18B34 (trap #8 4000, D892 = 3FFF, D894 = 0), D890 = 0, ranura 0
    /// (C18B4C) y trap #7 con D892.</summary>
    void InitTarea_C18B16()
    {
        WW(0xD896, 3); WW(0xD898, 0x32); WB(0xD89A, 3); WW(0xD89C, 0x1800); WW(0xD89E, 4);
        D0 = SetW(D0, 0x4000); Trap8();                           // C18B34
        WW(0xD892, 0x3FFF); WW(0xD894, 0);                        // C18B3A..C18B44
        WW(0xD890, 0);                                            // C18B48
        Ranura_C18B4C();
        D0 = SetW(D0, RW(0xD892)); Trap7(0xC18C08);               // C18C02
    }
}
