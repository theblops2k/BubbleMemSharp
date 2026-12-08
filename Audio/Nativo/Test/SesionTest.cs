using System.IO.Compression;

namespace SoundNative.Test;

/// <summary>Escritor del ring DPRAM del lado host (protocolo de Sub_C110C2): w en 0x480/0x481, r en 0x482/0x483.</summary>
public sealed class RingDpram(Bus bus)
{
    public readonly List<byte[]> Escritos = new();

    public uint W => (uint)(bus.Dpram[0x480] << 8 | bus.Dpram[0x481]);
    public uint R => (uint)(bus.Dpram[0x482] << 8 | bus.Dpram[0x483]);

    public void Fijar(uint w)
    {
        bus.Dpram[0x480] = bus.Dpram[0x482] = (byte)(w >> 8);
        bus.Dpram[0x481] = bus.Dpram[0x483] = (byte)w;
    }

    public void Enviar(byte[] paquete)
    {
        uint w = W;
        foreach (var x in paquete) { bus.Dpram[(w >> 1) & 0x3FF] = x; w = (w + 2) & 0x7FE; }
        bus.Dpram[0x480] = (byte)(w >> 8); bus.Dpram[0x481] = (byte)w;
        Escritos.Add(paquete);
    }
}

/// <summary>RAM inicial del driver. El reset (C1089E) no esta traducido: se usa el volcado offline posterior al id 0
/// (80 01..04, reposo) de data/referencia-mame/ram-e2/ram-000 con el ring en 0x86 (0x6E del init + 12 bytes).</summary>
public static class Semilla
{
    public const uint Ring = 0x86;

    public static byte[] Cargar(string raiz)
    {
        var dir = Path.Combine(raiz, "data", "referencia-mame", "ram-e2");
        var idx = File.ReadAllLines(Path.Combine(dir, "ram-000.idx.txt")).Where(l => l.StartsWith("R ")).ToList();
        int k = idx.FindLastIndex(l => l.Split(' ')[2] == "post");
        using var gz = new GZipStream(File.OpenRead(Path.Combine(dir, "ram-000.bin.gz")), CompressionMode.Decompress);
        var ms = new MemoryStream(); gz.CopyTo(ms);
        return ms.ToArray()[(k * 0x10000)..((k + 1) * 0x10000)];
    }

    /// <summary>Registro "R n tag" de ram-000 (00037: comparacion del init de tareas contra R1 pre).</summary>
    public static byte[] CargarRegistro(string raiz, string n, string tag)
    {
        var dir = Path.Combine(raiz, "data", "referencia-mame", "ram-e2");
        var idx = File.ReadAllLines(Path.Combine(dir, "ram-000.idx.txt")).Where(l => l.StartsWith("R ")).ToList();
        int k = idx.FindIndex(l => l.Split(' ')[1] == n && l.Split(' ')[2] == tag);
        using var gz = new GZipStream(File.OpenRead(Path.Combine(dir, "ram-000.bin.gz")), CompressionMode.Decompress);
        var ms = new MemoryStream(); gz.CopyTo(ms);
        return ms.ToArray()[(k * 0x10000)..((k + 1) * 0x10000)];
    }

    /// <summary>Raiz del workspace: primer ancestro con data/decompilacion/catalogo-sonidos.csv.</summary>
    public static string? BuscarRaiz(string desde)
    {
        for (var d = new DirectoryInfo(desde); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "data", "decompilacion", "catalogo-sonidos.csv"))) return d.FullName;
        return null;
    }
}

/// <summary>Estado del modo Test (selector &lt; &gt;, Play, Stop) sobre el driver nativo, sin dependencia de Raylib.</summary>
public sealed class SesionTest
{
    public readonly Bus Bus;
    public readonly Driver Driver;
    public readonly RingDpram Ring;
    public readonly IReadOnlyList<Sonido> Sonidos;
    public int Indice { get; private set; }
    public Sonido Actual => Sonidos[Indice];
    public Sonido? Sonando { get; private set; }
    /// <summary>Paquetes diferidos pendientes: (tiempo us de entrega, paquete).</summary>
    readonly List<(long us, byte[] p)> diferidos = new();

    /// <summary>Tick de juego del campo 'diferido' (HIPOTESIS: frame de 60 Hz).</summary>
    public const long UsPorTickJuego = 1000000 / 60;

    public SesionTest(byte[] rom, byte[] semilla, IReadOnlyList<Sonido> sonidos)
    {
        Bus = new Bus(rom);
        Array.Copy(semilla, Bus.Ram, 0x10000);
        Driver = new Driver(Bus);
        Bus.SembrarEs5505(Driver.EstadoChipArranque());       // 00024 D1: estado del chip tras el arranque
        Ring = new RingDpram(Bus);
        Ring.Fijar(Semilla.Ring);
        Sonidos = sonidos;
    }

    /// <summary>00068 paso 6: sesion SIN datos capturados de MAME: RAM inicial por el arranque nativo (Driver.Arranque C1089E..,
    /// ArranqueIrq, ArranqueTareas; E3 = 15908/15908 escrituras de init) en vez de ram-000; el ring queda en 0x6E (init) y se
    /// reproduce el id 0 del catalogo (80 01..04, como hace el juego) para llegar al estado de reposo equivalente.</summary>
    public SesionTest(byte[] rom, IReadOnlyList<Sonido> sonidos, short[]? muestras, int msReposo = 2000, uint[]? cmdsPrincipal = null)
    {
        Bus = new Bus(rom) { Muestras = muestras };
        Driver = new Driver(Bus) { Esp = new Es5510() };
        Driver.Arranque();
        Driver.ArranqueIrq();
        try { Driver.ArranqueTareas(); } catch (NoTraducido) { }
        if (Environment.GetEnvironmentVariable("SN_PRUEBA_FB12") == "2") Bus.Ram[0xD790] = 0x01;
        if (Environment.GetEnvironmentVariable("SN_PRUEBA_FB12") == "3")   // 00071 p2: preset ESP 1 por el buzon (C0B408, parte de FB12), como 03 20 0A de EspPruebas
        { Bus.W8(0x140086, 0x03); Bus.W8(0x140088, 0x20); Bus.W8(0x14008A, 0x01); try { Driver.ComandoBuzon(0x86); } catch (NoTraducido) { } }   // 00071 p2: preset ESP 1 cargado (como ram-000)
        if (Environment.GetEnvironmentVariable("SN_PRUEBA_FB12") == "1")   // 00071 paso 2 (prueba reversible): efecto de la init de FB12
        { Bus.Ram[0xD790] = 0xFF; Bus.Ram[0xCF52] = 0x05; Bus.Ram[0xCF53] = 0x00; }   // C0B6B4 st $D790 ; C0B6C8 $CF52 = 0500
        // 00071 paso 3: PARCHE DE SESION (no traduccion del CPU de sonido): emula el pedido de preset del ES5510 que la CPU
        // PRINCIPAL del juego envia por el buzon DPRAM al arrancar ([len 03][tipo 20][preset 01] -> C0B408 -> C0B454: $C85E = 01,
        // FB28 carga el preset). El valor 01 es el estado de reposo del juego observado en ram-000 ($C85E = 01, $D790 = 01,
        // $D8D2 = C1A060); el envio de la CPU principal no esta capturado en las trazas de sonido. Sin esto el ESP sale mudo.
        if (Environment.GetEnvironmentVariable("SN_SIN_PRESET") != "1")
        {
            Bus.W8(0x140086, 0x03); Bus.W8(0x140088, 0x20); Bus.W8(0x14008A, 0x01);
            try { Driver.ComandoBuzon(0x86); } catch (NoTraducido) { }
        }
        if (int.TryParse(Environment.GetEnvironmentVariable("SN_REPOSO_MS"), out int rp)) msReposo = rp;
        Ring = new RingDpram(Bus);
        Ring.Fijar(0x6E);
        Sonidos = sonidos;
        Ir(0); Play(); Avanzar(msReposo);
        // 00073 paso 8: PARCHE DE SESION: los 10 cmds [04][21][i][v] que la CPU principal envia al arrancar (tabla de su ROM,
        // Bus.CargarCmdsPrincipal) -> C0B408 -> C0B47E: (C84A + 2*i) = v. Sin ellos C84A..C85C queda en los valores de init.
        // Se envian TRAS el reposo (el juego los manda a ~4.80 s; el id 0 de reposo reescribe C84A.. si van antes).
        if (cmdsPrincipal != null && Environment.GetEnvironmentVariable("SN_SIN_CMD21") != "1")
            foreach (var c in cmdsPrincipal)
            {
                Bus.W8(0x140086, (byte)(c >> 24)); Bus.W8(0x140088, (byte)(c >> 16)); Bus.W8(0x14008A, (byte)(c >> 8)); Bus.W8(0x14008C, (byte)c);
                try { Driver.ComandoBuzon(0x86); } catch (NoTraducido) { }
            }
        // 00076 paso 6: PARCHE DE SESION (emula un evento del juego desconocido, NO es traduccion). En MAME (4.80 s) el
        // driver re-inicializa con C179DA en la fase D891==0A del ciclo de 12 ms; eso reescribe el idx 0 del anillo D85A
        // (escritor C17A48). Avanzar como mucho 12 ms hasta D891==0A y llamar C179DA; luego sigue la espera de 00075.
        // Evidencia: Checkpoints/evidencia/00075-*, 00076-paso-05-mecanismo.txt. Desactivable con SN_SIN_REINIT=1.
        if (cmdsPrincipal != null && Environment.GetEnvironmentVariable("SN_SIN_REINIT") != "1")
        {
            if (Environment.GetEnvironmentVariable("SN_REINIT_ROM") == "1")
            {
                // 00079 p7: SN_REINIT_DESFASE_MS = ms extra antes de enviar (alinear fase D891 de C179DA); luego esperar
                // (max 300 ms) a que el bucle traducido ejecute C179DA, para no medir con el preset aun cargando.
                if (int.TryParse(Environment.GetEnvironmentVariable("SN_REINIT_DESFASE_MS"), out int dsf)) Avanzar(dsf);
                // 00080 p4: desfase automatico: latencia envio->C179DA medida = +5 en D891 (mod 12) en T2000/T3000 con
                // desfase 0 y 9; enviar con D891==05 deja C179DA en D891==0A (fase MAME). Max un periodo (12 ms).
                else for (int esp = 0; Bus.Ram[0xD891] != 0x05 && esp < 12; esp++) Avanzar(1);
                if (Environment.GetEnvironmentVariable("SN_TRAZA_C0F536") == "1") Console.WriteLine($"[p4] pre-envio D891={Bus.Ram[0xD891]:X2}");
                int c0 = Driver.CuentaC179DA;
                Driver.ReinitRomFb12();                            // 00079 p4: re-init via mensaje FB28 (C179DA lo llama el bucle traducido)
                for (int esp = 0; Driver.CuentaC179DA == c0 && esp < 300; esp++) Avanzar(1);
                int d891 = Bus.Ram[0xD891], quieto = 0;   // 00079 p7: cuanto queda D891 congelado tras C179DA (carga preset en curso)
                for (; Bus.Ram[0xD891] == d891 && quieto < 400; quieto++) Avanzar(1);
                if (int.TryParse(Environment.GetEnvironmentVariable("SN_REINIT_POST_MS"), out int post)) Avanzar(post);
                // 00080 p3: la re-init (C0F4FA con $D792=FF) copia los defaults del preset sobre C84A..C85C; en MAME los
                // cmds 0x21 llegan despues de la re-init -> reenviarlos aqui (orden MAME). Evidencia 00080-paso-02-origen.txt.
                foreach (var c in cmdsPrincipal)
                {
                    Bus.W8(0x140086, (byte)(c >> 24)); Bus.W8(0x140088, (byte)(c >> 16)); Bus.W8(0x14008A, (byte)(c >> 8)); Bus.W8(0x14008C, (byte)c);
                    try { Driver.ComandoBuzon(0x86); } catch (NoTraducido) { }
                }
                if (Environment.GetEnvironmentVariable("SN_TRAZA_C0F536") == "1")
                    Console.WriteLine($"[p7] quieto {quieto} ms D891 {d891:X2}->{Bus.Ram[0xD891]:X2} idx {((Bus.Ram[0xD85A] << 8 | Bus.Ram[0xD85B]) - 0xD94A) / 0xAA}");
                if (Environment.GetEnvironmentVariable("SN_TRAZA_C0F536") == "1")
                    Console.WriteLine($"[p7] C179DA n={Driver.CuentaC179DA - c0} D891={Driver.D891EnC179DA:X2}");
            }
            else
            {
                for (int esp = 0; Bus.Ram[0xD891] != 0x0A && esp < 12; esp++) Avanzar(1);
                Driver.Sub_C179DA();
            }
        }
        // 00075 paso 5: fase del ciclo D890 (periodo 12 ms, ROM C18B48/C18C18). En MAME el Play llega con D890==0; aqui
        // avanzar de a 1 ms (tras los cmds 0x21, justo antes del primer Play) hasta que D890 vuelva a 0, como mucho un periodo.
        if (cmdsPrincipal != null && Environment.GetEnvironmentVariable("SN_SIN_FASE") != "1")
            for (int esp = 0; Bus.Ram[0xD891] != 0 && esp < 12; esp++) Avanzar(1);
        Sonando = null;                                            // 00071 p6: el id 0 (reposo del juego) no cuenta como sonido en curso
    }

    /// <summary>00070 paso 6: sesion nativa desde rutas explicitas (entregable: sin arbol del workspace ni capturas de MAME).</summary>
    public static SesionTest CrearNativa(string romZip, string catalogoCsv, short[]? muestras) =>
        new(Bus.CargarRom(romZip), Catalogo.Cargar(catalogoCsv), muestras, cmdsPrincipal: CmdsPrincipal(romZip));

    public static SesionTest CrearNativa(string raiz, short[]? muestras = null) =>
        CrearNativa(Path.Combine(raiz, "OpenCode", "Original", "roms", "bubblem.zip"),
            Path.Combine(raiz, "data", "decompilacion", "catalogo-sonidos.csv"), muestras);

    static uint[]? CmdsPrincipal(string romZip)
    {
        var t = Bus.CargarCmdsPrincipal(romZip, out var aviso);
        if (t == null) Console.Error.WriteLine($"SesionTest: cmds CPU principal no inyectados ({aviso})");
        return t;
    }

    public static SesionTest Crear(string raiz) =>
        new(Bus.CargarRom(Path.Combine(raiz, "OpenCode", "Original", "roms", "bubblem.zip")), Semilla.Cargar(raiz),
            Catalogo.Cargar(Path.Combine(raiz, "data", "decompilacion", "catalogo-sonidos.csv")));

    public void Siguiente() => Indice = (Indice + 1) % Sonidos.Count;
    public void Anterior() => Indice = (Indice + Sonidos.Count - 1) % Sonidos.Count;
    public void Ir(int id) => Indice = Math.Clamp(id, 0, Sonidos.Count - 1);

    /// <summary>play(N) del juego (main 0x1186B6): paquetes del catalogo; el diferido se programa a N ticks de juego.</summary>
    public void Play()
    {
        var s = Actual;
        foreach (var p in s.Paquetes) Ring.Enviar(p);
        if (s.Diferido != null) diferidos.Add((Bus.TiempoUs + s.DiferidoTicks * UsPorTickJuego, s.Diferido));
        Sonando = s;
    }

    /// <summary>stop(N) (main 0x118886): BGM -> 04 86 b 00 + 03 82 b; SFX -> su 05 8F diferido ya; CTRL -> nada.</summary>
    public void Stop()
    {
        var s = Sonando;
        if (s == null) return;
        if (s.Tipo == "BGM") { Ring.Enviar(new byte[] { 4, 0x86, s.Args[0], 0 }); Ring.Enviar(new byte[] { 3, 0x82, s.Args[0] }); }
        else if (s.Diferido != null)
        {
            int i = diferidos.FindIndex(d => d.p == s.Diferido);
            if (i >= 0) { diferidos.RemoveAt(i); Ring.Enviar(s.Diferido); }
        }
        // 00041: tipo2 con timer t=FF (-1, nunca vence) -> 118886 ve timer != 0 y emite 05 8F c s w (igual que MAME en f230).
        else if (s.Clase == "sfx-nota" && s.Args.Length >= 7 && s.Args[6] == 0xFF)
            Ring.Enviar(new byte[] { 5, 0x8F, s.Args[0], s.Args[2], s.Args[5] });
        Sonando = null;
    }

    /// <summary>Avanza <paramref name="ms"/> ticks de 1 ms del driver (IRQ del contador DUART).</summary>
    public void Avanzar(int ms)
    {
        for (int i = 0; i < ms; i++)
        {
            for (int k = diferidos.Count - 1; k >= 0; k--)
                if (diferidos[k].us <= Bus.TiempoUs) { Ring.Enviar(diferidos[k].p); diferidos.RemoveAt(k); }
            Bus.TiempoUs += 1000;
            Driver.Tick();
        }
    }
}
