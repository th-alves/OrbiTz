using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzIsland;

/// <summary>Um som da Ambientação: ícone, nome e volume próprio. O estado ligado/desligado anima com mola (borda, ícone e slider).</summary>
sealed class AmbTile : Border
{
    // Superfícies NEUTRAS: cinza da mesma família do vidro escuro do app, sem matiz. O lime não pinta
    // superfície nenhuma aqui — ele só aparece em acento (rim do cartão, trilho ativo do slider, seleção).
    static readonly Color BorderOff = Color.FromRgb(0x1D, 0x1E, 0x21), BorderHover = Color.FromRgb(0x3A, 0x3B, 0x3F), BorderOn = Color.FromRgb(0xEE, 0xEE, 0xF0);
    static readonly Color BgOff = Color.FromRgb(0x16, 0x17, 0x1A), BgOn = Color.FromRgb(0x1E, 0x1F, 0x23);
    static readonly Color CircleOff = Color.FromRgb(0x22, 0x23, 0x27), CircleOn = Color.FromRgb(0x30, 0x31, 0x35);
    static readonly Color IconOff = Color.FromRgb(0x9A, 0x9C, 0xA2), IconOn = Color.FromRgb(0xFF, 0xFF, 0xFF);

    // Brilho diagonal do cartão em branco translúcido (era o degradê com a cor de cada som). Pincel único,
    // congelado e compartilhado pelos oito cartões; o estado ligado anima só a OPACIDADE da camada.
    static readonly Brush Sheen = MakeSheen();

    static Brush MakeSheen()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x1C, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(0x08, 255, 255, 255), 0.55),
            new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1)
        }, new Point(0, 0), new Point(1, 1));
        g.Freeze();
        return g;
    }

    readonly Spring _act = new(0), _hov = new(0), _pop = new(1);
    readonly MotionLoop _loop;
    readonly SolidColorBrush _bd = new(BorderOff), _bg = new(BgOff), _circle = new(CircleOff), _iconBrush = new(IconOff), _label = new(IconOff);
    readonly ScaleTransform _sc = new(1, 1);
    readonly Border _badge;
    readonly Grid _layout = K.Rows("*", "auto", "*", "auto", "*", "auto", "*");
    bool _active;
    readonly Border _sheen;
    readonly PillSlider _slider = new PillSlider { Fill = K.AccentGradient, Height = 12 }.Named("Nível do som");

    public readonly string Id;
    public event Action<string>? Clicked;
    public event Action<string, double>? LevelChanged;

    public AmbTile(string id, string name)
    {
        Id = id;
        CornerRadius = new CornerRadius(K.Radius);
        BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand;
        BorderBrush = _bd;
        Background = _bg;
        RenderTransformOrigin = new Point(0.5, 0.5); RenderTransform = _sc;
        FK.Focusable(this, name);
        AutomationProperties.SetName(_slider, $"Volume de {name}");
        _badge = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(K.Gap), Background = _circle,
            Child = Ico.Make(id, 16, _iconBrush, 1.6), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var text = K.T(name, 11.5, _label, true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        _layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _layout.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
        _layout.Children.Add(_badge);
        _layout.Children.Add(text.At(row: 3, col: 1));
        _layout.Children.Add(_slider.At(row: 5, col: 1));
        SetCompact(false);
        _sheen = new Border
        {
            CornerRadius = new CornerRadius(K.Radius - 1), IsHitTestVisible = false, Opacity = 0.55, Background = Sheen
        };
        var face = new Grid(); face.Children.Add(_sheen); face.Children.Add(_layout);
        Child = face;

        _loop = new MotionLoop(Frame);
        _loop.Add(_act); _loop.Add(_hov); _loop.Add(_pop);
        MouseEnter += (_, _) => { _hov.To(1, 0, 360, 24); _loop.Kick(); };
        MouseLeave += (_, _) => { _hov.To(0, 0, 360, 24); _loop.Kick(); };
        MouseLeftButtonDown += (_, e) => { e.Handled = true; Toggle(); };
        KeyDown += (_, e) =>
        {
            if (!IsKeyboardFocused || e.Key is not (Key.Space or Key.Enter)) return;
            e.Handled = true;
            if (!e.IsRepeat) Toggle();
        };
        _slider.Changed += v => LevelChanged?.Invoke(Id, v);
        Frame();
    }

    public void SetCompact(bool compact)
    {
        _layout.Margin = compact ? new Thickness(K.Gap / 2, 0, K.Gap / 2, 0) : new Thickness(K.Gap / 2, K.Gap / 4, K.Gap / 2, K.Gap / 4);
        _badge.Width = _badge.Height = compact ? K.Radius : K.Gap * 2;
        _badge.Margin = new Thickness(0, 0, compact ? K.Gap / 4 : 0, 0);
        Grid.SetRow(_badge, compact ? 0 : 1);
        Grid.SetRowSpan(_badge, compact ? 7 : 1);
        Grid.SetColumn(_badge, compact ? 0 : 1);
    }

    void Toggle()
    {
        _pop.Snap(0.94); _pop.To(1, 0, 340, 11); _loop.Kick();
        Clicked?.Invoke(Id);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SoundPeer(this);

    sealed class SoundPeer : FrameworkElementAutomationPeer, IToggleProvider
    {
        public SoundPeer(AmbTile owner) : base(owner) { }
        AmbTile Tile => (AmbTile)Owner;
        protected override string GetClassNameCore() => nameof(AmbTile);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Toggle ? this : base.GetPattern(patternInterface);
        public ToggleState ToggleState => Tile._active ? ToggleState.On : ToggleState.Off;
        public void Toggle() => Tile.Toggle();
    }

    public void SetLevel(double v) => _slider.Value = v;

    public void SetActive(bool on, bool animate)
    {
        if (_active != on)
        {
            _active = on;
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty,
                on ? ToggleState.Off : ToggleState.On, on ? ToggleState.On : ToggleState.Off);
        }
        if (!animate) _act.Snap(on ? 1 : 0); else _act.To(on ? 1 : 0, 0, 300, 22);
        _loop.Kick(); Frame();
    }

    void Frame()
    {
        double a = Math.Clamp(_act.Value, 0, 1.08), h = Math.Clamp(_hov.Value, 0, 1);
        var edge = FK.Lerp(FK.Lerp(BorderOff, BorderHover, h), BorderOn, Math.Clamp(a, 0, 1));
        _bd.Color = edge;
        _bg.Color = FK.Lerp(BgOff, BgOn, Math.Clamp(a, 0, 1));
        _circle.Color = FK.Lerp(CircleOff, CircleOn, Math.Clamp(a, 0, 1));
        var ic = FK.Lerp(IconOff, IconOn, Math.Clamp(a, 0, 1));
        _iconBrush.Color = ic; _label.Color = ic;
        _slider.Opacity = 0.4 + 0.6 * Math.Clamp(a, 0, 1);
        _sheen.Opacity = 0.55 + 0.45 * Math.Clamp(a, 0, 1);
        double s = _pop.Value * (1 + 0.022 * h) * (1 + 0.03 * Math.Max(0, a - 1));
        _sc.ScaleX = _sc.ScaleY = s;
    }
}

/// <summary>
/// Ambientação: oito sons em camadas (chuva, floresta, cafeteria, escritório, lo-fi, fogueira, riacho, ondas),
/// cada um com volume próprio, mais o painel "Mix": volume geral, desligar sozinho (15/30/60 min) e "Parar tudo".
/// </summary>
public sealed class AmbiencePage : PageBase
{
    static AmbienceService A => Svc.Ambience;

    readonly List<AmbTile> _tiles = new();
    readonly PillSlider _vol = new PillSlider { Fill = K.AccentGradient, Height = 20 }.Named("Volume dos sons");
    readonly TextBlock _volNum = K.Num("70%", 12, K.Fg), _status = K.T("", 11.5, K.Dim), _fadeInfo = K.T("", 11, K.Dim);
    readonly ChipRow _chips = new(new[] { "15m", "30m", "60m" }, 40, K.Gap / 4, 26, 11);
    readonly Button _stop;
    readonly TextBlock _stopText = K.T("Parar tudo", 13, K.Red, true);
    int _chipSel = -2;

    // Fundo do Mix no material dos cartões de som, agora sem o sopro de lime: cinza neutro do topo para a base.
    // Pincel congelado, criado uma vez — nenhum custo por quadro.
    static readonly Brush MixSurface = MakeMixSurface();

    static Brush MakeMixSurface()
    {
        var g = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(0x1C, 0x1D, 0x20), 0),
            new GradientStop(Color.FromRgb(0x15, 0x16, 0x19), 1)
        }, 90);
        g.Freeze();
        return g;
    }

    // Lavagem vermelha do "Parar tudo": o próprio K.Red a 12% (ação destrutiva, o vermelho é o aviso).
    static readonly Brush StopWash = MakeStopWash();

    static Brush MakeStopWash()
    {
        var b = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0x5A, 0x4E));
        b.Freeze();
        return b;
    }

    public AmbiencePage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 9) };
        head.Children.Add(Ico.Make("waves", 15, K.Fg, 1.8));
        head.Children.Add(K.T("Ambientação", 13, K.Fg, true).M(8, 0, 0, 0).Vc());
        Root.Children.Add(head);

        // O Mix usa uma fração da largura, com espaço garantido para as três durações.
        var body = K.Cols("2*", "*");
        body.ColumnDefinitions[1].MinWidth = 164;
        body.ColumnDefinitions[1].MaxWidth = 238;
        var grid = new Grid { Margin = new Thickness(-K.Gap / 4) };
        foreach (var (id, name) in AmbienceMixer.Sounds)
        {
            var tile = new AmbTile(id, name) { Margin = new Thickness(K.Gap / 4) };
            tile.Clicked += OnTile;
            tile.LevelChanged += (i, v) => A.SetLevel(i, v);
            _tiles.Add(tile);
            grid.Children.Add(tile);
        }
        void ArrangeSounds(int columns)
        {
            if (grid.ColumnDefinitions.Count == columns) return;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
            for (int r = 0; r < _tiles.Count; r += columns) grid.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
            for (int i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].SetCompact(columns == 2);
                Grid.SetRow(_tiles[i], i / columns);
                Grid.SetColumn(_tiles[i], i % columns);
            }
        }
        ArrangeSounds(4);
        grid.SizeChanged += (_, e) => ArrangeSounds(e.NewSize.Width < 4 * 88 ? 2 : 4);
        body.Children.Add(grid);

        var mixTop = new StackPanel();
        var vrow = K.Cols("*", "auto");
        vrow.Children.Add(FK.Header(Ico.Make("volume", 13, K.Faint, 1.8), "Mix"));
        vrow.Children.Add(_volNum.At(col: 1));
        mixTop.Children.Add(vrow);
        mixTop.Children.Add(_vol.M(0, K.Gap / 4, 0, 0));
        mixTop.Children.Add(new Border { Height = 1, Background = K.Stroke, Margin = new Thickness(0, K.Gap / 2, 0, K.Gap / 2) });
        mixTop.Children.Add(K.T("Desligar depois de", 12, K.Fg, true));
        mixTop.Children.Add(_chips.M(0, K.Gap / 2, 0, 0));
        mixTop.Children.Add(_fadeInfo.M(0, K.Gap / 4, 0, 0));
        _stop = new Button { Style = K.Fill, Height = 30, Padding = new Thickness(0), Background = StopWash, Tag = new CornerRadius(14) };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2.5), Background = K.Red, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); sp.Children.Add(_stopText.Vc());
        _stop.Content = sp;
        FK.Accessible(_stop, "Parar todos os sons");
        Interaction.Press(_stop);
        _stop.Click += (_, _) => A.StopAll();
        var mixGrid = K.Rows("auto", "*", "auto");
        mixGrid.Children.Add(mixTop);
        _status.TextAlignment = TextAlignment.Center;
        mixGrid.Children.Add(_status.At(row: 1).Vc());
        mixGrid.Children.Add(_stop.At(row: 2));

        var card = FK.Card(mixGrid);
        card.Padding = new Thickness(K.GapLabel);
        card.Background = MixSurface;
        card.Margin = new Thickness(K.Gap / 2, 0, 0, 0);
        body.Children.Add(card.At(col: 1));
        Root.Children.Add(body.At(row: 1));

        _vol.Changed += v => { A.Volume = v; _volNum.Text = $"{v * 100:0}%"; };
        _chips.Picked += i =>
        {
            int minutes = i switch { 0 => 15, 1 => 30, _ => 60 };
            if (A.FadeMinutes == minutes) { A.FadeMinutes = 0; _chips.Select(-1, true); _chipSel = -1; }   // tocar de novo desliga o timer
            else { A.FadeMinutes = minutes; _chipSel = i; }
        };
    }

    void OnTile(string id) => A.Toggle(id);

    public override void Shown()
    {
        A.Changed += Sync;
        foreach (var t in _tiles) t.SetLevel(A.Level(t.Id));
        _vol.Value = A.Volume; _volNum.Text = $"{A.Volume * 100:0}%";
        Sync(true);
    }

    public override void Hidden() { A.Changed -= Sync; }

    void Sync() => Sync(false);

    void Sync(bool snap)
    {
        foreach (var t in _tiles) t.SetActive(A.IsOn(t.Id), !snap);
        int n = A.Playing.Count;
        _status.Text = n switch { 0 => "Nada tocando", 1 => "1 som ativo", _ => $"{n} sons ativos" };
        var names = AmbienceMixer.Sounds.Where(s => A.IsOn(s.Id)).Select(s => s.Name);
        _status.ToolTip = n == 0 ? "Toque nos sons para misturá-los." : string.Join(", ", names);
        _stop.IsEnabled = n > 0;

        int sel = A.FadeMinutes switch { 15 => 0, 30 => 1, 60 => 2, _ => -1 };
        if (sel != _chipSel) { _chips.Select(sel, !snap && _chipSel != -2); _chipSel = sel; }
        var left = A.SecondsToFade;
        _fadeInfo.Text = left == null ? "" : $"Desliga em {K.Fmt(Math.Ceiling(left.Value))}";   // K.Label por contraste
        _fadeInfo.Visibility = left == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
