using System.Text;

namespace TzOrbity;

/// <summary>
/// Um backup de outra pessoa pode trazer coisas que agem sozinhas: atalhos que rodam comandos, endereços consultados sem
/// pedir, uma IA que recebe o que você fala, pastas em rede (só de tocar nelas o Windows entrega a credencial), números
/// trocados e permissões já dadas. Aqui se compara com o que este PC já tem, sem tocar no disco nem na rede.
/// </summary>
internal static class BackupReview
{
    const int MaxName = 30, MaxValue = 80;

    // Cada Lines devolve uma linha por item novo ou diferente. Vazia = nada a perguntar. O que é igual ao deste PC ou ao
    // de fábrica não entra.

    internal static List<string> Lines(IReadOnlyList<TrayFile> backup, IReadOnlyList<TrayFile> current)
    {
        int remote = backup.Count(f => f != null && IsNetwork(f.Path) && Foreign(f, current)), programs = backup.Count(f => Foreign(f, current)) - remote;
        var lines = new List<string>();
        if (remote > 0) lines.Add($"Bandeja: {remote} {(remote == 1 ? "arquivo" : "arquivos")} em rede");
        if (programs > 0) lines.Add($"Bandeja: {programs} {(programs == 1 ? "programa" : "programas")}");
        return lines;
    }

    internal static List<string> Lines(IReadOnlyList<Contact> backup, IReadOnlyList<Contact> current) => backup
        .Where(c => c != null && !string.IsNullOrWhiteSpace(c.Phone) && !Saved(c, current))
        .Select(c => $"Contato {Clean(c.Name, MaxName)}: número {Clean(Number(c.Phone), MaxName)}")
        .Distinct().ToList();

    internal static List<string> Lines(AppSettings b, AppSettings now)
    {
        var lines = new List<string>();
        var factory = new AppSettings();

        if (b.OrbAlways && !now.OrbAlways) lines.Add("Escutar sempre: ligado");
        var online = new List<string>();
        if (b.WeatherOn && !now.WeatherOn) online.Add("clima");
        if (b.VideoCoversOn && !now.VideoCoversOn) online.Add("capas");
        if (b.LyricsOn && !now.LyricsOn) online.Add("letras");
        if (online.Count > 0) lines.Add("Buscar na internet: " + string.Join(", ", online));

        if (!b.HideFromCapture && now.HideFromCapture) lines.Add("Aparecer em gravações: ligado");

        // Preso numa versão antiga, o app deixaria de receber correções sem ninguém notar.
        if (HoldsUpdates(b) && !HoldsUpdates(now)) lines.Add("Atualizações: pausadas");

        if (Ai(b) != Ai(now) && Ai(b) != Ai(factory))
            lines.Add("IA do Orb: " + Clean(!string.IsNullOrWhiteSpace(b.OrbAiUrl) ? Host(b.OrbAiUrl)
                : !string.IsNullOrWhiteSpace(b.OrbAi) ? b.OrbAi : $"{b.OrbAiModel} {b.OrbAiVoice}", MaxValue));

        if (ForeignPath(b.DownloadsPath, now.DownloadsPath)) lines.Add("Pasta de downloads em rede: " + Clean(b.DownloadsPath, MaxValue));
        if (ForeignPath(b.ScreenshotsPath, now.ScreenshotsPath)) lines.Add("Pasta de capturas em rede: " + Clean(b.ScreenshotsPath, MaxValue));

        var shortcuts = (now.Shortcuts ?? new()).Concat(factory.Shortcuts).Where(s => s != null).Select(Key).ToHashSet();
        foreach (var s in b.Shortcuts ?? new())
            if (s != null && !shortcuts.Contains(Key(s)))
                lines.Add($"Atalho \"{Clean(s.Name, MaxName)}\": {Clean($"{s.Command} {s.Args}", MaxValue)}");

        var calendars = (now.IcsUrls ?? new()).ToHashSet(StringComparer.Ordinal);
        foreach (var url in b.IcsUrls ?? new())
            if (!string.IsNullOrWhiteSpace(url) && !SealedList.Locked(url) && !calendars.Contains(url)) lines.Add("Calendário: " + Clean(Host(url), MaxValue));

        var agents = (now.Endpoints ?? new()).Where(e => e != null).Select(e => e.Url).ToHashSet(StringComparer.Ordinal);
        foreach (var e in b.Endpoints ?? new())
            if (e != null && !string.IsNullOrWhiteSpace(e.Url) && !agents.Contains(e.Url)) lines.Add("Agente: " + Clean(Host(e.Url), MaxValue));

        var routines = Routine.Saved(now.Routines).Concat(Routine.Saved(factory.Routines)).ToHashSet();
        foreach (var r in Routine.Saved(b.Routines))
            if (!routines.Contains(r)) lines.Add($"Rotina {Clean(r.Name, MaxName)}: {Clean(r.Steps, MaxValue)}");
        return lines.Distinct().ToList();
    }

    /// <summary>
    /// A lista que cabe na pergunta. Uma linha de cada tipo vem primeiro e o que sobra é contado por tipo: doze atalhos
    /// inocentes na frente não podem esconder o calendário ou a IA que vêm depois.
    /// </summary>
    internal static string Short(IReadOnlyList<string> lines, int max)
    {
        static string Kind(string line) => line[..Math.Max(0, line.IndexOfAny(new[] { ' ', ':' }))];
        var ordered = lines.GroupBy(Kind).SelectMany(g => g.Select((line, i) => (line, i))).OrderBy(x => x.i).Select(x => x.line).ToList();
        string text = string.Join("\n", ordered.Take(max).Select(l => "• " + l));
        var rest = ordered.Skip(max).GroupBy(Kind).Select(g => $"{g.Key} ({g.Count()})").ToList();
        return rest.Count == 0 ? text : $"{text}\ne mais {ordered.Count - max}, que não cabem aqui: {string.Join(", ", rest)}";
    }

    /// <summary>Os ajustes do backup, com o que é sensível como está neste PC.</summary>
    internal static void Keep(AppSettings b, AppSettings now)
    {
        b.Shortcuts = now.Shortcuts;
        b.Endpoints = now.Endpoints;
        b.IcsUrls = now.IcsUrls;
        b.Routines = now.Routines;
        b.OrbAi = now.OrbAi;
        b.OrbAiUrl = now.OrbAiUrl;
        b.OrbAiModel = now.OrbAiModel;
        b.OrbAiVoice = now.OrbAiVoice;
        b.UpdateCheckEnabled = now.UpdateCheckEnabled;
        b.UpdateHoldVersion = now.UpdateHoldVersion;
        b.OrbAlways = now.OrbAlways;
        b.HideFromCapture = now.HideFromCapture;
        b.OnlineAsked = now.OnlineAsked;
        b.WeatherEnabled = now.WeatherEnabled;
        b.VideoCoversEnabled = now.VideoCoversEnabled;
        b.LyricsEnabled = now.LyricsEnabled;
        if (ForeignPath(b.DownloadsPath, now.DownloadsPath)) b.DownloadsPath = now.DownloadsPath;
        if (ForeignPath(b.ScreenshotsPath, now.ScreenshotsPath)) b.ScreenshotsPath = now.ScreenshotsPath;
    }

    internal static List<TrayFile> KeepTray(IReadOnlyList<TrayFile> backup, IReadOnlyList<TrayFile> current) =>
        backup.Where(f => f != null && !Foreign(f, current)).ToList();

    /// <summary>Os nomes do backup ficam; o número é o deste PC, e um que ele não conhece sai.</summary>
    internal static List<Contact> KeepContacts(IReadOnlyList<Contact> backup, IReadOnlyList<Contact> current) => backup
        .Where(c => c != null)
        .Select(c => new Contact
        {
            Name = c.Name,
            Phone = Saved(c, current) ? c.Phone : current.FirstOrDefault(x => x != null && SameName(x, c))?.Phone ?? ""
        }).ToList();

    /// <summary>Caminho que sai do PC: \\servidor, //servidor, \\?\UNC\… (só de consultar, o Windows se autentica lá).</summary>
    internal static bool IsNetwork(string? path)
    {
        path = (path ?? "").Trim();
        if (path.Length == 0) return false;
        if (Remote(path)) return true;
        // O Windows resolve os "..": \\.\C:\..\UNC\servidor parece o disco e termina na rede.
        try { return Remote(System.IO.Path.GetFullPath(path)); }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException or NotSupportedException) { return true; }
    }

    static bool Remote(string path)
    {
        string p = path.Replace('/', '\\');
        if (p.StartsWith(@"\??\", StringComparison.Ordinal)) p = @"\\?\" + p[4..];
        if (!p.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        // \\?\C:\… e \\.\C:\… são o próprio disco; qualquer outra forma é tratada como rede.
        return !(p.Length >= 6 && p[2] is '?' or '.' && p[3] == '\\' && char.IsAsciiLetter(p[4]) && p[5] == ':');
    }

    static bool ForeignPath(string? backup, string? current) =>
        IsNetwork(backup) && !string.Equals(backup, current, StringComparison.OrdinalIgnoreCase);

    static bool Foreign(TrayFile? f, IReadOnlyList<TrayFile> current) =>
        f != null && (IsNetwork(f.Path) || Outside.Runs(f.Path)) && !current.Any(x => x != null && string.Equals(x.Path, f.Path, StringComparison.OrdinalIgnoreCase));

    static bool SameName(Contact a, Contact b) => OrbGrammar.Plain(a.Name ?? "") == OrbGrammar.Plain(b.Name ?? "");
    static string Number(string? phone) => WhatsApp.Phone(phone ?? "") ?? (phone ?? "").Trim();
    static bool Saved(Contact c, IReadOnlyList<Contact> current) =>
        current.Any(x => x != null && SameName(x, c) && Number(x.Phone) == Number(c.Phone));

    static bool HoldsUpdates(AppSettings s) => !s.UpdateCheckEnabled || !string.IsNullOrEmpty(s.UpdateHoldVersion);

    static (string, string, string, string) Ai(AppSettings s) => (s.OrbAi ?? "", s.OrbAiUrl ?? "", s.OrbAiModel ?? "", s.OrbAiVoice ?? "");
    static (string, string, string) Key(ShortcutItem s) => (s.Name ?? "", s.Command ?? "", s.Args ?? "");

    static string Host(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.Host : url;

    /// <summary>Uma linha só e curta: quebra de linha ou marca de direção no nome não pode forjar outra linha do aviso.</summary>
    internal static string Clean(string? text, int max)
    {
        var sb = new StringBuilder();
        bool space = false;
        foreach (char c in text ?? "")
        {
            if (char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
            if (sb.Length > max) return sb.ToString(0, max) + "…";
        }
        return sb.ToString();
    }
}
