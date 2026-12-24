namespace TzOrbity;

/// <summary>
/// Borda laranja da pílula recolhida: a luz nasce no meio da base, embaixo da hora, e cresce igual para os dois lados
/// com o tempo decorrido (quando fecha, acabou). Começando num canto, os primeiros minutos eram só uma mancha nele.
/// O traço é centrado no contorno e o recorte da ilha corta a metade de fora: o que se vê é metade da caneta.
/// </summary>
internal sealed class EdgeTimer : FrameworkElement, IFrameSink
{
    static readonly Color Ink = ((SolidColorBrush)K.Orange).Color, Hot = ((SolidColorBrush)K.White).Color;
    // Cinco larguras somadas: de perto o brilho para dentro lê como degradê, não como faixas.
    static readonly Pen[] Halo = { Make(Ink, .035, 18), Make(Ink, .04, 14.5), Make(Ink, .05, 11.5), Make(Ink, .06, 9), Make(Ink, .09, 6.6) };
    static readonly Pen Track = Make(Ink, .34, 2.4), Core = Make(Ink, 1, 4.4), Bright = Make(FK.Lerp(Ink, Hot, .55), 1, 2.4);

    static Pen Make(Color color, double alpha, double width)
    {
        var brush = new SolidColorBrush(color with { A = (byte)Math.Round(255 * alpha) });
        brush.Freeze();
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    static DependencyProperty Prop(string name, double start, PropertyChangedCallback? changed = null)
        => DependencyProperty.Register(name, typeof(double), typeof(EdgeTimer),
            new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    public static readonly DependencyProperty SweepProperty = Prop(nameof(Sweep), 1);     // acender: 0 → 1
    public static readonly DependencyProperty LapProperty = Prop(nameof(Lap), 0);         // fantasma da volta: 1 → 0
    public static readonly DependencyProperty OffsetProperty = Prop(nameof(Offset), 0);   // salto absorvido: → 0
    public static readonly DependencyProperty PresenceProperty = Prop(nameof(Presence), 0);
    public static readonly DependencyProperty FlashProperty = Prop(nameof(Flash), 0, (o, _) => ((EdgeTimer)o).ApplyOpacity());

    public double Sweep => (double)GetValue(SweepProperty);
    public double Lap => (double)GetValue(LapProperty);
    public double Offset => (double)GetValue(OffsetProperty);
    public double Presence => (double)GetValue(PresenceProperty);
    public double Flash => (double)GetValue(FlashProperty);

    public EdgePath Path { get; } = new();
    /// <summary>Fração atual do relógio entre um tique e outro; NaN = parado.</summary>
    public Func<LiveKind, double>? Source { get; set; }
    public LiveKind Kind => _kind;
    /// <summary>Parte acesa do contorno (0 a 1).</summary>
    public double Lit => Math.Min(Shown, Math.Clamp(Sweep, 0, 1));
    double Shown => Math.Clamp(_value + Offset, 0, 1);

    public double MinInterval => Tz.Edge.Pace;

    // Clarão da ponta: um degradê radial que anda com ela, então a luz não tem emenda. Um par para as pontas, outro para o
    // acender: o pincel é mutável, e o mesmo não serve a dois lugares no mesmo desenho.
    readonly Beam _tipL = new(Tz.Edge.Tip), _tipR = new(Tz.Edge.Tip), _sparkL = new(Tz.Edge.Comet), _sparkR = new(Tz.Edge.Comet);

    /// <summary>Luz que se concentra num ponto do contorno: pincéis mutáveis em coordenadas absolutas, sem criar nada por quadro.</summary>
    sealed class Beam
    {
        readonly RadialGradientBrush _hot, _soft;
        readonly Pen _line, _glow;
        readonly double _reach;
        readonly StreamGeometry _shape = new();

        public Beam(double reach)
        {
            _reach = reach;
            _hot = Radial(.62, reach, (.92, 0), (.6, .3), (0, 1));
            _soft = Radial(.2, 15, (.42, 0), (.2, .4), (0, 1));       // raio menor que meia caneta: some antes do corte dela
            _line = new Pen(_hot, 4.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _glow = new Pen(_soft, 32) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        }

        static RadialGradientBrush Radial(double light, double radius, params (double Alpha, double At)[] stops)
        {
            var brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = radius, RadiusY = radius };
            var tone = FK.Lerp(Ink, Hot, light);
            foreach (var (alpha, at) in stops)
                brush.GradientStops.Add(new GradientStop(tone with { A = (byte)Math.Round(255 * alpha) }, at));
            return brush;
        }

        /// <summary>Ponta a <paramref name="far"/> DIPs de <paramref name="mid"/>, para o lado de <paramref name="side"/> (+1 ou -1).</summary>
        public void Draw(DrawingContext dc, EdgePath path, double mid, double far, int side)
        {
            double head = mid + side * far, tail = mid + side * Math.Max(0, far - _reach);
            var at = path.At(head);
            _hot.Center = _hot.GradientOrigin = _soft.Center = _soft.GradientOrigin = at;
            using (var ctx = _shape.Open()) path.Trace(ctx, Math.Min(head, tail), Math.Max(head, tail));
            dc.DrawGeometry(null, _glow, _shape);
            dc.DrawGeometry(null, _line, _shape);
        }
    }

    // Uma geometria por trecho: o DrawingContext guarda a referência, então não dá para reabrir a mesma no mesmo desenho.
    readonly StreamGeometry _track = new(), _ghost = new(), _lit = new(), _flash = new();
    LiveKind _kind;
    double _value, _seconds, _mini, _banner, _drawn;
    bool _smooth;
    // Medidas da silhueta, guardadas para refazer o contorno só quando ele puder ser visto.
    bool _shaped, _notched, _closed;
    double _x, _w, _h, _top, _bottom, _shoulder;
    bool _unseen = true;        // a pílula sumiu desde o último Set: o valor guardado está velho

    public EdgeTimer()
    {
        IsHitTestVisible = false;
        Opacity = 0;
    }

    /// <summary>Flutuante: o mesmo retângulo arredondado do recorte.</summary>
    public void Body(double x, double w, double h, double radius)
    {
        _shaped = true; _notched = false;
        _x = x; _w = w; _h = h; _top = radius;
        if (Opacity > 0) Sync();
    }

    /// <summary>Clássico: as mesmas medidas passadas a <see cref="NotchPath.Update"/>.</summary>
    public void Notch(double w, double h, double ear, double bottom, double x, double shoulder, bool closed)
    {
        _shaped = true; _notched = true;
        _w = w; _h = h; _top = ear; _bottom = bottom; _x = x; _shoulder = shoulder; _closed = closed;
        if (Opacity > 0) Sync();
    }

    void Sync()
    {
        if (!_shaped) return;
        bool changed = _notched ? Path.Notch(_w, _h, _top, _bottom, _x, _shoulder, _closed) : Path.Body(_x, _w, _h, _top, _top);
        if (changed) InvalidateVisual();
    }

    /// <summary>Opacidade da pílula e do balão neste quadro. Não inscreve consumidor: roda de dentro do Step da ilha.</summary>
    public void Show(double mini, double banner)
    {
        _mini = mini; _banner = banner;
        ApplyOpacity();
    }

    void ApplyOpacity()
    {
        if (_mini <= 0) _unseen = true;
        double o = Math.Clamp(Flash > 0 ? Math.Max(_mini, _banner) : _mini, 0, 1);
        if (Opacity != o)
        {
            Opacity = o;
            if (o <= 0) MotionHost.Detach(this);
        }
        if (o > 0) Sync();
        if (Flash > 0) InvalidateVisual();      // o trilho some ou aparece conforme a pílula, por baixo do clarão
    }

    public void Set(LiveKind kind, double value, double seconds, bool animate, bool smooth)
    {
        if (kind == LiveKind.None) { Clear(animate); return; }
        value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        _seconds = seconds; _smooth = smooth;
        if (kind != _kind)
        {
            _kind = kind; _value = value;
            Put(OffsetProperty, 0); Put(LapProperty, 0); Put(PresenceProperty, 1);
            Put(SweepProperty, animate ? 0 : 1);
            if (animate) MotionEngine.To(this, SweepProperty, 1, Tz.Springs.EdgeSweep);
            InvalidateVisual();
        }
        else
        {
            // Voltando da ilha aberta, o valor velho não corre até o novo: a borda já aparece no lugar. No recolhimento
            // instantâneo a pílula já está opaca neste ponto, por isso a marca e não a opacidade.
            Follow(value, animate && !_unseen);
            if (!animate) { Put(SweepProperty, 1); Put(PresenceProperty, 1); }
        }
        _unseen = _mini <= 0;
        Redraw();
        if (Driving) MotionHost.Attach(this); else MotionHost.Detach(this);
    }

    void Follow(double value, bool animate)
    {
        double step = value - _value;
        if (!animate)
        {
            Put(OffsetProperty, 0); Put(LapProperty, 0);
            if (step != 0) InvalidateVisual();
        }
        else if (_value > 1 - Tz.Edge.Wrap && value < Tz.Edge.Wrap)
        {
            // Virou a volta: a anterior fica de fantasma e apaga enquanto a nova começa.
            Put(OffsetProperty, 0); Put(LapProperty, 1);
            MotionEngine.To(this, LapProperty, 0, Tz.Springs.EdgeLap);
            InvalidateVisual();
        }
        else if (Math.Abs(step) > Math.Max(Tz.Edge.Leap, Tz.Edge.LeapSeconds / Math.Max(1, _seconds)))
        {
            Put(OffsetProperty, Math.Clamp(Offset - step, -1, 1));   // a ponta continua onde estava e a mola a leva
            MotionEngine.To(this, OffsetProperty, 0, Tz.Springs.EdgeOffset);
        }
        _value = value;
    }

    public void Clear(bool animate)
    {
        MotionHost.Detach(this);
        bool had = _kind != LiveKind.None;
        _kind = LiveKind.None;
        // Sem ninguém vendo não há o que apagar aos poucos: um trilho velho piscaria ao recolher.
        if (animate && Opacity > 0)
        {
            if (had) MotionEngine.To(this, PresenceProperty, 0, Tz.Springs.Fade);
        }
        else { Put(PresenceProperty, 0); Put(LapProperty, 0); }
    }

    /// <summary>Fim natural: a borda inteira acende e apaga. Não depende do relógio, que já pode ter sido zerado.</summary>
    public void Finish()
    {
        Put(FlashProperty, 1);
        MotionEngine.To(this, FlashProperty, 0, Tz.Springs.EdgeFlash);
    }

    /// <summary>Estado final na hora (modo --shot).</summary>
    public void Settle()
    {
        Put(SweepProperty, 1); Put(OffsetProperty, 0); Put(LapProperty, 0); Put(FlashProperty, 0);
        Put(PresenceProperty, _kind == LiveKind.None ? 0 : 1);
        InvalidateVisual();
    }

    /// <summary>Solta o relógio e as molas (janela fechando).</summary>
    public void Stop()
    {
        _kind = LiveKind.None;
        MotionHost.Detach(this);
        Settle();
    }

    // Só grava quando muda ou há mola em voo: o tique de 4 Hz não precisa reescrever o que já está lá.
    void Put(DependencyProperty property, double value)
    {
        if ((double)GetValue(property) != value || MotionEngine.IsAnimating(this, property))
            MotionEngine.Jump(this, property, value);
    }

    void Redraw()
    {
        if (Math.Abs(Shown * Path.Length - _drawn) > Tz.Edge.Move) InvalidateVisual();
    }

    // Relógio lento (menos de ~2 DIP/s) não precisa de 30 quadros: o tique do foco basta.
    bool Driving => _kind != LiveKind.None && _smooth && Source != null && Opacity > 0 && _seconds > 0
        && Path.Length / _seconds > Tz.Edge.Smooth;

    public bool Step(double dt)
    {
        if (!Driving) return false;
        double value = Source!(_kind);
        if (!double.IsFinite(value)) return false;
        value = Math.Clamp(value, 0, 1);
        // Voltar (virada, zerar) fica para o tique: daqui de dentro não se inscreve outra mola no relógio.
        if (value >= _value) { _value = value; Redraw(); }
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double len = Path.Length;
        if (len <= 0) return;
        _drawn = Shown * len;
        // No clarão sobre o balão o elemento fica mais opaco que a pílula: o trilho continua no tom dela.
        double alpha = Math.Clamp(Presence, 0, 1) * (Flash > 0 && Opacity > 0 ? Math.Clamp(_mini / Opacity, 0, 1) : 1);
        if (alpha > 0)
        {
            dc.PushOpacity(alpha);
            double sweep = Math.Clamp(Sweep, 0, 1);
            // As duas formas são simétricas, então a metade do contorno é o meio da base. As medidas daqui são por lado.
            double mid = len / 2, head = sweep * (mid + Tz.Edge.Comet);
            double reach = sweep >= 1 ? mid : Math.Min(head, mid);
            Line(dc, _track, mid - reach, mid + reach, null, Track);
            if (Lap > 0)
            {
                dc.PushOpacity(Math.Clamp(Lap, 0, 1));
                Line(dc, _ghost, 0, len, Halo, Core);
                dc.Pop();
            }
            double lit = Math.Min(_drawn / 2, reach);
            if (lit > .01)
            {
                Line(dc, _lit, mid - lit, mid + lit, Halo, Core);
                _tipL.Draw(dc, Path, mid, lit, -1);
                _tipR.Draw(dc, Path, mid, lit, 1);
            }
            if (sweep < 1)
            {
                // Ao sair pelo fim a luz se apaga no lugar, em vez de encolher contra a ponta.
                dc.PushOpacity(Math.Clamp((mid + Tz.Edge.Comet - head) / Tz.Edge.Comet, 0, 1));
                _sparkL.Draw(dc, Path, mid, Math.Min(head, mid), -1);
                _sparkR.Draw(dc, Path, mid, Math.Min(head, mid), 1);
                dc.Pop();
            }
            dc.Pop();
        }
        if (Flash > 0)
        {
            dc.PushOpacity(Math.Clamp(Flash, 0, 1));
            Line(dc, _flash, 0, len, Halo, Core);
            foreach (var pen in Halo) dc.DrawGeometry(null, pen, _flash);
            dc.DrawGeometry(null, Bright, _flash);
            dc.Pop();
        }
    }

    void Line(DrawingContext dc, StreamGeometry shape, double from, double to, Pen[]? halo, Pen core)
    {
        if (to - from <= .01) return;
        using (var ctx = shape.Open()) Path.Trace(ctx, from, to);
        if (halo != null) foreach (var pen in halo) dc.DrawGeometry(null, pen, shape);
        dc.DrawGeometry(null, core, shape);
    }
}
