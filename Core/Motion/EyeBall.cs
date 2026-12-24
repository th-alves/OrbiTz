namespace TzOrbity;

/// <summary>
/// Os olhos malvados da ilha, pintados NA esfera e não na frente dela. Cada olho é uma lâmina fechada de três Béziers:
/// sobrancelha pesada descendo para o nariz, barriga funda e a ponta de fora virada para cima. Olhar para o lado gira o
/// rosto: todos os pontos percorrem a curva, então o olho que chega perto da borda encurta e afina sozinho enquanto o
/// outro abre, e um olhar em diagonal inclina o par. Um único olhar move os dois: eles nunca discordam.
/// Função pura, sem estado nem alocação. Números em <see cref="Tz.Eyes"/>.
/// O rosto esférico é adaptado do componente "Eye tracker", de Bencho (MIT, bencho.dev/licence).
/// </summary>
public static class EyeBall
{
    /// <summary>Um rosto esférico: raio (DIP) e quanto ele gira para os lados e na vertical (seno).</summary>
    public readonly record struct Face(double Radius, double Turn, double Nod);
    public static readonly Face Front = new(Tz.Eyes.Radius, Tz.Eyes.Turn, Tz.Eyes.Nod);
    public static readonly Face Ball = new(Tz.Eyes.BallRadius, Tz.Eyes.BallTurn, Tz.Eyes.BallNod);

    /// <summary>Pontos do contorno: início (a ponta de fora) e três Béziers de três pontos; o último fecha no início.</summary>
    public const int Points = 10;

    // Contornos do olho direito em DIP, a partir do centro do rosto (x para fora, y para baixo); o esquerdo é o espelho.
    // Ponta de fora | sobrancelha, sobrancelha, canto de dentro | barriga, barriga, fundo | lado, lado.
    // A mesma ordem em todas as poses: a passagem de uma para outra é só a média dos pontos.
    static readonly Point[] Open =   // a sobrancelha afunda no olho: é esse peso que faz a cara feia
    [
        new(27, -9), new(19.5, -3.6), new(10.5, 1.2), new(2.6, 5.2), new(5.4, 7.6), new(9.6, 9), new(14, 9), new(21.5, 9), new(25.2, 2.6)
    ];
    static readonly Point[] Shut =   // fechado ainda é um corte inclinado, nunca um traço reto e manso
    [
        new(26.8, -1.6), new(20.5, 1.9), new(11, 4), new(3, 4.6), new(6.5, 5), new(10.5, 5.2), new(14, 4.9), new(19.5, 4.3), new(23.8, 2)
    ];
    static readonly Point[] Wide =   // arregalado: a sobrancelha estufa e a ponta sobe, mas o canto de dentro continua baixo
    [
        new(28, -11.5), new(18.5, -8.6), new(8.5, -2.2), new(2.4, 4.6), new(4.6, 8.4), new(9, 11), new(14, 11), new(22.5, 11), new(26.6, 3)
    ];
    static readonly Point[] Grin =   // risada de vilão: a pálpebra de baixo é empurrada para cima e a sobrancelha continua inclinada
    [
        new(27.4, -7.2), new(19.5, -3.8), new(10.5, .4), new(2.6, 6), new(7.4, 4), new(11.8, 2.1), new(16.6, 2.1), new(22, 2.1), new(26.4, 3.8)
    ];

    static readonly Point[] Joy =    // alegria de verdade: meia-lua, com o canto de fora ainda um pouco mais alto
    [
        new(27.4, .6), new(23.4, -13.2), new(9, -12.2), new(2.8, 4.8), new(6.6, -.6), new(10.6, -2.6), new(15, -2.6), new(20, -2.6), new(24.2, -1.6)
    ];

    /// <summary>
    /// Para onde o rosto aponta quando algo está a (dx, dy): centrado em cima do alvo e cada vez mais virado com a
    /// distância, sem nunca dar as costas.
    /// </summary>
    public static (double X, double Y) Aim(double dx, double dy, double reach)
    {
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (!(d > 1e-6) || !(reach > 0) || !double.IsFinite(d)) return (0, 0);
        double far = Math.Min(Tz.Eyes.Far, Math.Tanh(d / reach) * 0.95);
        return (dx / d * far, dy / d * far);
    }

    /// <summary>Piscada natural (s): desce e sobe como um aperto na altura, 1 fora dela.</summary>
    public static double Lid(double seconds) =>
        seconds <= 0 || seconds >= Tz.Eyes.BlinkTime ? 1 : 1 - 0.96 * Math.Sin(seconds / Tz.Eyes.BlinkTime * Math.PI);

    /// <summary>Fração do giro vertical que move os olhos no máximo <paramref name="room"/> DIP (rosto na escala dada).</summary>
    public static double Rise(double room, double scale) =>
        scale <= 0 ? 0 : Math.Clamp(room / (Tz.Eyes.Radius * scale * Tz.Eyes.Nod), 0, 1);

    /// <summary>Até onde a ponta de fora chega (DIP na escala 1) com o olhar horizontal dado.</summary>
    public static double Reach(double lookX) => Math.Abs(Project(Tz.Eyes.HalfWidth, 0, Math.Abs(lookX), 0, Front).X);

    /// <summary>Escreve o contorno de um olho em <paramref name="into"/>, relativo ao centro do rosto, na escala 1.</summary>
    /// <param name="side">0 = olho esquerdo, 1 = direito.</param>
    /// <param name="lookX">Olhar horizontal, -1 a 1.</param>
    /// <param name="lookY">Olhar vertical, -1 (cima) a 1 (baixo); reduza por <see cref="Rise"/> numa faixa baixa.</param>
    /// <param name="openness">0 fechado, 1 aberto, até 1,4 arregalado.</param>
    /// <param name="happy">1 = risada malvada; daí até 2, a meia-lua de quem comemora.</param>
    /// <param name="squint">1 = desconfiado: o olho direito estreita e o esquerdo acompanha um pouco.</param>
    /// <param name="into">Pelo menos <see cref="Points"/> posições.</param>
    public static void Contour(int side, double lookX, double lookY, double openness, double happy, double squint, Span<Point> into)
        => Contour(side, lookX, lookY, openness, happy, squint, into, Front);

    /// <inheritdoc cref="Contour(int, double, double, double, double, double, Span{Point})"/>
    public static void Contour(int side, double lookX, double lookY, double openness, double happy, double squint, Span<Point> into, in Face face)
    {
        double open = Math.Clamp(openness, 0, 1.4), wide = Math.Max(0, open - 1) / 0.4;
        open = Math.Min(1, open) * (1 - (side == 1 ? 0.6 : 0.18) * squint);
        double mirror = side == 0 ? -1 : 1, joy = Math.Clamp(happy - 1, 0, 1);
        happy = Math.Clamp(happy, 0, 1);
        for (int i = 0; i < Points - 1; i++)
        {
            double x = Shut[i].X + (Open[i].X - Shut[i].X) * open + (Wide[i].X - Open[i].X) * wide * open;
            double y = Shut[i].Y + (Open[i].Y - Shut[i].Y) * open + (Wide[i].Y - Open[i].Y) * wide * open;
            x += (Grin[i].X - x) * happy;
            y += (Grin[i].Y - y) * happy;
            x += (Joy[i].X - x) * joy;
            y += (Joy[i].Y - y) * joy;
            into[i] = Project(mirror * x, y, lookX, lookY, face);
        }
        into[Points - 1] = into[0];
    }

    // Do rosto de frente para o rosto girado: sobe o ponto à esfera, gira na horizontal, depois na vertical, e olha de frente.
    static Point Project(double x, double y, double lookX, double lookY, in Face face)
    {
        double sx = Math.Clamp(lookX, -1, 1) * face.Turn, sy = Math.Clamp(lookY, -1, 1) * face.Nod;
        double cx = Math.Sqrt(1 - sx * sx), cy = Math.Sqrt(1 - sy * sy);
        x /= face.Radius; y /= face.Radius;
        double z = Math.Sqrt(Math.Max(0, 1 - x * x - y * y));
        double depth = Math.Max(0, z * cx - x * sx);
        return new Point((x * cx + z * sx) * face.Radius, (y * cy + depth * sy) * face.Radius);
    }
}
