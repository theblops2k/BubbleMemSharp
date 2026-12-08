using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;

namespace BubbleMemories.Port;

/// <summary>Ventana del port (Raylib): corre el juego a 60 pasadas por segundo y muestra la pantalla de Video ampliada.</summary>
public static class Ventana
{
    /// <summary>frames = 0: hasta cerrar la ventana; otro valor: se cierra sola tras esa cantidad de frames (para pruebas).</summary>
    /// <summary>trasFrame (solo prueba, p. ej. --forzaritem): se llama tras cada g.Frame(); null = sin cambios.</summary>
    /// <summary>fondoNegro (BlackBackground=T de Bubblememories.cfg): no dibuja la capa 0 mientras tenga el fondo de la ronda.</summary>
    public static void Correr(Game g, int escala = 3, int frames = 0, Action<Game>? trasFrame = null, bool fondoNegro = false, byte[]? sprites = null, int volumenEfectos = 100, int volumenMusica = 100, DatosJuego? datos = null, string fullScreen = "NO", int fps = 60, bool showFps = false, Netplay.Rol netRol = Netplay.Rol.Ninguno, string netIp = "127.0.0.1", int netPuerto = 7000, int netDelay = 2, bool netAuto = false)
    {
        // fullScreen (FullScreen de Bubblememories.cfg): NO = ventana escala x Video.Ancho/Alto; ORIGINAL = pantalla completa con barras negras
        // y relacion de aspecto original (escala proporcional); WIDESCREEN = igual que ORIGINAL, pero en los niveles las barras laterales se
        // llenan con el marco del nivel (pared de pivote, columnas 0-1 / 38-39 del mapa) continuado hacia afuera (Video.MarcoLateral). Solo pantalla.
        bool ancha = fullScreen == "WIDESCREEN";
        bool completa = fullScreen == "ORIGINAL" || ancha;
        // ORIGINAL + FourPlayers=T: franja de Franja px de juego por lado (paneles de P3 en X -16..-1 y de P4 en 320..335, Game.PanelP3DX)
        // con la misma escala k de ORIGINAL; en los niveles se rellena con el marco. Solo si la pantalla tiene lugar (ver hayFranja).
        const int Franja = 17;
        // NO + FourPlayers=T: la ventana suma la franja: (Ancho + 2 * Franja) x escala de ancho, Alto x escala de alto (siempre con franja)
        bool franjaVentana = fullScreen == "NO" && g.CuatroJugadores;
        bool franja = (fullScreen == "ORIGINAL" || franjaVentana) && g.CuatroJugadores;
        // datos (Arranque.Preparar, Files\ o ROM): graficos y sonido sin abrir bubblem.zip; null = como antes (Roms\bubblem.zip)
        var v = new Video(g.M, sprites ?? datos?.Sprites ?? Graficos.Sprites(Graficos.Zip), datos?.Tiles ?? Graficos.Tiles(Graficos.Zip),
                          datos?.TilesAltos ?? Graficos.TilesAltos(Graficos.Zip));
        v.Spr = g.Spr;                                       // Fps > 60: emparejar sprites por objeto dueno (Sprites.Dueno)
        if (fondoNegro) v.SinCapaCero = () => g.CapaCeroEsFondoDeRonda;
        // WIDESCREEN + FourPlayers=T: paneles de items de P3 / P4 al costado de los de P1 / P2 (Game.PanelesLaterales), dibujados en las barras
        // ORIGINAL + T: se fija tras abrir la ventana (hace falta el tamano real de la pantalla), ver abajo
        g.PanelesLaterales = ancha; v.SpritesLaterales = ancha && g.CuatroJugadores;
        // Audio (solo ventana): placa de sonido emulada (Audio.cs). Si no se puede crear, el juego sigue sin sonido.
        AudioNativo? audio = null;
        // Audio nativo (Audio\Nativo, 00128): render en vivo desde Files\, sin WAV. Va antes de la ventana principal.
        try
        {
            audio = new AudioNativo(g.M, datos) { VolumenEfectos = volumenEfectos, VolumenMusica = volumenMusica };   // 00127: SoundNative en vivo, sin WAV
            audio.Abrir();
        }
        catch (Exception e) { Console.WriteLine("audio desactivado: " + e.Message); audio?.Dispose(); audio = null; }
        ProgresoWav.Cerrar();                            // fin de la preparacion (Files\): recien ahora la ventana del juego
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        // ORIGINAL / NO + T: la ventana inicial ya nace con la franja: (Ancho + 2 * Franja) x escala de ancho
        Raylib.InitWindow((Video.Ancho + (franja ? 2 * Franja : 0)) * escala, Video.Alto * escala, showFps ? "Bubble Memories PC - 0 Fps" : "Bubble Memories PC");
        try
        {
            string ico = Path.Combine(AppContext.BaseDirectory, "Icono", "dragon.png");
            if (!File.Exists(ico)) ico = Path.Combine(AppContext.BaseDirectory, "Icono", "dragon.ico");
            if (File.Exists(ico))
            {
                var imgIco = Raylib.LoadImage(ico);
                Raylib.SetWindowIcon(imgIco);
                Raylib.UnloadImage(imgIco);
            }
        }
        catch { }
        Raylib.SetExitKey(KeyboardKey.Null);               // ESCAPE ya no cierra el juego (lo usa el menu de Opciones); la ventana se cierra con su boton
        if (completa) { Raylib.ToggleBorderlessWindowed(); Raylib.HideCursor(); }   // pantalla completa sin cambiar la resolucion del monitor
        // ORIGINAL + T: hay lugar si cada barra (sw - Ancho * k) / 2 alcanza Franja * k, con k = min(sw / Ancho, sh / Alto) de la pantalla real.
        // Sin lugar (pantalla igual o mas estrecha): queda como ORIGINAL (paneles de P3 / P4 en su lugar de siempre, sin franja).
        if (franjaVentana)
        {
            // NO + T: si la ventana con franja no entra en el monitor, baja la escala de a 1 (minimo 1) y avisa
            int mon = Raylib.GetCurrentMonitor();
            int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
            int e = escala;
            while (e > 1 && mw > 0 && mh > 0 && ((Video.Ancho + 2 * Franja) * e > mw || Video.Alto * e > mh)) e--;
            if (e != escala)
            {
                Console.WriteLine("FourPlayers=T: la ventana x" + escala + " (" + (Video.Ancho + 2 * Franja) * escala + "x" + Video.Alto * escala
                    + ") no entra en el monitor " + mw + "x" + mh + "; escala reducida a x" + e);
                escala = e;
                int w = (Video.Ancho + 2 * Franja) * escala, h = Video.Alto * escala;
                Raylib.SetWindowSize(w, h);
                Vector2 pm = Raylib.GetMonitorPosition(mon);
                Raylib.SetWindowPosition((int)pm.X + Math.Max(0, (mw - w) / 2), (int)pm.Y + Math.Max(0, (mh - h) / 2));
            }
            g.PanelesLaterales = true; v.SpritesLaterales = true;
        }
        else if (franja)
        {
            int mon = Raylib.GetCurrentMonitor();                 // borderless = tamano del monitor (GetScreenWidth puede no estar al dia aun)
            float sw0 = Raylib.GetMonitorWidth(mon), sh0 = Raylib.GetMonitorHeight(mon);
            float k0 = Math.Min(sw0 / Video.Ancho, sh0 / Video.Alto);
            franja = k0 > 0 && (sw0 - Video.Ancho * k0) / 2 >= Franja * k0 - 0.5f;
            if (franja) { g.PanelesLaterales = true; v.SpritesLaterales = true; }
        }
        ForzarFocoVentana();
        // Ritmo propio (no SetTargetFPS): plazo acumulado de 1/60 s. SetTargetFPS(60) espera por cuadro sin compensar el exceso
        // y daba ~59,86 fps: la CPU de sonido genera 496 muestras por cuadro, faltaban ~70 por segundo y la cola se vaciaba (cortes).
        // Audio.Ajuste corrige la deriva entre el reloj del juego y el de la placa de audio (+-0,3 ms por cuadro como mucho).
        Raylib.SetTargetFPS(0);
        string? fallaAudio = null;
        bool arranqueNegro = !g.MostrarWaitAMoment;
        // Net Play (lockstep LAN): fuerza 60 fps de logica para mantener la sincronizacion por frames.
        Netplay? net = null;
        bool autoActivo = net != null && netAuto;
        int autoFin = -1;
        byte netCreditosInf = 0; // 255 = infinito
        bool netSesionActiva = netRol != Netplay.Rol.Ninguno || netAuto;
        Netplay.Rol netRolActual = netRol;
        int netDescSel = 0; // 0=RETRY, 1=CANCEL
        void ReiniciarAudio()
        {
            if (audio == null) return;
            try
            {
                var ve = audio.VolumenEfectos; var vm = audio.VolumenMusica;
                audio.Dispose();
                var a = new AudioNativo(g.M, datos) { VolumenEfectos = ve, VolumenMusica = vm };
                a.Abrir();
                audio = a;
            }
            catch (Exception e) { Console.WriteLine("audio: " + e.Message); audio?.Dispose(); audio = null; }
        }
        void IniciarNetSesion(Opciones.NetInicio p)
        {
            net?.Dispose(); net = null;
            g.Reset();
            ReiniciarAudio();
            g.VidasAlEntrar = p.Vidas; g.ModoSuper = p.Super; g.ModoOriginal = p.Original; g.ModoPowerUp = p.PowerUp; g.ClassicMusic = p.ClassicMusic;
            g.NivelInicial = p.Nivel; g.NetAutoHistoria = false; g.NetSesionEnCurso = true; g.NetAutoSecuencia = true; g.NetCreandoPartida = true;
            netCreditosInf = p.Creditos;
            ushort cred = p.Creditos == 255 ? (ushort)9 : (ushort)Math.Clamp((int)p.Creditos, 1, 9);
            g.M.W(0x400222, cred); g.M.W(0x400220, cred);
            netRolActual = p.Rol;
            try { net = new Netplay(p.Rol, p.Ip, p.Puerto, p.Retardo); net.PrepararArranque(); }
            catch (Exception e) { Console.WriteLine("netplay: " + e.Message); net?.Dispose(); net = null; netSesionActiva = false; autoActivo = false; g.NetSesionEnCurso = false; return; }
            autoActivo = true; autoFin = -1; netSesionActiva = true; netDescSel = 0; fps = 60;
            arranqueNegro = !g.MostrarWaitAMoment;
        }
        byte[] AutoInput(int simFrame)
        {
            var p = new byte[32]; Array.Fill(p, (byte)0xFF);
            // solo start para confirmar/entrar; sin salto/disparo para no controlar a los personajes
            bool start = simFrame >= 30 && simFrame < 2400 && ((simFrame / 20) % 2 == 0);
            if (start) p[0x02] &= 0xEF;
            return p;
        }
        if (netRol != Netplay.Rol.Ninguno)
        {
            try { net = new Netplay(netRol, netIp, netPuerto, netDelay); net.PrepararArranque(); netRolActual = net.Papel; }
            catch (Exception e) { Console.WriteLine("netplay: " + e.Message); net?.Dispose(); net = null; netSesionActiva = false; autoActivo = false; }
            if (net != null) fps = 60;
        }
        Image img = Raylib.GenImageColor(Video.Ancho, Video.Alto, Color.Black);
        Texture2D tex = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        var px = new Color[Video.Ancho * Video.Alto];
        // WIDESCREEN: texturas del marco lateral (n columnas de juego x 224), se rehacen si cambia n
        Texture2D texIzq = default, texDer = default, texComp = default; int anchoMarco = 0; uint[] bufMarco = new uint[0]; Color[] pxMarco = new Color[0]; Color[] pxComp = Array.Empty<Color>();
        var origen = new Rectangle(0, 0, Video.Ancho, Video.Alto);
        // NO + T: el juego queda corrido Franja x escala a la derecha (franja izquierda en 0..Franja*escala-1)
        var destino = new Rectangle(franjaVentana ? Franja * escala : 0, 0, Video.Ancho * escala, Video.Alto * escala);
        double tFps = Raylib.GetTime();
        int cuadros = 0;
        int fpsMostrado = 0;   // SHOWFPS: cuadros dibujados en el ultimo segundo (Contar), el mismo valor del titulo
        double plazo = Raylib.GetTime();
        double tInicioFoco = Raylib.GetTime(); bool focoForzado = false;
        // WaitAMoment=F: sin la cuenta, el cartel CREDIT (0x401808, que HudTask 0x1BB50 muestra mientras B(0x407139) = 0) se veria 1 cuadro antes
        // de la animacion previa al logo. Se muestra negro hasta la pasada en que B(0x407139) deja de ser 0 (incluida). Solo pantalla: la RAM no cambia. (arranqueNegro ya inicializado)
        void Contar()
        {
            cuadros++;
            if (Raylib.GetTime() - tFps >= 1.0)
            {
                fpsMostrado = Math.Min(cuadros, fps);
                if (showFps && !completa) Raylib.SetWindowTitle("Bubble Memories PC - " + fpsMostrado + " Fps");
                cuadros = 0;
                tFps = Raylib.GetTime();
            }
        }
        // Una pasada de logica (60 Hz). F8 (ayuda de prueba, solo ventana): B(0x408091)=1 entre pasadas, como las sondas (EV-057/EV-128).
        // 0x1601C: con B(91)!=0 cuenta W(0x408020) hasta 0x190 y pone B(0x408090)=1 -> fin de ronda normal.
        // Devuelve "negro" de la pasada (arranque sin WaitAMoment, ver arriba).
        bool PasoSim()
        {
            g.Frame();
            trasFrame?.Invoke(g);
            v.LateralesIntro = ancha && g.FondoIntro;                // WIDESCREEN + pre-nivel 1: sprites en las barras encima del fondo extendido
            v.RecorteIntroTaito = ancha && g.IntroTaito;             // WIDESCREEN + intro de TAITO: sprites recortados a 0..319, barras negras
            audio?.Cuadro();
            if (audio?.Falla != null && audio.Falla != fallaAudio) { fallaAudio = audio.Falla; Console.WriteLine(fallaAudio); }
            bool ng = arranqueNegro;
            if (arranqueNegro && g.M.B(0x407139) != 0) arranqueNegro = false;
            return ng;
        }
        bool netEsperando = false;
        bool Pasada(bool pulsoMoneda, bool f8)
        {
            if (netCreditosInf == 255) { g.M.W(0x400222, 9); g.M.W(0x400220, 9); }
            byte[] fis = LeerPuertos(pulsoMoneda);
            if (net != null)
            {
                // auto-inicio: inyecta entradas para entrar directo al modo historia
                if (autoActivo)
                {
                    int sf = net.Frame;
                    fis = AutoInput(sf);
                    // soltar en cuanto comienza la ronda jugable (evita inputs automaticos sobre los personajes)
                    if (g.EnPartida) autoActivo = false;
                    else if (autoFin < 0 && g.M.B(0x407139) == 2) autoFin = sf + 120; // margen breve tras entrar en partida
                    if (autoFin >= 0 && sf >= autoFin) autoActivo = false;
                }
                net.EnviarLocal(fis);
                if (!net.Consumir(out var comb))
                {
                    netEsperando = true;
                    return arranqueNegro; // sin avance de simulacion (stall)
                }
                netEsperando = false;
                Game.Puertos = comb;
            }
            else
            {
                netEsperando = false;
                Game.Puertos = fis;
            }
            if (f8) g.M.B(0x408091, 1);
            bool ng = PasoSim();
            if (netCreditosInf == 255) { g.M.W(0x400222, 9); g.M.W(0x400220, 9); }
            return ng;
        }
        var op = new Opciones { EnPartida = () => g.EnPartida, NetSesionActiva = () => netSesionActiva };   // Menu de Opciones (Opciones.cs), ver Menu() mas abajo
        ScreenFilter filtroActivo = ScreenFilters.Parse(Configuracion.Leer().Filters);
        FilterRenderer? filtroRender = null;
        void Presentar(bool negro, bool menu, bool pausaHost)
        {
            for (int i = 0; i < px.Length; i++) { uint c = negro ? 0 : v.Pantalla[i]; px[i] = new Color((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255); }
            Raylib.UpdateTexture(tex, px);
            Raylib.BeginDrawing();
            Raylib.ClearBackground(Color.Black);
            if (completa)
            {
                float sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
                float k = Math.Min(sw / Video.Ancho, sh / Video.Alto);   // proporcional: mantiene el aspecto, centrado, barras negras
                destino = new Rectangle((sw - Video.Ancho * k) / 2, (sh - Video.Alto * k) / 2, Video.Ancho * k, Video.Alto * k);
            }
            bool intro = ancha && g.FondoIntro;                      // WIDESCREEN + pre-nivel 1: fondo animado tambien en las barras (Video.FondoLateral)
            // WIDESCREEN + seleccion de modo / tutorial: fondo (imagen unica) reflejado en las barras (Video.FondoLateral, modo). El tutorial respeta BlackBackground (T = barras negras)
            bool modoSel = ancha && (g.FondoModo || (g.FondoTutorial && !fondoNegro && g.CapaCeroEsFondoDeRonda));
            // WIDESCREEN + records (capa 3, periodico) / game over (capa 0, reflejado o periodico en el final): mismo relleno, sin BlackBackground (no es el fondo de la ronda)
            bool records = ancha && g.FondoRecords, gameOver = ancha && g.FondoGameOver;
            bool fondoLat = intro || modoSel || records || gameOver;
            bool hayLateral = (ancha || franja) && !negro && (v.SpritesLaterales || EnNivel() || fondoLat);
            if (filtroActivo == ScreenFilter.None)
            {
                Raylib.DrawTexturePro(tex, origen, destino, Vector2.Zero, 0, Color.White);
                if (hayLateral) RellenoLateral(EnNivel() && !fondoLat, fondoLat, modoSel || (gameOver && !g.FondoGameOverPeriodico), modoSel && g.FondoTitulo, records ? 3 : 0);
            }
            else if (hayLateral)
            {
                RellenoLateral(EnNivel() && !fondoLat, fondoLat, modoSel || (gameOver && !g.FondoGameOverPeriodico), modoSel && g.FondoTitulo, records ? 3 : 0); // centro+laterales juntos (sin costura)
            }
            else
            {
                (filtroRender ??= new FilterRenderer()).Draw(tex, destino, filtroActivo);
            }
            if (showFps && completa)
            {
                // SHOWFPS en pantalla completa: tamano = alto / 24 (45 px en 1080, 30 en 720); margen 8 px referidos a 480 de alto
                int sh = Raylib.GetScreenHeight();
                int tam = Math.Max(10, sh / 24), margen = Math.Max(1, 8 * sh / 480);
                Raylib.DrawText(fpsMostrado.ToString(), margen, margen, tam, new Color((byte)255, (byte)255, (byte)0, (byte)204));
            }
            bool caidoNet = net != null && netSesionActiva && (net.Sit == Netplay.Estado.Desconectado || net.Sit == Netplay.Estado.Error);
            if (net != null)
            {
                if (caidoNet)
                {
                    op.DibujarPanel(destino, g.M, "DISCONNECTED", new[] { "RETRY", "CANCEL" }, netDescSel, "L/R CHOOSE  ENTER SELECT");
                }
                else
                {
                    // estado de netplay: solo mostrar avisos (conectando/esperando peer), no en juego normal
                    if (netEsperando || net.Sit != Netplay.Estado.Sincronizado)
                    {
                        string st = net.Mensaje;
                        if (st.Length > 0)
                        {
                            int fs = Math.Max(10, (int)(destino.Height / 24));
                            int tx = (int)destino.X + 6, ty = (int)(destino.Y + destino.Height - fs - 6);
                            Raylib.DrawText(st, tx + 1, ty + 1, fs, Color.Black);
                            Raylib.DrawText(st, tx, ty, fs, Color.Yellow);
                        }
                    }
                }
            }
            if (pausaHost)
            {
                string quien = net != null && net.Papel == Netplay.Rol.Host ? "PAUSED BY GUEST" : "PAUSED BY HOST";
                string espera = net != null && net.Papel == Netplay.Rol.Host ? "WAITING FOR GUEST..." : "WAITING FOR HOST...";
                op.DibujarPanel(destino, g.M, quien, Array.Empty<string>(), 0, espera);
            }
            else if (menu) op.Dibujar(destino, g.M);                 // menu (fuente de la ROM) a resolucion de pantalla, sobre el area del juego (no toca v.Pantalla ni la RAM)
            else if (!caidoNet && netSesionActiva && g.NetCreandoPartida) op.DibujarPanel(destino, g.M, "CREATING MATCH", Array.Empty<string>(), 0, "");
            Raylib.EndDrawing();
        }
        // WIDESCREEN: nivel en pantalla = partida (B(0x407139) = 2, no demo) y capa 0 con el fondo de la ronda (0xDA94/0xDB00; cualquier otro
        // TilemapDraw a 0x610000 lo apaga: menus, puntajes). Cubre preparacion, READY y juego. Solo lectura de RAM.
        bool EnNivel() => g.M.B(0x407139) == 2 && g.CapaCeroEsFondoDeRonda;
        // Dibuja SOLO el marco del nivel (pared de la capa de pivote, Video.MarcoLateral) continuado hacia afuera, misma escala k que el juego.
        // No copia la pantalla (sin sprites, HUD ni texto). Columnas por lado = ceil(barra / k); 0 si la pantalla no es mas ancha.
        // marco = false (fuera del nivel, solo con SpritesLaterales): barras negras con los sprites laterales encima.
        void RellenoLateral(bool marco, bool fondo = false, bool modo = false, bool titulo = false, int capa = 0)
        {
            float k = destino.Width / Video.Ancho;
            float barra = destino.X;                                    // ancho en pixeles de cada barra lateral
            if (k <= 0 || barra < 1) return;                            // pantalla igual o mas estrecha: queda como ORIGINAL
            // columnas de juego por lado: WIDESCREEN = toda la barra; ORIGINAL + T = solo la franja (Franja px de juego, si entra)
            if (!ancha && barra < Franja * k - 0.5f) return;
            int n = ancha ? Math.Min((int)Math.Ceiling(barra / k), 4096) : Franja;
            if (n != anchoMarco)
            {
                if (anchoMarco > 0) { Raylib.UnloadTexture(texIzq); Raylib.UnloadTexture(texDer); if (texComp.Id != 0) Raylib.UnloadTexture(texComp); }
                Image im = Raylib.GenImageColor(n, Video.Alto, Color.Black);
                texIzq = Raylib.LoadTextureFromImage(im); texDer = Raylib.LoadTextureFromImage(im);
                Raylib.UnloadImage(im);
                Image im2 = Raylib.GenImageColor(Video.Ancho + 2 * n, Video.Alto, Color.Black);
                texComp = Raylib.LoadTextureFromImage(im2);
                Raylib.UnloadImage(im2);
                anchoMarco = n; bufMarco = new uint[n * Video.Alto]; pxMarco = new Color[n * Video.Alto]; pxComp = new Color[(Video.Ancho + 2 * n) * Video.Alto];
            }
            void Llenar(int x0)
            {
                if (fondo) v.FondoLateral(bufMarco, x0, n, modo, titulo, capa); else if (marco) v.MarcoLateral(bufMarco, x0, n); else Array.Fill(bufMarco, 0u);
                if (v.SpritesLaterales)                                 // sprites fuera de 0..319 (paneles de P3 / P4) encima del marco
                {
                    uint[] lat = x0 < 0 ? v.LatIzq : v.LatDer; byte[] mz = x0 < 0 ? v.MezIzq : v.MezDer; int ml = v.MargenLatAct;
                    for (int i = 0; i < n; i++)
                    {
                        int c = x0 < 0 ? x0 + i + ml : x0 + i - Video.Ancho;   // columna en lat
                        if (c < 0 || c >= ml) continue;
                        for (int y = 0; y < Video.Alto; y++)
                        {
                            uint p = lat[y * ml + c]; if (p == 0) continue;
                            int fs = mz[y * ml + c] - 1;                  // burbuja translucida de la intro: mezcla con el fondo de la barra
                            bufMarco[y * n + i] = fs >= 0 ? Video.Mezclar(p & 0xFFFFFF, bufMarco[y * n + i], fs, 8 - fs) : p & 0xFFFFFF;
                        }
                    }
                }
            }
            if (filtroActivo == ScreenFilter.None)
            {
                void Lado(Texture2D t, int x0, float dx)
                {
                    Llenar(x0);
                    for (int i = 0; i < pxMarco.Length; i++) { uint c = bufMarco[i]; pxMarco[i] = new Color((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255); }
                    Raylib.UpdateTexture(t, pxMarco);
                    Raylib.DrawTexturePro(t, new Rectangle(0, 0, n, Video.Alto), new Rectangle(dx, destino.Y, n * k, destino.Height), Vector2.Zero, 0, Color.White);
                }
                Lado(texIzq, -n, destino.X - n * k);
                Lado(texDer, Video.Ancho, destino.X + destino.Width);
            }
            else
            {
                // Con filtro: componer [lateral izq][centro][lateral der] en una sola textura nativa y filtrar una vez (sin costura).
                int totalW = Video.Ancho + 2 * n;
                Llenar(-n);
                for (int y = 0; y < Video.Alto; y++)
                    for (int i = 0; i < n; i++) { uint c = bufMarco[y * n + i]; pxComp[y * totalW + i] = new Color((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255); }
                for (int y = 0; y < Video.Alto; y++)
                    for (int i = 0; i < Video.Ancho; i++) pxComp[y * totalW + n + i] = px[y * Video.Ancho + i];
                Llenar(Video.Ancho);
                for (int y = 0; y < Video.Alto; y++)
                    for (int i = 0; i < n; i++) { uint c = bufMarco[y * n + i]; pxComp[y * totalW + n + Video.Ancho + i] = new Color((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255); }
                Raylib.UpdateTexture(texComp, pxComp);
                (filtroRender ??= new FilterRenderer()).Draw(texComp, new Rectangle(destino.X - n * k, destino.Y, totalW * k, destino.Height), filtroActivo);
            }
        }
        // Menu de Opciones (Opciones.cs): TAB lo abre / cierra en CUALQUIER pantalla; abierto = juego congelado (sin pasadas, sin entradas, sin escribir RAM),
        // se sigue dibujando el ultimo cuadro (v.Dibujar lee la RAM) con el menu encima.
        // Devuelve true mientras esta abierto. Al cerrarse aplica lo que se pueda en caliente (el resto: "RESTART TO APPLY" en el menu).
        void ReiniciarOffline()
        {
            net?.Dispose(); net = null;
            autoActivo = false; netSesionActiva = false; netCreditosInf = 0; netDescSel = 0; netEsperando = false;
            g.NetAutoHistoria = false; g.NetSesionEnCurso = false; g.NetAutoSecuencia = false; g.NetCreandoPartida = false; g.NivelInicial = 0;
            var c = Configuracion.Leer();
            g.VidasAlEntrar = c.LivesAtStart; g.ModoSuper = c.SuperMode; g.ModoOriginal = c.OriginalMode; g.ModoPowerUp = c.PowerUpMode;
            g.ClassicMusic = c.ClassicMusic; g.PlayerReady = c.PlayerReady;
            g.Reset();
            ReiniciarAudio();
            arranqueNegro = !g.MostrarWaitAMoment;
        }
        bool Menu()
        {
            if (op.Abierto)
            {
                op.Actualizar();
                if (!op.Abierto)
                {
                    AplicarOpciones();
                    if (op.TomarPedidoFin()) g.TerminarPartida();
                    var ped = op.TomarPedidoNetInicio();
                    if (ped != null) IniciarNetSesion(ped);
                    if (op.TomarPedidoDesconexionNet())
                    {
                        net?.NotificarDesconexion();
                        ReiniciarOffline();
                    }
                    if (net != null && netSesionActiva) net.EnviarPausa(false);
                }
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Tab))
            {
                op.Abrir();
                if (net != null && netSesionActiva) net.EnviarPausa(true);
            }
            return op.Abierto;
        }
        void AplicarOpciones()
        {
            var c = op.Cfg;
            if (audio != null) { audio.VolumenEfectos = c.SoundVolume; audio.VolumenMusica = c.MusicVolume; }
            g.VidasAlEntrar = c.LivesAtStart; g.ModoSuper = c.SuperMode; g.ModoOriginal = c.OriginalMode; g.ModoPowerUp = c.PowerUpMode;
            g.ClassicMusic = c.ClassicMusic;
            g.PlayerReady = c.PlayerReady;
            fondoNegro = c.BlackBackground;
            v.SinCapaCero = fondoNegro ? () => g.CapaCeroEsFondoDeRonda : null;
            showFps = c.ShowFps;
            filtroActivo = ScreenFilters.Parse(c.Filters);
            if (!completa) Raylib.SetWindowTitle(showFps ? "Bubble Memories PC - " + fpsMostrado + " Fps" : "Bubble Memories PC");
            // FullScreen, Fps (MaxFPS), FourPlayers y WaitAMoment piden reiniciar el juego
        }
        bool MonedaPulsada() => Raylib.IsKeyPressed(KeyboardKey.F5)
            || (Raylib.IsGamepadAvailable(0) && Raylib.IsGamepadButtonPressed(0, GamepadButton.MiddleLeft));
        if (fps <= 60)
        {
            // Fps = 60: el camino de siempre (una pasada de logica y un dibujo por vuelta, plazo acumulado con Audio.Ajuste)
            for (int n = 0; !Raylib.WindowShouldClose() && !op.SalirPorReinicio && !op.SalirDelJuego && (frames == 0 || n < frames); )
            {
                if (!focoForzado && Raylib.GetTime() - tInicioFoco >= 1.0) { ForzarFocoVentana(); focoForzado = true; }
                Contar();
                bool menu = Menu();
                bool pausaHost = net != null && netSesionActiva && net.PausadoPorPeer;
                bool negro = arranqueNegro;
                bool corrio = false;
                if (net != null && netSesionActiva && net.Sit == Netplay.Estado.Bye)
                {
                    ReiniciarOffline();
                }
                else if (net != null && netSesionActiva && (net.Sit == Netplay.Estado.Desconectado || net.Sit == Netplay.Estado.Error))
                {
                    netEsperando = true;
                    if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressedRepeat(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressedRepeat(KeyboardKey.Down) ||
                        Raylib.IsKeyPressed(KeyboardKey.Left) || Raylib.IsKeyPressedRepeat(KeyboardKey.Left) || Raylib.IsKeyPressed(KeyboardKey.Right) || Raylib.IsKeyPressedRepeat(KeyboardKey.Right))
                        netDescSel = 1 - netDescSel;
                    if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter) || Raylib.IsKeyPressed(KeyboardKey.Space))
                    {
                        if (netDescSel == 0) { ReiniciarOffline(); op.AbrirNetPlay(); }
                        else { ReiniciarOffline(); }
                    }
                }
                else if (!menu && !pausaHost)
                {
                    if (net != null && net.Sit != Netplay.Estado.Sincronizado)
                    {
                        // aun conectando/sincronizando: muestrear y enviar para avanzar el handshake, sin simular
                        byte[] fis0 = autoActivo ? AutoInput(net.Frame) : LeerPuertos(MonedaPulsada());
                        net.EnviarLocal(fis0);
                        netEsperando = true;
                    }
                    else
                    {
                        negro = Pasada(MonedaPulsada(), Raylib.IsKeyPressed(KeyboardKey.F8));
                        corrio = !netEsperando;
                    }
                }
                v.Dibujar();
                g.PintarLeyendasListo(v.Pantalla);            // PlayerReady=T: "Player N Ready!" (solo seleccion de modo / pre-nivel 1)
                Presentar(negro, menu, pausaHost);
                if (corrio) n++;
                plazo += 1.0 / 60 + (audio?.Ajuste ?? 0);
                double ahora = Raylib.GetTime();
                if (plazo > ahora) Raylib.WaitTime(plazo - ahora);
                else if (ahora - plazo > 0.1) plazo = ahora;  // atraso grande (ventana movida, pausa): no se corre para alcanzarlo
            }
        }
        else
        {
            // Fps > 60: logica a paso fijo de 1/60 s (+ Audio.Ajuste) con su propio plazo; dibujo cada 1/fps. Antes de cada pasada se captura lo
            // visible (Video.Capturar) y se dibuja entre esa captura y la pasada recien hecha: a = parte de la pasada transcurrida (una pasada de retraso).
            // Las teclas de pulso (F5 / boton Select, F8) se leen en cada cuadro dibujado y se retienen hasta la proxima pasada: ni se pierden ni cuentan doble.
            var ant = new Video.Instante();
            bool hayAnt = false, negro = arranqueNegro, retMoneda = false, retF8 = false;
            double pasoDibujo = 1.0 / fps, tDibujo = plazo, pasoLogica = 1.0 / 60;
            int n = 0;
            while (!Raylib.WindowShouldClose() && !op.SalirPorReinicio && !op.SalirDelJuego && (frames == 0 || n < frames))
            {
                if (!focoForzado && Raylib.GetTime() - tInicioFoco >= 1.0) { ForzarFocoVentana(); focoForzado = true; }
                bool menu = Menu();
                bool pausaHost = net != null && netSesionActiva && net.PausadoPorPeer;
                if (menu || pausaHost) { retMoneda = retF8 = false; hayAnt = false; plazo = Raylib.GetTime(); }   // menu/pausa: nada llega al juego, sin atraso que recuperar
                else { retMoneda |= MonedaPulsada(); retF8 |= Raylib.IsKeyPressed(KeyboardKey.F8); }
                double ahora = Raylib.GetTime();
                if (ahora - plazo > 0.1) plazo = ahora;      // atraso grande (ventana movida, pausa): no se corre para alcanzarlo
                if (net != null && netSesionActiva && net.Sit == Netplay.Estado.Bye)
                {
                    ReiniciarOffline();
                    retMoneda = retF8 = false; hayAnt = false; plazo = Raylib.GetTime();
                }
                else if (net != null && netSesionActiva && (net.Sit == Netplay.Estado.Desconectado || net.Sit == Netplay.Estado.Error))
                {
                    netEsperando = true;
                    if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressedRepeat(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressedRepeat(KeyboardKey.Down) ||
                        Raylib.IsKeyPressed(KeyboardKey.Left) || Raylib.IsKeyPressedRepeat(KeyboardKey.Left) || Raylib.IsKeyPressed(KeyboardKey.Right) || Raylib.IsKeyPressedRepeat(KeyboardKey.Right))
                        netDescSel = 1 - netDescSel;
                    if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter) || Raylib.IsKeyPressed(KeyboardKey.Space))
                    {
                        if (netDescSel == 0) { ReiniciarOffline(); op.AbrirNetPlay(); }
                        else { ReiniciarOffline(); }
                    }
                    retMoneda = retF8 = false; hayAnt = false; plazo = Raylib.GetTime();
                }
                else
                for (int corridas = 0; !menu && !pausaHost && ahora >= plazo && corridas < 4 && (frames == 0 || n < frames); corridas++, n++)
                {
                    if (net != null && netSesionActiva && net.Sit == Netplay.Estado.Bye) { ReiniciarOffline(); break; }
                    if (net != null && netSesionActiva && (net.Sit == Netplay.Estado.Desconectado || net.Sit == Netplay.Estado.Error)) break;
                    if (net != null && net.Sit != Netplay.Estado.Sincronizado)
                    {
                        byte[] fis0 = autoActivo ? AutoInput(net.Frame) : LeerPuertos(retMoneda);
                        net.EnviarLocal(fis0); netEsperando = true;
                        retMoneda = retF8 = false; pasoLogica = 1.0 / 60; plazo += pasoLogica; continue;
                    }
                    v.Capturar(ant); hayAnt = true;
                    negro = Pasada(retMoneda, retF8);
                    retMoneda = retF8 = false;
                    if (netEsperando) { pasoLogica = 1.0 / 60; plazo += pasoLogica; break; }
                    pasoLogica = 1.0 / 60 + (audio?.Ajuste ?? 0);
                    plazo += pasoLogica;
                }
                // la ultima pasada corresponde al instante plazo - pasoLogica; a = 1 cuando llega el plazo de la siguiente
                float a = (float)Math.Clamp(1 - (plazo - ahora) / pasoLogica, 0, 1);
                Contar();
                if (menu || pausaHost) v.Dibujar(); else v.Dibujar(a, hayAnt ? ant : null);
                g.PintarLeyendasListo(v.Pantalla);            // PlayerReady=T: "Player N Ready!" (solo seleccion de modo / pre-nivel 1)
                Presentar(negro && !menu && !pausaHost, menu, pausaHost);
                tDibujo += pasoDibujo;
                ahora = Raylib.GetTime();
                if (tDibujo > ahora) Raylib.WaitTime(tDibujo - ahora);
                else if (ahora - tDibujo > 0.1) tDibujo = ahora;
            }
        }
        Opciones.Liberar();
        Raylib.UnloadTexture(tex);
        if (anchoMarco > 0) { Raylib.UnloadTexture(texIzq); Raylib.UnloadTexture(texDer); if (texComp.Id != 0) Raylib.UnloadTexture(texComp); }
        net?.Dispose();
        audio?.Dispose();
        Raylib.CloseWindow();
        Game.Puertos = null;
    }

    [DllImport("raylib", CallingConvention = CallingConvention.Cdecl)]
    static extern void SetWindowFocused();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    static void ForzarFocoVentana()
    {
        try { SetWindowFocused(); } catch { }
        try
        {
            uint pid = (uint)Environment.ProcessId;
            IntPtr hwnd = IntPtr.Zero;
            EnumWindows((h, _) => { GetWindowThreadProcessId(h, out uint wpid); if (wpid == pid && IsWindowVisible(h)) { hwnd = h; return false; } return true; }, IntPtr.Zero);
            if (hwnd == IntPtr.Zero) return;
            IntPtr fg = GetForegroundWindow();
            uint fgThread = GetWindowThreadProcessId(fg, out _);
            uint curThread = GetCurrentThreadId();
            bool attached = false;
            if (fgThread != curThread) attached = AttachThreadInput(curThread, fgThread, true);
            ShowWindowAsync(hwnd, 9);
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
            SetFocus(hwnd);
            if (attached) AttachThreadInput(curThread, fgThread, false);
            try { SetWindowFocused(); } catch { }
        }
        catch { }
    }

    // ---- Entradas reales (solo modo ventana): arma los 32 puertos 0x4A0000..0x4A001F (activos en 0) como los graba sonda_partida.lua.
    //   0x4A0000 / 0x4A0001 bit 4: moneda 1 (0x103FAA Slot(4); la grabacion la ve en ambos bytes)
    //   0x4A0002 bit 4: inicio 1 (0x104C76: ror #4 -> bit 7 de la estructura P1, plantilla 0x104DA0 +0x0B = 4)
    //   0x4A0003 bit 0: boton 1 (salto), bit 1: boton 2 (disparo)   (P1 +0x10 = 0x4A0003, ror +6 = 0)
    //   0x4A0007 bit 0 arriba, 1 abajo, 2 izquierda, 3 derecha       (P1 +0x0C = 0x4A0007, ror +5 = 0)
    //   Jugador 2 (estructura 0x4006F8, plantilla 0x104DB4: +5 = 4, +6 = 4, +0B = 5; mismos puertos que P1, nibble alto):
    //   0x4A0002 bit 5: inicio 2;  0x4A0003 bit 4: boton 1, bit 5: boton 2;  0x4A0007 bit 4 arriba, 5 abajo, 6 izquierda, 7 derecha
    //   Jugador 3 (estructura 0x4A0017 dir / 0x4A0012 botones; nibble bajo, como P1 en 0x4A0007 / 0x4A0003; inicio 0x4A0002 bit 6): NO VALIDADO
    //   Jugador 4 (mismos puertos, nibble alto; inicio 0x4A0002 bit 7): NO VALIDADO
    // Teclas (pedido del usuario):
    //                  P1        P2        P3                      P4 (numpad)
    //   arriba/abajo   Flecha Arr/Aba  I / -   -                       -
    //   izquierda      A         G         Flecha Izq              1
    //   derecha        S         H         Flecha Der              2
    //   boton 1 salto  F         K         Shift Der               6
    //   boton 2 disp.  D         J         Ctrl Der                5
    //   inicio         F1        F2        F3                      F4
    //   moneda         F5 (el Kp5 es disparo de P4)
    //   F8: pasar de ronda (prueba; B(0x408091)=1, ver Correr)
    //   Mando 0 = P1. Desde el menu de Opciones (TAB en cualquier pantalla, Opciones.cs) las teclas son configurables por jugador: Controles.cs (controllers.cfg);
    //   la tabla de arriba son los defaults.
    // La moneda sale como pulso de 8 pasadas por toque (como guion_inicio.txt): mantenerla > 0x1E pasadas es COIN ERROR (0x104568). ExtrasPort R77.
    const int PulsoMoneda = 8;
    static int moneda;
    static readonly byte[] puertos = new byte[32];

    // pulsoMoneda: F5 o boton Select pulsados (IsKeyPressed; con Fps > 60 retenido desde el ultimo cuadro dibujado, ver Correr)
    static byte[] LeerPuertos(bool pulsoMoneda)
    {
        Array.Fill(puertos, (byte)0xFF);
        // Teclas / botones por jugador: Controles.cs (controllers.cfg; defaults = los de la tabla de arriba). F1..F4 inicio; mando: ver Controles.LeerMando.
        var e1 = Controles.Leer(0); var e2 = Controles.Leer(1); var e3 = Controles.Leer(2); var e4 = Controles.Leer(3);
        if (pulsoMoneda) moneda = PulsoMoneda;
        byte dir = 0xFF;
        if (e1.Arr) dir &= 0xFE; if (e1.Aba) dir &= 0xFD; if (e1.Izq) dir &= 0xFB; if (e1.Der) dir &= 0xF7;
        if (e2.Arr) dir &= 0xEF; if (e2.Aba) dir &= 0xDF; if (e2.Izq) dir &= 0xBF; if (e2.Der) dir &= 0x7F;
        puertos[0x07] = dir;
        byte bot = 0xFF;
        if (e1.B1) bot &= 0xFE; if (e1.B2) bot &= 0xFD;
        if (e2.B1) bot &= 0xEF; if (e2.B2) bot &= 0xDF;
        puertos[0x03] = bot;
        // Jugador 3 / 4: mismo esquema de nibbles que P1 / P2 (ver arriba). Sin validar contra MAME.
        byte dir34 = 0xFF;
        if (e3.Arr) dir34 &= 0xFE; if (e3.Aba) dir34 &= 0xFD; if (e3.Izq) dir34 &= 0xFB; if (e3.Der) dir34 &= 0xF7;
        if (e4.Arr) dir34 &= 0xEF; if (e4.Aba) dir34 &= 0xDF; if (e4.Izq) dir34 &= 0xBF; if (e4.Der) dir34 &= 0x7F;
        puertos[0x17] = dir34;
        byte bot34 = 0xFF;
        if (e3.B1) bot34 &= 0xFE; if (e3.B2) bot34 &= 0xFD;
        if (e4.B1) bot34 &= 0xEF; if (e4.B2) bot34 &= 0xDF;
        puertos[0x12] = bot34;
        byte ini = 0xFF;
        if (e1.Ini) ini &= 0xEF; if (e2.Ini) ini &= 0xDF; if (e3.Ini) ini &= 0xBF; if (e4.Ini) ini &= 0x7F;
        puertos[0x02] = ini;
        if (moneda > 0) { moneda--; puertos[0x00] = 0xEF; puertos[0x01] = 0xEF; }
        return puertos;
    }
}
