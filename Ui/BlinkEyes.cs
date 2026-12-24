namespace TzOrbity;

/// <summary>
/// Desenhista dos dois olhos malvados: lâminas brancas, sem pupila, presas a um rosto esférico (<see cref="EyeBall"/>),
/// com um halo de brasa na cor de acento. Serve à ilha (<see cref="BlinkEyes"/>) e à bolinha do cometa
/// (<see cref="CometStage"/>). Cada olho é uma geometria fixa de três Béziers cujos pontos são reescritos; o giro e a
/// expressão vão nos próprios pontos, sem Transform. Nada de figura, pincel, caneta ou lista novos por quadro.
/// </summary>
internal sealed class EyeInk
{
    // Brasa: o próprio contorno riscado do traço mais largo ao mais fino, sempre fraco. Somados, eles caem do acento vivo
    // junto do branco até nada, abraçando a lâmina; uma mancha redonda sobrava só em cima da sobrancelha.
    static readonly double[] EmberWidth = [10, 7.4, 5.2, 3.4, 2.2];     // DIP na escala 1; metade fica por dentro do olho
    static readonly double[] EmberAlpha = [0.05, 0.08, 0.12, 0.17, 0.24];
    const double EmberShut = 0.45;   // fração do brilho que sobra com o olho fechado
    const double EmberOpen = 0.85;   // aberto normal; o resto é reserva do arregalado e da risada

    // Canetas por centésimo de escala, criadas uma vez: a bolinha do cometa pulsa e não pode gerar caneta por quadro.
    static readonly Pen?[] Edges = new Pen?[201];
    static readonly Pen[]?[] Embers = new Pen[]?[201];
    static Color _emberColor;

    readonly PathGeometry[] _shapes = new PathGeometry[2];
    readonly PathFigure[] _figures = new PathFigure[2];
    readonly BezierSegment[][] _segments = new BezierSegment[2][];

    readonly EyeBall.Face _face;

    public EyeInk(EyeBall.Face face)
    {
        _face = face;
        for (int side = 0; side < 2; side++)
        {
            _figures[side] = new PathFigure { IsClosed = true };
            _segments[side] = new BezierSegment[3];   // sobrancelha, barriga e lado de fora
            for (int i = 0; i < 3; i++) _figures[side].Segments.Add(_segments[side][i] = new BezierSegment());
            _shapes[side] = new PathGeometry();
            _shapes[side].Figures.Add(_figures[side]);
        }
    }

    /// <summary>Desenha o par em volta do centro do rosto. Parâmetros como em <see cref="EyeBall.Contour"/>.</summary>
    /// <param name="ghost">Só a forma, nesta cor: os reflexos coloridos da chegada do Orb.</param>
    /// <param name="left">Quanto cada olho se abre em relação ao par: um maior que o outro é dúvida ou curiosidade.</param>
    /// <param name="squeeze">Aperto só na horizontal, para a tinta caber num elemento estreito.</param>
    public void Draw(DrawingContext dc, double faceX, double faceY, double lookX, double lookY, double openness,
        double happy, double squint, double scale, double squeeze = 1, Brush? ghost = null, double left = 1, double right = 1)
    {
        Span<Point> points = stackalloc Point[EyeBall.Points];
        double wide = Math.Clamp((openness - 1) / 0.4, 0, 1);
        double glow = Math.Min(1, EmberShut + (EmberOpen - EmberShut) * Math.Clamp(openness, 0, 1)
            + (1 - EmberOpen) * Math.Max(wide, Math.Min(1, happy)));
        for (int side = 0; side < 2; side++)
        {
            EyeBall.Contour(side, lookX, lookY, openness * (side == 0 ? left : right), happy, squint, points, _face);
            for (int i = 0; i < EyeBall.Points; i++)
                points[i] = new Point(faceX + points[i].X * scale * squeeze, faceY + points[i].Y * scale);
            Shape(side, points);
        }

        if (ghost != null) { foreach (var shape in _shapes) dc.DrawGeometry(ghost, null, shape); return; }

        // As duas brasas antes dos dois olhos: a de um não pode tingir o branco do outro.
        dc.PushOpacity(glow);
        foreach (var pen in Ember(scale))
            for (int side = 0; side < 2; side++) dc.DrawGeometry(null, pen, _shapes[side]);
        dc.Pop();

        var edge = Edge(scale);
        for (int side = 0; side < 2; side++) dc.DrawGeometry(K.White, edge, _shapes[side]);
    }

    void Shape(int side, ReadOnlySpan<Point> p)
    {
        _figures[side].StartPoint = p[0];
        var s = _segments[side];
        for (int i = 0; i < 3; i++)
        {
            s[i].Point1 = p[1 + 3 * i];
            s[i].Point2 = p[2 + 3 * i];
            s[i].Point3 = p[3 + 3 * i];
        }
    }

    /// <summary>Traço branco de junta redonda: é ele que arredonda de leve as pontas da lâmina.</summary>
    static Pen Edge(double scale)
    {
        int level = Level(scale);
        if (Edges[level] is { } pen) return pen;
        pen = new Pen(K.White, Tz.Eyes.Edge * level / 100.0) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return Edges[level] = pen;
    }

    /// <summary>Canetas da brasa no acento vivo; só são refeitas quando o acento muda.</summary>
    static Pen[] Ember(double scale)
    {
        var accent = K.Accent.Color;
        if (accent != _emberColor)
        {
            _emberColor = accent;
            Array.Clear(Embers);
        }
        int level = Level(scale);
        if (Embers[level] is { } pens) return pens;
        var vivid = CometStage.Vivid(accent);
        pens = new Pen[EmberWidth.Length];
        for (int i = 0; i < pens.Length; i++)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * EmberAlpha[i]), vivid.R, vivid.G, vivid.B));
            brush.Freeze();
            pens[i] = new Pen(brush, EmberWidth[i] * level / 100.0) { LineJoin = PenLineJoin.Round };
            pens[i].Freeze();
        }
        return Embers[level] = pens;
    }

    static int Level(double scale) => Math.Clamp((int)Math.Round(scale * 100), 1, Edges.Length - 1);
}

/// <summary>
/// Os olhos da ilha: duas lâminas brancas malvadas, sem pupilas, num rosto esférico centrado no elemento. Olhar para um
/// lado gira o rosto, então o par anda, encurta e inclina junto. Cabe numa caixa de 54 × 18 e encolhe nas menores; a
/// ilha controla a pose.
/// </summary>
internal sealed class BlinkEyes : FrameworkElement
{
    const double DesignWidth = 54, DesignHeight = 18;
    const double LowStrip = 0.9;    // faixa mais baixa que o desenho (aberta, 12): encolhe para sobrar curso vertical
    const double MaxRoom = 6;       // curso vertical máximo (escala 1): olhar para baixo não joga o par na borda
    const double GrinReach = 0.4;   // a ponta da risada passa isto da meia largura aberta (DIP na escala 1)
    readonly EyeInk _ink = new(EyeBall.Front);
    double _openness = 1;
    double _lookX, _lookY;
    double _happy, _squint;

    /// <summary>
    /// Quanto a tinta pode passar do elemento em cima e embaixo (DIP), onde há espaço vazio em volta. Sem essa folga, na
    /// faixa da ilha aberta os olhos enchem a altura e não sobra curso para olhar para cima, para baixo nem arregalar.
    /// </summary>
    public double Overhang { get; init; }

    /// <summary>
    /// Espaço livre (DIP) do centro para cada lado, quando há mídia, tempo ou texto na mesma faixa. Num vão estreito o
    /// par encolhe um pouco para continuar andando até a ponta. Infinito = o elemento inteiro.
    /// </summary>
    public void SetRoom(double left, double right)
    {
        left = Math.Max(1, left); right = Math.Max(1, right);
        if (_roomLeft == left && _roomRight == right) return;
        _roomLeft = left; _roomRight = right;
        InvalidateVisual();
    }
    double _roomLeft = double.PositiveInfinity, _roomRight = double.PositiveInfinity;
    const double SmallestFit = .82;   // menor escala num vão estreito; abaixo disso o olhar é que anda menos

    public BlinkEyes() => IsHitTestVisible = false;

    /// <param name="openness">0 fechado a 1 aberto (até 1,4 nos olhos assustados).</param>
    /// <param name="lookX">-1 esquerda a 1 direita.</param>
    /// <param name="happy">1 desenha a risada malvada: a pálpebra de baixo sobe.</param>
    /// <param name="squint">1 estreita um dos olhos (desconfiado).</param>
    /// <param name="lookY">-1 cima a 1 baixo.</param>
    public void SetPose(double openness, double lookX = 0, double happy = 0, double squint = 0, double lookY = 0)
    {
        if (!double.IsFinite(openness) || !double.IsFinite(lookX) || !double.IsFinite(happy) || !double.IsFinite(squint) || !double.IsFinite(lookY)) return;
        openness = Math.Clamp(openness, 0, 1.4);
        lookX = Math.Clamp(lookX, -1, 1);
        lookY = Math.Clamp(lookY, -1, 1);
        happy = Math.Clamp(happy, 0, 1);
        squint = Math.Clamp(squint, 0, 1);
        if (_openness == openness && _lookX == lookX && _lookY == lookY && _happy == happy && _squint == squint) return;
        _openness = openness;
        _lookX = lookX;
        _lookY = lookY;
        _happy = happy;
        _squint = squint;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = RenderSize.Width, height = RenderSize.Height;
        double scale = Math.Min(1, Math.Min(width / DesignWidth, height / DesignHeight));
        if (scale <= 0) return;
        if (height < DesignHeight) scale *= LowStrip;
        double left = Math.Min(width / 2, _roomLeft), right = Math.Min(width / 2, _roomRight), narrow = Math.Min(left, right);
        if (!double.IsInfinity(Math.Min(_roomLeft, _roomRight)))
            scale = Math.Min(scale, Math.Max(SmallestFit, narrow / (EyeBall.Reach(Tz.Eyes.Far) + 1)));
        // O olho aberto (2 × 9,55) é um pouco mais alto que a caixa de 18: nunca passa do elemento.
        scale = Math.Min(scale, height / (2 * Tz.Eyes.HalfHeight));

        // Arregalado só até onde a altura deixa: a meia altura vai de HalfHeight (1) a WideHeight (1,4).
        double extra = Tz.Eyes.WideHeight - Tz.Eyes.HalfHeight;
        double limit = 1 + 0.4 * Math.Clamp(((height / 2 + Overhang) / scale - Tz.Eyes.HalfHeight) / extra, 0, 1);
        double open = Math.Min(_openness, limit), wide = Math.Max(0, open - 1) / 0.4;
        double half = Tz.Eyes.HalfHeight + extra * wide;
        double room = Math.Clamp(height / 2 + Overhang - half * scale, 0, MaxRoom * scale);
        double lookY = _lookY * EyeBall.Rise(room, scale);

        // Dividindo a ilha com mídia ou tempo, a tinta não pode encostar neles. Os lados têm folgas diferentes.
        // A ponta arregalada passa 1 DIP da meia largura aberta, e a da risada um pouco menos.
        double edge = Math.Max(wide, GrinReach * _happy), side = (_lookX < 0 ? left : right) / scale - edge;
        // Primeiro o olhar anda menos, em proporção ao cursor; só se nem de frente o par couber é que ele se comprime.
        double front = EyeBall.Reach(0), full = EyeBall.Reach(1);
        double most = Math.Clamp((side - front) / (full - front), 0, 1);
        double lookX = _lookX * most;
        double squeeze = Math.Clamp(Math.Min(side / EyeBall.Reach(lookX), (narrow / scale - edge) / front), 0, 1);
        _ink.Draw(dc, width / 2, height / 2, lookX, lookY, open, _happy, _squint, scale, squeeze);
    }
}
