namespace TzIsland;

/// <summary>
/// Bateria do topo da ilha: uma cápsula de vidro que enche com a carga e traz o número por dentro. O preenchimento é
/// fundo o bastante para o número claro ser lido inteiro em qualquer nível. Carregando, fica verde, ganha um raio e um reflexo passa pelo preenchimento uma vez, ao abrir e
/// a cada mudança. Parada, não pede quadros.
/// </summary>
internal sealed class BatteryPill : FrameworkElement
{
    const double Body = 29, High = 14, Corner = 5;
    const double NubGap = 1, NubWide = 1.5, NubHigh = 5;
    const double Digits = 9, BoltHigh = 8, BoltGap = 1.5;
    const double Deepest = .6;     // opacidade máxima da carga sobre a base escura (ver Depth)
    const double GlintWide = 13, GlintLean = 4, GlintTime = .9;

    static readonly Geometry Bolt = Fixed(Geometry.Parse("M13 2 L5.5 13 H11 L10 22 L18.5 10 H13 Z"));   // caixa da tinta: 13 × 20
    static readonly Geometry BodyShape = Fixed(new RectangleGeometry(new Rect(0, 0, Body, High), Corner, Corner));
    static readonly Geometry RimShape = Fixed(new RectangleGeometry(new Rect(.5, .5, Body - 1, High - 1), Corner - .5, Corner - .5));
    static readonly Geometry GlintShape = Fixed(Geometry.Parse(FormattableString.Invariant(
        $"M{GlintLean},0 H{GlintWide + GlintLean} L{GlintWide},{High} H0 Z")));
    // Volume: luz em cima e peso embaixo, por cima da cor viva do nível.
    static readonly Brush Sheen = Fixed(new LinearGradientBrush(new GradientStopCollection
        { new(Color.FromArgb(0x40, 255, 255, 255), 0), new(Color.FromArgb(0, 255, 255, 255), .5), new(Color.FromArgb(0x24, 0, 0, 0), 1) }, 90));
    static readonly Brush GlintLight = Fixed(new LinearGradientBrush(new GradientStopCollection
        { new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x80, 255, 255, 255), .5), new(Color.FromArgb(0, 255, 255, 255), 1) }, 0));
    static readonly Typeface Face = new(K.FontSemi, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    readonly Spring _level = new Spring(0).Tune(.002), _mix = new Spring(1).Tune(.004),
        _bolt = new Spring(0).Tune(.004), _glint = new Spring(1).Tune(.004);
    readonly MotionLoop _loop;
    readonly RectangleGeometry _full = new();
    readonly TranslateTransform _glintAt = new();
    readonly MatrixTransform _boltAt = new();
    Brush _ink = K.Accent, _track = K.AccentTint(0x33), _oldInk = K.Accent, _oldTrack = K.AccentTint(0x33);
    // O traço usa os pincéis vivos do acento: a caneta não pode congelar.
    readonly Pen _rim = new(K.Accent, 1);
    FormattedText? _text;
    double _textPpd, _textX, _textY, _textW;
    int _percent = -1;
    bool _charging;

    static T Fixed<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public BatteryPill()
    {
        Width = Body + NubGap + NubWide; Height = High;
        IsHitTestVisible = false;
        _loop = new MotionLoop(InvalidateVisual);
        foreach (var s in new[] { _level, _mix, _bolt, _glint }) _loop.Add(s);
        // O acento troca de cor sem trocar de pincel: só este aviso refaz a opacidade da carga.
        Loaded += (_, _) => { Listen(true); InvalidateVisual(); };   // o acento pode ter mudado fora do palco
        Unloaded += (_, _) => { Listen(false); Settle(); };
    }

    bool _listening;

    // Freezable.Changed lança ao remover quem não está inscrito, e Loaded pode vir repetido.
    void Listen(bool on)
    {
        if (_listening == on) return;
        _listening = on;
        if (on) K.Accent.Changed += OnAccent; else K.Accent.Changed -= OnAccent;
    }

    void OnAccent(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>Atualiza a carga. Com <paramref name="animate"/>, o nível corre até o valor novo e a cor faz a passagem.</summary>
    public void Set(int percent, bool charging, Brush ink, Brush track, bool animate)
    {
        percent = Math.Clamp(percent, 0, 100);
        bool plugged = charging && !_charging, moved = percent != _percent;
        if (!moved && charging == _charging && ReferenceEquals(ink, _ink)) return;
        if (moved) { _percent = percent; _text = null; }
        _charging = charging;
        if (!ReferenceEquals(ink, _ink))
        {
            (_oldInk, _oldTrack, _ink, _track) = (_ink, _track, ink, track);
            _mix.Snap(0);
        }
        _level.To(percent / 100.0, 0, Tz.Springs.Settle);
        _mix.To(1, 0, Tz.Springs.Settle);
        _bolt.To(charging ? 1 : 0, 0, Tz.Springs.Content);
        if (animate && (plugged || charging && moved)) Shine();
        if (animate) _loop.Kick(); else Settle();
        InvalidateVisual();
    }

    /// <summary>Ao abrir a ilha: a cápsula enche do zero e, carregando, o reflexo passa.</summary>
    public void Fill()
    {
        if (_percent < 0) return;
        _level.Snap(0);
        _level.To(_percent / 100.0, Tz.Delays.PageIn, Tz.Springs.Settle);
        if (_charging) Shine(.35);
        _loop.Kick();
        InvalidateVisual();
    }

    void Shine(double delay = 0) { _glint.Snap(0); _glint.Glide(1, GlintTime, delay); }

    /// <summary>Vai direto ao estado final e solta o relógio.</summary>
    public void Settle()
    {
        _loop.Stop();
        foreach (var s in (ReadOnlySpan<Spring>)[_level, _mix, _bolt, _glint]) s.Snap(s.Target);
        InvalidateVisual();
    }

    void MakeText()
    {
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_text != null && _textPpd == ppd) return;
        _textPpd = ppd;
        string text = _percent.ToString(CultureInfo.InvariantCulture);
        _text = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, Digits, K.White, null,
            TextFormattingMode.Ideal, ppd);
        // Centro pela tinta dos algarismos, não pela caixa da fonte.
        var ink = _text.BuildGeometry(new Point()).Bounds;
        _textX = ink.X; _textY = Math.Round(((High - ink.Height) / 2 - ink.Y) * ppd) / ppd; _textW = ink.Width;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_percent < 0) return;
        MakeText();
        double full = Body * Math.Clamp(_level.Value, 0, 1), mix = Math.Clamp(_mix.Value, 0, 1);
        dc.PushClip(BodyShape);
        if (mix < 1) Paint(dc, _oldInk, _oldTrack, full);
        if (mix < 1) dc.PushOpacity(mix);
        Paint(dc, _ink, _track, full);
        if (mix < 1) dc.Pop();

        if (_glint.Value is > 0 and < 1)
        {
            _glintAt.X = -GlintWide - GlintLean + (Body + GlintWide + GlintLean) * _glint.Value;
            _full.Rect = new Rect(0, 0, full, High);
            dc.PushClip(_full);
            dc.PushTransform(_glintAt);
            dc.DrawGeometry(GlintLight, null, GlintShape);
            dc.Pop(); dc.Pop();
        }
        dc.Pop();
        if (!ReferenceEquals(_rim.Brush, _ink)) _rim.Brush = _ink;
        dc.PushOpacity(.55);
        dc.DrawGeometry(null, _rim, RimShape);
        dc.Pop();
        Label(dc, _text!);

        var nub = new Rect(Body + NubGap, (High - NubHigh) / 2, NubWide, NubHigh);
        dc.PushOpacity(.55);
        dc.DrawRoundedRectangle(_ink, null, nub, 1, 1);
        dc.Pop();
    }

    static Color _depthOf;
    static double _depth = -1;

    const double SheenAtText = .11;   // quanto o Sheen clareia no topo dos algarismos

    /// <summary>Opacidade da carga em que o número branco ainda tem contraste de 4,5:1: cores claras (lime) descem mais.</summary>
    internal static double Depth(Color ink)
    {
        var b = ((SolidColorBrush)K.CardStrong).Color;
        double depth = Deepest;
        while (depth > .2 && 1.05 / (Light(depth) + .05) < 4.5) depth -= .02;
        return depth;

        double Light(double d) => .2126 * Lit(b.R, ink.R, d) + .7152 * Lit(b.G, ink.G, d) + .0722 * Lit(b.B, ink.B, d);
        static double Lit(double from, double to, double d)
        {
            double v = from + (to - from) * d;
            return Linear(v + (255 - v) * SheenAtText);
        }
        static double Linear(double v) => (v /= 255) <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
    }

    static void Paint(DrawingContext dc, Brush ink, Brush track, double full)
    {
        dc.DrawRectangle(K.CardStrong, null, new Rect(0, 0, Body, High));
        full = Math.Max(0, full);
        dc.DrawRectangle(track, null, new Rect(full, 0, Body - full, High));
        if (full <= 0) return;
        var area = new Rect(0, 0, full, High);
        var color = ((SolidColorBrush)ink).Color;
        if (_depth < 0 || _depthOf != color) (_depthOf, _depth) = (color, Depth(color));
        dc.PushOpacity(_depth);
        dc.DrawRectangle(ink, null, area);
        dc.Pop();
        dc.DrawRectangle(Sheen, null, area);
    }

    // Número e raio formam um par centrado; sem raio, o número fica sozinho no meio.
    void Label(DrawingContext dc, FormattedText text)
    {
        const double scale = BoltHigh / 20, wide = 13 * scale;
        double bolt = Math.Clamp(_bolt.Value, 0, 1.2), room = (BoltGap + wide) * Math.Min(1, bolt);
        double x = (Body - _textW - room) / 2;
        dc.DrawText(text, new Point(x - _textX, _textY));
        if (bolt < .02) return;
        double s = scale * bolt;
        _boltAt.Matrix = new Matrix(s, 0, 0, s, x + _textW + BoltGap + wide / 2 - 12 * s, High / 2 - 12 * s);
        dc.PushTransform(_boltAt);
        dc.DrawGeometry(K.White, null, Bolt);
        dc.Pop();
    }
}
