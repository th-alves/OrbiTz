using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzOrbity;

/// <summary>
/// Controle de nível 0..1 (fader, barra e dial): arraste, roda, teclado, leitor de tela e a mola do desenho são os mesmos;
/// cada forma só diz como se desenha e que valor corresponde a um ponto. `Changed` só dispara em ação do usuário.
/// </summary>
abstract class LevelControl : FrameworkElement
{
    const double KeyStep = 0.02, BigStep = 0.10;

    protected static readonly Typeface Face = new(K.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    /// <summary>Trilho: véu claro sobre o vidro, sem borda (o contorno desenhava uma caixa).</summary>
    protected static readonly Brush Rail = K.Hex("#1AFFFFFF");

    readonly Spring _shown = new Spring(0).Tune(0.002, 0.02);
    readonly MotionLoop _loop;
    double _value;
    bool _muted, _placed;

    public event Action<double>? Changed;

    protected LevelControl()
    {
        Cursor = Cursors.Hand;
        FK.Focusable(this, null);
        FK.SetOwnsArrows(this, true);
        _loop = new MotionLoop(InvalidateVisual);
        _loop.Add(_shown);
        Unloaded += (_, _) => { _loop.Stop(); _shown.Snap(_value); };
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Valor 0..1 sob o ponto; nulo quando ali não se pega o controle.</summary>
    protected abstract double? At(Point p);

    protected double Shown => Math.Clamp(_shown.Value, 0, 1);
    protected double Level { get; private set; }
    public bool Dragging { get; private set; }

    /// <summary>Mudo: o preenchimento fica neutro e o nível do som some.</summary>
    public bool Muted
    {
        get => _muted;
        set { if (_muted == value) return; _muted = value; InvalidateVisual(); }
    }

    /// <summary>Valor vindo de fora: anima com mola; enquanto o usuário arrasta, o cursor manda.</summary>
    public double Value
    {
        get => _value;
        set
        {
            value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            if (Dragging || (_placed && Math.Abs(value - _value) < 0.0005)) return;
            _value = value;
            MoveTo(value, _placed);
            _placed = true;
        }
    }

    /// <summary>Pico do som: sobe na hora, desce devagar (como um VU).</summary>
    public void PushLevel(double peak)
    {
        double t = Math.Clamp(peak, 0, 1), nv = t > Level ? t : Math.Max(t, Level - 0.06);
        if (Math.Abs(nv - Level) < 0.004) return;
        Level = nv;
        InvalidateVisual();
    }

    void MoveTo(double v, bool animate)
    {
        if (animate && IsVisible && Settings.Current.Animate)
        {
            _shown.To(v, 0, Tz.Springs.Settle);
            _loop.Kick();
        }
        else
        {
            _shown.Snap(v);
            InvalidateVisual();
        }
    }

    /// <summary>Único caminho de mudança do usuário: arraste, roda, teclado e leitor de tela.</summary>
    void Apply(double v, bool animate)
    {
        _value = Math.Clamp(v, 0, 1);
        _placed = true;
        MoveTo(_value, animate);
        Changed?.Invoke(_value);
    }

    void Nudge(double d) => Apply(Math.Round(_value + d, 2), true);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (At(e.GetPosition(this)) is not double v) return;
        e.Handled = true;
        if (!CaptureMouse()) return;
        Dragging = true;
        Apply(v, false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Dragging && At(e.GetPosition(this)) is double v) Apply(v, false);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!Dragging) return;
        e.Handled = true;
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => Dragging = false;

    static double Step => (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? BigStep : KeyStep;

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        Nudge(Math.Sign(e.Delta) * Step);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Right: Nudge(Step); break;
            case Key.Down or Key.Left: Nudge(-Step); break;
            case Key.PageUp: Nudge(BigStep); break;
            case Key.PageDown: Nudge(-BigStep); break;
            case Key.Home: Apply(0, true); break;
            case Key.End: Apply(1, true); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    protected FormattedText Text(string text, double size, Brush ink)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, ink,
            VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        return ft;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LevelPeer(this);

    sealed class LevelPeer : FrameworkElementAutomationPeer, IRangeValueProvider
    {
        public LevelPeer(LevelControl owner) : base(owner) { }
        LevelControl C => (LevelControl)Owner;
        protected override string GetClassNameCore() => Owner.GetType().Name;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => C.Value;
        public bool IsReadOnly => !C.IsEnabled;
        public double Minimum => 0;
        public double Maximum => 1;
        public double SmallChange => KeyStep;
        public double LargeChange => BigStep;
        public void SetValue(double value)
        {
            if (!C.IsEnabled) throw new ElementNotEnabledException();
            C.Apply(value, true);
        }
    }
}

/// <summary>
/// Cápsula de nível, deitada (Sistema) ou em pé (Mixer). O preenchimento tem a ponta redonda e nunca fica menor que um
/// círculo, onde mora o ícone; nome e valor ficam dentro dela e trocam de cor exatamente onde o preenchimento passa.
/// </summary>
sealed class LevelPill : LevelControl
{
    readonly bool _upright;
    readonly FrameworkElement _icon;
    readonly string _label;
    RectangleGeometry? _clip;
    Brush _fill = K.AccentGradient;
    bool _quiet;

    /// <summary>Preenchimento em pé: o acento cheio na ponta e mais fundo na base.</summary>
    public static readonly Brush Upright = new LinearGradientBrush
    {
        StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), GradientStops = { K.AccentStop(0xFF, 0), K.AccentStop(0xBF, 1) }
    };
    static readonly Brush QuietFill = K.AccentTint(0x59);

    public LevelPill(FrameworkElement icon, string label = "", bool upright = false)
    {
        _icon = icon; _label = label; _upright = upright;
        if (upright) { _fill = Upright; Width = 46; MinHeight = 84; } else MinHeight = 28;
        AddVisualChild(icon);
        AddLogicalChild(icon);
    }

    public Brush Fill { get => _fill; set { if (ReferenceEquals(_fill, value)) return; _fill = value; InvalidateVisual(); } }

    /// <summary>App parado: a cápsula continua valendo, mas não disputa atenção com quem está tocando.</summary>
    public bool Quiet { get => _quiet; set { if (_quiet == value) return; _quiet = value; InvalidateVisual(); } }

    /// <summary>Comprimento do preenchimento: o círculo da ponta conta como zero.</summary>
    internal static double Reach(double value, double length, double thick) => thick + Math.Clamp(value, 0, 1) * Math.Max(0, length - thick);

    /// <summary>Valor com o centro da ponta redonda debaixo do cursor.</summary>
    internal static double ValueAt(double along, double length, double thick) =>
        length - thick < 1 ? 0 : Math.Clamp((along - thick / 2) / (length - thick), 0, 1);

    protected override double? At(Point p) =>
        _upright ? ValueAt(ActualHeight - p.Y, ActualHeight, ActualWidth) : ValueAt(p.X, ActualWidth, ActualHeight);

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _icon;
    protected override System.Collections.IEnumerator LogicalChildren { get { yield return _icon; } }

    protected override Size MeasureOverride(Size s)
    {
        _icon.Measure(s);
        return new Size(_upright || double.IsInfinity(s.Width) ? 46 : s.Width, 0);
    }

    protected override Size ArrangeOverride(Size s)
    {
        double thick = Math.Min(s.Width, s.Height);
        var d = _icon.DesiredSize;
        _icon.Arrange(new Rect((thick - d.Width) / 2, (_upright ? s.Height - thick : 0) + (thick - d.Height) / 2, d.Width, d.Height));
        _clip = new RectangleGeometry(new Rect(s), thick / 2, thick / 2);
        _clip.Freeze();
        return s;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, thick = Math.Min(w, h), r = thick / 2;
        if (w <= 1 || h <= 1 || _clip == null) return;
        dc.DrawGeometry(Rail, null, _clip);
        double reach = Reach(Shown, _upright ? h : w, thick);
        var full = _upright ? new Rect(0, h - reach, w, reach) : new Rect(0, 0, reach, h);
        dc.DrawRoundedRectangle(Muted ? K.Muted : _quiet ? QuietFill : _fill, null, full, r, r);
        Brush over = Muted || _quiet ? K.Fg : K.Ink;
        string value = Muted && _upright ? "Mudo" : Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture) + "%";
        if (_upright)
        {
            var size = Text(value, 11.5, K.Fg);
            var at = new Point((w - size.Width) / 2, r - size.Height / 2);
            Split(dc, value, 11.5, at, new Rect(at, new Size(size.Width, size.Height)), full.Top + 5, over, double.PositiveInfinity);
            // O pico do som vive entre o ícone e o número, sem passar da ponta do preenchimento.
            double floor = h - thick - 4, top = Math.Max(full.Top + 10, at.Y + size.Height + 6), room = floor - top;
            if (!Muted && Level > 0.004 && room > 4)
            {
                double bar = Math.Max(4, room * Level);
                dc.PushOpacity(0.7);
                dc.DrawRoundedRectangle(K.White, null, new Rect(w / 2 - 2, floor - bar, 4, bar), 2, 2);
                dc.Pop();
            }
            return;
        }
        var num = Text(value, 12, K.Fg);
        var right = new Point(w - 14 - num.Width, (h - num.Height) / 2);
        Split(dc, value, 12, right, new Rect(right, new Size(num.Width, num.Height)), reach - 3, over, double.PositiveInfinity);
        double left = thick + 6, max = right.X - left - 8;
        if (_label.Length == 0 || max < 24) return;
        var name = Text(_label, 12, K.Fg);
        name.MaxTextWidth = max;
        var start = new Point(left, (h - name.Height) / 2);
        Split(dc, _label, 12, start, new Rect(start, new Size(name.Width, name.Height)), reach - 3, over, max);
    }

    /// <summary>Texto na cor do fundo que tem embaixo. O recorte é um retângulo: não desliga o ClearType.</summary>
    void Split(DrawingContext dc, string text, double size, Point at, Rect box, double edge, Brush over, double max)
    {
        void Draw(Brush ink, Rect? only)
        {
            var ft = Text(text, size, ink);
            if (!double.IsInfinity(max)) ft.MaxTextWidth = max;
            if (only is { } r) dc.PushClip(new RectangleGeometry(r));
            dc.DrawText(ft, at);
            if (only != null) dc.Pop();
        }
        double lo = _upright ? box.Top : box.Left, hi = _upright ? box.Bottom : box.Right;
        bool covered = _upright ? edge <= lo : edge >= hi, bare = _upright ? edge >= hi : edge <= lo;
        if (covered || bare) { Draw(covered ? over : K.Fg, null); return; }
        double w = ActualWidth, h = ActualHeight;
        Draw(K.Fg, _upright ? new Rect(0, 0, w, edge) : new Rect(edge, 0, Math.Max(0, w - edge), h));
        Draw(over, _upright ? new Rect(0, edge, w, Math.Max(0, h - edge)) : new Rect(0, 0, edge, h));
    }
}

/// <summary>
/// Dial do volume geral: arco de 270° com a abertura embaixo (onde fica o botão de mudo), o número no centro e o pico do
/// som num arco fino por dentro.
/// </summary>
sealed class LevelDial : LevelControl
{
    const double From = 135, Sweep = 270, Thick = 11;
    static readonly Brush Glow = new RadialGradientBrush { GradientStops = { K.AccentStop(0x26, 0), K.AccentStop(0x12, .6), K.AccentStop(0, 1) } };
    static readonly Pen Track = Round(Rail, Thick), Lit = Round(K.AccentGradient, Thick), Off = Round(K.Muted, Thick), Vu = Round(K.AccentTint(0x8C), 2.5);

    static Pen Round(Brush b, double t)
    {
        var p = new Pen(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (b.IsFrozen) p.Freeze();      // congelar a caneta congelaria o acento, que muda de cor
        return p;
    }

    double Side => Math.Min(ActualWidth, ActualHeight);
    double Radius => Math.Max(1, Side / 2 - Thick / 2 - 1);
    Point Center => new(ActualWidth / 2, ActualHeight / 2);

    double _turn;      // giro do cursor desde o começo do arco, sem voltar a zero ao completar a volta

    /// <summary>Ângulo do ponto a partir do começo do arco: 0 a 270 no arco; na abertura, a ponta mais próxima manda.</summary>
    internal static double TurnAt(Vector from)
    {
        double turn = (Math.Atan2(from.Y, from.X) * 180 / Math.PI - From + 720) % 360;
        return turn > (Sweep + 360) / 2 ? turn - 360 : turn;
    }

    /// <summary>Continua o giro pelo caminho mais curto: cruzar a abertura do arco nunca salta de 0 a 100%.</summary>
    internal static double Follow(double turn, double next) => next + 360 * Math.Round((turn - next) / 360);

    protected override double? At(Point p)
    {
        var d = p - Center;
        // Só o anel se pega: um clique no número mudaria o volume sem querer.
        if (!Dragging && Math.Abs(d.Length - Radius) > Thick / 2 + 7) return null;
        _turn = Dragging ? Follow(_turn, TurnAt(d)) : TurnAt(d);
        return Math.Clamp(_turn / Sweep, 0, 1);
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 96 : Math.Min(s.Width, double.IsInfinity(s.Height) ? s.Width : s.Height), 0);

    protected override void OnRender(DrawingContext dc)
    {
        if (Side < 40) return;
        if (!IsEnabled) dc.PushOpacity(.35);
        double r = Radius;
        bool live = !Muted && IsEnabled;
        if (live) dc.DrawEllipse(Glow, null, Center, r, r);
        dc.DrawGeometry(null, Track, Arc(r, 1));
        dc.DrawGeometry(null, Muted ? Off : Lit, Arc(r, Shown));
        dc.DrawEllipse(Muted ? K.Fg : K.Ink, null, Tip(r, Shown), 2.5, 2.5);
        if (live && Level > .004) dc.DrawGeometry(null, Vu, Arc(r - Thick / 2 - 5, Shown * Level));
        string text = !IsEnabled ? "—" : Muted ? "Mudo" : Math.Round(Value * 100).ToString(CultureInfo.InvariantCulture);
        var ft = Text(text, Muted && IsEnabled ? Side * .16 : Side * .29, Muted ? K.Dim : K.Fg);
        double unit = 0;
        FormattedText? pct = null;
        if (live) { pct = Text("%", Side * .12, K.Label); unit = pct.Width + 1; }
        var at = new Point(Center.X - (ft.Width + unit) / 2, Center.Y - ft.Height / 2);
        dc.DrawText(ft, at);
        if (pct != null) dc.DrawText(pct, new Point(at.X + ft.Width + 1, at.Y + ft.Baseline - pct.Baseline));
        if (!IsEnabled) dc.Pop();
    }

    Point Tip(double r, double v)
    {
        double a = (From + Sweep * v) * Math.PI / 180;
        return new Point(Center.X + r * Math.Cos(a), Center.Y + r * Math.Sin(a));
    }

    Geometry Arc(double r, double v)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(Tip(r, 0), false, false);
            c.ArcTo(Tip(r, Math.Max(v, .0005)), new Size(r, r), 0, Sweep * v > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
