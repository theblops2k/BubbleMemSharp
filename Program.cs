using BubbleMemories.Port;

// Uso: BubbleMemories.Port [--ventana [FRAMES] [--level N] | --imagen PASADAS archivo.png]; sin argumentos: pruebas contra los volcados de MAME.
// --level N (solo --ventana, en cualquier lugar de la linea): la primera partida empieza en la ronda N (1..80 en historia, 1..10 en
// practica; jefes en 10, 20, ..., 80), con la intro de mundo y la presentacion del jefe. N invalido o fuera del modo elegido: se ignora.
// --puerta [3|4] (solo --ventana, prueba): cuando aparece la puerta 0x159 (sala secreta) o la dorada 0x156 (ronda 70, 7 pociones), P3 y P4
// (o solo el pedido) se ponen sobre ella hasta que la tomen. Sin puerta en la ronda no hace nada. Otros modos: se quita y se ignora.
// --net-host <puerto> [--net-delay N] / --net-join <ip:puerto> [--net-delay N]: Net Play LAN (lockstep, 60 fps forzado).
// Las ROMs se leen de <carpeta del ejecutable>\Roms: bubblem.zip y, opcional, eeprom (ver Graficos.Carpeta).
// Release: SIN argumentos (doble clic) arranca solo el juego en ventana, sin ninguna herramienta de depuracion. Las pruebas contra MAME
// quedan detras de --validar; --ventana, --medir, --forzaritem, --probar, --probar-items, --imagen, --level y --puerta siguen igual (desarrollo).
Netplay.Rol netRol = Netplay.Rol.Ninguno; string netIp = "127.0.0.1"; int netPuerto = 7000; int netDelay = 2; bool netAuto = false;
if (args.Length == 0) return Jugar(0, 0, 0, null, netRol, netIp, netPuerto, netDelay, netAuto);
LogError.AdjuntarConsola();                            // WinExe: con argumentos (desarrollo) la salida vuelve a la consola que lo lanzo
bool validar = args[0] == "--validar";
if (validar) args = args[1..];
string raiz = Environment.GetEnvironmentVariable("BUBBLE_RAIZ") ?? "";   // solo para el desarrollador: raiz con volcados de MAME; si falta, se saltea la validacion
string sis = raiz + @"Port\Sonda\sis_mame.bin";
int nivelInicial = 0;                                  // --level N: se quita de args aca (antes de mirar el modo); 0 = sin cambios
{
    int li = Array.IndexOf(args, "--level");
    if (li >= 0)
    {
        if (li + 1 < args.Length && int.TryParse(args[li + 1], out int n) && n >= 1 && n <= 80) nivelInicial = n;
        else Console.WriteLine("--level: N invalido (1..80), se ignora");
        bool conN = li + 1 < args.Length && int.TryParse(args[li + 1], out int _n);   // quita tambien el N (si es numero)
        args = args.Where((a, i) => i != li && !(conN && i == li + 1)).ToArray();
    }
}
int probarPuerta = 0;                                  // --puerta [3|4] (solo --ventana): P3 / P4 a la puerta 0x156 / 0x159 viva (ver Game.ProbarPuerta); 0 = sin cambios
{
    int pi = Array.IndexOf(args, "--puerta");
    if (pi >= 0)
    {
        bool conJ = pi + 1 < args.Length && (args[pi + 1] == "3" || args[pi + 1] == "4");
        probarPuerta = !conJ ? 7 : args[pi + 1] == "3" ? 3 : 4;
        args = args.Where((a, i) => i != pi && !(conJ && i == pi + 1)).ToArray();
    }
}
{
    int di = Array.IndexOf(args, "--net-delay");
    if (di >= 0) { if (di + 1 < args.Length && int.TryParse(args[di + 1], out int d)) netDelay = Math.Clamp(d, 0, 4); args = args.Where((a, i) => i != di && i != di + 1).ToArray(); }
    int ai = Array.IndexOf(args, "--net-autostart");
    if (ai >= 0) { netAuto = true; args = args.Where((a, i) => i != ai).ToArray(); }
    int hi = Array.IndexOf(args, "--net-host");
    if (hi >= 0) { netRol = Netplay.Rol.Host; if (hi + 1 < args.Length && int.TryParse(args[hi + 1], out int p)) netPuerto = Math.Clamp(p, 1, 65535); args = args.Where((a, i) => i != hi && i != hi + 1).ToArray(); }
    int ji = Array.IndexOf(args, "--net-join");
    if (ji >= 0)
    {
        netRol = Netplay.Rol.Cliente;
        if (ji + 1 < args.Length)
        {
            string ep = args[ji + 1]; int c = ep.LastIndexOf(':');
            if (c > 0) { netIp = ep[..c]; if (int.TryParse(ep[(c + 1)..], out int p)) netPuerto = Math.Clamp(p, 1, 65535); } else netIp = ep;
        }
        args = args.Where((a, i) => i != ji && i != ji + 1).ToArray();
    }
}
// --ventana (tambien "--forzaritem ID --ventana") no lee aca la ROM: primero Files\ y, si falta, la ROM (Arranque.Preparar)
bool esVentana = netRol != Netplay.Rol.Ninguno || (args.Length >= 1 && (args[0] == "--ventana" || args.Length >= 3 && args[0] == "--forzaritem" && args[2] == "--ventana"));
byte[] romBytes = Array.Empty<byte>();
if (!esVentana)
{
    if (!File.Exists(Graficos.Zip)) { Console.WriteLine("Falta " + Graficos.Zip); return 1; }
    romBytes = Graficos.Programa(Graficos.Zip);
}

// Modo ventana: BubbleMemories.Port --ventana [FRAMES] [--level N]  -> abre la ventana y corre el juego (FRAMES: se cierra sola, para pruebas;
// --level N: la primera partida arranca en la ronda N, ver arriba)
if (args.Length >= 2 && args[0] == "--medir")       // --medir FRAMES: tiempo medio de logica y de dibujo por frame
{
    var gm = new Game(romBytes); gm.CargarEeprom(Graficos.Eeprom()); gm.Reset();
    var vm = new Video(gm.M, Graficos.Sprites(Graficos.Zip), Graficos.Tiles(Graficos.Zip), Graficos.TilesAltos(Graficos.Zip)); vm.Spr = gm.Spr;
    var sw1 = new System.Diagnostics.Stopwatch(); var sw2 = new System.Diagnostics.Stopwatch(); int nf = int.Parse(args[1]);
    for (int k = 0; k < nf; k++) { sw1.Start(); gm.Frame(); sw1.Stop(); sw2.Start(); vm.Dibujar(); sw2.Stop(); }
    Console.WriteLine($"logica {sw1.Elapsed.TotalMilliseconds / nf:F2} ms, dibujo {sw2.Elapsed.TotalMilliseconds / nf:F2} ms por frame (60 fps = 16.67 ms)");
    { // Fps > 60: costo del dibujo interpolado (Capturar + Dibujar(a, ant))
        var ant = new Video.Instante(); var sw3 = new System.Diagnostics.Stopwatch();
        for (int k = 0; k < nf; k++) { gm.Frame(); sw3.Start(); vm.Capturar(ant); vm.Dibujar(0.5f, ant); sw3.Stop(); }
        Console.WriteLine($"dibujo interpolado {sw3.Elapsed.TotalMilliseconds / nf:F2} ms por frame");
    }
    return 0;
}

// Prueba de items a ojo: --forzaritem ID (hex, "11A" o "0x11A") delante o detras del modo. Con la ronda en juego (B(0x408095) = 0) y el
// jugador 1 en juego (B(0x407118) = 2), 30 pasadas despues da de alta el item con ItemCreate (0xD3124, la misma alta de --probar-items;
// la rutina de alta 0xCD574 / ItemAlta la corre el bucle de items en la pasada siguiente) a 0x20 del jugador 1 (objeto 0x406408:
// x = W(+6), y = W(+0x0A)), hacia el centro. Una vez por partida; en --ventana, F9 lo repite. Sin el parametro nada cambia.
int forzarItem = -1;
{
    int fi = Array.IndexOf(args, "--forzaritem");
    if (fi >= 0)
    {
        if (fi + 1 >= args.Length) { Console.WriteLine("--forzaritem: falta el id (hex)"); return 1; }
        string sid = args[fi + 1].Trim(); if (sid.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) sid = sid[2..];
        forzarItem = Convert.ToInt32(sid, 16);
        if (forzarItem < 0 || forzarItem >= 0x189) { Console.WriteLine($"--forzaritem: id {forzarItem:X} fuera de rango (0..188)"); return 1; }
        args = args.Where((_, i) => i != fi && i != fi + 1).ToArray();
        // --forzaritem DESHABILITADO: se ignora el id. Para reactivar, quitar la siguiente linea (forzarItem = -1).
        // Console.WriteLine("--forzaritem deshabilitado"); forzarItem = -1;   // ACTIVADO otra vez (reactivar = quitar comentario de esta linea)
    }
}
uint ultimoForzado = 0;
var mForzar = typeof(Game).GetMethod("ItemCreate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
uint ForzarAlta(Game g)                                    // alta junto al jugador 1; devuelve el objeto (0 = pool lleno)
{
    ushort px = g.M.W(0x406408 + 6), py = g.M.W(0x406408 + 0x0A);
    ushort x = (ushort)((short)px < 0xA0 ? px + 0x20 : px - 0x20);
    return ultimoForzado = (uint)mForzar.Invoke(g, new object[] { py, x, (ushort)forzarItem })!;
}
Action<Game>? ForzarHook()                                 // tras cada pasada: espera ronda + jugador 1 (30 pasadas) y da el alta una vez
{
    if (forzarItem < 0) return null;
    int espera = 0; bool hecho = false;
    return g =>
    {
        // B(0x407139) = 2: partida real (3 = demo de atraccion; sin esto el alta caia en el demo y en la partida ya no habia item)
        bool enJuego = g.M.B(0x408095) == 0 && g.M.B(0x407118) == 2 && g.M.B(0x407139) == 2;
        if (!enJuego) { espera = 0; return; }
        bool f9 = Raylib_cs.Raylib.IsWindowReady() && Raylib_cs.Raylib.IsKeyPressed(Raylib_cs.KeyboardKey.F9);
        if (hecho && !f9) return;
        if (!hecho && ++espera < 30) return;
        uint a = ForzarAlta(g); hecho = true;
        Console.WriteLine(a == 0 ? $"forzaritem {forzarItem:X3}: pool de items lleno" : $"forzaritem {forzarItem:X3}: alta en {a:X6} (y {g.M.W(a + 0x0A):X}, x {g.M.W(a + 6):X})");
    };
}

// --forzaritem ID --probar [PASADAS]: sin ventana, repite la partida p3 (entradas, semilla, pokes) con el gancho y muestra el item
if (forzarItem >= 0 && args.Length >= 1 && args[0] == "--probar")
{
    int n = args.Length >= 2 ? int.Parse(args[1]) : 3200;
    string son = raiz + @"Port\Sonda\";
    byte[] ent = File.ReadAllBytes(son + "p3_ent.bin"), az = File.ReadAllBytes(son + "p3_sem.bin");
    var pokes = File.ReadAllText(son + "pokes_p3b_port.txt").Trim().Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), Convert.ToUInt32(x[1], 16), Convert.ToByte(x[2], 16))).ToList();
    var sinLectura = new HashSet<int> { 2051, 4911, 16291 };
    string[] gr = (Environment.GetEnvironmentVariable("PORT_PROBAR") ?? "p3:p3b").Split(':');   // PORT_PROBAR=grabacion:pokes (def. p3:p3b; p. ej. p3cr0:cr0)
    int desdeProbar = gr.Length >= 3 ? int.Parse(gr[2]) : 0;   // PORT_PROBAR=grabacion:pokes:desde -> el gancho recien desde esa pasada
    if (gr[0] != "p3") { ent = File.ReadAllBytes(son + gr[0] + "_ent.bin"); az = File.ReadAllBytes(son + gr[0] + "_sem.bin");
        pokes = File.ReadAllText(son + "pokes_" + gr[1] + "_port.txt").Trim().Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), Convert.ToUInt32(x[1], 16), Convert.ToByte(x[2], 16))).ToList(); }
    var gf = new Game(romBytes); gf.CargarEeprom(Graficos.Eeprom()); gf.Reset();
    var hook = ForzarHook()!; string ultimoEst = "", ultimaRonda = "";
    var fotosProbar = (Environment.GetEnvironmentVariable("PORT_FOTOS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
    var volProbar = (Environment.GetEnvironmentVariable("PORT_VOL") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
    for (int k = 0; k < n; k++)
    {
        int p = k + 1;
        if ((p + 1) * 4 <= az.Length) gf.M.L(0x40011C, (uint)(az[p * 4] << 24 | az[p * 4 + 1] << 16 | az[p * 4 + 2] << 8 | az[p * 4 + 3]));
        gf.SaltarLectura = sinLectura.Contains(p);
        foreach (var (pp, ad, vv) in pokes) if (pp == p) gf.M.B(ad, vv);
        if ((k + 3) * 32 <= ent.Length) Game.Puertos = ent[((k + 1) * 32)..((k + 2) * 32)];
        gf.Frame(); uint antes = ultimoForzado; if (p >= desdeProbar) hook(gf);
        if (volProbar.Contains(p)) Console.WriteLine($"  vol pasada {p}: B(4001AE)={gf.M.B(0x4001AE):X2} C007F8={gf.M.B(0xC007F8):X2}{gf.M.B(0xC007F9):X2}{gf.M.B(0xC007FA):X2}{gf.M.B(0xC007FB):X2} B(407139)={gf.M.B(0x407139)}");
        if (ultimoForzado != antes) Console.WriteLine($"  alta en la pasada {p}");
        if (fotosProbar.Contains(p))                       // PORT_FOTOS=p1,...: imagen de esas pasadas en Port/Sonda/foto_<p>.png (tambien aca)
        { var vf = new Video(gf.M, Graficos.Sprites(Graficos.Zip), Graficos.Tiles(Graficos.Zip), Graficos.TilesAltos(Graficos.Zip)); vf.Dibujar(); vf.GuardarPng($"Port/Sonda/foto_{p}.png");
          if (ultimoForzado != 0) Console.WriteLine($"  foto {p}: objeto {ultimoForzado:X6} = {Convert.ToHexString(gf.M.Dump(ultimoForzado, 0x40))}, W(408042) = {gf.M.W(0x408042):X}, B(407139) = {gf.M.B(0x407139)}, ficha {Convert.ToHexString(gf.M.Dump(0xCC600 + 8 * (uint)forzarItem, 8))}");
          uint bs = 0x600000 + 0x8000u * (uint)(gf.M.W(0x40103A) ^ 1);
          for (uint e = bs; e < bs + 0x8000; e += 16) if ((gf.M.W(e) & 0x7FFF) == 0x68E) Console.WriteLine($"    spr {e:X6}: {Convert.ToHexString(gf.M.Dump(e, 10))}");
          Console.WriteLine($"    pal 7E: {Convert.ToHexString(gf.M.Dump(0x440000 + 4 * (0x1000 + 0x7E * 16u), 64))}"); }
        {                                                  // ronda W(0x40C23E) y rondas a saltar B(0x4080AB) (paraguas 0x11C / 0x11D)
            string r = $"ronda {gf.M.W(0x40C23E)} salto {gf.M.B(0x4080AB)}";
            if (r != ultimaRonda) { Console.WriteLine($"  pasada {p}: {r}"); ultimaRonda = r; }
        }
        if (ultimoForzado != 0)                            // seguimiento del objeto: estado por pasada (cambios)
        {
            uint u = ultimoForzado; string est = (gf.M.B(u) & 0x80) == 0 || gf.M.W(u + 0x22) != forzarItem ? "libre (recogido o vencido)" : $"estado {gf.M.B(u + 0x24):X2} y {gf.M.W(u + 0x0A):X} x {gf.M.W(u + 6):X}";
            if (est != ultimoEst) { Console.WriteLine($"  pasada {p}: {est} (jugador 1: y {gf.M.W(0x406408 + 0x0A):X} x {gf.M.W(0x406408 + 6):X})"); ultimoEst = est; }
            if (est.StartsWith("libre")) ultimoForzado = 0;
        }
    }
    int vivos = 0;
    for (uint ai = 0x404508; ai < 0x404508 + 0x48 * 0x40; ai += 0x40)
        if ((gf.M.B(ai) & 0x80) != 0 && gf.M.W(ai + 0x22) == forzarItem) { vivos++; Console.WriteLine($"  item {forzarItem:X3} en {ai:X6}: estado B(+0x24) = {gf.M.B(ai + 0x24):X2}, y {gf.M.W(ai + 0x0A):X}, x {gf.M.W(ai + 6):X}"); }
    Console.WriteLine($"tras {n} pasadas: {vivos} item(s) {forzarItem:X3} vivos (0 = recogido o vencido)");
    return 0;
}

if (netRol != Netplay.Rol.Ninguno && (args.Length == 0 || args[0] == "--ventana"))
    return Jugar(args.Length >= 2 && args[0] == "--ventana" && int.TryParse(args[1], out int nf) ? nf : 0, nivelInicial, probarPuerta, ForzarHook(), netRol, netIp, netPuerto, netDelay, netAuto);
if (args.Length >= 1 && args[0] == "--ventana")
    return Jugar(args.Length >= 2 ? int.Parse(args[1]) : 0, nivelInicial, probarPuerta, ForzarHook(), netRol, netIp, netPuerto, netDelay, netAuto);

// Juego en ventana (doble clic y --ventana). frames, nivel, puerta y hook: solo desarrollo (0 / null = juego normal).
// Cualquier excepcion no controlada -> log_error.cfg junto al ejecutable + aviso (LogError.Fallar).
static int Jugar(int frames, int nivel, int puerta, Action<Game>? hook, Netplay.Rol netRol, string netIp, int netPuerto, int netDelay, bool netAuto)
{
    AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) LogError.Fallar(ex, false); };
    try
    {
        Configuracion.Completar();                     // crea Bubblememories.cfg (plantilla) o agrega las claves que falten
        var cfg = Configuracion.Leer();                // Bubblememories.cfg junto al ejecutable (ver Configuracion.cs)
        LogError.Cfg = cfg;
        // spanish: tutorial y "1P" / "2P" -> "J1" / "J2" sobre copias de la ROM y de los graficos (TextoTutorial.cs); otro idioma: los originales
        var datos = Arranque.Preparar();               // Files\ (sin tocar la ROM) o, si falta, la ROM de Roms\ / dialogo -> genera Files\
        if (datos == null) return 1;                   // sin ROM ni Files\: ya avisado, no arranca
        var (romV, sprV) = TextoTutorial.Aplicar(cfg.Language, datos.Programa, datos.Sprites);
        var gv = new Game(romV);
        LogError.Juego = gv;
        gv.MostrarWaitAMoment = cfg.WaitAMoment;
        gv.VidasAlEntrar = cfg.LivesAtStart; gv.ModoSuper = cfg.SuperMode; gv.ModoOriginal = cfg.OriginalMode; gv.ModoPowerUp = cfg.PowerUpMode;
        gv.CuatroJugadores = cfg.FourPlayers;
        gv.PlayerReady = cfg.PlayerReady;              // PlayerReady=T: leyendas "Player N Ready!" (Game.PintarLeyendasListo)
        gv.ClassicMusic = cfg.ClassicMusic;            // ClassicMusic=T: en modo Historia usa la musica de WorldIntroScene() y RoundMusic() de Practica
        gv.NivelInicial = nivel;                       // --level N (0 = sin cambios; ver Game.NivelInicial)
        gv.ProbarPuerta = puerta;                      // --puerta [3|4] (0 = sin cambios; ver Game.ProbarPuerta)
        gv.IdiomaIntro = cfg.Language;                 // spanish: texto de la intro de mundo en espanol (TextoIntro.cs)
        gv.CargarEeprom(datos.Eeprom);
        gv.Reset();
        Ventana.Correr(gv, 3, frames, g => { LogError.Pasadas++; hook?.Invoke(g); }, cfg.BlackBackground, sprV, cfg.SoundVolume, cfg.MusicVolume, datos, cfg.FullScreen, cfg.Fps, cfg.ShowFps, netRol, netIp, netPuerto, netDelay, netAuto);
        return 0;
    }
    catch (Exception ex) { LogError.Fallar(ex, true); return 1; }
}

// Modo prueba de items: BubbleMemories.Port --probar-items [PASADA [FRAMES]]  -> para cada d3 = 0..63 de la tabla 0xCFF74 (rutina de item recogido)
// y cada id de la ficha 0xCC600 con W(+6) = d3: repite la partida p3 hasta PASADA (def. 3000, jugador 1 en juego), da de alta el item
// (ItemCreate + ItemAlta), lo recoge el jugador 1 (ItemCollect(a4, true)) y corre FRAMES pasadas mas (def. 120). Tabla en Port/Sonda/probar_items.txt.
if (args.Length >= 1 && args[0] == "--probar-items")
{
    int hasta = args.Length >= 2 ? int.Parse(args[1]) : 3000, despues = args.Length >= 3 ? int.Parse(args[2]) : 120;
    string son = raiz + @"Port\Sonda\";
    byte[] ent = File.ReadAllBytes(son + "p3_ent.bin"), az = File.ReadAllBytes(son + "p3_sem.bin");
    var pokes = File.ReadAllText(son + "pokes_p3b_port.txt").Trim().Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), Convert.ToUInt32(x[1], 16), Convert.ToByte(x[2], 16))).ToList();
    var sinLectura = new HashSet<int> { 2051, 4911, 16291 };
    var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    var mCreate = typeof(Game).GetMethod("ItemCreate", bf)!; var mAlta = typeof(Game).GetMethod("ItemAlta", bf)!; var mCollect = typeof(Game).GetMethod("ItemCollect", bf)!;
    void Pasada(Game g, int k)                         // igual que --imagen (semilla, entradas, pokes, sin lectura) sin medir
    {
        int p = k + 1;
        if ((p + 1) * 4 <= az.Length) g.M.L(0x40011C, (uint)(az[p * 4] << 24 | az[p * 4 + 1] << 16 | az[p * 4 + 2] << 8 | az[p * 4 + 3]));
        g.SaltarLectura = sinLectura.Contains(p);
        foreach (var (pp, ad, vv) in pokes) if (pp == p) g.M.B(ad, vv);
        if ((k + 3) * 32 <= ent.Length) Game.Puertos = ent[((k + 1) * 32)..((k + 2) * 32)];
        g.Frame();
    }
    static string Msg(Exception e) { var x = e is System.Reflection.TargetInvocationException t && t.InnerException != null ? t.InnerException : e; return x.GetType().Name + ": " + x.Message; }
    // Una prueba: partida hasta "hasta", alta del item id (con ajuste opcional del objeto), recogida y "despues" pasadas
    string Probar(ushort id, Action<Game, uint>? ajuste, bool esperarRonda = false)
    {
        var g = new Game(romBytes); g.CargarEeprom(Graficos.Eeprom()); g.Reset();
        int k = 0;
        try { for (; k < hasta; k++) Pasada(g, k); } catch (Exception e) { return "CONTEXTO: la partida falla en la pasada " + (k + 1) + " (" + Msg(e) + ")"; }
        // Ronda en juego (B(0x408095) = 0): en la preparacion de la ronda (0x6FE6..0x72A8, B(0x408095) = 0xFF) el original no tiene items que
        // recoger (0x999E vacio los pools) y 0xE0E5C (0x72A8) borra las rutinas L(0x40F6BC + 4k) sin borrar el pool 0x405708 (0x10930(0x76F2)
        // no lo incluye): un fantasma de 0x14D nacido ahi quedaria con rutina 0 (jsr 0 en 0xE11C0). Se espera la ronda antes de dar de alta.
        // (solo para 0xD0716: esperar la ronda para todos destapa otros caminos sin portar: 0xD041E, 0x626C, 0x15C2E con 0x125, 0x131, 0x11C/0x11D)
        if (esperarRonda) try { for (int t = 0; g.M.B(0x408095) != 0; t++, k++) { if (t >= 3000) return "CONTEXTO: la ronda no empieza en 3000 pasadas desde " + hasta; Pasada(g, k); } }
        catch (Exception e) { return "CONTEXTO: la partida falla en la pasada " + (k + 1) + " (" + Msg(e) + ")"; }
        if (g.M.B(0x407118) != 2) return "CONTEXTO: jugador 1 no esta en juego en la pasada " + hasta;
        uint a4 = (uint)mCreate.Invoke(g, new object[] { (ushort)0x80, (ushort)0xA0, id })!;
        if (a4 == 0) return "CONTEXTO: pool de items lleno (ItemCreate = 0)";
        string nota = "";
        try { mAlta.Invoke(g, new object[] { a4 }); } catch (Exception e) { nota = " [alta: " + Msg(e) + "]"; }
        bool alNacer = M0(g, a4) == 0;                 // alta 0xCDB6E: se recoge al nacer (ItemCollect ya corrio)
        ajuste?.Invoke(g, a4);
        g.M.B(a4 + 0x25, (byte)(g.M.B(a4 + 0x25) & ~6));   // B(+0x25) bits 2-1 = 0: lo recoge el jugador 1
        if (!alNacer)
            try { mCollect.Invoke(g, new object[] { a4, true }); }
            catch (Exception e) { return "EXCEPCION en ItemCollect: " + Msg(e) + nota; }
        for (int j = 0; j < despues; j++)
            try { Pasada(g, k + j); }
            catch (Exception e) { return $"EXCEPCION {j + 1} pasadas despues: " + Msg(e) + nota; }
        if (nota != "") return "EXCEPCION en la alta (la recogida y las pasadas siguientes van bien):" + nota;
        return "OK" + (alNacer ? " (recogido al nacer, alta 0xCDB6E)" : "") + (esperarRonda ? $" (alta con la ronda en juego, pasada {k})" : "");
    }
    static uint M0(Game g, uint a4) => g.M.L(a4);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var gc = new Game(romBytes); gc.CargarEeprom(Graficos.Eeprom()); gc.Reset();
    string ctl = "OK"; try { for (int k = 0; k < hasta + despues; k++) Pasada(gc, k); } catch (Exception e) { ctl = Msg(e); }
    var lineas = new List<string> { $"prueba de items: partida p3 hasta la pasada {hasta}, jugador 1 (B(0x407118) = {gc.M.B(0x407118)}), {despues} pasadas despues de recoger",
        $"control sin item ({hasta + despues} pasadas): {ctl}", "", "d3  rutina   id     resultado" };
    var romG = new Game(romBytes);
    int ok = 0, exc = 0, sinId = 0; var fallan = new List<string>(); var pendientes = new List<string>();
    for (uint d3 = 0; d3 < 64; d3++)
    {
        uint rut = romG.M.L(0xCFF74 + 4 * d3);
        var ids = Enumerable.Range(0, 0x189).Where(i => romG.M.W(0xCC600 + 8u * (uint)i + 6) == d3).Select(i => (ushort)i).ToList();
        if (ids.Count == 0) { lineas.Add($"{d3,2:X2}  {rut:X6}  -      SIN PROBAR: ningun id de 0xCC600 tiene W(+6) = {d3:X2}"); sinId++; continue; }
        bool todoOk = true;
        foreach (ushort id in ids)
        {
            var casos = new List<(string, Action<Game, uint>?)> { ("", null) };
            if (id == 0x169) casos = Enumerable.Range(0, 4).Select(n => ($" B(+0x27)={n}", (Action<Game, uint>?)((g, a) => g.M.B(a + 0x27, (byte)n)))).ToList();
            if (id == 0x171) casos.AddRange(Enumerable.Range(0, 4).Select(n => ($" W(+0x2C)=1 W(+0x28)={n}", (Action<Game, uint>?)((g, a) => { g.M.W(a + 0x2C, 1); g.M.W(a + 0x28, (ushort)n); }))));
            if (rut == 0xD0A62) casos.Add((" 7a gema B(0x40F0BE)=6", (g, a) => g.M.B(0x40F0BE, 6)));   // rama 0xD0A94 (cartel 0xE5 y musica 0xD0AE0)
            foreach (var (desc, aj) in casos)
            {
                string r = Probar(id, aj, rut == 0xD0716);
                lineas.Add($"{d3,2:X2}  {rut:X6}  {id:X3}{desc}  {r}");
                if (r.Contains("PENDIENTE")) pendientes.Add($"d3 {d3:X2} id {id:X3} ({rut:X6})");
                if (!r.StartsWith("OK")) { todoOk = false; fallan.Add($"d3 {d3:X2} id {id:X3}{desc} ({rut:X6}): {r}"); }
            }
        }
        if (todoOk) ok++; else exc++;
    }
    lineas.Add(""); lineas.Add($"d3 OK: {ok}, d3 con excepcion: {exc}, d3 sin id: {sinId} (de 64); {sw.Elapsed.TotalSeconds:F0} s");
    lineas.Add("fallan:"); lineas.AddRange(fallan.Select(f => "  " + f));
    lineas.Add("OK pero PENDIENTES (no lanzan excepcion; el port no hace todo lo del original):"); lineas.AddRange(pendientes.Select(f => "  " + f));
    File.WriteAllLines(son + "probar_items.txt", lineas);
    foreach (var l in lineas.Take(2).Concat(lineas.SkipWhile(l => !l.StartsWith("d3 OK")))) Console.WriteLine(l);
    Console.WriteLine("tabla: " + son + "probar_items.txt");
    return 0;
}

// Modo imagen: BubbleMemories.Port --imagen PASADAS salida.png  -> corre esa cantidad de pasadas y guarda la pantalla
if (args.Length >= 3 && args[0] == "--imagen")
{
    int pasadaActual = 0;
    var gi = new Game(romBytes);
    gi.CargarEeprom(Graficos.Eeprom());
    gi.Reset();
    // PORT_SERIE=desde:archivo -> RAM 0x400000..0x41FFFF de cada pasada desde "desde" hasta PASADAS (pasada p en (p - desde) * 0x20000)
    string? serie = Environment.GetEnvironmentVariable("PORT_SERIE");
    int desdeSerie = serie != null ? int.Parse(serie.Split(':')[0]) : int.MaxValue;
    using var fs = serie != null ? File.Create(serie.Split(':', 2)[1]) : null;
    try
    {
        // PORT_AZAR=desde:archivo -> antes de la pasada p, semilla L(0x40011C) de MAME: archivo de semillas, 4 bytes por pasada (indice p - desde). MAME la revuelve
        // mientras espera el vblank (0x100B04), cuantas veces depende de los ciclos (ExtrasPort R33)
        string? azar = Environment.GetEnvironmentVariable("PORT_AZAR");
        byte[]? az = azar != null ? File.ReadAllBytes(azar.Split(':', 2)[1]) : null; int desdeAzar = azar != null ? int.Parse(azar.Split(':')[0]) : 0;
        // PORT_SIN_LECTURA=p1,p2,... -> pasadas sin lectura de entradas (ralentizaciones de MAME que el port no modela: ExtrasPort R43)
        // PORT_ENTRADAS=archivo -> puertos de entrada de MAME, 32 bytes por pasada (sonda_partida.lua: la entrada p es lo leido durante la pasada p - 1)
        byte[]? ent = Environment.GetEnvironmentVariable("PORT_ENTRADAS") is string pe && pe != "" ? File.ReadAllBytes(pe) : null;
        // PORT_POKE="pasada:direccion:valor,..." (hex) -> escribe un byte antes de esa pasada, igual que SONDA_POKE en MAME (solo validacion)
        var pokes = (Environment.GetEnvironmentVariable("PORT_POKE") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split(':')).Select(x => (int.Parse(x[0]), Convert.ToUInt32(x[1], 16), Convert.ToByte(x[2], 16))).ToList();
        var sinLectura = new HashSet<int>((Environment.GetEnvironmentVariable("PORT_SIN_LECTURA") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
        var volProbar2 = (Environment.GetEnvironmentVariable("PORT_VOL") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
        string[] pasArg = (Environment.GetEnvironmentVariable("PORT_PASADAS") ?? "").Split(':');
        using FileStream? fpas = pasArg.Length == 2 ? File.Create(pasArg[0]) : null;
        var sueltas = pasArg.Length == 2 ? pasArg[1].Split(',').Select(int.Parse).ToHashSet() : new HashSet<int>();
        var adelantadas = (Environment.GetEnvironmentVariable("PORT_LECTURA_ADELANTADA") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
        var fotos = (Environment.GetEnvironmentVariable("PORT_FOTOS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
        using FileStream? fhue = Environment.GetEnvironmentVariable("PORT_HUELLA") is string hu && hu != "" ? File.Create(hu) : null;
        string[] audArg = (Environment.GetEnvironmentVariable("PORT_AUDIO") ?? "").Split(':', 3);
        AudioNativo? audioDiag = audArg.Length == 3 ? new AudioNativo(gi.M) { VolumenEfectos = int.Parse(audArg[0]), VolumenMusica = int.Parse(audArg[1]) } : null;
        string? audioArch = audArg.Length == 3 ? audArg[2] : null;
        for (int k = 0; k < int.Parse(args[1]); k++)
        {
            pasadaActual = k + 1;
            int ia = k + 1 - desdeAzar;
            if (az != null && ia >= 0 && (ia + 1) * 4 <= az.Length) gi.M.L(0x40011C, (uint)(az[ia * 4] << 24 | az[ia * 4 + 1] << 16 | az[ia * 4 + 2] << 8 | az[ia * 4 + 3]));
            bool adel = adelantadas.Contains(k + 1);       // PORT_LECTURA_ADELANTADA=p1,...: en p el juego ya ve la lectura siguiente (frame largo de MAME, R43) y en p + 1 no hay otra
            gi.SaltarLectura = sinLectura.Contains(k + 1) || adelantadas.Contains(k);
            foreach (var (pp, ad, vv) in pokes) if (pp == k + 1) gi.M.B(ad, vv);
            if (ent != null && (k + 3) * 32 <= ent.Length) Game.Puertos = adel ? ent[((k + 2) * 32)..((k + 3) * 32)] : ent[((k + 1) * 32)..((k + 2) * 32)];
            int anIni = (gi.M.W(0xC00480) >> 1) & 0x3FF;
            gi.Frame();
            if (volProbar2.Contains(k + 1)) Console.WriteLine($"  vol pasada {k + 1}: B(4001AE)={gi.M.B(0x4001AE):X2} C007F8={gi.M.B(0xC007F8):X2}{gi.M.B(0xC007F9):X2}{gi.M.B(0xC007FA):X2}{gi.M.B(0xC007FB):X2} B(407139)={gi.M.B(0x407139)}");
            foreach (var iy in (Environment.GetEnvironmentVariable("PORT_INYECTAR") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {                                              // PORT_INYECTAR="pasada:HEX...;..." (diagnostico): paquetes al anillo despues del cuadro de esa pasada
                var pz = iy.Split(':');
                if (int.Parse(pz[0]) != k + 1) continue;
                int d1i = (gi.M.W(0xC00480) >> 1) & 0x3FF;
                for (int q = 0; q + 1 < pz[1].Length; q += 2) { gi.M.B(0xC00000u + (uint)d1i, Convert.ToByte(pz[1].Substring(q, 2), 16)); d1i = (d1i + 1) & 0x3FF; }
                gi.M.W(0xC00480, (ushort)(d1i * 2));
            }
            if (audioDiag != null)                         // PORT_AUDIO=efectos:musica:archivo (diagnostico): CPU de sonido sin dispositivo, RMS por pasada
            {
                double sq = 0; long n0 = audioDiag.Muestras;
                audioDiag.Copia = (l, r) => sq += (double)l * l + (double)r * r;
                audioDiag.Cuadro();
                long nn = Math.Max(1, audioDiag.Muestras - n0);
                File.AppendAllText(audioArch!, $"{k + 1} {Math.Sqrt(sq / (2 * nn)):F1} {audioDiag.Paquetes} {audioDiag.NoNulas} {audioDiag.MsTotal / Math.Max(1, audioDiag.Cuadros):F3}\n");
            } if (fs != null && k + 1 >= desdeSerie) fs.Write(gi.M.Dump(0x400000, 0x20000));
            if (Environment.GetEnvironmentVariable("PORT_ANILLO") is string pan && pan != "")   // PORT_ANILLO=archivo: bytes nuevos del anillo 0xC00000 por pasada (texto)
            {
                int anFin = (gi.M.W(0xC00480) >> 1) & 0x3FF;
                if (anFin != anIni)
                {
                    var sb = new System.Text.StringBuilder($"{k + 1}:");
                    for (int q = anIni; q != anFin; q = (q + 1) & 0x3FF) sb.Append($" {gi.M.B(0xC00000u + (uint)q):X2}");
                    File.AppendAllText(pan, sb + "\n");
                }
            }
            if (fotos.Contains(k + 1))                     // PORT_FOTOS=p1,p2,...: imagen de esas pasadas en Port/Sonda/foto_<p>.png
            { var vf = new Video(gi.M, Graficos.Sprites(Graficos.Zip), Graficos.Tiles(Graficos.Zip), Graficos.TilesAltos(Graficos.Zip)); vf.Dibujar(); vf.GuardarPng($"Port/Sonda/foto_{k + 1}.png"); }
            // La sonda de MAME mide con las copias diferidas vencidas (espera 0) ya aplicadas (las corre el comienzo del frame siguiente, antes de
            // que la sonda lea): se aplican aca solo para medir y despues se deshacen (frames sueltos 23811, 86581, 158971)
            var deshacer = new List<(uint, byte)>();
            for (uint sd = 0x4002A4; sd < 0x4006A4; sd += 16)
            {
                if (gi.M.B(sd) == 0 || gi.M.B(sd + 2) != 0) continue;
                int tam = gi.M.B(sd + 5), pd = (sbyte)gi.M.B(sd + 4), ps = (sbyte)gi.M.B(sd + 3), nn = gi.M.W(sd + 6);
                uint dd = gi.M.L(sd + 0x0C), ss = gi.M.L(sd + 8);
                if (dd < 0x400000 || dd >= 0x420000) continue;
                for (; nn > 0; nn--, dd += (uint)pd, ss += (uint)ps)
                    for (uint bb = 0; bb < (uint)tam; bb++) { deshacer.Add((dd + bb, gi.M.B(dd + bb))); gi.M.B(dd + bb, gi.M.B(ss + bb)); }
            }
            if (fpas != null && sueltas.Contains(k + 1)) fpas.Write(gi.M.Dump(0x400000, 0x20000));   // PORT_PASADAS=archivo:p1,p2,... -> RAM de esas pasadas
            if (fhue != null)                              // PORT_HUELLA=archivo -> 8 bytes por pasada (indice p - 1), igual que <salida>_hue.bin de la sonda
            {
                foreach (var zonas in new[] { new (uint, uint)[] { (0x403208, 0x40B038), (0x40B050, 0x410000) }, new (uint, uint)[] { (0x401288, 0x402208) } })
                {
                    uint h = 0;
                    foreach (var (ini, fin) in zonas)
                    {
                        byte[] z = gi.M.Dump(ini, (int)(fin - ini));
                        for (int i = 0; i + 3 < z.Length; i += 4) h = h * 31 + (uint)(z[i] << 24 | z[i + 1] << 16 | z[i + 2] << 8 | z[i + 3]);
                    }
                    fhue.Write(new[] { (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h });
                }
            }
            for (int i = deshacer.Count - 1; i >= 0; i--) gi.M.B(deshacer[i].Item1, deshacer[i].Item2);
        }
    }
    catch (NotImplementedException e) { Console.WriteLine($"Exception (pasada {pasadaActual}): " + e.Message); }
    if (Environment.GetEnvironmentVariable("PORT_VOLCAR") is string vol && vol != "")   // volcado de RAM 0x400000..0x41FFFF y video 0x600000..0x63FFFF
    { File.WriteAllBytes(vol + "_ram.bin", gi.M.Dump(0x400000, 0x20000)); File.WriteAllBytes(vol + "_vid.bin", gi.M.Dump(0x600000, 0x40000)); File.WriteAllBytes(vol + "_pal.bin", gi.M.Dump(0x440000, 0x8000)); }
    var v = new Video(gi.M, Graficos.Sprites(Graficos.Zip), Graficos.Tiles(Graficos.Zip), Graficos.TilesAltos(Graficos.Zip)); v.Dibujar(); v.GuardarPng(args[2]);
    Console.WriteLine("imagen guardada: " + args[2]);
    return 0;
}

// Las pruebas contra MAME solo con --validar (desarrollo); un argumento desconocido no corre nada.
if (!validar) { Console.WriteLine("argumento desconocido: " + string.Join(" ", args) + " (pruebas: --validar)"); return 1; }

int fallos = 0;
void Comprobar(string que, bool ok) { if (!ok) fallos++; Console.WriteLine((ok ? "ok    " : "FALLA ") + que); }

// --- memoria ---
var m = new Mem(); m.LoadRom(romBytes);
Comprobar("ROM: vector de linea A = 0x1012D4", m.L(0x28) == 0x1012D4);
m.L(0x28, 0); Comprobar("ROM de solo lectura", m.L(0x28) == 0x1012D4);
m.L(0x407118, 0x02000102); Comprobar("RAM big-endian", m.B(0x407118) == 2 && m.W(0x40711A) == 0x0102);

// --- planificador: dos tareas de prueba en direcciones ficticias ---
var s = new Scheduler(m);
int a = 0, b = 0;
IEnumerator<int> TareaA() { for (; ; ) { a++; yield return 1; } }          // cada pasada
IEnumerator<int> TareaB() { b++; yield return 3; b++; }                    // espera 3 pasadas y termina
s.Registrar(0xFF0000, TareaA); s.Registrar(0xFF0002, TareaB);
Comprobar("A011 ranura 0 -> primera libre (0)", s.Spawn(0xFF0000, 1, 0) == 0);
Comprobar("A011 ranura 5", s.Spawn(0xFF0002, 1, 5) == 5);
Comprobar("A011 ranura ocupada -> -1", s.Spawn(0xFF0002, 1, 5) == -1);
Comprobar("A011 ranura >= 16 -> ultima libre (15)", s.Spawn(0xFF0000, 1, 16) == 15);
Comprobar("pila inicial de la ranura 0 = tope - 84", m.L(Scheduler.Ranuras + 4) == m.L(0x1007D2) - 84);
for (int k = 0; k < 4; k++) s.Dispatch();
Comprobar("tarea A corre en cada pasada (2 copias x 4)", a == 8);
Comprobar("tarea B: espera 3 pasadas y termina", b == 2);
Comprobar("ranura 5 liberada", (m.B(Scheduler.Ranuras + 16 * 5) & 0x80) == 0);
Comprobar("A042 mata la ranura 15 (creada por la 0... desde fuera de toda tarea)", Mata(s, 15));
static bool Mata(Scheduler s, int n) { s.KillTree(n); return (s.EnUso() & (1 << n)) == 0; }

// --- arranque: secuencia de estados de la tabla de ranuras, port contra MAME ---
// Un "estado" = mascara de ranuras en uso; se comparan los cambios de estado y cuanto dura cada uno.
// MAME vuelca al final de cada frame de video; si una pasada tarda mas de un frame (main_task al nacer, frame 284) el volcado la
// agarra por la mitad: ese estado intermedio de 1 frame se une al siguiente (EV-301).
static List<(int est, int dur)> Tramos(IEnumerable<int> estados)
{
    var r = new List<(int, int)>(); int ant = -1, n = 0;
    foreach (int e in estados) { if (e == ant) n++; else { if (ant >= 0) r.Add((ant, n)); ant = e; n = 1; } }
    if (ant >= 0) r.Add((ant, n));
    return r;
}
static string Ver(int e) => "[" + string.Join(",", Enumerable.Range(0, 16).Where(i => (e >> i & 1) != 0)) + "]";

var g = new Game(romBytes);
g.Reset();
var port = new List<int> { g.S.EnUso() };
for (int k = 0; k < 400; k++) { g.Frame(); port.Add(g.S.EnUso()); }
var tp = Tramos(port);
Console.WriteLine("port: " + string.Join(" ", tp.Take(4).Select(t => $"{Ver(t.est)}x{t.dur}")));
Comprobar("port: tras el reset solo la ranura 0", tp[0].est == 0x0001 && tp[0].dur == 1);
Comprobar("port: cuenta WAIT A MOMENT = 265 pasadas con las ranuras 0 y 13", tp[1].est == 0x2001 && tp[1].dur == 265);
Comprobar("port: despues 0, 1, 2, 3, 11 y 13", tp[2].est == 0x280F);

if (File.Exists(sis))
{
    byte[] d = File.ReadAllBytes(sis); const int N = 512;
    var mame = new List<int>();
    for (int k = 0; k + N <= d.Length; k += N)
    {
        int e = 0;
        for (int i = 0; i < 16; i++) if ((d[k + 0x1C + 16 * i] & 0x80) != 0) e |= 1 << i;
        mame.Add(e);
    }
    var tm = Tramos(mame.SkipWhile(e => e == 0)).ToList();                 // sin los frames de autotest previos a la primera tarea
    for (int i = 1; i + 1 < tm.Count; i++)                                 // estado intermedio de 1 frame (pasada larga): se une al siguiente
        if (tm[i].dur == 1 && (tm[i].est & ~tm[i + 1].est) == 0 && i >= 2) { tm[i + 1] = (tm[i + 1].est, tm[i + 1].dur + 1); tm.RemoveAt(i); break; }
    Console.WriteLine("mame: " + string.Join(" ", tm.Take(4).Select(t => $"{Ver(t.est)}x{t.dur}")));
    for (int i = 0; i < 3; i++)
        Comprobar($"MAME = port en el tramo {i}: {Ver(tm[i].est)}" + (i < 2 ? $" x{tm[i].dur}" : ""), tm[i].est == tp[i].est && (i == 2 || tm[i].dur == tp[i].dur));
    int ult = d.Length / N - 1, f0 = mame.FindIndex(e => (e & 2) != 0);     // f0 = frame en que nace main_task
    int wMame = d[ult * N + 2] << 8 | d[ult * N + 3];
    var g2 = new Game(romBytes); g2.Reset();
    for (int k = 0; k < 266 + (ult - f0); k++) g2.Frame();
    Comprobar($"contador de frames W(0x400002) al final del volcado: MAME {wMame}, port {g2.M.W(0x400002)}", wMame == g2.M.W(0x400002));
}
else Console.WriteLine("(sin " + sis + ": se saltea la comparacion con MAME)");

// --- primer cotejo byte a byte: destinos de las copias de main_task (0x906, 0x5B36, 0xC31E2) contra la RAM de MAME en el frame 285 ---
// ram_283.bin = RAM completa de los frames 283..288. La configuracion (0x400000 y 0x400140..0x4003FF: orientacion, DIP / EEPROM) se
// siembra desde el frame 283 porque el port todavia no la calcula.
string r283 = raiz + @"Port\Sonda\ram_283.bin";
if (File.Exists(r283))
{
    byte[] d = File.ReadAllBytes(r283); const int N = 131072;
    byte[] f283 = d[..N], f285 = d[(2 * N)..(3 * N)];
    var g3 = new Game(romBytes);
    byte[] eeprom = Graficos.Eeprom();
    g3.CargarEeprom(eeprom);                               // ya no se siembra nada desde MAME: solo la EEPROM, como en la maquina
    Comprobar("EEPROM cargada = copia en RAM de MAME (0x4001A0..0x40021F)", g3.M.Dump(0x4001A0, 128).SequenceEqual(f283[0x1A0..0x220]));
    g3.Reset();
    for (int k = 0; k < 267; k++) g3.Frame();
    // pool 0x410010 (EV-304): cabecera y campos fieles de las 4 tareas de paleta; se busca con cuantas pasadas del port coincide el frame 285
    {
        uint pool = 0x410010, paso = g3.M.W(0xC5BC4);
        string Pool(Func<uint, byte> b)
        {
            var sb = new System.Text.StringBuilder();
            for (uint a2 = pool - 0x10; a2 < pool; a2++) sb.Append(b(a2).ToString("X2"));
            for (uint k = 0; k < 5; k++) { sb.Append(' '); for (uint a2 = pool + k * paso; a2 < pool + k * paso + 12; a2++) sb.Append(b(a2).ToString("X2")); }
            return sb.ToString();
        }
        string pm = Pool(a2 => f285[a2 - 0x400000]), pp = Pool(a2 => g3.M.B(a2));
        Console.WriteLine($"pool 0x410010, ranura de {paso} bytes\n   MAME {pm}\n   port {pp}");
        Comprobar("pool 0x410010: cabecera y 4 tareas de paleta (flags, espera, paso, base) iguales a MAME", pm == pp);
    }
    // paleta 0x440000..0x447FFF (EV-305): pal_283.bin = frames 283..290 de MAME. Entre el 285 y el 286 MAME hace dos pasadas (la de atraso),
    // asi que el frame 286 + k se coteja con el port tras 268 + k pasadas.
    string pal = raiz + @"Port\Sonda\pal_283.bin";
    if (File.Exists(pal))
    {
        byte[] dp = File.ReadAllBytes(pal); const int NP = 32768;
        // Cargas del arranque y las 4 tareas de paleta: frame 288 de MAME (tras 270 pasadas del port), los 32768 bytes.
        // Los frames 286 y 287 vienen con atraso del arranque y no se cotejan (EV-305).
        for (int k = 0; k < 3; k++) g3.Frame();
        int fuera = 0;
        for (uint a2 = 0; a2 < NP; a2++) if (g3.M.B(0x440000 + a2) != dp[5 * NP + a2]) fuera++;
        Comprobar($"paleta completa del frame 288 igual a MAME ({fuera} bytes distintos de 32768)", fuera == 0);
    }
    // Regimen estable (pal_300.bin = frames 300..329): las zonas que escriben las tres tareas de paleta portadas, 30 frames seguidos.
    // Se busca el desfase de pasadas con el que las 30 coinciden (el atraso del arranque no se puede calcular en el port).
    string pal300 = raiz + @"Port\Sonda\pal_300.bin";
    if (File.Exists(pal300))
    {
        byte[] dq = File.ReadAllBytes(pal300); const int NQ = 32768;
        (uint ini, int n)[] zonas = { (0x4104, 28), (0x70C4, 28), (0x67A8, 8), (0x67E8, 8), (0x79C8, 8), (0x79D8, 4), (0x79E4, 4), (0x79F0, 4), (0x3C80, 128) };
        var g4 = new Game(romBytes); g4.CargarEeprom(eeprom); g4.Reset();
        for (int k = 0; k < 275; k++) g4.Frame();
        var hist = new List<byte[]>();                     // estado de las zonas tras las pasadas 275..319
        for (int k = 0; k < 45; k++)
        {
            var b2 = new List<byte>();
            foreach (var (ini, n) in zonas) for (uint a2 = 0; a2 < n; a2++) b2.Add(g4.M.B(0x440000 + ini + a2));
            hist.Add(b2.ToArray()); g4.Frame();
        }
        var buenos = new List<int>();
        for (int o = 0; o + 30 <= hist.Count; o++)
        {
            bool ok = true;
            for (int i = 0; i < 30 && ok; i++)
            {
                int p = 0;
                foreach (var (ini, n) in zonas) for (uint a2 = 0; a2 < n; a2++) if (hist[o + i][p++] != dq[i * NQ + ini + a2]) { ok = false; break; }
            }
            if (ok) buenos.Add(275 + o);
        }
        Console.WriteLine("regimen estable: el frame 300 de MAME coincide con la pasada del port: " + (buenos.Count > 0 ? string.Join(", ", buenos) : "ninguna"));
        Comprobar("arco iris, parpadeo, gris y mezcla: 30 frames seguidos (300..329) iguales a MAME con un unico desfase de pasadas", buenos.Count == 1);
    }
    // Capa de texto 0x61C000..0x61DFFF (EV-306): txt_030.bin = frames 30..120 de MAME (cuenta "WAIT A MOMENT"); frame f = pasada f - 18.
    string txt = raiz + @"Port\Sonda\txt_030.bin";
    if (File.Exists(txt))
    {
        byte[] dt = File.ReadAllBytes(txt); const int NT = 8192;
        var g5 = new Game(romBytes); g5.CargarEeprom(eeprom); g5.Reset();
        for (int k = 0; k < 12; k++) g5.Frame();
        int malosT = 0, total = dt.Length / NT; string fila = "";
        for (int i = 0; i < total; i++)
        {
            for (uint a2 = 0; a2 < NT; a2++) if (g5.M.B(0x61C000 + a2) != dt[i * NT + a2]) { malosT++; break; }
            if (i == total - 1) for (uint x = 0; x < 64; x++) { byte ch = g5.M.B(0x61C000 + 13 * 128 + 2 * x + 1); if (ch != 0) fila += (char)ch; }
            g5.Frame();
        }
        Console.WriteLine($"texto del port en el frame {30 + total - 1}, fila 13: \"{fila}\"");
        Comprobar($"capa de texto (8192 bytes) igual a MAME en los {total} frames 30..{30 + total - 1} ({malosT} distintos)", malosT == 0);
    }
    // Cartel de creditos (EV-308): pool de objetos 0x401208 (0x100 de 0x20 bytes) en el frame 119 de MAME (ram_mame.bin) = pasada 101.
    string r0 = raiz + @"Port\Sonda\ram_mame.bin";
    if (File.Exists(r0))
    {
        const int N0 = 131072;
        using var fs = File.OpenRead(r0); var f119 = new byte[N0]; fs.Seek(119L * N0, SeekOrigin.Begin); fs.ReadExactly(f119);
        var g6 = new Game(romBytes); g6.CargarEeprom(eeprom); g6.Reset();
        for (int k = 0; k < 101; k++) g6.Frame();
        int difO = 0;
        for (uint a2 = 0x401208; a2 < 0x403208; a2++) if (g6.M.B(a2) != f119[a2 - 0x400000]) difO++;
        Comprobar($"pool de objetos 0x401208..0x403207 (cartel de creditos 0x401808) igual a MAME en el frame 119 ({difO} bytes distintos de 8192)", difO == 0);
        // Cadena de sprites (EV-309): tabla de capas 0x400764, variables 0x40101C..0x401041 y la RAM de sprites entera (spr_119.bin)
        int difC = 0; for (uint a2 = 0x400764; a2 < 0x4007E4; a2++) if (g6.M.B(a2) != f119[a2 - 0x400000]) difC++;
        Comprobar($"tabla de capas de sprites 0x400764 igual a MAME ({difC} bytes distintos de 128)", difC == 0);
        int difV = 0; for (uint a2 = 0x40101C; a2 < 0x401042; a2++) if (g6.M.B(a2) != f119[a2 - 0x400000]) difV++;
        Comprobar($"variables de la cadena de sprites 0x40101C..0x401041 iguales a MAME ({difV} distintos de 38)", difV == 0);
        string sp = raiz + @"Port\Sonda\spr_119.bin";
        if (File.Exists(sp))
        {
            byte[] ds = File.ReadAllBytes(sp); var difS = new List<uint>();
            for (uint a2 = 0; a2 < 0x10000; a2++) if (g6.M.B(0x600000 + a2) != ds[a2]) difS.Add(0x600000 + a2);
            Console.WriteLine($"RAM de sprites 0x600000..0x60FFFF contra MAME (frame 119): {difS.Count} bytes distintos" + (difS.Count > 0 ? $" ({difS[0]:X}..{difS[^1]:X})" : ""));
            Comprobar("RAM de sprites (65536 bytes) igual a MAME: cabeceras, plantilla y las 4 piezas del cartel de creditos", difS.Count == 0);
        }
    }
    // Intro de TAITO (EV-311): vid_F.bin = 0x600000..0x63FFFF y ram_F.bin = 0x400000..0x41FFFF de MAME en el frame F; port en la pasada F - 18.
    foreach (int fr in new[] { 300, 600 })
    {
        string fv = raiz + $@"Port\Sonda\vid_{fr}.bin", fm = raiz + $@"Port\Sonda\ram_{fr}.bin";
        if (!File.Exists(fv) || !File.Exists(fm)) continue;
        byte[] dv = File.ReadAllBytes(fv), dm = File.ReadAllBytes(fm);
        var g7 = new Game(romBytes); g7.CargarEeprom(eeprom); g7.Reset();
        for (int k = 0; k < fr - 18; k++) g7.Frame();
        int Dif(uint ini, uint fin, byte[] d, uint org) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g7.M.B(a2) != d[a2 - org]) n++; return n; }
        int capa = Dif(0x610000, 0x612000, dv, 0x600000), linea = Dif(0x620000, 0x630000, dv, 0x600000);
        int mapa = Dif(0x40C2E6, 0x40C4E6, dm, 0x400000), vars = Dif(0x4071C5, 0x4071C9, dm, 0x400000);   // (0x4071CD.. = sprites de Bub y enemigo: pendientes)
        int fundido = Dif(0x62623E, 0x626240, dv, 0x600000);
        // (entradas con tile 0: restos de frames viejos que el hardware no dibuja (0x1060BA solo borra la palabra del tile); no se comparan)
        int sprRam = 0;
        for (uint a2 = 0x600000; a2 < 0x610000; a2 += 16)
        {
            bool vacia = g7.M.W(a2) == 0 && dv[a2 - 0x600000] == 0 && dv[a2 - 0x600000 + 1] == 0 && (a2 & 0x7FFF) >= 0x30;
            if (!vacia) sprRam += Dif(a2, a2 + 16, dv, 0x600000);
        }
        if (sprRam != 0) { var l = new List<string>(); for (uint a2 = 0x600000; a2 < 0x610000 && l.Count < 10; a2 += 2) if (g7.M.W(a2) != (dv[a2 - 0x600000] << 8 | dv[a2 - 0x600000 + 1])) l.Add($"{a2:X}:{g7.M.W(a2):X4}/{dv[a2 - 0x600000]:X2}{dv[a2 - 0x600000 + 1]:X2}"); Console.WriteLine($"   RAM de sprites {sprRam} distintos: " + string.Join(" ", l)); }
        Comprobar($"intro TAITO frame {fr}: RAM de sprites 0x600000..0x60FFFF igual a MAME", sprRam == 0);
        // (antes de 0x401B48: objetos del marcador y otros que arman hud_objects_init 0x1B78E y otras inicializaciones sin portar; activos pero invisibles en la intro)
        int objs = Dif(0x401B48, 0x403208, dm, 0x400000), chispas = Dif(0x402208, 0x403208, dm, 0x400000), azar = Dif(0x4077FE, 0x407802, dm, 0x400000);
        if (objs != 0) { var l = new List<string>(); for (uint a2 = 0x401B48; a2 < 0x403208 && l.Count < 12; a2++) if (g7.M.B(a2) != dm[a2 - 0x400000]) l.Add($"{a2:X}:{g7.M.B(a2):X2}/{dm[a2 - 0x400000]:X2}"); Console.WriteLine("   " + string.Join(" ", l)); }
        Comprobar($"intro TAITO frame {fr}: objetos de la escena 0x401B48..0x403207 (Bub, enemigo, burbuja, chispas) y azar iguales a MAME ({objs} distintos)", objs == 0 && azar == 0);
        if (fundido != 0) Console.WriteLine($"   fundido: port {g7.M.W(0x62623E):X4} MAME {dv[0x2623E]:X2}{dv[0x2623F]:X2}; ranuras port {g7.S.EnUso():X4}, tarea 12 W(+2) {g7.M.W(0x4000EE)}");
        Comprobar($"intro TAITO frame {fr}: registro de fundido A de la line RAM (0x62623E) igual a MAME", fundido == 0);
        int ran = Dif(0x40001C, 0x40011C, dm, 0x400000);
        Console.WriteLine($"intro TAITO, frame {fr}: capa 0x610000 {capa} distintos, line RAM 0x620000 {linea}, mapa de paletas {mapa}, variables 0x4071C5 {vars}, ranuras {ran}");
        Comprobar($"intro TAITO frame {fr}: capa del logo 0x610000..0x611FFF igual a MAME", capa == 0);
        // (el resto de la line RAM lo arma el reset de video, 0x10526A, todavia sin portar: solo se informa)
        Comprobar($"intro TAITO frame {fr}: mapa de paletas e indices iguales a MAME", mapa == 0 && vars == 0);
    }
    // Titulo (EV-316): frame 925 de MAME = pasada 907; antes de que caigan Bub y Bob (tareas del guion pendientes)
    {
        string fv = raiz + @"Port\Sonda\vid_925.bin", fm = raiz + @"Port\Sonda\ram_925.bin", fp = raiz + @"Port\Sonda\pal_925.bin";
        if (File.Exists(fv) && File.Exists(fm) && File.Exists(fp))
        {
            byte[] dv = File.ReadAllBytes(fv), dm = File.ReadAllBytes(fm), dp = File.ReadAllBytes(fp);
            var g8 = new Game(romBytes); g8.CargarEeprom(eeprom); g8.Reset();
            for (int k = 0; k < 907; k++) g8.Frame();
            int Dif(uint ini, uint fin, byte[] d, uint org) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g8.M.B(a2) != d[a2 - org]) n++; return n; }
            int capas = Dif(0x610000, 0x618000, dv, 0x600000), palT = Dif(0x440000, 0x448000, dp, 0x440000), mapa = Dif(0x40C2E6, 0x40C4E6, dm, 0x400000);
            int lin = 0; foreach (uint gl in new uint[] { 0x624400, 0x626000, 0x626200, 0x626600, 0x627200, 0x627400, 0x627600, 0x62B000, 0x62B200, 0x62B400, 0x62B600 }) lin += Dif(gl + 0x3E, gl + 0x3E + 0x1C0, dv, 0x600000);
            for (uint gl = 0x62B03E; gl < 0x62B840; gl += 0x200) Console.WriteLine($"   prio {gl:X} port {g8.M.W(gl):X4} MAME {dv[gl - 0x600000]:X2}{dv[gl - 0x600000 + 1]:X2}");
            Console.WriteLine($"titulo frame 925: capas {capas} distintos, paleta {palT}, mapa de paletas {mapa}, registros de line RAM {lin}, ranuras port {g8.S.EnUso():X4}");
            Comprobar("titulo frame 925: las 4 capas 0x610000..0x617FFF iguales a MAME", capas == 0);
            Comprobar("titulo frame 925: paleta y mapa de paletas iguales a MAME", palT == 0 && mapa == 0);
        }
    }
    // Demo (EV-326): comparacion por VUELTA del bucle principal (sonda_pasadas.lua): pasada p del port = vuelta p - 1 de MAME.
    if (File.Exists(raiz + @"Port\Sonda\vuelta_2049.bin"))
    {
        byte[] dm = File.ReadAllBytes(raiz + @"Port\Sonda\vuelta_2049.bin");
        var g9 = new Game(romBytes); g9.CargarEeprom(eeprom); g9.Reset();
        for (int k = 0; k < 2050; k++) g9.Frame();
        int Dif(uint ini, uint fin) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g9.M.B(a2) != dm[a2 - 0x400000]) n++; return n; }
        int jug = Dif(0x406408, 0x406508) + Dif(0x405C08, 0x406408) + Dif(0x40F450, 0x40F4D4) + Dif(0x4082D0, 0x4082F0), rango = Dif(0x40F2A4, 0x40F2C6), mapa = Dif(0x407814, 0x407FD0), ronda = Dif(0x40C23E, 0x40C252), vars = Dif(0x4081B0, 0x408240) + Dif(0x408000, 0x4081B0) + Dif(0x407FC0, 0x408000) + Dif(0x40D7D0, 0x40D900) + Dif(0x40C232, 0x40C234) + Dif(0x401268, 0x401288) + Dif(0x40B6DE, 0x40B740);
        Console.WriteLine($"demo, vuelta 2049: jugadores y enemigos {jug}, rango {rango}, mapa y celdas {mapa}, ronda {ronda}, variables y marcador {vars}");
        Comprobar("demo vuelta 2049: preparacion de la ronda (jugadores, enemigos, rango, mapa, ronda, variables) igual a MAME", jug + rango + mapa + ronda + vars == 0);
    }
    // Demo (EV-329): comparacion por PASADA DEL DESPACHADOR (sonda_pasadas.lua con SONDA_MODO=despacho): pasada p del port = volcado p + 1 de MAME.
    if (File.Exists(raiz + @"Port\Sonda\desp_2057.bin"))
    {
        byte[] dm = File.ReadAllBytes(raiz + @"Port\Sonda\desp_2057.bin");
        var g10 = new Game(romBytes); g10.CargarEeprom(eeprom); g10.Reset();
        for (int k = 0; k < 2056; k++) g10.Frame();
        int Dif(uint ini, uint fin) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g10.M.B(a2) != dm[a2 - 0x400000]) n++; return n; }
        int jug = Dif(0x406408, 0x406508), burb = Dif(0x401A08, 0x401A48), est = Dif(0x4081F6, 0x408232), ent = Dif(0x40B036, 0x40B038) + Dif(0x40B04A, 0x40B04C);   // (0x40B038.. = musica, sin portar)
        int ran = 0; for (uint sl = 0x40001C; sl < 0x40011C; sl += 16) ran += Dif(sl, sl + 3);   // sin la pila guardada
        Console.WriteLine($"demo, pasada 2056: jugadores {jug}, burbujas de entrada {burb}, atributos {est}, entradas {ent}, ranuras {ran}");
        Comprobar("demo pasada 2056: jugadores entrando en burbuja, atributos, entradas y ranuras iguales a MAME", jug + burb + est + ent + ran == 0);
    }
    // Demo (EV-331): jugadores caminando, cayendo y saltando con el motor de colision; pasada 2106 = volcado 2107 de MAME
    if (File.Exists(raiz + @"Port\Sonda\desp_2107.bin"))
    {
        byte[] dm = File.ReadAllBytes(raiz + @"Port\Sonda\desp_2107.bin");
        var g11 = new Game(romBytes); g11.CargarEeprom(eeprom); g11.Reset();
        for (int k = 0; k < 2106; k++) g11.Frame();
        int jug = 0; for (uint a2 = 0x406408; a2 < 0x406508; a2++) if (g11.M.B(a2) != dm[a2 - 0x400000]) jug++;
        Console.WriteLine($"demo, pasada 2106: jugadores {jug} bytes distintos");
        Comprobar("demo pasada 2106: jugadores (salir de la burbuja, caminar, caer, aterrizar, saltar) iguales a MAME", jug == 0);
    }
    // Demo (EV-336): disparo, carga, burbuja grande en viaje y flotando, contacto; pasada 2143 = volcado 2144 de MAME
    if (File.Exists(raiz + @"Port\Sonda\desp_2144.bin"))
    {
        byte[] dm = File.ReadAllBytes(raiz + @"Port\Sonda\desp_2144.bin");
        var g12 = new Game(romBytes); g12.CargarEeprom(eeprom); g12.Reset();
        for (int k = 0; k < 2143; k++) g12.Frame();
        int Dif(uint ini, uint fin) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g12.M.B(a2) != dm[a2 - 0x400000]) n++; return n; }
        int jug = Dif(0x406408, 0x406508), burb = Dif(0x403208, 0x403A08), tab = Dif(0x4083F0, 0x408A00), carga = Dif(0x40B050, 0x40B05C);
        Console.WriteLine($"demo, pasada 2143: jugadores {jug}, burbujas {burb}, tablas de burbujas {tab}, carga {carga}");
        Comprobar("demo pasada 2143: jugadores, burbujas (grande flotando) y tablas iguales a MAME", jug + burb + tab + carga == 0);
    }
    // Demo (EV-339): pasada 2302 = volcado 2303 de MAME: jugadores, burbujas, enemigos e items
    if (File.Exists(raiz + @"Port\Sonda\desp_2303.bin"))
    {
        byte[] dm = File.ReadAllBytes(raiz + @"Port\Sonda\desp_2303.bin");
        var g13 = new Game(romBytes); g13.CargarEeprom(eeprom); g13.Reset();
        for (int k = 0; k < 2302; k++) g13.Frame();
        int Dif(uint ini, uint fin) { int n = 0; for (uint a2 = ini; a2 < fin; a2++) if (g13.M.B(a2) != dm[a2 - 0x400000]) n++; return n; }
        int jug = Dif(0x406408, 0x406508), burb = Dif(0x403208, 0x403A08), ene = Dif(0x405C08, 0x406408), items = Dif(0x404508, 0x405708);
        Console.WriteLine($"demo, pasada 2302: jugadores {jug}, burbujas {burb}, enemigos {ene}, items {items}");
        Comprobar("demo pasada 2302: jugadores, burbujas, enemigos e items iguales a MAME", jug + burb + ene + items == 0);
    }
    int tramos = 0, iguales = 0, bytes = 0, distintos = 0; var malos = new List<string>();
    foreach (var (que, ini, fin) in g3.TramosDeArranque())
    {
        int dif = 0; uint primero = 0;
        for (uint a2 = ini; a2 < fin; a2++) if (g3.M.B(a2) != f285[a2 - 0x400000]) { if (dif++ == 0) primero = a2; }
        tramos++; bytes += (int)(fin - ini); distintos += dif;
        if (dif == 0) iguales++; else malos.Add($"{que} [{ini:X}..{fin:X}) {dif} bytes, primero {primero:X}: port {g3.M.B(primero):X2} MAME {f285[primero - 0x400000]:X2}");
    }
    Console.WriteLine($"cotejo de RAM: {tramos} tramos, {bytes} bytes, {distintos} distintos");
    foreach (string s2 in malos.Take(8)) Console.WriteLine("   " + s2);
    // (Los buffers de los rankings 0x40C6AA / 0x40CC88 los reescribe ranking_init, 0xD7B64, en la misma pasada: EV-302 / EV-303.)
    Comprobar($"copias del arranque y rankings iguales a MAME ({iguales} de {tramos} tramos)", iguales == tramos);
}
else Console.WriteLine("(sin " + r283 + ": se saltea el cotejo de RAM)");

Console.WriteLine(fallos == 0 ? "TODO OK" : $"{fallos} FALLAS");
return fallos;

/// <summary>Registro de fallos del juego: log_error.cfg junto al ejecutable (texto plano) y aviso al usuario. Una sola vez por proceso.</summary>
static class LogError
{
    public static Configuracion? Cfg;                  // configuracion leida (null = fallo antes de leerla)
    public static Game? Juego;                         // juego en curso (null = fallo antes de crearlo)
    public static long Pasadas;                        // pasadas de logica corridas en la ventana (Ventana.Correr, trasFrame)
    static int escrito;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);

    /// <summary>WinExe sin consola propia: si no hay salida heredada (tuberia / archivo), se engancha a la consola del proceso padre.</summary>
    public static void AdjuntarConsola()
    {
        try { IntPtr h = GetStdHandle(-11); if (h == IntPtr.Zero || h == new IntPtr(-1)) AttachConsole(-1); } catch { }
    }

    /// <summary>Escribe log_error.cfg y muestra el aviso. principal = hilo del juego (cierra la ventana de Raylib antes del aviso).</summary>
    public static void Fallar(Exception ex, bool principal)
    {
        if (Interlocked.Exchange(ref escrito, 1) != 0) return;
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "log_error.cfg"), Texto(ex)); } catch { }
        if (principal) try { if (Raylib_cs.Raylib.IsWindowReady()) Raylib_cs.Raylib.CloseWindow(); } catch { }
        try
        {
            System.Windows.Forms.MessageBox.Show("Se produjo un error. Se guardó log_error.cfg junto al juego.", "Bubble Memories",
                System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
        }
        catch { }
        if (!principal) Environment.Exit(1);
    }

    static string Seguro(Func<string> f) { try { return f(); } catch (Exception e) { return "(no disponible: " + e.GetType().Name + ")"; } }

    static string Texto(Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        var asm = System.Reflection.Assembly.GetEntryAssembly() ?? typeof(LogError).Assembly;
        string ver = Seguro(() => (asm.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion ?? asm.GetName().Version?.ToString() ?? "?");
        sb.AppendLine("; Bubble Memories - log de error");
        sb.AppendLine("Fecha=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        sb.AppendLine("Version=" + ver + " (" + asm.GetName().Name + ")");
        sb.AppendLine("Ejecutable=" + AppContext.BaseDirectory);
        sb.AppendLine(".NET=" + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
        sb.AppendLine("SO=" + System.Runtime.InteropServices.RuntimeInformation.OSDescription + " " + System.Runtime.InteropServices.RuntimeInformation.OSArchitecture
            + " (proceso " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture + ")");
        sb.AppendLine();
        sb.AppendLine("[Excepcion]");
        sb.AppendLine("Tipo=" + ex.GetType().FullName);
        sb.AppendLine("Mensaje=" + ex.Message);
        sb.AppendLine("StackTrace=");
        sb.AppendLine(ex.StackTrace ?? "(sin stack trace)");
        for (Exception? ie = ex.InnerException; ie != null; ie = ie.InnerException)
        {
            sb.AppendLine();
            sb.AppendLine("[InnerException]");
            sb.AppendLine("Tipo=" + ie.GetType().FullName);
            sb.AppendLine("Mensaje=" + ie.Message);
            sb.AppendLine("StackTrace=");
            sb.AppendLine(ie.StackTrace ?? "(sin stack trace)");
        }
        sb.AppendLine();
        sb.AppendLine("[Estado]");
        var g = Juego; var c = Cfg;
        if (g == null) sb.AppendLine("Juego=(no creado todavia)");
        else
        {
            sb.AppendLine("Pasada=" + Pasadas);
            sb.AppendLine("Ronda=" + Seguro(() => g.M.W(0x40C23E).ToString()));                 // W(0x40C23E): ronda en curso
            sb.AppendLine("Modo=" + Seguro(() => { byte b = g.M.B(0x407139); return b + (b == 2 ? " (partida)" : b == 3 ? " (demo)" : ""); }));   // B(0x407139)
            sb.AppendLine("NivelInicial=" + g.NivelInicial);
        }
        if (c == null) sb.AppendLine("Configuracion=(no leida todavia)");
        else
        {
            sb.AppendLine("FourPlayers=" + c.FourPlayers);
            sb.AppendLine("FullScreen=" + c.FullScreen);
            sb.AppendLine("Fps=" + c.Fps);
            sb.AppendLine("PlayerReady=" + c.PlayerReady);
            sb.AppendLine("SHOWFPS=" + c.ShowFps);
            sb.AppendLine("SuperMode=" + c.SuperMode + " OriginalMode=" + c.OriginalMode + " PowerUpMode=" + c.PowerUpMode);
        }
        sb.AppendLine();
        sb.AppendLine("[" + Configuracion.Archivo + "]");
        sb.AppendLine(Seguro(() =>
        {
            string r = Path.Combine(AppContext.BaseDirectory, Configuracion.Archivo);
            return File.Exists(r) ? File.ReadAllText(r).TrimEnd() : "(no existe)";
        }));
        sb.AppendLine();
        sb.AppendLine("[Files]");
        sb.AppendLine(Seguro(() =>
        {
            string d = Arranque.Files;
            if (!Directory.Exists(d)) return "(no existe la carpeta Files)";
            var l = Directory.GetFiles(d, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .Select(f => Path.GetRelativePath(d, f) + "=" + new FileInfo(f).Length).ToList();
            return l.Count == 0 ? "(vacia)" : string.Join(Environment.NewLine, l);
        }));
        // sin rutas de usuario: la carpeta del perfil se reemplaza por %USERPROFILE% (la del ejecutable se conserva tal cual)
        string txt = sb.ToString(), exe = AppContext.BaseDirectory, marca = "\u0001EXE\u0001";
        string perfil = Seguro(() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (perfil.Length > 3 && Directory.Exists(perfil))
            txt = txt.Replace(exe, marca, StringComparison.OrdinalIgnoreCase).Replace(perfil, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase).Replace(marca, exe);
        return txt;
    }
}
