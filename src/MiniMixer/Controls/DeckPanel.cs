using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiniMixer.Theming;

namespace MiniMixer.Controls;

/// <summary>
/// Panel de la lista de aplicaciones, inspirado en el Stream Deck +. Un solo cuerpo con:
///  - las apps minimizadas arriba, como teclas en cuadrícula (los huecos libres se rellenan según el tema);
///  - las desplegadas (IsWide) debajo, repartidas en una franja con degradado, como su pantalla táctil.
/// </summary>
public sealed class DeckPanel : Panel
{
    public static readonly DependencyProperty IsWideProperty = DependencyProperty.RegisterAttached(
        "IsWide", typeof(bool), typeof(DeckPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetIsWide(DependencyObject d) => (bool)d.GetValue(IsWideProperty);
    public static void SetIsWide(DependencyObject d, bool value) => d.SetValue(IsWideProperty, value);

    private const double BodyPadding = 10, Gap = 10, KeyMargin = 4;
    private const double MinSegmentWidth = 330; // ancho mínimo de cada app en la franja

    // Resultado del último reparto, para dibujar el fondo
    private readonly List<Rect> _keys = new(), _ghosts = new(), _strips = new();
    private readonly List<double> _separators = new(); // x, y0, y1 consecutivos
    private int _columns;

    public DeckPanel() => ThemeManager.Track(this);

    private List<UIElement> ItemsWhere(bool wide) => InternalChildren.Cast<UIElement>().Where(c => GetIsWide(c) == wide).ToList();

    private static int SegmentsPerRow(double inner, int count) => Math.Clamp((int)(inner / MinSegmentWidth), 1, Math.Max(1, count));

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 800 : available.Width;
        double inner = Math.Max(0, width - 2 * BodyPadding);
        var wide = ItemsWhere(true);

        foreach (var key in ItemsWhere(false)) key.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        foreach (var w in wide) w.Measure(new Size(inner / SegmentsPerRow(inner, wide.Count), double.PositiveInfinity));
        return new Size(width, Layout(width, null));
    }

    protected override Size ArrangeOverride(Size final)
    {
        Layout(final.Width, (child, rect) => child.Arrange(rect));
        InvalidateVisual(); // el fondo depende del reparto, aunque el tamaño total no cambie
        return final;
    }

    /// <summary>Reparte los elementos y devuelve la altura total.</summary>
    private double Layout(double width, Action<UIElement, Rect>? place)
    {
        _keys.Clear(); _ghosts.Clear(); _strips.Clear(); _separators.Clear();
        double inner = Math.Max(0, width - 2 * BodyPadding), y = BodyPadding;
        var keys = ItemsWhere(false);
        var wide = ItemsWhere(true);
        if (keys.Count + wide.Count == 0) return 0;

        if (keys.Count > 0)
        {
            double kw = keys.Max(k => k.DesiredSize.Width), kh = keys.Max(k => k.DesiredSize.Height);
            _columns = Math.Max(1, (int)(inner / Math.Max(1, kw)));
            double cell = inner / _columns;
            int rows = (keys.Count + _columns - 1) / _columns;
            for (int i = 0; i < rows * _columns; i++)
            {
                var slot = new Rect(BodyPadding + i % _columns * cell + (cell - kw) / 2, y + i / _columns * kh, kw, kh);
                var face = Rect.Inflate(slot, -Math.Min(KeyMargin, kw / 2), -Math.Min(KeyMargin, kh / 2));
                if (i < keys.Count) { place?.Invoke(keys[i], slot); _keys.Add(face); }
                else _ghosts.Add(face);
            }
            y += rows * kh;
            if (wide.Count > 0) y += Gap - KeyMargin;
        }

        int perRow = SegmentsPerRow(inner, wide.Count);
        for (int start = 0; start < wide.Count; start += perRow)
        {
            if (start > 0) y += Gap;
            var row = wide.Skip(start).Take(perRow).ToList();
            double h = row.Max(r => r.DesiredSize.Height), w = inner / row.Count;
            for (int i = 0; i < row.Count; i++)
            {
                double x = BodyPadding + i * w;
                place?.Invoke(row[i], new Rect(x, y, w, h));
                if (i > 0) _separators.AddRange(new[] { x, y + 12, y + h - 12 });
            }
            _strips.Add(new Rect(BodyPadding, y, inner, h));
            y += h;
        }
        return y + BodyPadding;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_keys.Count + _strips.Count == 0) return;
        var p = ThemeManager.Palette;
        double r = p.Roundness;

        dc.DrawRoundedRectangle(p.DeckBody, p.BorderPen, new Rect(0.5, 0.5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1)), r + 4, r + 4);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), r + 4, r + 4));
        DrawFill(dc, p, r);
        foreach (var k in _keys) DrawGlow(dc, k, r, p.Accent, p.Bloom * 0.5);
        foreach (var s in _strips)
        {
            DrawGlow(dc, s, r, Palette.Mix(p.GradientStart, p.GradientEnd, 0.5), p.Bloom);
            dc.DrawRoundedRectangle(p.StripGradient, null, s, r, r);
        }
        var line = new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), 1);
        for (int i = 0; i < _separators.Count; i += 3)
            dc.DrawLine(line, new Point(_separators[i], _separators[i + 1]), new Point(_separators[i], _separators[i + 2]));
        dc.Pop();
    }

    /// <summary>Resplandor dibujado con trazos concéntricos: no cuesta nada por fotograma, a diferencia de un Effect.</summary>
    private static void DrawGlow(DrawingContext dc, Rect rect, double radius, Color color, double strength)
    {
        if (strength < 0.01) return;
        const int steps = 7;
        for (int i = steps; i >= 1; i--)
        {
            var pen = new Pen(new SolidColorBrush(Palette.WithAlpha(color, strength * 0.16)), i * 2.6);
            dc.DrawRoundedRectangle(null, pen, rect, radius, radius);
        }
    }

    private void DrawFill(DrawingContext dc, Palette p, double r)
    {
        if (_ghosts.Count == 0 || p.Fill == DeckFill.Nada) return;

        if (p.Fill == DeckFill.Ondas)
        {
            // Una zona de ondas por cada fila con huecos
            foreach (var row in _ghosts.GroupBy(g => g.Y)) DrawWaves(dc, p, Rect.Union(row.First(), row.Last()));
            return;
        }

        foreach (var g in _ghosts)
        {
            double t = _columns > 1 ? Math.Clamp((g.X + g.Width / 2) / Math.Max(1, ActualWidth), 0, 1) : 0.5;
            var c = Palette.Mix(p.GradientStart, p.GradientEnd, t);
            bool color = p.Fill == DeckFill.TeclasDeColor;
            Brush face = color
                ? new LinearGradientBrush(Palette.WithAlpha(c, 0.50), Palette.WithAlpha(c, 0.10), new Point(0.1, 0), new Point(0.6, 1))
                : p.Strip;
            var pen = color ? new Pen(new SolidColorBrush(Palette.WithAlpha(c, 0.55)), 1.5) : p.BorderPen;
            dc.DrawRoundedRectangle(face, pen, g, r, r);
        }
    }

    private static void DrawWaves(DrawingContext dc, Palette p, Rect area)
    {
        dc.PushClip(new RectangleGeometry(area));
        const int waves = 5;
        for (int k = 0; k < waves; k++)
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                for (double x = 0; x <= area.Width + 4; x += 4)
                {
                    double u = x / Math.Max(1, area.Width);
                    double envelope = Math.Sin(Math.PI * Math.Clamp(u, 0, 1)); // cierra en los dos extremos
                    double y = area.Y + area.Height / 2 + envelope * area.Height * (0.42 - k * 0.07)
                               * Math.Sin(x / (62 + k * 13) + k * 1.1);
                    if (x == 0) g.BeginFigure(new Point(area.X, y), false, false);
                    else g.LineTo(new Point(area.X + x, y), true, true);
                }
            }
            geometry.Freeze();
            var brush = new LinearGradientBrush(Palette.WithAlpha(p.GradientStart, 0.95 - k * 0.15),
                Palette.WithAlpha(p.GradientEnd, 0.95 - k * 0.15), new Point(0, 0), new Point(1, 0));
            dc.DrawGeometry(null, new Pen(brush, 2.4 - k * 0.3), geometry);
        }
        dc.Pop();
    }
}
