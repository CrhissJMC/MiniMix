using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace MiniMixer.Remote;

/// <summary>
/// Responde a la app del celular cuando pregunta "¿dónde está Mini-Mixer?" por UDP (difusión en la red local).
/// Así el celular encuentra el PC aunque el router le haya cambiado la dirección. Sólo dice nombre, id y puerto.
/// </summary>
public sealed class Discovery : IDisposable
{
    public const int Port = 8765;
    private static readonly byte[] Question = Encoding.ASCII.GetBytes("MINIMIXER?");
    private readonly UdpClient _udp;
    private readonly byte[] _answer;

    /// <exception cref="SocketException">El puerto UDP está ocupado.</exception>
    public Discovery(string id, string name, int tcpPort)
    {
        _answer = JsonSerializer.SerializeToUtf8Bytes(new { t = "minimixer", id, name, port = tcpPort });
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, Port));
        // Sin esto, Windows hace fallar la siguiente recepción si un celular se fue antes de recibir la respuesta
        _udp.Client.IOControl(unchecked((int)0x9800000C) /* SIO_UDP_CONNRESET */, new byte[4], null);
        _ = Loop();
    }

    private async Task Loop()
    {
        while (true)
        {
            try
            {
                var r = await _udp.ReceiveAsync().ConfigureAwait(false);
                if (r.Buffer.AsSpan().SequenceEqual(Question) && RemoteServer.IsPrivate(r.RemoteEndPoint.Address))
                    await _udp.SendAsync(_answer, r.RemoteEndPoint).ConfigureAwait(false);
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.OperationAborted or SocketError.Interrupted) { return; }
            catch (SocketException) { await Task.Delay(200).ConfigureAwait(false); }
        }
    }

    public void Dispose() => _udp.Dispose();
}
