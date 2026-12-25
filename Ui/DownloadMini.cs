using System.Windows.Interop;

namespace TzOrbity;

/// <summary>
/// A mini ilha do download: uma bolinha ao lado da pílula, com a porcentagem no meio e o andamento na borda. Sai da ilha
/// esticando um pescoço, como a própria ilha ao descolar do topo, e volta para dentro quando o arquivo termina. Sem saber o
/// tamanho final, mostra uma seta e uma luz que dá voltas: nunca inventa um número.
/// </summary>
internal sealed class DownloadDot : FrameworkElement, IFrameSink
{
    /// <summary>Folga em volta da bolinha (DIP) e quanto a janela entra por baixo da pílula, onde o pescoço nasce.</summary>
    internal const double Pad = 12, Slow = .72, Leave = .3, Turn = 1.5;
    static readonly Color Ink = ((SolidColorBrush)K.Sky).Color, Done = ((SolidColorBrush)K.Green).Color;
    static readonly Typeface Face = new(K.FontSemi, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    static readonly Geometry Arrow = Fixed(Geometry.Parse(Ico.Path("download"))), Tick = Fixed(Geometry.Parse(Ico.Path("check")));
    static readonly Style2 Running = new(Ink), Finished = new(Done);
    static T Fixed<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>As canetas de um andamento: de fora para dentro, o brilho lê como degradê, igual à borda do timer.</summary>
    sealed class Style2
    {
        public readonly Pen[] Halo; public readonly Pen Track, Core, Bright;
        public Style2(Color ink)
        {
            Pen Make(Color c, double alpha, double wide) => Fixed(new Pen(Fixed(new SolidColorBrush(c with { A = (byte)Math.Round(255 * alpha) })), wide) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            Halo = new[] { Make(ink, .05, 11), Make(ink, .07, 8), Make(ink, .11, 5.6) };
            Track = Make(ink, .24, 2); Core = Make(ink, 1, 2.6); Bright = Make(FK.Lerp(ink, Colors.White, .6), 1, 1.3);
        }
    }

    double _size = 32, _rest = 8;
    bool _left, _live, _known, _done, _leaving, _still = true, _calm;
    double _t = 99, _out, _spin, _doneFor = 99;
    readonly Spring _level = new Spring(0).Tune(.0005);
    Brush _fill = K.Bg;
    Pen? _rim;
    FormattedText? _text;
    string _said = "";

    public DownloadDot() { SnapsToDevicePixels = false; _level.Snap(0); }

    /// <summary>Terminou de voltar para dentro da ilha.</summary>
    public event Action? Gone;
    public bool Leaving => _leaving;
    /// <summary>O que está escrito agora: a porcentagem, ou vazio com a seta ou o sinal de pronto.</summary>
    internal string Said => _known && !_done ? _said : "";
    internal double Level => _level.Value;
    /// <summary>Parada na tela, só a luz girando não precisa de todo quadro.</summary>
    public double MinInterval => _t >= Born && !_leaving && _level.Settled && _doneFor > .6 ? 1 / 30.0 : 0;
    static double Born => (Goo.Pull + Goo.Settle) / Slow;

    public void Fit(double size, double rest, bool left)
    {
        if (_size == size && _rest == rest && _left == left) return;
        (_size, _rest, _left, _text) = (size, rest, left, null);
        InvalidateVisual();
    }

    public void Dress(Brush fill, Brush? rim)
    {
        if (_fill is SolidColorBrush a && fill is SolidColorBrush b && a.Color == b.Color && ReferenceEquals(_rim?.Brush, rim)) return;
        _fill = fill; _rim = rim == null ? null : new Pen(rim, .8);
        InvalidateVisual();
    }

    /// <summary>Sai da ilha. Sem animação, já aparece no lugar.</summary>
    public void Enter(bool animate)
    {
        _leaving = false; _out = 0;
        _t = animate ? 0 : 99;
        _still = !animate;
        Wake();
    }

    /// <summary>Volta para dentro da ilha.</summary>
    public void Exit(bool animate)
    {
        if (_leaving) return;
        if (!animate) { Halt(); Gone?.Invoke(); return; }
        _leaving = true; _out = 0;
        Wake();
    }

    /// <param name="progress">0 a 1; null = o navegador não disse o tamanho.</param>
    /// <param name="calm">Sem a luz girando (economia, jogo ou animações desligadas).</param>
    public void Set(double? progress, bool done, bool animate, bool calm)
    {
        bool first = !_live;
        _live = true; _calm = calm;
        if (done && !_done) { _doneFor = animate ? 0 : 99; }
        if (!done) _doneFor = 99;
        // A porcentagem só anda para trás se for outro download.
        double to = done ? 1 : Math.Clamp(progress ?? 0, 0, 1);
        bool was = _known;
        _known = progress != null || done && _known; _done = done;
        if (!animate || first || to < _level.Value - .02 && !done) _level.Snap(to);
        else if (Math.Abs(_level.Target - to) > .0001) _level.Glide(to, done ? .35 : was ? .7 : .5);
        InvalidateVisual();
        Wake();
    }

    public void Forget() { _live = _known = _done = false; _level.Snap(0); _said = ""; _text = null; }

    public void Halt() { MotionHost.Detach(this); _leaving = false; _t = 99; }

    bool Moving => _t < Born || _leaving || !_level.Settled || _doneFor < .6 || !_known && !_done && !_calm;
    void Wake() { if (Moving) MotionHost.Attach(this); InvalidateVisual(); }

    public bool Step(double dt)
    {
        _t = Math.Min(99, _t + dt); _doneFor = Math.Min(99, _doneFor + dt); _spin = (_spin + dt / Turn) % 1;
        _level.Step(dt);
        InvalidateVisual();
        if (_leaving && (_out += dt) >= Leave) { Halt(); Dispatcher.InvokeAsync(() => Gone?.Invoke()); return false; }
        return Moving;
    }

    /// <summary>Folha de quadros: <paramref name="t"/> segundos depois de sair da ilha, ou de começar a voltar.</summary>
    internal void Shot(double? progress, bool done, double t = 99, bool leaving = false, double spin = .1, double doneFor = 99)
    {
        Halt();
        (_live, _known, _done, _t, _leaving, _out, _spin, _doneFor, _still) = (true, progress != null, done, leaving ? 99 : t, leaving, leaving ? t : 0, spin, doneFor, t >= 99);
        _level.Snap(done ? 1 : progress ?? 0);
        InvalidateVisual();
    }

    /// <summary>Distância até a pílula, tempo desde que o pescoço rompeu (negativo = inteiro) e o quanto o conteúdo aparece.</summary>
    internal (double Gap, double Age, double Shown) Pose()
    {
        if (_leaving)
        {
            double u = Goo.Ease(_out / Leave);
            return (_rest + (-_size - _rest) * u * u, 99, 1 - Goo.Ease(_out / (Leave * .45)));
        }
        if (_still || _t >= Born) return (_rest, 99, 1);
        var (gap, age) = Goo.Split(_t * Slow, -_size, _rest);
        return (gap, age, Goo.Ease((_t * Slow - Goo.Pull * .8) / .18));
    }

    /// <summary>Centro da bolinha parada.</summary>
    internal Point Middle => new(_left ? Pad + _size / 2 : _size / 2 + _rest + _size / 2, Pad + _size / 2);
    internal static Size Room(double size, double rest) => new(size / 2 + rest + size + Pad, size + 2 * Pad);

    protected override Size MeasureOverride(Size available) => Room(_size, _rest);
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        !_leaving && (p.HitPoint - Middle).Length <= _size / 2 + 1 ? new PointHitTestResult(this, p.HitPoint) : null;

    protected override void OnRender(DrawingContext dc)
    {
        if (!_live) return;
        var (gap, age, shown) = Pose();
        double r = _size / 2, y = Pad + r, wall = r, whole = Room(_size, _rest).Width;
        double x = wall + gap + r;                      // tudo é pensado com a pílula à esquerda; do outro lado, espelha
        double cx = _left ? whole - x : x;

        if (_left) dc.PushTransform(new ScaleTransform(-1, 1, whole / 2, 0));
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = shape.Open())
        {
            Goo.Body(ctx, new Rect(x - r, y - r, _size, _size), r);
            if (_leaving)
            {
                // De volta, o pescoço engrossa enquanto ela chega.
                double near = r * Goo.Ease(1 - gap / Math.Max(1, _rest));
                if (gap > .5 && gap < _rest - .5 && near > 1) Goo.Neck(ctx, wall, Math.Max(wall + .5, x - r), y, near);
            }
            else if (age < 0) { if (gap > 0) Goo.Neck(ctx, wall, x - r, y, r * .86); }
            else { Goo.Tip(ctx, wall, y, r * .86, 1, age); Goo.Tip(ctx, x - r, y, r * .86, -1, age); }
        }
        shape.Freeze();
        dc.DrawGeometry(_fill, null, shape);
        if (_left) dc.Pop();
        if (shown <= .01) return;

        var middle = new Point(cx, y);
        dc.PushOpacity(shown);
        if (_rim != null) dc.DrawEllipse(null, _rim, middle, r - .4, r - .4);
        Ring(dc, middle, r - 2.6);
        Center(dc, middle);
        dc.Pop();
    }

    void Ring(DrawingContext dc, Point at, double r)
    {
        var look = _done ? Finished : Running;
        dc.DrawEllipse(null, look.Track, at, r, r);
        double from = 0, sweep = _level.Value;
        if (!_known && !_done) { if (_calm) return; from = _spin; sweep = .2 + .08 * Math.Sin(_spin * 2 * Math.PI); }
        if (sweep <= .004) return;
        dc.PushClip(Fixed(new EllipseGeometry(at, _size / 2 - .5, _size / 2 - .5)));
        var arc = Arc(at, r, from, sweep);
        foreach (var pen in look.Halo) dc.DrawGeometry(null, pen, arc);
        dc.DrawGeometry(null, look.Core, arc);
        dc.DrawGeometry(null, look.Bright, arc);
        dc.Pop();
    }

    static Geometry Arc(Point at, double r, double from, double sweep)
    {
        if (sweep >= .999) return Fixed(new EllipseGeometry(at, r, r));
        Point On(double turn) => new(at.X + r * Math.Sin(turn * 2 * Math.PI), at.Y - r * Math.Cos(turn * 2 * Math.PI));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(On(from), false, false);
            ctx.ArcTo(On(from + sweep), new Size(r, r), 0, sweep > .5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    void Center(DrawingContext dc, Point at)
    {
        if (_done || !_known)
        {
            double pop = _done ? Goo.Bounce(_doneFor) : 1, k = _size * (_done ? .46 : .4) / 24 * Math.Max(.01, pop);
            var pen = new Pen(_done ? K.Green : K.Fg, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, at.X - 12 * k, at.Y - 12 * k));
            dc.DrawGeometry(null, pen, _done ? Tick : Arrow);
            dc.Pop();
            return;
        }
        string now = ((int)Math.Floor(_level.Value * 100 + .001)).ToString(CultureInfo.InvariantCulture) + "%";
        if (now != _said || _text == null)
        {
            _said = now;
            _text = new FormattedText(now, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, _size * .31, K.Fg, null, TextFormattingMode.Ideal, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            _text.SetFontSize(_size * .22, now.Length - 1, 1);
        }
        var ink = _text.BuildGeometry(new Point()).Bounds;
        dc.DrawText(_text, new Point(at.X - ink.X - ink.Width / 2, at.Y - ink.Y - ink.Height / 2));
    }
}

/// <summary>A janela da bolinha: do tamanho dela, sem ativação e logo abaixo da ilha. O clique só vale em cima do círculo.</summary>
internal sealed class DownloadMini : Window
{
    public DownloadDot Dot { get; } = new() { Cursor = Cursors.Hand };
    public IntPtr Handle { get; private set; }
    (int X, int Y, int W, int H) _at;

    public DownloadMini()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Focusable = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
        Title = "TzOrbity: download"; Content = Dot; Width = Height = 1;
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, Native.GetWindowLong(Handle, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }

    /// <summary>Põe a janela no lugar, em pixels do sistema, com a ilha por cima.</summary>
    public void Put(IntPtr island, double x, double y, Size room, double dpi)
    {
        var at = ((int)Math.Round(x), (int)Math.Round(y), (int)Math.Ceiling(room.Width * dpi), (int)Math.Ceiling(room.Height * dpi));
        bool shown = IsVisible;
        if (shown && at == _at) return;
        _at = at;
        Width = room.Width; Height = room.Height;
        if (!shown) Show();
        Native.SetWindowPos(Handle, island, at.Item1, at.Item2, at.Item3, at.Item4, Native.SWP_NOACTIVATE);
    }
}
