namespace TzOrbity;

public enum FocusPhase { Focus, ShortBreak, LongBreak }
public enum LiveKind { None, Pomodoro, Timer, Stopwatch }

/// <summary>Informação mostrada na pílula recolhida enquanto algo roda em segundo plano.</summary>
public sealed record LiveInfo(LiveKind Kind, string Label, string Time, int Extra);

/// <summary>
/// Relógio baseado em timestamp monotônico: sem deriva, sem depender do intervalo do timer de UI.
/// </summary>
public abstract class ClockBase
{
    long _startTs;
    TimeSpan _accum;
    public bool Running { get; private set; }
    public DateTime StartedAt { get; private set; }

    public TimeSpan Elapsed => _accum + (Running
        ? TimeSpan.FromSeconds((Stopwatch.GetTimestamp() - _startTs) / (double)Stopwatch.Frequency)
        : TimeSpan.Zero);

    public bool Touched => Running || _accum > TimeSpan.Zero;

    public void Start() { if (Running) return; _startTs = Stopwatch.GetTimestamp(); StartedAt = DateTime.UtcNow; Running = true; }
    public void Pause() { if (!Running) return; _accum = Elapsed; Running = false; }
    public void Clear() { _accum = TimeSpan.Zero; Running = false; }
    /// <summary>Só o harness: coloca o relógio no meio do caminho para a foto e a medição.</summary>
    internal void Skip(TimeSpan ahead) => _accum += ahead;
}

public sealed class PomodoroClock : ClockBase
{
    public FocusPhase Phase { get; set; } = FocusPhase.Focus;
    public int Completed { get; set; }

    public TimeSpan Total => TimeSpan.FromMinutes(Math.Max(1, Phase switch
    {
        FocusPhase.Focus => Settings.Current.FocusMinutes,
        FocusPhase.ShortBreak => Settings.Current.ShortBreakMinutes,
        _ => Settings.Current.LongBreakMinutes
    }));

    public TimeSpan Remaining { get { var r = Total - Elapsed; return r < TimeSpan.Zero ? TimeSpan.Zero : r; } }
    public double Progress => Math.Clamp(Elapsed.TotalSeconds / Total.TotalSeconds, 0, 1);
    public string PhaseLabel => Phase switch { FocusPhase.Focus => "Foco", FocusPhase.ShortBreak => "Pausa curta", _ => "Pausa longa" };
}

public sealed class CountdownClock : ClockBase
{
    public int Minutes => Math.Clamp(Settings.Current.TimerMinutes, 0, 180);
    public int Seconds => Math.Clamp(Settings.Current.TimerSeconds, 0, 59);
    /// <summary>Duração total configurada (mínimo de 5 s).</summary>
    public TimeSpan Total => TimeSpan.FromSeconds(Math.Max(5, Minutes * 60 + Seconds));
    public TimeSpan Remaining { get { var r = Total - Elapsed; return r < TimeSpan.Zero ? TimeSpan.Zero : r; } }
    public double Progress => Math.Clamp(Elapsed.TotalSeconds / Total.TotalSeconds, 0, 1);
    /// <summary>Duração no formato usado no aviso de fim (ex.: "1 min 30 s").</summary>
    public string TotalLabel
    {
        get
        {
            int m = (int)Total.TotalMinutes, s = Total.Seconds;
            if (m == 0) return $"{s} s";
            return s == 0 ? $"{m} min" : $"{m} min {s} s";
        }
    }
}

public sealed class StopwatchClock : ClockBase
{
    public List<TimeSpan> Laps { get; } = new();
}

/// <summary>
/// Pomodoro, Timer e Cronômetro independentes: os três podem rodar ao mesmo tempo.
/// A pílula recolhida mostra o que foi iniciado por último.
/// </summary>
public sealed class FocusService
{
    public PomodoroClock Pomo { get; } = new();
    public CountdownClock Timer { get; } = new();
    public StopwatchClock Watch { get; } = new();
    /// <summary>Minutos de foco por dia e sequência, em %AppData%\TzOrbity\focus-history.json (ver FocusLog).</summary>
    readonly JsonStore<FocusLog> _hist = new("focus-history");
    public FocusLog History => _hist.Data;

    /// <summary>Disparado ~4x/s enquanto algo roda e a cada mudança de estado.</summary>
    public event Action? Tick;
    /// <summary>Timer ou Pomodoro terminou naturalmente (pular fase não conta).</summary>
    public event Action? Finished;

    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(250) };
    bool _stopped;

    public FocusService() { _t.Tick += OnTick; }

    public void Stop()
    {
        _stopped = true;
        _t.Stop();
        _t.Tick -= OnTick;
        Pomo.Pause();
        Timer.Pause();
        Watch.Pause();
        _hist.Flush();
    }

    public bool AnyRunning => Pomo.Running || Timer.Running || Watch.Running;
    internal static string FormatRemaining(TimeSpan t) =>
        K.Fmt(TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, t.TotalSeconds))));

    // ---------- Pomodoro ----------
    public void PomoToggle() { if (Pomo.Running) Pomo.Pause(); else Pomo.Start(); Changed(); }
    public void PomoReset() { Pomo.Clear(); Changed(); }
    public static (int Min, int Max) PomoRange(FocusPhase phase) => phase switch
    {
        FocusPhase.Focus => (5, 90),
        FocusPhase.ShortBreak => (1, 30),
        _ => (5, 60)
    };

    void RestartPhase()
    {
        bool running = Pomo.Running;
        Pomo.Clear();
        if (running) Pomo.Start();
    }

    public void PomoSelect(bool focus)
    {
        if ((Pomo.Phase == FocusPhase.Focus) == focus) return;
        Pomo.Phase = focus ? FocusPhase.Focus : FocusPhase.ShortBreak;
        RestartPhase();
        Changed();
    }

    public void PomoSetMinutes(int minutes)
    {
        var (min, max) = PomoRange(Pomo.Phase);
        minutes = Math.Clamp(minutes, min, max);
        if (minutes == Pomo.Total.TotalMinutes) return;
        var cfg = Settings.Current;
        switch (Pomo.Phase)
        {
            case FocusPhase.Focus: cfg.FocusMinutes = minutes; break;
            case FocusPhase.ShortBreak: cfg.ShortBreakMinutes = minutes; break;
            case FocusPhase.LongBreak: cfg.LongBreakMinutes = minutes; break;
        }
        RestartPhase();
        Settings.Apply(SettingsChange.Behavior);
        Changed();
    }
    public void PomoSkip() { CompletePomo(false); }

    // ---------- Timer ----------
    public void TimerToggle() { if (Timer.Running) Timer.Pause(); else Timer.Start(); Changed(); }
    // Comando rápido e IPC: Timer.Start() sozinho não liga o tique, e o tempo corria sem atualizar nem terminar.
    public void TimerStart() { Timer.Start(); Changed(); }
    public void TimerPause() { Timer.Pause(); Changed(); }
    public void TimerReset() { Timer.Clear(); Changed(); }
    /// <summary>Começa um timer novo, do zero, mesmo com outro em andamento.</summary>
    public void TimerBegin(int minutes, int seconds = 0) { Timer.Clear(); TimerSet(minutes, seconds); TimerStart(); }
    public void TimerSet(int minutes, int seconds = 0)
    {
        int total = Math.Clamp(minutes * 60 + Math.Clamp(seconds, 0, 59), 5, 180 * 60 + 59);
        Settings.Current.TimerMinutes = total / 60;
        Settings.Current.TimerSeconds = total % 60;
        Settings.Save();
        if (!Timer.Running) Timer.Clear();
        Changed();
    }

    /// <summary>Ajusta o timer por partes (rolagem sobre os minutos ou sobre os segundos).</summary>
    public void TimerAdjust(int deltaMinutes, int deltaSeconds)
    {
        // Soma em segundos TOTAIS (10:00 -1 s = 9:59, 10:59 +1 s = 11:00): antes os segundos eram clampados em
        // 0..59 antes da soma, então em :00 descer e em :59 subir não faziam nada. O piso/teto ficam no TimerSet.
        int total = Timer.Minutes * 60 + Timer.Seconds + deltaMinutes * 60 + deltaSeconds;
        TimerSet(total / 60, total % 60);
    }

    // ---------- Cronômetro ----------
    public void WatchToggle() { if (Watch.Running) Watch.Pause(); else Watch.Start(); Changed(); }
    public void WatchReset() { Watch.Clear(); Watch.Laps.Clear(); Changed(); }
    public void WatchLap() { if (Watch.Running) { Watch.Laps.Add(Watch.Elapsed); Changed(); } }

    void Changed()
    {
        if (_stopped) return;
        if (AnyRunning) { if (!_t.IsEnabled) _t.Start(); } else _t.Stop();
        Hub.EvaluateDnd();     // iniciou/pausou/zerou o foco: segura ou libera os banners
        Tick?.Invoke();
    }

    void OnTick(object? s, EventArgs e)
    {
        if (Pomo.Running && Pomo.Remaining <= TimeSpan.Zero) { CompletePomo(true); return; }
        if (Timer.Running && Timer.Remaining <= TimeSpan.Zero) { CompleteTimer(); return; }
        if (!AnyRunning) { _t.Stop(); }
        Tick?.Invoke();
    }

    void CompleteTimer()
    {
        Hub.Notify("Timer", "Timer finalizado", $"{Timer.TotalLabel} concluídos.", true, bypassDnd: true);   // é um alarme que o próprio usuário armou
        Timer.Clear();
        Finished?.Invoke();
        Changed();
    }

    void CompletePomo(bool notify)
    {
        var S = Settings.Current;
        bool wasFocus = Pomo.Phase == FocusPhase.Focus;
        if (wasFocus && notify)
        {
            Pomo.Completed++;
            // Histórico: entra o tempo configurado da sessão (pausa não conta, e pular fase não grava).
            _hist.Data.Add(DateOnly.FromDateTime(DateTime.Now), S.FocusMinutes);
            _hist.Save();
        }
        Pomo.Phase = wasFocus
            ? (Pomo.Completed > 0 && Pomo.Completed % Math.Max(1, S.SessionsBeforeLongBreak) == 0 ? FocusPhase.LongBreak : FocusPhase.ShortBreak)
            : FocusPhase.Focus;
        Pomo.Clear();
        if (notify)
        {
            // Fim do foco: o próprio aviso carrega o resumo do que chegou enquanto você estava concentrado.
            var held = wasFocus ? Hub.TakeHeld() : new List<InboxItem>();
            string txt = wasFocus ? $"Hora de descansar ({Pomo.PhaseLabel.ToLowerInvariant()})." : "Vamos voltar ao foco.";
            if (held.Count > 0) txt += held.Count == 1 ? " 1 notificação esperando no Inbox." : $" {held.Count} notificações esperando no Inbox.";
            Hub.Notify("Foco", wasFocus ? "Sessão de foco concluída" : "Pausa terminou", txt, true, bypassDnd: true);
            Finished?.Invoke();
        }
        if (S.AutoStartNextPhase) Pomo.Start();
        Changed();
    }

    /// <summary>O que aparece na pílula: o relógio iniciado mais recentemente + quantos outros rodam.</summary>
    public LiveInfo? Primary()
    {
        var running = new List<(LiveKind k, DateTime at)>();
        if (Pomo.Running) running.Add((LiveKind.Pomodoro, Pomo.StartedAt));
        if (Timer.Running) running.Add((LiveKind.Timer, Timer.StartedAt));
        if (Watch.Running) running.Add((LiveKind.Stopwatch, Watch.StartedAt));
        if (running.Count == 0) return null;
        var top = running.OrderByDescending(r => r.at).First();
        return top.k switch
        {
            LiveKind.Pomodoro => new LiveInfo(top.k, Pomo.PhaseLabel, FormatRemaining(Pomo.Remaining), running.Count - 1),
            LiveKind.Timer => new LiveInfo(top.k, "Timer", FormatRemaining(Timer.Remaining), running.Count - 1),
            _ => new LiveInfo(top.k, "Cronômetro", K.Fmt(Watch.Elapsed), running.Count - 1)
        };
    }
}

public class WaterData
{
    public string Date { get; set; } = "";
    public int Glasses { get; set; }
    public int PreviousDaysMask { get; set; } // bits 1 a 6 relativos a Date; o dia 0 vem de Glasses
    public int Goal { get; set; } = 8;
    public bool Reminders { get; set; } = true;
    public int ReminderMinutes { get; set; } = 60;
}

/// <summary>Contador de copos d'água do dia, com lembretes opcionais pela própria ilha.</summary>
public sealed class WaterTracker
{
    readonly JsonStore<WaterData> _s = new("water");
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMinutes(1) };
    bool _stopped;
    DateTime _lastRemind = DateTime.Now;
    public event Action? Changed;

    public int Goal => Math.Clamp(_s.Data.Goal, 1, 12);
    public bool Reminders => _s.Data.Reminders;
    public int ReminderMinutes => Math.Max(5, _s.Data.ReminderMinutes);

    // O bit zero também funciona para arquivos antigos, que só guardavam Date e Glasses.
    public int DrinkingDaysMask => (Glasses > 0 ? 1 : 0) | (_s.Data.PreviousDaysMask & 0x7E);

    public int Glasses
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var data = _s.Data;
            if (data.Date != date)
            {
                int days = DateOnly.TryParseExact(data.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var previous) ? today.DayNumber - previous.DayNumber : 7;
                int mask = (data.PreviousDaysMask & 0x7E) | (data.Glasses > 0 ? 1 : 0);
                data.PreviousDaysMask = days is > 0 and < 7 ? (mask << days) & 0x7E : 0;
                data.Date = date;
                data.Glasses = 0;
                _s.Save();
            }
            return Math.Clamp(_s.Data.Glasses, 0, Goal);
        }
    }

    public void Set(int n)
    {
        _ = Glasses;
        _s.Data.Glasses = Math.Clamp(n, 0, Goal);
        _s.Save();
        _lastRemind = DateTime.Now;
        Changed?.Invoke();
    }

    public void SetReminders(bool on)
    {
        _s.Data.Reminders = on;
        _lastRemind = DateTime.Now;
        _s.Save();
        Changed?.Invoke();
    }

    /// <summary>Define a meta diária de copos (1 a 12; cada copo = 250 ml) e guarda no mesmo JSON.</summary>
    public void SetGoal(int n)
    {
        _ = Glasses;                       // normaliza a data antes de limitar os copos à nova meta
        int goal = Math.Clamp(n, 1, 12);
        if (goal == Math.Clamp(_s.Data.Goal, 1, 12)) return;
        _s.Data.Goal = goal;
        _s.Data.Glasses = Math.Clamp(_s.Data.Glasses, 0, goal);
        _s.Save();
        Changed?.Invoke();
    }

    bool _started;

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        _t.Tick += OnTick;
        _t.Start();
    }

    void OnTick(object? sender, EventArgs e)
    {
        string previous = _s.Data.Date;
        int glasses = Glasses;
        if (previous != _s.Data.Date) Changed?.Invoke();
        if (!Reminders || glasses >= Goal) return;
        var now = DateTime.Now;
        if (now.Hour < 8 || now.Hour >= 22) return;
        if ((now - _lastRemind).TotalMinutes < Math.Max(15, _s.Data.ReminderMinutes)) return;
        _lastRemind = now;
        Hub.Notify("Água", "Hora de beber água", $"{Glasses} de {Goal} copos hoje.", false);
    }

    public void Stop()
    {
        _s.Flush();
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _t.Tick -= OnTick;
    }
}
