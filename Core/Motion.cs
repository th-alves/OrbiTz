namespace TzIsland;

/// <summary>
/// Mola amortecida resolvida pela forma fechada (ver <see cref="Solve"/>). Preserva velocidade ao trocar o alvo
/// no meio da animação — é isso que dá a sensação "física" de interfaces da Apple.
/// </summary>
/// <summary>
/// "Reduzir movimento" do Windows (Acessibilidade &gt; Efeitos visuais &gt; Efeitos de animação).
/// Quando o Windows pede menos movimento, o app troca molas e transições por saltos diretos ao valor final.
/// </summary>
public static class SystemMotion
{
    /// <summary>Lido do Windows na abertura e quando a preferência muda; os testes podem fixar.</summary>
    public static bool Reduced { get; set; }
    /// <summary>Animações em corte seco: redução de movimento do Windows ou modo jogo com "cortar animações".</summary>
    public static bool Snap => Reduced || Game.QuietAnimations;

    public static void RefreshFromWindows() => Reduced = !Native.AnimationsEnabled();
}

public sealed class Spring
{
    public double Value, Velocity, Target;
    public double Stiffness = 300, Damping = 28;
    /// <summary>Tolerâncias próprias: comprimento em px, razão e opacidade usam valores diferentes.</summary>
    public double Epsilon = 0.01, VelocityEpsilon = 0.02;
    double _delay;
    double _duration, _elapsed, _from;
    double? _slope;
    bool _fade;

    public Spring(double v) { Value = Target = v; }

    public bool Settled => _duration <= 0 && _delay <= 0 && Math.Abs(Value - Target) < Epsilon && Math.Abs(Velocity) < VelocityEpsilon;

    // Compartilha o passo e o ciclo de vida do MotionLoop com as molas.
    public Spring Glide(double target, double duration = Tz.Glide.Duration, double delay = 0, bool fade = false)
    {
        if (SystemMotion.Snap || duration <= 0 || Math.Abs(target - Value) < Epsilon)
        {
            Snap(target);
            return this;
        }
        if (_duration > 0 && Target == target) return this;
        _slope = Velocity == 0 ? null : Velocity * duration / (target - Value);
        _delay = _slope.HasValue ? 0 : delay;
        _duration = duration;
        _elapsed = 0;
        _from = Value;
        Target = target;
        _fade = fade;
        return this;
    }

    public Spring To(double target, double delay, SpringSpec spec) => To(target, delay, spec.K, spec.C);

    public Spring To(double target, double delay = 0, double stiffness = 0, double damping = 0)
    {
        _duration = 0;
        Target = target;
        // Um atraso coreografa a saída do repouso. Reaplicá-lo em movimento congela a inversão.
        _delay = Math.Abs(Velocity) < VelocityEpsilon ? delay : 0;
        if (stiffness > 0) Stiffness = stiffness;
        if (damping > 0) Damping = damping;
        if (SystemMotion.Snap) Snap(target);      // sem animação: vai direto ao fim
        return this;
    }

    public Spring Tune(double epsilon, double velocityEpsilon = 0.02)
    {
        Epsilon = epsilon; VelocityEpsilon = velocityEpsilon;
        return this;
    }

    public void Snap(double v) { Value = Target = v; Velocity = 0; _delay = _duration = 0; }

    /// <summary>Encerra no valor atual (sem saltar): usado quando outra animação assume a propriedade.</summary>
    public void Cancel() => Snap(Value);

    public void Step(double dt)
    {
        if (dt <= 0) return;
        if (_delay > 0)
        {
            if (_delay >= dt) { _delay -= dt; return; }
            dt -= _delay; _delay = 0;      // a sobra do atraso já é movimento neste mesmo quadro
        }
        if (_duration > 0)
        {
            _elapsed += dt;
            if (_elapsed >= _duration - 1e-9 || SystemMotion.Snap) { Snap(Target); return; }
            double next = _from + (Target - _from) * Tz.Glide.Progress(_elapsed / _duration, _fade, _slope);
            Velocity = (next - Value) / dt;
            Value = next;
            return;
        }
        var (x, v) = Solve(Value - Target, Velocity, Stiffness, Damping, dt);
        Value = Target + x; Velocity = v;
        if (Math.Abs(Value - Target) < Epsilon && Math.Abs(Velocity) < VelocityEpsilon) { Value = Target; Velocity = 0; }
    }

    /// <summary>
    /// Um passo da mola amortecida (massa 1) em forma fechada: valor e velocidade <paramref name="dt"/> segundos
    /// depois de partir de <paramref name="x"/>/<paramref name="v"/> rumo a zero, para rigidez <paramref name="k"/>
    /// e amortecimento <paramref name="c"/>. Cobre os três regimes (sub-amortecida, crítica e super-amortecida).
    /// É o que torna a animação independente do quadro: 1 quadro de 32 ms cai no mesmo ponto que 2 de 16 ms, e o
    /// rabo do assentamento não carrega erro de integração nenhum — com os sub-passos de Euler o mesmo dt longo
    /// chegava alguns milésimos fora, e um engasgo mudava o desenho.
    /// </summary>
    public static (double value, double velocity) Solve(double x, double v, double k, double c, double dt)
    {
        if (dt <= 0) return (x, v);
        if (!(k > 1e-9)) return (x + v * dt, v);          // sem rigidez não há oscilação: segue reto
        if (!(c >= 0)) c = 0;
        double a = c / 2;                                  // ζω
        double disc = a * a - k;                           // (ζ² − 1)ω²
        if (disc < -1e-12)
        {
            double wd = Math.Sqrt(k - a * a);              // ω√(1 − ζ²)
            double e = Math.Exp(-a * dt), cs = Math.Cos(wd * dt), sn = Math.Sin(wd * dt);
            double b = (v + a * x) / wd;
            return (e * (x * cs + b * sn), e * (v * cs - (k * x + a * v) / wd * sn));
        }
        if (disc <= 1e-12)                                 // amortecimento crítico: sem oscilação, a volta mais rápida
        {
            double e = Math.Exp(-Math.Sqrt(k) * dt), b = v + Math.Sqrt(k) * x;
            return (e * (x + b * dt), e * (v - Math.Sqrt(k) * b * dt));
        }
        double s = Math.Sqrt(disc), r1 = -a + s, r2 = -a - s;   // duas exponenciais reais
        double c2 = (v - r1 * x) / (r2 - r1), c1 = x - c2;
        double e1 = Math.Exp(r1 * dt), e2 = Math.Exp(r2 * dt);
        return (c1 * e1 + c2 * e2, r1 * c1 * e1 + r2 * c2 * e2);
    }
}

/// <summary>
/// Conjunto de molas que anda junto. Não abre assinatura própria de render: registra-se no
/// <see cref="MotionHost"/>, que é o dono único do relógio (um dt por quadro para o app inteiro).
/// </summary>
public sealed class MotionLoop : IFrameSink
{
    readonly List<Spring> _springs = new();
    readonly Action _frame;

    public MotionLoop(Action frame) { _frame = frame; }

    /// <summary>Ritmo do laço (s). 0 = todo quadro; laços decorativos podem declarar 1/20, 1/30 etc.</summary>
    public double MinInterval { get; set; }

    public Spring Add(Spring s) { _springs.Add(s); return s; }

    public void Kick() => MotionHost.Attach(this);

    public void Stop() => MotionHost.Detach(this);

    public bool Step(double dt)
    {
        foreach (var s in _springs) s.Step(dt);
        _frame();
        foreach (var s in _springs) if (!s.Settled) return true;
        return false;
    }
}

public static class Geo
{
    /// <summary>Retângulo com cantos superiores (rt) e inferiores (rb) arredondados.</summary>
    public static Geometry Round(double w, double h, double rt, double rb)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(rt, 0), true, true);
            c.LineTo(new Point(w - rt, 0), true, false);
            if (rt > 0) c.ArcTo(new Point(w, rt), new Size(rt, rt), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(w, h - rb), true, false);
            if (rb > 0) c.ArcTo(new Point(w - rb, h), new Size(rb, rb), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(rb, h), true, false);
            if (rb > 0) c.ArcTo(new Point(0, h - rb), new Size(rb, rb), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(0, rt), true, false);
            if (rt > 0) c.ArcTo(new Point(rt, 0), new Size(rt, rt), 0, false, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}

public static class NotchGeo
{
    /// <summary>
    /// Silhueta de notch para o modo Clássico: topo reto colado na borda da tela, "ombros" côncavos de raio r
    /// (a curva que faz a ilha parecer extensão da tela) e base arredondada de raio rb.
    /// Devolve o contorno fechado (para recorte/preenchimento) e uma linha aberta só com as laterais e a base (para a borda).
    /// <paramref name="x"/> desloca a silhueta: a ilha pode estar medida num canvas mais largo que a forma desenhada.
    /// </summary>
    public static (Geometry fill, Geometry line) Make(double w, double h, double r, double rb, double x = 0)
    {
        // Math.Clamp com máximo negativo lança: durante um overshoot de mola a forma pode chegar degenerada.
        r = Math.Clamp(r, 0, Math.Max(0, Math.Min(w / 4, h / 2)));
        rb = Math.Clamp(rb, 0, Math.Max(0, Math.Min((w - 2 * r) / 2, h - r)));
        var sz = new Size(Math.Max(0.01, r), Math.Max(0.01, r)); var sb = new Size(Math.Max(0.01, rb), Math.Max(0.01, rb));

        var fill = new StreamGeometry();
        using (var c = fill.Open())
        {
            c.BeginFigure(new Point(x, 0), true, true);
            c.LineTo(new Point(x + w, 0), true, false);
            if (r > 0) c.ArcTo(new Point(x + w - r, r), sz, 0, false, SweepDirection.Counterclockwise, true, false);
            c.LineTo(new Point(x + w - r, h - rb), true, false);
            if (rb > 0) c.ArcTo(new Point(x + w - r - rb, h), sb, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x + r + rb, h), true, false);
            if (rb > 0) c.ArcTo(new Point(x + r, h - rb), sb, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x + r, r), true, false);
            if (r > 0) c.ArcTo(new Point(x, 0), sz, 0, false, SweepDirection.Counterclockwise, true, false);
        }
        fill.Freeze();

        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(new Point(x, 0), false, false);
            if (r > 0) c.ArcTo(new Point(x + r, r), sz, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(x + r, h - rb), true, false);
            if (rb > 0) c.ArcTo(new Point(x + r + rb, h), sb, 0, false, SweepDirection.Counterclockwise, true, false);
            c.LineTo(new Point(x + w - r - rb, h), true, false);
            if (rb > 0) c.ArcTo(new Point(x + w - r, h - rb), sb, 0, false, SweepDirection.Counterclockwise, true, false);
            c.LineTo(new Point(x + w - r, r), true, false);
            if (r > 0) c.ArcTo(new Point(x + w, 0), sz, 0, false, SweepDirection.Clockwise, true, false);
        }
        line.Freeze();
        return (fill, line);
    }
}

/// <summary>
/// A mesma silhueta de <see cref="NotchGeo.Make"/>, mas em geometria MUTÁVEL: a estrutura das figuras é criada uma vez
/// e cada quadro só reescreve os pontos. Antes o morph do Clássico criava e congelava duas StreamGeometry por quadro
/// (com os arcos retesselados) — o Flutuante já reaproveitava o RectangleGeometry.
/// Raio zero vira arco de comprimento zero (o mesmo ponto de início e fim), para a estrutura nunca mudar.
/// </summary>
public sealed class NotchPath
{
    readonly PathFigure _fillFig = new() { IsClosed = true, IsFilled = true };
    readonly PathFigure _lineFig = new() { IsClosed = false, IsFilled = false };
    readonly ArcSegment _f1, _f2, _f3, _f4, _l1, _l2, _l3, _l4;
    readonly LineSegment _fl1, _fl2, _fl3, _fl4, _ll1, _ll2, _ll3;

    public PathGeometry Fill { get; } = new();
    public PathGeometry Line { get; } = new();

    public NotchPath()
    {
        _fl1 = new LineSegment(new Point(), true); _f1 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Counterclockwise, true);
        _fl2 = new LineSegment(new Point(), true); _f2 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Clockwise, true);
        _fl3 = new LineSegment(new Point(), true); _f3 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Clockwise, true);
        _fl4 = new LineSegment(new Point(), true); _f4 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Counterclockwise, true);
        _fillFig.Segments.Add(_fl1); _fillFig.Segments.Add(_f1); _fillFig.Segments.Add(_fl2); _fillFig.Segments.Add(_f2);
        _fillFig.Segments.Add(_fl3); _fillFig.Segments.Add(_f3); _fillFig.Segments.Add(_fl4); _fillFig.Segments.Add(_f4);
        Fill.Figures.Add(_fillFig);

        _l1 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Clockwise, true);
        _ll1 = new LineSegment(new Point(), true); _l2 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Counterclockwise, true);
        _ll2 = new LineSegment(new Point(), true); _l3 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Counterclockwise, true);
        _ll3 = new LineSegment(new Point(), true); _l4 = new ArcSegment(new Point(), new Size(1, 1), 0, false, SweepDirection.Clockwise, true);
        _lineFig.Segments.Add(_l1); _lineFig.Segments.Add(_ll1); _lineFig.Segments.Add(_l2); _lineFig.Segments.Add(_ll2);
        _lineFig.Segments.Add(_l3); _lineFig.Segments.Add(_ll3); _lineFig.Segments.Add(_l4);
        Line.Figures.Add(_lineFig);
    }

    /// <param name="shoulder">
    /// Canto de cima (ver <see cref="EdgeBond.Shoulder"/>): positivo é o ombro côncavo, negativo é canto redondo de
    /// ilha solta. O corpo não anda: recua sempre <paramref name="r"/> de cada lado. Nulo = notch encostado.
    /// </param>
    /// <param name="closed">Fecha a linha da borda no topo (ilha solta, sem pescoço).</param>
    public void Update(double w, double h, double r, double rb, double x = 0, double? shoulder = null, bool closed = false)
    {
        r = Math.Clamp(r, 0, Math.Max(0, Math.Min(w / 4, h / 2)));
        rb = Math.Clamp(rb, 0, Math.Max(0, Math.Min((w - 2 * r) / 2, h - r)));
        // s com sinal: a ponta do topo fica em r - s e o lado começa em |s| — a mesma conta serve às duas curvas.
        double s = Math.Clamp(shoulder ?? r, -Math.Max(0, Math.Min((w - 2 * r) / 2, h - rb)), r), a = Math.Abs(s);
        var sz = new Size(Math.Max(0.01, a), Math.Max(0.01, a));
        var sb = new Size(Math.Max(0.01, rb), Math.Max(0.01, rb));
        _f1.SweepDirection = _f4.SweepDirection = s < 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        _l1.SweepDirection = _l4.SweepDirection = s < 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
        if (_lineFig.IsClosed != closed) _lineFig.IsClosed = closed;

        _fillFig.StartPoint = new Point(x + r - s, 0);
        _fl1.Point = new Point(x + w - r + s, 0);
        _f1.Point = new Point(x + w - r, a);
        _f1.Size = sz;
        _fl2.Point = new Point(x + w - r, h - rb);
        _f2.Point = rb > 0 ? new Point(x + w - r - rb, h) : new Point(x + w - r, h);
        _f2.Size = sb;
        _fl3.Point = new Point(x + r + rb, h);
        _f3.Point = rb > 0 ? new Point(x + r, h - rb) : new Point(x + r, h);
        _f3.Size = sb;
        _fl4.Point = new Point(x + r, a);
        _f4.Point = new Point(x + r - s, 0);
        _f4.Size = sz;

        _lineFig.StartPoint = new Point(x + r - s, 0);
        _l1.Point = new Point(x + r, a);
        _l1.Size = sz;
        _ll1.Point = new Point(x + r, h - rb);
        _l2.Point = rb > 0 ? new Point(x + r + rb, h) : new Point(x + r, h);
        _l2.Size = sb;
        _ll2.Point = new Point(x + w - r - rb, h);
        _l3.Point = rb > 0 ? new Point(x + w - r, h - rb) : new Point(x + w - r, h);
        _l3.Size = sb;
        _ll3.Point = new Point(x + w - r, a);
        _l4.Point = new Point(x + w - r + s, 0);
        _l4.Size = sz;
    }
}

/// <summary>
/// Área da janela que responde ao mouse. A janela é grande (a silhueta mais o halo da sombra), mas só a
/// parte visível da ilha deve capturar cliques: o resto precisa atravessar para o app de baixo. Isso é
/// feito com SetWindowRgn, e a região é uma lista de retângulos (o GDI não tem região de cantos redondos).
/// </summary>
public static class HitRegion
{
    /// <summary>
    /// Retângulos que cobrem exatamente a silhueta. O corpo é a caixa cheia; em cada canto redondo sobra uma
    /// "escada" de faixas de 1 px cuja largura sai do próprio círculo, então nenhum pixel de fora da ilha
    /// fica clicável e nenhum pixel de dentro é perdido. Coordenadas em pixels, inteiras.
    /// </summary>
    public static List<Int32Rect> Rectangles(int x, int y, int w, int h, int radius)
    {
        var rects = new List<Int32Rect>();
        if (w <= 0 || h <= 0) return rects;
        int r = Math.Clamp(radius, 0, Math.Min(w / 2, h / 2));
        if (r <= 0) { rects.Add(new Int32Rect(x, y, w, h)); return rects; }

        int midTop = y + r, midH = h - 2 * r;
        if (midH > 0) rects.Add(new Int32Rect(x, midTop, w, midH));          // faixa do meio, largura inteira

        // Cantos: para cada linha a `d` px do topo (ou do fundo), quanto o círculo "entra" na caixa.
        // inset = r - floor(sqrt(r² - (r-d)²)): o pixel só é incluído quando o centro dele está dentro do arco.
        for (int d = 0; d < r; d++)
        {
            double dy = r - d - 0.5;
            int inset = r - (int)Math.Floor(Math.Sqrt(Math.Max(0, r * r - dy * dy)));
            int rowW = w - 2 * inset;
            if (rowW <= 0) continue;
            rects.Add(new Int32Rect(x + inset, y + d, rowW, 1));
            rects.Add(new Int32Rect(x + inset, y + h - 1 - d, rowW, 1));
        }
        return rects;
    }

    /// <summary>
    /// Dilata a região em <paramref name="px"/> pixels para cada lado. A janela corta em pixels inteiros, mas a
    /// silhueta é desenhada com antialiasing: sem folga o corte cai no meio do degradê da borda e o canto vira
    /// degraus. Os pixels a mais ficam invisíveis (a forma é transparente ali) e só o fio da borda pega clique.
    /// Use 2 para a janela: 1 cobre o degradê e o outro absorve o meio-pixel de erro do arredondamento da origem
    /// (com DPI ≠ 100% a forma cai no meio do pixel, e com 1 px sobravam pixels desenhados cortados).
    /// </summary>
    public static List<Int32Rect> Grow(List<Int32Rect> rects, int px)
    {
        if (px <= 0) return rects;
        var grown = new List<Int32Rect>(rects.Count);
        foreach (var r in rects) grown.Add(new Int32Rect(r.X - px, r.Y - px, r.Width + 2 * px, r.Height + 2 * px));
        return grown;
    }

    /// <summary>
    /// Retângulos exatamente da silhueta de notch (modo Clássico): topo reto colado na borda, ombros côncavos de
    /// raio <paramref name="ear"/> e base arredondada de raio <paramref name="bottom"/>. O corpo recua
    /// <paramref name="ear"/> de cada lado em toda a altura — é o espaço vazio dos ombros, por onde passam as abas
    /// do navegador. Uma caixa arredondada ali (o que se usava) engolia esses cliques.
    /// </summary>
    public static List<Int32Rect> Notch(int x, int y, int w, int h, int ear, int bottom)
    {
        var rects = new List<Int32Rect>();
        if (w <= 0 || h <= 0) return rects;
        int r = Math.Clamp(ear, 0, Math.Min(w / 4, h / 2));
        int rb = Math.Clamp(bottom, 0, Math.Max(0, Math.Min((w - 2 * r) / 2, h - r)));
        int bodyW = w - 2 * r;
        if (bodyW <= 0) { rects.Add(new Int32Rect(x, y, w, h)); return rects; }

        int bodyTop = y + r, bodyBottom = y + h - rb;
        if (bodyBottom > bodyTop) rects.Add(new Int32Rect(x + r, bodyTop, bodyW, bodyBottom - bodyTop));

        // Ombros: nas primeiras `r` linhas a silhueta tem a largura toda e a curva côncava come as pontas.
        for (int d = 0; d < r; d++)
        {
            double t = d + 0.5;
            int grow = (int)Math.Floor(Math.Sqrt(Math.Max(0, (double)r * r - t * t)));
            int rowW = bodyW + 2 * grow;
            if (rowW <= 0) continue;
            rects.Add(new Int32Rect(x + r - grow, y + d, rowW, 1));
        }

        // Base arredondada (mesma escada de 1 px dos cantos da caixa).
        for (int d = 0; d < rb; d++)
        {
            double dy = rb - d - 0.5;
            int inset = rb - (int)Math.Floor(Math.Sqrt(Math.Max(0, (double)rb * rb - dy * dy)));
            int rowW = bodyW - 2 * inset;
            if (rowW <= 0) continue;
            rects.Add(new Int32Rect(x + r + inset, y + h - 1 - d, rowW, 1));
        }
        return rects;
    }

    /// <summary>Raio efetivo da caixa arredondada (Flutuante), em DIPs — limitado a meia menor dimensão.</summary>
    public static double Radius(double radius, double w, double h) => Math.Clamp(radius, 0, Math.Min(w, h) / 2);

    /// <summary>Ombro do notch (Clássico), em DIPs: 30% da altura, no máximo 11 px.</summary>
    public static double Ear(double h) => Math.Min(11, Math.Max(0, h * 0.3));

    /// <summary>
    /// Raio da ilha expandida, em DIPs. Fica aqui (e não na janela) porque a janela usa para desenhar e o
    /// teste de silhueta precisa do mesmo valor para conferir que a região não corta o que é desenhado.
    /// </summary>
    public static double ExpandedRadius(bool floating) => floating ? 36 : 28;

    /// <summary>Raio da ilha recolhida: metade da altura no Flutuante; 55% da altura, até 20, no Clássico.</summary>
    public static double CollapsedRadius(bool floating, double h) => floating ? h / 2 : Math.Min(20, h * 0.55);

    /// <summary>Raio da base do notch, em DIPs — o mesmo limite que o <see cref="NotchGeo"/> aplica ao desenhar.</summary>
    public static double NotchBottom(double radius, double w, double h, double ear)
        => Math.Clamp(Radius(radius, w, h), 0, Math.Max(0, Math.Min((w - 2 * ear) / 2, h - ear)));

    /// <summary>
    /// Região que a janela aplica num quadro: a silhueta do modo atual (caixa arredondada no Flutuante, notch no
    /// Clássico já com a folga de <see cref="Grow"/>) convertida para pixels do dispositivo. É a única fonte da
    /// região — o <c>BuildHitRgn</c> só transforma isso em <c>HRGN</c>, e o teste de cobertura desenha a silhueta a
    /// partir dos mesmos raios para conferir que nenhum pixel desenhado fica de fora.
    /// </summary>
    public static List<Int32Rect> Island(bool floating, double dpi, double w, double h, double left, double top, double radius, int grow = 2, bool detached = false)
    {
        int x = (int)Math.Round(left * dpi), y = (int)Math.Round(top * dpi);
        int pw = Math.Max(1, (int)Math.Round(w * dpi)), ph = Math.Max(1, (int)Math.Round(h * dpi));
        List<Int32Rect> rects;
        if (floating)
        {
            rects = Rectangles(x, y, pw, ph, (int)Math.Round(Radius(radius, w, h) * dpi));
        }
        else
        {
            double ear = Ear(h);
            int side = (int)Math.Round(ear * dpi), rb = (int)Math.Round(NotchBottom(radius, w, h, ear) * dpi);
            // Solta da borda, a ilha é um cartão redondo do tamanho do corpo: os ombros não existem.
            rects = detached ? Rectangles(x + side, y, Math.Max(1, pw - 2 * side), ph, rb) : Notch(x, y, pw, ph, side, rb);
        }
        // Dilata no próprio vetor: Island roda por quadro enquanto a forma se move e uma segunda lista por
        // chamada era alocação de graça (Grow continua existindo para quem quer uma cópia).
        if (grow > 0)
            for (int i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                rects[i] = new Int32Rect(r.X - grow, r.Y - grow, r.Width + 2 * grow, r.Height + 2 * grow);
            }
        return rects;
    }

}

/// <summary>
/// Camada de "motion design" do app. Entradas em cascata, presets de física e animações
/// interrompíveis: tudo passa pelo <see cref="MotionEngine"/>, que garante um único dono por propriedade.
/// </summary>
public static class Motion
{
    // Presets (rigidez, amortecimento)
    public static readonly (double k, double c) Snappy = (520, 38), Smooth = (260, 30), Bouncy = (300, 16), Gentle = (170, 24), Wobbly = (200, 12);

    /// <summary>
    /// Canais de transformação do elemento, na ordem que o motor espera: (escala, deslocamento).
    /// Reaproveita o grupo existente para não perder inclinação nem outras transformações.
    /// </summary>
    public static (ScaleTransform sc, TranslateTransform tt) Channels(FrameworkElement el)
    {
        if (el.RenderTransform is TransformGroup g && !g.IsFrozen && g.Children.Count >= 2
            && g.Children[0] is ScaleTransform s && g.Children[1] is TranslateTransform t)
            return (s, t);
        var sc = new ScaleTransform(1, 1); var tt = new TranslateTransform();
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = new TransformGroup { Children = { sc, tt } };
        return (sc, tt);
    }

    static (ScaleTransform sc, TranslateTransform tt) Transforms(FrameworkElement el) => Channels(el);

    /// <summary>Faz o elemento surgir: fade rápido + subida com mola + escala com leve overshoot.</summary>
    public static void Reveal(FrameworkElement el, double delaySec = 0, double fromY = Tz.Dist.RevealY, double fromScale = Tz.Dist.RevealScale)
    {
        var (sc, tt) = Transforms(el);
        // A posse é do motor: nenhuma animação anterior fica "presa" nessas propriedades.
        MotionEngine.Jump(el, UIElement.OpacityProperty, 0);
        MotionEngine.Jump(tt, TranslateTransform.YProperty, fromY);
        MotionEngine.Jump(sc, ScaleTransform.ScaleXProperty, fromScale);
        MotionEngine.Jump(sc, ScaleTransform.ScaleYProperty, fromScale);
        MotionEngine.To(el, UIElement.OpacityProperty, 1, Tz.Springs.Fade, delaySec);
        MotionEngine.To(tt, TranslateTransform.YProperty, 0, Tz.Springs.Content, delaySec);
        MotionEngine.To(sc, ScaleTransform.ScaleXProperty, 1, new SpringSpec(260, 16), delaySec);
        MotionEngine.To(sc, ScaleTransform.ScaleYProperty, 1, new SpringSpec(260, 16), delaySec);
    }

    /// <summary>
    /// Troca de faixa: a arte nova desliza na horizontal e entra com fade; os textos associados (título, artista)
    /// trocam só por opacidade, sem transformação sobre o texto. Interrompível como qualquer track.
    /// </summary>
    public static void SwapTrack(FrameworkElement art, double delay = 0, params UIElement[] texts)
    {
        var (_, tt) = Channels(art);
        MotionEngine.Jump(art, UIElement.OpacityProperty, 0);
        MotionEngine.Jump(tt, TranslateTransform.XProperty, Tz.Dist.CoverSlide);
        MotionEngine.To(art, UIElement.OpacityProperty, 1, Tz.Springs.Fade, delay);
        MotionEngine.To(tt, TranslateTransform.XProperty, 0, Tz.Springs.Content, delay);
        foreach (var t in texts)
        {
            MotionEngine.Jump(t, UIElement.OpacityProperty, 0);
            MotionEngine.To(t, UIElement.OpacityProperty, 1, Tz.Springs.Fade, delay);
        }
    }

    /// <summary>Troca de ícone (play/pause): o desenho novo entra com escala curta e fade, assentando na mola da lente.</summary>
    public static void IconIn(FrameworkElement icon, double from = 0.6)
    {
        var (sc, _) = Channels(icon);
        MotionEngine.Jump(icon, UIElement.OpacityProperty, 0);
        MotionEngine.Jump(sc, ScaleTransform.ScaleXProperty, from);
        MotionEngine.Jump(sc, ScaleTransform.ScaleYProperty, from);
        MotionEngine.To(icon, UIElement.OpacityProperty, 1, Tz.Springs.Fade);
        MotionEngine.To(sc, ScaleTransform.ScaleXProperty, 1, Tz.Springs.Lens);
        MotionEngine.To(sc, ScaleTransform.ScaleYProperty, 1, Tz.Springs.Lens);
    }

    /// <summary>Pulso curto de confirmação: a escala salta para o pico e volta ao repouso com mola.</summary>
    public static void Pulse(FrameworkElement el, double from = 1.22)
    {
        var (sc, _) = Channels(el);
        MotionEngine.Jump(sc, ScaleTransform.ScaleXProperty, from);
        MotionEngine.Jump(sc, ScaleTransform.ScaleYProperty, from);
        MotionEngine.To(sc, ScaleTransform.ScaleXProperty, 1, Tz.Springs.Lift);
        MotionEngine.To(sc, ScaleTransform.ScaleYProperty, 1, Tz.Springs.Lift);
    }

    public static void RevealAll(IEnumerable<FrameworkElement> items, double baseDelay = 0.06, double step = Tz.Delays.Stagger, double fromY = Tz.Dist.RevealY, double fromScale = Tz.Dist.RevealScale)
    {
        int i = 0;
        foreach (var el in items) Reveal(el, baseDelay + (i++) * step, fromY, fromScale);
    }

    /// <summary>
    /// Acha os blocos que merecem entrar em cascata: filhos diretos da página e, quando um painel é só "layout"
    /// que agrupa cartões (Border com fundo), os próprios cartões.
    /// </summary>
    public static List<FrameworkElement> Targets(FrameworkElement root, int depth = 0)
    {
        var list = new List<FrameworkElement>();
        if (root is not Panel p) { list.Add(root); return list; }
        foreach (var c in p.Children.OfType<FrameworkElement>())
        {
            if (c.Visibility != Visibility.Visible) continue;
            bool groupsCards = c is Panel cp && cp.Background == null && depth < 2 && c is not ChipRow
                               && cp.Children.OfType<Border>().Any(b => b.Background != null);
            if (groupsCards) list.AddRange(Targets(c, depth + 1)); else list.Add(c);
        }
        return list;
    }

    public static void RevealPage(IPage page, double baseDelay = 0.08, double step = Tz.Delays.Stagger, double fromY = Tz.Dist.RevealY, double fromScale = Tz.Dist.RevealScale)
    {
        var targets = page is PageBase pb ? pb.RevealTargets.ToList() : Targets(page.View);
        // (sem fallback: a View da página usa um TranslateTransform próprio na troca de abas e não pode ser trocado)
        RevealAll(targets, baseDelay, step, fromY, fromScale);
    }

    /// <summary>Deslocamento vertical do elemento, criando o canal se necessário (sem sobrescrever escala).</summary>
    static TranslateTransform Slide(FrameworkElement el)
    {
        if (el.RenderTransform is TransformGroup g && !g.IsFrozen && g.Children.OfType<TranslateTransform>().Any())
            return g.Children.OfType<TranslateTransform>().First();
        if (el.RenderTransform is TranslateTransform tt && !tt.IsFrozen) return tt;
        var n = new TranslateTransform();
        el.RenderTransform = n;
        return n;
    }

    /// <summary>
    /// Entrada de item de lista. Antes usava storyboard com FillBehavior.HoldEnd (a opacidade ficava
    /// "presa" em 1 e brigava com o reveal). Agora é track com posse: quem chamar depois assume.
    /// </summary>
    public static void FadeIn(UIElement el, int delayMs = 0, double fromY = 10)
    {
        double delay = Math.Max(0, delayMs) / 1000.0;
        MotionEngine.Jump(el, UIElement.OpacityProperty, 0);
        MotionEngine.To(el, UIElement.OpacityProperty, 1, Tz.Springs.Fade, delay);
        if (el is FrameworkElement fe)
        {
            var tt = Slide(fe);
            MotionEngine.Jump(tt, TranslateTransform.YProperty, fromY);
            MotionEngine.To(tt, TranslateTransform.YProperty, 0, Tz.Springs.Content, delay);
        }
    }

    /// <summary>Desloca o elemento verticalmente agora, sem animar (ponto de partida de uma entrada).</summary>
    public static void SetSlide(FrameworkElement el, double y)
    {
        if (el.RenderTransform is TranslateTransform t) MotionEngine.Jump(t, TranslateTransform.YProperty, y);
        else if (el.RenderTransform is TransformGroup g && g.Children.Count >= 2 && g.Children[1] is TranslateTransform t2)
            MotionEngine.Jump(t2, TranslateTransform.YProperty, y);
    }

    /// <summary>Anima o deslocamento vertical até <paramref name="y"/>, com atraso opcional.</summary>
    public static void SlideTo(FrameworkElement el, double y, double delay = 0)
    {
        if (el.RenderTransform is TranslateTransform t) MotionEngine.To(t, TranslateTransform.YProperty, y, Tz.Springs.Content, delay);
        else if (el.RenderTransform is TransformGroup g && g.Children.Count >= 2 && g.Children[1] is TranslateTransform t2)
            MotionEngine.To(t2, TranslateTransform.YProperty, y, Tz.Springs.Content, delay);
    }

    /// <summary>Encerra animações dessas propriedades e grava o valor (usado ao desmontar uma página).</summary>
    public static void Rest(FrameworkElement el, double opacity = 1, double y = 0)
    {
        MotionEngine.Jump(el, UIElement.OpacityProperty, opacity);
        if (el.RenderTransform is TranslateTransform t) MotionEngine.Jump(t, TranslateTransform.YProperty, y);
        else if (el.RenderTransform is TransformGroup g && g.Children.Count >= 2 && g.Children[1] is TranslateTransform t2)
            MotionEngine.Jump(t2, TranslateTransform.YProperty, y);
    }
}
