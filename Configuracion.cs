namespace BubbleMemories.Port;

/// <summary>
/// Bubblememories.cfg junto al ejecutable (AppContext.BaseDirectory). Solo lo lee --ventana, una vez al arrancar; --imagen, --probar,
/// --probar-items y las validaciones (_r.sh) no lo leen. Lineas "Clave=Valor"; claves y valores sin distinguir mayusculas.
/// Valor: T / F / true / false. Clave ausente o valor no entendido: queda el valor por defecto (el de siempre).
/// Si el archivo no existe, --ventana lo crea con Plantilla; si existe y le faltan claves, agrega al final solo las que faltan (valor de Plantilla).
///   WaitAMoment     (def. F): F = se saltea la cuenta "WAIT A MOMENT" del arranque y se pasa directo a la escena siguiente.
///   BlackBackground (def. F): T = no se dibuja el fondo de la ronda (capa 0x610000); se ve negro.
///   Language        (def. english): english | spanish. spanish = el texto de la intro de mundo (tabla 0xA7B18) sale en espanol
///                   (TextoIntro.cs). Otro valor o idioma sin traduccion: ingles (el de la ROM).
///   SoundVolume     (def. 80): 0..100, efectos (notas directas 0x8E del anillo; Audio.cs). Entero con o sin signo; fuera de rango o invalido: 80.
///   MusicVolume     (def. 80): 0..100, musica (volumen de secuencia 0x86 del anillo; Audio.cs). Mismas reglas.
///   LivesAtStart    (def. 3): 1..99, vidas B(0x40821A + p) al entrar el jugador (0x10E0A / 0x10C66). 3 = el valor del juego (DIP L(0x4001B4) bits 19..18 + 1).
///                   Fuera de rango o invalido: 3.
///   ClassicMusic    (def. F): T = en modo Historia usa la musica de WorldIntroScene() y RoundMusic() del modo Practica. F = comportamiento original.
///   SuperMode       (def. F): T = codigo "SUPER MODE" del titulo ya puesto (W(0x40712C) != 0, 0x1C23E / 0x7740): al elegir modo aparece el
///                   segundo menu (normal / Super, 0xAA916) que suma 2 al mundo W(0x40C240).
///   OriginalMode    (def. F): T = codigo "ORIGINAL GAME" del titulo ya puesto (B(0x4080A0) = 0xFF, 0x1C352): la puerta de plata 0x159 sale aunque
///                   se haya perdido una vida (0xCB6D0) y no hay premio grande de jefe B(0x40F0C0) (0xCE81C).
///   PowerUpMode     (def. F): T = codigo "POWER UP" del titulo ya puesto (B(0x4080A5) = 0xFF, 0x1C312: st ($a5,A5)); leyenda 0x1C412.
///   FourPlayers     (def. F): T = union parcial de P3 / P4 (inicio 0x4A0002 bits 6 / 7): con credito entran en la pantalla de inicio y en el menu de
///                   modo (solo modo de credito 0, como P2) y gastan 1 credito; estado propio en 0xF00020 / 0xF00030. Todavia sin entidad, sprites, puntaje
///                   ni union a mitad de ronda (ver ExtrasPort.md, 4 jugadores). F = el juego de 2 jugadores de siempre (las validaciones contra MAME usan F).
///   PlayerReady     (def. F): T = "Player N Ready!" de cada jugador unido (B(0x407118 + j) == 2) en la seleccion de modo y el pre-nivel 1,
///                   fila de "ORIGINAL GAME" (Game.PintarLeyendasListo). FourPlayers=F: P1 / P2; T: tambien P3 / P4.
///   Fps             (def. 60): 60 a 240 (logica a 60 Hz; con Fps > 60 el dibujo interpola).
///                   Fuera de rango o no numerico: Completar reescribe la linea como Fps=60 y Leer la relee.
///   (Menu de Opciones, TAB en el titulo: Opciones.cs; cada cambio se guarda con Guardar. Fps solo 60 / 120 / 144 / 240 desde el menu.)
///   SHOWFPS         (def. F): T = ventana: "- XX Fps" en el titulo; pantalla completa: FPS arriba a la izquierda (amarillo, alpha 80%).
///                   F = titulo sin Fps y nada en pantalla. Invalido: se reescribe SHOWFPS=F.
/// </summary>
public sealed class Configuracion
{
    public const string Archivo = "Bubblememories.cfg";
    public bool WaitAMoment = false;
    public bool BlackBackground = false;
    public string Language = "english";
    public int SoundVolume = 80;
    public int MusicVolume = 80;
    public int LivesAtStart = 3;
    public bool ClassicMusic = false;
    public bool SuperMode = false;
    public bool OriginalMode = false;
    public bool PowerUpMode = false;
    public bool FourPlayers = false;
    /// <summary>PlayerReady (def. F): T = leyendas "Player N Ready!" (Game.LeyendasListo) en la seleccion de modo y el pre-nivel 1. Solo ventana.</summary>
    public bool PlayerReady = false;
    /// <summary>FullScreen (def. NO): NO = ventana x3; ORIGINAL = pantalla completa con aspecto original; WIDESCREEN = como ORIGINAL, y en los niveles las barras laterales continuan solo el marco del nivel (pared de la capa de pivote, con su patron; sin sprites ni HUD). Solo ventana.</summary>
    public string FullScreen = "NO";
    /// <summary>Fps (def. 60): 60 a 240. La logica sigue a 60 Hz; con Fps > 60 el dibujo interpola. Fuera de rango o no numerico: Completar reescribe la linea con 60
    /// y Leer la relee.</summary>
    public int Fps = 60;
    public const int FpsMin = 60, FpsMax = 240;
    /// <summary>SHOWFPS (def. F): T = FPS de dibujo en el titulo (ventana) o arriba a la izquierda (pantalla completa). Solo ventana.</summary>
    public bool ShowFps = false;
    /// <summary>Filters (def. NONE): filtros de pantalla (menu SCREEN > FILTERS). Lista separada por comas o NONE. Solo ventana.</summary>
    public string Filters = "NONE";

    // --- Net Play (LAN, lockstep). Se configuran desde el menu OPCIONES > NET PLAY; al iniciar sesion el juego se reinicia con --net-host/--net-join.
    /// <summary>OFF, HOST o JOIN.</summary>
    public string NetMode = "OFF";
    /// <summary>IP del host al que unirse (modo JOIN).</summary>
    public string NetIP = "127.0.0.1";
    /// <summary>Puerto UDP (HOST y JOIN).</summary>
    public int NetPort = 7000;
    /// <summary>Retardo de entrada en frames (0..4). En LAN se recomienda 2.</summary>
    public int NetDelay = 2;

    /// <summary>Contenido del archivo que crea --ventana si no existe (y valor de cada clave que falte).</summary>
    public static readonly (string Clave, string Valor)[] Plantilla =
    {
        ("BlackBackground", "F"), ("WaitAMoment", "F"), ("SoundVolume", "80"), ("MusicVolume", "80"),
        ("LivesAtStart", "3"), ("ClassicMusic", "F"), ("SuperMode", "F"), ("OriginalMode", "F"), ("PowerUpMode", "F"), ("FourPlayers", "F"),
        ("FullScreen", "NO"), ("Fps", "60"), ("PlayerReady", "F"), ("SHOWFPS", "F"), ("Filters", "NONE"),
        ("NetMode", "OFF"), ("NetIP", "127.0.0.1"), ("NetPort", "7000"), ("NetDelay", "2"),
    };

    public static Configuracion Leer() => Leer(Path.Combine(AppContext.BaseDirectory, Archivo));

    /// <summary>Solo --ventana: crea el archivo con Plantilla si no existe; si existe agrega al final las claves que falten. Errores de disco: se ignoran.</summary>
    public static void Completar() => Completar(Path.Combine(AppContext.BaseDirectory, Archivo));

    public static void Completar(string ruta)
    {
        try
        {
            if (!File.Exists(ruta)) { File.WriteAllLines(ruta, Plantilla.Select(p => $"{p.Clave}={p.Valor}")); return; }
            Corregir(ruta);
            string[] lineas = File.ReadAllLines(ruta);
            var hay = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string linea in lineas) { int i = linea.IndexOf('='); if (i > 0) hay.Add(linea[..i].Trim()); }
            var faltan = Plantilla.Where(p => !hay.Contains(p.Clave)).Select(p => $"{p.Clave}={p.Valor}").ToList();
            if (faltan.Count == 0) return;
            string texto = File.ReadAllText(ruta);
            string pre = texto.Length > 0 && !texto.EndsWith('\n') ? Environment.NewLine : "";
            File.AppendAllText(ruta, pre + string.Join(Environment.NewLine, faltan) + Environment.NewLine);
        }
        catch (Exception) { }
    }

    /// <summary>Menu de Opciones (Opciones.cs): cambia el valor de UNA clave sin tocar el resto del archivo (comentarios y claves ajenas quedan como estan).
    /// Antes pasa por Completar (crea el archivo / agrega claves que falten / corrige invalidos). Clave ausente: se agrega al final. Errores de disco: se ignoran.</summary>
    public static void Guardar(string clave, string valor)
    {
        try
        {
            string ruta = Path.Combine(AppContext.BaseDirectory, Archivo);
            Completar(ruta);
            string[] lineas = File.Exists(ruta) ? File.ReadAllLines(ruta) : Array.Empty<string>();
            var l = new List<string>(lineas);
            int k = l.FindIndex(x => { int i = x.IndexOf('='); return i > 0 && x[..i].Trim().Equals(clave, StringComparison.OrdinalIgnoreCase); });
            if (k >= 0) { int i = l[k].IndexOf('='); l[k] = l[k][..i].TrimEnd() + "=" + valor; }
            else l.Add(clave + "=" + valor);
            File.WriteAllLines(ruta, l);
        }
        catch (Exception) { }
    }

    public static Configuracion Leer(string ruta)
    {
        var c = new Configuracion();
        string[] lineas;
        Corregir(ruta); // valores invalidos: se reescribe la linea con el default de Plantilla; despues se lee (una sola vez)
        try { if (!File.Exists(ruta)) return c; lineas = File.ReadAllLines(ruta); }
        catch (Exception) { return c; }
        foreach (string linea in lineas)
        {
            int i = linea.IndexOf('=');
            if (i <= 0) continue;
            string clave = linea[..i].Trim();
            if (clave.Equals("Language", StringComparison.OrdinalIgnoreCase))
            {
                string idioma = linea[(i + 1)..].Trim().ToLowerInvariant();
                if (idioma == "english" || idioma == "spanish") c.Language = idioma;
                continue;
            }
            if (clave.Equals("SoundVolume", StringComparison.OrdinalIgnoreCase)) { c.SoundVolume = Entero(linea[(i + 1)..], 0, 100, 80); continue; }
            if (clave.Equals("MusicVolume", StringComparison.OrdinalIgnoreCase)) { c.MusicVolume = Entero(linea[(i + 1)..], 0, 100, 80); continue; }
            if (clave.Equals("LivesAtStart", StringComparison.OrdinalIgnoreCase)) { c.LivesAtStart = Entero(linea[(i + 1)..], 1, 99, 3); continue; }
            if (clave.Equals("ClassicMusic", StringComparison.OrdinalIgnoreCase)) { bool? vcm = Booleano(linea[(i + 1)..]); if (vcm != null) c.ClassicMusic = vcm.Value; continue; }
            if (clave.Equals("Fps", StringComparison.OrdinalIgnoreCase)) { c.Fps = Entero(linea[(i + 1)..], FpsMin, FpsMax, 60); continue; }
            if (clave.Equals("FullScreen", StringComparison.OrdinalIgnoreCase))
            {
                string fs = linea[(i + 1)..].Trim().ToUpperInvariant();
                if (fs == "NO" || fs == "ORIGINAL" || fs == "WIDESCREEN") c.FullScreen = fs;
                else Console.WriteLine("FullScreen desconocido '" + fs + "': se usa NO");
                continue;
            }
            if (clave.Equals("Filters", StringComparison.OrdinalIgnoreCase)) { string fv = linea[(i + 1)..].Trim(); c.Filters = fv.Length == 0 ? "NONE" : fv; continue; }
            if (clave.Equals("NetMode", StringComparison.OrdinalIgnoreCase)) { string m = linea[(i + 1)..].Trim().ToUpperInvariant(); if (m == "OFF" || m == "HOST" || m == "JOIN") c.NetMode = m; continue; }
            if (clave.Equals("NetIP", StringComparison.OrdinalIgnoreCase)) { string ip = linea[(i + 1)..].Trim(); if (ip.Length > 0) c.NetIP = ip; continue; }
            if (clave.Equals("NetPort", StringComparison.OrdinalIgnoreCase)) { c.NetPort = Entero(linea[(i + 1)..], 1, 65535, 7000); continue; }
            if (clave.Equals("NetDelay", StringComparison.OrdinalIgnoreCase)) { c.NetDelay = Entero(linea[(i + 1)..], 0, 4, 2); continue; }
            bool? v = Booleano(linea[(i + 1)..]);
            if (v == null) continue;
            if (clave.Equals("WaitAMoment", StringComparison.OrdinalIgnoreCase)) c.WaitAMoment = v.Value;
            else if (clave.Equals("BlackBackground", StringComparison.OrdinalIgnoreCase)) c.BlackBackground = v.Value;
            else if (clave.Equals("SuperMode", StringComparison.OrdinalIgnoreCase)) c.SuperMode = v.Value;
            else if (clave.Equals("OriginalMode", StringComparison.OrdinalIgnoreCase)) c.OriginalMode = v.Value;
            else if (clave.Equals("PowerUpMode", StringComparison.OrdinalIgnoreCase)) c.PowerUpMode = v.Value;
            else if (clave.Equals("FourPlayers", StringComparison.OrdinalIgnoreCase)) c.FourPlayers = v.Value;
            else if (clave.Equals("PlayerReady", StringComparison.OrdinalIgnoreCase)) c.PlayerReady = v.Value;
            else if (clave.Equals("SHOWFPS", StringComparison.OrdinalIgnoreCase)) c.ShowFps = v.Value;
        }
        return c;
    }

    /// <summary>Valida el valor de una clave: true/false; null si la clave no se valida aqui (desconocida).</summary>
    static bool? EsValido(string clave, string valor)
    {
        switch (clave.ToLowerInvariant())
        {
            case "soundvolume": case "musicvolume": return Entero(valor, 0, 100, -1) >= 0;
            case "livesatstart": return Entero(valor, 1, 99, -1) >= 0;
            case "fps": return Entero(valor, FpsMin, FpsMax, -1) >= 0;
            case "netport": return Entero(valor, 1, 65535, -1) >= 0;
            case "netdelay": return Entero(valor, 0, 4, -1) >= 0;
            case "language": { string l = valor.Trim().ToLowerInvariant(); return l == "english" || l == "spanish"; }
            case "fullscreen": { string f = valor.Trim().ToUpperInvariant(); return f == "NO" || f == "ORIGINAL" || f == "WIDESCREEN"; }
            case "netmode": { string m = valor.Trim().ToUpperInvariant(); return m == "OFF" || m == "HOST" || m == "JOIN"; }
            case "waitamoment": case "blackbackground": case "supermode": case "originalmode": case "powerupmode": case "fourplayers": case "playerready": case "showfps": case "classicmusic":
                return Booleano(valor) != null;
            default: return null;
        }
    }

    /// <summary>Por cada linea Clave=Valor con valor invalido: reescribe SOLO esa linea como Clave=default (Plantilla) y guarda el archivo una vez.
    /// Sin default en Plantilla (ej. Language): la linea queda igual y solo avisa. Errores de disco: se ignoran.</summary>
    static void Corregir(string ruta)
    {
        try
        {
            if (!File.Exists(ruta)) return;
            string[] lineas = File.ReadAllLines(ruta);
            bool cambio = false;
            for (int k = 0; k < lineas.Length; k++)
            {
                int j = lineas[k].IndexOf('=');
                if (j <= 0) continue;
                string clave = lineas[k][..j].Trim(), valor = lineas[k][(j + 1)..];
                if (EsValido(clave, valor) != false) continue;
                int p = Array.FindIndex(Plantilla, x => x.Clave.Equals(clave, StringComparison.OrdinalIgnoreCase));
                if (p < 0) { Console.WriteLine(clave + " invalido '" + valor.Trim() + "': sin default en la plantilla, la linea queda igual"); continue; }
                Console.WriteLine(clave + " invalido '" + valor.Trim() + "': se escribe " + clave + "=" + Plantilla[p].Valor);
                lineas[k] = Plantilla[p].Clave + "=" + Plantilla[p].Valor; cambio = true;
            }
            if (cambio) File.WriteAllLines(ruta, lineas);
        }
        catch (Exception) { }
    }

    // min..max; "+50", "-0" valen; fuera de rango, vacio o no numerico: def (como siempre)
    static int Entero(string s, int min, int max, int def) =>
        int.TryParse(s.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= min && n <= max ? n : def;

    static bool? Booleano(string s) => s.Trim().ToLowerInvariant() switch
    {
        "t" or "true" => true,
        "f" or "false" => false,
        _ => null,
    };
}
