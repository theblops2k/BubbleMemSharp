namespace BubbleMemories.Port;

/// <summary>
/// Toque del port (solo --ventana, Language de Bubblememories.cfg = spanish): textos de la demo explicada (tutorial), marcadores "1P" / "2P"
/// y cartel "CREDIT n" -> "CREDITO n".
/// Los textos del tutorial NO son cadenas: son dibujos ya armados en los graficos de sprites (letra proporcional, tiles 0x2D2C..0x2DEA y el
/// cartel "Technique N" 0x26A6..0x26C9). Cada cuadro (0x81A2) apunta con L(+8) / L(+0x10) de su ficha (tabla L(0x823E + 4 region)) a un
/// descriptor de la ROM: B filas - 1, B columnas - 1, W dx, W dy, W piezas - 1 y los tiles por columnas. Aca se arma, sobre COPIAS de la ROM
/// y de los graficos, un juego de tiles nuevos (agregados al final de los graficos) con el texto en espanol dibujado con la fuente 8 x 8 de
/// la ROM (0x1198D8, la misma de la intro) y se apuntan los descriptores a esos tiles. Mismo tamano de cuadro, misma posicion, mismo color
/// (pen 5 normal, 0xA / 0xB / 0xC resaltado, 9 sombra, como el original). "1P" / "2P": tiles 0x40 / 0x41 (fuente de sprites, 2 letras
/// de 8 x 8 arriba) pasan a "J1" / "J2". La RAM emulada cambia solo en los numeros de tile de esos sprites (solo --ventana).
/// Sin acentos ni enie (pedido del usuario). Cualquier fallo: se usan la ROM y los graficos originales (ingles).
/// </summary>
public static class TextoTutorial
{
    const int PenNormal = 5, PenSombra = 9;

    /// <summary>Renglon de un cuadro: texto y resaltados (palabra, pen) dentro del renglon.</summary>
    sealed record Renglon(string Texto, params (string palabra, int pen)[] Marcas);

    /// <summary>Cuadros 0..8 de la tabla de la region 0 / 2 / 3 (0x8316); se comprueba el descriptor del primer texto antes de usarlo.</summary>
    static readonly Dictionary<int, (uint desc1, Renglon[] renglones)> Cuadros = new()
    {
        // 0: "Blow bubbles to coop enemies in them, and"
        [0] = (0x3ED84, new[] { new Renglon("atrapa enemigos en burbujas, y", ("enemigos", 0xC), ("burbujas", 0xA)) }),
        // 1: "with horns or fins, crush the bubbles!"
        [1] = (0x3EDB8, new[] { new Renglon("con cuernos o aletas, revientalas!", ("cuernos o aletas", 0xB)) }),
        // 2: "By crushing bubbles in a lump, / higher points can be scored!!"
        [2] = (0x3EDEC, new[] { new Renglon("reventando muchas juntas,"), new Renglon("ganas mas puntos!!", ("ganas mas puntos!!", 0xC)) }),
        // 3: "It is possible to jump even on bubbles!"
        [3] = (0x3EE28, new[] { new Renglon("puedes saltar sobre las burbujas!", ("saltar", 0xB), ("sobre las burbujas", 0xA)) }),
        // 4: "When keeping the bubble button pushed / for a while, the fins become bright, and"
        [4] = (0x3EE90, new[] { new Renglon("si dejas apretado el boton burbuja,", ("boton burbuja", 0xA)),
                                new Renglon("las aletas brillan, y", ("aletas", 0xB)) }),
        // 5: "giant bubbles can be belched!"
        [5] = (0x3EEE8, new[] { new Renglon("lanzas burbujas gigantes!", ("burbujas gigantes", 0xB)) }),
        // 6: "Coop enemies in a giant bubble / in a lump, and"
        [6] = (0x3EF0A, new[] { new Renglon("atrapa enemigos juntos en", ("enemigos", 0xC)), new Renglon("una burbuja gigante, y") }),
        // 7: "by crushing the giant bubble, / more higher points can be scored!!"
        [7] = (0x3EF46, new[] { new Renglon("reventando la burbuja gigante,"), new Renglon("ganas aun mas puntos!!", ("ganas aun mas puntos!!", 0xA)) }),
        // 8: "By defeating all enemies, / a round can be cleared!"
        [8] = (0x3EE5C, new[] { new Renglon("vence a los enemigos", ("los enemigos", 0xC)), new Renglon("y superas la ronda!", ("y superas la ronda!", 0xB)) }),
    };

    /// <summary>Carteles "Technique N" (sprites 0x4C5 / 0x4C6 / 0x4C7): descriptor, primer tile original y texto.</summary>
    static readonly (uint desc, ushort tile0, string texto)[] Titulos =
    {
        (0x3D812, 0x26A6, "tecnica 1"), (0x3D832, 0x26B2, "tecnica 2"), (0x3D852, 0x26BE, "tecnica 3"),
    };

    /// <summary>ROM y graficos de sprites para --ventana. Con otro idioma, o si algo falla, devuelve los originales.</summary>
    public static (byte[] rom, byte[] sprites) Aplicar(string idioma, byte[] rom, byte[] sprites)
    {
        if (idioma != "spanish") return (rom, sprites);
        try
        {
            var r = (byte[])rom.Clone();
            var nuevos = new List<byte[]>();               // tiles nuevos (128 bytes c/u), numerados desde sprites.Length / 128
            int baseTile = sprites.Length / 128;
            var s = (byte[])sprites.Clone();
            Marcador(r, s, 0x40, '1');                     // "1P" -> "J1"
            Marcador(r, s, 0x41, '2');                     // "2P" -> "J2"
            Credito(r, s, nuevos, baseTile);               // "CREDIT n" -> "CREDITO n" (el digito 8 px a la derecha)
            uint tabla = L(r, 0x823E + 4u * W(r, 0xFFFFE));
            foreach (var (n, (desc1, renglones)) in Cuadros)
            {
                uint a3 = tabla + 20u * (uint)n;
                if (L(r, a3 + 8) != desc1) continue;       // otra region / otra ROM: queda el original
                var piezas = new List<(uint desc, int x, int y)> { (desc1, (short)W(r, a3 + 4), (short)W(r, a3 + 6)) };
                uint d2 = L(r, a3 + 0x10);
                if (d2 != 0x4DECC) piezas.Add((d2, (short)W(r, a3 + 0x0C), (short)W(r, a3 + 0x0E)));   // 0x4DECC = pieza vacia
                Cuadro(r, s, nuevos, baseTile, piezas, renglones);
            }
            foreach (var (desc, tile0, texto) in Titulos)
                if (r[desc] == 1 && r[desc + 1] == 5 && W(r, desc + 8) == tile0) Titulo(r, s, nuevos, baseTile, desc, texto);
            if (baseTile + nuevos.Count > 0x10000) return (rom, sprites);
            var o = new byte[s.Length + 128 * nuevos.Count];
            Array.Copy(s, o, s.Length);
            for (int i = 0; i < nuevos.Count; i++) Array.Copy(nuevos[i], 0, o, s.Length + 128 * i, 128);
            return (r, o);
        }
        catch (Exception) { return (rom, sprites); }       // sin traduccion: ingles
    }

    static ushort W(byte[] b, uint a) => (ushort)(b[a] << 8 | b[a + 1]);
    static uint L(byte[] b, uint a) => (uint)(W(b, a) << 16 | W(b, a + 2));

    /// <summary>Pixel (x, y) del caracter c de la fuente 8 x 8 de la ROM (0x1198D8 + 32 c; pixel x = nibble x de la palabra larga de la fila).
    /// Pen 2 = letra, 7 = sombra, 0 = vacio.</summary>
    static int Fuente(byte[] rom, char c, int x, int y) => (int)(L(rom, 0x1198D8 + 32u * (byte)c + 4u * (uint)y) >> (4 * x)) & 15;

    static void Pon(byte[] tiles, int t, int x, int y, int pen)
    {
        int i = t * 128 + 8 * y + (x >> 1);
        tiles[i] = (x & 1) == 0 ? (byte)((tiles[i] & 0xF0) | pen) : (byte)((tiles[i] & 0x0F) | (pen << 4));
    }

    static int Lee(byte[] tiles, int t, int x, int y) => (tiles[t * 128 + 8 * y + (x >> 1)] >> (4 * (x & 1))) & 15;

    /// <summary>Tile de 2 letras de la fuente de sprites (filas 0..7): "J" + digito, mismos pens (2 / 7) que el original.</summary>
    static void Marcador(byte[] rom, byte[] spr, int tile, char digito)
    {
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 16; x++)
                Pon(spr, tile, x, y, Fuente(rom, x < 8 ? 'j' : digito, x & 7, y));
    }

    /// <summary>Cartel de creditos: sprites 0x200 + n (n = 0..9, 0x1BB50) = una pieza, cuadro 1 x 4 (0x333EA + 16 n) con los tiles 0x64 "CR",
    /// 0x65 "ED", 0x66 "IT" y 0x67 + n (" n": digito en la mitad derecha). Pasa a 1 x 5: 0x64, 0x65, 0x66, tile nuevo "O " y tile nuevo "n "
    /// (digito de 0x67 + n corrido a la mitad izquierda) = "CREDITO n", mismo dx (-32): el digito queda 8 px a la derecha (x 64..71 del cartel,
    /// la O en 48..55). Los cuadros no entran en su lugar (16 -> 18 bytes): se escriben en el relleno 0xFF del final de la ROM (0x1FFE00) y se
    /// apunta L(piezas + 2). No se tocan los tiles 0x64..0x70 (los usa solo este cartel; 0x20A "ENJOY" de la region 2 queda igual).</summary>
    static void Credito(byte[] rom, byte[] spr, List<byte[]> nuevos, int baseTile)
    {
        const uint destino = 0x1FFE00;
        if (rom.Length < 0x200000) return;
        for (uint i = 0; i < 10 * 18; i++) if (rom[destino + i] != 0xFF) return;   // relleno ocupado: queda "CREDIT"
        uint tabla = L(rom, 0x105C44), a1 = 0;
        var piezas = new uint[10];
        for (uint n = 0; n < 10; n++)                      // se comprueba todo antes de tocar nada
        {
            uint a4 = L(rom, tabla + 4 * (0x200 + n));
            a1 = L(rom, a4 + 2);
            if (W(rom, a4) != 0 || rom[a1] != 0 || rom[a1 + 1] != 3 || W(rom, a1 + 6) != 3 || W(rom, a1 + 8) != 0x64
                || W(rom, a1 + 10) != 0x65 || W(rom, a1 + 12) != 0x66 || W(rom, a1 + 14) != 0x67 + n) return;
            piezas[n] = a4;
        }
        var o = new byte[128];
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) Pon(o, 0, x, y, Fuente(rom, 'O', x, y));
        int tileO = baseTile + nuevos.Count; nuevos.Add(o);
        for (uint n = 0; n < 10; n++)
        {
            var d = new byte[128];
            for (int y = 0; y < 16; y++) for (int x = 0; x < 8; x++) Pon(d, 0, x, y, Lee(spr, 0x67 + (int)n, x + 8, y));
            int tileD = baseTile + nuevos.Count; nuevos.Add(d);
            uint c = destino + 18 * n, viejo = L(rom, piezas[n] + 2);
            rom[c] = 0; rom[c + 1] = 4;                    // 1 fila, 5 columnas
            for (uint k = 2; k < 6; k++) rom[c + k] = rom[viejo + k];   // dx (-32), dy (-15) del original
            int[] t = { 4, 0x64, 0x65, 0x66, tileO, tileD };            // piezas - 1 y tiles
            for (int k = 0; k < t.Length; k++) { rom[c + 6 + 2 * k] = (byte)(t[k] >> 8); rom[c + 7 + 2 * k] = (byte)t[k]; }
            uint p = piezas[n] + 2;
            rom[p] = (byte)(c >> 24); rom[p + 1] = (byte)(c >> 16); rom[p + 2] = (byte)(c >> 8); rom[p + 3] = (byte)c;
        }
    }

    /// <summary>Dibuja los renglones centrados en el lienzo comun de las piezas (16 px por renglon, letra en las filas 4..11) y reparte el
    /// lienzo en tiles nuevos por pieza, con el mismo orden por columnas del descriptor.</summary>
    static void Cuadro(byte[] rom, byte[] spr, List<byte[]> nuevos, int baseTile, List<(uint desc, int x, int y)> piezas, Renglon[] renglones)
    {
        var rect = piezas.Select(p => (p.desc, x0: p.x + (short)W(rom, p.desc + 2), y0: p.y + (short)W(rom, p.desc + 4),
                                       filas: rom[p.desc] + 1, cols: rom[p.desc + 1] + 1)).ToList();
        foreach (var q in rect)
            if (W(rom, q.desc + 6) != q.filas * q.cols - 1) throw new InvalidOperationException("TextoTutorial: descriptor raro");
        int lx = rect.Min(q => q.x0), ly = rect.Min(q => q.y0);
        int ancho = rect.Max(q => q.x0 + 16 * q.cols) - lx, alto = rect.Max(q => q.y0 + 16 * q.filas) - ly;
        if (renglones.Length * 16 > alto) throw new InvalidOperationException("TextoTutorial: renglones de mas");
        var lienzo = new int[ancho, alto];
        for (int k = 0; k < renglones.Length; k++)
        {
            string t = renglones[k].Texto;
            if (t.Length * 8 > ancho) throw new InvalidOperationException("TextoTutorial: renglon largo: " + t);
            var pen = Enumerable.Repeat(PenNormal, t.Length).ToArray();
            foreach (var (p, c) in renglones[k].Marcas)
            {
                int i = t.IndexOf(p, StringComparison.Ordinal);
                if (i < 0) throw new InvalidOperationException("TextoTutorial: marca no encontrada: " + p);
                for (int j = 0; j < p.Length; j++) pen[i + j] = c;
            }
            int x0 = (ancho - 8 * t.Length) / 2, y0 = 16 * k + 4;
            for (int i = 0; i < t.Length; i++)
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int f = Fuente(rom, t[i], x, y);
                        if (f != 0) lienzo[x0 + 8 * i + x, y0 + y] = f == 7 ? PenSombra : pen[i];
                    }
        }
        foreach (var q in rect)
            for (int c = 0; c < q.cols; c++)
                for (int f = 0; f < q.filas; f++)
                {
                    var tile = new byte[128];
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 16; x++)
                            Pon(tile, 0, x, y, lienzo[q.x0 - lx + 16 * c + x, q.y0 - ly + 16 * f + y]);
                    int num = baseTile + nuevos.Count; nuevos.Add(tile);
                    uint a = q.desc + 8 + 2u * (uint)(c * q.filas + f);
                    rom[a] = (byte)(num >> 8); rom[a + 1] = (byte)num;
                }
    }

    /// <summary>Cartel "Technique N" (2 x 6 tiles): borra la letra (pens 1 / 2 de las filas 8..23) con el fondo mas cercano de la fila y
    /// escribe el texto con la fuente 8 x 8 estirada al doble de alto (pen 2 letra, 1 sombra, como el original).</summary>
    static void Titulo(byte[] rom, byte[] spr, List<byte[]> nuevos, int baseTile, uint desc, string texto)
    {
        const int filas = 2, cols = 6, ancho = 16 * cols, alto = 16 * filas;
        var lienzo = new int[ancho, alto];
        for (int c = 0; c < cols; c++)
            for (int f = 0; f < filas; f++)
            {
                int t = W(rom, desc + 8 + 2u * (uint)(c * filas + f));
                for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) lienzo[16 * c + x, 16 * f + y] = Lee(spr, t, x, y);
            }
        for (int y = 8; y < 24; y++)
        {
            // fondo de la fila: el pen (3..6) mas comun en el centro del cartel (el borde usa otros pens)
            var centro = Enumerable.Range(ancho / 8, ancho * 3 / 4).Select(x => lienzo[x, y]).Where(p => p > 2).ToList();
            int fondo = centro.Count == 0 ? 3 : centro.GroupBy(p => p).OrderByDescending(q => q.Count()).First().Key;
            for (int x = 0; x < ancho; x++)                // pens 1 / 2 solo estan en la letra (el cartel usa 3..6)
                if (lienzo[x, y] == 1 || lienzo[x, y] == 2) lienzo[x, y] = fondo;
        }
        if (texto.Length * 8 > ancho - 16) throw new InvalidOperationException("TextoTutorial: titulo largo: " + texto);
        int x0 = (ancho - 8 * texto.Length) / 2;
        for (int i = 0; i < texto.Length; i++)
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 8; x++)
                {
                    int f = Fuente(rom, texto[i], x, y >> 1);
                    if (f != 0) lienzo[x0 + 8 * i + x, 8 + y] = f == 7 ? 1 : 2;
                }
        for (int c = 0; c < cols; c++)
            for (int f = 0; f < filas; f++)
            {
                var tile = new byte[128];
                for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) Pon(tile, 0, x, y, lienzo[16 * c + x, 16 * f + y]);
                int num = baseTile + nuevos.Count; nuevos.Add(tile);
                uint a = desc + 8 + 2u * (uint)(c * filas + f);
                rom[a] = (byte)(num >> 8); rom[a + 1] = (byte)num;
            }
    }
}
