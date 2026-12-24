using System.Text.Encodings.Web;
using System.Text.Json.Nodes;

namespace TzOrbity;

/// <summary>
/// Conexão com o Claude Code: grava em ~/.claude/settings.json os hooks que avisam a ilha quando ele pede permissão e
/// quando termina. O andamento (editando, lendo, executando) continua vindo do arquivo de sessão, que dá mais detalhe do
/// que um hook de "trabalhando" daria. Tudo o que já existe no arquivo é preservado.
/// </summary>
public static class ClaudeHooks
{
    /// <summary>Evento, filtro e argumentos. Sem shell e em segundo plano: o hook não atrasa nem altera o Claude Code.</summary>
    static readonly (string Event, string? Matcher, string[] Args)[] Wanted =
    {
        ("Notification", "permission_prompt|elicitation_dialog",
            new[] { "--agent", "claude", "--state", "needs_input", "--message", "Aguardando a sua permissão" }),
        ("Stop", null, new[] { "--agent", "claude", "--state", "done", "--message", "A resposta está pronta" }),
    };

    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    /// <summary>O atalho da instalação sobrevive às atualizações; sem instalação, o próprio executável.</summary>
    public static string Executable()
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Rebrand.InstallId, Rebrand.Name + ".exe");
        return File.Exists(installed) ? installed : Environment.ProcessPath ?? installed;
    }

    public static bool Connected() => Connected(FilePath);

    internal static bool Connected(string path)
    {
        try { return File.Exists(path) && IsConnected(File.ReadAllText(path), File.Exists); }
        catch (Exception e) when (Strange(e) || e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Liga ou desliga. Devolve null se deu certo, ou o motivo para mostrar.</summary>
    public static string? Set(bool on) => Set(FilePath, on ? Executable() : null);

    internal static string? Set(string path, string? exe)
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
            return "O settings.json do Claude Code tem um formato que a ilha não reconhece. Nada foi alterado.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
            return "Não foi possível gravar o settings.json do Claude Code. Nada foi alterado.";
        }
    }

    /// <summary>JSON quebrado ou fora do formato; chave repetida só aparece ao ler o objeto, como ArgumentException.</summary>
    static bool Strange(Exception e) => e is JsonException or InvalidDataException or ArgumentException or InvalidOperationException;

    /// <summary>O arquivo com os hooks da ilha apontando para <paramref name="exe"/> (null = sem eles).</summary>
    internal static string Merge(string json, string? exe)
    {
        var root = Root(json);
        var hooks = Hooks(root);
        bool removed = false;
        // Só os eventos que a ilha grava: um hook de outro evento foi feito à mão e continua com o dono.
        foreach (string name in Wanted.Select(w => w.Event))
        {
            if (hooks?[name] is not JsonArray groups) continue;
            bool touched = false;
            for (int g = groups.Count - 1; g >= 0; g--)
            {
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
            if (hooks == null) root["hooks"] = hooks = new JsonObject();
            foreach (var (name, matcher, args) in Wanted)
            {
                if (hooks[name] is not JsonArray groups)
                {
                    if (hooks[name] != null) throw new InvalidDataException(name);
                    hooks[name] = groups = new JsonArray();
                }
                var group = new JsonObject();
                if (matcher != null) group["matcher"] = matcher;
                group["hooks"] = new JsonArray(new JsonObject
                {
                    ["type"] = "command", ["command"] = exe,
                    ["args"] = new JsonArray(args.Select(a => (JsonNode)JsonValue.Create(a)).ToArray()),
                    ["async"] = true, ["timeout"] = 15
                });
                groups.Add(group);
            }
        }
        else if (hooks!.Count == 0) root.Remove("hooks");
        return root.ToJsonString(Pretty);
    }

    internal static bool IsConnected(string json, Func<string, bool> exists)
    {
        var hooks = Hooks(Root(json));
        return hooks != null && Wanted.All(w => hooks[w.Event] is JsonArray groups && groups.Any(g =>
            g is JsonObject group && group["hooks"] is JsonArray list && list.Any(h => Ours(h) && Alive(h!, exists))));
    }

    static bool Alive(JsonNode hook, Func<string, bool> exists) =>
        hook["args"] is not JsonArray || Text(hook["command"]) is { } exe && exists(exe);   // na forma de texto o caminho vem junto dos argumentos

    static JsonObject Root(string json) => string.IsNullOrWhiteSpace(json) ? new JsonObject()
        : JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("settings.json");

    static JsonObject? Hooks(JsonObject root) => root["hooks"] is not { } node ? null
        : node as JsonObject ?? throw new InvalidDataException("hooks");

    static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>Hook da ilha, gravado por ela ou à mão conforme a documentação antiga (inclusive com o nome antigo do app).
    /// Um comando que faz mais alguma coisa além de chamar a ilha é do usuário.</summary>
    static bool Ours(JsonNode? hook)
    {
        if (hook is not JsonObject h || Text(h["command"]) is not { } command) return false;
        if (h["args"] is not JsonArray args) return ByHand.IsMatch(command);
        return Path.GetFileName(command) is { } file && Names.Any(name => file.Equals(name + ".exe", StringComparison.OrdinalIgnoreCase))
            && args.Count > 1 && Text(args[0]) == "--agent" && Text(args[1]) == "claude";
    }

    // O nome atual e os anteriores: um hook gravado por uma versão antiga ainda é da ilha.
    static readonly string[] Names = Rebrand.OldNames.Prepend(Rebrand.Name).ToArray();
    static readonly System.Text.RegularExpressions.Regex ByHand = new(
        $"""^\s*(?:"[^"&;|<>]*(?:{string.Join('|', Names)})\.exe"|[^\s"&;|<>]*(?:{string.Join('|', Names)})\.exe)\s+--agent\s+claude(?:\s[^&;|<>\r\n]*)?$""",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}
