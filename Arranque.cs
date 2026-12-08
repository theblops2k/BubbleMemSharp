using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace BubbleMemories.Port;

/// <summary>Todo lo que el juego lee de la ROM (solo --ventana): programa del 68EC020, graficos, EEPROM y la placa de sonido.</summary>
public sealed record DatosJuego(byte[] Programa, byte[] Sprites, byte[] Tiles, byte[] TilesAltos, byte[] Eeprom,
                                byte[] SonidoProg, byte[] E2103, byte[] E2104);

/// <summary>Arranque de --ventana (pedido del usuario). --imagen, --probar, --medir y _r.sh no pasan por aca (siguen con Roms\bubblem.zip).
/// 1. Files\ junto al ejecutable con todos los .bin y version.txt correcto (formato + SHA-256): se usa y NO se busca la ROM.
/// 2. Si no: ROM en Roms\ (Windows no distingue ROMS / Roms): bubblem.zip (set de MAME) o archivos sueltos (e21-*.rom y/o bubblem_maincpu.bin).
/// 3. Si no: pantalla "ROM no encontrada" de ProgresoWav (raylib) con Elegir archivo (OpenFileDialog) y Salir.
/// 4. Con la ROM se escriben los .bin y version.txt en Files\ (barra por bytes reales). No hay WAV: el audio nativo (Audio\Nativo)
///    renderiza en vivo desde Files\.
/// 5. Sin ROM ni Files\: pantalla de aviso (sin MessageBox) y el juego no arranca.</summary>
public static class Arranque
{
    public const string Formato = "files1";
    public static string Files => Path.Combine(AppContext.BaseDirectory, "Files");
    static string Version => Path.Combine(Files, "version.txt");

    static readonly (string Arch, Func<DatosJuego, byte[]> Parte)[] Partes =
    {
        ("programa.bin", d => d.Programa), ("sprites.bin", d => d.Sprites), ("tiles.bin", d => d.Tiles), ("tiles_altos.bin", d => d.TilesAltos),
        ("eeprom.bin", d => d.Eeprom), ("sonido_prog.bin", d => d.SonidoProg), ("sonido_e21-03.bin", d => d.E2103), ("sonido_e21-04.bin", d => d.E2104),
    };

    /// <summary>Datos para --ventana o null (ya avisado en pantalla: no arrancar). Toda la interfaz es ProgresoWav (raylib).</summary>
    public static DatosJuego? Preparar()
    {
        var d = LeerFiles();
        if (d != null) { Console.WriteLine("datos: " + Files + " (sin leer la ROM)"); return d; }
        while (true)      // una vuelta por intento: si la ROM falla (corrupta, incompleta, sin permiso) se ofrece Reintentar
        {
            string? fuente = BuscarRom() ?? PedirRom();
            if (fuente == null) { Console.WriteLine("datos: sin ROM original (bubblem.zip): el juego no arranca"); ProgresoWav.Cerrar(); return null; }
            // Desde aca (ya elegida la ROM) la ventana "Preparando el juego" (ProgresoWav) queda abierta hasta que termine Files\;
            // la cierra Ventana.Correr antes de abrir el juego. Cancelar (con confirmacion en pantalla) no arranca.
            Exception? malo = null;
            ProgresoWav.Fase = ProgresoWav.Etapa.Leyendo;
            var t = Task.Run<DatosJuego?>(() =>
            {
                DatosJuego r;
                // Total de la barra: bytes reales de Files\ + version.txt (lo suma Guardar; sin WAV, 00128)
                try { r = LeerRom(fuente); }
                catch (Exception e) { malo = e; return null; }
                try { Guardar(r); Console.WriteLine($"datos: generados en {Files} desde {fuente}"); }
                catch (Exception e)
                {
                    Console.WriteLine("Files: no se pudo escribir en la carpeta Files (" + e.Message + "); el juego arranca igual leyendo la ROM, pero la proxima vez volvera a extraerla");
                    ProgresoWav.Avanzar(Math.Max(0, _pendientes), Math.Max(0, Partes.Length - _escritos));      // la barra no queda trabada
                    ProgresoWav.Fase = ProgresoWav.Etapa.Listo;
                    ProgresoWav.Aviso("No se pudo guardar la carpeta Files (" + MotivoEscritura(e) + "). El juego arranca igual, pero la proxima vez volvera a leer la ROM.");
                }
                return r;
            });
            if (!ProgresoWav.Esperar(t, "Leyendo la ROM original..."))
            {
                try { t.Wait(3000); } catch { }      // Guardar escribe version.txt al final: si se corta, Files\ se regenera la proxima vez
                Console.WriteLine("datos: preparacion cancelada (confirmada en pantalla)");
                return null;
            }
            d = t.Result;
            if (d != null) return d;      // un aviso de escritura (Files\) se ve en la barra y ProgresoWav.Cerrar lo deja leer
            ProgresoWav.Reiniciar();              // la ventana sigue abierta: vuelve la pantalla de error
            Console.WriteLine("datos: la ROM no se pudo leer (" + malo?.GetType().Name + ": " + malo?.Message + ")");
            if (!Reintentar(Explicar(fuente, malo))) { ProgresoWav.Cerrar(); return null; }
        }
    }

    /// <summary>Motivo corto (sin rutas) de un fallo al escribir Files\.</summary>
    static string MotivoEscritura(Exception e) => e switch
    {
        UnauthorizedAccessException => "sin permiso de escritura",
        IOException => "disco lleno, sin respuesta o archivo en uso",
        _ => "error de escritura",
    };

    /// <summary>Texto para el jugador segun lo que fallo al leer la ROM. Sin rutas: solo el nombre del archivo. ASCII (fuente de raylib).</summary>
    static string Explicar(string fuente, Exception? e)
    {
        string n = Path.GetFileName(fuente.TrimEnd('\\', '/'));
        if (n.Length == 0 || Directory.Exists(fuente)) n = "la carpeta Roms";
        switch (e)
        {
            case InvalidDataException:
                return $"{n} esta corrupto o incompleto.\n\nCopialo de nuevo desde su origen y toca Reintentar.";
            case FileNotFoundException f when f.Message.StartsWith("faltan: "):
                return $"A {n} le faltan piezas:\n{f.Message.Substring(8)}\n\nHace falta el set completo de MAME (bubblem.zip). Reemplazalo y toca Reintentar.";
            case UnauthorizedAccessException:
                return $"Windows no deja leer {n}. Puede que otro programa lo tenga abierto, o que falte permiso de lectura en esa carpeta.\n\nResolvelo y toca Reintentar.";
            case IOException:
                return $"No se pudo leer {n}: el disco o la unidad no responde, o el archivo esta en uso.\n\nRevisalo y toca Reintentar.";
            default:
                return $"{n} no parece la ROM de Bubble Memories.\n\nToca Reintentar para elegir otra, o Salir.";
        }
    }

    /// <summary>Pantalla de error con Reintentar / Salir. true = el jugador quiere volver a intentarlo.</summary>
    static bool Reintentar(string texto)
    {
        Console.WriteLine(texto.Replace('\n', ' '));
        return ProgresoWav.Pantalla("No se pudo leer la ROM", texto, new[] { "Reintentar", "Salir" }, ProgresoWav.Icono.Error) == 0;
    }

    // ---- Files\ ----
    internal static DatosJuego? LeerFiles()
    {
        try
        {
            if (!File.Exists(Version)) return null;
            var lin = File.ReadAllLines(Version);
            if (lin.Length < 2 || lin[0].Trim() != Formato) return null;
            if (Partes.Any(p => !File.Exists(Path.Combine(Files, p.Arch)))) return null;
            var b = Partes.Select(p => File.ReadAllBytes(Path.Combine(Files, p.Arch))).ToArray();
            if (lin[1].Trim() != "sha256 " + Hash(b)) return null;      // archivo cambiado o a medio escribir: se regenera
            return new DatosJuego(b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7]);
        }
        catch { return null; }
    }

    static int _escritos;      // archivos de Files\ ya escritos (solo para completar la barra si Guardar falla)
    static long _pendientes;   // bytes de la barra aun no avanzados (idem)

    static void Guardar(DatosJuego d)
    {
        Directory.CreateDirectory(Files);
        if (File.Exists(Version)) File.Delete(Version);              // version.txt va ultimo: si algo falla, la proxima vez se regenera
        var b = Partes.Select(p => p.Parte(d)).ToArray();
        _escritos = 0; _pendientes = b.Sum(x => (long)x.Length) + 1;
        ProgresoWav.Sumar(_pendientes, Partes.Length);              // total = bytes de los .bin + 1 (version.txt)
        ProgresoWav.Fase = ProgresoWav.Etapa.Copiando;
        for (int i = 0; i < Partes.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(Files, Partes[i].Arch), b[i]);
            _escritos++; _pendientes -= b[i].Length; ProgresoWav.Avanzar(b[i].Length, 1);
            Traza(Partes[i].Arch, b[i].Length);
        }
        ProgresoWav.Fase = ProgresoWav.Etapa.Verificando;
        File.WriteAllText(Version, $"{Formato}{Environment.NewLine}sha256 {Hash(b)}{Environment.NewLine}rom {Convert.ToHexString(SHA256.HashData(d.Programa))}{Environment.NewLine}");
        _pendientes = 0; ProgresoWav.Avanzar(1); ProgresoWav.Fase = ProgresoWav.Etapa.Listo;
        Traza("version.txt", 1);
    }

    /// <summary>BM_LOG_BARRA=1: una linea por paso de la barra (consola), para verificar la secuencia 0..100.</summary>
    static void Traza(string arch, long bytes)
    {
        if (Environment.GetEnvironmentVariable("BM_LOG_BARRA") != "1") return;
        Console.WriteLine($"barra: {arch} +{bytes} B -> {ProgresoWav.Fraccion * 100:0.00}% etapa={ProgresoWav.Fase}");
    }

    static string Hash(byte[][] b)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var x in b) h.AppendData(x);
        return Convert.ToHexString(h.GetHashAndReset());
    }

    // ---- ROM ----
    /// <summary>Roms\bubblem.zip; si no, Roms\ con archivos sueltos (bubblem_maincpu.bin o e21-21.20). null = no esta.</summary>
    static string? BuscarRom()
    {
        if (File.Exists(Graficos.Zip)) return Graficos.Zip;
        if (File.Exists(Path.Combine(Graficos.Carpeta, "bubblem_maincpu.bin")) || File.Exists(Path.Combine(Graficos.Carpeta, "e21-21.20"))) return Graficos.Carpeta;
        return null;
    }

    /// <summary>fuente = .zip (set de MAME) o carpeta / archivo .bin (se usa su carpeta: archivos sueltos). Mismo armado que Graficos y Audio.</summary>
    static DatosJuego LeerRom(string fuente, Action<byte[]>? conPrograma = null)   // conPrograma: apenas leido el programa (total de la barra)
    {
        ZipArchive? z = null;
        string carpeta;
        if (fuente.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { z = ZipFile.OpenRead(fuente); carpeta = Path.GetDirectoryName(fuente)!; }
        else carpeta = Directory.Exists(fuente) ? fuente : Path.GetDirectoryName(fuente)!;
        try
        {
            var faltan = new List<string>();
            byte[]? Uno(string n)
            {
                if (z?.GetEntry(n) is ZipArchiveEntry e) { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }
                string f = Path.Combine(carpeta, n);
                return File.Exists(f) ? File.ReadAllBytes(f) : null;
            }
            byte[] Req(string n) { var b = Uno(n); if (b == null || b.Length == 0) { faltan.Add(n + (b == null ? "" : " (vacío)")); return Array.Empty<byte>(); } return b; }
            static byte[] Pares(byte[] par, byte[] impar)
            {
                var g = new byte[par.Length * 2];
                for (int i = 0; i < par.Length; i++) { g[2 * i] = par[i]; g[2 * i + 1] = impar[i]; }
                return g;
            }

            // Programa: e21-21.20 / e21-20.19 / e21-19.18 / e21-18.17 de a un byte (Graficos.Programa) o el volcado de MAME bubblem_maincpu.bin
            string[] np = { "e21-21.20", "e21-20.19", "e21-19.18", "e21-18.17" };
            var pp = np.Select(Uno).ToArray();
            byte[] prog;
            if (pp.All(x => x != null))
            {
                prog = new byte[pp[0]!.Length * 4];
                for (int i = 0; i < pp[0]!.Length; i++) for (int k = 0; k < 4; k++) prog[4 * i + k] = pp[k]![i];
            }
            else if (Uno("bubblem_maincpu.bin") is byte[] mc) prog = mc;
            else { prog = Array.Empty<byte>(); faltan.Add(string.Join(" + ", np) + " (o bubblem_maincpu.bin)"); }
            if (prog.Length > 0) conPrograma?.Invoke(prog);

            byte[] spr = Pares(Req("e21-02.rom"), Req("e21-01.rom"));      // Graficos.Sprites
            byte[] til = Pares(Req("e21-07.rom"), Req("e21-06.rom"));      // Graficos.Tiles
            byte[] alt = Req("e21-05.rom");                                // Graficos.TilesAltos
            byte[] snd = Pares(Req("e21-12.32"), Req("e21-13.33"));        // Audio (68000 de sonido)
            byte[] e03 = Req("e21-03.rom"), e04 = Req("e21-04.rom");

            // EEPROM como Graficos.Eeprom: "eeprom" (nvram de MAME) junto a la ROM o en Roms\; si no, bubblem.nv con los bytes de cada palabra al reves (EV-315)
            byte[]? eep = Uno("eeprom");
            if (eep == null && File.Exists(Path.Combine(Graficos.Carpeta, "eeprom"))) eep = File.ReadAllBytes(Path.Combine(Graficos.Carpeta, "eeprom"));
            if (eep == null)
            {
                byte[] nv = Uno("bubblem.nv") ?? Array.Empty<byte>();
                if (nv.Length == 0) faltan.Add("bubblem.nv (o eeprom)");
                eep = new byte[nv.Length];
                for (int i = 0; i < nv.Length; i++) eep[i] = nv[i ^ 1];
            }
            if (faltan.Count > 0) throw new FileNotFoundException("faltan: " + string.Join(", ", faltan));
            return new DatosJuego(prog, spr, til, alt, eep, snd, e03, e04);
        }
        finally { z?.Dispose(); }
    }

    // ---- Pantallas (ProgresoWav, raylib). Solo el selector de archivos usa WinForms (OpenFileDialog, en un hilo STA propio) ----
    /// <summary>Pantalla "ROM no encontrada" (2 pasos) con Elegir archivo / Salir. Devuelve la ruta elegida o null (Salir).</summary>
    static string? PedirRom()
    {
        const string texto = "Bubble Memories necesita la ROM original (bubblem.zip) para prepararse la primera vez.\n\n" +
                             "Paso 1: copia bubblem.zip en la carpeta Roms, junto al juego, y abrilo de nuevo.\n" +
                             "Paso 2: o toca Elegir archivo y busca bubblem.zip en tu disco.";
        Console.WriteLine("Falta el archivo original bubblem.zip (carpeta Roms junto al ejecutable)");
        while (true)
        {
            if (ProgresoWav.Pantalla("ROM no encontrada", texto, new[] { "Elegir archivo", "Salir" }, ProgresoWav.Icono.Aviso) != 0) return null;
            string? ruta = ElegirArchivo();
            if (ruta != null) return ruta;      // si cancela el selector, vuelve a esta pantalla
        }
    }

    /// <summary>OpenFileDialog en un hilo STA (el programa principal es MTA); mientras tanto la interfaz sigue dibujando.</summary>
    static string? ElegirArchivo()
    {
        var tcs = new TaskCompletionSource<string?>();
        var th = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                using var dlg = new OpenFileDialog
                {
                    Title = "Elegi bubblem.zip", Filter = "ROM de Bubble Memories (*.zip; *.bin)|*.zip;*.bin|Todos los archivos (*.*)|*.*",
                    CheckFileExists = true,
                };
                tcs.SetResult(dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : null);
            }
            catch (Exception e) { Console.WriteLine("selector de archivos: " + e.Message); tcs.SetResult(null); }
        });
        th.SetApartmentState(ApartmentState.STA); th.Start();
        ProgresoWav.Pantalla("Eligiendo la ROM", "Elegi bubblem.zip en la ventana de seleccion de archivos de Windows.\n\nCuando termines, el juego sigue aca.",
                             Array.Empty<string>(), ProgresoWav.Icono.Info, tcs.Task);
        return tcs.Task.Result;
    }
}
