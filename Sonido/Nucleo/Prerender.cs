// Pre-render de comandos de sonido a WAV / FLAC (toque del port, ver Documentacion/Audio_WAV.md). Files\audio guarda FLAC (Flac.cs).
// Cada comando del guion de sonido del juego (tabla L(0x17F000 + 4 id) de la ROM principal, 0x1186B6) se toca solo en una placa
// Taito EN emulada propia (68000 de sonido + ES5505 + ES5510 + DUART + MB87078, sin la RAM del juego) y se graba la salida:
//   - efectos (codigo 2: paquetes 0x8D / 0x8E, nota directa): desde el envio hasta el silencio. Si la nota no se apaga sola en
//     MaxEfectoS (sostenida hasta 0x8F) se graba hasta MaxSostenidoS y se cierra con lazo (como la musica); el 0x8F la corta.
//   - musica fija (codigo 0 / 1: 0x81 + 0x86): secuencias que ningun comando de codigo 3 (0x83 / 0x84 / 0x86 / 0x88 / 0x89) modifica
//     mientras suenan. Se busca el final en silencio o el lazo (aproximado por envolvente: el programa no repite la salida exacta).
// La salida se graba despues del MB87078 con el volumen de referencia VolRef (0x30, el de MAME); quien reproduce escala por
// Ganancia(actual) / Ganancia(VolRef). Velocidad de la nota 0x8E con el mismo refuerzo que Port/Audio.cs.
namespace Sonido.Nucleo;

public sealed class Pista
{
    public int Id;
    public bool Musica;
    public short[] Pcm = Array.Empty<short>();   // estereo intercalado, 29762 Hz
    public int LazoIni = -1, LazoFin = -1;       // en muestras estereo; -1 = sin lazo
    public int Muestras => Pcm.Length / 2;
}

public static class GuionSonido
{
    public const uint Tabla = 0x17F000, Max = 0x17F3A8;

    static uint L(Func<uint, byte> rom, uint a) => (uint)(rom(a) << 24 | rom(a + 1) << 16 | rom(a + 2) << 8 | rom(a + 3));

    public static int Ultimo(Func<uint, byte> rom) => (short)(rom(Max) << 8 | rom(Max + 1));
    public static int Op(Func<uint, byte> rom, int id) => rom(L(rom, Tabla + 4u * (uint)id));

    /// <summary>Paquetes (B largo, B codigo, datos) que 0x1186B6 manda para el comando id con los temporizadores vacios (sin 0x8F previo).</summary>
    public static List<byte[]> Paquetes(Func<uint, byte> rom, int id)
    {
        var r = new List<byte[]>();
        uint a = L(rom, Tabla + 4u * (uint)id);
        byte op = rom(a++);
        byte B(uint k) => rom(a + k);
        switch (op)
        {
            case 0:
                r.Add(new byte[] { 3, 0x81, B(0) }); r.Add(new byte[] { 4, 0x86, B(0), B(1) });
                if ((B(0) & 0x80) != 0) r.Add(new byte[] { 4, 0x86, (byte)(B(0) & 0x7F), B(1) });
                break;
            case 1:
                r.Add(new byte[] { 3, 0x81, B(0) }); r.Add(new byte[] { 4, 0x86, B(0), B(1) }); r.Add(new byte[] { 4, 0x88, B(0), B(2) });
                break;
            case 2:
                r.Add(new byte[] { 6, 0x8D, B(0), B(2), B(3), B(4) }); r.Add(new byte[] { 6, 0x8E, B(0), B(2), B(5), B(1) });
                break;
            case 3:
            {
                int n = B(0), k = 1;
                while (k + 1 <= n) { int lg = B((uint)k); if (lg < 2 || k + lg - 1 > n) break; var p = new byte[lg]; for (int q = 0; q < lg; q++) p[q] = B((uint)(k + q)); r.Add(p); k += lg; }
                break;
            }
        }
        return r;
    }

    /// <summary>Secuencias tocadas por algun comando de codigo 3 con 0x83 / 0x84 / 0x86 / 0x88 / 0x89 (pausa, volumen, tempo, fundido):
    /// su musica es dinamica (queda en el emulador).</summary>
    public static HashSet<int> SecuenciasDinamicas(Func<uint, byte> rom)
    {
        var d = new HashSet<int>();
        for (int id = 0; id <= Ultimo(rom); id++)
        {
            if (Op(rom, id) != 3) continue;
            foreach (var p in Paquetes(rom, id))
                if (p.Length >= 3 && p[1] is 0x83 or 0x84 or 0x86 or 0x88 or 0x89) d.Add(p[2] & 0x7F);
        }
        return d;
    }

    public static (List<int> efectos, List<int> musicaFija, List<int> musicaDinamica) Catalogo(Func<uint, byte> rom)
    {
        var din = SecuenciasDinamicas(rom);
        var ef = new List<int>(); var mf = new List<int>(); var md = new List<int>();
        for (int id = 0; id <= Ultimo(rom); id++)
        {
            int op = Op(rom, id);
            if (op == 2) ef.Add(id);
            else if (op is 0 or 1) { var p = Paquetes(rom, id); (din.Contains(p[0][2] & 0x7F) ? md : mf).Add(id); }
        }
        return (ef, mf, md);
    }
}

/// <summary>Placa de sonido sola (DPRAM propia): reset, arranque como el juego (0x118588 + comandos 0xAE / 0xAF / 0) y paquetes a pedido.</summary>
public sealed class PlacaOffline
{
    public const byte VolRef = 0x30;
    readonly BusTaitoEn _bus;
    readonly M68000 _cpu;
    readonly MezclaTaitoEn _mez;
    readonly byte[] _dp = new byte[0x800];
    int _w;
    double _resto;
    public List<short>? Grabar;
    public int Picos;                 // muestras con |s| > Umbral desde el ultimo Callado()
    public int Callado;               // muestras seguidas con |s| <= Umbral
    public const int Umbral = 2;

    public PlacaOffline(byte[] prog, byte[] e2103, byte[] e2104, Func<uint, byte> rom) : this(prog, e2103, e2104)
    {
        _cpu.Reset();
        for (int i = 0; i < 4; i++) _dp[0x7F8 + i] = VolRef;
        // Arranque del juego (Game.SoundTask): 0x18 cuadros, 0xAE, 0xF0 cuadros, 0xAF, 1 cuadro, 0; luego 1 s de reposo.
        Cuadros(0x18); foreach (var p in GuionSonido.Paquetes(rom, 0xAE)) Enviar(p);
        Cuadros(0xF0); foreach (var p in GuionSonido.Paquetes(rom, 0xAF)) Enviar(p);
        Cuadros(1); foreach (var p in GuionSonido.Paquetes(rom, 0)) Enviar(p);
        Cuadros(60);
    }

    /// <summary>Placa conectada pero sin reset ni arranque (para Clonar).</summary>
    PlacaOffline(byte[] prog, byte[] e2103, byte[] e2104)
    {
        _prog = prog; _e2103 = e2103; _e2104 = e2104;
        _bus = new BusTaitoEn(prog, e2103, e2104) { AnotarAccesos = false };
        _bus.Duart.AnotarEventos = false;
        _bus.DpramLeer = i => _dp[i & 0x7FF];
        _bus.DpramEscribir = (i, v) => _dp[i & 0x7FF] = v;
        _cpu = new M68000(_bus) { RamDirecta = _bus.Ram, RomDirecta = _bus.Rom };
        _bus.Otis.Ciclos = () => _cpu.Ciclos;
        _bus.Duart.Ciclos = () => _cpu.Ciclos;
        _cpu.VectorIrq = n => n == 6 ? _bus.Duart.Ivr : -1;
        _mez = new MezclaTaitoEn(_bus.Mb);
        _bus.Otis.Salida = Muestra;
    }

    readonly byte[] _prog, _e2103, _e2104;

    /// <summary>Copia exacta del estado (CPU, bus, DUART, ES5505, ES5510, MB87078, mezcla, DPRAM, contadores) en una placa nueva con
    /// sus propias conexiones. El arranque es el mismo para todas las pistas: se hace una vez y cada pista parte de un clon.
    /// No toca esta placa (se puede clonar desde varios hilos). Listas / diccionarios de diagnostico no se copian.</summary>
    public PlacaOffline Clonar()
    {
        var c = new PlacaOffline(_prog, _e2103, _e2104);
        CopiarEstado(this, c, new HashSet<object>(ReferenceEqualityComparer.Instance));
        return c;
    }

    static void CopiarEstado(object src, object dst, HashSet<object> hechos)
    {
        if (!hechos.Add(src)) return;
        for (var t = src.GetType(); t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                                          System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                var ft = f.FieldType;
                if (typeof(Delegate).IsAssignableFrom(ft)) continue;                          // conexiones propias de dst
                object? vs = f.GetValue(src), vd = f.GetValue(dst);
                if (ft.IsArray)
                {
                    var a = (Array?)vs; var b = (Array?)vd;
                    if (a == null || ReferenceEquals(a, b)) continue;                          // mismo arreglo (ROM): nada que copiar
                    if (b == null || b.Length != a.Length) throw new InvalidOperationException($"Clonar: arreglo {t.Name}.{f.Name}");
                    var et = ft.GetElementType()!;
                    if (et.IsPrimitive) Array.Copy(a, b, a.Length);
                    else for (int i = 0; i < a.Length; i++) CopiarEstado(a.GetValue(i)!, b.GetValue(i)!, hechos);
                }
                else if (ft.IsValueType || ft == typeof(string)) f.SetValue(dst, vs);
                else if (vs != null && vs.GetType().Namespace == typeof(PlacaOffline).Namespace)
                {
                    if (vd == null) throw new InvalidOperationException($"Clonar: {t.Name}.{f.Name} sin instancia");
                    CopiarEstado(vs, vd, hechos);
                }
                else if (vs is System.Collections.ICollection col && col.Count == 0) continue;  // diagnostico vacio (Accesos, Eventos, ...)
                else if (vs == null && vd == null) continue;
                else throw new InvalidOperationException($"Clonar: campo sin copiar {t.Name}.{f.Name}");
            }
    }

    void Muestra(int l, int r)
    {
        (l, r) = Es5510Host.Procesar(l, r);
        var (ml, mr) = _mez.Mezclar(l, r);
        if (Math.Abs((int)ml) > Umbral || Math.Abs((int)mr) > Umbral) { Picos++; Callado = 0; } else Callado++;
        if (Grabar != null) { Grabar.Add(ml); Grabar.Add(mr); }
    }

    public byte[] Ram => _bus.Ram;
    public long Ciclos => _cpu.Ciclos;

    public bool VocesParadas { get { foreach (var v in _bus.Otis.Voces) if (!v.Parada) return false; return true; } }

    /// <summary>Paquete al anillo (0x118608) y puntero de escritura en C00480 (indice * 2).</summary>
    public void Enviar(byte[] p)
    {
        foreach (var b in p) { _dp[_w] = b; _w = (_w + 1) & 0x3FF; }
        _dp[0x480] = (byte)((_w * 2) >> 8); _dp[0x481] = (byte)(_w * 2);
    }

    public void Cuadros(int n) { for (int i = 0; i < n; i++) Cuadro(); }

    /// <summary>1/60 s de CPU de sonido (igual que Port/Audio.Correr).</summary>
    public void Cuadro()
    {
        _resto += Es5505.Reloj / 60.0;
        long fin = _cpu.Ciclos + (long)_resto;
        _resto -= (long)_resto;
        // Avanzar del DUART e IRQ solo cuando pueden cambiar (vence el contador o hubo acceso al DUART): mismo resultado que por instruccion.
        var du = _bus.Duart;
        long prox = long.MinValue;
        while (_cpu.Ciclos < fin)
        {
            if (du.Tocado || _cpu.Ciclos >= prox)
            {
                du.Tocado = false;
                du.Avanzar(_cpu.Ciclos);
                _cpu.NivelIrq = du.Irq ? 6 : 0;
                prox = du.ProximoCiclo;
            }
            if (_cpu.Parada && !_cpu.IrqPendiente)
            {
                long hasta = Math.Min(fin, _bus.Duart.ProximoCiclo);
                _cpu.Ciclos += 4 * Math.Max(1, (hasta - _cpu.Ciclos + 3) / 4);
                continue;
            }
            // Varias instrucciones seguidas mientras ninguno de los chequeos de arriba puede cambiar (sin acceso a perifericos,
            // Ciclos < prox y < fin, sin STOP): mismo resultado que un Paso por vuelta.
            if (!_cpu.Correr(Math.Min(fin, prox))) throw new InvalidOperationException("CPU de sonido detenida: " + _cpu.Motivo);
        }
        _bus.Otis.Sincronizar(_cpu.Ciclos);
    }
}

public static class Prerender
{
    public const int Tasa = 29762;
    public const string Version = "flac1 vref=30 refuerzo8E=2.0 umbral=2 picoMusica=2200 sostenidos=lazo120";
    public const double RefuerzoEfectos = 2.0;          // igual que Port/Audio.cs (velocidad de 0x8E, tope 0x7F)
    public const int MaxEfectoS = 15, MaxMusicaS = 300;

    public static byte[] Reforzar(byte[] p)
    {
        if (p.Length != 6 || p[1] != 0x8E) return p;
        var q = (byte[])p.Clone();
        int v0 = q[5];
        q[5] = (byte)Math.Min(v0 < 0x80 ? 0x7F : 0xFF, (int)Math.Round(v0 * RefuerzoEfectos));
        return q;
    }

    /// <summary>Efecto: graba desde el envio hasta 1 s de silencio con voces paradas o no. null = no se apaga solo (dinamico) o no suena.</summary>
    public static Pista? Efecto(Func<PlacaOffline> placa, Func<uint, byte> rom, int id, out string motivo)
    {
        var pl = placa();
        var buf = new List<short>(Tasa * 4);
        pl.Grabar = buf; pl.Picos = 0;
        foreach (var p in GuionSonido.Paquetes(rom, id)) pl.Enviar(Reforzar(p));
        for (int f = 1; f <= MaxEfectoS * 60; f++)
        {
            pl.Cuadro();
            if (f < 6) continue;
            if (pl.Picos == 0) { if (f >= 180) { motivo = "no suena"; return null; } continue; }
            if (pl.Callado >= Tasa && (pl.VocesParadas || pl.Callado >= 2 * Tasa))
            {
                int n = buf.Count / 2 - pl.Callado + Tasa / 50;          // 20 ms de cola tras el ultimo sonido
                motivo = "ok";
                return new Pista { Id = id, Pcm = buf.GetRange(0, 2 * Math.Min(n, buf.Count / 2)).ToArray() };
            }
        }
        // Sostenido (no se apaga en MaxEfectoS; en el juego sigue hasta su 0x8F): se sigue grabando hasta MaxSostenidoS. Si calla
        // antes, pista sin lazo; si no, lazo por envolvente como la musica (sin Normalizar: nivel de efecto). El 0x8F lo corta en partida.
        for (int f = MaxEfectoS * 60 + 1; f <= MaxSostenidoS * 60; f++)
        {
            pl.Cuadro();
            if (pl.Callado >= Tasa && (pl.VocesParadas || pl.Callado >= 2 * Tasa))
            {
                int n = buf.Count / 2 - pl.Callado + Tasa / 50;
                motivo = "sostenido, termina";
                return new Pista { Id = id, Pcm = buf.GetRange(0, 2 * Math.Min(n, buf.Count / 2)).ToArray() };
            }
        }
        return ConLazo(id, buf.ToArray(), false, MaxSostenidoS, out motivo);
    }

    public const int MaxSostenidoS = 120;

    /// <summary>Recorta la grabacion x a intro + un periodo con lazo (BuscarLazo) y une el final con un fundido corto. Musica: Normalizar.</summary>
    static Pista? ConLazo(int id, short[] x, bool musica, int maxS, out string motivo)
    {
        var (ini, per, d) = BuscarLazo(x);
        if (per <= 0) { motivo = $"sin lazo en {maxS} s"; return null; }
        var pcm = new short[2 * (ini + per)];
        Array.Copy(x, pcm, pcm.Length);
        // Union: los ultimos FundidoLazo van hacia lo que precede al inicio del lazo, asi el salto a LazoIni sigue sin corte.
        int fu = Math.Min(FundidoLazo, Math.Min(per, ini));
        for (int k = 1; k <= fu; k++)
            for (int c = 0; c < 2; c++)
            {
                int i = 2 * (ini + per - k) + c; double w = (fu - k + 1) / (double)(fu + 1);
                pcm[i] = (short)Math.Round(pcm[i] * (1 - w) + x[2 * (ini - k) + c] * w);
            }
        motivo = $"lazo aprox. {ini / (double)Tasa:F2} s + {per / (double)Tasa:F3} s (dif. envolvente {d:F3})";
        return new Pista { Id = id, Musica = musica, Pcm = musica ? Normalizar(pcm) : pcm, LazoIni = ini, LazoFin = ini + per };
    }

    /// <summary>Musica (fija o dinamica con su estado por defecto): graba MaxMusicaS o hasta el final en 2 s de silencio (pista sin lazo). Con lazo, el programa de sonido no repite
    /// la salida muestra a muestra (tempo con resto: el periodo no cae en ciclos ni muestras enteras, y el vibrato corre libre), asi que el
    /// lazo se estima por la envolvente (BuscarLazo) y se une con un fundido corto. [?] sin escuchar.</summary>
    public static Pista? Musica(Func<PlacaOffline> placa, Func<uint, byte> rom, int id, out string motivo)
    {
        var pl = placa();
        var buf = new List<short>(Tasa * 2 * MaxMusicaS);
        pl.Grabar = buf; pl.Picos = 0;
        foreach (var p in GuionSonido.Paquetes(rom, id)) pl.Enviar(p);
        for (int f = 1; f <= MaxMusicaS * 60; f++)
        {
            pl.Cuadro();
            if (pl.Picos > 0 && pl.Callado >= 2 * Tasa)
            {
                int n = buf.Count / 2 - pl.Callado + Tasa / 50;
                motivo = "sin lazo (termina)";
                return new Pista { Id = id, Musica = true, Pcm = Normalizar(buf.GetRange(0, 2 * n).ToArray()) };
            }
            if (f >= 180 && pl.Picos == 0) { motivo = "no suena"; return null; }
        }
        var x = buf.ToArray();
        if (Environment.GetEnvironmentVariable("PRERENDER_CRUDO") is string cr && cr != "")   // diagnostico: salida cruda
            GuardarWav(Path.Combine(cr, $"crudo_{id:X2}.wav"), new Pista { Id = id, Pcm = x });
        return ConLazo(id, x, true, MaxMusicaS, out motivo);
    }

    /// <summary>Toque del port: la musica sale del render con el volumen de secuencia (0x86) y queda baja frente a los efectos (pico
    /// ~950-1500 contra ~2200). Se escala cada pista de musica a PicoMusica (una sola ganancia, sin recorte); el volumen final es MusicVolume.</summary>
    public const int PicoMusica = 2200;
    public static short[] Normalizar(short[] x)
    {
        int pico = 0;
        foreach (var v in x) pico = Math.Max(pico, Math.Abs((int)v));
        if (pico == 0) return x;
        double g = PicoMusica / (double)pico;
        for (int i = 0; i < x.Length; i++) x[i] = (short)Math.Clamp((int)Math.Round(x[i] * g), short.MinValue, short.MaxValue);
        return x;
    }

    public const int FundidoLazo = Tasa / 33;           // 30 ms

    /// <summary>Lazo por envolvente: log(1 + RMS) por canal en bloques de 20 ms; periodo P (1..150 s) = el menor con diferencia media
    /// |e[t] - e[t + P]| (t >= 10 s) a menos de 5 % de la minima; se afina a 5 ms y luego a la muestra por correlacion. Inicio: fin de la
    /// introduccion (ultima ventana de 1 s que no se repite) + P, para que las colas antes del lazo sean del propio lazo.
    /// Devuelve (inicio, periodo) en muestras estereo y la diferencia, o (-1, -1, 0).</summary>
    public static (int, int, double) BuscarLazo(short[] x)
    {
        int n = x.Length / 2;
        double[] Env(int b, out int nb)
        {
            int m = n / b; nb = m;
            var e = new double[2 * m];
            for (int j = 0; j < m; j++)
                for (int c = 0; c < 2; c++)
                {
                    double s = 0;
                    for (int i = j * b; i < (j + 1) * b; i++) { double v = x[2 * i + c]; s += v * v; }
                    e[2 * j + c] = Math.Log(1 + Math.Sqrt(s / b));
                }
            return e;
        }
        double Dif(double[] e, int nb, int s0, int p, int hasta)
        {
            double d = 0; int k = 0;
            for (int j = s0; j + p < hasta; j++) { d += Math.Abs(e[2 * j] - e[2 * (j + p)]) + Math.Abs(e[2 * j + 1] - e[2 * (j + p) + 1]); k += 2; }
            return k > 0 ? d / k : double.MaxValue;
        }
        const int Bg = Tasa / 50, Bf = Tasa / 200;          // 20 ms / 5 ms (595 / 148 muestras)
        var eg = Env(Bg, out int ng);
        int s0 = 10 * Tasa / Bg, minP = Tasa / Bg, minCola = 20 * Tasa / Bg;
        var dif = new List<(int p, double d)>();
        for (int p = minP; p <= 150 * Tasa / Bg && ng - s0 - p >= minCola; p++) dif.Add((p, Dif(eg, ng, s0, p, ng)));
        if (dif.Count == 0) return (-1, -1, 0);
        double dmin = dif.Min(t => t.d);
        int pg = -1;
        for (int i = 0; i < dif.Count; i++)
        {
            bool minimoLocal = (i == 0 || dif[i - 1].d >= dif[i].d) && (i + 1 == dif.Count || dif[i + 1].d >= dif[i].d);
            if (minimoLocal && dif[i].d <= dmin * 1.05) { pg = dif[i].p; break; }
        }
        // a 5 ms
        var ef = Env(Bf, out int nf);
        int r = Bg / Bf + 1, sf = s0 * Bg / Bf, c0 = (int)Math.Round(pg * (double)Bg / Bf), pf = c0; double df = double.MaxValue;
        for (int p = c0 - 2 * r; p <= c0 + 2 * r; p++) { double d = Dif(ef, nf, sf, p, nf); if (d < df) { df = d; pf = p; } }
        // a la muestra: correlacion (mono) de 2 s a mitad de la cola
        int ps = pf * Bf, w = 2 * Tasa, m0 = (n - ps) / 2;
        if (m0 + ps + w + Bf >= n) return (-1, -1, 0);
        double mejor = double.MinValue; int per = ps;
        for (int q = ps - Bf; q <= ps + Bf; q++)
        {
            double s = 0;
            for (int i = 0; i < w; i += 2) s += (double)(x[2 * (m0 + i)] + x[2 * (m0 + i) + 1]) * (x[2 * (m0 + q + i)] + x[2 * (m0 + q + i) + 1]);
            if (s > mejor) { mejor = s; per = q; }
        }
        // fin de la introduccion: ventanas de 1 s (bloques de 20 ms) con diferencia > 2 x la mediana de la cola
        int win = Tasa / Bg, pB = (int)Math.Round(per / (double)Bg);
        var dw = new List<double>();
        for (int j = 0; j + win + pB <= ng; j += win) dw.Add(Dif(eg, ng, j, pB, j + win + pB));
        var orden = dw.Skip(dw.Count / 3).OrderBy(v => v).ToList();
        double umbral = 2 * orden[orden.Count / 2] + 0.02;
        int intro = 0;
        for (int k = 0; k < dw.Count / 2; k++) if (dw[k] > umbral) intro = (k + 1) * win * Bg;
        int ini = intro + per;
        if (ini + per > n) ini = Math.Max(intro, FundidoLazo);
        if (ini + per > n) return (-1, -1, 0);
        return (ini, per, df);
    }

    // ---- WAV (PCM 16 bits estereo) con fragmento "smpl" para el lazo
    public static void GuardarWav(string arch, Pista p)
    {
        string tmp = arch + ".tmp";
        using (var w = new BinaryWriter(File.Create(tmp)))
        {
            int datos = p.Pcm.Length * 2;
            bool lazo = p.LazoFin > 0;
            int smpl = lazo ? 8 + 36 + 24 : 0;
            w.Write("RIFF"u8); w.Write(4 + 24 + 8 + datos + smpl); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Tasa); w.Write(Tasa * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data"u8); w.Write(datos);
            foreach (var s in p.Pcm) w.Write(s);
            if (lazo)
            {
                w.Write("smpl"u8); w.Write(36 + 24);
                w.Write(0); w.Write(0); w.Write((int)(1_000_000_000.0 / Tasa)); w.Write(60); w.Write(0); w.Write(0); w.Write(0); w.Write(1); w.Write(0);
                w.Write(0); w.Write(0); w.Write(p.LazoIni); w.Write(p.LazoFin - 1); w.Write(0); w.Write(0);
            }
        }
        File.Move(tmp, arch, true);
    }

    // ---- Filesudio en FLAC propio (Flac.cs, lazo en VORBIS_COMMENT LOOPSTART / LOOPLENGTH). Los WAV quedan para crudo_XX y pruebas.
    public static void GuardarAudio(string arch, Pista p) => Flac.Guardar(arch, p, Tasa);
    public static Pista? LeerAudio(string arch, int id, bool musica) => Flac.Leer(arch, id, musica, Tasa);

    public static Pista? LeerWav(string arch, int id, bool musica)
    {
        try
        {
            var b = File.ReadAllBytes(arch);
            if (b.Length < 12 || BitConverter.ToInt32(b, 0) != 0x46464952 || BitConverter.ToInt32(b, 8) != 0x45564157) return null;
            var p = new Pista { Id = id, Musica = musica };
            bool fmtOk = false;
            for (int k = 12; k + 8 <= b.Length;)
            {
                string c = System.Text.Encoding.ASCII.GetString(b, k, 4);
                int lg = BitConverter.ToInt32(b, k + 4);
                if (lg < 0 || k + 8 + lg > b.Length) return null;
                if (c == "fmt ") fmtOk = BitConverter.ToInt16(b, k + 8) == 1 && BitConverter.ToInt16(b, k + 10) == 2 && BitConverter.ToInt32(b, k + 12) == Tasa && BitConverter.ToInt16(b, k + 22) == 16;
                else if (c == "data") { p.Pcm = new short[lg / 2]; Buffer.BlockCopy(b, k + 8, p.Pcm, 0, lg / 2 * 2); }
                else if (c == "smpl" && lg >= 60 && BitConverter.ToInt32(b, k + 8 + 28) >= 1) { p.LazoIni = BitConverter.ToInt32(b, k + 8 + 44); p.LazoFin = BitConverter.ToInt32(b, k + 8 + 48) + 1; }
                k += 8 + lg + (lg & 1);
            }
            if (!fmtOk || p.Pcm.Length < 2) return null;
            if (p.LazoFin > p.Muestras || p.LazoIni < 0 || p.LazoIni >= p.LazoFin) p.LazoIni = p.LazoFin = -1;
            return p;
        }
        catch { return null; }
    }

    public static string ArchEfecto(string files, int id) => Path.Combine(files, "audio", "efectos", $"{id:X2}.flac");
    public static string ArchMusica(string files, int id) => Path.Combine(files, "audio", "musica", $"{id:X2}.flac");

    /// <summary>Estimacion rapida (solo lectura) de cuantos WAV va a renderizar Asegurar: misma regla, pero un WAV existente cuenta
    /// como en cache sin leerlo (Asegurar da la cuenta real). La usa la barra de progreso del port antes de que exista el audio.</summary>
    public static int Pendientes(string files, Func<uint, byte> rom)
    {
        try
        {
            string dirA = Path.Combine(files, "audio"), archVer = Path.Combine(dirA, "version.txt"), archDin = Path.Combine(dirA, "dinamicos.txt");
            bool verOk = File.Exists(archVer) && File.ReadAllText(archVer).Trim() == Version;
            var din = new HashSet<string>();
            if (verOk && File.Exists(archDin))
                foreach (var l in File.ReadAllLines(archDin))
                    if (l.Length > 0 && l[0] != '#' && !l.Contains(" musica dinamica ")) din.Add(l.Split(' ')[0]);
            var (ef, mf, md) = GuionSonido.Catalogo(rom);
            int n = 0;
            foreach (var (id, mus) in ef.Select(i => (i, false)).Concat(mf.Concat(md).Select(i => (i, true))))
            {
                if (verOk && File.Exists(mus ? ArchMusica(files, id) : ArchEfecto(files, id))) continue;
                if (din.Contains((mus ? "m" : "e") + id.ToString("X2"))) continue;
                n++;
            }
            return n;
        }
        catch { return 0; }
    }

    /// <summary>Usa los WAV de files\audio si existen (y la version coincide); si no, los renderiza y los guarda. Los que no se pueden
    /// renderizar quedan anotados en audio\dinamicos.txt y no se reintentan (con la misma version). Cada pista lista se entrega en alListo.</summary>
    public static void Asegurar(string files, byte[] prog, byte[] e2103, byte[] e2104, Func<uint, byte> rom, Action<Pista> alListo,
                                Action<string>? log = null, int hilos = 0, CancellationToken cancelar = default)
    {
        string dirA = Path.Combine(files, "audio");
        Directory.CreateDirectory(Path.Combine(dirA, "efectos"));
        Directory.CreateDirectory(Path.Combine(dirA, "musica"));
        string archVer = Path.Combine(dirA, "version.txt"), archDin = Path.Combine(dirA, "dinamicos.txt");
        bool verOk = File.Exists(archVer) && File.ReadAllText(archVer).Trim() == Version;
        var dinPrevios = new HashSet<string>();
        // Las lineas "musica dinamica" de versiones anteriores ya no cuentan: esas pistas ahora se renderizan (aproximacion, ver abajo).
        if (verOk && File.Exists(archDin))
        {
            var lineas = File.ReadAllLines(archDin);
            var quedan = lineas.Where(l => !l.Contains(" musica dinamica ")).ToArray();
            if (quedan.Length != lineas.Length) File.WriteAllLines(archDin, quedan);
            foreach (var l in quedan) if (l.Length > 0 && l[0] != '#') dinPrevios.Add(l.Split(' ')[0]);
        }
        var (ef, mf, md) = GuionSonido.Catalogo(rom);
        if (!verOk)
        {
            File.WriteAllText(archVer, Version + Environment.NewLine);
            File.WriteAllText(archDin, "# comandos sin WAV (clave motivo); sin WAV = silencio (no hay emulador en partida)" + Environment.NewLine);
        }
        // Musica dinamica (md): mismo render que la fija con los paquetes por defecto del comando (0x81 + 0x86 [+ 0x88]); los cambios
        // de partida (codigo 3: 83 pausa, 84 sigue, 86 volumen, 88 tempo, 89 fundido) no entran en el WAV. Aproximacion.
        var tareas = ef.Select(i => (i, false)).Concat(mf.Concat(md).Select(i => (i, true))).ToList();
        var faltan = new List<(int id, bool musica)>();
        // Cache: decodificar FLAC cuesta ~10x leer WAV; se lee en paralelo (alListo debe ser seguro entre hilos).
        var listos = new bool[tareas.Count];
        if (verOk)
            Parallel.For(0, tareas.Count, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                var (id, mus) = tareas[i];
                string arch = mus ? ArchMusica(files, id) : ArchEfecto(files, id);
                if (File.Exists(arch) && LeerAudio(arch, id, mus) is Pista p) { alListo(p); listos[i] = true; }
            });
        for (int i = 0; i < tareas.Count; i++)
        {
            var (id, mus) = tareas[i];
            if (listos[i] || dinPrevios.Contains((mus ? "m" : "e") + id.ToString("X2"))) continue;
            faltan.Add((id, mus));
        }
        log?.Invoke($"audio WAV: {tareas.Count - faltan.Count} en cache, {faltan.Count} a renderizar");
        // Arranque una sola vez (es igual para todas las pistas); cada pista parte de un clon exacto.
        var plantilla = new Lazy<PlacaOffline>(() => new PlacaOffline(prog, e2103, e2104, rom));
        Func<PlacaOffline> nueva = () => plantilla.Value.Clonar();
        var opc = new ParallelOptions { MaxDegreeOfParallelism = hilos > 0 ? hilos : Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = cancelar };
        // musica primero (lo mas largo)
        try
        {
            // Sin agrupar (una pista por vez por hilo): con trozos un hilo podia quedarse con varias musicas largas al final.
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(faltan.OrderByDescending(t => t.musica).ToList(),
                                 System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), opc, t =>
            {
                string motivo;
                Pista? p;
                try { p = t.musica ? Musica(nueva, rom, t.id, out motivo) : Efecto(nueva, rom, t.id, out motivo); }
                catch (Exception e) { p = null; motivo = "falla: " + e.Message; }
                string clave = (t.musica ? "m" : "e") + t.id.ToString("X2");
                if (p == null) { lock (archDin) File.AppendAllText(archDin, $"{clave} {motivo}{Environment.NewLine}"); log?.Invoke($"  {clave}: {motivo}"); return; }
                GuardarAudio(t.musica ? ArchMusica(files, t.id) : ArchEfecto(files, t.id), p);
                alListo(p);
                log?.Invoke($"  {clave}: {p.Muestras / (double)Tasa:F2} s {motivo}");
            });
        }
        catch (OperationCanceledException) { }
    }
}
