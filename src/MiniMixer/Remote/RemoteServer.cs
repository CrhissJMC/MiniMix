using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiniMixer.Remote;

/// <summary>
/// Servidor del control remoto: entrega la página del celular y mantiene un WebSocket por dispositivo.
/// Usa TcpListener y no HttpListener porque éste exige administrador para escuchar en la red.
///
/// Seguridad:
///  - Sólo atiende direcciones privadas (la red local).
///  - Hasta autenticarse, un cliente no recibe nada ni puede enviar órdenes. El token no viaja por la red:
///    el servidor envía un número al azar y el celular responde HMAC-SHA256(token, número).
///  - Se rechazan conexiones abiertas desde otras páginas web (cabecera Origin).
///  - Tamaños, tiempos y número de conexiones limitados.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private const int MaxHeaderBytes = 8192, MaxMessageBytes = 4096, MaxConnections = 24;
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(20); // la página envía un latido cada 5 s
    private static readonly byte[] Page = Load("page.html");
    /// <summary>La app de Android (la incluye tools\build-android.ps1); vacío si no se compiló.</summary>
    private static readonly byte[] App = Load("MiniMixer.apk");
    public static bool HasApp => App.Length > 0;
    /// <summary>Un celular con la página de una versión anterior abierta la recarga al reconectar.</summary>
    private static readonly string PageVersion = Convert.ToHexString(SHA256.HashData(Page), 0, 6);

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<Client, bool> _clients = new();
    private int _connections;
    private volatile byte[] _token;

    // Lo último publicado: cada cliente envía sólo lo que le falta, así uno lento no acumula mensajes
    private volatile byte[] _state = Array.Empty<byte>();
    private volatile byte[] _meters = Array.Empty<byte>();
    private readonly ConcurrentDictionary<string, byte[]> _icons = new();

    public sealed class Client
    {
        public required string Name { get; init; }
        public required string Address { get; init; }
        /// <summary>Id del celular emparejado; null si entró con el enlace del navegador.</summary>
        public string? DeviceId { get; init; }
        internal CancellationTokenSource Cancel { get; init; } = null!;
    }

    /// <summary>Alguien se conectó o se desconectó (llega en un hilo del pool).</summary>
    public event Action? ClientsChanged;

    /// <summary>Orden de un cliente autenticado (llega en un hilo del pool).</summary>
    public event Action<JsonElement>? CommandReceived;

    /// <summary>Clave de un celular emparejado, o null si no se conoce (se llama desde un hilo del pool).</summary>
    public required Func<string, string?> FindDeviceKey { get; init; }

    /// <summary>Pregunta al usuario si acepta un celular nuevo. El token se cancela si el celular se va.</summary>
    public required Func<PairRequest, CancellationToken, Task<bool>> ConfirmPairing { get; init; }

    /// <summary>Guarda un celular recién aceptado.</summary>
    public required Action<PairedDevice> DevicePaired { get; init; }

    private readonly string _id, _name;
    private int _pairing;                 // 1 = hay una pregunta en pantalla
    private long _nextPairing;            // tras un "no", una pausa para que nadie pueda llenar la pantalla de avisos

    public RemoteServer(int port, string token, string id, string name)
    {
        _id = id;
        _name = name;
        _token = Encoding.UTF8.GetBytes(token);
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Server.ExclusiveAddressUse = true;
        _listener.Start();
        _ = AcceptLoop();
    }

    public IReadOnlyList<Client> Clients => _clients.Keys.ToList();

    /// <summary>Cambia el token del navegador: los enlaces anteriores dejan de servir. Los emparejados siguen.</summary>
    public void ChangeToken(string token)
    {
        _token = Encoding.UTF8.GetBytes(token);
        Disconnect(null);
    }

    /// <summary>Desconecta un celular emparejado (o, con null, los que entraron con el enlace).</summary>
    public void Disconnect(string? deviceId)
    {
        foreach (var c in _clients.Keys) if (c.DeviceId == deviceId) TryCancel(c.Cancel);
    }

    public void PublishState(byte[] json) => _state = json;
    public void PublishMeters(byte[] json) => _meters = json;
    public void PublishIcon(string key, byte[] json) => _icons[key] = json;
    public void RemoveIcon(string key) => _icons.TryRemove(key, out _);

    private async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false); }
            catch (SocketException) when (!_stop.IsCancellationRequested) { continue; }
            catch { return; }

            if (_connections >= MaxConnections || tcp.Client.RemoteEndPoint is not IPEndPoint ep || !IsPrivate(ep.Address))
            {
                tcp.Dispose();
                continue;
            }
            Interlocked.Increment(ref _connections);
            _ = Task.Run(async () =>
            {
                try { using (tcp) await Serve(tcp, ep.Address.ToString()).ConfigureAwait(false); }
                catch { /* conexión cortada: nada que hacer */ }
                finally { Interlocked.Decrement(ref _connections); }
            });
        }
    }

    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        byte[] b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }

    // ===================== HTTP =====================

    private async Task Serve(TcpClient tcp, string address)
    {
        tcp.NoDelay = true;
        var stream = tcp.GetStream();
        string? request;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
        {
            timeout.CancelAfter(HandshakeTimeout);
            request = await ReadHeader(stream, timeout.Token).ConfigureAwait(false);
        }
        if (request == null) return;

        string[] lines = request.Split("\r\n");
        string[] first = lines[0].Split(' ');
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        if (first.Length != 3 || first[0] != "GET") { await Respond(stream, "405 Method Not Allowed", null).ConfigureAwait(false); return; }
        switch (first[1].Split('?')[0])
        {
            case "/":
                await Respond(stream, "200 OK", Page).ConfigureAwait(false);
                break;
            case "/app" when App.Length > 0:
                await Respond(stream, "200 OK", App, "application/vnd.android.package-archive",
                    "Content-Disposition: attachment; filename=\"Mini-Mixer.apk\"\r\n").ConfigureAwait(false);
                break;
            case "/ws":
                await Upgrade(stream, headers, address).ConfigureAwait(false);
                break;
            default:
                await Respond(stream, "404 Not Found", null).ConfigureAwait(false);
                break;
        }
    }

    private static async Task<string?> ReadHeader(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxHeaderBytes];
        int length = 0;
        while (length < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(length), ct).ConfigureAwait(false);
            if (n == 0) return null;
            length += n;
            int end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return Encoding.ASCII.GetString(buffer, 0, end);
        }
        return null;
    }

    private static async Task Respond(NetworkStream stream, string status, byte[]? body,
        string type = "text/html; charset=utf-8", string extra = "")
    {
        body ??= Array.Empty<byte>();
        string header = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n{extra}" +
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\n" +
            "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'self' ws:; base-uri 'none'; form-action 'none'\r\n" +
            "Connection: close\r\n\r\n";
        using var timeout = new CancellationTokenSource(HandshakeTimeout);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), timeout.Token).ConfigureAwait(false);
        timeout.CancelAfter(TimeSpan.FromMinutes(2)); // la app pesa unos megas y el Wi-Fi puede ir lento
        await stream.WriteAsync(body, timeout.Token).ConfigureAwait(false);
    }

    // ===================== WebSocket =====================

    private async Task Upgrade(NetworkStream stream, Dictionary<string, string> headers, string address)
    {
        bool sameOrigin = headers.TryGetValue("Origin", out var origin) && headers.TryGetValue("Host", out var host)
                          && string.Equals(origin, "http://" + host, StringComparison.OrdinalIgnoreCase);
        if (!sameOrigin || !headers.TryGetValue("Sec-WebSocket-Key", out var key) ||
            !headers.TryGetValue("Upgrade", out var upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase))
        {
            await Respond(stream, "403 Forbidden", null).ConfigureAwait(false);
            return;
        }

        string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"),
            _stop.Token).ConfigureAwait(false);

        using var ws = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.FromSeconds(10));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);

        var session = await Authenticate(ws, address, cancel.Token).ConfigureAwait(false);
        if (session == null) return;

        var client = new Client { Name = session.Name, Address = address, DeviceId = session.DeviceId, Cancel = cancel };
        _clients[client] = true;
        ClientsChanged?.Invoke();
        try
        {
            var send = SendLoop(ws, cancel.Token);
            var receive = ReceiveLoop(ws, session.Pending, cancel.Token);
            await Task.WhenAny(send, receive).ConfigureAwait(false);
            cancel.Cancel();
            try { await Task.WhenAll(send, receive).ConfigureAwait(false); } catch { }
        }
        finally
        {
            _clients.TryRemove(client, out _);
            ClientsChanged?.Invoke();
        }
    }

    /// <param name="Pending">Lectura que quedó en curso al emparejar; la continúa el bucle de recepción.</param>
    private sealed record Session(string Name, string? DeviceId, Task<JsonDocument?>? Pending);

    /// <summary>
    /// Reto y respuesta con la clave del celular emparejado ("dev") o con el token del enlace. Un celular nuevo
    /// puede pedir emparejarse. Devuelve null si no se le deja entrar.
    /// </summary>
    private async Task<Session?> Authenticate(WebSocket ws, string address, CancellationToken ct)
    {
        byte[] token = _token;
        string nonce = PairingExchange.Hex(RandomNumberGenerator.GetBytes(16));
        await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = "hello", nonce, v = PageVersion, id = _id, name = _name }), ct).ConfigureAwait(false);

        using var answer = await Receive(ws, HandshakeTimeout, ct).ConfigureAwait(false);
        string name = CleanName(Text(answer, "name"));
        if (Text(answer, "t") == "pair") return await Pair(ws, name, address, ct).ConfigureAwait(false);

        string? device = Text(answer, "dev"), mac = Text(answer, "mac"), challenge = Text(answer, "cn");
        byte[]? key = device == null ? token : FindDeviceKey(device) is { } k ? Encoding.UTF8.GetBytes(k) : null;
        bool ok = mac != null && key != null
                  && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(mac), Encoding.UTF8.GetBytes(Mac(key, nonce)))
                  && (device != null || ReferenceEquals(token, _token)); // por si se cambió el código mientras tanto
        if (!ok)
        {
            await Task.Delay(500, ct).ConfigureAwait(false);
            await Refuse(ws, "denied", ct).ConfigureAwait(false);
            return null;
        }
        // La app comprueba así que éste es su PC y no otro equipo que se hace pasar por él
        if (challenge != null)
            await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = "ok", mac = Mac(key!, "server:" + challenge) }), ct).ConfigureAwait(false);
        return new Session(name, device, null);
    }

    private async Task<Session?> Pair(WebSocket ws, string name, string address, CancellationToken ct)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _nextPairing) || Interlocked.CompareExchange(ref _pairing, 1, 0) != 0)
        {
            await Refuse(ws, "busy", ct).ConfigureAwait(false);
            return null;
        }
        try
        {
            using var exchange = new PairingExchange();
            await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = "commit", h = exchange.Commitment }), ct).ConfigureAwait(false);
            string? clientKey;
            using (var m = await Receive(ws, HandshakeTimeout, ct).ConfigureAwait(false)) clientKey = Text(m, "pub");
            if (clientKey == null) return null;

            string code, key;
            try { (code, key) = exchange.Complete(Convert.FromBase64String(clientKey)); }
            catch (Exception ex) when (ex is FormatException or CryptographicException) { return null; }
            await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = "key", pub = Convert.ToBase64String(exchange.PublicKey) }), ct).ConfigureAwait(false);

            // Preguntar en el PC y, mientras, vigilar que el celular siga ahí
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cancel.CancelAfter(TimeSpan.FromSeconds(60));
            var question = ConfirmPairing(new PairRequest(name, address, code), cancel.Token);
            var pending = Receive(ws, TimeSpan.FromSeconds(75), ct);
            while (await Task.WhenAny(question, pending).ConfigureAwait(false) == pending)
            {
                using var m = await pending.ConfigureAwait(false);
                if (m == null) { cancel.Cancel(); await question.ConfigureAwait(false); return null; }
                pending = Receive(ws, TimeSpan.FromSeconds(75), ct);
            }
            if (!await question.ConfigureAwait(false))
            {
                Interlocked.Exchange(ref _nextPairing, Environment.TickCount64 + 10_000);
                await Refuse(ws, "rejected", ct).ConfigureAwait(false);
                return null;
            }

            var device = new PairedDevice { Id = PairingExchange.Hex(RandomNumberGenerator.GetBytes(8)), Name = name, Key = key };
            DevicePaired(device);
            await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = "paired", dev = device.Id }), ct).ConfigureAwait(false);
            return new Session(name, device.Id, pending);
        }
        finally { Interlocked.Exchange(ref _pairing, 0); }
    }

    private static async Task Refuse(WebSocket ws, string type, CancellationToken ct)
    {
        await Send(ws, JsonSerializer.SerializeToUtf8Bytes(new { t = type }), ct).ConfigureAwait(false);
        await ws.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, type, ct).ConfigureAwait(false);
    }

    private static string Mac(byte[] key, string text) => PairingExchange.Hex(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text)));

    private static string? Text(JsonDocument? message, string property) =>
        message?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty(property, out var p)
        && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static string CleanName(string? name)
    {
        name = new string((name ?? "").Where(c => !char.IsControl(c)).Take(24).ToArray()).Trim();
        return name.Length == 0 ? "Dispositivo" : name;
    }

    private async Task SendLoop(WebSocket ws, CancellationToken ct)
    {
        byte[] state = Array.Empty<byte>(), meters = Array.Empty<byte>();
        var icons = new Dictionary<string, byte[]>();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(40));
        do
        {
            foreach (var (key, icon) in _icons)
            {
                if (icons.TryGetValue(key, out var sent) && ReferenceEquals(sent, icon)) continue;
                await Send(ws, icon, ct).ConfigureAwait(false);
                icons[key] = icon;
            }
            var s = _state;
            if (!ReferenceEquals(s, state)) { if (s.Length > 0) await Send(ws, s, ct).ConfigureAwait(false); state = s; }
            var m = _meters;
            if (!ReferenceEquals(m, meters)) { if (m.Length > 0) await Send(ws, m, ct).ConfigureAwait(false); meters = m; }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private async Task ReceiveLoop(WebSocket ws, Task<JsonDocument?>? pending, CancellationToken ct)
    {
        while (true)
        {
            using var message = await (pending ?? Receive(ws, IdleTimeout, ct)).ConfigureAwait(false);
            pending = null;
            if (message == null) return;
            if (message.RootElement.ValueKind == JsonValueKind.Object &&
                message.RootElement.TryGetProperty("t", out var type) && type.ValueEquals("set"))
                CommandReceived?.Invoke(message.RootElement.Clone());
        }
    }

    private static async Task Send(WebSocket ws, byte[] json, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HandshakeTimeout);
        await ws.SendAsync(json, WebSocketMessageType.Text, true, timeout.Token).ConfigureAwait(false);
    }

    /// <summary>Un mensaje completo; null si se cerró, tardó demasiado, es muy grande o no es JSON.</summary>
    private static async Task<JsonDocument?> Receive(WebSocket ws, TimeSpan wait, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(wait);
        var buffer = new byte[MaxMessageBytes];
        int length = 0;
        try
        {
            while (true)
            {
                if (length == buffer.Length) return null;
                var r = await ws.ReceiveAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                length += r.Count;
                if (r.EndOfMessage) return JsonDocument.Parse(buffer.AsMemory(0, length));
            }
        }
        catch (Exception ex) when (ex is JsonException or WebSocketException or OperationCanceledException or IOException) { return null; }
    }

    private static void TryCancel(CancellationTokenSource c) { try { c.Cancel(); } catch (ObjectDisposedException) { } }

    private static byte[] Load(string name)
    {
        using var s = typeof(RemoteServer).Assembly.GetManifestResourceStream("MiniMixer.Remote." + name);
        if (s == null) return Array.Empty<byte>();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
