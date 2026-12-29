using System.Windows.Media;
using System.Windows.Threading;
using MiniMixer.Services;
using MiniMixer.Theming;

namespace MiniMixer.ViewModels;

public sealed record Choice<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>Un color editable del tema (muestra + código #RRGGBB).</summary>
public sealed class ThemeColorViewModel : ObservableObject
{
    private readonly Func<string> _get;
    private readonly Action<string> _set;

    public ThemeColorViewModel(string label, string hint, Func<string> get, Action<string> set)
    {
        Label = label;
        Hint = hint;
        _get = get;
        _set = set;
    }

    public string Label { get; }
    public string Hint { get; }
    public Color Color => Palette.Parse(_get());
    public Brush Brush => Palette.Solid(Color);

    /// <summary>Un código no válido se ignora y el cuadro vuelve al color actual.</summary>
    public string Hex
    {
        get => _get();
        set
        {
            if (Palette.TryParse(value, out var c)) _set(Palette.ToHex(c));
            Refresh();
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Hex));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(Brush));
    }
}

/// <summary>Pestaña Temas: los cambios se ven al momento y se guardan solos.</summary>
public sealed class ThemeViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private bool _pending;

    private static ThemeSettings T => AppSettings.Current.Theme;

    public ThemeViewModel()
    {
        Colors = new[]
        {
            new ThemeColorViewModel("Color principal", "Barras, botones activos, medidores y resplandor", () => T.Accent, v => { T.Accent = v; ApplySoon(); }),
            new ThemeColorViewModel("Franja: inicio", "Lado izquierdo de las aplicaciones abiertas", () => T.GradientStart, v => { T.GradientStart = v; ApplySoon(); }),
            new ThemeColorViewModel("Franja: final", "Lado derecho de las aplicaciones abiertas", () => T.GradientEnd, v => { T.GradientEnd = v; ApplySoon(); }),
            new ThemeColorViewModel("Fondo", "Los paneles y los textos se ajustan solos", () => T.Base, v => { T.Base = v; ApplySoon(); }),
        };
    }

    public IReadOnlyList<ThemePreset> Presets => ThemePreset.All;
    public IReadOnlyList<ThemeColorViewModel> Colors { get; }

    public IReadOnlyList<Choice<KeyStyle>> KeyStyles { get; } = new Choice<KeyStyle>[]
    {
        new("Color de cada icono", KeyStyle.Icono), new("Colores del tema", KeyStyle.Tema), new("Oscuras", KeyStyle.Oscuras)
    };

    public IReadOnlyList<Choice<DeckFill>> Fills { get; } = new Choice<DeckFill>[]
    {
        new("Teclas de color", DeckFill.TeclasDeColor), new("Teclas apagadas", DeckFill.TeclasApagadas),
        new("Ondas", DeckFill.Ondas), new("Nada", DeckFill.Nada)
    };

    public Choice<KeyStyle>? SelectedKeyStyle
    {
        get => KeyStyles.FirstOrDefault(k => k.Value == T.Keys);
        set { if (value != null) { T.Keys = value.Value; OnPropertyChanged(); ApplySoon(); } }
    }

    public Choice<DeckFill>? SelectedFill
    {
        get => Fills.FirstOrDefault(f => f.Value == T.Fill);
        set { if (value != null) { T.Fill = value.Value; OnPropertyChanged(); ApplySoon(); } }
    }

    public bool SupportsTransparency => ThemeManager.SupportsTransparency;
    public bool NoTransparency => !SupportsTransparency;

    public double Transparency
    {
        get => T.Transparency;
        set { T.Transparency = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(TransparencyText)); ApplySoon(); }
    }
    public string TransparencyText => $"{T.Transparency:0} %";

    public double Bloom
    {
        get => T.Bloom;
        set { T.Bloom = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(BloomText)); ApplySoon(); }
    }
    public string BloomText => $"{T.Bloom:0} %";

    public double Roundness
    {
        get => T.Roundness;
        set { T.Roundness = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(RoundnessText)); ApplySoon(); }
    }
    public string RoundnessText => $"{T.Roundness:0} px";

    public void UsePreset(ThemePreset preset)
    {
        T.Accent = preset.Accent;
        T.GradientStart = preset.GradientStart;
        T.GradientEnd = preset.GradientEnd;
        T.Base = preset.Base;
        T.Bloom = preset.Bloom;
        RefreshAll();
    }

    public void Reset()
    {
        AppSettings.Current.Theme = new ThemeSettings();
        RefreshAll();
    }

    private void RefreshAll()
    {
        foreach (var c in Colors) c.Refresh();
        OnPropertyChanged(string.Empty); // todas las propiedades
        ApplySoon();
    }

    /// <summary>Al arrastrar un control llegan muchos cambios seguidos: se aplica como mucho una vez por fotograma.</summary>
    private void ApplySoon()
    {
        AppSettings.Current.SaveSoon();
        if (_pending) return;
        _pending = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _pending = false;
            ThemeManager.Apply(T);
        });
    }
}
