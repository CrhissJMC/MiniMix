using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MiniMixer.Services;

namespace MiniMixer.Theming;

/// <summary>
/// Aplica el tema en caliente:
///  - XAML: los pinceles se usan con DynamicResource y viven en un diccionario que se cambia entero de una vez
///    (una sola actualización de la ventana, no una por color).
///  - Controles dibujados a mano (medidor, perilla, pad, panel de apps): leen <see cref="Palette"/> y se
///    redibujan porque su propiedad Version apunta al recurso "ThemeVersion" (ver <see cref="Track"/>).
///  - Ventana: con transparencia se usa el fondo acrílico de Windows 11 (desenfoque de lo que hay detrás).
/// </summary>
public static class ThemeManager
{
    private static ResourceDictionary? _dictionary;
    private static int _version;

    public static Palette Palette { get; private set; } = new(new ThemeSettings());

    public static event Action? Changed;

    /// <summary>El fondo acrílico por ventana existe desde Windows 11 22H2.</summary>
    public static bool SupportsTransparency { get; } = Environment.OSVersion.Version.Build >= 22621;

    public static void Apply(ThemeSettings settings)
    {
        if (!SupportsTransparency) settings.Transparency = 0;
        var p = Palette = new Palette(settings);

        var d = new ResourceDictionary
        {
            ["WindowBrush"] = p.Window, ["PanelBrush"] = p.Panel, ["StripBrush"] = p.Strip, ["InsetBrush"] = p.Inset,
            ["PopupBrush"] = p.Popup, ["BorderBrush"] = p.Border, ["BorderHoverBrush"] = p.BorderHover,
            ["HoverBrush"] = p.Hover, ["SelectBrush"] = p.Select,
            ["TextBrush"] = p.Text, ["HeaderBrush"] = p.Header, ["DimTextBrush"] = p.DimText,
            ["AccentBrush"] = p.AccentBrush, ["AccentDarkBrush"] = p.AccentDark, ["AccentLightBrush"] = p.AccentLight,
            ["AccentShadeBrush"] = p.AccentShade, ["OnAccentBrush"] = p.OnAccent, ["ThumbBrush"] = p.Thumb,
            ["SectionRadius"] = new CornerRadius(p.Roundness * 0.5),
            ["StripRadius"] = new CornerRadius(p.Roundness * 0.35),
            ["KeyRadius"] = new CornerRadius(p.Roundness),
            ["GlowEffect"] = Glow(p),
            ["ThemeVersion"] = ++_version,
        };

        var merged = Application.Current.Resources.MergedDictionaries;
        int index = _dictionary == null ? -1 : merged.IndexOf(_dictionary);
        if (index < 0) merged.Add(d); else merged[index] = d;
        _dictionary = d;

        foreach (Window w in Application.Current.Windows) ApplyToWindow(w);
        Changed?.Invoke();
    }

    public static Brush KeyBrush(Brush iconBrush) => AppSettings.Current.Theme.Keys switch
    {
        KeyStyle.Tema => Palette.KeyTheme,
        KeyStyle.Oscuras => Palette.KeyDark,
        _ => iconBrush
    };

    private static Effect? Glow(Palette p)
    {
        if (p.Bloom < 0.01) return null;
        var glow = new DropShadowEffect
        {
            ShadowDepth = 0, Color = p.Accent, BlurRadius = 6 + 24 * p.Bloom, Opacity = Math.Min(1, 0.35 + p.Bloom * 0.65),
            RenderingBias = RenderingBias.Performance
        };
        glow.Freeze();
        return glow;
    }

    // ---- Controles dibujados a mano ----

    private static readonly DependencyProperty VersionProperty = DependencyProperty.RegisterAttached(
        "Version", typeof(int), typeof(ThemeManager),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Hace que el elemento se redibuje cada vez que cambia el tema.</summary>
    public static void Track(FrameworkElement element) => element.SetResourceReference(VersionProperty, "ThemeVersion");

    // ---- Ventana ----

    /// <summary>Prepara la ventana (una vez, cuando ya tiene HWND).</summary>
    public static void Attach(Window window)
    {
        if (PresentationSource.FromVisual(window) is not HwndSource source) return;
        if (source.CompositionTarget != null) source.CompositionTarget.BackgroundColor = Colors.Transparent;
        source.AddHook(KeepBackdropActive);
        ApplyToWindow(window);
    }

    private static void ApplyToWindow(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        bool glass = Palette.Opacity < 0.995;

        Set(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, Palette.IsLight ? 0 : 1);
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            // Barra de título del color del tema (con acrílico, la deja transparente el propio fondo)
            int caption = Palette.Base.R | Palette.Base.G << 8 | Palette.Base.B << 16;
            Set(hwnd, 35 /* DWMWA_CAPTION_COLOR */, glass ? unchecked((int)0xFFFFFFFE) /* NONE */ : caption);
        }
        if (SupportsTransparency)
        {
            int m = glass ? -1 : 0;
            var margins = new Margins { Left = m, Right = m, Top = m, Bottom = m };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);
            Set(hwnd, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, glass ? 3 /* acrílico */ : 1 /* ninguno */);
        }
    }

    /// <summary>Windows cambia el acrílico por un color liso al perder el foco; un mezclador casi siempre está sin foco.</summary>
    private static IntPtr KeepBackdropActive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCACTIVATE = 0x86;
        if (msg != WM_NCACTIVATE || wParam != IntPtr.Zero || Palette.Opacity >= 0.995) return IntPtr.Zero;
        handled = true;
        return DefWindowProc(hwnd, msg, 1, lParam);
    }

    private static void Set(IntPtr hwnd, int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}
