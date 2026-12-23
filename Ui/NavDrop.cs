namespace TzIsland;

/// <summary>
/// O destaque das barras de navegação, em forma de gota: a cabeça vai na frente, a cauda numa mola mais lenta, e o corpo
/// entre as duas afina até a cauda. Parada, é um retângulo arredondado.
/// </summary>
internal sealed class NavDrop : FrameworkElement, IFrameSink
{
    static readonly Brush Fill = new LinearGradientBrush(new GradientStopCollection { K.AccentStop(0x4D, 0), K.AccentStop(0x1A, 1) },
        new Point(0, 0), new Point(1, 0));
    static readonly Pen Edge = new(K.AccentGlow, 1);

    readonly Spring _head = new Spring(0).Tune(.05, .2), _tail = new Spring(0).Tune(.05, .2);
    readonly StreamGeometry _shape = new();

    /// <summary>Largura da gota; NaN = a do elemento.</summary>
    public double BlobWidth { get; init; } = double.NaN;
    public double BlobHeight { get; init; } = 32;
    public double Radius { get; init; } = 11;
    /// <summary>Quanto a cauda pode afinar de cada lado.</summary>
    public double Inset { get; init; } = 10;

    /// <summary>Topo da ponta que lidera e da que segue.</summary>
    public double Head => _head.Value;
    public double Tail => _tail.Value;
    public bool Placed { get; private set; }
    public event Action? Moved;

    public NavDrop() => IsHitTestVisible = false;

    public void To(double y, bool animate)
    {
        if (!double.IsFinite(y)) return;
        if (!animate || !Placed) { _head.Snap(y); _tail.Snap(y); }
        else { _head.To(y, 0, Tz.Springs.DropHead); _tail.To(y, 0, Tz.Springs.DropTail); }
        Placed = true;
        if (_head.Settled && _tail.Settled) { MotionHost.Detach(this); Changed(); }
        else MotionHost.Attach(this);
    }

    public bool Step(double dt)
    {
        _head.Step(dt);
        _tail.Step(dt);
        Changed();
        return !(_head.Settled && _tail.Settled);
    }

    public void Stop()
    {
        MotionHost.Detach(this);
        _head.Snap(_head.Target); _tail.Snap(_tail.Target);
    }

    void Changed()
    {
        InvalidateVisual();
        Moved?.Invoke();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = double.IsNaN(BlobWidth) ? ActualWidth : BlobWidth;
        if (!Placed || width <= 2 || ActualWidth <= 0) return;
        // Meio DIP para dentro: o contorno fica inteiro dentro da caixa dela.
        double left = (ActualWidth - width) / 2 + .5, right = left + width - 1;
        double up = Math.Min(Head, Tail), down = Math.Max(Head, Tail);
        double top = up + .5, bottom = down + BlobHeight - .5;
        double r = Math.Max(0, Math.Min(Radius, Math.Min(width, BlobHeight) / 2 - .5));
        // A ponta de trás afina com a distância e o pescoço fica um pouco mais fino que ela: é o que lê como líquido.
        double thin = Math.Min(Inset, (down - up) * Tz.Edge.Pinch), neck = thin * 1.12;
        double high = Head > Tail ? thin : 0, low = Head < Tail ? thin : 0;     // recuo da ponta de cima e da de baixo
        double mid = Head > Tail ? top + (bottom - top) * .42 : top + (bottom - top) * .58;
        double a = Math.Max(0, (mid - top - r) * .55), b = Math.Max(0, (bottom - r - mid) * .55);
        double tl = left + high, tr = right - high, bl = left + low, br = right - low, nl = left + neck, nr = right - neck;
        double rt = Math.Min(r, (tr - tl) / 2), rb = Math.Min(r, (br - bl) / 2);
        Size upper = new(rt, rt), lower = new(rb, rb);
        using (var ctx = _shape.Open())
        {
            ctx.BeginFigure(new Point(tl + rt, top), true, true);
            ctx.LineTo(new Point(tr - rt, top), true, true);
            ctx.ArcTo(new Point(tr, top + rt), upper, 0, false, SweepDirection.Clockwise, true, true);
            ctx.BezierTo(new Point(tr, top + rt + a), new Point(nr, mid - a), new Point(nr, mid), true, true);
            ctx.BezierTo(new Point(nr, mid + b), new Point(br, bottom - rb - b), new Point(br, bottom - rb), true, true);
            ctx.ArcTo(new Point(br - rb, bottom), lower, 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(bl + rb, bottom), true, true);
            ctx.ArcTo(new Point(bl, bottom - rb), lower, 0, false, SweepDirection.Clockwise, true, true);
            ctx.BezierTo(new Point(bl, bottom - rb - b), new Point(nl, mid + b), new Point(nl, mid), true, true);
            ctx.BezierTo(new Point(nl, mid - a), new Point(tl, top + rt + a), new Point(tl, top + rt), true, true);
            ctx.ArcTo(new Point(tl + rt, top), upper, 0, false, SweepDirection.Clockwise, true, true);
        }
        dc.DrawGeometry(Fill, Edge, _shape);
    }
}
