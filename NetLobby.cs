using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;

namespace BubbleMemories.Port;

/// <summary>
/// Descubrimiento de salas LAN para Net Play (lobby).
/// - Host: anuncia la sala por broadcast UDP en el puerto de descubrimiento y acepta una solicitud de union.
/// - Cliente: escucha anuncios y lista salas; envia solicitud de union a la sala elegida.
/// Una vez emparejados, el juego se reinicia con --net-host/--net-join para iniciar la sesion sincronizada.
/// </summary>
public sealed class NetLobby : IDisposable
{
    public const int PuertoDesc = 7130;
    const uint Magia = 0x424D4E50; // BMNP
    const byte TRoom = 10, TJoin = 11, TOk = 12;

    public enum Modo { Ninguno, Host, Buscar }
    public enum Fase { Inactivo, Buscando, Esperando, Conectando, Emparejado, Listo, Error }

    public Modo Tipo { get; private set; } = Modo.Ninguno;
    public Fase Estado { get; private set; } = Fase.Inactivo;
    public string Mensaje { get; private set; } = "";
    public int PuertoJuego { get; private set; } = 7000;
    public int Retardo { get; private set; } = 2;
    public string HostIp { get; private set; } = ""; // ip del host a la que unirse
    public bool YoListo { get; private set; }
    public bool OtroListo { get; private set; }

    // Parametros de partida (definidos por el host, aplican a ambos). Creditos: 1..9, 255 = infinito.
    public int Vidas { get; private set; } = 3;
    public bool Super { get; private set; }
    public bool Original { get; private set; }
    public bool PowerUp { get; private set; }
    public bool ClassicMusic { get; private set; } = false;
    public byte Creditos { get; private set; } = 9;

    public sealed class Sala { public string Ip = ""; public int Puerto; public long Visto; public int Vidas; public bool Super; public bool Original; public bool PowerUp; public bool ClassicMusic = false; public byte Creditos = 9; public string Texto => $"{Ip}:{Puerto}"; }
    readonly List<Sala> salas = new();
    public IReadOnlyList<Sala> Salas { get { lock (lk) return salas.ToList(); } }

    const byte TReady = 13, TUnready = 14;

    UdpClient? udp;
    Thread? hiloRx, hiloTx;
    volatile bool correr;
    readonly object lk = new();
    IPEndPoint? cliente; // (host) cliente emparejado
    bool aceptado;

    public void IniciarHost(int puertoJuego, int retardo, int vidas = 3, bool super = false, bool original = false, bool powerUp = false, byte creditos = 9, bool classicMusic = false)
    {
        Detener();
        Tipo = Modo.Host; PuertoJuego = puertoJuego; Retardo = Math.Clamp(retardo, 0, 4);
        Vidas = Math.Clamp(vidas, 1, 99); Super = super; Original = original; PowerUp = powerUp; ClassicMusic = classicMusic; Creditos = creditos == 0 ? (byte)9 : (creditos == 255 ? (byte)255 : (byte)Math.Clamp((int)creditos, 1, 9));
        try
        {
            udp = new UdpClient();
            udp.EnableBroadcast = true;
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, PuertoDesc));
            correr = true;
            hiloRx = new Thread(RxHost) { IsBackground = true, Name = "LobbyHostRx" };
            hiloTx = new Thread(TxHost) { IsBackground = true, Name = "LobbyHostTx" };
            hiloRx.Start(); hiloTx.Start();
            Estado = Fase.Esperando;
            Mensaje = $"ROOM AT {IpLocal()}:{puertoJuego}  WAITING...";
        }
        catch (Exception e) { Estado = Fase.Error; Mensaje = "ERROR: " + e.Message; }
    }

    public void IniciarBusqueda(int retardo)
    {
        Detener();
        Tipo = Modo.Buscar; Retardo = Math.Clamp(retardo, 0, 4);
        try
        {
            udp = new UdpClient();
            udp.EnableBroadcast = true;
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, PuertoDesc));
            correr = true;
            hiloRx = new Thread(RxBuscar) { IsBackground = true, Name = "LobbyJoinRx" };
            hiloRx.Start();
            Estado = Fase.Buscando;
            Mensaje = "SEARCHING FOR ROOMS...";
        }
        catch (Exception e) { Estado = Fase.Error; Mensaje = "ERROR: " + e.Message; }
    }

    public void Unirse(Sala s)
    {
        if (Tipo != Modo.Buscar || udp == null) return;
        HostIp = s.Ip; PuertoJuego = s.Puerto;
        Estado = Fase.Conectando; Mensaje = $"JOINING {s.Ip}:{s.Puerto}...";
        try
        {
            var ep = new IPEndPoint(IPAddress.Parse(s.Ip), PuertoDesc);
            var pkt = Armar(TJoin, 0, 0, false);
            for (int i = 0; i < 5; i++) udp.Send(pkt, pkt.Length, ep);
        }
        catch { Estado = Fase.Error; Mensaje = "FAILED TO JOIN"; }
    }

    public void MarcarListo(bool listo)
    {
        YoListo = listo;
        try
        {
            IPEndPoint? dst = null;
            if (Tipo == Modo.Host) dst = cliente;
            else if (Tipo == Modo.Buscar && HostIp.Length > 0) dst = new IPEndPoint(IPAddress.Parse(HostIp), PuertoDesc);
            if (dst != null && udp != null)
            {
                var pkt = Armar(listo ? TReady : TUnready, PuertoJuego, 0, false);
                for (int i = 0; i < 3; i++) udp.Send(pkt, pkt.Length, dst);
            }
        }
        catch { }
        ActualizarListo();
    }

    void ActualizarListo()
    {
        if (Estado == Fase.Emparejado || Estado == Fase.Listo)
        {
            if (YoListo && OtroListo) { Estado = Fase.Listo; Mensaje = "BOTH READY - STARTING..."; }
            else
            {
                Estado = Fase.Emparejado;
                string yo = YoListo ? "YES" : "NO", otro = OtroListo ? "YES" : "NO";
                Mensaje = $"CONNECTED - YOU: {yo}  PARTNER: {otro}";
            }
        }
    }

    void TxHost()
    {
        while (correr)
        {
            try
            {
                var pkt = Armar(TRoom, PuertoJuego, 0, true);
                foreach (var b in Broadcasts()) udp!.Send(pkt, pkt.Length, new IPEndPoint(b, PuertoDesc));
            }
            catch { }
            for (int i = 0; i < 10 && correr; i++) Thread.Sleep(100);
        }
    }

    void RxHost()
    {
        var ep = new IPEndPoint(IPAddress.Any, 0);
        while (correr)
        {
            try
            {
                var d = udp!.Receive(ref ep);
                if (!Leer(d, out var t, out _, out _, out _, out _, out _)) continue;
                if (t == TJoin && (!aceptado || Estado == Fase.Emparejado))
                {
                    aceptado = true; cliente = ep;
                    HostIp = ep.Address.ToString();
                    var ok = Armar(TOk, PuertoJuego, (byte)Retardo, true);
                    for (int i = 0; i < 8; i++) { udp.Send(ok, ok.Length, ep); Thread.Sleep(20); }
                    YoListo = OtroListo = false;
                    Estado = Fase.Emparejado; Mensaje = $"PLAYER CONNECTED ({ep.Address})";
                }
                else if (aceptado && cliente != null && ep.Address.Equals(cliente.Address))
                {
                    if (t == TReady) { OtroListo = true; ActualizarListo(); }
                    else if (t == TUnready) { OtroListo = false; ActualizarListo(); }
                }
            }
            catch (SocketException) { if (!correr) break; }
            catch (ObjectDisposedException) { break; }
            catch { }
        }
    }

    void RxBuscar()
    {
        var ep = new IPEndPoint(IPAddress.Any, 0);
        while (correr)
        {
            try
            {
                var d = udp!.Receive(ref ep);
                if (!Leer(d, out var t, out var puerto, out var extra, out var vidas, out var flags, out var creditos)) continue;
                if (t == TRoom)
                {
                    string ip = ep.Address.ToString();
                    lock (lk)
                    {
                        var s = salas.FirstOrDefault(x => x.Ip == ip && x.Puerto == puerto);
                        if (s == null) { s = new Sala { Ip = ip, Puerto = puerto }; salas.Add(s); }
                        s.Visto = Environment.TickCount64;
                        s.Vidas = vidas; s.Super = (flags & 1) != 0; s.Original = (flags & 2) != 0; s.PowerUp = (flags & 4) != 0; s.ClassicMusic = (flags & 8) != 0; s.Creditos = creditos;
                        salas.RemoveAll(x => Environment.TickCount64 - x.Visto > 4000);
                    }
                    if (Estado == Fase.Buscando) Mensaje = salas.Count == 0 ? "SEARCHING FOR ROOMS..." : "SELECT A ROOM";
                }
                else if (t == TOk && Estado == Fase.Conectando)
                {
                    Retardo = Math.Clamp((int)extra, 0, 4);
                    Vidas = vidas; Super = (flags & 1) != 0; Original = (flags & 2) != 0; PowerUp = (flags & 4) != 0; ClassicMusic = (flags & 8) != 0; Creditos = creditos;
                    HostIp = ep.Address.ToString(); PuertoJuego = puerto;
                    YoListo = OtroListo = false;
                    Estado = Fase.Emparejado; Mensaje = $"CONNECTED TO {HostIp}:{PuertoJuego}";
                }
                else if ((Estado == Fase.Emparejado || Estado == Fase.Listo) && HostIp == ep.Address.ToString())
                {
                    if (t == TReady) { OtroListo = true; ActualizarListo(); }
                    else if (t == TUnready) { OtroListo = false; ActualizarListo(); }
                }
            }
            catch (SocketException) { if (!correr) break; }
            catch (ObjectDisposedException) { break; }
            catch { }
        }
    }

    byte[] Armar(byte tipo, int puerto, byte extra = 0, bool conCfg = false)
    {
        int len = conCfg ? 14 : 11;
        var d = new byte[len];
        BitConverter.GetBytes(Magia).CopyTo(d, 0);
        d[4] = tipo;
        BitConverter.GetBytes(puerto).CopyTo(d, 5);
        d[9] = 1; d[10] = extra;
        if (conCfg)
        {
            d[11] = (byte)Math.Clamp(Vidas, 1, 99);
            byte flags = 0; if (Super) flags |= 1; if (Original) flags |= 2; if (PowerUp) flags |= 4; if (ClassicMusic) flags |= 8;
            d[12] = flags;
            d[13] = Creditos == 0 ? (byte)9 : Creditos;
        }
        return d;
    }
    static bool Leer(byte[] d, out byte tipo, out int puerto, out byte extra, out int vidas, out byte flags, out byte creditos)
    {
        tipo = 0; puerto = 0; extra = 0; vidas = 3; flags = 0; creditos = 9;
        if (d.Length < 10 || BitConverter.ToUInt32(d, 0) != Magia) return false;
        tipo = d[4]; puerto = BitConverter.ToInt32(d, 5);
        if (d.Length >= 11) extra = d[10];
        if (d.Length >= 14) { vidas = d[11] == 0 ? 3 : d[11]; flags = d[12]; creditos = d[13] == 0 ? (byte)9 : d[13]; }
        return true;
    }

    public static string IpLocal()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork) return ua.Address.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    static IEnumerable<IPAddress> Broadcasts()
    {
        var res = new HashSet<string> { "255.255.255.255" };
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                    var ip = ua.Address.GetAddressBytes(); var m = ua.IPv4Mask.GetAddressBytes();
                    var b = new byte[4]; for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~m[i]);
                    res.Add(new IPAddress(b).ToString());
                }
            }
        }
        catch { }
        foreach (var s in res) if (IPAddress.TryParse(s, out var a)) yield return a;
    }

    public void Detener() => Dispose();

    public void Dispose()
    {
        correr = false;
        try { udp?.Close(); } catch { }
        try { udp?.Dispose(); } catch { }
        udp = null;
        try { hiloRx?.Join(200); } catch { }
        try { hiloTx?.Join(200); } catch { }
        hiloRx = hiloTx = null;
        aceptado = false; cliente = null; YoListo = OtroListo = false;
        lock (lk) salas.Clear();
        if (Estado != Fase.Listo) { Estado = Fase.Inactivo; Mensaje = ""; }
        Tipo = Modo.Ninguno;
    }
}
