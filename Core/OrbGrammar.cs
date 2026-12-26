using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TzOrbity;

public enum OrbVerb
{
    Wake, Cancel, Dismiss, Brightness, Contrast, Volume, Again, Nudge, Glide, Stop, Mute, Unmute, Play, Pause, Next, Previous, NowPlaying,
    Timer, TimerStop, PomodoroStart, PomodoroStop, DndOn, DndOff, Open, Close, Settings, Launch, Routine, App, Search, Browse, Message,
    Water, Time, Date, Weather, Battery, Yes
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
    /// <summary>Só valem depois do chamado, numa fala à parte: repeti-las com cada jeito de chamar encareceria a lista.</summary>
    readonly List<string> _loose = new();

    /// <summary>Frases sem o chamado, na forma em que são faladas.</summary>
    public IReadOnlyList<string> Commands => _said;

    /// <param name="modules">Ids das seções ligadas.</param>
    /// <param name="shortcuts">Nomes dos atalhos do usuário (Produtividade).</param>
    /// <param name="routines">Nomes das rotinas salvas.</param>
    /// <param name="apps">Nomes dos programas instalados, como aparecem no menu Iniciar.</param>
    /// <param name="people">Nomes dos contatos, como se diz (ver <see cref="WhatsApp.Spoken"/>).</param>
    /// <param name="names">Nomes comuns: quem ainda não tem contato guardado também precisa ser ouvido.</param>
    public OrbGrammar(IEnumerable<string> modules, IEnumerable<string> shortcuts, IEnumerable<string> routines, IEnumerable<string>? apps = null,
        IEnumerable<string>? people = null, IEnumerable<string>? names = null)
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
        // Terminou a conversa. "Obrigado" e "valeu" ficam de fora: são texto comum de mensagem ditada.
        Add(new(OrbVerb.Dismiss), "dispensar", "dispensado", "dispensa", "pode dispensar", "só isso", "é só isso", "era só isso", "só isso mesmo", "mais nada", "nada mais", "pode ir", "pode sair", "pode fechar");
        Add(new(OrbVerb.Yes), "sim", "isso mesmo", "foi isso");
        Messages();
        foreach (var id in modules)
            if (Sections.TryGetValue(id, out var titles))
                foreach (var name in titles)
                    Add(new(OrbVerb.Open, Arg: id), "abrir " + name, "abre " + name);
        foreach (var name in people ?? Array.Empty<string>()) Person(name, true);
        foreach (var name in names ?? Array.Empty<string>()) Person(name, false);
        // Do usuário por último: um nome dele não toma o lugar de uma frase da ilha.
        foreach (var name in routines)
            if (Speakable(name) is { } said) Add(new(OrbVerb.Routine, Arg: name), "rotina " + said, "iniciar rotina " + said);
        foreach (var name in shortcuts)
            if (Speakable(name) is { } said) Add(new(OrbVerb.Launch, Arg: name), "abrir " + said, "abre " + said, said);
        foreach (var name in apps ?? Array.Empty<string>())
            foreach (var said in AppNames(name)) Add(new(OrbVerb.App, Arg: name), "abrir " + said, "abre " + said, "abrir o " + said, "abre o " + said);
    }

    // ---------------- Mensagens ----------------

    static readonly string[] Senders = { "mandar", "manda", "mande", "enviar", "envia", "envie", "escrever", "escreve", "escreva" };

    /// <summary>Pedir uma mensagem sem dizer para quem: o Orb pergunta. Cada pessoa usa um verbo.</summary>
    void Messages()
    {
        var command = new OrbCommand(OrbVerb.Message);
        foreach (var send in Senders)
        {
            Add(command, send + " mensagem", send + " uma mensagem", send + " mensagem no whatsapp", send + " uma mensagem no whatsapp");
            Loose(command, send + " mensagem pelo whatsapp", send + " uma mensagem pelo whatsapp", send + " mensagem no zap", send + " uma mensagem no zap");
        }
        Add(command, "nova mensagem", "mensagem no whatsapp");
        Loose(command, "mensagem", "quero mandar uma mensagem", "quero enviar uma mensagem", "quero mandar mensagem", "quero enviar mensagem",
            "mandar um whatsapp", "mandar um zap", "mensagem no zap", "whatsapp");
    }

    /// <param name="known">Já é um contato: vale em mais jeitos de pedir, e "manda um oi" pode ir direto.</param>
    void Person(string name, bool known)
    {
        var command = new OrbCommand(OrbVerb.Message, Arg: name);
        if (!known)
        {
            // São centenas de nomes, e o Windows prepara a lista de novo a cada renovação: só os jeitos mais comuns.
            // Quem disser de outro jeito cai em "Para quem?".
            foreach (var to in new[] { "para ", "pra ", name[^1] is 'a' or 'ã' ? "para a " : "para o ", name[^1] is 'a' or 'ã' ? "à " : "pro " })
                Loose(command, "mandar mensagem " + to + name, "enviar mensagem " + to + name, "enviar uma mensagem " + to + name);
            Loose(command, "manda mensagem para " + name, "manda mensagem pra " + name, "enviar mensagem para " + name + " no whatsapp");
            return;
        }
        foreach (var to in new[] { "para ", "para a ", "para o ", "pra ", "pro " })
        {
            Add(command, "mandar mensagem " + to + name, "enviar mensagem " + to + name, "manda mensagem " + to + name);
            Add(command, "mensagem " + to + name);
            Loose(command, "envia mensagem " + to + name, "mandar uma mensagem " + to + name, "enviar uma mensagem " + to + name, "manda uma mensagem " + to + name);
        }
        foreach (var to in new[] { "para ", "pra " })
        {
            Loose(command, "enviar mensagem " + to + name + " no whatsapp", "mandar mensagem " + to + name + " no whatsapp");
            foreach (var (said, text) in new[] { ("um oi", "Oi"), ("bom dia", "Bom dia"), ("boa tarde", "Boa tarde"), ("boa noite", "Boa noite") })
                Loose(command with { Text = text }, $"manda {said} {to}{name}", $"mandar {said} {to}{name}", $"enviar {said} {to}{name}");
        }
    }

    OrbGrammar(IEnumerable<string> names)
    {
        Add(new(OrbVerb.Cancel), "cancelar", "deixa pra lá", "nada não", "esquece");
        Add(new(OrbVerb.Dismiss), "dispensar", "pode dispensar", "mais nada");
        foreach (var name in names)
            Loose(new(OrbVerb.Message, Arg: name), name, "para " + name, "para a " + name, "para o " + name, "pra " + name, "pro " + name);
    }

    /// <summary>
    /// A resposta a "Para quem?". Uma lista à parte, só enquanto a pergunta está no ar: soltos no meio dos pedidos, os
    /// nomes tomariam o lugar deles ("mais" e Thaís, "para" e Sara).
    /// </summary>
    internal static OrbGrammar Answers(IEnumerable<string> names) => new(names);

    /// <summary>
    /// Nomes e apelidos comuns no Brasil. O reconhecedor só ouve o que está na lista: sem eles, quem nunca mandou nada pela
    /// ilha não conseguia dizer nome nenhum.
    /// </summary>
    internal static readonly string[] Names = (
        "mãe pai amor vó vô tia tio " +
        "adriana adriano alan alessandra alessandro alex alexandre alice aline allan amanda ana anderson andré andréa andressa ângela antônio ariel arthur augusto " +
        "bárbara beatriz benício bernardo bia bianca breno bruna bruno caio camila carla carlos carol carolina caroline cauã cecília célia celso césar cíntia clara " +
        "cláudia cláudio cristiane cristiano cristina daiane daniel daniela danielle danilo davi débora denise diana diego diogo douglas edson eduarda eduardo elaine " +
        "eliane elias elisa emanuel emily enzo érica eric érico ester eva evandro fabiana fabiano fábio fabrício felipe fernanda fernando flávia flávio francisca francisco " +
        "gabi gabriel gabriela geovana gilberto giovana giovanni gisele glória guilherme gustavo heitor helena henrique hugo igor ingrid isaac isabel isabela isadora ivan " +
        "jaqueline jean jefferson jéssica joana joão joaquim jonas jonathan jorge josé josiane júlia juliana juliano júlio júnior karen karina kátia kauê kelly " +
        "laís lara larissa laura leandro leonardo letícia levi lívia lorena lorenzo luan luana lucas lúcia luciana luciano luísa luiz luiza marcela marcelo márcia márcio " +
        "marcos margarida maria mariana marina mário marta mateus matheus maurício mayara melissa michel michele miguel milena mirela mônica murilo natália nathan nicolas nicole " +
        "noah olívia otávio pablo paloma patrícia paula paulo pedro pietra priscila rafa rafael rafaela raquel raul rebeca regina renan renata renato ricardo rita roberta " +
        "roberto rodrigo rogério rosana rose ruan sabrina samuel sandra sara sebastião sérgio silvana sílvia simone sofia sônia stefany suelen tainá talita tamires tatiana " +
        "tatiane thaís thales thiago tomás valentina valéria vanessa vera vicente victor vinícius vitória viviane wagner wallace wellington wesley william yara yasmin yuri").Split(' ');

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
        Add(new(OrbVerb.Pause), "pausar", "pausar a música", "pausa a música", "parar a música", "para a música",
            "pausar vídeo", "pausar o vídeo", "pausa o vídeo", "parar o vídeo", "para o vídeo");
        Add(new(OrbVerb.Play), "tocar música", "tocar", "continuar a música", "continua a música", "dar play",
            "continuar vídeo", "continuar o vídeo", "continua o vídeo", "dar play no vídeo");
        Add(new(OrbVerb.Next), "próxima", "próxima música", "pular música", "pula essa música", "próximo vídeo", "pular vídeo", "pular o vídeo", "pula esse vídeo");
        Add(new(OrbVerb.Previous), "música anterior", "voltar música", "volta a música", "vídeo anterior");
        Add(new(OrbVerb.NowPlaying), "que música é essa", "o que está tocando", "qual é essa música", "que vídeo é esse", "qual é esse vídeo");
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

    void Loose(OrbCommand command, params string[] phrases)
    {
        foreach (var phrase in phrases)
            if (_phrases.TryAdd(Plain(phrase), command)) _loose.Add(phrase);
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
        lines.AddRange(_loose);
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
                return Find(said[(call.Length + 1)..]) is { } asked ? (true, asked) : null;
        }
        return Find(said) is { } loose ? (false, loose) : null;
    }

    /// <summary>"Pause o vídeo" é "pausar o vídeo": quem escreve, e quem transcreve, usa o verbo de outro jeito.</summary>
    static readonly Dictionary<string, string[]> Forms = new()
    {
        ["pause"] = ["pausar", "pausa"], ["pausa"] = ["pausar"], ["pare"] = ["parar", "para"], ["toque"] = ["tocar"], ["toca"] = ["tocar"],
        ["continue"] = ["continuar", "continua"], ["pule"] = ["pular", "pula"], ["pula"] = ["pular"], ["volte"] = ["voltar", "volta"],
        ["abra"] = ["abrir", "abre"], ["feche"] = ["fechar", "fecha"], ["recolha"] = ["recolher"], ["ligue"] = ["ligar", "liga"], ["desligue"] = ["desligar", "desliga"],
        ["ative"] = ["ativar"], ["desative"] = ["desativar"], ["inicie"] = ["iniciar"], ["inicia"] = ["iniciar"], ["comece"] = ["comecar"], ["cancele"] = ["cancelar"], ["cancela"] = ["cancelar"],
        ["silencie"] = ["silenciar"], ["silencia"] = ["silenciar"], ["tire"] = ["tirar"], ["abaixe"] = ["abaixar"], ["suba"] = ["subir"]
    };

    OrbCommand? Find(string said)
    {
        if (_phrases.TryGetValue(said, out var exact)) return exact;
        int cut = said.IndexOf(' ');
        if (Forms.TryGetValue(cut < 0 ? said : said[..cut], out var others))
            foreach (var other in others)
                if (_phrases.TryGetValue(cut < 0 ? other : other + said[cut..], out var same)) return same;
        return null;
    }

    // ---------------- Vários pedidos numa frase ----------------

    /// <summary>O que liga um pedido ao outro, ou só é educação.</summary>
    static readonly HashSet<string> Glue = new() { "e", "depois", "tambem", "entao", "ai", "em seguida", "por favor" };
    /// <summary>Completos sozinhos. "Mais", "para" ou uma mensagem no meio de uma frase podem ser parte dela.</summary>
    static bool Joins(OrbCommand c) => c.Verb is not (OrbVerb.Wake or OrbVerb.Cancel or OrbVerb.Dismiss or OrbVerb.Stop or OrbVerb.Again or OrbVerb.Nudge or OrbVerb.Glide or OrbVerb.Message or OrbVerb.Yes);

    /// <summary>
    /// "Pause o vídeo e abra o Spotify": cada pedido, na ordem. null = algum pedaço não está na lista; aí nenhum vale, para
    /// não fazer só uma parte sem avisar.
    /// </summary>
    public IReadOnlyList<OrbCommand>? ResolveAll(string text)
    {
        var (words, starts) = Split(text);
        string all = string.Join(' ', words);
        int from = 0;
        foreach (var call in Wakes.Concat(Calls).Select(Plain))
            if (all.StartsWith(call + " ", StringComparison.Ordinal)) { from = call.Split(' ').Length; break; }
        return Walk(words, starts, from);
    }

    /// <summary>A frase termina com um pedido da lista ("mande um oi para a Ana e abra o Spotify")?</summary>
    public bool Trails(string text)
    {
        var (words, starts) = Split(text);
        for (int i = 1; i < words.Count; i++)
            if ((starts[i] || Skip(words, i) > i) && Walk(words, starts, i) != null) return true;
        return false;
    }

    /// <summary>As palavras, e quais vêm logo depois de uma pontuação.</summary>
    static (List<string> Words, List<bool> Starts) Split(string text)
    {
        var (words, starts) = (new List<string>(), new List<bool>());
        foreach (var part in Regex.Split(text, @"[,;.!?\n]+"))
        {
            var said = Plain(part).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < said.Length; i++) { words.Add(said[i]); starts.Add(i == 0); }
        }
        return (words, starts);
    }

    static int Skip(List<string> words, int at)
    {
        while (at < words.Count)
            if (Glue.Contains(words[at])) at++;
            else if (at + 1 < words.Count && Glue.Contains(words[at] + " " + words[at + 1])) at += 2;
            else break;
        return at;
    }

    /// <summary>A frase mais comprida primeiro: "timer de um minuto e meio" não é "timer de um minuto" e mais alguma coisa.</summary>
    List<OrbCommand>? Walk(List<string> words, List<bool> starts, int at)
    {
        at = Skip(words, at);
        int end = at + 1;
        while (end < words.Count && !starts[end]) end++;
        for (; end > at && at < words.Count; end--)
        {
            int next = Skip(words, end);
            if (next == end && end < words.Count && !starts[end]) continue;
            if (Find(string.Join(' ', words.GetRange(at, end - at))) is not { } first || !Joins(first)) continue;
            if (next >= words.Count) return new() { first };
            if (Walk(words, starts, next) is { } rest) { rest.Insert(0, first); return rest; }
        }
        return null;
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

    /// <summary>
    /// O nome como soa: Tiago e Thiago, Luís e Luiz, Mateus e Matheus dão o mesmo. Só para comparar; juntar nomes a mais aqui faz o
    /// Orb perguntar, nunca errar de pessoa.
    /// </summary>
    internal static string Sound(string name)
    {
        string s = Plain(name);
        foreach (var (from, to) in Sounds) s = System.Text.RegularExpressions.Regex.Replace(s, from, to);
        return s;
    }

    static readonly (string From, string To)[] Sounds =
    {
        ("chr", "cr"), ("ph", "f"), ("(?<![cln])h", ""), ("ck", "k"), ("ct(?=[aeiou])", "t"), ("qu(?=[ei])", "k"), (@"c(?=[aourl]|\b)", "k"),
        ("y", "i"), ("w", "v"), ("g(?=[ei])", "j"), ("z", "s"), (@"m\b", "n"), (@"([a-z])\1+", "$1")
    };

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
