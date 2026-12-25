namespace TzOrbity;

/// <summary>Como o Orb está neste quadro. <paramref name="Eyes"/> = false troca os olhos por um microfone.</summary>
readonly record struct OrbLook(double Time, double Flow, double Energy, double Voice, double Hears, double Busy, double Pop, double Open, double LookX, double LookY, OrbPose Pose, bool Eyes = true)
{
    /// <summary>Olhos maiores que o normal, para a esfera pequena.</summary>
    public double Face { get; init; } = 1;
}

/// <summary>
/// O corpo do Orb: esfera de luz, coroa que cresce com a voz e os olhos dentro. O mesmo desenho na página dele
/// (<see cref="OrbSphere"/>) e no balão do comando por voz (<see cref="OrbGlow"/>). Sem relógio nem estado: quem chama manda.
/// </summary>
sealed class OrbBody
{
    /// <summary>Raio da esfera na escala 1, e até onde a luz e a coroa passam dela.</summary>
    public const double R = 48, Spill = 20;
    const int Ticks = 60, Tones = 24;

    static readonly Point Mid = new(0, 0);
    static readonly Geometry Round = Frozen(new EllipseGeometry(Mid, R, R));
    static readonly Geometry Mic = Frozen(Geometry.Parse(Ico.Path("mic")));

    readonly EyeInk _ink = new(EyeBall.Ball);
    readonly RotateTransform _turn = new(0, .5, .5);
    Brush[] _lobes = [];
    readonly Pen[] _ticks = new Pen[Tones];
    Brush? _halo, _deep, _shade, _gloss, _spark;
    Pen? _rim, _glyph;
    Color _dressed;

    static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>As cores do cometa e da aura do Orb: acento, céu e violeta.</summary>
    void Dress()
    {
        var accent = CometStage.Vivid(K.Accent.Color);
        if (_lobes.Length > 0 && accent == _dressed) return;
        _dressed = accent;
        Color sky = ((SolidColorBrush)K.Sky).Color, violet = ((SolidColorBrush)K.Violet).Color;
        Color[] ring = [accent, FK.Lerp(accent, sky, .55), sky, FK.Lerp(sky, violet, .5), violet, FK.Lerp(violet, accent, .5)];
        static Brush Radial(params (Color C, double A, double At)[] stops)
        {
            var b = new RadialGradientBrush();
            foreach (var (c, a, at) in stops) b.GradientStops.Add(new GradientStop(c with { A = (byte)Math.Round(255 * a) }, at));
            return Frozen(b);
        }
        Brush Lobe(Color c) => Radial((c, .95, 0), (c, .6, .35), (c, .18, .7), (c, 0, 1));
        _lobes = [Lobe(accent), Lobe(violet), Lobe(sky), Lobe(FK.Lerp(violet, accent, .35))];
        _halo = Radial((accent, .5, 0), (accent, .42, .58), (FK.Lerp(accent, sky, .5), .15, .78), (sky, 0, 1));
        Color dark = Color.FromRgb(0x06, 0x08, 0x0C);
        _deep = Radial((FK.Lerp(dark, sky, .16), 1, 0), (dark, 1, 1));
        // Escurece o meio: os olhos brancos precisam de fundo.
        _shade = Radial((dark, .62, 0), (dark, .4, .5), (dark, .04, .85), (dark, 0, 1));
        _spark = Radial((Colors.White, 1, 0), (FK.Lerp(accent, Colors.White, .7), .6, .2), (accent, .22, .5), (accent, 0, 1));
        _gloss = Radial((Colors.White, .3, 0), (Colors.White, .12, .45), (Colors.White, 0, 1));
        var edge = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), RelativeTransform = _turn };
        edge.GradientStops.Add(new GradientStop(FK.Lerp(accent, Colors.White, .45), 0));
        edge.GradientStops.Add(new GradientStop(sky with { A = 0x70 }, .45));
        edge.GradientStops.Add(new GradientStop(violet, 1));
        _rim = new Pen(edge, 1.5);
        _glyph = Frozen(new Pen(K.White, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        for (int i = 0; i < Tones; i++)
        {
            double u = (double)i / Tones * ring.Length;
            var ink = FK.Lerp(ring[(int)u], ring[((int)u + 1) % ring.Length], u - (int)u);
            _ticks[i] = Frozen(new Pen(Frozen(new SolidColorBrush(ink)), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        }
    }

    /// <summary>Desenha em volta de <paramref name="at"/>; <paramref name="scale"/> 1 = raio <see cref="R"/>. O gesto mexe a esfera inteira.</summary>
    public void Draw(DrawingContext dc, Point at, double scale, in OrbLook k)
    {
        Dress();
        var (time, flow, energy, voice, hears, busy, pop) = (k.Time, k.Flow, k.Energy, k.Voice, k.Hears, k.Busy, k.Pop);
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, at.X, at.Y));
        double breath = .012 * Math.Sin(time * 1.8), halo = R + (Spill + 12) * (.62 + .38 * energy) * (1 + .12 * voice) + 6 * pop;
        dc.DrawEllipse(Dim.Of(_halo, .25 + .75 * energy), null, Mid, halo, halo);
        dc.PushTransform(new MatrixTransform(OrbGlow.Bend(k.Pose.X / scale, k.Pose.Y / scale, k.Pose.Tilt, 1 + k.Pose.Wide, 1 + k.Pose.Tall)));
        DrawCrown(dc, k);

        double size = 1 + breath + .03 * voice - .05 * pop * Math.Sin(pop * Math.PI);
        dc.PushTransform(new ScaleTransform(size, size));
        dc.PushClip(Round);
        dc.DrawEllipse(_deep, null, Mid, R, R);
        dc.PushOpacity(Math.Clamp(.62 + .38 * energy, 0, 1));
        for (int i = 0; i < _lobes.Length; i++)
        {
            // Cada mancha dá a sua volta, fora de compasso: o desenho nunca se repete igual.
            double a = flow * (.7 + .17 * i) * (i % 2 == 0 ? 1 : -1) + i * Math.PI / 2, far = R * (.6 + .12 * Math.Sin(flow * 1.1 + i * 2)), r = R * (.86 + .1 * Math.Sin(flow * .9 + i));
            dc.DrawEllipse(_lobes[i], null, new Point(Math.Cos(a) * far, Math.Sin(a) * far), r, r);
        }
        dc.Pop();
        dc.DrawEllipse(_shade, null, Mid, R, R);
        dc.DrawEllipse(_gloss, null, new Point(-R * .2, -R * .76), R * .7, R * .4);
        dc.Pop();
        _turn.Angle = flow * 40 % 360;
        dc.DrawEllipse(null, _rim, Mid, R - .75, R - .75);
        if (k.Eyes) _ink.Draw(dc, 0, 0, Near(k.LookX), Near(k.LookY), k.Open, k.Pose.Happy, k.Pose.Squint, R / Tz.Eyes.BallRadius * k.Face, left: 1 + k.Pose.Left, right: 1 + k.Pose.Right);
        else DrawMic(dc);
        dc.Pop();
        if (busy > .01) DrawOrbit(dc, time, busy);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>O olhar aberto demais encostava o olho na borda da esfera: perto do limite ele anda cada vez menos.</summary>
    internal static double Near(double look) => .58 * Math.Tanh(look / .58);

    /// <summary>A coroa: parada, um mostrador discreto; ouvindo, traços que crescem com a voz.</summary>
    void DrawCrown(DrawingContext dc, in OrbLook k)
    {
        var (time, flow, energy, voice, hears) = (k.Time, k.Flow, k.Energy, k.Voice, k.Hears);
        dc.PushOpacity(.16 + .16 * energy + .6 * hears);
        for (int i = 0; i < Ticks; i++)
        {
            double u = (double)i / Ticks, a = u * 2 * Math.PI - Math.PI / 2;
            double wave = .5 + .5 * Math.Sin(time * 7.5 + i * .9) * Math.Sin(time * 4.1 - i * .53);
            double from = R + 6, tall = .4 + hears * (.8 + .8 * Math.Sin(time * 2.6 + i * .42)) + voice * 13 * wave;
            var way = new Vector(Math.Cos(a), Math.Sin(a));
            dc.DrawLine(_ticks[(int)((u + flow * .06) * Tones) % Tones], Mid + way * from, Mid + way * (from + Math.Min(Spill - 7, Math.Max(.4, tall))));
        }
        dc.Pop();
    }

    void DrawMic(DrawingContext dc)
    {
        const double k = 1.35;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, -12 * k, -12 * k));
        dc.DrawGeometry(null, _glyph, Mic);
        dc.Pop();
    }

    /// <summary>Pensando ou fazendo: duas luzes com cauda correm em volta.</summary>
    void DrawOrbit(DrawingContext dc, double time, double busy)
    {
        const int tail = 12;
        for (int side = 0; side < 2; side++)
            for (int k = tail - 1; k >= 0; k--)
            {
                double u = 1 - (double)k / tail, a = time * 3.6 + side * Math.PI - k * .085, r = 2.2 + 5.5 * u;
                dc.DrawEllipse(Dim.Of(_spark, busy * u * u * (k == 0 ? 1 : .5)), null, new Point(Math.Cos(a) * (R + 7), Math.Sin(a) * (R + 7)), r, r);
            }
    }
}
