using System.Net;
using System.Net.Sockets;

namespace BubbleMemories.Port;

/// <summary>
/// Net Play LAN (lockstep determinista) para modo ventana.
/// - UDP, host/cliente, retardo de entrada configurable (0..4 frames).
/// - Cada frame simulado N usa las entradas locales y remotas de N. Con retardo d, la entrada fisica
///   muestreada ahora se programa para N+d; los frames 0..d-1 usan entradas neutras para poder arrancar.
/// - Cada lado envia su contribucion (solo los jugadores que controla; el resto neutro 0xFF) y se combinan
///   con AND (activo en 0): vale el bit pulsado de quien corresponda.
///   MVP: HOST controla P1 (+ moneda), CLIENT controla P2.
/// - Si falta la entrada remota del frame a simular, la simulacion se detiene ("WAITING FOR PEER").
/// - Pensado para 60 fps de logica (el modo ventana fuerza 60 fps con netplay activo).
/// </summary>
public sealed class Netplay : IDisposable
{
    public enum Rol { Ninguno, Host, Cliente }
    public enum Estado { Desconectado, Esperando, Conectado, Sincronizado, Error, Bye }

    const int PuertoDef = 7000;
    const uint Magia = 0x424D4E50; // "BMNP"
    const byte Ver = 1;
    const byte THola = 1, TBien = 2, TEntrada = 3, TPing = 4, TBye = 5, TPausa = 6, TReanudar = 7;

    public Rol Papel { get; }
    public int Retardo { get; private set; }
    public int Frame { get; private set; }
    public Estado Sit { get; private set; } = Estado.Desconectado;
    public string Mensaje { get; private set; } = "";
    public bool PausadoPorPeer { get; private set; }

    readonly UdpClient udp;
    IPEndPoint? remoto;
    readonly object lk = new();
    volatile bool correr;

    // buffers por frame (ventana deslizante)
    readonly Dictionary<int, byte[]> local = new();
    readonly Dictionary<int, byte[]> remota = new();
    readonly byte[] neutral = Enumerable.Repeat((byte)0xFF, 32).ToArray();

    // mascara de control local: bits que este lado puede pulsar (0 = controlado/puede activarse)
    readonly byte[] control;

    // arranque sincronizado
    long ultimoRx;

    public Netplay(Rol papel, string ip, int puerto, int retardo)
    {
        Papel = papel;
        Retardo = Math.Clamp(retardo, 0, 4);
        control = papel == Rol.Host ? MascaraHost() : MascaraCliente();
        udp = new UdpClient(papel == Rol.Host ? new IPEndPoint(IPAddress.Any, puerto) : new IPEndPoint(IPAddress.Any, 0));
        try { udp.Client.ReceiveBufferSize = 1 << 20; udp.Client.SendBufferSize = 1 << 20; } catch { }
        if (papel == Rol.Cliente)
        {
            if (!IPAddress.TryParse(ip, out var addr))
            {
                try { addr = Dns.GetHostAddresses(ip).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Loopback; }
                catch { addr = IPAddress.Loopback; }
            }
            remoto = new IPEndPoint(addr, puerto);
            Sit = Estado.Esperando;
            Mensaje = $"CONNECTING TO {remoto}...";
        }
        else
        {
            Sit = Estado.Esperando;
            Mensaje = $"WAITING ON PORT {puerto}...";
        }
        correr = true;
        new Thread(Recibir) { IsBackground = true, Name = "NetplayRx" }.Start();
        new Thread(Mantener) { IsBackground = true, Name = "NetplayTx" }.Start();
    }

    // ---- mascaras de control (bits controlados = 0 en la mascara de "forzar neutro fuera de control"?)
    // Definimos controlMask[b] con 1 en bits controlados por este lado. Contribucion = (ports & controlMask) | ~controlMask.
    // Combinado = contribLocal & contribRemota (activo en 0). Moneda controlada por ambos (OR de pulsacion).
    static byte[] MascaraHost()
    {
        var m = new byte[32];
        m[0x00] |= 0x10; m[0x01] |= 0x10; // moneda
        m[0x02] |= 0x10; // inicio P1
        m[0x03] |= 0x0F; // botones P1
        m[0x07] |= 0x0F; // direcciones P1
        return m;
    }
    static byte[] MascaraCliente()
    {
        var m = new byte[32];
        m[0x00] |= 0x10; m[0x01] |= 0x10; // moneda (permitida)
        m[0x02] |= 0x20; // inicio P2
        m[0x03] |= 0xF0; // botones P2
        m[0x07] |= 0xF0; // direcciones P2
        return m;
    }
    static byte[] Contribucion(byte[] ports, byte[] controlMask)
    {
        var o = new byte[32];
        for (int i = 0; i < 32; i++) o[i] = (byte)((ports[i] & controlMask[i]) | ~controlMask[i]);
        return o;
    }

    // ---- API del bucle de juego
    /// <summary>Registra la entrada fisica local para un frame simulado y la envia. Devuelve el frame programado.</summary>
    public int EnviarLocal(byte[] puertosFisicos)
    {
        // En partida online de 2 jugadores: HOST = P1, CLIENTE = P2.
        // El cliente usa sus controles locales de P1 y se mapean a P2 en el juego.
        var src = Papel == Rol.Cliente ? RemapP1aP2(puertosFisicos) : puertosFisicos;
        int f;
        lock (lk)
        {
            f = Frame + Retardo; // se usara dentro de Retardo frames
            local[f] = Contribucion(src, control);
        }
        EnviarEntrada(f);
        return f;
    }

    /// <summary>Copia los controles locales de P1 a las posiciones de P2 (para que el cliente juegue como P2 con sus controles habituales).</summary>
    static byte[] RemapP1aP2(byte[] p)
    {
        var o = (byte[])p.Clone();
        // direcciones: P1 nibble bajo de 0x07 -> P2 nibble alto
        o[0x07] = (byte)((p[0x07] & 0x0F) | ((p[0x07] & 0x0F) << 4));
        // botones: P1 nibble bajo de 0x03 -> P2 nibble alto
        o[0x03] = (byte)((p[0x03] & 0x0F) | ((p[0x03] & 0x0F) << 4));
        // inicio: P1 bit 4 -> P2 bit 5
        o[0x02] = (byte)(p[0x02] & ~0x20);
        if ((p[0x02] & 0x10) == 0) o[0x02] &= 0xDF; else o[0x02] |= 0x20;
        // limpiar P1 (el cliente no controla P1)
        o[0x02] |= 0x10;
        o[0x03] |= 0x0F;
        o[0x07] |= 0x0F;
        // moneda se conserva (ambos pueden)
        return o;
    }

    /// <summary>Intenta obtener las entradas combinadas del frame simulado actual. Avanza Frame si estan listas.</summary>
    public bool Consumir(out byte[] combinados)
    {
        lock (lk)
        {
            combinados = neutral;
            if (Sit == Estado.Error || Sit == Estado.Desconectado || Sit == Estado.Bye) return false;
            if ((Sit == Estado.Sincronizado || Sit == Estado.Conectado) && remoto != null && ultimoRx != 0 && Environment.TickCount64 - ultimoRx > 5000)
            {
                Sit = Estado.Desconectado;
                Mensaje = Papel == Rol.Host ? "GUEST DISCONNECTED" : "HOST DISCONNECTED";
                return false;
            }
            if (Sit != Estado.Sincronizado)
            {
                Mensaje = Sit == Estado.Conectado ? "SYNCHRONIZING..." : Mensaje;
                return false;
            }
            int f = Frame;
            if (!local.TryGetValue(f, out var l) || !remota.TryGetValue(f, out var r))
            {
                // si llevamos mucho sin recibir, se detecta arriba; aqui solo esperamos
                Mensaje = Papel == Rol.Host ? "WAITING GUEST..." : "WAITING HOST...";
                return false;
            }
            var c = new byte[32];
            for (int i = 0; i < 32; i++) c[i] = (byte)(l[i] & r[i]);
            combinados = c;
            Frame++;
            int viejo = Frame - 30;
            if (viejo >= 0) { local.Remove(viejo); remota.Remove(viejo); }
            Mensaje = $"ONLINE F{Frame} D{Retardo}";
            return true;
        }
    }

    /// <summary>Prefija entradas neutras para los frames de retardo y marca listo para arrancar.</summary>
    public void PrepararArranque()
    {
        lock (lk)
        {
            for (int i = 0; i < Retardo; i++)
            {
                local.TryAdd(i, (byte[])neutral.Clone());
                remota.TryAdd(i, (byte[])neutral.Clone());
            }
            Frame = 0;
        }
    }

    // ---- red
    void Mantener()
    {
        while (correr)
        {
            try
            {
                lock (lk)
                {
                    if (Sit == Estado.Esperando && Papel == Rol.Cliente && remoto != null)
                        Enviar(remoto, Armar(THola, -1, null));
                    if (Sit == Estado.Conectado || Sit == Estado.Sincronizado)
                    {
                        // reenviar inputs recientes (con bundling cada paquete lleva historial)
                        int latest = Frame + Retardo;
                        int cur = Frame;
                        if (latest >= 0) EnviarEntrada(latest);
                        if (cur >= 0 && cur != latest) EnviarEntrada(cur);
                        // respaldo extra por si el peer va atrasado
                        int prev = latest - 1;
                        if (prev >= 0 && prev != cur) EnviarEntrada(prev);
                    }
                }
            }
            catch { }
            Thread.Sleep(30);
        }
    }

    void Recibir()
    {
        IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
        while (correr)
        {
            try
            {
                byte[] d = udp.Receive(ref ep);
                if (d.Length < 10) continue;
                uint mag = BitConverter.ToUInt32(d, 0);
                if (mag != Magia) continue;
                byte tipo = d[4];
                int frame = BitConverter.ToInt32(d, 5);
                byte rd = d[9];
                lock (lk)
                {
                    ultimoRx = Environment.TickCount64;
                    if (Papel == Rol.Host)
                    {
                        if (tipo == THola)
                        {
                            remoto = ep;
                            ultimoRx = Environment.TickCount64;
                            // host impone retardo
                            Enviar(ep, Armar(TBien, -1, new[] { (byte)Retardo }));
                            if (Sit == Estado.Esperando) { Sit = Estado.Conectado; Mensaje = $"CONNECTED {ep}"; }
                        }
                        else if (tipo == TEntrada && ep.Equals(remoto)) GuardarRemota(frame, d);
                    }
                    else // Cliente
                    {
                        if (tipo == TBien)
                        {
                            Retardo = Math.Clamp((int)rd, 0, 4);
                            ultimoRx = Environment.TickCount64;
                            Sit = Estado.Conectado; Mensaje = "CONNECTED TO HOST";
                        }
                        else if (tipo == TEntrada) GuardarRemota(frame, d);
                    }
                    if (tipo == TBye)
                    {
                        Sit = Estado.Bye;
                        Mensaje = "DISCONNECTED";
                    }
                    else if (tipo == TPausa)
                    {
                        PausadoPorPeer = true;
                    }
                    else if (tipo == TReanudar)
                    {
                        PausadoPorPeer = false;
                    }
                    if (Sit == Estado.Conectado)
                    {
                        // pasar a sincronizado cuando ya tenemos acuerdo (simple: ambos conectados) y preparados
                        Sit = Estado.Sincronizado;
                        ultimoRx = Environment.TickCount64;
                    }
                }
            }
            catch (SocketException) { if (!correr) break; }
            catch (ObjectDisposedException) { break; }
            catch { if (!correr) break; }
        }
    }

    void GuardarRemota(int frame, byte[] d)
    {
        if (d.Length >= 10 + 32)
        {
            // formato con bundling: [count:1][input_f-count+1:32]...[input_f:32]
            if (d.Length >= 11 + 32)
            {
                int count = d[10];
                if (count >= 1 && count <= 16 && d.Length >= 11 + count * 32)
                {
                    int baseFrame = frame - count + 1;
                    for (int i = 0; i < count; i++)
                    {
                        int ff = baseFrame + i;
                        if (ff < 0) continue;
                        var p = new byte[32];
                        Buffer.BlockCopy(d, 11 + i * 32, p, 0, 32);
                        remota[ff] = p;
                    }
                    if (Sit == Estado.Esperando && Papel == Rol.Cliente) { Sit = Estado.Conectado; Mensaje = "CONNECTED"; }
                    return;
                }
            }
            // formato anterior: payload directo de 32 bytes
            var single = new byte[32];
            Buffer.BlockCopy(d, 10, single, 0, 32);
            remota[frame] = single;
        }
        if (Sit == Estado.Esperando && Papel == Rol.Cliente) { Sit = Estado.Conectado; Mensaje = "CONNECTED"; }
    }

    void EnviarEntrada(int f)
    {
        IPEndPoint? r;
        byte[]? payload;
        lock (lk)
        {
            r = remoto;
            if (r == null) { return; }
            // bundling: incluir ultimos N inputs terminando en f para tolerar perdida de paquetes
            const int N = 5;
            int start = Math.Max(0, f - N + 1);
            // buscar inicio contiguo disponible hacia atras desde f
            while (start <= f && !local.ContainsKey(start)) start++;
            if (start > f || !local.ContainsKey(f)) return;
            int count = f - start + 1;
            payload = new byte[1 + count * 32];
            payload[0] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                if (!local.TryGetValue(start + i, out var inp)) inp = neutral;
                Buffer.BlockCopy(inp, 0, payload, 1 + i * 32, 32);
            }
        }
        try { Enviar(r, Armar(TEntrada, f, payload)); } catch { }
    }

    byte[] Armar(byte tipo, int frame, byte[]? payload)
    {
        payload ??= Array.Empty<byte>();
        var d = new byte[10 + payload.Length];
        BitConverter.GetBytes(Magia).CopyTo(d, 0);
        d[4] = tipo;
        BitConverter.GetBytes(frame).CopyTo(d, 5);
        d[9] = (byte)Retardo;
        Buffer.BlockCopy(payload, 0, d, 10, payload.Length);
        return d;
    }

    void Enviar(IPEndPoint ep, byte[] d) { try { udp.Send(d, d.Length, ep); } catch { } }

    /// <summary>Notifica desconexion voluntaria al peer (best effort).</summary>
    public void NotificarDesconexion()
    {
        IPEndPoint? r;
        lock (lk) r = remoto;
        if (r == null) return;
        var pkt = Armar(TBye, -1, null);
        for (int i = 0; i < 5; i++) { try { udp.Send(pkt, pkt.Length, r); } catch { } }
    }

    /// <summary>Notifica pausa/reanudacion al peer (best effort).</summary>
    public void EnviarPausa(bool pausa)
    {
        IPEndPoint? r;
        lock (lk) r = remoto;
        if (r == null) return;
        var pkt = Armar(pausa ? TPausa : TReanudar, -1, null);
        for (int i = 0; i < 3; i++) { try { udp.Send(pkt, pkt.Length, r); } catch { } }
    }

    public void Dispose()
    {
        correr = false;
        try { udp.Close(); } catch { }
        try { udp.Dispose(); } catch { }
        Sit = Estado.Desconectado;
        Mensaje = "DESCONECTADO";
    }
}
