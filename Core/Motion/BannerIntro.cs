namespace TzOrbity;

/// <summary>
/// Coreografia do balão de notificação em função do tempo (s): a gota de luz nasce no centro da pílula, dá uma volta por
/// baixo e bate no lugar do ícone; da batida saem a onda, as faíscas, a luz do contorno e o texto. Conta pura, sem janela.
/// </summary>
public static class BannerIntro
{
    /// <summary>Instante da batida (s).</summary>
    public const double Impact = Tz.Banner.Charge + Tz.Banner.Flight;
    /// <summary>Fim de tudo o que se move na entrada (s).</summary>
    public const double Total = Impact + Tz.Banner.After;

    /// <summary>Avanço da gota no caminho: sai devagar e chega acelerando.</summary>
    public static double Travel(double t) => Math.Pow(Math.Clamp((t - Tz.Banner.Charge) / Tz.Banner.Flight, 0, 1), Tz.Banner.Rush);

    /// <summary>Ponto da gota: de <paramref name="from"/> a <paramref name="to"/> por uma curva que passa embaixo.</summary>
    public static Point Drop(double u, Point from, Point to, double floor)
    {
        u = Math.Clamp(u, 0, 1);
        double span = from.X - to.X, v = 1 - u;
        Point a = new(from.X + span * Tz.Banner.Swing, floor), b = new(to.X + span * .35, floor + Tz.Banner.Dip);
        double k0 = v * v * v, k1 = 3 * v * v * u, k2 = 3 * v * u * u, k3 = u * u * u;
        return new Point(k0 * from.X + k1 * a.X + k2 * b.X + k3 * to.X, k0 * from.Y + k1 * a.Y + k2 * b.Y + k3 * to.Y);
    }

    /// <summary>Tamanho da gota: acende no centro e fica cheia durante o voo; some na batida.</summary>
    public static double DropSize(double t) => t >= Impact ? 0 : Ease(t / Tz.Banner.Charge);

    /// <summary>Mola da batida: 0 antes, passa de 1 e assenta em 1.</summary>
    public static double Pop(double t)
    {
        double s = t - Impact;
        if (s <= 0) return 0;
        if (t >= Total) return 1;
        return 1 + Spring.Solve(-1, 0, Tz.Springs.BannerPop.K, Tz.Springs.BannerPop.C, s).value;
    }

    /// <summary>Balanço do ícone (graus): inclinado na batida, zero no fim.</summary>
    public static double Swing(double t)
    {
        double s = t - Impact;
        if (s >= Tz.Banner.After) return 0;
        if (s <= 0) return -Tz.Banner.Tilt;
        double end = 1 - s / Tz.Banner.After;      // fecha exatamente em zero
        return -Tz.Banner.Tilt * Math.Exp(-5.5 * s) * Math.Cos(17 * s) * end;
    }

    /// <summary>Onda que sai do ícone: raio (0 a 1) e luz.</summary>
    public static (double Reach, double Light) Ring(double t, double gap = 0)
    {
        double u = (t - Impact - gap) / Tz.Banner.Ring;
        if (u is <= 0 or >= 1) return (0, 0);
        return (1 - Math.Pow(1 - u, 2.4), Math.Pow(1 - u, 1.6));
    }

    /// <summary>Clarão da batida, 1 → 0.</summary>
    public static double Flash(double t)
    {
        double u = (t - Impact) / Tz.Banner.Flash;
        return u is < 0 or >= 1 ? 0 : (1 - u) * (1 - u);
    }

    /// <summary>Linha <paramref name="i"/> do texto: opacidade e quanto falta para chegar ao lugar (1 → 0).</summary>
    public static (double Opacity, double Away) Line(double t, int i)
    {
        double u = (t - Impact - Tz.Banner.TextFrom - i * Tz.Banner.TextStep) / Tz.Banner.TextTime;
        if (u <= 0) return (0, 1);
        if (u >= 1) return (1, 0);
        return (Ease(Math.Min(1, u * 1.8)), Math.Pow(1 - u, 3));
    }

    /// <summary>Parte acesa do contorno na entrada (0 a 1): cresce do ícone para os dois lados.</summary>
    public static double Edge(double t)
    {
        double u = Math.Clamp((t - Impact) / Tz.Banner.EdgeTime, 0, 1);
        return 1 - Math.Pow(1 - u, 2.6);
    }

    /// <summary>Reflexo que atravessa o cartão (0 a 1); fora desse intervalo não há reflexo.</summary>
    public static double Gleam(double t)
    {
        double u = (t - Impact - Tz.Banner.GleamFrom) / Tz.Banner.GleamTime;
        return u is <= 0 or >= 1 ? 0 : Ease(u);
    }

    /// <summary>Faísca <paramref name="i"/>: deslocamento a partir da batida e luz. Direções fixas, sem sorteio.</summary>
    public static (Vector Offset, double Light) Spark(int i, int count, double t)
    {
        double s = t - Impact, life = Tz.Banner.SparkLife * (.6 + .4 * Noise(i, 7));
        if (s <= 0 || s >= life || count <= 0) return (default, 0);
        double angle = (i + Noise(i, 1) * .8) / count * 2 * Math.PI;
        double speed = Tz.Banner.SparkSpeed * (.35 + .65 * Noise(i, 3));
        double run = speed * (1 - Math.Exp(-Tz.Banner.Drag * s)) / Tz.Banner.Drag;
        // Achatado: o cartão é largo e baixo, e a faísca tem de viver dentro dele.
        return (new Vector(Math.Cos(angle) * run * 1.5, Math.Sin(angle) * run * .55 + Tz.Banner.Gravity * s * s / 2), 1 - s / life);
    }

    static double Noise(int i, int salt)
    {
        double v = Math.Sin(i * 12.9898 + salt * 78.233) * 43758.5453;
        return v - Math.Floor(v);
    }

    static double Ease(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
}
