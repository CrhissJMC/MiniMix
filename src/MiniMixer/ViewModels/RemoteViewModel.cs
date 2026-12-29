using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Threading;
using MiniMixer.Remote;
using MiniMixer.Services;

namespace MiniMixer.ViewModels;

public sealed record LanAddress(string Name, string Ip)
{
    public override string ToString() => $"{Name} · {Ip}";
}

/// <summary>Pestaña Celular: enciende el servidor, muestra el QR y quién está conectado.</summary>
public sealed class RemoteViewModel : ObservableObject, IDisposable
{
    private readonly MainViewModel _main;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _publish;
    private RemoteServer? _server;
    private RemoteBridge? _bridge;
    private Discovery? _discovery;
    /// <summary>Claves de los emparejados, accesibles desde los hilos del servidor.</summary>
    private readonly ConcurrentDictionary<string, string> _keys = new();
    private int _tick;

    private static AppSettings S => AppSettings.Current;

    public RemoteViewModel(MainViewModel main)
    {
        _main = main;
        _publish = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        _publish.Tick += (_, _) =>
        {
            _bridge?.PublishMeters();
            if (_tick++ % 2 == 0) _bridge?.PublishState();
        };
        foreach (var d in S.RemoteDevices) { _keys[d.Id] = d.Key; Devices.Add(d); }
        RefreshAddresses();
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        if (S.RemoteEnabled) Start();
    }

    public bool IsEnabled
    {
        get => S.RemoteEnabled;
        set
        {
            if (value == S.RemoteEnabled) return;
            S.RemoteEnabled = value;
            S.Save();
            if (value) { RefreshAddresses(); Start(); } else Stop();
            OnPropertyChanged();
        }
    }

    public bool IsRunning => _server != null;

    private string _status = "";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    // ---- Celulares emparejados (app) ----

    public ObservableCollection<PairedDevice> Devices { get; } = new();
    public bool HasDevices => Devices.Count > 0;

    private void OnPaired(PairedDevice device) // hilo del servidor: la clave tiene que valer ya
    {
        _keys[device.Id] = device.Key;
        _dispatcher.InvokeAsync(() =>
        {
            S.RemoteDevices.Add(device);
            S.Save();
            Devices.Add(device);
            OnPropertyChanged(nameof(HasDevices));
        });
    }

    public void Forget(PairedDevice device)
    {
        _keys.TryRemove(device.Id, out _);
        S.RemoteDevices.RemoveAll(d => d.Id == device.Id);
        S.Save();
        Devices.Remove(device);
        OnPropertyChanged(nameof(HasDevices));
        _server?.Disconnect(device.Id);
    }

    public bool HasApp => RemoteServer.HasApp;
    /// <summary>QR para descargar la app desde este mismo PC.</summary>
    public string AppLink => PlainLink + "/app";
    public ImageSource? AppQr => HasApp && IsRunning && _address != null ? QrCode.Render(AppLink) : null;

    // ---- Dirección, enlace y QR ----

    private IReadOnlyList<LanAddress> _addresses = Array.Empty<LanAddress>();
    public IReadOnlyList<LanAddress> Addresses { get => _addresses; private set => SetProperty(ref _addresses, value); }
    public bool HasSeveralAddresses => Addresses.Count > 1;

    private LanAddress? _address;
    public LanAddress? SelectedAddress
    {
        get => _address;
        set
        {
            if (value == null || !SetProperty(ref _address, value)) return;
            S.RemoteAdapter = value.Name;
            S.SaveSoon();
            RefreshLink();
        }
    }

    public string PlainLink => _address == null ? "" : $"http://{_address.Ip}:{S.RemotePort}";
    /// <summary>El token va tras '#': el navegador no envía esa parte por la red.</summary>
    public string Link => _address == null ? "" : $"{PlainLink}/#t={S.RemoteToken}";
    public ImageSource? Qr => IsRunning && _address != null ? QrCode.Render(Link) : null;

    private void RefreshLink()
    {
        OnPropertyChanged(nameof(PlainLink));
        OnPropertyChanged(nameof(Link));
        OnPropertyChanged(nameof(Qr));
        OnPropertyChanged(nameof(AppLink));
        OnPropertyChanged(nameof(AppQr));
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => _dispatcher.InvokeAsync(RefreshAddresses);

    /// <summary>Tarjetas de red con puerta de enlace (descarta las virtuales de Hyper-V, WSL, etc.). Primero el Wi-Fi.</summary>
    private void RefreshAddresses()
    {
        var list = new List<LanAddress>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                         .Where(n => n.OperationalStatus == OperationalStatus.Up)
                         .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1))
            {
                var ip = nic.GetIPProperties();
                if (!ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var a in ip.UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && RemoteServer.IsPrivate(a.Address))
                        list.Add(new LanAddress(nic.Name, a.Address.ToString()));
            }
        }
        catch (NetworkInformationException) { }

        Addresses = list;
        OnPropertyChanged(nameof(HasSeveralAddresses));
        _address = list.FirstOrDefault(a => a.Name == S.RemoteAdapter) ?? list.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedAddress));
        RefreshLink();
        UpdateStatus();
    }

    // ---- Encender / apagar ----

    private string? _error;

    private void Start()
    {
        Stop();
        _error = null;
        if (string.IsNullOrEmpty(S.RemoteToken)) S.RemoteToken = NewToken();
        if (string.IsNullOrEmpty(S.RemoteId)) S.RemoteId = PairingExchange.Hex(RandomNumberGenerator.GetBytes(8));

        // El puerto se conserva para que el enlace guardado en el celular siga valiendo; si está ocupado, el siguiente
        for (int i = 0, port = S.RemotePort; i < 10 && _server == null; i++, port++)
        {
            try
            {
                _server = new RemoteServer(port, S.RemoteToken, S.RemoteId, Environment.MachineName)
                {
                    FindDeviceKey = id => _keys.TryGetValue(id, out var key) ? key : null,
                    ConfirmPairing = (request, cancel) => _dispatcher.InvokeAsync(() => PairWindow.Ask(request, cancel)).Task.Unwrap(),
                    DevicePaired = OnPaired
                };
                S.RemotePort = port;
            }
            catch (SocketException ex) { _error = ex.Message; }
        }
        S.Save();

        if (_server != null)
        {
            _error = null;
            try { _discovery = new Discovery(S.RemoteId, Environment.MachineName, S.RemotePort); }
            catch (SocketException) { /* sin búsqueda automática; el celular aún puede usar la última dirección */ }
            _bridge = new RemoteBridge(_main, _server);
            var bridge = _bridge;
            _server.ClientsChanged += () => _dispatcher.InvokeAsync(OnClientsChanged);
            _server.CommandReceived += c => _dispatcher.InvokeAsync(() => { if (ReferenceEquals(bridge, _bridge)) bridge.Execute(c); });
        }
        OnPropertyChanged(nameof(IsRunning));
        RefreshLink();
        OnClientsChanged();
    }

    private void Stop()
    {
        _discovery?.Dispose();
        _discovery = null;
        _server?.Dispose();
        _server = null;
        _bridge = null;
        OnPropertyChanged(nameof(IsRunning));
        RefreshLink();
        OnClientsChanged();
    }

    private void OnClientsChanged()
    {
        bool any = _server?.Clients.Count > 0;
        if (any && !_publish.IsEnabled)
        {
            _bridge?.PublishState();
            _publish.Start();
        }
        else if (!any) _publish.Stop(); // sin celulares no se gasta nada
        _main.SetRemoteActive(any);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var clients = _server?.Clients;
        Status = !S.RemoteEnabled ? "Apagado"
            : clients == null ? "No se pudo encender: " + _error
            : _address == null ? "El PC no está conectado a ninguna red local."
            : clients.Count == 0 ? "Encendido. Esperando a que se conecte un celular."
            : "Conectado: " + string.Join(", ", clients.Select(c => $"{c.Name} ({c.Address})"));
    }

    private static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Código nuevo para el navegador: anula los QR anteriores. No afecta a los celulares emparejados.</summary>
    public void RenewToken()
    {
        S.RemoteToken = NewToken();
        S.Save();
        _server?.ChangeToken(S.RemoteToken);
        RefreshLink();
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _publish.Stop();
        _discovery?.Dispose();
        _server?.Dispose();
    }
}
