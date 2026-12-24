namespace TzOrbity;

/// <summary>
/// Troca de formato com a ilha parada: o mesmo chiclete do arraste (<see cref="EdgeBond"/>), só que quem puxa é uma
/// mola. Clássico → Flutuante estica para baixo, rompe e volta ao respiro do topo; Flutuante → Clássico desce o
/// vão até a borda, com o contato nascendo no centro. Só a conta (DIPs), sem janela.
/// </summary>
public sealed class StyleHop
{
    readonly Spring _gap = new Spring(0).Tune(0.05, 0.6);
    double _rest;
    bool _off;

    public EdgeBond Bond { get; }

    public StyleHop(EdgeBond bond) { Bond = bond; }

    /// <summary>Distância entre a ilha e a borda, sem contar a posição da janela.</summary>
    public double Gap => Math.Max(0, _gap.Value);

    /// <summary>1 = largura do notch (com os ombros), 0 = largura cheia da cápsula.</summary>
    public double Ears => 1 - Math.Clamp(Gap / Tz.Bond.Rest, 0, 1);

    public bool Settled => _gap.Settled && Bond.Settled;

    /// <param name="off">Verdadeiro = descolando (vai para o Flutuante).</param>
    /// <param name="fresh">Partiu do repouso. Numa troca no meio da outra, a distância e o pescoço continuam de onde estão.</param>
    /// <param name="edge">Distância da janela até a borda: longe dela não há pescoço, só a troca de forma.</param>
    public void Start(bool off, bool fresh, double edge)
    {
        _off = off;
        _rest = off ? Tz.Bond.Rest : 0;
        if (fresh)
        {
            _gap.Snap(off ? 0 : Tz.Bond.Rest);
            Bond.Reset(edge + _gap.Value);
        }
        // Descolando não religa: o repouso do Flutuante fica dentro da folga em que o arraste religaria.
        Bond.Reach = Tz.Bond.HopReach;
        Bond.Contact = off || edge > 0.5 ? -1 : Tz.Bond.HopContact;
        if (off && Bond.Linked) _gap.To(Tz.Bond.HopPull, 0, Tz.Springs.HopPull);
        else _gap.To(_rest, 0, off ? Tz.Springs.HopBack : Tz.Springs.HopJoin);
    }

    /// <summary>Um quadro. Devolve falso quando a ilha chegou e as pontas sumiram.</summary>
    public bool Step(double dt, double edge)
    {
        _gap.Step(dt);
        bool linked = Bond.Linked;
        Bond.Step(edge + Gap, dt);
        // Rompeu: larga a borda e volta por mola, com a velocidade que tinha.
        if (_off && linked && !Bond.Linked) _gap.To(_rest, 0, Tz.Springs.HopBack);
        return !Settled;
    }

    /// <summary>Devolve à ligação as medidas do arraste.</summary>
    public void End()
    {
        _gap.Snap(_rest);
        Bond.Reach = Tz.Bond.Reach;
        Bond.Contact = Tz.Bond.Contact;
    }
}
