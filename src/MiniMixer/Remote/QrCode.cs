using System.Text;
using System.Windows;
using System.Windows.Media;

namespace MiniMixer.Remote;

/// <summary>
/// Generador mínimo de códigos QR: versión 4 (33×33), corrección L, modo byte, máscara 0.
/// Admite hasta 78 bytes, de sobra para "http://ip:puerto/#t=token".
/// </summary>
public static class QrCode
{
    public const int Size = 33;
    private const int DataCodewords = 80, EcCodewords = 20, MaxBytes = 78;

    public static bool[,] Encode(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > MaxBytes) throw new ArgumentException("Texto demasiado largo para el QR", nameof(text));

        // 1) Datos: modo byte (0100), longitud, contenido, terminador y relleno
        var bits = new List<bool>(DataCodewords * 8);
        void Append(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        Append(4, 4);
        Append(bytes.Length, 8);
        foreach (byte b in bytes) Append(b, 8);
        Append(0, 4);
        for (int pad = 0xEC; bits.Count < DataCodewords * 8; pad ^= 0xEC ^ 0x11) Append(pad, 8);

        var data = new byte[DataCodewords];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i >> 3] |= (byte)(0x80 >> (i & 7));
        byte[] all = data.Concat(ErrorCorrection(data)).ToArray();

        // 2) Patrones fijos. [x, y]
        var m = new bool[Size, Size];
        var used = new bool[Size, Size];
        void Set(int x, int y, bool dark) { m[x, y] = dark; used[x, y] = true; }

        for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (Size - 4, 3), (3, Size - 4) })
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy, d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    if (x is >= 0 and < Size && y is >= 0 and < Size) Set(x, y, d != 2 && d != 4);
                }
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                Set(26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

        // 3) Formato (nivel L = 01, máscara 0) con su código BCH
        const int format = 1 << 3;
        int rem = format;
        for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
        int f = (format << 10 | rem) ^ 0x5412;
        bool F(int i) => (f >> i & 1) != 0;
        for (int i = 0; i <= 5; i++) Set(8, i, F(i));
        Set(8, 7, F(6)); Set(8, 8, F(7)); Set(7, 8, F(8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, F(i));
        for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, F(i));
        for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, F(i));
        Set(8, Size - 8, true);

        // 4) Datos en zigzag desde abajo a la derecha, con la máscara 0 aplicada
        int bit = 0;
        for (int right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool upward = (right + 1 & 2) == 0;
            for (int v = 0; v < Size; v++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j, y = upward ? Size - 1 - v : v;
                    if (used[x, y]) continue;
                    bool dark = bit < all.Length * 8 && (all[bit >> 3] >> (7 - (bit & 7)) & 1) != 0;
                    bit++;
                    m[x, y] = dark ^ (x + y) % 2 == 0;
                }
        }
        return m;
    }

    /// <summary>Dibujo del QR (negro sobre blanco, con el margen de 4 módulos que pide la norma).</summary>
    public static ImageSource Render(string text)
    {
        var m = Encode(text);
        var dark = new GeometryGroup();
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (m[x, y]) dark.Children.Add(new RectangleGeometry(new Rect(x + 4, y + 4, 1, 1)));
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, Size + 8, Size + 8))));
        group.Children.Add(new GeometryDrawing(Brushes.Black, null, dark));
        RenderOptions.SetEdgeMode(group, EdgeMode.Aliased);
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    // ---- Reed-Solomon sobre GF(256), polinomio 0x11D ----

    private static byte[] ErrorCorrection(byte[] data)
    {
        var generator = new byte[EcCodewords];
        generator[^1] = 1;
        byte root = 1;
        for (int i = 0; i < EcCodewords; i++)
        {
            for (int j = 0; j < EcCodewords; j++)
            {
                generator[j] = Multiply(generator[j], root);
                if (j + 1 < EcCodewords) generator[j] ^= generator[j + 1];
            }
            root = Multiply(root, 2);
        }

        var result = new byte[EcCodewords];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ result[0]);
            Array.Copy(result, 1, result, 0, EcCodewords - 1);
            result[^1] = 0;
            for (int i = 0; i < EcCodewords; i++) result[i] ^= Multiply(generator[i], factor);
        }
        return result;
    }

    private static byte Multiply(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = z << 1 ^ (z >> 7) * 0x11D;
            z ^= (y >> i & 1) * x;
        }
        return (byte)z;
    }
}
