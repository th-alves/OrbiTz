using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace TzIsland;

/// <summary>
/// Fader vertical em cápsula (como os controles do iOS): preenche de baixo para cima, ícone na base e o pico do som
/// como uma faixa clara dentro do preenchimento. Valor 0..1; `Changed` só dispara em ação do usuário.
/// </summary>
sealed class VFader : FrameworkElement
{
    const double KeyStep = 0.02, BigStep = 0.10, Corner = 16, IconZone = 40;
    static readonly Pen Edge = MakeEdge();

    readonly Spring _shown = new Spring(0).Tune(0.002, 0.02);
    readonly MotionLoop _loop;
    readonly UIElement _icon;
    RectangleGeometry? _clip;
    double _value, _level;
    bool _drag, _muted, _placed;
    Brush _fill = K.AccentGradient;

    public event Action<double>? Changed;

    public VFader(UIElement icon)
    {
        _icon = icon;
        icon.IsHitTestVisible = false;
        AddVisualChild(icon);
        Width = 44; MinHeight = 60; Cursor = Cursors.Hand;
        FK.Focusable(this, null);
        FK.SetOwnsArrows(this, true);
        _loop = new MotionLoop(InvalidateVisual);
        _loop.Add(_shown);
        Unloaded += (_, _) => { _loop.Stop(); _shown.Snap(_value); };
    }

    static Pen MakeEdge()
    {
        var p = new Pen(K.CardStroke, 1);
        p.Freeze();
        return p;
    }

    public bool Dragging => _drag;

    public Brush Fill { get => _fill; set { _fill = value; InvalidateVisual(); } }

    /// <summary>Mudo: o preenchimento fica neutro e o nível some.</summary>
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
            if (_drag || (_placed && Math.Abs(value - _value) < 0.0005)) return;
            _value = value;
            MoveTo(value, _placed);
            _placed = true;
        }
    }

    /// <summary>Pico do som: sobe na hora, desce devagar (como um VU).</summary>
    public void PushLevel(double peak)
    {
        double t = Math.Clamp(peak, 0, 1), nv = t > _level ? t : Math.Max(t, _level - 0.06);
        if (Math.Abs(nv - _level) < 0.004) return;
        _level = nv;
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

    void Follow(MouseEventArgs e) => Apply(1 - e.GetPosition(this).Y / Math.Max(1, ActualHeight), false);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!CaptureMouse()) return;
        _drag = true;
        Follow(e);
    }

    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Follow(e); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_drag) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => _drag = false;

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? BigStep : KeyStep;
        Nudge(Math.Sign(e.Delta) * step);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? BigStep : KeyStep;
        switch (e.Key)
        {
            case Key.Up or Key.Right: Nudge(step); break;
            case Key.Down or Key.Left: Nudge(-step); break;
            case Key.PageUp: Nudge(BigStep); break;
            case Key.PageDown: Nudge(-BigStep); break;
            case Key.Home: Apply(0, true); break;
            case Key.End: Apply(1, true); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _icon;

    protected override Size MeasureOverride(Size s)
    {
        _icon.Measure(s);
        return new Size(double.IsInfinity(s.Width) ? 44 : s.Width, 0);
    }

    protected override Size ArrangeOverride(Size s)
    {
        var d = _icon.DesiredSize;
        _icon.Arrange(new Rect((s.Width - d.Width) / 2, s.Height - d.Height - 7, d.Width, d.Height));
        _clip = new RectangleGeometry(new Rect(0, 0, s.Width, s.Height), Corner, Corner);
        _clip.Freeze();
        return s;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 1 || h <= 1 || _clip == null) return;
        dc.PushClip(_clip);
        dc.DrawRectangle(K.Track, null, new Rect(0, 0, w, h));
        double v = Math.Clamp(_shown.Value, 0, 1), top = h * (1 - v);
        if (v > 0.001) dc.DrawRectangle(_muted ? K.Muted : _fill, null, new Rect(0, top, w, h - top));
        // A faixa do pico vive acima do ícone e nunca passa do topo do preenchimento.
        double floor = h - IconZone, room = floor - top - 8;
        if (!_muted && _level > 0.004 && room > 4)
        {
            double bar = room * _level;
            dc.PushOpacity(0.65);
            dc.DrawRoundedRectangle(K.White, null, new Rect(w / 2 - 2, floor - bar, 4, bar), 2, 2);
            dc.Pop();
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, Edge, new Rect(0.5, 0.5, w - 1, h - 1), Corner, Corner);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FaderPeer(this);

    sealed class FaderPeer : FrameworkElementAutomationPeer, IRangeValueProvider
    {
        public FaderPeer(VFader owner) : base(owner) { }
        VFader F => (VFader)Owner;
        protected override string GetClassNameCore() => nameof(VFader);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => F.Value;
        public bool IsReadOnly => !F.IsEnabled;
        public double Minimum => 0;
        public double Maximum => 1;
        public double SmallChange => KeyStep;
        public double LargeChange => BigStep;
        public void SetValue(double value)
        {
            if (!F.IsEnabled) throw new ElementNotEnabledException();
            F.Apply(value, true);
        }
    }
}
