namespace TzOrbity;

/// <summary>
/// Trecho de luz em acento na borda esquerda de uma barra de navegação, ao lado do item ativo. Mesma linguagem da
/// borda do timer: traço centrado no contorno, recortado pela barra, com as pontas sumindo aos poucos.
/// </summary>
internal sealed class RailLight : FrameworkElement
{
    // Degradê radial centrado no trecho: as pontas somem sem emenda, também nas curvas e durante a volta de entrada.
    readonly RadialGradientBrush _line = Radial(0xFF), _soft = Radial(0x0A);
    readonly Pen _core;
    // Um passo por pixel. Eram cinco traços de larguras bem diferentes, e cada diferença aparecia como uma faixa vertical.
    const int Glow = 11;
    readonly Pen[] _halo;

    static RadialGradientBrush Radial(byte alpha) => new(new GradientStopCollection
        { K.AccentStop(alpha, 0), K.AccentStop(alpha, .5), K.AccentStop((byte)(alpha * .55), .74), K.AccentStop(0, 1) })
        { MappingMode = BrushMappingMode.Absolute };

    public static readonly DependencyProperty GlintProperty = DependencyProperty.Register(nameof(Glint), typeof(double),
        typeof(RailLight), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Entrada: 0 → 1 dá uma volta na borda e pousa no item.</summary>
    public double Glint => (double)GetValue(GlintProperty);
    public double Radius { get; init; } = 20;
    /// <summary>Trecho do item ativo e a faixa visível da lista, em coordenadas deste elemento.</summary>
    public Func<(double Top, double Bottom, double Min, double Max)>? Span { get; set; }

    readonly EdgePath _path = new();
    readonly StreamGeometry _shape = new();
    readonly RectangleGeometry _clip = new();

    public RailLight()
    {
        IsHitTestVisible = false;
        _core = new Pen(_line, 4.4);
        _halo = Enumerable.Range(1, Glow).Select(i => new Pen(_soft, 2 * i)).ToArray();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (Span == null || w <= 0 || h <= 0) return;
        var (top, bottom, min, max) = Span();
        if (bottom <= top) return;
        double glint = Math.Clamp(Glint, 0, 1);
        if (glint >= 1)
        {
            // Item rolado para fora da lista: a luz não aponta para o vazio.
            top = Math.Max(top, min); bottom = Math.Min(bottom, max);
            if (bottom - top <= .5) return;
        }
        _path.Body(0, w, h, Radius, Radius);
        var area = new Rect(0, 0, w, h);
        if (_clip.Rect != area) { _clip.Rect = area; _clip.RadiusX = _clip.RadiusY = Math.Min(Radius, Math.Min(w, h) / 2); }
        double back = (1 - glint) * _path.Length;
        double from = _path.LeftAt(bottom) - back, to = _path.LeftAt(top) - back, half = (to - from) / 2;
        using (var ctx = _shape.Open()) _path.Trace(ctx, from, to);
        _line.Center = _line.GradientOrigin = _soft.Center = _soft.GradientOrigin = _path.At(from + half);
        _line.RadiusX = _line.RadiusY = half;
        _soft.RadiusX = _soft.RadiusY = half + 2;      // o brilho passa um pouco do fio: não termina em corte reto
        dc.PushClip(_clip);
        foreach (var pen in _halo) dc.DrawGeometry(null, pen, _shape);
        dc.DrawGeometry(null, _core, _shape);
        dc.Pop();
    }
}
