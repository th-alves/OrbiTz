using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>
/// Observabilidade local: as exceções do app viravam só um txt que ninguém lê, e um erro engolido pelo
/// handler global podia degradar a ilha em silêncio (foi assim que um Math.Clamp abortava o quadro).
/// Aqui elas viram contadores agrupados por assinatura, últimos casos e um relatório copiável.
/// </summary>
public static class Diagnostics
{
    public sealed record Entry(DateTime At, string Signature, string Detail)
    {
        public string[] Frames { get; init; } = Array.Empty<string>();
    }

    const int Cap = 40;
    static readonly List<Entry> _items = new();
    static readonly Dictionary<string, int> _counts = new();
    static readonly object _lock = new();
    static readonly DateTime _start = DateTime.Now;

    public static long Errors { get; private set; }
    public static TimeSpan Uptime => DateTime.Now - _start;

    /// <summary>Mesma assinatura repetida: algo está quebrado de verdade, não foi um caso isolado.</summary>
    public static event Action<string, int>? Recurring;

    /// <summary>Repetições da mesma assinatura que viram aviso na ilha.</summary>
    public const int RecurringThreshold = 3;

    /// <summary>Assinaturas que já avisaram nesta sessão (um aviso por problema, não um por erro).</summary>
    static readonly HashSet<string> _warned = new();

    static string FrameName(MethodBase method)
    {
        var type = method.DeclaringType!;
        // Métodos async são compilados em uma classe aninhada <Método>d__N.
        int end = type.Name.IndexOf('>');
        if (method.Name == "MoveNext" && type.DeclaringType is { } owner
            && type.Name.StartsWith('<') && end > 1)
            return $"{owner.Name}.{type.Name[1..end]}";
        return $"{type.Name}.{method.Name}";
    }

    public static void Record(Exception e)
    {
        string? alert = null; int alertCount = 0;
        try
        {
            var root = e.GetBaseException();
            string context = ReferenceEquals(root, e) ? "" : $"{e.Message} · ";
            string sig = Short(Sanitize($"{context}{root.GetType().Name}: {root.Message}"));
            // Só nomes de métodos do app. Não exporta argumentos nem caminhos dos símbolos.
            var frames = new System.Diagnostics.StackTrace(root.StackTrace == null ? e : root, false).GetFrames()
                .Select(f => f.GetMethod())
                .Where(m => m?.DeclaringType?.Assembly == typeof(Diagnostics).Assembly)
                .Take(4).Select(m => FrameName(m!)).ToArray();
            lock (_lock)
            {
                Errors++;
                int n = _counts[sig] = _counts.TryGetValue(sig, out var c) ? c + 1 : 1;
                _items.Insert(0, new Entry(DateTime.Now, sig, Sanitize(e.ToString())) { Frames = frames });
                if (_items.Count > Cap) _items.RemoveAt(Cap);
                // Um caso isolado (dispositivo removido, arquivo em uso) não merece interromper o usuário;
                // a repetição da mesma assinatura, sim.
                if (n >= RecurringThreshold && _warned.Add(sig)) { alert = sig; alertCount = n; }
            }
        }
        catch { /* diagnóstico nunca pode derrubar o app */ }
        if (alert != null)
            try { Recurring?.Invoke(alert, alertCount); } catch { /* aviso é aviso, não pode falhar */ }
    }

    static string Short(string s) => s.Length <= 110 ? s : s[..110] + "…";

    /// <summary>Assinaturas mais frequentes (mais casos primeiro).</summary>
    public static IReadOnlyList<(string Signature, int Count)> Top(int max = 8)
    {
        lock (_lock) return _counts.OrderByDescending(kv => kv.Value).Take(max).Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public static IReadOnlyList<Entry> Recent(int max = 8)
    {
        lock (_lock) return _items.Take(max).ToList();
    }

    public static void Clear()
    {
        lock (_lock) { _items.Clear(); _counts.Clear(); _warned.Clear(); Errors = 0; }
    }

    /// <summary>Texto pronto para colar numa issue (sem caminhos do perfil do usuário).</summary>
    public static string Report()
    {
        var sb = new StringBuilder();
        var s = Settings.Current;
        sb.AppendLine($"TzOrbity {Version()} · Windows {Environment.OSVersion.Version} · .NET {Environment.Version}");
        sb.AppendLine($"sessão há {Uptime:h\\:mm\\:ss} · erros {Errors}");
        sb.AppendLine($"estilo {s.Style}/{s.Look} · animação {s.IslandAnim}/{s.MotionIntensity} · sombra {s.WindowShadow}");
        sb.AppendLine($"tamanhos {s.ExpandedWidth:0}x{s.ExpandedHeight:0} / {s.CollapsedWidth:0}x{s.CollapsedHeight:0} · módulos {Modules.All.Count(m => s.IsOn(m.Id))}/{Modules.All.Length}"
            + (Modules.All.Where(m => !s.IsOn(m.Id)).Select(m => m.Id).ToList() is { Count: > 0 } off ? $" (desligados: {string.Join(", ", off)})" : ""));
        if (IslandWindow.Instance is { } ilha)
        {
            sb.AppendLine(ilha.Describe());
            sb.AppendLine("diagnóstico da ilha: " + ilha.Health().Text);
        }
        sb.AppendLine(MotionStats.Line());
        sb.AppendLine(Perf.Line());
        sb.AppendLine($"tracks ativas {MotionEngine.ActiveCount}" + (Eco.Active ? $" · economia ligada ({Eco.Reason})" : ""));
        sb.AppendLine("modo jogo: " + Game.Line());
        sb.AppendLine($"avisos: do Windows {Svc.WinNotifs.Status}; na ilha {(Hub.HoldReason() is { Length: > 0 } why ? "segurados, " + why : "aparecem")}; retidos {Hub.HeldCount}; recebidos {Hub.Inbox.Count}");
        if (Health.All.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("— serviços —");
            foreach (var w in Health.All) sb.AppendLine(w.Summary(DateTime.Now));
        }
        sb.AppendLine();
        sb.AppendLine("— erros agrupados —");
        var top = Top(10);
        if (top.Count == 0) sb.AppendLine("nenhum");
        foreach (var (sig, n) in top) sb.AppendLine($"{n,3}x {sig}");
        var recent = Recent(3);
        if (recent.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("— últimos detalhes —");
            foreach (var e in recent)
            {
                sb.AppendLine($"[{e.At:HH:mm:ss}] {e.Signature}");
                foreach (var method in e.Frames) sb.AppendLine($"    em {method}");
            }
        }
        return Sanitize(sb.ToString());
    }

    /// <summary>
    /// Onde o relatório pode ser entregue ao autor. **Um só lugar** para trocar quando o projeto deixar de
    /// ser público (a issue some junto com o repositório público).
    /// </summary>
    public const string IssueUrl = "https://github.com/th-alves/TzOrbity/issues/new";

    /// <summary>
    /// Caminho mais curto entre o erro e o autor sem telemetria: uma issue já preenchida. Nada é enviado
    /// sozinho — o usuário confere e clica em enviar no navegador.
    /// </summary>
    public static string OpenIssueUrl(string report)
    {
        const int Max = 5000;   // acima disso a URL vira recusada pelo navegador/servidor
        var body = report.Length > Max ? report[..Max] + "\n…" : report;
        return $"{IssueUrl}?title={Uri.EscapeDataString($"Erro no TzOrbity {Version()}")}&body={Uri.EscapeDataString(body)}";
    }

    /// <summary>
    /// Aviso sobre uma resposta ofensiva ou imprópria da IA (exigência da Microsoft Store). O texto da resposta não vai no
    /// endereço: a página é pública, e quem avisa decide o que colar nela.
    /// </summary>
    public static string AiReportUrl()
    {
        const string body = "O que o Orb respondeu:\n\n\nO que há de errado:\n\n\n(Esta página é pública. Não inclua dados pessoais.)";
        return $"{IssueUrl}?title={Uri.EscapeDataString("Resposta imprópria da IA do Orb")}&body={Uri.EscapeDataString($"{body}\n\nTzOrbity {Version()}")}";
    }

    static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    static Regex Pattern(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);

    /// <summary>Entre aspas sai tudo de uma vez, com espaços. Um apóstrofo no meio do nome (O'Brien) não fecha.</summary>
    static readonly Regex Quoted = Pattern(
        @"(?<![\p{L}\p{N}])(?<open>[""'])(?<inner>(?:[a-z]:[\\/]|\\\\|//|[a-z][a-z0-9+.-]+://|(?:file|whatsapp|mailto|tel):)[^\r\n]*?)(?<close>\k<open>)(?![\p{L}\p{N}])");

    /// <summary>Arquivos, conversas, e-mails e telefones: podem ter espaços, então vai até o fim da linha ou um separador.</summary>
    static readonly Regex Personal = Pattern(@"\b(?:file|whatsapp|mailto|tel):(?=\S)[^\r\n""<>|]*");

    static readonly Regex Address = Pattern(@"\b[a-z][a-z0-9+.-]+://[^\s""'<>]+");

    /// <summary>
    /// Disco, rede (\\ ou //) e \\?\. Come os espaços ("Maria Souza") até o fim da linha, aspas, ":linha N" ou um " em "
    /// sem mais barras depois: na dúvida, apaga a mais.
    /// </summary>
    static readonly Regex Folder = Pattern(
        @"(?:(?:\\\\|//)[?.][\\/](?:[a-z]:)?|(?<![\p{L}\p{N}])[a-z]:[\\/]|\\\\|(?<![\p{L}\p{N}:/<])//(?=[^\s/]+/))" +
        @"(?:(?![ \t](?:em|in)[ \t](?![^\r\n""<>|:]*[\\/]))(?!'(?![\p{L}\p{N}]))[^\r\n""<>|*?:])*");

    /// <summary>Tira do texto o que identifica a pessoa: ele vai para o log e pode virar uma issue pública.</summary>
    public static string Sanitize(string text) => Sanitize(text,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName);

    internal static string Sanitize(string text, string profile, string user)
    {
        try
        {
            text = Quoted.Replace(text, m =>
            {
                string inner = m.Groups["inner"].Value;
                bool url = Address.IsMatch(inner) && !inner.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                    || Personal.IsMatch(inner) && !inner.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
                return m.Groups["open"].Value + (url ? "<url>" : "<caminho>") + m.Groups["close"].Value;
            });
            text = Personal.Replace(text, m => m.Value.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? "<caminho>" : "<url>");
            text = Address.Replace(text, "<url>");
            text = Folder.Replace(text, m => "<caminho>" + m.Value[m.Value.TrimEnd().Length..]);
            // O que sobrou sem cara de caminho (só o nome da pasta do perfil, ou o do usuário).
            if (profile.Length > 3) text = text.Replace(profile, "<perfil>", StringComparison.OrdinalIgnoreCase);
            if (user.Length >= 3)
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(user)}(?![\p{{L}}\p{{N}}_])", "<usuário>",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);
            return text;
        }
        // Nunca devolver o original: sem limpar, o texto não sai.
        catch (Exception) { return "<texto omitido: não foi possível tirar os caminhos>"; }
    }

    static string Version()
    {
        try { return Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?"; }
        catch { return "?"; }
    }
}
