namespace TzIsland;

/// <summary>
/// Contorno da ilha (ou da barra de seções) medido em comprimento: diz onde fica o ponto a tantos DIPs do começo e
/// desenha só um trecho dele. É o que deixa uma luz andar pela borda na velocidade certa, inclusive nas curvas.
/// As formas são as mesmas do recorte (<see cref="NotchPath"/> e o retângulo arredondado), então o traço cai
/// exatamente na silhueta. Nada é alocado ao refazer a forma: os trechos moram num vetor fixo.
/// </summary>
public sealed class EdgePath
{
    struct Seg
    {
        public Point A, B, C;            // começo, fim e centro (só nas curvas)
        public double R, From, Sweep, Len;   // raio, ângulo inicial e giro com sinal (positivo = horário na tela)
    }

    readonly Seg[] _s = new Seg[10];
    int _n;
    (double x, double w, double h, double top, double bottom, double ear, bool open) _key = (double.NaN, 0, 0, 0, 0, 0, false);
    double _leftStart, _leftBottom;      // começo da lateral esquerda (de baixo para cima) no contorno fechado

    public double Length { get; private set; }
    /// <summary>Contorno fechado (ilha solta). Aberto é o notch encostado na borda da tela, sem o lado de cima.</summary>
    public bool Closed { get; private set; }

    /// <summary>
    /// Forma fechada: começa no meio do topo e segue no sentido horário, como um relógio.
    /// Devolve false quando a medida é a mesma de antes (ninguém precisa redesenhar).
    /// </summary>
    public bool Body(double x, double w, double h, double top, double bottom)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        top = Math.Clamp(top, 0, Math.Min(w, h) / 2);
        bottom = Math.Clamp(bottom, 0, Math.Min(w / 2, h - top));
        if (!Changed((x, w, h, top, bottom, 0, false))) return false;
        double l = x, r = x + w, mid = x + w / 2;
        Line(new Point(mid, 0), new Point(r - top, 0));
        Arc(new Point(r - top, top), top, -90, 90);
        Line(new Point(r, top), new Point(r, h - bottom));
        Arc(new Point(r - bottom, h - bottom), bottom, 0, 90);
        Line(new Point(r - bottom, h), new Point(l + bottom, h));
        Arc(new Point(l + bottom, h - bottom), bottom, 90, 90);
        _leftStart = Length; _leftBottom = h - bottom;
        Line(new Point(l, h - bottom), new Point(l, top));
        Arc(new Point(l + top, top), top, 180, 90);
        Line(new Point(l + top, 0), new Point(mid, 0));
        return true;
    }

    /// <summary>
    /// Notch: as mesmas medidas de <see cref="NotchPath.Update"/>. Encostado na tela, o contorno é aberto e vai do canto
    /// esquerdo ao direito por baixo; solto, vira a forma fechada.
    /// </summary>
    public bool Notch(double w, double h, double ear, double bottom, double x, double shoulder, bool closed)
    {
        ear = Math.Clamp(ear, 0, Math.Max(0, Math.Min(w / 4, h / 2)));
        bottom = Math.Clamp(bottom, 0, Math.Max(0, Math.Min((w - 2 * ear) / 2, h - ear)));
        shoulder = Math.Clamp(shoulder, -Math.Max(0, Math.Min((w - 2 * ear) / 2, h - bottom)), ear);
        double l = x + ear, r = x + w - ear;
        if (closed) return Body(l, r - l, h, Math.Max(0, -shoulder), bottom);
        if (!Changed((x, w, h, shoulder, bottom, ear, true))) return false;
        double a = Math.Abs(shoulder);
        if (shoulder >= 0) Arc(new Point(l - a, a), a, -90, 90);            // ombro côncavo: da borda da tela para a lateral
        else Arc(new Point(l + a, a), a, 270, -90);
        Line(new Point(l, a), new Point(l, h - bottom));
        Arc(new Point(l + bottom, h - bottom), bottom, 180, -90);
        Line(new Point(l + bottom, h), new Point(r - bottom, h));
        Arc(new Point(r - bottom, h - bottom), bottom, 90, -90);
        Line(new Point(r, h - bottom), new Point(r, a));
        if (shoulder >= 0) Arc(new Point(r + a, a), a, 180, 90);
        else Arc(new Point(r - a, a), a, 0, -90);
        return true;
    }

    /// <summary>Posição no contorno da altura <paramref name="y"/> da lateral esquerda; além dela, segue pela curva.</summary>
    public double LeftAt(double y) => _leftStart + _leftBottom - y;

    /// <summary>Posição no contorno do ponto mais próximo de <paramref name="p"/>.</summary>
    public double Nearest(Point p)
    {
        double best = double.MaxValue, at = 0, start = 0;
        for (int i = 0; i < _n; i++)
        {
            ref readonly var g = ref _s[i];
            double t;
            if (g.R > 0)
            {
                // Ângulo a partir do começo do arco, no sentido do giro; fora dele vale a ponta mais perto.
                double turn = (Math.Atan2(p.Y - g.C.Y, p.X - g.C.X) * 180 / Math.PI - g.From) * Math.Sign(g.Sweep), sweep = Math.Abs(g.Sweep);
                turn = (turn % 360 + 360) % 360;
                t = turn <= sweep ? turn / sweep : turn < (360 + sweep) / 2 ? 1 : 0;
            }
            else t = Math.Clamp((p - g.A) * (g.B - g.A) / (g.Len * g.Len), 0, 1);
            double d = (On(g, t * g.Len) - p).LengthSquared;
            if (d < best) { best = d; at = start + t * g.Len; }
            start += g.Len;
        }
        return at;
    }

    public Point At(double s)
    {
        if (_n == 0) return default;
        s = Fold(s);
        for (int i = 0; i < _n; i++)
        {
            if (s <= _s[i].Len || i == _n - 1) return On(_s[i], Math.Min(s, _s[i].Len));
            s -= _s[i].Len;
        }
        return default;
    }

    /// <summary>
    /// Desenha o trecho de <paramref name="from"/> a <paramref name="to"/>. No contorno fechado o trecho pode cruzar o
    /// ponto de partida (from negativo ou to além do fim); no aberto ele para nas pontas.
    /// </summary>
    public void Trace(StreamGeometryContext ctx, double from, double to)
    {
        if (_n == 0 || !double.IsFinite(from) || !double.IsFinite(to)) return;
        if (!Closed) { from = Math.Clamp(from, 0, Length); to = Math.Clamp(to, 0, Length); }
        double left = Math.Min(to - from, Length);
        if (left <= .01) return;
        bool whole = Closed && left >= Length - .01;
        double s = Fold(from);
        int i = 0;
        while (i < _n - 1 && s >= _s[i].Len) s -= _s[i++].Len;
        ctx.BeginFigure(On(_s[i], s), false, whole);
        // Cada trecho entra no máximo uma vez, mais o pedaço que sobra do primeiro ao dar a volta.
        for (int turn = 0; turn <= _n && left > .001; turn++)
        {
            ref readonly var g = ref _s[i];
            double end = Math.Min(g.Len, s + left);
            if (end - s > .0001)
            {
                var p = On(g, end);
                if (g.R > 0) ctx.ArcTo(p, new Size(g.R, g.R), 0, false, g.Sweep > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
                else ctx.LineTo(p, true, true);
            }
            left -= end - s;
            s = 0;
            if (++i == _n) { if (!Closed) break; i = 0; }
        }
    }

    double Fold(double s)
    {
        if (!Closed) return Math.Clamp(s, 0, Length);
        s %= Length;
        return s < 0 ? s + Length : s;
    }

    bool Changed((double, double, double, double, double, double, bool open) key)
    {
        if (_key.Equals(key)) return false;
        _key = key;
        Closed = !key.open;
        _n = 0;
        Length = 0;
        return true;
    }

    void Line(Point a, Point b)
    {
        double len = (b - a).Length;
        if (len < 1e-6) return;
        _s[_n++] = new Seg { A = a, B = b, Len = len };
        Length += len;
    }

    void Arc(Point c, double r, double from, double sweep)
    {
        if (r < 1e-6) return;
        double len = r * Math.Abs(sweep) * Math.PI / 180;
        _s[_n++] = new Seg { C = c, R = r, From = from, Sweep = sweep, Len = len };
        Length += len;
    }

    static Point On(in Seg g, double s)
    {
        double t = g.Len > 0 ? s / g.Len : 0;
        if (g.R <= 0) return g.A + (g.B - g.A) * t;
        double a = (g.From + g.Sweep * t) * Math.PI / 180;
        return new Point(g.C.X + g.R * Math.Cos(a), g.C.Y + g.R * Math.Sin(a));
    }
}
