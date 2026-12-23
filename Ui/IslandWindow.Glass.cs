using System.Buffers;
using System.Runtime.InteropServices;

namespace TzIsland;

public sealed partial class IslandWindow
{
    // ---------------- Real backdrop blur capture ----------------
    bool _capturing;
    int _captureFails;
    DateTime _captureFailAt;
    /// <summary>Recaptura periódica do vidro enquanto a ilha está aberta (2 Hz: ~4 ms de captura+desfoque cada).</summary>
    readonly DispatcherTimer _glassLive = new() { Interval = TimeSpan.FromMilliseconds(500) };
    int _blurGen;     // geração do desfoque: um resultado atrasado de uma captura antiga é descartado

    // O pool pode devolver um vetor maior. Só os pixels válidos entram na comparação.
    internal static (BitmapSource? image, byte[] stamp) PrepareGlass(byte[] pixels, int width, int height, byte[]? previous)
    {
        int stride = checked(width * 4);
        var stamp = new byte[40];
        BitConverter.TryWriteBytes(stamp.AsSpan(), width);
        BitConverter.TryWriteBytes(stamp.AsSpan(4), height);
        System.Security.Cryptography.SHA256.HashData(pixels.AsSpan(0, checked(stride * height)), stamp.AsSpan(8));
        if (previous != null && stamp.AsSpan().SequenceEqual(previous)) return (null, previous);
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
        image.Freeze();
        return (image, stamp);
    }

    /// <summary>
    /// Cópia da tela já em meia resolução, direto da tela para um DIB de 32 bpp: não existe bitmap de resolução cheia
    /// em lugar nenhum (antes ele ficava vivo até o fim da captura, no LOH, com DPI alto).
    /// </summary>
    static (BitmapSource? image, byte[] stamp) GrabHalf(int x, int y, int wpx, int hpx, byte[]? previous)
    {
        int w2 = Math.Max(1, wpx / 2), h2 = Math.Max(1, hpx / 2), stride = w2 * 4;
        IntPtr screen = IntPtr.Zero, mem = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            screen = Native.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) throw new InvalidOperationException("GetDC falhou");
            mem = Native.CreateCompatibleDC(screen);
            if (mem == IntPtr.Zero) throw new InvalidOperationException("CreateCompatibleDC falhou");
            var bi = new Native.BITMAPINFOHEADER
            {
                biSize = 40, biWidth = w2, biHeight = -h2,   // altura negativa = top-down
                biPlanes = 1, biBitCount = 32, biCompression = 0
            };
            dib = Native.CreateDIBSection(mem, ref bi, Native.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection falhou");
            old = Native.SelectObject(mem, dib);
            Native.SetStretchBltMode(mem, Native.HALFTONE);
            Native.SetBrushOrgEx(mem, 0, 0, IntPtr.Zero);
            if (!Native.StretchBlt(mem, 0, 0, w2, h2, screen, x, y, wpx, hpx, Native.SRCCOPY))
                throw new InvalidOperationException("StretchBlt falhou");
            Native.GdiFlush();
            var px = ArrayPool<byte>.Shared.Rent(stride * h2);
            try
            {
                Marshal.Copy(bits, px, 0, stride * h2);
                return PrepareGlass(px, w2, h2, previous);
            }
            finally { ArrayPool<byte>.Shared.Return(px); }
        }
        finally
        {
            if (mem != IntPtr.Zero && old != IntPtr.Zero) Native.SelectObject(mem, old);
            if (dib != IntPtr.Zero) Native.DeleteObject(dib);
            if (mem != IntPtr.Zero) Native.DeleteDC(mem);
            if (screen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Cópia com uma segunda tentativa: tela acordando, troca de modo ou DWM ocupado falham uma vez e
    /// passam depois de um respiro curto.</summary>
    async Task<(BitmapSource? image, byte[] stamp)?> GrabAsync(int x, int y, int wpx, int hpx, byte[]? previous)
    {
        try { return await Task.Run(() => GrabHalf(x, y, wpx, hpx, previous)); }
        catch (InvalidOperationException)
        {
            await Task.Delay(150);
            if (!CanCaptureGlass) return null;
            return await Task.Run(() => GrabHalf(x, y, wpx, hpx, previous));
        }
    }

    /// <summary>
    /// Captura a tela atrás da ilha para o vidro. A própria ilha (pill, banner ou conteúdo ainda saindo) entrava na captura e
    /// aparecia borrada ao fundo, como "ilhas duplicadas". Agora a janela fica excluída da captura só durante o instante da foto.
    /// </summary>
    async void CaptureBackdrop()
    {
        // Offscreen não há tela atrás: a cópia sairia preta e diferente a cada execução. O PNG do harness fica
        // sem o vidro capturado (o tint, o grão e a borda continuam lá) — de propósito, para ser determinístico.
        if (!CanCaptureGlass || _capturing) return;
        _capturing = true;
        bool excluded = false;
        IntPtr shadowHwnd = _shadowWin is { IsVisible: true } ? _shadowHwnd : IntPtr.Zero;
        try
        {
            try { excluded = Native.SetWindowDisplayAffinity(_hwnd, 0x11); } catch { }
            // O halo está em outra janela: sem excluí-la também, a sombra entraria na foto e ficaria no vidro.
            if (shadowHwnd != IntPtr.Zero) { try { Native.SetWindowDisplayAffinity(shadowHwnd, 0x11); } catch { } }
            if (excluded) await Task.Delay(60);      // dá tempo ao DWM de aplicar a exclusão antes da cópia
            if (!CanCaptureGlass) return;
            var key = GlassKey;
            double dpi = key.dpi;
            if (!Native.GetWindowRect(_hwnd, out var rc)) return;
            double padX = GlassPad, padY = S.BlurAmount;
            int wpx = (int)((PageWidth + padX * 2) * dpi), hpx = (int)((PageHeight + padY) * dpi);
            int x = rc.Left + (int)((rc.Right - rc.Left - wpx) / 2.0), y = rc.Top + (int)(_island.Margin.Top * dpi);
            // O fundo é borrado e fica a 48–82% de opacidade: meia resolução é indistinguível em tela (ver GrabHalf).
            int cw = Math.Max(1, wpx), ch = Math.Max(1, hpx);
            var result = await GrabAsync(x, y, cw, ch, _glassKey == key ? _glassStamp : null);
            if (result is not { } frame || !CanCaptureGlass) return;
            if (NeedsGlassRetry(key == GlassKey, frame.image != null, frame.stamp, _glassStamp))
            {
                _ = Dispatcher.InvokeAsync(CaptureBackdrop, DispatcherPriority.Background);
                return;
            }
            _captureFails = 0;
            if (frame.image == null) { _blurGen++; return; }
            ApplyGlassBlur(frame.image, frame.stamp);
        }
        catch (Exception e)
        {
            // Mantém o último vidro e tenta de novo no próximo tique. O log não vira uma linha a cada 500 ms:
            // registra o começo da falha e, se ela persistir, no máximo uma vez por minuto.
            if (++_captureFails == 1 || DateTime.UtcNow - _captureFailAt > TimeSpan.FromMinutes(1))
            {
                _captureFailAt = DateTime.UtcNow;
                Log.Write(e);
            }
        }
        finally
        {
            if (shadowHwnd != IntPtr.Zero) { try { Native.SetWindowDisplayAffinity(shadowHwnd, 0); } catch { } }
            if (excluded) { try { Native.SetWindowDisplayAffinity(_hwnd, 0); } catch { } }   // volta a aparecer em prints e gravações
            _capturing = false;
        }
    }

    (IslandLook look, double amount, double dpi, double width, double height) GlassKey =>
        (S.Look, S.BlurAmount, VisualTreeHelper.GetDpi(this).DpiScaleX, PageWidth, PageHeight);

    bool CanCaptureGlass => !_closed && !RenderOnly && IsVisible && !_asleep && _hwnd != IntPtr.Zero
        && S.Look != IslandLook.SolidBlack && S.BlurAmount > 0;

    bool LiveGlass => CanCaptureGlass && _st == St.Expanded;

    // Ao reutilizar A, o desfoque de B pode ter terminado enquanto a captura rodava.
    // PrepareGlass devolve a própria referência consultada quando dispensa o bitmap.
    internal static bool NeedsGlassRetry(bool sameKey, bool hasImage, byte[] capturedStamp, byte[]? currentStamp)
        => !sameKey || (!hasImage && !ReferenceEquals(capturedStamp, currentStamp));

    internal static bool AllowLiveGlass(bool expandedAndVisible, bool quiet, bool paused)
        => expandedAndVisible && !quiet && !paused;

    void SyncGlassTimer() => _glassLive.IsEnabled = AllowLiveGlass(LiveGlass, Game.QuietAnimations, Game.PauseServices);

    /// <summary>Caixa das camadas de vidro: a foto cobre a ilha com a folga do desfoque e a faixa fica no topo.</summary>
    void SyncGlassFrame()
    {
        double bw = PageWidth + GlassPad * 2;
        _backdrop.Width = bw; _backdrop.Height = PageHeight + S.BlurAmount;
        _backdrop.Margin = new Thickness(0, 0, 0, 0);
        _headerBlur.Width = bw;
        _headerBlur.Height = HeaderBand;
        SyncRailGlass();
    }

    // A própria transição sinaliza o repouso. Evita polling e capturas de aberturas já canceladas.
    void QueueGlassCapture()
    {
        if (!LiveGlass) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (LiveGlass && _phase == Phase.Settled) CaptureBackdrop();
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Desfoca a captura UMA vez e entrega o bitmap pronto ao <c>_backdrop</c>/<c>_headerBlur</c>: o morph só
    /// escala imagens. Antes o <c>BlurEffect</c> vivia no <c>Image</c> e, como o elemento muda de tamanho a cada
    /// quadro, o WPF refazia o desfoque inteiro por quadro. Termina sempre em UpdateHeaderFrost (a faixa depende de
    /// _backdrop.Source).
    /// </summary>
    async void ApplyGlassBlur(BitmapSource? fresh = null, byte[]? stamp = null)
    {
        bool glass = S.Look != IslandLook.SolidBlack && S.BlurAmount > 0;
        // Liquid é vidro mais fino = borrão mais largo; Dark é fumê = borrão mais curto.
        double back = Math.Max(0.1, S.BlurAmount * (S.Look == IslandLook.LiquidGlass ? 1.25 : 0.9));
        double head = Math.Max(30, S.BlurAmount * 2.6);
        double sat = S.Look == IslandLook.LiquidGlass ? LiquidSaturation : 1;
        var key = GlassKey;
        double dpi = key.dpi;
        if (!glass)
        {
            _blurGen++;                             // cancela um desfoque em voo: o resultado dele seria velho
            _backdrop.Source = null; _headerBlur.Source = null;
            _glassStamp = null;
            _glassKey = null;                       // a próxima foto (ou o próximo tema) desfoca de novo
            _glassLum = 0.25;
            SyncRailMaterial();
            SyncGlassFrame();
            UpdateHeaderFrost();
            return;
        }
        if (fresh is not { } src)
        {
            // Mesmo voltando ao material em cache, invalide o resultado pendente de outro tema.
            _blurGen++;
            // Sem captura nova (troca de tema/raio): se os raios continuam os mesmos, o desfoque atual ainda serve.
            if (_glassKey == key) { UpdateHeaderFrost(); return; }
            if (_st == St.Expanded) QueueGlassCapture();
            else if (!RenderOnly) _ = Dispatcher.InvokeAsync(CaptureBackdrop, DispatcherPriority.Background);
            UpdateHeaderFrost();
            return;
        }
        // A captura é metade da resolução: 1 px do bitmap = 2/dpi DIP, então o raio em DIP (o que o BlurEffect
        // media na tela) vira raio*dpi/2 no espaço do bitmap.
        int gen = ++_blurGen;
        double k = dpi / 2.0;
        double ratio = src.PixelWidth / Math.Max(1.0, PageWidth + GlassPad * 2);
        int band = (int)Math.Ceiling(HeaderBand * ratio);
        BitmapSource bk, hd;
        double lum;
        try
        {
            // O desfoque sai da thread de UI (CPU pura, sem efeito do WPF). A faixa do cabeçalho repete a MESMA
            // foto recortada no topo, com desfoque muito mais forte: recortada, só a linha do título é processada.
            // A foto principal devolve também a luminância média: o vidro adapta o peso do tint ao fundo (9.2).
            (bk, hd, lum) = await Task.Run(() =>
            {
                var b = GlassBlur.BoxBlur(src, back * k, src.PixelHeight, sat, out double l);
                return (b, GlassBlur.BoxBlur(src, head * k, band, sat), l);
            });
        }
        catch (Exception e) { Log.Write(e); return; }
        if (gen != _blurGen || !CanCaptureGlass || key != GlassKey) return;            // chegou uma captura ou um ajuste mais novo
        _backdrop.Source = bk; _headerBlur.Source = hd;
        _glassKey = key;
        _glassStamp = stamp;
        _glassLum = BlendLuminance(_glassLum, lum);
        ApplyGlassTone();
        SyncGlassFrame();
        UpdateHeaderFrost();
    }
}
