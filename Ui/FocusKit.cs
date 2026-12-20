using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media.Animation;

namespace TzIsland;

/// <summary>Controles desenhados à mão para a página Foco. Cada um tem seu próprio laço de molas (zero custo em repouso).</summary>
public static class FK
{
    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    static readonly Brush AccentRim = new LinearGradientBrush(new GradientStopCollection
    {
        K.AccentStop(0x5C, 0), K.AccentStop(0x26, 0.45), K.AccentStop(0x14, 1)
    }, 90);

    /// <summary>Cartão da página: vidro fumê translúcido, halo de topo, rim lime, borda hairline e elevação ao
    /// passar o mouse. Raio, respiro e halo vêm de <see cref="K"/>: é o único material de cartão do app.
    /// `glow: false` desliga só o halo (o cartão de mídia não pode pintar um retângulo atrás do título:
    /// a arte opaca cobre metade do halo e a metade visível já começa no pico dele).</summary>
    public static Border Card(UIElement child, double radius = K.Radius, bool glow = true)
    {
        var border = new SolidColorBrush(((SolidColorBrush)K.CardStroke).Color);
        var tt = new TranslateTransform();
        var sc = new ScaleTransform(1, 1);
        // Anel lime por FORA da borda hairline: 1 DIP e canto +1. Ele acompanha o Padding que a página
        // aplicar depois (o cartão pode ter respiro próprio), daí o ajuste no primeiro layout.
        var rim = new Border
        {
            CornerRadius = new CornerRadius(radius + 1), BorderBrush = AccentRim, BorderThickness = new Thickness(1),
            IsHitTestVisible = false
        };
        var stage = glow ? K.GlassStage(child, radius) : child;
        var face = new Grid();
        face.Children.Add(rim);
        face.Children.Add(stage);
        var card = new Border
        {
            Background = K.Surface, CornerRadius = new CornerRadius(radius), Padding = K.CardPad,
            BorderBrush = border, BorderThickness = new Thickness(1), Child = face,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { sc, tt } }
        };
        void FitRim()
        {
            var p = card.Padding;
            var m = new Thickness(-(p.Left + 1), -(p.Top + 1), -(p.Right + 1), -(p.Bottom + 1));
            if (rim.Margin != m) rim.Margin = m;   // só quando o respiro muda (zero trabalho por quadro)
        }
        card.SizeChanged += (_, _) => FitRim();
        // Hover com mola e posse: sair e voltar rápido não salta (antes era storyboard "To" sem "From").
        Interaction.Lift(card, Tz.Dist.Lift, on => Interaction.Tint(
            border,
            ((SolidColorBrush)(on ? K.CardStrokeHi : K.CardStroke)).Color,
            on ? 220 : 320));
        return card;
    }

    /// <summary>Cabeçalho do cartão: ícone cinza + rótulo curto em caixa normal. `size` sobe o rótulo em cartões
    /// maiores (o padrão continua o mesmo em todas as telas).</summary>
    public static StackPanel Header(string glyph, string title, double size = 11.5) => Header(K.Glyph(glyph, 11, K.Label), title, size);

    public static StackPanel Header(UIElement icon, string title, double size = 11.5)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon is FrameworkElement fe) { fe.Margin = new Thickness(0, 0, 7, 0); fe.VerticalAlignment = VerticalAlignment.Center; }
        sp.Children.Add(icon);
        // Rótulo do cartão em cinza-claro: na referência o título do painel é o texto mais claro do cartão
        // (o cinza secundário de antes sumia contra o fundo).
        sp.Children.Add(K.Cap(title, size, K.Dim).Vc());
        return sp;
    }

    /// <summary>Texto numérico/legenda em Manrope com algarismos tabulares (nome mantido por compatibilidade).</summary>
    public static TextBlock Mono(string text, double size, Brush? fg = null, bool bold = true)
    {
        var t = K.T(text, size, fg ?? K.Fg, bold);
        if (!bold) { t.FontFamily = K.FontMedium; }
        t.TextTrimming = TextTrimming.None;
        System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        return t;
    }

    /// <summary>Entrada em cascata (mantida por compatibilidade): usa o motor de molas.</summary>
    public static void Enter(Border card, int delayMs) => Motion.Reveal(card, delayMs / 1000.0);

    /// <summary>
    /// Deixa qualquer elemento desenhado à mão alcançável pelo teclado e legível por leitor de tela: nome, foco, tab
    /// stop e anel de foco. WPF não dá nenhum dos quatro a o que é montado com `Border`/`StackPanel` ou desenhado no
    /// `OnRender`; os botões só precisam do `Focusable` porque os estilos deles o desligam no template.
    /// </summary>
    public static void Focusable(FrameworkElement el, string? name)
    {
        if (!string.IsNullOrWhiteSpace(name)) AutomationProperties.SetName(el, name);
        el.Focusable = true;
        KeyboardNavigation.SetIsTabStop(el, true);
        el.FocusVisualStyle = K.Ring;
    }

    /// <summary>Atalho de leitura para os botões, que são o caso mais comum.</summary>
    public static void Accessible(Button b, string name) => Focusable(b, name);

    /// <summary>O elemento consome ↑/↓ (ex.: roda de minutos do Timer): o atalho global de trocar de página
    /// não deve agir quando ele tem o foco.</summary>
    public static readonly DependencyProperty OwnsArrowsProperty =
        DependencyProperty.RegisterAttached("OwnsArrows", typeof(bool), typeof(FK), new PropertyMetadata(false));
    public static void SetOwnsArrows(DependencyObject el, bool value) => el.SetValue(OwnsArrowsProperty, value);
    public static bool GetOwnsArrows(DependencyObject el) => (bool)el.GetValue(OwnsArrowsProperty);

    /// <summary>Botão-pílula cheio (branco por padrão), com glifo opcional.</summary>
    public static Button PillButton(string text, string? glyph, Action click, double h = 38, double radius = 19)
    {
        var b = new Button { Style = K.Fill, Height = h, Background = K.White, Tag = new CornerRadius(radius), Padding = new Thickness(14, 0, 14, 0) };
        SetPillContent(b, text, glyph);
        Accessible(b, text);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    public static void SetPillContent(Button b, string text, string? glyph, Brush? fg = null)
    {
        fg ??= K.Ink;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (glyph != null) sp.Children.Add(K.Glyph(glyph, 11, fg).M(0, 0, 7, 0));
        sp.Children.Add(K.T(text, 12.5, fg, true).Vc());
        b.Content = sp;
    }

    /// <summary>Pílula escura (secundária): "Cancelar", "Limpar"…</summary>
    public static Button GhostPill(string text, string? glyph, Action click, double h = 36, double radius = 18)
    {
        var b = new Button { Style = K.Fill, Height = h, Background = K.Track, Tag = new CornerRadius(radius), Padding = new Thickness(14, 0, 14, 0) };
        SetPillContent(b, text, glyph, K.Fg);
        Accessible(b, text);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button RoundButton(string glyph, string tip, Action click, double size, Brush bg, Brush fg, double glyphSize = 14)
        => RoundButton(K.Glyph(glyph, glyphSize, fg), tip, click, size, bg);

    public static Button RoundButton(UIElement content, string tip, Action click, double size, Brush bg)
    {
        // Padding 0: o tema do Windows entrega 1,1,1,1 no Button, o que descentraliza o glifo em 1 DIP para
        // cima/esquerda em todo alvo redondo (o caso visível era o anel do play, que além disso era recortado).
        var b = new Button { Style = K.Fill, Width = size, Height = size, Padding = new Thickness(0), Background = bg, Tag = new CornerRadius(size / 2), ToolTip = tip, Content = content };
        Accessible(b, tip);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    static readonly Geometry CrossGeo = Fz(Geometry.Parse("M 0,0 L 10,10 M 10,0 L 0,10"));

    static Geometry Fz(Geometry g) { g.Freeze(); return g; }

    /// <summary>Elemento desenhado à mão com nome para o leitor de tela — na declaração do campo, sem uma linha solta depois.</summary>
    public static T Named<T>(this T el, string name) where T : FrameworkElement
    {
        AutomationProperties.SetName(el, name);
        return el;
    }

    /// <summary>✕ vetorial: o glifo da fonte não fica no centro óptico do alvo redondo (desce/sobe conforme a métrica).</summary>
    public static UIElement Cross(double size, double stroke, Brush fg)
    {
        // O traço cresce metade para fora do contorno: o desenho útil é size - stroke,
        // e o Grid centraliza o quadrado exato — centro geométrico garantido.
        double d = Math.Max(1, size - stroke);
        var path = new System.Windows.Shapes.Path
        {
            Data = CrossGeo, Stretch = Stretch.Uniform, Width = d, Height = d,
            Stroke = fg, StrokeThickness = stroke,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var g = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        g.Children.Add(path);
        return g;
    }
}

/// <summary>Anel de progresso com brilho e "cabeça" luminosa na ponta do arco.</summary>
public sealed class RingProgress : FrameworkElement
{
    double _p, _glow;
    static readonly Pen TrackPen = Mk(K.Track, 5);
    public double Progress { get => _p; set { value = Math.Clamp(value, 0, 1); if (Math.Abs(value - _p) > 0.0002) { _p = value; InvalidateVisual(); } } }
    public double Glow { get => _glow; set { if (Math.Abs(value - _glow) > 0.002) { _glow = value; InvalidateVisual(); } } }

    static Pen Mk(Brush b, double t) => new(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    // Congelar a caneta também congelaria o pincel compartilhado.
    static readonly Pen ArcPen = Mk(K.Accent, 5);

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Min(ActualWidth, ActualHeight), r = s / 2 - 7;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, TrackPen, c, r, r);
        if (_p <= 0.001) return;
        double ang = _p * 359.9 - 90, rad = ang * Math.PI / 180;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, _p > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, ArcPen, g);
        if (_glow > 0.02)
        {
            var halo = K.AccentTint((byte)(110 * _glow));
            dc.DrawEllipse(halo, null, end, 6 + 3 * _glow, 6 + 3 * _glow);
        }
    }
}

/// <summary>Barras de áudio finas (branco → cinza); repousam baixas e "dançam" quando Activity sobe.</summary>
public sealed class Waveform : FrameworkElement
{
    const int N = 46;
    static readonly double[] Base = BuildBase();
    static readonly SolidColorBrush[] Fills = Enumerable.Range(0, N).Select(_ => new SolidColorBrush()).ToArray();
    static Waveform()
    {
        UpdateFills();
        K.Accent.Changed += (_, _) => UpdateFills();
    }
    public double Activity { get; set; }
    public double Phase { get; set; }

    static double[] BuildBase()
    {
        var r = new Random(7); var a = new double[N];
        for (int i = 0; i < N; i++) a[i] = 0.25 + 0.75 * Math.Pow(r.NextDouble(), 1.3);
        return a;
    }

    static void UpdateFills()
    {
        var accent = K.Accent.Color;
        var track = Color.FromRgb(0x3A, 0x3C, 0x42);
        var mid = accent == K.Accents[0].Color ? Color.FromRgb(0x6E, 0x8D, 0x2A) : FK.Lerp(accent, track, .55);
        for (int i = 0; i < N; i++)
        {
            // Da esquerda para a direita: lime cheio → lime apagado → cinza do trilho (como na referência).
            double t = i / (double)(N - 1);
            Fills[i].Color = t < .5 ? FK.Lerp(accent, mid, t * 2) : FK.Lerp(mid, track, (t - .5) * 2);
        }
    }

    public void Redraw() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double bar = 2, gap = (w - N * bar) / (N - 1);
        for (int i = 0; i < N; i++)
        {
            double wobble = 0.5 + 0.5 * Math.Sin(Phase * 3.1 + i * 0.62) * Math.Cos(Phase * 1.7 + i * 0.31);
            double amp = Base[i] * (0.4 + 0.6 * Activity * (0.45 + 0.55 * wobble)) + (1 - Activity) * 0.04;
            double bh = Math.Max(3, h * Math.Clamp(amp, 0.1, 1));
            double x = i * (bar + gap), y = (h - bh) / 2;
            dc.DrawRoundedRectangle(Fills[i], null, new Rect(x, y, bar, bh), 1, 1);
        }
    }
}

/// <summary>Gota d'água desenhada em vetor; enche de baixo para cima e "pula" ao encher.</summary>
public sealed class DropGlyph : FrameworkElement
{
    static readonly Geometry Shape = Build();
    readonly Spring _fill = new(0), _pop = new(1);
    readonly MotionLoop _loop;
    public Brush Tint { get; set; } = K.Sky;
    public Action? Clicked { get; set; }
    /// <summary>Escala do desenho da gota (0 = automática pelo tamanho do elemento). A área de clique é sempre o elemento inteiro.</summary>
    public double VisualScale { get; set; }

    /// <summary>Largura real do TRAÇO (a geometria vai de 1,2 a 10,8 no espaço local, mais a espessura do traço).
    /// Quem posiciona a fileira precisa disto: a célula é maior que o desenho.</summary>
    public double InkWidth => 9.6 * (VisualScale > 0 ? VisualScale : 1) + 1.25;

    public DropGlyph()
    {
        Width = 17; Height = 23; Cursor = Cursors.Hand;
        _loop = new MotionLoop(InvalidateVisual);
        _loop.Add(_fill); _loop.Add(_pop);
    }

    static Geometry Build()
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(6, 0.8), true, true);
            c.BezierTo(new Point(3.4, 4.4), new Point(1.2, 7.4), new Point(1.2, 10.2), true, false);
            c.ArcTo(new Point(10.8, 10.2), new Size(4.8, 4.8), 0, false, SweepDirection.Counterclockwise, true, false);
            c.BezierTo(new Point(10.8, 7.4), new Point(8.6, 4.4), new Point(6, 0.8), true, false);
        }
        g.Freeze();
        return g;
    }

    public void SetFilled(bool filled, bool animate, double delay = 0)
    {
        double target = filled ? 1 : 0;
        if (!animate) { _fill.Snap(target); InvalidateVisual(); return; }
        if (Math.Abs(_fill.Target - target) < 0.01) return;
        _fill.To(target, delay, 190, 17);
        if (filled) { _pop.Snap(0.55); _pop.To(1, delay, 330, 9); }
        _loop.Kick();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; Clicked?.Invoke(); }

    protected override void OnRender(DrawingContext dc)
    {
        // retângulo invisível: sem ele o WPF só detecta o clique nos pixels desenhados (a "bordinha" da gota)
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        double baseSc = VisualScale > 0 ? VisualScale : Math.Min(ActualWidth / 12.0, ActualHeight / 16.0);
        double sc = baseSc * Math.Max(0.1, _pop.Value);
        dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        dc.PushTransform(new ScaleTransform(sc, sc));
        dc.PushTransform(new TranslateTransform(-6, -8));
        // Vazia lê como alvo (cinza claro) e cheia como água (azul): com o traço escuro de antes a fileira de gotas
        // sumia no cartão e parecia um divisor pontilhado, não oito copos para tocar.
        var outline = new Pen(_fill.Value > 0.5 ? K.Sky : K.Faint, 1.25) { LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, outline, Shape);
        double f = Math.Clamp(_fill.Value, 0, 1.2);
        if (f > 0.01)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 16 * (1 - Math.Min(1, f)), 12, 16)));
            dc.DrawGeometry(K.Sky, null, Shape);
            dc.Pop();
        }
        dc.Pop(); dc.Pop(); dc.Pop();
    }
}

/// <summary>Switch estilo iOS com mola: o botão estica ao ser arrastado e salta no destino.</summary>
public sealed class SwitchToggle : FrameworkElement
{
    readonly Spring _x = new(0), _stretch = new(0);
    readonly MotionLoop _loop;
    bool _on;
    public event Action<bool>? Toggled;

    public SwitchToggle()
    {
        Width = 46; Height = 26; Cursor = Cursors.Hand;
        // Sem isto o interruptor só existia para o mouse: não recebia foco, não aparecia para o leitor de tela e
        // Espaço/Enter não faziam nada (o Tab passava direto por ele). O nome chega depois, via `Named`.
        FK.Focusable(this, null);
        _loop = new MotionLoop(InvalidateVisual);
        _loop.Add(_x); _loop.Add(_stretch);
    }

    /// <summary>Vira o interruptor. Clique, teclado e leitor de tela passam todos por aqui.</summary>
    public void Toggle() { _on = !_on; Animate(); Toggled?.Invoke(_on); }

    public bool IsOn
    {
        get => _on;
        set { if (_on == value) return; _on = value; Animate(); }
    }

    void Animate()
    {
        _x.To(_on ? 1 : 0, 0, 420, 17);
        _stretch.Snap(1); _stretch.To(0, 0, 300, 14);
        _loop.Kick();
    }

    public void SnapTo(bool on) { _on = on; _x.Snap(on ? 1 : 0); _stretch.Snap(0); InvalidateVisual(); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        Toggle();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) { e.Handled = true; Toggle(); return; }
        base.OnKeyDown(e);
    }

    /// <summary>Sem um par de automação o elemento fica invisível para o leitor de tela — e o nome dado ao
    /// interruptor não chegaria a lugar nenhum.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new SwitchPeer(this);

    sealed class SwitchPeer : FrameworkElementAutomationPeer, IToggleProvider
    {
        public SwitchPeer(SwitchToggle owner) : base(owner) { }
        SwitchToggle Sw => (SwitchToggle)Owner;
        protected override string GetClassNameCore() => nameof(SwitchToggle);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetNameCore() =>
            AutomationProperties.GetName(Sw) is { Length: > 0 } n ? n : base.GetNameCore();
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
        public ToggleState ToggleState => Sw.IsOn ? ToggleState.On : ToggleState.Off;
        public void Toggle() => Sw.Toggle();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, t = Math.Clamp(_x.Value, 0, 1);
        var off = Color.FromRgb(0x23, 0x25, 0x29);
        var fill = t == 1 ? K.Accent : new SolidColorBrush(FK.Lerp(off, K.Accent.Color, t));
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, w, h), h / 2, h / 2);
        dc.DrawRoundedRectangle(null, new Pen(K.Stroke, 1), new Rect(0.5, 0.5, w - 1, h - 1), h / 2, h / 2);
        double d = h - 6, stretch = Math.Clamp(_stretch.Value, 0, 1.3) * 7;
        double x = 3 + (w - d - 6) * _x.Value;
        double left = x - (_on ? stretch : 0), width = d + stretch;
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(left, 3, width, d), d / 2, d / 2);
    }
}

/// <summary>Chips de seleção com um destaque branco que desliza (e esmaga/estica) entre as opções.</summary>
public sealed class ChipRow : Grid
{
    // Camadas (de baixo para cima): pílulas escuras -> lente branca que desliza -> textos (que recebem o clique).
    // O texto fica ACIMA da lente e muda de cor conforme a lente passa por ele, igual à barra de seções.
    readonly List<(Border hit, SolidColorBrush fg)> _chips = new();
    // Tamanho e raio da lente saem do chipHeight no construtor; aqui só o material.
    readonly Border _hl = new() { Background = K.AccentSoft, BorderBrush = K.AccentGlow, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly Spring _x = new(0), _o = new(0);
    readonly MotionLoop _loop;
    readonly TranslateTransform _tt = new();
    readonly ScaleTransform _hlScale = new(1, 1);
    static readonly Color TextOff = ((SolidColorBrush)K.Label).Color;
    void AccentChanged(object? sender, EventArgs e) => Frame();
    readonly double _w, _gap, _h;
    int _sel = -1;
    public event Action<int>? Picked;

    /// <param name="chipHeight">Altura da pílula (o raio é sempre metade). O padrão da ilha é 28; o Mix usa
    /// chips maiores porque o cartão é estreito e alto, e os de 28 ficavam perdidos no meio.</param>
    /// <param name="fontSize">Corpo do rótulo do chip (padrão 12).</param>
    public ChipRow(IEnumerable<string> labels, double chipWidth = 52, double gap = 7, double chipHeight = 28, double fontSize = 12)
    {
        _w = chipWidth; _gap = gap; _h = chipHeight;
        Height = chipHeight; HorizontalAlignment = HorizontalAlignment.Center;
        var labs = labels.ToList();

        var baseRow = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
        for (int i = 0; i < labs.Count; i++)
            baseRow.Children.Add(new Border
            {
                Width = chipWidth, Height = chipHeight, CornerRadius = new CornerRadius(chipHeight / 2), Background = K.Raised,
                Margin = new Thickness(i == 0 ? 0 : gap, 0, 0, 0)
            });
        Children.Add(baseRow);

        // O destaque estica por escala (não por Width/Height): zero passo de layout por quadro.
        _hl.Width = chipWidth; _hl.Height = chipHeight; _hl.CornerRadius = new CornerRadius(chipHeight / 2);
        _hl.RenderTransformOrigin = new Point(0, 0.5);
        _hl.RenderTransform = new TransformGroup { Children = { _hlScale, _tt } };
        _hl.Opacity = 0;
        Children.Add(_hl);

        var textRow = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < labs.Count; i++)
        {
            int idx = i;
            var fg = new SolidColorBrush(((SolidColorBrush)K.Label).Color);
            // K.Lbl: caixa de linha fixa e centrada, a mesma régua dos chips das Configurações.
            var tb = K.Lbl(labs[i], fontSize, fg, false);
            tb.FontFamily = K.FontMedium; tb.TextTrimming = TextTrimming.None;
            // Borda de 1 DIP transparente: encolhe a caixa de conteúdo em 2 DIP e a linha de 20 px cai com a
            // mesma folga em cima e embaixo (sem ela, 35 - 20 = 15 px dava 7,5 de cada lado e 1 px de erro).
            var hit = new Border
            {
                Width = chipWidth, Height = chipHeight, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = tb,
                BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
                Margin = new Thickness(i == 0 ? 0 : gap, 0, 0, 0)
            };
            // Opção de escolha: nome para o leitor de tela, foco visível e Enter/Espaço como num botão de verdade.
            FK.Focusable(hit, labs[i]);
            hit.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Space or Key.Enter)) return;
                e.Handled = true;
                Select(idx, true); Picked?.Invoke(idx);
            };
            hit.MouseLeftButtonDown += (_, e) => { e.Handled = true; Select(idx, true); Picked?.Invoke(idx); };
            _chips.Add((hit, fg));
            textRow.Children.Add(hit);
        }
        Children.Add(textRow);
        _loop = new MotionLoop(Frame);
        _loop.Add(_x); _loop.Add(_o);
        Loaded += (_, _) => { K.Accent.Changed += AccentChanged; Frame(); };
        Unloaded += (_, _) => K.Accent.Changed -= AccentChanged;
    }

    double PosOf(int i) => i * (_w + _gap);

    /// <summary>idx &lt; 0 esconde o destaque (valor personalizado).</summary>
    public void Select(int idx, bool animate)
    {
        if (idx == _sel && animate) return;
        bool first = _sel < 0;
        _sel = idx;
        // Qual opção está escolhida não sai do rótulo: sem isto o leitor de tela lê as opções iguais.
        for (int i = 0; i < _chips.Count; i++)
            AutomationProperties.SetItemStatus(_chips[i].hit, i == _sel ? "selecionado" : "");
        if (idx < 0) { if (animate) _o.To(0, 0, 300, 28); else _o.Snap(0); }
        else
        {
            // mesma mola da lente da barra de seções (380 / 21): chega rápido, passa de leve e assenta
            if (!animate || first) _x.Snap(PosOf(idx)); else _x.To(PosOf(idx), 0, 380, 21);
            if (animate) _o.To(1, 0, 300, 28); else _o.Snap(1);
        }
        _loop.Kick(); Frame();
    }

    void Frame()
    {
        double stretch = Math.Min(Math.Abs(_x.Velocity) * 0.016, 18);       // esticar/achatar, como na barra
        _hlScale.ScaleX = (_w + stretch) / _w;
        _hlScale.ScaleY = (_h - Math.Min(stretch * 0.2, 4)) / _h;
        _tt.X = _x.Value - stretch / 2;
        double o = Math.Clamp(_o.Value, 0, 1);
        _hl.Opacity = o;
        double hlC = _x.Value + _w / 2;
        for (int i = 0; i < _chips.Count; i++)
        {
            double cc = PosOf(i) + _w / 2;
            double t = Math.Clamp(1 - Math.Abs(hlC - cc) / (_w * 0.8), 0, 1) * o;
            _chips[i].fg.Color = FK.Lerp(TextOff, K.Accent.Color, t);
        }
    }
}
