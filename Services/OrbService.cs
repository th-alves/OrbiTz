using Windows.Media.SpeechRecognition;

namespace TzOrbity;

/// <summary>Um pedido e a resposta, na conversa da ilha. Só na memória.</summary>
public sealed class OrbTurn(string you)
{
    /// <summary>O que a pessoa escreveu ou disse; vazio quando o Orb falou primeiro.</summary>
    public string You { get; } = you;
    public string Title { get; internal set; } = "";
    public string Text { get; internal set; } = "";
    /// <summary>Uma mensagem saiu mesmo.</summary>
    public bool Sent { get; internal set; }
    internal long At = Environment.TickCount64;
    /// <summary>O que a IA respondeu a esta fala; null quando ela não passou pela IA.</summary>
    internal string? Answer;
    /// <summary>Qual IA respondeu (<see cref="OrbAi.Slot"/>): o histórico não passa de uma para outra.</summary>
    internal string? From;
    /// <summary>O texto na tela foi escrito por uma IA: a conversa oferece avisar sobre ele.</summary>
    public bool Generated { get; internal set; }
}

/// <summary>O que o Orb está fazendo, para o rosto e a aura da ilha.</summary>
public enum OrbMood { None, Waking, Waiting, Hearing, Thinking, Working, Answering }

/// <summary>Uma mensagem a que falta algo: o nome, o texto, escolher entre os <paramref name="Options"/> ou o sim da pessoa.</summary>
/// <param name="FromAi">O texto foi escrito por uma IA, e a pessoa ainda não o viu inteiro.</param>
/// <param name="Ask">Começou numa fala sem o chamado: no fim, só sai se a pessoa confirmar.</param>
/// <param name="Confirm">Está completa, mas só sai com um clique ou um "envia".</param>
public sealed record OrbPending(string Who, string Text, IReadOnlyList<string> Options, bool Formal = false, bool FromAi = false, bool Ask = false, bool Confirm = false);

/// <summary>
/// "E aí, Orb": ouve uma lista fechada de frases (<see cref="OrbGrammar"/>) com o reconhecimento de fala do Windows,
/// no próprio PC. Ouve de dois jeitos: por um instante, quando o usuário aperta o atalho ou o microfone, ou sempre,
/// se ele ligar (<see cref="AppSettings.OrbAlways"/>); nesse caso só reage ao chamado.
/// <para>Com uma IA ligada (<see cref="OrbAi"/>), o que a lista não entende depois do chamado (ou de uma resposta) vai para ela: uma fala
/// por chamado, nunca a conversa em volta.</para>
/// </summary>
public sealed class OrbService
{
    sealed class Recognition(SpeechRecognizer recognizer, CancellationToken token)
    {
        public SpeechRecognizer Recognizer { get; } = recognizer;
        public CancellationToken Token { get; } = token;
        public SpeechContinuousRecognitionSession? Session;
        /// <summary>Desliga os avisos da sessão. Sem isso o Windows segura o aviso, que segura a sessão: 8 MB presos a cada troca.</summary>
        public Action? Detach;
    }

    /// <summary>
    /// Quanto o Orb espera a pessoa começar a falar depois do chamado. Sem pressa: quem pensa no que vai pedir não é
    /// cortado. Depois que ela começa, quem encerra é o silêncio (<see cref="SpeechGate"/>). O harness encurta.
    /// </summary>
    internal static TimeSpan FirstWait = TimeSpan.FromSeconds(30);
    /// <summary>E quanto fica atendendo quando não há resposta para ler.</summary>
    static readonly TimeSpan NextWait = TimeSpan.FromSeconds(7);
    /// <summary>
    /// A escuta breve: depois de uma resposta, para emendar outro pedido, ou depois de um chamado incerto. Fecha calada se
    /// ninguém falar, e grava no máximo isto (ms): uma TV ligada não pode render um minuto de gravação.
    /// </summary>
    internal static TimeSpan BriefWait = TimeSpan.FromSeconds(8);
    const int BriefLongest = 20_000;
    /// <summary>Tetos do que tem fim próprio (IA, ajuste contínuo): atender nunca fica sem prazo.</summary>
    static readonly TimeSpan AskLimit = TimeSpan.FromSeconds(45), GlideLimit = TimeSpan.FromSeconds(20);
    /// <summary>
    /// Prazo do Windows para preparar as frases e abrir o microfone: sem ele, uma chamada que nunca volta travava a escuta.
    /// Folgado de propósito: são 0,4 s, mas já levou 9 s com outro programa usando a fala do Windows.
    /// </summary>
    static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(25), LoadLimit = TimeSpan.FromSeconds(60);
    /// <summary>A escuta caiu: tenta logo, e vai espaçando.</summary>
    static readonly int[] RetrySeconds = { 1, 3, 10, 30 };

    readonly CaptureRequests _requests = new();
    readonly DispatcherTimer _awakeT = new(), _retryT = new(), _watchT = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly DispatcherTimer _glideT = new() { Interval = TimeSpan.FromMilliseconds(400) };
    /// <summary>O último ajuste de nível (é dele que "mais" fala) e o que está andando sozinho agora.</summary>
    OrbCommand? _last, _glide;
    volatile Recognition? _recognition;
    OrbGrammar? _grammar;
    string _grammarOf = "";
    bool _attached, _asleep;
    /// <summary>Apertaram para falar e o microfone ainda não abriu: o prazo do pedido começa quando abrir.</summary>
    bool _opening;
    int _tries, _unsure;

    public bool Listening { get; private set; }
    public bool Requested => _requests.Wanted;
    /// <summary>Atendendo: aceita um pedido sem o chamado na frente.</summary>
    public bool Awake { get; private set; }
    /// <summary>O Windows ainda está carregando o reconhecimento de voz (na primeira vez são uns 10 s).</summary>
    public bool Preparing { get; private set; }
    /// <summary>O Windows está baixando o pacote de fala pedido em <see cref="InstallLanguageAsync"/>.</summary>
    public bool Installing { get; private set; }
    /// <summary>A última frase entendida e a resposta dada a ela.</summary>
    public string Heard
    {
        get => _heard;
        private set
        {
            _heard = value;
            if (value.Length == 0) return;
            // A mesma fala passa por aqui de novo quando a IA só ouviu melhor uma frase da lista.
            if (_turns.Count > 0 && _turns[^1] is { Title.Length: 0 } or { Title: "Pensando" }) _turns.RemoveAt(_turns.Count - 1);
            AddTurn(value);
        }
    }
    string _heard = "";
    public (string Title, string Text) Reply { get; private set; } = ("", "");
    public string? Error { get; private set; }
    public SpeechFix Fix { get; private set; }
    public event Action? Changed;
    /// <summary>Quem executa o pedido. O harness troca por um que só responde.</summary>
    internal Func<OrbCommand, Task<(string Title, string Text)>> Execute = OrbActions.RunAsync;
    /// <summary>A IA; o runner troca por uma que responde de mentira.</summary>
    internal Func<OrbAi> Ai = () => Svc.OrbAi;
    /// <summary>Reconhece o chamado na voz do usuário, depois da lição.</summary>
    internal readonly CallEar Ear = new();
    /// <summary>Uma fala está com a IA.</summary>
    public bool Thinking => _ask != null;
    public OrbService()
    {
        _earT.Tick += (_, _) => EarTick();
        // A pergunta venceu: a tela larga o "O que escrever para…" e os nomes.
        _pendingT.Tick += (_, _) => { Pending = null; Changed?.Invoke(); };
        _awakeT.Tick += (_, _) => Turn();
        Ear.Called = OnCalled;
        Ear.Stepped = OnLesson;
        _retryT.Tick += (_, _) => { _retryT.Stop(); Sync(); };
        _watchT.Tick += (_, _) => Watch();
        _glideT.Tick += async (_, _) => { _glideT.Stop(); await GlideAsync(); };
    }

    /// <summary>Harness (--orb-error): a página com o aviso, sem tocar no microfone.</summary>
    internal void Fixture((string Message, SpeechFix Fix) problem) { (Error, Fix) = problem; Changed?.Invoke(); }
    /// <summary>Harness (--demo): um pedido atendido de mentira, sem microfone.</summary>
    internal void Fixture(string heard, string title, string text, bool sent = false, bool generated = false)
    {
        Heard = heard; Reply = (title, text);
        if (heard.Length > 0) (_turns[^1].Title, _turns[^1].Text, _turns[^1].Sent, _turns[^1].Generated) = (title, text, sent, generated);
        Listening = Awake = true; _ = _requests.Request(true);
    }
    /// <summary>Harness (--orb-topic): a página sem conversa.</summary>
    internal void FixtureTopics() => _turns.Clear();
    /// <summary>Harness: a pergunta de quem é, com nomes de mentira.</summary>
    internal void Fixture(OrbPending pending) => Pending = pending;
    /// <summary>Harness (--orb-error preparando).</summary>
    internal void FixturePreparing() { Heard = ""; Reply = ("", ""); Listening = false; Preparing = Awake = true; _ = _requests.Request(true); }

    // ---------------- A conversa (thread da ilha) ----------------

    const int MaxTurns = 20;
    readonly List<OrbTurn> _turns = new();
    public IReadOnlyList<OrbTurn> Turns => _turns;
    /// <summary>O que falta para mandar uma mensagem; a próxima frase responde.</summary>
    public OrbPending? Pending
    {
        // O prazo é conferido na leitura também: o relógio da interface pode atrasar (PC suspenso).
        get => _pending != null && Environment.TickCount64 - _askedAt < PendingLife.TotalMilliseconds ? _pending : null;
        private set
        {
            _pending = value;
            _askedAt = Environment.TickCount64;
            _pendingT.Stop();
            if (value == null) return;
            _pendingT.Interval = PendingLife;
            _pendingT.Start();
        }
    }
    OrbPending? _pending;
    long _askedAt;
    readonly DispatcherTimer _pendingT = new();
    /// <summary>
    /// Quanto uma pergunta espera a resposta: esquecida, uma frase dita horas depois seria mandada como mensagem. O runner encurta.
    /// </summary>
    internal static TimeSpan PendingLife = TimeSpan.FromMinutes(2);
    CancellationTokenSource? _send;
    /// <summary>Uma mensagem está a caminho do WhatsApp, e ainda dá para tentar cancelar.</summary>
    public bool Sending => _send is { IsCancellationRequested: false };
    public bool Busy => Thinking || _send != null;
    /// <summary>
    /// Quanto uma mensagem pedida por voz espera antes de sair: o nome ou o texto podem ter sido mal ouvidos. O runner zera.
    /// </summary>
    internal static TimeSpan Grace = TimeSpan.FromSeconds(5);
    /// <summary>O WhatsApp encerrado pode levar quase um minuto para abrir.</summary>
    static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(100);

    /// <summary>
    /// O que já foi dito à IA há pouco, para ela entender a continuação. Só o que passou por ela, e das ações apenas que
    /// foram feitas: nomes do WhatsApp e respostas da ilha não vão. E só à mesma IA que respondeu.
    /// </summary>
    List<(string, string)> Recent(string? to) => _turns.Where(t => t.Answer != null && t.From == to && t.You.Length > 0 && Environment.TickCount64 - t.At < 3 * 60_000)
        .TakeLast(3).Select(t => (t.You, t.Answer!)).ToList();

    static string? AiNow() => OrbAi.Provider is { } p ? OrbAi.Slot(p) : null;

    OrbTurn AddTurn(string you)
    {
        var turn = new OrbTurn(you);
        _turns.Add(turn);
        if (_turns.Count > MaxTurns) _turns.RemoveAt(0);
        return turn;
    }

    /// <summary>Apaga a conversa e o que estava pela metade.</summary>
    public void NewChat()
    {
        if (Busy) Cancel();
        _turns.Clear();
        Pending = null;
        if (!Awake) { Heard = ""; Reply = ("", ""); }
        Changed?.Invoke();
    }

    /// <summary>A conversa de antes não volta à tela depois de um tempo parada.</summary>
    public void Expire()
    {
        if (!Busy && _turns.Count > 0 && Environment.TickCount64 - _turns[^1].At > 10 * 60_000) { _turns.Clear(); Pending = null; }
    }

    /// <summary>Desiste do que está em andamento. Uma mensagem que já saiu não volta.</summary>
    public void Cancel()
    {
        bool asking = Thinking;
        Abort();
        Pending = null;
        if (asking && _send == null) Say("Cancelado", "");
        else Changed?.Invoke();
    }

    /// <summary>Um pedido escrito na ilha. Não abre o microfone.</summary>
    public async Task WriteAsync(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || Busy) return;
        if (Awake || Teaching) Rest();
        StopGlide();
        Disarm();
        Unanswer();
        Heard = text;
        try
        {
            if (await FollowAsync(text, true)) return;
            if (ReadMessage(text, Ai().Ready) is { } message) { await MessageAsync(message, true); return; }
            if ((_grammar ??= Build()).Resolve(text) is { } hit) { await DoAsync(hit.Command); return; }
            if (_grammar.ResolveAll(text) is { } all) { await AllAsync(all, true); return; }
            if (Ai().Ready) { await AskAsync(text, null); return; }
            Say("Ainda não entendo isso", "Com uma IA ligada na página \"E aí, Orb\" das Configurações, você pede do seu jeito. Há opções grátis.");
        }
        catch (OperationCanceledException) { }      // desistiu enquanto a IA escrevia: o aviso já foi dado
        catch (Exception e) { Log.Write(e); Say("Não consegui fazer isso", ""); }
    }

    /// <summary>Uma frase da lista, escrita.</summary>
    async Task DoAsync(OrbCommand asked)
    {
        if (asked.Verb is OrbVerb.Wake) { Say("Orb", "Oi! O que você quer fazer?"); return; }
        if (asked.Verb is OrbVerb.Cancel or OrbVerb.Dismiss or OrbVerb.Stop or OrbVerb.Yes) { Say("Orb", "Tudo bem."); return; }
        if (OrbGrammar.Continue(asked, _last) is not { } command) { Say("Ajustar o quê?", "Escreva, por exemplo, \"diminuir o brilho\"."); return; }
        // Quem escreve não vai dizer "para": o ajuste contínuo vira um passo só.
        if (asked.Verb == OrbVerb.Glide) command = command with { By = Math.Sign(command.By) * 20 };
        if (command.Verb is OrbVerb.Brightness or OrbVerb.Contrast or OrbVerb.Volume) _last = command;
        if (command.Verb == OrbVerb.Message) { await MessageAsync(command, true); return; }
        var (title, text) = await DoAsync(() => Execute(command));
        Say(title, text);
    }

    /// <summary>
    /// A mensagem pedida, sem IA. Se depois dela vem outro pedido ("… dizendo oi e abra o Spotify") e há uma IA, é ela quem
    /// separa: senão ele iria escrito na mensagem.
    /// </summary>
    OrbCommand? ReadMessage(string text, bool ai) =>
        WhatsApp.Read(text, ai) is { } message && !(ai && (_grammar ??= Build()).Trails(text)) ? message : null;

    /// <summary>Vários pedidos da lista numa frase só, na ordem.</summary>
    async Task AllAsync(IReadOnlyList<OrbCommand> asked, bool typed)
    {
        var replies = new List<(string, string)>();
        foreach (var command in asked)
        {
            if (!typed && !Awake) return;       // desistiu no meio
            if (command.Verb is OrbVerb.Brightness or OrbVerb.Contrast or OrbVerb.Volume) _last = command;
            replies.Add(await PartAsync(command));
        }
        var (title, text) = Joined(replies);
        Say(title, text);
    }

    /// <summary>Um pedido entre vários: se falhar, os outros seguem.</summary>
    async Task<(string Title, string Text)> PartAsync(OrbCommand command)
    {
        try { return await DoAsync(() => Execute(command)); }
        catch (Exception e) { Log.Write(e); return ("Não consegui fazer uma parte", ""); }
    }

    /// <summary>Uma resposta só para vários pedidos: os títulos, e a explicação apenas do que não deu certo.</summary>
    internal static (string Title, string Text) Joined(IReadOnlyList<(string Title, string Text)> replies, string more = "")
    {
        var texts = replies.Where(r => replies.Count == 1 || r.Title.StartsWith("Não ", StringComparison.Ordinal)).Select(r => r.Text).Append(more);
        return (string.Join(" · ", replies.Select(r => r.Title).Where(t => t.Length > 0).Distinct()), string.Join(" ", texts.Where(t => t.Length > 0)));
    }

    bool _doing;
    /// <summary>Executa sem que a ilha pense que o Orb já terminou.</summary>
    async Task<(string Title, string Text)> DoAsync(Func<Task<(string, string)>> what)
    {
        _doing = true;
        try { return await what(); }
        finally { _doing = false; }
    }

    /// <summary>A frase responde ao que faltava numa mensagem? Então a completa.</summary>
    async Task<bool> FollowAsync(string text, bool typed)
    {
        if (Pending is not { } p) return false;
        Pending = null;
        if (p.Confirm)
        {
            if (!Agrees(text)) return false;
            await MessageAsync(new(OrbVerb.Message, Arg: p.Who, Text: p.Text, Formal: p.Formal), typed, sure: true);
            return true;
        }
        bool known = (_grammar ??= Build()).Resolve(text) is { } hit && (hit.Command.Verb is OrbVerb.Cancel or OrbVerb.Dismiss || p.Text.Length > 0 || p.Who.Length == 0);
        if (known || WhatsApp.Read(text, false) != null) return false;       // desistiu ou pediu outra coisa
        if (p.Options.Count > 0 && Option(p.Options, text, typed) is >= 0 and var i) await MessageAsync(new(OrbVerb.Message, Arg: p.Who, Text: p.Text, Formal: p.Formal), typed, p.Options[i], p.FromAi, p.Ask && !typed);
        else if (p.Who.Length == 0 || p.Options.Count > 0) await MessageAsync(new(OrbVerb.Message, Arg: text, Text: p.Text, Formal: p.Formal), typed, null, p.FromAi, p.Ask && !typed);
        else
        {
            var written = await ComposeAsync(p, text);
            await MessageAsync(written, typed, null, written.Text != text, p.Ask && !typed);
        }
        return true;
    }

    /// <summary>Qual dos nomes na tela foi respondido. Escrito, vale a grafia; falado, só se um único soa assim.</summary>
    internal static int Option(IReadOnlyList<string> rows, string text, bool typed) =>
        typed ? WhatsAppSearch.Choose(rows, text) : WhatsAppSearch.Decide(new[] { rows }, WhatsApp.Clean(text)).One is { } one ? rows.ToList().IndexOf(one) : -1;

    static bool Agrees(string text) => OrbGrammar.Plain(text) is "sim" or "envia" or "envie" or "enviar" or "pode enviar" or "pode mandar" or "manda" or "mande" or "mandar"
        or "pode" or "confirma" or "confirmo" or "confirmar" or "ok" or "isso";

    /// <summary>O clique em "Enviar" na mensagem que esperava o sim da pessoa.</summary>
    public async Task ConfirmAsync()
    {
        if (Busy || Pending is not { Confirm: true } p) return;
        Pending = null;
        Unanswer();
        Heard = "Enviar";
        await MessageAsync(new(OrbVerb.Message, Arg: p.Who, Text: p.Text, Formal: p.Formal), true, sure: true);
    }

    public void Refuse()
    {
        if (Pending is not { Confirm: true }) return;
        Pending = null;
        Unanswer();
        Say("Envio cancelado", "Nada foi enviado.");
    }

    /// <summary>
    /// O texto ditado para uma mensagem que já tem dono. Repetido como foi dito; se é uma lista ou um texto formal, e há uma
    /// IA, ela escreve. O nome da pessoa não vai para ela, e sem resposta vale o que foi dito.
    /// </summary>
    async Task<OrbCommand> ComposeAsync(OrbPending p, string said)
    {
        var plain = new OrbCommand(OrbVerb.Message, Arg: p.Who, Text: said, Formal: p.Formal || OrbText.WantsFormal(said));
        if (!Ai().Ready || !p.Formal && !OrbText.Shaped(said)) return plain;
        using var ask = _ask = new CancellationTokenSource(AskLimit);
        Say("Pensando", "");
        try
        {
            string about = p.Formal && !OrbText.WantsFormal(said) ? "uma mensagem formal: " + said : said;
            var answer = await Ai().AskAsync(OrbBrain.Compose(about), null, new Dictionary<string, string>(), ask.Token, true, one: true);
            ask.Token.ThrowIfCancellationRequested();
            return answer.Commands.FirstOrDefault(c => c.Verb == OrbVerb.Message && c.Text.Length > 0) is { } done
                ? plain with { Text = OrbText.Own(done.Text), Formal = plain.Formal || done.Formal } : plain;
        }
        catch (OrbAiException) { return plain; }
        catch (OperationCanceledException) when (_ask == ask) { return plain; }      // demorou demais; desistir passa adiante
        finally { if (_ask == ask) _ask = null; }
    }

    /// <summary>Um clique num dos nomes que apareceram.</summary>
    public async Task ChooseAsync(string row)
    {
        if (Busy || Pending is not { Options.Count: > 0 } p || !p.Options.Contains(row)) return;
        Pending = null;
        Unanswer();
        Heard = WhatsApp.Short(row, 40);
        await MessageAsync(new(OrbVerb.Message, Arg: p.Who, Text: p.Text, Formal: p.Formal), true, row);
    }

    /// <summary>Manda a mensagem, ou pergunta o que falta. Avisa sozinha cada passo; devolve a última resposta.</summary>
    /// <param name="ai">Quem escolheu mandar, ou escreveu o texto, foi uma IA. Um texto colado no pedido pode tê-la convencido.</param>
    /// <param name="ask">Dita sem o chamado (a TV, um áudio tocando perto): só sai se a pessoa confirmar.</param>
    /// <param name="sure">A pessoa já viu a mensagem inteira e confirmou.</param>
    async Task<(string Title, string Text)> MessageAsync(OrbCommand c, bool typed, string? exact = null, bool ai = false, bool ask = false, bool sure = false)
    {
        (string, string) Tell(string title, string said) { Say(title, said); return (title, said); }
        c = c with { Arg = Outside.Line(c.Arg), Text = Outside.Body(c.Text, 4000) };
        string who = WhatsApp.Clean(c.Arg), text = OrbText.Listed(c.Text, OrbText.WantsList(Heard + " " + c.Text));
        // As frases da lista são minúsculas; o nome aparece na tela e fica guardado.
        if (!typed && who == who.ToLowerInvariant()) who = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(who);
        bool formal = c.Formal || OrbText.WantsFormal(Heard);
        if (!formal) text = OrbText.Style(text);
        if (_send != null) return Tell("Ainda estou enviando a anterior", "Tente de novo em instantes.");
        if (who.Length == 0 || text.Length == 0)
        {
            Pending = new(who, text, Array.Empty<string>(), formal, ai || ask, ask);
            var asked = who.Length == 0 ? Tell("Para quem?", (ai || ask) && text.Length > 0 ? $"\"{Seen(text)}\"" : "O nome como está no seu WhatsApp.")
                : Tell($"O que escrever para {who}?", typed || Ai() is { Ready: true, Hears: true } ? "" : "Escreva na ilha e aperte Enter. Para ditar o texto, ligue uma IA grátis nas Configurações.");
            if (!typed && !ask) Listen();        // de quem falou sem o chamado, a próxima frase também seria da TV
            return asked;
        }
        // Um pedido comprido costuma ser um texto colado, e ordens dentro dele podem ter virado esta mensagem.
        if (!sure && (ask || ai && typed && (Heard.Length > Glance || Heard.Contains('\n') || text.Length > Glance)))
        {
            Pending = new(who, text, Array.Empty<string>(), formal, Confirm: true);
            var asked = Tell($"Enviar para {who}?", text);
            if (!typed) IslandWindow.Instance?.OpenPage("orb");      // o texto inteiro e os botões estão lá
            return asked;
        }
        using var send = _send = new CancellationTokenSource();
        var turn = _turns.Count > 0 ? _turns[^1] : AddTurn("");
        (string Title, string Text) reply;
        try
        {
            if (!sure && (!typed || ai) && Grace > TimeSpan.Zero)
            {
                if (!typed) Wait(SendLimit);
                string quote = $"\"{Seen(text)}\"{(text.Contains('\n') ? "\n" : " ")}{(typed ? "Toque no X para desistir." : "Diga \"cancelar\" para desistir.")}";
                int left = (int)Math.Ceiling(Grace.TotalSeconds);
                Say($"Enviando para {who} em {left} s", quote);
                for (var rest = Grace; rest > TimeSpan.Zero; rest -= TimeSpan.FromSeconds(1))
                {
                    if (rest < Grace) { Reply = ($"Enviando para {who} em {--left} s", quote); Changed?.Invoke(); }
                    await Task.Delay(rest < TimeSpan.FromSeconds(1) ? rest : TimeSpan.FromSeconds(1), send.Token);
                }
            }
            Say("Enviando para " + who, WhatsApp.Running() ? $"\"{WhatsApp.Short(text, 120)}\"" : "O WhatsApp está fechado. Vou abrir primeiro, pode levar um minuto.");
            var (found, title, said) = await WhatsApp.SendAsync(who, text, exact, send.Token);
            if (found.Pick == WhatsAppPick.Several && !send.IsCancellationRequested) Pending = new(who, text, found.Rows.Distinct().Take(8).ToList(), formal);
            turn.Sent |= found.Pick == WhatsAppPick.Sent;
            reply = (title, said);
        }
        catch (OperationCanceledException) { reply = ("Envio cancelado", "Nada foi enviado."); }
        finally { _send = null; }
        if (Awake) Wait(NextWait);
        Say(reply.Title, reply.Text);
        if (!typed && Pending != null)
        {
            IslandWindow.Instance?.OpenPage("orb");       // os nomes para escolher estão lá
            if (!Thinking) HearChoice();                  // com a IA no meio de vários pedidos, só depois deles
        }
        return reply;
    }

    const int Glance = 160;
    /// <summary>O começo da mensagem e, se não coube, quanto ela tem: o resto não pode passar despercebido.</summary>
    static string Seen(string text) => text.Length <= Glance ? text : $"{WhatsApp.Short(text, Glance)} ({text.Length} letras)";

    /// <summary>O runner: uma mensagem pedida por voz, sem microfone.</summary>
    internal Task SpokenMessageAsync(OrbCommand c) { Heard = "mensagem"; return MessageAsync(c, false); }

    /// <summary>O Orb perguntou algo por voz: a próxima fala é a resposta. Sem quem transcreva, a pessoa escreve na ilha.</summary>
    void Listen()
    {
        if (Awake && Ai() is { Ready: true, Hears: true }) { OpenEar(); Changed?.Invoke(); return; }
        IslandWindow.Instance?.OpenOrb();
        if (!Awake || Ai().Ready) return;
        // Um nome dá para ouvir. O texto não: o microfone sai de cena para um ruído não apagar o que está sendo escrito.
        if (Pending is { Who.Length: 0 }) { _unsure = 0; OpenEar(); Sync(); Changed?.Invoke(); }
        else Rest();
    }

    /// <summary>
    /// "Qual Maria?" dito por voz: ouve a resposta direta, como nas outras perguntas. A escuta breve de depois não vale
    /// como resposta.
    /// </summary>
    void HearChoice()
    {
        if (!Awake || Pending is not { Options.Count: > 0 } || Ai() is not { Ready: true, Hears: true }) return;
        OpenEar();
        Changed?.Invoke();
    }

    // ---------------- Quando ouvir (thread da ilha) ----------------

    /// <summary>Passa a seguir os ajustes e deixa a voz do Windows carregada, sem ouvir: o primeiro pedido não espera 10 s.</summary>
    public void Start()
    {
        if (_attached) return;
        _attached = true;
        Settings.ChangedKind += OnSettings;
        Svc.Contacts.Changed += Sync;
        if (Settings.Current.IsOn("orb")) { _ = PrepareAsync(); _ = LoadAppsAsync(); }
        Sync();
    }

    /// <summary>Os nomes dos programas entram na lista de frases quando o Windows os devolve.</summary>
    async Task LoadAppsAsync()
    {
        try
        {
            await AppCatalog.LoadAsync().ConfigureAwait(false);
            CaptureRequests.Notify(() => { if (_attached) Sync(); });
        }
        catch (Exception e) { Log.Write(e); }
    }

    void OnSettings(SettingsChange kind) => Sync();

    /// <summary>PC bloqueado ou suspenso: ninguém está na frente da ilha para pedir nada.</summary>
    public void Sleep(bool asleep)
    {
        _asleep = asleep;
        bool asked = asleep && Pending != null;
        if (asleep) { Drop(); Pending = null; }
        Sync();
        if (asked) Changed?.Invoke();
    }

    /// <summary>Larga o que estava fazendo, sem mexer no microfone.</summary>
    void Drop()
    {
        StopGlide();
        Abort();
        _awakeT.Stop();
        CloseEar();
        Awake = _opening = _leaving = false;
        _unsure = 0;
        _guess = null;
        if (Teaching) { Teaching = false; Ear.EndLesson(); _awakeT.Stop(); _teachT.Stop(); }
    }

    // ---------------- A voz do usuário (thread da ilha) ----------------

    /// <summary>A lição está em andamento: a ilha pede o chamado algumas vezes.</summary>
    public bool Teaching { get; private set; }
    /// <summary>Já aprendeu a voz de quem usa.</summary>
    public bool Knows => Ear.Knows;
    readonly DispatcherTimer _teachT = new() { Interval = TimeSpan.FromMilliseconds(50) };
    static readonly TimeSpan LessonWait = TimeSpan.FromSeconds(20);

    /// <summary>Começa a lição, ou desiste dela.</summary>
    public void Teach()
    {
        if (!Settings.Current.IsOn("orb") || _requests.Closed) return;
        if (Teaching) { StopTeaching("", ""); return; }
        Drop();
        Unanswer();
        Pending = null;
        Heard = "";
        Teaching = true;
        Ear.Teach();
        if (!_teachTicks) { _teachTicks = true; _teachT.Tick += (_, _) => TeachTick(); }
        _teachT.Start();
        Sync();
        Ask("");
    }
    bool _teachTicks, _teachSpoke;

    void TeachTick()
    {
        Voice = Ear.Loud;
        bool spoke = Ear.Progress.Speaking;
        if (spoke == _teachSpoke) return;
        _teachSpoke = spoke;
        if (spoke) Wait(LessonWait);
        Changed?.Invoke();
    }

    /// <summary>O que dizer agora. <paramref name="why"/>: por que a última não valeu.</summary>
    void Ask(string why)
    {
        var (kept, told, _) = Ear.Progress;
        Reply = kept < CallLesson.Calls
            ? ("Diga \"E aí, Orb\"", why.Length > 0 ? why : $"{kept + 1} de {CallLesson.Calls}. " + (kept == 0 ? "Do seu jeito, como quando você me chama." : kept == 3 ? "Agora um pouco mais longe, ou mais baixo." : "De novo."))
            : ($"Agora diga: \"{CallLesson.Others[Math.Min(told, CallLesson.Others.Length - 1)]}\"", $"{told + 1} de {CallLesson.Others.Length}. Para eu não confundir com o chamado.");
        Wait(LessonWait);
        Changed?.Invoke();
        Hub.Preview(new InboxItem { Source = "Orb", Title = Reply.Title, Text = Reply.Text, Action = "orb" });
    }

    /// <summary>Um passo da lição valeu: os olhos comemoram.</summary>
    public event Action<bool>? Taught;

    internal void OnLesson(LessonStep step)
    {
        if (!Teaching) return;
        if (step == LessonStep.Done)
        {
            var profile = Ear.EndLesson();
            Ear.Profile = profile;
            Ear.Save();
            Log.Write($"orb: voz ensinada (sozinha até {profile?.Strict:0.00}, com o Windows até {profile?.Loose:0.00})");
            StopTeaching("Pronto, já conheço o seu chamado", Settings.Current.OrbAlways ? "Diga \"E aí, Orb\" e faça o pedido." : "Ligue \"Escutar sempre\" para eu ouvir o chamado.");
            Taught?.Invoke(true);
            return;
        }
        if (step == LessonStep.Kept) Taught?.Invoke(false);
        Ask(step switch
        {
            LessonStep.Short => "Foi curtinho. Diga a frase inteira.",
            LessonStep.Long => "Foi comprido. Só \"E aí, Orb\", com uma pausa depois.",
            LessonStep.Odd => "Essa saiu bem diferente das outras. Mais uma vez?",
            _ => ""
        });
    }

    void StopTeaching(string title, string text)
    {
        Teaching = false;
        Ear.EndLesson();
        _teachT.Stop();
        _awakeT.Stop();
        Voice = 0;
        Reply = (title, text);
        Answered();
        Sync();
        Changed?.Invoke();
        if (title.Length > 0) Hub.Preview(new InboxItem { Source = "Orb", Title = title, Text = text, Action = "orb" });
    }

    /// <summary>Esquece a voz: volta a valer só o que o Windows reconhece.</summary>
    public void Unteach()
    {
        Ear.Profile = null;
        Ear.Save();
        if (Listening) _ = StartAsync();        // sem ela, o chamado perde o peso maior
        SyncWatch();
        Changed?.Invoke();
    }

    long _calledAt = -60_000;
    float[]? _maybe;        // o chamado que abriu esta conversa: se ela der certo, vira mais um molde

    /// <summary>A voz bateu com a aprendida.</summary>
    internal void OnCalled(double far)
    {
        if (Teaching || !Requested || Awake && !Answering) { Ear.Clear(); return; }
        Log.Write($"orb: chamado pela voz ({far:0.00})");
        Greet("Pode falar");
    }

    /// <summary>Chamou de novo com "Para quem?" no ar: pode ser outro pedido, e a lista de nomes não o ouviria.</summary>
    void DropWho()
    {
        if (Pending is not { Who.Length: 0, Confirm: false } || Ai().Ready) return;
        Pending = null;
        Sync();
    }

    void Greet(string title, bool brief = false)
    {
        _calledAt = Environment.TickCount64;
        _unsure = 0;
        _guess = null;
        DropWho();
        var (said, far) = Ear.Best;
        _maybe = said != null && Ear.Profile is { } p && far <= p.Loose && far > p.Strict * .6 ? said : null;
        Ear.Clear();
        Heard = "";
        if (brief) Attend(title, "Pode falar.", true); else Attend(title);
    }

    /// <summary>O pedido foi entendido: o chamado era mesmo um chamado. Cada um que varia um pouco ajuda os próximos.</summary>
    void Learn()
    {
        if (_maybe is not { } said) return;
        _maybe = null;
        if (Ear.Profile is not { } p) return;
        p.Learn(said);
        Ear.Save();
    }

    /// <summary>Liga ou desliga a escuta conforme os ajustes e o pedido em andamento.</summary>
    void Sync()
    {
        var s = Settings.Current;
        if (!s.IsOn("orb")) Drop();
        // Na lição quem ouve é só o ouvido do chamado.
        if (Teaching) { Ear.Run(true); return; }
        bool wanted = s.IsOn("orb") && !_asleep && (Awake || (s.OrbAlways && _attached));
        if (!wanted)
        {
            _retryT.Stop(); _tries = 0;
            if (_grammarOf == NamesOnly) { _grammar = null; _grammarOf = ""; }      // a lista de nomes não responde a um pedido escrito
            if (Requested) _ = StopAsync();
        }
        // As frases vêm das seções, dos atalhos e das rotinas: mudou um deles, a lista é outra.
        else if (!Requested || (Listening && _grammarOf != Expected())) _ = StartAsync();
        else Changed?.Invoke();
        SyncWatch();
        Ear.Run(Teaching || Requested && s.OrbAlways && Ear.Knows);
    }

    static string Signature()
    {
        var s = Settings.Current;
        return string.Join('\n', Modules.All.Where(m => s.IsOn(m.Id)).Select(m => m.Id).Append("").Concat(s.Shortcuts.Select(x => x.Name)).Append(s.Routines).Append("")
            .Concat(AppCatalog.Known.Select(a => a.Name)).Append("").Concat(Svc.Contacts.Items.Select(c => c.Name).Order()));
    }

    const string NamesOnly = "nomes";
    /// <summary>Perguntou "Para quem?" por voz e não há IA para transcrever: só nomes interessam agora.</summary>
    bool AskingWho => Attentive && Pending is { Who.Length: 0, Confirm: false } && !Ai().Ready;
    string Expected() => AskingWho ? NamesOnly : Signature();

    /// <summary>
    /// Quem pode ser dito: os contatos e quem mandou mensagem há pouco, pelos avisos que ainda estão na ilha. Estes ficam fora
    /// da <see cref="Signature"/>: entram na próxima renovação, sem trocar a sessão a cada mensagem que chega.
    /// </summary>
    static List<string> People() => WhatsApp.Spoken(Svc.Contacts.Items.Concat(Hub.Inbox.Where(i => i.Reply.Length > 0 && !i.Sample).Select(i => i.Reply).Distinct()
        .Take(20).Select(n => new Contact { Name = n }))).ToList();

    internal static OrbGrammar Build()
    {
        var s = Settings.Current;
        return new(Modules.All.Select(m => m.Id).Where(s.IsOn), s.Shortcuts.Select(x => x.Name), Routine.Saved(s.Routines).Select(r => r.Name),
            AppCatalog.Known.Select(a => a.Name), People(), OrbGrammar.Names);
    }

    /// <summary>Atalho global ou botão do microfone: começa a atender; de novo, desiste.</summary>
    public void Talk()
    {
        if (!Settings.Current.IsOn("orb") || _requests.Closed) return;
        if (Teaching) { StopTeaching("", ""); return; }
        if (Awake && !Answering) { Rest(); return; }       // com a resposta na tela, é outro pedido
        Awake = true;
        _unsure = 0;
        Heard = ""; Reply = ("", "");
        Unanswer();
        if (Listening) Attend("Pode falar");
        else { _opening = true; Sync(); Say("Preparando", "Um instante."); }
    }

    /// <summary>Abre os ouvidos e avisa.</summary>
    void Attend(string title, string text = "Fale com calma. Eu espero você terminar.", bool brief = false)
    {
        Awake = true;
        _opening = false;
        OpenEar(brief);
        Say(title, text);
    }

    // ---------------- Ouvir até o fim (thread da ilha) ----------------

    // Do chamado até a pessoa se calar nada é executado. As frases da lista que o Windows entende no caminho ficam
    // guardadas: podem ser só um pedaço do que ela está dizendo ("manda mensagem PARA…" já encerrou um pedido).

    /// <summary>Silêncio que basta quando o que foi dito já é uma frase da lista inteira.</summary>
    const int KnownPause = 1_200;
    /// <summary>O medidor dá o pico, umas três vezes o volume médio que o <see cref="SpeechGate"/> espera.</summary>
    const double PeakToLevel = .35;
    const int MaxHeld = OrbBrain.MostActions;

    readonly DispatcherTimer _earT = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly List<(string Text, OrbCommand Command, double Ms)> _held = new();
    /// <summary>O que o Windows ouviu sem certeza nesta fala, e o palpite que já virou pergunta ("Foi isto?").</summary>
    (string Text, OrbCommand Command)? _doubt, _guess;
    SpeechGate _ear = new();
    long _earAt;

    /// <summary>Ouvindo um pedido: do chamado até a pessoa terminar de falar.</summary>
    public bool Attentive { get; private set; }
    /// <summary>Ela já começou a falar.</summary>
    public bool Speaking { get; private set; }
    /// <summary>Volume da voz agora, de 0 a 1, já suavizado: move os olhos e a aura.</summary>
    public double Voice { get; private set; }
    OrbMood? _shotMood;
    /// <summary>O que o rosto da ilha mostra.</summary>
    public OrbMood Mood => _shotMood ?? (Teaching ? (OrbMood?)(Ear.Progress.Speaking ? OrbMood.Hearing : OrbMood.Waiting) : null) ?? (Attentive ? Speaking ? OrbMood.Hearing : OrbMood.Waiting : Thinking ? OrbMood.Thinking
        : Sending || _doing || _glide != null ? OrbMood.Working : Awake && _opening ? OrbMood.Waking : Answering ? OrbMood.Answering : OrbMood.None);
    /// <summary>A resposta está na tela, para ser lida.</summary>
    public bool Answering { get; private set; }
    /// <summary>Ouvindo mais um pouco, sem o chamado (ou depois de um chamado incerto).</summary>
    public bool Brief { get; private set; }
    /// <summary>Na escuta breve, quanto do tempo já passou, de 0 a 1: os olhos vão ficando com sono.</summary>
    public double Drowsy => Attentive && Brief && !Speaking ? Math.Clamp((Environment.TickCount64 - _opened) / BriefWait.TotalMilliseconds, 0, 1) : 0;
    long _opened, _answeredAt;
    bool _lastWord;             // a resposta não convida a continuar
    bool _leaving;              // dispensado com um pedido em andamento: termina, responde e sai
    /// <summary>A pessoa ainda está lendo (o mouse em cima do balão): a ilha responde.</summary>
    internal Func<bool> Reading = () => false;

    /// <summary>Quanto uma resposta fica na tela: o tempo de ler.</summary>
    internal static TimeSpan ReadTime(string title, string text) => TimeSpan.FromSeconds(Math.Clamp(2.2 + (title.Length + text.Length) / 17.0, 3.2, 16));

    /// <summary>Terminou de atender: a resposta fica o tempo de ler e, por voz, ele ouve mais um pouco (<see cref="Turn"/>).</summary>
    void Answered()
    {
        if (Attentive || Busy || _doing || _opening || _glide != null || Reply.Title.Length == 0) return;
        Answering = true;
        _answeredAt = Environment.TickCount64;
        Wait(ReadTime(Reply.Title, Reply.Text));
    }

    void Unanswer()
    {
        if (!Answering) return;
        Answering = false;
        _awakeT.Stop();
    }

    /// <summary>Acabou o prazo do que estava em cena.</summary>
    internal void Turn()
    {
        if (Teaching) { StopTeaching("Paramos por aqui", "Não ouvi mais nada. Dá para recomeçar na página \"E aí, Orb\" das Configurações."); return; }
        if (Answering)
        {
            if (Reading() && Environment.TickCount64 - _answeredAt < 30_000) { Wait(TimeSpan.FromSeconds(1)); return; }
            Unanswer();
            if (Awake && Settings.Current.OrbFollow && !_lastWord && !_leaving && Listening)
            {
                OpenEar(true);
                Reply = ("Ouvindo", "Quer mais alguma coisa? Se não, diga \"dispensar\".");
                Changed?.Invoke();
                return;
            }
        }
        if (Awake) { Rest(); return; }
        _awakeT.Stop();
        Changed?.Invoke();
    }
    /// <summary>Harness: um estado parado, sem microfone.</summary>
    internal void Fixture(OrbMood mood, double voice, string title, string text) { _shotMood = mood; Voice = voice; Reply = (title, text); Changed?.Invoke(); }

    void OpenEar(bool brief = false)
    {
        CloseEar();
        Attentive = true;
        _leaving = false;
        Brief = brief;
        _ear = new(brief ? BriefLongest : SpeechGate.Longest);
        _opened = _earAt = Environment.TickCount64;
        _earT.Start();
        Wait(brief ? BriefWait : FirstWait);
        Arm();
    }

    void CloseEar()
    {
        Attentive = Speaking = Answering = _lastWord = false;
        Voice = 0;
        _earT.Stop();
        _held.Clear();
        _doubt = null;
    }

    void EarTick()
    {
        long now = Environment.TickCount64;
        int ms = (int)Math.Clamp(now - _earAt, 1, 500);
        _earAt = now;
        _level ??= MicLevel.Open();
        _ = EarAsync(_level?.Peak ?? 0, ms);
    }

    /// <summary>Um pedaço de tempo ouvindo: <paramref name="peak"/> é o pico do microfone nele.</summary>
    internal async Task EarAsync(double peak, int ms)
    {
        if (!Attentive) return;
        double voice = Math.Clamp((Math.Sqrt(peak) - .12) / .55, 0, 1);
        Voice += (voice - Voice) * (voice > Voice ? .6 : .2);
        _ear.Push(peak * PeakToLevel, ms);
        if (_ear.Started && !Speaking) Began();
        bool recording = _clip is { Failed: false };
        if (_held.Count > 0 && _ear.Quiet >= KnownPause && (!recording || Covered)) { await RunHeldAsync(_held.ToArray()); return; }
        // Com a IA, quem diz que a fala acabou é a gravação dela.
        if (!recording && _held.Count == 0 && _ear.Ended && !await GuessAsync()) Missed();
    }

    void Began()
    {
        if (!Attentive || Speaking) return;
        Speaking = true;
        Wait(TimeSpan.FromMilliseconds(SpeechGate.Longest + 5000));
        Changed?.Invoke();
    }

    /// <summary>As frases guardadas são tudo o que foi dito? Então não é preciso perguntar à IA.</summary>
    // A duração que o Windows informa pode incluir o que ele não entendeu ("pausar o vídeo" com "e abra o Spotify" atrás):
    // vale o tempo que aquelas palavras levam.
    bool Covered => _ear.Span <= _held.Sum(h => Math.Min(h.Ms, h.Text.Length * 70)) + 700;

    /// <summary>Uma frase da lista chegou do microfone. Com a pessoa ainda falando, fica guardada até ela terminar.</summary>
    internal void Catch(string text, SpeechRecognitionConfidence confidence, TimeSpan length)
    {
        if (Teaching) return;
        if (!Attentive) { _ = HearAsync(text, confidence, length.TotalMilliseconds); return; }
        if ((_grammar ??= Build()).Resolve(text) is not { } hit) return;
        if (confidence is SpeechRecognitionConfidence.Low or SpeechRecognitionConfidence.Rejected) { Doubt(text, hit.Command, confidence); return; }
        if (hit.Command.Verb == OrbVerb.Yes)
        {
            if (_guess is { } meant) _held.Add((meant.Text, meant.Command, Math.Max(length.TotalMilliseconds, 400)));
            return;
        }
        double ms = Math.Max(length.TotalMilliseconds, text.Length * 60);
        if (hit.Command.Verb == OrbVerb.Wake)
        {
            // O mesmo chamado que a voz já atendeu chega aqui meio segundo depois: recomeçar cortaria o pedido.
            if (Environment.TickCount64 - _calledAt < 3000) return;
            // Chamou de novo antes de pedir; no meio de uma frase, é só parte dela.
            if (_ear.Span <= ms + 700) _ = HearAsync(text, confidence);
            return;
        }
        // Dispensado: sai na hora, sem esperar o silêncio. No meio de outra fala, segue a ordem do que foi dito.
        if (hit.Command.Verb == OrbVerb.Dismiss && _held.Count == 0 && _ear.Span <= ms + 700) { _ = HearAsync(text, confidence); return; }
        if (_held.Count < MaxHeld) _held.Add((text, hit.Command, ms));
    }

    /// <summary>
    /// Uma frase da lista, mal ouvida. O "rejeitado" quase sempre é ruído, então só conta para mensagem: ela não faz nada
    /// sozinha, abre a pergunta. O nome mal ouvido não vale, para não escrever à pessoa errada.
    /// </summary>
    void Doubt(string text, OrbCommand command, SpeechRecognitionConfidence confidence)
    {
        // Em resposta a "Para quem?" o nome vale: ele aparece na pergunta seguinte, e nada sai sem a pessoa escrever o texto.
        if (AskingWho) { if (confidence == SpeechRecognitionConfidence.Low && command.Verb == OrbVerb.Message) _doubt = (text, command); return; }
        if (command.Verb == OrbVerb.Message) _doubt ??= ("enviar mensagem", new(OrbVerb.Message));
        else if (confidence == SpeechRecognitionConfidence.Low && command.Verb is not (OrbVerb.Wake or OrbVerb.Cancel or OrbVerb.Dismiss or OrbVerb.Yes)) _doubt = (text, command);
    }

    /// <summary>
    /// A fala acabou e só há um palpite. Mensagem: pergunta para quem. O resto pergunta "Foi isto?" uma vez, e vale com um
    /// "sim" ou com a mesma frase de novo. Devolve false quando não há em que se apoiar.
    /// </summary>
    async Task<bool> GuessAsync()
    {
        // Ninguém o chamou agora: um palpite pode nem ser com ele. Com a IA ligada, quem entende é ela.
        if (_doubt is not { } heard || Brief || _leaving || Ai().Ready) return false;
        if (heard.Command.Verb == OrbVerb.Message || _guess?.Command == heard.Command) { await HearAsync(heard.Text, SpeechRecognitionConfidence.High); return true; }
        if (_unsure > 0) return false;
        _unsure++;
        _guess = heard;
        Attend($"Foi \"{heard.Text}\"?", "Diga \"sim\" ou repita o pedido.");
        return true;
    }

    /// <summary>Atende o que ficou guardado, na ordem em que foi dito.</summary>
    async Task RunHeldAsync(IReadOnlyList<(string Text, OrbCommand Command, double Ms)> held)
    {
        CloseEar();
        var titles = new List<string>();
        foreach (var (text, _, _) in held)
        {
            await HearAsync(text, SpeechRecognitionConfidence.High);
            if (!Awake) return;        // desistiu no meio
            titles.Add(Reply.Title);
        }
        if (titles.Count < 2 || Pending != null || _glide != null) return;
        Reply = (string.Join(" · ", titles.Distinct()), "");
        Answered();
        Changed?.Invoke();
        Hub.Preview(new InboxItem { Source = "Orb", Title = Reply.Title, Text = "", Action = "orb" });
    }

    /// <summary>A pessoa falou e nada foi entendido: pede para repetir uma vez, ouvindo de novo.</summary>
    void Missed()
    {
        Heard = "";
        // Ninguém o chamou agora: o que ele não entendeu pode nem ser com ele.
        if (Brief || _leaving)
        {
            if (_turns.Count > 0 && _turns[^1].Title is "" or "Pensando") _turns.RemoveAt(_turns.Count - 1);
            Reply = ("", "");
            Rest();
            return;
        }
        if (AskingWho)
        {
            // A pergunta continua na ilha, com o campo para escrever: insistir em voz alta só atrapalharia quem já digita.
            if (_unsure++ == 0) { OpenEar(); Reply = ("Para quem?", "Não peguei o nome. Repita, ou escreva na ilha."); Changed?.Invoke(); return; }
            Rest();
            return;
        }
        if (_unsure++ == 0) { Attend("Não entendi", Ai().Ready ? "Pode repetir?" : "Tente uma frase curta, como \"enviar mensagem\" ou \"pausar a música\"."); return; }
        CloseEar();
        Disarm();
        _lastWord = true;
        Say("Não entendi", Ai().Ready ? "Chame de novo para tentar outra vez." : "Abra o Orb na ilha para ver o que dá para pedir. Com uma IA grátis ligada, você fala do seu jeito.");
    }

    void Wait(TimeSpan time) { _awakeT.Stop(); _awakeT.Interval = time; _awakeT.Start(); }

    /// <summary>
    /// Para de atender. Sem "Escutar sempre", o microfone fecha junto; com ele, a escuta recomeça do zero: o próximo
    /// chamado encontra sempre uma sessão nova, e não uma que o Windows pode ter deixado surda durante o pedido.
    /// </summary>
    internal void Rest()
    {
        bool served = Awake && Listening;
        Drop();
        if (Reply.Title is "Pode falar" or "Preparando" or "Pensando" or "Pesquisando" or "Ouvindo" or "Me chamou?") Reply = ("", "");
        Sync();
        if (served && Requested && Settings.Current.OrbAlways && _attached) Renew();
        Changed?.Invoke();
    }

    /// <summary>A resposta já foi vista: a página volta a mostrar o que dá para pedir.</summary>
    public void Forget()
    {
        if (Awake) return;
        Heard = ""; Reply = ("", "");
    }

    void Say(string title, string text)
    {
        Reply = (title, text);
        if (title.Length > 0 && title is not ("Pode falar" or "Preparando" or "Me chamou?") && (_heard.Length > 0 || title is not ("Pensando" or "Pesquisando")))
        {
            var turn = _heard.Length > 0 && _turns.Count > 0 ? _turns[^1] : AddTurn("");
            (turn.Title, turn.Text) = (title, text);
        }
        Answered();
        Changed?.Invoke();
        if (title.Length > 0) Hub.Preview(new InboxItem { Source = "Orb", Title = title, Text = text, Action = "orb" });
    }

    // ---------------- Vigia da escuta constante (thread da ilha) ----------------

    // Medido neste projeto: depois de alguns segundos de silêncio o reconhecedor às vezes para de receber o microfone e
    // continua dizendo que está capturando, sem avisar o fim. O sinal é o nível do microfone parado no mesmo valor. A
    // sessão é renovada nesse silêncio, quando não há fala no meio para perder.
    // Outro programa usando o microfone mantém o nível andando e esconde a surdez: por isso a sessão também tem idade.
    MicLevel? _level;
    MicStall _stall = new();
    Recognition? _watched;
    long _since;
    /// <summary>Quantas vezes a sessão foi renovada (harness).</summary>
    internal int Renewals { get; private set; }
    internal bool Watched => _watchT.IsEnabled;
    /// <summary>Tudo o que o Windows reconheceu, antes de qualquer filtro (só o harness assina).</summary>
    internal Action<string, SpeechRecognitionConfidence>? Raw;
    /// <summary>O que o reconhecedor diz de si mesmo (só o harness assina, antes de ouvir).</summary>
    internal Action<string>? Trace;

    /// <summary>
    /// O vigia anda enquanto o microfone é pedido, atendendo ou não. Já foi ligado só pelo aviso de mudança da sessão: uma
    /// renovação no meio de um pedido o desligava, e depois disso a escuta podia ficar surda até religarem a chave.
    /// </summary>
    void SyncWatch()
    {
        bool run = Requested && !_requests.Closed;
        if (run == _watchT.IsEnabled) return;
        if (run) { Fresh(); _watchT.Start(); }
        else { _watchT.Stop(); _level?.Dispose(); _level = null; }
    }

    void Fresh()
    {
        _watched = _recognition;
        _since = Environment.TickCount64;
        _stall = new();
        _level?.Dispose(); _level = null;       // o microfone padrão pode ter mudado
    }

    void Watch()
    {
        if (!ReferenceEquals(_watched, _recognition)) Fresh();
        long age = Environment.TickCount64 - _since;
        Ear.Watch();
        if (!Listening)
        {
            // Pedido, mas sem sessão nem quem a esteja abrindo.
            if (age > StuckAfter && !Preparing && !_retryT.IsEnabled) Renew();
            return;
        }
        if (age > 5000) _tries = 0;
        // A pessoa está falando com o Orb, ou o Orb com ela: só a surdez de verdade renova.
        _level ??= MicLevel.Open();
        bool stop = _level != null && _stall.Step(age, _level.Peak, Awake);
        if (stop && (!_stall.Frozen || age >= MicStall.Old)) { Renew(); return; }
        // Nível parado é uma sessão surda ou só silêncio puro (microfone com supressão de ruído). Quem sabe é o Windows.
        long now = Environment.TickCount64;
        if (age < LookFirst || now - _lookedAt < (_deaf == 0 ? LookFirst : Math.Min(LookFirst << _deaf, MicStall.Old))) return;
        _lookedAt = now + (_deaf == 0 ? LookEvery - LookFirst : 0);
        var active = _recognition;
        _ = Task.Run(Flows).ContinueWith(t => CaptureRequests.Notify(() =>
        {
            if (active == null || !IsCurrent(active) || !Listening) return;
            if (t.Result ?? !stop) { _deaf = 0; return; }
            _deaf = Math.Min(_deaf + 1, 6);
            Renew();
        }), TaskScheduler.Default);
    }

    /// <summary>
    /// A primeira conferência de cada sessão, e o intervalo das seguintes. Uma sessão que substitui outra às vezes já nasce
    /// surda, e a idade levava 45 s para trocá-la. Se a nova também não ouvir, a espera dobra.
    /// </summary>
    const long LookFirst = 2000, LookEvery = 5000;
    long _lookedAt;
    int _deaf;
    /// <summary>De onde vem a resposta (o harness finge surdez).</summary>
    internal Func<bool?> Flows = MicLevel.Flowing;

    const long StuckAfter = 30_000;

    void Renew()
    {
        Renewals++;
        Fresh();
        _ = StartAsync();
    }

    // ---------------- O que foi ouvido (thread da ilha) ----------------

    /// <summary>
    /// Uma frase da lista chegou. Sem o chamado, só vale enquanto o Orb está atendendo; frase incerta nunca vira ação.
    /// </summary>
    internal async Task HearAsync(string text, SpeechRecognitionConfidence confidence, double ms = 0)
    {
        if ((_grammar ??= Build()).Resolve(text) is not { } hit) return;
        if (!hit.Called && !Awake) return;
        if (hit.Called && !Awake && _glide == null)
        {
            bool alone = hit.Command.Verb == OrbVerb.Wake, clear = confidence is SpeechRecognitionConfidence.High or SpeechRecognitionConfidence.Medium;
            if (!Convinced(confidence, alone, ms)) return;
            if (!clear) { Greet("Me chamou?", true); return; }
            if (alone) { Greet("Pode falar"); return; }
        }
        if (confidence is SpeechRecognitionConfidence.Low or SpeechRecognitionConfidence.Rejected)
        {
            // Com um ajuste andando, "para" mal ouvido também para: na dúvida, não seguir mexendo.
            if (_glide != null) { StopGlide(); Wait(NextWait); Say(_glided.Title, _glided.Text); return; }
            // A mesma fala está sendo gravada, ou já foi, para a IA: é ela quem responde.
            if (_clip is { Failed: false } || Thinking) return;
            // Pede para repetir uma vez. Uma conversa ou a TV ao fundo também dá frases incertas, e cada uma renovava o
            // prazo: o Orb ficava atendendo até alguém apertar o botão.
            if (Answering) return;      // a resposta na tela vale mais que um ruído parecido com um pedido
            if (Awake && ++_unsure == 1) { Wait(NextWait); Heard = ""; Say("Não entendi", "Pode repetir?"); }
            return;
        }
        if (hit.Command.Verb == OrbVerb.Yes) return;        // um "sim" solto não responde a nada
        _unsure = 0;
        _guess = null;
        if (hit.Command.Verb == OrbVerb.Wake) { Heard = ""; DropWho(); Attend("Pode falar"); return; }
        // "Só isso" logo depois de um pedido não desiste dele, e muito menos de uma mensagem a caminho. Quem desiste é "cancelar".
        if (hit.Command.Verb == OrbVerb.Dismiss && (Busy || _doing)) { _leaving = true; return; }
        CloseEar();
        Abort();
        Pending = null;
        if (hit.Command.Verb is not (OrbVerb.Cancel or OrbVerb.Dismiss)) Learn();
        Heard = text;
        bool gliding = _glide != null;
        StopGlide();
        if (hit.Command.Verb is OrbVerb.Cancel or OrbVerb.Dismiss || (hit.Command.Verb == OrbVerb.Stop && !gliding)) { Reply = ("", ""); Rest(); return; }
        Awake = true;
        _opening = false;
        Wait(NextWait);
        // Parou no meio do ajuste contínuo: a resposta é onde ficou.
        if (hit.Command.Verb == OrbVerb.Stop) { Say(_glided.Title, _glided.Text); return; }
        if (OrbGrammar.Continue(hit.Command, _last) is not { } command) { Say("Ajustar o quê?", "Diga, por exemplo, \"diminuir o brilho\"."); return; }
        if (command.Verb is OrbVerb.Brightness or OrbVerb.Contrast or OrbVerb.Volume) _last = command;
        if (hit.Command.Verb == OrbVerb.Glide)
        {
            Wait(GlideLimit);       // quem encerra é o "para", o limite ou o atalho; o prazo é só para o que não responder
            _glide = command;
            _glided = ("", "");
            string noun = command.Verb switch { OrbVerb.Brightness => "o brilho", OrbVerb.Contrast => "o contraste", _ => "o volume" };
            Say((command.By < 0 ? "Diminuindo " : "Aumentando ") + noun, "Diga \"para\" quando estiver bom.");
            await GlideAsync();
            return;
        }
        try
        {
            if (command.Verb == OrbVerb.Message) { await MessageAsync(command, false); return; }
            var (title, said) = await DoAsync(() => Execute(command));
            Say(title, said);
        }
        catch (Exception e) { Log.Write(e); Say("Não consegui fazer isso", text); }
    }

    const int Insist = 8000, ShortestCall = 350, LongestCall = 2200;
    long _doubtAt = -60_000, _loggedAt = -60_000;
    /// <summary>
    /// O Windows diz ter ouvido o chamado. Ele erra dos dois lados: perde o de verdade e ouve chamado em ruído. Com a voz
    /// ensinada, quem decide é ela: o que não se parece com a pessoa só vale repetido e com certeza. Sem ela, vale a
    /// certeza do Windows, ou dois incertos seguidos: quem não é atendido chama de novo. O pedido incerto nunca é executado.
    /// </summary>
    bool Convinced(SpeechRecognitionConfidence confidence, bool alone, double ms)
    {
        long now = Environment.TickCount64;
        bool clear = confidence is SpeechRecognitionConfidence.High or SpeechRecognitionConfidence.Medium, again = now - _doubtAt < Insist;
        double near = Ear.Nearest(4000);
        bool sure = Ear.Profile is { } mine ? near <= mine.Loose || again && clear
            : clear || again && alone && confidence == SpeechRecognitionConfidence.Low && ms is >= ShortestCall and <= LongestCall;
        // Ruído costuma vir como "rejeitado" e sem duração: não conta nem como primeira vez.
        if (sure) _doubtAt = -60_000;
        else if (Ear.Knows ? clear : confidence == SpeechRecognitionConfidence.Low && ms is >= ShortestCall and <= LongestCall) _doubtAt = now;
        if (clear && sure && !Ear.Knows) return true;
        // Sem as palavras, e no máximo um ignorado por minuto.
        if (sure || now - _loggedAt > 60_000)
        {
            if (!sure) _loggedAt = now;
            Log.Write($"orb: chamado ouvido pelo Windows ({confidence}{(alone ? "" : ", com pedido")}, {ms:0} ms{(Ear.Knows ? double.IsFinite(near) ? $", voz a {near:0.00}" : ", voz diferente" : "")}) {(sure ? again ? "aceito na repetição" : "aceito" : "ignorado")}");
        }
        return sure;
    }

    // ---------------- IA (thread da ilha) ----------------

    VoiceClip? _clip;
    CancellationTokenSource? _ask;

    /// <summary>Depois do chamado, guarda na memória a próxima fala para a IA, se houver uma ligada.</summary>
    void Arm()
    {
        Disarm();
        if (!Requested || !Ai().Ready) return;
        VoiceClip? clip = null;
        bool unsure = Brief;
        clip = new VoiceClip(
            () => CaptureRequests.Notify(() => { if (_clip == clip) Began(); }),
            wav => CaptureRequests.Notify(() => { if (_clip == clip) { _clip = null; _ = AskAsync(null, wav, _held.ToArray(), unsure); } }),
            unsure ? BriefLongest : SpeechGate.Longest);
        _clip = clip;
    }

    /// <summary>A fala foi atendida pela lista, ou o usuário desistiu: nada mais vai para a IA e a resposta a caminho não vale.</summary>
    void Disarm()
    {
        _clip?.Stop();
        _clip = null;
        var ask = _ask;
        _ask = null;
        ask?.Cancel();
    }

    /// <summary>Desiste também da mensagem que ainda não saiu.</summary>
    void Abort()
    {
        Disarm();
        _send?.Cancel();
    }

    internal Task AskAsync(byte[] wav) => AskAsync(null, wav);

    /// <summary>
    /// Manda um pedido, falado ou escrito, para a IA. Se ela só ouviu melhor uma frase da lista, vale a ação da lista; senão ela escolhe ações
    /// ou responde. Resposta de um pedido abandonado é ignorada.
    /// </summary>
    /// <param name="spare">Frases da lista ouvidas na mesma fala: valem se a IA não responder.</param>
    /// <param name="unsure">Dita sem o chamado: pode não ser para o Orb.</param>
    internal async Task AskAsync(string? text, byte[]? wav, IReadOnlyList<(string Text, OrbCommand Command, double Ms)>? spare = null, bool unsure = false)
    {
        bool typed = wav == null;
        CloseEar();
        Disarm();
        using var ask = _ask = new CancellationTokenSource();
        bool Current() => _ask == ask;
        if (!typed) { Awake = true; Wait(AskLimit + TimeSpan.FromSeconds(5)); Heard = ""; }
        ask.CancelAfter(AskLimit);
        Say("Pensando", "");
        (string Title, string Text) reply;
        try
        {
            var ai = Ai();
            if (!typed) text = await ai.HearAsync(wav!, ask.Token);
            if (!Current()) return;
            if (!typed && text != null)
            {
                if (OrbGrammar.Plain(text).Length == 0) { _ask = null; Missed(); return; }
                Heard = text;
                _unsure = 0;
                Changed?.Invoke();
                // Sem o chamado (a TV, outra conversa), a fala não responde à pergunta: viraria o texto da mensagem.
                if (!unsure && Pending != null || ReadMessage(text, true) != null)
                {
                    _ask = null;
                    if (!unsure && await FollowAsync(text, false)) return;
                    if (ReadMessage(text, true) is { } message) { await MessageAsync(message, false, ask: unsure); return; }
                    _ask = ask;
                }
                if ((_grammar ??= Build()).Resolve(text) != null) { _ask = null; await HearAsync(text, SpeechRecognitionConfidence.High); return; }
                if (_grammar.ResolveAll(text) is { } all) { _ask = null; Learn(); StopGlide(); Wait(NextWait); await AllAsync(all, false); return; }
            }
            var sections = Modules.All.Where(m => Settings.Current.IsOn(m.Id)).ToDictionary(m => m.Title, m => m.Id);
            string? from = AiNow();
            var answer = await ai.AskAsync(text, text == null ? wav : null, sections, ask.Token, typed, Recent(from), unsure);
            if (!Current()) return;
            if (_heard.Length > 0 && _turns.Count > 0) (_turns[^1].From, _turns[^1].Answer, _turns[^1].Generated) = (from, answer.Commands.Count > 0 ? "Feito." : answer.Text,
                answer.Commands.Count == 0 ? answer.Text.Length > 0 : answer.More.Length > 0 || answer.Commands.Any(c => c.Verb == OrbVerb.Search));
            if (!typed) answer = answer with { Text = answer.Text == OrbBrain.NotMine ? "" : OrbText.Own(answer.Text), More = OrbText.Own(answer.More), Commands = answer.Commands.Select(c => c with { Text = OrbText.Own(c.Text) }).ToList() };
            if (!typed && (answer.Commands.Count > 0 || answer.Text.Length > 0)) Learn();
            // "Abra o WhatsApp e mande…": mandar já abre, e abrir antes só o colocaria na frente.
            bool sends = answer.Commands.Any(c => c.Verb == OrbVerb.Message);
            var replies = new List<(string Title, string Text)>();
            string more = answer.Cut ? "Não consegui ver se faltou algo. Peça de novo o que não foi feito." : answer.More;
            for (int i = 0; i < answer.Commands.Count; i++)
            {
                var command = answer.Commands[i];
                if (sends && command.Verb == OrbVerb.App && OrbGrammar.Plain(command.Arg).Contains("whats")) continue;
                if (command.Verb == OrbVerb.Message)
                {
                    // Daqui em diante quem manda é o envio, com o prazo dele.
                    ask.CancelAfter(Timeout.InfiniteTimeSpan);
                    replies.Add(await MessageAsync(command, typed, ai: true, ask: unsure));
                    if (Pending != null)
                    {
                        // A pergunta fica na tela; o que não depende da resposta é feito agora.
                        foreach (var rest in answer.Commands.Skip(i + 1).Where(c => c.Verb is not (OrbVerb.Message or OrbVerb.Search)))
                            if (Current()) await PartAsync(rest);
                    }
                    if (Pending != null)
                    {
                        if (Current()) { _ask = null; if (!typed) HearChoice(); }
                        int left = answer.Commands.Skip(i + 1).Count(c => c.Verb == OrbVerb.Message);
                        if (left > 0) Say(Reply.Title, $"{Reply.Text}\n\n{(left == 1 ? "Outra mensagem deste pedido ficou de fora" : left + " mensagens deste pedido ficaram de fora")}: peça de novo depois.");
                        Answered(); Changed?.Invoke(); return;
                    }
                }
                else replies.Add(command.Verb == OrbVerb.Search ? await SearchAsync(ai, command, ask) : answer.Commands.Count > 1 ? await PartAsync(command) : await Execute(command));
                if (!Current()) return;
                if (command.Verb is OrbVerb.Brightness or OrbVerb.Contrast or OrbVerb.Volume) _last = command;
            }
            // A mensagem já deu a resposta dela.
            if (sends && replies.Count == 1 && more.Length == 0) { _ask = null; Answered(); Changed?.Invoke(); return; }
            if (!typed && replies.Count == 0 && answer.Text.Length == 0) { _ask = null; Missed(); return; }
            reply = replies.Count switch
            {
                0 => answer.Text.Length > 0 ? ("Orb", answer.Text) : ("Não entendi", "Pode repetir?"),
                _ => Joined(replies, more)
            };
        }
        catch (OrbAiException) when (!typed && text == null && spare is { Count: > 0 } && Current()) { _ask = null; await RunHeldAsync(spare); return; }
        catch (OrbAiException e) { reply = e.Why; }
        // Cancelada pelo usuário, a fala já não é a atual; cancelada pelo prazo, é preciso dizer.
        catch (OperationCanceledException) { reply = ("A IA demorou demais", "Tente de novo."); }
        catch (Exception e) { Log.Write(e); reply = ("Não consegui fazer isso", Heard); }
        if (Current()) Finish(reply);

        void Finish((string Title, string Text) said)
        {
            _ask = null;
            Say(said.Title, said.Text);
        }
    }

    async Task<(string, string)> SearchAsync(OrbAi ai, OrbCommand command, CancellationTokenSource ask)
    {
        Say("Pesquisando", command.Arg);
        string? found = await ai.SearchAsync(command.Arg, ask.Token);
        // Esta IA não pesquisa: o navegador, sim.
        if (found == null) return _ask == ask ? await Execute(command with { Verb = OrbVerb.Browse }) : default;
        return (command.Arg, found.Length > 0 ? found : "Não encontrei uma resposta.");
    }

    // ---------------- Ajuste contínuo ("vai diminuindo o brilho") ----------------

    (string Title, string Text) _glided = ("", "");

    void StopGlide() { _glideT.Stop(); _glide = null; }

    /// <summary>Um passo. Termina sozinho quando o valor não muda mais: chegou a 0 ou a 100.</summary>
    internal async Task GlideAsync()
    {
        if (_glide is not { } command) return;
        try
        {
            var now = await Execute(command);
            if (!ReferenceEquals(_glide, command)) return;      // pararam enquanto a tela respondia
            bool end = now == _glided;
            _glided = now;
            if (!end) { _glideT.Start(); return; }
        }
        catch (Exception e) { Log.Write(e); _glided = ("Não consegui fazer isso", Heard); }
        StopGlide();
        Wait(NextWait);
        Say(_glided.Title, _glided.Text);
    }

    // ---------------- Reconhecimento do Windows ----------------

    // O primeiro reconhecedor do processo leva uns 10 s para nascer (medido: 10,6 s; os seguintes, menos de 10 ms).
    // Criado na thread da ilha ele a congelava por esse tempo e, preso a ela, também deixava de entregar os resultados
    // e o fim da sessão. Por isso TUDO aqui nasce no pool, e um reconhecedor parado fica guardado: é ele que mantém os
    // próximos instantâneos. Existir não abre o microfone; quem abre é o StartAsync da sessão.
    readonly object _engineSync = new();
    Task<SpeechRecognizer>? _engine;

    Task<SpeechRecognizer> EngineAsync(string language)
    {
        lock (_engineSync)
        {
            if (_engine is { IsFaulted: false, IsCanceled: false } ready) return ready;
            return _engine = Task.Run(() => new SpeechRecognizer(new Windows.Globalization.Language(language)));
        }
    }

    static Task<string?> SpokenAsync() =>
        Task.Run(() => SpeechHelp.Pick(SpeechHelp.Language, SpeechRecognizer.SupportedGrammarLanguages.Select(l => l.LanguageTag)));

    /// <summary>Carrega o reconhecimento antes do primeiro pedido. Não ouve nada.</summary>
    public async Task PrepareAsync()
    {
        try { if (await SpokenAsync().ConfigureAwait(false) is { } spoken) await EngineAsync(spoken).ConfigureAwait(false); }
        catch (Exception e) { Log.Write(e); }       // o primeiro pedido tenta de novo e explica
    }

    internal async Task StartAsync()
    {
        var token = _requests.Request(true);
        _retryT.Stop();
        Error = null; Fix = SpeechFix.None;
        _grammarOf = Expected();
        var grammar = _grammar = _grammarOf == NamesOnly ? OrbGrammar.Answers(People().Concat(OrbGrammar.Names)) : Build();
        NotifyChanged();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        Recognition? next = null;
        try
        {
            token.ThrowIfCancellationRequested();
            // Perguntar antes evita a exceção do construtor, e outra variante da mesma língua já serve.
            string? spoken = await SpokenAsync().ConfigureAwait(false);
            if (spoken == null) { Fail(token, SpeechHelp.MissingLanguage); return; }
            var engine = EngineAsync(spoken);
            if (!engine.IsCompleted)
            {
                Preparing = true;
                NotifyChanged();
            }
            // Desistir no meio volta na hora: o Windows termina de carregar por trás e serve para a próxima vez.
            await engine.WaitAsync(LoadLimit, token).ConfigureAwait(false);
            Preparing = false;
            // No pool de propósito (ver EngineAsync).
            var comp = await Task.Run(() =>
            {
                var rec = new SpeechRecognizer(new Windows.Globalization.Language(spoken));
                next = new Recognition(rec, token);
                rec.Constraints.Add(new SpeechRecognitionListConstraint(OrbGrammar.CallLines, "chamado") { Probability = Ear.Knows ? SpeechRecognitionConstraintProbability.Max : SpeechRecognitionConstraintProbability.Default });
                rec.Constraints.Add(new SpeechRecognitionListConstraint(grammar.Lines(), "orb"));
                return rec.CompileConstraintsAsync().AsTask(token);
            }, token).WaitAsync(OpenLimit, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (comp.Status != SpeechRecognitionResultStatus.Success)
            {
                Log.Write("orb: preparação terminou em " + comp.Status);
                Fail(token, SpeechHelp.Explain(comp.Status) ?? ("O reconhecimento de voz não pôde ser preparado. Tente de novo.", SpeechFix.None));
                StopCore();
                return;
            }
            // A sessão nova já está pronta quando a anterior sai: numa renovação o microfone fica fechado só o tempo de abrir.
            StopCore();
            var active = _recognition = next!;
            next = null;
            active.Session = active.Recognizer.ContinuousRecognitionSession;
            // Cada sessão responde pelos próprios eventos: comparar o remetente dependia de o Windows devolver o mesmo objeto.
            void OnResult(SpeechContinuousRecognitionSession session, SpeechContinuousRecognitionResultGeneratedEventArgs e)
            {
                if (e.Result.Status != SpeechRecognitionResultStatus.Success) return;
                string text = e.Result.Text;
                var confidence = e.Result.Confidence;
                var length = e.Result.PhraseDuration;
                // O chamado pode ter ficado em segundo lugar, atrás de uma frase parecida: vale como incerto.
                if (confidence is SpeechRecognitionConfidence.Low or SpeechRecognitionConfidence.Rejected && grammar.Resolve(text) is not { Called: true }
                    && e.Result.GetAlternates(4).FirstOrDefault(a => grammar.Resolve(a.Text) is { Called: true }) is { } other)
                    (text, confidence) = (other.Text, SpeechRecognitionConfidence.Rejected);
                else if (grammar.Resolve(text) == null && e.Result.GetAlternates(4).FirstOrDefault(a => grammar.Resolve(a.Text) != null) is { } near)
                    (text, confidence) = (near.Text, confidence == SpeechRecognitionConfidence.Rejected ? confidence : SpeechRecognitionConfidence.Low);
                CaptureRequests.Notify(() => { if (IsCurrent(active)) { Raw?.Invoke(text, confidence); Catch(text, confidence, length); } });
            }
            void OnEnd(SpeechContinuousRecognitionSession _, SpeechContinuousRecognitionCompletedEventArgs e) => OnCompleted(active, e.Status);
            active.Session.ResultGenerated += OnResult;
            active.Session.Completed += OnEnd;
            active.Detach = () => { active.Session.ResultGenerated -= OnResult; active.Session.Completed -= OnEnd; };
            if (Trace != null)
            {
                active.Recognizer.StateChanged += (_, e) => Trace?.Invoke("estado " + e.State);
                active.Recognizer.RecognitionQualityDegrading += (_, e) => Trace?.Invoke("qualidade " + e.Problem);
            }
            await active.Session.StartAsync().AsTask(token).WaitAsync(OpenLimit, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Listening = true;
            // Só agora o tempo do pedido começa: a carga da primeira vez não pode gastá-lo.
            CaptureRequests.Notify(() => { if (IsCurrent(active) && Awake && _opening) Attend("Pode falar"); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Uma renovação interrompida por outro início não derruba a escuta: quem pediu depois decide.
            if (!_requests.Wanted) StopCore();
        }
        catch (Exception e)
        {
            Log.Write(e);
            Fail(token, SpeechHelp.Explain(e));
            StopCore();
        }
        finally
        {
            Release(next);
            Preparing = false;
            _requests.Gate.Release();
            NotifyChanged();
        }
    }

    void Fail(CancellationToken token, (string Message, SpeechFix Fix) problem)
    {
        if (!_requests.Current(token)) return;
        (Error, Fix) = problem;
        _requests.Failed(token);
        CaptureRequests.Notify(() => Stumble(problem.Message));
    }

    /// <summary>A escuta caiu: avisa quem estava falando e, em "Escutar sempre", tenta de novo daqui a pouco.</summary>
    void Stumble(string? message)
    {
        bool waiting = Awake;
        Drop();
        if (waiting && message != null) { Heard = ""; Say("Não consegui ouvir", message); }
        // Fone desligado e religado é o caso comum. Pacote de fala que falta não aparece sozinho.
        if (Settings.Current.OrbAlways && Settings.Current.IsOn("orb") && !_asleep && Fix != SpeechFix.InstallLanguage)
        {
            _retryT.Interval = TimeSpan.FromSeconds(RetrySeconds[Math.Min(_tries++, RetrySeconds.Length - 1)]);
            _retryT.Start();
        }
        SyncWatch();
        Changed?.Invoke();
    }

    bool IsCurrent(Recognition active) => ReferenceEquals(active, _recognition) && _requests.Current(active.Token);

    void NotifyChanged() => CaptureRequests.Notify(() => { SyncWatch(); Changed?.Invoke(); });

    void OnCompleted(Recognition active, SpeechRecognitionResultStatus status)
    {
        CaptureRequests.Notify(() =>
        {
            if (!IsCurrent(active)) return;
            Listening = false;
            // O Windows encerra a sessão depois de um tempo de silêncio: quem escuta sempre recomeça.
            if (status == SpeechRecognitionResultStatus.TimeoutExceeded) { _ = StartAsync(); return; }
            Log.Write("orb: a sessão terminou em " + status);
            var problem = SpeechHelp.Explain(status);
            if (problem is { } p) (Error, Fix) = p;
            _ = StopAsync();
            Stumble(problem?.Message);
        });
    }

    internal Task StopAsync() => StopRequestedAsync(false);
    public Task ShutdownAsync()
    {
        if (_attached) { _attached = false; Settings.ChangedKind -= OnSettings; Svc.Contacts.Changed -= Sync; }
        Drop();
        _retryT.Stop(); _watchT.Stop();
        Ear.Run(false);
        _level?.Dispose(); _level = null;
        return StopRequestedAsync(true);
    }

    async Task StopRequestedAsync(bool shutdown)
    {
        var token = _requests.Request(false, shutdown);
        NotifyChanged();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        try { if (_requests.Current(token)) StopCore(); }
        finally { _requests.Gate.Release(); NotifyChanged(); }
    }

    void StopCore()
    {
        var active = _recognition;
        _recognition = null;
        Listening = false;
        Release(active);
    }

    /// <summary>
    /// Fecha o microfone descartando o reconhecedor (medido: 3 ms). O StopAsync da sessão não serve: quando ela emudeceu,
    /// ele nunca volta e o microfone ficava aberto até o prazo.
    /// </summary>
    static void Release(Recognition? session)
    {
        if (session == null) return;
        _ = Task.Run(() =>
        {
            try
            {
                session.Detach?.Invoke();
                // Descartar não devolve as frases compiladas (medido: uns 30 MB que esperavam a coleta de lixo, que parado quase não vem).
                foreach (var list in session.Recognizer.Constraints.OfType<SpeechRecognitionListConstraint>()) list.Commands.Clear();
                session.Recognizer.Constraints.Clear();
            }
            catch (Exception e) { Log.Write(e); }
            try { session.Recognizer.Dispose(); } catch (Exception e) { Log.Write(e); }
        });
    }

    /// <summary>
    /// Pede ao Windows o pacote de fala em português. O download é do próprio Windows (DISM), numa janela que mostra o
    /// andamento, depois que o usuário aceita o pedido de administrador.
    /// </summary>
    public async Task InstallLanguageAsync()
    {
        if (Installing) return;
        Installing = true;
        NotifyChanged();
        try
        {
            string dism = Path.Combine(Environment.SystemDirectory, "dism.exe");
            var ask = new System.Diagnostics.ProcessStartInfo(dism, $"/Online /Add-Capability /CapabilityName:{SpeechHelp.Capability}") { UseShellExecute = true, Verb = "runas" };
            // Fora da thread da ilha: a chamada só volta quando o usuário responde ao pedido de administrador.
            using var setup = await Task.Run(() => System.Diagnostics.Process.Start(ask)).ConfigureAwait(false);
            if (setup == null) return;
            await setup.WaitForExitAsync().ConfigureAwait(false);
            Log.Write($"orb: instalação do pacote de fala terminou com {setup.ExitCode}");
            (Error, Fix) = setup.ExitCode switch
            {
                0 => ((string?)null, SpeechFix.None),
                3010 => ("Pacote de fala instalado. Reinicie o computador para usar o Orb.", SpeechFix.None),
                _ => ("O Windows não conseguiu baixar o pacote de fala. Confira a internet e tente de novo.", SpeechFix.InstallLanguage)
            };
            if (Error == null) CaptureRequests.Notify(Sync);
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }     // recusou o pedido de administrador
        catch (Exception e)
        {
            Log.Write(e);
            (Error, Fix) = ("Não foi possível iniciar a instalação do pacote de fala.", SpeechFix.InstallLanguage);
        }
        finally { Installing = false; NotifyChanged(); }
    }
}

/// <summary>Nível do microfone padrão, sem abrir captura nem ler som: é o mesmo medidor do painel de som do Windows.</summary>
sealed class MicLevel : IDisposable
{
    readonly NAudio.CoreAudioApi.MMDevice _device;
    MicLevel(NAudio.CoreAudioApi.MMDevice device) => _device = device;

    public static MicLevel? Open()
    {
        try
        {
            using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            return new(en.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Console));
        }
        catch { return null; }      // sem microfone: o próprio reconhecedor avisa
    }

    /// <summary>0 a 1; 0 também quando o aparelho some no meio.</summary>
    public float Peak { get { try { return _device.AudioMeterInformation.MasterPeakValue; } catch { return 0; } } }

    public void Dispose() { try { _device.Dispose(); } catch { } }

    /// <summary>
    /// O reconhecedor do Windows está puxando o microfone? É o sinal certo da surdez: a sessão surda diz que está ouvindo,
    /// mas o fluxo dela parou. null = não deu para saber.
    /// </summary>
    internal static bool? Flowing()
    {
        try
        {
            bool? flowing = null;
            var ids = System.Diagnostics.Process.GetProcessesByName("SpeechRuntime").Select(p => { using (p) return (uint)p.Id; }).ToHashSet();
            if (ids.Count == 0) return null;
            using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            foreach (var device in en.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active))
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                        using (var session = sessions[i])
                            if (ids.Contains(session.GetProcessID))
                                flowing = flowing == true || session.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive;
                }
            return flowing;
        }
        catch (Exception) { return null; }
    }
}

/// <summary>
/// Decide quando renovar a escuta: nível parado no mesmo valor por <see cref="Still"/> leituras seguidas, com a sessão
/// já velha. Voz e ruído nunca repetem o valor, então isto não corta uma frase no meio. Sem esse sinal, a sessão ainda é
/// trocada por idade: na primeira pausa depois de <see cref="Old"/>, ou de qualquer jeito em <see cref="Oldest"/>.
/// Pura, para o runner.
/// </summary>
public struct MicStall
{
    internal const int Still = 5;            // 1 s a cada 200 ms
    internal const long MinAge = 5000, Oldest = 180_000;
    /// <summary>O harness encurta para não esperar.</summary>
    internal static long Old = 45_000;
    internal const float Hush = .03f;        // abaixo disto ninguém está falando perto do microfone
    float _last;
    int _same, _quiet;
    public MicStall() { _last = -1; _same = _quiet = 0; }
    /// <summary>O nível parou no mesmo valor: silêncio puro ou uma sessão surda.</summary>
    public readonly bool Frozen => _same >= Still;

    /// <param name="busy">Atendendo um pedido: a troca por idade espera.</param>
    public bool Step(long age, float peak, bool busy = false)
    {
        _same = peak == _last ? _same + 1 : 0;
        _quiet = peak < Hush ? _quiet + 1 : 0;
        _last = peak;
        return age >= MinAge && Frozen || !busy && (age >= Oldest || age >= Old && _quiet >= Still);
    }
}
