using Microsoft.Win32;

namespace TzOrbity;

/// <summary>
/// O ícone de verdade do aplicativo que mandou um aviso, pelo identificador que o Windows dá a ele. Procura, nesta ordem: o
/// menu Iniciar; o ícone que o app registrou para os avisos; o que o Windows guarda para quem avisa pelo ícone da bandeja; e o
/// logotipo do pacote. Sem nenhum, fica o símbolo da ilha.
/// </summary>
internal static class AppLogo
{
    /// <param name="logo">O logotipo do pacote, em bytes; só é chamado se os outros caminhos falharem.</param>
    public static Task<ImageSource?> For(string appId, Func<byte[]?>? logo = null)
    {
        if (string.IsNullOrWhiteSpace(appId)) return Task.FromResult<ImageSource?>(null);
        var done = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShellIcons.Read("aviso:" + appId, () => Find(appId, logo), image => done.TrySetResult(image));
        return done.Task;
    }

    /// <summary>A procura em si, numa thread STA.</summary>
    internal static ImageSource? Find(string appId, Func<byte[]?>? logo = null)
    {
        if (Try(() => ShellIcons.Load(ShortcutBook.AppsFolder + appId)) is { } start) return start;
        foreach (string file in Files(Registered(appId), appId))
            if (Try(() => Decode(File.ReadAllBytes(file))) is { } image) return image;
        return logo == null ? null : Try(() => logo() is { Length: > 0 } bytes ? Decode(bytes) : null);
    }

    static ImageSource? Try(Func<ImageSource?> read)
    {
        try { return read(); }
        catch (Exception e) { Log.Write($"ícone de aplicativo: um caminho falhou ({e.GetType().Name})"); return null; }
    }

    static string? Registered(string appId)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            try
            {
                using var key = root.OpenSubKey(@"Software\Classes\AppUserModelId\" + appId);
                if (key?.GetValue("IconUri") is string { Length: > 0 } uri) return uri;
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { }
        return null;
    }

    /// <summary>Os arquivos em que o ícone pode estar. Só do próprio computador: um caminho de rede não é aberto.</summary>
    internal static IEnumerable<string> Files(string? uri, string appId)
    {
        if (!string.IsNullOrWhiteSpace(uri))
        {
            string path = Environment.ExpandEnvironmentVariables(uri.Trim());
            if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var full)) path = full.LocalPath;
            if (path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
            {
                string bare = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path)), ext = Path.GetExtension(path);
                foreach (string one in new[] { path, bare + ".scale-200" + ext, bare + ".scale-100" + ext })
                    if (File.Exists(one)) yield return one;
            }
        }
        // "NotifyIconGeneratedAumid_123": quem avisa pelo ícone da bandeja. O Windows copia o ícone para a pasta temporária.
        if (appId.StartsWith("NotifyIconGeneratedAumid_", StringComparison.Ordinal) && appId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && Path.Combine(Path.GetTempPath(), appId + ".png") is var tray && File.Exists(tray)) yield return tray;
    }

    /// <summary>A maior imagem do arquivo (um .ico traz várias), em até 64 pontos.</summary>
    internal static ImageSource? Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var best = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth * f.Format.BitsPerPixel);
        if (best == null || best.PixelWidth < 1 || best.PixelHeight < 1) return null;
        double k = Math.Min(1, 64.0 / Math.Max(best.PixelWidth, best.PixelHeight));
        BitmapSource image = k < 1 ? new TransformedBitmap(best, new ScaleTransform(k, k)) : best;
        image = new CachedBitmap(new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    /// <summary>A cor que mais aparece no ícone, para a luz do balão; null = ícone cinza, preto ou branco.</summary>
    internal static Color? Tone(ImageSource? icon)
    {
        if (icon is not BitmapSource { PixelWidth: > 0 and <= 256, PixelHeight: > 0 and <= 256 } source) return null;
        if (source.Format != PixelFormats.Pbgra32) source = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        int w = source.PixelWidth, h = source.PixelHeight;
        var px = new byte[w * h * 4];
        source.CopyPixels(px, w * 4, 0);
        // Doze faixas de matiz: a média geral de um ícone de várias cores daria um marrom que não está nele.
        var bins = new (double R, double G, double B, double Weight)[12];
        double seen = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
            if (a < 128) continue;
            seen++;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), span = max - min;
            if (max < 60 || span < 40) continue;
            double hue = max == r ? (g - b) / span : max == g ? 2 + (b - r) / span : 4 + (r - g) / span;
            int at = ((int)Math.Floor(hue * 2) % 12 + 12) % 12;
            double weight = span / 255;
            bins[at] = (bins[at].R + r * weight, bins[at].G + g * weight, bins[at].B + b * weight, bins[at].Weight + weight);
        }
        var top = bins.MaxBy(x => x.Weight);
        if (seen == 0 || top.Weight < seen * .02) return null;
        return Color.FromRgb((byte)(top.R / top.Weight), (byte)(top.G / top.Weight), (byte)(top.B / top.Weight));
    }

    /// <summary>Põe o ícone quando ele chegar, se o lugar ainda for deste aviso. Devolve o que já está pronto.</summary>
    public static ImageSource? Show(Border place, Task<ImageSource?>? icon, Action<ImageSource> put)
    {
        place.Tag = icon;
        if (icon is not { } coming) return null;
        if (coming.IsCompleted) return coming.IsCompletedSuccessfully ? coming.Result : null;
        Wait();
        return null;

        async void Wait()
        {
            try { if (await coming is { } image && ReferenceEquals(place.Tag, coming)) put(image); }
            catch (Exception e) { Log.Write(e); }
        }
    }

    public static Image Picture(ImageSource icon, double size)
    {
        var image = new Image { Source = icon, Width = size, Height = size, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        if (Square(icon)) image.Clip = new RectangleGeometry(new Rect(0, 0, size, size), size * .24, size * .24);
        return image;
    }

    /// <summary>O desenho enche os quatro cantos: um ladrilho, que fica melhor arredondado. Um ícone recortado não muda.</summary>
    internal static bool Square(ImageSource icon)
    {
        if (icon is not BitmapSource { PixelWidth: > 8, PixelHeight: > 8 } source) return false;
        if (source.Format != PixelFormats.Pbgra32) source = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        // Um pouco para dentro: há ladrilhos que já vêm com o canto levemente comido.
        int inset = Math.Max(1, source.PixelWidth / 12), right = source.PixelWidth - 1 - inset, foot = source.PixelHeight - 1 - inset;
        var px = new byte[4];
        foreach (var (x, y) in new[] { (inset, inset), (right, inset), (inset, foot), (right, foot) })
        {
            source.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
            if (px[3] < 200) return false;
        }
        return true;
    }
}
