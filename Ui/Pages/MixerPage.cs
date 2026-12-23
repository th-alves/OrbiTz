using System.Windows.Automation;

namespace TzIsland;

/// <summary>Medidor fininho de nível (pico do áudio) com queda suave, desenhado à mão.</summary>
sealed class PeakBar : FrameworkElement
{
    double _v;
    public PeakBar() { Height = 3; IsHitTestVisible = false; }
    /// <summary>Sobe na hora, desce devagar (como um VU).</summary>
    public void Push(double peak)
    {
        double t = Math.Clamp(peak, 0, 1), nv = t > _v ? t : Math.Max(t, _v - 0.06);
        if (Math.Abs(nv - _v) < 0.004) return;
        _v = nv; InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRoundedRectangle(K.Stroke, null, new Rect(0, 0, w, h), h / 2, h / 2);
        if (_v > 0.005) dc.DrawRoundedRectangle(K.AccentGradient, null, new Rect(0, 0, Math.Max(h, _v * w), h), h / 2, h / 2);
    }
}

/// <summary>Uma coluna do mixer: fader com o ícone real do app, porcentagem, nome e botão de mudo.</summary>
sealed class MixerColumn : Grid
{
    /// <summary>Passo da fileira: largura da coluna mais as margens.</summary>
    public const double Slot = 68;
    static readonly Brush MutedBack = AyaKit.Soft(K.Red);

    readonly VFader _fader;
    readonly TextBlock _pct = K.Num("", 12, K.Fg), _name = K.T("", 11.5, K.Fg);
    readonly Button _mute;
    string _muteState = "";
    public MixerApp App { get; private set; }

    public MixerColumn(MixerApp app)
    {
        App = app;
        Width = Slot - 4; Margin = new Thickness(2, 0, 2, 0);
        RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        for (int i = 0; i < 3; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _fader = new VFader(IconOf(app)) { HorizontalAlignment = HorizontalAlignment.Center };
        Children.Add(_fader);

        _pct.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(_pct.At(row: 1).M(0, 4, 0, 0));
        _name.HorizontalAlignment = HorizontalAlignment.Stretch;
        _name.TextAlignment = TextAlignment.Center;
        Children.Add(_name.At(row: 2));

        _mute = AyaKit.Circle("volume", "Silenciar", () => { Svc.Mixer.SetMuted(App, !App.Muted); Sync(); }, 26, iconSize: 13);
        _mute.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(_mute.At(row: 3).M(0, 4, 0, 0));

        _fader.Changed += v =>
        {
            bool raise = _fader.Dragging || v > App.Volume;
            Svc.Mixer.SetVolume(App, (float)v);
            if (App.Muted && v > 0 && raise) Svc.Mixer.SetMuted(App, false);
            Sync();
        };
        GotKeyboardFocus += (_, _) => BringIntoView();
        Sync();
    }

    static UIElement IconOf(MixerApp app)
    {
        if (app.Icon != null)
        {
            var img = new Image { Source = app.Icon, Width = 26, Height = 26, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        var ic = Ico.Make(app.IsSystem ? "bell" : "volume", 15, K.Fg, 1.8);
        ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = K.Card, Child = ic };
    }

    /// <summary>Troca o objeto do app (nova leitura das sessões) mantendo a coluna (sem piscar).</summary>
    public void Rebind(MixerApp app) { App = app; Sync(); }

    public void Sync()
    {
        _name.Text = App.Name;
        _name.ToolTip = App.Name;
        _name.Foreground = App.Active ? K.Fg : K.Dim;
        _fader.Value = App.Volume;
        _fader.Muted = App.Muted;
        AutomationProperties.SetName(_fader, "Volume de " + App.Name);
        _pct.Text = App.Muted ? "mudo" : $"{Math.Round(App.Volume * 100)}%";

        string state = App.Muted ? "volume-off" : App.Volume < 0.5 ? "volume-low" : "volume";
        if (state == _muteState) return;
        _muteState = state;
        _mute.Content = Ico.Make(state, 13, App.Muted ? K.Red : K.Fg, 1.8);
        _mute.Background = App.Muted ? MutedBack : K.CardStrong;
        _mute.ToolTip = App.Muted ? "Ativar som" : "Silenciar";
        AutomationProperties.SetName(_mute, (App.Muted ? "Ativar som de " : "Silenciar ") + App.Name);
    }

    public void Meter() => _fader.PushLevel(App.Muted ? 0 : Svc.Mixer.Peak(App));
}

/// <summary>
/// Mixer de volume: um fader por app que está usando o som (com o ícone real do programa), volume geral e
/// escolha da saída de áudio (fones, caixas, monitor). Atualiza só enquanto a página está aberta.
/// </summary>
public sealed class MixerPage : PollingPage
{
    static MixerService M => Svc.Mixer;

    readonly AyaHeader _header;
    readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Margin = new Thickness(3) };
    readonly ScrollViewer _sc;
    readonly Grid _area, _side;
    readonly Button _prev, _next;
    readonly Spring _scroll = new Spring(0).Tune(0.4, 1);
    readonly MotionLoop _scrollLoop;
    readonly StackPanel _devices = new();
    readonly Dictionary<string, MixerColumn> _cols = new();
    readonly TextBlock _count = K.T("", 11.5, K.Label), _devName = K.T("", 11.5, K.Label);
    readonly PillSlider _master = new PillSlider { Fill = K.AccentGradient, Height = 18, TrackHeight = 10 }.Named("Volume geral");
    readonly TextBlock _masterNum = K.Num("", 40, K.Fg);
    readonly PeakBar _masterPeak = new() { Height = 4, Margin = new Thickness(0, 4, 0, 0) };
    readonly Button _masterMute;
    readonly UIElement _noApps, _noDevice;
    string? _devSig;
    // 20 Hz lia o medidor COM de cada app 20 vezes por segundo; a 10 Hz a barra ainda parece contínua
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly DispatcherTimer _scan = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    int _scanTicks;

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _area, _side };

    public MixerPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(AyaKit.TitleLeft("sliders", "Mixer de volume"));
        title.Children.Add(_count.M(9, 0, 0, 0));
        _header = new AyaHeader("", title);
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        _header.SizeChanged += (_, e) => { if (e.WidthChanged) _header.ShowDate(e.NewSize.Width >= 480); };
        Root.Children.Add(_header);

        var body = K.Cols("*", "auto", "auto");

        // ---------- Faders por app
        _area = K.Cols("auto", "*", "auto");
        _sc = new ScrollViewer
        {
            Content = _strip, Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        _prev = AyaKit.Circle("chevron-left", "Apps anteriores", () => ScrollApps(-1), 24, iconSize: 12);
        _next = AyaKit.Circle("chevron-right", "Próximos apps", () => ScrollApps(1), 24, iconSize: 12);
        _prev.Visibility = _next.Visibility = Visibility.Collapsed;
        _area.Children.Add(_prev.Vc());
        _area.Children.Add(_sc.At(col: 1));
        _area.Children.Add(_next.At(col: 2).Vc());
        _noApps = AyaKit.EmptyState(Ico.Make("volume", 28, K.Dim, 1.4),
            "Nenhum app reproduzindo áudio", "Reproduza uma música ou um vídeo para ver o app aqui.");
        _noDevice = AyaKit.EmptyState(Ico.Make("volume-off", 28, K.Dim, 1.4),
            "Sem saída de áudio", "Conecte fones ou caixas de som.");
        _area.Children.Add(_noApps.At(colSpan: 3));
        _area.Children.Add(_noDevice.At(colSpan: 3));
        _scrollLoop = new MotionLoop(() => _sc.ScrollToHorizontalOffset(_scroll.Value));
        _scrollLoop.Add(_scroll);
        _sc.ScrollChanged += (_, _) => SyncArrows();
        _area.SizeChanged += (_, _) => FitArrows();
        // Sobre um fader a roda ajusta o volume (ele marca o evento); no resto da fileira, anda para o lado.
        _strip.MouseWheel += (_, e) =>
        {
            if (_sc.ScrollableWidth <= 0.5) return;
            e.Handled = true;
            ScrollBy(-Math.Sign(e.Delta) * MixerColumn.Slot);
        };
        body.Children.Add(_area);

        body.Children.Add(AyaKit.Divider().At(col: 1).M(12, 4, 12, 4));

        // ---------- Geral: volume do sistema + saída
        _side = K.Rows("auto", "auto", "auto", "auto", "auto", "*");
        _side.Width = 216;
        _side.Children.Add(FK.Header(Ico.Make("volume", 13, K.Faint, 1.8), "Geral"));
        var mrow = K.Cols("*", "auto");
        mrow.Children.Add(_masterNum);
        _masterMute = AyaKit.Circle("volume", "Silenciar tudo", () => { M.MasterMuted = !M.MasterMuted; SyncMaster(); }, 32, iconSize: 16);
        mrow.Children.Add(_masterMute.At(col: 1).Vc());
        _side.Children.Add(mrow.At(row: 1));
        _side.Children.Add(_devName.At(row: 2));
        var level = new StackPanel();
        level.Children.Add(_master);
        level.Children.Add(_masterPeak);
        _side.Children.Add(level.At(row: 3).M(0, 6, 0, 0));
        var outHead = FK.Header(Ico.Make("headphones", 13, K.Faint, 1.8), "Saída");
        _side.Children.Add(outHead.At(row: 4).M(0, 10, 0, 4));
        _side.Children.Add(K.Scroll(_devices).At(row: 5));
        _side.SizeChanged += (_, e) =>
        {
            if (!e.HeightChanged) return;
            bool small = e.NewSize.Height < 214;
            _masterNum.FontSize = small ? 28 : 40;
            level.Margin = new Thickness(0, small ? 2 : 6, 0, 0);
            outHead.Margin = new Thickness(0, small ? 4 : 10, 0, small ? 2 : 4);
        };
        body.Children.Add(_side.At(col: 2));
        body.SizeChanged += (_, e) => { if (e.WidthChanged) _side.Width = e.NewSize.Width < 520 ? 180 : 216; };
        Root.Children.Add(body.At(row: 1));

        _master.Changed += v => { M.MasterVolume = (float)v; if (M.MasterMuted && v > 0) M.MasterMuted = false; SyncMaster(); };
        _meter.Tick += (_, _) => Meter();
        _scan.Tick += (_, _) => Scan();
    }

    protected override void StartPolling()
    {
        _header.Start();
        Svc.Audio.VolumeChanged += SyncMaster;
        _scanTicks = 0;
        _meter.Start();
        if (M.Devices.Count == 0)
        {
            // Primeira abertura: o seletor precisa da lista de saídas já no primeiro quadro (~90 ms de COM).
            M.Refresh(devices: true);
            Rebuild(); SyncMaster(); BuildDevices();
            _scan.Start();
            return;
        }
        // Reabertura: mostra o estado em cache na hora e relê sessões/saídas no turno seguinte.
        // O clique na aba não espera a enumeração COM (~35 ms).
        Rebuild(); SyncMaster(); BuildDevices();
        View.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            if (!Polling) return;
            M.Refresh(devices: true);
            Rebuild(); SyncMaster(); BuildDevices();
            if (Polling) _scan.Start();
        }));
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Svc.Audio.VolumeChanged -= SyncMaster;
        _meter.Stop(); _scan.Stop();
        _scrollLoop.Stop();
        _scroll.Snap(_sc.HorizontalOffset);
    }

    void Scan()
    {
        bool devs = ++_scanTicks % 4 == 0;          // saídas: a cada ~6 s; apps: a cada 1,5 s
        string before = M.DeviceName;
        M.Refresh(devs);
        foreach (var a in M.Apps) M.Reread(a);
        Rebuild();
        if (devs || before != M.DeviceName) { BuildDevices(); SyncMaster(); }
    }

    void Meter()
    {
        foreach (var c in _cols.Values) c.Meter();
        _masterPeak.Push(M.MasterMuted ? 0 : M.MasterPeak);
    }

    /// <summary>Atualiza a fileira mantendo as colunas que já existem (o fader que você está arrastando não some).</summary>
    void Rebuild()
    {
        var apps = M.Apps;
        var keys = apps.Select(a => a.Key).ToHashSet();
        foreach (var k in _cols.Keys.Where(k => !keys.Contains(k)).ToList()) { _strip.Children.Remove(_cols[k]); _cols.Remove(k); }
        for (int i = 0; i < apps.Count; i++)
        {
            var a = apps[i];
            if (_cols.TryGetValue(a.Key, out var col)) col.Rebind(a);
            else { col = new MixerColumn(a); _cols[a.Key] = col; }
            int at = _strip.Children.IndexOf(col);
            if (at != i) { if (at >= 0) _strip.Children.RemoveAt(at); _strip.Children.Insert(Math.Min(i, _strip.Children.Count), col); }
        }
        int n = apps.Count(a => !a.IsSystem);
        _count.Text = !M.HasDevice || n == 0 ? "" : n == 1 ? "1 app" : $"{n} apps";
        _noDevice.Visibility = !M.HasDevice ? Visibility.Visible : Visibility.Collapsed;
        _noApps.Visibility = M.HasDevice && apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FitArrows();
    }

    void FitArrows()
    {
        double w = _area.ActualWidth;
        bool over = w > 0 && _strip.Children.Count * MixerColumn.Slot + 6 > w + 0.5;
        _prev.Visibility = _next.Visibility = over ? Visibility.Visible : Visibility.Collapsed;
        SyncArrows();
    }

    void SyncArrows()
    {
        _prev.IsEnabled = _sc.HorizontalOffset > 0.5;
        _next.IsEnabled = _sc.HorizontalOffset < _sc.ScrollableWidth - 0.5;
    }

    /// <summary>As setas andam uma "tela" de colunas inteiras.</summary>
    void ScrollApps(int dir) => ScrollBy(dir * Math.Max(1, Math.Floor(_sc.ViewportWidth / MixerColumn.Slot)) * MixerColumn.Slot);

    void ScrollBy(double delta)
    {
        if (_scroll.Settled) _scroll.Snap(_sc.HorizontalOffset);
        double to = Math.Clamp(_scroll.Target + delta, 0, _sc.ScrollableWidth);
        if (!MotionOn)
        {
            _scroll.Snap(to);
            _sc.ScrollToHorizontalOffset(to);
            return;
        }
        _scroll.To(to, 0, Tz.Springs.Settle);
        _scrollLoop.Kick();
    }

    void SyncMaster()
    {
        bool has = M.HasDevice, mute = M.MasterMuted;
        float v = M.MasterVolume;
        _master.Value = v;
        _master.IsEnabled = _masterMute.IsEnabled = has;
        _master.Opacity = !has || mute ? 0.35 : 1;
        _masterNum.Text = !has ? "—" : mute ? "Mudo" : $"{Math.Round(v * 100)}%";
        _devName.Text = has ? M.DeviceName : "Nenhuma saída de áudio";
        _devName.ToolTip = _devName.Text;
        _masterMute.Content = Ico.Make(mute ? "volume-off" : v < 0.5 ? "volume-low" : "volume", 16, mute ? K.Red : K.Fg, 1.8);
        _masterMute.ToolTip = mute ? "Ativar som" : "Silenciar tudo";
        AutomationProperties.SetName(_masterMute, mute ? "Ativar som" : "Silenciar tudo");
    }

    void BuildDevices()
    {
        // Reconstruir sem mudança tiraria o foco do teclado da linha a cada varredura.
        string sig = string.Join("|", M.Devices.Select(d => $"{d.Id};{d.IsDefault};{d.Name}"));
        if (sig == _devSig) return;
        _devSig = sig;
        bool hadFocus = _devices.IsKeyboardFocusWithin;
        _devices.Children.Clear();
        if (M.Devices.Count == 0) { _devices.Children.Add(K.T("Nenhuma saída encontrada", 11.5, K.Label)); return; }
        foreach (var d in M.Devices)
        {
            var dev = d;
            var g = K.Cols("*", "18");
            var name = K.T(d.Name, 11.5, d.IsDefault ? K.Fg : K.Dim, d.IsDefault);
            g.Children.Add(name.Vc());
            if (d.IsDefault) g.Children.Add(Ico.Make("check", 13, K.Green, 2.2).At(col: 1).Vc());
            var b = new Button
            {
                Style = K.Ghost, Content = g, Height = 28, Padding = new Thickness(10, 0, 8, 0), Tag = new CornerRadius(12),
                Margin = new Thickness(0, 0, 0, 4),
                // O acento fica no check e na borda do item ativo, nunca no fundo inteiro da linha.
                Background = d.IsDefault ? K.Raised : K.Clear, BorderBrush = d.IsDefault ? K.AccentGlow : K.Stroke,
                BorderThickness = new Thickness(1), Cursor = d.IsDefault ? Cursors.Arrow : Cursors.Hand, ToolTip = d.Name
            };
            // O template do botão centraliza o conteúdo: a grade precisa da largura da linha para o check ir à direita.
            b.SizeChanged += (_, e) => g.Width = Math.Max(0, e.NewSize.Width - 20);
            FK.Accessible(b, d.Name);
            AutomationProperties.SetItemStatus(b, d.IsDefault ? "selecionado" : "");
            b.Click += (_, _) =>
            {
                if (dev.IsDefault || !M.SetDefaultDevice(dev.Id)) return;
                M.Refresh(devices: true); Rebuild(); BuildDevices(); SyncMaster();
            };
            if (!d.IsDefault) Interaction.Press(b, 0.97);
            _devices.Children.Add(b);
            if (hadFocus && d.IsDefault) b.Focus();
        }
    }
}
