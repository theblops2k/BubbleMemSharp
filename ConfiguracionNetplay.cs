namespace BubbleMemories.Port;

/// <summary>
/// Netplay.cfg junto al ejecutable (AppContext.BaseDirectory). Guarda las opciones de sala de NET PLAY para recordarlas entre partidas.
/// Lineas "Clave=Valor"; si falta el archivo se crea con defaults; si falta una clave se agrega; si un valor es invalido se usa (y reescribe) el default.
/// </summary>
public sealed class ConfiguracionNetplay
{
    public const string Archivo = "Netplay.cfg";

    public int Port = 7000;           // 1..65535
    public int Delay = 2;             // 0..4
    public int Lives = 3;             // 1..9
    public bool SuperMode = false;
    public bool OriginalMode = false;
    public bool PowerUpMode = false;
    public bool ClassicMusic = false;
    public byte Credits = 9;          // 1..9, 255 = INFINITE

    public static readonly (string Clave, string Valor)[] Plantilla =
    {
        ("Port", "7000"), ("Delay", "2"), ("LivesAtStart", "3"),
        ("SuperMode", "F"), ("OriginalMode", "F"), ("PowerUpMode", "F"),
        ("ClassicMusic", "F"), ("Credits", "9"),
    };

    public static ConfiguracionNetplay Leer() => Leer(Path.Combine(AppContext.BaseDirectory, Archivo));

    public static ConfiguracionNetplay Leer(string ruta)
    {
        var c = new ConfiguracionNetplay();
        Completar(ruta);
        string[] lineas;
        try { if (!File.Exists(ruta)) return c; lineas = File.ReadAllLines(ruta); }
        catch { return c; }
        foreach (string linea in lineas)
        {
            int i = linea.IndexOf('=');
            if (i <= 0) continue;
            string clave = linea[..i].Trim();
            string valor = linea[(i + 1)..].Trim();
            if (clave.Equals("Port", StringComparison.OrdinalIgnoreCase)) c.Port = Entero(valor, 1, 65535, 7000);
            else if (clave.Equals("Delay", StringComparison.OrdinalIgnoreCase)) c.Delay = Entero(valor, 0, 4, 2);
            else if (clave.Equals("LivesAtStart", StringComparison.OrdinalIgnoreCase)) c.Lives = Entero(valor, 1, 9, 3);
            else if (clave.Equals("SuperMode", StringComparison.OrdinalIgnoreCase)) c.SuperMode = Bool(valor, false);
            else if (clave.Equals("OriginalMode", StringComparison.OrdinalIgnoreCase)) c.OriginalMode = Bool(valor, false);
            else if (clave.Equals("PowerUpMode", StringComparison.OrdinalIgnoreCase)) c.PowerUpMode = Bool(valor, false);
            else if (clave.Equals("ClassicMusic", StringComparison.OrdinalIgnoreCase)) c.ClassicMusic = Bool(valor, false);
            else if (clave.Equals("Credits", StringComparison.OrdinalIgnoreCase)) c.Credits = ParseCredits(valor, 9);
        }
        return c;
    }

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
        catch { }
    }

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
        catch { }
    }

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
                string clave = lineas[k][..j].Trim(), valor = lineas[k][(j + 1)..].Trim();
                if (EsValido(clave, valor)) continue;
                int p = Array.FindIndex(Plantilla, x => x.Clave.Equals(clave, StringComparison.OrdinalIgnoreCase));
                if (p < 0) continue;
                lineas[k] = Plantilla[p].Clave + "=" + Plantilla[p].Valor; cambio = true;
            }
            if (cambio) File.WriteAllLines(ruta, lineas);
        }
        catch { }
    }

    static bool EsValido(string clave, string valor)
    {
        switch (clave.ToLowerInvariant())
        {
            case "port": return Entero(valor, 1, 65535, -1) >= 0;
            case "delay": return Entero(valor, 0, 4, -1) >= 0;
            case "livesatstart": return Entero(valor, 1, 9, -1) >= 0;
            case "supermode": case "originalmode": case "powerupmode": case "classicmusic": return BoolNullable(valor) != null;
            case "credits": return EsCreditsValido(valor);
            default: return true; // claves desconocidas se conservan
        }
    }

    static bool EsCreditsValido(string s)
    {
        s = s.Trim();
        if (s.Equals("INFINITE", StringComparison.OrdinalIgnoreCase)) return true;
        return Entero(s, 1, 9, -1) >= 0;
    }

    static byte ParseCredits(string s, byte def)
    {
        s = s.Trim();
        if (s.Equals("INFINITE", StringComparison.OrdinalIgnoreCase)) return 255;
        int n = Entero(s, 1, 9, -1);
        return n >= 0 ? (byte)n : def;
    }

    static int Entero(string s, int min, int max, int def) =>
        int.TryParse(s.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= min && n <= max ? n : def;

    static bool Bool(string s, bool def) => BoolNullable(s) ?? def;

    static bool? BoolNullable(string s) => s.Trim().ToLowerInvariant() switch
    {
        "t" or "true" => true,
        "f" or "false" => false,
        _ => null,
    };

    public static string CreditsTexto(byte c) => c == 255 ? "INFINITE" : c.ToString();
}
