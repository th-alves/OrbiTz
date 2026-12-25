using System.Text.Encodings.Web;
using System.Text.Json.Nodes;

namespace TzOrbity;

/// <summary>
/// Conexão com um agente de IA: grava no arquivo de hooks dele os comandos que avisam a ilha. Tudo o que já existe no arquivo é
/// preservado. Cada um tem o seu formato e avisa coisas diferentes:
/// <para>Claude Code: permissão e conclusão. O andamento vem do arquivo de sessão, com mais detalhe do que um "trabalhando" daria.</para>
/// <para>Codex: começo, permissão, conclusão e interrupção. Ele só roda um hook depois que a pessoa o aprova lá dentro.</para>
/// <para>Cursor: começo e conclusão. Não existe hook para o pedido de permissão.</para>
/// </summary>
public sealed class AgentHooks
{
    /// <summary>Exec: executável e argumentos separados, sem shell. Cmd e PowerShell: uma linha só, para o shell que o agente usa.</summary>
    enum Form { Exec, Cmd, PowerShell }
    sealed record Hook(string Event, string State, string? Message = null, string? Matcher = null, int Timeout = 15);

    // O nome atual e os anteriores: um hook gravado por uma versão antiga ainda é da ilha. Antes dos agentes, que já o usam.
    static readonly string[] Names = Rebrand.OldNames.Prepend(Rebrand.Name).ToArray();
    const string Asking = "Aguardando a sua permissão", Ready = "A resposta está pronta";

    public static readonly AgentHooks Claude = new("claude", "Claude Code", Form.Exec, () => Path.Combine(Home, ".claude", "settings.json"),
        new("Notification", "needs_input", Asking, "permission_prompt|elicitation_dialog"),
        new("Stop", "done", Ready));

    public static readonly AgentHooks Codex = new("codex", "Codex", Form.Cmd,
        () => Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } custom ? custom : Path.Combine(Home, ".codex"), "hooks.json"),
        new("UserPromptSubmit", "working"),
        new("PermissionRequest", "needs_input", Asking),
        new("Stop", "done", Ready),
        new("Interrupt", "idle", Timeout: 3));

    public static readonly AgentHooks Cursor = new("cursor", "Cursor", Form.PowerShell, () => Path.Combine(Home, ".cursor", "hooks.json"),
        new("beforeSubmitPrompt", "working"),
        new("stop", "done", Ready));

    public static readonly AgentHooks[] All = { Claude, Codex, Cursor };

    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public string Id { get; }
    public string Name { get; }
    readonly Form _form;
    readonly Func<string> _path;
    readonly Hook[] _wanted;
    readonly System.Text.RegularExpressions.Regex _line;

    AgentHooks(string id, string name, Form form, Func<string> path, params Hook[] wanted)
    {
        (Id, Name, _form, _path, _wanted) = (id, name, form, path, wanted);
        string names = string.Join('|', Names);
        _line = new($"""^\s*(?:&\s*)?(?:"(?<exe>[^"|<>]*(?:{names})\.exe)"|'(?<exe>(?:[^'|<>]|'')*(?:{names})\.exe)'|(?<exe>[^\s"'&;|<>]*(?:{names})\.exe))\s+--agent\s+{id}(?:\s[^&;|<>\r\n]*)?$""",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    public string FilePath => _path();
    /// <summary>A pasta de ajustes do agente existe neste PC.</summary>
    public bool Installed => Directory.Exists(Path.GetDirectoryName(FilePath));

    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>O atalho da instalação sobrevive às atualizações; sem instalação, o próprio executável.</summary>
    public static string Executable()
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Rebrand.InstallId, Rebrand.Name + ".exe");
        return File.Exists(installed) ? installed : Environment.ProcessPath ?? installed;
    }

    public bool Connected() => Connected(FilePath);

    internal bool Connected(string path)
    {
        try { return File.Exists(path) && IsConnected(File.ReadAllText(path), File.Exists); }
        catch (Exception e) when (Strange(e) || e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Liga ou desliga. Devolve null se deu certo, ou o motivo para mostrar.</summary>
    public string? Set(bool on) => Set(FilePath, on ? Executable() : null);

    internal string? Set(string path, string? exe)
    {
        try
        {
            // Quem guarda o arquivo em outra pasta usa um link: grava no destino, sem trocar o link por um arquivo.
            path = File.Exists(path) ? File.ResolveLinkTarget(path, true)?.FullName ?? path : path;
            bool exists = File.Exists(path);
            if (!exists && exe == null) return null;
            string old = exists ? File.ReadAllText(path) : "";
            string next = Merge(old, exe);
            if (next == old) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, next);
                if (exists) File.Replace(temp, path, path + ".tzorbity.bak");
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
            return null;
        }
        catch (Exception e) when (Strange(e))
        {
            return $"O {Path.GetFileName(path)} do {Name} tem um formato que a ilha não reconhece. Nada foi alterado.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
            return $"Não foi possível gravar o {Path.GetFileName(path)} do {Name}. Nada foi alterado.";
        }
    }

    /// <summary>JSON quebrado ou fora do formato; chave repetida só aparece ao ler o objeto, como ArgumentException.</summary>
    static bool Strange(Exception e) => e is JsonException or InvalidDataException or ArgumentException or InvalidOperationException;

    /// <summary>O arquivo com os hooks da ilha apontando para <paramref name="exe"/> (null = sem eles).</summary>
    internal string Merge(string json, string? exe)
    {
        var root = Root(json);
        var hooks = Hooks(root);
        bool removed = false;
        // Só os eventos que a ilha grava: um hook de outro evento foi feito à mão e continua com o dono.
        foreach (string name in _wanted.Select(w => w.Event))
        {
            if (hooks?[name] is not JsonArray groups) continue;
            bool touched = false;
            for (int g = groups.Count - 1; g >= 0; g--)
            {
                if (Flat)
                {
                    if (!Ours(groups[g])) continue;
                    touched = removed = true;
                    groups.RemoveAt(g);
                    continue;
                }
                if (groups[g] is not JsonObject group || group["hooks"] is not JsonArray list) continue;
                int before = list.Count;
                for (int i = list.Count - 1; i >= 0; i--) if (Ours(list[i])) list.RemoveAt(i);
                if (list.Count == before) continue;
                touched = removed = true;
                if (list.Count == 0) groups.RemoveAt(g);
            }
            if (touched && groups.Count == 0) hooks.Remove(name);
        }
        if (exe == null && !removed) return json;
        if (exe != null)
        {
            if (Flat && root["version"] == null) root["version"] = 1;
            if (hooks == null) root["hooks"] = hooks = new JsonObject();
            foreach (var w in _wanted)
            {
                string name = w.Event;
                if (hooks[name] is not JsonArray groups)
                {
                    if (hooks[name] != null) throw new InvalidDataException(name);
                    hooks[name] = groups = new JsonArray();
                }
                if (Flat)
                {
                    groups.Add(new JsonObject { ["command"] = Line(exe, w), ["timeout"] = w.Timeout });
                    continue;
                }
                // Em segundo plano: o hook não atrasa nem altera o agente.
                var hook = new JsonObject { ["type"] = "command", ["command"] = _form == Form.Exec ? exe : Line(exe, w) };
                if (_form == Form.Exec) hook["args"] = new JsonArray(Args(w).Select(a => (JsonNode)JsonValue.Create(a)).ToArray());
                hook["async"] = true;
                hook["timeout"] = w.Timeout;
                var group = new JsonObject();
                if (w.Matcher != null) group["matcher"] = w.Matcher;
                group["hooks"] = new JsonArray(hook);
                groups.Add(group);
            }
        }
        else if (hooks!.Count == 0 && !Flat) root.Remove("hooks");
        return root.ToJsonString(Pretty);
    }

    /// <summary>O Cursor põe os comandos direto no evento, sem o grupo com filtro que os outros dois usam.</summary>
    bool Flat => _form == Form.PowerShell;

    string[] Args(Hook w) => w.Message == null ? new[] { "--agent", Id, "--state", w.State }
        : new[] { "--agent", Id, "--state", w.State, "--message", w.Message };

    string Line(string exe, Hook w)
    {
        // Sem espaço nem símbolo no caminho, a mesma linha serve para qualquer shell.
        string program = System.Text.RegularExpressions.Regex.IsMatch(exe, @"^[\w:\\.\-]+$") ? exe
            : _form == Form.PowerShell ? "& '" + System.Text.RegularExpressions.Regex.Replace(exe, "['\u2018\u2019\u201A\u201B]", "$0$0") + "'" : "\"" + exe + "\"";
        return program + " " + string.Join(' ', Args(w).Select(a => a.Contains(' ') ? "\"" + a + "\"" : a));
    }

    /// <summary>
    /// O Codex só roda um hook depois que a pessoa o aprova dentro dele, e anota isso no config.toml. A ilha só lê essa anotação:
    /// aprovar no lugar da pessoa seria furar a proteção dele.
    /// </summary>
    public bool NeedsApproval()
    {
        if (this != Codex) return false;
        try
        {
            string path = FilePath, config = Path.Combine(Path.GetDirectoryName(path)!, "config.toml");
            return !Approved(File.ReadAllText(path), path, File.Exists(config) ? File.ReadAllText(config) : "");
        }
        catch (Exception e) when (Strange(e) || e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal bool Approved(string json, string path, string config)
    {
        var hooks = Hooks(Root(json));
        config = config.Replace(@"\\", @"\");   // entre aspas duplas, o TOML dobra as barras
        return _wanted.All(w =>
        {
            if (hooks?[w.Event] is not JsonArray groups) return false;
            string label = System.Text.RegularExpressions.Regex.Replace(w.Event, "(?<=[a-z])(?=[A-Z])", "_").ToLowerInvariant();
            for (int g = 0; g < groups.Count; g++)
            {
                if (groups[g] is not JsonObject group || group["hooks"] is not JsonArray list) continue;
                for (int h = 0; h < list.Count; h++)
                {
                    if (!Ours(list[h])) continue;
                    int at = config.IndexOf($"{path}:{label}:{g}:{h}", StringComparison.OrdinalIgnoreCase);
                    if (at < 0) continue;
                    int end = config.IndexOf("\n[", at, StringComparison.Ordinal);
                    if (config.AsSpan(at, (end < 0 ? config.Length : end) - at).Contains("trusted_hash", StringComparison.Ordinal)) return true;
                }
            }
            return false;
        });
    }

    internal bool IsConnected(string json, Func<string, bool> exists)
    {
        var hooks = Hooks(Root(json));
        bool Works(JsonNode? h) => Ours(h) && Alive(h!, exists);
        return hooks != null && _wanted.All(w => hooks[w.Event] is JsonArray groups && groups.Any(g =>
            Flat ? Works(g) : g is JsonObject group && group["hooks"] is JsonArray list && list.Any(Works)));
    }

    bool Alive(JsonNode hook, Func<string, bool> exists)
    {
        string command = Text(hook["command"]) ?? "";
        if (hook["args"] is JsonArray) return exists(command);
        // No Claude Code, a forma de texto é um hook feito à mão, que pode usar variáveis no caminho.
        return _form == Form.Exec || exists(_line.Match(command).Groups["exe"].Value.Replace("''", "'"));
    }

    static JsonObject Root(string json) => string.IsNullOrWhiteSpace(json) ? new JsonObject()
        : JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("settings.json");

    static JsonObject? Hooks(JsonObject root) => root["hooks"] is not { } node ? null
        : node as JsonObject ?? throw new InvalidDataException("hooks");

    static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>Hook da ilha, gravado por ela ou à mão conforme a documentação antiga (inclusive com o nome antigo do app).
    /// Um comando que faz mais alguma coisa além de chamar a ilha é do usuário.</summary>
    bool Ours(JsonNode? hook)
    {
        if (hook is not JsonObject h || Text(h["command"]) is not { } command) return false;
        if (h["args"] is not JsonArray args) return _line.IsMatch(command);
        return Path.GetFileName(command) is { } file && Names.Any(name => file.Equals(name + ".exe", StringComparison.OrdinalIgnoreCase))
            && args.Count > 1 && Text(args[0]) == "--agent" && Text(args[1]) == Id;
    }
}
