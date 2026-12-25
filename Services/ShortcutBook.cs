using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>Uma opção da busca de atalhos: o que aparece escrito e o atalho que ela cria.</summary>
internal sealed record ShortcutPick(string Label, string Detail, ShortcutItem Item);

/// <summary>
/// Os atalhos da ilha, sem tela: entende o que a pessoa digitou, colou, arrastou ou escolheu e abre o que foi salvo.
/// Quem cola o endereço de uma pasta recebe os programas de dentro dela, e o ".exe" que faltar é completado.
/// </summary>
internal static class ShortcutBook
{
    internal const string AppsFolder = @"shell:AppsFolder\";
    static readonly string[] Programs = { ".exe", ".lnk", ".url", ".bat", ".cmd" };
    static readonly string[] Helpers = { "unins", "uninstall", "crash", "helper", "setup", "vc_redist", "dxsetup" };

    static readonly string[] Manuals = { "help", "ajuda", "faq" };

    static readonly Regex Site = new(@"^(https?://\S+|www\.\S+|([a-z0-9-]+\.)+[a-z]{2,}(:\d+)?(/\S*)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Scheme = new(@"^[a-z][a-z0-9+.-]+:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly string[] FileEnds = { ".exe", ".lnk", ".url", ".bat", ".cmd", ".msi", ".txt", ".pdf", ".zip", ".dll", ".png", ".jpg", ".doc", ".docx", ".xls", ".xlsx" };

    static ShortcutPick App(InstalledApp a) => new(a.Name, "programa", new() { Name = a.Name, Command = AppsFolder + a.Id });

    /// <summary>O que oferecer para o texto digitado. Consulta o disco e o Shell: chame de uma thread STA que não seja a da interface.</summary>
    /// <param name="desktop">Os ícones da área de trabalho: o que a pessoa mais usa vem primeiro, antes de ela digitar.</param>
    public static List<ShortcutPick> Suggest(string typed, IReadOnlyList<InstalledApp> apps, IReadOnlyList<string>? desktop = null, int max = 24)
    {
        string text = Clean(typed);
        if (text.Length == 0)
        {
            var known = apps.Where(a => !Manuals.Any(m => a.Name.Contains(m, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var mine = (desktop ?? Array.Empty<string>()).Take(max).Select(FromFile)
                .Select(s => known.Find(a => a.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) is { } a ? App(a) : new ShortcutPick(s.Name, "na área de trabalho", s)).ToList();
            return mine.Concat(known.Select(App)).DistinctBy(p => p.Label, StringComparer.OrdinalIgnoreCase).Take(max).ToList();
        }
        if (text.StartsWith(@"\\", StringComparison.Ordinal))       // servidor ausente trava por segundos: oferece sem consultar
            return new() { new("Abrir " + text, "pasta de rede", new() { Name = LastPart(text), Command = text }) };
        if (IsLocal(text)) return FromPath(text, max);

        var found = Matching(text, apps).Take(max).Select(App).ToList();
        if (IsSite(text)) found.Insert(0, SitePick(text));
        else if (Scheme.IsMatch(text)) found.Insert(0, new("Abrir " + text, "endereço do Windows", new() { Name = text.TrimEnd(':'), Command = text }));
        else if (found.Count == 0 && Locate(text) is { } path) found.Add(Program(path));
        return found;
    }

    /// <summary>Os atalhos que estão na área de trabalho, na ordem do nome.</summary>
    internal static List<string> Desktop()
    {
        var found = new List<string>();
        foreach (var place in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            try
            {
                string dir = Environment.GetFolderPath(place);
                if (dir.Length > 0) found.AddRange(Directory.EnumerateFiles(dir).Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found.OrderBy(f => Path.GetFileName(f), StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Tira espaços, as aspas do "Copiar como caminho" e troca %APPDATA% e afins pelo endereço real.</summary>
    internal static string Clean(string typed) => Environment.ExpandEnvironmentVariables(typed.Trim().Trim('"').Trim());

    internal static bool IsSite(string text) => Site.IsMatch(text) && !FileEnds.Any(e => text.EndsWith(e, StringComparison.OrdinalIgnoreCase) && !text.Contains('/'));

    internal static bool IsLocal(string text) => text.Length > 1 && text[1] == ':' && char.IsAsciiLetter(text[0]);

    static ShortcutPick SitePick(string text)
    {
        string url = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        string host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : text;
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
        string name = host.Split('.')[0];
        return new("Abrir " + host, "site", new() { Name = name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : host, Command = url });
    }

    static IEnumerable<InstalledApp> Matching(string text, IReadOnlyList<InstalledApp> apps)
    {
        string want = OrbGrammar.Plain(text);
        if (want.Length == 0) return Array.Empty<InstalledApp>();
        return apps.Select(a => (App: a, Name: OrbGrammar.Plain(a.Name)))
            .Select(a => (a.App, a.Name, Rank: a.Name.StartsWith(want, StringComparison.Ordinal) ? 0
                : a.Name.Contains(" " + want, StringComparison.Ordinal) ? 1
                : a.Name.Contains(want, StringComparison.Ordinal) ? 2 : 3))
            .Where(a => a.Rank < 3).OrderBy(a => a.Rank).ThenBy(a => a.Name.Length).Select(a => a.App);
    }

    static List<ShortcutPick> FromPath(string text, int max)
    {
        var found = new List<ShortcutPick>();
        try
        {
            if (Directory.Exists(text))
            {
                string folder = LastPart(text);
                found.AddRange(Directory.EnumerateFiles(text, "*.exe")
                    .Where(f => !Helpers.Any(h => Path.GetFileName(f).Contains(h, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(f => Path.GetFileNameWithoutExtension(f).Equals(folder, StringComparison.OrdinalIgnoreCase))
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase).Take(max - 1).Select(Program));
                found.Add(new("Abrir a pasta " + folder, "pasta", new() { Name = folder, Command = text }));
            }
            else if ((File.Exists(text) ? text : Programs.Select(e => text + e).FirstOrDefault(File.Exists)) is { } file)
                found.Add(Program(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return found;
    }

    static string LastPart(string path) => Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path;

    static ShortcutPick Program(string file)
    {
        string name = NameOf(file);
        return new(name, Path.GetFileName(file), new() { Name = name, Command = file });
    }

    /// <summary>O nome que o programa dá a si mesmo ("Google Chrome"), ou o do arquivo.</summary>
    internal static string NameOf(string file)
    {
        string plain = Path.GetFileNameWithoutExtension(file);
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return plain.Length > 0 ? plain : LastPart(file);
        try { return FileVersionInfo.GetVersionInfo(file).FileDescription?.Trim() is { Length: > 1 and <= 30 } said ? said : plain; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return plain; }
    }

    /// <summary>
    /// Um arquivo ou pasta arrastado ou escolhido. O atalho da área de trabalho vira o programa para onde ele aponta:
    /// apagar o ícone de lá não quebra o da ilha. Chame de uma thread STA.
    /// </summary>
    internal static ShortcutItem FromFile(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (name.EndsWith(" - Atalho", StringComparison.OrdinalIgnoreCase)) name = name[..^9];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        try
        {
            if (Directory.Exists(path)) return new() { Name = LastPart(path), Command = path };
            // Veio da internet: guardar só o destino dele pularia o aviso que o Windows dá ao abrir o arquivo.
            if (Outside.Runs(path) && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Outside.Downloaded(path)) return new() { Name = name, Command = path };
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                && File.ReadLines(path).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) is { Length: > 4 } line)
                return new() { Name = name, Command = line[4..].Trim() };
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
                dynamic link = shell.CreateShortcut(path);
                string target = link.TargetPath, args = link.Arguments;
                if (target.Length > 0 && (File.Exists(target) || Directory.Exists(target))) return new() { Name = name, Command = target, Args = args };
                return new() { Name = name, Command = path };      // programa da Store: o alvo não é um arquivo
            }
        }
        catch (Exception e) { Log.Write(e); }
        return new() { Name = NameOf(path), Command = path };
    }

    /// <summary>Acha "calc" ou "explorer.exe" nas pastas do sistema e em App Paths, como faz o Executar.</summary>
    internal static string? Locate(string command)
    {
        if (command.Length == 0 || command.IndexOfAny(new[] { ':', '\\', '/', '*', '?', '"', '<', '>', '|' }) >= 0) return null;
        string file = Path.HasExtension(command) ? command : command + ".exe";
        foreach (string dir in new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) })
            if (File.Exists(Path.Combine(dir, file))) return Path.Combine(dir, file);
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + file);
            if ((key?.GetValue(null) as string)?.Trim('"') is { Length: > 0 } path && File.Exists(path)) return path;
        }
        return null;
    }

    /// <summary>De onde tirar o ícone do atalho; nulo quando ele não tem um (site, tela do Windows, bloquear). Consulta o disco.</summary>
    internal static string? IconTarget(ShortcutItem s)
    {
        string command = Clean(s.Command);
        if (command.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)) return command;
        if (s.Args.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)) return s.Args;
        if (command.StartsWith("rundll32", StringComparison.OrdinalIgnoreCase)) return null;
        if (IsLocal(command)) return File.Exists(command) || Directory.Exists(command) ? command : null;
        return Locate(command);
    }

    /// <summary>O desenho de quem não tem ícone próprio, e de todos enquanto o ícone carrega.</summary>
    internal static (string Icon, Brush Ink) Glyph(ShortcutItem s)
    {
        string c = s.Command;
        bool Is(string start) => c.StartsWith(start, StringComparison.OrdinalIgnoreCase);
        if (Is("ms-settings")) return ("settings", K.Violet);
        if (Is("ms-screenclip")) return ("camera", K.Sky);
        if (s.Args.Contains("LockWorkStation", StringComparison.OrdinalIgnoreCase)) return ("lock", K.Violet);
        if (Is("http://") || Is("https://") || Is("www.")) return ("globe", K.Sky);
        return ("zap", K.Accent);
    }

    public static void Run(ShortcutItem s)
    {
        try
        {
            string command = Clean(s.Command);
            // O Explorador abre os itens do menu Iniciar, inclusive os da Store.
            var start = command.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)
                ? new ProcessStartInfo(Native.Explorer) { ArgumentList = { command } }
                : new ProcessStartInfo(command, s.Args) { UseShellExecute = true };
            // Jogos procuram os próprios arquivos na pasta de onde são abertos.
            if (IsLocal(command) && command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(command) is { } dir) start.WorkingDirectory = dir;
            Process.Start(start)?.Dispose();
        }
        catch (Exception e) { Hub.Notify("Atalhos", "Não foi possível abrir", s.Name + ": " + e.Message, false); }
    }
}
