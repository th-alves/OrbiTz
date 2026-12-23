namespace TzIsland;

/// <summary>
/// Interpreta o fim de um arquivo de sessão do Claude Code (~/.claude/projects/&lt;pasta&gt;/&lt;guid&gt;.jsonl).
/// O formato não é documentado: tudo é opcional, linha inválida é pulada e nada aqui grava log,
/// para que o conteúdo da conversa nunca saia da memória.
/// </summary>
internal static class ClaudeSession
{
    internal readonly record struct Reading(AgentState State, string Message, string Project);

    /// <summary>O que a cauda diz, sem considerar o relógio. Guardado para reavaliar o tempo sem reler o arquivo.</summary>
    internal readonly record struct Snapshot(bool Found, AgentState State, string Message, string Project, DateTime? At);

    const int FirstTail = 256 * 1024, MaxTail = 4 * 1024 * 1024;
    const int MaxDescription = 60;
    static readonly TimeSpan DoneFor = TimeSpan.FromSeconds(45);
    static readonly TimeSpan WorkingSilence = TimeSpan.FromMinutes(15);
    static readonly TimeSpan NeedsInputFor = TimeSpan.FromHours(1);

    const string Thinking = "Pensando…";
    const string Ready = "Pronto para o próximo pedido";

    /// <summary>Sem nenhum item relevante, devolve Offline com mensagem vazia.</summary>
    public static Reading Parse(IEnumerable<string> lines, DateTime lastWriteUtc, DateTime nowUtc) =>
        Evaluate(Scan(lines), lastWriteUtc, nowUtc);

    public static Reading Evaluate(Snapshot s, DateTime lastWriteUtc, DateTime nowUtc)
    {
        if (!s.Found) return new Reading(AgentState.Offline, "", "");
        var silence = nowUtc - lastWriteUtc;
        return s.State switch
        {
            AgentState.Done when nowUtc - (s.At ?? lastWriteUtc) >= DoneFor => new Reading(AgentState.Idle, Ready, s.Project),
            AgentState.Working when silence > WorkingSilence => new Reading(AgentState.Idle, "Sem atividade recente", s.Project),
            AgentState.NeedsInput when silence > NeedsInputFor => new Reading(AgentState.Idle, "Sem atividade recente", s.Project),
            _ => new Reading(s.State, s.Message, s.Project)
        };
    }

    /// <summary>Uma leitura avulsa do fim do arquivo. Devolve null se ele não puder ser lido agora.</summary>
    public static Snapshot? ReadTail(string path)
    {
        var tail = new Tail(path);
        return tail.Read() ? tail.Now : null;
    }

    /// <summary>
    /// Acompanha uma sessão que pode passar de 100 MB. A primeira leitura pega só o fim (256 KB, dobrando até 4 MB
    /// enquanto não houver item relevante); as seguintes, só o que foi escrito depois da última linha completa.
    /// </summary>
    internal sealed class Tail(string path)
    {
        Turn _turn = new();
        long _next = -1;   // onde começa a primeira linha ainda não lida

        public Snapshot Now => Snap(_turn);

        public bool Read()
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
                long length = fs.Length;
                if (_next < 0 || length < _next || length - _next > MaxTail) Restart(fs, length);
                else if (length > _next) _next += Feed(fs, _next, (int)(length - _next), _turn);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void Restart(FileStream fs, long length)
        {
            for (int size = FirstTail; ; size *= 2)
            {
                int count = (int)Math.Min(size, length);
                var turn = new Turn();
                _next = length - count + Feed(fs, length - count, count, turn);
                if (!turn.Found && count < length && size < MaxTail) continue;
                if (turn.Found) _turn = turn;   // só linhas irrelevantes não apagam o que já se sabia
                return;
            }
        }

        /// <summary>Lê o trecho e devolve quantos bytes formaram linhas completas.</summary>
        static int Feed(FileStream fs, long from, int count, Turn turn)
        {
            var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(Math.Max(1, count));
            try
            {
                fs.Position = from;
                int read = fs.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false), done = 0;
                while (buffer.AsSpan(done, read - done).IndexOf((byte)'\n') is >= 0 and var end)
                {
                    Line(turn, buffer.AsMemory(done, end));
                    done += end + 1;
                }
                return done;
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
        }
    }

    sealed class Turn
    {
        public readonly List<(string Id, string Name, string Message)> Pending = new();   // tool_use sem resposta
        public bool Found;
        public AgentState State;
        public string Message = "", Project = "";
        public DateTime? At;

        public void Set(AgentState state, string message) { Found = true; State = state; Message = message; }
    }

    static Snapshot Scan(IEnumerable<string> lines)
    {
        var turn = new Turn();
        foreach (var line in lines) Line(turn, System.Text.Encoding.UTF8.GetBytes(line));
        return Snap(turn);
    }

    static void Line(Turn turn, ReadOnlyMemory<byte> line)
    {
        // Filtro barato antes do JSON; o tipo é confirmado na raiz, pois outras linhas podem conter o mesmo texto.
        if (line.Span.IndexOf("\"type\":\"user\""u8) < 0 && line.Span.IndexOf("\"type\":\"assistant\""u8) < 0) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            Apply(turn, doc.RootElement);
        }
        catch (JsonException) { }              // a primeira linha da cauda costuma vir cortada
        catch (InvalidOperationException) { }  // campo com tipo diferente do esperado
    }

    // Ferramenta sem resposta manda no estado; pergunta ao usuário vale mais que as outras em paralelo.
    static Snapshot Snap(Turn turn)
    {
        if (turn.Pending.Count == 0) return new Snapshot(turn.Found, turn.State, turn.Message, turn.Project, turn.At);
        var ask = turn.Pending.FindLastIndex(p => p.Name is "AskUserQuestion" or "ExitPlanMode");
        var tool = turn.Pending[ask >= 0 ? ask : turn.Pending.Count - 1];
        return new Snapshot(true, ask >= 0 ? AgentState.NeedsInput : AgentState.Working, tool.Message, turn.Project, turn.At);
    }

    static void Apply(Turn turn, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return;
        string? type = Text(root, "type");
        if (type is not ("user" or "assistant")) return;
        if (IsTrue(root, "isSidechain") || IsTrue(root, "isMeta") || IsTrue(root, "isCompactSummary")) return;
        if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return;
        if (!message.TryGetProperty("content", out var content)) return;

        if (type == "user") ApplyUser(turn, content);
        else if (IsTrue(root, "isApiErrorMessage"))
        {
            turn.Pending.Clear();
            turn.Set(AgentState.Idle, "Parou por um erro");
        }
        else if (!ApplyAssistant(turn, message, content)) return;

        if (Text(root, "cwd") is { Length: > 0 } cwd) turn.Project = Path.GetFileName(cwd.TrimEnd('\\', '/'));
        turn.At = DateTime.TryParse(Text(root, "timestamp"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at : null;
    }

    static void ApplyUser(Turn turn, JsonElement content)
    {
        string text = "";
        bool answered = false;
        if (content.ValueKind == JsonValueKind.String) text = content.GetString() ?? "";
        else if (content.ValueKind == JsonValueKind.Array)
        {
            foreach (var block in content.EnumerateArray())
            {
                if (block.ValueKind != JsonValueKind.Object) continue;
                string? kind = Text(block, "type");
                if (kind == "tool_result")
                {
                    answered = true;
                    if (Text(block, "tool_use_id") is { } id) turn.Pending.RemoveAll(p => p.Id == id);
                }
                else if (kind == "text" && text.Length == 0) text = Text(block, "text") ?? "";
            }
        }
        else return;

        if (text.StartsWith("[Request interrupted by user", StringComparison.Ordinal))
        {
            turn.Pending.Clear();
            turn.Set(AgentState.Idle, "Interrompido");
        }
        else if (answered) turn.Set(AgentState.Working, Thinking);
        else
        {
            turn.Pending.Clear();   // pedido novo: o que ficou sem resposta foi abandonado
            // Comando local (/model, /clear, !comando) não gera resposta do modelo.
            if (text.StartsWith("<local-command-std", StringComparison.Ordinal) || text.StartsWith("<bash-", StringComparison.Ordinal)) turn.Set(AgentState.Idle, Ready);
            else turn.Set(AgentState.Working, Thinking);
        }
    }

    static bool ApplyAssistant(Turn turn, JsonElement message, JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Array) return false;
        bool applied = false;
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;
            string? kind = Text(block, "type");
            if (kind == "tool_use")
            {
                string name = Text(block, "name") ?? "";
                turn.Pending.Add((Text(block, "id") ?? "", name, Describe(name, block)));
                turn.Set(AgentState.Working, Thinking);
            }
            else if (kind is "text" or "thinking")
            {
                // Sem motivo ainda, ou com ferramenta a caminho, o turno continua; qualquer outro motivo o encerra.
                if (Text(message, "stop_reason") is not (null or "tool_use" or "pause_turn"))
                {
                    turn.Pending.Clear();
                    turn.Set(AgentState.Done, "Tarefa concluída");
                }
                else turn.Set(AgentState.Working, Thinking);
            }
            else continue;
            applied = true;
        }
        return applied;
    }

    static string Describe(string tool, JsonElement block)
    {
        JsonElement input = block.TryGetProperty("input", out var i) && i.ValueKind == JsonValueKind.Object ? i : default;
        string? Arg(string name) => input.ValueKind == JsonValueKind.Object ? Text(input, name) : null;
        string FileName()
        {
            var name = Path.GetFileName(Arg("file_path") ?? Arg("notebook_path") ?? "");
            return name.Length > 0 ? name : "arquivo";
        }

        return tool switch
        {
            "AskUserQuestion" => "Esperando sua resposta",
            "ExitPlanMode" => "Plano pronto para aprovar",
            "Edit" or "Write" or "NotebookEdit" => "Editando " + FileName(),
            "Read" => "Lendo " + FileName(),
            "Bash" or "PowerShell" => OneLine(Arg("description")) is { Length: > 0 } d ? d : "Executando comando",
            "Grep" or "Glob" => "Procurando no projeto",
            "WebFetch" or "WebSearch" => "Pesquisando na web",
            "Agent" or "Task" => "Coordenando agentes",
            _ => "Usando ferramentas"
        };
    }

    static string OneLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= MaxDescription ? line : line[..(MaxDescription - 1)].TrimEnd() + "…";
    }

    static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool IsTrue(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
