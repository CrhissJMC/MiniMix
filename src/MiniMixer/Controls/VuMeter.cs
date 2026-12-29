using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiniMixer.Theming;

namespace MiniMixer.Controls;

/// <summary>
/// Medidor de nivel estéreo dibujado con OnRender (sin árbol visual: muy barato).
/// Vertical (barras L|R) u horizontal (barras L sobre R). Escala -60..0 dBFS.
/// </summary>
public sealed class VuMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelLProperty = DependencyProperty.Register(
        nameof(LevelL), typeof(double), typeof(VuMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LevelRProperty = DependencyProperty.Register(
        nameof(LevelR), typeof(double), typeof(VuMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(VuMeter),
        new FrameworkPropertyMetadata(Orientation.Vertical, FrameworkPropertyMetadataOptions.AffectsRender));

    public double LevelL { get => (double)GetValue(LevelLProperty); set => SetValue(LevelLProperty, value); }
    public double LevelR { get => (double)GetValue(LevelRProperty); set => SetValue(LevelRProperty, value); }
    public Orientation Orientation { get => (Orientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }

    public static readonly DependencyProperty PlainProperty = DependencyProperty.Register(
        nameof(Plain), typeof(bool), typeof(VuMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>true = barra blanca lisa, para la franja de color de las apps abiertas.</summary>
    public bool Plain { get => (bool)GetValue(PlainProperty); set => SetValue(PlainProperty, value); }

    private static readonly Brush PlainUnlit = Palette.Solid(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    public VuMeter() => ThemeManager.Track(this);

    private static double ToFraction(double linear)
    {
        if (linear <= 1e-6) return 0;
        double db = 20 * Math.Log10(linear);
        return Math.Clamp((db + 60) / 60, 0, 1);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var p = ThemeManager.Palette;
        if (Plain)
        {
            dc.DrawRoundedRectangle(PlainUnlit, null, new Rect(0, 0, w, h), h / 2, h / 2);
            double lit = w * ToFraction(Math.Max(LevelL, LevelR));
            if (lit > 0) dc.DrawRoundedRectangle(Brushes.White, null, new Rect(0, 0, lit, h), h / 2, h / 2);
            return;
        }

        dc.DrawRectangle(p.MeterBack, null, new Rect(0, 0, w, h));

        if (Orientation == Orientation.Vertical)
        {
            double barW = (w - 1) / 2;
            DrawVertical(dc, p, new Rect(0, 0, barW, h), LevelL);
            DrawVertical(dc, p, new Rect(barW + 1, 0, barW, h), LevelR);
            for (double y = 3; y < h; y += 4) dc.DrawLine(p.MeterSegment, new Point(0, y), new Point(w, y));
        }
        else
        {
            double barH = (h - 1) / 2;
            DrawHorizontal(dc, p, new Rect(0, 0, w, barH), LevelL);
            DrawHorizontal(dc, p, new Rect(0, barH + 1, w, barH), LevelR);
            for (double x = 3; x < w; x += 4) dc.DrawLine(p.MeterSegment, new Point(x, 0), new Point(x, h));
        }
    }

    private static void DrawVertical(DrawingContext dc, Palette p, Rect r, double level)
    {
        dc.DrawRectangle(p.MeterUnlit, null, r);
        double frac = ToFraction(level);
        if (frac <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(r.X, r.Bottom - r.Height * frac, r.Width, r.Height * frac)));
        dc.DrawRectangle(p.MeterVertical, null, r);
        dc.Pop();
    }

    private static void DrawHorizontal(DrawingContext dc, Palette p, Rect r, double level)
    {
        dc.DrawRectangle(p.MeterUnlit, null, r);
        double frac = ToFraction(level);
        if (frac <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(r.X, r.Y, r.Width * frac, r.Height)));
        dc.DrawRectangle(p.MeterHorizontal, null, r);
        dc.Pop();
    }
}
