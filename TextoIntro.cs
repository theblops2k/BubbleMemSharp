namespace BubbleMemories.Port;

/// <summary>
/// Toque del port (solo --ventana, Language de Bubblememories.cfg): traduccion del texto de la intro de mundo (WorldIntroScene,
/// PrintText(L(0xA7B18 + 4 * W(0x40C240)))). La ROM no se toca: se arma un bloque con el MISMO formato que lee PrintText
/// (x, y, attr, caracteres hasta 0; 0x0A = renglon siguiente; 0xFF = fin) y PrintText lo lee en lugar de la ROM.
/// Cadenas de la ROM (indice W(0x40C240)): 0 = 0xA7B28 historia (antes de la ronda 1), 1 y 3 = 0xA7DE1 practica,
/// 2 = 0xA7C6A otra historia. Base: x=2, renglones de 36 columnas cada 2 filas; encima, palabras marcadas con attr 2 y
/// "good luck !" con attr 1. Sin acentos ni enie (pedido del usuario); solo minusculas y , . ! ? como el original.
/// </summary>
public static class TextoIntro
{
    const int Ancho = 36;

    /// <summary>(idioma, direccion de la cadena en la ROM) -> bloque traducido. Sin entrada: se usa la ROM (ingles).</summary>
    public static readonly Dictionary<(string, uint), byte[]> Traducciones = new()
    {
        [("spanish", 0xA7B28)] = Armar(3,
            new[] { "el unico camino que les queda a los",       // texto pedido por el usuario (sin acentos ni signos de apertura)
                    "dos que se han transformado en",
                    "dragones burbuja es emprender un",
                    "viaje hacia la torre del arcoiris.",
                    "cuando podran volver a tener",
                    "forma humana?",
                    "buena suerte!" },
            (2, "dragones burbuja", 2), (3, "torre del arcoiris", 2), (6, "buena suerte!", 1)),
        [("spanish", 0xA7DE1)] = Armar(6,
            new[] { "antes de jugar en el modo historia,",
                    "domina las operaciones basicas !",
                    "buena suerte !" },
            (1, "las operaciones basicas", 2), (2, "buena suerte !", 1)),
        [("spanish", 0xA7C6A)] = Armar(2,
            new[] { "por los dos que partieron de viaje",
                    "hacia la nueva torre, la gente de",
                    "la isla arco iris",
                    "esta suplicando.",
                    "ahora, podran traer la paz a la",
                    "gente destruyendo al",
                    "super gran dragon oscuro ?",
                    "buena suerte !" },
            (1, "la nueva torre", 2), (4, "paz", 2), (6, "super gran dragon oscuro", 2), (7, "buena suerte !", 1)),
    };

    /// <summary>Bloque traducido para la cadena de la ROM en 'direccion', o null (usar la ROM).</summary>
    public static byte[]? Buscar(string idioma, uint direccion) =>
        Traducciones.TryGetValue((idioma, direccion), out var b) ? b : null;

    /// <summary>Texto base en x=2, fila y0 (renglones centrados en 36 columnas, separados por 0x0A 0x0A como en la ROM) y
    /// despues cada marca (renglon, palabra, attr) en su columna y fila.</summary>
    static byte[] Armar(int y0, string[] renglones, params (int renglon, string palabra, int attr)[] marcas)
    {
        var o = new List<byte>();
        var cent = renglones.Select(r =>
        {
            if (r.Length > Ancho) throw new InvalidOperationException("TextoIntro: renglon de mas de 36: " + r);
            int iz = (Ancho - r.Length) / 2;
            return new string(' ', iz) + r + new string(' ', Ancho - r.Length - iz);
        }).ToArray();
        o.Add(2); o.Add((byte)y0); o.Add(0);
        for (int i = 0; i < cent.Length; i++)
        {
            if (i > 0) { o.Add(0x0A); o.Add(0x0A); }
            foreach (char ch in cent[i]) o.Add((byte)ch);
        }
        o.Add(0);
        foreach (var (r, p, a) in marcas)
        {
            int col = cent[r].IndexOf(p, StringComparison.Ordinal);
            if (col < 0) throw new InvalidOperationException("TextoIntro: marca no encontrada: " + p);
            o.Add((byte)(2 + col)); o.Add((byte)(y0 + 2 * r)); o.Add((byte)a);
            foreach (char ch in p) o.Add((byte)ch);
            o.Add(0);
        }
        o.Add(0xFF);
        return o.ToArray();
    }
}
