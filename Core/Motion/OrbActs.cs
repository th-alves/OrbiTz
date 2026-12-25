using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>Os gestos do Orb: cada um conta uma coisa só.</summary>
public enum OrbAct { None, Glance, Curious, Wink, Hop, Stretch, Scan, Perk, Nod, Proud, Cheer, Confused, Refuse, Read, Giggle, Innocent }

/// <summary>
/// O quanto um gesto tira o rosto do lugar; tudo zero = parado. Olhar de -1 a 1, giro em graus, deslocamento em DIP; os
/// olhos e o tamanho são somados ao normal (0,2 = 20% a mais).
/// </summary>
public readonly record struct OrbPose(double LookX = 0, double LookY = 0, double Left = 0, double Right = 0, double Happy = 0, double Squint = 0,
    double Tilt = 0, double X = 0, double Y = 0, double Wide = 0, double Tall = 0)
{
    /// <summary>Quanto o gesto toma o olhar para si, no lugar do que o Orb estava olhando.</summary>
    public double Hold { get; init; }

    public OrbPose Toward(in OrbPose o, double k) => new(
        LookX + (o.LookX - LookX) * k, LookY + (o.LookY - LookY) * k, Left + (o.Left - Left) * k, Right + (o.Right - Right) * k,
        Happy + (o.Happy - Happy) * k, Squint + (o.Squint - Squint) * k, Tilt + (o.Tilt - Tilt) * k, X + (o.X - X) * k, Y + (o.Y - Y) * k,
        Wide + (o.Wide - Wide) * k, Tall + (o.Tall - Tall) * k) { Hold = Hold + (o.Hold - Hold) * k };
}

/// <summary>
/// A vida própria dos olhos: gestos que começam e terminam no repouso, com antecipação, passagem do ponto e volta, como na
/// animação desenhada. Pura: gesto e tempo dão a pose.
/// </summary>
public static class OrbActs
{
    public static double Length(OrbAct act) => act switch
    {
        OrbAct.Glance => 1.5, OrbAct.Curious => 1.7, OrbAct.Wink => .5, OrbAct.Hop => .75, OrbAct.Stretch => 1.9, OrbAct.Scan => 1.6,
        OrbAct.Perk => .5, OrbAct.Nod => .75, OrbAct.Proud => 1.35, OrbAct.Cheer => 2.6, OrbAct.Confused => 2.7, OrbAct.Refuse => 1.7,
        OrbAct.Read => 1.7, OrbAct.Giggle => 1.3, OrbAct.Innocent => 2.4, _ => 0
    };

    /// <summary>O gesto que combina com o que o Orb acabou de dizer.</summary>
    public static OrbAct For(string title, bool sent)
    {
        if (sent) return OrbAct.Cheer;
        if (title.Length == 0) return OrbAct.None;
        // Vários pedidos numa resposta: se um falhou, ele não comemora.
        if (title.Contains(" · ", StringComparison.Ordinal)) return title.Split(" · ").Any(t => For(t, false) == OrbAct.Refuse) ? OrbAct.Refuse : OrbAct.Proud;
        if (title is "Não entendi" or "Ainda não entendo isso" or "Ajustar o quê?") return OrbAct.Confused;
        if (title.StartsWith("Pronto, já conheço", StringComparison.Ordinal)) return OrbAct.Cheer;
        if (title.EndsWith('?')) return OrbAct.Curious;
        foreach (string bad in new[] { "Não ", "Sem ", "A IA não", "A chave", "Limite", "Modelo", "O WhatsApp não", "A mensagem pode", "Envio cancelado", "Mensagem longa", "Ainda estou" })
            if (title.StartsWith(bad, StringComparison.Ordinal)) return OrbAct.Refuse;
        // Estados, e a resposta em texto: nela os olhos leem junto.
        if (title is "Orb" or "Pode falar" or "Preparando" or "Pensando" or "Pesquisando" or "Ouvindo" or "Cancelado" or "Paramos por aqui"
            || title.StartsWith("Enviando", StringComparison.Ordinal) || title.StartsWith("Diga ", StringComparison.Ordinal) || title.StartsWith("Agora diga", StringComparison.Ordinal)) return OrbAct.None;
        return OrbAct.Proud;
    }

    /// <summary>De 0 a 1 entre <paramref name="a"/> e <paramref name="b"/>, saindo e chegando devagar.</summary>
    static double Ease(double t, double a, double b) { double x = Math.Clamp((t - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    /// <summary>Sobe em <paramref name="a"/>, fica, e desce até <paramref name="d"/>.</summary>
    static double Hold(double t, double a, double b, double c, double d) => Ease(t, a, b) * (1 - Ease(t, c, d));
    /// <summary>Um arco de <paramref name="a"/> a <paramref name="b"/>: o pulo.</summary>
    static double Arc(double t, double a, double b) { double x = (t - a) / (b - a); return x is <= 0 or >= 1 ? 0 : 4 * x * (1 - x); }

    /// <param name="side">-1 ou 1: para que lado, para o mesmo gesto não sair sempre igual.</param>
    public static OrbPose Pose(OrbAct act, double t, double side = 1)
    {
        double end = Length(act);
        if (t <= 0 || t >= end) return default;
        switch (act)
        {
            case OrbAct.Glance:     // olha para um lado, confere o outro e volta
            {
                double one = Hold(t, 0, .12, .6, .72), two = Hold(t, .62, .76, 1.15, end);
                return new(LookX: side * (.85 * one - .6 * two), LookY: -.2 * one, Tilt: side * 3 * one) { Hold = Math.Max(one, two) };
            }
            case OrbAct.Curious:    // deita a cabeça e arregala um olho
            {
                double k = Hold(t, 0, .22, 1.25, end), more = Hold(t, .6, .75, 1.2, end);
                double up = .28 * k, low = -.12 * k;
                return new(LookX: side * .3 * k, LookY: -.35 * k, Left: side < 0 ? up : low, Right: side < 0 ? low : up, Tilt: side * (9 * k + 4 * more), Y: -2 * k) { Hold = k };
            }
            case OrbAct.Wink:
            {
                double k = Math.Sin(Math.PI * t / end);
                return new(Left: side < 0 ? -.96 * k : 0, Right: side < 0 ? 0 : -.96 * k, Happy: .3 * k, Tilt: side * 5 * k);
            }
            case OrbAct.Hop:        // agacha, pula, amassa ao cair
            {
                double crouch = Hold(t, 0, .1, .1, .2), up = Arc(t, .14, .5), land = Hold(t, .46, .54, .54, end);
                return new(Y: 2 * crouch - 9 * up + 1.5 * land, Tall: -.16 * crouch + .12 * up - .16 * land, Wide: .1 * crouch - .06 * up + .1 * land, Tilt: side * 4 * up);
            }
            case OrbAct.Stretch:    // aperta os olhos, estica e pisca acordando
            {
                double shut = Hold(t, 0, .3, 1, 1.2), blink = Arc(t, 1.35, 1.55) + Arc(t, 1.6, 1.8);
                return new(LookY: -.4 * shut, Left: -.82 * shut - .85 * blink, Right: -.82 * shut - .85 * blink, Wide: .16 * shut, Tall: .1 * shut, Tilt: side * 5 * shut, Y: -3 * shut);
            }
            case OrbAct.Scan:       // procura de um lado a outro
            {
                double k = Hold(t, 0, .15, end - .25, end);
                return new(LookX: side * .8 * k * Math.Sin(2 * Math.PI * t / .8), LookY: .15 * k, Squint: .35 * k) { Hold = k };
            }
            case OrbAct.Perk:       // percebeu a voz
            {
                double k = Hold(t, 0, .08, .16, end);
                return new(Left: .3 * k, Right: .3 * k, Y: -4 * k, Tall: .08 * k) { Hold = k };
            }
            case OrbAct.Nod:        // "entendi"
            {
                double k = Arc(t, 0, .34) + .7 * Arc(t, .36, .7);
                return new(LookY: .55 * k, Y: 4.5 * k, Left: -.22 * k, Right: -.22 * k, Tall: -.05 * k) { Hold = Math.Min(1, 2 * k) };
            }
            case OrbAct.Proud:      // feito: um sorriso e um pulinho
            {
                double smile = Hold(t, .05, .2, .95, end), up = Arc(t, .12, .46), land = Hold(t, .42, .5, .5, .7);
                return new(Happy: 1.9 * smile, Y: -7 * up + 1.5 * land, Tall: .08 * up - .13 * land, Wide: .08 * land, Tilt: side * 5 * smile, LookY: -.15 * smile) { Hold = smile };
            }
            case OrbAct.Cheer:      // comemora: dois pulos altos, balança e ri
            {
                double smile = Hold(t, .12, .28, 2.2, end), crouch = Hold(t, 0, .1, .1, .2);
                double one = Arc(t, .14, .54), two = Arc(t, .62, 1.02), land = Hold(t, .5, .58, .58, .7) + Hold(t, .98, 1.06, 1.06, 1.25);
                double sway = Hold(t, 1.1, 1.25, 1.9, 2.3) * Math.Sin(2 * Math.PI * (t - 1.1) / .42);
                return new(Happy: 2 * smile, Y: 2.5 * crouch - 13 * one - 11 * two + 2 * land - 2 * Math.Abs(sway), Tall: -.2 * crouch + .16 * (one + two) - .2 * land,
                    Wide: .12 * crouch - .07 * (one + two) + .13 * land, Tilt: side * (11 * one - 11 * two + 8 * sway), X: side * 5 * sway) { Hold = smile };
            }
            case OrbAct.Confused:   // um olho pequeno, outro grande, a cabeça vai de um lado para o outro
            {
                double k = Hold(t, 0, .22, 2.25, end), turn = Ease(t, 1.1, 1.4), dart = Hold(t, .35, .42, .7, .77) - Hold(t, .8, .87, 1.05, 1.12);
                double s = side * (1 - 2 * turn), big = .3 * k, small = -.5 * k;
                double left = (big + small - s * (big - small)) / 2, right = big + small - left;
                double mid = 1 - Math.Abs(1 - 2 * turn);        // na virada os dois piscam: a troca não aparece
                return new(LookX: s * .45 * k + .5 * dart, LookY: -.5 * k, Left: left - .4 * mid * k, Right: right - .4 * mid * k, Tilt: s * 13 * k, Y: -2 * k) { Hold = k };
            }
            case OrbAct.Refuse:     // balança que não e murcha
            {
                double k = Hold(t, 0, .12, 1.15, end), shake = Math.Sin(2 * Math.PI * t / .34) * Math.Exp(-1.6 * t) * k;
                return new(LookX: .75 * shake, LookY: .45 * k, X: 8 * shake, Left: -.34 * k, Right: -.34 * k, Y: 2.5 * k, Squint: .25 * k) { Hold = k };
            }
            case OrbAct.Read:       // lê a linha duas vezes, espremendo os olhos
            {
                double k = Hold(t, 0, .15, end - .25, end), line = t < .85 ? Ease(t, .1, .75) : Ease(t, .95, 1.5);
                return new(LookX: side * (.1 + .85 * line) * k, LookY: .12 * k, Squint: .4 * k, Tilt: side * 4 * k, X: side * 3 * k) { Hold = k };
            }
            case OrbAct.Giggle:     // ri baixinho, sacudindo
            {
                double k = Hold(t, 0, .14, end - .3, end), shake = Math.Abs(Math.Sin(2 * Math.PI * t / .32));
                return new(Happy: 1.8 * k, Y: -4 * shake * k, Tall: -.05 * shake * k, Tilt: side * 6 * k * Math.Sin(2 * Math.PI * t / .64), LookY: -.1 * k) { Hold = .5 * k };
            }
            case OrbAct.Innocent:   // pego no flagra: leva um susto, olha para o outro lado e assobia, mas dá uma espiadinha
            {
                double jump = Arc(t, 0, .26), away = Hold(t, .1, .28, end - .3, end), peek = Hold(t, 1.35, 1.45, 1.68, 1.8);
                return new(LookX: side * (-.9 * away + 1.55 * peek), LookY: -.6 * away + .5 * peek, Left: .3 * jump - .12 * away, Right: .3 * jump - .12 * away,
                    Tilt: side * away * (-7 + 3.5 * Math.Sin(2 * Math.PI * t / .8)), X: -side * 3 * away, Y: -6 * jump) { Hold = Math.Max(jump, away) };
            }
        }
        return default;
    }

    static readonly Regex Laughs = new("k{3,}|(?:ha|he|hi|rs){2,}|😂|🤣", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        Loves = new("❤|😍|🥰|te amo|saudade", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        Called = new(@"\borb\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Lendo por cima do ombro: o gesto que combina com o que acabou de ser escrito.</summary>
    public static OrbAct Reading(string before, string after)
    {
        if (after.Length <= before.Length) return OrbAct.None;
        bool More(Regex what) => what.Count(after) > what.Count(before);
        if (More(Laughs)) return OrbAct.Giggle;
        if (More(Loves)) return OrbAct.Proud;
        if (More(Called)) return OrbAct.Hop;
        return after[^1] == before.LastOrDefault() ? OrbAct.None : after[^1] switch { '?' => OrbAct.Curious, '!' => OrbAct.Perk, _ => OrbAct.None };
    }

    /// <summary>O que ele faz por conta própria, sem ninguém pedir.</summary>
    /// <param name="roll">Um sorteio, de 0 a 1.</param>
    public static OrbAct Idle(OrbMood mood, double drowsy, double roll)
    {
        OrbAct[] some = mood switch
        {
            OrbMood.Waiting when drowsy > .6 => [OrbAct.Stretch, OrbAct.Wink],
            OrbMood.Waiting => [OrbAct.Curious, OrbAct.Glance, OrbAct.Hop, OrbAct.Wink, OrbAct.Curious, OrbAct.Glance],
            // Com alguém falando, só o que mostra atenção.
            OrbMood.Hearing => [OrbAct.Nod, OrbAct.Curious],
            OrbMood.Thinking => [OrbAct.Scan, OrbAct.Curious],
            OrbMood.Working => [OrbAct.Hop, OrbAct.Wink],
            OrbMood.Answering => [OrbAct.Wink, OrbAct.Glance, OrbAct.Curious],
            _ => [OrbAct.None]
        };
        return some[Math.Clamp((int)(roll * some.Length), 0, some.Length - 1)];
    }
}
