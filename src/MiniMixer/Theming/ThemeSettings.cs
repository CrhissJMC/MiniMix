using System.Windows.Media;

namespace MiniMixer.Theming;

/// <summary>Color de las teclas (apps minimizadas).</summary>
public enum KeyStyle { Icono, Tema, Oscuras }

/// <summary>Qué se dibuja en los huecos libres del panel de aplicaciones.</summary>
public enum DeckFill { TeclasDeColor, TeclasApagadas, Ondas, Nada }

/// <summary>Aspecto elegido por el usuario (se guarda en settings.json). Los colores van como "#RRGGBB".</summary>
public sealed class ThemeSettings
{
    public string Accent { get; set; } = "#35C6F4";
    /// <summary>Extremos del degradado de la franja de apps abiertas.</summary>
    public string GradientStart { get; set; } = "#12B5B0";
    public string GradientEnd { get; set; } = "#9B3FE6";
    /// <summary>Tono de fondo; los paneles, bordes y textos se calculan a partir de él.</summary>
    public string Base { get; set; } = "#12151C";
    /// <summary>0 = opaco … 80 %.</summary>
    public double Transparency { get; set; }
    /// <summary>Resplandor: 0 … 100 %.</summary>
    public double Bloom { get; set; } = 35;
    /// <summary>Radio de las esquinas de las teclas (0 … 24); el resto va en proporción.</summary>
    public double Roundness { get; set; } = 12;
    public KeyStyle Keys { get; set; } = KeyStyle.Icono;
    public DeckFill Fill { get; set; } = DeckFill.TeclasDeColor;
}

/// <summary>Combinación lista para usar. Cambia colores y bloom; no toca transparencia, esquinas ni relleno.</summary>
public sealed record ThemePreset(string Name, string Accent, string GradientStart, string GradientEnd, string Base, double Bloom)
{
    public Brush Preview { get; } = Palette.Gradient(Palette.Parse(GradientStart), Palette.Parse(GradientEnd));
    public Brush AccentBrush { get; } = Palette.Solid(Palette.Parse(Accent));
    public Brush BaseBrush { get; } = Palette.Solid(Palette.Parse(Base));

    public static IReadOnlyList<ThemePreset> All { get; } = new ThemePreset[]
    {
        new("Stream Deck", "#35C6F4", "#12B5B0", "#9B3FE6", "#12151C", 35),
        new("Verde original", "#79DBA6", "#1F9E76", "#2D6FA8", "#161D22", 0),
        new("Neón", "#FF4FD8", "#FF2E93", "#4B5BFF", "#0D0B16", 80),
        new("Atardecer", "#FF8A5C", "#F08A24", "#E0306E", "#1B1416", 40),
        new("Océano", "#4FB3FF", "#1E88E5", "#00A89B", "#0E1A24", 25),
        new("Monocromo", "#D0D4D8", "#5A6068", "#2E3238", "#17181A", 0),
        new("Claro", "#2F6FED", "#2F80ED", "#8E44EC", "#E9EDF2", 0),
    };
}
