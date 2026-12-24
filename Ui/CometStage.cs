using System.Windows.Media.Imaging;

namespace TzOrbity;

/// <summary>Silhueta do corpo da ilha, em DIP; TopRadius 0 = colada na borda (Clássico).</summary>
public readonly record struct CometShape(double Width, double Height, double TopRadius, double BaseRadius);

/// <summary>
/// Desenho da abertura com cometa: órbita com fita iridescente, poeira, carga, impacto e coroa no contorno da ilha.
/// A física é toda de <see cref="CometIntro"/>; aqui só se desenha o instante pedido, num único
/// <see cref="DrawingVisual"/> (sem layout). Pincéis, canetas e manchas nascem congelados no construtor: por quadro
/// nada novo é criado além do que o próprio RenderOpen exige. As manchas de luz pequenas são texturas, e não degradês
/// radiais: são centenas por quadro, e com degradê a animação caía para metade da taxa de um monitor de 144 Hz.
/// </summary>
public sealed class CometStage : FrameworkElement
{
    const int Levels = 20;          // degraus de opacidade das peças pequenas
    const int DepthLevels = 9;      // degraus de espessura da fita pela profundidade
    const int Hot = 24;             // trechos da fita com filamento quente por dentro
    const int Halos = 24;           // manchas do halo ao longo da fita
    const int Rim = 72;             // pontos de cada metade do contorno
    const int RimStep = 3;          // um brilho largo a cada tantos pontos do fio de luz
    const double RimCore = 4;       // raio de cada ponto do fio de luz (DIP)
    const int Sprite = 32;          // lado da textura das manchas (px)
    const int Bands = 8;            // faixas de cor do contorno
    const double RimGlow = 15;      // alcance do brilho do contorno (DIP)
    const int Widths = 6;           // degraus de espessura das faíscas
    const double WidthMin = 0.5, WidthStep = 0.38;
    const double WatcherHold = 0.06;   // a bolinha sobra após a batida (s): cobre o quadro de atraso da ilha
    // Raio do rosto dentro da bolinha (fração). A projeção nunca passa do raio do rosto e o traço soma 0,55 em 36:
    // com 0,94 a ponta de fora chega no máximo a 0,955 do círculo, em qualquer olhar, e os olhos ficam grandes.
    const double WatcherFace = 0.94;

    readonly DrawingVisual _visual = new();
    // Bolinha de olhos (null = desligada): desenhista, corpo, fio de luz na borda e o giro dele.
    readonly EyeInk? _eyes;
    readonly Brush? _ball;
    readonly Pen? _ballEdge;
    readonly RotateTransform? _edgeTurn;
    readonly Point _center;
    readonly double _rx, _ry, _scale;
    readonly CometShape _shape;
    readonly MotionIntensity _intensity;
    readonly int _motes, _sparks;

    readonly CometPose[] _path = new CometPose[Tz.Comet.Ribbon + 1];
    readonly Pen[][] _ribbon = new Pen[Tz.Comet.Ribbon][];
    readonly Pen[][] _hot = new Pen[Hot][];
    readonly ImageSource[] _halo = new ImageSource[Halos];
    readonly Brush[][] _dust = new Brush[3][];
    readonly ImageSource[][] _dustGlow = new ImageSource[3][];
    readonly Pen[][][] _spark = new Pen[2][][];
    readonly ImageSource[][] _rimGlow = new ImageSource[Bands][], _rimLine = new ImageSource[Bands][];
    readonly Point[] _rim = new Point[Rim];
    readonly Vector[] _normal = new Vector[Rim];

    readonly Brush _glow, _inner, _core, _glint, _charge, _aura, _shockA, _shockB, _streak, _streakSoft, _flash;

    /// <summary>Duração do voo (s).</summary>
    public double Flight { get; }
    /// <summary>Voo mais o que sobra depois da batida (s).</summary>
    public double Total { get; }
    /// <summary>Escala viva da ilha (origem: centro do topo); null = 1.</summary>
    public ScaleTransform? Island { get; set; }

    /// <param name="width">Largura do palco (DIP).</param>
    /// <param name="height">Altura do palco (DIP).</param>
    /// <param name="center">Ponto de batida dentro do palco: o centro da ilha.</param>
    public CometStage(double width, double height, Point center, double rx, double ry, CometShape shape,
        MotionIntensity intensity, Color accent, bool watcher = false)
    {
        Width = width; Height = height; IsHitTestVisible = false;
        _center = center; _rx = rx; _ry = ry; _shape = shape; _intensity = intensity;
        _scale = CometIntro.RadiusScale(intensity);
        _motes = CometIntro.Amount(Tz.Comet.Motes, intensity);
        _sparks = CometIntro.Amount(Tz.Comet.Sparks, intensity);
        Flight = CometIntro.Duration(intensity);
        Total = Flight + Tz.Comet.Afterglow;

        var white = Mix(accent, Colors.White, 0.85);
        var sky = ((SolidColorBrush)K.Sky).Color;
        var violet = ((SolidColorBrush)K.Violet).Color;
        // Acento quente passa pelo violeta antes do azul: misturado direto com o céu, o laranja vira cinza.
        if (accent.R > accent.G && accent.R > accent.B) (sky, violet) = (violet, sky);
        // Os tons do app são pastéis: sobre um papel de parede claro a luz sumiria. O brilho usa os mesmos tons, vivos.
        var vivid = Vivid(accent);
        var vividSky = Vivid(sky);
        var vividViolet = Vivid(violet);

        // Fita: branco na cabeça, acento, céu e violeta na cauda. Alfa cheio enquanto é grossa (emenda com alfa vira conta).
        for (int k = 0; k < _ribbon.Length; k++)
        {
            double u = (k + 0.5) / _ribbon.Length, width0 = 0.4 + (Tz.Comet.Core - 0.4) * Math.Pow(1 - u, 1.5);
            var color = Aurora(u, white, accent, sky, violet);
            _ribbon[k] = ByDepth(Solid(color, Math.Clamp((width0 - 0.35) / 1.25, 0, 1)), width0);
            if (k < Hot)
            {
                double v = (double)k / Hot;
                _hot[k] = ByDepth(Solid(Mix(white, color, v), 1), width0 * 0.42 * (1 - v));
            }
        }
        for (int j = 0; j < Halos; j++)
        {
            double u = j / (Halos - 1.0);
            _halo[j] = Spot(Aurora(Math.Max(0.14, u), white, vivid, vividSky, vividViolet), 0.05 + 0.2 * (1 - u));
        }

        for (int c = 0; c < 3; c++)
        {
            var color = c == 0 ? white : c == 1 ? accent : sky;
            _dust[c] = new Brush[Levels]; _dustGlow[c] = new ImageSource[Levels];
            for (int l = 0; l < Levels; l++)
            {
                double a = l / (Levels - 1.0);
                _dust[c][l] = Solid(color, a);
                _dustGlow[c][l] = Spot(c == 2 ? vividSky : vivid, 0.5 * a);
            }
        }

        // Faíscas: a cor acompanha o brilho (branco quando nasce, acento ou céu quando apaga).
        for (int v = 0; v < 2; v++)
        {
            _spark[v] = new Pen[Levels][];
            for (int l = 0; l < Levels; l++)
            {
                double a = l / (Levels - 1.0);
                var brush = Solid(Mix(v == 0 ? vivid : vividSky, white, Math.Clamp((a - 0.3) / 0.6, 0, 1)), a);
                _spark[v][l] = new Pen[Widths];
                for (int w = 0; w < Widths; w++) _spark[v][l][w] = Stroke(brush, WidthMin + w * WidthStep, PenLineCap.Round);
            }
        }

        for (int b = 0; b < Bands; b++)
        {
            double hue = 0.14 + 0.86 * b / (Bands - 1.0);
            Color color = Aurora(hue, white, accent, sky, violet), deep = Aurora(hue, white, vivid, vividSky, vividViolet);
            _rimGlow[b] = new ImageSource[Levels]; _rimLine[b] = new ImageSource[Levels];
            for (int l = 0; l < Levels; l++)
            {
                double a = l / (Levels - 1.0);
                _rimGlow[b][l] = Spot(deep, 0.6 * a);
                _rimLine[b][l] = Spot(Mix(color, white, 0.6), a);
            }
        }

        // Contorno relativo ao centro do topo (metade direita) e a normal de cada ponto, para fora da ilha.
        for (int i = 0; i < Rim; i++)
        {
            var (x, y) = CometIntro.Outline(i / (Rim - 1.0), shape.Width, shape.Height, shape.TopRadius, shape.BaseRadius);
            _rim[i] = new Point(x, y);
        }
        for (int i = 0; i < Rim; i++)
        {
            var t = _rim[Math.Min(Rim - 1, i + 1)] - _rim[Math.Max(0, i - 1)];
            var n = new Vector(t.Y, -t.X);
            if (n.LengthSquared > 1e-9) n.Normalize();
            _normal[i] = n;
        }

        _glow = Soft(vivid, 0.6);
        _inner = Radial(At(white, 0.95, 0), At(Mix(accent, white, 0.35), 0.75, 0.35), At(vivid, 0.25, 0.7), At(vivid, 0, 1));
        _core = Solid(white, 1);
        _glint = Soft(white, 0.9);
        _charge = Radial(At(white, 0.9, 0), At(vivid, 0.45, 0.35), At(vivid, 0.12, 0.7), At(vivid, 0, 1));
        _aura = Radial(At(vivid, 0.8, 0), At(Mix(vivid, vividSky, 0.6), 0.42, 0.45), At(vividSky, 0.12, 0.75), At(vividSky, 0, 1));
        // Frente fina e clara com uma esteira que some para dentro: lê como luz se abrindo, não como um anel desenhado.
        _shockA = Radial(At(vivid, 0, 0.55), At(vivid, 0.08, 0.85), At(vividSky, 0.34, 0.94), At(Mix(sky, white, 0.55), 0.95, 0.972), At(vividSky, 0, 1));
        _shockB = Radial(At(vividViolet, 0, 0.45), At(vividViolet, 0.2, 0.78), At(vividViolet, 0, 1));
        _streak = Radial(At(white, 0.95, 0), At(Mix(accent, white, 0.4), 0.6, 0.4), At(accent, 0, 1));
        _streakSoft = Soft(Mix(vivid, vividSky, 0.5), 0.42);
        _flash = Radial(At(white, 1, 0), At(white, 0.85, 0.2), At(vivid, 0.5, 0.48), At(vivid, 0, 1));

        if (watcher)
        {
            _eyes = new EyeInk(EyeBall.Ball);
            // Quase preta como a ilha, com a luz entrando por cima para ler como esfera.
            var body = new RadialGradientBrush(new GradientStopCollection
            {
                At(Mix(K.BgColor, Colors.White, 0.16), 1, 0), At(Mix(K.BgColor, Colors.White, 0.05), 1, 0.6), At(K.BgColor, 1, 1)
            }) { GradientOrigin = new Point(0.45, 0.2) };
            body.Freeze();
            _ball = body;
            // Fio de acento: forte de um lado só, e esse lado é girado para onde está o cometa.
            var edge = new LinearGradientBrush(new GradientStopCollection
            {
                At(accent, 0.12, 0), At(accent, 0.2, 0.5), At(accent, 0.85, 1)
            }, new Point(0, 0.5), new Point(1, 0.5));
            edge.Freeze();
            _ballEdge = Stroke(edge, 1, PenLineCap.Flat);
            _edgeTurn = new RotateTransform(0, center.X, center.Y);
        }

        AddVisualChild(_visual);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _visual;

    /// <summary>Desenha o instante <paramref name="time"/> (s desde o início); a partir de <see cref="Total"/> fica vazio.</summary>
    public void Render(double time)
    {
        using var dc = _visual.RenderOpen();
        if (time >= Total) return;
        time = Math.Max(0, time);
        double t = time / Flight;
        bool flying = time < Flight;

        if (flying) Charge(dc, t);
        // Antes da fita, da poeira e do clarão: a luz passa por cima dela.
        if (time < Flight + WatcherHold) Watch(dc, t);
        Ribbon(dc, t);
        if (flying)
        {
            Dust(dc, t);
            Head(dc, t);
            return;
        }

        double s = time - Flight;
        Aura(dc, s);
        Shock(dc, _shockA, CometIntro.Shock(s), 1);
        Shock(dc, _shockB, CometIntro.Shock(s, Tz.Comet.ShockGap), 0.7);
        if (_intensity != MotionIntensity.Discreet) Streak(dc, s);
        Flash(dc, s);
        Sparks(dc, s);
        Corona(dc, s);
    }

    // ---------------- Voo ----------------

    void Charge(DrawingContext dc, double t)
    {
        double charge = CometIntro.Charge(t);
        if (charge <= 0) return;
        double r = 10 + 34 * charge;
        dc.PushOpacity(charge);
        dc.DrawEllipse(_charge, null, _center, r, r);
        dc.Pop();
    }

    // A bolinha assiste ao voo do ponto de batida. Depois de t = 1 a física já a entrega de olhos fechados.
    void Watch(DrawingContext dc, double t)
    {
        if (_eyes == null) return;
        var w = CometIntro.Watcher(t, Flight, _center.X, _center.Y, _rx, _ry);
        double r = Tz.Comet.WatcherSize * _shape.Height * w.Scale;
        if (r < 0.5) return;
        dc.DrawEllipse(_ball, null, _center, r, r);
        _edgeTurn!.Angle = Math.Atan2(w.LookY, w.LookX) * 180 / Math.PI;
        dc.PushTransform(_edgeTurn);
        dc.DrawEllipse(null, _ballEdge, _center, r - 0.5, r - 0.5);   // meia espessura para dentro
        dc.Pop();
        // Sem Rise: a bolinha é redonda e usa o giro vertical inteiro.
        _eyes.Draw(dc, _center.X, _center.Y, w.LookX, w.LookY, w.Openness, 0, 0, r * WatcherFace / Tz.Eyes.BallRadius);
    }

    // Depois da batida t passa de 1: a pose satura no ponto de batida e a cauda escorre para dentro da ilha.
    void Ribbon(DrawingContext dc, double t)
    {
        const double span = Tz.Comet.RibbonSpan;
        if (t - span >= 1) return;
        double lit = Math.Clamp(t / Tz.Comet.EntryFade, 0, 1);
        if (lit <= 0) return;
        dc.PushOpacity(lit);

        for (int j = Halos - 1; j >= 0; j--)
        {
            double u = j / (Halos - 1.0), pt = t - span * u;
            if (pt <= 0 || pt >= 1) continue;
            var p = CometIntro.Pose(pt, _center.X, _center.Y, _rx, _ry);
            double r = (10 + 16 * u) * p.Depth;
            Stamp(dc, _halo[j], p.X, p.Y, r);
        }

        for (int k = 0; k <= Tz.Comet.Ribbon; k++)
            _path[k] = CometIntro.Pose(t - span * k / Tz.Comet.Ribbon, _center.X, _center.Y, _rx, _ry);

        Strand(dc, _ribbon, t);
        Strand(dc, _hot, t);
        dc.Pop();
    }

    // Da cauda para a cabeça, para a cabeça ficar por cima.
    void Strand(DrawingContext dc, Pen[][] pens, double t)
    {
        for (int k = pens.Length - 1; k >= 0; k--)
        {
            double newer = t - Tz.Comet.RibbonSpan * k / Tz.Comet.Ribbon;
            double older = t - Tz.Comet.RibbonSpan * (k + 1) / Tz.Comet.Ribbon;
            if (older <= 0 || older >= 1 || newer <= 0) continue;
            CometPose a = _path[k], b = _path[k + 1];
            double depth = (a.Depth + b.Depth) / 2;
            int d = (int)Math.Round((depth - (1 - Tz.Comet.Depth)) / (2 * Tz.Comet.Depth) * (DepthLevels - 1));
            dc.DrawLine(pens[k][Math.Clamp(d, 0, DepthLevels - 1)], new Point(b.X, b.Y), new Point(a.X, a.Y));
        }
    }

    void Dust(DrawingContext dc, double t)
    {
        for (int i = 0; i < _motes; i++)
        {
            var m = CometIntro.Mote(i, _motes, t, Flight, _center.X, _center.Y, _rx, _ry);
            int level = Level(m.Light);
            if (level == 0) continue;
            var at = new Point(m.X, m.Y);
            if (m.Size > 1.45) Stamp(dc, _dustGlow[i % 3][level], m.X, m.Y, m.Size * 4);
            dc.DrawEllipse(_dust[i % 3][level], null, at, m.Size, m.Size);
        }
    }

    void Head(DrawingContext dc, double t)
    {
        var p = CometIntro.Pose(t, _center.X, _center.Y, _rx, _ry);
        if (p.Scale <= 0) return;
        var at = new Point(p.X, p.Y);
        double glow = Tz.Comet.Glow / 2 * p.Depth, inner = 13 * p.Depth, core = Tz.Comet.Core / 2 * p.Depth;
        dc.PushOpacity(p.Scale);
        dc.DrawEllipse(_glow, null, at, glow, glow);
        dc.DrawEllipse(_glint, null, at, 28 * p.Depth, 1.3 * p.Depth);
        dc.DrawEllipse(_inner, null, at, inner, inner);
        dc.DrawEllipse(_core, null, at, core, core);
        dc.Pop();
    }

    // ---------------- Impacto ----------------

    void Aura(DrawingContext dc, double s)
    {
        double opacity = CometIntro.Aura(s) * 0.6;
        if (opacity <= 0.004) return;
        // O degradê zera na borda da elipse: ela cabe no palco para não terminar num corte reto.
        double rx = Math.Min(Math.Max(110, _shape.Width * 0.85), Math.Max(_center.X, Width - _center.X));
        double ry = Math.Min(Math.Max(70, _shape.Height * 2.5), Height - _center.Y);
        dc.PushOpacity(opacity);
        dc.DrawEllipse(_aura, null, _center, rx, ry);
        dc.Pop();
    }

    void Shock(DrawingContext dc, Brush brush, (double Scale, double Opacity) wave, double strength)
    {
        if (wave.Opacity <= 0.004) return;
        double r = Tz.Comet.ShockRadius * wave.Scale * _scale;
        dc.PushOpacity(wave.Opacity * strength);
        dc.DrawEllipse(brush, null, _center, r, r * Tz.Comet.ShockTilt);
        dc.Pop();
    }

    void Streak(DrawingContext dc, double s)
    {
        var (scale, opacity) = CometIntro.Streak(s);
        if (opacity <= 0.004) return;
        double half = Tz.Comet.StreakLength / 2 * scale * _scale;
        dc.PushOpacity(opacity);
        dc.DrawEllipse(_streakSoft, null, _center, half * 0.8, 9);
        dc.DrawEllipse(_streak, null, _center, half, 2.5);
        dc.Pop();
    }

    void Flash(DrawingContext dc, double s)
    {
        var (scale, opacity) = CometIntro.Flash(s);
        if (opacity <= 0.004) return;
        double r = Tz.Comet.FlashSize / 2 * scale * _scale;
        dc.PushOpacity(opacity);
        dc.DrawEllipse(_flash, null, _center, r, r);
        dc.Pop();
    }

    void Sparks(DrawingContext dc, double s)
    {
        for (int i = 0; i < _sparks; i++)
        {
            var k = CometIntro.Spark(i, _sparks, s, _center.X, _center.Y, _shape.Width, _scale, _shape.Height);
            int level = Level(k.Light);
            if (level == 0) continue;
            int w = Math.Clamp((int)Math.Round((k.Width - WidthMin) / WidthStep), 0, Widths - 1);
            var head = new Point(k.X, k.Y);
            Stamp(dc, _dustGlow[i % 4 == 0 ? 2 : 1][level], k.X, k.Y, k.Width * 5);
            dc.DrawLine(_spark[i % 4 == 0 ? 1 : 0][level][w], new Point(k.TailX, k.TailY), head);
        }
    }

    // Coroa solar: a janela fica atrás da ilha, então só a metade de fora de cada mancha aparece.
    void Corona(DrawingContext dc, double s)
    {
        double sx = Island?.ScaleX ?? 1, sy = Island?.ScaleY ?? 1;
        double top = _center.Y - _shape.Height / 2;
        for (int i = 0; i < Rim; i++)
        {
            double along = i / (Rim - 1.0);
            int level = Level(CometIntro.Corona(along, s));
            if (level == 0) continue;
            int band = Math.Min(Bands - 1, (int)(along * Bands));
            double dx = _rim[i].X * sx, y = top + _rim[i].Y * sy, nx = _normal[i].X * 0.8, ny = _normal[i].Y * 0.8;
            // Os centros do topo e da base são comuns às duas metades: uma mancha só.
            for (int side = 1; side >= (i == 0 || i == Rim - 1 ? 1 : -1); side -= 2)
            {
                if (i % RimStep == 0) Stamp(dc, _rimGlow[band][level], _center.X + side * dx, y, RimGlow);
                Stamp(dc, _rimLine[band][level], _center.X + side * (dx + nx), y + ny, RimCore);
            }
        }
    }

    // ---------------- Montagem dos pincéis (só no construtor) ----------------

    static int Level(double a) => (int)Math.Round(Math.Clamp(a, 0, 1) * (Levels - 1));

    static Color Mix(Color a, Color b, double u) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * u), (byte)Math.Round(a.G + (b.G - a.G) * u), (byte)Math.Round(a.B + (b.B - a.B) * u));

    /// <summary>O mesmo tom com a saturação dobrada: afasta os canais do maior deles.</summary>
    internal static Color Vivid(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        byte Push(byte v) => (byte)Math.Max(0, max - (max - v) * 2);
        return Color.FromRgb(Push(c.R), Push(c.G), Push(c.B));
    }

    static Color Aurora(double u, Color white, Color accent, Color sky, Color violet) =>
        u < 0.14 ? Mix(white, accent, u / 0.14)
        : u < 0.55 ? Mix(accent, sky, (u - 0.14) / 0.41)
        : Mix(sky, violet, Math.Clamp((u - 0.55) / 0.45, 0, 1));

    static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);

    static GradientStop At(Color c, double alpha, double offset) => new(Alpha(c, alpha), offset);

    static Brush Solid(Color c, double a)
    {
        var b = new SolidColorBrush(Alpha(c, a));
        b.Freeze();
        return b;
    }

    static Brush Radial(params GradientStop[] stops)
    {
        var b = new RadialGradientBrush(new GradientStopCollection(stops));
        b.Freeze();
        return b;
    }

    /// <summary>Mancha de luz com queda suave até zero na borda.</summary>
    static Brush Soft(Color c, double peak) =>
        Radial(At(c, peak, 0), At(c, peak * 0.45, 0.4), At(c, peak * 0.12, 0.72), At(c, 0, 1));

    /// <summary>A mesma mancha de <see cref="Soft"/> em textura congelada, para as peças que se repetem.</summary>
    static ImageSource Spot(Color c, double peak)
    {
        var px = new byte[Sprite * Sprite * 4];
        for (int y = 0; y < Sprite; y++)
            for (int x = 0; x < Sprite; x++)
            {
                double dx = (x + 0.5) * 2 / Sprite - 1, dy = (y + 0.5) * 2 / Sprite - 1, r = Math.Sqrt(dx * dx + dy * dy);
                double fall = r < 0.4 ? 1 - 0.55 * r / 0.4 : r < 0.72 ? 0.45 - 0.33 * (r - 0.4) / 0.32 : Math.Max(0, 0.12 * (1 - r) / 0.28);
                double a = Math.Clamp(peak, 0, 1) * fall;      // Pbgra32: a cor já vai multiplicada pelo alfa
                int at = (y * Sprite + x) * 4;
                px[at] = (byte)(c.B * a); px[at + 1] = (byte)(c.G * a); px[at + 2] = (byte)(c.R * a); px[at + 3] = (byte)Math.Round(255 * a);
            }
        var image = BitmapSource.Create(Sprite, Sprite, 96, 96, PixelFormats.Pbgra32, null, px, Sprite * 4);
        image.Freeze();
        return image;
    }

    static void Stamp(DrawingContext dc, ImageSource spot, double x, double y, double radius) =>
        dc.DrawImage(spot, new Rect(x - radius, y - radius, 2 * radius, 2 * radius));

    static Pen Stroke(Brush brush, double thickness, PenLineCap cap)
    {
        var p = new Pen(brush, thickness) { StartLineCap = cap, EndLineCap = cap };
        p.Freeze();
        return p;
    }

    static Pen[] ByDepth(Brush brush, double width)
    {
        var pens = new Pen[DepthLevels];
        for (int d = 0; d < DepthLevels; d++)
        {
            double depth = 1 - Tz.Comet.Depth + 2 * Tz.Comet.Depth * d / (DepthLevels - 1);
            pens[d] = Stroke(brush, width * depth, PenLineCap.Round);
        }
        return pens;
    }
}
