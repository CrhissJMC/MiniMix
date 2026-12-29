using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace MiniMixer.Services;

/// <summary>
/// Ruta e icono de otro proceso. Sólo pide PROCESS_QUERY_LIMITED_INFORMATION, así que también funciona con
/// procesos elevados o protegidos (juegos con anticheat), donde Process.MainModule da "acceso denegado".
/// </summary>
public static class ProcessInfo
{
    public static string? GetPath(uint pid) => Query(pid, h =>
    {
        var sb = new StringBuilder(1024);
        int size = sb.Capacity;
        return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
    });

    /// <summary>
    /// Icono de la app tal como lo muestra Windows, o null. Puede tardar decenas de ms: llamar fuera del hilo de UI
    /// (la imagen devuelta está congelada y se puede usar desde cualquier hilo).
    /// </summary>
    public static BitmapSource? LoadIcon(uint pid)
    {
        // Las apps de la Store no llevan el icono en el .exe: se pide por su identidad de aplicación.
        string? appId = Query(pid, h =>
        {
            var sb = new StringBuilder(256);
            int size = sb.Capacity;
            return GetApplicationUserModelId(h, ref size, sb) == 0 ? sb.ToString() : null;
        });
        return (appId != null ? LoadShellIcon(@"shell:AppsFolder\" + appId) : null)
               ?? (GetPath(pid) is { } path ? LoadShellIcon(path) : null);
    }

    private static string? Query(uint pid, Func<IntPtr, string?> read)
    {
        if (pid == 0) return null;
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try { return read(h); }
        finally { CloseHandle(h); }
    }

    private static readonly object ShellGate = new();
    private const int EPending = unchecked((int)0x8000000A);

    private static BitmapSource? LoadShellIcon(string shellPath)
    {
        // De uno en uno: con dos peticiones a la vez el shell responde E_PENDING a una de ellas (medido).
        lock (ShellGate)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var icon = TryLoadShellIcon(shellPath, out bool pending);
                if (!pending) return icon;
                Thread.Sleep(100);
            }
            return null;
        }
    }

    private static BitmapSource? TryLoadShellIcon(string shellPath, out bool pending)
    {
        pending = false;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(shellPath, IntPtr.Zero, ref iid, out var factory) != 0) return null;
            // 64 px: nítido a 32 DIPs hasta el 200 % de escala
            int hr = factory.GetImage(new Size { Width = 64, Height = 64 }, 0x4 /* SIIGBF_ICONONLY */, out bitmap);
            pending = hr == EPending;
            if (hr != 0) return null;
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch { return null; } // sin icono: la fila muestra uno genérico
        finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size { public int Width, Height; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);
}
