using System.Globalization;
using System.Text;

namespace OrbiTz;

public enum OrbVerb
{
    Wake, Cancel, Brightness, Contrast, Volume, Again, Nudge, Glide, Stop, Mute, Unmute, Play, Pause, Next, Previous, NowPlaying,
    Timer, TimerStop, PomodoroStart, PomodoroStop, DndOn, DndOff, Open, Close, Settings, Launch, Routine, App, Search, Browse, Message,
    Water, Time, Date, Weather, Battery
}

/// <summary>
/// De qual tela o pedido fala. Default = a mesma que o widget Monitores mostra; First e Secondary são contadas a partir
/// do notebook, quando há um (ver <see cref="DisplayDevice.Seconds"/>).
/// </summary>
public enum OrbScreen { Default, Primary, First, Secondary, Internal, All }

/// <summary>
/// Um pedido entendido. <paramref name="To"/> é o valor final (0 a 100, ou segundos no timer); sem ele,
/// <paramref name="By"/> é quanto somar.
/// <para>Again, Nudge e Glide continuam o último ajuste, então não sabem ainda de quê: neles <paramref name="By"/> é o
/// tamanho (1 pouco, 2 normal, 3 bastante) com o sinal da direção, e Again segue a direção do ajuste anterior.</para>
/// <para>Message: <paramref name="Arg"/> é para quem e <paramref name="Text"/>, o que escrever; com <paramref name="Formal"/>, o jeito informal dos ajustes não se aplica.</para>
/// </summary>
public sealed record OrbCommand(OrbVerb Verb, int? To = null, int By = 0, OrbScreen Screen = OrbScreen.Default, string Arg = "", string Text = "", bool Formal = false);

/// <summary>
/// Tudo o que o Orb entende: uma lista fechada de frases. É ela que faz o reconhecimento rodar no próprio PC (o Windows
/// só manda áudio para fora no modo de ditado livre) e que deixa cada frase ligada a uma ação, sem interpretação.
/// Pura: sem microfone, sem janela e sem serviço.
/// </summary>
public sealed class OrbGrammar
{
    /// <summary>Jeitos de chamar. "órbi" e "orbe" são como quem fala português costuma dizer "Orb".</summary>
    public static readonly string[] Wakes = { "e aí orb", "e aí órbi", "e aí orbe", "ei orb" };
    /// <summary>Só o chamado, sem pedido atrás: multiplicar a lista inteira por cada jeito custaria caro a cada renovação.</summary>
    static readonly string[] Calls = { "ei órbi", "ei orbe", "oi orb", "oi órbi", "oi orbe", "olá orb", "olá orbe", "e aê orb", "e aê orbe", "iaí orb", "iaí orbe", "aí orb", "ô orb", "fala orb", "ok orb" };
    /// <summary>
    /// Cumprimentos parecidos com o chamado. Estão na lista só para o reconhecedor ter onde encaixá-los: sem eles, "e aí,
    /// beleza?" era empurrado para a frase mais próxima, a do Orb.
    /// </summary>
    internal static readonly string[] Others = { "e aí tudo bem", "e aí beleza", "e aí cara", "e aí gente", "e aí pessoal", "e aí mano", "e aí amor", "e aí o que foi", "e agora", "ei você" };

    readonly Dictionary<string, OrbCommand> _phrases = new();
    readonly List<string> _said = new();

    /// <summary>Frases sem o chamado, na forma em que são faladas.</summary>
    public IReadOnlyList<string> Commands => _said;

    /// <param name="modules">Ids das seções ligadas.</param>
    /// <param name="shortcuts">Nomes dos atalhos do usuário (Produtividade).</param>
    /// <param name="routines">Nomes das rotinas salvas.</param>
    /// <param name="apps">Nomes dos programas instalados, como aparecem no menu Iniciar.</param>
    /// <param name="people">Nomes dos contatos, como se diz (ver <see cref="WhatsApp.Spoken"/>).</param>
    public OrbGrammar(IEnumerable<string> modules, IEnumerable<string> shortcuts, IEnumerable<string> routines, IEnumerable<string>? apps = null,
        IEnumerable<string>? people = null)
    {
        Levels();
        Media();
        Clocks();
        Questions();
        Add(new(OrbVerb.DndOn), "não perturbar", "ligar não perturbar", "ativar não perturbar", "liga o não perturbar");
        Add(new(OrbVerb.DndOff), "desligar não perturbar", "desativar não perturbar", "desliga o não perturbar", "pode perturbar");
        Add(new(OrbVerb.Water), "bebi água", "bebi um copo de água", "tomei água");
        Add(new(OrbVerb.Close), "fechar a ilha", "recolher a ilha", "fecha a ilha");
        Add(new(OrbVerb.Settings), "abrir configurações", "abrir as configurações", "abre as configurações");
        Add(new(OrbVerb.Cancel), "cancelar", "deixa pra lá", "nada não", "esquece");
        Add(new(OrbVerb.Message), "mandar mensagem", "manda uma mensagem", "escrever mensagem", "nova mensagem", "mandar mensagem no whatsapp", "mensagem no whatsapp");
        foreach (var id in modules)
            if (Sections.TryGetValue(id, out var names))
                foreach (var name in names)
                    Add(new(OrbVerb.Open, Arg: id), "abrir " + name, "abre " + name);
        foreach (var name in people ?? Array.Empty<string>())
            foreach (var to in new[] { "para ", "para a ", "para o ", "pra ", "pro " })
                Add(new(OrbVerb.Message, Arg: name), "mensagem " + to + name, "mandar mensagem " + to + name, "manda mensagem " + to + name);
        // Do usuário por último: um nome dele não toma o lugar de uma frase da ilha.
        foreach (var name in routines)
            if (Speakable(name) is { } said) Add(new(OrbVerb.Routine, Arg: name), "rotina " + said, "iniciar rotina " + said);
        foreach (var name in shortcuts)
            if (Speakable(name) is { } said) Add(new(OrbVerb.Launch, Arg: name), "abrir " + said, "abre " + said, said);
        foreach (var name in apps ?? Array.Empty<string>())
            foreach (var said in AppNames(name)) Add(new(OrbVerb.App, Arg: name), "abrir " + said, "abre " + said, "abrir o " + said, "abre o " + said);
    }

    static readonly string[] Makers = { "google", "microsoft", "mozilla", "adobe" };

    /// <summary>O nome do programa e, sem a marca na frente, o jeito curto: "Google Chrome" também é "chrome".</summary>
    internal static IEnumerable<string> AppNames(string name)
    {
        if (Speakable(name) is not { } said) yield break;
        yield return said;
        int cut = said.IndexOf(' ');
        if (cut > 0 && Makers.Contains(said[..cut]) && said.Length - cut > 3) yield return said[(cut + 1)..];
    }

    static readonly Dictionary<string, string[]> Sections = new()
    {
        ["home"] = new[] { "início", "o início" },
        ["media"] = new[] { "mídia", "a mídia", "a música" },
        ["focus"] = new[] { "foco", "o foco" },
        ["ambience"] = new[] { "ambientação", "a ambientação" },
        ["inbox"] = new[] { "avisos", "os avisos", "notificações", "as notificações" },
        ["productivity"] = new[] { "produtividade", "a produtividade", "as tarefas", "as notas", "a agenda" },
        ["clipboard"] = new[] { "prateleira", "a prateleira" },
        ["mixer"] = new[] { "mixer", "o mixer" },
        ["system"] = new[] { "sistema", "o sistema" },
        ["ai"] = new[] { "agentes", "os agentes" },
        ["mirror"] = new[] { "espelho", "o espelho", "a câmera" },
    };

    static readonly (OrbScreen Screen, string Said)[] Screens =
    {
        (OrbScreen.Default, ""), (OrbScreen.Default, " do monitor"), (OrbScreen.Default, " da tela"),
        (OrbScreen.Secondary, " do segundo monitor"), (OrbScreen.Secondary, " da segunda tela"),
        (OrbScreen.Secondary, " do monitor dois"), (OrbScreen.Secondary, " do monitor externo"), (OrbScreen.Secondary, " do outro monitor"),
        (OrbScreen.First, " do primeiro monitor"), (OrbScreen.First, " do monitor um"),
        (OrbScreen.Primary, " do monitor principal"), (OrbScreen.Primary, " da tela principal"),
        (OrbScreen.Internal, " do notebook"), (OrbScreen.Internal, " da tela do notebook"),
        (OrbScreen.All, " dos monitores"), (OrbScreen.All, " de todos os monitores"), (OrbScreen.All, " das telas"),
    };

    static readonly string[] Up = { "aumentar", "aumenta", "aumente", "subir" };
    static readonly string[] Down = { "diminuir", "diminui", "diminua", "abaixar", "abaixa", "baixar" };
    static readonly (string Said, int Size)[] Amounts = { ("", 2), (" um pouco", 1), (" bastante", 3) };

    /// <summary>Quanto vale um ajuste pequeno (1), normal (2) ou grande (3). Na tela o olho mal nota menos de 10%.</summary>
    internal static int Step(OrbVerb verb, int size)
    {
        int[] by = verb == OrbVerb.Volume ? new[] { 5, 15, 30 } : new[] { 10, 20, 40 };
        return Math.Sign(size) * by[Math.Clamp(Math.Abs(size), 1, 3) - 1];
    }

    void Levels()
    {
        foreach (var (verb, noun) in new[] { (OrbVerb.Brightness, "brilho"), (OrbVerb.Contrast, "contraste") })
            foreach (var (screen, where) in Screens) Level(verb, noun, where, screen);
        Level(OrbVerb.Volume, "volume", "", OrbScreen.Default);
        // Continuar o que acabou de ser ajustado, sem repetir a frase inteira.
        Add(new(OrbVerb.Again, By: 2), "mais", "de novo", "mais uma vez");
        Add(new(OrbVerb.Again, By: 1), "mais um pouco", "só mais um pouco", "um pouco mais");
        Add(new(OrbVerb.Again, By: 3), "bem mais", "muito mais");
        Add(new(OrbVerb.Nudge, By: -2), "menos", "diminuir", "diminui", "abaixar", "abaixa");
        Add(new(OrbVerb.Nudge, By: -1), "menos um pouco", "um pouco menos", "diminuir um pouco");
        Add(new(OrbVerb.Nudge, By: -3), "bem menos", "muito menos");
        Add(new(OrbVerb.Nudge, By: 2), "aumentar", "aumenta", "subir");
        Add(new(OrbVerb.Nudge, By: 1), "aumentar um pouco", "aumenta um pouco");
        Add(new(OrbVerb.Glide, By: 1), "vai aumentando", "vai subindo");
        Add(new(OrbVerb.Glide, By: -1), "vai diminuindo", "vai abaixando");
        Add(new(OrbVerb.Stop), "para", "parar", "pode parar", "parou", "chega", "tá bom", "está bom", "aí está bom");
        Add(new(OrbVerb.Volume, By: 15), "mais alto");
        Add(new(OrbVerb.Volume, By: -15), "mais baixo");
        Add(new(OrbVerb.Mute), "silenciar", "silencia", "silenciar o som", "tirar o som", "mudo");
        Add(new(OrbVerb.Unmute), "ativar o som", "voltar o som", "ligar o som");
    }

    void Level(OrbVerb verb, string noun, string where, OrbScreen screen)
    {
        foreach (var (amount, size) in Amounts)
        {
            int by = Step(verb, size);
            foreach (var up in Up) Add(new(verb, By: by, Screen: screen), $"{up} o {noun}{where}{amount}");
            foreach (var down in Down) Add(new(verb, By: -by, Screen: screen), $"{down} o {noun}{where}{amount}");
            if (amount.Length == 0 || verb == OrbVerb.Contrast) continue;
            // "Diminuir um pouco o brilho…": tão natural quanto deixar para o fim.
            Add(new(verb, By: by, Screen: screen), $"aumentar{amount} o {noun}{where}", $"aumenta{amount} o {noun}{where}");
            Add(new(verb, By: -by, Screen: screen), $"diminuir{amount} o {noun}{where}", $"diminui{amount} o {noun}{where}");
        }
        // Arg diz qual ajuste: o próprio Glide não teria onde guardar.
        Add(new(OrbVerb.Glide, By: 1, Screen: screen, Arg: verb.ToString()), $"vai aumentando o {noun}{where}", $"vai subindo o {noun}{where}");
        Add(new(OrbVerb.Glide, By: -1, Screen: screen, Arg: verb.ToString()), $"vai diminuindo o {noun}{where}", $"vai abaixando o {noun}{where}");
        for (int n = 0; n <= 100; n += 5) Add(new(verb, n, Screen: screen), $"{noun}{where} em {Words(n)} por cento");
        for (int n = 0; n <= 100 && verb != OrbVerb.Contrast; n += 10)
            Add(new(verb, n, Screen: screen), $"aumentar o {noun}{where} para {Words(n)} por cento", $"diminuir o {noun}{where} para {Words(n)} por cento");
        Add(new(verb, 100, Screen: screen), $"{noun}{where} no máximo");
        Add(new(verb, 0, Screen: screen), $"{noun}{where} no mínimo");
        Add(new(verb, 50, Screen: screen), $"{noun}{where} na metade");
    }

    void Media()
    {
        Add(new(OrbVerb.Pause), "pausar", "pausar a música", "pausa a música", "parar a música", "para a música");
        Add(new(OrbVerb.Play), "tocar música", "tocar", "continuar a música", "continua a música", "dar play");
        Add(new(OrbVerb.Next), "próxima", "próxima música", "pular música", "pula essa música");
        Add(new(OrbVerb.Previous), "música anterior", "voltar música", "volta a música");
        Add(new(OrbVerb.NowPlaying), "que música é essa", "o que está tocando", "qual é essa música");
    }

    void Clocks()
    {
        void For(int seconds, params string[] times)
        {
            foreach (var time in times) Add(new(OrbVerb.Timer, seconds), "timer de " + time, "temporizador de " + time);
        }
        // Os segundos precisam estar na lista: sem eles, o Windows escolhia a frase mais parecida, a dos minutos.
        for (int n = ShortestTimer; n < 60; n++) For(n, Words(n) + " segundos");
        foreach (int n in Enumerable.Range(1, 60).Append(90).Append(120)) For(n * 60, Words(n) + (n == 1 ? " minuto" : " minutos"));
        for (int n = 1; n <= 10; n++)
        {
            string whole = Words(n) + (n == 1 ? " minuto" : " minutos");
            For(n * 60 + 30, whole + " e meio", whole + " e trinta segundos");
        }
        For(30, "meio minuto");
        For(30 * 60, "meia hora");
        For(3600, "uma hora");
        For(90 * 60, "uma hora e meia", "uma hora e trinta minutos");
        For(2 * 3600, "duas horas");
        For(150 * 60, "duas horas e meia");
        For(LongestTimer, "três horas");
        Add(new(OrbVerb.TimerStop), "cancelar o timer", "parar o timer", "para o timer");
        Add(new(OrbVerb.PomodoroStart), "iniciar pomodoro", "começar o pomodoro", "iniciar o foco", "começar a focar");
        Add(new(OrbVerb.PomodoroStop), "pausar o pomodoro", "parar o pomodoro", "parar o foco");
    }

    /// <summary>Limites do timer da ilha, em segundos (os mesmos de FocusService.TimerSet).</summary>
    internal const int ShortestTimer = 5, LongestTimer = 3 * 3600;

    /// <summary>Duração como se fala: "5 segundos", "1 minuto e 30 segundos", "2 horas".</summary>
    internal static string TimeText(int seconds)
    {
        static string Part(int n, string one) => n == 0 ? "" : $"{n} {one}{(n == 1 ? "" : "s")}";
        return string.Join(" e ", new[] { Part(seconds / 3600, "hora"), Part(seconds / 60 % 60, "minuto"), Part(seconds % 60, "segundo") }.Where(p => p.Length > 0));
    }

    void Questions()
    {
        Add(new(OrbVerb.Time), "que horas são", "que hora é");
        Add(new(OrbVerb.Date), "que dia é hoje", "qual a data de hoje");
        Add(new(OrbVerb.Weather), "como está o tempo", "como está o clima", "previsão do tempo");
        Add(new(OrbVerb.Battery), "quanto tem de bateria", "como está a bateria");
    }

    void Add(OrbCommand command, params string[] phrases)
    {
        foreach (var phrase in phrases)
            if (_phrases.TryAdd(Plain(phrase), command)) _said.Add(phrase);
    }

    /// <summary>O chamado sozinho: vai numa lista à parte, com peso maior no reconhecedor.</summary>
    public static IEnumerable<string> CallLines => Wakes.Concat(Calls);

    /// <summary>
    /// A lista para o reconhecedor: cada chamado com cada pedido logo atrás e os pedidos soltos (que só valem depois do
    /// chamado ou do atalho).
    /// </summary>
    public List<string> Lines()
    {
        var lines = new List<string>(Others);
        foreach (var wake in Wakes) lines.AddRange(_said.Select(s => wake + " " + s));
        lines.AddRange(_said);
        return lines;
    }

    /// <summary>
    /// O que a frase reconhecida pede. <c>Called</c> diz se veio com o chamado; só o chamado devolve
    /// <see cref="OrbVerb.Wake"/>. Fora da lista = null.
    /// </summary>
    public (bool Called, OrbCommand Command)? Resolve(string text)
    {
        string said = Plain(text);
        if (Calls.Any(c => Plain(c) == said)) return (true, new(OrbVerb.Wake));
        foreach (var wake in Wakes)
        {
            string call = Plain(wake);
            if (said == call) return (true, new(OrbVerb.Wake));
            if (said.StartsWith(call + " ", StringComparison.Ordinal))
                return _phrases.TryGetValue(said[(call.Length + 1)..], out var asked) ? (true, asked) : null;
        }
        return _phrases.TryGetValue(said, out var loose) ? (false, loose) : null;
    }

    /// <summary>
    /// Completa um pedido que continua o anterior ("mais", "menos", "vai diminuindo") com o que estava sendo ajustado.
    /// null = não havia nada para continuar. Pedido completo volta como veio.
    /// </summary>
    internal static OrbCommand? Continue(OrbCommand asked, OrbCommand? last) => asked.Verb switch
    {
        // Depois de "diminuir", "mais" é diminuir mais; depois de um valor exato, é aumentar.
        OrbVerb.Again when last != null => last with { To = null, By = Step(last.Verb, last.By < 0 ? -asked.By : asked.By) },
        OrbVerb.Nudge when last != null => last with { To = null, By = Step(last.Verb, asked.By) },
        OrbVerb.Glide when Enum.TryParse<OrbVerb>(asked.Arg, out var verb) => new(verb, By: asked.By * GlideStep, Screen: asked.Screen),
        OrbVerb.Glide when last != null => last with { To = null, By = asked.By * GlideStep },
        OrbVerb.Again or OrbVerb.Nudge or OrbVerb.Glide => null,
        _ => asked
    };

    /// <summary>Quanto o ajuste contínuo anda a cada passo.</summary>
    internal const int GlideStep = 4;

    /// <summary>Minúsculas, sem acento nem pontuação e com um espaço entre as palavras.</summary>
    internal static string Plain(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Nome dado pelo usuário em forma falável; null se não sobra nada que se diga.</summary>
    internal static string? Speakable(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name)
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        string said = sb.ToString().Trim();
        return said.Length is >= 2 and <= 40 && said.Any(char.IsLetter) ? said.ToLowerInvariant() : null;
    }

    static readonly string[] Units = { "zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze",
        "quatorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove" };
    static readonly string[] Tens = { "", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa" };

    /// <summary>Número por extenso, de 0 a 199.</summary>
    internal static string Words(int n) => n switch
    {
        < 0 or > 199 => n.ToString(CultureInfo.InvariantCulture),
        < 20 => Units[n],
        < 100 => n % 10 == 0 ? Tens[n / 10] : Tens[n / 10] + " e " + Units[n % 10],
        100 => "cem",
        _ => "cento e " + Words(n - 100)
    };
}
