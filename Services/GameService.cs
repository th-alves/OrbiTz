using System.Diagnostics;

namespace TzOrbity;

/// <summary>
/// Modo jogo: com um jogo em tela cheia ou janela sem bordas em primeiro plano, aplica o perfil do app (ou o
/// padrão das Configurações): corta animações decorativas, desliga os olhos, segura banners no Inbox e suspende
/// as consultas periódicas de clima, calendário, agentes e atualizações. Ao sair, tudo volta e os avisos
/// segurados viram um resumo. A ilha continua WS_EX_NOACTIVATE, então nunca rouba o foco do jogo.
/// </summary>
public static class Game
{
    public static bool Active { get; private set; }
    public static string App { get; private set; } = "";
    public static GameActions Actions { get; private set; }
    public static bool QuietAnimations => (Actions & GameActions.QuietAnimations) != 0;
    public static bool HideEyes => (Actions & GameActions.HideEyes) != 0;
    public static bool HoldBanners => (Actions & GameActions.HoldBanners) != 0;
    public static bool PauseServices => (Actions & GameActions.PauseServices) != 0;
    /// <summary>Resumo da última partida (para o Diagnóstico): tempo, quadros da ilha e CPU média.</summary>
    public static string LastSummary { get; private set; } = "";
    public static event Action? Changed;

    static bool _servicesPaused;
    static string _sessionApp = "";
    static long _sessionStart, _sessionFrames, _sessionLongFrames;

    /// <summary>Regra pura: sem modo jogo, nada; perfil do app manda; senão, as ações padrão.</summary>
    public static GameActions Resolve(AppSettings s, string app)
    {
        if (!s.GameMode || string.IsNullOrWhiteSpace(app)) return GameActions.None;
        var profile = s.GameProfiles.FirstOrDefault(p => string.Equals(p.App, app, StringComparison.OrdinalIgnoreCase));
        return profile != null ? profile.Actions : s.GameDefaultActions;
    }

    /// <summary>
    /// O que vale para o app em tela cheia. As reduções são só de jogo, ou de quem tem perfil. Vídeo, apresentação e
    /// trabalho em tela cheia seguem como sempre; só que, com a ilha escondida, os avisos esperam: ninguém os veria.
    /// </summary>
    public static GameActions ActionsFor(AppSettings s, string app, bool game, bool hidden)
    {
        if (string.IsNullOrWhiteSpace(app)) return GameActions.None;
        bool named = s.GameProfiles.Any(p => string.Equals(p.App, app, StringComparison.OrdinalIgnoreCase));
        var actions = game || named ? Resolve(s, app) : GameActions.None;
        return hidden && !game ? actions | GameActions.HoldBanners : actions;
    }

    /// <summary>Nome do processo de uma janela (sem .exe); vazio para a própria ilha ou quando não dá para ler.</summary>
    public static string AppOf(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero) return "";
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) return "";
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return ""; }
    }

    public static string ForegroundApp() => AppOf(Native.GetForegroundWindow());

    /// <summary>Chamado pela ilha quando a janela em primeiro plano muda ou a varredura de 2 s roda.</summary>
    public static void Evaluate(bool fullscreen, string app, bool game = true, bool hidden = false)
    {
        var actions = fullscreen ? ActionsFor(Settings.Current, app, game, hidden) : GameActions.None;
        bool active = actions != GameActions.None;
        string a = active ? app : "";
        if (active == Active && a == App && actions == Actions) return;
        bool was = Active;
        string prev = App;
        if (was) EndSession();
        Active = active; App = a; Actions = actions;
        if (active)
        {
            BeginSession(a);
            string what = game ? "jogo" : "tela cheia";
            Log.Write(was ? $"{what}: {prev} → {a} · {Describe(actions)}" : $"{what}: {a} · {Describe(actions)}");
        }
        else if (was) Log.Write("tela cheia: fim · " + LastSummary);
        ApplyServices();
        Changed?.Invoke();
    }

    static void BeginSession(string app)
    {
        _sessionApp = app;
        _sessionStart = Environment.TickCount64;
        _sessionFrames = MotionStats.Frames;
        _sessionLongFrames = MotionStats.LongFrames;
        Perf.Sample();
    }

    static void EndSession()
    {
        Perf.Sample();
        double secs = Math.Max(.1, (Environment.TickCount64 - _sessionStart) / 1000.0);
        long frames = MotionStats.Frames - _sessionFrames;
        long longFrames = MotionStats.LongFrames - _sessionLongFrames;
        LastSummary = $"{_sessionApp} · {secs:0} s · {frames} quadro(s) da ilha ({longFrames} longo(s)) · CPU {Perf.CpuPercent:0.0}%";
        _sessionApp = "";
    }

    static void ApplyServices()
    {
        bool pause = Active && PauseServices;
        if (pause == _servicesPaused) return;
        _servicesPaused = pause;
        if (pause)
        {
            Svc.Weather.Suspend(); Svc.Calendar.Suspend();
            Svc.Agents.Suspend(); Svc.Updates.SuspendBackground();
        }
        else
        {
            if (!Eco.Active) { Svc.Weather.Resume(); Svc.Calendar.Resume(); }
            Svc.Agents.Resume(); Svc.Updates.ResumeBackground();
        }
    }

    /// <summary>Ações em pt-BR para o log e o Diagnóstico.</summary>
    public static string Describe(GameActions a)
    {
        if (a == GameActions.None) return "nenhuma";
        var parts = new List<string>();
        if ((a & GameActions.QuietAnimations) != 0) parts.Add("animações cortadas");
        if ((a & GameActions.HideEyes) != 0) parts.Add("olhos desligados");
        if ((a & GameActions.HoldBanners) != 0) parts.Add("avisos segurados");
        if ((a & GameActions.PauseServices) != 0) parts.Add("serviços em pausa");
        return string.Join(", ", parts);
    }

    public static string Line()
    {
        string state = Active ? $"ativo ({App}: {Describe(Actions)})" : "inativo";
        return LastSummary.Length > 0 ? $"{state} · último: {LastSummary}" : state;
    }
}
