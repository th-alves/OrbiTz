using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzIsland;

/// <summary>Disco do orbe: miolo que enche com a cor da seção quando o som liga e anel fino com o volume dele.</summary>
sealed class OrbDisc : FrameworkElement
{
    static readonly Brush Wash = AyaKit.Soft(K.Sky, 0x36);
    static readonly Pen TrackPen = MakeTrack();

    static Pen MakeTrack()
    {
        var p = new Pen(K.Track, 2.5);
        p.Freeze();
        return p;
    }

    // O pincel do anel muda de cor com a mola, então a caneta não é congelada.
    public readonly SolidColorBrush Ink = new(((SolidColorBrush)K.Faint).Color);
    readonly Pen _arcPen;
    readonly PathGeometry _geo = new();
    readonly PathFigure _fig = new() { IsClosed = false, IsFilled = false };
    readonly ArcSegment _arc = new() { SweepDirection = SweepDirection.Clockwise };

    public double Act, Level;

    public OrbDisc()
    {
        _arcPen = new Pen(Ink, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        _fig.Segments.Add(_arc);
        _geo.Figures.Add(_fig);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double r = Math.Min(ActualWidth, ActualHeight) / 2 - 1.5;
        if (r <= 6) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double disc = r - 4.5;
        dc.DrawEllipse(K.CardStrong, null, c, disc, disc);
        if (Act > 0.01) dc.DrawEllipse(Wash, null, c, disc * Act, disc * Act);
        dc.DrawEllipse(null, TrackPen, c, r, r);
        if (Level <= 0.004) return;
        double ang = (Level * 359.9 - 90) * Math.PI / 180;
        _fig.StartPoint = new Point(c.X, c.Y - r);
        _arc.Point = new Point(c.X + r * Math.Cos(ang), c.Y + r * Math.Sin(ang));
        _arc.Size = new Size(r, r);
        _arc.IsLargeArc = Level > 0.5;
        dc.DrawGeometry(null, _arcPen, _geo);
    }
}

/// <summary>Um som da Ambientação em forma de orbe: clique liga/desliga; roda e ↑/↓ ajustam o volume dele.</summary>
sealed class AmbOrb : Grid
{
    const double Step = 0.05;
    static readonly Color Sky = ((SolidColorBrush)K.Sky).Color, Fg = ((SolidColorBrush)K.Fg).Color,
        Dim = ((SolidColorBrush)K.Dim).Color, Faint = ((SolidColorBrush)K.Faint).Color;

    readonly Spring _act = new(0) { Epsilon = 0.002 }, _lvl = new(0) { Epsilon = 0.002 }, _hov = new(0), _pop = new(1) { Epsilon = 0.002 };
    readonly MotionLoop _loop;
    readonly SolidColorBrush _iconBrush = new(Faint), _label = new(Dim);
    readonly ScaleTransform _sc = new(1, 1);
    readonly OrbDisc _disc = new();
    readonly Grid _orb = new();
    readonly IconHost _icon;
    readonly PillSlider _slider = new PillSlider { Fill = K.Sky, Height = 14, TrackHeight = 4, Width = 60 }.Named("Nível do som");
    readonly string _name;
    double _level;
    bool _active;

    public readonly string Id;
    public event Action<string>? Clicked;
    public event Action<string, double>? LevelChanged;

    static bool Moving => Settings.Current.Animate && IslandWindow.Instance?.RenderOnly != true;

    public AmbOrb(string id, string name)
    {
        Id = id;
        _name = name;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        FK.Focusable(this, name);
        FK.SetOwnsArrows(this, true);
        FK.SetOwnsArrows(_slider, true);
        AutomationProperties.SetName(_slider, $"Volume de {name}");
        AutomationProperties.SetHelpText(this, "Setas para cima e para baixo ajustam o volume.");

        _icon = Ico.Make(id, 20, _iconBrush, 1.6);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _orb.Children.Add(_disc);
        _orb.Children.Add(_icon);
        _orb.Width = _orb.Height = 56;
        _orb.HorizontalAlignment = HorizontalAlignment.Center;
        _orb.RenderTransformOrigin = new Point(0.5, 0.5);
        _orb.RenderTransform = _sc;

        var text = K.T(name, 12, _label, true);
        text.HorizontalAlignment = HorizontalAlignment.Center;

        foreach (var h in new[] { "*", "auto", "auto", "auto", "*" }) RowDefinitions.Add(new RowDefinition { Height = K.GL(h) });
        Children.Add(_orb.At(row: 1));
        Children.Add(text.At(row: 2).M(0, 4, 0, 0));
        // Hidden (e não Collapsed): o espaço fica reservado e nada pula quando o som liga.
        _slider.Visibility = Visibility.Hidden;
        Children.Add(_slider.At(row: 3).M(0, 2, 0, 0));

        _loop = new MotionLoop(Frame);
        _loop.Add(_act); _loop.Add(_lvl); _loop.Add(_hov); _loop.Add(_pop);
        MouseEnter += (_, _) => Hover(1);
        MouseLeave += (_, _) => Hover(0);
        MouseLeftButtonDown += (_, e) => { e.Handled = true; Toggle(); };
        MouseWheel += (_, e) => { e.Handled = true; Adjust(e.Delta / 120.0 * Step); };
        KeyDown += OnKey;
        _slider.Changed += v => { Apply(v, true); LevelChanged?.Invoke(Id, v); };
        Frame();
    }

    public void SetCompact(bool compact)
    {
        _orb.Width = _orb.Height = compact ? 46 : 56;
        _icon.Width = _icon.Height = compact ? 16 : 20;
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (!IsKeyboardFocused) return;
        if (e.Key is Key.Up or Key.Down)
        {
            e.Handled = true;
            Adjust(e.Key == Key.Up ? Step : -Step);
        }
        else if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat) Toggle();
        }
    }

    void Hover(double to)
    {
        if (Moving) _hov.To(to, 0, Tz.Springs.Lift); else _hov.Snap(to);
        _loop.Kick();
    }

    void Toggle()
    {
        if (Moving) { _pop.Snap(0.92); _pop.To(1, 0, 340, 11); _loop.Kick(); }
        Clicked?.Invoke(Id);
    }

    void Adjust(double delta)
    {
        double v = Math.Clamp(_level + delta, 0, 1);
        if (v == _level) return;
        SetLevel(v, true);
        LevelChanged?.Invoke(Id, v);
    }

    public void SetLevel(double v, bool animate)
    {
        _slider.Value = v;
        Apply(v, animate);
    }

    void Apply(double v, bool animate)
    {
        _level = v;
        if (animate && Moving) _lvl.To(v, 0, Tz.Springs.Lens); else _lvl.Snap(v);
        ToolTip = $"{_name} · {v * 100:0}% (a roda do mouse ajusta)";
        AutomationProperties.SetItemStatus(this, $"Volume {v * 100:0}%");
        _loop.Kick(); Frame();
    }

    public void SetActive(bool on, bool animate)
    {
        if (_active == on && animate) return;
        if (_active != on)
        {
            _active = on;
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty,
                on ? ToggleState.Off : ToggleState.On, on ? ToggleState.On : ToggleState.Off);
        }
        if (animate && Moving) _act.To(on ? 1 : 0, 0, Tz.Springs.Form); else _act.Snap(on ? 1 : 0);
        _loop.Kick(); Frame();
    }

    /// <summary>Página escondida: nenhum quadro pendente.</summary>
    public void Rest()
    {
        _loop.Stop();
        _act.Snap(_active ? 1 : 0); _lvl.Snap(_level); _hov.Snap(0); _pop.Snap(1);
        Frame();
    }

    void Frame()
    {
        double a = Math.Clamp(_act.Value, 0, 1), h = Math.Clamp(_hov.Value, 0, 1);
        _disc.Act = a;
        _disc.Level = Math.Clamp(_lvl.Value, 0, 1);
        _disc.Ink.Color = FK.Lerp(Faint, Sky, a);
        _disc.InvalidateVisual();
        _iconBrush.Color = FK.Lerp(FK.Lerp(Faint, Fg, h), Sky, a);
        _label.Color = FK.Lerp(Dim, Fg, Math.Max(a, h));
        _slider.Opacity = a;
        _slider.Visibility = _active || a > 0.02 ? Visibility.Visible : Visibility.Hidden;
        _sc.ScaleX = _sc.ScaleY = _pop.Value * (1 + 0.05 * h);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SoundPeer(this);

    sealed class SoundPeer : FrameworkElementAutomationPeer, IToggleProvider
    {
        public SoundPeer(AmbOrb owner) : base(owner) { }
        AmbOrb Orb => (AmbOrb)Owner;
        protected override string GetClassNameCore() => nameof(AmbOrb);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Toggle ? this : base.GetPattern(patternInterface);
        public ToggleState ToggleState => Orb._active ? ToggleState.On : ToggleState.Off;
        public void Toggle() => Orb.Toggle();
    }
}

/// <summary>
/// Ambientação: oito sons em camadas (chuva, floresta, cafeteria, escritório, lo-fi, fogueira, riacho, ondas),
/// cada um num orbe com volume próprio, mais o "Mix": volume geral, desligar sozinho (15/30/60 min) e "Parar tudo".
/// </summary>
public sealed class AmbiencePage : PageBase
{
    static AmbienceService A => Svc.Ambience;

    readonly AyaHeader _header = AyaKit.Header("waves", "Ambientação");
    readonly List<AmbOrb> _orbs = new();
    readonly Grid _grid = K.Rows("*", "*");
    readonly Grid _mix = K.Rows("auto", "auto", "auto", "*", "auto");
    readonly PillSlider _vol = new PillSlider { Fill = K.Sky, Height = 18 }.Named("Volume dos sons");
    readonly TextBlock _volNum = K.Num("70%", 30, K.Fg), _status = K.T("", 11.5, K.Dim), _fadeInfo = K.T("", 11.5, K.Dim);
    readonly ChipRow _chips = new(new[] { "15m", "30m", "60m" }, 40, K.Gap / 4, 26, 11);
    readonly Button _stop;
    int _chipSel = -2;
    bool _shown;

    public AmbiencePage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        _header.Margin = new Thickness(0, 0, 0, K.Gap / 2);
        Root.Children.Add(_header);

        for (int c = 0; c < 4; c++) _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        foreach (var (id, name) in AmbienceMixer.Sounds)
        {
            var orb = new AmbOrb(id, name);
            orb.Clicked += i => A.Toggle(i);
            orb.LevelChanged += (i, v) => A.SetLevel(i, v);
            _grid.Children.Add(orb.At(row: _orbs.Count / 4, col: _orbs.Count % 4));
            _orbs.Add(orb);
        }
        _grid.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 4 * 76 || e.NewSize.Height < 2 * 94;
            foreach (var o in _orbs) o.SetCompact(compact);
        };

        var body = K.Cols("*", "auto", "auto");
        body.Children.Add(_grid);
        body.Children.Add(AyaKit.Divider().At(col: 1).M(K.Gap / 2, 4, K.Gap * 0.75, 4));

        var total = new StackPanel { Orientation = Orientation.Horizontal };
        total.Children.Add(_volNum);
        var cap = K.Cap("Mix", 11.5, K.Dim);
        cap.VerticalAlignment = VerticalAlignment.Bottom;
        total.Children.Add(cap.M(8, 0, 0, 6));
        _mix.Children.Add(total);
        _mix.Children.Add(_vol.At(row: 1).M(0, 2, 0, 0));
        _mix.Children.Add(_status.At(row: 2).M(0, 2, 0, 0));

        var fade = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Documents.Typography.SetNumeralAlignment(_fadeInfo, FontNumeralAlignment.Tabular);
        fade.Children.Add(_fadeInfo);
        _chips.HorizontalAlignment = HorizontalAlignment.Left;
        fade.Children.Add(_chips.M(0, 6, 0, 0));
        _mix.Children.Add(fade.At(row: 3));

        _stop = AyaKit.Pill("Parar tudo", () => A.StopAll(), K.Red);
        AutomationProperties.SetName(_stop, "Parar todos os sons");
        _mix.Children.Add(_stop.At(row: 4));
        _mix.Width = 180;
        body.Children.Add(_mix.At(col: 2));
        Root.Children.Add(body.At(row: 1));

        Root.SizeChanged += (_, e) =>
        {
            _mix.Width = e.NewSize.Width < 560 ? 156 : 180;
            _header.ShowDate(e.NewSize.Width >= 460);
        };

        _vol.Changed += v => { A.Volume = v; _volNum.Text = $"{v * 100:0}%"; };
        _chips.Picked += i =>
        {
            int minutes = i switch { 0 => 15, 1 => 30, _ => 60 };
            if (A.FadeMinutes == minutes) { A.FadeMinutes = 0; _chips.Select(-1, true); _chipSel = -1; }   // tocar de novo desliga o timer
            else { A.FadeMinutes = minutes; _chipSel = i; }
        };
    }

    public override IEnumerable<FrameworkElement> RevealTargets => new FrameworkElement[] { _header, _grid, _mix };

    public override void Shown()
    {
        if (_shown) return;
        _shown = true;
        _header.Start();
        A.Changed += Sync;
        foreach (var o in _orbs) o.SetLevel(A.Level(o.Id), false);
        _vol.Value = A.Volume; _volNum.Text = $"{A.Volume * 100:0}%";
        Sync(true);
    }

    public override void Hidden()
    {
        if (!_shown) return;
        _shown = false;
        _header.Stop();
        A.Changed -= Sync;
        foreach (var o in _orbs) o.Rest();
    }

    void Sync() => Sync(false);

    void Sync(bool snap)
    {
        foreach (var o in _orbs) o.SetActive(A.IsOn(o.Id), !snap);
        int n = A.Playing.Count;
        string names = string.Join(", ", AmbienceMixer.Sounds.Where(s => A.IsOn(s.Id)).Select(s => s.Name));
        _status.Text = n switch { 0 => "Toque num som", 1 => $"1 ativo · {names}", _ => $"{n} ativos · {names}" };
        _status.ToolTip = n == 0 ? "Toque nos sons para misturá-los." : names;
        _stop.IsEnabled = n > 0;

        int sel = A.FadeMinutes switch { 15 => 0, 30 => 1, 60 => 2, _ => -1 };
        if (sel != _chipSel) { _chips.Select(sel, !snap && _chipSel != -2); _chipSel = sel; }
        var left = A.SecondsToFade;
        _fadeInfo.Text = left == null ? "Desligar depois de" : $"Desliga em {K.Fmt(Math.Ceiling(left.Value))}";
    }
}
