using System.Windows.Interop;

namespace TzOrbity;

/// <summary>
/// Janela do cometa de abertura (opção "Cometa ao abrir"): transparente, sem ativação, inteiramente transparente ao
/// mouse e logo abaixo da ilha na ordem Z. Cobre só o que a animação alcança (<see cref="CometIntro.Extent"/>), porque
/// janela em camadas custa pela área. O desenho é do <see cref="CometStage"/>, no relógio do <see cref="MotionHost"/>.
/// </summary>
sealed class CometIntroWindow : Window, IFrameSink
{
    readonly CometStage _scene;
    readonly IntPtr _island;
    readonly System.Drawing.Rectangle _px;   // retângulo da janela em pixels do sistema
    readonly bool _force;   // pré-visualização nas Configurações: toca mesmo com a opção desligada
    IntPtr _hwnd;
    double _t;
    bool _hit, _done;

    /// <summary>A batida (fim do voo): a ilha começa a aparecer.</summary>
    public event Action? Impact;
    /// <summary>Fim do brilho: a janela pode fechar.</summary>
    public event Action? Done;

    /// <param name="watcher">Desenha a bolinha de olhos que assiste ao voo (olhos da ilha ligados).</param>
    public CometIntroWindow(IntPtr island, double islandTopDip, CometShape shape, ScaleTransform islandScale, bool force = false,
        bool watcher = false)
    {
        _force = force;
        _island = island;
        if (!Native.GetWindowRect(island, out var rc)) throw new InvalidOperationException("janela da ilha sem retângulo");
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((rc.Left + rc.Right) / 2, (rc.Top + rc.Bottom) / 2));
        var area = screen.Bounds;
        double dpi = Native.ScaleFor(area) ?? 1;
        double w = Math.Max(1, area.Width / dpi), h = Math.Max(1, area.Height / dpi);
        // Ponto de batida: o centro da ilha, em DIPs do monitor.
        double cx = ((rc.Left + rc.Right) / 2.0 - area.Left) / dpi;
        double cy = Math.Max(0, (rc.Top - area.Top) / dpi + islandTopDip + shape.Height / 2);
        var intensity = Settings.Current.MotionIntensity;
        var (rx, ry) = CometIntro.Orbit(w, h, cx, cy, intensity);

        var (half, below) = CometIntro.Extent(rx, ry);
        _px = System.Drawing.Rectangle.Intersect(area, System.Drawing.Rectangle.FromLTRB(
            (int)Math.Floor(area.Left + (cx - half) * dpi), (int)Math.Floor(area.Top + (cy - Tz.Comet.Margin) * dpi),
            (int)Math.Ceiling(area.Left + (cx + half) * dpi), (int)Math.Ceiling(area.Top + (cy + below) * dpi)));
        if (_px.Width <= 0 || _px.Height <= 0) throw new InvalidOperationException("ilha fora do monitor");
        var center = new Point(cx - (_px.Left - area.Left) / dpi, cy - (_px.Top - area.Top) / dpi);

        _scene = new CometStage(_px.Width / dpi, _px.Height / dpi, center, rx, ry, shape, intensity, K.Accent.Color, watcher)
        {
            Island = islandScale
        };
        _scene.Render(0);   // primeiro quadro pronto (vazio) antes do Show: nada pisca no canto

        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
        IsHitTestVisible = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0; Top = 0; Width = _scene.Width; Height = _scene.Height; Content = _scene;
        ScreenCapture.Watch(this);
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }

    /// <summary>Chamar depois do Show: posiciona e entra no relógio.</summary>
    public void Play()
    {
        Snap();
        MotionHost.Attach(this);
    }

    // Logo abaixo da ilha, em pixels do sistema (imunes ao DPI do monitor de origem).
    void Snap()
    {
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, _island, _px.Left, _px.Top, _px.Width, _px.Height, Native.SWP_NOACTIVATE);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // O Windows reescala a janela ao trocar de monitor; o retângulo certo é o daqui, depois do tratamento do WPF.
        Dispatcher.InvokeAsync(() => { if (!_done && IsVisible) Snap(); }, System.Windows.Threading.DispatcherPriority.Render);
    }

    public bool Step(double dt)
    {
        if (_done) return false;
        if (!CometIntro.Enabled(Settings.Current, _force)) { Finish(); return false; }
        if (_t == 0) dt = Math.Min(dt, 1.0 / 60);   // a criação da janela não come o começo do voo
        _t += dt;
        // Por limiar, e antes do fim: um quadro longo não pula a batida.
        if (!_hit && _t >= _scene.Flight)
        {
            _hit = true;
            Impact?.Invoke();
            if (_done) return false;
            // Vai para o fim da fila, depois das molas da ilha: o contorno segue a escala do mesmo quadro.
            MotionHost.Detach(this);
            MotionHost.Attach(this);
        }
        if (_t >= _scene.Total) { Finish(); return false; }
        _scene.Render(_t);
        return true;
    }

    void Finish()
    {
        if (_done) return;
        _done = true;
        MotionHost.Detach(this);
        Done?.Invoke();
    }

    protected override void OnClosed(EventArgs e)
    {
        _done = true;           // cancelada no meio: sai do relógio junto
        MotionHost.Detach(this);
        base.OnClosed(e);
    }
}
