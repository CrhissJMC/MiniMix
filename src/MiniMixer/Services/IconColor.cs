using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MiniMixer.Services;

/// <summary>Fondo de la tecla de una app: degradado con el color que más destaca en su icono.</summary>
public static class IconColor
{
    public static Brush DefaultBrush { get; } = MakeBrush(Color.FromRgb(0x5A, 0x68, 0x72), 95);

    /// <summary>Se puede llamar desde cualquier hilo si la imagen está congelada.</summary>
    public static Brush BrushFor(BitmapSource? icon)
    {
        if (icon == null) return DefaultBrush;
        var bmp = new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0);
        int stride = bmp.PixelWidth * 4;
        var px = new byte[stride * bmp.PixelHeight];
        bmp.CopyPixels(px, stride, 0);

        // Histograma por tono: promediar todo el icono daría un color sucio en los multicolor.
        const int bins = 12;
        var sum = new double[bins, 4]; // r, g, b, peso
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3] / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            if (a < 0.5 || d < 40) continue; // transparente o gris
            double hue = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d; // -1..5
            int bin = (int)Math.Round((hue + 6) % 6 * bins / 6) % bins;
            double w = a * d;
            sum[bin, 0] += r * w; sum[bin, 1] += g * w; sum[bin, 2] += b * w; sum[bin, 3] += w;
        }

        int best = Enumerable.Range(0, bins).MaxBy(k => sum[k, 3]);
        double weight = sum[best, 3];
        if (weight < px.Length / 4 * 3) return DefaultBrush; // casi todo gris
        return MakeBrush(Color.FromRgb((byte)(sum[best, 0] / weight), (byte)(sum[best, 1] / weight), (byte)(sum[best, 2] / weight)));
    }

    private static Brush MakeBrush(Color c, double level = 175)
    {
        // Brillo fijo para que el texto blanco se lea sobre cualquier color
        double k = level / Math.Max(1.0, Math.Max(c.R, Math.Max(c.G, c.B)));
        Color Shade(double f) => Color.FromRgb((byte)(c.R * k * f), (byte)(c.G * k * f), (byte)(c.B * k * f));
        var brush = new LinearGradientBrush(Shade(1), Shade(0.22), new Point(0.1, 0), new Point(0.6, 1));
        brush.Freeze();
        return brush;
    }
}
