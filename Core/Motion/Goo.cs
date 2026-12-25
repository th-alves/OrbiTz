namespace TzOrbity;

/// <summary>
/// O chiclete da ilha, para dois botões lado a lado: esticam um pescoço ao se separar, ele rompe, as pontas recolhem e os
/// dois assentam. É a mesma ideia da ilha descolando do topo da tela. Só contas: quem desenha passa o contexto.
/// </summary>
public static class Goo
{
    /// <summary>Distância em que o pescoço rompe (DIP), tempo esticando até lá, tempo até assentar e tempo das pontas recolhendo (s).</summary>
    public const double Snap = 15, Pull = .2, Settle = .34, Recoil = .16;

    /// <summary>Separação <paramref name="t"/> segundos depois de começar a puxar, de <paramref name="from"/> até <paramref name="rest"/>. Age: tempo desde que rompeu; negativo = ainda juntos.</summary>
    public static (double Gap, double Age) Split(double t, double from, double rest)
    {
        if (t <= 0) return (from, -1);
        // Resiste no começo e escapa no fim, como goma.
        if (t < Pull) { double u = t / Pull; return (from + (Snap - from) * (.35 * u + .65 * u * u), -1); }
        double s = t - Pull;
        if (s >= Settle) return (rest, s);
        return (rest + (Snap - rest) * Math.Exp(-13 * s) * Math.Cos(24 * s) * (1 - s / Settle), s);
    }

    public static double Ease(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
    /// <summary>Mola curta, que passa um pouco do alvo: 0 no começo, 1 no fim.</summary>
    public static double Bounce(double t) => t <= 0 ? 0 : t >= .5 ? 1 : 1 - Math.Exp(-12 * t) * Math.Cos(14 * t) * (1 - t / .5);

    /// <summary>
    /// O pescoço entre a ponta direita de um (<paramref name="left"/>) e a esquerda do outro (<paramref name="right"/>), à altura
    /// <paramref name="y"/>, com pontas redondas de raio <paramref name="r"/>.
    /// </summary>
    public static void Neck(StreamGeometryContext ctx, double left, double right, double y, double r)
    {
        double gap = Math.Clamp((right - left) / Snap, 0, 1), c1 = left - r, c2 = right + r;
        if (c2 - c1 < 1) return;
        double waist = r * Math.Pow(1 - gap, 1.35), turn = gap * .95, mid = (left + right) / 2;
        double x1 = c1 + r * Math.Sin(turn), x2 = c2 - r * Math.Sin(turn), h = r * Math.Cos(turn);
        // Sai pela tangente da ponta redonda e chega deitado na cintura.
        double reach = (mid - x1) * .55, dx = reach * Math.Cos(turn), dy = reach * Math.Sin(turn);
        ctx.BeginFigure(new Point(x1, y - h), true, true);
        ctx.BezierTo(new Point(x1 + dx, y - h + dy), new Point(mid - reach, y - waist), new Point(mid, y - waist), true, true);
        ctx.BezierTo(new Point(mid + reach, y - waist), new Point(x2 - dx, y - h + dy), new Point(x2, y - h), true, true);
        ctx.LineTo(new Point(x2, y + h), true, true);
        ctx.BezierTo(new Point(x2 - dx, y + h - dy), new Point(mid + reach, y + waist), new Point(mid, y + waist), true, true);
        ctx.BezierTo(new Point(mid - reach, y + waist), new Point(x1 + dx, y + h - dy), new Point(x1, y + h), true, true);
    }

    /// <summary>A ponta que sobrou do pescoço, recolhendo. <paramref name="side"/>: 1 aponta para a direita, -1 para a esquerda.</summary>
    public static void Tip(StreamGeometryContext ctx, double edge, double y, double r, int side, double age)
    {
        double left = 1 - Ease(age / Recoil);
        if (age < 0 || left <= .01) return;
        double turn = .95 * left, inner = edge - side * r * (1 - Math.Sin(turn)), h = r * Math.Cos(turn), tip = edge + side * Snap * .5 * left;
        double bend = (tip - inner) * .5;
        h *= side;       // sempre no sentido horário, como os corpos: ao contrário, a ponta viraria um furo
        ctx.BeginFigure(new Point(inner, y - h), true, true);
        ctx.BezierTo(new Point(inner + bend, y - h * .35), new Point(tip - bend * .6, y), new Point(tip, y), true, true);
        ctx.BezierTo(new Point(tip - bend * .6, y), new Point(inner + bend, y + h * .35), new Point(inner, y + h), true, true);
    }

    /// <summary>Retângulo de cantos redondos no sentido horário, com o canto de baixo à direita ou à esquerda à parte.</summary>
    public static void Body(StreamGeometryContext ctx, Rect b, double r, double? right = null, double? left = null)
    {
        double most = Math.Min(b.Width, b.Height) / 2;
        r = Math.Clamp(r, 0, most);
        double br = Math.Clamp(right ?? r, 0, most), bl = Math.Clamp(left ?? r, 0, most);
        void Arc(double x, double y, double q) => ctx.ArcTo(new Point(x, y), new Size(q, q), 0, false, SweepDirection.Clockwise, true, true);
        ctx.BeginFigure(new Point(b.Left + r, b.Top), true, true);
        ctx.LineTo(new Point(b.Right - r, b.Top), true, true); Arc(b.Right, b.Top + r, r);
        ctx.LineTo(new Point(b.Right, b.Bottom - br), true, true); Arc(b.Right - br, b.Bottom, br);
        ctx.LineTo(new Point(b.Left + bl, b.Bottom), true, true); Arc(b.Left, b.Bottom - bl, bl);
        ctx.LineTo(new Point(b.Left, b.Top + r), true, true); Arc(b.Left + r, b.Top, r);
    }
}
