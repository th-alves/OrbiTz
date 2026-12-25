using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace TzOrbity;

public enum WhatsAppPick
{
    /// <summary>O Enviar da conversa foi apertado e o campo esvaziou.</summary>
    Sent,
    /// <summary>Mais de um resultado: a pessoa precisa dizer quem é.</summary>
    Several,
    /// <summary>Não foi enviada, mas a conversa pelo número abriu com o texto pronto.</summary>
    Opened,
    /// <summary>Ninguém com esse nome.</summary>
    None,
    /// <summary>A pessoa desistiu antes do envio.</summary>
    Cancelled,
    /// <summary>A tela não apareceu, ou mudou: nada foi enviado.</summary>
    Unseen,
    /// <summary>A conversa abriu com o texto, mas o envio não se confirmou: pode ter ficado no campo.</summary>
    Unsure
}

/// <summary>O que aconteceu e, em <see cref="WhatsAppPick.Several"/>, os nomes que apareceram.</summary>
/// <param name="Name">Quem recebeu, como está no WhatsApp.</param>
public sealed record WhatsAppFound(WhatsAppPick Pick, IReadOnlyList<string> Rows, string Name = "");

/// <summary>
/// Envia pela tela "Enviar mensagem para" do WhatsApp, que o link sem número abre, pela mesma via dos leitores de tela: escreve
/// o nome na busca, marca a pessoa e aperta o botão. Esse botão só abre a conversa com o texto no campo; o que envia é o
/// Enviar da conversa, apertado depois de conferir a pessoa e o texto. O WhatsApp fica atrás das outras janelas enquanto isso. Só envia quando não há
/// dúvida de quem é. O WhatsApp não promete essa tela a ninguém: se ela mudar, nada é enviado e a ilha avisa.
/// <para>Lê apenas os nomes que essa busca devolve; as conversas ficam fora.</para>
/// </summary>
static class WhatsAppSearch
{
    /// <summary>Encerrado, o WhatsApp ainda carrega a página e as conversas antes de atender o link.</summary>
    static readonly TimeSpan ColdLimit = TimeSpan.FromSeconds(50);
    const int Insist = 5000;        // página pronta há este tempo (ms) e nada da tela: o link se perdeu na abertura
    static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(20), FindLimit = TimeSpan.FromSeconds(4), ChatLimit = TimeSpan.FromSeconds(10), SendLimit = TimeSpan.FromSeconds(6);
    static readonly SemaphoreSlim Turn = new(1, 1);

    /// <param name="find">O que escrever na busca.</param>
    /// <param name="exact">O resultado escolhido pela pessoa entre vários; null = decidir pelo nome.</param>
    /// <param name="text">O texto, para conferir na conversa.</param>
    /// <param name="open">Abre o link com o texto.</param>
    /// <param name="press">false faz tudo menos apertar o botão, e fecha a tela (harness).</param>
    public static Task<WhatsAppFound> RunAsync(string find, string? exact, string text, Action open, CancellationToken token, bool press = true) => Task.Run(async () =>
    {
        // Um envio por vez: dois pedidos dividiriam a mesma tela.
        try { await Turn.WaitAsync(token); } catch (OperationCanceledException) { return new WhatsAppFound(WhatsAppPick.Cancelled, Array.Empty<string>()); }
        var back = new Backstage();
        var ours = new Holder();
        try { return await Run(find, exact, text, open, ours, press, token); }
        catch (OperationCanceledException) { Close(ours.Dialog); return new WhatsAppFound(WhatsAppPick.Cancelled, Array.Empty<string>()); }
        finally { await back.LeaveAsync(); Turn.Release(); }
    });

    /// <summary>A tela que este pedido abriu: só ela pode ser fechada daqui.</summary>
    sealed class Holder { public AutomationElement? Dialog; }

    static async Task<WhatsAppFound> Run(string find, string? exact, string text, Action open, Holder ours, bool press, CancellationToken token)
    {
        static WhatsAppFound Only(WhatsAppPick pick) => new(pick, Array.Empty<string>());
        // Onde parou, sem nomes nem texto: é o que ajuda quando o WhatsApp mudar.
        static WhatsAppFound Lost(string where) { Log.Write("whatsapp: " + where); return Only(WhatsAppPick.Unseen); }
        WhatsAppFound GiveUp(WhatsAppFound why) { Close(ours.Dialog); return why; }

        // Um pedido novo troca o campo da tela que já estava aberta. Mexer no antigo mandaria o texto errado.
        string? before = Try(() => Chooser()) is { } old ? Id(old.Box) : null;
        bool cold = !WhatsApp.Running(), again = false;
        long ready = 0;
        open();
        (AutomationElement Dialog, AutomationElement Box)? found = null;
        for (long end = Environment.TickCount64 + (long)(cold ? ColdLimit : OpenLimit).TotalMilliseconds; found == null; await Task.Delay(100, token))
        {
            if (Environment.TickCount64 > end) return Lost("a tela de envio não apareceu" + (ready == 0 ? "; a página não carregou" : "") + (cold ? "; estava encerrado" : ""));
            found = Try<(AutomationElement Dialog, AutomationElement Box)?>(() => Chooser() is { } now && Id(now.Box) != before && Text(now.Box).Length == 0 && Rows(now.Dialog).Count > 0 ? now : null);
            if (found != null || again) continue;
            if (ready == 0) ready = Try(() => Loaded()) ? Environment.TickCount64 : 0;
            else if (Environment.TickCount64 - ready > Insist && Try(() => Chooser()) == null) { again = true; open(); }
        }
        var (dialog, box) = found.Value;
        ours.Dialog = dialog;
        List<string> names = new(), doubt = new();
        int pick = -1;
        string typed = "";
        foreach (var (query, sure) in WhatsApp.Queries(find))
        {
            typed = query;
            if (!Try(() => { ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(query); return true; })) return GiveUp(Lost("a busca não aceitou o nome"));
            if (await Listed(dialog, token) is not { } rows) return GiveUp(Lost("a lista não parou de mudar"));
            names = rows;
            pick = exact != null ? names.Count(n => n == exact) == 1 ? names.IndexOf(exact) : -1 : sure ? Choose(names, query) : -1;
            if (pick >= 0) break;
            // Só quem começa pelo que foi dito interrompe a procura: um grupo com o nome no meio não é a pessoa.
            var close = Close(names, query);
            if (close.Count > 0) { doubt = close; if (exact == null) break; }
            else if (doubt.Count == 0 && sure) doubt = names;
        }
        if (pick < 0) return GiveUp(doubt.Count == 0 ? Only(WhatsAppPick.None) : new(WhatsAppPick.Several, doubt));

        var buttons = Try(() => Buttons(dialog).Select(Id).ToHashSet());
        if (buttons == null) return GiveUp(Lost("os botões não foram lidos"));
        bool marked = Try(() =>
        {
            // Alguém pode ter mexido na tela enquanto a lista parava.
            var rows = Rows(dialog);
            if (Text(box) != typed || !rows.Select(r => r.Current.Name).SequenceEqual(names) || rows.Any(On)) return false;
            ((TogglePattern)rows[pick].GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            return true;
        });
        // O botão de enviar só existe com alguém marcado: é o único que nasce agora, em qualquer idioma.
        AutomationElement? send = null;
        for (int i = 0; marked && send == null && i < 15; i++)
        {
            await Task.Delay(100, token);
            send = Try(() =>
            {
                var born = Buttons(dialog).Where(b => !buttons.Contains(Id(b))).ToList();
                var on = Rows(dialog).Where(On).ToList();
                return born.Count == 1 && born[0].Current.IsEnabled && on.Count == 1 && on[0].Current.Name == names[pick] ? born[0] : null;
            });
        }
        if (send == null) return GiveUp(Lost(marked ? "o botão de enviar não apareceu" : "a pessoa não pôde ser marcada"));
        token.ThrowIfCancellationRequested();
        if (!press) return GiveUp(new(WhatsAppPick.Sent, names, names[pick]));

        if (!Try(() => { ((InvokePattern)send.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; })) return GiveUp(Lost("o botão da busca não respondeu"));
        WhatsAppFound Unsure(string where) { Log.Write("whatsapp: " + where); return new(WhatsAppPick.Unsure, names, names[pick]); }
        // A conversa abre com o texto no campo. Só vale a dessa pessoa, com esse texto. A tela da busca pode demorar a sumir.
        AutomationElement? field = null;
        for (long end = Environment.TickCount64 + (long)ChatLimit.TotalMilliseconds; field == null; await Task.Delay(100, CancellationToken.None))
        {
            if (Environment.TickCount64 > end)
            {
                if (Trace is { } trace) Try(() => { trace(Field(names[pick], null) is { } other ? Text(other) : null, text); return true; });
                return Unsure("a conversa não abriu com o texto");
            }
            field = Try(() => Field(names[pick], text));
        }
        static int Lines(string s) => s.Split('\n', '\r').Count(l => l.Trim().Length > 0);
        Joined = Try(() => Text(field)) is { } shown && Lines(shown) < Lines(text);
        if (Joined) Log.Write("whatsapp: o campo juntou as linhas do texto");
        if (!Try(() =>
        {
            if (SendButton(field) is not { } go || !Holds(field, text)) return false;
            ((InvokePattern)go.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            return true;
        })) return Unsure("o Enviar da conversa não respondeu");
        // Enviar esvazia o campo: é a prova de que foi.
        for (long end = Environment.TickCount64 + (long)SendLimit.TotalMilliseconds; Environment.TickCount64 < end; await Task.Delay(100, CancellationToken.None))
            if (Try(() => Text(field).Trim().Length == 0 ? "vazio" : null) != null) return new(WhatsAppPick.Sent, names, names[pick]);
        return Unsure("o campo da conversa não esvaziou");
    }

    /// <summary>No último envio, o campo da conversa perdeu as quebras de linha: o que o modo de teste confere.</summary>
    internal static bool Joined { get; private set; }
    /// <summary>Só no modo de teste: o que o campo mostrou e o texto esperado, quando não bateram.</summary>
    internal static Action<string?, string>? Trace { get; set; }

    /// <summary>Os nomes da lista depois que ela para: ela muda uns 0,3 s depois do texto. null = não parou.</summary>
    static async Task<List<string>?> Listed(AutomationElement dialog, CancellationToken token)
    {
        List<string>? names = null;
        int still = 0;
        for (long end = Environment.TickCount64 + (long)FindLimit.TotalMilliseconds; still < 4 && Environment.TickCount64 < end;)
        {
            await Task.Delay(200, token);
            var now = Try(() => Rows(dialog).Select(r => r.Current.Name).ToList());
            still = now != null && names != null && now.SequenceEqual(names) ? still + 1 : 0;
            names = now;
        }
        return still < 4 ? null : names;
    }

    /// <summary>Os resultados que começam pelo que foi dito, os mais curtos primeiro.</summary>
    internal static List<string> Close(IEnumerable<string> rows, string said)
    {
        string want = OrbGrammar.Plain(said);
        return want.Length == 0 ? new() : rows.Where(r => (OrbGrammar.Plain(r) + " ").StartsWith(want + " ", StringComparison.Ordinal)).OrderBy(r => r.Length).ToList();
    }

    /// <summary>O campo da conversa desta pessoa, já com o texto. O nome dele termina com o da pessoa: "Digite uma mensagem para Maria".</summary>
    /// <param name="text">null = com qualquer texto.</param>
    static AutomationElement? Field(string row, string? text)
    {
        if (Page() is not { } page) return null;
        foreach (AutomationElement field in AutomationElement.FromHandle(page).FindAll(TreeScope.Descendants, Of(ControlType.Edit)))
            if (Names(field.Current.Name, row) && (text == null || Holds(field, text))) return field;
        return null;
    }

    /// <summary>
    /// O rótulo do campo termina com o nome desta linha? A linha pode ter mais coisas depois do nome (o recado, "(você)"), e o
    /// rótulo tem outras antes: vale o fim de um ser o começo da outra.
    /// </summary>
    internal static bool Names(string label, string row)
    {
        string end = " " + OrbGrammar.Plain(label);
        var words = OrbGrammar.Plain(row).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Nome só de emoji não sobra em letras: compara como está.
        if (words.Length == 0) return row.Trim().Length > 0 && label.TrimEnd().EndsWith(row.Trim(), StringComparison.Ordinal);
        return Enumerable.Range(1, words.Length).Any(n => end.EndsWith(" " + string.Join(' ', words.Take(n)), StringComparison.Ordinal));
    }

    /// <summary>O campo tem este texto? Quebras de linha e emojis podem voltar diferentes: compara letras e números.</summary>
    static bool Holds(AutomationElement field, string text)
    {
        string now = Text(field), want = OrbGrammar.Plain(text);
        return want.Length > 0 ? OrbGrammar.Plain(now) == want : now.Trim().Length > 0;
    }

    /// <summary>O Enviar é o último botão da barra, à direita do campo. Com o campo vazio, no lugar dele fica o microfone.</summary>
    static AutomationElement? SendButton(AutomationElement field)
    {
        double right = field.Current.BoundingRectangle.Right;
        var bar = field;
        for (int i = 0; i < 4 && (bar = TreeWalker.ControlViewWalker.GetParent(bar)) != null; i++)
        {
            var after = Buttons(bar).Where(b => b.Current.BoundingRectangle.Left >= right - 1).ToList();
            if (after.Count > 0) return after.MaxBy(b => b.Current.BoundingRectangle.Left) is { Current.IsEnabled: true } last ? last : null;
        }
        return null;
    }

    /// <summary>
    /// Qual resultado é a pessoa; -1 = em dúvida. O nome igual vale; senão, só um resultado sozinho que comece pelo que foi
    /// dito ou, com nome e sobrenome, o único que começa por eles. Um grupo "Família da Maria" nunca é a Maria. A linha
    /// pode trazer o recado depois do nome.
    /// </summary>
    internal static int Choose(IReadOnlyList<string> rows, string said)
    {
        string want = OrbGrammar.Plain(said);
        if (want.Length == 0) return -1;
        var names = rows.Select(OrbGrammar.Plain).ToList();
        int Only(Func<string, bool> fits) => names.Count(fits) == 1 ? names.FindIndex(n => fits(n)) : -1;
        if (names.Contains(want)) return Only(n => n == want);
        return names.Count == 1 || want.Contains(' ') ? Only(n => n.StartsWith(want + " ", StringComparison.Ordinal)) : -1;
    }

    static T? Try<T>(Func<T?> read)
    {
        try { return read(); }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException or ArgumentException or System.ComponentModel.Win32Exception) { return default; }
    }

    static PropertyCondition Of(ControlType type) => new PropertyCondition(AutomationElement.ControlTypeProperty, type);
    static string Id(AutomationElement e) => string.Join('.', e.GetRuntimeId());
    static string Text(AutomationElement box) => ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    static bool On(AutomationElement row) => ((TogglePattern)row.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;

    /// <summary>As linhas da lista. Cada uma tem dentro uma caixa sem nome, que não conta.</summary>
    static List<AutomationElement> Rows(AutomationElement dialog) =>
        dialog.FindAll(TreeScope.Descendants, Of(ControlType.CheckBox)).Cast<AutomationElement>().Where(r => r.Current.Name.Length > 0).ToList();
    static IEnumerable<AutomationElement> Buttons(AutomationElement dialog) => dialog.FindAll(TreeScope.Descendants, Of(ControlType.Button)).Cast<AutomationElement>();

    /// <summary>Fecha a tela sem enviar: o primeiro botão dela é o X.</summary>
    static void Close(AutomationElement? dialog) => Try(() =>
    {
        if (dialog != null && Buttons(dialog).FirstOrDefault() is { } x) ((InvokePattern)x.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        return true;
    });

    /// <summary>A tela "Enviar mensagem para": a janela interna que tem um campo de busca e linhas de marcar.</summary>
    static (AutomationElement Dialog, AutomationElement Box)? Chooser()
    {
        if (Page() is not { } page) return null;
        foreach (AutomationElement dialog in AutomationElement.FromHandle(page).FindAll(TreeScope.Descendants, Of(ControlType.Window)))
            if (dialog.FindFirst(TreeScope.Descendants, Of(ControlType.Edit)) is { } box) return (dialog, box);
        return null;
    }

    /// <summary>A página já mostra as conversas: o campo de busca delas existe.</summary>
    static bool Loaded() => Page() is { } page && AutomationElement.FromHandle(page).FindFirst(TreeScope.Descendants, Of(ControlType.Edit)) != null;

    /// <summary>A página do WhatsApp: a janela do navegador embutido que o aplicativo da Meta abriu.</summary>
    static IntPtr? Page()
    {
        foreach (var (h, pid) in Windows("Chrome_WidgetWin_1"))
            if (Try(() => IsPage(pid))) return h;
        return null;
    }

    static bool IsPage(int pid)
    {
        using var view = Process.GetProcessById(pid);
        if (view.ProcessName != "msedgewebview2") return false;
        var info = new long[6];     // PROCESS_BASIC_INFORMATION; o último campo é o processo que o abriu
        return NtQueryInformationProcess(view.Handle, 0, info, info.Length * sizeof(long), out _) == 0 && IsWhatsApp((int)info[5]);
    }

    static bool IsWhatsApp(int pid)
    {
        using var app = Process.GetProcessById(pid);
        return app.MainModule?.FileName.Contains("5319275A.WhatsAppDesktop_", StringComparison.OrdinalIgnoreCase) == true;
    }

    static IEnumerable<(IntPtr Window, int Pid)> Windows(string cls)
    {
        for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, cls, null))
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            yield return (h, (int)pid);
        }
    }

    /// <summary>
    /// Tira o WhatsApp da frente. O link sempre o traz, e a página dele pega o foco mais de uma vez: a cada vez ele vai para
    /// trás das outras janelas e o foco volta a quem estava usando. Numa tarefa própria, porque ler a tela dele demora. Se a
    /// pessoa já estava com ele na frente, nada muda.
    /// </summary>
    sealed class Backstage
    {
        readonly bool _front, _shown;
        readonly IntPtr _before = Native.GetForegroundWindow();
        readonly Task _watch = Task.CompletedTask;
        IntPtr _main, _other;
        int _taken, _minimized;
        volatile bool _leaving;

        public Backstage()
        {
            Find();
            _front = InFront();
            _shown = _main != IntPtr.Zero && IsWindowVisible(_main) && !IsIconic(_main);
            if (!_front) _watch = Task.Run(Watch);
        }

        void Find()
        {
            if (_main == IntPtr.Zero)
                _main = Windows("WinUIDesktopWin32WindowClass").FirstOrDefault(w => Try(() => IsWhatsApp(w.Pid))).Window;
        }

        /// <summary>O foco pode estar na janela dele ou na da página dentro dela.</summary>
        bool InFront()
        {
            IntPtr now = Native.GetForegroundWindow();
            if (now == IntPtr.Zero || now == _other) return false;
            if (now == _main) return true;
            Native.GetWindowThreadProcessId(now, out uint pid);
            if (Try(() => IsPage((int)pid))) return true;
            _other = now;       // evita perguntar de novo a cada volta
            return false;
        }

        async Task Watch()
        {
            long end = 0;
            // Depois de fechar a tela ele ainda pega o foco uma vez: vigia mais um pouco.
            while (end == 0 || Environment.TickCount64 < end)
            {
                if (_leaving && end == 0) end = Environment.TickCount64 + 600;
                Find();
                if (_main != IntPtr.Zero && _taken < 20 && InFront()) Return();
                await Task.Delay(10);
            }
        }

        void Return()
        {
            _taken++;
            Behind();       // some da vista antes mesmo de o foco voltar
            if (_before != IntPtr.Zero && (Native.SetForegroundWindow(_before) || Borrow()) && !InFront()) return;
            // O Windows negou. Minimizar também devolve o foco; mas minimizado ele para de desenhar, e a tela de envio nem
            // aparece (medido): por isso volta logo, sem foco.
            if (++_minimized > 3) return;
            ShowWindow(_main, 6);       // SW_MINIMIZE
            for (int i = 0; i < 40 && (!IsIconic(_main) || InFront()); i++) Thread.Sleep(10);
            ShowWindow(_main, 4);       // SW_SHOWNOACTIVATE
            Behind();
        }

        /// <summary>O Windows só deixa quem está na frente passar a frente adiante: por um instante, a vez dele é a nossa.</summary>
        bool Borrow()
        {
            uint theirs = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _), ours = GetCurrentThreadId();
            if (theirs == 0 || theirs == ours || !AttachThreadInput(ours, theirs, true)) return false;
            try { return Native.SetForegroundWindow(_before); }
            finally { AttachThreadInput(ours, theirs, false); }
        }

        void Behind() => SetWindowPos(_main, 1, 0, 0, 0, 0, 0x4013);     // HWND_BOTTOM; sem mover, redimensionar, ativar nem esperar

        /// <summary>Quem não estava aberto não fica aberto: volta minimizado. A janela que já estava atrás das outras fica lá.</summary>
        public async Task LeaveAsync()
        {
            _leaving = true;
            await _watch;
            if (!_front && !_shown && _taken > 0 && !InFront()) ShowWindow(_main, 7);       // SW_SHOWMINNOACTIVE
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr process, int kind, long[] info, int size, out int read);
}
