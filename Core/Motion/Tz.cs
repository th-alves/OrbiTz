namespace TzIsland;

/// <summary>
/// Tokens de movimento do TzIsland — a fonte única de números para animação.
/// A identidade é "física silenciosa": amortecimento perto do crítico, amplitudes pequenas,
/// saída mais rápida que a entrada e o raio acompanhando a forma com um leve atraso.
/// </summary>
public static class Tz
{
    public const double VinylPeriod = 12; // segundos por volta, somente durante a reprodução

    public static class Glide
    {
        public const double Duration = 0.5, Fast = 0.3, Reveal = 0.3, Delay = 0.12, Mini = 0.25;

        // A coordenada horizontal da Bézier é tempo, não o parâmetro da curva.
        public static double Progress(double time, bool fade, double? initialSlope)
        {
            static double Curve(double t, double a, double b)
                => t * (3 * (1 - t) * ((1 - t) * a + t * b) + t * t);
            double x1 = fade ? .25 : .3, x2 = fade ? .25 : .4;
            double y1 = initialSlope.HasValue ? Math.Clamp(initialSlope.Value * x1, -.12, 1.25)
                                               : fade ? .1 : 1.25;
            double lo = 0, hi = 1;
            for (int i = 0; i < 22; i++)
            {
                double mid = (lo + hi) / 2;
                if (Curve(mid, x1, x2) < time) lo = mid;
                else hi = mid;
            }
            return Curve((lo + hi) / 2, y1, 1);
        }
    }

    public static class Springs
    {
        public static readonly SpringSpec Form = new(320, 24);              // silhueta: largura/altura
        public static readonly SpringSpec Edge = new(260, 26);              // raio e ombros do notch
        public static readonly SpringSpec Content = new(240, 19);           // escala/posição de conteúdo
        public static readonly SpringSpec Fade = new(380, 36, 0.002);       // opacidade (tolerância fina: 0,2%)
        public static readonly SpringSpec Lift = new(520, 30);              // hover/press
        public static readonly SpringSpec Lens = new(380, 21);              // lente da barra e dos chips
        public static readonly SpringSpec Sheet = new(300, 19);             // folhas e painéis
        public static readonly SpringSpec Liquid = new(300, 24, 0.002);      // preenchimento em onda (blocos do foco)
        public static readonly SpringSpec Exit = new(640, 50);              // saídas rápidas
        public static readonly SpringSpec Settle = new(170, 24);            // assentamentos longos e discretos
    }

    public static class Delays
    {
        public const double Edge = 0.02;      // o raio entra depois da forma
        public const double Content = 0.03;   // conteúdo depois da forma
        public const double PageIn = 0.07;    // a página antiga sai antes da nova entrar
        public const double Stagger = 0.05;   // cascata
        public const double Wave = 0.028;     // propagação de preenchimento (bloco a bloco)
        public const double MinuteBar = 1.0 / 60; // um quadro a 60 Hz entre barras consecutivas
    }

    public static class Dist
    {
        public const double Lift = -2.5;      // elevação no hover
        public const double EnterY = 26;      // deslocamento de entrada de página
        public const double ExitY = 18;       // deslocamento de saída de página
        public const double RevealY = 18;
        public const double RevealScale = 0.94;
    }

    /// <summary>Defasagem de cascata por índice (lista).</summary>
    public static double Stagger(int index, double step = Delays.Stagger) => index * step;

    /// <summary>Defasagem de cascata radial: o conteúdo nasce do centro da forma, não da lista.</summary>
    public static double Radial(double x, double y, double cx, double cy, double maxSec = 0.22, double radius = 260)
    {
        double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
        return Math.Min(maxSec, d / radius * maxSec);
    }
}

/// <summary>
/// Micro-interações implícitas: hover, press e tint. Tudo em cima do motor, então sair no meio
/// de um hover reinicia de onde está (sem o salto típico de storyboard com "To" sem "From").
/// </summary>
public static class Interaction
{
    /// <summary>Eleva o elemento no hover e devolve na saída, com mola.</summary>
    public static void Lift(FrameworkElement el, double dy = Tz.Dist.Lift, Action<bool>? extra = null)
    {
        var (_, tt) = Motion.Channels(el);
        el.MouseEnter += (_, _) =>
        {
            MotionEngine.To(tt, TranslateTransform.YProperty, dy, Tz.Springs.Lift);
            extra?.Invoke(true);
        };
        el.MouseLeave += (_, _) =>
        {
            MotionEngine.To(tt, TranslateTransform.YProperty, 0, Tz.Springs.Lift.With(0.85, 1.2));
            extra?.Invoke(false);
        };
    }

    /// <summary>Encolhe levemente ao pressionar e volta com mola ao soltar — interrompível.</summary>
    public static void Press(FrameworkElement el, double scale = 0.94)
    {
        var (sc, _) = Motion.Channels(el);
        void To(double v, SpringSpec s)
        {
            MotionEngine.To(sc, ScaleTransform.ScaleXProperty, v, s);
            MotionEngine.To(sc, ScaleTransform.ScaleYProperty, v, s);
        }
        el.PreviewMouseLeftButtonDown += (_, _) => To(scale, Tz.Springs.Lift);
        el.PreviewMouseLeftButtonUp += (_, _) => To(1, Tz.Springs.Lift.With(0.7, 1));
        el.LostMouseCapture += (_, _) => To(1, Tz.Springs.Lift.With(0.7, 1));
        el.MouseLeave += (_, _) => To(1, Tz.Springs.Lift.With(0.7, 1));
    }

    /// <summary>Troca a cor de um brush (borda, fundo, ícone) com transição suave e com posse.</summary>
    public static void Tint(SolidColorBrush brush, Color to, double ms = 220) =>
        MotionEngine.ToColor(brush, SolidColorBrush.ColorProperty, to, Tz.Springs.Lift);   // por mola: assenta em vez de parar
}
