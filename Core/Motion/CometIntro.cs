namespace TzIsland;

/// <summary>Pose do cometa: posição, direção (radianos), escala de entrada e profundidade (1 = plano da ilha, maior = mais perto).</summary>
public readonly record struct CometPose(double X, double Y, double Angle, double Scale, double Depth);

/// <summary>Grão de luz: posição, raio (DIP) e brilho de 0 a 1 (0 = não desenhar).</summary>
public readonly record struct CometMote(double X, double Y, double Size, double Light);

/// <summary>Faísca do impacto: ponta, cauda, espessura (DIP) e brilho de 0 a 1 (0 = não desenhar).</summary>
public readonly record struct CometSpark(double X, double Y, double TailX, double TailY, double Width, double Light);

/// <summary>Bolinha de olhos que assiste ao voo: escala (0 = não desenhar), olhar e abertura dos olhos.</summary>
public readonly record struct CometWatcher(double Scale, double LookX, double LookY, double Openness);

/// <summary>
/// Física da abertura com cometa (opção "Cometa ao abrir"), em quatro tempos: órbita de 360° com gravidade
/// (sai rápido, plana no ponto mais distante e volta como estilingue), tensão (a poeira é sugada para o ponto de
/// batida), impacto (clarão, ondas e faíscas) e eclipse (a luz percorre o contorno da ilha e se apaga).
/// Tudo é função pura do tempo, sem estado nem alocação — testável no runner. Números em <see cref="Tz.Comet"/>.
/// </summary>
public static class CometIntro
{
    // ---- Intensidade ----

    /// <summary>Duração do voo (s) para a intensidade escolhida.</summary>
    public static double Duration(MotionIntensity i) => Tz.Comet.Flight * i switch
    {
        MotionIntensity.Discreet => 0.8, MotionIntensity.Expressive => 1.2, _ => 1
    };

    public static double RadiusScale(MotionIntensity i) => i switch
    {
        MotionIntensity.Discreet => 0.7, MotionIntensity.Expressive => 1.15, _ => 1
    };

    /// <summary>Quantidade de grãos (poeira ou faíscas) na intensidade escolhida.</summary>
    public static int Amount(int count, MotionIntensity i) => (int)Math.Round(count * i switch
    {
        MotionIntensity.Discreet => 0.55, MotionIntensity.Expressive => 1.3, _ => 1
    });

    /// <summary>Largura de onde a ilha nasce na batida (fração): menor é mais elástico.</summary>
    public static double IslandFrom(MotionIntensity i) => i switch
    {
        MotionIntensity.Discreet => 0.62, MotionIntensity.Expressive => 0.2, _ => Tz.Comet.ScaleFrom
    };

    /// <summary>Altura de onde a ilha nasce: menos achatada que a largura, então a gota se estica para os lados.</summary>
    public static double IslandFromY(MotionIntensity i) => 1 - (1 - IslandFrom(i)) * 0.5;

    public static SpringSpec IslandSpring(MotionIntensity i) => i switch
    {
        MotionIntensity.Discreet => Tz.Springs.Comet.With(0.8, 1.15),
        MotionIntensity.Expressive => Tz.Springs.Comet.With(1.12, 0.92),
        _ => Tz.Springs.Comet
    };

    /// <summary>Mola da altura: a mesma, amortecida até não passar do ponto — só a largura quica.</summary>
    public static SpringSpec IslandSpringY(MotionIntensity i) => IslandSpring(i).With(1, 2);

    /// <summary>
    /// Quanto a largura passa do repouso no pico do quique (fração). A região de clique precisa dessa folga: sem ela
    /// o Windows corta as pontas da ilha enquanto a luz em volta segue inteira.
    /// </summary>
    public static double Overshoot(MotionIntensity i)
    {
        var s = IslandSpring(i);
        double z = s.C / (2 * Math.Sqrt(s.K));
        return z >= 1 ? 0 : (1 - IslandFrom(i)) * Math.Exp(-Math.PI * z / Math.Sqrt(1 - z * z));
    }

    // ---- Órbita ----

    // Elipse relativa ao ponto de batida: o cisalhamento cresce com a altura, então o laço fica inteiro abaixo e inclinado.
    static (double X, double Y) Ellipse(double phi, double rx, double ry)
    {
        double bx = rx * Math.Cos(phi), by = ry * (1 + Math.Sin(phi));
        return (bx + Tz.Comet.Skew * by, by);
    }

    /// <summary>Fator (0 a 1) que encolhe o laço em torno do ponto de batida para o voo inteiro caber na área.</summary>
    public static double Fit(double width, double height, double cx, double top, double rx, double ry)
    {
        if (rx <= 0 || ry <= 0) return 0;
        double f = 1;
        const int n = 96;
        for (int k = 0; k < n; k++)
        {
            var (x, y) = Ellipse(-Math.PI / 2 + Math.Tau * k / n, rx, ry);
            if (x < 0) f = Math.Min(f, Math.Max(0, cx) / -x);
            else if (x > 0) f = Math.Min(f, Math.Max(0, width - cx) / x);
            if (y > 0) f = Math.Min(f, Math.Max(0, height - top) / y);
        }
        return Math.Clamp(f, 0, 1);
    }

    /// <summary>Semieixos do laço: medida fixa escalada pela intensidade e reduzida só se a tela não comportar.</summary>
    public static (double Rx, double Ry) Orbit(double width, double height, double cx, double top, MotionIntensity i = MotionIntensity.Natural)
    {
        double s = RadiusScale(i);
        double rx = Tz.Comet.OrbitWidth / 2 * s, ry = Tz.Comet.OrbitHeight / 2 * s;
        double f = Fit(width, height, cx, top, rx, ry);
        return (rx * f, ry * f);
    }

    /// <summary>
    /// Ângulo percorrido em t (0 a 2π). Cúbica com as velocidades da saída e da chegada dadas por tokens: o meio do
    /// voo, longe da ilha, é o trecho mais lento — é a pausa que cria a expectativa antes do estilingue.
    /// </summary>
    public static double Sweep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        const double a = Tz.Comet.SweepOut, end = Tz.Comet.SweepIn;
        const double b = 3 - 2 * a - end, c = a + end - 2;
        return Math.Tau * (a + (b + c * t) * t) * t;
    }

    public static CometPose Sample(double t, double width, double height, double cx, double top, MotionIntensity i = MotionIntensity.Natural)
    {
        var (rx, ry) = Orbit(width, height, cx, top, i);
        return Pose(t, cx, top, rx, ry);
    }

    /// <summary>Cometa em t (0 a 1) para um laço já calculado por <see cref="Orbit"/>.</summary>
    public static CometPose Pose(double t, double cx, double top, double rx, double ry)
    {
        t = Math.Clamp(t, 0, 1);
        return Around(Sweep(t) / Math.Tau, cx, top, rx, ry) with { Scale = Math.Clamp(t / Tz.Comet.EntryFade, 0, 1) };
    }

    /// <summary>Ponto do laço em <paramref name="turn"/> voltas (0 a 1): direita, baixo, esquerda e de volta ao topo.</summary>
    public static CometPose Around(double turn, double cx, double top, double rx, double ry)
    {
        double phi = -Math.PI / 2 + Math.Tau * turn;
        var (x, y) = Ellipse(phi, rx, ry);
        double sin = Math.Sin(phi), cos = Math.Cos(phi);
        return new CometPose(cx + x, top + y, Math.Atan2(ry * cos, -rx * sin + Tz.Comet.Skew * ry * cos), 1, 1 + Tz.Comet.Depth * sin);
    }

    // ---- Poeira e tensão ----

    // Ruído determinístico por grão (0 a 1): a mesma abertura sempre, sem Random nem tabela.
    static double Hash(int i, int salt)
    {
        double v = Math.Sin(i * 127.1 + salt * 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    static double EaseOut(double u) { u = 1 - Math.Clamp(u, 0, 1); return 1 - u * u * u; }

    /// <summary>Sucção para o ponto de batida: 0 até <see cref="Tz.Comet.GatherFrom"/>, 1 um instante antes da batida.</summary>
    public static double Pull(double t)
    {
        double u = Math.Clamp((t - Tz.Comet.GatherFrom) / (Tz.Comet.GatherTo - Tz.Comet.GatherFrom), 0, 1);
        return u * u * u;
    }

    /// <summary>Carga do ponto de batida antes do impacto (0 a 1).</summary>
    public static double Charge(double t)
    {
        double u = Math.Clamp((t - Tz.Comet.GatherFrom) / (1 - Tz.Comet.GatherFrom), 0, 1);
        return u * u;
    }

    /// <summary>
    /// Grão <paramref name="i"/> de <paramref name="count"/> em t: solta-se do cometa, deriva e cintila. Os da segunda
    /// metade do voo não apagam no caminho — todos chegam ao ponto de batida junto com o cometa.
    /// </summary>
    public static CometMote Mote(int i, int count, double t, double flight, double cx, double top, double rx, double ry)
    {
        double born = 0.04 + 0.86 * (i + Hash(i, 1)) / Math.Max(1, count);
        if (t <= born || t >= 1) return default;
        double age = (t - born) * flight;
        double life = born > 0.45 ? (1 - born) * flight : 0.35 + 0.4 * Hash(i, 2);
        if (age >= life) return default;
        var o = Pose(born, cx, top, rx, ry);
        double along = 26 + 60 * Hash(i, 3), side = (Hash(i, 4) - 0.5) * 84;
        double cos = Math.Cos(o.Angle), sin = Math.Sin(o.Angle);
        double x = o.X + (cos * along - sin * side) * age, y = o.Y + (sin * along + cos * side) * age + 24 * age * age;
        double pull = Pull(t);
        x += (cx - x) * pull; y += (top - y) * pull;
        double u = age / life;
        double twinkle = 0.72 + 0.28 * Math.Sin(age * (16 + 14 * Hash(i, 5)) + i);
        return new CometMote(x, y, (0.7 + 1.3 * Hash(i, 6)) * o.Depth, Math.Clamp(age / 0.05, 0, 1) * (1 - u * u * u) * twinkle);
    }

    /// <summary>
    /// A bolinha acorda com o cometa saindo, segue a volta inteira com um pequeno atraso, pisca enquanto ele está longe,
    /// arregala os olhos quando ele vem na direção dela e os aperta um instante antes da batida.
    /// </summary>
    public static CometWatcher Watcher(double t, double flight, double cx, double top, double rx, double ry)
    {
        double u = (t - Tz.Comet.WatcherIn) / 0.16;
        if (u <= 0) return default;
        double back = Math.Min(1, u) - 1;
        double scale = 1 + 2.4 * back * back * back + 1.4 * back * back;       // entra passando um pouco do tamanho
        double brace = Math.Clamp((t - 0.9) / 0.1, 0, 1);
        scale *= 1 - 0.1 * brace * brace;                                      // encolhe para receber a pancada
        var p = Pose(t - 0.035 / flight, cx, top, rx, ry);
        var (x, y) = EyeBall.Aim(p.X - cx, p.Y - top, Tz.Comet.WatcherReach);
        double fear = Smooth((t - 0.72) / 0.14), shut = Smooth((t - 0.93) / 0.045);
        double open = Smooth((t - Tz.Comet.WatcherIn - 0.05) / 0.09) * EyeBall.Lid((t - 0.45) * flight);
        return new CometWatcher(Math.Max(0, scale), x, y, open * (1 + 0.3 * fear) * (1 - shut));
    }

    static double Smooth(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

    // ---- Impacto (segundos desde a batida) ----

    /// <summary>Clarão: abre rápido e apaga.</summary>
    public static (double Scale, double Opacity) Flash(double s)
    {
        double u = Math.Clamp(s / Tz.Comet.Flash, 0, 1);
        return (0.35 + 0.65 * EaseOut(u), (1 - u) * (1 - u));
    }

    /// <summary>Onda de choque: cresce desacelerando e some. <paramref name="delay"/> separa a segunda onda.</summary>
    public static (double Scale, double Opacity) Shock(double s, double delay = 0)
    {
        if (s < delay) return (0, 0);
        double u = Math.Clamp((s - delay) / Tz.Comet.Shock, 0, 1);
        return (0.06 + 0.94 * EaseOut(u), Math.Pow(1 - u, 1.7));
    }

    /// <summary>Risco de luz horizontal (lente anamórfica): estica e apaga.</summary>
    public static (double Scale, double Opacity) Streak(double s)
    {
        double u = Math.Clamp(s / Tz.Comet.Streak, 0, 1);
        return (0.2 + 0.8 * EaseOut(u), (1 - u) * (1 - u));
    }

    /// <summary>Halo que fica atrás da ilha e se apaga por último.</summary>
    public static double Aura(double s)
    {
        double u = Math.Clamp(s / Tz.Comet.Afterglow, 0, 1);
        return Math.Clamp(s / 0.06, 0, 1) * (1 - u) * (1 - u);
    }

    /// <summary>
    /// Faísca <paramref name="i"/>: leque para baixo e para os lados (acima da ilha é a borda da tela), com arrasto,
    /// gravidade e um viés para a direita — o embalo com que o cometa chega. Nascem junto ao contorno da ilha; poucas
    /// são rápidas e longas, a maioria é lenta e curta, para não virar um leque regular.
    /// </summary>
    public static CometSpark Spark(int i, int count, double s, double cx, double cy, double islandWidth, double scale = 1, double islandHeight = 36)
    {
        s -= 0.07 * Hash(i, 16);      // saem em rajada, não todas no mesmo quadro
        double life = 0.35 + 0.53 * Hash(i, 11);
        if (s <= 0 || s >= life) return default;
        double angle = Math.PI * (-0.06 + 1.12 * Math.Clamp((i + 3 * Hash(i, 12) - 1) / Math.Max(1, count), 0, 1));
        double cos = Math.Cos(angle), sin = Math.Sin(angle), burst = Hash(i, 13);
        double speed = (110 + 600 * burst * burst) * (1 + 0.25 * cos) * scale;
        double x0 = cx + cos * islandWidth * 0.42, y0 = cy + sin * islandHeight * 0.36;
        double back = Math.Max(0, s - 0.035);
        double u = s / life;
        return new CometSpark(x0 + cos * speed * Drag(s), y0 + sin * speed * 0.75 * Drag(s) + Tz.Comet.Gravity / 2 * s * s,
            x0 + cos * speed * Drag(back), y0 + sin * speed * 0.75 * Drag(back) + Tz.Comet.Gravity / 2 * back * back,
            (0.7 + 1.5 * Hash(i, 14)) * (1 - 0.5 * u), Math.Clamp(s / 0.04, 0, 1) * (1 - u * u) * (0.55 + 0.45 * Hash(i, 15)));
    }

    static double Drag(double s) => (1 - Math.Exp(-Tz.Comet.Drag * s)) / Tz.Comet.Drag;

    /// <summary>
    /// Brilho do contorno em <paramref name="along"/> (0 = centro do topo, 1 = centro da base): duas frentes de luz
    /// descem pelos lados, encontram-se embaixo e deixam um rastro que se apaga.
    /// </summary>
    public static double Corona(double along, double s)
    {
        if (s <= 0 || s >= Tz.Comet.Afterglow) return 0;
        double head = 1.12 * EaseOut(s / Tz.Comet.CoronaRun), u = s / Tz.Comet.Afterglow;
        double d = (along - head) / 0.14;
        double wave = Math.Exp(-d * d) * Math.Clamp(1.6 * (1 - u), 0, 1), trail = along < head ? 0.7 * Math.Pow(1 - u, 1.5) : 0;
        return Math.Clamp(wave * (1 - u) + trail, 0, 1);
    }

    /// <summary>
    /// Ponto da metade direita do contorno (0 = centro do topo, 1 = centro da base) relativo ao centro do topo; a outra
    /// metade é o espelho em X. <paramref name="topR"/> 0 = ilha colada na borda (Clássico).
    /// </summary>
    public static (double X, double Y) Outline(double along, double w, double h, double topR, double baseR)
    {
        double max = Math.Min(w, h) / 2;
        topR = Math.Clamp(topR, 0, max); baseR = Math.Clamp(baseR, 0, Math.Min(w / 2, h - topR));
        double top = w / 2 - topR, a1 = topR * Math.PI / 2, side = h - topR - baseR, a2 = baseR * Math.PI / 2, bottom = w / 2 - baseR;
        double d = Math.Clamp(along, 0, 1) * (top + a1 + side + a2 + bottom);
        if (d <= top) return (d, 0);
        d -= top;
        if (d < a1) return (w / 2 - topR + topR * Math.Sin(d / topR), topR - topR * Math.Cos(d / topR));
        d -= a1;
        if (d <= side) return (w / 2, topR + d);
        d -= side;
        if (d < a2) return (w / 2 - baseR + baseR * Math.Cos(d / baseR), h - baseR + baseR * Math.Sin(d / baseR));
        d -= a2;
        return (Math.Max(0, w / 2 - baseR - d), h);
    }

    /// <summary>
    /// Área de desenho em volta do ponto de batida: meia largura e altura abaixo dele. A janela em camadas custa pela
    /// área, então ela cobre só o que a animação alcança, e não o monitor inteiro.
    /// </summary>
    public static (double Half, double Below) Extent(double rx, double ry)
    {
        double k = Tz.Comet.Skew * ry;
        double orbit = k + Math.Sqrt(rx * rx + k * k);
        return (Math.Max(orbit, Tz.Comet.ShockRadius) + Tz.Comet.Margin,
            Math.Max(2 * ry, Tz.Comet.ShockRadius * Tz.Comet.ShockTilt) + Tz.Comet.Margin);
    }

    // ---- Quando toca ----

    /// <summary>Toca agora: animações permitidas e opção ligada (ou pré-visualização).</summary>
    public static bool Enabled(AppSettings s, bool force = false) => s.Animate && (force || s.CometIntro);

    /// <summary>
    /// Quando o cometa pode tocar na abertura: <see cref="Enabled"/>, ilha visível, fora de harness
    /// offscreen/sessão efêmera e uma vez por execução.
    /// </summary>
    public static bool Allowed(AppSettings s, bool renderOnly = false, bool ephemeral = false, bool played = false, bool visible = true) =>
        visible && !renderOnly && !ephemeral && !played && Enabled(s);
}
