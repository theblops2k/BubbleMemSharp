using System.Collections.Concurrent;
using System.IO.Compression;
using Raylib_cs;
using Sonido.Nucleo;

namespace BubbleMemories.Port;

/// <summary>
/// Audio del port (solo --ventana): placa Taito EN emulada con Sonido/Nucleo (68000 de sonido + ES5505 + ES5510 host + DUART + MB87078).
/// Cada cuadro del juego corre 1/60 s de la CPU de sonido (15.238 MHz / 60 = 253966,67 ciclos -> ~496 muestras a 29762 Hz) y
/// las encola para un AudioStream de Raylib. La DPRAM es la misma RAM del juego: la CPU de sonido ve el byte C00000 + i en
/// 140000 + 2 i (bytes pares), igual que en la placa (anillo de comandos en C00000, punteros C00480 / C00482, volumen C007F8..FB).
/// Si la CPU de sonido se detiene o algo falla, el audio queda en silencio y el juego sigue: nunca se espera al dispositivo.
/// Con IniciarWav (solo --ventana) los efectos y la musica fija suenan desde WAV pre-renderizados (Sonido/Nucleo/Prerender.cs) en dos
/// buses (musica / efectos) sumados a la placa emulada; la CPU de sonido lee un anillo sombra sin esos comandos (ver Escalar).
/// </summary>
public sealed class Audio : IDisposable
{
    public const int Tasa = 29762;                     // 15.238 MHz / 512 (ACT = 1F)
    static readonly int Sub = int.Parse(Environment.GetEnvironmentVariable("LAT_SUB") ?? "512"); //LATTMP
    static readonly int Tope = 4 * Sub; //LATTMP
    static readonly int Ceba = int.Parse(Environment.GetEnvironmentVariable("LAT_CEBA") ?? "3") * Sub; //LATTMP
    static readonly int Objetivo = int.Parse(Environment.GetEnvironmentVariable("LAT_OBJ") ?? "512"); //LATTMP
    static readonly bool SinCtl = Environment.GetEnvironmentVariable("LAT_SINCTL") == "1"; //LATTMP
    double _promedio = -1;                             // promedio movil de _n (control de ritmo)
    /// <summary>Correccion del ritmo de cuadros (s, para Ventana): + = esperar mas (sobra audio en cola), - = esperar menos (falta).</summary>
    public double Ajuste { get; private set; }
    readonly Mem _m;
    readonly BusTaitoEn _bus;
    readonly M68000 _cpu;
    readonly MezclaTaitoEn _mezcla;
    readonly short[] _cola = new short[2 * Tope];      // estereo intercalado
    int _ini, _n;                                      // en muestras estereo
    readonly short[] _bloque = new short[2 * Sub];
    double _resto;
    bool _vivo, _dispositivo, _cebado, _volumenPuesto;
    bool _soloWav;                                     // IniciarWav: todas las pistas del catalogo listas -> la placa emulada no corre
    double _restoWav;
    public long CuadrosEmu, CuadrosSolo;               // diagnostico: cuadros con / sin placa emulada
    public bool SoloWav => _soloWav;
    AudioStream _stream;
    public string? Falla { get; private set; }
    public Action<short, short>? Copia;                // diagnostico (pruebas sin dispositivo): cada muestra mezclada
    public long Muestras;
    // SoundVolume / MusicVolume de Bubblememories.cfg (0..100, 100 = como el original). Toque del port: el programa de sonido reparte
    // las 32 voces del ES5505 de forma dinamica, asi que cada voz se atribuye a un grupo al arrancar (CR pasa de parada a corriendo,
    // Es5505.AlArrancar): efecto si la CPU de sonido leyo un codigo 0x8D / 0x8E (nota directa) del anillo hace menos de VentanaEfecto
    // ciclos; si no, musica (secuencia 0x81 / 0x86 y sus notas por timer). La mezcla multiplica cada voz por la ganancia de su grupo
    // (Es5505.Ganancia: MusicVolume / SoundVolume, lineal). El byte 0x86 de la secuencia ya no se toca (sale en 100).
    public int VolumenEfectos = 100, VolumenMusica = 100;
    // Ventana de atribucion: 2 ms de CPU de sonido (dos ticks de 1 kHz) tras leer el codigo 0x8D/0x8E. [?] sin medir: si los efectos no
    // siguen a SoundVolume, el arranque llega mas tarde; si la musica se corta con SoundVolume, la ventana es larga.
    static readonly long VentanaEfecto = Es5505.Reloj / 500;
    readonly byte[] _codPend = new byte[0x400];        // codigo de paquete (0x8D/0x8E/otro) en la posicion del byte de codigo, hasta que la CPU lo lee
    readonly bool[] _codHay = new bool[0x400];
    long _ultEfecto = long.MinValue / 2;                // ciclo de CPU en que se leyo el ultimo codigo 0x8D/0x8E
    int _escaneado;
    StreamWriter? _fv; int _escV; //VOCTMP
    int _cLat; long _iLat; StreamWriter? _fc = Environment.GetEnvironmentVariable("PORT_LATC") is string lc && lc != "" ? new StreamWriter(lc) { AutoFlush = true } : null; //LATTMP                                    // proximo byte del anillo (0..3FF) sin revisar

    public Audio(Mem m, DatosJuego? datos = null)          // datos (Files\ o ROM, Arranque.cs): sin abrir bubblem.zip
    {
        _m = m;
        byte[] prog, e2103, e2104;
        if (datos != null) { prog = datos.SonidoProg; e2103 = datos.E2103; e2104 = datos.E2104; }
        else
        {
            byte[] par, impar;
            using (var z = ZipFile.OpenRead(Graficos.Zip)) { par = Leer(z, "e21-12.32"); impar = Leer(z, "e21-13.33"); e2103 = Leer(z, "e21-03.rom"); e2104 = Leer(z, "e21-04.rom"); }
            prog = new byte[par.Length * 2];
            for (int i = 0; i < par.Length; i++) { prog[2 * i] = par[i]; prog[2 * i + 1] = impar[i]; }
        }
        _bus = new BusTaitoEn(prog, e2103, e2104) { AnotarAccesos = false };
        _bus.Duart.AnotarEventos = false;
        _prog = prog; _e2103 = e2103; _e2104 = e2104;
        _bus.DpramLeer = DpLeer;
        _bus.DpramEscribir = DpEscribir;
        _cpu = new M68000(_bus);
        if (Environment.GetEnvironmentVariable("PORT_LAT") is string latA && latA != "") { var fl = new StreamWriter(latA) { AutoFlush = true }; //LATTMP
            _bus.DpramLeer = i => { byte v = DpLeer(i); if (v == 0x8E) fl.WriteLine($"R {_cLat} {i:X3} {(_cpu.Ciclos - _iLat) / (Es5505.Reloj / 60.0):F3}"); return v; }; //LATTMP
            _bus.DpramEscribir = (i, v) => { fl.WriteLine($"W {_cLat} {i:X3} {v:X2} {(_cpu.Ciclos - _iLat) / (Es5505.Reloj / 60.0):F3}"); DpEscribir(i, v); }; } //LATTMP
        _bus.Otis.Ciclos = () => _cpu.Ciclos;
        _bus.Duart.Ciclos = () => _cpu.Ciclos;
        _cpu.VectorIrq = n => n == 6 ? _bus.Duart.Ivr : -1;
        _mezcla = new MezclaTaitoEn(_bus.Mb);
        _bus.Otis.Salida = Encolar;
        _bus.Otis.AlArrancar = Atribuir;
        if (Environment.GetEnvironmentVariable("PORT_VOCES") is string pv && pv != "") { var fv = new StreamWriter(pv) { AutoFlush = true }; _fv = fv; //VOCTMP
            _bus.Otis.AlArrancar = n => { Atribuir(n); var sb = new System.Text.StringBuilder($"V {_cLat} v{n} pc={_cpu.PcInstr:X6} ipl={(_cpu.SR >> 8) & 7} sp={_cpu.A[7]:X6}:"); //VOCTMP
                for (uint q = 0; q < 16; q++) { uint ad = _cpu.A[7] + q * 4; sb.Append($" {_bus.Read8(ad):X2}{_bus.Read8(ad + 1):X2}{_bus.Read8(ad + 2):X2}{_bus.Read8(ad + 3):X2}"); } //VOCTMP
                sb.Append($" A0={_cpu.A[0]:X} A1={_cpu.A[1]:X} A2={_cpu.A[2]:X} A3={_cpu.A[3]:X} A4={_cpu.A[4]:X} A5={_cpu.A[5]:X} A6={_cpu.A[6]:X}"); fv.WriteLine(sb); }; } //VOCTMP
        _cpu.Reset();
        _vivo = true;
    }

    static byte[] Leer(ZipArchive z, string n) { using var s = z.GetEntry(n)!.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }

    /// <summary>Abre el dispositivo de audio (despues de InitWindow). Sin dispositivo: la emulacion sigue, sin salida.</summary>
    public void Abrir()
    {
        try
        {
            Raylib.InitAudioDevice();
            if (!Raylib.IsAudioDeviceReady()) { Falla = "sin dispositivo de audio"; return; }
            Raylib.SetAudioStreamBufferSizeDefault(Sub);
            _stream = Raylib.LoadAudioStream(Tasa, 16, 2);
            Raylib.PlayAudioStream(_stream);
            _dispositivo = true;
        }
        catch (Exception e) { Falla = "audio: " + e.Message; _dispositivo = false; }
    }

    void Encolar(int l, int r)
    {
        (l, r) = Es5510Host.Procesar(l, r);
        var (ml, mr) = _mezcla.Mezclar(l, r);
        if (_sonando.Count > 0) (ml, mr) = MezclarWav(ml, mr);
        Poner(ml, mr);
    }

    void Poner(short ml, short mr)
    {
        Muestras++; Copia?.Invoke(ml, mr);
        if (_n == Tope) { _ini = (_ini + 1) % Tope; _n--; }               // cola llena: se pierde la muestra mas vieja
        int k = (_ini + _n) % Tope;
        _cola[2 * k] = ml; _cola[2 * k + 1] = mr;
        _n++;
    }

    /// <summary>Una pasada del juego (1/60 s): corre la CPU de sonido y alimenta el AudioStream sin bloquear.</summary>
    public void Cuadro()
    {
        if (!_volumenPuesto)
        {
            // Toque del port (ExtrasPort): el original, al cargar la EEPROM (0x103980 -> 0x118A9C), pone el volumen
            // B(0x4001AE) & 0x3F en C007F8..C007FB despues de limpiar la DPRAM (MAME: 0,2626 s, 30303030). El port no lo hace
            // (Game.EepromCoinPrices, PENDIENTE) y SoundInit deja 00 = -63 dB. Solo aca (--ventana), una vez, tras el primer cuadro.
            byte v = (byte)(_m.B(0x4001AE) & 0x3F);
            for (uint i = 0; i < 4; i++) _m.B(0xC007F8 + i, v);
            _volumenPuesto = true;
        }
        _bus.Otis.Ganancia[0] = Math.Clamp(VolumenMusica, 0, 100) * 256 / 100;   // musica
        _bus.Otis.Ganancia[1] = Math.Clamp(VolumenEfectos, 0, 100) * 256 / 100;  // efectos
        // Buses WAV: volumen del bus x MB87078 actual / referencia del render (los WAV se grabaron con PlacaOffline.VolRef = 0x30)
        double refMb = Math.Pow(10, -((PlacaOffline.VolRef ^ 0x3F) & 0x3F) / 20.0);
        // Solo WAV (sin placa emulada): el MB87078 no se actualiza, se lee el dato que le llegaria (C007FA izq / C007FB der, 6 bits, EN siempre).
        double gl = _soloWav ? Math.Pow(10, -(((_m.B(0xC007FA) & 0x3F) ^ 0x3F) / 20.0)) / refMb : _bus.Mb.Ganancia(2) / refMb;
        double gr = _soloWav ? Math.Pow(10, -(((_m.B(0xC007FB) & 0x3F) ^ 0x3F) / 20.0)) / refMb : _bus.Mb.Ganancia(3) / refMb;
        double vm = Math.Clamp(VolumenMusica, 0, 100) / 100.0, ve = Math.Clamp(VolumenEfectos, 0, 100) / 100.0;
        _gBus[0] = (vm * gl, vm * gr); _gBus[1] = (ve * gl, ve * gr);
        Escalar();
        if (_fv != null) { int fin = (_m.W(0xC00480) >> 1) & 0x3FF; if (_escV != fin) { var sb = new System.Text.StringBuilder($"A {_cLat + 1}:"); for (int q = _escV; q != fin; q = (q + 1) & 0x3FF) sb.Append($" {_m.B(0xC00000u + (uint)q):X2}"); _fv.WriteLine(sb); _escV = fin; } } //VOCTMP
        if (CuadrosEmu + CuadrosSolo == 0) Console.WriteLine(_soloWav ? "audio: primer cuadro SIN placa emulada (solo FLAC)" : "audio: primer cuadro CON placa emulada");
        if (_soloWav)
        {
            // Todo el catalogo tiene FLAC (IniciarWav): ni 68000 ni placa; las muestras salen solo de los buses WAV (mismo ritmo que el ES5505).
            CuadrosSolo++;
            _restoWav += Es5505.Reloj / 512.0 / 60.0;
            int nm = (int)_restoWav; _restoWav -= nm;
            for (int i = 0; i < nm; i++)
            {
                short ml = 0, mr = 0;
                if (_sonando.Count > 0) (ml, mr) = MezclarWav(0, 0);
                Poner(ml, mr);
            }
        }
        else if (_vivo)
        {
            CuadrosEmu++;
            try { Correr(); }
            catch (Exception e) { _vivo = false; Falla = "CPU de sonido: " + e.Message; }
        }
        if (!_dispositivo) return;
        try
        {
            if (!_cebado && _n < Ceba) return;      // cebado inicial
            _cebado = true;
            while (Raylib.IsAudioStreamProcessed(_stream))
            {
                int m = Math.Min(_n, Sub); _fc?.WriteLine($"P {_cLat} n={_n} m={m}"); //LATTMP
                for (int i = 0; i < m; i++) { int k = (_ini + i) % Tope; _bloque[2 * i] = Amplifica(_cola[2 * k]); _bloque[2 * i + 1] = Amplifica(_cola[2 * k + 1]); }
                Array.Clear(_bloque, 2 * m, 2 * (Sub - m));                // falta audio: silencio, no se espera
                _ini = (_ini + m) % Tope; _n -= m;
                Raylib.UpdateAudioStream(_stream, (ReadOnlySpan<short>)_bloque, Sub);
            }
        }
        catch (Exception e) { _dispositivo = false; Falla = "audio: " + e.Message; }
        _promedio = _promedio < 0 ? _n : 0.95 * _promedio + 0.05 * _n;
        Ajuste = SinCtl ? 0 : Math.Clamp((_promedio - Objetivo) * 0.5e-6, -0.0003, 0.0003);
        _fc?.WriteLine($"F {_cLat} n={_n} t={Raylib.GetTime():F4}"); //LATTMP
    }

    // Refuerzo por defecto de los efectos de sonido (velocidad de la nota 0x8E, siempre). La musica (0x86) no cambia.
    const double RefuerzoEfectos = 2.0;

    /// <summary>Lectura de la DPRAM por la CPU de sonido: si es el byte de codigo de un paquete anotado, fija el ultimo comando.</summary>
    void Visto(int i)
    {
        if (!_codHay[i]) return;
        _codHay[i] = false;
        if (_codPend[i] == 0x8D || _codPend[i] == 0x8E) _ultEfecto = _cpu.Ciclos;
        else _ultEfecto = long.MinValue / 2;                 // otro comando (0x81, 0x86, 0x8F, ...): cierra la ventana de efecto
    }

    /// <summary>Voz que arranca (CR de parada a corriendo): efecto si sigue a una nota directa 0x8D/0x8E reciente, si no musica.</summary>
    void Atribuir(int n) => _bus.Otis.Voces[n & 31].Grupo = _cpu.Ciclos - _ultEfecto < VentanaEfecto ? 1 : 0;

    // ---- Anillo sombra (toque del port): la CPU de sonido emulada no lee el anillo del juego (C00000..C003FF, puntero C00480) sino una copia
    //      donde Escalar pasa los paquetes que le tocan. Los comandos que suenan por WAV (IniciarWav) no se copian; el resto de la DPRAM
    //      (volumen C007F8.., puntero de lectura C00482) sigue siendo la RAM del juego. Sin WAV se copia todo: igual que antes.
    readonly byte[] _sombra = new byte[0x400];
    int _sw;                                             // proximo byte libre del anillo sombra (0..3FF)

    byte DpLeer(int i)
    {
        if (i < 0x400) { Visto(i); return _sombra[i]; }
        if (i == 0x480) return (byte)(_sw >> 7);        // W(C00480) = indice * 2
        if (i == 0x481) return (byte)(_sw << 1);
        return _m.B(0xC00000u + (uint)i);
    }

    void DpEscribir(int i, byte v)
    {
        if (i < 0x400) _sombra[i] = v;
        else if (i != 0x480 && i != 0x481) _m.B(0xC00000u + (uint)i, v);
    }

    readonly List<byte[]> _paq = new();

    /// <summary>Paquetes nuevos del anillo del juego (B largo, B codigo, datos): los que suenan por WAV los dispara en su bus; el resto los
    /// copia al anillo sombra (anota la posicion del codigo para la atribucion de voces y refuerza la velocidad de la nota 0x8E).</summary>
    void Escalar()
    {
        int fin = (_m.W(0xC00480) >> 1) & 0x3FF;
        _paq.Clear();
        while (_escaneado != fin)
        {
            int largo = _m.B(0xC00000u + (uint)_escaneado);
            int libres = (fin - _escaneado) & 0x3FF;
            if (largo < 2 || largo > libres) { _escaneado = fin; break; }   // fuera de paso: se resincroniza en el puntero del juego
            var p = new byte[largo];
            for (int k = 0; k < largo; k++) p[k] = _m.B(0xC00000u + (uint)((_escaneado + k) & 0x3FF));
            _paq.Add(p);
            _escaneado = (_escaneado + largo) & 0x3FF;
        }
        for (int i = 0; i < _paq.Count;)
        {
            if (_firmas != null && DispararWav(i, out int usados)) { i += usados; continue; }
            if (_firmas != null && OcultarPorWav(_paq[i])) { Ocultos++; i++; continue; }
            if (!_soloWav) Reenviar(_paq[i]);     // solo WAV: lo que no es del catalogo (config 0x80 / 0x20 / 0x21) no suena, no hay placa
            i++;
        }
    }

    void Reenviar(byte[] p)
    {
        int pc = (_sw + 1) & 0x3FF;
        _codPend[pc] = p[1]; _codHay[pc] = true;
        for (int k = 0; k < p.Length; k++) _sombra[(_sw + k) & 0x3FF] = p[k];
        if (p[1] == 0x8E && p.Length == 6)
        {
            int a = (_sw + 5) & 0x3FF, v0 = _sombra[a];
            // Efectos mas fuertes por defecto (solo 0x8E). La velocidad es de 7 bits: el programa de sonido usa v & 0x7F (medido con
            // inyeccion: 0xA2 suena como 0x22, 0xFF como 0x7F), asi que el tope es 0x7F; con 255 el salto (0x66 * 0,8 * 2 = 0xA2) casi no se oia.
            // SoundVolume ya no escala este byte: va en la mezcla (Es5505.Ganancia[1]). Mismo refuerzo en los WAV (Prerender.Reforzar).
            _sombra[a] = (byte)Math.Min(v0 < 0x80 ? 0x7F : 0xFF, (int)Math.Round(v0 * RefuerzoEfectos));
        }
        _sw = (_sw + p.Length) & 0x3FF;
    }

    // ---- WAV pre-renderizados (solo --ventana, IniciarWav): Files\audio\efectos\<id>.flac y Files\audio\musica\<id>.flac junto al ejecutable
    //      (FLAC propio, Sonido/Nucleo/Flac.cs; los .wav de versiones anteriores ya no se leen ni se borran).
    //      Si estan (misma Prerender.Version) se usan; si no, se renderizan en segundo plano con Sonido/Nucleo/Prerender y se guardan.
    //      Efectos: mientras falte el WAV de un comando, ese comando sigue en la placa emulada.
    //      Musica: SOLO por WAV (pedido del usuario). Toda secuencia del anillo (0x81..0x89) se oculta a la placa emulada; una pista sin
    //      WAV queda en silencio. Las dinamicas (94 96 98 9A 9C A2 A3 AB) tienen WAV con su estado por defecto; de los cambios de partida
    //      solo se aproximan 0x83 pausa / 0x84 sigue / 0x86 volumen 0 o no / 0x89 fundido hacia 0 o no (ganancia 0..1, sin la curva real).
    readonly byte[] _prog, _e2103, _e2104;
    sealed record Firma(int Id, bool Musica, List<byte[]> Paquetes);
    Dictionary<string, List<Firma>>? _firmas;           // por primer paquete (hex)
    readonly ConcurrentDictionary<int, Pista> _pistas = new();
    readonly CancellationTokenSource _cancelar = new();
    sealed class VozWav { public Pista P = null!; public int Pos, Bus, Clave, Fundido = -1; public bool Pausa; public double G = 1, GObj = 1, GPaso; }
    readonly List<VozWav> _sonando = new();
    readonly (double l, double r)[] _gBus = { (1, 1), (1, 1) };
    readonly HashSet<int> _duenos = new();               // ranuras que hoy suenan por WAV: 0x100 | (a << 4 | b) efecto, secuencia & 0x7F musica
    const int FundidoCorte = 256;                         // ~9 ms al cortar una voz WAV
    public int PistasWav => _pistas.Count;
    public int Disparos, Ocultos;                         // diagnostico (PORT_AUDIO_WAV)
    public int Sonando => _sonando.Count;

    static string Hex(byte[] p) => Convert.ToHexString(p);

    /// <summary>Activa los WAV (solo ventana). files = carpeta Files junto al ejecutable.</summary>
    /// ventanaProgreso: si hay WAV por renderizar, muestra ProgresoWav (antes de la ventana principal). Devuelve false si el usuario
    /// la cerro (generacion cancelada: no hay que abrir el juego).
    public bool IniciarWav(string? files = null, byte[]? programa = null, bool ventanaProgreso = false)   // programa: el de Files\ (Arranque); null = de bubblem.zip
    {
        files ??= Path.Combine(AppContext.BaseDirectory, "Files");
        try
        {
            byte[] rom = programa ?? Graficos.Programa(Graficos.Zip);
            Func<uint, byte> R = d => d < rom.Length ? rom[d] : (byte)0;
            var (ef, mf, md) = GuionSonido.Catalogo(R);
            var firmas = new Dictionary<string, List<Firma>>();
            foreach (var (id, mus) in ef.Select(i => (i, false)).Concat(mf.Concat(md).Select(i => (i, true))))
            {
                var ps = GuionSonido.Paquetes(R, id);
                if (ps.Count == 0) continue;
                string k = Hex(ps[0]);
                if (!firmas.TryGetValue(k, out var l)) firmas[k] = l = new List<Firma>();
                l.Add(new Firma(id, mus, ps));
            }
            _firmas = firmas;
            var tok = _cancelar.Token;
            // Espera: el juego no arranca hasta que los WAV esten generados (la primera vez tarda; despues son instantaneos).
            // Avance: Asegurar avisa primero "audio WAV: X en cache, N a renderizar" (total = N) y despues una linea "  clave: ..."
            // por pista terminada (bien o mal) => hechas.
            int total = -1, hechas = 0;
            var conTotal = new ManualResetEventSlim();
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            Action<string> log = s =>
            {
                Console.WriteLine(s);
                if (s.StartsWith("  ")) { Interlocked.Increment(ref hechas); ProgresoWav.Avanzar(); }
                else if (s.EndsWith(" a renderizar"))
                {
                    int c = s.LastIndexOf(", ");
                    int n = c >= 0 && int.TryParse(s.AsSpan(c + 2, s.Length - c - 2 - " a renderizar".Length), out int v) ? v : 0;
                    ProgresoWav.Sumar(n - ProgresoWav.WavEstimados);   // la cuenta real reemplaza la estimacion de Arranque (una sola barra)
                    ProgresoWav.WavEstimados = n;
                    Volatile.Write(ref total, n);
                    conTotal.Set();
                }
            };
            try
            {
                if (!ventanaProgreso)
                    Prerender.Asegurar(files, _prog, _e2103, _e2104, R, p => _pistas[p.Id] = p, log, Math.Max(1, Environment.ProcessorCount / 4), tok);
                else
                {
                    // Sin ventana mientras carga la cache; si hay algo que renderizar, ventana de progreso hasta terminar.
                    var t = Task.Run(() => Prerender.Asegurar(files, _prog, _e2103, _e2104, R, p => _pistas[p.Id] = p, log,
                                                               Math.Max(1, Environment.ProcessorCount / 4), tok));
                    ProgresoWav.Fase = ProgresoWav.Etapa.Audio;     // etapa mostrada en la interfaz (solo presentacion)
                    while (!ProgresoWav.Abierta && !t.IsCompleted && !conTotal.Wait(20)) { }   // ya abierta (Arranque genero Files\): sigue dibujando
                    if (!t.IsCompleted && (ProgresoWav.Abierta || Volatile.Read(ref total) > 0)
                        && !ProgresoWav.Esperar(t, "efectos y musica"))
                    {
                        _cancelar.Cancel();
                        try { t.Wait(3000); } catch { }   // deja terminar (poco) lo que se estaba guardando
                        Console.WriteLine("audio WAV: generacion cancelada (ventana cerrada)");
                        return false;
                    }
                    t.GetAwaiter().GetResult();
                }
                if (!tok.IsCancellationRequested) Console.WriteLine($"audio WAV: {_pistas.Count} pistas listas ({files}, {reloj.ElapsedMilliseconds} ms)");
                // Apagado de la emulacion: solo si TODAS las pistas del catalogo tienen audio (si falta alguna, sigue la placa como antes).
                int faltan = ef.Concat(mf).Concat(md).Count(id => !_pistas.ContainsKey(id));
                if (!tok.IsCancellationRequested && faltan == 0 && _pistas.Count > 0)
                {
                    _soloWav = true;
                    Console.WriteLine("audio WAV: catalogo completo -> emulacion de sonido (68000 + placa) APAGADA");
                }
                else Console.WriteLine($"audio WAV: faltan {faltan} pistas -> sigue la emulacion de sonido");
            }
            catch (Exception e) { Console.WriteLine("audio WAV: " + e.Message + " (sigue el emulador)"); }
        }
        catch (Exception e) { _firmas = null; Console.WriteLine("audio WAV desactivado: " + e.Message); }
        return true;
    }

    /// <summary>Si desde el paquete i viene un comando completo con WAV listo, lo toca y devuelve cuantos paquetes uso.</summary>
    bool DispararWav(int i, out int usados)
    {
        usados = 0;
        if (!_firmas!.TryGetValue(Hex(_paq[i]), out var cands)) return false;
        foreach (var f in cands)
        {
            // Musica: basta el 0x81 (secuencia unica por pista); los 0x86 / 0x88 que siguen se ocultan en OcultarPorWav (aunque lleguen
            // en otra pasada). Efecto: todos sus paquetes.
            int need = f.Musica ? 1 : f.Paquetes.Count;
            if (i + need > _paq.Count) continue;
            bool igual = true;
            for (int k = 0; k < need && igual; k++) igual = _paq[i + k].AsSpan().SequenceEqual(f.Paquetes[k]);
            if (!igual) continue;
            bool hay = _pistas.TryGetValue(f.Id, out var pista);
            // Efectos y musica: solo por WAV (incluidos los sostenidos 1A 1B 41 42 70 71 72 76 8C 92, con lazo hasta su 0x8F).
            // Sin WAV = silencio, nunca el emulador; la ranura queda como duena para ocultar su 0x8F.
            var p0 = f.Paquetes[0];
            int clave = f.Musica ? p0[2] & 0x7F : 0x100 | (p0[2] << 4 | p0[3]) & 0xFF;
            Cortar(clave);
            _duenos.Add(clave);
            if (hay) _sonando.Add(new VozWav { P = pista!, Bus = f.Musica ? 0 : 1, Clave = clave });   // sin WAV: silencio
            usados = need;
            Disparos++;
            return true;
        }
        return false;
    }

    /// <summary>Paquetes sueltos: 0x8F (corte de nota) de una ranura WAV se oculta y corta el WAV; un 0x8D en una ranura WAV la corta y
    /// pasa al emulador. Secuencias (musica, 0x81..0x89): siempre ocultas (la musica sale solo por WAV); 0x81 / 0x82 cortan el WAV de la
    /// secuencia, 0x83 / 0x84 lo pausan / siguen, 0x86 / 0x89 con volumen 0 lo callan y con otro lo devuelven (0x89 en rampa), 0x88 nada.</summary>
    bool OcultarPorWav(byte[] p)
    {
        if (p[1] is >= 0x81 and <= 0x89 && p.Length >= 3)
        {
            int c = p[2] & 0x7F;
            switch (p[1])
            {
                case 0x81: case 0x82: if (_duenos.Remove(c)) Cortar(c); break;
                case 0x83: foreach (var v in _sonando) if (v.Clave == c) v.Pausa = true; break;
                case 0x84: foreach (var v in _sonando) if (v.Clave == c) v.Pausa = false; break;
                case 0x86 when p.Length == 4:
                    foreach (var v in _sonando) if (v.Clave == c && v.Fundido < 0) { v.G = v.GObj = p[3] == 0 ? 0 : 1; v.GPaso = 0; }
                    break;
                case 0x89 when p.Length == 7:
                {
                    // [?] 89 sec vol tt tt 00: tt tt tomado como cuadros de 1/60 s (D0..D8: 0x2D). Vol 0 = hacia silencio.
                    double obj = p[3] == 0 ? 0 : 1, n = Math.Max(1, p[4] << 8 | p[5]) * (Tasa / 60.0);
                    foreach (var v in _sonando) if (v.Clave == c) { v.GObj = obj; v.GPaso = Math.Abs(obj - v.G) / n; }
                    break;
                }
            }
            return true;
        }
        switch (p[1])
        {
            case 0x8F when p.Length == 5:
            {
                int c = 0x100 | (p[2] << 4 | p[3]) & 0xFF;
                if (!_duenos.Contains(c)) return false;
                Cortar(c); _duenos.Remove(c); return true;
            }
            case 0x8D when p.Length == 6:
            {
                int c = 0x100 | (p[2] << 4 | p[3]) & 0xFF;
                if (_duenos.Remove(c)) Cortar(c);
                return false;
            }
        }
        return false;
    }

    void Cortar(int clave)
    {
        foreach (var v in _sonando) if (v.Clave == clave && v.Fundido < 0) v.Fundido = FundidoCorte;
    }

    /// <summary>Mezclador: suma las voces WAV (bus 0 musica, bus 1 efectos, cada uno con su volumen) a la salida de la placa emulada.</summary>
    (short, short) MezclarWav(short ml, short mr)
    {
        double l = ml, r = mr;
        for (int k = _sonando.Count - 1; k >= 0; k--)
        {
            var v = _sonando[k];
            var pcm = v.P.Pcm;
            if (v.Pausa && v.Fundido < 0) continue;                               // 0x83: no avanza ni suena
            if (v.G != v.GObj) v.G = v.G < v.GObj ? Math.Min(v.GObj, v.G + v.GPaso) : Math.Max(v.GObj, v.G - v.GPaso);
            double g = (v.Fundido >= 0 ? v.Fundido / (double)FundidoCorte : 1) * v.G;
            var (gl, gr) = _gBus[v.Bus];
            l += pcm[2 * v.Pos] * gl * g; r += pcm[2 * v.Pos + 1] * gr * g;
            v.Pos++;
            if (v.P.LazoFin > 0 && v.Pos >= v.P.LazoFin) v.Pos = v.P.LazoIni;
            bool fin = v.Pos >= v.P.Muestras || (v.Fundido >= 0 && --v.Fundido <= 0);
            if (fin) _sonando.RemoveAt(k);
        }
        return ((short)Math.Clamp((int)Math.Round(l), -32768, 32767), (short)Math.Clamp((int)Math.Round(r), -32768, 32767));
    }

    // Ganancia de salida por defecto: el original suena bajo en la PC. 4,0 = cuadruple, con recorte a 16 bits.
    const double GananciaSalida = 1.0;
    static short Amplifica(short v) => (short)Math.Clamp((int)Math.Round(v * GananciaSalida), short.MinValue, short.MaxValue);

    void Correr()
    {
        _cLat++; _iLat = _cpu.Ciclos; //LATTMP
        _resto += Es5505.Reloj / 60.0;
        long fin = _cpu.Ciclos + (long)_resto;
        _resto -= (long)_resto;
        while (_cpu.Ciclos < fin)
        {
            _bus.Duart.Avanzar(_cpu.Ciclos);
            _cpu.NivelIrq = _bus.Duart.Irq ? 6 : 0;
            if (_cpu.Parada && !_cpu.IrqPendiente)
            {
                // STOP: salta hasta el proximo evento del timer (vueltas de 4 ciclos, como el harness)
                long hasta = Math.Min(fin, _bus.Duart.ProximoCiclo);
                long vueltas = Math.Max(1, (hasta - _cpu.Ciclos + 3) / 4);
                _cpu.Ciclos += 4 * vueltas;
                continue;
            }
            if (!_cpu.Paso()) { _vivo = false; Falla = "CPU de sonido detenida: " + _cpu.Motivo; break; }
        }
        _bus.Otis.Sincronizar(_cpu.Ciclos);
    }

    public void Dispose()
    {
        try { _cancelar.Cancel(); } catch { }
        if (CuadrosEmu + CuadrosSolo > 0) Console.WriteLine($"audio: cuadros con placa emulada {CuadrosEmu}, solo WAV {CuadrosSolo}");
        if (!_dispositivo) return;
        try { Raylib.StopAudioStream(_stream); Raylib.UnloadAudioStream(_stream); Raylib.CloseAudioDevice(); } catch { }
        _dispositivo = false;
    }
}
