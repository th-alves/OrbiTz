using System.Windows.Threading;

namespace TzOrbity;

/// <summary>
/// Registro dos serviços (singletons). Cada módulo só inicia se estiver habilitado.
/// Os singletons são preguiçosos: a primeira leitura de <c>Svc.Foo</c> constrói só aquele serviço.
/// Antes, o primeiro acesso a qualquer campo montava os 24 serviços (7 JsonStore lendo o disco e o
/// AmbienceMixer abrindo até 8 arquivos de som) antes de a janela existir.
/// </summary>
public static class Svc
{
    // Não carregar os arquivos antes de ApplyPending, mesmo com otimizações do JIT.
    static Svc() { }

    static Lazy<T> L<T>() where T : new() => new(static () => new T(), LazyThreadSafetyMode.ExecutionAndPublication);

    static readonly Lazy<MediaService> _media = L<MediaService>();
    static readonly Lazy<BatteryService> _battery = L<BatteryService>();
    static readonly Lazy<AudioService> _audio = L<AudioService>();
    static readonly Lazy<BrightnessService> _brightness = L<BrightnessService>();
    static readonly Lazy<BluetoothService> _bluetooth = L<BluetoothService>();
    static readonly Lazy<FileTrayService> _files = L<FileTrayService>();
    static readonly Lazy<WindowsNotificationService> _winNotifs = L<WindowsNotificationService>();
    static readonly Lazy<WeatherService> _weather = L<WeatherService>();
    static readonly Lazy<CalendarService> _calendar = L<CalendarService>();
    static readonly Lazy<FocusService> _focus = L<FocusService>();
    static readonly Lazy<WaterTracker> _water = L<WaterTracker>();
    static readonly Lazy<NotesStore> _notes = L<NotesStore>();
    static readonly Lazy<TasksStore> _tasks = L<TasksStore>();
    static readonly Lazy<CameraService> _camera = L<CameraService>();
    static readonly Lazy<OrbService> _orb = L<OrbService>();
    static readonly Lazy<OrbAi> _orbAi = L<OrbAi>();
    static readonly Lazy<ContactsStore> _contacts = L<ContactsStore>();
    static readonly Lazy<AgentMonitor> _agents = L<AgentMonitor>();
    static readonly Lazy<SpectrumService> _spectrum = L<SpectrumService>();
    static readonly Lazy<NetworkService> _network = L<NetworkService>();
    static readonly Lazy<AmbienceService> _ambience = L<AmbienceService>();
    static readonly Lazy<DownloadMonitor> _downloads = L<DownloadMonitor>();
    static readonly Lazy<UpdateService> _updates = L<UpdateService>();
    static readonly Lazy<LyricsService> _lyrics = L<LyricsService>();
    static readonly Lazy<ClipboardService> _clipboard = L<ClipboardService>();
    static readonly Lazy<MixerService> _mixer = L<MixerService>();
    static readonly Lazy<SysStats> _stats = L<SysStats>();

    public static MediaService Media => _media.Value;
    public static BatteryService Battery => _battery.Value;
    public static AudioService Audio => _audio.Value;
    public static BrightnessService Brightness => _brightness.Value;
    public static BluetoothService Bluetooth => _bluetooth.Value;
    public static FileTrayService Files => _files.Value;
    public static WindowsNotificationService WinNotifs => _winNotifs.Value;
    public static WeatherService Weather => _weather.Value;
    public static CalendarService Calendar => _calendar.Value;
    public static FocusService Focus => _focus.Value;
    public static WaterTracker Water => _water.Value;
    public static NotesStore Notes => _notes.Value;
    public static TasksStore Tasks => _tasks.Value;
    public static CameraService Camera => _camera.Value;
    public static OrbService Orb => _orb.Value;
    public static OrbAi OrbAi => _orbAi.Value;
    public static ContactsStore Contacts => _contacts.Value;
    /// <summary>O microfone está aberto por conta do Orb (sem criar o serviço só para perguntar).</summary>
    public static bool OrbListening => _orb.IsValueCreated && Orb.Requested;
    public static AgentMonitor Agents => _agents.Value;
    public static SpectrumService Spectrum => _spectrum.Value;
    public static NetworkService Network => _network.Value;
    public static AmbienceService Ambience => _ambience.Value;
    public static DownloadMonitor Downloads => _downloads.Value;
    public static UpdateService Updates => _updates.Value;
    public static LyricsService Lyrics => _lyrics.Value;
    public static ClipboardService Clipboard => _clipboard.Value;
    public static MixerService Mixer => _mixer.Value;
    public static SysStats Stats => _stats.Value;

    static readonly object Gate = new();
    static DispatcherTimer? _secondaryT;
    static Queue<(string Name, Action Start, int DelayMs)>? _secondary;
    static bool _started, _stopped;
    static int _secondaryState;   // 0 = não agendado, 1 = agendado, 2 = concluído

    /// <summary>
    /// Serviços essenciais/que capturam eventos desde a abertura (tabela da Fase 6.1):
    /// Bateria, Áudio, Área de transferência, Mídia (assíncrono), Arquivos e Notificações (eventos),
    /// Água/Tarefas/Economia (baratos). Clima, Calendário, Agentes e Atualizações entram depois do
    /// primeiro quadro por <see cref="StartSecondary"/>, um por vez.
    /// </summary>
    public static void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        // Cada serviço entra isolado: um que lance ao iniciar não impede os outros de subir nem impede a ilha
        // de abrir (Fase 11.3). O erro vai para o log e o Diagnóstico pelo próprio Isolate.
        // Lambda, não método: o construtor preguiçoso do serviço (Svc.Foo) também precisa rodar dentro do Isolate.
        Isolate.Run("bateria", () => Battery.Start());
        Isolate.Run("áudio", () => Audio.Start());
        if (!Settings.Ephemeral)
        {
            Isolate.Run("arquivos", () => Files.Start());
            Isolate.Run("prateleira", () => Clipboard.Start());     // só histórico fixado: a captura de cópias é da janela (WM_CLIPBOARDUPDATE)
            Isolate.Run("notificações", () => WinNotifs.Start());   // precisa estar ouvindo para não perder notificações da abertura
        }
        Isolate.Run("água", () => Water.Start());
        Isolate.Run("tarefas", () => Tasks.Start());
        Isolate.Run("economia", Eco.Start);
        if (!MediaService.Suppressed) Isolate.Run("mídia", () => { _ = Media.StartAsync(); });
    }

    /// <summary>
    /// Passo seguinte da abertura: chamado no primeiro quadro renderizado (ContentRendered). Um único
    /// DispatcherTimer escalona os serviços pesados, um por vez, para não disputar a thread de UI.
    /// </summary>
    public static void StartSecondary()
    {
        if (_stopped || Volatile.Read(ref _secondaryState) != 0) return;
        var steps = BuildSecondary();
        if (steps.Count == 0) { Volatile.Write(ref _secondaryState, 2); return; }
        Volatile.Write(ref _secondaryState, 1);
        lock (Gate)
        {
            _secondary = new Queue<(string, Action, int)>(steps);
            if (_secondaryT == null)
            {
                _secondaryT = new DispatcherTimer(DispatcherPriority.Background);
                _secondaryT.Tick += OnSecondaryTick;
            }
            _secondaryT.Interval = TimeSpan.FromMilliseconds(Math.Max(1, steps[0].DelayMs));
            _secondaryT.Start();
        }
    }

    /// <summary>Para ferramentas que precisam dos serviços já ativos (ex.: --doctor): executa a fila na hora.</summary>
    public static void StartSecondaryNow()
    {
        if (Volatile.Read(ref _secondaryState) == 2) return;
        Volatile.Write(ref _secondaryState, 2);
        lock (Gate)
        {
            if (_secondaryT != null) { _secondaryT.Stop(); _secondaryT.Tick -= OnSecondaryTick; _secondaryT = null; }
            _secondary = null;
        }
        foreach (var (name, start, _) in BuildSecondary()) RunSecondary(name, start);
    }

    static List<(string Name, Action Start, int DelayMs)> BuildSecondary()
    {
        var list = new List<(string, Action, int)>();
        if (!Settings.Ephemeral)
        {
            // 120 ms depois do primeiro quadro: o frame já saiu e a thread não está no meio do morph.
            list.Add(("calendar", () => Calendar.Start(), 120));
            list.Add(("weather", () => Weather.Start(), 300));
            if (Settings.Current.IsOn("ai")) list.Add(("agents", () => Agents.Start(), 450));
            list.Add(("updates", () => Updates.Start(), 600));
            list.Add(("orb", () => Orb.Start(), 900));
        }
        // O vigia por último: quando ele fizer a primeira volta (1 min), quem ele reinicia já está iniciado.
        list.Add(("health", Health.Start, 0));
        return list;
    }

    static void OnSecondaryTick(object? sender, EventArgs e)
    {
        (string Name, Action Start, int DelayMs) next;
        lock (Gate)
        {
            if (_secondaryT != null) _secondaryT.Stop();
            if (_stopped || _secondary == null || _secondary.Count == 0)
            {
                FinishSecondary();
                return;
            }
            next = _secondary.Dequeue();
        }
        RunSecondary(next.Name, next.Start);
        lock (Gate)
        {
            if (_secondaryT == null) return;
            if (_stopped || _secondary == null || _secondary.Count == 0) { _secondaryT.Tick -= OnSecondaryTick; _secondaryT = null; _secondary = null; Volatile.Write(ref _secondaryState, 2); return; }
            var delay = _secondary.Peek().DelayMs;
            _secondaryT.Interval = TimeSpan.FromMilliseconds(Math.Max(1, delay));
            _secondaryT.Start();
        }
    }

    static void RunSecondary(string name, Action start) => Isolate.Run("início secundário (" + name + ")", start);

    static void FinishSecondary()
    {
        lock (Gate)
        {
            if (_secondaryT != null) { _secondaryT.Stop(); _secondaryT.Tick -= OnSecondaryTick; _secondaryT = null; }
            _secondary = null;
        }
        Volatile.Write(ref _secondaryState, 2);
    }

    public static void StopOnDispatcher()
    {
        if (_stopped) return;
        _stopped = true;
        lock (Gate)
        {
            if (_secondaryT != null) { _secondaryT.Stop(); _secondaryT.Tick -= OnSecondaryTick; _secondaryT = null; }
            _secondary = null;
        }
        Volatile.Write(ref _secondaryState, 2);
        // Só para quem foi de fato construído: acessar Svc.Foo aqui criaria o serviço (com I/O e áudio)
        // apenas para chamar Stop() na saída.
        foreach (var stop in new Action[] { Health.Stop, () => StopIfCreated(_winNotifs, () => WinNotifs.Stop()),
                     () => StopIfCreated(_tasks, () => Tasks.Stop()), () => StopIfCreated(_files, () => Files.Stop()),
                     () => StopIfCreated(_agents, () => Agents.Stop()), () => StopIfCreated(_spectrum, () => Spectrum.Stop()),
                     () => StopIfCreated(_ambience, () => Ambience.Shutdown()), () => StopIfCreated(_weather, () => Weather.Stop()),
                     () => StopIfCreated(_calendar, () => Calendar.Stop()), () => StopIfCreated(_focus, () => Focus.Stop()),
                     () => StopIfCreated(_water, () => Water.Stop()), () => StopIfCreated(_downloads, () => Downloads.Stop()),
                     () => StopIfCreated(_media, () => Media.Stop()), () => StopIfCreated(_lyrics, () => Lyrics.Stop()),
                     () => StopIfCreated(_updates, () => Updates.Stop()), () => StopIfCreated(_mixer, () => Mixer.Stop()),
                     () => StopIfCreated(_audio, () => Audio.Stop()), () => StopIfCreated(_battery, () => Battery.Stop()),
                     () => StopIfCreated(_stats, () => Stats.Dispose()),
                     Eco.Stop })
            try { stop(); } catch (Exception e) { Log.Write(e); }
    }

    static void StopIfCreated<T>(Lazy<T> lazy, Action stop) where T : class
    {
        if (lazy.IsValueCreated) stop();
    }

    /// <summary>
    /// Repouso profundo (Fase 7): solta caches pesados de serviços já construídos, sem criar nenhum novo.
    /// Hoje: prévias de imagens fixadas da área de transferência (recarregadas ao abrir a Prateleira).
    /// </summary>
    public static void ReleaseRestCaches()
    {
        try { if (_clipboard.IsValueCreated) Clipboard.ReleasePinnedImages(); }
        catch (Exception e) { Log.Write(e); }
    }

    public static Task StopAsync()
    {
        var tasks = new List<Task>(3);
        if (_camera.IsValueCreated) tasks.Add(Camera.ShutdownAsync());
        if (_orb.IsValueCreated) tasks.Add(Orb.ShutdownAsync());
        if (_brightness.IsValueCreated) tasks.Add(Brightness.StopAsync());
        return tasks.Count == 0 ? Task.CompletedTask : Task.WhenAll(tasks);
    }
}
