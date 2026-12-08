using System.Numerics;
using Raylib_cs;

namespace BubbleMemories.Port;

/// <summary>
/// Menu de OPCIONES (solo ventana). TAB lo abre y lo cierra en CUALQUIER pantalla; mientras esta abierto el juego queda congelado (Ventana no corre
/// pasadas, no lee entradas y no escribe en la RAM) y se sigue dibujando el ultimo cuadro con el menu encima. Arriba / abajo mueven, izquierda / derecha cambian el valor, ENTER entra / cambia / pide tecla,
/// ESCAPE vuelve al menu anterior (en el principal cierra el menu; ESCAPE ya no sale del juego, ver Ventana.Correr: SetExitKey).
/// Principal: CONTROLLERS (controllers.cfg, Controles.cs), SCREEN, AUDIO, EXTRA, GAME (Bubblememories.cfg). Cada cambio se guarda al instante
/// (Configuracion.Guardar / Controles.Guardar) y Ventana lo aplica al cerrar el menu (Cfg). FullScreen, MaxFPS (Fps), FourPlayers y WaitAMoment piden
/// reiniciar: el menu lo avisa con "RESTART TO APPLY". Texto: fuente pixel de la ROM (FuenteRom 0x1198D8, atlas + DrawTexturePro, vecino mas cercano) dibujada
/// con Raylib sobre la ventana, a un tamano proporcional a la escala del juego; fondo negro al 80 %, panel centrado en el area del juego.
/// Las etiquetas son las claves del cfg (POWER UP MODE = PowerUpMode, T / F se ven ON / OFF). No cambia el modo de pantalla.
/// </summary>
public sealed class Opciones
{
    public bool Abierto { get; private set; }
    /// <summary>Valores actuales (se releen del archivo al abrir); Ventana los aplica al cerrar.</summary>
    public Configuracion Cfg { get; private set; } = new Configuracion();
    /// <summary>Opciones de NET PLAY (se guardan en Netplay.cfg y se recuerdan entre partidas).</summary>
    public ConfiguracionNetplay NetCfg { get; private set; } = new ConfiguracionNetplay();
    readonly Configuracion inicial;                        // valores con que arranco la ventana: lo que pide reinicio se compara con esto

    sealed class Item
    {
        public string Etiq = "";
        public Func<string> Valor = () => "";
        public Action<int> Accion = _ => { };              // -1 izquierda, +1 derecha, 0 ENTER
        public bool SoloLectura;                            // solo visual: se muestra en tono tenue
    }
    sealed class Menu
    {
        public string Titulo = "";
        public Func<List<Item>> Items = () => new List<Item>();
        public Menu? Padre;
        public int Sel;
        public Func<bool>? Bloqueado;                      // true = no se puede salir de este menu (ESC / TAB) todavia
    }

    Menu actual = new Menu();
    Menu principal = new Menu();
    // captura de tecla / boton: jugador, casilla (Controles.Up.. o -1 = salto del mando, -2 = disparo del mando)
    bool capturando; int capJ, capSlot;
    // captura de texto (NET PLAY: IP)
    bool capturandoTexto; string textoBuf = ""; Action<string>? textoOk;
    string aviso = ""; int avisoT;

    // Net Play lobby (descubrimiento de salas / ready)
    NetLobby? lobby;
    bool inicioNetListo;
    // Configuracion de sala (host, parametros definidos para la sala; se guardan en Netplay.cfg)
    int netVidas = 3; bool netSuper, netOriginal, netPowerUp, netClassicMusic = false; byte netCreditos = 9; // 255 = infinito

    public sealed class NetInicio
    {
        public Netplay.Rol Rol; public string Ip = "127.0.0.1"; public int Puerto = 7000; public int Retardo = 2;
        public int Vidas = 3; public bool Super, Original, PowerUp, ClassicMusic = false; public byte Creditos = 9; public int Nivel = 1;
    }
    NetInicio? pedidoNetInicio;
    public NetInicio? TomarPedidoNetInicio() { var p = pedidoNetInicio; pedidoNetInicio = null; return p; }

    static readonly string[] Pantallas = { "NO", "ORIGINAL", "WIDESCREEN" };
    static readonly int[] FpsLista = { 60, 120, 144, 240 };

    public Opciones() { inicial = Configuracion.Leer(); principal = Armar(); actual = principal; }

    void CargarNetCfg()
    {
        NetCfg = ConfiguracionNetplay.Leer();
        netVidas = NetCfg.Lives; netSuper = NetCfg.SuperMode; netOriginal = NetCfg.OriginalMode; netPowerUp = NetCfg.PowerUpMode; netClassicMusic = NetCfg.ClassicMusic; netCreditos = NetCfg.Credits;
    }

    public void Abrir()
    {
        Cfg = Configuracion.Leer(); Controles.Cargar();
        CargarNetCfg();
        pideFin = false; inicioNetListo = false;
        CancelarLobby();
        actual = principal; principal.Sel = 0; capturando = false; capturandoTexto = false; aviso = ""; Abierto = true;
        while (Raylib.GetKeyPressed() != 0) { }            // vacia las teclas en cola (la que abrio el menu)
    }

    public void AbrirNetPlay()
    {
        Cfg = Configuracion.Leer(); Controles.Cargar();
        CargarNetCfg();
        pideFin = false; inicioNetListo = false;
        CancelarLobby();
        actual = principal;
        // entrar en submenu NET PLAY
        foreach (var it in principal.Items()) { if (it.Etiq == "NET PLAY") { it.Accion(0); break; } }
        actual.Sel = 0; capturando = false; capturandoTexto = false; aviso = ""; Abierto = true;
        while (Raylib.GetKeyPressed() != 0) { }
    }

    bool PideReinicio => Cfg.FullScreen != inicial.FullScreen || Cfg.Fps != inicial.Fps || Cfg.FourPlayers != inicial.FourPlayers || Cfg.WaitAMoment != inicial.WaitAMoment;

    // ---- construccion de menus
    Item Bool(string etiq, Func<bool> get, Action<bool> set, string clave) => new Item
    {
        Etiq = etiq, Valor = () => get() ? "ON" : "OFF",
        Accion = _ => { set(!get()); Configuracion.Guardar(clave, get() ? "T" : "F"); },
    };
    Item Entero(string etiq, Func<int> get, Action<int> set, int min, int max, int paso, string clave) => new Item
    {
        Etiq = etiq, Valor = () => get().ToString(),
        Accion = d => { if (d == 0) return; set(Math.Clamp(get() + d * paso, min, max)); Configuracion.Guardar(clave, get().ToString()); },
    };
    Item Ciclo<T>(string etiq, T[] vals, Func<T> get, Action<T> set, string clave, Func<T, string> txt) where T : notnull => new Item
    {
        Etiq = etiq, Valor = () => txt(get()),
        Accion = d =>
        {
            int i = Array.IndexOf(vals, get()); if (i < 0) i = 0;
            set(vals[((i + (d == 0 ? 1 : d)) % vals.Length + vals.Length) % vals.Length]);
            Configuracion.Guardar(clave, txt(get()));
        },
    };

    Menu Armar()
    {
        var m = new Menu { Titulo = "OPTIONS" };
        Menu Sub(string t, Func<List<Item>> items) => new Menu { Titulo = t, Padre = m, Items = items };
        Item Entrar(string etiq, Menu s) => new Item { Etiq = etiq, Accion = _ => { s.Sel = 0; actual = s; } };

        var ctrl = Sub("CONTROLLERS", () => { var l = new List<Item>(); for (int j = 0; j < (Cfg.FourPlayers ? 4 : 2); j++) l.Add(Jugador(j)); return l; });
        Menu filtros = null!;
        Item FiltroToggle(ScreenFilter f) => new Item
        {
            Etiq = ScreenFilters.Label(f).ToUpperInvariant(),
            Valor = () => (ScreenFilters.Parse(Cfg.Filters) & f) != 0 ? "ON" : "OFF",
            Accion = _ => { var set = ScreenFilters.Parse(Cfg.Filters); bool on = (set & f) == 0; Cfg.Filters = ScreenFilters.ToText(ScreenFilters.Set(set, f, on)); Configuracion.Guardar("Filters", Cfg.Filters); },
        };
        filtros = Sub("FILTERS", () => new List<Item>
        {
            new Item { Etiq = "SCALING", SoloLectura = true },
            FiltroToggle(ScreenFilter.Bilinear),
            FiltroToggle(ScreenFilter.SharpBilinear),
            FiltroToggle(ScreenFilter.Fsr),
            new Item { Etiq = "PIXEL ART", SoloLectura = true },
            FiltroToggle(ScreenFilter.Xbr),
            FiltroToggle(ScreenFilter.Scale3x),
            new Item { Etiq = "EFFECTS", SoloLectura = true },
            FiltroToggle(ScreenFilter.Vibrance),
            FiltroToggle(ScreenFilter.Scanlines),
            new Item { Etiq = "", SoloLectura = true },
            new Item { Etiq = "ONE FILTER PER GROUP", SoloLectura = true },
        });
        var pantalla = Sub("SCREEN", () => new List<Item>
        {
            Ciclo("FULLSCREEN", Pantallas, () => Cfg.FullScreen, v => Cfg.FullScreen = v, "FullScreen", v => v),
            Ciclo("MAX FPS", FpsLista, () => Cfg.Fps, v => Cfg.Fps = v, "Fps", v => v.ToString()),
            Bool("SHOWFPS", () => Cfg.ShowFps, v => Cfg.ShowFps = v, "SHOWFPS"),
            new Item { Etiq = "FILTERS", Valor = () => { int n = ScreenFilters.All.Count(f => (ScreenFilters.Parse(Cfg.Filters) & f) != 0); return n == 0 ? "OFF" : n + " ON"; }, Accion = _ => { filtros.Padre = actual; filtros.Sel = 0; actual = filtros; } },
        });
        var audio = Sub("AUDIO", () => new List<Item>
        {
            Entero("VOLUME", () => Cfg.SoundVolume, v => Cfg.SoundVolume = v, 0, 100, 5, "SoundVolume"),
        });
        var extra = Sub("EXTRA", () => new List<Item>
        {
            Bool("BLACK BACKGROUND", () => Cfg.BlackBackground, v => Cfg.BlackBackground = v, "BlackBackground"),
            Bool("WAIT A MOMENT", () => Cfg.WaitAMoment, v => Cfg.WaitAMoment = v, "WaitAMoment"),
        });
        var juego = Sub("GAME", () => new List<Item>
        {
            Entero("LIVES AT START", () => Cfg.LivesAtStart, v => Cfg.LivesAtStart = v, 1, 99, 1, "LivesAtStart"),
            Bool("SUPER MODE", () => Cfg.SuperMode, v => Cfg.SuperMode = v, "SuperMode"),
            Bool("ORIGINAL MODE", () => Cfg.OriginalMode, v => Cfg.OriginalMode = v, "OriginalMode"),
            Bool("POWER UP MODE", () => Cfg.PowerUpMode, v => Cfg.PowerUpMode = v, "PowerUpMode"),
            Bool("CLASSIC MUSIC", () => Cfg.ClassicMusic, v => Cfg.ClassicMusic = v, "ClassicMusic"),
            Bool("FOUR PLAYERS", () => Cfg.FourPlayers, v => Cfg.FourPlayers = v, "FourPlayers"),
            Bool("PLAYER READY", () => Cfg.PlayerReady, v => Cfg.PlayerReady = v, "PlayerReady"),
        });
        Menu net = null!;
        var netSettings = new Menu { Titulo = "SETTINGS", Items = () => MenuNetSettings() };
        net = Sub("NET PLAY", () => MenuNetPlay(netSettings));
        netSettings.Padre = net;
        // END GAME (solo con partida en curso, EnPartida): confirmacion YES / NO (abre en NO); en Net Play funciona como Disconnect
        var fin = Sub("END GAME?", () => new List<Item>
        {
            new Item { Etiq = "YES", Accion = d => { if (d == 0) { if (NetSesionActiva()) pideDesconexionNet = true; else pideFin = true; Abierto = false; } } },
            new Item { Etiq = "NO", Accion = d => { if (d == 0) actual = m; } },
        });
        var salir = Sub("QUIT?", () => new List<Item>
        {
            new Item { Etiq = "YES", Accion = d => { if (d == 0) { SalirDelJuego = true; Abierto = false; } } },
            new Item { Etiq = "NO", Accion = d => { if (d == 0) actual = m; } },
        });
        m.Items = () =>
        {
            var l = new List<Item> { Entrar("CONTROLLERS", ctrl), Entrar("SCREEN", pantalla), Entrar("AUDIO", audio), Entrar("EXTRA", extra), Entrar("GAME", juego), Entrar("NET PLAY", net) };
            if (EnPartida()) l.Add(new Item { Etiq = "END GAME", Accion = d => { if (d == 0) { fin.Sel = 1; actual = fin; } } });
            if (PideReinicio) l.Add(new Item { Etiq = "RESTART NOW", Accion = d => { if (d == 0) Reiniciar(); } });   // solo con cambios que piden reinicio
            l.Add(new Item { Etiq = "QUIT", Accion = d => { if (d == 0) { salir.Sel = 1; actual = salir; } } });
            return l;
        };
        return m;
    }

    /// <summary>Lo pone Ventana: true = hay partida en curso (Game.EnPartida); solo entonces el menu principal muestra END GAME.</summary>
    public Func<bool> EnPartida = () => false;
    /// <summary>Lo pone Ventana: true = hay una sesion de netplay online activa (permite desconectar desde NET PLAY).</summary>
    public Func<bool> NetSesionActiva = () => false;
    bool pideFin;
    /// <summary>true una vez tras confirmar YES en END GAME (el menu ya se cerro): Ventana termina la partida.</summary>
    public bool TomarPedidoFin() { bool r = pideFin; pideFin = false; return r; }
    bool pideDesconexionNet;
    /// <summary>true una vez si el usuario pidio desconectar la sesion online (Ventana debe notificar y resetear).</summary>
    public bool TomarPedidoDesconexionNet() { bool r = pideDesconexionNet; pideDesconexionNet = false; return r; }

    /// <summary>true = se lanzo el nuevo proceso: Ventana sale del bucle y cierra Raylib / audio de forma normal.</summary>
    public bool SalirPorReinicio { get; private set; }
    /// <summary>true = el usuario confirmo QUIT: Ventana sale del bucle y cierra el juego.</summary>
    public bool SalirDelJuego { get; private set; }

    // RESTART NOW: lanza de nuevo el mismo exe con los mismos argumentos; si falla, aviso y el juego sigue.
    void Reiniciar(string[]? extra = null)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) { Avisar("RESTART FAILED"); return; }
            var args = Environment.GetCommandLineArgs();
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory };
            // ejecutado con "dotnet Port.dll": el host es dotnet y el primer argumento (la dll) se conserva
            int desde = string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            // base: args originales, pero sin argumentos de netplay previos (para no acumular)
            var baseArgs = new List<string>();
            for (int i = desde; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--net-host" || a == "--net-join" || a == "--net-delay" || a == "--level") { if (i + 1 < args.Length) i++; continue; }
                if (a == "--net-autostart") continue;
                baseArgs.Add(a);
            }
            foreach (var a in baseArgs) psi.ArgumentList.Add(a);
            if (extra != null) foreach (var a in extra) psi.ArgumentList.Add(a);
            if (System.Diagnostics.Process.Start(psi) == null) { Avisar("RESTART FAILED"); return; }
            SalirPorReinicio = true; Abierto = false;
        }
        catch (Exception) { Avisar("RESTART FAILED"); }
    }

    // CONTROLLERS: una fila por jugador que abre su menu (dispositivo + teclas; con joystick solo salto y disparo)
    Item Jugador(int j)
    {
        var sub = new Menu { Titulo = "PLAYER " + (j + 1), Padre = actual };
        // con joystick no se sale hasta tener salto y disparo asignados
        sub.Bloqueado = () => Controles.J[j].Joystick && (Controles.J[j].JoyJump == GamepadButton.Unknown || Controles.J[j].JoyShoot == GamepadButton.Unknown);
        sub.Items = () =>
        {
            var p = Controles.J[j];
            var l = new List<Item>
            {
                new Item
                {
                    Etiq = "CONTROLLER", Valor = () => p.Joystick ? "JOYSTICK" : "KEYBOARD",
                    Accion = _ => { p.Joystick = !p.Joystick; if (p.Joystick) Controles.AsignarPad(j); Controles.Guardar(); },
                },
            };
            if (!p.Joystick)
                for (int s = 0; s < Controles.NTeclas; s++)
                {
                    int slot = s;
                    l.Add(new Item
                    {
                        Etiq = EtiqSlot(s),
                        Valor = () => capturando && capJ == j && capSlot == slot ? "PRESS A KEY" : Controles.Nombre(p.Teclas[slot]),
                        Accion = d => { if (d == 0) Capturar(j, slot); },
                    });
                }
            else
            {
                // lista de mandos conectados con su indice: ENTER elige cual usa este jugador (* = el elegido)
                int real = Controles.PadReal(j);
                if (!Raylib.IsGamepadAvailable(real))
                    l.Add(new Item { Etiq = "* JOY " + real, Valor = () => (p.PadNombre.Length > 0 ? p.PadNombre.ToUpperInvariant() + " " : "") + "(OFF)" });
                int n = 0;
                for (int i = 0; i < Controles.MaxPads; i++)
                {
                    if (!Raylib.IsGamepadAvailable(i)) continue;
                    n++; int pad = i;
                    l.Add(new Item
                    {
                        Etiq = (pad == real ? "* " : "  ") + "JOY " + pad, Valor = () => Controles.NombrePad(pad).ToUpperInvariant(),
                        Accion = d => { if (d == 0) ElegirPad(j, pad); },
                    });
                }
                if (n == 0) l.Add(new Item { Etiq = "  NO JOYSTICK FOUND" });
                l.Add(new Item
                {
                    Etiq = "SHOOT", Valor = () => capturando && capJ == j && capSlot == -1 ? "PRESS BUTTON" : Controles.NombreBoton(p.JoyJump),
                    Accion = d => { if (d == 0) Capturar(j, -1); },
                });
                l.Add(new Item
                {
                    Etiq = "JUMP", Valor = () => capturando && capJ == j && capSlot == -2 ? "PRESS BUTTON" : Controles.NombreBoton(p.JoyShoot),
                    Accion = d => { if (d == 0) Capturar(j, -2); },
                });
            }
            return l;
        };
        return new Item { Etiq = "PLAYER " + (j + 1), Valor = () => Controles.Descripcion(j), Accion = _ => { sub.Padre = actual; sub.Sel = 0; actual = sub; } };
    }

    // texto mostrado de cada tecla (los textos JUMP / SHOOT van cruzados a pedido del usuario; la accion de cada casilla no cambia)
    static string EtiqSlot(int s) => s == Controles.Jump ? "SHOOT" : s == Controles.Shoot ? "JUMP" : Controles.NombreSlot[s].ToUpperInvariant();

    void ElegirPad(int j, int pad)
    {
        int otro = Controles.UsadaPorPad(pad, j);
        if (otro >= 0) { Avisar("JOYSTICK USED BY P" + (otro + 1)); return; }
        var p = Controles.J[j];
        p.Pad = pad; p.PadNombre = Controles.NombrePad(pad); Controles.Guardar();
    }

    void Capturar(int j, int slot)
    {
        capturando = true; capJ = j; capSlot = slot; aviso = "";
        while (Raylib.GetKeyPressed() != 0) { }            // la tecla que confirmo (ENTER) no cuenta
    }

    void CapturarTexto(string actual, Action<string> ok)
    {
        capturandoTexto = true; textoBuf = actual ?? ""; textoOk = ok; aviso = "";
        while (Raylib.GetKeyPressed() != 0) { }
    }

    void IniciarNetplay()
    {
        if (lobby == null) return;
        var tipo = lobby.Tipo; string hostIp = lobby.HostIp; int puerto = lobby.PuertoJuego, retardo = lobby.Retardo;
        int vidas = lobby.Vidas; bool sup = lobby.Super, orig = lobby.Original, pw = lobby.PowerUp; bool cm = lobby.ClassicMusic; byte cred = lobby.Creditos;
        CancelarLobby();
        pedidoNetInicio = new NetInicio
        {
            Rol = tipo == NetLobby.Modo.Host ? Netplay.Rol.Host : Netplay.Rol.Cliente,
            Ip = hostIp, Puerto = puerto, Retardo = retardo,
            Vidas = vidas, Super = sup, Original = orig, PowerUp = pw, ClassicMusic = cm, Creditos = cred, Nivel = 1
        };
        Abierto = false;
    }

    void CancelarLobby() { lobby?.Dispose(); lobby = null; inicioNetListo = false; }

    static string TxtCred(byte c) => c == 255 ? "INFINITE" : c.ToString();

    List<Item> MenuNetSettings() => new()
    {
        new Item { Etiq = "PORT", Valor = () => NetCfg.Port.ToString(), Accion = d => { if (d == 0) return; NetCfg.Port = Math.Clamp(NetCfg.Port + d, 1, 65535); ConfiguracionNetplay.Guardar("Port", NetCfg.Port.ToString()); } },
        new Item { Etiq = "INPUT DELAY", Valor = () => NetCfg.Delay.ToString(), Accion = d => { if (d == 0) return; NetCfg.Delay = Math.Clamp(NetCfg.Delay + d, 0, 4); ConfiguracionNetplay.Guardar("Delay", NetCfg.Delay.ToString()); } },
        new Item { Etiq = "LIVES AT START", Valor = () => netVidas.ToString(), Accion = d => { if (d == 0) return; netVidas = Math.Clamp(netVidas + d, 1, 9); NetCfg.Lives = netVidas; ConfiguracionNetplay.Guardar("LivesAtStart", netVidas.ToString()); } },
        new Item { Etiq = "SUPER MODE", Valor = () => netSuper ? "ON" : "OFF", Accion = d => { netSuper = !netSuper; NetCfg.SuperMode = netSuper; ConfiguracionNetplay.Guardar("SuperMode", netSuper ? "T" : "F"); } },
        new Item { Etiq = "ORIGINAL MODE", Valor = () => netOriginal ? "ON" : "OFF", Accion = d => { netOriginal = !netOriginal; NetCfg.OriginalMode = netOriginal; ConfiguracionNetplay.Guardar("OriginalMode", netOriginal ? "T" : "F"); } },
        new Item { Etiq = "POWER UP MODE", Valor = () => netPowerUp ? "ON" : "OFF", Accion = d => { netPowerUp = !netPowerUp; NetCfg.PowerUpMode = netPowerUp; ConfiguracionNetplay.Guardar("PowerUpMode", netPowerUp ? "T" : "F"); } },
        new Item { Etiq = "CLASSIC MUSIC", Valor = () => netClassicMusic ? "ON" : "OFF", Accion = d => { netClassicMusic = !netClassicMusic; NetCfg.ClassicMusic = netClassicMusic; ConfiguracionNetplay.Guardar("ClassicMusic", netClassicMusic ? "T" : "F"); } },
        new Item { Etiq = "CREDITS", Valor = () => TxtCred(netCreditos), Accion = d => { if (d == 0) d = 1; int v = netCreditos == 255 ? 10 : netCreditos; v = Math.Clamp(v + d, 1, 10); netCreditos = v == 10 ? (byte)255 : (byte)v; NetCfg.Credits = netCreditos; ConfiguracionNetplay.Guardar("Credits", ConfiguracionNetplay.CreditsTexto(netCreditos)); } },
        new Item { Etiq = "INFO", Valor = () => "2P: HOST=P1 JOIN=P2", SoloLectura = true },
    };

    List<Item> MenuNetPlay(Menu settings)
    {
        var l = new List<Item>();
        if (lobby == null || lobby.Estado == NetLobby.Fase.Inactivo || lobby.Estado == NetLobby.Fase.Error)
        {
            if (NetSesionActiva())
            {
                l.Add(new Item { Etiq = "STATUS", Valor = () => "ONLINE SESSION", SoloLectura = true });
                l.Add(new Item { Etiq = "DISCONNECT", Accion = d => { if (d == 0) { pideDesconexionNet = true; Abierto = false; } } });
                return l;
            }
            if (lobby != null && lobby.Estado == NetLobby.Fase.Error)
            l.Add(new Item { Etiq = "STATUS", Valor = () => lobby.Mensaje, SoloLectura = true });
            l.Add(new Item { Etiq = "CREATE ROOM", Accion = d => { if (d == 0) { lobby?.Dispose(); lobby = new NetLobby(); lobby.IniciarHost(NetCfg.Port, NetCfg.Delay, netVidas, netSuper, netOriginal, netPowerUp, netCreditos, netClassicMusic); actual.Sel = 0; } } });
            l.Add(new Item { Etiq = "JOIN ROOM", Accion = d => { if (d == 0) { lobby?.Dispose(); lobby = new NetLobby(); lobby.IniciarBusqueda(NetCfg.Delay); actual.Sel = 0; } } });
            l.Add(new Item { Etiq = "SETTINGS", Accion = d => { if (d == 0) { settings.Sel = 0; settings.Padre = actual; actual = settings; } } });
            if (lobby != null && lobby.Estado == NetLobby.Fase.Error)
                l.Add(new Item { Etiq = "CLEAR", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
            return l;
        }

        if (lobby.Tipo == NetLobby.Modo.Host && lobby.Estado == NetLobby.Fase.Esperando)
        {
            l.Add(new Item { Etiq = "STATUS", Valor = () => "WAITING FOR PLAYER", SoloLectura = true });
            l.Add(new Item { Etiq = "YOUR IP", Valor = NetLobby.IpLocal, SoloLectura = true });
            l.Add(new Item { Etiq = "PORT", Valor = () => lobby.PuertoJuego.ToString(), SoloLectura = true });
            l.Add(new Item { Etiq = "DELAY", Valor = () => lobby.Retardo.ToString(), SoloLectura = true });
            l.Add(new Item { Etiq = "LIVES AT START", Valor = () => lobby.Vidas.ToString(), SoloLectura = true });
            l.Add(new Item { Etiq = "SUPER MODE", Valor = () => lobby.Super ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "ORIGINAL MODE", Valor = () => lobby.Original ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "POWER UP MODE", Valor = () => lobby.PowerUp ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "CLASSIC MUSIC", Valor = () => lobby.ClassicMusic ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "CREDITS", Valor = () => TxtCred(lobby.Creditos), SoloLectura = true });
            l.Add(new Item { Etiq = "CANCEL", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
            return l;
        }

        if (lobby.Tipo == NetLobby.Modo.Buscar)
        {
            if (lobby.Estado == NetLobby.Fase.Buscando)
            {
                l.Add(new Item { Etiq = "STATUS", Valor = () => lobby.Mensaje.Length > 0 ? lobby.Mensaje : "SEARCHING...", SoloLectura = true });
                var salas = lobby.Salas;
                if (salas.Count == 0) l.Add(new Item { Etiq = "(NO ROOMS FOUND)", SoloLectura = true });
                foreach (var s in salas)
                {
                    var sala = s;
                    l.Add(new Item { Etiq = "ROOM " + sala.Texto, Accion = d => { if (d == 0) { lobby.Unirse(sala); actual.Sel = 0; } } });
                }
                l.Add(new Item { Etiq = "CANCEL", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
                return l;
            }
            if (lobby.Estado == NetLobby.Fase.Conectando)
            {
                l.Add(new Item { Etiq = "STATUS", Valor = () => lobby.Mensaje, SoloLectura = true });
                l.Add(new Item { Etiq = "CANCEL", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
                return l;
            }
        }

        if (lobby.Estado == NetLobby.Fase.Emparejado || lobby.Estado == NetLobby.Fase.Listo)
        {
            l.Add(new Item { Etiq = "STATUS", Valor = () => lobby.Estado == NetLobby.Fase.Listo ? "BOTH READY" : "ROOM READY", SoloLectura = true });
            l.Add(new Item { Etiq = "PLAYER", Valor = () => lobby.Tipo == NetLobby.Modo.Host ? "P1 (HOST)" : "P2 (JOIN)", SoloLectura = true });
            l.Add(new Item { Etiq = "LIVES AT START", Valor = () => lobby.Vidas.ToString(), SoloLectura = true });
            l.Add(new Item { Etiq = "SUPER MODE", Valor = () => lobby.Super ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "ORIGINAL MODE", Valor = () => lobby.Original ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "POWER UP MODE", Valor = () => lobby.PowerUp ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "CLASSIC MUSIC", Valor = () => lobby.ClassicMusic ? "ON" : "OFF", SoloLectura = true });
            l.Add(new Item { Etiq = "CREDITS", Valor = () => TxtCred(lobby.Creditos), SoloLectura = true });
            l.Add(new Item { Etiq = "YOU READY", Valor = () => lobby.YoListo ? "YES" : "NO", Accion = d => { if (d == 0) lobby.MarcarListo(!lobby.YoListo); } });
            l.Add(new Item { Etiq = "PARTNER READY", Valor = () => lobby.OtroListo ? "YES" : "NO", SoloLectura = true });
            if (lobby.Estado == NetLobby.Fase.Listo) l.Add(new Item { Etiq = "STARTING", Valor = () => "STORY MODE...", SoloLectura = true });
            l.Add(new Item { Etiq = "CANCEL", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
            return l;
        }

        l.Add(new Item { Etiq = "STATUS", Valor = () => lobby.Mensaje.Length > 0 ? lobby.Mensaje : lobby.Estado.ToString().ToUpperInvariant(), SoloLectura = true });
        l.Add(new Item { Etiq = "CANCEL", Accion = d => { if (d == 0) { CancelarLobby(); actual.Sel = 0; } } });
        return l;
    }

    void Avisar(string t) { aviso = t; avisoT = 150; }

    // ---- entrada (una vez por cuadro dibujado)
    static bool Pulso(KeyboardKey k) => Raylib.IsKeyPressed(k) || Raylib.IsKeyPressedRepeat(k);

    public void Actualizar()
    {
        if (avisoT > 0 && --avisoT == 0) aviso = "";
        // lobby listo: ambos confirmaron -> iniciar partida en linea (sin reiniciar el proceso)
        if (lobby != null && lobby.Estado == NetLobby.Fase.Listo && !inicioNetListo)
        {
            inicioNetListo = true;
            IniciarNetplay();
            return;
        }
        if (capturandoTexto) { CapturandoTexto(); return; }
        if (capturando) { Capturando(); return; }
        if ((Raylib.IsKeyPressed(KeyboardKey.Tab) || Raylib.IsKeyPressed(KeyboardKey.Escape)) && actual.Bloqueado?.Invoke() == true) { Avisar("SET JUMP AND SHOOT"); return; }
        if (Raylib.IsKeyPressed(KeyboardKey.Tab)) { CancelarLobby(); Abierto = false; return; }   // TAB cierra desde cualquier submenu
        if (Raylib.IsKeyPressed(KeyboardKey.Escape))
        {
            if (actual.Padre == null) { CancelarLobby(); Abierto = false; return; }
            // si estamos en NET PLAY con lobby activo, cancelar lobby en vez de solo volver
            if (actual.Titulo == "NET PLAY" && lobby != null) { CancelarLobby(); return; }
            actual = actual.Padre; return;
        }
        var items = actual.Items();
        if (items.Count == 0) return;
        if (actual.Sel >= items.Count) actual.Sel = items.Count - 1;
        if (Pulso(KeyboardKey.Up)) actual.Sel = (actual.Sel + items.Count - 1) % items.Count;
        if (Pulso(KeyboardKey.Down)) actual.Sel = (actual.Sel + 1) % items.Count;
        if (Pulso(KeyboardKey.Left)) items[actual.Sel].Accion(-1);
        if (Pulso(KeyboardKey.Right)) items[actual.Sel].Accion(1);
        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter)) items[actual.Sel].Accion(0);
    }

    void CapturandoTexto()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.Escape)) { capturandoTexto = false; textoOk = null; return; }
        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter))
        {
            string v = textoBuf.Trim();
            if (v.Length == 0) { capturandoTexto = false; textoOk = null; return; }
            textoOk?.Invoke(v);
            capturandoTexto = false; textoOk = null; return;
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Backspace) && textoBuf.Length > 0) textoBuf = textoBuf[..^1];
        for (int c; (c = Raylib.GetCharPressed()) != 0; )
        {
            if (textoBuf.Length >= 64) break;
            if (c >= 32 && c <= 126) textoBuf += (char)c;
        }
    }

    void Capturando()
    {
        var p = Controles.J[capJ];
        if (Raylib.IsKeyPressed(KeyboardKey.Escape)) { capturando = false; return; }
        if (capSlot < 0)
        {
            // boton del mando del jugador (mando capJ): salto / disparo; distinto entre si y no reservado (Select / Start)
            foreach (GamepadButton b in Enum.GetValues<GamepadButton>())
            {
                int pad = Controles.PadReal(capJ);
                if (!Raylib.IsGamepadAvailable(pad) || !Raylib.IsGamepadButtonPressed(pad, b)) continue;
                if (Controles.BotonReservado(b)) { Avisar("BUTTON RESERVED"); return; }
                // si el boton ya tenia la otra accion del mismo jugador, esa se borra (queda NONE) y el boton pasa a la accion nueva
                if (capSlot == -1) { if (p.JoyShoot == b) p.JoyShoot = GamepadButton.Unknown; p.JoyJump = b; }
                else { if (p.JoyJump == b) p.JoyJump = GamepadButton.Unknown; p.JoyShoot = b; }
                Controles.Guardar(); capturando = false; return;
            }
            return;
        }
        for (KeyboardKey k; (k = (KeyboardKey)Raylib.GetKeyPressed()) != KeyboardKey.Null;)
        {
            if (k == KeyboardKey.Delete || k == KeyboardKey.Backspace)
            {
                if (capSlot > Controles.Down) { Avisar("KEY REQUIRED"); return; }   // arriba / abajo pueden quedar sin tecla
                p.Teclas[capSlot] = KeyboardKey.Null; Controles.Guardar(); capturando = false; return;
            }
            if (Controles.Reservada(k)) { Avisar("KEY RESERVED"); return; }
            int otro = Controles.UsadaPor(k, capJ, capSlot);
            if (otro >= 0) { Avisar("KEY USED BY P" + (otro + 1)); return; }
            p.Teclas[capSlot] = k; Controles.Guardar(); capturando = false; return;
        }
    }

    // ---- dibujo (Raylib sobre la ventana, despues del cuadro del juego; no toca Video.Pantalla ni la RAM)
    /// <summary>Fuente del menu: la de la ROM (8 x 8, 0x1198D8 + 32 c, la del texto "HIGH SCORE" / PrintText 0x6186), no TTF. Pen 2 = letra (blanco), pen 7 = sombra (negro).</summary>
    const uint FuenteRom = 0x1198D8;
    const bool ConSombra = true;                           // false = solo letras blancas (pen 7 transparente)
    const int PanelAncho = 272, Paso = 13;                 // en pixeles de juego (320 x 224)
    static readonly Color Blanco = new Color((byte)255, (byte)255, (byte)255, (byte)255), Amarillo = new Color((byte)255, (byte)255, (byte)0, (byte)255),
        Celeste = new Color((byte)0x80, (byte)0xE0, (byte)255, (byte)255), Gris = new Color((byte)0xA0, (byte)0xA0, (byte)0xA0, (byte)255),
        Naranja = new Color((byte)255, (byte)0x80, (byte)0x20, (byte)255), Rojo = new Color((byte)255, (byte)0x40, (byte)0x40, (byte)255),
        Verde = new Color((byte)0x60, (byte)0xFF, (byte)0x70, (byte)255), Tenue = new Color((byte)0x88, (byte)0x90, (byte)0xA0, (byte)255);

    static Texture2D atlas; static bool atlasListo;

    /// <summary>Atlas 95 x 1 glifos (ASCII 32..126, 8 x 8 cada uno) de la fuente de la ROM: letra blanca, sombra negra, resto transparente. Se arma una vez, solo lee la RAM emulada.</summary>
    static void Atlas(Mem m)
    {
        if (atlasListo) return;
        const int N = 95;
        var px = new Color[N * 64];
        var vacio = new Color((byte)0, (byte)0, (byte)0, (byte)0);
        var sombra = ConSombra ? new Color((byte)0, (byte)0, (byte)0, (byte)255) : vacio;
        for (int c = 0; c < N; c++)
        {
            uint g = FuenteRom + (uint)((32 + c) << 5);
            for (int y = 0; y < 8; y++)
            {
                uint fila = m.L(g + 4u * (uint)y);
                for (int x = 0; x < 8; x++)
                {
                    int pen = (int)(fila >> (4 * x)) & 15;
                    px[y * N * 8 + c * 8 + x] = pen == 0 ? vacio : pen == 7 ? sombra : Blanco;
                }
            }
        }
        Image img = Raylib.GenImageColor(N * 8, 8, Color.Black);
        atlas = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        Raylib.UpdateTexture(atlas, px);
        Raylib.SetTextureFilter(atlas, TextureFilter.Point);   // vecino mas cercano, sin suavizado
        atlasListo = true;
    }

    /// <summary>Descarga el atlas (antes de cerrar la ventana).</summary>
    public static void Liberar()
    {
        if (atlasListo) Raylib.UnloadTexture(atlas);
        atlasListo = false;
    }

    static float Ancho(string t, int s) => t.Length * 8 * s;
    static void Texto(string t, float x, float y, int s, Color c)
    {
        float px = MathF.Round(x), py = MathF.Round(y);
        for (int i = 0; i < t.Length; i++)
        {
            int idx = t[i] - 32;
            if (idx <= 0 || idx >= 95) continue;           // espacio o fuera de ASCII 32..126: nada
            Raylib.DrawTexturePro(atlas, new Rectangle(idx * 8, 0, 8, 8), new Rectangle(px + i * 8 * s, py, 8 * s, 8 * s), Vector2.Zero, 0, c);
        }
    }

    static string Recortar(string v, float max, int s)
    {
        if (Ancho(v, s) <= max) return v;
        while (v.Length > 0 && Ancho(v + "..", s) > max) v = v[..^1];
        return v + "..";
    }

    /// <summary>Dibuja el menu centrado en area (rectangulo del juego en la ventana, en pixeles de pantalla).</summary>
    public void Dibujar(Rectangle area, Mem m)
    {
        var items = actual.Items();
        if (actual.Sel >= items.Count) actual.Sel = items.Count - 1;
        float k = area.Height / Video.Alto;
        int s = Math.Max(1, (int)MathF.Round(k));          // escala entera del glifo 8 x 8 (vecino mas cercano)
        Atlas(m);
        int filas = items.Count + 5;                       // titulo, hueco, items, hueco, aviso, ayuda
        float ancho = PanelAncho * k, alto = (filas * Paso + 12) * k, paso = Paso * k, margen = 8 * k;
        float x0 = area.X + (area.Width - ancho) / 2, y0 = area.Y + (area.Height - alto) / 2;
        // sombra suave + fondo negro con opacidad 80 % con bordes redondeados + marco fino
        var rp = new Rectangle(MathF.Round(x0), MathF.Round(y0), MathF.Ceiling(ancho), MathF.Ceiling(alto));
        float rad = 0.07f, fino = MathF.Max(1f, MathF.Round(k * 0.6f));
        for (int sh = 3; sh >= 1; sh--)
        {
            float d = sh * k * 1.2f;
            Raylib.DrawRectangleRounded(new Rectangle(rp.X + d, rp.Y + d, rp.Width, rp.Height), rad, 8, new Color((byte)0, (byte)0, (byte)0, (byte)38));
        }
        Raylib.DrawRectangleRounded(rp, rad, 8, new Color((byte)0, (byte)0, (byte)0, (byte)204));
        Raylib.DrawRectangleRoundedLinesEx(rp, rad, 8, fino, new Color((byte)0x80, (byte)0xE0, (byte)255, (byte)150));
        float tx = x0 + margen, ty = y0 + 6 * k, util = ancho - 2 * margen, dy = (paso - 8 * s) / 2 - k;
        Texto(actual.Titulo, x0 + (ancho - Ancho(actual.Titulo, s)) / 2, ty + dy, s, Celeste);
        // separador bajo el titulo
        float sepY = MathF.Round(ty + paso * 1.05f);
        Raylib.DrawRectangle((int)(x0 + margen), (int)sepY, (int)util, (int)fino, new Color((byte)0x80, (byte)0xE0, (byte)255, (byte)120));
        ty += 2 * paso;
        for (int i = 0; i < items.Count; i++, ty += paso)
        {
            bool sel = i == actual.Sel;
            if (sel)
            {
                // barra de seleccion con acento a la izquierda
                var rb = new Rectangle(MathF.Round(x0 + margen * 0.5f), MathF.Round(ty - k), MathF.Round(ancho - margen), MathF.Round(paso));
                Raylib.DrawRectangleRounded(rb, 0.3f, 6, new Color((byte)0x30, (byte)0x58, (byte)0xA0, (byte)170));
                Raylib.DrawRectangle((int)rb.X, (int)(rb.Y + k), (int)MathF.Max(2, MathF.Round(k * 1.2f)), (int)(rb.Height - 2 * k), Amarillo);
            }
            bool ro = items[i].SoloLectura;
            string izq = (sel ? "> " : "  ") + items[i].Etiq;
            Texto(izq, tx, ty + dy, s, ro ? Tenue : (sel ? Amarillo : Blanco));
            string v = items[i].Valor();
            if (v.Length == 0) continue;
            v = Recortar(v, util - Ancho(izq, s) - 8 * s, s);
            var cv = ro ? Tenue : (v == "ON" ? Verde : v == "OFF" ? Gris : sel ? Blanco : Celeste);
            Texto(v, tx + util - Ancho(v, s), ty + dy, s, cv);
        }
        ty += paso;
        if (aviso.Length > 0) Texto(aviso, tx, ty + dy, s, Rojo);
        else if (PideReinicio) Texto("RESTART TO APPLY", tx, ty + dy, s, Naranja);
        ty += paso;
        Raylib.DrawRectangle((int)(x0 + margen), (int)MathF.Round(ty - paso * 0.1f), (int)util, (int)fino, new Color((byte)0x80, (byte)0x80, (byte)0x80, (byte)90));
        string ayuda = capturandoTexto ? "TYPE  ENTER OK  ESC CANCEL" : capturando ? "PRESS KEY  ESC CANCEL" : actual.Padre == null ? "ESC/TAB CLOSE  ENTER SELECT" : "ESC BACK TAB CLOSE L/R CHANGE";
        Texto(ayuda, tx, ty + dy, s, Tenue);
    }

    /// <summary>Dibuja un panel de overlay con el mismo estilo del menu (para estados de netplay).</summary>
    public void DibujarPanel(Rectangle area, Mem m, string titulo, string[] etiquetas, int sel, string ayuda, string avisoLinea = "")
    {
        if (etiquetas == null || etiquetas.Length == 0) etiquetas = new[] { "" };
        if (sel < 0) sel = 0; if (sel >= etiquetas.Length) sel = etiquetas.Length - 1;
        float k = area.Height / Video.Alto;
        int s = Math.Max(1, (int)MathF.Round(k));
        Atlas(m);
        int filas = etiquetas.Length + 5;
        float ancho = PanelAncho * k, alto = (filas * Paso + 12) * k, paso = Paso * k, margen = 8 * k;
        float x0 = area.X + (area.Width - ancho) / 2, y0 = area.Y + (area.Height - alto) / 2;
        var rp = new Rectangle(MathF.Round(x0), MathF.Round(y0), MathF.Ceiling(ancho), MathF.Ceiling(alto));
        float rad = 0.07f, fino = MathF.Max(1f, MathF.Round(k * 0.6f));
        for (int sh = 3; sh >= 1; sh--)
        {
            float d = sh * k * 1.2f;
            Raylib.DrawRectangleRounded(new Rectangle(rp.X + d, rp.Y + d, rp.Width, rp.Height), rad, 8, new Color((byte)0, (byte)0, (byte)0, (byte)38));
        }
        Raylib.DrawRectangleRounded(rp, rad, 8, new Color((byte)0, (byte)0, (byte)0, (byte)204));
        Raylib.DrawRectangleRoundedLinesEx(rp, rad, 8, fino, new Color((byte)0x80, (byte)0xE0, (byte)255, (byte)150));
        float tx = x0 + margen, ty = y0 + 6 * k, util = ancho - 2 * margen, dy = (paso - 8 * s) / 2 - k;
        Texto(titulo, x0 + (ancho - Ancho(titulo, s)) / 2, ty + dy, s, Celeste);
        float sepY = MathF.Round(ty + paso * 1.05f);
        Raylib.DrawRectangle((int)(x0 + margen), (int)sepY, (int)util, (int)fino, new Color((byte)0x80, (byte)0xE0, (byte)255, (byte)120));
        ty += 2 * paso;
        for (int i = 0; i < etiquetas.Length; i++, ty += paso)
        {
            bool esSel = i == sel;
            if (esSel)
            {
                var rb = new Rectangle(MathF.Round(x0 + margen * 0.5f), MathF.Round(ty - k), MathF.Round(ancho - margen), MathF.Round(paso));
                Raylib.DrawRectangleRounded(rb, 0.3f, 6, new Color((byte)0x30, (byte)0x58, (byte)0xA0, (byte)170));
                Raylib.DrawRectangle((int)rb.X, (int)(rb.Y + k), (int)MathF.Max(2, MathF.Round(k * 1.2f)), (int)(rb.Height - 2 * k), Amarillo);
            }
            string izq = (esSel ? "> " : "  ") + (etiquetas[i] ?? "");
            Texto(izq, tx, ty + dy, s, esSel ? Amarillo : Blanco);
        }
        ty += paso;
        if (!string.IsNullOrEmpty(avisoLinea)) Texto(avisoLinea, tx, ty + dy, s, Rojo);
        ty += paso;
        Raylib.DrawRectangle((int)(x0 + margen), (int)MathF.Round(ty - paso * 0.1f), (int)util, (int)fino, new Color((byte)0x80, (byte)0x80, (byte)0x80, (byte)90));
        Texto(ayuda, tx, ty + dy, s, Tenue);
    }
}
