namespace TzIsland;

/// <summary>Olhos espelhados em uma caixa de 54 × 18, brancos e sem pupilas. A ilha controla a pose.</summary>
internal sealed class BlinkEyes : FrameworkElement
{
    const double DesignWidth = 54, DesignHeight = 18;
    readonly PathGeometry _eyes = new();
    double _openness = 1;
    double _gaze;
    double _happy;
    double _squint, _down;

    public BlinkEyes()
    {
        IsHitTestVisible = false;
        for (int side = 0; side < 2; side++)
        {
            var figure = new PathFigure { IsClosed = true };
            figure.Segments.Add(new BezierSegment());
            figure.Segments.Add(new BezierSegment());
            figure.Segments.Add(new BezierSegment());
            _eyes.Figures.Add(figure);
        }
    }

    /// <param name="openness">0 fechado a 1 aberto (até 1,4 nos olhos assustados).</param>
    /// <param name="gaze">-1 esquerda a 1 direita.</param>
    /// <param name="happy">1 desenha os olhos fechados em arco para cima.</param>
    /// <param name="squint">1 estreita um dos olhos (desconfiado).</param>
    public void SetPose(double openness, double gaze = 0, double happy = 0, double squint = 0, double down = 0)
    {
        if (!double.IsFinite(down) || !double.IsFinite(openness) || !double.IsFinite(gaze) || !double.IsFinite(happy) || !double.IsFinite(squint)) return;
        openness = Math.Clamp(openness, 0, 1.4);
        gaze = Math.Clamp(gaze, -1, 1);
        happy = Math.Clamp(happy, 0, 1);
        squint = Math.Clamp(squint, 0, 1);
        down = Math.Clamp(down, 0, 1);
        if (_down == down && _openness == openness && _gaze == gaze && _happy == happy && _squint == squint) return;
        _down = down;
        _openness = openness;
        _gaze = gaze;
        _happy = happy;
        _squint = squint;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(1, Math.Min(RenderSize.Width / DesignWidth, RenderSize.Height / DesignHeight));
        if (scale <= 0) return;
        // Reserve espaço para virar mesmo quando o relógio divide a ilha com mídia.
        double turn = _gaze * Math.Min(1, _openness);
        double halfWidth = RenderSize.Width / 2;
        double shift = Math.Min(7 * scale, halfWidth - 23 * scale) * turn;
        double span = Math.Min(scale, (halfWidth - Math.Abs(shift)) / 27);
        double cx = halfWidth + shift, cy = RenderSize.Height / 2 + scale * _down * 1.5;
        double arch = _happy * 3.2;                 // arco feliz: sobe o meio do olho fechado (∩)
        for (int side = 0; side < 2; side++)
        {
            double direction = side == 0 ? -1 : 1;
            // O olho oposto estreita enquanto o outro conduz o olhar; "desconfiado" estreita o olho direito.
            // A surpresa arredonda a pálpebra superior sem ultrapassar a caixa de desenho.
            double lift = Math.Max(0, _openness - 1) * 2.5;
            double opening = Math.Min(1, _openness) * (1 - .24 * Math.Max(0, -direction * turn) - _squint * (side == 1 ? .55 : 0));
            Point P(double x, double closed, double open) =>
                new(cx + direction * span * x,
                    cy + scale * (closed + opening * (open - closed)
                                  - arch * Math.Sin(Math.PI * Math.Clamp((27 - x) / 24, 0, 1))));

            var figure = _eyes.Figures[side];
            var upper = (BezierSegment)figure.Segments[0];
            var inner = (BezierSegment)figure.Segments[1];
            var outer = (BezierSegment)figure.Segments[2];
            figure.StartPoint = P(27, 0, -9);
            upper.Point1 = P(20, -0.7, -6 - 3 * lift);
            upper.Point2 = P(8, -0.7, 1 - 7 * lift);
            upper.Point3 = P(3, 0, 5);
            inner.Point1 = P(6, 0.4, 7.5);
            inner.Point2 = P(10, 0.5, 9);
            inner.Point3 = P(14, 0.5, 9);
            outer.Point1 = P(23, 0.5, 9);
            outer.Point2 = P(27, 0.3, 2);
            outer.Point3 = figure.StartPoint;
        }
        dc.DrawGeometry(K.White, null, _eyes);
    }
}
