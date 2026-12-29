using System.Windows;
using System.Windows.Media;

namespace MiniMixer.Theming;

/// <summary>Colores, pinceles y plumas ya calculados de un tema. Todo congelado; se crea uno nuevo en cada cambio.</summary>
public sealed class Palette
{
    public Palette(ThemeSettings s)
    {
        Accent = Parse(s.Accent);
        // Sobre la franja y las teclas el texto es blanco: oscurecer lo justo los colores muy claros
        GradientStart = Readable(Parse(s.GradientStart));
        GradientEnd = Readable(Parse(s.GradientEnd));
        Base = Parse(s.Base);
        IsLight = Luminance(Base) > 0.4;
        Bloom = Math.Clamp(s.Bloom, 0, 100) / 100;
        Roundness = Math.Clamp(s.Roundness, 0, 24);
        Fill = s.Fill;
        Opacity = 1 - Math.Clamp(s.Transparency, 0, 80) / 100;

        // Escala de tonos: del fondo hacia un color de texto casi blanco (o casi negro en temas claros)
        var ink = IsLight ? Mix(Color.FromRgb(0x14, 0x1A, 0x22), Base, 0.05) : Mix(Color.FromRgb(0xDC, 0xE4, 0xEA), Base, 0.05);
        Color Tone(double f) => Mix(Base, ink, f);
        // Con transparencia, los paneles dejan pasar menos que el fondo para que el texto se siga leyendo
        double panelOpacity = 1 - (1 - Opacity) * 0.55;

        Window = Solid(WithAlpha(Base, Opacity));
        Panel = Solid(WithAlpha(Tone(0.045), panelOpacity));
        Strip = Solid(WithAlpha(Tone(0.09), panelOpacity));
        Inset = Solid(WithAlpha(Tone(0.02), panelOpacity));
        Popup = Solid(Tone(0.06));
        Border = Solid(Tone(0.20));
        BorderHover = Solid(Tone(0.45));
        Hover = Solid(Tone(0.16));
        Select = Solid(Mix(Tone(0.12), Accent, 0.25));
        Text = Solid(ink);
        Header = Solid(Tone(0.75));
        DimText = Solid(Tone(0.58));

        AccentBrush = Solid(Accent);
        AccentDark = Solid(Mix(Base, Accent, 0.18));
        AccentLight = Solid(Mix(Accent, Colors.White, 0.35));
        AccentShade = Solid(Mix(Accent, Luminance(Accent) > 0.15 ? Colors.Black : Colors.White, 0.6));
        OnAccent = Solid(Luminance(Accent) > 0.3 ? Color.FromRgb(0x10, 0x18, 0x1E) : Colors.White);
        Thumb = Solid(Mix(Color.FromRgb(0x20, 0x26, 0x2C), Accent, 0.38));

        StripGradient = Gradient(GradientStart, GradientEnd);
        KeyTheme = Diagonal(Mix(GradientStart, GradientEnd, 0.25), Mix(GradientEnd, Colors.Black, 0.55));
        KeyDark = Diagonal(Color.FromRgb(0x33, 0x38, 0x3E), Color.FromRgb(0x12, 0x14, 0x17));
        DeckBody = Solid(WithAlpha(Mix(Base, IsLight ? ink : Colors.Black, IsLight ? 0.10 : 0.35), panelOpacity));

        BorderPen = MakePen(Border, 1);
        GridPen = MakePen(Solid(Tone(0.12)), 1);
        AccentPen = MakePen(AccentBrush, 1.5);
        KnobArc = MakePen(AccentBrush, 2.5, round: true);
        KnobRing = MakePen(Solid(Tone(0.62)), 1.5);
        KnobFace = Solid(Tone(0.12));
        MeterBack = Solid(Mix(Base, IsLight ? ink : Colors.Black, IsLight ? 0.18 : 0.25));
        MeterUnlit = Solid(Tone(IsLight ? 0.10 : 0.06));
        MeterSegment = MakePen(MeterBack, 1);
        MeterVertical = Meter(vertical: true);
        MeterHorizontal = Meter(vertical: false);
    }

    public Color Accent { get; }
    public Color GradientStart { get; }
    public Color GradientEnd { get; }
    public Color Base { get; }
    public bool IsLight { get; }
    public double Bloom { get; }
    public double Roundness { get; }
    public double Opacity { get; }
    public DeckFill Fill { get; }

    public Brush Window { get; }
    public Brush Panel { get; }
    public Brush Strip { get; }
    public Brush Inset { get; }
    public Brush Popup { get; }
    public Brush Border { get; }
    public Brush BorderHover { get; }
    public Brush Hover { get; }
    public Brush Select { get; }
    public Brush Text { get; }
    public Brush Header { get; }
    public Brush DimText { get; }
    public Brush AccentBrush { get; }
    public Brush AccentDark { get; }
    public Brush AccentLight { get; }
    public Brush AccentShade { get; }
    public Brush OnAccent { get; }
    public Brush Thumb { get; }
    public Brush StripGradient { get; }
    public Brush KeyTheme { get; }
    public Brush KeyDark { get; }
    public Brush DeckBody { get; }
    public Brush KnobFace { get; }
    public Brush MeterBack { get; }
    public Brush MeterUnlit { get; }
    public Brush MeterVertical { get; }
    public Brush MeterHorizontal { get; }
    public Pen BorderPen { get; }
    public Pen GridPen { get; }
    public Pen AccentPen { get; }
    public Pen KnobArc { get; }
    public Pen KnobRing { get; }
    public Pen MeterSegment { get; }

    // ---- Utilidades de color ----

    public static Color Parse(string? text) => TryParse(text, out var c) ? c : Colors.Gray;

    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        text = text?.Trim().TrimStart('#');
        if (text is not { Length: 6 } || !int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out int rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(255 * alpha), c.R, c.G, c.B);

    /// <summary>Luminancia relativa 0..1 (WCAG).</summary>
    public static double Luminance(Color c)
    {
        static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Oscurece el color hasta que el texto blanco tenga un contraste mínimo de 3:1.</summary>
    private static Color Readable(Color c)
    {
        while (1.05 / (Luminance(c) + 0.05) < 3) c = Mix(c, Colors.Black, 0.05);
        return c;
    }

    public static Brush Solid(Color c) => Freeze(new SolidColorBrush(c));
    public static Brush Gradient(Color a, Color b) => Freeze(new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 0)));
    private static Brush Diagonal(Color a, Color b) => Freeze(new LinearGradientBrush(a, b, new Point(0.1, 0), new Point(0.6, 1)));

    private static Pen MakePen(Brush brush, double width, bool round = false)
    {
        var cap = round ? PenLineCap.Round : PenLineCap.Flat;
        return Freeze(new Pen(brush, width) { StartLineCap = cap, EndLineCap = cap });
    }

    private Brush Meter(bool vertical)
    {
        // Del silencio (0) a 0 dBFS (1): color del tema, amarillo desde -12 dB, rojo desde -3 dB
        var red = Color.FromRgb(0xE0, 0x4A, 0x4A);
        var yellow = Color.FromRgb(0xE8, 0xC2, 0x3C);
        (Color c, double p)[] s =
        {
            (Mix(Accent, Colors.Black, 0.25), 0), (Accent, 0.79), (yellow, 0.80), (yellow, 0.94), (red, 0.95), (red, 1)
        };
        var stops = new GradientStopCollection(s.Select(x => new GradientStop(x.c, vertical ? 1 - x.p : x.p)));
        return Freeze(new LinearGradientBrush(stops, new Point(0, 0), vertical ? new Point(0, 1) : new Point(1, 0)));
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
