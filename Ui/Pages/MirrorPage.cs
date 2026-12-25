using System.Windows.Automation;

namespace TzOrbity;

/// <summary>
/// Camera Mirror: Quick private video check with low latency, hardware feed cycling
/// and automatic sensor liberation upon dismissal.
/// </summary>
public sealed class MirrorPage : PageBase
{
    // Cápsula escura sobre a imagem: o fundo do app a ~80%, para os ícones lerem em qualquer cena.
    static readonly Brush DockFill = MakeDockFill();

    static Brush MakeDockFill()
    {
        var b = new SolidColorBrush(Color.FromArgb(0xCC, K.BgColor.R, K.BgColor.G, K.BgColor.B));
        b.Freeze();
        return b;
    }

    static readonly Brush PowerFill = MakePowerFill();

    static Brush MakePowerFill()
    {
        var b = new SolidColorBrush(((SolidColorBrush)K.Red).Color with { A = 0x2E });
        b.Freeze();
        return b;
    }

    const double MaxStage = 344;        // teto da imagem: em 4:3 ela ainda usa a coluna inteira e a ilha fica com ~400 de altura
    bool _renderOnly;
    // A MOLDURA tem a proporção do quadro da câmera (ver Fit): preencher a célula do painel cortava a cena nas
    // laterais e ajustar pela imagem deixava faixa. Com a moldura na proporção certa, a imagem preenche sem sobra.
    readonly Image _view = new() { Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5) };
    readonly Grid _stage = new();                                   // área disponível para a moldura
    readonly Border _frame;
    double _ar = 16.0 / 9;                                          // proporção do quadro, até a câmera dizer a dela
    readonly AyaHeader _header = AyaKit.Header("camera", "Espelho");
    readonly TextBlock _status = K.T("Câmera desligada", 13, K.Fg, true), _cam = K.T("", 12, K.Fg, true), _err = K.T("", 11, K.Red);
    readonly StackPanel _off = new(), _offExtras = new();
    readonly Border _dock;
    readonly Button _start;
    bool _refocus;
    readonly ScrollViewer _side;
    readonly Button _prev, _next, _flip, _power, _full;
    readonly Dropdown _res = new("Resolução da câmera")
    {
        // Os formatos só existem com o dispositivo aberto: sem a câmera ligada a lista teria só "Automática".
        DisabledHint = "Ligue a câmera para ver as resoluções que ela oferece.",
        Margin = new Thickness(0, 4, 0, 0)
    };
    // Taxa de quadros separada da resolução: só aparece quando o formato atual oferece mais de 30 fps (ver SyncQuality).
    readonly Dropdown _fps = new("Taxa de quadros");
    readonly StackPanel _fpsBox = new();
    List<(string Id, string Name)> _cams = new();
    Window? _fullscreen;
    int _idx, _generation;
    bool _active, _busy, _fmtBusy;

    public MirrorPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        Root.Children.Add(_header);

        AutomationProperties.SetName(_view, "Imagem da câmera");
        AutomationProperties.SetName(_stage, "Prévia da câmera");
        AutomationProperties.SetName(_cam, "Câmera selecionada");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _view.Cursor = Cursors.Hand; _view.ToolTip = "Clique para ver em tela cheia (Esc fecha)";
        // Tela cheia com um clique: a prévia minúscula não serve para conferir enquadramento.
        _view.MouseLeftButtonDown += (_, e) => { e.Handled = true; OpenFullscreen(); };

        var icon = Ico.Make("camera", 26, K.Faint, 1.6);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        _status.TextAlignment = TextAlignment.Center; _status.TextWrapping = TextWrapping.Wrap;
        var start = _start = FK.PillButton("Ligar câmera", null, () => _ = ToggleAsync(), 30, 15);
        start.HorizontalAlignment = HorizontalAlignment.Center;
        var priv = K.T("A câmera desliga ao sair. Nada é gravado.", 11.5, K.Dim);
        priv.TextWrapping = TextWrapping.Wrap; priv.TextAlignment = TextAlignment.Center;
        _offExtras.Children.Add(start.M(0, 8, 0, 0));
        _offExtras.Children.Add(priv.M(0, 8, 0, 0));
        _off.VerticalAlignment = VerticalAlignment.Center;
        _off.Children.Add(icon);
        _off.Children.Add(_status.M(0, 6, 0, 0));
        _off.Children.Add(_offExtras);

        _prev = AyaKit.Circle("chevron-left", "Câmera anterior", () => Cycle(-1), 30, Brushes.Transparent);
        _next = AyaKit.Circle("chevron-right", "Próxima câmera", () => Cycle(1), 30, Brushes.Transparent);
        _flip = AyaKit.Circle("flip", "Espelhar imagem",
            () => { Settings.Current.MirrorFlip = !Settings.Current.MirrorFlip; Settings.Apply(); ApplyFlip(); }, 30, Brushes.Transparent);
        // Do mesmo tamanho dos vizinhos: a cor já diz que é o que encerra.
        _power = AyaKit.Circle("camera-off", "Desligar câmera", () => _ = ToggleAsync(), 30, PowerFill, K.Red);
        _full = AyaKit.Circle("maximize", "Tela cheia", OpenFullscreen, 30, Brushes.Transparent);
        _full.IsEnabled = false;
        _prev.Visibility = _next.Visibility = Visibility.Collapsed;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in new[] { _prev, _flip, _full, _power, _next })
        {
            b.Margin = new Thickness(3, 0, 3, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(b);
        }
        _dock = new Border
        {
            Background = DockFill, BorderBrush = K.Stroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(K.Radius), Padding = new Thickness(4, 3, 4, 3), Child = buttons,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 6)
        };
        ApplyFlip();

        var inner = K.RoundClip(new Grid { Children = { _view, _off, _dock } }, 19);
        _frame = new Border
        {
            CornerRadius = new CornerRadius(20), Background = K.Surface, BorderBrush = K.CardStroke,
            BorderThickness = new Thickness(1), Child = inner,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
        };
        _stage.Children.Add(_frame);
        _stage.Margin = new Thickness(0, 0, K.Gap, 0);
        _stage.SizeChanged += (_, _) => { Fit(); AskHeight(); };
        var g = K.Cols("*", "auto");
        g.Children.Add(_stage);

        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        s.Children.Add(K.Cap("Câmera"));
        _cam.TextWrapping = TextWrapping.Wrap; _cam.MaxHeight = 34;
        s.Children.Add(_cam.M(0, 2, 0, 0));
        s.Children.Add(K.Cap("Resolução").M(0, 12, 0, 0));
        FK.SetOwnsArrows(_res, true); FK.SetOwnsArrows(_fps, true);
        _res.Picked += i => _ = PickResolutionAsync(i);
        s.Children.Add(_res);
        _fpsBox.Visibility = Visibility.Collapsed;
        _fpsBox.Children.Add(K.Cap("Taxa de quadros").M(0, 8, 0, 4));
        _fps.Picked += i => _ = PickFpsAsync(i);
        _fpsBox.Children.Add(_fps);
        s.Children.Add(_fpsBox);
        _err.TextWrapping = TextWrapping.Wrap; s.Children.Add(_err.M(0, 8, 0, 0));
        _side = K.Scroll(s);
        _side.Width = 168;
        g.Children.Add(_side.At(col: 1));
        Root.Children.Add(g.At(row: 1));

        Root.SizeChanged += (_, e) =>
        {
            _side.Width = e.NewSize.Width < 560 ? 144 : 168;
            _header.ShowDate(e.NewSize.Width >= 460);
        };
    }

    public override bool KeepOpen => Svc.Camera.Requested;

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _stage, _side };

    public override async void Shown()
    {
        if (_active) return;
        _active = true;
        _header.Start();
        int generation = ++_generation;
        _renderOnly = (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is { RenderOnly: true };
        if (_renderOnly)
        {
            SyncCam(); OnState();
            return;
        }
        Svc.Camera.FrameUpdated += OnFrame; Svc.Camera.StateChanged += OnState;
        _cams.Clear(); _idx = 0;
        _cam.ToolTip = null;
        _cam.Text = "Consultando câmeras…";
        _prev.Visibility = _next.Visibility = Visibility.Collapsed;
        OnState();
        var cameras = await Svc.Camera.ListAsync();
        if (!Current(generation)) return;
        _cams = cameras;
        _idx = Math.Max(0, _cams.FindIndex(c => c.Id == Settings.Current.LastCameraId));
        SyncCam(); OnState();
    }

    public override async void Hidden()
    {
        DisconnectView();
        if (_renderOnly) return;
        await Svc.Camera.StopAsync();
    }

    void DisconnectView()
    {
        _active = false;
        ++_generation;
        _busy = _fmtBusy = false;
        _header.Stop();
        Svc.Camera.FrameUpdated -= OnFrame; Svc.Camera.StateChanged -= OnState;
        _res.Close(); _fps.Close();   // popup é uma janela separada: sair da página com ele aberto o deixaria solto na tela
        _view.Source = null;
    }

    bool Current(int generation) => _active && _generation == generation && Settings.Current.IsOn("mirror");

    // Desativar o módulo/encerrar o app também fecha a janela de tela cheia.
    // O serviço é parado por quem desativou o módulo ou pelo Svc no encerramento.
    internal void DisconnectAndCloseFullscreen()
    {
        DisconnectView();
        _fullscreen?.Close();
    }

    /// <summary>
    /// PC bloqueado ou suspenso: ninguém está se vendo. Desliga também o que ainda está ligando, e não religa sozinha.
    /// </summary>
    internal void Sleep()
    {
        _fullscreen?.Close();
        if (_renderOnly || !Svc.Camera.Requested) return;
        _err.Text = "";
        _ = Svc.Camera.StopAsync();
    }

    void OnFrame()
    {
        if (!_active || _busy || _fmtBusy) return;
        _view.Source = Svc.Camera.Frame;
        if (Svc.Camera.Frame is { PixelHeight: > 0 } f)
        {
            double ar = MediaFit.Aspect(f.PixelWidth, f.PixelHeight);
            if (Math.Abs(ar - _ar) > 0.01) { _ar = ar; Fit(); AskHeight(); }
        }
    }

    void ApplyFlip()
    {
        bool flip = Settings.Current.MirrorFlip;
        _view.RenderTransform = new ScaleTransform(flip ? -1 : 1, 1);
        _flip.Background = flip ? K.AccentSoft : K.Clear;
        AutomationProperties.SetItemStatus(_flip, flip ? "ligado" : "desligado");
    }

    bool _live;        // há imagem na moldura (câmera ligada e pronta)

    /// <summary>Maior retângulo com a proporção do quadro que cabe na área do painel: sem corte e sem faixa.</summary>
    void Fit()
    {
        // Sem imagem não há proporção a respeitar: o painel usa a coluna inteira.
        if (!_live) { _frame.Width = _frame.Height = double.NaN; return; }
        var (w, h) = MediaFit.FrameIn(_stage.ActualWidth, _stage.ActualHeight, _ar);
        if (w <= 1 || h <= 1) return;
        _frame.Width = w; _frame.Height = h;      // sem arredondar: a proporção fica exata e a imagem não sofre nem 1 px de corte
    }

    internal Size FrameSize => new(_frame.ActualWidth, _frame.ActualHeight);
    internal Size StageSize => new(_stage.ActualWidth, _stage.ActualHeight);

    /// <summary>
    /// Com a câmera ligada a ilha cresce para baixo até a imagem usar a largura toda da coluna; desligada, volta à altura
    /// das outras seções.
    /// </summary>
    void AskHeight()
    {
        // Fora da medida que está em curso: mudar a ilha daqui refaria o layout por dentro dele mesmo.
        if (_asking) return;
        _asking = true;
        View.Dispatcher.InvokeAsync(() => { _asking = false; ApplyHeight(); }, DispatcherPriority.Loaded);
    }
    bool _asking;

    void ApplyHeight()
    {
        if (!_active || !(_stage.ActualWidth > 1) || (Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance) is not { } island) return;
        island.RequestHeight("mirror", Svc.Camera.Requested ? Math.Min(MaxStage, _stage.ActualWidth / _ar) - _stage.ActualHeight : null);
    }

    /// <summary>Resoluções distintas que o dispositivo informa, na ordem em que ele as devolve (da maior para a menor).</summary>
    static List<(uint W, uint H)> Resolutions(IReadOnlyList<CameraService.CameraFormat> formats)
    {
        var seen = new List<(uint W, uint H)>();
        foreach (var f in formats)
            if (!seen.Contains((f.Width, f.Height))) seen.Add((f.Width, f.Height));
        return seen;
    }

    /// <summary>Taxas que uma resolução oferece, da maior para a menor (pode haver uma só).</summary>
    static List<double> Rates(IReadOnlyList<CameraService.CameraFormat> formats, uint w, uint h) => formats
        .Where(f => f.Width == w && f.Height == h).Select(f => f.Fps).Distinct().OrderByDescending(r => r).ToList();

    static string RateLabel(double fps) => fps > 0 ? $"{fps:0} fps" : "Automática";

    /// <summary>
    /// Resoluções e taxas vêm do que o próprio dispositivo informa — "Automática" primeiro, que deixa o Windows
    /// escolher. O seletor de FPS só aparece quando a resolução atual oferece mais de 30 fps: abaixo disso não há
    /// o que aumentar, e com a resolução automática quem escolhe a taxa é o Windows.
    /// </summary>
    void SyncQuality()
    {
        bool on = Svc.Camera.Requested && Svc.Camera.IsOn && !_busy && !_fmtBusy;
        var formats = Svc.Camera.Formats;
        var res = Resolutions(formats);
        var items = new List<string>(res.Count + 1) { "Automática" };
        items.AddRange(res.Select(r => $"{r.W}×{r.H}"));
        int at = 0;
        if (Svc.Camera.Format is { } cur)
        {
            int i = items.IndexOf($"{cur.Width}×{cur.Height}");
            if (i > 0) at = i;
        }
        _res.SetItems(items, at, on);

        var rates = Svc.Camera.Format is { } f2 ? Rates(formats, f2.Width, f2.Height) : new List<double>();
        bool show = on && rates.Count > 1 && rates[0] > 30;
        _fpsBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) { _fps.Close(); return; }   // popup é janela própria: esconder o campo não o fecha sozinho
        double curFps = Svc.Camera.Format?.Fps ?? 0;
        int fat = Math.Max(0, rates.FindIndex(r => Math.Abs(r - curFps) < 0.51));
        _fps.SetItems(rates.Select(RateLabel).ToList(), fat, true);
    }

    /// <summary>Resolução escolhida (índice 0 = automático). Mantém a taxa atual quando ela existe ali.</summary>
    async Task PickResolutionAsync(int i)
    {
        if (!_active || _busy || _fmtBusy || !Svc.Camera.IsOn) return;
        var formats = Svc.Camera.Formats;
        var res = Resolutions(formats);
        if (i < 0 || i > res.Count) return;
        if (i == 0) { await ApplyFormatAsync(null); return; }
        var (w, h) = res[i - 1];
        var rates = Rates(formats, w, h);
        if (rates.Count == 0) return;
        double cur = Svc.Camera.Format?.Fps ?? 0;
        // Preferir a taxa atual evita subir o FPS (e o consumo) sem o usuário pedir; sem ela, a maior até 30 fps.
        double fps = rates.Any(r => Math.Abs(r - cur) < 0.51) ? cur : rates.Where(r => r <= 30).DefaultIfEmpty(rates[0]).First();
        await ApplyFormatAsync(formats.First(f => f.Width == w && f.Height == h && Math.Abs(f.Fps - fps) < 0.51));
    }

    /// <summary>Taxa escolhida para a resolução atual.</summary>
    async Task PickFpsAsync(int i)
    {
        if (!_active || _busy || _fmtBusy || !Svc.Camera.IsOn) return;
        if (Svc.Camera.Format is not { } cur) return;
        var formats = Svc.Camera.Formats;
        var rates = Rates(formats, cur.Width, cur.Height);
        if (i < 0 || i >= rates.Count) return;
        await ApplyFormatAsync(formats.First(f =>
            f.Width == cur.Width && f.Height == cur.Height && Math.Abs(f.Fps - rates[i]) < 0.51));
    }

    /// <summary>Reabre a câmera no formato pedido (null = automático) e reflete o resultado nos dois seletores.</summary>
    async Task ApplyFormatAsync(CameraService.CameraFormat? want)
    {
        if (!Current(_generation) || _busy || _fmtBusy || !Svc.Camera.IsOn || !Svc.Camera.Requested) return;
        if (want == Svc.Camera.Format) { _err.Text = ""; SyncQuality(); return; }
        int generation = _generation;
        _fmtBusy = true;
        try
        {
            _err.Text = "";
            _status.Text = "Trocando formato…";
            SyncQuality();
            var err = await Svc.Camera.SetFormatAsync(want);
            if (Current(generation) && err != null) _err.Text = err;
        }
        finally
        {
            if (Current(generation)) { _fmtBusy = false; OnState(); }
        }
    }

    void OpenFullscreen()
    {
        if (!Current(_generation) || !Svc.Camera.Requested || !Svc.Camera.IsOn || _fullscreen != null) return;
        var img = new Image { Source = Svc.Camera.Frame, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5) };
        void Update()
        {
            img.Source = null;   // WriteableBitmap é o mesmo objeto: força o repaint
            if (Svc.Camera.Requested && Svc.Camera.IsOn && !_busy && !_fmtBusy) img.Source = Svc.Camera.Frame;
            img.RenderTransform = new ScaleTransform(Settings.Current.MirrorFlip ? -1 : 1, 1);
        }
        Update();
        var w = new Window
        {
            WindowStyle = WindowStyle.None, WindowState = WindowState.Maximized, ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Black, Content = img, Topmost = true, ShowInTaskbar = false
        };
        ScreenCapture.Watch(w);
        _fullscreen = w;
        Svc.Camera.FrameUpdated += Update;
        Svc.Camera.StateChanged += Update;
        w.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.Closed += (_, _) => { Svc.Camera.FrameUpdated -= Update; Svc.Camera.StateChanged -= Update; _fullscreen = null; };
        w.Show(); w.Activate();
        AutomationProperties.SetName(w, "Espelho em tela cheia");
    }

    void OnState()
    {
        if (!_active) return;
        bool requested = Svc.Camera.Requested;
        bool on = Svc.Camera.IsOn;
        bool ready = requested && on && !_busy && !_fmtBusy;
        _full.IsEnabled = ready;
        // Ligar e desligar trocam de botão: o foco do teclado passa de um para o outro.
        _refocus |= _start.IsKeyboardFocused || _power.IsKeyboardFocused;
        SyncDock();
        AskHeight();
        SyncQuality();
        _status.Text = requested ? (_fmtBusy ? "Trocando formato…" : "Iniciando feed…")
            : on ? "Encerrando câmera…" : "Câmera desligada";
        _off.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        if (_live != ready) { _live = ready; Fit(); }
        _offExtras.Visibility = !requested && !on ? Visibility.Visible : Visibility.Collapsed;
        var heir = requested ? _power : _start;
        if (_refocus && heir.IsVisible)
        {
            _refocus = false;
            if (System.Windows.Input.Keyboard.FocusedElement is null or Window) heir.Focus();
        }
        if (ready) OnFrame();
        else _view.Source = null;
        IslandWindow.Instance?.RefreshMini();
    }

    void SyncCam()
    {
        _cam.Text = _cams.Count == 0 ? "Sem câmera" : _cams[_idx].Name;
        _cam.ToolTip = _cams.Count == 0 ? null : _cam.Text;
        SyncDock();
        SyncQuality();
    }

    /// <summary>Desligada, "Ligar câmera" já está no meio do palco: a barra só fica para escolher entre câmeras.</summary>
    void SyncDock()
    {
        bool on = Svc.Camera.Requested, many = _cams.Count > 1;
        _prev.Visibility = _next.Visibility = many ? Visibility.Visible : Visibility.Collapsed;
        _flip.Visibility = _power.Visibility = _full.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _dock.Visibility = on || many ? Visibility.Visible : Visibility.Collapsed;
        _off.Margin = new Thickness(12, 0, 12, on || many ? 52 : 0);
    }

    async void Cycle(int d)
    {
        if (!Current(_generation) || _busy || _fmtBusy || _cams.Count < 2) return;
        _idx = (_idx + d + _cams.Count) % _cams.Count;
        SyncCam();
        if (Svc.Camera.Requested) await StartSelectedAsync();
    }

    async Task ToggleAsync()
    {
        int generation = _generation;
        if (!Current(generation)) return;
        if (Svc.Camera.Requested)
        {
            _fullscreen?.Close();
            _err.Text = "";
            await Svc.Camera.StopAsync();
            if (Current(generation)) OnState();
            return;
        }
        if (_busy || _fmtBusy) return;
        await StartSelectedAsync();
    }

    async Task StartSelectedAsync()
    {
        int generation = _generation;
        if (!Current(generation) || _busy || _fmtBusy) return;
        _busy = true;
        try
        {
            _err.Text = "";
            if (_cams.Count == 0) { _err.Text = "Nenhuma câmera detectada."; return; }
            string id = _cams[_idx].Id;
            Settings.Current.LastCameraId = id; Settings.Apply();
            if (!Current(generation)) return;
            _status.Text = "Iniciando feed…";
            SyncQuality();
            var err = await Svc.Camera.StartAsync(id);
            if (Current(generation) && err != null) _err.Text = err;
        }
        finally { if (Current(generation)) { _busy = false; OnState(); } }
    }
}
