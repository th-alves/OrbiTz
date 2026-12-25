using System.Windows.Interop;

namespace TzOrbity;

/// <summary>
/// A mini ilha do download: uma cápsula curta ao lado da pílula, com a porcentagem, quanto já baixou de quanto e o andamento na
/// borda. Sai da ilha como uma gota, esticando um pescoço, e se abre depois de romper; no fim fecha e volta para dentro. Sem
/// saber o tamanho final, mostra uma seta, o que já baixou e uma luz que dá voltas: nunca inventa um número.
/// </summary>
internal sealed class DownloadDot : FrameworkElement, IFrameSink
{
    /// <summary>Folga em volta da cápsula (DIP) e quanto a janela entra por baixo da pílula, onde o pescoço nasce.</summary>
    internal const double Pad = 12, Slow = .72, Leave = .42, Turn = 1.9, Open = .3;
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
    long _bytes, _total;
    readonly Spring _level = new Spring(0).Tune(.0005), _wide = new Spring(32).Tune(.05);
    Brush _fill = K.Bg;
    Pen? _rim;
    string _said = "";

    public DownloadDot() { SnapsToDevicePixels = false; _level.Snap(0); }

    /// <summary>Terminou de voltar para dentro da ilha.</summary>
    public event Action? Gone;
    public bool Leaving => _leaving;
    /// <summary>O que está escrito agora: a porcentagem, ou vazio com a seta ou o sinal de pronto.</summary>
    internal string Said => _known && !_done ? _said : "";
    internal double Level => _level.Value;
    /// <summary>Parada na tela, só a luz girando não precisa de todo quadro.</summary>
    public double MinInterval => _t >= Born && !_leaving && _level.Settled && _wide.Settled && _doneFor > .6 ? 1 / 30.0 : 0;
    static double Born => (Goo.Pull + Math.Max(Goo.Settle, Open)) / Slow;
    /// <summary>Largura da cápsula aberta, para o que ela mostra agora.</summary>
    internal double Wide => _wide.Target;

    public void Fit(double size, double rest, bool left)
    {
        if (_size == size && _rest == rest && _left == left) return;
        (_size, _rest, _left) = (size, rest, left);
        _wide.Snap(Need());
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
    /// <param name="bytes">O que já chegou.</param>
    /// <param name="total">Tamanho final; 0 = não se sabe.</param>
    /// <param name="calm">Sem a luz girando (economia, jogo ou animações desligadas).</param>
    public void Set(double? progress, long bytes, long total, bool done, bool animate, bool calm)
    {
        bool first = !_live;
        _live = true; _calm = calm;
        if (done && !_done) { _doneFor = animate ? 0 : 99; }
        if (!done) _doneFor = 99;
        // A porcentagem só anda para trás se for outro download.
        if (!done) (_bytes, _total) = (bytes, progress == null ? 0 : total);
        double to = done ? 1 : Math.Clamp(progress ?? 0, 0, 1);
        bool was = _known;
        _known = progress != null || done && _known; _done = done;
        if (!animate || first || to < _level.Value - .02 && !done) _level.Snap(to);
        else if (Math.Abs(_level.Target - to) > .0001) _level.Glide(to, done ? .35 : was ? .7 : .5);
        double wide = Need();
        if (!animate || first) _wide.Snap(wide);
        else if (Math.Abs(_wide.Target - wide) > .5) _wide.Glide(wide, .35);
        InvalidateVisual();
        Wake();
    }

    public void Forget() { _live = _known = _done = false; _level.Snap(0); _said = ""; _bytes = _total = 0; }

    public void Halt() { MotionHost.Detach(this); _leaving = false; _t = 99; }

    bool Moving => _t < Born || _leaving || !_level.Settled || !_wide.Settled || _doneFor < .6 || !_known && !_done && !_calm;
    void Wake() { if (Moving) MotionHost.Attach(this); InvalidateVisual(); }

    public bool Step(double dt)
    {
        _t = Math.Min(99, _t + dt); _doneFor = Math.Min(99, _doneFor + dt); _spin = (_spin + dt / Turn) % 1;
        _level.Step(dt); _wide.Step(dt);
        InvalidateVisual();
        if (_leaving && (_out += dt) >= Leave) { Halt(); Dispatcher.InvokeAsync(() => Gone?.Invoke()); return false; }
        return Moving;
    }

    /// <summary>Folha de quadros: <paramref name="t"/> segundos depois de sair da ilha, ou de começar a voltar.</summary>
    internal void Shot(double? progress, bool done, long bytes, long total, double t = 99, bool leaving = false, double spin = .1, double doneFor = 99)
    {
        Halt();
        (_live, _known, _done, _t, _leaving, _out, _spin, _doneFor, _still) = (true, progress != null, done, leaving ? 99 : t, leaving, leaving ? t : 0, spin, doneFor, t >= 99);
        (_bytes, _total) = (bytes, progress == null ? 0 : total);
        _level.Snap(done ? 1 : progress ?? 0); _wide.Snap(Need());
        InvalidateVisual();
    }

    /// <summary>
    /// Distância até a pílula, tempo desde que o pescoço rompeu (negativo = inteiro), o quanto o conteúdo aparece e o quanto a
    /// cápsula está aberta (0 = gota redonda).
    /// </summary>
    internal (double Gap, double Age, double Shown, double Open) Pose()
    {
        if (_leaving)
        {
            double u = Goo.Ease((_out - Leave * .35) / (Leave * .65));
            return (_rest + (-_size - _rest) * u * u, 99, 1 - Goo.Ease(_out / (Leave * .3)), 1 - Goo.Ease(_out / (Leave * .6)));
        }
        if (_still || _t >= Born) return (_rest, 99, 1, 1);
        var (gap, age) = Goo.Split(_t * Slow, -_size, _rest);
        double open = Goo.Ease(age / Open);
        return (gap, age, Goo.Ease((age - Open * .3) / (Open * .6)), open);
    }

    /// <summary>A cápsula parada e aberta.</summary>
    internal Rect Body => new(_left ? Room(_size, _rest).Width - _size / 2 - _rest - Wide : _size / 2 + _rest, Pad, Wide, _size);
    /// <summary>O maior espaço que ela pode ocupar: a janela não muda de tamanho com o texto.</summary>
    internal static Size Room(double size, double rest) => new(size / 2 + rest + Widest(size) + Pad, size + 2 * Pad);
    static double Widest(double size) => size * 6.5;

    protected override Size MeasureOverride(Size available) => Room(_size, _rest);
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        !_leaving && Rect.Inflate(Body, 1, 1).Contains(p.HitPoint) ? new PointHitTestResult(this, p.HitPoint) : null;

    protected override void OnRender(DrawingContext dc)
    {
        if (!_live) return;
        var (gap, age, shown, open) = Pose();
        double r = _size / 2, y = Pad + r, wall = r, whole = Room(_size, _rest).Width;
        double x = wall + gap, wide = _size + (_wide.Value - _size) * open;      // tudo é pensado com a pílula à esquerda; do outro lado, espelha
        var body = new Rect(_left ? whole - x - wide : x, Pad, wide, _size);

        if (_left) dc.PushTransform(new ScaleTransform(-1, 1, whole / 2, 0));
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = shape.Open())
        {
            Goo.Body(ctx, new Rect(x, Pad, wide, _size), r);
            if (_leaving)
            {
                // De volta, o pescoço engrossa enquanto ela chega.
                double near = r * Goo.Ease(1 - gap / Math.Max(1, _rest));
                if (gap > .5 && gap < _rest - .5 && near > 1) Goo.Neck(ctx, wall, Math.Max(wall + .5, x), y, near);
            }
            else if (age < 0) { if (gap > 0) Goo.Neck(ctx, wall, x, y, r * .86); }
            else { Goo.Tip(ctx, wall, y, r * .86, 1, age); Goo.Tip(ctx, x, y, r * .86, -1, age); }
        }
        shape.Freeze();
        dc.DrawGeometry(_fill, null, shape);
        if (_left) dc.Pop();
        if (shown <= .01) return;

        dc.PushOpacity(shown);
        dc.PushClip(Fixed(new RectangleGeometry(Rect.Inflate(body, -.5, -.5), r - .5, r - .5)));
        Ring(dc, Rect.Inflate(body, -2.6, -2.6));
        // O conteúdo já nasce no lugar final e a cápsula se abre sobre ele.
        Inside(dc, _left ? body.Right - _wide.Value : body.X, y, _wide.Value);
        dc.Pop();
        if (_rim != null) dc.DrawRoundedRectangle(null, _rim, Rect.Inflate(body, -.4, -.4), r - .4, r - .4);
        dc.Pop();
    }

    void Ring(DrawingContext dc, Rect at)
    {
        var look = _done ? Finished : Running;
        dc.DrawRoundedRectangle(null, look.Track, at, at.Height / 2, at.Height / 2);
        double from = 0, sweep = _level.Value;
        if (!_known && !_done) { if (_calm) return; from = _spin; sweep = .2 + .06 * Math.Sin(_spin * 2 * Math.PI); }
        if (sweep <= .004) return;
        var arc = Arc(at, from, sweep);
        foreach (var pen in look.Halo) dc.DrawGeometry(null, pen, arc);
        dc.DrawGeometry(null, look.Core, arc);
        dc.DrawGeometry(null, look.Bright, arc);
    }

    /// <summary>Um trecho do contorno da cápsula, em voltas, a partir do meio do topo e no sentido do relógio.</summary>
    internal static Geometry Arc(Rect at, double from, double sweep)
    {
        double r = at.Height / 2, flat = Math.Max(0, at.Width - at.Height), bend = Math.PI * r, all = 2 * flat + 2 * bend;
        if (sweep >= .999) return Fixed(new RectangleGeometry(at, r, r));
        double[] ends = { flat / 2, flat / 2 + bend, flat * 1.5 + bend, flat * 1.5 + 2 * bend, all };
        Point On(double s)
        {
            s %= all;
            if (s <= ends[0]) return new(at.X + at.Width / 2 + s, at.Top);
            if (s <= ends[1]) { double a = (s - ends[0]) / r; return new(at.Right - r + r * Math.Sin(a), at.Top + r - r * Math.Cos(a)); }
            if (s <= ends[2]) return new(at.Right - r - (s - ends[1]), at.Bottom);
            if (s <= ends[3]) { double a = (s - ends[2]) / r; return new(at.Left + r - r * Math.Sin(a), at.Bottom - r + r * Math.Cos(a)); }
            return new(at.Left + r + (s - ends[3]), at.Top);
        }
        double now = from % 1 * all, end = now + sweep * all;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(On(now), false, false);
            for (int lap = 0; lap < 2 && now < end; lap++)
                for (int i = 0; i < ends.Length && now < end; i++)
                {
                    double stop = Math.Min(end, lap * all + ends[i]);
                    if (stop <= now + 1e-6) continue;
                    if (i is 1 or 3) ctx.ArcTo(On(stop), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
                    else ctx.LineTo(On(stop), true, true);
                    now = stop;
                }
        }
        g.Freeze();
        return g;
    }

    // ---------------- O que está escrito ----------------

    /// <summary>Numa ilha baixa não cabem duas linhas legíveis: fica tudo em uma.</summary>
    bool Flat => _size < 30;
    double Side => _size * (Flat ? .46 : .4);
    double Between => _size * .22;

    FormattedText Write(string text, double size, Brush ink) =>
        new(text, Br, FlowDirection.LeftToRight, Face, size, ink, null, TextFormattingMode.Ideal, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    static readonly CultureInfo Br = new("pt-BR");

    /// <summary>Porcentagem, com o sinal menor.</summary>
    FormattedText Percent(string text)
    {
        var t = Write(text, _size * .4, K.Fg);
        t.SetFontSize(_size * .29, text.Length - 1, 1);
        return t;
    }

    (string Top, string Under) Lines()
    {
        if (_done) return ("Pronto", _total > 0 ? Amount(_total, false) : _bytes > 0 ? Amount(_bytes, false) : "");
        return _known && _total > 0 ? (Amount(_level.Value * _total, true), "de " + Amount(_total, false)) : (Amount(_bytes, true), "");
    }

    /// <summary>Tamanho curto. <paramref name="moving"/>: o número está andando e mantém a casa decimal, para o texto não pular.</summary>
    internal static string Amount(double bytes, bool moving)
    {
        string[] units = { "KB", "MB", "GB", "TB" };
        double v = Math.Max(0, bytes) / 1024;
        int i = 0;
        while (v >= 999.5 && i < units.Length - 1) { v /= 1024; i++; }
        return v.ToString(i == 0 || v >= 99.95 || i == 1 && v >= 9.95 ? "0" : moving ? "0.0" : "0.#", Br) + " " + units[i];
    }

    double Upper => Flat ? Math.Max(10, _size * .4) : _size * .3;
    double Lower => Flat ? Upper : _size * .275;

    /// <summary>Largura para o que ela diz, com lugar guardado para os números crescerem sem a cápsula tremer.</summary>
    double Need()
    {
        double lead = _done || !_known ? _size * .46 : Percent("88%").WidthIncludingTrailingWhitespace;
        var (top, under) = Lines();
        double a = Math.Max(Write(top, Upper, K.Fg).Width, _done ? 0 : Write("888 MB", Upper, K.Fg).Width), b = under == "" ? 0 : Write(under, Lower, K.Fg).Width;
        double text = Flat ? a + (b > 0 ? b + _size * .16 : 0) : Math.Max(a, b);
        return Math.Round(Math.Min(Widest(_size), 2 * Side + lead + Between + text));
    }

    void Inside(DrawingContext dc, double x, double y, double wide)
    {
        x += Side;
        double lead;
        if (_done || !_known)
        {
            lead = _size * .46;
            double pop = _done ? Goo.Bounce(_doneFor) : 1, k = lead / 24 * Math.Max(.01, pop), cx = x + lead / 2;
            var pen = new Pen(_done ? K.Green : K.Fg, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, cx - 12 * k, y - 12 * k));
            dc.DrawGeometry(null, pen, _done ? Tick : Arrow);
            dc.Pop();
            _said = "";
        }
        else
        {
            _said = ((int)Math.Floor(_level.Value * 100 + .001)).ToString(CultureInfo.InvariantCulture) + "%";
            lead = Percent("88%").WidthIncludingTrailingWhitespace;
            var number = Percent(_said);
            // Alinhado ao texto do lado: 9% e 42% terminam no mesmo ponto.
            dc.DrawText(number, new Point(x + lead - number.WidthIncludingTrailingWhitespace, y - Middle(number)));
        }
        x += lead + Between;
        var (top, under) = Lines();
        FormattedText first = Write(top, Upper, K.Fg);
        if (under == "") { dc.DrawText(first, new Point(x, y - Middle(first))); return; }
        FormattedText second = Write(under, Lower, Soft);
        if (Flat)
        {
            dc.DrawText(first, new Point(x, y - Middle(first)));
            dc.DrawText(second, new Point(x + first.Width + _size * .16, y - Middle(second)));
            return;
        }
        double half = _size * .175;
        dc.DrawText(first, new Point(x, y - half - Middle(first)));
        dc.DrawText(second, new Point(x, y + half - Middle(second)));
    }
    static readonly Brush Soft = Fixed(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)));

    /// <summary>Do topo do texto até o meio dos números: é por ele que o olho alinha.</summary>
    static double Middle(FormattedText text) => text.Baseline - text.Height * .3;
}

/// <summary>A janela da mini ilha: sem ativação e logo abaixo da ilha. O clique só vale em cima da cápsula.</summary>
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
        ScreenCapture.Watch(this);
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
