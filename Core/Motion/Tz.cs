namespace TzOrbity;

/// <summary>Expressões dos olhos da pílula recolhida (Tz.Blink.Sample).</summary>
public enum EyeMood { Blink, Glance, Curious, Happy, Startled, Sleepy, Suspicious, Wake }

/// <summary>
/// Tokens de movimento do TzOrbity — a fonte única de números para animação.
/// A identidade é "física silenciosa": amortecimento perto do crítico, amplitudes pequenas,
/// saída mais rápida que a entrada e o raio acompanhando a forma com um leve atraso.
/// </summary>
public static class Tz
{
    /// <summary>Olhos malvados da ilha (<see cref="EyeBall"/>), num rosto esférico. Medidas em DIP na escala 1.</summary>
    public static class Eyes
    {
        public const double HalfWidth = 27.55;   // do centro do rosto à ponta de fora, com o traço
        public const double HalfHeight = 9.55;   // meia altura do olho aberto, com o traço
        public const double WideHeight = 12.05;  // meia altura arregalado (abertura 1,4)
        public const double Edge = 1.1;          // traço branco que arredonda de leve as pontas da lâmina
        // Rosto da ilha: largo e pouco girado. O par anda quase inteiro; o olho da ponta só afina de leve, sem parecer cortado.
        public const double Radius = 64;
        public const double Turn = 0.29;         // giro máximo (seno)
        public const double Nod = 0.20;          // giro vertical máximo (seno)
        // Bolinha do cometa: a esfera está à vista, então o olho da borda encurta com ela. A ponta de fora fica a 3/4
        // da borda; com mais giro ela passaria para trás do rosto.
        public const double BallRadius = 36, BallTurn = 0.55, BallNod = 0.36;
        public const double Far = 0.95;          // olhar mais distante ao seguir um alvo (fração do giro)
        public const double BlinkTime = 0.17;    // piscada natural (s)
        public const double BlinkMin = 2.6;      // intervalo entre piscadas naturais com a ilha aberta (s)
        public const double BlinkSpread = 3.4;   // parte sorteada do intervalo (s)
        public const double AwakeFor = 12;       // com o olhar parado por esse tempo, param de piscar (s)
    }

    public static class Blink
    {
        public const int IntervalSeconds = 120;
        public const double Duration = 4.2;
        public const double RestSpeed = 0.65;          // madrugada (00h–06h): a mesma expressão demora mais
        public const double SleepyAfterSeconds = 480;  // 8 min sem entrada do usuário: olhos sonolentos
        public const double StartledOpenness = 1.32;   // pico dos olhos assustados (1 = aberto normal)

        static double Ease(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        // A segunda piscada demora um pouco mais para reabrir.
        static double Lid(double t) => t < .18 ? 1 - Ease(t / .18) : Ease((t - .27) / .29);

        /// <summary>Risada curta: a cara treme cinco vezes por segundo em volta de <paramref name="center"/>.</summary>
        static double Laugh(double seconds, double center)
        {
            double t = seconds - center;
            if (Math.Abs(t) >= .4) return 1;
            double s = Math.Sin(Math.PI * t / .2);
            return 1 - .3 * s * s;
        }

        public static bool RestHour(int hour) => hour < 6;

        public static double SpeedNow(DateTime now) => RestHour(now.Hour) ? RestSpeed : 1;

        /// <summary>Intervalo até a próxima expressão: a frequência escolhida, mais rara na madrugada e em foco/tela cheia.</summary>
        public static double NextInterval(EyesFrequency freq, bool quiet, DateTime now)
        {
            double s = freq switch { EyesFrequency.Low => IntervalSeconds * 2, EyesFrequency.High => IntervalSeconds / 2, _ => IntervalSeconds };
            if (RestHour(now.Hour)) s *= 1.5;
            if (quiet) s *= 2;
            return s;
        }

        /// <summary>Sorteia uma expressão pequena sem repetir a última; foco/tela cheia só pisca, inatividade dá sono.</summary>
        public static EyeMood PickMood(EyeMood last, bool idle, bool quiet, Random rng)
        {
            if (quiet) return EyeMood.Blink;
            if (idle) return EyeMood.Sleepy;
            double r = rng.NextDouble();
            var mood = r < .35 ? EyeMood.Blink : r < .6 ? EyeMood.Glance : r < .75 ? EyeMood.Suspicious : EyeMood.Happy;
            if (mood != last) return mood;
            // Caiu na mesma expressão: passa para a próxima da roda, sem repetir.
            return mood switch
            {
                EyeMood.Blink => EyeMood.Glance, EyeMood.Glance => EyeMood.Happy,
                EyeMood.Happy => EyeMood.Suspicious, _ => EyeMood.Blink
            };
        }

        public static (double Openness, double Opacity, double Gaze) Sample(double seconds)
        {
            if (seconds <= 0 || seconds >= Duration) return (1, 0, 0);
            // Fixar o olhar de cada lado antes de voltar ao centro.
            double gaze = -Ease((seconds - .4) / .25)
                        + 2 * Ease((seconds - 1.02) / .34)
                        - Ease((seconds - 1.78) / .26);
            double open = Math.Min(Lid(seconds - 2.25), Lid((seconds - 3.02) / 1.18));
            double alpha = Ease(seconds / .24) * Ease((Duration - seconds) / .32);
            return (open, alpha, gaze);
        }

        public static double Length(EyeMood mood) => mood switch
        {
            EyeMood.Glance or EyeMood.Curious => 2.6, EyeMood.Happy => 1.8,
            EyeMood.Startled => 1.5, EyeMood.Sleepy => 3.2, EyeMood.Suspicious => 2.8, EyeMood.Wake => 2.8, _ => Duration
        };

        /// <summary>
        /// Pose da expressão num instante (segundos). O alvo é a direção do olhar (-1 a 1) para quem olha para um lado
        /// ou para o cursor. Devolve abertura, opacidade, olhar, arco feliz e desconfiança (um olho estreitado).
        /// </summary>
        public static (double Openness, double Opacity, double Gaze, double Happy, double Squint) Sample(EyeMood mood, double seconds, double target = double.NaN)
        {
            double dur = Length(mood);
            if (seconds <= 0 || seconds >= dur) return (1, 0, 0, 0, 0);
            if (mood == EyeMood.Blink)
            {
                var (open, alpha, gaze) = Sample(seconds);
                return (open, alpha, gaze, 0, 0);
            }
            double a = Ease(seconds / .24) * Ease((dur - seconds) / .32);
            double side = double.IsFinite(target) && target < 0 ? -1 : 1;
            switch (mood)
            {
                case EyeMood.Glance:
                    return (1 - (Ease((seconds - 1.95) / .12) - Ease((seconds - 2.08) / .2)), a,
                        side * (Ease((seconds - .25) / .3) - Ease((seconds - 1.35) / .35)), 0, 0);
                case EyeMood.Curious:
                    double focus = Ease(seconds / .25) * Ease((dur - seconds) / .3);
                    return (1 + .12 * focus * Ease((1.1 - seconds) / .75), a,
                        (double.IsFinite(target) ? Math.Clamp(target, -1, 1) : 0) * focus, 0, 0);
                case EyeMood.Happy:
                    double smile = Ease((seconds - .08) / .24) * Ease((dur - seconds) / .42);
                    return (1 - .96 * smile, a, 0, smile * Laugh(seconds, .9), 0);
                case EyeMood.Startled:
                    double surprise = Ease(seconds / .14) * Ease((dur - seconds) / .85);
                    return (1 + (StartledOpenness - 1) * surprise, a, 0, 0, 0);
                case EyeMood.Sleepy:
                    double droop = .58 * Ease(seconds / .72) + .34 * Ease((seconds - 2.1) / .6);
                    return (1 - droop * Ease((dur - seconds) / .5), a, 0, 0, 0);
                case EyeMood.Suspicious:
                    return (1, a, side * .7 * Ease((seconds - .2) / .3) * Ease((dur - seconds) / .35),
                        0, Ease((seconds - .35) / .3) * Ease((dur - seconds) / .35));
                // Depois da batida do cometa: nasce de olhos fechados (como a bolinha que levou a pancada), arregala, confere
                // os dois lados, pisca e sorri antes de devolver o lugar ao relógio.
                case EyeMood.Wake:
                    double opened = Ease((seconds - .3) / .2) * (1 + .22 * Ease((.95 - seconds) / .35));
                    double blink = 1 - .96 * (Ease((seconds - 1.24) / .08) - Ease((seconds - 1.34) / .1));
                    double grin = Ease((seconds - 1.86) / .2) * Ease((dur - seconds) / .3);
                    return (opened * blink * (1 - .96 * grin), Ease(seconds / .04) * Ease((dur - seconds) / .3),
                        .62 * (Ease((seconds - .62) / .18) - Ease((seconds - 1.08) / .2))
                        - .62 * (Ease((seconds - 1.24) / .2) - Ease((seconds - 1.68) / .18)), grin * Laugh(seconds, 2.3), 0);
                default:
                    return (1, a, 0, 0, 0);
            }
        }
    }

    public const double VinylPeriod = 12; // segundos por volta, somente durante a reprodução

    /// <summary>Efeito "cobrinha" das barras de progresso da mídia (Mídia e cartão do Início).</summary>
    public static class Snake
    {
        public const double Period = 1.45;       // segundos por ciclo da onda (movimento contínuo)
        public const double Wavelength = 28;     // DIPs entre cristas
        public const double Taper = 0.14;        // fração final do progresso em que a onda se achata
        public const double StartRamp = 10;      // DIPs iniciais até a amplitude plena
    }

    public static class Glide
    {
        public const double Duration = 0.5, Fast = 0.3, Reveal = 0.3, Delay = 0.12, Mini = 0.25;
        public const double Peak = 1.0 / 49;             // quanto a curva passa do alvo
        public const double Cascade = 0.03, CascadeY = 12; // blocos da página ao abrir: defasagem (s) e subida (DIP)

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

    /// <summary>Abertura com cometa (opção "Cometa ao abrir"): órbita, tensão, impacto e eclipse. Medidas em DIP, tempos em segundos.</summary>
    public static class Comet
    {
        public const double Flight = 1.3;        // voo até a batida, intensidade Natural
        public const double SweepOut = 1.15;     // velocidade do giro na saída (1 = média do voo)
        public const double SweepIn = 2.5;       // velocidade na chegada: o estilingue
        public const double OrbitWidth = 440;    // largura fixa do laço, não a largura escolhida pelo usuário
        public const double OrbitHeight = 180;   // altura fixa do laço
        public const double Skew = 0.28;         // cisalhamento horizontal: o caimento diagonal
        public const double Depth = 0.34;        // quanto o cometa cresce perto de quem olha (embaixo) e encolhe longe
        public const double EntryFade = 0.1;     // fração inicial do voo em que o cometa acende
        public const double Core = 9;            // diâmetro do núcleo
        public const double Glow = 74;           // halo ao redor do núcleo
        public const int Ribbon = 64;            // trechos da fita de luz
        public const double RibbonSpan = 0.24;   // comprimento da fita (fração do voo)
        public const int Motes = 44;             // grãos de poeira
        public const double GatherFrom = 0.68;   // fração do voo em que a poeira começa a ser sugada
        public const double GatherTo = 0.985;    // chega toda junta, um instante antes do cometa
        public const double Flash = 0.3;         // clarão
        public const double FlashSize = 190;     // diâmetro do clarão
        public const double Shock = 0.7;         // onda de choque
        public const double ShockRadius = 230;   // alcance horizontal da onda
        public const double ShockTilt = 0.42;    // achatamento da onda: a mesma perspectiva da órbita
        public const double ShockGap = 0.09;     // atraso da segunda onda
        public const double Streak = 0.45;       // risco de luz horizontal
        public const double StreakLength = 460;
        public const int Sparks = 44;            // faíscas
        public const double Drag = 4.4;          // arrasto das faíscas (1/s)
        public const double Gravity = 150;       // queda das faíscas (DIP/s²)
        public const double CoronaRun = 0.5;     // tempo para a luz contornar a ilha
        public const double Afterglow = 1;       // da batida até apagar tudo
        public const double Margin = 72;         // folga da janela de desenho além do alcance
        public const double WatcherSize = 0.47;  // raio da bolinha de olhos (fração da altura da ilha)
        public const double WatcherIn = 0.09;    // fração do voo em que ela acorda
        public const double WatcherReach = 70;   // distância em que o olhar já está quase todo virado para o cometa
        public const double ScaleFrom = 0.34;    // largura inicial da ilha (fração) ao nascer da batida
    }

    /// <summary>Água dos timers e do copo (<see cref="WaterTank"/>). Larguras em janelas, alturas em fração da janela.</summary>
    public static class Water
    {
        public const double Rise = 8;         // frequência da subida: firme, sem passar do ponto
        public const double Front = 10;       // velocidade da frente que enche ou esvazia (janelas/s)
        public const double Wave = 5;         // velocidade da crista (janelas/s): vai e volta em seis barras em ~2,4 s
        public const double Drag = 3.4;       // atrito: a água assenta em 2 a 4 s
        public const double Push = 3.6;       // quanto a frente empurra a superfície: é o que levanta a crista
        public const double Tide = .05;       // altura do mar de fundo com o tempo correndo
        public const double Calm = .9;        // tempo para o mar crescer ou se acalmar (s)
        public const double Shallow = .16;    // abaixo desta altura a ondulação vai sumindo
        public const double Seep = .02;       // subida menor que isto não levanta onda
        public const double Loop = 14;        // período do mar de fundo (s), para a fase nunca dar salto
        public const double Pace = 1 / 30d;   // ritmo do mar de fundo sozinho
        public const double Splash = 1.5;     // força do gole no copo
        public const double Cup = 1.5;        // velocidade da crista no copo (larguras/s): um balanço a cada ~0,7 s
    }

    /// <summary>Descolar e grudar ao arrastar (modo Clássico): pescoço entre a ilha e a borda da tela, em DIPs.</summary>
    public static class Bond
    {
        public const double Reach = 44;          // distância em que o pescoço rompe
        public const double Contact = 12;        // distância em que volta a ligar (a mesma folga do encaixe do notch)
        public const double MinHalf = 3;         // meia largura do pescoço ao romper
        public const double Thin = 1.15;         // quão depressa afina com a distância (1 = linear)
        public const double FilletMax = 16;      // raio máximo das curvas junto à borda e à ilha
        public const double EarFade = 4;         // distância em que os ombros do notch somem
        public const double Under = 14;          // quanto o desenho entra por baixo da ilha
        public const double Strip = 120;         // altura da janela de desenho no topo do monitor
        public const double Margin = 24;         // folga da janela de desenho de cada lado do corpo
        // Troca de formato (StyleHop): o vão final é de 10 DIP, então a puxada é mais curta que a do arraste.
        public const double Rest = 10;           // respiro do topo no Flutuante
        public const double HopReach = 21;       // distância em que o pescoço rompe
        public const double HopPull = 27;        // alvo da puxada (só para passar do rompimento com velocidade)
        public const double HopContact = 7;      // distância em que o contato nasce ao colar
        public const double HopRoom = 26;        // folga da região de clique abaixo da ilha durante a troca
    }

    /// <summary>Borda do timer na pílula e luz das barras de navegação. Comprimentos em DIPs do contorno.</summary>
    public static class Edge
    {
        public const double Pace = 1 / 30d;     // ritmo da borda entre um tique e outro
        public const double Smooth = 2;         // abaixo desta velocidade (DIP/s) o tique de 4 Hz basta
        public const double Move = .1;          // ponta que andou menos que isto não redesenha
        public const double Wrap = .1;          // perto do fim e logo no começo = virou a volta
        public const double Leap = .02;         // salto (fração) que a mola absorve em vez de teleportar
        public const double LeapSeconds = .6;   // em relógio curto, o tique normal anda mais que Leap
        public const double Comet = 60;         // luz que percorre a borda ao acender
        public const double Tip = 30;           // trecho em que a ponta clareia
        public const double Pinch = .2;         // quanto a cauda da gota afina por DIP de distância entre as pontas
        public const double RailPad = 2;        // luz da barra passa um pouco do item
        public const double RailBirth = .72;    // largura inicial da barra ao nascer da lateral da ilha
    }

    /// <summary>Balão de notificação (<see cref="BannerIntro"/>): gota, batida, texto e luz do contorno. Tempos em s, medidas em DIP.</summary>
    public static class Banner
    {
        public const double Charge = .07;        // a gota acende no centro da pílula
        public const double Flight = .33;        // voo até o ícone
        public const double Rush = 1.55;         // aceleração do voo (1 = velocidade constante)
        public const double Swing = .42;         // quanto a gota abre para o lado oposto antes de virar
        public const double Dip = 10;            // quanto a curva desce além do pé do cartão
        public const int Tail = 16;              // trechos da cauda
        public const double TailSpan = .13;      // duração da cauda
        public const double After = 1.15;        // o que ainda se move depois da batida
        public const double Tilt = 24;           // inclinação do ícone na batida (graus)
        public const double Ring = .8;           // onda
        public const double RingGap = .1;        // atraso da segunda onda
        public const double Flash = .38;         // clarão da batida
        public const double TextFrom = .03, TextStep = .055, TextTime = .42, TextShift = 22;
        public const double EdgeTime = .62;      // luz fechando o contorno
        public const double GleamFrom = .34, GleamTime = .62;
        public const int Sparks = 22;
        public const double SparkLife = .7, SparkSpeed = 420, Drag = 5, Gravity = 90;
        public const double Pace = 1 / 30d;      // contagem do tempo restante
        public const double Meet = .05;          // fim da contagem em que a luz apaga onde as pontas se encontram
        public const double Refill = .35;        // a luz volta a encher quando o mouse segura o balão
        public const double Linger = 2;          // tempo que o balão ainda fica depois que o mouse sai (s)
    }

    public static class Springs
    {
        public static readonly SpringSpec BannerPop = new(430, 19);          // ícone na batida: sobra ~18%
        public static readonly SpringSpec EdgeSweep = new(30, 11, 0.002);    // acender a borda (~0,9 s)
        public static readonly SpringSpec EdgeLap = new(40, 12.6, 0.004);    // volta anterior apagando
        public static readonly SpringSpec EdgeOffset = new(120, 22, 0.0005, 0.002); // ponta indo ao valor novo
        public static readonly SpringSpec EdgeFlash = new(18, 8.5);          // clarão do fim (~1,4 s)
        public static readonly SpringSpec DropHead = new(420, 31);           // cabeça da gota: passa pouco do alvo mesmo num salto longo
        public static readonly SpringSpec DropTail = new(170, 24);           // cauda da gota: chega depois da cabeça
        public static readonly SpringSpec RailGlint = new(35, 11.8, 0.002);  // volta de luz na barra ao abrir (~0,8 s)
        public static readonly SpringSpec BondJoin = new(300, 26, 0.002);   // contato abrindo do centro para os lados
        public static readonly SpringSpec BondSnap = new(520, 40, 0.002);   // pontas recolhendo depois de romper
        public static readonly SpringSpec BondPull = new(300, 30);          // ilha puxada de volta à borda
        public static readonly SpringSpec HopPull = new(130, 19);           // troca de formato: esticando o chiclete (~0,2 s até romper)
        public static readonly SpringSpec HopBack = new(230, 17);           // troca de formato: volta ao respiro, com um balanço
        public static readonly SpringSpec HopJoin = new(120, 18);           // troca de formato: colando na borda
        public static readonly SpringSpec Comet = new(240, 15.5);         // ilha ao aparecer na batida (sobra ~16%)
        public static readonly SpringSpec Gaze = new(216, 16.5);             // olhar: passa um pouco do alvo e volta, como um rosto
        public static readonly SpringSpec CometFade = new(2400, 98, 0.002);   // ilha ficando opaca na batida (~60 ms): a luz não pode aparecer por dentro dela
        public static readonly SpringSpec Form = new(320, 24);              // silhueta: largura/altura
        public static readonly SpringSpec Edge = new(260, 26);              // raio e ombros do notch
        public static readonly SpringSpec Content = new(240, 19);           // escala/posição de conteúdo
        public static readonly SpringSpec Fade = new(380, 36, 0.002);       // opacidade (tolerância fina: 0,2%)
        public static readonly SpringSpec Lift = new(520, 30);              // hover/press
        public static readonly SpringSpec Lens = new(380, 21);              // destaque dos chips e giros curtos
        public static readonly SpringSpec Sheet = new(300, 19);             // folhas e painéis
        public static readonly SpringSpec Liquid = new(300, 24, 0.002);      // preenchimento em onda (blocos do foco)
        public static readonly SpringSpec Exit = new(640, 50);              // saídas rápidas
        public static readonly SpringSpec PageOut = new(1500, 78, 0.02);    // página que sai do palco (~100 ms)
        public static readonly SpringSpec Settle = new(170, 24);            // assentamentos longos e discretos
        public static readonly SpringSpec Pill = new(420, 38);              // pílula (mini/balão) ao aparecer e sumir
        public static readonly SpringSpec Dismiss = new(420, 34);            // conteúdo que recolhe junto com a forma
        public static readonly SpringSpec Rapid = new(900, 60);             // recolhimento rápido: forma e conteúdo
        public static readonly SpringSpec RapidScale = new(600, 44);        // recolhimento rápido: escala do conteúdo
    }

    public static class Delays
    {
        public const double Edge = 0.02;      // o raio entra depois da forma
        public const double Content = 0.03;   // conteúdo depois da forma
        public const double PageIn = 0.06;    // a página antiga sai antes da nova entrar
        public const double Stagger = 0.05;   // cascata
        public const double Wave = 0.028;     // propagação de preenchimento (bloco a bloco)
        public const double CollapseEdge = 0.02;  // recolher: altura entra depois da largura
        public const double CollapseRadius = 0.04; // recolher: o raio fecha por último (peso da forma)
    }

    public static class Dist
    {
        public const double Lift = -2.5;      // elevação no hover
        public const double EnterY = 26;      // deslocamento de entrada de página
        public const double ExitY = 18;       // deslocamento de saída de página
        public const double RevealY = 18;
        public const double RevealScale = 0.94;
        public const double CoverSlide = 18;   // troca de faixa: a capa nova desliza na horizontal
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

    static readonly DependencyProperty PressOnProperty = DependencyProperty.RegisterAttached(
        "PressOn", typeof(bool), typeof(Interaction), new PropertyMetadata(false));

    /// <summary>Encolhe levemente ao pressionar e volta com mola ao soltar — interrompível. Idempotente.</summary>
    public static void Press(FrameworkElement el, double scale = 0.94)
    {
        if ((bool)el.GetValue(PressOnProperty)) return;
        el.SetValue(PressOnProperty, true);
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
