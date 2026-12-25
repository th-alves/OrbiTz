using System.Runtime.InteropServices;

namespace TzOrbity;

/// <summary>
/// O ícone que o Windows mostra para um programa, uma pasta ou um item do menu Iniciar. A leitura vai ao disco e ao
/// Shell, então acontece numa thread própria, que só existe enquanto há pedidos.
/// </summary>
internal static class ShellIcons
{
    const int Pixels = 64;      // 28 DIP a 200% ainda cabe sem ampliar
    static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<(string Key, Func<ImageSource?> Load, Action<ImageSource?> Ready, Dispatcher Ui)> Wanted = new();
    static bool _running;

    /// <summary>Entrega o ícone no thread de quem pediu: na hora se já é conhecido, depois se precisa ser lido. Sem ícone, não chama.</summary>
    public static void Get(string key, Func<string?> target, Action<ImageSource> ready) =>
        Read(key, () => target() is { } path ? Load(path) : null, image => { if (image != null) ready(image); });

    /// <summary>O mesmo, com outro jeito de ler. Aqui a resposta sempre vem: null = não há ícone.</summary>
    public static void Read(string key, Func<ImageSource?> load, Action<ImageSource?> ready)
    {
        ImageSource? known;
        lock (Wanted)
        {
            if (!Cache.TryGetValue(key, out known))
            {
                Wanted.Enqueue((key, load, ready, Dispatcher.CurrentDispatcher));
                if (_running) return;
                _running = true;
                var thread = new Thread(Drain) { IsBackground = true, Name = "TzOrbity.Icons" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                return;
            }
        }
        ready(known);
    }

    static void Drain()
    {
        while (true)
        {
            (string Key, Func<ImageSource?> Load, Action<ImageSource?> Ready, Dispatcher Ui) next;
            ImageSource? image;
            lock (Wanted)
            {
                if (!Wanted.TryDequeue(out next)) { _running = false; return; }
                Cache.TryGetValue(next.Key, out image);
            }
            if (image == null)
            {
                try { image = next.Load(); }
                catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException) { }
                catch (Exception e) { Log.Write(e); }
                lock (Wanted)
                {
                    if (Cache.Count > 300) Cache.Clear();
                    Cache[next.Key] = image;
                }
            }
            next.Ui.BeginInvoke(() => next.Ready(image), DispatcherPriority.Background);
        }
    }

    /// <summary>Lê o ícone de um caminho ou de "shell:AppsFolder\…". Chame de uma thread STA.</summary>
    internal static ImageSource? Load(string target)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(target, IntPtr.Zero, ref id, out var factory) != 0 || factory == null) return null;
        try
        {
            if (factory.GetImage(new SIZE { Cx = Pixels, Cy = Pixels }, 0x4 /* SIIGBF_ICONONLY */, out var bitmap) != 0 || bitmap == IntPtr.Zero) return null;
            try { return Copy(bitmap); }
            finally { DeleteObject(bitmap); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }

    // CreateBitmapSourceFromHBitmap descarta a transparência; os pixels vêm prontos, já multiplicados pelo alfa.
    static ImageSource? Copy(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var info) == 0 || info.Width <= 0 || info.Height <= 0) return null;
        var header = new BITMAPINFOHEADER { Size = 40, Width = info.Width, Height = -info.Height, Planes = 1, BitCount = 32 };
        var pixels = new byte[info.Width * info.Height * 4];
        IntPtr screen = GetDC(IntPtr.Zero);
        try { if (GetDIBits(screen, bitmap, 0, (uint)info.Height, pixels, ref header, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, screen); }
        bool alpha = false;
        for (int i = 3; i < pixels.Length && !alpha; i += 4) alpha = pixels[i] != 0;
        var image = BitmapSource.Create(info.Width, info.Height, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, info.Width * 4);
        image.Freeze();
        return image;
    }

    /// <summary>Roda numa thread STA, a única em que o Shell responde.</summary>
    internal static Task<T> OnSta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception e) { done.SetException(e); }
        }) { IsBackground = true, Name = "TzOrbity.Shell" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int Cx, Cy; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage;
        public int XPels, YPels; public uint ClrUsed, ClrImportant, Spare;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr handle, int size, out BITMAP info);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER header, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
}
