namespace TzIsland;

/// <summary>Estilo da animação de abrir/fechar a ilha (escolhido em Configurações → Efeitos e Fluidez).</summary>
public enum IslandAnim { Fluid, Elastic, Crystal, Precise, Bubble }

/// <summary>
/// Conjunto de parâmetros de mola de um estilo. Cada par K/C é (rigidez, amortecimento): amortecimento crítico = 2·√K;
/// abaixo disso a mola "passa do ponto" e volta (efeito elástico); acima, chega devagar sem quicar.
/// </summary>
public sealed class AnimProfile
{
    public string Name = "", Hint = "";

    // Expandir — forma (largura, altura, raio dos cantos)
    public double WK, WC, HK, HC, RK, RC, HDelay, RDelay;
    // Expandir — conteúdo: opacidade, escala e subida
    public double ODelay, OK, OC;
    public double SStart = 0.94, SDelay, SK, SC;
    public double YStart = 14, YDelay, YK, YC;
    // Expandir — entrada em cascata dos cartões
    public double RevealBase, RevealStep, RevealY = 18, RevealScale = 0.94;
    // Recolher
    public double CK, CC, CShapeDelay, COK, COC, SOut = 0.96, CSK, CSC, YOut = 8, MiniDelay;

    /// <summary>Quanto uma mola passa do alvo, como fração do percurso (0 = não passa).</summary>
    public static double Overshoot(double k, double c)
    {
        double z = c / (2 * Math.Sqrt(k));
        return z >= 1 ? 0 : Math.Exp(-Math.PI * z / Math.Sqrt(1 - z * z));
    }

    /// <summary>Altura ao recolher: a pílula tem ~36 DIP e uma sobra de poucos % do percurso já a amassaria.</summary>
    public static double FirmDamping(double k, double c) => Math.Max(c, 1.7 * Math.Sqrt(k));
}

public static class AnimProfiles
{
    public static readonly AnimProfile Fluid = new()
    {
        Name = "Fluida", Hint = "O padrão: a forma se abre em molas diferentes (morph) e os cartões entram em cascata.",
        WK = 320, WC = 28, HK = 250, HC = 25, RK = 260, RC = 26,
        ODelay = 0.07, OK = 360, OC = 36, SStart = 0.94, SDelay = 0.03, SK = 240, SC = 22, YStart = 14, YDelay = 0.03, YK = 240, YC = 20,
        RevealBase = 0.10, RevealStep = 0.055, RevealY = 18, RevealScale = 0.94,
        CK = 340, CC = 30, CShapeDelay = 0.05, COK = 700, COC = 52, SOut = 0.96, CSK = 420, CSC = 34, YOut = 8, MiniDelay = 0.12
    };

    public static readonly AnimProfile Elastic = new()
    {
        Name = "Elástica", Hint = "Abre na largura, desce um pouco além e volta, como uma mola de verdade. Os cartões chegam logo atrás.",
        WK = 270, WC = 24.6, HK = 210, HC = 18, RK = 230, RC = 19, HDelay = 0.03,
        ODelay = 0.06, OK = 320, OC = 32, SStart = 0.9, SDelay = 0.03, SK = 220, SC = 19, YStart = 20, YDelay = 0.03, YK = 210, YC = 18,
        RevealBase = 0.09, RevealStep = 0.055, RevealY = 24, RevealScale = 0.9,
        CK = 310, CC = 25, CShapeDelay = 0.04, COK = 700, COC = 52, SOut = 0.94, CSK = 380, CSC = 26, YOut = 10, MiniDelay = 0.10
    };

    public static readonly AnimProfile Crystal = new()
    {
        Name = "Cristal", Hint = "Desdobra na largura e depois na altura, devagar e sem quicar. O conteúdo só aparece com a forma quase pronta.",
        WK = 170, WC = 26, HK = 130, HC = 22.8, RK = 120, RC = 21.9, HDelay = 0.05,
        ODelay = 0.16, OK = 160, OC = 25, SStart = 0.975, SDelay = 0.10, SK = 150, SC = 24, YStart = 10, YDelay = 0.10, YK = 150, YC = 24,
        RevealBase = 0.20, RevealStep = 0.045, RevealY = 10, RevealScale = 0.975,
        CK = 230, CC = 30, CShapeDelay = 0.06, COK = 400, COC = 40, SOut = 0.985, CSK = 300, CSC = 34, YOut = 6, MiniDelay = 0.16
    };

    public static readonly AnimProfile Precise = new()
    {
        Name = "Precisa", Hint = "Rápida e seca, sem nenhuma sobra: abre e fecha quase na hora, com a firmeza de um app nativo.",
        WK = 520, WC = 45.6, HK = 520, HC = 45.6, RK = 520, RC = 45.6,
        ODelay = 0.02, OK = 700, OC = 52, SStart = 0.985, SDelay = 0, SK = 520, SC = 45, YStart = 6, YDelay = 0, YK = 520, YC = 45,
        RevealBase = 0.04, RevealStep = 0.02, RevealY = 6, RevealScale = 0.985,
        CK = 640, CC = 50, CShapeDelay = 0, COK = 900, COC = 60, SOut = 0.99, CSK = 700, CSC = 52, YOut = 4, MiniDelay = 0.0
    };

    public static readonly AnimProfile Bubble = new()
    {
        Name = "Bolha", Hint = "Cresce como uma bolha e o conteúdo surge de dentro, do centro para fora, cartão por cartão.",
        WK = 200, WC = 21.2, HK = 240, HC = 20.4, RK = 110, RC = 15, RDelay = 0.03,
        ODelay = 0.09, OK = 280, OC = 30, SStart = 0.8, SDelay = 0.04, SK = 190, SC = 18, YStart = 0, YDelay = 0, YK = 200, YC = 20,
        RevealBase = 0.10, RevealStep = 0.045, RevealY = 0, RevealScale = 0.82,
        CK = 280, CC = 24, CShapeDelay = 0.03, COK = 700, COC = 52, SOut = 0.86, CSK = 380, CSC = 30, YOut = 0, MiniDelay = 0.10
    };

    public static AnimProfile Get(IslandAnim a)
    {
        var p = a switch
        {
            IslandAnim.Elastic => Elastic, IslandAnim.Crystal => Crystal, IslandAnim.Precise => Precise, IslandAnim.Bubble => Bubble, _ => Fluid
        };
        return Scale(p, Settings.Current.MotionIntensity);
    }

    /// <summary>
    /// Intensidade global: cada estilo é um preset sobre a MESMA base de física.
    /// Discreto reduz amplitude, atrasa um pouco e decai mais rápido; Expressivo amplia sem virar elástico.
    /// Natural devolve o preset intacto (comportamento idêntico ao de antes).
    /// </summary>
    static AnimProfile Scale(AnimProfile p, MotionIntensity i)
    {
        if (i == MotionIntensity.Natural) return p;
        bool quiet = i == MotionIntensity.Discreet;
        double amp = quiet ? 0.55 : 1.30;
        double k = quiet ? 0.80 : 1.12;      // rigidez
        double c = quiet ? 1.15 : 0.94;      // amortecimento (sobe junto no Discreto: menos sobra)
        double delay = quiet ? 1.20 : 0.90;
        double stag = quiet ? 0.60 : 1.15;   // defasagem da cascata
        // Discreto nunca passa do amortecimento crítico: além dele a mola não fica mais calma, só arrasta no fim.
        double Damp(double rigidity, double damping) =>
            quiet ? Math.Min(damping * c, Math.Max(2 * Math.Sqrt(rigidity * k), damping * Math.Sqrt(k))) : damping * c;
        return new AnimProfile
        {
            Name = p.Name, Hint = p.Hint,
            WK = p.WK * k, WC = Damp(p.WK, p.WC), HK = p.HK * k, HC = Damp(p.HK, p.HC), RK = p.RK * k, RC = Damp(p.RK, p.RC),
            HDelay = p.HDelay * delay, RDelay = p.RDelay * delay,
            ODelay = p.ODelay * delay, OK = p.OK * k, OC = Damp(p.OK, p.OC),
            SStart = 1 - (1 - p.SStart) * amp, SDelay = p.SDelay * delay, SK = p.SK * k, SC = Damp(p.SK, p.SC),
            YStart = p.YStart * amp, YDelay = p.YDelay * delay, YK = p.YK * k, YC = Damp(p.YK, p.YC),
            RevealBase = p.RevealBase * delay, RevealStep = p.RevealStep * stag,
            RevealY = p.RevealY * amp, RevealScale = 1 - (1 - p.RevealScale) * amp,
            CK = p.CK * k, CC = Damp(p.CK, p.CC), CShapeDelay = p.CShapeDelay * delay,
            COK = p.COK * k, COC = Damp(p.COK, p.COC),
            SOut = 1 - (1 - p.SOut) * amp, CSK = p.CSK * k, CSC = Damp(p.CSK, p.CSC),
            YOut = p.YOut * amp, MiniDelay = p.MiniDelay * delay
        };
    }

    public static readonly (string, MotionIntensity)[] AllIntensity =
    {
        ("Discreto", MotionIntensity.Discreet), ("Natural", MotionIntensity.Natural), ("Expressivo", MotionIntensity.Expressive)
    };

    public static readonly (string, IslandAnim)[] All =
    {
        (Fluid.Name, IslandAnim.Fluid), (Elastic.Name, IslandAnim.Elastic), (Crystal.Name, IslandAnim.Crystal),
        (Precise.Name, IslandAnim.Precise), (Bubble.Name, IslandAnim.Bubble)
    };
}
