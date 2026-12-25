using System.Windows.Automation;

namespace TzOrbity;

/// <summary>A mini ilha do download (<see cref="DownloadMini"/>): quando aparece, onde fica e o que diz.</summary>
public sealed partial class IslandWindow
{
    DownloadMini? _dlMini;
    bool _dlOn;

    /// <summary>Altura da mini ilha e a distância dela até a lateral da pílula. No Clássico, os ombros da ilha ficam nesse vão.</summary>
    internal static (double Size, double Gap) MiniFit(double height, bool floating) =>
        (Math.Clamp(height - (floating ? 0 : 4), 24, 44), floating ? 8 : HitRegion.Ear(height) + 4);

    void UpdateDownload(bool on)
    {
        _dlOn = on;
        SyncDownload();
        if (!on || _dlMini is not { } mini) return;
        var dm = Svc.Downloads;
        mini.Dot.Dress(MiniFill(), _outline.Stroke);      // a cor da ilha muda com a música e com o que está atrás dela
        Tell(mini.Dot, S.Animate);
        string tip = dm.JustFinished ? "Download concluído"
            : (dm.Count > 1 ? $"{dm.Count} downloads" : dm.FirstName) + (dm.TotalSpeed > 1024 ? "\n" + DownloadMonitor.FormatSpeed(dm.TotalSpeed) : "") + "\nClique para abrir a pasta";
        if (!Equals(mini.Dot.ToolTip, tip)) mini.Dot.ToolTip = tip;
        AutomationProperties.SetName(mini.Dot, dm.JustFinished ? "Download concluído" : dm.Progress is { } p ? $"Download em {p:P0}, {DownloadMonitor.FormatBytes(dm.TotalBytes)} de {DownloadMonitor.FormatBytes(dm.Expected ?? 0)}" : "Download em andamento");
    }

    static void Tell(DownloadDot dot, bool animate)
    {
        var dm = Svc.Downloads;
        dot.Set(dm.Progress, dm.TotalBytes, dm.Expected ?? 0, dm.JustFinished, animate, !S.Animate || Eco.Active || Game.QuietAnimations);
    }

    /// <summary>
    /// Só existe ao lado da pílula parada: com a ilha aberta, em aviso, arrastada ou escondida, sai de cena e volta
    /// depois. Enquanto a pílula muda de largura, ela acompanha.
    /// </summary>
    void SyncDownload()
    {
        if (RenderOnly || _closed) return;
        bool place = IsVisible && _st == St.Collapsed && !_moving && !_hopping && !_bonding && !_gluing && _h.Settled && _r.Settled;
        if (_dlMini is not { IsVisible: true } && !(_dlOn && place)) return;
        if (!place)
        {
            // A ilha cresce por cima dela: volta para dentro sem sair do lugar.
            if (S.Animate && _st != St.Collapsed && IsVisible && !_moving && !_hopping && !_bonding && !_gluing) _dlMini!.Dot.Exit(true);
            else DropDownload();
            return;
        }
        bool fresh = _dlMini is not { IsVisible: true };
        if (_dlMini == null)
        {
            _dlMini = new DownloadMini();
            _dlMini.Dot.Gone += () => { if (!_dlOn || _st != St.Collapsed) DropDownload(true); };
            _dlMini.Dot.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenDownloads(); };
        }
        var dot = _dlMini.Dot;
        if (fresh) dot.Dress(MiniFill(), _outline.Stroke);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, ear = HitRegion.Ear(Math.Max(1, _h.Value)) * (Floating ? 0 : 1);
        var (size, rest) = MiniFit(S.CollapsedHeight, Floating);
        var room = DownloadDot.Room(size, rest);
        var body = BodyOnScreen().Body;
        var screen = System.Windows.Forms.Screen.FromHandle(_hwnd).Bounds;
        if (fresh) { dot.Fit(size, rest, false); Tell(dot, false); }
        double wall = body.Right - ear * dpi, need = (rest + dot.Wide + 4) * dpi;
        bool left = wall + need > screen.Right && body.Left + ear * dpi - need >= screen.Left;
        double x = left ? body.Left + ear * dpi - (room.Width - size / 2) * dpi : wall - size / 2 * dpi;
        double y = body.Top + ((S.CollapsedHeight - room.Height) / 2 + (Floating ? 0 : 1)) * dpi;
        dot.Fit(size, rest, left);
        if (fresh)
        {
            dot.Enter(S.Animate);
        }
        _dlMini.Put(_hwnd, x, y, room, dpi);
        if (!_dlOn) dot.Exit(S.Animate);
        else if (dot.Leaving) dot.Enter(S.Animate);      // outro download começou enquanto ela voltava
    }

    /// <summary>Prévias: o corpo da pílula dentro da janela e a cor da mini ilha.</summary>
    internal (Rect Body, Brush Fill, Brush Rim) ShotPill()
    {
        SetState(St.Collapsed, true); RefreshMini(); UpdateLayout();
        var (w, h) = IslandDip();
        return (new Rect(BodyLeft(w), BodyTop, w, h), MiniFill(), _outline.Stroke);
    }
    internal void ShotOpen(bool open) => SetState(open ? St.Expanded : St.Collapsed);
    internal DownloadDot? LiveDot => _dlMini is { IsVisible: true } mini ? mini.Dot : null;

    void DropDownload(bool forget = false)
    {
        if (_dlMini == null) return;
        _dlMini.Dot.Halt();
        if (forget || !_dlOn) _dlMini.Dot.Forget();
        if (_dlMini.IsVisible) _dlMini.Hide();
    }

    /// <summary>
    /// A cor da ilha no lado em que a mini ilha nasce, em média: o vidro é uma foto do que está atrás da ilha, com grão, e um pedaço
    /// dela não serviria aqui.
    /// </summary>
    Brush MiniFill()
    {
        try
        {
            var (w, h) = IslandDip();
            int pw = (int)Math.Round(_layW), ph = (int)Math.Round(h);
            if (pw < 8 || ph < 8) return K.Bg;
            var image = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            image.Render(_shell);
            int wide = Math.Clamp((int)(w * .2), 1, pw), high = Math.Max(1, ph / 3), stride = wide * 4;
            var px = new byte[stride * high];
            image.CopyPixels(new Int32Rect(Math.Clamp((int)((pw + w) / 2 - h * .6) - wide, 0, pw - wide), (ph - high) / 2, wide, high), px, stride, 0);
            long r = 0, g = 0, b = 0;
            for (int at = 0; at < px.Length; at += 4) { b += px[at]; g += px[at + 1]; r += px[at + 2]; }      // já vem sobre preto, como na janela
            int n = wide * high;
            var fill = new SolidColorBrush(Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n)));
            fill.Freeze();
            return fill;
        }
        catch (Exception e) { Log.Write(e); return K.Bg; }
    }

    static void OpenDownloads()
    {
        try { if (Directory.Exists(S.DownloadsPath)) Process.Start(new ProcessStartInfo(Native.Explorer) { ArgumentList = { S.DownloadsPath } })?.Dispose(); }
        catch (Exception e) { Log.Write(e); }
    }
}
