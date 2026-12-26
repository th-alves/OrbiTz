using System.Windows.Interop;

namespace TzOrbity;

public partial class App : Application
{
    Mutex? _mutex;
    Task _backup = Task.CompletedTask, _sealing = Task.CompletedTask;
    string? _toolData, _reportDir;
    System.Windows.Forms.NotifyIcon? _tray;
    System.Windows.Threading.DispatcherTimer? _bootTimer;   // 15 s de vida: zera o contador de quedas
    Microsoft.Win32.UserPreferenceChangedEventHandler? _userPreferenceChanged;
    Action? _settingsChanged;
    Action<string, int>? _diagnosticsRecurring;
    internal bool RestartForUpdate;   // o app está saindo para o Velopack aplicar a atualização
    bool _primary;                    // esta é a instância dona da ilha (só ela mexe na marca de abertura)
    bool _runningMark;                // esta sessão gravou running.state (aviso de fechamento inesperado)
    volatile bool _exiting;
    int _bench;                       // segundos de medição (--bench); 0 = execução normal
    (double w, double h)? _benchSize; // tamanho expandido usado só na medição (--size), nunca gravado
    readonly List<BenchRun> _runs = new();   // rodadas da medição atual (--bench)
    string? _benchOut;                // --out: cópia do relatório de medição num caminho escolhido
    bool _gate;                       // --gate: teto de p95/RAM/trabalho vira código de saída
    // Tetos do gate sem flags: os medidos em 06/12/2026 (docs/PERF.md) com margem para a variação da máquina.
    double _gateP95 = 50, _gateWork = 2, _gateRam = 230, _gateCpu = 3;
    bool _doctor;                     // --doctor: despeja o diagnóstico e encerra
    string? _benchStartup;
    internal bool DeleteDataOnExit;
    (bool expanded, double settleSec, double openP95, long openFrames) _benchCtx;   // preenchido quando a ilha assenta

    void MeasureStartup(IslandWindow win, double windowMs, double? servicesMs)
    {
        win.ContentRendered += FirstRender;
        void FirstRender(object? sender, EventArgs args)
        {
            win.ContentRendered -= FirstRender;
            var rendered = DateTime.UtcNow;
            using var process = Process.GetCurrentProcess();
            double totalMs = (rendered - process.StartTime.ToUniversalTime()).TotalMilliseconds;
            string services = servicesMs.HasValue ? $"Svc.Start {servicesMs:0.0} ms" : "sem serviços";
            _benchStartup = $"  Processo até ContentRendered {totalMs:0} ms · {services} · construção da janela {windowMs:0.0} ms";
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        Hardening.Apply();
        ScreenCapture.WatchMenus();
        var args = Cli.Switches(e.Args);
        // Ferramentas nunca aplicam uma atualização pendente da instalação real.
        if (args.Contains("--ui-only") && !args.Contains("--bench")) { Shutdown(2); return; }
        bool tool = args.Contains("--doctor") || args.Contains("--bench") || args.Contains("--smoke")
            || args.Contains("--soak") || args.Contains("--pages") || args.Contains("--paint") || args.Contains("--endurance")
            || args.Contains("--fault") || Shot.Parse(args) != null;
        // Sem --shot, os testes de voz abririam a ilha de verdade, com os dados do usuário.
        if (args.Contains("--voice") && !tool) { Shutdown(2); return; }
        // Instalado pela Store, a pasta é só de leitura e quem atualiza é ela.
        // Com --veloapp-… é o próprio Velopack avisando de uma troca, com prazo para responder: não há o que aplicar nem conferir.
        if (!tool && !Packaged.Is) Velopack.VelopackApp.Build().SetAutoApplyOnStartup(!e.Args.Any(a => a.StartsWith("--veloapp-")) && UpdateSeal.Clean(
            Path.Combine(AppContext.BaseDirectory, "..", "packages"), UpdateService.CurrentText, UpdateKeys.All, UpdateKeys.LastWithout)).Run();
        base.OnStartup(e);
        // --software: desenha sem placa de vídeo, como num PC fraco ou numa máquina virtual.
        if (tool && args.Contains("--software")) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        // --connect-claude|codex|cursor e --disconnect-...
        if (AgentHooks.All.FirstOrDefault(a => args.Contains("--connect-" + a.Id) || args.Contains("--disconnect-" + a.Id)) is { } agent)
        {
            bool on = args.Contains("--connect-" + agent.Id);
            var problem = agent.Set(on);
            Console.WriteLine(problem ?? (on ? $"{agent.Name} conectado: {AgentHooks.Executable()}" : $"{agent.Name} desconectado."));
            Shutdown(problem == null ? 0 : 1);
            return;
        }
        if (tool)
        {
            _reportDir = Settings.DataDir;
            _toolData = Path.Combine(Path.GetTempPath(), "tzorbity-tool-" + Guid.NewGuid().ToString("N"));
            Settings.LoadToolSession(_toolData, args.Contains("--defaults"));
        }

        // Isolamento de falhas (dev, offscreen): injeta exceção no construtor de uma página e prova que a ilha e as
        // outras páginas continuam de pé, com aviso único e erro no Diagnóstico (Fase 11.3).
        if (args.Contains("--fault")) { RunFault(); return; }

        // Harness de verificação visual (dev): não passa pelo mutex/bandeja/serviços.
        if (Shot.Parse(args) is Shot.Args shot) { RunShot(shot, args); return; }

        // Harness de tempo das páginas (dev): mede construtor, Shown, Hidden e marcha de layout por página.
        if (args.Contains("--pages")) { RunPages(); return; }
        if (args.Contains("--paint")) { RunPaint(); return; }

        // "O app abre": instancia a ilha nos dois estados e falha em qualquer exceção. É o caso que faltava no CI —
        // a última release quebrou exatamente ao construir a janela, e a matriz de DPI só reprovava PNG branco.
        if (args.Contains("--smoke")) { RunSmoke(); return; }

        // Estabilidade (dev, offscreen): repete a volta completa pela ilha e reprova crescimento de handles, heap ou erro.
        if (args.Contains("--soak")) { RunSoak(args); return; }

        // Corrida longa (dev, offscreen): horas de execução e procura de animação/consumidor em repouso (Fase 11.1).
        if (args.Contains("--endurance")) { RunEndurance(args); return; }

        // Diagnóstico completo (dev): roda o app de verdade, imprime tudo e encerra.
        if (args.Contains("--doctor")) _doctor = true;

        // Medição de custo (dev): roda o app de verdade por N segundos e imprime CPU/RAM/p95.
        int bi = Array.IndexOf(args, "--bench");
        if (bi >= 0 && bi + 1 < args.Length && int.TryParse(args[bi + 1], out var secs)) _bench = Math.Clamp(secs, 1, 600);
        if (bi >= 0 && _bench == 0) { Shutdown(2); return; }

        // Perfil isolado da UI, sem iniciar serviços, bandeja ou captura de tela.
        if (_bench > 0 && args.Contains("--ui-only"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ApplyBenchSize(args);
            var uiClock = Stopwatch.StartNew();
            var view = new IslandWindow { RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000, Top = -20000 };
            MeasureStartup(view, uiClock.Elapsed.TotalMilliseconds, null);
            view.Show();
            StartBench(args.Contains("--expanded"), args);
            return;
        }

        var cli = Cli.Parse(e.Args);

        if (_bench == 0 && !_doctor)
        {
            // Parte do id da instalação, que não muda: uma versão anterior e esta não podem rodar juntas sobre os mesmos dados.
            _mutex = new Mutex(true, Rebrand.InstallId + ".SingleInstance", out bool first);
            if (!first)
            {
                if (cli != null) Ipc.Send(cli);   // repassa --notify/--agent para a instância principal
                Shutdown();
                return;
            }
            if (cli is { Type: "agent" }) { Shutdown(); return; }   // hooks não devem iniciar o app sozinhos
            // Um script pode abrir o app de qualquer pasta: sem isto ela ficaria presa, e um programa plantado nela seria achado antes do verdadeiro.
            Environment.CurrentDirectory = Environment.SystemDirectory;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, ex) => { Log.Write(ex.Exception); ex.Handled = true; };
        // Tarefas sem await cujo erro só apareceria no GC também entram no log e no Diagnóstico.
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Write(ex.Exception); ex.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            Log.Write(ex.ExceptionObject);
            // O processo está morrendo: deixa a causa para o aviso da abertura seguinte.
            if (ex.IsTerminating && _runningMark && BootGuard.Signature(ex.ExceptionObject) is { Length: > 0 } why)
                BootGuard.NoteFail(Settings.DataDir, why);
        };

        // Proteção de abertura: conta a tentativa antes de ler os ajustes. Duas mortes seguidas abrem em modo
        // seguro, para um valor ruim não trancar o app fora das Configurações para sempre.
        int restored = 0;
        if (_bench == 0 && !_doctor)
        {
            // Antes de qualquer leitura ou gravação: traz os dados do nome antigo. Se falhar, segue na pasta antiga.
            if (Rebrand.ShouldMigrate() && Rebrand.Migrate(Rebrand.OldDir, Rebrand.NewDir))
                Settings.DataDir = Rebrand.NewDir;
            try { restored = Backup.ApplyPending(Settings.DataDir); }
            catch (Exception error)
            {
                Log.Write(error);
                MessageBox.Show("Restauração interrompida. Feche programas usando os arquivos e tente novamente.\n" + error.Message, "TzOrbity");
                Shutdown(1);
                return;
            }
        }
        _primary = true;
        // Ferramentas de medição (--doctor, --bench) não participam do aviso de fechamento inesperado.
        _runningMark = _bench == 0 && !_doctor;
        bool crashedLast = _runningMark && BootGuard.WasRunning(Settings.DataDir);
        string? crashReason = crashedLast ? BootGuard.LastReason(Settings.DataDir) : null;
        if (_runningMark) BootGuard.MarkRunning(Settings.DataDir);
        int bootFails = _runningMark ? BootGuard.RegisterAttempt(Settings.DataDir, UpdateService.CurrentText) : 0;
        bool safeMode = args.Contains("--safe-mode") || bootFails >= BootGuard.Limit;
        if (safeMode) Log.Write($"abertura em modo seguro ({bootFails} tentativas seguidas sem fechar)");
        // Ferramentas não gravam ajustes: --no-media/--size/--look valem só nesta execução.
        if (!Settings.Ephemeral) Settings.Load(safeMode);
        // Instancia os stores antes de permitir edições ou iniciar serviços.
        _ = Svc.Tasks;
        if (!Settings.Ephemeral) AtomicFile.CheckSealed(Settings.DataDir);
        if (!Settings.Ephemeral && AtomicFile.HasUnreadableFiles)
        {
            // Sem esta saída, uma senha do Windows redefinida à força trancava a pessoa fora do app para sempre.
            bool? without = AtomicFile.OnlyLocked ? AskWithoutLocked(AtomicFile.LockedFiles) : null;
            if (without != true || !AtomicFile.SetAsideLocked())
            {
                Settings.Ephemeral = true;
                _primary = false;
                BootGuard.Healthy(Settings.DataDir);
                BootGuard.CleanExit(Settings.DataDir);
                if (without != false)
                    MessageBox.Show("Não foi possível ler os dados locais. Feche outros programas que estejam usando os arquivos e abra novamente.", "TzOrbity");
                Shutdown(1);
                return;
            }
        }
        // O que uma versão anterior deixou legível é cifrado agora, sem atrasar a abertura.
        if (_runningMark && !Settings.Ephemeral)
        {
            var dirs = Settings.SealDirs(Settings.DataDir, Rebrand.AllDirs,
                Rebrand.OldInstallActive(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
            _sealing = Task.Run(() =>
            {
                // A mesma barreira dos stores, do backup e do "Excluir dados".
                lock (Settings.WriteGate)
                    if (!Settings.Ephemeral) AtRest.SealAll(dirs);
                foreach (string dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
                    try
                    {
                        if (Settings.Ephemeral) return;
                        Backup.SealLeftovers(dir);
                        // Os da pasta atual ficam com o backup automático, que grava nela.
                        if (!dir.Equals(Settings.DataDir, StringComparison.OrdinalIgnoreCase)) Backup.SealOldBackups(Path.Combine(dir, "backups"));
                    }
                    catch (Exception error) { Log.Write(error); }
            });
        }
        // "Reduzir movimento" do Windows: lido na abertura e de novo quando a preferência muda.
        // --animate (harness): mede e fotografa com animações mesmo que o Windows esteja com elas desligadas.
        bool animate = Environment.GetCommandLineArgs().Contains("--animate");
        void ReadMotion() { if (animate) SystemMotion.Reduced = false; else SystemMotion.RefreshFromWindows(); }
        ReadMotion();
        _userPreferenceChanged = (_, _) => ReadMotion();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += _userPreferenceChanged;
        ApplyBenchSize(e.Args);
        _settingsChanged = OnSettings;
        Settings.Changed += _settingsChanged;
        var startup = _bench > 0 ? Stopwatch.StartNew() : null;
        Svc.Start();
        double servicesMs = startup?.Elapsed.TotalMilliseconds ?? 0;
        var win = new IslandWindow();
        if (startup != null) MeasureStartup(win, startup.Elapsed.TotalMilliseconds - servicesMs, servicesMs);
        // Fase 6.1: Clima, Calendário, Agentes, Atualizações e o vigia entram só depois do primeiro quadro
        // renderizado, um por vez (Svc.StartSecondary). Antes eles subiam junto com a janela.
        void StartSecondaryOnce(object? sender, EventArgs args)
        {
            win.ContentRendered -= StartSecondaryOnce;
            if (_exiting) return;
            Svc.StartSecondary();
        }
        win.ContentRendered += StartSecondaryOnce;
        win.Show();
        win.WatchNews();
        win.WatchWelcome();
        // Auto-diagnóstico de "a ilha não aparece": um ajuste salvo que impede o desenho (tamanho zero, opacidade
        // zero, posição fora de todos os monitores) é corrigido na abertura, antes de virar um chamado de suporte.
        // Roda depois do primeiro layout: antes dele o retângulo e as molas ainda não refletem o que será desenhado,
        // e um veredito precoce poderia "consertar" uma ilha que estava a caminho da posição certa.
        // Escondida por tela cheia de propósito não entra: isso é estado do momento, não defeito.
        Dispatcher.InvokeAsync(() =>
        {
            var ilha = win.Health();
            Log.Write("abertura: " + win.Describe() + " · " + ilha.Text);
            if (ilha.Visible || !ilha.Fixable) return;
            if (win.Fix(ilha))
                Hub.Notify("TzOrbity", "A ilha estava escondida", $"Ela estava {ilha.Text} — já corrigi.",
                    important: true, bypassDnd: true);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (_runningMark) Ipc.StartServer(m => Dispatcher.InvokeAsync(() => Hub.HandleIpc(m)));
        if (!Settings.Ephemeral) SetupTray();
        // Erro repetido deixa de degradar em silêncio: avisa na ilha e aponta o caminho do relatório.
        // No máximo 3 avisos por sessão — uma tempestade de erros não pode virar uma tempestade de banners.
        int errorAlerts = 0;
        _diagnosticsRecurring = (sig, n) =>
        {
            if (_exiting || Dispatcher.HasShutdownStarted) return;
            // Um erro de gravação pode chegar de um worker que ainda segura WriteGate.
            Dispatcher.InvokeAsync(() =>
            {
                if (_exiting || errorAlerts >= 3) return;
                errorAlerts++;
                Hub.Notify("TzOrbity", "Algo está falhando em segundo plano",
                    $"{n}× {sig}. Configurações → Diagnóstico → Copiar relatório.", important: true, bypassDnd: true);
            });
        };
        Diagnostics.Recurring += _diagnosticsRecurring;
        if (safeMode)
            Hub.Notify("TzOrbity", "Aberto em modo seguro",
                "O app fechou sozinho duas vezes seguidas. Abri com ajustes padrão; os anteriores estão em settings.bad.json.",
                true, bypassDnd: true);
        else if (BootGuard.CrashNotice(crashedLast, crashReason) is { } crash)
            Hub.Notify("TzOrbity", crash.Title, crash.Text, important: true, bypassDnd: true);
        // Depois de 15 s de vida a abertura conta como boa: o marcador deixa de acusar esta sessão.
        _bootTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _bootTimer.Tick += (_, _) => { _bootTimer?.Stop(); BootGuard.Healthy(Settings.DataDir); };
        if (_runningMark) _bootTimer.Start();
        if (_runningMark && Packaged.Is) Autostart.Set(Settings.Current.StartWithWindows);
        else if (_runningMark) Autostart.MigrateValue();
        if (_runningMark && !Packaged.Is && Settings.Current.StartWithWindows != Autostart.IsOn()) Autostart.Set(Settings.Current.StartWithWindows);
        if (cli != null && !Settings.Ephemeral) Hub.HandleIpc(cli);
        // Proteção contra esquecimento: um zip por dia, sem bloquear a abertura.
        if (AtomicFile.RecoveredFiles is { Count: > 0 } recovered)
            Hub.Notify("TzOrbity", "Dados recuperados de uma cópia", $"{FriendlyNames(recovered)}: o arquivo não abriu e voltou a cópia anterior. Confira o que mudou por último.", important: true);
        if (restored > 0) Hub.Notify("TzOrbity", "Restauração concluída", $"{restored} arquivos restaurados.");
        if (restored < 0) Hub.Notify("TzOrbity", "Restauração cancelada", "Os dados anteriores foram mantidos. Confira o backup e tente novamente.", important: true);
        // Também com ele desligado: os antigos continuam no disco e precisam ser cifrados.
        if (_runningMark)
        {
            try
            {
                Settings.FlushAll();
                ClipboardService.WaitForImages();
                _backup = Task.Run(() => Backup.AutoBackupIfDue());
            }
            catch (Exception error) { Log.Write(error); }
        }
        if (_doctor) { Svc.StartSecondaryNow(); StartDoctor(); }
        else if (_bench > 0) StartBench(e.Args.Contains("--expanded"), e.Args);
    }

    static string FriendlyNames(IReadOnlyList<string> files) =>
        string.Join(", ", files.Select(file => Path.GetFileName(file).ToLowerInvariant() switch
        {
            "notes.json" => "Notas", "tasks.json" => "Tarefas", "events.json" => "Agenda", ContactsStore.FileName => "Contatos",
            "tray.json" => "Bandeja", "water.json" => "Água", "focus-history.json" => "Foco", "clipboard.json" => "Itens fixados", var other => other
        }).Order());

    static bool AskWithoutLocked(IReadOnlyList<string> files)
    {
        string names = FriendlyNames(files);
        return MessageBox.Show($"Não consegui abrir: {names}.\n\n"
            + "Esses dados foram cifrados por outra conta do Windows, ou a senha do Windows foi redefinida (ou os arquivos estragaram).\n\n"
            + "Abrir o TzOrbity sem eles? Nada é apagado: os arquivos ficam guardados na pasta de dados, com \".locked\" no nome. "
            + "Depois você pode importar um backup com senha ou portátil.\n\n"
            + "Sim: abrir sem eles. Não: fechar e deixar como está.",
            "TzOrbity", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    /// <summary>
    /// Modo de medição: o app sobe completo (serviços, ilha, tique) e depois de N segundos imprime
    /// CPU médio, RAM privada, pico, alocação por segundo, handles GDI/USER e p95 de quadro em stdout e em
    /// bench.txt: três rodadas por medição, com a mediana na linha principal. É a régua de
    /// qualquer decisão de desempenho — sem depender de alguém olhar a tela.
    /// </summary>
    void StartBench(bool expanded, string[] args)
    {
        Perf.AttachConsole();
        // Gate: sem teto explícito, usa a guarda de regressão documentada em docs/PERF.md. p95/RAM/trabalho acima
        // do teto fazem o processo sair com código 1 — é o que transforma o --bench de relatório em portão de CI.
        _gate = args.Contains("--gate");
        if (_gate)
        {
            double Num(string flag, double fallback)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
            }
            _gateP95 = Num("--max-p95", _gateP95);
            _gateWork = Num("--max-work", _gateWork);
            _gateRam = Num("--max-ram", expanded ? 260 : 230);
            _gateCpu = Num("--max-cpu", _gateCpu);
        }
        int oi = Array.IndexOf(args, "--out");
        if (oi >= 0 && oi + 1 < args.Length) _benchOut = args[oi + 1];
        // --live-pomo: com o Pomodoro andando, mede a página Foco (mar de fundo) ou, recolhida, a borda do tempo.
        // --live-watch: a volta de um minuto do Cronômetro é o caso em que a borda anda depressa e pede quadros.
        bool live = args.Contains("--live-pomo"), watch = args.Contains("--live-watch");
        if (live || watch)
        {
            Settings.Ephemeral = true;      // a medição não pode gravar nada no perfil do usuário
            Settings.Current.Modules["focus"] = true;
            if (watch) Svc.Focus.WatchToggle();
            else { Svc.Focus.Pomo.Skip(TimeSpan.FromMinutes(8)); Svc.Focus.PomoToggle(); }
        }
        // --listen: "Escutar sempre" ligado. O reconhecimento mora em outro processo do Windows, contado à parte.
        if (args.Contains("--listen"))
        {
            Settings.Ephemeral = true;
            (Settings.Current.Modules["orb"], Settings.Current.OrbAlways) = (true, true);
            // --listen trocas: uma troca inteira a cada 5 s, para ver em um minuto se a memória acumula.
            if (args.Contains("trocas")) MicStall.Old = 5000;
            Svc.Orb.Start();
            _benchListen = true;
        }
        if (live && expanded) IslandWindow.Instance?.OpenFocus(1);
        else if (expanded) IslandWindow.Instance?.OpenPage("home");
        // A abertura é descartada: o morph da forma (~620 ms) e a cascata dos cartões entregam ~100 quadros
        // de 30+ ms que mediriam o custo de abrir, não o de ficar aberto. As estatísticas de quadro e a base
        // de CPU só passam a contar depois disso: piso de 1,5 s e, na expandida, espera o laço parar (assentar
        // é exatamente o motor deixar de pedir quadros) — com teto para animação desligada ou sempre animando.
        var clock = Stopwatch.StartNew();
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        settle.Tick += (_, _) =>
        {
            // Espera o laço parar (assentar é exatamente o motor deixar de pedir quadros), com piso de 1,5 s:
            // em uma das medições a cascata ainda estava viva nesse momento. O recolhido não anima em repouso,
            // então os dois estados assentam.
            double elapsed = clock.Elapsed.TotalSeconds;
            if (elapsed < (MotionHost.Running ? BenchSettleMax : BenchSettle)) return;
            if (_benchListen && !Svc.Orb.Listening && elapsed < 40) return;
            settle.Stop();
            // A abertura não se perde: vira número próprio (custo de animar) em vez de contaminar o repouso.
            _benchCtx = (expanded, elapsed, expanded ? MotionStats.Percentile(0.95) : 0, expanded ? MotionStats.Frames : 0);
            ArmRound();
        };
        settle.Start();
    }

    /// <summary>
    /// Uma rodada: zera as estatísticas, reinicia as bases de CPU e de alocação e conta <c>_bench</c> segundos.
    /// Depois repete até fechar <see cref="BenchRounds"/>: uma leitura isolada varia ~10 ms entre execuções, então
    /// o que compara versões é a mediana — as linhas individuais ficam abaixo dela para a variação não desaparecer.
    /// </summary>
    void ArmRound()
    {
        MotionStats.Reset();
        Perf.Prime();
        double speech = SpeechCpu();
        var span = Stopwatch.StartNew();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_bench) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            Perf.Sample();
            _runs.Add(new BenchRun(Perf.CpuPercent, Perf.RamMb, Perf.PeakRamMb, Perf.AllocMbPerSec,
                Perf.GdiHandles, Perf.UserHandles, MotionStats.Percentile(0.5), Perf.P95,
                MotionStats.Frames, MotionStats.LongFrames, MotionStats.WorkPercentile(0.95),
                MotionHost.SinksCount, MotionHost.Active, AudioState()));
            if (_benchListen)
            {
                _speech.Add((SpeechCpu() - speech) / span.Elapsed.TotalMilliseconds * 100);
                using var me = Process.GetCurrentProcess();
                _heap.Add($"{GC.GetTotalMemory(false) / 1048576.0:0.0}/{me.PrivateMemorySize64 / 1048576.0:0}/{me.Threads.Count}");
            }
            if (_runs.Count < BenchRounds) { ArmRound(); return; }
            PrintBench();
            Shutdown();
        };
        t.Start();
    }

    /// <summary>
    /// Mediana das rodadas na linha principal, com as três leituras abaixo. p95 e trabalho só entram na mediana
    /// das rodadas que tiveram amostra: incluir um "0 quadros" (repouso saudável) inventaria um p95 ótimo que
    /// não existe.
    /// </summary>
    void PrintBench()
    {
        var (expanded, settleSec, openP95, openFrames) = _benchCtx;
        string state = expanded ? (_benchSize is { } b ? $"expandido {b.w:0}x{b.h:0}" : "expandido") : "recolhido";
        if (IslandWindow.Instance?.RenderOnly == true) state += " (UI isolada, sem serviços ou captura)";
        var sampled = _runs.Where(r => r.Frames > 0).ToList();
        // Mediana por campo, sem repetir o seletor em cada número da linha.
        double MedOf(Func<BenchRun, double> pick) => Med(_runs.Select(pick));
        double MedSampled(Func<BenchRun, double> pick) => Med(sampled.Select(pick));
        var audios = _runs.Select(r => r.Audio).Distinct().ToList();
        string audio = audios.Count == 1 ? audios[0] : "variou: " + string.Join(" / ", audios);
        // Sem quadro o p95 é 0 por falta de amostra, não por desempenho: dizer "n/d" evita ler
        // "p95 0,0" como ótimo e evita usar como gate um número que não existe.
        string dwell = sampled.Count == 0
            ? "nenhum quadro (p95 n/d)"
            : $"p50 {MedSampled(r => r.P50):0.0} · p95 {MedSampled(r => r.P95):0.0} ms · {MedOf(r => r.Frames):0} quadros ({MedOf(r => r.Longs):0} longos)";
        // Trabalho por quadro ao lado do intervalo: o intervalo depende do monitor e do vsync; o trabalho
        // é o que uma mudança de código muda. Sem ele, "p95 12 ms" não distingue app pesado de tela de 144 Hz.
        string line = $"bench {_bench}s ({state} · {_runs.Count} rodadas · após {settleSec:0.#} s) · CPU {MedOf(r => r.Cpu):0.0}% · RAM {MedOf(r => r.Ram):0} MB · pico {MedOf(r => r.Peak):0} MB · aloca {MedOf(r => r.Alloc):0.00} MB/s · handles {MedOf(r => r.Gdi):0} GDI / {MedOf(r => r.User):0} USER · áudio: {audio} · repouso: {dwell}";
        if (sampled.Count > 0)
            line += $" · trabalho p95 {MedSampled(r => r.Work):0.00} ms · {_runs[^1].Sinks} consumidor(es): {_runs[^1].Active}";
        if (openFrames > 0) line += $" · abertura: p95 {openP95:0.0} ms em {openFrames} quadros";
        // 250 ms é o teto do clamp de dt no MotionHost: um p95 nesse valor não é lentidão do app, é o vsync parando
        // (tela dormindo, janela ocluída). No recolhido, zero quadro também acusa que nada foi apresentado no
        // intervalo. Nos dois casos a medição não vale — e é melhor dizer isso do que entregar um número que parece ótimo.
        // No recolhido, zero quadro só acusa defeito se havia alguém pedindo quadro: sem consumidor o repouso é o
        // laço desligado (Etapa 36), não o vsync parado.
        bool invalid = openP95 >= 250 || _runs.Any(r => r.P95 >= 250 || (!expanded && r.Frames == 0 && r.Sinks > 0));
        if (invalid)
            line += " · AVISO: vsync interrompido (tela dormindo/ocluída) — medição inválida, repita com a tela ligada";
        if (_gate)
        {
            var bad = new List<string>();
            if (invalid) bad.Add("medição inválida");
            double cpu = MedOf(r => r.Cpu), ram = MedOf(r => r.Ram);
            if (cpu > _gateCpu) bad.Add($"CPU {cpu:0.0}% > {_gateCpu:0.0}%");
            if (ram > _gateRam) bad.Add($"RAM {ram:0} MB > {_gateRam:0} MB");
            // p95 e trabalho só valem quando houve quadro: "0 quadros" é repouso saudável, não p95 ótimo.
            if (sampled.Count > 0)
            {
                double p95 = MedSampled(r => r.P95), work = MedSampled(r => r.Work);
                if (p95 > _gateP95) bad.Add($"p95 {p95:0.0} ms > {_gateP95:0.0} ms");
                if (work > _gateWork) bad.Add($"trabalho p95 {work:0.00} ms > {_gateWork:0.00} ms");
            }
            line += bad.Count == 0 ? " · GATE ok" : " · GATE FALHOU: " + string.Join("; ", bad);
            Environment.ExitCode = bad.Count == 0 ? 0 : 1;
        }
        var lines = new List<string> { line };
        for (int i = 0; i < _runs.Count; i++)
        {
            var r = _runs[i];
            string frames = r.Frames == 0 ? "p95 n/d · 0 quadros" : $"p95 {r.P95:0.0} ms · {r.Frames} quadros ({(r.Longs == 1 ? "1 longo" : $"{r.Longs} longos")})";
            lines.Add($"  r{i + 1} · CPU {r.Cpu:0.0}% · RAM {r.Ram:0} MB · pico {r.Peak:0} MB · aloca {r.Alloc:0.00} MB/s · {r.Gdi} GDI / {r.User} USER · {frames}");
        }
        if (_benchStartup != null) lines.Add(_benchStartup);
        if (_benchListen) lines.Add($"  Escuta {(Svc.Orb.Listening ? "ligada" : "NÃO ligou")} · fala do Windows {Med(_speech):0.0}% de um núcleo · app {MedOf(r => r.Cpu) * Environment.ProcessorCount:0.0}% de um núcleo · {Svc.Orb.Renewals} trocas · .NET/privada (MB)/threads por rodada: {string.Join("  ", _heap)}");
        try { foreach (var l in lines) Console.WriteLine(l); } catch { }
        string text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        try { WriteToolReport("bench.txt", text); } catch (Exception ex) { Log.Write(ex); }
        if (_benchOut is { Length: > 0 } output)
            try { File.WriteAllText(output, text); } catch (Exception ex) { Log.Write(ex); }
    }

    bool _benchListen;
    readonly List<double> _speech = new();
    readonly List<string> _heap = new();
    /// <summary>Processador já gasto pelo reconhecimento de voz do Windows, em ms.</summary>
    static double SpeechCpu()
    {
        double sum = 0;
        foreach (var p in Process.GetProcessesByName("SpeechRuntime")) using (p) try { sum += p.TotalProcessorTime.TotalMilliseconds; } catch (Exception) { }
        return sum;
    }

    /// <summary>Mediana; com número par de amostras, a média das duas centrais.</summary>
    static double Med(IEnumerable<double> values)
    {
        var a = values.OrderBy(v => v).ToArray();
        if (a.Length == 0) return 0;
        return a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
    }

    /// <summary>Quem está pedindo o espectro agora: é o que separa "recolhido ocioso" de "recolhido com som saindo".</summary>
    static string AudioState()
    {
        int n = Svc.Spectrum.Consumers;
        if (n == 0) return "espectro desligado";
        return Svc.Spectrum.Live ? $"espectro ligado ({n})" : $"espectro pedido ({n}), captura parada";
    }

    sealed record BenchRun(double Cpu, double Ram, double Peak, double Alloc, int Gdi, int User,
                           double P50, double P95, long Frames, long Longs, double Work, int Sinks, string Active, string Audio);

    /// <summary>Piso da espera antes de medir: cobre a animação de abrir em qualquer tamanho.</summary>
    const double BenchSettle = 1.5;
    /// <summary>Teto da espera: animação desligada, presa ou algo animando sem parar não podem travar a medição.</summary>
    const double BenchSettleMax = 3.0;
    /// <summary>Rodadas por medição: a mediana é o que compara versões; uma leitura isolada varia ~10 ms.</summary>
    const int BenchRounds = 3;

    /// <summary>Tema pedido na linha de comando (<c>--look liquid|dark|solid</c>); nada é gravado nos ajustes.</summary>
    static IslandLook? LookOf(string[] args)
    {
        int i = Array.IndexOf(args, "--look");
        if (i < 0 || i + 1 >= args.Length) return null;
        return args[i + 1].ToLowerInvariant() switch
        {
            "liquid" => IslandLook.LiquidGlass,
            "dark" => IslandLook.DarkGlass,
            _ => IslandLook.SolidBlack
        };
    }

    /// <summary>
    /// Tamanho da medição: `--bench 10 --expanded --size max` (900×520), `--size min` (460×240) ou `--size 820x400`.
    /// Mexe só na cópia em memória dos ajustes — uma medição não pode sobrescrever o layout do usuário. Como roda
    /// depois do Settings.Load() e antes de a ilha ser criada, a janela já nasce nesse tamanho.
    /// </summary>
    void ApplyBenchSize(string[] args)
    {
        if (_bench == 0) return;
        // O tema também entra na medição: com o salvo (preto sólido) a captura do vidro — o trabalho caro da
        // abertura — nunca roda, e o --bench não mede o que se quer comparar.
        if (LookOf(args) is { } look) Settings.Current.Look = look;
        // --no-media: o repouso recolhido sem SMTC (o canal tocando de propósito conta quadros e não é "ocioso").
        // Desliga o serviço só neste processo, sem mexer no módulo nem no settings.json.
        if (args.Contains("--no-media")) MediaService.Suppressed = true;
        int i = Array.IndexOf(args, "--size");
        if (i < 0 || i + 1 >= args.Length) return;
        string v = args[i + 1].Trim().ToLowerInvariant();
        (double w, double h) size = v switch
        {
            "max" => (Placement.ManualMaxWidth, Placement.ManualMaxHeight),
            "min" => (Placement.ManualMinWidth, Placement.ManualMinHeight),
            _ => ParseSize(v)
        };
        if (size.w <= 0 || size.h <= 0) return;
        // Os mesmos limites dos campos do modo livre; o Settings.Load() que aplica o piso de 86% já rodou.
        _benchSize = (Math.Clamp(size.w, Placement.ManualMinWidth, Placement.ManualMaxWidth),
                      Math.Clamp(size.h, Placement.ManualMinHeight, Placement.ManualMaxHeight));
        Settings.Current.ExpandedWidth = _benchSize.Value.w;
        Settings.Current.ExpandedHeight = _benchSize.Value.h;

        static (double, double) ParseSize(string s)
        {
            int x = s.IndexOf('x');
            if (x <= 0) return (0, 0);
            return double.TryParse(s[..x], out var w) && double.TryParse(s[(x + 1)..], out var h) ? (w, h) : (0, 0);
        }
    }

    /// <summary>Renderiza a ilha em PNG no estado pedido e encerra (ver Tools/Shot.cs).</summary>
    void RunShot(Shot.Args shot, string[] args)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // O diretório e a cópia dos ajustes já foram preparados na abertura.
        int si = Array.IndexOf(args, "--style");
        if (si >= 0 && si + 1 < args.Length)
            Settings.Current.Style = args[si + 1].Equals("floating", StringComparison.OrdinalIgnoreCase) ? IslandStyle.Floating : IslandStyle.Classic;
        // --anim elastic --motion expressive --collapse smooth: estilo, intensidade e recolhimento desta corrida.
        T? Pick<T>(string flag) where T : struct, Enum
        {
            int at = Array.IndexOf(args, flag);
            return at >= 0 && at + 1 < args.Length && Enum.TryParse<T>(args[at + 1], true, out var v) ? v : null;
        }
        if (Pick<IslandAnim>("--anim") is { } style) Settings.Current.IslandAnim = style;
        if (Pick<MotionIntensity>("--motion") is { } force) Settings.Current.MotionIntensity = force;
        if (Pick<CollapseMode>("--collapse") is { } speed) Settings.Current.CollapseSpeed = speed;
        // --look: dá para fotografar cada tema sem depender do que está salvo (nada é gravado no settings.json).
        if (LookOf(args) is { } look) Settings.Current.Look = look;
        // --welcome [N]: fotografa a primeira execução, no passo N, sem mexer na resposta do usuário.
        int hi = Array.IndexOf(args, "--welcome");
        if (hi >= 0)
        {
            Settings.Current.OnlineAsked = false;
            Settings.ShowOnline = true;
            if (hi + 1 < args.Length && int.TryParse(args[hi + 1], out int step)) Welcome.First = step - 1;
        }
        // --all-modules: fotografa com todos os módulos ligados (não grava nada no settings.json).
        if (args.Contains("--all-modules"))
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
        // --nav 4: fotografa a barra de seções com poucos módulos (desliga os demais só nesta cópia em memória,
        // como o --look e o --size: nada é gravado no settings.json).
        int ni = Array.IndexOf(args, "--nav");
        if (ni >= 0 && ni + 1 < args.Length && int.TryParse(args[ni + 1], out var keepNav))
        {
            var keep = Modules.Order().Where(id => Settings.Current.IsOn(id)).Take(Math.Max(0, keepNav)).ToHashSet();
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = keep.Contains(m.Id);
        }

        // --manual: largura e altura livres, como nos Ajustes; sem ele o Início ignora o --size e fica em 800.
        if (Settings.Ephemeral && args.Contains("--manual")) Settings.Current.ManualSize = true;
        // --size 940x444: fotografa a ilha num tamanho escolhido (não grava nada no settings.json).
        int zi = Array.IndexOf(args, "--size");
        if (zi >= 0 && zi + 1 < args.Length)
        {
            var wh = args[zi + 1].Split('x');
            if (wh.Length == 2
                && double.TryParse(wh[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var sw)
                && double.TryParse(wh[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var sh))
            { Settings.Current.ExpandedWidth = sw; Settings.Current.ExpandedHeight = sh; }
        }

        // --pill 90x20: o mesmo para a recolhida.
        int pi = Array.IndexOf(args, "--pill");
        if (pi >= 0 && pi + 1 < args.Length)
        {
            var wh = args[pi + 1].Split('x');
            if (wh.Length == 2
                && double.TryParse(wh[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var pw)
                && double.TryParse(wh[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ph))
            { Settings.Current.CollapsedWidth = pw; Settings.Current.CollapsedHeight = ph; }
        }

        // --cycle pasta: abre e recolhe a ilha de verdade N vezes, captura a TELA em cada estado e mede o resto
        // preto que sobra fora da silhueta (a região do HWND não repinta sozinha).
        int cyc = Array.IndexOf(args, "--cycle");
        // --burst: também captura o meio do morph, quadro a quadro (a faixa preta era só transitória).
        if (cyc >= 0 && cyc + 1 < args.Length)
        {
            if (args.Contains("--offscreen")) RunOffscreenCycle(args[cyc + 1], args.Contains("--cover"), shot.Page);
            else RunCycle(args[cyc + 1], args.Contains("--burst"));
            return;
        }

        // --glass-live: minimizar a janela de trás não pode deixá-la no vidro (ver App.LiveChecks.cs).
        if (args.Contains("--glass-prop")) { RunGlassProp(); return; }
        if (args.Contains("--glass-live")) { RunGlassLive(shot.Dir); return; }
        // --hop: trocar Clássico <-> Flutuante com a ilha parada, quadro a quadro (--open: com ela aberta).
        int oi = Array.IndexOf(args, "--opacity"), blurAt = Array.IndexOf(args, "--blur");
        if (oi >= 0 && oi + 1 < args.Length && double.TryParse(args[oi + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var op)) Settings.Current.Opacity = op / 100;
        if (blurAt >= 0 && blurAt + 1 < args.Length && double.TryParse(args[blurAt + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var bl)) Settings.Current.BlurAmount = bl;
        if (args.Contains("--hop")) { RunHop(shot.Dir, args.Contains("--open")); return; }

        // --home-edit: atalho de edição do Início e a engrenagem do topo, com o teclado da janela.
        if (args.Contains("--escape")) { RunEscape(); return; }
        if (args.Contains("--home-edit")) { RunHomeEdit(shot.Dir); return; }
        // --camera: o que a webcam deixa trocar, sem iniciar o vídeo (nenhum quadro é lido).
        if (args.Contains("--camera")) { RunCamera(); return; }
        // --tray: painel de widgets mudando de altura com o filtro, na tela, sem tocar no mouse, no teclado ou no foco.
        if (args.Contains("--orb-page")) { RunOrbPage(shot.Dir); return; }
        if (args.Contains("--tray")) { RunTray(shot.Dir); return; }
        // --voice: carga do reconhecimento de voz sem segurar a ilha, e leitura das telas. Não abre o microfone.
        // Nenhum desses modos envia mensagem: só "whatsapp" com "enviar" no fim e "whatsapp-ilha", que não existem no app distribuído.
#if DEBUG
        const bool sends = true;
#else
        const bool sends = false;
#endif
        if (args.Contains("--voice")) WhatsApp.Search = (_, _, _, _, _) => Task.FromResult(new WhatsAppFound(WhatsAppPick.Unseen, Array.Empty<string>()));
        if (args.Contains("--voice")) { if (args.Contains("ouvir")) RunListen(); else if (args.Contains("chamado")) RunCall(); else if (args.Contains("brilho")) RunVoiceBrightness(); else if (args.Contains("troca")) RunSwap(); else if (args.Contains("leitura")) RunReading(); else if (Array.IndexOf(args, "whatsapp-ilha") is >= 0 and var wi && wi + 1 < args.Length && sends) RunWhatsAppChat(args[wi + 1]); else if (Array.IndexOf(args, "whatsapp") is >= 0 and var wa && wa + 1 < args.Length) RunWhatsApp(args[wa + 1], sends && args.Contains("enviar")); else RunVoice(); return; }
        // --sections: Espelho crescendo e rolagem das seções, na tela de verdade.
        if (args.Contains("--sections")) { RunSections(shot.Dir); return; }
        // --bond: descolar/grudar na borda da tela, quadro a quadro, sem mexer no mouse.
        if (args.Contains("--bond")) { RunBond(shot.Dir, args.Contains("--open")); return; }

        // --orb: o Orb ouvindo e pensando, quadro a quadro, com a aura (offscreen).
        if (args.Contains("--orb"))
        {
            if (args.Contains("--cost")) { RunOrbCost(); return; }
            if (args.Contains("--live")) { RunOrbLive(shot.Dir); return; }
            int code = 0;
            try { Console.WriteLine("orb: " + RunOrbSheet(shot.Dir, shot.EffectiveScale)); }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
            ExitHarness(code);
            return;
        }

        // --news: como se a pessoa tivesse acabado de atualizar. Com --live, o aviso e o clique na tela de verdade.
        if (args.Contains("--news"))
        {
            Settings.Current.NewsSeen = "1.0.0";
            if (args.Contains("--live")) { RunNewsLive(shot.Dir); return; }
        }

        if (hi >= 0 && args.Contains("--live")) { RunWelcomeLive(shot.Dir); return; }

        // --banner: o balão de notificação quadro a quadro (entrada, contagem, saída) e um de cada origem, offscreen.
        if (args.Contains("--banner"))
        {
            if (args.Contains("--live")) { if (args.Contains("--reply")) RunReplyLive(shot.Dir); else RunBannerLive(shot.Dir); return; }
            int code = 0;
            try { Console.WriteLine("balão: " + RunBannerSheet(shot.Dir, shot.EffectiveScale)); }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
            ExitHarness(code);
            return;
        }

        // --download: a mini ilha do download, sozinha, com música e com timer. Com --live, um download simulado na tela.
        if (args.Contains("--download"))
        {
            if (args.Contains("--live")) { RunDownloadLive(shot.Dir); return; }
            int code = 0;
            try { Console.WriteLine("download: " + RunDownloadSheet(shot.Dir, shot.EffectiveScale)); }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
            ExitHarness(code);
            return;
        }

        // --edges: folhas da borda do timer e da gota da barra, offscreen.
        if (args.Contains("--edges"))
        {
            int code = 0;
            try
            {
                var (path, dry) = Shot.EdgesSheet(shot.Dir, shot.EffectiveScale);
                Console.WriteLine($"bordas: {path} · células sem cor {dry}");
                if (dry > 0) code = 1;
            }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
            ExitHarness(code);
            return;
        }

        // --eyes: folha dos olhos da pílula (olhares, abertura e expressões), offscreen.
        if (args.Contains("--waves"))
        {
            int code = 0;
            try
            {
                var (path, dry) = Shot.WavesSheet(shot.Dir, shot.EffectiveScale);
                Console.WriteLine($"ondas: {path} · células sem água {dry}");
                if (dry > 0) code = 1;
            }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex.Message); code = 1; }
            Shutdown(code);
            return;
        }
        if (args.Contains("--eyes"))
        {
            int code = 0;
            try
            {
                var (path, blank) = Shot.EyesSheet(shot.Dir, shot.EffectiveScale);
                Console.WriteLine($"olhos: {path} · células sem tinta {blank}");
                if (blank > 0) code = 1;
            }
            catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
            ExitHarness(code);
            return;
        }

        // --comet: abertura com cometa, offscreen (folhas de contato) ou, com --live, na tela de verdade.
        if (args.Contains("--comet"))
        {
            if (args.Contains("--live")) RunCometLive(shot.Dir, args);
            else RunCometSheet(shot, args);
            return;
        }

        // --settings: fotografa a janela de Configurações. --tab id|número|all (uma foto por página) · --search "texto".
        if (args.Contains("--settings"))
        {
            // --orb-ai groq|gemini|custom: a seção do Orb com essa IA escolhida (a sessão é isolada; nenhuma chave é usada).
            if (Array.IndexOf(args, "--orb-ai") is >= 0 and var oa && oa + 1 < args.Length && Settings.Ephemeral) Settings.Current.OrbAi = args[oa + 1];
            // --pick-agent claude|codex|cursor: o agente escolhido em Integrações.
            if (Array.IndexOf(args, "--pick-agent") is >= 0 and var pa && pa + 1 < args.Length) SettingsPage.ShotAgent = args[pa + 1];
            // --pick-version 4.12.0: essa versão aberta em Novidades.
            if (Array.IndexOf(args, "--pick-version") is >= 0 and var pv && pv + 1 < args.Length) SettingsPage.ShotVersion = args[pv + 1];
            int ti = Array.IndexOf(args, "--tab");
            string tab = ti >= 0 && ti + 1 < args.Length ? args[ti + 1] : "0";
            int qi = Array.IndexOf(args, "--search");
            string? search = qi >= 0 && qi + 1 < args.Length ? args[qi + 1] : null;
            var sw = SettingsWindow.ShowSingle();
            // --win 940x560: tamanho da janela de Ajustes (o mínimo é o caso apertado).
            int wi = Array.IndexOf(args, "--win");
            if (wi >= 0 && wi + 1 < args.Length && args[wi + 1].Split('x') is { Length: 2 } area
                && double.TryParse(area[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var winW)
                && double.TryParse(area[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var winH))
            { sw.Width = winW; sw.Height = winH; }
            Dispatcher.InvokeAsync(async () =>
            {
                bool all = tab == "all";
                foreach (var page in all ? SettingsWindow.PageIds : new[] { tab })
                try
                {
                    sw.SelectPageForShot(page);
                    if (search != null) sw.SearchForShot(search);
                    sw.UpdateLayout();
                    // Espera a entrada da página assentar (e o índice da busca, montado em fatias).
                    await Task.Delay(search != null ? 900 : 450);
                    // --scroll: rola a aba até uma seção antes do PNG (as abas longas passam da altura da janela).
                    int sc = Array.IndexOf(args, "--scroll");
                    if (sc >= 0 && sc + 1 < args.Length && double.TryParse(args[sc + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var offset))
                        sw.ScrollForShot(offset);
                    // --hover nav|control: pinta o realce que o mouse pintaria, pela mesma função dos eventos.
                    int hi = Array.IndexOf(args, "--hover");
                    if (hi >= 0) sw.HoverForShot(hi + 1 < args.Length && !args[hi + 1].StartsWith("--", StringComparison.Ordinal) ? args[hi + 1] : "nav");
                    sw.UpdateLayout();
                    // O realce só existe no quadro seguinte: sem esta espera a captura de TELA (que copia o quadro
                    // já composto pelo DWM) sai sem ele. O RTB renderiza a árvore na hora e não precisa disto.
                    if (hi >= 0) await Task.Delay(700);
                    var root = (FrameworkElement)sw.Content;
                    root.UpdateLayout();
                    // Diagnóstico do texto: janela em camada (WS_EX_LAYERED) ou DPI fracionário explicam texto com AA
                    // cinza. Fica no log do harness para a conferência em 1,25x não depender de olho.
                    var hwnd = new WindowInteropHelper(sw).Handle;
                    int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
                    var dpi = VisualTreeHelper.GetDpi(sw);
                    Log.Write($"shot: dpi={dpi.DpiScaleX:0.##} layered={(ex & 0x00080000) != 0} allowsTransparency={sw.AllowsTransparency} " +
                              $"formatting={TextOptions.GetTextFormattingMode(sw)} rendering={TextOptions.GetTextRenderingMode(sw)} " +
                              $"opacity={sw.Opacity:0.##} w={sw.ActualWidth:0.#} h={sw.ActualHeight:0.#}");
                    if (shot.Dump)
                        Log.Write("dump: " + Shot.DumpTree(root, System.IO.Path.Combine(shot.Dir, "tree-settings-" + page + ".txt")));
                    // --measure: retângulos dos controles com rótulo, para o script medir a tinta do texto no PNG.
                    if (args.Contains("--measure"))
                    {
                        // O véu de fim de rolagem escurece o pé da aba e falsearia a tinta do texto ali.
                        sw.HideVeilForShot();
                        sw.UpdateLayout();
                        Log.Write("labels: " + Shot.DumpLabels(root, System.IO.Path.Combine(shot.Dir, "labels-" + page + ".txt"), shot.EffectiveScale));
                        // Sobra de cada cartão: altura real × altura do conteúdo × folga no fim e nas laterais.
                        Log.Write("cards: " + Shot.DumpCards(root, System.IO.Path.Combine(shot.Dir, "cards-" + page + ".txt"), shot.EffectiveScale));
                        // Ocupação horizontal de cada linha: faixa vazia à direita é o defeito que o print mostrava.
                        Log.Write("rows: " + Shot.DumpRows(root, System.IO.Path.Combine(shot.Dir, "rows-" + page + ".txt"), shot.EffectiveScale));
                        // Faces registradas da família embutida: prova de que o peso vem de arquivo estático.
                        Log.Write("faces: " + K.Faces());
                    }
                    // Janela parada não pode manter animação viva (o log da ferramenta some com a sessão; este fica).
                    Directory.CreateDirectory(shot.Dir);
                    File.AppendAllText(System.IO.Path.Combine(shot.Dir, "repouso.txt"),
                        $"{page}: sinks={MotionHost.SinksCount} assinaturas={MotionHost.RenderSubscriptions} {MotionHost.Active}\n");
                    // --as nome: muda o nome-base do PNG (o mesmo aba fotografada em estados diferentes).
                    int ai = Array.IndexOf(args, "--as");
                    string baseName = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] + (all ? "-" + page : "") : "settings-" + page;
                    string png = Shot.Save(root, root.ActualWidth, root.ActualHeight, shot.Dir, baseName, shot.EffectiveScale);
                    Log.Write("shot: " + png);
                    // --crop nome:l,t,w,h  (em DIP) → recorte na mesma escala do PNG (diff por painel).
                    int ci = Array.IndexOf(args, "--crop");
                    if (ci >= 0 && ci + 1 < args.Length)
                    {
                        string spec = args[ci + 1];
                        int colon = spec.IndexOf(':');
                        string cname = colon > 0 ? spec[..colon] : "crop";
                        var parts = (colon > 0 ? spec[(colon + 1)..] : spec).Split(',');
                        if (parts.Length == 4
                            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var cx)
                            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var cy)
                            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var cw)
                            && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var ch))
                        {
                            double k = shot.EffectiveScale;
                            var rect = new System.Windows.Int32Rect((int)Math.Round(cx * k), (int)Math.Round(cy * k),
                                (int)Math.Round(cw * k), (int)Math.Round(ch * k));
                            if (all) cname += "-" + page;
                            Log.Write("crop: " + Shot.Crop(png, System.IO.Path.Combine(shot.Dir, cname + "@" + shot.Scale.ToString("0.##", CultureInfo.InvariantCulture) + "x.png"), rect));
                        }
                    }
                    // --print: o HWND já composto pelo DWM (pixels de tela e ClearType). O RTB acima só tem AA cinza.
                    if (args.Contains("--print")) Log.Write("print: " + Shot.CaptureWindow(sw, shot.Dir, baseName + "-print"));
                    // --password criar|errada: o diálogo da senha do backup sobre esta janela, já com o aviso à mostra.
                    if (Array.IndexOf(args, "--password") is >= 0 and var pw && pw + 1 < args.Length)
                    {
                        bool wrong = args[pw + 1] == "errada";
                        var dialog = new PasswordWindow(!wrong, wrong) { Owner = sw, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
                        dialog.Show();
                        if (!wrong)
                        {
                            dialog.First.Password = dialog.Second!.Password = "curta";
                            dialog.Confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        }
                        await Task.Delay(600);
                        var face = (FrameworkElement)dialog.Content;
                        string name = "senha-" + args[pw + 1];
                        Log.Write("shot: " + Shot.Save(face, face.ActualWidth, face.ActualHeight, shot.Dir, name, shot.EffectiveScale));
                        Log.Write("print: " + Shot.CaptureWindow(dialog, shot.Dir, name + "-print"));
                        dialog.Close();
                    }
                    // --screen: pixels da TELA em volta da janela. O PrintWindow desenha o conteúdo inteiro e não mostra
                    // o que o DWM recortou: é esta a única prova do canto (mesmo caminho do --cycle da ilha).
                    if (args.Contains("--screen")) Log.Write("screen: " + Shot.CaptureWindowArea(sw, shot.Dir, baseName + "-screen", 12));
                }
                catch (Exception ex) { Log.Write(ex); }
                Shutdown();
            }, DispatcherPriority.ApplicationIdle);
            return;
        }

        if (Settings.Ephemeral && args.Contains("--sample-event"))
        {
            Settings.Current.Modules["productivity"] = true;
            var start = DateTime.Today.AddHours(14).AddMinutes(30);
            Svc.Calendar.AddLocal(new CalEvent { Title = "Reunião de equipe", Start = start, End = start.AddHours(1) });
        }
        if (args.Contains("--live-timer"))
        {
            Settings.Current.Modules["focus"] = true;
            Settings.Current.TimerMinutes = 10;
            Svc.Focus.Timer.Start();
        }
        if (args.Contains("--live-pomo"))
        {
            Settings.Current.Modules["focus"] = true;
            Svc.Focus.Pomo.Start();
        }
        if (args.Contains("--live-watch"))
        {
            Settings.Current.Modules["focus"] = true;
            Svc.Focus.Watch.Start();
        }
        // --page também liga o módulo: antes, uma seção desligada por padrão saía fotografada como o Início.
        if (Settings.Ephemeral && shot.Page is { } wanted) Settings.Current.Modules[wanted.Split('=')[0]] = true;
        // --demo: dados de mentira em todas as seções. --battery N|N+|none: nível (o + é "carregando") ou PC sem bateria.
        if (args.Contains("--demo")) Demo.Fill();
        // --orb-answer: a conversa termina numa resposta escrita por uma IA, com o botão de avisar.
        if (Settings.Ephemeral && args.Contains("--orb-answer"))
            Svc.Orb.Fixture("por que o céu é azul?", "Orb", "Porque o ar espalha mais a luz azul do sol do que as outras cores, e ela chega aos seus olhos vinda de todos os lados.", generated: true);
        // --orb-topic N: o assunto aberto no cartão do Orb; com --demo, 7 é a pergunta de quem é e 8 o pedido de confirmação.
        if (Array.IndexOf(args, "--orb-topic") is >= 0 and var ot && ot + 1 < args.Length && int.TryParse(args[ot + 1], out int topic)) { OrbPage.Topic = topic; if (args.Contains("--demo")) { Svc.Orb.Fixture("", "", ""); Svc.Orb.FixtureTopics(); if (topic == 7) { Svc.Orb.Fixture("manda um oi pra Marina", "Qual Marina?", "Achei mais de um no WhatsApp. Escolha na ilha."); Svc.Orb.Fixture(new OrbPending("Marina", "Oi", new[] { "Marina Costa", "Marina Trabalho", "Família da Marina" })); }
            if (topic == 8) { const string ask = "Oi, Marina! A reunião de sexta passou para as 15h, na sala do segundo andar.\nVocê consegue levar o contrato assinado e avisar o Paulo? Se não der, me fala até quinta que eu remarco com todo mundo."; Svc.Orb.Fixture("escreve pra Marina sobre a reunião", "Enviar para Marina?", ask); Svc.Orb.Fixture(new OrbPending("Marina", ask, Array.Empty<string>(), Confirm: true)); } } }
        int de = Array.IndexOf(args, "--orb-error");
        if (de >= 0 && de + 1 < args.Length && args[de + 1] == "preparando") Svc.Orb.FixturePreparing();
        else if (de >= 0) Svc.Orb.Fixture((de + 1 < args.Length ? args[de + 1] : "") switch
        {
            "fala" => SpeechHelp.Explain(new System.Runtime.InteropServices.COMException("", unchecked((int)0x80045509))),
            "microfone" => SpeechHelp.Explain(new UnauthorizedAccessException()),
            "outro" => SpeechHelp.Explain(new System.Runtime.InteropServices.COMException("", unchecked((int)0x80004005))),
            _ => SpeechHelp.MissingLanguage
        });
        // --live-agents: a seção de IA com as sondagens reais deste PC (a sessão efêmera não as inicia).
        if (args.Contains("--live-agents")) Svc.Agents.Start();
        int bi = Array.IndexOf(args, "--battery");
        if (bi >= 0 && bi + 1 < args.Length)
            Demo.Battery(int.TryParse(args[bi + 1].TrimEnd('+'), out int level) ? Math.Clamp(level, 0, 100) : -1, args[bi + 1].EndsWith('+'));
        // --live-media: uma faixa de mentira tocando, para fotografar a capa e o espectro na pílula.
        if (args.Contains("--live-media"))
        {
            var m = Svc.Media;
            m.HasSession = m.Playing = true;
            m.Title = "Faixa de teste"; m.Artist = "TzOrbity";
            m.Cover = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/TzOrbity;component/Assets/icon-256.png"));
        }
        // --elapsed N: o relógio de --live-* já nasce com N minutos corridos.
        int el = Array.IndexOf(args, "--elapsed");
        if (el >= 0 && el + 1 < args.Length && double.TryParse(args[el + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var gone))
        {
            ClockBase live = args.Contains("--live-timer") ? Svc.Focus.Timer : args.Contains("--live-watch") ? Svc.Focus.Watch : Svc.Focus.Pomo;
            live.Skip(TimeSpan.FromMinutes(Math.Clamp(gone, 0, 180)));
        }
        // --glasses N: preenche o contador de água (fotografa a página Foco>Água sem depender do uso real).
        int gl = Array.IndexOf(args, "--glasses");
        if (gl >= 0 && gl + 1 < args.Length && int.TryParse(args[gl + 1], out var glasses))
        {
            Settings.Current.Modules["focus"] = true;
            Svc.Water.Set(glasses);
        }
        if (shot.Fixture) { RunFixtures(shot); return; }
        if (shot.Matrix) { RunDpiMatrix(shot); return; }

        var win = new IslandWindow();
        win.Show();
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (shot.Page != null) win.ShotPage(shot.Page);
                // --wx 25|Nublado: preenche o bloco do clima com o dado de referência (o harness não tem rede).
                // --behind claro|escuro|foto: o que está atrás do vidro (com --look liquid|dark, --opacity N, --blur N).
                int be = Array.IndexOf(args, "--behind");
                if (be >= 0 && be + 1 < args.Length) win.ShotBehind(args[be + 1]);
                int wi = Array.IndexOf(args, "--wx");
                if (wi >= 0 && wi + 1 < args.Length)
                {
                    var parts = args[wi + 1].Split('|');
                    if (parts.Length >= 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var wt))
                        win.ShotWeather(wt, parts[1], parts.Length > 2 ? parts[2] : "cloud");
                }
                // --clockdate "TEXTO": fixa a data do cartão (a mais longa do ano) sem rede nem relógio.
                int di = Array.IndexOf(args, "--clockdate");
                if (di >= 0 && di + 1 < args.Length
                    && DateTime.TryParse(args[di + 1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var shotDay))
                    win.ShotDate(shotDay);
                win.ApplyShotState(shot.State);
                // O mixer lê o som fora da interface: a foto espera a primeira leitura.
                for (int i = 0; i < 40 && shot.Page == "mixer" && !Svc.Mixer.Known; i++) await Task.Delay(50);
                // --tiles diario|trabalho:id,id…  e  --edit [galeria]: widgets do Início e o modo de edição, sem gravar.
                // --meeting: reunião em 10 min com link; --quick: timer rápido correndo. Para ver essas faces dos widgets.
                if (args.Contains("--meeting"))
                    Svc.Calendar.AddLocal(new CalEvent { Title = "Alinhamento semanal", Start = DateTime.Now.AddMinutes(10), End = DateTime.Now.AddMinutes(40), Link = "https://meet.google.com/abc-defg-hij" });
                if (args.Contains("--quick")) { Svc.Focus.TimerSet(10); Svc.Focus.TimerStart(); }
                int ti = Array.IndexOf(args, "--tiles");
                if (ti >= 0 && ti + 1 < args.Length)
                {
                    var parts = args[ti + 1].Split(':');
                    win.ShotTiles(parts[0] == "trabalho" ? 1 : 0, parts.Length > 1 ? parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>());
                    await Task.Delay(900);      // a carga da máquina e as baterias chegam de outra thread
                }
                int ed = Array.IndexOf(args, "--edit");
                if (ed >= 0)
                {
                    win.ShotEdit(ed + 1 < args.Length && args[ed + 1] == "galeria");
                    // --kind media|plan|focus|day|system: o painel já filtrado.
                    int ki = Array.IndexOf(args, "--kind");
                    if (ki >= 0 && ki + 1 < args.Length) win.ShotKind(args[ki + 1]);
                    await Task.Delay(900);      // os widgets entram em cascata
                }
                // --hover no Início: a linha do Brilho só entra depois da varredura de monitores (assíncrona).
                // Sem esta espera o realce dela saía 0x0 no dump e não havia o que comparar com o do Volume.
                if (shot.Hover && shot.Page == "home") await Task.Delay(800);
                win.UpdateLayout();
                // Com dados de mentira a foto espera a entrada das linhas e dos medidores terminar.
                if (args.Contains("--demo") || args.Contains("--live-agents")) { await Task.Delay(1600); win.UpdateLayout(); }
                // --scroll: as páginas longas (o Início tem duas fileiras abaixo da dobra) precisam de um PNG rolado.
                int sc = Array.IndexOf(args, "--scroll");
                if (sc >= 0 && sc + 1 < args.Length && double.TryParse(args[sc + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var offset))
                {
                    win.ShotScroll(offset);
                    win.UpdateLayout();
                }
                // --navscroll top|mid|end|<pixels>: rola a barra de seções (o defeito do quadrado preto é de rolagem).
                int ns = Array.IndexOf(args, "--navscroll");
                if (ns >= 0)
                {
                    string pos = ns + 1 < args.Length && !args[ns + 1].StartsWith("--", StringComparison.Ordinal) ? args[ns + 1] : "mid";
                    double max = win.NavScrollMax();
                    double off = pos switch
                    {
                        "top" => 0,
                        "end" => max,
                        "mid" => max / 2,
                        _ => double.TryParse(pos, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0
                    };
                    win.ShotNavScroll(off);
                    win.UpdateLayout();
                    Log.Write($"nav: offset={off:0.##} max={max:0.##} pos={pos}");
                }
                var root = (FrameworkElement)win.Content;
                if (shot.Page == "home") Log.Write(win.ShotClockReport(root));
                // --focus: leva o foco de teclado ao controle nomeado antes do PNG (o anel de foco é um estado real).
                if (shot.FocusName is { Length: > 0 } fn)
                {
                    if (Shot.FocusBy(root, fn)) win.UpdateLayout();
                    else Log.Write("shot: --focus não encontrou " + fn);
                }
                // --dump: régua de padronização em texto (padding, raio, borda, alturas e tipografia de cada cartão).
                if (shot.Dump)
                    Log.Write("dump: " + Shot.DumpTree(root, System.IO.Path.Combine(shot.Dir, "tree-" + (shot.Page ?? shot.State) + ".txt")));
                // --measure: retângulos dos rótulos das páginas, para a mesma régua de centralização.
                if (args.Contains("--measure"))
                    Log.Write("labels: " + Shot.DumpLabels(root, System.IO.Path.Combine(shot.Dir, "labels-" + (shot.Page ?? shot.State) + ".txt"), shot.EffectiveScale));
                string suffix = shot.Page != null ? "-" + shot.Page : "";
                string? tag = shot.Dpi > 0 ? $"dpi{shot.Dpi:0}" : null;
                Log.Write("shot: " + Shot.Save(root, win.Width, win.Height, shot.Dir, shot.State + suffix, shot.EffectiveScale, tag));
            }
            catch (Exception ex) { Log.Write(ex); }
            Shutdown();
        }, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Matriz de DPI: um PNG por densidade × estilo, mais um relatório. Fecha o ponto cego que várias
    /// etapas terminaram com "150% e o Clássico não foram inspecionados": agora são 8 casos por comando.
    /// Roda offscreen (<see cref="IslandWindow.RenderOnly"/>): nada aparece no desktop e a tela não é
    /// capturada, então serve para CI e para rodar enquanto se trabalha. Cada caso é conferido pelo
    /// tamanho em pixels e pela fração de pixels desenhados; sai com código 1 se algum sair em branco.
    // Diagnóstico de inversões sem capturar a tela. Não mede resíduos fora do HWND.
    async void RunOffscreenCycle(string dir, bool cover, string? page)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000, Top = -20000 };
        int code = 0;
        try
        {
            win.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (cover)
            {
                Svc.Media.HasSession = Svc.Media.Playing = true;
                Svc.Media.Title = "Faixa de teste";
                Svc.Media.Cover = Shot.SyntheticCover(1600, 900);
                win.RefreshMini();
            }
            win.ShotPage(page ?? "home");
            win.UpdateLayout();
            foreach (var (state, count) in new[] { ("abrir", 4), ("inverter", 2), ("reabrir", 16), ("trocar", 10), ("fechar", 16) })
            {
                if (state == "trocar") win.ShowPage(page == "media" ? "home" : "media");
                else win.CycleToggle();
                for (int i = 0; i < count; i++)
                {
                    await Task.Delay(32);
                    win.UpdateLayout();
                    Shot.Save((FrameworkElement)win.Content, win.Width, win.Height, dir, $"{state}-{i:00}", 1.25);
                }
            }
        }
        catch (Exception ex) { Log.Write(ex); code = 1; }
        finally { win.Close(); }
        ExitHarness(code);
    }

    /// <summary>
    /// Harness do ciclo abrir→fechar: 10 voltas com animação de verdade, uma captura da TELA por estado e a medida
    /// do preto que sobrou fora da silhueta. A captura de base é feita com a janela escondida: é o que devia estar
    /// atrás da ilha, e é com ela que a comparação não depende do papel de parede.
    /// </summary>
    /// <summary>
    /// Gesto de descolar e grudar com capturas da TELA (o pescoço é outra janela: o PNG offscreen não o vê). Um fundo
    /// liso cobre a tela durante a corrida, para a captura não levar nada do que o usuário tem aberto.
    /// </summary>
    async void RunBond(string dir, bool open)
    {
        Directory.CreateDirectory(dir);
        Settings.Current.Style = IslandStyle.Classic;
        Settings.Current.Anchor = IslandAnchor.TopCenter;
        var back = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false,
            Topmost = true, Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight,
            Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x8F, 0xB4, 0xD9),
                System.Windows.Media.Color.FromRgb(0xE9, 0xD9, 0xC4), 0)
        };
        back.Show();
        var win = new IslandWindow();
        win.Show();
        await Task.Delay(1500);
        if (open) { win.CycleToggle(); await Task.Delay(1200); }
        var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle).Bounds;
        double dpi = Native.ScaleFor(area) ?? 1;
        int cw = (int)((open ? 860 : 320) * dpi), ch = (int)((open ? 460 : 170) * dpi), n = 0;
        var log = new System.Text.StringBuilder();
        async Task Run(string name, params double[] path)
        {
            bool pulled = await win.BondHarness(path, async step =>
            {
                string png = $"{n++:000}-{name}-{step}";
                await Task.Run(() => Shot.CaptureRect(new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, ch), dir, png));
            });
            log.AppendLine($"{name}: puxada de volta={pulled}");
        }
        await Run("puxa", 2, 6, 12, 20, 28);                       // solta com o pescoço: volta
        await Run("rompe", 4, 10, 18, 26, 34, 40, 43, 46, 52, 60, 70, 80);   // rompe e fica
        await Run("gruda", 60, 40, 24, 14, 11, 10, 9, 8, 8, 8);    // volta e liga pelo centro
        // Custo sem captura no meio: descer e subir continuamente, como um arraste.
        MotionStats.Reset();
        for (int k = 0; k < 3; k++)
            await win.BondHarness(Enumerable.Range(0, 60).Select(i => 35 * (1 - Math.Cos(i * Math.PI / 30))), _ => Task.CompletedTask);
        log.AppendLine(MotionStats.Line());
        // Interrupções: esconder a ilha com o botão apertado e recentralizar no meio da volta.
        bool neckGone = false;
        await win.BondHarness(new double[] { 0, 12, 24 }, async step =>
        {
            if (!step.StartsWith("g024", StringComparison.Ordinal)) return;
            win.Visibility = Visibility.Hidden;
            await Task.Delay(100);
            neckGone = !win.NeckVisible;
        });
        win.Visibility = Visibility.Visible;
        await Task.Delay(200);
        win.Recenter();
        await Task.Delay(200);
        await win.BondHarness(new double[] { 0, 14, 28 }, step => { if (step.StartsWith("fim02", StringComparison.Ordinal)) win.Recenter(); return Task.CompletedTask; });
        bool recentered = Settings.Current.Anchor == IslandAnchor.TopCenter && !win.NeckVisible;
        log.AppendLine($"{(neckGone ? "ok  " : "FALHOU")} esconder no meio do gesto some com o pescoço");
        log.AppendLine($"{(recentered ? "ok  " : "FALHOU")} recentralizar durante a volta não é desfeito");
        File.WriteAllText(Path.Combine(dir, "bond.txt"), log.ToString());
        ExitHarness(neckGone && recentered ? 0 : 1);
    }

    /// <summary>
    /// Abertura com cometa quadro a quadro, offscreen e determinística: PNG a cada 1/30 s e uma folha de contato por
    /// fundo. A pílula é de mentira, mas nasce na batida com a escala da mola real, ligada ao palco; os olhos dela
    /// acordam na batida (--no-eyes tira a bolinha do voo e os olhos da pílula).
    /// </summary>
    void RunCometSheet(Shot.Args shot, string[] args)
    {
        int code = 0;
        try
        {
            var intensity = ApplyCometArgs(args);
            double scale = args.Contains("--scale") || args.Contains("--dpi") ? shot.EffectiveScale : 1.25;
            int si = Array.IndexOf(args, "--style");
            bool classic = si >= 0 && si + 1 < args.Length && args[si + 1].Equals("classic", StringComparison.OrdinalIgnoreCase);
            const double pw = 150, ph = 36, radius = 18;
            // Como na janela real: o ponto de batida é o centro da ilha.
            double top = classic ? 0 : 10, cy = top + ph / 2;
            var (rx, ry) = CometIntro.Orbit(1920, 1080, 960, cy, intensity);
            var (half, below) = CometIntro.Extent(rx, ry);
            double w = Math.Ceiling(2 * half), h = Math.Ceiling(cy + below);
            bool withEyes = !args.Contains("--no-eyes");
            var shape = new CometShape(pw, ph, classic ? 0 : radius, radius);
            Directory.CreateDirectory(shot.Dir);

            foreach (var (name, from, to, ink) in new[] { ("escuro", "#0E1116", "#232A36", Colors.White), ("claro", "#DCE6F2", "#F4EADF", Colors.Black) })
            {
                var island = new ScaleTransform(1, 1);
                var stage = new CometStage(w, h, new System.Windows.Point(w / 2, cy), rx, ry, shape, intensity, K.Accent.Color, watcher: withEyes)
                {
                    Island = island
                };
                var eyes = withEyes ? new BlinkEyes { Opacity = 0 } : null;
                // Os olhos duram mais que o impacto: a folha vai até o que terminar por último.
                double total = withEyes ? Math.Max(stage.Total, stage.Flight + Tz.Blink.Length(EyeMood.Wake)) : stage.Total;
                var pill = new System.Windows.Controls.Border
                {
                    Width = pw, Height = ph, Background = System.Windows.Media.Brushes.Black,
                    CornerRadius = new CornerRadius(shape.TopRadius, shape.TopRadius, radius, radius),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness((w - pw) / 2, top, 0, 0),
                    RenderTransformOrigin = new System.Windows.Point(0.5, 0), RenderTransform = island,
                    Child = eyes
                };
                var root = new System.Windows.Controls.Grid
                {
                    Width = w, Height = h,
                    Background = new System.Windows.Media.LinearGradientBrush(Hex(from), Hex(to), 90),
                    Children = { stage, pill }   // a ilha fica por cima do palco, como no app
                };
                root.Measure(new System.Windows.Size(w, h));
                root.Arrange(new Rect(0, 0, w, h));

                System.Windows.Media.Imaging.BitmapSource Frame(double time)
                {
                    var (sx, sy, opacity) = CometIsland(time - stage.Flight, intensity);
                    island.ScaleX = sx; island.ScaleY = sy;
                    pill.Opacity = opacity;
                    if (eyes != null)
                    {
                        var (open, alpha, gaze, happy, squint) = Tz.Blink.Sample(EyeMood.Wake, time - stage.Flight);
                        eyes.SetPose(open, gaze, happy, squint);
                        eyes.Opacity = alpha;
                    }
                    stage.Render(time);
                    root.UpdateLayout();
                    return Shot.Rasterize(root, w, h, scale);
                }

                int frames = (int)Math.Ceiling(total * 30);
                for (int i = 0; i <= frames; i++)
                    Shot.SavePng(Frame(Math.Min(i / 30.0, total)), Path.Combine(shot.Dir, $"{name}-{i:000}.png"));

                // 12 instantes do voo (o último é a batida) e 12 depois dela, mais juntos no começo.
                var cells = new List<(System.Windows.Media.Imaging.BitmapSource, string)>();
                for (int i = 1; i <= 12; i++)
                {
                    double time = stage.Flight * i / 12;
                    cells.Add((Frame(time), $"{time * 1000:0} ms"));
                }
                for (int i = 1; i <= 12; i++)
                {
                    double u = i / 12.5, s = (total - stage.Flight) * u * u;
                    cells.Add((Frame(stage.Flight + s), $"{(stage.Flight + s) * 1000:0} ms · batida +{s * 1000:0}"));
                }
                Shot.ContactSheet(cells, Path.Combine(shot.Dir, $"folha-{name}.png"), 480, 4, ink);
                Console.WriteLine($"comet {name}: voo {stage.Flight:0.00} s · total {total:0.00} s · {frames + 1} quadros · {w:0}x{h:0} DIP a {scale:0.##}x");
            }
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
        ExitHarness(code);

        static System.Windows.Media.Color Hex(string v) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(v);
    }

    /// <summary>--intensity e --accent só em memória; devolve a intensidade pedida (padrão Natural).</summary>
    static MotionIntensity ApplyCometArgs(string[] args)
    {
        string? Val(string key) { int j = Array.IndexOf(args, key); return j >= 0 && j + 1 < args.Length ? args[j + 1] : null; }
        var intensity = Enum.TryParse<MotionIntensity>(Val("--intensity"), true, out var parsed) ? parsed : MotionIntensity.Natural;
        Settings.Current.MotionIntensity = intensity;
        Settings.Current.Animations = true;
        Settings.Current.EyesEnabled = !args.Contains("--no-eyes");
        if (Val("--accent") is { } accent) Settings.Current.AccentId = K.SetAccent(accent);
        else K.SetAccent(Settings.Current.AccentId);
        return intensity;
    }

    /// <summary>Escala e opacidade da ilha <paramref name="since"/> segundos após a batida, pela mola real em passo fixo.</summary>
    static (double X, double Y, double Opacity) CometIsland(double since, MotionIntensity intensity)
    {
        double fromX = CometIntro.IslandFrom(intensity), fromY = CometIntro.IslandFromY(intensity);
        if (since < 0) return (fromX, fromY, 0);
        var spring = CometIntro.IslandSpring(intensity);
        var springY = CometIntro.IslandSpringY(intensity);
        var fade = Tz.Springs.CometFade;
        double x = fromX - 1, vx = 0, y = fromY - 1, vy = 0, o = -1, vo = 0;
        const double step = 1.0 / 240;
        for (double left = since; left > 1e-9; left -= step)
        {
            double dt = Math.Min(step, left);
            (x, vx) = Spring.Solve(x, vx, spring.K, spring.C, dt);
            (y, vy) = Spring.Solve(y, vy, springY.K, springY.C, dt);
            (o, vo) = Spring.Solve(o, vo, fade.K, fade.C, dt);
        }
        return (1 + x, 1 + y, Math.Clamp(1 + o, 0, 1));
    }

    /// <summary>
    /// Cometa de verdade na tela: uma volta com capturas, outra sem (custo) e as interrupções. Um fundo liso cobre a
    /// tela da ilha durante a corrida, como no <see cref="RunBond"/>.
    /// </summary>
    async void RunCometLive(string dir, string[] args)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            var intensity = ApplyCometArgs(args);
            var back = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false,
                Topmost = true, Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight,
                Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x11, 0x16),
                    System.Windows.Media.Color.FromRgb(0x23, 0x2A, 0x36), 90)
            };
            back.Show();
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1500);
            var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle).Bounds;
            // A ilha pode estar fora do monitor principal: o fundo vai junto, sem mudar a ordem das janelas.
            Native.SetWindowPos(new WindowInteropHelper(back).Handle, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            double dpi = Native.ScaleFor(area) ?? 1;
            int cw = Math.Min(area.Width, (int)(760 * dpi)), ch = Math.Min(area.Height, (int)(360 * dpi));
            var rect = new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, ch);
            var log = new System.Text.StringBuilder();
            bool ok = true;
            void Verify(bool pass, string what) { ok &= pass; log.AppendLine($"{(pass ? "ok  " : "FALHOU")} {what}"); }
            int Comets() => Windows.OfType<CometIntroWindow>().Count();
            async Task<bool> Closed()
            {
                var limit = System.Diagnostics.Stopwatch.StartNew();
                while (Comets() > 0 && limit.ElapsedMilliseconds < 8000) await Task.Delay(50);
                bool closed = Comets() == 0;
                // A mola da ilha e o despertar dos olhos terminam depois de a janela fechar: a volta seguinte começa limpa.
                while (MotionHost.SinksCount > 0 && limit.ElapsedMilliseconds < 8000) await Task.Delay(50);
                await Task.Delay(300);
                return closed;
            }
            int sinks = MotionHost.SinksCount;
            int half = (int)(CometIntro.Duration(intensity) * 500);

            var clock = System.Diagnostics.Stopwatch.StartNew();
            Settings.RequestCometPreview();
            while (clock.ElapsedMilliseconds < 2800)
            {
                string name = $"live-{clock.ElapsedMilliseconds:0000}";
                await Task.Run(() => Shot.CaptureRect(rect, dir, name));
            }
            Verify(await Closed(), "a janela do cometa fecha sozinha ao fim");

            // Segunda volta sem captura: é a que mede o custo dos quadros.
            MotionStats.Reset();
            Settings.RequestCometPreview();
            await Task.Delay(half);
            Verify(Comets() == 1, "o cometa está tocando no meio do voo");
            while (Comets() > 0) await Task.Delay(20);
            log.AppendLine("cometa: " + MotionStats.Line());
            MotionStats.Reset();
            await Closed();
            log.AppendLine("despertar: " + MotionStats.Line());

            Settings.RequestCometPreview();
            await Task.Delay(half);
            Settings.RequestCometPreview();
            await Task.Delay(200);
            int during = Comets();
            Verify(during == 1 && await Closed(), $"pedir duas vezes deixa uma única janela e depois nenhuma (durante: {during})");

            Settings.RequestCometPreview();
            await Task.Delay(half * 2 + 250);
            int glowing = Comets();
            win.CycleToggle();
            await Task.Delay(100);
            int opened = Comets();
            Verify(glowing == 1 && opened == 0, $"abrir a ilha logo depois da batida encerra o brilho (antes: {glowing}, depois: {opened})");
            await Task.Delay(700);
            win.CycleToggle();
            await Task.Delay(900);

            Settings.RequestCometPreview();
            await Task.Delay(half);
            int before = Comets();
            win.Visibility = Visibility.Hidden;
            await Task.Delay(200);
            int hidden = Comets();
            Verify(before == 1 && hidden == 0, $"esconder a ilha no meio do voo fecha o cometa (antes: {before}, depois: {hidden})");
            win.Visibility = Visibility.Visible;
            await Task.Delay(1200);

            Verify(MotionHost.SinksCount == sinks, $"sinks voltam ao valor de antes ({sinks} → {MotionHost.SinksCount}: {MotionHost.Active})");
            File.WriteAllText(Path.Combine(dir, "comet.txt"), log.ToString());
            Console.WriteLine(log.ToString());
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    async void RunCycle(string dir, bool burst)
    {
        Directory.CreateDirectory(dir);
        const int rounds = 10, pad = 15;
        var win = new IslandWindow();
        win.Show();
        await Task.Delay(900);
        var log = new System.Text.StringBuilder();
        win.Visibility = Visibility.Hidden;
        await Task.Delay(250);
        string baseline = Shot.CaptureWindowArea(win, dir, "cycle-base", pad);
        win.Visibility = Visibility.Visible;
        await Task.Delay(500);
        for (int i = 1; i <= rounds; i++)
        {
            foreach (var state in new[] { "aberta", "recolhida" })
            {
                win.CycleToggle();
                // QUADRO A QUADRO: a faixa preta vive no meio do morph e some quando a forma assenta. A captura
                // de repouso (700 ms) nunca a via. pad = 0 para não inventar faixa preta acima da tela (CopyFromScreen
                // com origem negativa devolve preto).
                if (burst && i <= 2)
                    for (int k = 0; k < 24; k++)
                    {
                        // Fora da thread da interface: CopyFromScreen bloqueia, e bloqueada a interface não anima
                        // (os 24 quadros saíam todos iguais, antes de o morph começar). pad = 0: com a janela colada
                        // no topo, a folga de 15 px acima da tela devolve uma faixa preta que não existe.
                        int frame = k;
                        IntPtr bh = new WindowInteropHelper(win).Handle;   // lido aqui: o HWND é da thread da interface
                        await Task.Run(() => Shot.CaptureArea(bh, dir, $"burst-{i:00}-{state}-{frame:00}", 0));
                        await Task.Delay(20);
                    }
                await Task.Delay(700);                       // o morph mais longo assenta bem antes disso
                win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                string png = Shot.CaptureWindowArea(win, dir, $"cycle-{i:00}-{state}", pad);
                var (n, box) = Shot.BlackOutside(baseline, png, win.CycleBox(), pad);
                log.AppendLine($"volta {i} {state}: preto_fora={n} caixa={box}");
            }
        }
        File.WriteAllText(Path.Combine(dir, "cycle-report.txt"), log.ToString());
        Log.Write(log.ToString());
        Shutdown();
    }

    /// <summary>--news --live: o aviso de novidades sai sozinho, o clique abre a página e as bolinhas se apagam.</summary>
    async void RunNewsLive(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine((good ? "ok     " : "FALHOU ") + what); }
            var win = new IslandWindow();
            win.Show();
            win.WatchNews(harness: true);
            IntPtr handle = new WindowInteropHelper(win).Handle;
            Say(News.ToTell, "depois de atualizar há o que contar");
            for (int i = 0; i < 80 && News.ToTell; i++) await Task.Delay(100);
            Say(!News.ToTell && News.Unread, "o aviso saiu sozinho e a bolinha continua");
            await Task.Delay(1200);
            await Task.Run(() => Shot.CaptureArea(handle, dir, "novidades-aviso", 0));
            win.FollowBanner();
            await Task.Delay(1500);
            var page = Windows.OfType<SettingsWindow>().FirstOrDefault();
            Say(page?.PageShown == "novidades", "o clique abre Configurações em Novidades");
            Say(!News.Unread, "abrir a página apaga as bolinhas");
            if (page != null) { var shown = new WindowInteropHelper(page).Handle; await Task.Run(() => Shot.CaptureArea(shown, dir, "novidades-pagina", 0)); page.Close(); }
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    /// <summary>--welcome --live: o convite sai sozinho, o clique abre a apresentação e tirar uma seção muda a barra na hora.</summary>
    async void RunWelcomeLive(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine((good ? "ok     " : "FALHOU ") + what); }
            // Um app em tela cheia esconde a ilha do monitor dele: vale outro, se houver.
            var screens = System.Windows.Forms.Screen.AllScreens;
            int free = Array.IndexOf(Environment.GetCommandLineArgs(), "--screen") is var at and >= 0 && int.TryParse(Environment.GetCommandLineArgs().ElementAtOrDefault(at + 1), out int n) ? n : 0;
            Settings.Current.Monitor = Math.Clamp(free, 0, screens.Length - 1);
            var win = new IslandWindow();
            win.Show();
            win.WatchWelcome(harness: true);
            IntPtr handle = new WindowInteropHelper(win).Handle;
            for (int i = 0; i < 80 && !win.IsBanner; i++) await Task.Delay(100);
            Say(win.IsBanner, "o convite sai sozinho");
            await Task.Delay(1300);
            await Task.Run(() => Shot.CaptureArea(handle, dir, "convite", 0));
            win.FollowBanner();
            await Task.Delay(900);
            var tour = win.HomeShown?.Tour;
            Say(tour?.Step == "abrir", "o clique abre a apresentação");
            for (int i = 1; i <= 4 && tour != null; i++)
            {
                await Task.Delay(i == 1 ? 1800 : 1200);
                if (tour.Step == "secoes")
                {
                    foreach (string id in new[] { "mirror", "ai", "ambience" }) Settings.Current.Modules[id] = false;
                    Settings.Apply(SettingsChange.Modules);
                    await Task.Delay(900);
                    Say(ReferenceEquals(win.HomeShown?.Tour, tour) && tour.Step == "secoes", "mudar as seções mantém o passo");
                }
                string name = $"passo-{i}-{tour.Step}";
                await Task.Run(() => Shot.CaptureArea(handle, dir, name, 0));
                if (i < 4) tour.Next();
            }
            Say(tour?.Step == "internet", "termina na pergunta sobre a internet");
            Settings.Current.AnswerOnline(false);
            Settings.Apply(SettingsChange.Service);
            await Task.Delay(1200);
            Say(win.HomeShown?.Tour == null, "responder devolve os widgets");
            await Task.Run(() => Shot.CaptureArea(handle, dir, "fim", 0));
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    /// <summary>--banner --live: dois avisos na tela de verdade, com capturas, quadros medidos e a volta ao repouso.</summary>
    /// <summary>--banner --reply --live: responder a uma mensagem na tela de verdade, com um WhatsApp de mentira. Nada é enviado.</summary>
    async void RunReplyLive(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine((good ? "ok     " : "FALHOU ") + what); }
            var screens = System.Windows.Forms.Screen.AllScreens;
            int free = Array.IndexOf(Environment.GetCommandLineArgs(), "--screen") is var at and >= 0 && int.TryParse(Environment.GetCommandLineArgs().ElementAtOrDefault(at + 1), out int n) ? n : 0;
            Settings.Current.Monitor = Math.Clamp(free, 0, screens.Length - 1);
            Settings.Current.Fullscreen = FullscreenMode.Keep;      // um vídeo em tela cheia não pode atrapalhar a conferência
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(2500);
            IntPtr handle = new WindowInteropHelper(win).Handle, before = Native.GetForegroundWindow();
            int sinks = MotionHost.SinksCount;
            var dock = win.Chat;
            async Task Film(string name, int frames) { for (int k = 0; k < frames; k++) { int f = k; await Task.Run(() => Shot.CaptureArea(handle, dir, $"{name}-{f:00}", 0)); await Task.Delay(20); } }
            async Task<bool> Until(Func<bool> what, int ms) { for (int t = 0; t < ms && !what(); t += 40) await Task.Delay(40); return what(); }
            static void Press(IslandWindow w, string name) => w.Chat.Children.OfType<Button>().Concat(w.Chat.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>()))
                .First(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            InboxItem Message(string text, bool sample = false) => new() { Source = "WhatsApp", Title = "Marina Costa", Reply = "Marina Costa", Text = text, Sample = sample };

            win.ShowBanner(Demo.Message);
            await Film("chega", 8);
            await Task.Delay(600);
            Say(win.IsBanner && dock.Stage == ReplyStage.Ask, "a mensagem chega perguntando");
            Press(win, "Não");
            await Task.Delay(700);
            Say(!win.IsBanner, "Não recolhe a ilha");

            win.ShowBanner(Demo.Message);
            await Task.Delay(1300);
            Press(win, "Sim, responder");
            await Film("abre", 12);
            Say(dock.Stage == ReplyStage.Write && dock.Box.IsKeyboardFocusWithin, "Sim abre o campo já com o teclado");
            await Film("espia", 14);
            Say(dock.Spy.Here && dock.Spy.Awake, "o Orb sai de trás do balão para espiar");
            const string typed = "Morri kkkk";
            for (int i = 1; i <= typed.Length; i++) { dock.Box.Text = typed[..i]; dock.Box.CaretIndex = i; await Film($"digita{i:00}", 1); await Task.Delay(40); }
            Say(dock.Spy.Doing == OrbAct.Giggle, "ele ri do que leu");
            await Film("ri", 6);
            await Task.Delay(700);
            dock.Box.Text = "Ficou ótimo! Só mudaria o espaço entre os cartões da primeira tela.";
            dock.Box.CaretIndex = dock.Box.Text.Length;
            await Film("empurra", 6);
            Say(dock.Spy.At.X + OrbSpy.Ball <= dock.Shape0.Left, "o balão empurra o Orb, sem passar por cima");
            Say(dock.Box.IsKeyboardFocusWithin, "e o teclado continua no campo");
            win.ShowBanner(Demo.Notice(3));
            Say(win.Replying, "outro aviso não toma o lugar da resposta");
            win.ShowBanner(Message("E aí, viu?", true));
            Say(win.Replying && dock.HasText, "outra mensagem dela não apaga o que está escrito");
            await Task.Delay(500);
            await Film("escreve", 1);
            Press(win, "Enviar");
            await Film("envia", 10);
            Say(Native.GetForegroundWindow() != handle, "o teclado volta para quem o tinha");
            Say(await Until(() => dock.Stage == ReplyStage.Sent, 4000), "a mensagem é dada como enviada");
            await Film("enviada", 6);
            Say(await Until(() => !win.IsBanner, 4000), "e a ilha recolhe sozinha");

            var asked = new List<(string Who, string? Exact, string Text)>();
            var answer = new WhatsAppFound(WhatsAppPick.Several, new[] { "Marina Costa", "Marina Costa Trabalho" });
            WhatsApp.Installed = () => true;
            WhatsApp.Search = async (who, exact, text, _, _) => { asked.Add((who, exact, text)); await Task.Delay(300); return exact == null ? answer : new(WhatsAppPick.Sent, new[] { exact }, exact); };
            win.ShowBanner(Message("Me liga?"));
            await Task.Delay(600);
            Press(win, "Sim, responder");
            await Task.Delay(300);
            dock.Box.Text = "Ligo já";
            Press(win, "Enviar");
            Say(await Until(() => dock.Stage == ReplyStage.Choose, 3000), "com duas pessoas do mesmo nome, pergunta qual");
            await Task.Delay(500); await Film("qual", 1);
            Press(win, "Marina Costa Trabalho");
            Say(await Until(() => dock.Stage == ReplyStage.Sent, 3000) && asked is [_, ("Marina Costa", "Marina Costa Trabalho", "Ligo já")], "e envia para quem foi escolhida");
            await Until(() => !win.IsBanner, 4000);

            answer = new WhatsAppFound(WhatsAppPick.Unseen, Array.Empty<string>());
            win.ShowBanner(Message("Oi?"));
            await Task.Delay(600);
            Press(win, "Sim, responder");
            await Task.Delay(300);
            dock.Box.Text = "Rascunho";
            Press(win, "Enviar");
            Say(await Until(() => dock.Stage == ReplyStage.Failed, 3000) && dock.Box.Text == "Rascunho", "uma falha guarda o texto e deixa tentar de novo");
            await Task.Delay(500); await Film("falha", 1);
            win.CloseBanner();
            await Task.Delay(600);
            win.OpenPage("inbox");
            await Task.Delay(900);
            win.Answer(Message("Oi?"));
            await Film("aviso", 10);
            Say(win.IsBanner && dock.Stage == ReplyStage.Write && dock.Box.Text == "Rascunho", "Responder em Notificações abre o campo com o rascunho");
            win.CloseBanner();
            await Task.Delay(2200);
            Say(!win.IsBanner && MotionHost.SinksCount <= sinks, $"tudo volta ao repouso ({sinks} → {MotionHost.SinksCount}: {MotionHost.Active})");
            if (before != IntPtr.Zero) Say(Native.GetForegroundWindow() != handle, "a ilha não fica com o teclado");
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    async void RunBannerLive(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            Settings.Current.BannerSeconds = 2.5;
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(2500);
            int sinks = MotionHost.SinksCount;
            bool ok = true;
            for (int i = 0; i < 3; i++)
            {
                // Na última volta, capturas: elas atrapalham o ritmo, então não entram na medição.
                bool film = i == 2;
                IntPtr handle = new WindowInteropHelper(win).Handle;
                MotionStats.Reset();
                win.ShowBanner(Demo.Notice(i == 1 ? 1 : 0));
                if (film)
                    for (int k = 0; k < 14; k++) { int frame = k; await Task.Run(() => Shot.CaptureArea(handle, dir, $"vivo-{frame:00}", 0)); await Task.Delay(45); }
                else await Task.Delay(1500);
                if (!film)
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"entrada {i + 1}: {MotionStats.Frames} quadros · p95 {MotionStats.Percentile(.95):0.0} ms · trabalho p95 {MotionStats.WorkPercentile(.95):0.00} ms"));
                }
                await Task.Delay(3200);
                bool calm = MotionHost.SinksCount <= sinks;
                ok &= calm;
                Console.WriteLine($"{(calm ? "ok  " : "FALHOU")} voltou ao repouso ({sinks} → {MotionHost.SinksCount}: {MotionHost.Active})");
            }
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    static BitmapImage DemoCover()
    {
        var art = new Image { Source = Demo.Portrait(), Width = 96, Height = 96 };
        art.Measure(new Size(96, 96)); art.Arrange(new Rect(0, 0, 96, 96));
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Shot.Rasterize(art, 96, 96, 1)) } };
        var data = new MemoryStream();
        png.Save(data); data.Position = 0;
        var cover = new BitmapImage();
        cover.BeginInit(); cover.CacheOption = BitmapCacheOption.OnLoad; cover.StreamSource = data; cover.EndInit();
        cover.Freeze();
        return cover;
    }

    static string RunDownloadSheet(string dir, double scale)
    {
        Directory.CreateDirectory(dir);
        SystemMotion.Reduced = false;
        var back = new LinearGradientBrush(Color.FromRgb(0x6A, 0x74, 0x86), Color.FromRgb(0x33, 0x38, 0x44), 60);
        back.Freeze();
        var win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        win.Show();
        var cover = DemoCover();
        Settings.Current.Animations = false;          // a faixa ao vivo aparece pronta, sem esperar quadros
        const long Big = 1_288_490_189;               // 1,2 GB
        BitmapSource Take(Action<DownloadDot> pose)
        {
            const double wide = 380, high = 64;
            bool floating = Settings.Current.Style == IslandStyle.Floating;
            win.ShotPill();              // a troca de formato assenta no segundo desenho
            var (body, fill, rim) = win.ShotPill();
            var image = Shot.Rasterize((FrameworkElement)win.Content, win.Width, win.Height, scale);
            var (size, rest) = IslandWindow.MiniFit(Settings.Current.CollapsedHeight, floating);
            var room = DownloadDot.Room(size, rest);
            var dot = new DownloadDot();
            dot.Fit(size, rest, false); dot.Dress(fill, rim); pose(dot);
            dot.Measure(room); dot.Arrange(new Rect(room)); dot.UpdateLayout();
            double left = (wide - body.Width - rest - dot.Wide) / 2, wall = left + body.Width - (floating ? 0 : HitRegion.Ear(body.Height)), top = floating ? 10 : 0;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(back, null, new Rect(0, 0, wide, high));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, wide, high)));
                dc.DrawImage(Shot.Rasterize(dot, room.Width, room.Height, scale), new Rect(wall - size / 2, top + (body.Height - room.Height) / 2 - (floating ? 0 : 1), room.Width, room.Height));
                dc.DrawImage(image, new Rect(left - body.X, top - body.Y, win.Width, win.Height));
            }
            var crop = new RenderTargetBitmap((int)Math.Ceiling(wide * scale), (int)Math.Ceiling(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            crop.Render(dv);
            crop.Freeze();
            return crop;
        }
        static string At(string name, double t) => string.Create(CultureInfo.InvariantCulture, $"{name} {t:0.00} s");
        var kinds = new List<(BitmapSource, string)>();
        foreach (var style in new[] { IslandStyle.Floating, IslandStyle.Classic })
        {
            Settings.Current.Style = style; Settings.Apply();
            string name = style == IslandStyle.Floating ? "flutuante" : "clássico";
            foreach (string with in new[] { "sozinha", "com música", "com timer", "música e timer" })
            {
                Svc.Media.Fixture(with.Contains("música") ? "Faixa de exemplo" : "", with.Contains("música") ? cover : null);
                if (with.Contains("timer")) Svc.Focus.TimerBegin(12); else Svc.Focus.Timer.Clear();
                kinds.Add((Take(d => d.Shot(.42, false, 0, Big)), $"{name} {with}"));
                kinds.Add((Take(d => d.Shot(null, false, 88_300_000, 0)), $"{name} {with}, sem tamanho"));
                kinds.Add((Take(d => d.Shot(.99, true, 0, Big)), $"{name} {with}, pronto"));
            }
        }
        Settings.Current.Style = IslandStyle.Floating;
        foreach (double tall in new[] { 26d, 44 })
        {
            Settings.Current.CollapsedHeight = tall; Settings.Apply();
            kinds.Add((Take(d => d.Shot(.42, false, 0, Big)), $"altura {tall}"));
            kinds.Add((Take(d => d.Shot(null, false, 88_300_000, 0)), $"altura {tall}, sem tamanho"));
            kinds.Add((Take(d => d.Shot(.99, true, 0, Big)), $"altura {tall}, pronto"));
        }
        Settings.Current.CollapsedHeight = new AppSettings().CollapsedHeight;
        Shot.ContactSheet(kinds, Path.Combine(dir, "download-estados.png"), 760, 3, Colors.White);
        Settings.Current.Style = IslandStyle.Floating; Settings.Apply();
        Svc.Focus.Timer.Clear(); Svc.Media.Fixture("Faixa de exemplo", cover);
        var frames = new List<(BitmapSource, string)>();
        foreach (double t in new[] { .04, .1, .16, .22, .26, .29, .32, .36, .42, .5, .6, .7 }) frames.Add((Take(d => d.Shot(.05, false, 0, Big, t)), At("saindo", t)));
        foreach (double p in new[] { .01, .09, .5, .87, .99 }) frames.Add((Take(d => d.Shot(p, false, 0, Big)), $"{p:P0}"));
        foreach (double t in new[] { .05, .15, .3 }) frames.Add((Take(d => d.Shot(1, true, 0, Big, doneFor: t)), At("pronto", t)));
        foreach (double t in new[] { .06, .12, .18, .24, .3, .36, .4 }) frames.Add((Take(d => d.Shot(1, true, 0, Big, t, true)), At("voltando", t)));
        Shot.ContactSheet(frames, Path.Combine(dir, "download-quadros.png"), 760, 3, Colors.White);
        win.Close();
        return dir;
    }

    /// <summary>Um arquivo que cresce numa pasta temporária, com a ilha de verdade na tela. Não mexe no mouse nem no foco.</summary>
    async void RunDownloadLive(string dir)
    {
        int code = 1;
        string folder = Path.Combine(Path.GetTempPath(), "tzorbity-download-" + Environment.ProcessId);
        try
        {
            Directory.CreateDirectory(dir); Directory.CreateDirectory(folder);
            Settings.Current.WatchDownloads = Settings.Current.ShowDownloadProgress = true;
            Settings.Current.DownloadsPath = folder;
            Settings.Apply();
            Svc.Files.Start();
            const int full = 4_000_000;
            Svc.Downloads.SizeOf = _ => full;
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(2200);
            int sinks = MotionHost.SinksCount;
            bool ok = true;
            void Check(bool good, string what) { ok &= good; Console.WriteLine((good ? "ok  " : "FALHOU") + " " + what); }
            Check(win.LiveDot == null, "sem download não há mini ilha");
            IntPtr handle = new WindowInteropHelper(win).Handle;
            string temp = Path.Combine(folder, "video.mp4.crdownload");
            var piece = new byte[full / 20];
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                for (int i = 0; i < 16; i++)
                {
                    file.Write(piece); file.Flush();
                    if (i == 3) { MotionStats.Reset(); }
                    if (i is 6 or 14) { int k = i; await Task.Run(() => Shot.CaptureArea(handle, dir, $"vivo-{k:00}", 60)); }
                    if (i == 9)
                    {
                        Check(win.LiveDot is { Said.Length: > 0 }, $"mini ilha com a porcentagem: {win.LiveDot?.Said}");
                        win.ShotOpen(true); await Task.Delay(500);
                        Check(win.LiveDot == null, "some com a ilha aberta");
                        win.ShotOpen(false); await Task.Delay(1200);
                        Check(win.LiveDot != null, "volta ao recolher");
                    }
                    await Task.Delay(300);
                }
            }
            double shown = win.LiveDot?.Level ?? 0;
            Check(shown is > .7 and < .85, string.Create(CultureInfo.InvariantCulture, $"o anel acompanha o arquivo ({shown:0.00} de 0.80)"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{MotionStats.Frames} quadros · p95 {MotionStats.Percentile(.95):0.0} ms"));
            File.Move(temp, temp[..^11]);
            var end = Stopwatch.StartNew();
            while (end.ElapsedMilliseconds < 2500 && win.LiveDot is not { Level: > .999 }) await Task.Delay(30);
            await Task.Delay(300);
            await Task.Run(() => Shot.CaptureArea(handle, dir, "vivo-pronto", 60));
            Check(win.LiveDot is { Level: > .999, Leaving: false }, "termina com o anel cheio, antes do aviso");
            await Task.Delay(1400);
            await Task.Run(() => Shot.CaptureArea(handle, dir, "vivo-aviso", 60));
            await Task.Delay(9000);
            Check(win.LiveDot == null, "some depois de pronto");
            Check(MotionHost.SinksCount <= sinks, $"voltou ao repouso ({sinks} → {MotionHost.SinksCount}: {MotionHost.Active})");
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        try { Directory.Delete(folder, true); } catch (IOException) { }
        ExitHarness(code);
    }

    static string RunBannerSheet(string dir, double scale)
    {
        Directory.CreateDirectory(dir);
        SystemMotion.Reduced = false;
        var back = new LinearGradientBrush(Color.FromRgb(0x3A, 0x3D, 0x46), Color.FromRgb(0x20, 0x22, 0x28), 60);
        back.Freeze();
        var win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        win.Show();
        double tall = 112;
        BitmapSource Take()
        {
            win.UpdateLayout();
            var root = (FrameworkElement)win.Content;
            var image = Shot.Rasterize(root, win.Width, win.Height, scale);
            const double wide = 560;
            double high = tall;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(back, null, new Rect(0, 0, wide, high));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, wide, high)));
                dc.DrawImage(image, new Rect((wide - win.Width) / 2, 0, win.Width, win.Height));
            }
            var crop = new RenderTargetBitmap((int)Math.Ceiling(wide * scale), (int)Math.Ceiling(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            crop.Render(dv);
            crop.Freeze();
            return crop;
        }
        static string At(string name, double t) => string.Create(CultureInfo.InvariantCulture, $"{name} {t:0.00} s");
        var frames = new List<(BitmapSource, string)>();
        foreach (double t in new[] { .03, .08, .16, .24, .32, .38, .42, .46, .52, .6, .7, .82, .95, 1.1, 1.3, 1.6 })
        { win.ShotBanner(Demo.Notice(0), t); frames.Add((Take(), At("entrada", t))); }
        foreach (double left in new[] { .75, .4, .12 })
        { win.ShotBanner(Demo.Notice(0), 1.7, left); frames.Add((Take(), At("resta", left))); }
        foreach (double t in new[] { .04, .08, .14, .22, .35 })
        { win.ShotBanner(Demo.Notice(0), 1.7 + t, .02, 1.7); frames.Add((Take(), At("saída", t))); }
        Shot.ContactSheet(frames, Path.Combine(dir, "balao-quadros.png"), 560, 3, Colors.White);
        var kinds = new List<(BitmapSource, string)>();
        tall = 182;          // cabe a resposta longa do Orb
        for (int i = 0; i < Demo.NoticeCount; i++)
        { win.ShotBanner(Demo.Notice(i), 1.7, .8); kinds.Add((Take(), Demo.Notice(i).Source)); }
        Shot.ContactSheet(kinds, Path.Combine(dir, "balao-origens.png"), 560, 2, Colors.White);
        kinds.Clear(); tall = 130;
        foreach (var one in Demo.AppNotices()) { win.ShotBanner(one, 1.7, .8); kinds.Add((Take(), one.Icon?.Result == null ? one.Source + ": sem ícone" : one.Source)); }
        Shot.ContactSheet(kinds, Path.Combine(dir, "balao-apps.png"), 560, 2, Colors.White);
        // A resposta de uma mensagem, em cada ponto.
        tall = 262;
        var replies = new List<(BitmapSource, string)>();
        void Reply(string name, ReplyStage stage, string typed, string note = "", IReadOnlyList<string>? options = null, bool app = false, double t = -1, ReplyStage from = ReplyStage.Ask)
        { win.ShotReply(stage, typed, note, options, app, t, from); replies.Add((Take(), name)); }
        const string said = "Ficou ótimo! Te ligo depois do almoço";
        Reply("pergunta", ReplyStage.Ask, "");
        Reply("campo vazio", ReplyStage.Write, "");
        Reply("escrevendo", ReplyStage.Write, said);
        Reply("texto longo", ReplyStage.Write, "Ficou ótimo! Só mudaria o espaço entre os cartões da primeira tela, que ainda está apertado. Te mando os detalhes depois do almoço, pode ser?");
        Reply("enviando", ReplyStage.Sending, said, t: .6, from: ReplyStage.Write);
        Reply("enviada", ReplyStage.Sent, said, "Enviada");
        Reply("mais de um", ReplyStage.Choose, said, "Qual Marina?", new[] { "Marina Costa", "Marina Trabalho" });
        Reply("não achou", ReplyStage.Failed, said, "Não achei Marina Costa na busca do WhatsApp. Nada foi enviado.", app: true);
        Reply("falhou", ReplyStage.Failed, said, "Não consegui enviar. O WhatsApp não mostrou a tela de envio. Nada foi enviado.");
        Shot.ContactSheet(replies, Path.Combine(dir, "balao-resposta.png"), 560, 3, Colors.White);
        // Com a foto de quem escreveu, no lugar das iniciais (a foto é um desenho).
        replies.Clear();
        var plain = Demo.Message;
        InboxItem With(Task<ImageSource?>? photo) => new() { Source = plain.Source, Title = plain.Title, Text = plain.Text, Reply = plain.Reply, Sample = true, Photo = photo };
        win.ShotBanner(plain, 1.7); replies.Add((Take(), "sem foto"));
        win.ShotBanner(With(Task.FromResult<ImageSource?>(Demo.Portrait())), 1.7); replies.Add((Take(), "com foto"));
        Shot.ContactSheet(replies, Path.Combine(dir, "balao-foto.png"), 560, 2, Colors.White);
        // E o movimento, quadro a quadro.
        replies.Clear(); tall = 200;
        foreach (double t in new[] { .02, .08, .16, .26, .38, .44, .5, .56, .64, .74, .8, .86, .9, .94, 1, 1.1 })
        { win.ShotBanner(Demo.Message, BannerIntro.Impact + t); replies.Add((Take(), At("chega", t))); }
        foreach (double t in new[] { .04, .09, .14, .18, .24, .3, .38, .46, .52, .55, .58, .62, .7, .9 }) Reply(At("sim", t), ReplyStage.Write, "", t: t);
        foreach (double t in new[] { .03, .07, .11, .15, .2, .26, .34, .7 }) Reply(At("envia", t), ReplyStage.Sending, said, t: t, from: ReplyStage.Write);
        foreach (double t in new[] { .03, .12, .22, .34 }) Reply(At("enviada", t), ReplyStage.Sent, said, "Enviada", t: t, from: ReplyStage.Sending);
        foreach (double t in new[] { .06, .2, .4, .48, .52, .6 }) Reply(At("falha", t), ReplyStage.Failed, said, "Não consegui enviar.", t: t, from: ReplyStage.Sending);
        Shot.ContactSheet(replies, Path.Combine(dir, "balao-resposta-quadros.png"), 560, 4, Colors.White);
        // O Orb bisbilhotando.
        replies.Clear();
        void Spy(string name, string typed, double born, OrbAct act = OrbAct.None, double at = 0, ReplyStage stage = ReplyStage.Write, string note = "")
        { win.ShotReply(stage, typed, note); win.Chat.Box.CaretIndex = typed.Length; win.Chat.Spy.Shot(born, act, at); replies.Add((Take(), name)); }
        foreach (double t in new[] { .1, .2, .6, 1.02, 1.1, 1.3 }) Spy(At("espia", t), "", t);
        Spy("vazio", "", 9); Spy("uma letra", "O", 9); Spy("lendo", said, 9, OrbAct.Read, .3); Spy("lendo", said, 9, OrbAct.Read, .8);
        Spy("texto longo", "Ficou ótimo! Só mudaria o espaço entre os cartões da primeira tela, que ainda está apertado. Te mando os detalhes depois do almoço, pode ser?", 9);
        foreach (double t in new[] { .13, .6, 1, 1.55 }) Spy(At("disfarça", t), said, 9, OrbAct.Innocent, t);
        foreach (double t in new[] { .24, .4 }) Spy(At("ri", t), "Morri kkkkk", 9, OrbAct.Giggle, t);
        Spy("pergunta", "Amanhã às 10?", 9, OrbAct.Curious, .8); Spy("apagou tudo", "", 9, OrbAct.Confused, .7);
        Spy("enviada", said, 9, OrbAct.Cheer, .35, ReplyStage.Sent, "Enviada"); Spy("enviada", said, 9, OrbAct.Cheer, 1.6, ReplyStage.Sent, "Enviada");
        Spy("falhou", said, 9, OrbAct.Refuse, .4, ReplyStage.Failed, "Não consegui enviar.");
        Shot.ContactSheet(replies, Path.Combine(dir, "balao-orb.png"), 560, 4, Colors.White);
        win.Close();
        return Path.Combine(dir, "balao-quadros.png");
    }

    /// <summary>--orb --cost: só o gasto do Orb em cena, em % de um núcleo, separado por thread. Com --software, sem placa de vídeo.</summary>
    async void RunOrbCost()
    {
        int code = 0;
        try
        {
            Settings.Current.BannerSeconds = 2;
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1800);
            using var self = Process.GetCurrentProcess();
            Dictionary<int, double> Threads()
            {
                self.Refresh();
                var all = new Dictionary<int, double>();
                foreach (ProcessThread t in self.Threads) try { all[t.Id] = t.TotalProcessorTime.TotalMilliseconds; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                return all;
            }
            foreach (var (mood, name) in new[] { (OrbMood.Waiting, "esperando"), (OrbMood.Hearing, "ouvindo"), (OrbMood.Working, "enviando") })
            {
                double Voice(double s) => mood == OrbMood.Hearing ? .5 + .5 * Math.Sin(s * 7) * Math.Sin(s * 2.3) : 0;
                Svc.Orb.Fixture(mood, Voice(0), "Enviando para Marina", "\"oi, tudo bem?\"");
                win.ShowBanner(new InboxItem { Source = "Orb", Title = "Orb", Text = "", Action = "orb" });
                await Task.Delay(1600);
                var before = Threads();
                double cpu = self.TotalProcessorTime.TotalMilliseconds;
                MotionStats.Reset();
                var t = Stopwatch.StartNew();
                while (t.ElapsedMilliseconds < 3000) { Svc.Orb.Fixture(mood, Voice(t.Elapsed.TotalSeconds), "Enviando para Marina", "\"oi, tudo bem?\""); await Task.Delay(50); }
                double ms = t.ElapsedMilliseconds;
                var top = Threads().Select(p => p.Value - before.GetValueOrDefault(p.Key)).OrderByDescending(v => v).Take(3).Select(v => (v / ms * 100).ToString("0", CultureInfo.InvariantCulture));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {(self.TotalProcessorTime.TotalMilliseconds - cpu) / ms * 100:0}% (threads {string.Join(" + ", top)}) · {MotionStats.Frames / ms * 1000:0} quadros/s · p95 {MotionStats.Percentile(.95):0.0} ms · trabalho p95 {MotionStats.WorkPercentile(.95):0.00} ms"));
            }
            win.Close();
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
        ExitHarness(code);
    }

    /// <summary>--orb --live: o Orb na tela de verdade, com voz de mentira e sem microfone: ritmo, processador e se tudo se apaga no fim.</summary>
    async void RunOrbLive(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            Settings.Current.BannerSeconds = 2;
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(2500);
            int sinks = MotionHost.SinksCount;
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine((good ? "ok     " : "FALHOU ") + what); }
            var self = System.Diagnostics.Process.GetCurrentProcess();
            async Task Scene(OrbMood mood, Func<double, double> voice, string title, string text, string name)
            {
                Svc.Orb.Fixture(mood, voice(0), title, text);
                win.ShowBanner(new InboxItem { Source = "Orb", Title = title, Text = text, Action = "orb" });
                await Task.Delay(900);
                self.Refresh();
                var cpu = self.TotalProcessorTime;
                MotionStats.Reset();
                var t = System.Diagnostics.Stopwatch.StartNew();
                while (t.ElapsedMilliseconds < 3000) { Svc.Orb.Fixture(mood, voice(t.Elapsed.TotalSeconds), title, text); await Task.Delay(50); }
                self.Refresh();
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {MotionStats.Frames / t.Elapsed.TotalSeconds:0} quadros/s · p95 {MotionStats.Percentile(.95):0.0} ms · pior {MotionStats.Percentile(1):0.0} ms · processador {(self.TotalProcessorTime - cpu).TotalMilliseconds / t.ElapsedMilliseconds * 100:0}% de um núcleo"));
                Say(win.AuraShown, "aura na tela: " + name);
                await Task.Run(() => Shot.CaptureArea(win.AuraHandle, dir, "orb-vivo-" + name, 0));
            }
            // A chegada, do chamado aos olhos abertos: é o trecho mais pesado.
            Svc.Orb.Fixture(OrbMood.Waiting, 0, "Pode falar", "Fale com calma. Eu espero você terminar.");
            win.ShowBanner(new InboxItem { Source = "Orb", Title = "Pode falar", Text = "Fale com calma. Eu espero você terminar.", Action = "orb" });
            self.Refresh();
            var born = self.TotalProcessorTime;
            MotionStats.Reset();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Task.Delay(1500);
            self.Refresh();
            double pace = MotionStats.Frames / clock.Elapsed.TotalSeconds;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"chegada: {pace:0} quadros/s · p95 {MotionStats.Percentile(.95):0.0} ms · processador {(self.TotalProcessorTime - born).TotalMilliseconds / clock.ElapsedMilliseconds * 100:0}% de um núcleo"));
            Say(pace > 45, "a chegada corre sem engasgar");
            await Scene(OrbMood.Waiting, _ => 0, "Pode falar", "Fale com calma. Eu espero você terminar.", "esperando");
            await Scene(OrbMood.Hearing, s => .5 + .5 * Math.Sin(s * 7) * Math.Sin(s * 2.3), "Pode falar", "", "ouvindo");
            await Scene(OrbMood.Thinking, _ => 0, "Pensando", "", "pensando");
            await Scene(OrbMood.Working, _ => 0, "Enviando para Marina", "\"oi, tudo bem? já tô saindo\"", "enviando");
            // O envio como ele é: a contagem troca a legenda a cada segundo, e as luzes não podem parar por isso.
            MotionStats.Reset();
            for (int left = 4; left > 0; left--)
            {
                Svc.Orb.Fixture(OrbMood.Working, 0, $"Enviando para Marina em {left} s", "\"oi, tudo bem? já tô saindo\" Diga \"cancelar\" para desistir.");
                await Task.Delay(1000);
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"contagem do envio: p95 {MotionStats.Percentile(.95):0.0} ms · pior {MotionStats.Percentile(1):0.0} ms · acima de 20 ms: {MotionStats.LongFrames} de {MotionStats.Frames}"));
            Say(MotionStats.Percentile(.95) < 25, "a contagem não trava as luzes do envio");
            await Scene(OrbMood.Answering, _ => 0, "Mensagem enviada para Marina", "Enviei \"oi, tudo bem? já tô saindo\" para Marina.", "resposta");
            // Um aviso comum não toma o lugar do Orb, e com a ilha recolhida o balão dele volta.
            win.ShowBanner(new InboxItem { Source = "WhatsApp", Title = "Aviso", Text = "de outro app", Action = "" });
            Say(win.OrbShown, "aviso de outro app não toma o lugar do Orb");
            win.Collapse();
            Svc.Orb.Fixture(OrbMood.Waiting, 0, "Ouvindo", "Quer mais alguma coisa? Se não, diga \"dispensar\".");
            await Task.Delay(500);
            Say(win.OrbShown, "ouvindo de novo, o balão com os olhos está na tela");
            Svc.Orb.Fixture(OrbMood.None, 0, "Brilho em 35%", "Tela interna");
            win.ShowBanner(new InboxItem { Source = "Orb", Title = "Brilho em 35%", Text = "Tela interna", Action = "orb" });
            await Task.Delay(1400);
            Say(!win.AuraShown, "a aura se apaga quando a resposta chega");
            await Task.Delay(3500);
            Say(MotionHost.SinksCount <= sinks, $"voltou ao repouso ({sinks} → {MotionHost.SinksCount}: {MotionHost.Active})");
            Svc.Orb.Fixture(OrbMood.Waiting, 0, "Pode falar", "");
            win.ShowBanner(new InboxItem { Source = "Orb", Title = "Pode falar", Text = "", Action = "orb" });
            await Task.Delay(700);
            Svc.Orb.Fixture(OrbMood.None, 0, "", "");
            await Task.Delay(2200);
            Say(!win.AuraShown && MotionHost.SinksCount <= sinks, "desistir recolhe a ilha e apaga a aura");
            win.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); }
        ExitHarness(code);
    }

    static string RunOrbSheet(string dir, double scale)
    {
        Directory.CreateDirectory(dir);
        SystemMotion.Reduced = false;
        var dark = new LinearGradientBrush(Color.FromRgb(0x23, 0x26, 0x2E), Color.FromRgb(0x12, 0x14, 0x19), 60);
        var light = new LinearGradientBrush(Color.FromRgb(0xE8, 0xEC, 0xF2), Color.FromRgb(0xC4, 0xCC, 0xD8), 60);
        dark.Freeze(); light.Freeze();
        const string hint = "Fale com calma. Eu espero você terminar.";
        var frames = new List<(BitmapSource, string)>();
        foreach (var style in new[] { IslandStyle.Floating, IslandStyle.Classic })
        {
            Settings.Current.Style = style;
            var win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            win.Show();
            void Take(string name, Brush back)
            {
                win.UpdateLayout();
                var image = Shot.Rasterize((FrameworkElement)win.Content, win.Width, win.Height, scale);
                const double wide = 640, high = 270;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(back, null, new Rect(0, 0, wide, high));
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, wide, high)));
                    dc.DrawImage(image, new Rect((wide - win.Width) / 2, 0, win.Width, win.Height));
                }
                var crop = new RenderTargetBitmap((int)(wide * scale), (int)(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                crop.Render(dv);
                crop.Freeze();
                frames.Add((crop, (style == IslandStyle.Classic ? "clássico, " : "") + name));
            }
            foreach (double t in style == IslandStyle.Floating ? new[] { .12, .26, .38, .44, .52, .6, .66, .74, .9, 2 } : new[] { .3, .46, .64, 2 })
            { win.ShotOrb(OrbMood.Waiting, 0, "Pode falar", hint, t); Take(string.Create(CultureInfo.InvariantCulture, $"chamado {t:0.00} s"), dark); }
            foreach (double v in style == IslandStyle.Floating ? new[] { .15, .6, 1 } : new[] { .8 })
            { win.ShotOrb(OrbMood.Hearing, v, "", "", 1.5); Take(string.Create(CultureInfo.InvariantCulture, $"ouvindo, voz {v:0.0}"), v == .6 ? light : dark); }
            win.ShotOrb(OrbMood.Thinking, 0, "Pensando", "", 1.3); Take("pensando", dark);
            win.ShotOrb(OrbMood.Working, 0, "Enviando para Marina em 4 s", "\"oi, tudo bem? já tô saindo\" Diga \"cancelar\" para desistir.", 1.6); Take("enviando", dark);
            foreach (double at in new[] { .3, .8, 1.35 }) { win.ShotOrb(OrbMood.Answering, 0, "Mensagem enviada para Marina", "Enviei \"oi, tudo bem? já tô saindo\" para Marina.", at, act: OrbAct.Cheer); Take($"comemora {at:0.00} s", dark); }
            foreach (double at in new[] { .6, 1, 1.8 }) { win.ShotOrb(OrbMood.Waiting, 0, "Não entendi", "Pode repetir?", at, act: OrbAct.Confused); Take($"confuso {at:0.00} s", dark); }
            win.ShotReply(ReplyStage.Write, "Oi, tudo"); win.ShotOrb(OrbMood.Waiting, 0, "Não entendi", "Pode repetir?", 1.8, over: true); Take("no meio de uma resposta", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Foi \"próxima música\"?", "Diga \"sim\" ou repita o pedido.", 1.8); Take("palpite", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Não entendi", "Tente uma frase curta, como \"enviar mensagem\" ou \"pausar a música\".", 1.8); Take("sem IA", light);
            win.ShotOrb(OrbMood.Answering, 0, "Brilho em 60%", "", .32, act: OrbAct.Proud); Take("feito", dark);
            win.ShotOrb(OrbMood.Answering, 0, "Não achei Marina no WhatsApp", "Escreva o nome como está lá.", .5, act: OrbAct.Refuse); Take("não deu certo", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Me chamou?", "Pode falar.", .9, act: OrbAct.Curious); Take("curioso", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Ouvindo", "Quer mais alguma coisa? Se não, diga \"dispensar\".", 2); Take("mais alguma coisa?", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Ouvindo", "Quer mais alguma coisa? Se não, diga \"dispensar\".", 2.6, drowsy: .85); Take("com sono", dark);
            win.ShotOrb(OrbMood.Working, 0, "Enviando para Marina em 4 s", "\"Lista de compras:\n- arroz\n- feijão\n- café\"\nDiga \"cancelar\" para desistir.", 1.6); Take("lista", dark);
            win.ShotOrb(OrbMood.Waiting, 0, "Diga \"E aí, Orb\"", "3 de 6. De novo.", 2); Take("aprendendo a voz", light);
            win.ShotOrb(OrbMood.Answering, 0, "Orb", "Santos Dumont foi um inventor brasileiro, pioneiro da aviação. Em 1906, em Paris, voou com o 14-Bis, o primeiro avião a decolar por meios próprios diante do público. Também popularizou o relógio de pulso.", 1.5); Take("resposta longa", light);
            if (style == IslandStyle.Classic) { win.Close(); continue; }
            win.ShotOrb(OrbMood.Thinking, 0, "Pensando", "", 1.9); Take("pensando, depois", light);
            foreach (double t in new[] { .1, .25, .45 })
            { win.ShotOrb(OrbMood.Thinking, 0, "Pensando", "", 1, OrbMood.None, t); Take(string.Create(CultureInfo.InvariantCulture, $"fim {t:0.00} s"), dark); }
            win.Close();
        }
        string path = Path.Combine(dir, "orb-quadros.png");
        Shot.ContactSheet(frames, path, 640, 3, Colors.White);
        return path;
    }

    async void RunDpiMatrix(Shot.Args shot)
    {
        var lines = new List<string>
        {
            $"matriz de DPI · estado {shot.State}{(shot.Page != null ? " · página " + shot.Page : "")} · tamanhos 150x36 / 660x240 · offscreen"
        };
        int failures = 0;
        try
        {
            foreach (var dpi in Shot.Args.Dpis)
                foreach (var style in new[] { IslandStyle.Floating, IslandStyle.Classic })
                {
                    Settings.Current.Style = style;
                    Settings.Current.CollapsedWidth = 150; Settings.Current.CollapsedHeight = 36;
                    Settings.Current.ExpandedWidth = AppSettings.DefaultExpandedWidth; Settings.Current.ExpandedHeight = AppSettings.DefaultExpandedHeight;
                    string mode = style == IslandStyle.Floating ? "flutuante" : "classico";
                    // Fora da tela: a janela existe para o WPF medir e desenhar no RenderTargetBitmap, mas
                    // nenhum caso da matriz pisca no monitor de quem está usando o app.
                    var win = new IslandWindow { RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
                    win.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);   // layout pronto antes de medir
                    if (shot.Page != null) win.ShotPage(shot.Page);
                    win.ApplyShotState(shot.State);
                    win.UpdateLayout();
                    string name = $"dpi{dpi}-{mode}-{shot.State}{(shot.Page != null ? "-" + shot.Page : "")}";
                    double scale = dpi / 100.0;
                    var path = Shot.Save((FrameworkElement)win.Content, win.Width, win.Height, shot.Dir, name, scale);
                    var (pw, ph) = Shot.PixelSize(win.Width, win.Height, scale);
                    var info = Shot.Inspect(path);
                    // Fundo transparente = a janela foi criada mas nada foi desenhado: o arquivo existir não prova nada.
                    // Como no smoke, a área reservada para expandir não entra na meta da pílula.
                    double pillPixels = Settings.Current.CollapsedWidth * Settings.Current.CollapsedHeight * scale * scale;
                    bool pill = shot.State == "collapsed" || shot.State.StartsWith("eyes", StringComparison.Ordinal);
                    bool painted = pill
                        ? pillPixels > 0 && info.Ink * info.Width * info.Height >= pillPixels * 0.5
                        : info.Ink >= 0.05;
                    bool ok = info.Width == pw && info.Height == ph && painted;
                    if (!ok) failures++;
                    lines.Add($"{dpi,3}% · {mode,-9} · {win.Width:0}x{win.Height:0} dip · {info.Width}x{info.Height} px (esperado {pw}x{ph}) · tinta {info.Ink:P0} · {Path.GetFileName(path)}{(ok ? "" : "  FALHOU")}");
                    win.Close();
                }
        }
        catch (Exception e) { Log.Write(e); lines.Add("erro: " + e.Message); failures++; }

        try { File.WriteAllLines(Path.Combine(shot.Dir, "dpi-report.txt"), lines); } catch (Exception e) { Log.Write(e); failures++; }
        foreach (var l in lines) Log.Write("shot: " + l);
        if (failures > 0) Log.Write($"shot: matriz falhou em {failures} caso(s)");
        // Código de saída explícito: é o que o workflow lê. O Main gerado pelo WPF é void, então
        // Shutdown() sempre sairia com 0 e a matriz nunca falharia no CI.
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// "O app abre": o caso que faltava. Instancia IslandWindow em RenderOnly nos estados recolhido e expandido,
    /// nos dois estilos, e reprova em QUALQUER exceção — a última release quebrou justamente ao construir a janela,
    /// e a matriz de DPI só olhava se o PNG saía branco. Roda no CI (<c>--smoke</c>) e não abre nada no desktop.
    /// </summary>
    async void RunSmoke()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var lines = new List<string> { "smoke: a ilha abre (RenderOnly) em recolhido e expandido" };
        int failures = 0;
        string dir = Path.Combine(Path.GetTempPath(), "tzsmoke-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var state in new[] { "collapsed", "expanded" })
                foreach (var style in new[] { IslandStyle.Floating, IslandStyle.Classic })
                {
                    string mode = style == IslandStyle.Floating ? "flutuante" : "classico";
                    try
                    {
                        Settings.Current.Style = style;
                        var win = new IslandWindow { RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
                        win.Show();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        win.ApplyShotState(state);
                        win.UpdateLayout();
                        string path = Shot.Save((FrameworkElement)win.Content, win.Width, win.Height, dir, $"smoke-{state}-{mode}", 1);
                        var info = Shot.Inspect(path);
                        // O bitmap inclui o espaço reservado para expandir, mesmo com a pílula recolhida.
                        var s = Settings.Current;
                        double area = state == "collapsed" ? s.CollapsedWidth * s.CollapsedHeight
                                                           : s.ExpandedWidth * s.ExpandedHeight;
                        bool dpiV2 = Native.IsPerMonitorV2(new WindowInteropHelper(win).Handle);
                        bool ok = dpiV2 && win.Content != null && info.Width > 0 && info.Height > 0 && area > 0
                            && info.Ink * info.Width * info.Height >= area * 0.5;
                        if (!ok) failures++;
                        lines.Add($"  {(ok ? "ok  " : "FALHOU")} {state} {mode} · {info.Width}x{info.Height} · tinta {info.Ink:P0} · DPI PerMonitorV2={dpiV2}");
                        win.Close();
                    }
                    catch (Exception e)
                    {
                        failures++;
                        lines.Add($"  FALHOU {state} {mode} · {e.GetType().Name}: {e.Message}");
                        Log.Write(e);
                    }
                }
        }
        catch (Exception e) { failures++; lines.Add("  FALHOU: " + e.Message); Log.Write(e); }
        finally { try { Directory.Delete(dir, true); } catch { } }
        try { foreach (var l in lines) Console.WriteLine(l); } catch { }
        try { WriteToolReport("smoke.txt", string.Join(Environment.NewLine, lines)); } catch { }
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Estabilidade (dev, offscreen): repete a volta completa pela ilha — páginas, estados, dois estilos e três
    /// temas — e compara handles GDI/USER, heap gerenciado e erros contra a amostra depois do aquecimento. Um
    /// vazamento por rodada aparece como crescimento contínuo; passa da folga, sai com código 1 (Core/Soak.cs).
    /// <c>--soak [N]</c> define as rodadas (padrão 3). Roda no CI.
    /// </summary>
    async void RunSoak(string[] args)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int rounds = 3;
        int si = Array.IndexOf(args, "--soak");
        if (si >= 0 && si + 1 < args.Length && int.TryParse(args[si + 1], out var n)) rounds = Math.Clamp(n, 2, 20);
        var lines = new List<string> { $"soak: {rounds} rodadas × 2 estilos × 3 temas × {Modules.All.Length} páginas · offscreen" };
        bool burst = args.Contains("--burst");
        bool stress = args.Contains("--stress");
        if (burst) lines.Add("  inversões, trocas rápidas e modo jogo simulado em cada rodada");
        if (stress) lines.Add("  estresse 11.2 no fim: 1000 inversões, todas as abas, aparência, avisos simultâneos e suspensão/retomada");
        int failures = 0;
        IslandWindow? win = null;
        try
        {
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
            win = new IslandWindow { RenderOnly = true, StressTransitions = burst || stress, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            win.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

            async Task SettleAsync()
            {
                var clock = Stopwatch.StartNew();
                while (!win.SoakSettled)
                {
                    if (clock.Elapsed.TotalSeconds > 5) throw new TimeoutException("A ilha não estabilizou em 5 s.");
                    await Task.Delay(16);
                }
            }

            async Task BurstAsync()
            {
                win.ShotPage("home");
                for (int j = 0; j < 5; j++)
                {
                    win.CycleToggle();
                    await Task.Delay(40);
                }
                await SettleAsync();
                win.CheckSoakState("home");
                foreach (string id in new[] { "media", "home", "media", "focus", "clipboard", "files", "clipboard" })
                {
                    win.ShowPage(id);
                    win.UpdateLayout();
                    win.CheckSoakState(id);
                    await Task.Delay(20);
                }

                var exit = Stopwatch.StartNew();
                while (!win.ShelfExitComplete)
                {
                    if (exit.Elapsed.TotalSeconds > 5) throw new TimeoutException("Arquivos permaneceu visível na Prateleira.");
                    await Task.Delay(16);
                }
                win.CheckSoakState("clipboard");
                // Ocultar durante a entrada e voltar antes de a animação acabar.
                var sample = new TrayFile { Path = "teste-de-visibilidade.txt" };
                Svc.Files.Items.Add(sample);
                try
                {
                    win.ShowPage("files");
                    win.CheckSoakState("files");
                    win.Visibility = Visibility.Hidden;
                    win.CheckSoakState("files", false);
                    win.Visibility = Visibility.Visible;
                    win.CheckSoakState("files");
                    win.ApplyShotState("collapsed");
                    win.CheckSoakState(null);
                    win.ApplyShotState("expanded");
                    win.CheckSoakState("files");
                }
                finally
                {
                    win.Visibility = Visibility.Visible;
                    Svc.Files.Items.Remove(sample);
                }
                win.ShowPage("home");
                win.UpdateLayout();
                win.CheckSoakState("home");

                var settings = Settings.Current;
                var enabled = settings.GameMode;
                var actions = settings.GameDefaultActions;
                try
                {
                    settings.GameMode = true;
                    settings.GameDefaultActions = GameActions.QuietAnimations | GameActions.HideEyes;
                    Game.Evaluate(true, Guid.NewGuid().ToString("N"));
                    if (!Game.QuietAnimations || !Game.HideEyes) throw new InvalidOperationException("Modo jogo não ativado.");
                    win.Visibility = Visibility.Hidden;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    win.CheckSoakState("home", false);
                }
                finally
                {
                    win.Visibility = Visibility.Visible;
                    Game.Evaluate(false, "");
                    settings.GameMode = enabled;
                    settings.GameDefaultActions = actions;
                }
                if (Game.Active) throw new InvalidOperationException("Modo jogo não encerrado.");
                win.CheckSoakState("home");
                win.CycleToggle();
                await SettleAsync();
                win.CheckSoakState(null);
            }

            // Na saída de erro e na hora: um teste parado precisa dizer em que etapa parou.
            static void Stage(string at) => Console.Error.WriteLine($"{DateTime.Now:HH:mm:ss} {at}");

            async Task StressAsync()
            {
                Stage("estresse: inversões");
                win.ApplyShotState("collapsed");
                await SettleAsync();
                win.CheckSoakState(null);

                // 1) 1000 inversões em voo (12 ms entre cada; a cada 100 assenta e confere o estado).
                win.ShotPage("home");
                for (int i = 0; i < 1000; i++)
                {
                    win.CycleToggle();
                    await Task.Delay(12);
                    if ((i + 1) % 100 == 0)
                    {
                        await SettleAsync();
                        win.CheckSoakState(null);
                    }
                }

                Stage("estresse: avisos");
                // 2) Avisos simultâneos com a ilha recolhida: banner, fila de 200 e Não perturbar retendo e entregando.
                // O bloco é hermético: força banners ligados e DND desligado mesmo sem `--defaults`, para um perfil
                // com Não perturbar manual ou banners desligados não reprovar o estresse sem defeito real.
                double bannerSeconds = Settings.Current.BannerSeconds;
                bool dnd = Settings.Current.ManualDnd, focusDnd = Settings.Current.FocusDnd, micDnd = Settings.Current.MicDnd;
                bool bannerEnabled = Settings.Current.BannerEnabled, sounds = Settings.Current.SoundsEnabled;
                try
                {
                    Settings.Current.SoundsEnabled = false;   // 80 avisos de estresse sem tocar alarme na máquina
                    Settings.Current.ManualDnd = false;
                    Settings.Current.FocusDnd = false;
                    Settings.Current.MicDnd = false;
                    Settings.Current.BannerEnabled = true;
                    Hub.ClearInbox();
                    Hub.EvaluateDnd();
                    var batch = Enumerable.Range(0, 80)
                        .Select(i => Task.Run(() => Hub.Notify("TzOrbity", "Estresse 11.2", $"Aviso {i} do teste de estresse", important: i % 10 == 0, banner: true)))
                        .ToArray();
                    await Task.WhenAll(batch);
                    if (Hub.Inbox.Count != 80) throw new InvalidOperationException($"Caixa de entrada: esperado 80 itens, veio {Hub.Inbox.Count}.");
                    Settings.Current.ManualDnd = true;
                    Hub.EvaluateDnd();
                    for (int i = 0; i < 20; i++) Hub.Notify("TzOrbity", "Estresse 11.2 (retido)", $"Retido {i}");
                    if (Hub.HeldCount != 20) throw new InvalidOperationException($"Avisos retidos: esperado 20, veio {Hub.HeldCount}.");
                }
                finally
                {
                    Settings.Current.ManualDnd = dnd;
                    Settings.Current.FocusDnd = focusDnd;
                    Settings.Current.MicDnd = micDnd;
                    Settings.Current.BannerEnabled = bannerEnabled;
                    Settings.Current.SoundsEnabled = sounds;
                    Hub.EvaluateDnd();
                }
                await Task.Delay(50);
                win.ApplyShotState("collapsed");
                await SettleAsync();
                win.CheckSoakState(null);

                Stage("estresse: abas");
                // 3) Trocas rápidas entre todas as abas, sem esperar a transição, em três voltas.
                var ids = Modules.Order().Where(Settings.Current.IsOn).ToList();
                win.ApplyShotState("expanded");
                string current = ids[0];
                for (int round = 0; round < 3; round++)
                    foreach (string id in ids)
                    {
                        win.ShowPage(id);
                        win.UpdateLayout();
                        current = id;
                        await Task.Delay(8);
                    }
                await SettleAsync();
                win.CheckSoakState(current);

                Stage("estresse: aparência");
                // 4) Mudanças consecutivas de aparência: estilo, tema, animação, intensidade e cor.
                var s = Settings.Current;
                var old = (s.Style, s.Look, s.IslandAnim, s.MotionIntensity, s.AccentId);
                var looks = new[] { IslandLook.LiquidGlass, IslandLook.DarkGlass, IslandLook.SolidBlack };
                var anims = AnimProfiles.All.Select(a => a.Item2).ToArray();
                var intensities = new[] { MotionIntensity.Discreet, MotionIntensity.Natural, MotionIntensity.Expressive };
                var accents = K.Accents.Select(a => a.Id).ToArray();
                try
                {
                    for (int i = 0; i < 30; i++)
                    {
                        s.Style = i % 2 == 0 ? IslandStyle.Floating : IslandStyle.Classic;
                        s.Look = looks[(i / 2) % looks.Length];
                        s.IslandAnim = anims[i % anims.Length];
                        s.MotionIntensity = intensities[(i / 3) % intensities.Length];
                        s.AccentId = K.SetAccent(accents[i % accents.Length]);
                        Settings.Apply(SettingsChange.Look | SettingsChange.Layout | SettingsChange.Motion);
                        win.UpdateLayout();
                        await Task.Delay(15);
                        if (i % 5 == 4)
                        {
                            win.CycleToggle();
                            await Task.Delay(30);
                            win.CycleToggle();
                            await Task.Delay(30);
                        }
                    }
                }
                finally
                {
                    s.Style = old.Style; s.Look = old.Look; s.IslandAnim = old.IslandAnim;
                    s.MotionIntensity = old.MotionIntensity; s.AccentId = K.SetAccent(old.AccentId);
                    Settings.Apply(SettingsChange.Look | SettingsChange.Layout | SettingsChange.Motion);
                    win.UpdateLayout();
                }
                await SettleAsync();
                win.CheckSoakState(current);

                Stage("estresse: suspensão");
                // 5) Suspensão/retomada simulada, com troca de aba e ocultar/mostrar entre cada ciclo.
                for (int i = 0; i < 10; i++)
                {
                    win.StressAsleep(true);
                    await Task.Delay(20);
                    win.Visibility = Visibility.Hidden;
                    await Task.Delay(20);
                    win.Visibility = Visibility.Visible;
                    win.StressAsleep(false);
                    current = ids[i % ids.Count];
                    win.ShowPage(current);
                    await Task.Delay(20);
                }
                await SettleAsync();
                win.CheckSoakState(current);
                win.ApplyShotState("collapsed");
                await SettleAsync();
                win.CheckSoakState(null);
                Stage("estresse: fim");
                lines.Add($"  estresse 11.2 concluído · banner {bannerSeconds:0.#}s · {ids.Count} abas · caixa {Hub.Inbox.Count} itens");
            }

            async Task PassAsync()
            {
                Stage("volta por todas as páginas");
                foreach (var style in new[] { IslandStyle.Floating, IslandStyle.Classic })
                {
                    Settings.Current.Style = style;
                    foreach (var look in new[] { IslandLook.LiquidGlass, IslandLook.DarkGlass, IslandLook.SolidBlack })
                    {
                        Settings.Current.Look = look;
                        Settings.Apply(SettingsChange.Look | SettingsChange.Layout);
                        win.UpdateLayout();
                        win.ApplyShotState("expanded");
                        foreach (var id in Modules.Order().ToList())
                        {
                            win.ShotPage(id);
                            if (id == "home") { win.ShotEdit(false); win.ShotEditEnd(); win.CheckSoakState(id); }     // o painel de widgets também entra e sai
                            win.CheckSoakState(id);
                            win.UpdateLayout();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        }
                        win.ApplyShotState("banner");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        win.ApplyShotState("collapsed");
                        win.UpdateLayout();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    }
                }
                if (burst) await BurstAsync();
            }

            async Task<Soak.Sample> SampleAsync()
            {
                Stage("medição");
                await Task.Delay(80);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                Perf.Sample();
                return new Soak.Sample(Perf.GdiHandles, Perf.UserHandles, GC.GetTotalMemory(true) / 1048576.0, Diagnostics.Errors);
            }

            // Aquecimento: a primeira volta reserva fontes, pincéis e o cache de páginas do app.
            await PassAsync();
            // O mixer enumera as sessões de áudio da máquina na primeira abertura e extrai os ícones dos apps pelo
            // shell; isso inicializa a lista de imagens do sistema (handles GDI/USER únicos do processo). Garantir
            // essa inicialização aqui impede que ela caia depois da linha de base e seja cobrada como vazamento.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Svc.Mixer.Refresh(devices: true);
                if (Svc.Mixer.HasDevice) break;
                await Task.Delay(100);
            }
            Svc.Mixer.WarmShellIcons();   // inicializa a lista de ícones do shell mesmo sem sessões de áudio no momento
            var baseline = await SampleAsync();
            lines.Add($"  aquecimento · GDI {baseline.Gdi} · USER {baseline.User} · heap {baseline.HeapMb:0.0} MB · erros {baseline.Errors} · privada {Perf.RamMb:0.0} MB");
            for (int r = 1; r <= rounds; r++)
            {
                await PassAsync();
                var end = await SampleAsync();
                var (ok, text) = Soak.Compare(baseline, end);
                if (!ok) failures++;
                lines.Add($"  rodada {r}/{rounds} · {text} · privada {Perf.RamMb:0.0} MB");
            }
            if (stress)
            {
                await StressAsync();
                var stressed = await SampleAsync();
                var (stressOk, stressText) = Soak.Compare(baseline, stressed);
                if (!stressOk) failures++;
                lines.Add($"  pós-estresse 11.2 · {stressText} · privada {Perf.RamMb:0.0} MB");
            }
        }
        catch (Exception e) { failures++; lines.Add("  FALHOU: " + e.GetType().Name + ": " + e.Message); Log.Write(e); }
        finally { try { win?.Close(); } catch (Exception e) { Log.Write(e); } }
        if (Diagnostics.Errors > 0)
        {
            failures++;
            foreach (var error in Diagnostics.Recent(3))
                lines.Add($"  {error.Signature} · {string.Join(" > ", error.Frames)}");
        }
        try { foreach (var l in lines) Console.WriteLine(l); } catch { }
        string report = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        int output = Array.IndexOf(args, "--out");
        try
        {
            if (output >= 0 && output + 1 < args.Length) File.WriteAllText(args[output + 1], report);
            else WriteToolReport("soak.txt", report);
        }
        catch (Exception e) { failures++; Log.Write(e); }
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Corrida longa (dev, offscreen, Fase 11.1): mantém a ilha em RenderOnly com os serviços de fundo e uma
    /// atividade curta a cada 5 min (abrir, trocar páginas, recolher). Amostra a cada 30 s CPU, RAM, heap,
    /// GDI/USER, threads, quadros e consumidores do MotionHost; em repouso (recolhida, fora da atividade) não
    /// pode haver quadro nem consumidor (Core/Endurance.cs). <c>--endurance &lt;horas&gt; [--every &lt;s&gt;]
    /// [--activity &lt;s&gt;] [--out arquivo]</c>; grava também um CSV ao lado do relatório.
    /// </summary>
    async void RunEndurance(string[] args)
    {
        Perf.AttachConsole();
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        double hours = 0;
        int ei = Array.IndexOf(args, "--endurance");
        if (ei >= 0 && ei + 1 < args.Length)
            double.TryParse(args[ei + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out hours);
        if (!(hours > 0) || !double.IsFinite(hours))
        {
            try { Console.WriteLine("endurance: informe as horas, ex.: --endurance 1"); } catch { }
            ExitHarness(2);
            return;
        }
        hours = Math.Min(hours, 24 * 30);   // teto de 30 dias: um valor absurdo não roda "para sempre"
        int every = 30, activity = 300;
        int vi = Array.IndexOf(args, "--every");
        if (vi >= 0 && vi + 1 < args.Length && int.TryParse(args[vi + 1], out var ev)) every = Math.Clamp(ev, 1, 3600);
        int ai = Array.IndexOf(args, "--activity");
        if (ai >= 0 && ai + 1 < args.Length && int.TryParse(args[ai + 1], out var av)) activity = Math.Clamp(av, 5, 3600);
        string? outPath = null;
        int oi = Array.IndexOf(args, "--out");
        if (oi >= 0 && oi + 1 < args.Length) outPath = args[oi + 1];
        string csvPath = outPath is { Length: > 0 }
            ? Path.ChangeExtension(outPath, ".csv")
            : Path.Combine(_reportDir ?? Settings.DataDir, "endurance.csv");
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>
        {
            $"endurance: {hours.ToString("0.###", inv)} h · amostra a cada {every} s · atividade a cada {activity} s · offscreen (RenderOnly) · olhos, mídia, lembretes de água e alertas de bateria desligados"
        };
        int failures = 0;
        IslandWindow? win = null;
        void WriteCsv(Endurance.Sample s)
        {
            try
            {
                var dir = Path.GetDirectoryName(csvPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string row = string.Join("\t", s.Seconds.ToString(inv), s.Cpu.ToString("0.00", inv),
                    s.RamMb.ToString("0.0", inv), s.HeapMb.ToString("0.0", inv), s.Gdi.ToString(inv), s.User.ToString(inv),
                    s.Threads.ToString(inv), s.Frames.ToString(inv), s.Sinks.ToString(inv), s.Idle ? "1" : "0",
                    s.Errors.ToString(inv), s.Active.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')) + "\n";
                File.AppendAllText(csvPath, row);
            }
            catch (Exception e) { Log.Write(e); }
        }
        try
        {
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
            // Olhos (piscadas são quadros legítimos) e mídia/SMTC (quem estiver tocando o PC entraria no espectro)
            // ficam fora para o repouso poder exigir zero quadros e zero consumidores.
            Settings.Current.EyesEnabled = false;
            MediaService.Suppressed = true;
            try
            {
                var dir = Path.GetDirectoryName(csvPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(csvPath, "segundos\tcpu\tram_mb\theap_mb\tgdi\tuser\tthreads\tquadros\tsinks\trepouso\terros\tativos\n");
            }
            catch (Exception e) { Log.Write(e); }
            win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            win.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            // Lembretes de água (a cada 60 min) e alertas de bateria fraca abrem banners legítimos que contam
            // quadros na amostra de repouso; como na sessão de ferramenta o perfil é efêmero, desligar aqui não
            // toca o perfil real.
            Svc.Battery.AlertsEnabled = false;
            Svc.Start();
            Svc.StartSecondaryNow();
            Svc.Water.SetReminders(false);

            async Task<bool> SettleAsync()
            {
                var settle = Stopwatch.StartNew();
                while (!win.SoakSettled)
                {
                    if (settle.Elapsed.TotalSeconds > 5) return false;
                    await Task.Delay(16);
                }
                return true;
            }

            async Task BurstAsync()
            {
                win.ShotPage("home");
                for (int j = 0; j < 3; j++) { win.CycleToggle(); await Task.Delay(40); }
                if (!await SettleAsync()) throw new TimeoutException("A ilha não estabilizou em 5 s.");
                foreach (string id in new[] { "media", "home", "focus", "clipboard", "home" })
                {
                    win.ShowPage(id);
                    win.UpdateLayout();
                    await Task.Delay(20);
                }
                win.CycleToggle();
                if (!await SettleAsync()) throw new TimeoutException("A ilha não estabilizou em 5 s.");
                // A cascata das páginas pode continuar depois de o estado assentar: só volta a medir o repouso
                // quando o motor de animação parar de pedir quadros.
                var quiet = Stopwatch.StartNew();
                while (MotionHost.Running && quiet.Elapsed.TotalSeconds < 10) await Task.Delay(50);
            }

            var proc = Process.GetCurrentProcess();
            var clock = Stopwatch.StartNew();
            long lastFrames = 0, startMs;
            Endurance.Sample Take(bool idle)
            {
                Perf.Sample();
                double cpu = Perf.CpuPercent, ram = Perf.RamMb;
                int gdi = Perf.GdiHandles, user = Perf.UserHandles, threads = proc.Threads.Count;
                long frames = MotionStats.Frames - lastFrames;
                lastFrames = MotionStats.Frames;
                int sinks = MotionHost.SinksCount;
                string active = MotionHost.Active;
                long errors = Diagnostics.Errors;
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                double heap = GC.GetTotalMemory(true) / 1048576.0;
                Perf.Prime();
                long seconds = startMs == 0 ? 0 : (clock.ElapsedMilliseconds - startMs) / 1000;
                return new Endurance.Sample(seconds, cpu, ram, heap, gdi, user, threads, frames, sinks, idle, errors, active);
            }

            // Aquecimento: uma volta de atividade reserva fontes, pincéis e páginas antes da linha de base.
            await BurstAsync();
            await Task.Delay(1500);
            MotionStats.Reset();
            lastFrames = MotionStats.Frames;
            Perf.Prime();
            await Task.Delay(1000);
            startMs = clock.ElapsedMilliseconds;
            var samples = new List<Endurance.Sample>();
            var baseline = Take(false);
            WriteCsv(baseline);
            lines.Add($"  linha de base · CPU {baseline.Cpu:0.0}% · RAM {baseline.RamMb:0.0} MB · heap {baseline.HeapMb:0.0} MB · {baseline.Gdi} GDI / {baseline.User} USER · threads {baseline.Threads}");
            double total = hours * 3600, nextSample = every, nextActivity = activity;
            while (true)
            {
                double elapsed = (clock.ElapsedMilliseconds - startMs) / 1000.0;
                if (elapsed >= total) break;
                if (elapsed >= nextActivity)
                {
                    await BurstAsync();
                    // A rajada é atividade, não repouso: zera quadros e a base de CPU para a próxima amostra medir só a calmaria.
                    lastFrames = MotionStats.Frames;
                    Perf.Prime();
                    nextActivity += activity;
                    nextSample = Math.Max(nextSample, (clock.ElapsedMilliseconds - startMs) / 1000.0 + every);
                    continue;
                }
                if (elapsed >= nextSample)
                {
                    var s = Take(true); // recolhida, assentada e fora da rajada
                    samples.Add(s);
                    WriteCsv(s);
                    if (s.Frames > 0 || s.Sinks > 0)
                        lines.Add($"  amostra {s.Seconds}s · quadros {s.Frames} · {s.Sinks} consumidor(es): {s.Active}");
                    try
                    {
                        Console.WriteLine($"endurance {((clock.ElapsedMilliseconds - startMs) / 3600000.0).ToString("0.00", inv)} h · CPU {s.Cpu.ToString("0.00", inv)}% · RAM {s.RamMb.ToString("0", inv)} MB · {s.Gdi}/{s.User} handles · repouso · quadros {s.Frames}");
                    }
                    catch { }
                    nextSample += every;
                    if (nextSample <= elapsed) nextSample = elapsed + every;
                }
                await Task.Delay(250);
            }
            await Task.Delay(1500);
            var endSample = Take(true);
            samples.Add(endSample);
            WriteCsv(endSample);
            var (cmpOk, cmpText) = Endurance.Compare(baseline, endSample);
            var (idleOk, idleText) = Endurance.Idle(samples);
            if (!cmpOk) failures++;
            if (!idleOk) failures++;
            double avgCpu = samples.Count > 0 ? samples.Average(s => s.Cpu) : 0;
            double maxCpu = samples.Count > 0 ? samples.Max(s => s.Cpu) : 0;
            double maxRam = samples.Count > 0 ? samples.Max(s => s.RamMb) : 0;
            lines.Add($"  fim · {samples.Count} amostras · {(clock.ElapsedMilliseconds / 60000.0).ToString("0.0", inv)} min · {cmpText}");
            lines.Add($"  {idleText}");
            lines.Add($"  CPU média {avgCpu.ToString("0.00", inv)}% · pico {maxCpu.ToString("0.00", inv)}% · RAM pico {maxRam.ToString("0.0", inv)} MB");
            foreach (var group in samples.Where(s => s.Idle && s.Sinks > 0).GroupBy(s => s.Active).OrderByDescending(g => g.Count()))
                lines.Add($"  consumidor em repouso: {group.Key} em {group.Count()} amostra(s)");
            if (Diagnostics.Errors > 0)
                foreach (var err in Diagnostics.Recent(3))
                    lines.Add($"  erro: {err.Signature} · {string.Join(" > ", err.Frames)}");
        }
        catch (Exception e) { failures++; lines.Add("  FALHOU: " + e.GetType().Name + ": " + e.Message); Log.Write(e); }
        finally
        {
            try { win?.Close(); } catch (Exception e) { Log.Write(e); }
            try { Svc.StopOnDispatcher(); } catch (Exception e) { Log.Write(e); }
        }
        try
        {
            string report = string.Join(Environment.NewLine, lines) + Environment.NewLine;
            if (outPath is { Length: > 0 })
            {
                var dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, report);
            }
            else WriteToolReport("endurance.txt", report);
            foreach (var l in lines) Console.WriteLine(l);
        }
        catch (Exception e) { failures++; Log.Write(e); }
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Isolamento de falhas (dev, offscreen, Fase 11.3): injeta uma exceção real no construtor de uma página
    /// (<see cref="IslandWindow.FaultPage"/> e <see cref="IslandWindow.FaultPhase"/>) e prova, pela própria ilha,
    /// que a falha não a derruba, que o aviso "Módulo indisponível" entra uma só vez no Inbox com o nome do
    /// módulo, que o erro vai para o Diagnóstico, que a segunda tentativa não repete aviso nem erro, que as
    /// outras páginas continuam abrindo e que falhas em Shown e Hidden também ficam isoladas. Roda no CI
    /// (<c>--fault</c>). O relatório vai para `fault.txt` na pasta de dados, como o `smoke.txt`.
    /// </summary>
    async void RunFault()
    {
        Perf.AttachConsole();
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var lines = new List<string> { "falha: exceção real no construtor de uma página (RenderOnly)" };
        int failures = 0;
        void Check(string name, bool ok, string detail = "")
        {
            if (!ok) failures++;
            lines.Add($"  {(ok ? "ok  " : "FALHOU")} {name}{(detail.Length > 0 ? " · " + detail : "")}");
        }
        IslandWindow? win = null;
        const string faulty = "media";
        try
        {
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
            Settings.Current.SoundsEnabled = false;
            Settings.Current.ManualDnd = false;
            Settings.Current.MicDnd = false;
            Settings.Current.FocusDnd = false;
            Hub.ClearInbox();
            IslandWindow.FaultPage = faulty;   // antes de expandir: a página inicial (home) nasce normal

            win = new IslandWindow
            {
                RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000, Top = -20000
            };
            win.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            win.ApplyShotState("expanded");
            win.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

            Check("página inicial (home) abre antes da falha", win.CurrentPageId == "home", $"página atual: {win.CurrentPageId ?? "nenhuma"}");

            Hub.ClearInbox();
            long errorsBefore = Diagnostics.Errors;

            // Sem try/catch em volta de ShowPage: se a exceção escapasse de GetPage, o harness cairia aqui.
            win.ShowPage(faulty);
            win.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

            Check("a ilha continua aberta após a exceção", win.IsVisible && win.CurrentPageId == "home",
                $"visível {win.IsVisible} · página {win.CurrentPageId ?? "nenhuma"}");

            var notice = Hub.Inbox.FirstOrDefault();
            bool noticeOk = Hub.Inbox.Count == 1 && notice != null
                && notice.Source == "TzOrbity" && notice.Title == "Módulo indisponível"
                && notice.Text.Contains(Modules.Title(faulty));
            Check("aviso único no Inbox com o nome do módulo", noticeOk,
                $"Itens {Hub.Inbox.Count} · {notice?.Title} · {notice?.Text}");

            var error = Diagnostics.Recent(1).FirstOrDefault();
            bool diagOk = Diagnostics.Errors == errorsBefore + 1 && error != null
                && error.Signature.Contains("página " + faulty) && error.Signature.Contains("falha simulada");
            Check("Diagnóstico registra o módulo e o erro", diagOk,
                $"erros {errorsBefore}→{Diagnostics.Errors} · {error?.Signature}");

            long errorsAfterFirst = Diagnostics.Errors;
            win.ShowPage(faulty);
            win.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check("segunda tentativa não repete aviso nem erro",
                Hub.Inbox.Count == 1 && Diagnostics.Errors == errorsAfterFirst,
                $"Itens {Hub.Inbox.Count} · erros {Diagnostics.Errors}");

            win.ShowPage("home");
            win.UpdateLayout();
            win.ShowPage("focus");
            win.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check("outra página (focus) abre normalmente depois da falha",
                win.CurrentPageId == "focus" && Diagnostics.Errors == errorsAfterFirst,
                $"página atual: {win.CurrentPageId ?? "nenhuma"} · erros {Diagnostics.Errors}");

            async Task Go(string page)
            {
                win!.ShowPage(page);
                win.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            // Falha em Shown e em Hidden: trocar de aba continua, sem aviso novo de módulo indisponível.
            int inboxBefore = Hub.Inbox.Count;
            IslandWindow.FaultPage = "focus";
            long errorsBeforeShown = Diagnostics.Errors;
            IslandWindow.FaultPhase = "shown";
            await Go("home");
            await Go("focus");
            var shownError = Diagnostics.Recent(1).FirstOrDefault();
            Check("falha em Shown não derruba nem interrompe a troca de aba",
                win.IsVisible && win.CurrentPageId == "focus" && Hub.Inbox.Count == inboxBefore,
                $"visível {win.IsVisible} · página {win.CurrentPageId ?? "nenhuma"} · Inbox {Hub.Inbox.Count}");
            Check("falha em Shown entra no Diagnóstico uma vez com a página",
                Diagnostics.Errors == errorsBeforeShown + 1 && shownError != null
                && shownError.Signature.Contains("(mostrar)") && shownError.Signature.Contains("falha simulada"),
                $"erros {errorsBeforeShown}→{Diagnostics.Errors} · {shownError?.Signature}");

            long errorsBeforeHidden = Diagnostics.Errors;
            IslandWindow.FaultPhase = "hidden";
            await Go("home");
            var hiddenError = Diagnostics.Recent(1).FirstOrDefault();
            Check("falha em Hidden não derruba nem interrompe a troca de aba",
                win.IsVisible && win.CurrentPageId == "home" && Hub.Inbox.Count == inboxBefore,
                $"visível {win.IsVisible} · página {win.CurrentPageId ?? "nenhuma"} · Inbox {Hub.Inbox.Count}");
            Check("falha em Hidden entra no Diagnóstico uma vez com a página",
                Diagnostics.Errors == errorsBeforeHidden + 1 && hiddenError != null
                && hiddenError.Signature.Contains("(ocultar)") && hiddenError.Signature.Contains("falha simulada"),
                $"erros {errorsBeforeHidden}→{Diagnostics.Errors} · {hiddenError?.Signature}");

            IslandWindow.FaultPage = null;
            IslandWindow.FaultPhase = null;
            await Go("focus");
            Check("página volta a abrir depois das falhas em Shown e Hidden",
                win.IsVisible && win.CurrentPageId == "focus" && Diagnostics.Errors == errorsBeforeHidden + 1,
                $"página {win.CurrentPageId ?? "nenhuma"} · erros {Diagnostics.Errors}");
        }
        catch (Exception e)
        {
            failures++;
            lines.Add($"  FALHOU: {e.GetType().Name}: {e.Message}");
            Log.Write(e);
        }
        finally
        {
            IslandWindow.FaultPage = null;
            IslandWindow.FaultPhase = null;
            try { win?.Close(); } catch (Exception e) { Log.Write(e); }
        }
        try { WriteToolReport("fault.txt", string.Join(Environment.NewLine, lines)); } catch (Exception e) { Log.Write(e); }
        try { foreach (var l in lines) Console.WriteLine(l); } catch { }
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Fixtures reproduzíveis das duas correções que só foram vistas no estado vazio: capa 16:9 sintética na tela de
    /// Mídia e quadro falso de câmera (4:3 e 16:9) na moldura do espelho, nas 4 densidades. Sem Spotify, YouTube ou
    /// webcam; roda no CI (<c>--fixture</c>) e reprova se o PNG sair vazio.
    /// </summary>
    async void RunFixtures(Shot.Args shot)
    {
        var lines = new List<string> { "fixtures · capa 16:9 e espelho 4:3/16:9 · 4 densidades · offscreen" };
        int failures = 0;
        Settings.Current.Look = IslandLook.SolidBlack;   // determinístico: nada de captura de tela
        Settings.Current.BlurAmount = 0;
        Settings.Current.Style = IslandStyle.Floating;
        Settings.Current.CollapsedWidth = 150; Settings.Current.CollapsedHeight = 36;
        Settings.Current.ExpandedWidth = AppSettings.DefaultExpandedWidth; Settings.Current.ExpandedHeight = AppSettings.DefaultExpandedHeight;
        Settings.Current.CoverContain = false;
        Svc.Media.HasSession = true; Svc.Media.Title = "Fixture"; Svc.Media.Artist = "Sintético"; Svc.Media.App = "Harness";
        try
        {
            foreach (var dpi in Shot.Args.Dpis)
            {
                double sc = dpi / 100.0;

                // 1) Verifica o disco renderizado com arte 16:9 no centro.
                Svc.Media.Cover = Shot.SyntheticCover(1600, 900);
                var mw = await FixtureWindow("media");
                string mp = Shot.Save((FrameworkElement)mw.Content, mw.Width, mw.Height, shot.Dir, $"fixture-dpi{dpi}-media-16x9", sc);
                var mi = Shot.Inspect(mp);
                bool discOk = mw.ShotDiscOk();
                int pw = (int)Math.Ceiling(mw.Width * sc), ph = (int)Math.Ceiling(mw.Height * sc);
                bool mok = mi.Width == pw && mi.Height == ph && mi.Ink >= 0.05 && discOk;
                if (!mok) failures++;
                lines.Add($"{dpi,3}% · mídia capa 16:9 · disco centralizado {discOk} · tinta {mi.Ink:P0}{(mok ? "" : "  FALHOU")}");
                if (!mw.ShotCoverCycle()) { failures++; lines.Add("FALHOU: ciclo da capa em Mídia"); }
                mw.ShotLyrics();
                mw.UpdateLayout();
                string lp = Shot.Save((FrameworkElement)mw.Content, mw.Width, mw.Height, shot.Dir, $"fixture-dpi{dpi}-lyrics", sc);
                var li = Shot.Inspect(lp);
                if (li.Width != pw || li.Height != ph || li.Ink < .05) failures++;
                mw.Close();

                // 1b) Início: a mesma capa 16:9 no cartão do player, com o título longo do print do usuário. A medida
                // de linha reprova o fixture se a capa esticar, o título passar de 2 linhas ou o vão voltar a crescer.
                Svc.Media.HasSession = true; Svc.Media.Playing = true;   // a foto da página Mídia pode ter zerado a sessão
                Svc.Media.Cover = Shot.SyntheticCover(1600, 900);
                Svc.Media.Title = "PASSEI 100 DIAS NA TERRAMAR MAIS ACESSÍVEL DO PLANETA EM MODO APENAS EM MELEE — O FILME";
                var hw = await FixtureWindow("home");
                hw.ShotWeather(31, "Nublado");
                hw.ShotBrightness();
                hw.ShotMedia();   // ordem fixa: o título e a capa entram antes da medida, sem depender de evento
                hw.UpdateLayout();
                string hpath = Shot.Save((FrameworkElement)hw.Content, hw.Width, hw.Height, shot.Dir, $"fixture-dpi{dpi}-home-16x9", sc);
                var hi = Shot.Inspect(hpath);
                string row = hw.ShotRowReport((FrameworkElement)hw.Content, out bool rowOk);
                bool hok = rowOk && hi.Width == (int)Math.Ceiling(hw.Width * sc)
                           && hi.Height == (int)Math.Ceiling(hw.Height * sc) && hi.Ink >= 0.05;
                if (!hok) failures++;
                lines.Add($"{dpi,3}% · início · {row} | tinta {hi.Ink:P0}{(hok ? "" : "  FALHOU")}");
                if (!hw.ShotCoverCycle()) { failures++; lines.Add("FALHOU: ciclo da capa no Início"); }
                hw.Close();

                // 2) Moldura do espelho: 4:3 e 16:9, cada uma com a proporção do quadro, sem corte nem faixa.
                foreach (var (tag, cw, ch) in new[] { ("4x3", 1024, 768), ("16x9", 1600, 900) })
                {
                    Svc.Camera.FixtureFrame(Shot.SyntheticFrame(cw, ch));     // antes da página: ela abre já com a câmera ligada
                    var win = await FixtureWindow("mirror");
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    win.UpdateLayout();
                    string p = Shot.Save((FrameworkElement)win.Content, win.Width, win.Height, shot.Dir, $"fixture-dpi{dpi}-mirror-{tag}", sc);
                    var info = Shot.Inspect(p);
                    double ar = MediaFit.Aspect(cw, ch);
                    int mwp = (int)Math.Ceiling(win.Width * sc), mhp = (int)Math.Ceiling(win.Height * sc);
                    var frame = win.ShotMirror();
                    bool ok = info.Width == mwp && info.Height == mhp && info.Ink >= 0.05
                        && frame.Height >= 240 && Math.Abs(frame.Width / frame.Height - ar) < .02;
                    if (!ok) failures++;
                    lines.Add($"{dpi,3}% · espelho {tag} ({ar:0.##}:1) · {frame.Width:0}×{frame.Height:0} · tinta {info.Ink:P0}{(ok ? "" : "  FALHOU")}");
                    win.Close();
                }
                Svc.Camera.FixtureFrame(null);
            }
        }
        catch (Exception e) { failures++; lines.Add("erro: " + e.Message); Log.Write(e); }
        try { File.WriteAllLines(Path.Combine(shot.Dir, "fixtures-report.txt"), lines); } catch (Exception e) { Log.Write(e); failures++; }
        try { foreach (var l in lines) Console.WriteLine(l); } catch { }
        ExitHarness(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Harness <c>--pages</c> (dev): tempos de abrir cada página numa janela limpa, de trocar em quente e de
    /// reabrir depois de recolher (quando o cache solta e a página é reconstruída). Usa a instrumentação
    /// <see cref="IslandWindow.PageTimed"/> e a mesma árvore real do app, em RenderOnly.
    /// </summary>
    /// <summary>
    /// --paint: quanto custa desenhar cada parte sem placa de vídeo, em ms por quadro. Fora da tela e sempre no processador,
    /// então serve para comparar versões mesmo com o PC ocupado: vale o menor de vários.
    /// </summary>
    async void RunPaint()
    {
        Perf.AttachConsole();
        int code = 0;
        try
        {
            SystemMotion.Reduced = false;
            foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
            var win = new IslandWindow { RenderOnly = true, StressTransitions = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            win.Show();
            await Task.Delay(150);
            void Cost(string name, FrameworkElement what, double wide, double high)
            {
                var into = new RenderTargetBitmap((int)Math.Ceiling(wide), (int)Math.Ceiling(high), 96, 96, PixelFormats.Pbgra32);
                double least = double.MaxValue;
                for (int i = 0; i < 25; i++)
                {
                    what.InvalidateVisual();
                    what.UpdateLayout();
                    into.Clear();
                    var t = Stopwatch.StartNew();
                    into.Render(what);
                    least = Math.Min(least, t.Elapsed.TotalMilliseconds);
                }
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"desenho {name,-16} {least,6:0.00} ms"));
            }
            foreach (var (mood, name) in new[] { (OrbMood.Hearing, "ouvindo"), (OrbMood.Working, "enviando") })
            {
                win.ShotOrb(mood, .7, "Ouvindo", "Com calma", 1.5);
                win.UpdateLayout();
                Cost(name + ": aura", win.Glow.Aura, 620, 340);
                Cost(name + ": borda", win.Glow.Rim, 620, 340);
                Cost(name + ": esfera", win.Glow.Face, 460, 170);
                Cost(name + ": tudo", (FrameworkElement)win.Content, win.Width, win.Height);
            }
            Svc.Orb.Fixture(OrbMood.None, 0, "", "");
            win.Glow.Stop();
            win.ApplyShotState("collapsed"); win.UpdateLayout();
            Cost("recolhida", (FrameworkElement)win.Content, win.Width, win.Height);
            win.ApplyShotState("expanded");
            foreach (var id in Modules.All.Select(m => m.Id))
            {
                win.ShowPage(id, false); win.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Cost("página " + id, (FrameworkElement)win.Content, win.Width, win.Height);
            }
            win.Close();
        }
        catch (Exception ex) { Log.Write(ex); Console.WriteLine(ex); code = 1; }
        ExitHarness(code);
    }

    async void RunPages()
    {
        Perf.AttachConsole();
        // Mede as 12 páginas: a sessão de ferramenta é efêmera, então ligar tudo aqui não grava nada no perfil real.
        foreach (var m in Modules.All) Settings.Current.Modules[m.Id] = true;
        var events = new List<(string id, string phase, double ms)>();
        IslandWindow.PageTimed = (id, phase, ms) => events.Add((id, phase, ms));
        var win = new IslandWindow { RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        int code = 0;
        try
        {
            win.Show();
            await Task.Delay(150);
            var order = Modules.All.Select(m => m.Id).Where(id => Settings.Current.IsOn(id)).ToList();
            var inv = CultureInfo.InvariantCulture;
            void Report(string kind, string id, double wall)
            {
                string phases = events.Count == 0 ? "" : " " + string.Join(" ", events.GroupBy(e => e.phase).Select(g => $"{g.Key}={g.Sum(e => e.ms).ToString("0.0", inv)}")) + "ms";
                try { Console.WriteLine($"paginas {kind,-7} {id,-12} total={wall.ToString("0.0", inv)}ms{phases}"); } catch { }
            }
            // 1) primeira abertura: a página inicial nasce no primeiro expandir (como no clique real).
            events.Clear();
            var sw = Stopwatch.StartNew();
            win.ApplyShotState("expanded");
            win.UpdateLayout();
            sw.Stop();
            Report("abrir", "home", sw.Elapsed.TotalMilliseconds);
            string last = "home";
            // 2) demais páginas, primeira abertura.
            foreach (var id in order.Where(id => id != "home"))
            {
                events.Clear(); sw.Restart();
                win.ShowPage(id, false); win.UpdateLayout(); sw.Stop();
                Report("abrir", id, sw.Elapsed.TotalMilliseconds);
                last = id;
            }
            // 3) troca em quente: páginas já construídas (só Hidden/Shown/Fit).
            foreach (var id in order)
            {
                events.Clear(); sw.Restart();
                win.ShowPage(id, false); win.UpdateLayout(); sw.Stop();
                Report("quente", id, sw.Elapsed.TotalMilliseconds);
                last = id;
            }
            // 4) reabrir depois de recolher: o cache solta as ocultas e a ida seguinte reconstrói.
            string first = last;
            foreach (var id in order.Where(id => id != first))
            {
                win.ApplyShotState("collapsed");
                events.Clear();
                win.ApplyShotState("expanded");          // mantém 'last' (não medido)
                events.Clear(); sw.Restart();
                win.ShowPage(id, false); win.UpdateLayout(); sw.Stop();
                Report("reabrir", id, sw.Elapsed.TotalMilliseconds);
                last = id;
            }
            win.ApplyShotState("collapsed");
            events.Clear();
            win.ApplyShotState("expanded");
            events.Clear(); sw.Restart();
            win.ShowPage(first, false); win.UpdateLayout(); sw.Stop();
            Report("reabrir", first, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex) { Log.Write(ex); code = 1; }
        finally
        {
            IslandWindow.PageTimed = null;
            try { win.Close(); } catch { }
        }
        ExitHarness(code);
    }

    async Task<IslandWindow> FixtureWindow(string page)
    {
        var win = new IslandWindow { RenderOnly = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        win.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        win.ShotPage(page);
        win.ApplyShotState("expanded");
        win.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);   // deixa o Shown assíncrono (câmeras) terminar
        return win;
    }

    /// <summary>Diagnóstico inteiro num comando: sobe o app, espera os serviços, imprime e encerra.</summary>
    void StartDoctor()
    {
        Perf.AttachConsole();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        t.Tick += async (_, _) =>
        {
            t.Stop();
            try
            {
                Perf.Sample();
                string text = await Doctor.ReportAsync(IslandWindow.Instance);
                try { WriteToolReport("doctor.txt", text); } catch (Exception e) { Log.Write(e); }
                try { Console.WriteLine(text); } catch { }
                Log.Write("doctor: relatório em doctor.txt");
            }
            catch (Exception e) { Log.Write(e); Environment.ExitCode = 1; }
            Shutdown();
        };
        t.Start();
    }

    void OnSettings()
    {
        if (!Settings.Ephemeral) Autostart.Set(Settings.Current.StartWithWindows);
        if (_tray != null) _tray.Visible = Settings.Current.ShowTrayIcon;
        Eco.Evaluate();
    }

    void SetupTray()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Expandir / recolher", null, (_, _) => Dispatcher.Invoke(() => IslandWindow.Instance?.OpenPage("home")));
        menu.Items.Add("Configurações…", null, (_, _) => Dispatcher.Invoke(() => SettingsWindow.ShowSingle().Activate()));
        menu.Items.Add("Centralizar a ilha no topo", null, (_, _) => Dispatcher.Invoke(() => IslandWindow.Instance?.Recenter()));
        menu.Items.Add("-");
        menu.Items.Add("Sair", null, (_, _) => Dispatcher.Invoke(Shutdown));
        _tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = AppIcon.Tray(),
            Text = "TzOrbity",
            ContextMenuStrip = menu,
            Visible = Settings.Current.ShowTrayIcon
        };
        _tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => SettingsWindow.ShowSingle().Activate());
    }

    void WriteToolReport(string name, string text)
    {
        string dir = _reportDir ?? Settings.DataDir;
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, name), text);
    }

    void CleanToolData()
    {
        if (_toolData == null) return;
        try { Directory.Delete(_toolData, true); } catch (Exception error) { Log.Write(error); }
    }

    void ExitHarness(int code)
    {
        CleanToolData();
        Environment.Exit(code);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        try
        {
            try { _tray?.Dispose(); } catch (Exception error) { Log.Write(error); }
            if (_primary)
            {
                bool saved = true, stopped = false;
                try
                {
                    Svc.StopOnDispatcher();
                    var stopping = Task.WhenAll(Ipc.StopServerAsync(), Task.Run(Svc.StopAsync));
                    try { _backup.GetAwaiter().GetResult(); }
                    catch (Exception error) { Log.Write(error); }
                    try { _sealing.GetAwaiter().GetResult(); }
                    catch (Exception error) { Log.Write(error); }
                    try { ClipboardService.WaitForImages(); }
                    catch (Exception error) { Log.Write(error); if (!DeleteDataOnExit) saved = false; }
                    try
                    {
                        if (DeleteDataOnExit) Settings.FlushSettingsOrThrow();
                        else Settings.FlushAll();
                    }
                    catch (Exception error) { Log.Write(error); saved = false; }
                    try
                    {
                        stopped = stopping.Wait(TimeSpan.FromSeconds(5));
                        if (!stopped) Log.Write("Encerramento: prazo de parada dos serviços excedido.");
                    }
                    catch (Exception error) { Log.Write(error); }
                }
                finally
                {
                    // O atualizador pode terminar este processo: a marca precisa sair primeiro.
                    if (_runningMark)
                    {
                        BootGuard.Healthy(Settings.DataDir);
                        BootGuard.CleanExit(Settings.DataDir);
                    }
                }
                if (DeleteDataOnExit)
                {
                    try
                    {
                        if (!stopped) throw new IOException("Os serviços ainda estão em execução. Tente novamente.");
                        Settings.WipeData();
                        MessageBox.Show(saved ? "Dados locais removidos. Abra o TzOrbity novamente."
                            : "Dados locais removidos, mas não foi possível salvar os ajustes mais recentes. Abra o TzOrbity novamente.", "TzOrbity");
                        if (!saved) e.ApplicationExitCode = 1;
                    }
                    catch (Exception error)
                    {
                        Log.Write(error);
                        MessageBox.Show("Não foi possível excluir todos os dados. " + error.Message, "TzOrbity");
                        e.ApplicationExitCode = 1;
                    }
                }
                else if (!saved || !stopped)
                {
                    if (_runningMark)
                    {
                        string message = !saved
                            ? "Não foi possível salvar todos os dados. Confira os arquivos e o diagnóstico ao reabrir o TzOrbity."
                            : "Não foi possível encerrar todos os serviços. Confira o diagnóstico ao reabrir o TzOrbity.";
                        if (RestartForUpdate) message += " A atualização será retomada em outra abertura.";
                        MessageBox.Show(message, "TzOrbity");
                    }
                    e.ApplicationExitCode = 1;
                }
                else if (RestartForUpdate) Svc.Updates.ApplyAndRestart();
            }
        }
        catch (Exception error) { Log.Write(error); e.ApplicationExitCode = 1; }
        finally
        {
            // Cada passo é isolado: uma falha na limpeza não pode impedir os demais nem a saída do processo.
            try { _bootTimer?.Stop(); _bootTimer = null; } catch (Exception error) { Log.Write(error); }
            var prefChanged = _userPreferenceChanged; _userPreferenceChanged = null;
            if (prefChanged != null)
                try { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= prefChanged; }
                catch (Exception error) { Log.Write(error); }
            var settingsChanged = _settingsChanged; _settingsChanged = null;
            if (settingsChanged != null)
                try { Settings.Changed -= settingsChanged; }
                catch (Exception error) { Log.Write(error); }
            var recurring = _diagnosticsRecurring; _diagnosticsRecurring = null;
            if (recurring != null)
                try { Diagnostics.Recurring -= recurring; }
                catch (Exception error) { Log.Write(error); }
            if (_runningMark)
                try { _mutex?.ReleaseMutex(); } catch (Exception error) { Log.Write(error); }
            try { _mutex?.Dispose(); } catch (Exception error) { Log.Write(error); }
            try { CleanToolData(); } catch (Exception error) { Log.Write(error); }
            try { base.OnExit(e); } catch (Exception error) { Log.Write(error); }
        }
    }
}
