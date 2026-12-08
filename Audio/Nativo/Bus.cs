using System.IO.Compression;

namespace SoundNative;

/// <summary>Acceso no soportado por el bus nativo (direccion fuera de RAM/ROM/DPRAM/IO conocido).</summary>
public sealed class AccesoNoMapeado(uint addr, bool escritura)
    : Exception($"acceso no mapeado {(escritura ? "W" : "R")} {addr:X6}")
{
    public uint Addr { get; } = addr;
}

/// <summary>
/// Mapa de memoria del CPU de sonido (CONFIRMADO, checkpoints 00003/00004/00005):
/// RAM 64 KB en 0x000000-0x00FFFF con espejo en 0xFF0000 (los $xxxx.w negativos del codigo caen en 0x8000-0xFFFF);
/// DPRAM MB8421 en 0x140000 (byte n en la direccion par 0x140000+2n); ES5505 0x200000; ES5510 0x260000; DUART 0x280000;
/// banco ES5505 0x300000; MB87078 0x340000; ROM 512 KB en 0xC00000-0xC7FFFF (e21-12 bytes pares, e21-13 impares).
/// Las escrituras de IO se entregan al callback <see cref="Io"/> (los motores de chip son E3/E4).
/// </summary>
public sealed class Bus
{
    public readonly byte[] Ram = new byte[0x10000];
    public readonly byte[] Rom;
    public readonly byte[] Dpram = new byte[0x800];

    /// <summary>Escrituras ignoradas sobre la ROM (rareza del firmware, ver Driver.Cmd90_C13146).</summary>
    public int EscriturasRom;

    /// <summary>Escritura en IO (direccion de 24 bits, byte). Null = ignorar.</summary>
    public Action<uint, byte>? Io;

    public Bus(byte[] rom)
    {
        if (rom.Length != 0x80000) throw new ArgumentException("la ROM de sonido debe medir 0x80000 bytes");
        Rom = rom;
        Chip = new Es5505Chip(this);
    }

    /// <summary>00073 paso 8: tabla de 10 cmds [04][21][i][v] que la CPU PRINCIPAL (68EC020) envia por el buzon DPRAM;
    /// esta en su ROM de programa (4 lanes ROM_LOAD32_BYTE: e21-21 byte0, e21-20 byte1, e21-19 byte2, e21-18 byte3),
    /// direccion CPU principal 0x17FD00 (offset de lane 0x5FF40). Valida byte0 = len 04, byte1 = tipo 21, i secuencial;
    /// si no cuadra devuelve null (no se inyecta nada).</summary>
    public static uint[]? CargarCmdsPrincipal(string zip, out string aviso)
    {
        using var z = ZipFile.OpenRead(zip);
        byte[]? Leer(string n)
        {
            var e = z.GetEntry(n);
            if (e == null) return null;
            using var s = e.Open();
            var b = new byte[e.Length];
            s.ReadExactly(b);
            return b;
        }
        var lanes = new[] { Leer("e21-21.20"), Leer("e21-20.19"), Leer("e21-19.18"), Leer("e21-18.17") };
        const int Off = 0x17FD00 / 4, N = 10;
        if (lanes.Any(l => l == null || l.Length < Off + N)) { aviso = "ROM principal ausente o corta"; return null; }
        var r = new uint[N];
        for (int i = 0; i < N; i++)
        {
            r[i] = (uint)(lanes[0]![Off + i] << 24 | lanes[1]![Off + i] << 16 | lanes[2]![Off + i] << 8 | lanes[3]![Off + i]);
            if (r[i] >> 24 != 0x04 || (r[i] >> 16 & 0xFF) != 0x21 || (r[i] >> 8 & 0xFF) != i)
            { aviso = $"tabla 0x17FD00 no valida en entrada {i}: {r[i]:X8}"; return null; }
        }
        aviso = "";
        return r;
    }

    /// <summary>Carga e21-12 (pares) + e21-13 (impares) desde el zip del juego (bubblem.zip).</summary>
    public static byte[] CargarRom(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        byte[] Leer(string n)
        {
            var e = z.GetEntry(n) ?? throw new FileNotFoundException(n);
            using var s = e.Open();
            var b = new byte[e.Length];
            s.ReadExactly(b);
            return b;
        }
        var par = Leer("e21-12.32");
        var impar = Leer("e21-13.33");
        var rom = new byte[par.Length * 2];
        for (int i = 0; i < par.Length; i++) { rom[2 * i] = par[i]; rom[2 * i + 1] = impar[i]; }
        return rom;
    }

    /// <summary>00085 p4: lecturas de byte acumuladas (proxy del coste de CPU del secuenciador).</summary>
    public long NLect;
    public byte R8(uint a)
    {
        NLect++;
        a &= 0xFFFFFF;
        if (a < 0x10000) return Ram[a];
        if (a >= 0xFF0000) return Ram[a & 0xFFFF];
        if (a >= 0xC00000 && a < 0xC80000) return Rom[a - 0xC00000];
        if (a >= 0x140000 && a < 0x141000) return (a & 1) == 0 ? Dpram[(a - 0x140000) >> 1] : (byte)0xFF;
        if (a >= 0x200000 && a < 0x200020) { ushort v = LeerEs5505((int)(a - 0x200000) >> 1); return (byte)((a & 1) == 0 ? v >> 8 : v); }
        throw new AccesoNoMapeado(a, false);
    }

    public ushort R16(uint a) => (ushort)(R8(a) << 8 | R8(a + 1));
    public uint R32(uint a) => (uint)R16(a) << 16 | R16(a + 2);

    public void W8(uint a, byte v)
    {
        a &= 0xFFFFFF;
        if (a < 0x10000) { Ram[a] = v; return; }
        if (a >= 0xFF0000) { Ram[a & 0xFFFF] = v; return; }
        if (a >= 0x140000 && a < 0x141000) { if ((a & 1) == 0) Dpram[(a - 0x140000) >> 1] = v; return; }
        if (a >= 0x200000 && a < 0x200020)
        {
            var w = (TiempoUs, a & ~1u, (ushort)((a & 1) == 0 ? v << 8 : v), (ushort)((a & 1) == 0 ? 0xFF00 : 0x00FF));
            Es5505.Add(w); EscribirEs5505((int)(w.Item2 - 0x200000) >> 1, w.Item3, w.Item4);
        }
        if (a >= 0x300000 && a < 0x300040)
        {
            Banco.Add((TiempoUs, a, v));
            int vz = (int)(a - 0x300000) >> 1;                       // 00023: estado del banco por voz (modelo de O1)
            BancoReg[vz] = (a & 1) == 0 ? (ushort)((BancoReg[vz] & 0xFF) | v << 8) : (ushort)((BancoReg[vz] & 0xFF00) | v);
        }
        if (a >= 0x200000 && a < 0x400000) { Io?.Invoke(a, v); return; }
        if (a >= 0xC00000 && a < 0xC80000) { EscriturasRom++; return; } // ROM: sin efecto (handler 90 escribe en C1314E)
        throw new AccesoNoMapeado(a, true);
    }

    /// <summary>Escrituras del host al ES5505 (0x200000-0x20001F) en orden: (tiempo us, direccion, valor, mascara). Checkpoint
    /// 00007: insumo del comparador contra las lineas E de MAME (que filtran por cambio de valor, ver captura.lua).</summary>
    public readonly List<(long us, uint a, ushort v, ushort mk)> Es5505 = new();
    /// <summary>Escrituras al banco del ES5505 (0x300000-0x30003F, byte) en orden: (tiempo us, direccion, valor).</summary>
    public readonly List<(long us, uint a, byte v)> Banco = new();
    /// <summary>Tiempo (us) que el llamador asigna a las escrituras ES5505 siguientes.</summary>
    public long TiempoUs;

    public void W16(uint a, uint v)
    {
        uint m = a & 0xFFFFFF;
        if (m >= 0x200000 && m < 0x200020 && (m & 1) == 0) { Es5505.Add((TiempoUs, m, (ushort)v, 0xFFFF)); EscribirEs5505((int)(m - 0x200000) >> 1, (ushort)v, 0xFFFF); Io?.Invoke(a, (byte)(v >> 8)); Io?.Invoke(a + 1, (byte)v); return; }
        W8(a, (byte)(v >> 8)); W8(a + 1, (byte)v);
    }
    public void W32(uint a, uint v) { W16(a, v >> 16); W16(a + 2, v); }

    // ---------------- registros del ES5505 vistos por el CPU (lectura) ----------------
    // Modelo minimo de lectura (checkpoint 00008), segun MAME es5506.cpp es5505_device::reg_write_low/reg_read_low
    // (OpenCode/docs/references/mame-es5505): CR lee control | F000 (bits 15-12 siempre 1; escritura del byte bajo pisa
    // bits 0-7, byte alto solo bits 8-11); K2/K1 guardan solo bits FFF0; el resto devuelve lo ultimo escrito por el host.
    // Los bits STOP del CR que pone el chip al terminar una muestra los aporta <see cref="ChipEs5505"/> (paso 10).

    /// <summary>Ultimo valor escrito por el host por (pagina*16 + reg), pagina = PAGE &amp; 0x7F.</summary>
    public readonly ushort[] Es5505Host = new ushort[0x80 * 16];
    /// <summary>Registro de control por voz (pagina &amp; 0x1F), como lo guarda MAME.</summary>
    public readonly ushort[] Es5505Cr = new ushort[32];
    public int Es5505Pagina;
    /// <summary>00023: registro de banco por voz (0x300000 + 2*voz, 16 bit; banco = bits 0-1).</summary>
    public readonly ushort[] BancoReg = new ushort[32];
    /// <summary>00023: ROM de muestras (s16, byte en la parte alta) para el modelo de lectura de O1; null = sin modelo.</summary>
    public short[]? Muestras;
    /// <summary>Modelo del chip (opcional): se consulta antes de leer el CR para actualizar los bits STOP.</summary>
    public Action<Bus, int>? ChipEs5505;
    /// <summary>Aviso de escritura del CR (voz, CR anterior, CR nuevo) para el modelo del chip.</summary>
    public Action<Bus, int, ushort, ushort>? CrEscrito;
    /// <summary>Aviso de escritura del FC (reg 1, paginas de voz &lt; 0x20): (voz, FC nuevo). 00013 paso 8.</summary>
    public Action<Bus, int, ushort>? FcEscrito;
    /// <summary>Modelo minimo del chip (fin de voz por STOP0), conectado por defecto (checkpoint 00009).</summary>
    public readonly Es5505Chip Chip;

    /// <summary>00082 p1 (diagnostico, SN_DBG_SECCION=ruta): seccion del Tick que escribe cada registro ES5505.</summary>
    public string Seccion = "fuera";
    public System.IO.TextWriter? TrazaSeccion = Environment.GetEnvironmentVariable("SN_DBG_SECCION_ARCH") is string fsa && fsa != "" ? new System.IO.StreamWriter(fsa + "." + System.Threading.Interlocked.Increment(ref nTrazaSec)) { AutoFlush = true } : null;   // 00084 p1: arnes generico (diagnostico)
    static int nTrazaSec;

    void EscribirEs5505(int reg, ushort v, ushort mk)
    {
        int k = Es5505Pagina * 16 + reg;
        Es5505Host[k] = (ushort)((Es5505Host[k] & ~mk) | (v & mk));
        TrazaSeccion?.WriteLine($"{TiempoUs} {Es5505Pagina:X2}:{reg:X} {Es5505Host[k]:X4} {Seccion}");   // 00082 p1
        if (reg == 15) { Es5505Pagina = Es5505Host[k] & 0x7F; return; }
        if (reg == 1 && Es5505Pagina < 0x20) FcEscrito?.Invoke(this, Es5505Pagina & 0x1F, Es5505Host[k]);
        if (reg == 0)
        {
            int voz = Es5505Pagina & 0x1F;
            ushort antes = Es5505Cr[voz];
            ushort c = (ushort)(Es5505Cr[voz] | 0xF000);
            if ((mk & 0x00FF) != 0) c = (ushort)((c & ~0x00FF) | (v & 0x00FF));
            if ((mk & 0xFF00) != 0) c = (ushort)((c & ~0x0F00) | (v & 0x0F00));
            Es5505Cr[voz] = c;
            CrEscrito?.Invoke(this, voz, antes, c);
        }
    }

    ushort LeerEs5505(int reg)
    {
        int k = Es5505Pagina * 16 + reg;
        if (reg == 0) { ChipEs5505?.Invoke(this, Es5505Pagina & 0x1F); return (ushort)(Es5505Cr[Es5505Pagina & 0x1F] | 0xF000); }
        if ((reg == 6 || reg == 7) && Es5505Pagina < 0x20) return (ushort)(Es5505Host[k] & 0xFFF0);
        if (reg == 15) return (ushort)Es5505Pagina;
        // 00023 paso 8/9: O1(n-1) (reg 6, pagina alta) leido por C180EA con la voz detenida y K1/K2=FFFF: MAME devuelve la
        // muestra de ROM en ACC (verificado 7/7 lecturas en 110/172): ROM[(banco<<20) + (ACC>>9)] << 8. Sin muestras = host.
        if (reg == 6 && Es5505Pagina >= 0x20 && Muestras != null)
        {
            int vz = Es5505Pagina & 0x1F;
            uint acc = (uint)Es5505Host[vz * 16 + 10] << 16 | Es5505Host[vz * 16 + 11];
            return (ushort)Muestras[((BancoReg[vz] & 3) << 20) + (int)((acc >> 9) & 0xFFFFF)];
        }
        return Es5505Host[k];
    }

    /// <summary>Estado inicial de los registros (lineas "S E pagina reg valor" de la traza de MAME: clave pagina*16+reg).</summary>
    public void SembrarEs5505(IEnumerable<KeyValuePair<int, ushort>> snap)
    {
        foreach (var kv in snap)
        {
            Es5505Host[kv.Key] = kv.Value;
            if ((kv.Key & 15) == 0) Es5505Cr[(kv.Key >> 4) & 0x1F] = (ushort)(kv.Value | 0xF000);
        }
    }
}
