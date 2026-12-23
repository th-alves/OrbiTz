namespace TzIsland;

/// <summary>
/// Proteção de abertura: se o app morrer sem fechar (trava, exceção fora do dispatcher, encerramento à força),
/// a abertura seguinte poderia travar de novo pelos mesmos ajustes — e o usuário não teria como chegar às
/// Configurações para consertar. Duas mortes seguidas abrem em **modo seguro** (ajustes padrão, arquivo antigo
/// preservado ao lado) e avisam na ilha.
///
/// De propósito, não usa JSON: é a primeira coisa que roda, antes de qualquer leitura de configuração.
/// </summary>
public static class BootGuard
{
    /// <summary>Tentativas seguidas que disparam o modo seguro.</summary>
    public const int Limit = 2;

    static readonly object Gate = new();

    public static string StatePath(string dir) => Path.Combine(dir, "boot.state");

    /// <summary>
    /// Grava o estado por troca atômica: um arquivo parcial (queda no meio da escrita) nunca substitui a marca
    /// válida, e o temporário não fica para trás. O <see cref="Gate"/> serializa leitura-modificação-escrita
    /// entre threads da mesma sessão (o app tem um único escritor: a instância principal).
    /// </summary>
    static void WriteState(string path, string text)
    {
        lock (Gate)
        {
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temp = path + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                File.Move(temp, path, true);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception e) { Log.Write("boot guard: " + e.Message); }
            }
        }
    }

    /// <summary>Quantas aberturas seguidas terminaram sem fechar normalmente (0 = a última foi saudável).</summary>
    public static int Fails(string dir)
    {
        try
        {
            var f = StatePath(dir);
            if (!File.Exists(f)) return 0;
            var first = File.ReadLines(f).FirstOrDefault();
            return int.TryParse(first, out var n) ? Math.Clamp(n, 0, 1000) : 0;
        }
        catch { return 0; }
    }

    /// <summary>Conta esta tentativa. Chamado só pela instância principal, antes de ler os ajustes.</summary>
    public static int RegisterAttempt(string dir, string version)
    {
        lock (Gate)   // leitura e escrita no mesmo lock: chamadas concorrentes não perdem incrementos
        {
            int fails = Math.Min(Fails(dir) + 1, 1000);
            try { WriteState(StatePath(dir), fails + Environment.NewLine + version); }
            catch (Exception e) { Log.Write("boot guard: " + e.Message); }
            return fails;
        }
    }

    /// <summary>Abertura que chegou ao fim: a próxima começa limpa.</summary>
    public static void Healthy(string dir) => Remove(StatePath(dir));

    // ---------------- Fechamento inesperado ----------------
    // O `boot.state` acima é apagado aos 15 s de vida; uma queda depois disso passaria calada. Este segundo
    // arquivo fica enquanto o app roda e só sai no fechamento normal (`OnExit`).

    public static string RunningPath(string dir) => Path.Combine(dir, "running.state");

    /// <summary>A sessão anterior não fechou normalmente? (o arquivo de sessão sobrou no disco)</summary>
    public static bool WasRunning(string dir) => File.Exists(RunningPath(dir));

    /// <summary>Marca a sessão atual como em execução. Chamado só pela instância principal, na abertura.</summary>
    public static void MarkRunning(string dir)
    {
        try { WriteState(RunningPath(dir), DateTime.Now.ToString("o")); }
        catch (Exception e) { Log.Write("boot guard: " + e.Message); }
    }

    /// <summary>Fechamento normal: a próxima abertura não acusa nada.</summary>
    public static void CleanExit(string dir) => Remove(RunningPath(dir));

    /// <summary>
    /// Causa provável da queda: uma exceção não tratada grava a assinatura aqui antes de o processo morrer.
    /// Sem isso (fim à força, StackOverflow) a linha não existe e a abertura seguinte não mostra aviso.
    /// </summary>
    public static string Signature(object? error)
    {
        if (error is not Exception e) return "";
        string msg = Diagnostics.Sanitize(e.Message.Replace('\n', ' ').Replace('\r', ' ').Trim());
        return $"{e.GetType().Name}: {(msg.Length <= 100 ? msg : msg[..100] + "…")}";
    }

    /// <summary>Grava a causa provável na marca da sessão (lida na abertura seguinte).</summary>
    public static void NoteFail(string dir, string reason)
    {
        try { WriteState(RunningPath(dir), DateTime.Now.ToString("o") + Environment.NewLine + reason); }
        catch (Exception e) { Log.Write("boot guard: " + e.Message); }
    }

    /// <summary>A causa anotada por <see cref="NoteFail"/>; nula quando não houve tempo de gravar.</summary>
    public static string? LastReason(string dir)
    {
        try
        {
            var lines = File.ReadLines(RunningPath(dir)).Skip(1).ToList();
            string reason = lines.Count > 0 ? lines[0].Trim() : "";
            return reason.Length > 0 ? reason : null;
        }
        catch { return null; }
    }

    /// <summary>Apaga a marca sem estourar e sem gravar nada em log quando ela não existe.</summary>
    static void Remove(string path)
    {
        lock (Gate)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Log.Write("boot guard: " + e.Message); }
        }
    }

    /// <summary>
    /// Texto do aviso de fechamento inesperado; nulo quando a última sessão fechou normalmente ou quando
    /// não há causa registrada. Processo encerrado à força (terminal, Gerenciador de Tarefas, testes) não
    /// gera aviso: só uma exceção não tratada anotada por <see cref="NoteFail"/> acusa queda de verdade.
    /// </summary>
    public static (string Title, string Text)? CrashNotice(bool wasRunning, string? reason = null)
    {
        if (!wasRunning || string.IsNullOrWhiteSpace(reason)) return null;
        return ("O app fechou inesperadamente",
                $"Na última vez o TzIsland não encerrou direito ({reason}). Se repetir, abra Configurações → Diagnóstico e copie o relatório.");
    }
}
