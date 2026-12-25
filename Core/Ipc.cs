using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace TzOrbity;

public class IpcMessage
{
    public string Type { get; set; } = "";
    public string? Title { get; set; }
    public string? Text { get; set; }
    public string? Agent { get; set; }
    public string? State { get; set; }
    public double? Progress { get; set; }
    public double? UsageSession { get; set; }
    public double? UsageWeekly { get; set; }
    /// <summary>Segundos (timer) ou fração de 0–1 (volume).</summary>
    public double? Value { get; set; }
    /// <summary>Modo/ação: on|off|toggle, start|pause|stop, play|pause|next|prev, id da página.</summary>
    public string? Mode { get; set; }
}

/// <summary>
/// Linha de comando (usada por scripts, AutoHotkey, Stream Deck e hooks):
///   TzOrbity.exe --notify "Título" "Texto"
///   TzOrbity.exe --agent claude --state working|needs_input|done|idle [--message "..."] [--progress 40]
///   TzOrbity.exe --timer 25m [--start|--pause|--stop]
///   TzOrbity.exe --dnd on|off|toggle
///   TzOrbity.exe --volume 40|+5|-5   ·   --mute on|off|toggle
///   TzOrbity.exe --page media|focus|system|...
///   TzOrbity.exe --media play|pause|next|prev|toggle
///   TzOrbity.exe --routine "dnd on; timer 25m start; page focus"   (ou o nome de uma rotina salva)
/// </summary>
public static class Cli
{
    /// <summary>
    /// Só o que pode ser opção: o texto de um aviso vem de outros programas (assunto de e-mail, resposta de um agente), e um
    /// que fosse "--disconnect-claude" não pode valer como ordem.
    /// </summary>
    internal static string[] Switches(string[] a)
    {
        int notify = At(a, "--notify");
        if (notify >= 0) a = a[..(notify + 1)];
        return a.Where((_, i) => !IsText(a, i)).ToArray();
    }

    static bool IsText(string[] a, int i) => i > 0 && a[i - 1] is ("--message" or "--routine") && !IsText(a, i - 1);

    static int At(string[] a, string key)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] == key && !IsText(a, i)) return i;
        return -1;
    }

    public static IpcMessage? Parse(string[] a)
    {
        string? Val(string k) { int i = At(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        bool Has(string k) => At(a, k) >= 0;
        double? Num(string k) => double.TryParse(Val(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

        int n = At(a, "--notify");
        if (n >= 0)
            return new IpcMessage
            {
                Type = "notify",
                Title = n + 1 < a.Length ? a[n + 1] : "",
                Text = n + 2 < a.Length && !a[n + 2].StartsWith("--", StringComparison.Ordinal) ? a[n + 2] : ""
            };
        if (Val("--routine") is { } routine)
            return new IpcMessage { Type = "routine", Mode = routine };
        if (Has("--agent"))
            return new IpcMessage
            {
                Type = "agent", Agent = AgentOf(Val("--agent"), Environment.GetEnvironmentVariable("CURSOR_VERSION")), State = Val("--state"), Text = Val("--message"),
                Progress = Num("--progress"), UsageSession = Num("--usage-session"), UsageWeekly = Num("--usage-weekly")
            };
        if (Val("--timer") is { } timer)
        {
            if (!TryDuration(timer, out var secs)) return null;
            return new IpcMessage { Type = "timer", Value = secs, Mode = Has("--pause") ? "pause" : Has("--stop") ? "stop" : "start" };
        }
        if (Val("--dnd") is { } dnd)
            return new IpcMessage { Type = "dnd", Mode = dnd.Equals("on", StringComparison.OrdinalIgnoreCase) ? "on" : dnd.Equals("off", StringComparison.OrdinalIgnoreCase) ? "off" : "toggle" };
        if (Val("--volume") is { } vol)
        {
            var s = vol.Trim();
            bool relative = s.StartsWith('+') || s.StartsWith('-');
            if (!double.TryParse(relative ? s[1..] : s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
            // Relativo é resolvido na instância principal (esta não tem o serviço de áudio aberto).
            if (relative) return new IpcMessage { Type = "volume", Value = d / 100, Mode = s.StartsWith('-') ? "down" : "up" };
            if (d > 1.5) d /= 100;                            // 40 = 40%; 0,4 = 40%
            return new IpcMessage { Type = "volume", Value = Math.Clamp(d, 0, 1) };
        }
        if (Val("--mute") is { } mute)
            return new IpcMessage { Type = "mute", Mode = mute.Equals("on", StringComparison.OrdinalIgnoreCase) ? "on" : mute.Equals("off", StringComparison.OrdinalIgnoreCase) ? "off" : "toggle" };
        if (Val("--page") is { } page)
            return new IpcMessage { Type = "page", Mode = page };
        if (Val("--media") is { } media)
            return new IpcMessage { Type = "media", Mode = media };
        return null;
    }

    /// <summary>O Cursor também roda os hooks gravados para o Claude Code: sem isto, a ilha anunciaria o agente errado.</summary>
    internal static string? AgentOf(string? agent, string? cursorVersion) =>
        !string.IsNullOrEmpty(cursorVersion) && string.Equals(agent, "claude", StringComparison.OrdinalIgnoreCase) ? "cursor" : agent;

    /// <summary>Aceita 25m, 90s, 1h30m, 45 (minutos) e devolve segundos.</summary>
    public static bool TryDuration(string text, out double seconds)
    {
        seconds = 0;
        var s = text.Trim().ToLowerInvariant();
        if (s.Length == 0) return false;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var plain)) { seconds = plain * 60; return plain > 0; }
        double total = 0; int i = 0; bool any = false;
        while (i < s.Length)
        {
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
            if (start == i || !double.TryParse(s[start..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return false;
            if (i >= s.Length) return false;
            total += s[i] switch { 'h' => n * 3600, 'm' => n * 60, 's' => n, _ => -1 };
            if (total < 0) return false;
            any = true; i++;
        }
        seconds = total;
        return any && total > 0;
    }
}

public static class Ipc
{
    // Parte do id da instalação, que não muda: hooks e atalhos já instalados falam com este pipe.
    const string PipeName = Rebrand.InstallId + ".ipc.v2";
    /// <summary>Aceitadores em paralelo. Com um só (max 1 instância, recriada a cada leitura), quem
    /// conectava na janela entre a leitura e a recriação do pipe ficava sem atendimento.</summary>
    const int Workers = 4;
    // A linha de comando do Windows pode ter 32 Ki caracteres; o JSON pode escapar cada
    // caractere em até seis. O limite comporta esse caso sem aceitar mensagens ilimitadas.
    internal const int MaxMessageChars = 256 * 1024;
    static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    public static void Send(IpcMessage m)
    {
        // Duas tentativas: a primeira pode cair exatamente na janela em que o servidor fecha e
        // recria o pipe. Antes o catch engolia isso e o comando (timer, volume, notificação) sumia.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                // Identification: quem estiver do outro lado não pode agir em nome deste usuário.
                using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification);
                c.Connect(1500);
                if (!Ours(c)) return;
                using var w = new StreamWriter(c) { AutoFlush = true };
                w.WriteLine(JsonSerializer.Serialize(m));
                return;
            }
            catch { if (attempt == 0) Thread.Sleep(150); /* instância principal indisponível */ }
        }
    }

    /// <summary>
    /// O nome do pipe é da máquina toda: outra conta poderia criá-lo antes e receber os avisos deste usuário.
    /// <c>CurrentUserOnly</c> não serve aqui: recusaria um terminal aberto como administrador, que fala com a ilha comum.
    /// </summary>
    internal static bool Ours(PipeStream pipe)
    {
        using var me = WindowsIdentity.GetCurrent();
        var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        return owner != null && (owner.Equals(me.User) || owner.Equals(me.Owner));
    }

    static readonly CancellationTokenSource Shutdown = new();
    static Task[] _workers = Array.Empty<Task>();
    public static Task StopServerAsync()
    {
        Shutdown.Cancel();
        return Task.WhenAll(_workers);
    }

    public static void StartServer(Action<IpcMessage> onMessage)
    {
        _workers = Enumerable.Range(0, Workers).Select(_ => Task.Run(() => AcceptLoop(onMessage))).ToArray();
    }

    static async Task AcceptLoop(Action<IpcMessage> onMessage)
    {
        var token = Shutdown.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                // `CurrentUserOnly`: só processos deste usuário podem falar com a ilha. Sem isso a proteção
                // ficaria por conta da DACL padrão do token, que varia com políticas da máquina — e quem
                // conectasse poderia trocar volume, abrir páginas e forjar notificações.
                using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, Workers,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync(token);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(ClientTimeout);
                using var r = new StreamReader(s);
                try
                {
                    var line = await ReadBoundedLineAsync(r, MaxMessageChars, deadline.Token);
                    if (line == null || deadline.IsCancellationRequested) continue;
                    var m = JsonSerializer.Deserialize<IpcMessage>(line);
                    if (m != null && !deadline.IsCancellationRequested) onMessage(m);
                }
                // Cada conexão atende uma única mensagem. Clientes que abandonam a leitura,
                // enviam JSON inválido ou excedem o limite não ocupam o worker nem enchem o log.
                catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
                catch (JsonException) { }
                catch (InvalidDataException) { }
                catch (IOException) { }
            }
            catch (Exception) when (token.IsCancellationRequested) { return; }
            catch
            {
                try { await Task.Delay(300, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            }
        }
    }

    /// <summary>Lê uma mensagem, limitando a alocação antes de encontrar o fim da linha.</summary>
    internal static async Task<string?> ReadBoundedLineAsync(TextReader reader, int maxChars, CancellationToken token)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            // Mesmo no limite, lê mais um caractere para distinguir terminador/EOF de excesso.
            int count = await reader.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, maxChars - line.Length + 1)), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (count == 0) return line.Length == 0 ? null : line.ToString();
            int end = buffer.AsSpan(0, count).IndexOfAny('\r', '\n');
            int length = end >= 0 ? end : count;
            if (length > maxChars - line.Length) throw new InvalidDataException("Mensagem IPC acima do limite.");
            line.Append(buffer, 0, length);
            // O pipe fecha após a primeira mensagem; não é preciso consumir o LF restante de um CRLF.
            if (end >= 0) return line.ToString();
        }
    }
}

public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Onde o Gerenciador de Tarefas guarda o "desativado" de cada item de inicialização.
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string ValueName = Rebrand.Name;

    public static void Set(bool on)
    {
        // No pacote da Store o registro é uma cópia particular do app: a chave Run não valeria.
        if (Packaged.Is) _ = Packaged.StartupAsync(on);
        else Set(RunKey, ApprovedKey, Environment.ProcessPath, on);
    }

    /// <summary>Passa o início com o Windows do valor do nome antigo para o novo.</summary>
    public static void MigrateValue() => MigrateValue(RunKey, ApprovedKey, Environment.ProcessPath);

    // As chaves (sob HKCU) e o executável entram por parâmetro para o teste não tocar na Run real.
    internal static void Set(string runKey, string approvedKey, string? exe, bool on)
    {
        try
        {
            var value = $"\"{exe}\"";
            string[] stale;
            if (on && OtherInstallOn(runKey, exe)) return;
            // Chamado a cada ajuste: sem diferença, não escreve no registro.
            using (var read = Registry.CurrentUser.OpenSubKey(runKey))
            {
                if (read == null) return;
                var current = read.GetValue(ValueName);
                stale = on ? Array.Empty<string>()
                    : Rebrand.OldNames.Where(name => read.GetValue(name) is { } old && IsThisInstall(old, exe)).ToArray();
                if (stale.Length == 0 && (on ? Equals(current, value) : current == null)) return;
            }
            using var k = Registry.CurrentUser.OpenSubKey(runKey, true);
            if (k == null) return;
            if (on) k.SetValue(ValueName, value);
            else k.DeleteValue(ValueName, false);
            foreach (string name in stale) DeleteOld(k, approvedKey, name);
        }
        catch (Exception e) { Log.Write(e); }
    }

    internal static void MigrateValue(string runKey, string approvedKey, string? exe)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(runKey, true);
            bool moved = false;
            foreach (string name in Rebrand.OldNames)
            {
                if (run?.GetValue(name) is not { } old || !IsThisInstall(old, exe)) continue;
                // Com dois nomes antigos no registro vale o mais novo; o outro só sai.
                if (!moved)
                {
                    // Primeiro o "desativado": se algo falhar no meio, a troca de nome não reativa o app.
                    using (var approved = Registry.CurrentUser.OpenSubKey(approvedKey, true))
                        if (approved?.GetValue(name) is byte[] state)
                            approved.SetValue(ValueName, state, RegistryValueKind.Binary);
                    run.SetValue(ValueName, $"\"{exe}\"");
                    moved = true;
                }
                DeleteOld(run, approvedKey, name);
            }
        }
        catch (Exception e) { Log.Write(e); }
    }

    static void DeleteOld(RegistryKey run, string approvedKey, string name)
    {
        run.DeleteValue(name, false);
        using var approved = Registry.CurrentUser.OpenSubKey(approvedKey, true);
        approved?.DeleteValue(name, false);
    }

    // O valor antigo é desta instalação se aponta para a pasta deste executável ou para um que sumiu. Um que
    // existe em outra pasta é a versão instalada vista por um build de desenvolvimento: não é nosso.
    static bool IsThisInstall(object value, string? exe)
    {
        string command = (value as string ?? "").Trim();
        int end = command.StartsWith('"') ? command.IndexOf('"', 1) : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        string target = command.StartsWith('"')
            ? end > 0 ? command[1..end] : command[1..]
            : end >= 0 ? command[..(end + 4)] : command;
        return !File.Exists(target) || string.Equals(Path.GetDirectoryName(Path.GetFullPath(target)),
            Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase);
    }

    // Build de desenvolvimento aberto ao lado de uma instalação ainda com o nome antigo: ela já inicia com o
    // Windows. Criar o valor novo deixaria duas entradas.
    static bool OtherInstallOn(string runKey, string? exe)
    {
        using var k = Registry.CurrentUser.OpenSubKey(runKey);
        return Rebrand.OldNames.Any(name => k?.GetValue(name) is { } old && !IsThisInstall(old, exe));
    }

    public static bool IsOn() => IsOn(RunKey, Environment.ProcessPath);

    internal static bool IsOn(string runKey, string? exe)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(runKey);
            return k?.GetValue(ValueName) != null || OtherInstallOn(runKey, exe);
        }
        catch { return false; }
    }
}
