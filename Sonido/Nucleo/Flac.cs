// FLAC propio (toque del port, ver Documentacion/Audio_WAV.md): encoder y decoder minimos para los pre-renders de Files\audio.
// Formato que escribe (RFC 9639):
//   "fLaC" + STREAMINFO (34 B, MD5 de las muestras) + VORBIS_COMMENT (vendor "BubbleMemories.Port flac1"; con lazo LOOPSTART /
//   LOOPLENGTH en muestras estereo, la convencion de RPG Maker / varios reproductores; LazoFin = LOOPSTART + LOOPLENGTH).
//   Tramas de bloque fijo 4096 (la ultima mas corta), tasa 29762 (codigo 0 = la de STREAMINFO), 16 bits, estereo.
//   Por trama: decorrelacion elegida por costo estimado (independiente, izq/lado, lado/der, medio/lado). Por subtrama: constante si
//   todas iguales; si no, prediccion fija orden 0..4 con Rice (parametro por particion, orden de particion 0..8) o verbatim, la mas
//   barata. Rice de 4 bits de parametro; Rice2 (5 bits) si algun parametro pasa de 14.
// El decoder lee ese formato y ademas LPC, bits desperdiciados, escape de Rice y bloque variable (cualquier FLAC 16 bits estereo).
// CRC-8 de cabecera y CRC-16 de trama se verifican; si algo no cuadra devuelve null (Prerender lo vuelve a renderizar).
namespace Sonido.Nucleo;

public static class Flac
{
    public const int Bloque = 4096;
    const int MaxOrdenPart = 8;
    const string Vendor = "BubbleMemories.Port flac1";

    // ---------------------------------------------------------------- escritura de bits
    sealed class Bits
    {
        public byte[] B = new byte[1 << 16];
        public int N;                 // bytes completos
        ulong _acc; int _cnt;         // bits pendientes (< 8 despues de cada Put)

        void Byte(byte v) { if (N == B.Length) Array.Resize(ref B, B.Length * 2); B[N++] = v; }
        public void Put(uint v, int nb)          // nb <= 32
        {
            if (nb == 0) return;
            _acc = (_acc << nb) | (v & (uint)((1UL << nb) - 1)); _cnt += nb;
            while (_cnt >= 8) { _cnt -= 8; Byte((byte)(_acc >> _cnt)); }
        }
        public void PutS(int v, int nb) => Put((uint)v, nb);
        public void Ceros(int n) { while (n > 32) { Put(0, 32); n -= 32; } Put(0, n); }
        public void Alinear() { if (_cnt > 0) Put(0, 8 - _cnt); }
        public void Bytes(ReadOnlySpan<byte> s) { foreach (var x in s) Put(x, 8); }
    }

    // ---------------------------------------------------------------- CRC
    static readonly byte[] Crc8T = new byte[256];
    static readonly ushort[] Crc16T = new ushort[256];
    static Flac()
    {
        for (int i = 0; i < 256; i++)
        {
            int c = i; for (int k = 0; k < 8; k++) c = (c & 0x80) != 0 ? (c << 1) ^ 0x07 : c << 1;
            Crc8T[i] = (byte)c;
            int d = i << 8; for (int k = 0; k < 8; k++) d = (d & 0x8000) != 0 ? (d << 1) ^ 0x8005 : d << 1;
            Crc16T[i] = (ushort)d;
        }
    }
    static byte Crc8(byte[] b, int a, int z) { byte c = 0; for (int i = a; i < z; i++) c = Crc8T[c ^ b[i]]; return c; }
    static ushort Crc16(byte[] b, int a, int z) { int c = 0; for (int i = a; i < z; i++) c = ((c << 8) ^ Crc16T[(c >> 8) ^ b[i]]) & 0xFFFF; return (ushort)c; }

    // ---------------------------------------------------------------- encoder
    /// <summary>Codifica la pista (estereo intercalado 16 bits) a FLAC, con el lazo en VORBIS_COMMENT. Escribe via .tmp + Move.</summary>
    public static void Guardar(string arch, Pista p, int tasa)
    {
        byte[] datos = Codificar(p.Pcm, tasa, p.LazoFin > 0 ? p.LazoIni : -1, p.LazoFin > 0 ? p.LazoFin : -1);
        string tmp = arch + ".tmp";
        File.WriteAllBytes(tmp, datos);
        File.Move(tmp, arch, true);
    }

    public static byte[] Codificar(short[] pcm, int tasa, int lazoIni, int lazoFin)
    {
        int total = pcm.Length / 2;
        var fr = new Bits();
        int minF = int.MaxValue, maxF = 0;
        var c = new Canales(Bloque);
        for (int ini = 0, num = 0; ini < total; ini += Bloque, num++)
        {
            int n = Math.Min(Bloque, total - ini);
            int a = fr.N;
            Trama(fr, pcm, ini, n, num, c);
            int lg = fr.N - a; minF = Math.Min(minF, lg); maxF = Math.Max(maxF, lg);
        }
        if (maxF == 0) minF = 0;

        var h = new Bits();
        h.Bytes("fLaC"u8);
        // STREAMINFO
        h.Put(0, 1); h.Put(0, 7); h.Put(34, 24);
        h.Put(Bloque, 16); h.Put(Bloque, 16); h.Put((uint)minF, 24); h.Put((uint)maxF, 24);
        h.Put((uint)tasa, 20); h.Put(1, 3); h.Put(15, 5);
        h.Put((uint)((ulong)total >> 32), 4); h.Put((uint)total, 32);
        h.Bytes(System.Security.Cryptography.MD5.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan(0, total * 2))));
        // VORBIS_COMMENT (little endian)
        var com = new List<string>();
        if (lazoFin > 0 && lazoIni >= 0 && lazoIni < lazoFin) { com.Add($"LOOPSTART={lazoIni}"); com.Add($"LOOPLENGTH={lazoFin - lazoIni}"); }
        var vc = new MemoryStream();
        var bw = new BinaryWriter(vc);
        var ven = System.Text.Encoding.UTF8.GetBytes(Vendor);
        bw.Write(ven.Length); bw.Write(ven); bw.Write(com.Count);
        foreach (var s in com) { var x = System.Text.Encoding.UTF8.GetBytes(s); bw.Write(x.Length); bw.Write(x); }
        bw.Flush();
        h.Put(1, 1); h.Put(4, 7); h.Put((uint)vc.Length, 24);
        h.Bytes(vc.ToArray());

        var r = new byte[h.N + fr.N];
        Buffer.BlockCopy(h.B, 0, r, 0, h.N);
        Buffer.BlockCopy(fr.B, 0, r, h.N, fr.N);
        return r;
    }

    sealed class Canales
    {
        public readonly int[][] X = new int[4][];     // 0 izq, 1 der, 2 lado, 3 medio
        public readonly int[] Res;
        public readonly uint[] U;
        public readonly ulong[] Suma = new ulong[1 << MaxOrdenPart];
        public Canales(int n) { for (int i = 0; i < 4; i++) X[i] = new int[n]; Res = new int[n]; U = new uint[n]; }
    }

    // Plan de una subtrama: tipo (0 constante, 1 verbatim, 2 fija), orden, orden de particion, parametros, costo en bits.
    struct Plan { public int Tipo, Orden, OrdPart; public long Costo; public int[]? K; }

    static void Trama(Bits w, short[] pcm, int ini, int n, int num, Canales c)
    {
        int[] L = c.X[0], R = c.X[1], S = c.X[2], M = c.X[3];
        for (int i = 0; i < n; i++)
        {
            int l = pcm[2 * (ini + i)], r = pcm[2 * (ini + i) + 1];
            L[i] = l; R[i] = r; S[i] = l - r; M[i] = (l + r) >> 1;
        }
        var pl = new Plan[4];
        for (int k = 0; k < 4; k++) pl[k] = Planear(c.X[k], n, k == 2 ? 17 : 16, c);
        // asignacion: 1 independiente, 8 izq/lado, 9 lado/der, 10 medio/lado
        long ind = pl[0].Costo + pl[1].Costo, ls = pl[0].Costo + pl[2].Costo, sr = pl[2].Costo + pl[1].Costo, ms = pl[3].Costo + pl[2].Costo;
        int asig = 1; long mejor = ind; int c0 = 0, c1 = 1;
        if (ls < mejor) { mejor = ls; asig = 8; c0 = 0; c1 = 2; }
        if (sr < mejor) { mejor = sr; asig = 9; c0 = 2; c1 = 1; }
        if (ms < mejor) { asig = 10; c0 = 3; c1 = 2; }

        // cabecera
        w.Alinear();
        int a = w.N;
        w.Put(0x3FFE, 14); w.Put(0, 1); w.Put(0, 1);                 // sincronia, reservado, bloque fijo
        int bsCod = n == Bloque ? 12 : n <= 256 ? 6 : 7;
        w.Put((uint)bsCod, 4); w.Put(0, 4);                           // tamano, tasa (de STREAMINFO)
        w.Put((uint)asig, 4); w.Put(4, 3); w.Put(0, 1);              // canales, 16 bits, reservado
        Utf8(w, (ulong)num);
        if (bsCod == 6) w.Put((uint)(n - 1), 8); else if (bsCod == 7) w.Put((uint)(n - 1), 16);
        w.Put(Crc8(w.B, a, w.N), 8);
        Subtrama(w, c.X[c0], n, c0 == 2 ? 17 : 16, pl[c0], c);
        Subtrama(w, c.X[c1], n, c1 == 2 ? 17 : 16, pl[c1], c);
        w.Alinear();
        w.Put(Crc16(w.B, a, w.N), 16);
    }

    static void Utf8(Bits w, ulong v)
    {
        if (v < 0x80) { w.Put((uint)v, 8); return; }
        int extra = v < 0x800 ? 1 : v < 0x10000 ? 2 : v < 0x200000 ? 3 : v < 0x4000000 ? 4 : v < 0x80000000 ? 5 : 6;
        uint primero = (uint)(0xFF00 >> (extra + 1)) & 0xFF;          // 110xxxxx, 1110xxxx, ...
        w.Put(primero | (uint)(v >> (6 * extra)), 8);
        for (int i = extra - 1; i >= 0; i--) w.Put(0x80 | (uint)((v >> (6 * i)) & 0x3F), 8);
    }

    static void Residuo(int[] x, int n, int orden, int[] res)
    {
        switch (orden)
        {
            case 0: for (int i = 0; i < n; i++) res[i] = x[i]; break;
            case 1: for (int i = 1; i < n; i++) res[i] = x[i] - x[i - 1]; break;
            case 2: for (int i = 2; i < n; i++) res[i] = x[i] - 2 * x[i - 1] + x[i - 2]; break;
            case 3: for (int i = 3; i < n; i++) res[i] = x[i] - 3 * x[i - 1] + 3 * x[i - 2] - x[i - 3]; break;
            default: for (int i = 4; i < n; i++) res[i] = x[i] - 4 * x[i - 1] + 6 * x[i - 2] - 4 * x[i - 3] + x[i - 4]; break;
        }
    }

    static Plan Planear(int[] x, int n, int bps, Canales c)
    {
        bool cte = true;
        for (int i = 1; i < n && cte; i++) cte = x[i] == x[0];
        if (cte) return new Plan { Tipo = 0, Costo = 8 + bps };
        var mejor = new Plan { Tipo = 1, Costo = 8 + (long)n * bps };
        for (int orden = 0; orden <= 4 && orden < n; orden++)
        {
            Residuo(x, n, orden, c.Res);
            for (int i = orden; i < n; i++) { int r = c.Res[i]; c.U[i] = (uint)((r << 1) ^ (r >> 31)); }
            var (op, ks, bits) = Particionar(c, n, orden);
            long costo = 8 + (long)orden * bps + 2 + 4 + bits;
            if (costo < mejor.Costo) mejor = new Plan { Tipo = 2, Orden = orden, OrdPart = op, K = ks, Costo = costo };
        }
        return mejor;
    }

    // Mejor orden de particion y parametros Rice (costo estimado cnt*(k+1) + suma>>k; el escrito es exacto igual).
    static (int op, int[] ks, long bits) Particionar(Canales c, int n, int orden)
    {
        int maxP = 0;
        while (maxP < MaxOrdenPart && (n % (2 << maxP)) == 0 && (n >> (maxP + 1)) > orden) maxP++;
        int np = 1 << maxP, tam = n >> maxP;
        var suma = c.Suma;
        for (int p = 0; p < np; p++)
        {
            ulong s = 0;
            for (int i = Math.Max(p * tam, orden), z = (p + 1) * tam; i < z; i++) s += c.U[i];
            suma[p] = s;
        }
        int mejorOp = 0; long mejorBits = long.MaxValue; int[] mejorK = Array.Empty<int>();
        for (int op = maxP; op >= 0; op--)
        {
            int cuantas = 1 << op, t = n >> op;
            var ks = new int[cuantas];
            long bits = 0; bool rice2 = false;
            for (int p = 0; p < cuantas; p++)
            {
                long cnt = t - (p == 0 ? orden : 0);
                ulong s = suma[p];
                int bk = 0; long bc = long.MaxValue;
                for (int k = 0; k <= 30; k++)
                {
                    long cc = cnt * (k + 1) + (long)(s >> k);
                    if (cc < bc) { bc = cc; bk = k; } else if (k > 0 && cc > bc) break;
                }
                ks[p] = bk; bits += bc; if (bk > 14) rice2 = true;
            }
            bits += (long)cuantas * (rice2 ? 5 : 4);
            if (bits < mejorBits) { mejorBits = bits; mejorOp = op; mejorK = ks; }
            if (op > 0) for (int p = 0; p < cuantas / 2; p++) suma[p] = suma[2 * p] + suma[2 * p + 1];
        }
        return (mejorOp, mejorK, mejorBits);
    }

    static void Subtrama(Bits w, int[] x, int n, int bps, Plan pl, Canales c)
    {
        if (pl.Tipo == 0) { w.Put(0, 8); w.PutS(x[0], bps); return; }
        if (pl.Tipo == 1) { w.Put(0x02, 8); for (int i = 0; i < n; i++) w.PutS(x[i], bps); return; }
        int orden = pl.Orden;
        w.Put((uint)(0x08 | orden) << 1, 8);                            // 0 001xxx 0
        for (int i = 0; i < orden; i++) w.PutS(x[i], bps);
        Residuo(x, n, orden, c.Res);
        int[] ks = pl.K!;
        bool rice2 = false; foreach (var k in ks) if (k > 14) rice2 = true;
        w.Put(rice2 ? 1u : 0u, 2); w.Put((uint)pl.OrdPart, 4);
        int t = n >> pl.OrdPart, pb = rice2 ? 5 : 4;
        for (int p = 0, i = orden; p < ks.Length; p++)
        {
            int k = ks[p]; w.Put((uint)k, pb);
            for (int z = (p + 1) * t; i < z; i++)
            {
                int r = c.Res[i];
                uint u = (uint)((r << 1) ^ (r >> 31));
                uint q = u >> k;
                if (q + 1 + k <= 32) w.Put((1u << k) | (u & (uint)((1UL << k) - 1)), (int)q + 1 + k);
                else { w.Ceros((int)q); w.Put(1, 1); w.Put(u, k); }
            }
        }
    }

    // ---------------------------------------------------------------- decoder
    sealed class Lector
    {
        readonly byte[] _b; public int Pos; ulong _c; int _n;
        public Lector(byte[] b, int pos) { _b = b; Pos = pos; }
        public int Byte => Pos - (_n >> 3);                              // proximo byte sin leer (alineado)
        public uint Leer(int nb)
        {
            if (nb == 0) return 0;
            while (_n < nb) { _c = (_c << 8) | _b[Pos++]; _n += 8; }
            _n -= nb;
            return (uint)((_c >> _n) & ((1UL << nb) - 1));
        }
        public int LeerS(int nb) { int s = 32 - nb; return (int)(Leer(nb) << s) >> s; }
        public int Unario()
        {
            int q = 0;
            while (true)
            {
                if (_n == 0) { _c = _b[Pos++]; _n = 8; }
                ulong v = _c & ((1UL << _n) - 1);
                if (v == 0) { q += _n; _n = 0; continue; }
                int lz = System.Numerics.BitOperations.LeadingZeroCount(v) - (64 - _n);
                q += lz; _n -= lz + 1;
                return q;
            }
        }
        public void Alinear() => _n &= ~7;
    }

    /// <summary>Lee un FLAC 16 bits estereo a la tasa pedida. null si no es valido (formato, CRC, largo).</summary>
    public static Pista? Leer(string arch, int id, bool musica, int tasa)
    {
        try
        {
            var b = File.ReadAllBytes(arch);
            var (pcm, li, lf) = Decodificar(b, tasa);
            if (pcm == null || pcm.Length < 2) return null;
            var p = new Pista { Id = id, Musica = musica, Pcm = pcm, LazoIni = li, LazoFin = lf };
            if (p.LazoFin > p.Muestras || p.LazoIni < 0 || p.LazoIni >= p.LazoFin) p.LazoIni = p.LazoFin = -1;
            return p;
        }
        catch { return null; }
    }

    public static (short[]? pcm, int lazoIni, int lazoFin) Decodificar(byte[] b, int tasa)
    {
        if (b.Length < 42 || b[0] != 'f' || b[1] != 'L' || b[2] != 'a' || b[3] != 'C') return (null, -1, -1);
        int k = 4; long total = -1; int maxBs = 0, li = -1, lf = -1; bool info = false;
        while (true)
        {
            bool ultimo = (b[k] & 0x80) != 0; int tipo = b[k] & 0x7F;
            int lg = b[k + 1] << 16 | b[k + 2] << 8 | b[k + 3];
            int d = k + 4;
            if (d + lg > b.Length) return (null, -1, -1);
            if (tipo == 0)
            {
                maxBs = b[d + 2] << 8 | b[d + 3];
                int sr = b[d + 10] << 12 | b[d + 11] << 4 | b[d + 12] >> 4;
                int ch = ((b[d + 12] >> 1) & 7) + 1;
                int bps = (((b[d + 12] & 1) << 4) | (b[d + 13] >> 4)) + 1;
                total = ((long)(b[d + 13] & 0xF) << 32) | (uint)(b[d + 14] << 24 | b[d + 15] << 16 | b[d + 16] << 8 | b[d + 17]);
                if (sr != tasa || ch != 2 || bps != 16) return (null, -1, -1);
                info = true;
            }
            else if (tipo == 4)
            {
                int q = d; int vl = BitConverter.ToInt32(b, q); q += 4 + vl;
                int nc = BitConverter.ToInt32(b, q); q += 4;
                long ls = -1, ll = -1, le = -1;
                for (int i = 0; i < nc && q + 4 <= d + lg; i++)
                {
                    int cl = BitConverter.ToInt32(b, q); q += 4;
                    string s = System.Text.Encoding.UTF8.GetString(b, q, cl); q += cl;
                    int e = s.IndexOf('='); if (e < 0) continue;
                    string key = s[..e].ToUpperInvariant(); long.TryParse(s[(e + 1)..], out long v);
                    if (key == "LOOPSTART") ls = v; else if (key == "LOOPLENGTH") ll = v; else if (key == "LOOPEND") le = v;
                }
                if (ls >= 0 && ll > 0) { li = (int)ls; lf = (int)(ls + ll); }
                else if (ls >= 0 && le > ls) { li = (int)ls; lf = (int)le; }   // LOOPEND: fin exclusivo (solo FLAC ajenos)
            }
            k = d + lg;
            if (ultimo) break;
        }
        if (!info || total < 0 || total > int.MaxValue / 2) return (null, -1, -1);
        var pcm = new short[total * 2];
        var rd = new Lector(b, k);
        int[] c0 = new int[Math.Max(maxBs, 16)], c1 = new int[Math.Max(maxBs, 16)];
        long pos = 0;
        while (pos < total)
        {
            int a = rd.Byte;
            if (rd.Leer(14) != 0x3FFE || rd.Leer(1) != 0) return (null, -1, -1);
            rd.Leer(1);                                                    // estrategia (fijo / variable): el numero no se usa
            int bsCod = (int)rd.Leer(4), srCod = (int)rd.Leer(4), asig = (int)rd.Leer(4), ssCod = (int)rd.Leer(3);
            rd.Leer(1);
            uint u0 = rd.Leer(8);                                          // numero UTF-8
            int extra = 0;
            if ((u0 & 0x80) != 0) for (uint mk = 0x40; (u0 & mk) != 0 && mk != 0; mk >>= 1) extra++;
            for (int i = 0; i < extra; i++) rd.Leer(8);
            int n = bsCod switch
            {
                1 => 192, >= 2 and <= 5 => 576 << (bsCod - 2), 6 => (int)rd.Leer(8) + 1, 7 => (int)rd.Leer(16) + 1,
                >= 8 => 256 << (bsCod - 8), _ => -1
            };
            if (srCod == 12) rd.Leer(8); else if (srCod == 13 || srCod == 14) rd.Leer(16);
            if (n <= 0 || (ssCod != 0 && ssCod != 4)) return (null, -1, -1);
            int z = rd.Byte;
            if (rd.Leer(8) != Crc8(b, a, z)) return (null, -1, -1);
            if (n > c0.Length) { c0 = new int[n]; c1 = new int[n]; }
            if (asig > 10 || (asig < 8 && asig != 1)) return (null, -1, -1);
            Sub(rd, c0, n, asig == 9 ? 17 : 16);
            Sub(rd, c1, n, asig == 8 || asig == 10 ? 17 : 16);
            rd.Alinear();
            z = rd.Byte;
            if (rd.Leer(16) != Crc16(b, a, z)) return (null, -1, -1);
            int m = (int)Math.Min(n, total - pos);
            int o = (int)(pos * 2);
            for (int i = 0; i < m; i++)
            {
                int l, r;
                switch (asig)
                {
                    case 8: l = c0[i]; r = l - c1[i]; break;
                    case 9: r = c1[i]; l = c0[i] + r; break;
                    case 10: { int s = c1[i], md = (c0[i] << 1) | (s & 1); l = (md + s) >> 1; r = (md - s) >> 1; break; }
                    default: l = c0[i]; r = c1[i]; break;
                }
                pcm[o++] = (short)l; pcm[o++] = (short)r;
            }
            pos += n;
        }
        return (pcm, li, lf);
    }

    static void Sub(Lector rd, int[] x, int n, int bps)
    {
        if (rd.Leer(1) != 0) throw new InvalidDataException();
        int tipo = (int)rd.Leer(6);
        int desp = 0;
        if (rd.Leer(1) != 0) { desp = rd.Unario() + 1; bps -= desp; }
        if (tipo == 0) { int v = rd.LeerS(bps); for (int i = 0; i < n; i++) x[i] = v; }
        else if (tipo == 1) { for (int i = 0; i < n; i++) x[i] = rd.LeerS(bps); }
        else if (tipo >= 8 && tipo <= 12)
        {
            int orden = tipo - 8;
            for (int i = 0; i < orden; i++) x[i] = rd.LeerS(bps);
            Rice(rd, x, n, orden);
            switch (orden)
            {
                case 1: for (int i = 1; i < n; i++) x[i] += x[i - 1]; break;
                case 2: for (int i = 2; i < n; i++) x[i] += 2 * x[i - 1] - x[i - 2]; break;
                case 3: for (int i = 3; i < n; i++) x[i] += 3 * x[i - 1] - 3 * x[i - 2] + x[i - 3]; break;
                case 4: for (int i = 4; i < n; i++) x[i] += 4 * x[i - 1] - 6 * x[i - 2] + 4 * x[i - 3] - x[i - 4]; break;
            }
        }
        else if (tipo >= 32)
        {
            int orden = tipo - 31;
            for (int i = 0; i < orden; i++) x[i] = rd.LeerS(bps);
            int prec = (int)rd.Leer(4) + 1;
            if (prec == 16) throw new InvalidDataException();
            int sh = rd.LeerS(5);
            if (sh < 0) throw new InvalidDataException();
            var co = new int[orden];
            for (int i = 0; i < orden; i++) co[i] = rd.LeerS(prec);
            Rice(rd, x, n, orden);
            for (int i = orden; i < n; i++)
            {
                long s = 0;
                for (int j = 0; j < orden; j++) s += (long)co[j] * x[i - 1 - j];
                x[i] += (int)(s >> sh);
            }
        }
        else throw new InvalidDataException();
        if (desp > 0) for (int i = 0; i < n; i++) x[i] <<= desp;
    }

    static void Rice(Lector rd, int[] x, int n, int orden)
    {
        int met = (int)rd.Leer(2);
        if (met > 1) throw new InvalidDataException();
        int pb = met == 0 ? 4 : 5, esc = (1 << pb) - 1;
        int op = (int)rd.Leer(4);
        int np = 1 << op, t = n >> op;
        if ((t << op) != n || t < orden) throw new InvalidDataException();
        for (int p = 0, i = orden; p < np; p++)
        {
            int k = (int)rd.Leer(pb), z = (p + 1) * t;
            if (k == esc)
            {
                int nb = (int)rd.Leer(5);
                for (; i < z; i++) x[i] = nb == 0 ? 0 : rd.LeerS(nb);
            }
            else
                for (; i < z; i++)
                {
                    uint u = ((uint)rd.Unario() << k) | rd.Leer(k);
                    x[i] = (int)(u >> 1) ^ -(int)(u & 1);
                }
        }
    }
}
