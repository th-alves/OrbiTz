namespace TzOrbity;

/// <summary>
/// Ligação líquida entre a ilha do modo Clássico e a borda de cima da tela: ao puxar, um pescoço liga as duas,
/// afina com a distância, rompe e recolhe as pontas; ao voltar, o contato nasce no centro e abre para os lados.
/// Só a conta (DIPs, sem janela): quem desenha é o <c>EdgeNeckWindow</c> e quem move é a ilha.
/// </summary>
public sealed class EdgeBond
{
    readonly Spring _joint = new Spring(1).Tune(0.002);   // abertura do contato: 0 = um ponto no centro, 1 = largura da distância
    readonly Spring _tip = new Spring(0).Tune(0.002);     // o que resta das pontas depois de romper (1 = recém-rompido)

    /// <summary>A ilha está presa à borda (encostada ou pelo pescoço)?</summary>
    public bool Linked { get; private set; }
    public double Joint => Math.Clamp(_joint.Value, 0, 1.1);
    public double Tip => Math.Clamp(_tip.Value, 0, 1);
    /// <summary>Distâncias de romper e de religar deste gesto: as do arraste, salvo na troca de formato.</summary>
    public double Reach = Tz.Bond.Reach, Contact = Tz.Bond.Contact;
    public bool Settled => _joint.Settled && _tip.Settled;

    /// <summary>Começo de um gesto: presa se já estava encostada, solta se partiu do meio da tela.</summary>
    public void Reset(double gap)
    {
        Linked = gap <= 0.5;
        _joint.Snap(1); _tip.Snap(0);
    }

    /// <summary>Rompe agora: o pescoço vira duas pontas que se recolhem.</summary>
    public void Cut()
    {
        if (!Linked) return;
        Linked = false;
        _tip.Snap(1);
        _tip.To(0, 0, Tz.Springs.BondSnap);
    }

    /// <summary>Um quadro com a distância atual. Rompe em <see cref="Reach"/> e só volta a ligar em <see cref="Contact"/>.</summary>
    public void Step(double gap, double dt)
    {
        if (Linked && gap >= Reach) Cut();
        else if (!Linked && gap <= Contact)
        {
            Linked = true;
            _tip.Snap(0);
            _joint.Snap(0);
            _joint.To(1, 0, Tz.Springs.BondJoin);
        }
        _joint.Step(dt); _tip.Step(dt);
    }

    /// <summary>
    /// Canto de cima da ilha para uma distância da borda: positivo é o ombro côncavo do notch (raio
    /// <paramref name="ear"/>), negativo é canto redondo de cartão solto (até <paramref name="round"/>).
    /// </summary>
    public static double Shoulder(double gap, double ear, double round, double full = Tz.Bond.Contact)
    {
        if (gap <= 0) return ear;
        if (gap < Tz.Bond.EarFade) return ear * (1 - gap / Tz.Bond.EarFade);
        // Redondo por inteiro já no contato: solta e parada, a ilha tem sempre o raio que a região de clique usa.
        return -round * Math.Min(1, (gap - Tz.Bond.EarFade) / (full - Tz.Bond.EarFade));
    }

    /// <summary>Raio das curvas em que o pescoço encontra a borda e a ilha: metade do vão, até um teto.</summary>
    public static double Fillet(double gap) => Math.Clamp(gap / 2, 0, Tz.Bond.FilletMax);

    /// <summary>
    /// Meia largura do pescoço no ponto mais fino: a do corpo encostado, a mínima ao romper. Nunca passa da
    /// parte reta do topo da ilha (o pé do pescoço não pode sair pelo canto redondo).
    /// </summary>
    public static double Half(double gap, double body, double corner, double reach = Tz.Bond.Reach)
    {
        double u = Math.Clamp(gap / reach, 0, 1);
        double min = Math.Min(Tz.Bond.MinHalf, body);
        double half = min + (body - min) * Math.Pow(1 - u, Tz.Bond.Thin);
        return Math.Max(0, Math.Min(half, body - corner - Fillet(gap)));
    }

    /// <summary>A ilha solta neste ponto é puxada de volta para a borda?</summary>
    public bool Pulls(double gap) => Linked && gap > 0.5;
}
