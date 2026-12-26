using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Uma coluna do mixer: a cápsula do volume, com o ícone real do app na base (clicar silencia), e o nome embaixo.</summary>
sealed class MixerColumn : Grid
{
    /// <summary>Passo da fileira (cápsula mais respiro): encolhe até o mínimo antes de a fileira precisar andar.</summary>
    public const double Widest = 94, Tightest = 54;
    static readonly Brush Seat = K.Hex("#E60C0D0F");

    readonly LevelPill _fader;
    readonly TextBlock _name = K.T("", 11, K.Fg);
    readonly Button _mute;
    readonly FrameworkElement _face;
    readonly Border _off;
    public MixerApp App { get; private set; }

    public MixerColumn(MixerApp app)
    {
        App = app;
        RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _face = IconOf(app);
        var mark = Ico.Make("volume-off", 10, K.White, 2.2);
        mark.HorizontalAlignment = HorizontalAlignment.Center; mark.VerticalAlignment = VerticalAlignment.Center;
        _off = new Border
        {
            Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Background = K.Red, Child = mark, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false
        };
        var stack = new Grid { Width = 34, Height = 34 };
        stack.Children.Add(_face);
        stack.Children.Add(_off);
        _mute = new Button
        {
            Style = K.Ghost, Width = 36, Height = 36, Padding = new Thickness(0), Tag = new CornerRadius(18),
            Background = Seat, Content = stack, Cursor = Cursors.Hand
        };
        FK.Focusable(_mute, null);
        Interaction.Press(_mute);
        _mute.Click += (_, _) => { Svc.Mixer.SetMuted(App, !App.Muted); Sync(); };

        _fader = new LevelPill(_mute, upright: true) { HorizontalAlignment = HorizontalAlignment.Center };
        Children.Add(_fader);
        _name.TextAlignment = TextAlignment.Center;
        Children.Add(_name.At(row: 1).M(1, 5, 1, 0));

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

    static FrameworkElement IconOf(MixerApp app)
    {
        FrameworkElement face;
        if (app.Icon != null)
        {
            face = new Image { Source = app.Icon, Width = 24, Height = 24, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        }
        else face = Ico.Make(app.IsSystem ? "bell" : "volume", 16, K.Fg, 1.8);
        face.HorizontalAlignment = HorizontalAlignment.Center; face.VerticalAlignment = VerticalAlignment.Center;
        return face;
    }

    /// <summary>Troca o objeto do app (nova leitura das sessões) mantendo a coluna (sem piscar).</summary>
    public void Rebind(MixerApp app) { App = app; Sync(); }

    public void Sync()
    {
        _name.Text = App.IsSystem ? "Sistema" : App.Name;
        _name.ToolTip = App.Name;
        _name.Foreground = App.Active && !App.Muted ? K.Fg : K.Label;
        _fader.Value = App.Volume;
        _fader.Muted = App.Muted;
        _fader.Quiet = !App.Active;
        AutomationProperties.SetName(_fader, "Volume de " + App.Name);
        _face.Opacity = App.Muted ? .45 : 1;
        _off.Visibility = App.Muted ? Visibility.Visible : Visibility.Collapsed;
        string act = (App.Muted ? "Ativar som de " : "Silenciar ") + App.Name;
        if (_mute.ToolTip as string == act) return;
        _mute.ToolTip = act;
        AutomationProperties.SetName(_mute, act);
    }

    public void Meter() => _fader.PushLevel(App.Muted ? 0 : Svc.Mixer.Peak(App));
}

/// <summary>
/// Mixer de volume: um fader por app que está usando o som (com o ícone real do programa), volume geral num
/// dial e as saídas de áudio (fones, caixas, monitor) em botões redondos. Atualiza só enquanto a página está aberta.
/// </summary>
public sealed class MixerPage : PollingPage
{
    const double SideWidth = 208, DialMax = 168;
    static MixerService M => Svc.Mixer;

    readonly AyaHeader _header;
    readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Margin = new Thickness(3) };
    readonly ScrollViewer _sc;
    readonly Grid _area, _side;
    readonly Button _prev, _next;
    readonly Spring _scroll = new Spring(0).Tune(0.4, 1);
    readonly MotionLoop _scrollLoop;
    readonly StackPanel _devices = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<string, MixerColumn> _cols = new();
    readonly TextBlock _count = K.T("", 11.5, K.Label), _devName = K.T("", 11.5, K.Dim);
    readonly LevelDial _master = new LevelDial().Named("Volume geral");
    readonly Button _masterMute;
    readonly ScrollViewer _outs;
    readonly UIElement _noApps, _noDevice;
    double _slot = MixerColumn.Widest;
    readonly Dictionary<string, Button> _outBtns = new();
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
            ScrollBy(-Math.Sign(e.Delta) * _slot);
        };
        body.Children.Add(_area);

        body.Children.Add(AyaKit.Divider().At(col: 1).M(12, 4, 12, 4));

        // ---------- Geral: o dial do volume, a saída atual e as outras saídas ao lado
        _side = K.Cols("*", "auto");
        // O nome fica colado no dial: numa ilha alta a sobra vai para cima e para baixo do conjunto.
        _side.RowDefinitions.Add(new RowDefinition { Height = K.GL("0.001*") });
        _side.RowDefinitions.Add(new RowDefinition { Height = K.GL("1*"), MaxHeight = DialMax });
        _side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _side.RowDefinitions.Add(new RowDefinition { Height = K.GL("0.001*") });
        _side.Width = SideWidth;
        _masterMute = AyaKit.Circle("volume", "Silenciar tudo", () => { M.MasterMuted = !M.MasterMuted; SyncMaster(); }, 30, iconSize: 15);
        _masterMute.HorizontalAlignment = HorizontalAlignment.Center;
        _masterMute.VerticalAlignment = VerticalAlignment.Bottom;
        var dial = new Grid();
        dial.Children.Add(_master);
        dial.Children.Add(_masterMute);
        // O botão mora na abertura do arco, também quando o dial é menor que o espaço dele.
        dial.SizeChanged += (_, e) => _masterMute.Margin = new Thickness(0, 0, 0, Math.Max(0, (e.NewSize.Height - e.NewSize.Width) / 2));
        _side.Children.Add(dial.At(row: 1));
        _devName.TextAlignment = TextAlignment.Center;
        _side.Children.Add(_devName.At(row: 2).M(0, 6, 0, 0));
        _outs = K.Scroll(_devices);
        _outs.VerticalAlignment = VerticalAlignment.Center;
        _side.Children.Add(_outs.At(1, 1, rowSpan: 2).M(12, 0, 0, 0));
        body.Children.Add(_side.At(col: 2));
        body.SizeChanged += (_, e) => { if (e.WidthChanged) _side.Width = e.NewSize.Width < 520 ? 176 : SideWidth; };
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
        // A página aparece na hora, com o que já se sabe; a leitura do som chega logo depois, sem segurar a troca de aba.
        // Na primeira vez ainda não se sabe nada: nem faders, nem o aviso de "sem som".
        if (M.Known) { Rebuild(); SyncMaster(); BuildDevices(); }
        else { _noApps.Visibility = _noDevice.Visibility = Visibility.Collapsed; _side.Visibility = Visibility.Hidden; }
        M.ReadAside(() =>
        {
            if (!Polling) return;
            M.Refresh(devices: false);
            Rebuild(); SyncMaster(); BuildDevices();
            _side.Visibility = Visibility.Visible;
            _scan.Start();
        });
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
        string before = M.DeviceName;
        M.Refresh(devices: false);
        foreach (var a in M.Apps) M.Reread(a);
        Rebuild();
        // Saídas: a cada ~6 s, ou já, se a padrão mudou; apps: a cada 1,5 s.
        if (++_scanTicks % 4 == 0 || before != M.DeviceName) M.ReadAside(() => { if (Polling) { BuildDevices(); SyncMaster(); } });
    }

    void Meter()
    {
        foreach (var c in _cols.Values) c.Meter();
        _master.PushLevel(M.MasterMuted ? 0 : M.MasterPeak);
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

    /// <summary>As colunas se aproximam para caberem todas; só abaixo do mínimo a fileira passa a andar.</summary>
    internal static double SlotFor(double room, int count) =>
        Math.Clamp(Math.Floor(room / Math.Max(1, count)), MixerColumn.Tightest, MixerColumn.Widest);

    void FitArrows()
    {
        double w = _area.ActualWidth;
        int n = _strip.Children.Count;
        if (w <= 0 || n == 0) { _prev.Visibility = _next.Visibility = Visibility.Collapsed; return; }
        _slot = SlotFor(w - 6, n);
        bool over = n * _slot + 6 > w + 0.5;
        foreach (var c in _cols.Values) c.Width = _slot;
        _prev.Visibility = _next.Visibility = over ? Visibility.Visible : Visibility.Collapsed;
        SyncArrows();
    }

    void SyncArrows()
    {
        _prev.IsEnabled = _sc.HorizontalOffset > 0.5;
        _next.IsEnabled = _sc.HorizontalOffset < _sc.ScrollableWidth - 0.5;
    }

    /// <summary>As setas andam uma "tela" de colunas inteiras.</summary>
    void ScrollApps(int dir) => ScrollBy(dir * Math.Max(1, Math.Floor(_sc.ViewportWidth / _slot)) * _slot);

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
        _master.Muted = mute;
        _master.IsEnabled = _masterMute.IsEnabled = has;
        SyncName();
        _masterMute.Content = Ico.Make(mute ? "volume-off" : v < 0.5 ? "volume-low" : "volume", 15, mute ? K.Red : K.Fg, 1.8);
        _masterMute.ToolTip = mute ? "Ativar som" : "Silenciar tudo";
        AutomationProperties.SetName(_masterMute, mute ? "Ativar som" : "Silenciar tudo");
    }

    static readonly string[] GenericOutputs =
    {
        "Headset", "Headphones", "Headset Earphone", "Speakers", "Speaker", "Alto-falantes", "Alto-falante", "Fones de ouvido",
        "Fone de ouvido", "Auscultadores", "Digital Audio", "Áudio Digital", "Digital Output", "Saída digital"
    };
    static readonly string[] GenericDrivers = { "High Definition Audio Device", "USB Audio Device", "Dispositivo de High Definition Audio" };

    /// <summary>Sem o número que o driver põe na frente: "(3- High..." vira "(High...".</summary>
    static string CleanName(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"(^|\()\s*\d+-\s*", "$1");

    /// <summary>
    /// No Windows o nome é "tipo (modelo)": se o tipo é genérico ("Headset (BBH621)"), o que identifica está dentro
    /// dos parênteses; se não é ("Edifier (... Audio Device)"), está fora.
    /// </summary>
    static string CoreName(string name)
    {
        string s = CleanName(name);
        int i = s.IndexOf(" (", StringComparison.Ordinal);
        if (i <= 0 || !s.EndsWith(')')) return s;
        string outer = s[..i].Trim(), inner = s[(i + 2)..^1].Trim();
        return inner.Length > 0 && GenericOutputs.Contains(outer, StringComparer.OrdinalIgnoreCase)
            && !GenericDrivers.Contains(inner, StringComparer.OrdinalIgnoreCase) ? inner : outer;
    }

    /// <summary>O nome curto, a menos que outra saída fique com o mesmo: aí vale o completo.</summary>
    internal static string ShortName(string name, IEnumerable<string> all)
    {
        string core = CoreName(name);
        return all.Count(n => string.Equals(CoreName(n), core, StringComparison.OrdinalIgnoreCase)) > 1 ? CleanName(name) : core;
    }

    /// <summary>O nome sob o dial é o da saída atual; com o mouse ou o teclado num botão, é o dele.</summary>
    void SyncName()
    {
        string? id = _outBtns.FirstOrDefault(p => p.Value.IsMouseOver).Key ?? _outBtns.FirstOrDefault(p => p.Value.IsKeyboardFocused).Key;
        ShowDevice(M.Devices.FirstOrDefault(d => d.Id == id)?.Name);
    }

    void ShowDevice(string? other)
    {
        string name = other ?? M.DeviceName;
        _devName.Text = other == null && !M.HasDevice ? "Nenhuma saída de áudio" : ShortName(name, M.Devices.Select(d => d.Name));
        _devName.ToolTip = name.Length > 0 ? name : null;
        _devName.Foreground = other == null ? K.Dim : K.Fg;
    }

    /// <summary>Mantém os botões que já existem: recriá-los piscava e perdia o mouse e o foco.</summary>
    void BuildDevices()
    {
        // Com uma saída só não há o que escolher: o dial fica com o espaço.
        IReadOnlyList<MixerDevice> list = M.Devices.Count > 1 ? M.Devices : Array.Empty<MixerDevice>();
        _outs.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool lostFocus = false;
        foreach (var id in _outBtns.Keys.Where(k => list.All(d => d.Id != k)).ToList())
        {
            lostFocus |= _outBtns[id].IsKeyboardFocused;
            _devices.Children.Remove(_outBtns[id]);
            _outBtns.Remove(id);
        }
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            if (!_outBtns.TryGetValue(d.Id, out var b))
            {
                string id = d.Id;
                b = AyaKit.Circle(d.Icon, d.Name, () => Choose(id), 32, Idle, K.Dim, 16);
                b.MouseEnter += (_, _) => SyncName();
                b.MouseLeave += (_, _) => SyncName();
                b.GotKeyboardFocus += (_, _) => SyncName();
                b.LostKeyboardFocus += (_, _) => SyncName();
                _outBtns[id] = b;
            }
            int at = _devices.Children.IndexOf(b);
            if (at != i) { if (at >= 0) _devices.Children.RemoveAt(at); _devices.Children.Insert(Math.Min(i, _devices.Children.Count), b); }
            b.Margin = new Thickness(0, i == 0 ? 0 : 6, 0, 0);
            string state = $"{d.Icon};{d.IsDefault};{d.Name}";
            if (b.Uid == state) continue;
            b.Uid = state;
            b.Background = d.IsDefault ? K.Accent : Idle;
            b.Content = Ico.Make(d.Icon, 16, d.IsDefault ? K.Ink : K.Dim, 1.8);
            b.Cursor = d.IsDefault ? Cursors.Arrow : Cursors.Hand;
            b.ToolTip = d.Name;
            AutomationProperties.SetName(b, d.Name);
            AutomationProperties.SetItemStatus(b, d.IsDefault ? "selecionado" : "");
        }
        if (lostFocus) _outBtns.FirstOrDefault(p => list.Any(d => d.IsDefault && d.Id == p.Key)).Value?.Focus();
        SyncName();
    }

    /// <summary>
    /// A seleção muda já no clique; a troca no Windows (que pode demorar) vem depois de a tela ser desenhada,
    /// e se falhar a seleção volta.
    /// </summary>
    void Choose(string id)
    {
        string was = M.Devices.FirstOrDefault(d => d.IsDefault)?.Id ?? "";
        if (id == was) return;
        M.MarkDefault(id);
        BuildDevices(); SyncMaster();
        Root.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!M.SetDefaultDevice(id)) M.MarkDefault(was);
            M.Refresh(devices: false);
            if (Polling) { Rebuild(); BuildDevices(); SyncMaster(); }
        }));
    }

    static readonly Brush Idle = K.Hex("#14FFFFFF");
}
