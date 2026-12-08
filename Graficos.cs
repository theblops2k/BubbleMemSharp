using System.IO.Compression;

namespace BubbleMemories.Port;

/// <summary>Carga de los graficos desde el juego de ROMs (bubblem.zip). No estan en la ROM del programa.</summary>
public static class Graficos
{
    /// <summary>Carpeta de las ROMs: "Roms" junto al ejecutable (pedido del usuario). Debe tener bubblem.zip y, opcional, "eeprom"
    /// (128 bytes, como el nvram de MAME); sin "eeprom" se usa bubblem.nv del zip.</summary>
    public static string Carpeta => Path.Combine(AppContext.BaseDirectory, "Roms");
    public static string Zip => Path.Combine(Carpeta, "bubblem.zip");

    /// <summary>Programa del 68EC020 (2 MB): e21-21.20, e21-20.19, e21-19.18, e21-18.17 intercaladas de a un byte (comprobado igual al volcado
    /// de MAME bubblem_maincpu.bin).</summary>
    public static byte[] Programa(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        string[] n = { "e21-21.20", "e21-20.19", "e21-19.18", "e21-18.17" };
        var p = n.Select(x => Leer(z, x)).ToArray();
        var g = new byte[p[0].Length * 4];
        for (int i = 0; i < p[0].Length; i++) for (int k = 0; k < 4; k++) g[4 * i + k] = p[k][i];
        return g;
    }

    public static byte[] Eeprom()
    {
        string f = Path.Combine(Carpeta, "eeprom");
        if (File.Exists(f)) return File.ReadAllBytes(f);
        // bubblem.nv del zip tiene EXACTAMENTE los mismos datos que el nvram de MAME, pero con los bytes de cada palabra en el orden
        // contrario (EV-315): se dan vuelta para devolverlo en el mismo formato que "eeprom".
        using var z = ZipFile.OpenRead(Zip);
        byte[] nv = Leer(z, "bubblem.nv"), r = new byte[nv.Length];
        for (int i = 0; i < nv.Length; i++) r[i] = nv[i ^ 1];
        return r;
    }

    /// <summary>Sprites: e21-02.rom en los bytes pares y e21-01.rom en los impares (4 MB). Tile de 16 x 16 = 128 bytes, 8 por fila, 4 bits por
    /// pixel, el pixel de la izquierda en el nibble bajo de cada byte. Comprobado con el cartel "CREDIT 0" (tiles 0x64..0x67, EV-310).
    /// (El volcado Original\roms\bubblem_gfx\region_sprites.bin esta en otro orden y no sirve para esto.)</summary>
    public static byte[] Sprites(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        byte[] par = Leer(z, "e21-02.rom"), impar = Leer(z, "e21-01.rom");
        var g = new byte[par.Length * 2];
        for (int i = 0; i < par.Length; i++) { g[2 * i] = par[i]; g[2 * i + 1] = impar[i]; }
        return g;
    }

    /// <summary>Tiles de las capas: e21-07.rom en los bytes pares y e21-06.rom en los impares (2 MB). Tile de 16 x 16 = 128 bytes, 8 por
    /// fila, 4 bits por pixel; dentro de cada grupo de 4 bytes el orden es 0, 2, 1, 3 y el pixel de la izquierda va en el nibble bajo
    /// (comprobado con el logo de TAITO contra MAME, EV-312). PENDIENTE: los 2 bits altos (e21-05.rom).</summary>
    public static byte[] Tiles(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        byte[] par = Leer(z, "e21-07.rom"), impar = Leer(z, "e21-06.rom");
        var g = new byte[par.Length * 2];
        for (int i = 0; i < par.Length; i++) { g[2 * i] = par[i]; g[2 * i + 1] = impar[i]; }
        return g;
    }

    /// <summary>2 bits altos de los tiles: e21-05.rom, 64 bytes por tile, 4 por fila. Bit 4 del pixel x: byte 0 (x 0..7) o 2 (x 8..15), bit x &amp; 7;
    /// bit 5: bytes 1 / 3 igual (EV-317; bit 4 comprobado con las nubes del titulo, bit 5 supuesto por simetria [?]).</summary>
    public static byte[] TilesAltos(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        return Leer(z, "e21-05.rom");
    }

    static byte[] Leer(ZipArchive z, string nombre)
    {
        var e = z.GetEntry(nombre) ?? throw new FileNotFoundException(nombre);
        using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms);
        return ms.ToArray();
    }
}
