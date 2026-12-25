namespace TzOrbity;

/// <summary>
/// Rolagem com as beiradas suaves: perto do corte o conteúdo desfoca e se desfaz no próprio vidro da ilha.
/// Quem some por baixo é coberto por uma cópia do fundo (nunca um OpacityMask no conteúdo, que rasteriza a subárvore e
/// apaga o ClearType). As faixas são filhas da rolagem: a entrada, a saída e o recorte da página valem para elas.
/// </summary>
sealed class SoftScroll : ScrollViewer
{
    const double Reach = 18;        // altura da faixa: só amacia o corte, sem esconder uma linha de texto
    const double Ramp = 14;         // a faixa aparece ao longo dos primeiros DIPs de rolagem, sem surgir de repente
    const double Blur = 4;

    /// <summary>Desenho que não recebe clique: o botão embaixo da faixa continua valendo.</summary>
    sealed class Quiet : DrawingVisual
    {
        protected override HitTestResult? HitTestCore(PointHitTestParameters p) => null;
        protected override GeometryHitTestResult? HitTestCore(GeometryHitTestParameters p) => null;
    }

    sealed class Edge : ContainerVisual
    {
        public readonly Quiet Glass = new(), Soft = new() { Effect = Freeze(new System.Windows.Media.Effects.BlurEffect { Radius = Blur, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance }) };
        public bool Drawn;
        public Edge() { Children.Add(Glass); Children.Add(Soft); Opacity = 0; }

        public void Clear()
        {
            if (!Drawn) return;
            Drawn = false;
            Glass.RenderOpen().Close(); Soft.RenderOpen().Close();
        }
    }

    readonly ContainerVisual? _edges;
    readonly Edge _top = new(), _bottom = new();
    (Point At, Size Size, double Band, Visual? Glass) _key;

    public SoftScroll(bool soft)
    {
        if (!soft) return;
        _edges = new ContainerVisual();
        _edges.Children.Add(_top); _edges.Children.Add(_bottom);
        AddVisualChild(_edges);
        ScrollChanged += (_, _) => Sync();
        // A página pode mudar de lugar sem mudar de tamanho; o pedaço de vidro copiado acompanha.
        Loaded += (_, _) => { LayoutUpdated -= OnLayout; LayoutUpdated += OnLayout; Sync(); };
        Unloaded += (_, _) => { LayoutUpdated -= OnLayout; _top.Clear(); _bottom.Clear(); };
    }

    /// <summary>
    /// O teclado traz o item focado até a borda, justo onde a faixa o cobriria: ele para um pouco antes. O segundo pedido
    /// sai do próprio conteúdo e segue para a rolagem sem passar de novo por aqui.
    /// </summary>
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (oldContent is FrameworkElement was) was.RequestBringIntoView -= Clear;
        if (_edges != null && newContent is FrameworkElement now) now.RequestBringIntoView += Clear;
    }

    void Clear(object sender, RequestBringIntoViewEventArgs e)
    {
        if (Plain || e.TargetObject == sender || e.TargetObject is not FrameworkElement el || sender is not FrameworkElement content
            || !content.IsAncestorOf(el) || !(ScrollableHeight > .5)) return;
        var box = el.TransformToAncestor(content).TransformBounds(e.TargetRect.IsEmpty ? new Rect(el.RenderSize) : e.TargetRect);
        double room = Math.Max(0, Math.Min(Band(ScrollableHeight, ActualHeight), (ViewportHeight - box.Height) / 2));
        box.Inflate(0, room);
        e.Handled = true;
        content.BringIntoView(box);
    }

    void OnLayout(object? sender, EventArgs e) => Sync();

    protected override int VisualChildrenCount => base.VisualChildrenCount + (_edges == null ? 0 : 1);
    protected override Visual GetVisualChild(int index) =>
        _edges != null && index == base.VisualChildrenCount ? _edges : base.GetVisualChild(index);

    /// <summary>Quanto de cada faixa aparece (0 a 1) para uma posição da rolagem.</summary>
    internal static (double Top, double Bottom) Strength(double offset, double room, double height)
    {
        if (height < 40 || !(room > .5)) return (0, 0);
        double ramp = Math.Min(Ramp, room * .4);     // com pouco para rolar, a faixa ainda chega inteira dos dois lados
        return (Math.Clamp(offset / ramp, 0, 1), Math.Clamp((room - offset) / ramp, 0, 1));
    }

    /// <summary>Altura da faixa: menor em lista baixa e quando quase tudo já cabe.</summary>
    internal static double Band(double room, double height) => Math.Min(Reach, Math.Min(height * .12, 8 + room * .6));

    /// <summary>Desliga as faixas para medir o custo delas (--sections).</summary>
    internal static bool Plain;

    void Sync()
    {
        if (Plain) { _top.Clear(); _bottom.Clear(); return; }
        if (!IsLoaded || base.VisualChildrenCount == 0) return;
        var (top, bottom) = Strength(VerticalOffset, ScrollableHeight, ActualHeight);
        if (top <= 0 && bottom <= 0 && !_top.Drawn && !_bottom.Drawn) return;
        var glass = IslandWindow.GlassBehind(this);
        var key = (glass != null ? Offset(glass) : default, RenderSize, Band(ScrollableHeight, ActualHeight), glass);
        if (!key.Equals(_key)) { _key = key; _top.Clear(); _bottom.Clear(); }
        Show(_top, top, false);
        Show(_bottom, bottom, true);
    }

    void Show(Edge edge, double strength, bool foot)
    {
        if (strength <= 0) edge.Clear();
        else if (!edge.Drawn) Draw(edge, foot);
        if (edge.Opacity != strength) edge.Opacity = strength;
    }

    /// <summary>Posição da rolagem dentro do vidro, pelo layout: a escala e o deslize de uma animação não entram.</summary>
    Point Offset(Visual glass)
    {
        var root = VisualTreeHelper.GetParent(glass);
        Vector at = -VisualTreeHelper.GetOffset(glass);
        for (Visual? v = this; v != null && v != root; v = VisualTreeHelper.GetParent(v) as Visual) at += VisualTreeHelper.GetOffset(v);
        return new Point(at.X, at.Y);
    }

    void Draw(Edge edge, bool foot)
    {
        edge.Drawn = true;
        double w = ActualWidth, h = ActualHeight, reach = _key.Band;
        var strip = new Rect(0, foot ? h - reach : 0, w, reach);
        Point inner = new(0, foot ? h - reach : reach), rim = new(0, foot ? h : 0);
        edge.Clip = Freeze(new RectangleGeometry(new Rect(0, foot ? h - reach - Blur : 0, w, reach + Blur)));

        using (var dc = edge.Glass.RenderOpen())
        {
            // Curva em S: nem o começo da faixa nem o corte aparecem como uma linha.
            dc.PushOpacityMask(Mask(inner, rim, (0, 0), (.25, .16), (.5, .5), (.75, .86), (.95, 1), (1, 1)));
            dc.PushClip(Freeze(new RectangleGeometry(strip)));
            if (_key.Glass is { } glass)
            {
                dc.DrawRectangle(Copy(glass, new Rect(_key.At.X + strip.X, _key.At.Y + strip.Y, strip.Width, strip.Height), strip), null, strip);
                DrawCards(dc, glass);
            }
            else dc.DrawRectangle(K.Bg, null, strip);
        }
        using (var dc = edge.Soft.RenderOpen())
        {
            // O desfoque entra antes de o conteúdo sumir e acaba antes do corte.
            dc.PushOpacityMask(Mask(inner, rim, (0, 0), (.4, .75), (.62, .6), (1, 0)));
            dc.DrawRectangle(Copy(base.GetVisualChild(0), strip, strip), null, strip);
        }
    }

    /// <summary>Fundo dos cartões entre o vidro e a rolagem: uma lista dentro de um cartão se desfaz no cartão.</summary>
    void DrawCards(DrawingContext dc, Visual glass)
    {
        var root = VisualTreeHelper.GetParent(glass);
        var cards = new List<(Rect Box, Brush Fill, double Radius)>();
        Vector at = VisualTreeHelper.GetOffset(this);
        for (var v = VisualTreeHelper.GetParent(this) as FrameworkElement; v != null && v != root; v = VisualTreeHelper.GetParent(v) as FrameworkElement)
        {
            var (fill, radius) = v switch
            {
                Border b => (b.Background, b.CornerRadius.TopLeft),
                Panel p => (p.Background, 0d),
                _ => (null, 0d)
            };
            if (fill != null) cards.Add((new Rect(new Point(-at.X, -at.Y), v.RenderSize), fill, radius));
            at += VisualTreeHelper.GetOffset(v);
        }
        for (int i = cards.Count - 1; i >= 0; i--)
            dc.DrawRoundedRectangle(cards[i].Fill, null, cards[i].Box, cards[i].Radius, cards[i].Radius);
    }

    static VisualBrush Copy(Visual source, Rect from, Rect to) => new(source)
    {
        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = from, ViewportUnits = BrushMappingMode.Absolute, Viewport = to,
        Stretch = Stretch.Fill, AutoLayoutContent = false
    };

    static Brush Mask(Point from, Point to, params (double At, double Alpha)[] stops)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = from, EndPoint = to };
        foreach (var (at, alpha) in stops) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255 * alpha), 0, 0, 0), at));
        return Freeze(b);
    }

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
