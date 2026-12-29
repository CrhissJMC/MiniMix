using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniMixer.Theming;
using MiniMixer.ViewModels;

namespace MiniMixer.Remote;

/// <summary>
/// Traduce entre el mezclador y los celulares. Todo corre en el hilo de UI y pasa por las mismas propiedades
/// que usa la ventana, así que un cambio en cualquiera de los dos lados se ve en el otro.
/// </summary>
public sealed class RemoteBridge
{
    private readonly MainViewModel _main;
    private readonly RemoteServer _server;
    private readonly Dictionary<string, ImageSource> _sentIcons = new();
    private byte[] _lastState = Array.Empty<byte>(), _lastMeters = Array.Empty<byte>();

    public RemoteBridge(MainViewModel main, RemoteServer server)
    {
        _main = main;
        _server = server;
    }

    private static string IdOf(AppStripViewModel a) => "app:" + a.Pid;

    // ===================== Mezclador → celular =====================

    public void PublishState()
    {
        foreach (var a in _main.Apps)
        {
            string id = IdOf(a);
            if (a.Icon is not BitmapSource icon || _sentIcons.TryGetValue(id, out var sent) && ReferenceEquals(sent, icon)) continue;
            _sentIcons[id] = icon;
            try { _server.PublishIcon(id, JsonSerializer.SerializeToUtf8Bytes(new { t = "icon", id, d = ToPng(icon) })); } catch { }
        }
        foreach (string gone in _sentIcons.Keys.Except(_main.Apps.Select(IdOf)).ToList())
        {
            _sentIcons.Remove(gone);
            _server.RemoveIcon(gone);
        }

        var p = ThemeManager.Palette;
        var mix = _main.MixSalidas;
        var theme = _main.Theme;
        var state = JsonSerializer.SerializeToUtf8Bytes(new
        {
            t = "state",
            theme = new
            {
                accent = Hex(p.AccentBrush), onAccent = Hex(p.OnAccent), g1 = Palette.ToHex(p.GradientStart), g2 = Palette.ToHex(p.GradientEnd),
                bg = Palette.ToHex(p.Base), panel = Hex(p.Popup), line = Hex(p.Border), text = Hex(p.Text), dim = Hex(p.Header),
                light = p.IsLight, bloom = p.Bloom, radius = p.Roundness,
                trans = Round(theme.Transparency), canTrans = theme.SupportsTransparency,
                keys = theme.KeyStyles.Select(k => k.Label), key = (int)theme.SelectedKeyStyle!.Value,
                fills = theme.Fills.Select(f => f.Label), fill = (int)theme.SelectedFill!.Value,
                presets = theme.Presets.Select(x => new { name = x.Name, accent = x.Accent, g1 = x.GradientStart, g2 = x.GradientEnd, bg = x.Base })
            },
            format = _main.RunningFormat,
            mix = new
            {
                id = "mix", title = mix.Title, gain = Round(mix.Gain), mute = mix.IsMuted, status = mix.Status, hint = mix.Hint,
                devices = mix.Devices.Select(d => d.Label), device = mix.SelectedDevice == null ? -1 : IndexOf(mix.Devices, mix.SelectedDevice),
                routes = mix.Routes.Select(r => r.IsOn), names = _main.PhysicalOutputs.Select(b => b.Title)
            },
            buses = _main.PhysicalOutputs.Select((b, i) => new
            {
                id = "bus:" + i, title = b.Title, gain = Round(b.Gain), mute = b.IsMuted, status = b.Status,
                devices = b.Devices.Select(d => d.Label), device = b.SelectedDevice == null ? -1 : IndexOf(b.Devices, b.SelectedDevice),
                low = Round(b.EqLow), mid = Round(b.EqMid), high = Round(b.EqHigh), hpf = Round(b.HighPass), lpf = Round(b.LowPass),
                pan = Math.Round(b.PanX, 2), pad = Math.Round(b.PadY, 2), max = Round(b.MaxLevelDb)
            }),
            apps = _main.Apps.Select(a => new
            {
                id = IdOf(a), title = a.Title, gain = Round(a.Gain), mute = a.IsMuted, status = a.Status,
                routes = a.Routes.Select(r => r.IsOn), canRoute = !a.IsSystemSounds, key = KeyColors(a.KeyBrush)
            })
        });
        if (state.AsSpan().SequenceEqual(_lastState)) return;
        _server.PublishState(_lastState = state);
    }

    public void PublishMeters()
    {
        var levels = new Dictionary<string, double>();
        void Add(string id, StripViewModelBase s) => levels[id] = ToFraction(Math.Max(s.LevelL, s.LevelR));
        Add("mix", _main.MixSalidas);
        for (int i = 0; i < _main.PhysicalOutputs.Count; i++) Add("bus:" + i, _main.PhysicalOutputs[i]);
        foreach (var a in _main.Apps) Add(IdOf(a), a);

        var json = JsonSerializer.SerializeToUtf8Bytes(new { t = "m", v = levels });
        if (json.AsSpan().SequenceEqual(_lastMeters)) return;
        _server.PublishMeters(_lastMeters = json);
    }

    // ===================== Celular → mezclador =====================

    /// <summary>Aplica una orden {id, p, v[, i]}. Lo que no se reconozca o no tenga el tipo correcto se ignora.</summary>
    public void Execute(JsonElement c)
    {
        if (!TryString(c, "id", out string id) || !TryString(c, "p", out string property) || !c.TryGetProperty("v", out var v)) return;
        if (id == "theme") { SetTheme(property, v); return; }

        StripViewModelBase? strip = id == "mix" ? _main.MixSalidas
            : id.StartsWith("bus:", StringComparison.Ordinal) && int.TryParse(id.AsSpan(4), out int n) && n >= 0 && n < _main.PhysicalOutputs.Count
                ? _main.PhysicalOutputs[n]
                : _main.Apps.FirstOrDefault(a => IdOf(a) == id);
        if (strip == null) return;

        if (v.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            bool on = v.GetBoolean();
            if (property == "mute") strip.IsMuted = on;
            else if (property == "route" && c.TryGetProperty("i", out var index) && index.ValueKind == JsonValueKind.Number
                     && index.TryGetInt32(out int r) && r >= 0 && r < strip.Routes.Count
                     && strip is not AppStripViewModel { IsSystemSounds: true })
                strip.Routes[r].IsOn = on;
            return;
        }

        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out double x) || !double.IsFinite(x)) return;
        if (property == "gain") { strip.Gain = x; return; }
        if (property == "device" && strip is MixSalidasViewModel mix)
        {
            if (x >= 0 && x < mix.Devices.Count) mix.SelectedDevice = mix.Devices[(int)x];
            return;
        }
        if (strip is not BusViewModel bus) return;
        switch (property)
        {
            // Mismos rangos que las perillas de la ventana
            case "low": bus.EqLow = Math.Clamp(x, -12, 12); break;
            case "mid": bus.EqMid = Math.Clamp(x, -12, 12); break;
            case "high": bus.EqHigh = Math.Clamp(x, -12, 12); break;
            case "hpf": bus.HighPass = Math.Clamp(x, 20, 500); break;
            case "lpf": bus.LowPass = Math.Clamp(x, 2, 20); break;
            case "pan": bus.PanX = Math.Clamp(x, -1, 1); break;
            case "pad": bus.PadY = Math.Clamp(x, -1, 1); break;
            case "max": bus.MaxLevelDb = x; break; // la propiedad ya limita el rango
            case "device": if (x >= 0 && x < bus.Devices.Count) bus.SelectedDevice = bus.Devices[(int)x]; break;
        }
    }

    private void SetTheme(string property, JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out double x) || !double.IsFinite(x)) return;
        var t = _main.Theme;
        switch (property)
        {
            case "preset": if (x >= 0 && x < t.Presets.Count) t.UsePreset(t.Presets[(int)x]); break;
            case "bloom": t.Bloom = Math.Clamp(x, 0, 100); break;
            case "round": t.Roundness = Math.Clamp(x, 0, 24); break;
            case "trans": if (t.SupportsTransparency) t.Transparency = Math.Clamp(x, 0, 80); break;
            case "key": if (x >= 0 && x < t.KeyStyles.Count) t.SelectedKeyStyle = t.KeyStyles[(int)x]; break;
            case "fill": if (x >= 0 && x < t.Fills.Count) t.SelectedFill = t.Fills[(int)x]; break;
        }
    }

    // ---- Utilidades ----

    private static bool TryString(JsonElement c, string name, out string value)
    {
        value = c.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        return value.Length > 0;
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
    {
        for (int i = 0; i < list.Count; i++) if (Equals(list[i], item)) return i;
        return -1;
    }

    private static double Round(double v) => Math.Round(v, 1);
    private static string Hex(Brush b) => Palette.ToHex(((SolidColorBrush)b).Color);

    private static string[] KeyColors(Brush b) => b is GradientBrush { GradientStops: { Count: > 1 } s }
        ? new[] { Palette.ToHex(s[0].Color), Palette.ToHex(s[^1].Color) }
        : new[] { "#5A6872", "#1A1D20" };

    /// <summary>Misma escala que los medidores de la ventana: -60..0 dBFS → 0..1.</summary>
    private static double ToFraction(double linear) =>
        linear <= 1e-6 ? 0 : Math.Round(Math.Clamp((20 * Math.Log10(linear) + 60) / 60, 0, 1), 2);

    private static string ToPng(BitmapSource icon)
    {
        double scale = 96.0 / Math.Max(icon.PixelWidth, icon.PixelHeight);
        BitmapSource image = scale < 1 ? new TransformedBitmap(icon, new ScaleTransform(scale, scale)) : icon;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var m = new MemoryStream();
        encoder.Save(m);
        return Convert.ToBase64String(m.ToArray());
    }
}
