namespace SoundNative;

/// <summary>00092: contador de ciclos 68000 por rutina traducida (opt-in SN_CPU_CICLOS=1, apagado por defecto).
/// Cada Sub_C1xxxxx llama a Rut al entrar (linea marcada CIC00092, insertada por tools/medicion/ciclos68k/instrumentar.py).
/// Coste = ciclos propios por llamada medidos en MAME (data/ciclos68k/rutinas.tsv, factor 0,903 de 00091 paso 3).
/// Solo mide: no cambia el planificador ni la salida. Volcado por Bus.Seccion en SN_CPU_CICLOS_OUT al salir.</summary>
public static class CpuCiclos
{
    public static readonly bool Presupuesto = Environment.GetEnvironmentVariable("SN_CPU_PRESUPUESTO") != "0";
    /// <summary>00105 p2: la carga ESP de FB28 cede por ciclos del tick (en vez de 60 escrituras/tick). Requiere SN_CPU_PRESUPUESTO=1.</summary>
    public static readonly bool PresupuestoEsp = Presupuesto && Environment.GetEnvironmentVariable("SN_CPU_ESP") == "1";
    /// <summary>00105 p2: ciclos de FB28 por escritura ESP durante la carga de preset (oraculo, preset 10, 100 ms: 902788 ciclos / 3678 escrituras).</summary>
    public const int CosteEscrituraEsp = 245;   // ranura FB28 completa del oraculo (incluye IRQ y traps linea que caen dentro): 902788 ciclos / 3678 escrituras en 100 ms; f303-f305: 711002 / 2928 = 243 (tmp/00105/esp-rut.txt)   // 00101: ciclos por bloque desde la ROM
    public static readonly bool Activo = Environment.GetEnvironmentVariable("SN_CPU_CICLOS") is "1" or "2" || Presupuesto;
    static readonly Dictionary<uint, int> Tabla = Activo ? Cargar() : new();
    public static readonly Dictionary<string, long> PorSeccion = new();
    public static readonly Dictionary<string, long> Llamadas = new();
    public static long Total;

    static Dictionary<uint, int> Cargar()
    {
        var t = new Dictionary<uint, int>();
        string? f = Environment.GetEnvironmentVariable("SN_CPU_CICLOS_TABLA");
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); f == null && d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "data", "ciclos68k", "rutinas.tsv"))) f = Path.Combine(d.FullName, "data", "ciclos68k", "rutinas.tsv");
        if (f == null) return t;
        foreach (var l in File.ReadLines(f).Skip(1)) { var p = l.Split('\t'); t[Convert.ToUInt32(p[0], 16)] = int.Parse(p[2]); }
        if (Environment.GetEnvironmentVariable("SN_CPU_CICLOS_OUT") is string o && o != "")
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Volcar(o);
        return t;
    }

    /// <summary>00101 paso 2: ciclos por bloque basico (CicloBloques.g.cs, AUTOGENERADO desde la ROM). Indice perezoso.</summary>
    static Dictionary<uint, (int n, int t)>? bloques;
    static Dictionary<uint, int>? fijos;
    public static long CiclosBloques;
    public static readonly Dictionary<string, long> BloquesPorSeccion = new();
    /// <summary>Suma el coste del bloque que empieza en <paramref name="addr"/> (salida no tomada o tomada). Solo con SN_CPU_PRESUPUESTO=1.</summary>
    public static void Bloque(Bus m, uint addr, bool tomado = false)
    {
        if (bloques == null)
        {
            bloques = new();
            var t = CicloBloques.Tabla;
            for (int i = 0; i + 3 < t.Length; i += 4) bloques[t[i]] = ((int)t[i + 2], (int)t[i + 3]);
        }
        if (!bloques.TryGetValue(addr, out var c)) return;
        int v = tomado ? c.t : c.n;
        CiclosTickActual += v;
        if (Fuera(m)) return;
        CiclosBloques += v;
        BloquesPorSeccion[m.Seccion] = BloquesPorSeccion.GetValueOrDefault(m.Seccion) + v;
    }

    // ---- 00102 paso 11: funciones de coste de lo que el port no tiene como Sub_ (constantes medidas en el oraculo, ROM real + tabla UM,
    // estado MAME, c81/158 30 ms: tools/medicion/ciclos68k/costes_nosub.py -> tmp/00102/nosub.txt) ----
    public const int CiclosTick = 15238;
    // 00104 p9: ciclos por tick disponibles para FB3E durante la carga de cancion (03 81): tick menos IRQ (362), planificador (793),
    // C18A2E (677), fundido (31) y camino IRQ C10DA0/C110C2/C11292/C12E3E (~1400 medido en el oraculo, 00102 p12). Valida el
    // instante de C12A62 contra MAME (c81 6362 us, 158/153 7890 us) en 00104 p9.
    public const int CiclosDisponiblesCarga = CiclosTick - 362 - 793 - 677 - 31 - 1400;          // 15.23809 MHz x 1 ms (tick DUART medido 1000 us)
    public const int IrqEntrada = 44 + 264 + 54;   // excepcion 44 + C10EE2 (epilogo, 264/tick) + C10D8C (42-66/tick); el '577/tick de C10D9C' es el codigo de C10DA0 (sin entrada propia en snd_rutinas.tsv) ya cobrado por bloques (00102 p12: doble cuenta corregida)
    public const int PlanificadorTick = 793;      // C10ABA/C10AD6: 28874 = 30a + 12b (c81) y 26760 = 30a + 7b (158) -> a = 793
    public const int PlanificadorCambio = 423;   // b = 423 por cambio de $134 (C10ABA); los traps se cobran por llamada (Trap, 00103 p3)
    public const int AtrasadaTick = 677;          // C18A2E (servicio atrasado de voz) 20324/30 en c81 y 158
    public const int FundidoTick = 31;            // C16A84 916/30
    public static long CiclosTickActual, Ocioso, Deuda, Ticks, Cambios;
    // 00102 p12: ventana de medicion opcional SN_CPU_VENTANA=t0:t1 (us de M.TiempoUs) para validar contra el oraculo
    static readonly long[] Ventana = Environment.GetEnvironmentVariable("SN_CPU_VENTANA") is string vv && vv.Contains(':') ? vv.Split(':').Select(long.Parse).ToArray() : new long[] { long.MinValue, long.MaxValue };
    static bool Fuera(Bus m) => m.TiempoUs < Ventana[0] || m.TiempoUs >= Ventana[1];
    public static readonly Dictionary<string, long> FijosPorConcepto = new();
    static void Fijo(Bus m, string k, int c) { if (Fuera(m)) { CiclosTickActual += c; return; } CiclosBloques += c; CiclosTickActual += c; FijosPorConcepto[k] = FijosPorConcepto.GetValueOrDefault(k) + c; }   // por concepto (no por seccion)
    /// <summary>Inicio de tick: IRQ + planificador base + atrasada + fundido. Solo con SN_CPU_PRESUPUESTO=1.</summary>
    public static void InicioTick(Bus m) => InicioTick(m, false);
    /// <summary>00105 p2: con <paramref name="ocupada"/> (una tarea larga retiene la CPU: carga ESP de FB28 o carga 03 81) el planificador no
    /// re-elige ni corre C18A2E (oraculo preset 10, 51-101 ms: PLAN 51 ciclos/tick, FB80 117/tick) -> solo IRQ y fundido.</summary>
    public static void InicioTick(Bus m, bool ocupada) { CiclosTickActual = 0; Ticks++; Fijo(m, "irq", IrqEntrada); if (!ocupada) { Fijo(m, "planificador", PlanificadorTick); Fijo(m, "atrasada", AtrasadaTick); } Fijo(m, "fundido", FundidoTick); }
    // 00103 p1: despacho de mensajes FB3E sin Sub_ (bucle C13272 + C132A2) medido en el oraculo (tmp/00103/nosub-fb3e.txt):
    // c81/b161 2 msg tipo 1 + 3 tipo E = 1682+490 = 2172; 158/153 2 tipo 1 + 1 tipo E = 630+294 = 924 -> tipo E 624, tipo 1 150.
    public const int MensajeTipo1 = 150, MensajeTipoE = 624;
    public static void Mensaje(Bus m, ushort tipo) => Fijo(m, "mensaje", tipo == 0xE ? MensajeTipoE : MensajeTipo1);
    // 00103 p3: manejadores de trap por llamada (oraculo c81, ciclos / llegadas): #3 C10BC0 1120/8 = 140, #4 C10BEA 588/7 = 84,
    // #9 C10C80 916/6 = 152, #6 C10C1E 646/6 = 107, #7 C10C4E 3638/32 = 114, #8 C10C72 120/2 = 60, #5 C10BFE ~ #6 (107).
    static readonly Dictionary<int, int> CosteTrap = new() { [3] = 140, [4] = 84, [9] = 152, [6] = 107, [7] = 114, [8] = 60, [5] = 107 };
    public static void Trap(Bus m, int n) => Fijo(m, "trap", CosteTrap[n]);
    // 00104 p6: C16E8E por rafaga de key-on de FB54: 498 ciclos (5 tramos 38+64+102+128+166) identicos en c81, n1, SFX 124 y SFX 233 (tmp/00104/c16e8e-medida.txt)
    public const int C16E8EKeyOn = 498;
    public static void KeyOnFb54(Bus m) => Fijo(m, "fb54", C16E8EKeyOn);
    /// <summary>Cambio de tarea despachado por el planificador (FB3E/FB54/FB6A/FB80).</summary>
    public static void Cambio(Bus m) { Cambios++; Fijo(m, "cambio", PlanificadorCambio); }
    /// <summary>Fin de tick: el resto hasta 15238 es STOP (ocioso, la CPU espera la IRQ); si se paso, deuda.</summary>
    public static void FinTick(Bus m) { long r = CiclosTick - CiclosTickActual; if (Fuera(m)) return; if (r >= 0) { Ocioso += r; BloquesPorSeccion["ocioso"] = BloquesPorSeccion.GetValueOrDefault("ocioso") + r; } else Deuda += -r; }

    public static void Rut(Bus m, uint rutina)
    {
        if (Presupuesto)
        {
            Bloque(m, rutina);   // 00101: bloque de entrada de la rutina (sin coste de bsr/rts: lo pone el llamador si la ROM llama)
            if (fijos == null) { fijos = new(); var f = CicloBloques.Fijos; for (int i = 0; i + 1 < f.Length; i += 2) fijos[f[i]] = (int)f[i + 1]; }
            if (fijos.TryGetValue(rutina, out int cf)) { CiclosTickActual += cf; if (Fuera(m)) return; CiclosBloques += cf; BloquesPorSeccion[m.Seccion] = BloquesPorSeccion.GetValueOrDefault(m.Seccion) + cf; }   // 00102 p7: cargo fijo estatico (CicloFijos.g.cs)
        }
        Tabla.TryGetValue(rutina, out int c);
        Total += c;
        PorSeccion[m.Seccion] = PorSeccion.GetValueOrDefault(m.Seccion) + c;
        string k = $"{m.Seccion} {rutina:X6}";
        Llamadas[k] = Llamadas.GetValueOrDefault(k) + 1;
    }

    public static void Reset() { Total = 0; PorSeccion.Clear(); Llamadas.Clear(); }

    public static void Volcar(string ruta)
    {
        using var w = new StreamWriter(ruta);
        w.WriteLine($"total {Total}");
        w.WriteLine($"bloques {CiclosBloques}");
        w.WriteLine($"ticks {Ticks} cambios {Cambios} ocioso {Ocioso} deuda {Deuda}");
        foreach (var kv in FijosPorConcepto) w.WriteLine($"F {kv.Key} {kv.Value}");
        foreach (var kv in BloquesPorSeccion.OrderByDescending(k => k.Value)) w.WriteLine($"B {kv.Key} {kv.Value}");
        foreach (var kv in PorSeccion.OrderByDescending(k => k.Value)) w.WriteLine($"S {kv.Key} {kv.Value}");
        foreach (var kv in Llamadas.OrderBy(k => k.Key)) w.WriteLine($"L {kv.Key} {kv.Value}");
    }
}
