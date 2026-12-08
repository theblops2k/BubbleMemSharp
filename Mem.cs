namespace BubbleMemories.Port;

/// <summary>
/// Memoria del juego con las MISMAS direcciones que el original (espacio de 24 bits, big-endian), en paginas de 64 KB que se crean
/// al primer uso. La ROM (0x000000..) es de solo lectura. Asi la RAM del port se puede comparar byte a byte con la de MAME.
/// </summary>
public sealed class Mem
{
    readonly byte[]?[] pag = new byte[256][];
    public int RomSize { get; private set; }

    public void LoadRom(byte[] rom)
    {
        RomSize = rom.Length;
        for (int a = 0; a < rom.Length; a += 0x10000)
        {
            var p = new byte[0x10000];
            Array.Copy(rom, a, p, 0, Math.Min(0x10000, rom.Length - a));
            pag[a >> 16] = p;
        }
    }

    byte[] P(uint a) => pag[(a >> 16) & 0xFF] ??= new byte[0x10000];

    /// <summary>Pagina de 64 KB n (se crea igual que P()), para lecturas directas en el dibujo.</summary>
    public byte[] Pagina(int n) => pag[n & 0xFF] ??= new byte[0x10000];

    public byte B(uint a) => P(a)[a & 0xFFFF];
    public ushort W(uint a) => (ushort)(B(a) << 8 | B(a + 1));
    public uint L(uint a) => (uint)(W(a) << 16 | W(a + 2));

    public void B(uint a, byte v) { if ((a & 0xFFFFFF) >= RomSize) P(a)[a & 0xFFFF] = v; }
    public void W(uint a, ushort v) { B(a, (byte)(v >> 8)); B(a + 1, (byte)v); }
    public void L(uint a, uint v) { W(a, (ushort)(v >> 16)); W(a + 2, (ushort)v); }

    /// <summary>Copia de un tramo, para volcar y comparar con MAME.</summary>
    public byte[] Dump(uint a, int n)
    {
        var o = new byte[n];
        for (int i = 0; i < n; i++) o[i] = B(a + (uint)i);
        return o;
    }

    /// <summary>Borra toda la RAM (paginas fuera de la ROM) para dejar un estado limpio.</summary>
    public void LimpiarRam()
    {
        for (int i = 0; i < pag.Length; i++) if (i * 0x10000 >= RomSize) pag[i] = null;
    }
}
