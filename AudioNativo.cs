using System.Diagnostics;
using Raylib_cs;
using SN = SoundNative;
using SNT = SoundNative.Test;

namespace BubbleMemories.Port;

/// <summary>
/// Audio nativo (checkpoint 00127): el driver de sonido traducido a C# (port/sound-native/SoundNative) renderiza en vivo.
/// Sin 68000 emulado, sin WAV/FLAC, sin prerender. Datos leidos directo de Files\ (DatosJuego, Arranque.cs):
/// sonido_prog.bin (programa de sonido), sonido_e21-03.bin / sonido_e21-04.bin (muestras ES5505) y programa.bin (cmds 0x21 de la CPU principal).
/// Los comandos llegan por el anillo DPRAM del juego (C00000..C003FF, W(C00480) = indice * 2): cada paquete nuevo se reenvia en orden
/// al anillo del driver (RingDpram.Enviar). El hibrido anterior (Audio.cs, Sonido\Nucleo, Prerender, Flac) esta en Port-Last\_hibrido_bak\.
/// </summary>
public sealed class AudioNativo : IDisposable
{
    /// <summary>Ganancia de salida (el nivel nativo es bajo, ~-37..-42 dBFS en efectos). Prioridad: SN_GANANCIA > Gain.</summary>
    public const int Gain = 24;
    const int Bloque = 1024;                             // muestras estereo por UpdateAudioStream (igual que SoundTest)

    readonly Mem _m;
    readonly SNT.SesionTest _s;
    readonly SN.Es5505Audio _a;
    readonly List<short> _pcm = new();
    readonly Queue<short> _cola = new();
    readonly short[] _buf = new short[Bloque * 2];
    readonly int _gain;
    readonly bool _log = Environment.GetEnvironmentVariable("SN_LOG_AUDIO") == "1";
    AudioStream _stream;
    bool _dispositivo, _vivo = true;
    int _escaneado = -1;                                 // proximo byte del anillo del juego sin leer (-1 = sincronizar al primer cuadro)
    double _msResto;
    // Hilo de audio (00127 paso 7): con dispositivo, el driver y el render (~5-7 ms por cuadro) corren fuera del hilo del juego.
    // El hilo del juego solo lee el anillo y encola UN trabajo por cuadro (sus paquetes, en orden); el hilo de audio los procesa en orden.
    readonly System.Collections.Concurrent.BlockingCollection<List<byte[]>> _trabajos = new();
    readonly object _llave = new();                      // protege _cola (hilo de audio escribe, hilo del juego lee)
    Thread? _hilo;

    public double Ajuste => 0;                           // el driver avanza con el cuadro del juego; la cola (tope 0,5 s) absorbe la deriva
    public string? Falla { get; private set; }
    public int VolumenEfectos = 100, VolumenMusica = 100;   // SoundNative mezcla en un solo bus: se usa el mayor de los dos
    public Action<short, short>? Copia;                  // diagnostico (Program.cs PORT_AUDIO): cada muestra de salida
    public long Muestras, NoNulas, Cuadros, Paquetes;
    public double MsTotal, MsMax;
    public double MsJuego, MsJuegoMax; public long CuadrosJuego;   // coste de Cuadro en el hilo del juego                        // tiempo de Cuadro (driver + render), para medir el coste por cuadro
    public readonly List<string> Registro = new();       // diagnostico: paquetes reenviados (cuadro: hex)

    public AudioNativo(Mem m, DatosJuego? datos = null)
    {
        _m = m;
        datos ??= Arranque.LeerFiles() ?? throw new InvalidOperationException("audio nativo: falta Files\\ (sonido_prog.bin, sonido_e21-03/04.bin)");
        var muestras = new short[0x400000];             // = Es5505Audio.CargarMuestras: byte << 8, e21-03 en 0, e21-04 en 0x200000
        for (int i = 0; i < datos.E2103.Length; i++) muestras[i] = (short)(datos.E2103[i] << 8);
        for (int i = 0; i < datos.E2104.Length; i++) muestras[0x200000 + i] = (short)(datos.E2104[i] << 8);
        // Id 0 del catalogo (reposo: 03 80 01..04), unico sonido que usa la sesion; el resto lo pide el juego por el anillo.
        var id0 = new SNT.Sonido(0, "CTRL", "control-80", Array.Empty<byte>(),
            new[] { new byte[] { 3, 0x80, 1 }, new byte[] { 3, 0x80, 2 }, new byte[] { 3, 0x80, 3 }, new byte[] { 3, 0x80, 4 } }, 0, null);
        _s = new SNT.SesionTest(datos.SonidoProg, new[] { id0 }, muestras, cmdsPrincipal: CmdsPrincipal(datos.Programa));
        _a = new SN.Es5505Audio(_s.Bus, muestras, _s.Bus.TiempoUs);
        _s.Driver.Esp = _a.Esp;
        _gain = int.TryParse(Environment.GetEnvironmentVariable("SN_GANANCIA"), out int g) && g > 0 ? g : Gain;
        if (_log) Console.WriteLine($"audio nativo: listo, {_a.Frecuencia} Hz, ganancia x{_gain}");
    }

    /// <summary>Tabla de 10 cmds [04][21][i][v] de la ROM principal en 0x17FD00 (= Bus.CargarCmdsPrincipal, desde programa.bin big-endian).</summary>
    static uint[]? CmdsPrincipal(byte[] prog)
    {
        const int Off = 0x17FD00, N = 10;
        if (prog.Length < Off + 4 * N) return null;
        var r = new uint[N];
        for (int i = 0; i < N; i++)
        {
            int a = Off + 4 * i;
            r[i] = (uint)(prog[a] << 24 | prog[a + 1] << 16 | prog[a + 2] << 8 | prog[a + 3]);
            if (r[i] >> 24 != 4 || (r[i] >> 16 & 0xFF) != 0x21 || (r[i] >> 8 & 0xFF) != i) return null;
        }
        return r;
    }

    /// <summary>Abre el dispositivo (despues de InitWindow o antes; sin dispositivo el driver sigue, sin salida).</summary>
    public void Abrir()
    {
        try
        {
            Raylib.InitAudioDevice();
            if (!Raylib.IsAudioDeviceReady()) { Falla = "sin dispositivo de audio"; return; }
            Raylib.SetAudioStreamBufferSizeDefault(Bloque);
            _stream = Raylib.LoadAudioStream((uint)_a.Frecuencia, 16, 2);
            Raylib.PlayAudioStream(_stream);
            _dispositivo = true;
            if (Environment.GetEnvironmentVariable("SN_AUDIO_SINCRONO") != "1")
            {
                _hilo = new Thread(Bucle) { IsBackground = true, Name = "audio nativo", Priority = ThreadPriority.AboveNormal };
                _hilo.Start();
            }
        }
        catch (Exception e) { Falla = "audio: " + e.Message; _dispositivo = false; }
    }

    /// <summary>Una pasada del juego (1/60 s): reenvia los paquetes nuevos del anillo, avanza el driver y alimenta el stream.</summary>
    public void Cuadro()
    {
        if (!_vivo) return;
        var tj = Stopwatch.GetTimestamp();
        try { CuadroJuego(); }
        finally { double d = Stopwatch.GetElapsedTime(tj).TotalMilliseconds; MsJuego += d; MsJuegoMax = Math.Max(MsJuegoMax, d); CuadrosJuego++; }
    }

    void CuadroJuego()
    {
        if (_hilo != null)
        {
            var paq = new List<byte[]>();
            Leer(paq);
            _trabajos.Add(paq);
        }
        else
        {
            var paq = new List<byte[]>();
            Leer(paq);
            Procesar(paq);
        }
        if (!_dispositivo) return;
        try
        {
            lock (_llave)
            {
                while (_cola.Count > _a.Frecuencia) _cola.Dequeue();      // tope ~0,5 s de retraso (estereo: 2 valores por muestra)
                while (Raylib.IsAudioStreamProcessed(_stream))
                {
                    for (int k = 0; k < _buf.Length; k++) _buf[k] = _cola.Count > 0 ? _cola.Dequeue() : (short)0;
                    Raylib.UpdateAudioStream(_stream, (ReadOnlySpan<short>)_buf, Bloque);
                }
            }
        }
        catch (Exception e) { _dispositivo = false; Falla = "audio: " + e.Message; }
    }

    void Bucle()
    {
        foreach (var paq in _trabajos.GetConsumingEnumerable())
            if (_vivo) Procesar(paq);
    }

    /// <summary>Un cuadro de audio: paquetes al driver, 1/60 s de driver, render y ganancia -> cola de salida.</summary>
    void Procesar(List<byte[]> paq)
    {
        var t0 = Stopwatch.GetTimestamp();
        try
        {
            foreach (var p in paq) _s.Ring.Enviar(p);
            if (_s.Ring.Escritos.Count > 1000) _s.Ring.Escritos.Clear();
            _msResto += 1000.0 / 60;
            int ms = (int)_msResto; _msResto -= ms;
            _s.Avanzar(ms);
            if (_s.Driver.Eventos.Count > 10000) _s.Driver.Eventos.Clear();
            _pcm.Clear();
            _a.Render(_s.Bus.TiempoUs, _pcm);
            _a.Compactar();
            int vol = Math.Clamp(Math.Max(VolumenEfectos, VolumenMusica), 0, 100);
            for (int i = 0; i + 1 < _pcm.Count; i += 2)
            {
                short l = (short)Math.Clamp(_pcm[i] * _gain * vol / 100, short.MinValue, short.MaxValue);
                short r = (short)Math.Clamp(_pcm[i + 1] * _gain * vol / 100, short.MinValue, short.MaxValue);
                Muestras++; if (l != 0 || r != 0) NoNulas++;
                Copia?.Invoke(l, r);
                if (_dispositivo) lock (_llave) { _cola.Enqueue(l); _cola.Enqueue(r); }
            }
        }
        catch (Exception e) { _vivo = false; Falla = "audio nativo: " + e.Message; }
        Cuadros++;
        double dt = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        MsTotal += dt; MsMax = Math.Max(MsMax, dt);
        if (_log && Cuadros % 600 == 0) Console.WriteLine($"audio nativo: cuadros {Cuadros} ms/cuadro medio {MsTotal / Cuadros:F3} max {MsMax:F3} muestras {Muestras} no nulas {NoNulas} paquetes {Paquetes} hilo {(_hilo != null ? "si" : "no")} pendientes {_trabajos.Count} juego ms medio {MsJuego / Math.Max(1, CuadrosJuego):F3} max {MsJuegoMax:F3}");
    }

    /// <summary>Paquetes nuevos del anillo del juego (B largo, B codigo, datos), en orden, al anillo del driver.</summary>
    void Leer(List<byte[]> salida)
    {
        int fin = (_m.W(0xC00480) >> 1) & 0x3FF;
        if (_escaneado < 0) _escaneado = 0;               // el juego arranca el anillo en 0 (SoundInit)
        while (_escaneado != fin)
        {
            int largo = _m.B(0xC00000u + (uint)_escaneado);
            int libres = (fin - _escaneado) & 0x3FF;
            if (largo < 2 || largo > libres) { _escaneado = fin; break; }    // fuera de paso: resincroniza en el puntero del juego
            var p = new byte[largo];
            for (int k = 0; k < largo; k++) p[k] = _m.B(0xC00000u + (uint)((_escaneado + k) & 0x3FF));
            salida.Add(p);
            Paquetes++;
            if (_log) { string h = Convert.ToHexString(p); Registro.Add($"{Cuadros}: {h}"); Console.WriteLine($"audio nativo: cuadro {Cuadros} paquete {h}"); }
            _escaneado = (_escaneado + largo) & 0x3FF;
        }
    }

    public void Dispose()
    {
        _trabajos.CompleteAdding();
        _hilo?.Join(2000);
        if (_log) Console.WriteLine($"audio nativo: fin cuadros {Cuadros} ms/cuadro medio {(Cuadros > 0 ? MsTotal / Cuadros : 0):F3} max {MsMax:F3} no nulas {NoNulas}/{Muestras} | hilo del juego ms/cuadro medio {MsJuego / Math.Max(1, CuadrosJuego):F3} max {MsJuegoMax:F3}");
        if (_dispositivo)
        {
            try { Raylib.UnloadAudioStream(_stream); Raylib.CloseAudioDevice(); } catch { }
            _dispositivo = false;
        }
    }
}
