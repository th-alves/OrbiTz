using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TzOrbity.Tests;

/// <summary>
/// Runner de testes sem dependência externa (`dotnet run --project Tests`).
/// Cobre o que é testável sem janela: física das molas, perfis de intensidade, geometria do notch,
/// cascata radial, backup (incluindo zip malicioso) e o registro de diagnóstico.
/// </summary>
static partial class Program
{
    static int _pass, _fail;

    static void Check(string name, bool ok, string? detail = null)
    {
        if (ok) { _pass++; Console.WriteLine($"  ok   {name}"); }
        else { _fail++; Console.WriteLine($"  FAIL {name}{(detail is null ? "" : " — " + detail)}"); }
    }

    static void RunVaultGroup(Action group)
    {
        try { group(); }
        catch (Exception ex) { Check(group.Method.Name, false, ex.ToString()); }
    }

    [STAThread]                 // o RenderTargetBitmap do teste de silhueta precisa de STA
    static int Main(string[] args)
    {
        WhatsApp.Installed = () => false;      // igual em qualquer PC: quem precisa do WhatsApp o declara
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            if (args is ["--stability"])
            {
                SoakTests();
                GameTests();
                return Report();
            }
            if (args is ["--home-edit"])
            {
                HomeEditTests();
                return Report();
            }
            if (args is ["--media-live"])
            {
                MediaLiveTests();
                return Report();
            }
            if (args is ["--whatsapp"])
            {
                WhatsAppSendTests();
                return Report();
            }
            if (args is ["--glass"])
            {
                GlassBlurTests();
                return Report();
            }
            if (args is ["--island-ui"])
            {
                var firstLine = Perf.Line();
                Check("Perf sem Prime lê RAM positiva", Perf.RamMb > 0, firstLine);
                Check("Perf inicia com CPU n/d", firstLine.Contains("CPU n/d"), firstLine);
                Check("Perf inicia com p95 n/d sem quadros", firstLine.Contains("p95 n/d"), firstLine);

                System.Threading.Thread.Sleep(250);
                Perf.Sample();
                Check("Perf mede CPU entre 0 e 100%", Perf.CpuPercent is >= 0 and <= 100, Perf.CpuPercent.ToString());
                var sampledLine = Perf.Line();
                Check("Perf exibe CPU após a amostra", !sampledLine.Contains("CPU n/d"), sampledLine);

                BlinkTests();
                SnakeTests();
                PollingPageTests();
                HomeMediaTimerTests();
                CameraFrameBufferTests();
                AmbienceTimerTests();
                FixedPreviewTests();
                PageHeadAndButtonTests();
                NavAndCoverTests();
                ShelfTests();
                ShelfMigrationTests();
                HomeSectionTests();
                return Report();
            }
            if (args is ["--water"])
            {
                WaterHistoryTests();
                FocusAnimationTests();
                FocusFillTests();
                ScheduleInputTests();
                ShortcutTests();
                return Report();
            }
            // Conferência à mão: espera o aviso "Teste TzOrbity" chegar do Windows de verdade. Não mostra nenhum outro.
            // Tamanho dito pelo navegador para um temporário de verdade: --download-size <temporário> <pasta de perfis> <chromium|gecko>.
            if (args is ["--download-size", var temp, var profiles, var family])
            {
                var none = Array.Empty<string>();
                Console.WriteLine(DownloadSize.Of(temp, family == "chromium" ? new[] { profiles } : none, family == "gecko" ? new[] { profiles } : none)?.ToString() ?? "não sei");
                return 0;
            }
            if (args is ["--windows-notice"])
            {
                if (Application.Current == null) _ = new Application();
                Settings.Current.Modules["inbox"] = Settings.Current.ListenWindowsNotifications = true;
                var live = new WindowsNotificationService();
                int banners = 0;
                bool drawn = false;
                Hub.Banner += it => { if (it.Title == "Teste TzOrbity") { banners++; drawn = it.Icon is { IsCompletedSuccessfully: true, Result: not null }; } };
                live.Start();
                var frame = new System.Windows.Threading.DispatcherFrame();
                var until = DateTime.Now.AddSeconds(15);
                var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                tick.Tick += (_, _) => { if (banners > 0 || DateTime.Now > until) frame.Continue = false; };
                tick.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Check("um aviso real do Windows chega ao balão", banners == 1 && live.Active, live.Status);
                Check("e já chega com o ícone do aplicativo", drawn);
                live.Stop();
                return Report();
            }
            if (args is ["--reply"])
            {
                if (Application.Current == null) _ = new Application();
                BannerTests();
                WindowsNotificationDeduplication();
                WindowsNotificationsWithoutPackage();
                ReplyTests();
                ToastPhotoTests();
                AppLogoTests();
                return Report();
            }
            if (args is ["--levels", ..])      // --levels <pasta>: também fotografa cada combinação
            {
                MixerTests();
                LevelControlTests();
                SystemPageFits(args.ElementAtOrDefault(1));
                return Report();
            }
            if (args is ["--motion"])
            {
                Console.WriteLine("Teste parcial de movimento, posicionamento e letras");
                MotionTests();
                LyricsParsingTests();
                PlacementTests();
                FitSizes();
                return Report();
            }
            FlushAllTests();
            return RunTests();
        }
        finally
        {
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Directory.Delete(dir, true);
            Settings.Ephemeral = previousEphemeral;
        }
    }

    static void WaterHistoryTests()
    {
        string previous = Settings.DataDir;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            var today = DateTime.Today;
            string Date(int ago) => today.AddDays(-ago).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            string file = Path.Combine(dir, "water.json");
            File.WriteAllText(file, JsonSerializer.Serialize(new { Date = Date(1), Glasses = 4 }));
            var water = new WaterTracker();
            Check("migra os copos de ontem e zera hoje", water.DrinkingDaysMask == 2 && water.Glasses == 0);
            water.Set(1);
            water.Set(5);
            Check("vários copos marcam só um dia", water.DrinkingDaysMask == 3);
            water.Stop();
            var reopened = new WaterTracker();
            Check("histórico e copos persistem", reopened.DrinkingDaysMask == 3 && reopened.Glasses == 5);
            reopened.Set(0);
            Check("zerar desmarca apenas hoje", reopened.DrinkingDaysMask == 2);
            reopened.Stop();
            File.WriteAllText(file, JsonSerializer.Serialize(new WaterData { Date = Date(5), Glasses = 1, PreviousDaysMask = 6 }));
            var gap = new WaterTracker();
            Check("preserva lacunas e descarta o oitavo dia", gap.DrinkingDaysMask == 0b1100000);
            gap.Stop();
        }
        finally
        {
            Settings.DataDir = previous;
            Directory.Delete(dir, true);
        }
    }

    static void FocusAnimationTests()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        if (Application.Current == null) _ = new Application();
        bool reduced = SystemMotion.Reduced, animations = Settings.Current.Animations;
        // Passos determinísticos, sem aguardar vsync nem avançar animações de outros testes.
        var sinks = (List<IFrameSink>)typeof(MotionHost).GetField("Sinks",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var existing = sinks.ToHashSet();
        IFrameSink[] Added() => sinks.Where(s => !existing.Contains(s)).ToArray();
        void Advance(int frames, double dt)
        {
            for (int i = 0; i < frames; i++)
                foreach (var sink in Added())
                    if (!sink.Step(dt)) MotionHost.Detach(sink);
        }
        try
        {
            Settings.Current.Animations = true;
            SystemMotion.Reduced = false;
            bool paused = MotionHost.Paused;
            try
            {
                MotionHost.Paused = true;
                var tile = new Border();
                int before = MotionHost.SinksCount;
                K.FadeIn(tile, 100);
                Check("Entrada do item registra animações", MotionHost.SinksCount > before);
                Motion.Rest(tile);
                Check("Remover item em pausa libera as animações sem novo quadro", MotionHost.SinksCount == before);
            }
            finally { MotionHost.Paused = paused; }
            var tasks = Svc.Tasks;
            var first = new TaskItem { Text = "Primeira" };
            var second = new TaskItem { Text = "Segunda" };
            var tick = new HomeTaskTick();
            var complete = (Button)tick.Children[0];
            void RefreshTask() => tick.ShowTask(!first.Done ? first.Id : !second.Done ? second.Id : null);
            void ClickTask() => complete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try
            {
                tasks.Items.Add(first);
                tasks.Items.Add(second);
                tasks.Changed += RefreshTask;
                RefreshTask();
                ClickTask();
                ClickTask();
                Check("clique duplo na tela inicial conclui só a primeira tarefa",
                    first.Done && !second.Done && !complete.IsEnabled);
                Advance(120, 1d / 60);
                Check("marca de conclusão libera a próxima tarefa ao assentar",
                    complete.IsEnabled && System.Windows.Automation.AutomationProperties.GetName(complete).Contains(second.Text));
                ClickTask();
                Advance(120, 1d / 60);
                Check("sem tarefas restantes o botão fica desativado", second.Done && !complete.IsEnabled);
            }
            finally
            {
                tasks.Changed -= RefreshTask;
                tick.ShowTask(null, false);
                tasks.Items.Remove(first);
                tasks.Items.Remove(second);
                tasks.Save();
            }
            var water = new WaterSurface();
            water.Set(.25, true);
            Advance(3, 1d / 60);
            water.Set(.75, true);
            Advance(2, 1d / 30);
            Check("água retoma a onda sem duplicar o relógio", Added() is [WaterSurface]);
            Advance(60, 1d / 30);
            water.Set(.75, true);
            Check("água assenta e o mesmo nível não reinicia a onda", Added().Length == 0);
            water.Set(.5, true);
            water.Set(0, true);
            Check("zerar água interrompe a onda", Added().Length == 0);

            var timer = new TimerAction(() => { }, () => { });
            var reset = (Button)timer.Children[0];
            var toggle = (Button)timer.Children[1];
            string Name() => System.Windows.Automation.AutomationProperties.GetName(toggle);
            double Width() => ((RectangleGeometry)toggle.Clip).Rect.Width;
            timer.Set(true, true, true);
            Advance(5, 1d / 60);
            double partial = Width();
            Check("timer encolhe gradualmente", partial < timer.Width && partial > timer.Height);
            timer.Set(false, false, true);
            Check("inverter mantém a largura atual", Width() == partial);
            Advance(2, 1d / 60);
            timer.Set(true, true, true);
            timer.Set(false, true, true);
            Advance(120, 1d / 60);
            Check("reiniciar e pausar durante o movimento mantém Retomar e reinício",
                Name() == "Retomar" && reset.IsEnabled && reset.Opacity == 1 && Width() == timer.Height && Added().Length == 0);
            timer.Set(true, true, true);
            Advance(60, 1d / 30);
            Check("retomar oferece Pausar e volta ao repouso", Name() == "Pausar" && Added().Length == 0);
            SystemMotion.Reduced = true;
            timer.Set(false, false, true);
            Check("movimento reduzido restaura Iniciar imediatamente",
                Name() == "Iniciar" && !reset.IsEnabled && reset.Opacity == 0 && Width() == timer.Width && Added().Length == 0);
        }
        finally
        {
            foreach (var sink in Added())
                if (sink is ITrack track) track.Kill(); else MotionHost.Detach(sink);
            if (MotionHost.SinksCount == 0) MotionHost.Stop();
            SystemMotion.Reduced = reduced;
            Settings.Current.Animations = animations;
        }
    }

    static void EdgeAndDropTests()
    {
        Console.WriteLine("borda do timer e gota da barra");
        if (Application.Current == null) _ = new Application();
        bool reduced = SystemMotion.Reduced, paused = MotionHost.Paused;
        var sinks = (List<IFrameSink>)typeof(MotionHost).GetField("Sinks",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var existing = sinks.ToHashSet();
        var drop = new NavDrop();
        var edge = new EdgeTimer();
        try
        {
            SystemMotion.Reduced = false;
            MotionHost.Paused = true;           // passos à mão, sem vsync

            drop.To(10, false);
            Check("gota sem animar salta", drop.Head == 10 && drop.Tail == 10 && !sinks.Contains(drop));
            drop.To(200, true);
            bool finite = true, stretched = false, moving = true;
            for (int i = 0; i < 600 && moving; i++)
            {
                moving = drop.Step(1d / 120);
                finite &= double.IsFinite(drop.Head) && double.IsFinite(drop.Tail);
                stretched |= drop.Head - drop.Tail > 12;
            }
            Check("cabeça da gota vai na frente da cauda", stretched);
            Check("gota assenta com cabeça e cauda no alvo", !moving && finite && drop.Head == 200 && drop.Tail == 200,
                $"{drop.Head} / {drop.Tail}");

            double now = .2;
            edge.Source = _ => now;
            edge.Body(0, 230, 35, 17.5);
            edge.Show(1, 0);
            edge.Set(LiveKind.Timer, now, 60, false, true);
            Check("relógio curto anda entre os tiques", sinks.Contains(edge) && Math.Abs(edge.Lit - .2) < 1e-9);
            now = .6;
            edge.Step(1d / 30);
            Check("a borda enche com o tempo decorrido", Math.Abs(edge.Lit - .6) < 1e-9, $"{edge.Lit}");

            edge.Set(LiveKind.Stopwatch, .98, 60, false, true);
            edge.Set(LiveKind.Stopwatch, .01, 60, true, true);
            Check("a volta do cronômetro deixa um fantasma", edge.Lap > .99 && Math.Abs(edge.Lit - .01) < 1e-9, $"{edge.Lap} {edge.Lit}");

            edge.Finish();
            edge.Clear(true);
            Check("Clear durante o clarão não o apaga", edge.Flash > .99 && edge.Kind == LiveKind.None);

            edge.Set(LiveKind.Timer, .5, 3600, false, true);
            Check("relógio lento não anexa consumidor", !sinks.Contains(edge));
            edge.Set(LiveKind.Timer, .5, 60, false, true);
            bool attached = sinks.Contains(edge);
            edge.Show(0, 0);
            Check("borda invisível solta o consumidor", attached && !sinks.Contains(edge) && !edge.Step(1d / 30));
            edge.Set(LiveKind.Timer, .97, 60, true, true);
            edge.Set(LiveKind.Timer, .02, 60, true, true);
            Check("invisível, a borda salta sem fantasma nem corrida", edge.Lap == 0 && edge.Offset == 0 && Math.Abs(edge.Lit - .02) < 1e-9);
            edge.Show(1, 0);                    // recolhimento instantâneo: opaca antes do primeiro valor novo
            edge.Set(LiveKind.Timer, .6, 60, true, true);
            Check("reaparecendo opaca, o primeiro valor também salta", edge.Offset == 0 && Math.Abs(edge.Lit - .6) < 1e-9);
            edge.Set(LiveKind.Timer, .1, 60, true, true);
            Check("à vista, um salto de valor corre com a mola", edge.Offset > .4, $"{edge.Offset}");

            // A luz do começo já pareceu um defeito: era só uma mancha no canto de cima, à esquerda.
            var fresh = new EdgeTimer();
            fresh.Body(15, 230, 35, 17.5);
            fresh.Show(1, 0);
            fresh.Set(LiveKind.Timer, .02, 3600, false, false);
            fresh.Measure(new Size(260, 60));
            fresh.Arrange(new Rect(0, 0, 260, 60));
            fresh.UpdateLayout();
            var shot = new RenderTargetBitmap(260, 60, 96, 96, PixelFormats.Pbgra32);
            shot.Render(fresh);
            fresh.Stop();
            var dots = new byte[260 * 60 * 4];
            shot.CopyPixels(dots, 260 * 4, 0);
            int Light(int x, int y) => dots[(y * 260 + x) * 4 + 2];
            int Peak(int x0, int x1) => Enumerable.Range(x0, x1 - x0).SelectMany(x => Enumerable.Range(0, 60).Select(y => Light(x, y))).Max();
            Check("o timer começa a acender no meio da base, não num canto", Peak(125, 135) > 200 && Peak(0, 60) < 140 && Peak(200, 260) < 140, $"{Peak(125, 135)} / {Peak(0, 60)} / {Peak(200, 260)}");
            Check("e cresce igual para os dois lados", Enumerable.Range(0, 130).All(x => Math.Abs(Peak(x, x + 1) - Peak(259 - x, 260 - x)) <= 12));
        }
        finally
        {
            edge.Stop();
            drop.Stop();
            foreach (var sink in sinks.Where(s => !existing.Contains(s)).ToArray())
                if (sink is ITrack track) track.Kill(); else MotionHost.Detach(sink);
            MotionHost.Paused = paused;
            SystemMotion.Reduced = reduced;
        }
    }

    static void MotionTests()
    {
        Springs();
        ReduceMotion();
        Intensity();
        BatteryRingTests();
        Notch();
        HitRegion();
        Silhouette();
        Radial();
        BlinkTests();
        GameTests();
        AdaptiveTests();
    }

    static void AdaptiveTests()
    {
        Console.WriteLine("motor adaptativo e repouso profundo (Fases 7–8)");
        double acc = 0;
        Check("consumidor rápido anda todo quadro",
            MotionHost.ShouldStep(ref acc, 1 / 144.0, 0, 1, out double fastDt) && Math.Abs(fastDt - 1 / 144.0) < 1e-9);
        Check("consumidor lento espera o período", !MotionHost.ShouldStep(ref acc, 1 / 144.0, 1 / 30.0, 1, out _));
        acc = 0;
        bool fired = false;
        double step = 0;
        for (int i = 0; i < 6 && !fired; i++) fired = MotionHost.ShouldStep(ref acc, 1 / 60.0, 1 / 30.0, 1, out step);
        Check("consumidor lento dispara a ~30 FPS com o tempo acumulado", fired && Math.Abs(step - 1 / 30.0) < 0.005, $"passo {step:0.0000}");
        double accSlow = 0, stepSlow = 0;
        bool firedSlow = false;
        for (int i = 0; i < 6 && !firedSlow; i++) firedSlow = MotionHost.ShouldStep(ref accSlow, 1 / 60.0, 1 / 30.0, 0.5, out stepSlow);
        Check("qualidade 0,5 dobra o período do consumidor lento", firedSlow && Math.Abs(stepSlow - 2 / 30.0) < 0.02, $"passo {stepSlow:0.0000}");
        Check("carga alta reduz a qualidade em degrau", MotionHost.NextQuality(1.0, 3.0, 10, true, 0) == 0.75);
        Check("qualidade não cai abaixo de 0,5", MotionHost.NextQuality(0.5, 5.0, 40, false, 2) == 0.5);
        Check("desempenho leve recupera a qualidade", MotionHost.NextQuality(0.75, 0.5, 10, false, 0) == 1.0);
        Check("60 Hz no ritmo certo devolve a qualidade", MotionHost.NextQuality(0.5, 0.2, 16.9, false, 1) == 0.75);
        Check("máquina que não acompanha afina a névoa", MotionHost.NextQuality(1.0, 0.2, 41, false, 1) == 0.75);
        Check("faixa intermediária mantém a qualidade (histerese)", MotionHost.NextQuality(0.75, 1.5, 16, false, 2) == 0.75);
        Check("repouso profundo exige recolhida, assentada e 45 s ociosa",
            IslandWindow.ShouldDeepRest(true, true, false, false, false, IslandWindow.DeepRestIdleMs, IslandWindow.DeepRestCooldownMs));
        Check("repouso profundo não dispara expandida, em edição, dormindo ou no intervalo",
            !IslandWindow.ShouldDeepRest(false, true, false, false, false, 999999, 999999)
            && !IslandWindow.ShouldDeepRest(true, true, true, false, false, 999999, 999999)
            && !IslandWindow.ShouldDeepRest(true, true, false, true, false, 999999, 999999)
            && !IslandWindow.ShouldDeepRest(true, true, false, false, true, 999999, 999999)
            && !IslandWindow.ShouldDeepRest(true, true, false, false, false, 1000, 999999)
            && !IslandWindow.ShouldDeepRest(true, true, false, false, false, 999999, 1000));
    }

    static void GameTests()
    {
        Console.WriteLine("Modo jogo: perfis e retenção de avisos");
        var s = new AppSettings();
        Check("padrão: todas as ações em tela cheia", Game.Resolve(s, "cs2") == GameActions.All);
        Check("modo jogo desligado não faz nada", Game.Resolve(new AppSettings { GameMode = false }, "cs2") == GameActions.None);
        Check("sem app em primeiro plano não há modo jogo", Game.Resolve(s, "") == GameActions.None);
        s.GameDefaultActions = GameActions.HideEyes | GameActions.HoldBanners;
        Check("sem perfil, vale o padrão", Game.Resolve(s, "cs2") == (GameActions.HideEyes | GameActions.HoldBanners));
        s.GameProfiles.Add(new GameProfile { App = "CS2", Actions = GameActions.QuietAnimations });
        s.GameProfiles.Add(new GameProfile { App = "vlc", Actions = GameActions.None });
        Check("perfil do app substitui o padrão (sem diferenciar maiúsculas)", Game.Resolve(s, "cs2") == GameActions.QuietAnimations);
        Check("perfil sem ações tira o app do modo jogo", Game.Resolve(s, "VLC") == GameActions.None);
        var plain = new AppSettings();
        plain.GameProfiles.Add(new GameProfile { App = "meujogo" });
        Check("tela cheia que não é jogo só segura os avisos, e só com a ilha escondida",
            Game.ActionsFor(plain, "chrome", false, true) == GameActions.HoldBanners && Game.ActionsFor(plain, "chrome", false, false) == GameActions.None);
        Check("jogo reconhecido e app com perfil recebem as reduções",
            Game.ActionsFor(plain, "cs2", true, true) == GameActions.All && Game.ActionsFor(plain, "MeuJogo", false, false) == GameActions.All);
        Check("modo jogo desligado: no jogo nada muda, nem os avisos", Game.ActionsFor(new AppSettings { GameMode = false }, "cs2", true, true) == GameActions.None);
        string[] exes = { @"C:\Jogos\osulazer\current\osu!.exe" }, folders = { "Assetto Corsa", "current" };
        Check("jogo é o que o Windows reconheceu, a pasta da loja ou o Direct3D exclusivo",
            GameSense.Judge(@"c:\jogos\OSULAZER\current\osu!.exe", false, exes, folders)
            && GameSense.Judge(@"D:\x\Assetto Corsa\acs.exe", false, exes, folders)
            && GameSense.Judge(@"D:\SteamLibrary\steamapps\common\Terraria\Terraria.exe", false, exes, folders)
            && GameSense.Judge(@"D:\outro\jogo.exe", true, exes, folders) && GameSense.Judge("", true, exes, folders));
        var (listed, inFolders) = GameSense.Known();
        Check("a lista de jogos deste Windows é lida, e tudo que está nela é jogo", listed.All(e => GameSense.Judge(e, false, listed, inFolders)), $"{listed.Count} executáveis, {inFolders.Count} pastas");
        Check("navegador, trabalho e pasta comum não são jogo",
            !GameSense.Judge(@"C:\Program Files\Google\Chrome\Application\chrome.exe", true, exes, folders)
            && !GameSense.Judge(@"C:\Apps\current\editor.exe", false, exes, folders) && !GameSense.Judge("", false, exes, folders));
        Check("banner segurado por Não perturbar ou por modo jogo",
            !Hub.HoldRule(false, false) && Hub.HoldRule(true, false) && Hub.HoldRule(false, true));
        Check("ações descritas em português",
            Game.Describe(GameActions.None) == "nenhuma" &&
            Game.Describe(GameActions.QuietAnimations | GameActions.HideEyes) == "animações cortadas, olhos desligados" &&
            Game.Describe(GameActions.All) == "animações cortadas, olhos desligados, avisos segurados, serviços em pausa");
    }

    static void BlinkTests()
    {
        Console.WriteLine("Olhos da ilha recolhida");
        Check("intervalo de dois minutos e duração de 4,2 s",
            Tz.Blink.IntervalSeconds == 120 && Tz.Blink.Duration == 4.2);
        Check("olha à esquerda, à direita e volta ao centro antes de piscar",
            Tz.Blink.Sample(.85).Gaze <= -.999 && Tz.Blink.Sample(1.6).Gaze >= .999 &&
            Math.Abs(Tz.Blink.Sample(2.1).Gaze) <= .001 &&
            new[] { .85, 1.6, 2.1 }.All(t => Tz.Blink.Sample(t).Opacity >= .99));
        Check("os olhos somem fora da animação",
            new[] { -1d, 0d, Tz.Blink.Duration, Tz.Blink.Duration + 1 }
                .All(t => Tz.Blink.Sample(t).Opacity == 0));

        // Percorre o tempo simulado em milissegundos, sem esperar o relógio do Windows.
        int closures = 0, complete = 0;
        bool opened = false, closed = false, bounded = true;
        bool sequence = true;
        for (int ms = 0; ms <= Tz.Blink.Duration * 1000; ms++)
        {
            var (openness, opacity, gaze) = Tz.Blink.Sample(ms / 1000d);
            bounded &= openness is >= 0 and <= 1 && opacity is >= 0 and <= 1 && gaze is >= -1 and <= 1;
            if (opacity < .99) continue;
            if (ms < 2250 || ms > 3700) sequence &= openness >= .999;
            else sequence &= Math.Abs(gaze) <= .001;
            if (openness >= .999)
            {
                if (closed && opened) complete++;
                opened = true;
                closed = false;
            }
            else if (openness <= .001 && !closed)
            {
                closures++;
                closed = true;
            }
        }
        Check("abertura, opacidade e olhar permanecem nos limites", bounded);
        Check("as piscadas ocorrem com olhar centralizado entre 2,25 e 3,7 s", sequence);
        Check("duas piscadas completas enquanto os olhos estão visíveis",
            closures == 2 && complete == 2, $"{closures} fechamentos, {complete} ciclos");

        // O giro é limitado: além dele a ponta de fora passa para trás do rosto. Piso medido, com pequena folga.
        const double floor = 12.5;
        double thinnest = double.MaxValue;
        string thinnestAt = "";
        var shape = new Point[EyeBall.Points];
        for (double gx = -1; gx <= 1.001; gx += .1)
            for (double gy = -1; gy <= 1.001; gy += .1)
                for (int side = 0; side < 2; side++)
                    foreach (double open in new[] { 0d, .5, 1, 1.4 })
                        foreach (double happy in new[] { 0d, 1 })
                            foreach (double squint in new[] { 0d, 1 })
                            {
                                EyeBall.Contour(side, gx, gy, open, happy, squint, shape);
                                double wide = Box(Outline(shape)).Width;
                                if (wide >= thinnest) continue;
                                thinnest = wide;
                                thinnestAt = $"olho {side}, olhar {gx:0.0},{gy:0.0}, abertura {open}, feliz {happy}, desconfiado {squint}";
                            }
        Check($"os dois olhos aparecem em qualquer olhar (largura mínima de {floor} DIP)", thinnest >= floor,
            $"{thinnest:0.00} DIP ({thinnestAt})");
        Console.WriteLine($"  (olho mais estreito: {thinnest:0.00} DIP, {thinnestAt})");

        // Personalidade: expressões curtas, frequência, madrugada e modo quieto.
        bool moodBounds = true;
        foreach (var mood in Enum.GetValues<EyeMood>())
        {
            double dur = Tz.Blink.Length(mood);
            // Wake nasce de olhos fechados de propósito (a bolinha acabou de levar a batida do cometa).
            if (mood == EyeMood.Wake)
                Check("Wake começa de olhos fechados e termina abertos",
                    Tz.Blink.Sample(mood, .001).Openness <= .05 &&
                    Math.Abs(Tz.Blink.Sample(mood, dur - .001).Openness - 1) < .001,
                    $"início {Tz.Blink.Sample(mood, .001).Openness:0.000}, fim {Tz.Blink.Sample(mood, dur - .001).Openness:0.000}");
            else
                Check($"pálpebras entram e saem sem salto em {mood}",
                    Math.Abs(Tz.Blink.Sample(mood, .001).Openness - 1) < .001 &&
                    Math.Abs(Tz.Blink.Sample(mood, dur - .001).Openness - 1) < .001);
            moodBounds &= dur > 1 && dur <= Tz.Blink.Duration;
            for (int ms = 0; ms <= dur * 1000; ms += 25)
            {
                var (open, alpha, gaze, happy, squint) = Tz.Blink.Sample(mood, ms / 1000d, .8);
                moodBounds &= open is >= 0 and <= 1.4 && alpha is >= 0 and <= 1 && gaze is >= -1 and <= 1
                              && happy is >= 0 and <= 1 && squint is >= 0 and <= 1;
            }
        }
        Check("expressões ficam nos limites e têm duração própria", moodBounds);
        Check("felizes fecham em arco; assustados abrem além do normal; desconfiados estreitam um olho",
            Tz.Blink.Sample(EyeMood.Happy, .9).Openness <= .05 && Tz.Blink.Sample(EyeMood.Happy, .9).Happy >= .99 &&
            Tz.Blink.Sample(EyeMood.Startled, .6).Openness >= 1.25 &&
            Tz.Blink.Sample(EyeMood.Suspicious, 1.5).Squint >= .95 && Tz.Blink.Sample(EyeMood.Suspicious, 1.5).Gaze > .3);
        Check("frequência, madrugada e modo quieto espaçam as expressões",
            Tz.Blink.NextInterval(EyesFrequency.Low, false, new DateTime(2026, 1, 1, 12, 0, 0)) == 240 &&
            Tz.Blink.NextInterval(EyesFrequency.Normal, false, new DateTime(2026, 1, 1, 12, 0, 0)) == 120 &&
            Tz.Blink.NextInterval(EyesFrequency.High, false, new DateTime(2026, 1, 1, 12, 0, 0)) == 60 &&
            Tz.Blink.NextInterval(EyesFrequency.Normal, false, new DateTime(2026, 1, 1, 3, 0, 0)) == 180 &&
            Tz.Blink.NextInterval(EyesFrequency.Normal, true, new DateTime(2026, 1, 1, 12, 0, 0)) == 240);
        double low = 1, jump = 0, before = 0;
        for (double t = .6; t <= 1.2; t += 1d / 240) low = Math.Min(low, Tz.Blink.Sample(EyeMood.Happy, t).Happy);
        for (int i = 0; i <= (int)Math.Ceiling(Tz.Blink.Length(EyeMood.Happy) * 240); i++)
        {
            double now = Tz.Blink.Sample(EyeMood.Happy, i / 240d).Happy;
            jump = Math.Max(jump, Math.Abs(now - before));
            before = now;
        }
        Check("risada malvada: o sorriso treme entre 0,6 e 1,2 s e está cheio em 0,9 s",
            low < .85 && Tz.Blink.Sample(EyeMood.Happy, .9).Happy >= .99, $"mínimo {low:0.00}");
        Check("risada malvada sem saltos entre passos de 1/240 s", jump <= .1, $"maior salto {jump:0.000}");
        var eyeRng = new Random(7);
        Check("sorteio evita repetir; quieto só pisca; inatividade dá sono",
            Tz.Blink.PickMood(EyeMood.Blink, true, false, eyeRng) == EyeMood.Sleepy &&
            Tz.Blink.PickMood(EyeMood.Happy, false, true, eyeRng) == EyeMood.Blink &&
            new[] { EyeMood.Blink, EyeMood.Glance, EyeMood.Happy, EyeMood.Suspicious }.All(last =>
                Enumerable.Range(0, 20).All(_ =>
                {
                    var picked = Tz.Blink.PickMood(last, false, false, eyeRng);
                    return picked != last && picked is EyeMood.Blink or EyeMood.Glance or EyeMood.Happy or EyeMood.Suspicious;
                })));

        WakeTests();
        EyeBallTests();
        WatcherTests();

        const double width = 150, height = 36, scale = 1.25;
        Check("curiosidade abre os olhos e mantém a direção ao relaxar",
            Tz.Blink.Sample(EyeMood.Curious, .3, -.8).Openness > 1 &&
            Tz.Blink.Sample(EyeMood.Curious, 1.2, -.8) is { Openness: 1, Gaze: -.8 });
        var eyes = new BlinkEyes();
        var island = new Grid { Width = width, Height = height };
        island.Children.Add(eyes);
        island.Measure(new Size(width, height));
        island.Arrange(new Rect(0, 0, width, height));
        island.UpdateLayout();
        int w = (int)Math.Ceiling(width * scale), h = (int)Math.Ceiling(height * scale);
        var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var pixels = new byte[w * h * 4];
        void Render(int gaze)
        {
            eyes.SetPose(1, gaze);
            island.UpdateLayout();
            bmp.Clear();
            bmp.Render(island);
            bmp.CopyPixels(pixels, w * 4, 0);
            int opaque = 0, dark = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] != 255) continue;
                opaque++;
                if (pixels[i] < 250 || pixels[i + 1] < 250 || pixels[i + 2] < 250) dark++;
            }
            Check($"silhuetas brancas sem pixels opacos escuros (olhar {gaze})",
                opaque > 0 && dark == 0, $"{dark} escuros em {opaque} opacos");
        }
        Render(0);

        // Com mídia e tempo na faixa, os olhos andam para os dois lados e não passam da folga de cada um.
        (double L, double R) Span(double gaze)
        {
            eyes.SetPose(1, gaze);
            island.UpdateLayout();
            bmp.Clear();
            bmp.Render(island);
            bmp.CopyPixels(pixels, w * 4, 0);
            int first = w, last = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (WhiteInk(pixels, (y * w + x) * 4)) { first = Math.Min(first, x); last = Math.Max(last, x); }
            return (first / scale - width / 2, (last + 1) / scale - width / 2);
        }
        foreach (var (rl, rr) in new[] { (34d, 41d), (41d, 34d), (80d, 80d) })
        {
            eyes.SetRoom(rl, rr);
            var (a, m, b) = (Span(-1), Span(0), Span(1));
            Check($"olhos com vizinhos ({rl:0}/{rr:0}): vão para os dois lados sem encostar",
                a.L < m.L - 3 && b.R > m.R + 3 && a.L >= -rl - 1 / scale && b.R <= rr + 1 / scale,
                $"{a.L:0.0} · {m.L:0.0}/{m.R:0.0} · {b.R:0.0}");
        }
        eyes.SetRoom(double.PositiveInfinity, double.PositiveInfinity);
        Render(0);

        // Bordas externas dos pixels opacos. O último pixel de 187,5 px é parcial.
        Rect Ink(int start, int end)
        {
            Rect box = Rect.Empty;
            for (int y = 0; y < h; y++)
                for (int x = start; x < end; x++)
                    if (WhiteInk(pixels, (y * w + x) * 4))
                        box.Union(new Rect(x, y, 1, 1));
            return box;
        }
        var left = Ink(0, w / 2);
        var right = Ink(w / 2, w);
        string boxes = $"esquerda {left}, direita {right}";
        Check("olhos separados e espelhados a 125%",
            !left.IsEmpty && !right.IsEmpty && left.Right < right.Left &&
            Math.Abs(left.Left + right.Right - width * scale) <= 1 &&
            Math.Abs(left.Right + right.Left - width * scale) <= 1 &&
            left.Top == right.Top && left.Bottom == right.Bottom, boxes);
        Check("centro da tinta a até 0,5 px do centro da ilha a 125%",
            Math.Abs((left.Left + right.Right - width * scale) / 2) <= .5 &&
            Math.Abs((left.Top + left.Bottom - height * scale) / 2) <= .5 &&
            Math.Abs((right.Top + right.Bottom - height * scale) / 2) <= .5, boxes);
        foreach (int gaze in new[] { -1, 1 })
        {
            Render(gaze);
            var pair = Ink(0, w);
            Check($"os dois extremos do par se deslocam para a {(gaze < 0 ? "esquerda" : "direita")}",
                !pair.IsEmpty && (pair.Left - left.Left) * gaze >= 1 && (pair.Right - right.Right) * gaze >= 1,
                $"centro [{left.Left}, {right.Right}], deslocado [{pair.Left}, {pair.Right}]");
        }

        // Olhar vertical: a tinta acompanha e continua inteira dentro da pílula.
        Rect Vertical(double lookY)
        {
            eyes.SetPose(1, 0, 0, 0, lookY);
            island.UpdateLayout();
            bmp.Clear();
            bmp.Render(island);
            bmp.CopyPixels(pixels, w * 4, 0);
            return Ink(0, w);
        }
        var level = Vertical(0);
        foreach (int look in new[] { -1, 1 })
        {
            var pair = Vertical(look);
            string detail = $"centro y {level.Top}..{level.Bottom}, olhando {pair.Top}..{pair.Bottom}, pílula 0..{h}";
            Check($"olhar para {(look < 0 ? "cima sobe" : "baixo desce")} a tinta pelo menos 1 px",
                !pair.IsEmpty && ((pair.Top + pair.Bottom) - (level.Top + level.Bottom)) / 2 * look >= 1, detail);
            Check($"olhar para {(look < 0 ? "cima" : "baixo")} não é cortado pela altura da pílula",
                !pair.IsEmpty && pair.Top > 0 && pair.Bottom < h - 1, detail);
        }
        EyeStripTests();
    }

    /// <summary>A faixa de cima da ilha aberta: elemento de 12 DIP, com folga em volta para flagrar tinta fora dele.</summary>
    static void EyeStripTests()
    {
        const double width = 420, box = 40, strip = 12, scale = 1.25;
        var eyes = new BlinkEyes { Height = strip, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, (box - strip) / 2, 0, 0) };
        var root = new Grid { Width = width, Height = box };
        root.Children.Add(eyes);
        root.Measure(new Size(width, box));
        root.Arrange(new Rect(0, 0, width, box));
        root.UpdateLayout();
        int w = (int)Math.Ceiling(width * scale), h = (int)Math.Ceiling(box * scale);
        var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var pixels = new byte[w * h * 4];
        double first = (box - strip) / 2 * scale, end = (box + strip) / 2 * scale;
        // 1 = normal, 1,2 = normal olhando para cima na ilha, 1,4 = teto (assustado).
        foreach (double openness in new[] { 1d, 1.2, 1.4 })
        {
            int top = h, bottom = 0, empty = 0;
            string worst = "";
            foreach (double happy in new[] { 0d, 1 })
                foreach (int x in new[] { -1, 0, 1 })
                    foreach (int y in new[] { -1, 0, 1 })
                    {
                        eyes.SetPose(openness, x, happy, 0, y);
                        root.UpdateLayout();
                        bmp.Clear();
                        bmp.Render(root);
                        bmp.CopyPixels(pixels, w * 4, 0);
                        int a = h, b = 0;
                        for (int py = 0; py < h; py++)
                            for (int px = 0; px < w; px++)
                                if (WhiteInk(pixels, (py * w + px) * 4)) { a = Math.Min(a, py); b = Math.Max(b, py + 1); }
                        if (b == 0) { empty++; continue; }
                        if (a < top || b > bottom) worst = $"abertura {openness}, feliz {happy}, olhar {x},{y}: {a}..{b}";
                        top = Math.Min(top, a); bottom = Math.Max(bottom, b);
                    }
            Check($"faixa expandida de 12 DIP, abertura {openness}: tinta dentro do elemento em todos os olhares",
                empty == 0 && top >= Math.Floor(first) && bottom <= Math.Ceiling(end),
                $"tinta {top}..{bottom} px, elemento {first:0.#}..{end:0.#} px, {empty} poses vazias; {worst}");
            Console.WriteLine($"  (abertura {openness}: tinta {top}..{bottom} px; elemento {first:0.#}..{end:0.#} px)");
        }

        // Como na ilha: com a folga em volta, o olhar vertical aparece e o arregalado cresce, sem passar dela.
        const double hang = 2.5;
        root.Children.Remove(eyes);
        eyes = new BlinkEyes { Overhang = hang, Height = strip, VerticalAlignment = VerticalAlignment.Top, Margin = eyes.Margin };
        root.Children.Add(eyes);
        (int Top, int Bottom) Ink(double open, double x, double y)
        {
            eyes.SetPose(open, x, 0, 0, y);
            root.Measure(new Size(width, box));
            root.Arrange(new Rect(0, 0, width, box));
            root.UpdateLayout();
            bmp.Clear();
            bmp.Render(root);
            bmp.CopyPixels(pixels, w * 4, 0);
            int a = h, b = 0;
            for (int py = 0; py < h; py++)
                for (int px = 0; px < w; px++)
                    if (WhiteInk(pixels, (py * w + px) * 4)) { a = Math.Min(a, py); b = Math.Max(b, py + 1); }
            return (a, b);
        }
        var rest = Ink(1, 0, 0); var up = Ink(1, 0, -1); var down = Ink(1, 0, 1); var big = Ink(1.32, 0, 0);
        Check("ilha aberta: o olhar vertical desloca os olhos pelo menos 2 px a 125%",
            rest.Top - up.Top >= 2 && down.Bottom - rest.Bottom >= 2, $"centro {rest}, cima {up}, baixo {down}");
        Check("ilha aberta: arregalado fica pelo menos 2 px mais alto a 125%",
            big.Bottom - big.Top - (rest.Bottom - rest.Top) >= 2, $"aberto {rest}, arregalado {big}");
        bool held = true;
        string beyond = "";
        foreach (double open in new[] { 1d, 1.4 })
            foreach (int x in new[] { -1, 0, 1 })
                foreach (int y in new[] { -1, 0, 1 })
                {
                    var ink = Ink(open, x, y);
                    if (ink.Top >= Math.Floor(first - hang * scale) && ink.Bottom <= Math.Ceiling(end + hang * scale)) continue;
                    held = false; beyond = $"abertura {open}, olhar {x},{y}: {ink}";
                }
        Check("ilha aberta: a tinta não passa da folga em nenhum olhar", held, beyond);
    }

    static void WakeTests()
    {
        double dur = Tz.Blink.Length(EyeMood.Wake);
        double peak = 0, left = 0, right = 0;
        int blinks = 0;
        bool shut = false;
        for (int ms = 1; ms < dur * 1000; ms++)
        {
            var (open, _, gaze, happy, _) = Tz.Blink.Sample(EyeMood.Wake, ms / 1000d);
            peak = Math.Max(peak, open);
            left = Math.Min(left, gaze); right = Math.Max(right, gaze);
            // Entre abrir (0,6 s) e sorrir (1,86 s): só a piscada do meio.
            if (ms is < 600 or > 1860) continue;
            if (open <= .05 && !shut) { blinks++; shut = true; }
            else if (open >= .9 && happy <= 0) shut = false;
        }
        Check("Wake arregala os olhos", peak > 1.1, $"pico {peak:0.00}");
        Check("Wake olha para os dois lados", left <= -.5 && right >= .5, $"{left:0.00} a {right:0.00}");
        Check("Wake pisca uma vez no meio", blinks == 1, $"{blinks} piscadas");
        var end = Tz.Blink.Sample(EyeMood.Wake, dur - .5);   // 2,3 s: centro da risada, sorriso cheio
        Check("Wake termina sorrindo", end.Happy >= .95 && end.Openness <= .1 && end.Opacity >= .99,
            $"feliz {end.Happy:0.00}, abertura {end.Openness:0.00}, opacidade {end.Opacity:0.00}");
        double dip = 1;
        for (double t = 2.1; t <= 2.45; t += .005) dip = Math.Min(dip, Tz.Blink.Sample(EyeMood.Wake, t).Happy);
        Check("Wake ri: a risada treme em volta do sorriso cheio", dip is > .6 and < .85, $"mínimo {dip:0.00}");
    }

    /// <summary>Tinta dos olhos (Pbgra32): alfa alto e branco. O halo de acento, translúcido e colorido, fica de fora.</summary>
    static bool WhiteInk(byte[] pixels, int i)
    {
        int a = pixels[i + 3];
        return a >= 200 && pixels[i] >= a - 16 && pixels[i + 1] >= a - 16 && pixels[i + 2] >= a - 16;
    }

    /// <summary>O contorno (três Béziers) amostrado como polígono.</summary>
    static Point[] Outline(Point[] c)
    {
        const int steps = 96;
        var poly = new Point[3 * steps];
        for (int curve = 0; curve < 3; curve++)
            for (int i = 0; i < steps; i++)
                poly[curve * steps + i] = Bezier(c, curve * 3, (double)i / steps);
        return poly;
    }

    static Point Bezier(Point[] c, int first, double t)
    {
        double u = 1 - t, a = u * u * u, b = 3 * u * u * t, d = 3 * u * t * t, e = t * t * t;
        return new Point(a * c[first].X + b * c[first + 1].X + d * c[first + 2].X + e * c[first + 3].X,
            a * c[first].Y + b * c[first + 1].Y + d * c[first + 2].Y + e * c[first + 3].Y);
    }

    static Rect Box(Point[] poly)
    {
        double x = poly.Min(p => p.X), y = poly.Min(p => p.Y);
        return new Rect(x, y, poly.Max(p => p.X) - x, poly.Max(p => p.Y) - y);
    }

    static double Area(Point[] poly)
    {
        double sum = 0;
        for (int i = 0; i < poly.Length; i++)
        {
            Point a = poly[i], b = poly[(i + 1) % poly.Length];
            sum += a.X * b.Y - b.X * a.Y;
        }
        return Math.Abs(sum) / 2;
    }

    /// <summary>Maior corte vertical da lâmina: em cada coluna, da primeira à última borda.</summary>
    static double Thickness(Point[] poly)
    {
        var box = Box(poly);
        double most = 0;
        for (int column = 1; column < 400; column++)
        {
            double x = box.Left + box.Width * column / 400, top = double.MaxValue, bottom = double.MinValue;
            for (int i = 0; i < poly.Length; i++)
            {
                Point a = poly[i], b = poly[(i + 1) % poly.Length];
                if ((a.X - x) * (b.X - x) > 0 || a.X == b.X) continue;
                double y = a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
            most = Math.Max(most, bottom - top);
        }
        return most;
    }

    static void EyeBallTests()
    {
        Console.WriteLine("olhos na esfera (EyeBall)");
        Point[] Eye(int side, double x = 0, double y = 0, double open = 1, double happy = 0, double squint = 0)
        {
            var points = new Point[EyeBall.Points];
            EyeBall.Contour(side, x, y, open, happy, squint, points);
            return points;
        }
        var openings = Enumerable.Range(0, 29).Select(i => i / 20d).ToArray();   // 0 a 1,4
        double[] quarters = { 0, .25, .5, .75, 1 };

        bool mirrored = true, closedPath = true;
        foreach (double open in openings)
            foreach (double happy in quarters)
            {
                Point[] l = Eye(0, open: open, happy: happy), r = Eye(1, open: open, happy: happy);
                for (int i = 0; i < EyeBall.Points; i++) mirrored &= l[i].X == -r[i].X && l[i].Y == r[i].Y && r[i].X > 0;
                closedPath &= l[^1] == l[0] && r[^1] == r[0];
            }
        Check("de frente os contornos são espelhados exatos", mirrored);
        Check("contorno fechado: o último ponto é o primeiro", closedPath);

        // A identidade malvada: ponta de fora (ponto 0) alta, canto de dentro (ponto 3) baixo, sobrancelha descendo.
        double slant = double.MaxValue;
        string slantAt = "";
        bool descends = true;
        string rising = "";
        foreach (int side in new[] { 0, 1 })
            foreach (double open in openings)
                foreach (double happy in quarters)
                    foreach (double squint in quarters)
                    {
                        var c = Eye(side, open: open, happy: happy, squint: squint);
                        string pose = $"olho {side}, abertura {open}, feliz {happy}, desconfiado {squint}";
                        if (c[3].Y - c[0].Y < slant) { slant = c[3].Y - c[0].Y; slantAt = pose; }
                        double last = c[0].Y;
                        for (int i = 1; i <= 96; i++)
                        {
                            double y = Bezier(c, 0, i / 96d).Y;
                            if (y < last - 1e-9) { descends = false; rising = pose; }
                            last = y;
                        }
                        descends &= Math.Abs(c[0].X) > Math.Abs(c[3].X);
                    }
        Check("olhos malvados: a ponta de fora fica pelo menos 4 DIP acima do canto de dentro em toda pose", slant >= 4,
            $"{slant:0.00} DIP ({slantAt})");
        Console.WriteLine($"  (menor inclinação: {slant:0.00} DIP, {slantAt})");
        Check("olhos malvados: a sobrancelha desce de fora para dentro em toda pose", descends, rising);

        // Também com o rosto virado, em todo o alcance de quem segue o cursor.
        double turned = double.MaxValue, glaring = double.MaxValue;
        for (int a = 0; a < 48; a++)
            foreach (double far in new[] { .3, .6, Tz.Eyes.Far })
                foreach (int side in new[] { 0, 1 })
                    foreach (double open in openings)
                    {
                        var c = Eye(side, far * Math.Cos(a * Math.PI / 24), far * Math.Sin(a * Math.PI / 24), open);
                        turned = Math.Min(turned, c[3].Y - c[0].Y);
                        if (open >= .6) glaring = Math.Min(glaring, c[3].Y - c[0].Y);
                    }
        Check("olhos malvados: a inclinação resiste a qualquer olhar", turned > 0 && glaring >= 4,
            $"{turned:0.00} DIP; aberto {glaring:0.00}");
        Console.WriteLine($"  (menor inclinação com o rosto virado: {turned:0.00} DIP; aberto {glaring:0.00})");
        double Lean(double x, double y) => Eye(1, x, y)[0].Y - Eye(0, x, y)[0].Y;   // ponta direita menos a esquerda
        Check("o par inclina nas diagonais, em espelho, e não nos eixos",
            Lean(.6, .6) < -1 && Lean(-.6, .6) > 1 && Lean(.6, -.6) > 1 && Lean(-.6, -.6) < -1
            && Math.Abs(Lean(.6, 0)) < 1e-9 && Math.Abs(Lean(0, .6)) < 1e-9, $"{Lean(.6, .6):0.00} DIP");

        Rect front0 = Box(Outline(Eye(0))), front1 = Box(Outline(Eye(1)));
        double Mid(Rect box) => box.Left + box.Width / 2;
        bool moves = true, narrower = true;
        string widths = "";
        foreach (double x in new[] { .2, .5, Tz.Eyes.Far, 1 })
        {
            Rect right0 = Box(Outline(Eye(0, x))), right1 = Box(Outline(Eye(1, x)));
            Rect left0 = Box(Outline(Eye(0, -x))), left1 = Box(Outline(Eye(1, -x)));
            moves &= Mid(right0) > Mid(front0) && Mid(right1) > Mid(front1) && Mid(left0) < Mid(front0) && Mid(left1) < Mid(front1)
                && Math.Abs(Mid(left0) + Mid(right1)) < 1e-9 && Math.Abs(Mid(left1) + Mid(right0)) < 1e-9;
            narrower &= right1.Width < right0.Width && left0.Width < left1.Width
                && Math.Abs(right1.Width - left0.Width) < 1e-9 && Math.Abs(right0.Width - left1.Width) < 1e-9;
            widths = $"olhar {x}: {right0.Width:0.00} e {right1.Width:0.00}";
        }
        Check("olhar para um lado leva os dois olhos para ele, em espelho", moves);
        Check("o olho da borda fica mais estreito que o outro, em espelho", narrower, widths);

        bool finite = true, inside = true, apart = true;
        double farthest = 0, gap = double.MaxValue;
        double[] looks = { -1, -.85, -.5, -.2, 0, .2, .5, .85, 1 };
        foreach (double x in looks)
            foreach (double y in looks)
                foreach (double open in openings)
                    foreach (double happy in new[] { 0, .5, 1 })
                        foreach (double squint in new[] { 0, .5, 1 })
                        {
                            Point[] l = Eye(0, x, y, open, happy, squint), r = Eye(1, x, y, open, happy, squint);
                            foreach (var p in l.Concat(r))
                            {
                                finite &= double.IsFinite(p.X) && double.IsFinite(p.Y);
                                farthest = Math.Max(farthest, Math.Sqrt(p.X * p.X + p.Y * p.Y));
                            }
                            gap = Math.Min(gap, r[3].X - l[3].X);
                        }
        inside = farthest <= Tz.Eyes.Radius + 1e-9;
        apart = gap > 0;
        Check("pontos sempre finitos na varredura", finite);
        Check("nenhum ponto sai do raio do rosto", inside, $"{farthest:0.00} de {Tz.Eyes.Radius}");
        Check("os dois olhos nunca se cruzam (canto de dentro do esquerdo à esquerda do direito)", apart, $"menor vão {gap:0.00} DIP");

        double shut = Thickness(Outline(Eye(1, open: 0))) + Tz.Eyes.Edge, wideOpen = Thickness(Outline(Eye(1))) + Tz.Eyes.Edge;
        Check("fechado é um corte fino: menos da metade da lâmina aberta", shut < wideOpen / 2, $"{shut:0.00} e {wideOpen:0.00} DIP");
        Console.WriteLine($"  (lâmina na vertical: fechada {shut:0.00} DIP, aberta {wideOpen:0.00} DIP)");
        bool shrinks = true;
        foreach (int side in new[] { 0, 1 })
        {
            double last = -1;
            foreach (double open in openings)
            {
                double area = Area(Outline(Eye(side, open: open)));
                shrinks &= area > last;
                last = area;
            }
        }
        Check("fechar diminui a área da lâmina sem voltar", shrinks);

        bool rises = EyeBall.Rise(0, 1) == 0 && EyeBall.Rise(-5, 1) == 0 && EyeBall.Rise(5, 0) == 0 && EyeBall.Rise(1000, 1) == 1;
        double risen = 0;
        for (double room = 0; room <= 40; room += .25)
        {
            double v = EyeBall.Rise(room, 1);
            rises &= v is >= 0 and <= 1 && v >= risen;
            risen = v;
        }
        Check("Rise fica em 0..1, cresce com a folga e é 0 com escala 0", rises);
        bool reaches = true;
        double reached = 0;
        for (double x = 0; x <= 1.001; x += .05)
        {
            double v = EyeBall.Reach(x);
            reaches &= v > reached && v <= Tz.Eyes.Radius && Math.Abs(v - EyeBall.Reach(-x)) < 1e-9;
            reached = v;
        }
        Check("Reach cresce com o olhar, para os dois lados, e nunca passa do raio", reaches, $"máximo {reached:0.00}");

        double Height(double open)
        {
            var box = Box(Outline(Eye(1, open: open)));
            return Math.Max(-box.Top, box.Bottom) + Tz.Eyes.Edge / 2;
        }
        double half = front1.Right + Tz.Eyes.Edge / 2;
        Check("HalfWidth, HalfHeight e WideHeight batem com a caixa do contorno mais o traço",
            Math.Abs(half - Tz.Eyes.HalfWidth) <= .15 && Math.Abs(Height(1) - Tz.Eyes.HalfHeight) <= .15
            && Math.Abs(Height(1.4) - Tz.Eyes.WideHeight) <= .15, $"{half:0.00}, {Height(1):0.00}, {Height(1.4):0.00}");

        var zero = EyeBall.Aim(0, 0, 70);
        Check("Aim no centro é zero", zero == (0, 0));
        bool limited = true, monotonic = true, direction = true;
        foreach (var (dx, dy) in new[] { (1d, 0d), (-1d, 0d), (0d, 1d), (0d, -1d), (.6, .8), (-.8, .6) })
        {
            double last = 0;
            for (int d = 1; d <= 2000; d += 7)
            {
                var (x, y) = EyeBall.Aim(dx * d, dy * d, 70);
                double m = Math.Sqrt(x * x + y * y);
                limited &= m <= Tz.Eyes.Far + 1e-9;
                monotonic &= m >= last - 1e-12;
                direction &= Math.Abs(x * dy - y * dx) < 1e-9 && x * dx + y * dy > 0;
                last = m;
            }
            limited &= Math.Abs(last - Tz.Eyes.Far) < 1e-9;
        }
        Check("Aim para no limite Far", limited);
        Check("Aim cresce com a distância sem voltar", monotonic);
        Check("Aim aponta na direção do alvo", direction);
        Check("Aim é seguro com NaN, infinito e alcance inválido",
            EyeBall.Aim(double.NaN, 1, 70) == (0, 0) && EyeBall.Aim(1, double.NaN, 70) == (0, 0)
            && EyeBall.Aim(double.PositiveInfinity, 0, 70) == (0, 0) && EyeBall.Aim(10, 10, 0) == (0, 0)
            && EyeBall.Aim(10, 10, -1) == (0, 0) && EyeBall.Aim(10, 10, double.NaN) == (0, 0));

        double step = 0, prev = EyeBall.Lid(-.01), low = 1;
        for (double s = -.01; s <= Tz.Eyes.BlinkTime + .01; s += .001)
        {
            double v = EyeBall.Lid(s);
            step = Math.Max(step, Math.Abs(v - prev));
            low = Math.Min(low, v);
            prev = v;
        }
        Check("piscada: 1 fora, fecha no meio",
            EyeBall.Lid(-1) == 1 && EyeBall.Lid(0) == 1 && EyeBall.Lid(Tz.Eyes.BlinkTime) == 1 && EyeBall.Lid(9) == 1
            && EyeBall.Lid(Tz.Eyes.BlinkTime / 2) < .05 && low >= 0);
        Check("piscada é contínua", step < .02, $"maior passo em 1 ms {step:0.000}");
    }

    static void WatcherTests()
    {
        Console.WriteLine("bolinha que assiste ao cometa");
        const double w = 1000, h = 800, cx = 500, top = 24;
        foreach (var intensity in new[] { MotionIntensity.Discreet, MotionIntensity.Natural, MotionIntensity.Expressive })
        {
            var (rx, ry) = CometIntro.Orbit(w, h, cx, top, intensity);
            double flight = CometIntro.Duration(intensity);
            CometWatcher At(double t) => CometIntro.Watcher(t, flight, cx, top, rx, ry);

            Check($"{intensity}: a bolinha não existe antes de acordar",
                At(0) == default && At(Tz.Comet.WatcherIn / 2) == default && At(Tz.Comet.WatcherIn) == default);

            bool bounded = true, aims = true;
            double fear = 0, jumpScale = 0, jumpOpen = 0, jumpLook = 0;
            var prev = At(Tz.Comet.WatcherIn);
            int n = (int)Math.Ceiling(flight * 240);
            for (int i = 0; i <= n; i++)
            {
                double t = (double)i / n;
                var v = At(t);
                bounded &= v.Scale is >= 0 and <= 1.2 && v.Openness is >= 0 and <= 1.4
                    && Math.Abs(v.LookX) <= Tz.Eyes.Far && Math.Abs(v.LookY) <= Tz.Eyes.Far;
                if (t is >= .25 and <= .75)
                {
                    var p = CometIntro.Pose(t, cx, top, rx, ry);
                    if (Math.Abs(p.X - cx) > 40) aims &= Math.Sign(v.LookX) == Math.Sign(p.X - cx);
                    if (p.Y - top > 20) aims &= v.LookY > 0;
                }
                if (t is >= .8 and <= .93) fear = Math.Max(fear, v.Openness);
                if (prev.Scale > 0)
                {
                    jumpScale = Math.Max(jumpScale, Math.Abs(v.Scale - prev.Scale));
                    jumpOpen = Math.Max(jumpOpen, Math.Abs(v.Openness - prev.Openness));
                    jumpLook = Math.Max(jumpLook, Math.Max(Math.Abs(v.LookX - prev.LookX), Math.Abs(v.LookY - prev.LookY)));
                }
                prev = v;
            }
            Check($"{intensity}: escala, abertura e olhar ficam nos limites", bounded);
            Check($"{intensity}: o olhar aponta para o cometa no meio do voo", aims);
            Check($"{intensity}: arregala perto do fim", fear > 1.1, $"pico {fear:0.00}");
            Check($"{intensity}: olhos fechados na batida", At(1).Openness <= .05 && At(1).Scale > 0, $"{At(1)}");
            Check($"{intensity}: sem saltos entre passos de 1/240 s",
                jumpScale <= .15 && jumpOpen <= .2 && jumpLook <= .1,
                $"escala {jumpScale:0.000}, abertura {jumpOpen:0.000}, olhar {jumpLook:0.000}");
        }
    }

    static void LyricsParsingTests()
    {
        Console.WriteLine("letras locais: título de vídeo e sincronização LRC");
        var track = LyricsService.Clean("Luar - Horizonte (Official Video) [4K]", "Luar - Topic");
        Check("extrai faixa e artista do vídeo", track == ("Horizonte", "Luar"));
        Check("limpa o sufixo do canal sem perder o título",
            LyricsService.Clean("Céu Azul [Lyrics]", "LuarVEVO") == ("Céu Azul", "Luar"));

        var lines = LyricsService.ParseLrc("[ar:Luar]\r\n[offset:+250]\r\n[01:02.50][00:03.5] Refrão\r\n" +
            "linha sem marcação\r\n[00:00.125] Início\r\n[00:10] Meio");
        Check("ignora metadados e linhas sem marcação de tempo", lines.Count == 4 &&
            LyricsService.ParseLrc("verso sem tempo\n[ti:Faixa]").Count == 0);
        Check("preserva uma ocorrência para cada marca do refrão",
            lines.Where(l => l.Text == "Refrão").Select(l => l.Time).SequenceEqual(new[] { 3.25, 62.25 }));
        Check("aplica offset positivo sem gerar tempo negativo e ordena a letra",
            lines.Select(l => l.Time).SequenceEqual(new[] { 0d, 3.25, 9.75, 62.25 }));
        Check("letra com número absurdo não derruba a leitura",
            LyricsService.ParseLrc("[offset:99999999999]\n[offset:0]\n[00:02.00] Fica").Single().Text == "Fica");
        var delayed = LyricsService.ParseLrc("[offset:-500]\n[00:02.125] Final");
        Check("offset negativo atrasa a linha em milissegundos",
            delayed.Count == 1 && delayed[0] == new LyricLine(2.625, "Final"));
    }

    static void NotifyFailureTests()
    {
        Console.WriteLine("avisos: Hub.Notify sem Application WPF");
        Check("pré-condição: nenhuma Application criada ainda", Application.Current == null);
        Diagnostics.Clear();
        Hub.ClearInbox();
        long before = Diagnostics.Errors;
        bool threw = false;
        try { Hub.Notify("TzOrbity", "Aviso sem janela", "texto de teste"); }
        catch { threw = true; }
        Check("Notify sem Application não lança", !threw);
        Check("aviso sem Application não entra no Inbox", Hub.Inbox.Count == 0);
        var recent = Diagnostics.Recent(1).FirstOrDefault();
        Check("falha do aviso entra no Diagnóstico", Diagnostics.Errors == before + 1
            && recent != null && recent.Signature.Length > 0);
        Hub.ClearInbox();
        Diagnostics.Clear();
    }

    static void AccentTests()
    {
        if (Application.Current == null) _ = new Application();
        var tint = K.AccentTint(0x26);
        var gradient = K.AccentGradient;
        var rim = K.AccentStop(0x5C, 0);
        _ = new RingProgress();
        _ = new Waveform();
        Check("configuração antiga mantém o verde lime", JsonSerializer.Deserialize<AppSettings>("{}")!.AccentId == "lime");
        Check("cinco cores distintas", K.Accents.Select(x => x.Color).Distinct().Count() == 5);
        foreach (var option in K.Accents)
        {
            var json = JsonSerializer.Serialize(new AppSettings { AccentId = option.Id });
            var saved = JsonSerializer.Deserialize<AppSettings>(json)!;
            Check($"aplica {option.Name} sem recriar controles", K.SetAccent(saved.AccentId) == option.Id
                && K.Accent.Color == option.Color && tint.Color == (option.Color with { A = 0x26 })
                && rim.Color == (option.Color with { A = 0x5C })
                && gradient.GradientStops[0].Color == option.Color && gradient.GradientStops[1].Color == K.AccentDeep.Color);
        }
        Check("cor desconhecida volta ao padrão", K.SetAccent("outra") == "lime" && K.Accent.Color == K.Accents[0].Color);
    }

    static int RunTests()
    {
        NotifyFailureTests();   // primeiro: prova o aviso sem nenhuma Application WPF criada
        AccentTests();
        CaptureRequestTests();
        MotionTests();
        LyricsParsingTests();
        ClaudeHooksTests();
        AgentHooksTests();
        AtomicFileTests();
        BackupRoundTrip();
        BackupRejectsTraversal();
        BackupManifest();
        BackupImages();
        BackupRejectsInvalid();
        RunVaultGroup(BackupClipboardVault);
        RunVaultGroup(BackupPortable);
        RunVaultGroup(ClipboardImageFailure);
        RunVaultGroup(ClipboardVaultReadFailure);
        RunVaultGroup(ClipboardUnpinCommit);
        BackupRollback();
        BackupExportFailure();
        BackupPending();
        BackupInterruptedJournal();
        CalendarRecurrence();
        TaskRecurrence();
        TaskUndoAfterDue();
        LogRotation();
        Durations();
        IpcReaderTests();
        DiagnosticsGroups();
        Supervisor();
        IsolateTests();
        CometTests();
        BondTests();
        StyleHopTests();
        FaultTests();
        MixerTests();
        LevelControlTests();
        SystemPageFits();
        EnduranceTests();
        ClaudeSessionTests();
        BannerTests();
        WelcomeSetting();
        ShotArgs();
        ShotInk();
        PlacementTests();
        FitSizes();
        CollapsedLimits();
        HomeBoardTests();
        HomeEditTests();
        MeetingLinkTests();
        HomeListTests();
        HomeSettingsCompat();
        UpdatePlanTests();
        SecurityCoreTests();
        SecurityOrbTests();
        WhatsAppSendTests();
        HeldNoticeTests();
        SecurityNetTests();
        SecurityDataTests();
        SecurityBackupTests();
        SecurityVaultTests();
        SecurityInputTests();
        BootGuardTests();
        ErrorAlertTests();
        IslandHealthTests();
        OrderingTests();
        HomeSectionTests();
        WeatherTests();
        MediaFitTests();
        GlassBlurTests();
        RailHugTests();
        FocusLogTests();
        WaterHistoryTests();
        FocusAnimationTests();
        EdgeAndDropTests();
        FocusFillTests();
        ScheduleInputTests();
        ShortcutTests();
        RoutineTests();
        MicDndTests();
        PageCacheTests();
        YouTubeTests();
        OrbUnderstanding();
        OrbCallPrint();
        OrbLife();
        OrbIntelligence();
        WhatsAppDrafts();
        WindowsNotificationDeduplication();
        WindowsNotificationsWithoutPackage();
        ReplyTests();
        ToastPhotoTests();
        AppLogoTests();
        MediaPillTests();
        SnakeTests();
        NavAndCoverTests();
        ShelfTests();
        ShelfMigrationTests();
        RepairMediaTests();
        DeleteUserDataTests();
        RebrandTests();
        FileTrayDetectionTests();
        DownloadMonitorTests();
        DownloadSizeTests();
        DownloadMiniTests();
        SettingsMigrationTests();
        SettingsSubscriberTests();
        LoadToolSessionTests();
        SettingsSearchTests();
        HotkeyTests();
        ResetKeepsVersionsTests();
        CityNameTests();
        SettingsWindowTests();
        PasswordDialogTests();
        SoakTests();
        return Report();
    }

    static void SoakTests()
    {
        Console.WriteLine("estabilidade (--soak): folga de handles, heap e erros");
        var b = new Soak.Sample(20, 25, 100, 0);
        var ok = Soak.Compare(b, new Soak.Sample(22, 27, 102.5, 0));
        Check("crescimento dentro da folga passa", ok.Ok && ok.Text.Contains("GDI +2") && ok.Text.Contains("USER +2"), ok.Text);
        var same = Soak.Compare(b, b);
        Check("amostras iguais passam com crescimento zero", same.Ok && same.Text.Contains("+0") && same.Text.Contains("heap 0"), same.Text);
        var gdi = Soak.Compare(b, new Soak.Sample(40, 25, 100, 0));
        Check("vazamento de handles GDI reprova", !gdi.Ok && gdi.Text.Contains("FALHOU"), gdi.Text);
        var user = Soak.Compare(b, new Soak.Sample(20, 40, 100, 0));
        Check("vazamento de handles USER reprova", !user.Ok && user.Text.Contains("FALHOU"), user.Text);
        var heap = Soak.Compare(b, new Soak.Sample(20, 25, 120, 0));
        Check("heap crescendo acima da folga reprova", !heap.Ok && heap.Text.Contains("FALHOU"), heap.Text);
        var err = Soak.Compare(b, new Soak.Sample(20, 25, 100, 2));
        Check("erro novo na sessão reprova", !err.Ok && err.Text.Contains("2 erro(s)"), err.Text);
        var priorError = b with { Errors = 1 };
        Check("erro na baseline reprova mesmo sem novos erros", !Soak.Compare(priorError, priorError).Ok);
        var zeroGdi = b with { Gdi = 0 };
        var zeroUser = b with { User = 0 };
        Check("GDI zerado no fim reprova", !Soak.Compare(b, zeroGdi).Ok);
        Check("USER zerado no fim reprova", !Soak.Compare(b, zeroUser).Ok);
        Check("GDI zerado na baseline reprova", !Soak.Compare(zeroGdi, b with { Gdi = 1 }).Ok);
        Check("USER zerado na baseline reprova", !Soak.Compare(zeroUser, b with { User = 1 }).Ok);
        Check("handles que diminuem também passam", Soak.Compare(b, new Soak.Sample(18, 23, 99, 0)).Ok);
    }

    static int Report()
    {
        Console.WriteLine($"\n{_pass} passaram, {_fail} falharam");
        return _fail == 0 ? 0 : 1;
    }

    /// <summary>
    /// Relato de 25/12/2026: sem IA ligada, "enviar mensagem", "enviar mensagem no whatsapp" e "enviar mensagem para yuri"
    /// davam "Não entendi", com a voz ensinada duas vezes.
    /// </summary>
    static void VoiceWithoutAi()
    {
        const global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence High = global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High,
            Low = global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low, Rejected = global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Rejected;
        string ia = Settings.Current.OrbAi;
        var before = Svc.Contacts.Items;
        Settings.Current.OrbAi = "";
        Svc.Contacts.Replace(Array.Empty<Contact>());
        try
        {
            var g = OrbService.Build();
            foreach (var said in new[] { "enviar mensagem", "enviar mensagem no whatsapp", "enviar uma mensagem", "envia uma mensagem no whatsapp", "mande uma mensagem", "quero mandar uma mensagem", "mandar um zap" })
                Check($"\"{said}\" é entendido por voz", g.Resolve(said)?.Command is { Verb: OrbVerb.Message, Arg: "" });
            foreach (var said in new[] { "enviar mensagem para yuri", "mandar mensagem pro yuri", "enviar uma mensagem para o yuri", "enviar mensagem para yuri no whatsapp" })
                Check($"\"{said}\" vale sem nenhum contato guardado", g.Resolve(said)?.Command is { Verb: OrbVerb.Message, Arg: "yuri" });
            Check("com o chamado na frente também", g.Resolve("e aí orb enviar uma mensagem no whatsapp") is { Called: true, Command.Verb: OrbVerb.Message });
            var lines = g.Lines();
            Check("a lista continua sem repetidos e num tamanho que o Windows prepara rápido", lines.Distinct().Count() == lines.Count && lines.Count < 21_000 && lines.Except(OrbGrammar.Others).All(l => g.Resolve(l) != null), lines.Count + " frases");
            Check("um nome solto não toma o lugar de um pedido", g.Resolve("sara") == null && g.Resolve("para")?.Command.Verb == OrbVerb.Stop && g.Resolve("thaís") == null);
            var names = OrbGrammar.Answers(OrbGrammar.Names);
            Check("depois de \"Para quem?\" o nome vale sozinho", names.Resolve("yuri")?.Command is { Arg: "yuri" } && names.Resolve("pra sara")?.Command is { Arg: "sara" } && names.Resolve("cancelar")?.Command.Verb == OrbVerb.Cancel);

            var done = new List<OrbVerb>();
            OrbService Fresh() { done.Clear(); return new OrbService { Execute = c => { done.Add(c.Verb); return Task.FromResult(("fiz " + c.Verb, "")); } }; }
            void Say(OrbService orb, string text, global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence sure)
            {
                for (int t = 0; t < 900; t += 50) orb.EarAsync(.3, 50).GetAwaiter().GetResult();
                if (text.Length > 0) orb.Catch(text, sure, TimeSpan.FromMilliseconds(900));
                for (int t = 0; t < 2000 && orb.Speaking; t += 50) orb.EarAsync(.005, 50).GetAwaiter().GetResult();
            }
            void Call(OrbService orb) => orb.Catch("e aí orb", High, TimeSpan.FromMilliseconds(700));

            var orb = Fresh(); Call(orb); Say(orb, "enviar mensagem", High);
            Check("pedir uma mensagem pergunta para quem e continua ouvindo o nome", orb is { Attentive: true, Reply.Title: "Para quem?", Pending: { Who: "", Text: "" } }, orb.Reply.Title);
            orb.HearAsync("e aí orb", High).GetAwaiter().GetResult();
            Check("chamar de novo larga a pergunta", orb.Reply.Title == "Pode falar" && orb.Pending == null);

            orb = Fresh(); Call(orb); Say(orb, "enviar mensagem para yuri", High);
            Check("com o nome, só falta o texto, e o microfone sai de cena", orb is { Attentive: false, Awake: false, Pending: { Who: "Yuri", Text: "" }, Reply.Title: "O que escrever para Yuri?" } && orb.Reply.Text.StartsWith("Escreva na ilha"), orb.Reply.Title);

            foreach (var sure in new[] { Low, Rejected })
            {
                orb = Fresh(); Call(orb); Say(orb, "enviar mensagem para daniel", sure);
                Check($"mensagem mal ouvida ({sure}) pergunta para quem, sem chutar o nome", orb is { Reply.Title: "Para quem?", Pending: { Who: "" } }, orb.Reply.Title);
            }

            orb = Fresh(); Call(orb); Say(orb, "próxima música", Low);
            Check("pedido incerto vira pergunta, e nada é feito", orb is { Attentive: true } && orb.Reply.Title == "Foi \"próxima música\"?" && done.Count == 0, orb.Reply.Title);
            Say(orb, "sim", High);
            Check("\"sim\" confirma", done is [OrbVerb.Next], string.Join(",", done));
            orb = Fresh(); Call(orb); Say(orb, "próxima música", Low); Say(orb, "próxima música", Low);
            Check("repetir também confirma", done is [OrbVerb.Next]);
            orb = Fresh(); Call(orb); Say(orb, "próxima música", Low); Say(orb, "silenciar", Low);
            Check("dois palpites diferentes não fazem nada", done.Count == 0 && orb is { Attentive: false, Reply.Title: "Não entendi" });
            orb = Fresh(); Call(orb); Say(orb, "próxima música", Rejected);
            Check("ruído parecido com um pedido não vira palpite", done.Count == 0 && orb.Reply.Title == "Não entendi" && orb.Reply.Text.Contains("enviar mensagem"));
            orb = Fresh(); Call(orb); Say(orb, "sim", High);
            Check("\"sim\" sem pergunta não faz nada", done.Count == 0 && orb.Reply.Title == "Não entendi", orb.Reply.Title);
        }
        finally { Settings.Current.OrbAi = ia; Svc.Contacts.Replace(before); }
    }

    static void BannerTests()
    {
        Console.WriteLine("balão de notificação");
        Point from = new(210, 18), to = new(41, 42);
        Check("a gota sai do centro da pílula e chega no ícone",
            BannerIntro.Drop(BannerIntro.Travel(0), from, to, 70) == from
            && (BannerIntro.Drop(BannerIntro.Travel(BannerIntro.Impact), from, to, 70) - to).Length < 1e-6);
        bool inside = true, finite = true;
        for (double t = 0; t <= BannerIntro.Total + .2; t += 1 / 240d)
        {
            var p = BannerIntro.Drop(BannerIntro.Travel(t), from, to, 70);
            inside &= p.X > 0 && p.X < 420 && p.Y > 0 && p.Y < BannerCard.High;
            finite &= double.IsFinite(BannerIntro.Pop(t)) && double.IsFinite(BannerIntro.Swing(t)) && BannerIntro.Pop(t) is >= 0 and < 1.35;
        }
        Check("a gota nunca sai do cartão", inside);
        Check("a mola do ícone é finita e passa pouco do alvo", finite);
        Check("no fim tudo está no lugar", BannerIntro.Pop(BannerIntro.Total) == 1 && BannerIntro.Swing(BannerIntro.Total) == 0
            && Enumerable.Range(0, 4).All(i => BannerIntro.Line(BannerIntro.Total, i) == (1, 0)) && BannerIntro.Edge(BannerIntro.Total) == 1
            && BannerIntro.Flash(BannerIntro.Total) == 0 && BannerIntro.Gleam(BannerIntro.Total) == 0 && BannerIntro.Ring(BannerIntro.Total, Tz.Banner.RingGap).Light == 0
            && Enumerable.Range(0, Tz.Banner.Sparks).All(i => BannerIntro.Spark(i, Tz.Banner.Sparks, BannerIntro.Total).Light == 0));
        Check("antes da batida não há texto nem luz no contorno", BannerIntro.Line(BannerIntro.Impact, 0).Opacity == 0 && BannerIntro.Edge(BannerIntro.Impact) == 0);

        var path = new EdgePath();
        foreach (bool closed in new[] { true, false })
        {
            if (closed) path.Body(0, 420, 84, 38, 38); else path.Notch(420, 84, 11, 26, 0, 11, false);
            bool same = true;
            for (double s = 1; s < path.Length - 1; s += 3.7)
                same &= Math.Abs(path.Nearest(path.At(s)) - s) < .01;
            Check(closed ? "ponto mais próximo no contorno fechado" : "ponto mais próximo no contorno aberto", same);
        }

        Check("aviso de exemplo nunca dispara a instalação", Enumerable.Range(0, Demo.NoticeCount).All(i => Demo.Notice(i).Action != "update"));
        static Color Of(Brush b) => ((SolidColorBrush)b).Color;
        Check("cor segue quem avisou", BannerCard.Tone("Bateria", true) == Of(K.Red) && BannerCard.Tone("Água", false) == Of(K.Sky)
            && BannerCard.Tone("WhatsApp", false) == Of(K.Accent) && BannerCard.Tone("WhatsApp", true) == Of(K.Orange)
            && BannerCard.Tone("Ollama", false) == Of(K.Accent));

        var card = new BannerCard { Width = 420 };
        card.Fill(Demo.Message);
        bool talking = card.Chat.Visibility == Visibility.Visible;
        card.Listen();
        Check("o Orb chamado no meio de uma resposta não aparece por cima dela", talking && card.Facing && card.Chat.Visibility == Visibility.Collapsed);
        card.Fill(Demo.Message);
        Check("e a conversa volta inteira depois", !card.Facing && card.Chat.Visibility == Visibility.Visible);
        card = new BannerCard { Width = 420 };
        Check("o balão nasce invisível", card.Opacity == 0 && card.Visibility == Visibility.Hidden && card.Front.Opacity == 0);
        card.Body(0, 420, 84, 38);
        card.Fill(new InboxItem { Source = "Água", Title = "Hora de beber água", Text = "" });
        card.Fade(1);
        card.Play(true);
        Check("a entrada começa com o texto escondido", card.Moving && card.Children.OfType<StackPanel>().Single().Children[1].Opacity == 0);
        card.Countdown(4);
        card.Tick(.5);
        Check("a luz fecha a volta antes de começar a contar", card.Left == 1);
        for (int i = 0; i < 40; i++) card.Step(.05);
        var words = card.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().ToList();
        Check("parado, o texto fica sem transformação nem opacidade", !card.Moving && words.All(w => w.Opacity == 1 && w.RenderTransform.Value.IsIdentity));
        Check("linha vazia não ocupa espaço", words[2].Visibility == Visibility.Collapsed);
        card.Tick(1);
        double spent = card.Left;
        card.Hold();
        for (int i = 0; i < 20; i++) card.Tick(.05);
        Check("o mouse em cima enche a luz de novo e para de pedir quadros", spent < 1 && card.Left == 1 && card.Held && !card.Tick(.05));
        card.Countdown(2);
        bool more = true;
        for (int i = 0; i < 45 && more; i++) more = card.Tick(.05);
        Check("a contagem termina e solta o relógio", !card.Held && card.Left == 0 && !more);
        foreach (bool closed in new[] { true, false })
        {
            var lit = new BannerCard { Width = 420 };
            if (closed) lit.Body(0, 420, 84, 38); else lit.Notch(420, 84, 11, 26, 0, 11, false);
            lit.Back.Arrange(new Rect(0, 0, 420, 84));
            lit.Fade(1);
            var full = lit.Light();
            lit.ShotLeft(.5);
            var half = lit.Light();
            lit.ShotLeft(.01);
            var end = lit.Light();
            var meet = lit.Path.At((end.From + end.To) / 2);
            Check(closed ? "contagem do Flutuante fecha no meio do pé" : "contagem do Clássico fecha no meio do pé",
                Math.Abs(full.To - full.From - lit.Path.Length) < .01 && half.From > full.From && half.To < full.To
                && Math.Abs(meet.X - 210) < 1 && Math.Abs(meet.Y - 84) < .5, $"{meet}");
        }
        Check("faixa da rolagem só do lado que tem mais conteúdo", SoftScroll.Strength(0, 100, 200) == (0, 1) && SoftScroll.Strength(100, 100, 200) == (1, 0)
            && SoftScroll.Strength(50, 100, 200) == (1, 1) && SoftScroll.Strength(0, 0, 200) == (0, 0) && SoftScroll.Strength(0, 100, 30) == (0, 0));
        Check("pouco para rolar: a faixa aparece inteira e mais baixa", SoftScroll.Strength(0, 5, 200) == (0, 1) && SoftScroll.Strength(2.5, 5, 200) == (1, 1) && SoftScroll.Band(5, 200) < SoftScroll.Band(100, 200)
            && SoftScroll.Band(100, 80) <= 16);
        card.Fade(.5, true, .4);
        bool shrunk = card.RenderTransform.Value.M11 < 1;
        card.Fade(0, true, .4);
        card.Fade(1);
        Check("na saída encolhe; no aviso seguinte volta inteiro", shrunk && card.RenderTransform.Value.IsIdentity && card.Left == 1);
        card.Fade(0);
    }

    static void ClaudeSessionTests()
    {
        Console.WriteLine("sessão do Claude Code");
        var now = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        string Stamp(int ago) => now.AddSeconds(-ago).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
        string Line(string type, object content, string? stop = null, int ago = 1, bool side = false) => JsonSerializer.Serialize(new
        {
            isSidechain = side, type, message = new { role = type, stop_reason = stop, content }, timestamp = Stamp(ago), cwd = @"C:\proj\MeuApp"
        });
        string Prompt(string text) => Line("user", text);
        string Use(string id, string name, object input) => Line("assistant", new object[] { new { type = "tool_use", id, name, input } }, "tool_use");
        string Result(string id) => Line("user", new object[] { new { type = "tool_result", tool_use_id = id, content = "ok" } });
        string Say(string? stop, int ago = 1) => Line("assistant", new object[] { new { type = "text", text = "resposta" } }, stop, ago);
        ClaudeSession.Reading Read(int writtenAgo, params string[] lines) => ClaudeSession.Parse(lines, now.AddSeconds(-writtenAgo), now);
        bool Is(ClaudeSession.Reading r, AgentState state, string message) => r.State == state && r.Message == message;

        var r = Read(1, Prompt("oi"), Use("a", "Edit", new { file_path = @"C:\proj\MeuApp\Ui\Tela.cs" }));
        Check("edição em andamento mostra o arquivo", Is(r, AgentState.Working, "Editando Tela.cs") && r.Project == "MeuApp", r.ToString());
        r = Read(1, Use("a", "Bash", new { description = "Compilar\no projeto" }), Use("b", "Read", new { file_path = "/x/y.cs" }), Result("b"));
        Check("ferramentas em paralelo: vale a que falta responder", Is(r, AgentState.Working, "Compilar o projeto"), r.ToString());
        Check("todas respondidas volta a pensar", Is(Read(1, Use("a", "Grep", new { }), Result("a")), AgentState.Working, "Pensando…"));
        r = Read(600, Use("a", "AskUserQuestion", new { }), Use("b", "Read", new { file_path = "z.cs" }));
        Check("pergunta pendente pede resposta", Is(r, AgentState.NeedsInput, "Esperando sua resposta"), r.ToString());
        Check("pergunta vence após 1 h", Read(3700, Use("a", "ExitPlanMode", new { })).State == AgentState.Idle);
        Check("texto sem end_turn ainda trabalha", Is(Read(1, Say(null)), AgentState.Working, "Pensando…"));
        Check("end_turn recente conclui", Is(Read(1, Prompt("oi"), Say("end_turn", 10)), AgentState.Done, "Tarefa concluída"));
        Check("end_turn antigo fica pronto", Is(Read(1, Say("end_turn", 60)), AgentState.Idle, "Pronto para o próximo pedido"));
        r = Read(1, Use("a", "Bash", new { }), Result("a"), Line("user", new object[] { new { type = "text", text = "[Request interrupted by user for tool use]" } }));
        Check("interrupção fica ociosa", Is(r, AgentState.Idle, "Interrompido"), r.ToString());
        r = Read(1, "cortada\",\"type\":\"user\"}", Say("end_turn"), "{\"type\":\"assistant\",\"message\":{\"content\":[{");
        Check("linha truncada é pulada", r.State == AgentState.Done, r.ToString());
        r = Read(1, Say("end_turn"),
            JsonSerializer.Serialize(new { type = "data-flow-records", records = new[] { new { type = "user" } } }),
            Line("user", "rascunho do subagente", side: true));
        Check("linhas irrelevantes e sidechain não mudam o estado", r.State == AgentState.Done, r.ToString());
        Check("trabalho sem escrita há 15 min fica ocioso", Read(960, Prompt("oi")).State == AgentState.Idle);
        Check("sem item relevante não há leitura", Read(1, "{\"type\":\"system\"}").State == AgentState.Offline);

        string path = Path.GetTempFileName();
        try
        {
            var filler = JsonSerializer.Serialize(new { type = "api-request-blob", data = new string('x', 10_000) });
            File.WriteAllLines(path, new[] { Use("a", "Write", new { file_path = "novo.cs" }) }.Concat(Enumerable.Repeat(filler, 60)));
            var tail = ClaudeSession.ReadTail(path);
            Check("cauda cresce até achar o item antes dos últimos 256 KB",
                new FileInfo(path).Length > 512 * 1024 && tail is { Found: true, State: AgentState.Working, Message: "Editando novo.cs" }, tail?.ToString());

            // Leitura incremental: só linhas completas contam, e o que veio antes continua valendo.
            var live = new ClaudeSession.Tail(path);
            live.Read();
            string reply = Result("a"), end = Say("end_turn");
            File.AppendAllText(path, reply[..20]);
            live.Read();
            bool half = live.Now is { State: AgentState.Working, Message: "Editando novo.cs" };
            File.AppendAllText(path, reply[20..] + "\n");
            live.Read();
            bool whole = live.Now is { State: AgentState.Working, Message: "Pensando…" };
            File.AppendAllText(path, filler + "\n" + end + "\n");
            live.Read();
            Check("linha escrita em pedaços só conta inteira, e a sessão segue de onde parou",
                half && whole && live.Now.State == AgentState.Done, live.Now.ToString());
            File.WriteAllText(path, Prompt("de novo") + "\n");
            live.Read();
            Check("arquivo refeito é relido do começo", live.Now.State == AgentState.Working);
        }
        finally { File.Delete(path); }

        Check("erro da API e comando local não ficam trabalhando",
            Read(1, Prompt("oi"), Say("end_turn").Replace("\"isSidechain\":false", "\"isApiErrorMessage\":true")).State == AgentState.Idle
            && Read(1, Prompt("<bash-stdout>ok</bash-stdout>")).State == AgentState.Idle);

        // Duas sessões: a pergunta parada numa não esconde nem repete a conclusão da outra.
        string root = Path.Combine(Path.GetTempPath(), "tz-sessoes-" + Guid.NewGuid().ToString("N")), dir = Path.Combine(root, "p");
        Directory.CreateDirectory(dir);
        try
        {
            string A = Path.Combine(dir, "a.jsonl"), B = Path.Combine(dir, "b.jsonl");
            string Now(string line) => line.Replace(Stamp(1), DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)) + "\n";
            File.WriteAllText(A, Now(Use("q", "AskUserQuestion", new { })));
            File.SetLastWriteTimeUtc(A, DateTime.UtcNow.AddMinutes(-20));
            File.WriteAllText(B, Now(Prompt("oi")));
            var claude = new ClaudeCodeAdapter(root);
            AgentState Poll() { var p = claude.PollAsync().GetAwaiter().GetResult(); Thread.Sleep(720); return p.State; }
            var first = Poll();
            int quiet = claude.Notices.Count;
            File.AppendAllText(B, Now(Say("end_turn")));
            var second = Poll();
            Poll();
            claude.StopWatching();
            Check("sessão abandonada não encobre a viva; a conclusão avisa uma vez",
                first == AgentState.Working && second == AgentState.Done && quiet == 0
                && claude.Notices.Count == 1 && claude.Notices.TryPeek(out var n) && n == (AgentState.Done, "Tarefa concluída · MeuApp"),
                $"{first} {second} {quiet} {claude.Notices.Count}");
        }
        finally { Directory.Delete(root, true); }
    }

    static void CaptureRequestTests()
    {
        Console.WriteLine("captura: cancelamento e serialização");
        var requests = new CaptureRequests();
        var opening = requests.Request(true);
        Check("pedido de abertura representa intenção ativa", requests.Wanted && requests.Current(opening));
        requests.Gate.Wait();
        try
        {
            var waiting = requests.Gate.WaitAsync(opening);
            var stopping = requests.Request(false);
            try { waiting.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            Check("parar invalida abertura e cancela espera pelo dispositivo", opening.IsCancellationRequested
                && waiting.IsCanceled && !requests.Wanted && requests.Current(stopping));
            var next = requests.Request(true);
            requests.Failed(opening);
            Check("falha tardia não desfaz nova abertura", requests.Wanted && requests.Current(next));
            Check("troca aguarda exclusividade do dispositivo", !requests.Gate.WaitAsync(0).GetAwaiter().GetResult());
            var closed = requests.Request(false, close: true);
            Check("encerramento invalida abertura pendente", next.IsCancellationRequested && !requests.Wanted && requests.Current(closed));
            Check("pedidos tardios não reativam nem invalidam encerramento", requests.Request(true).IsCancellationRequested
                && requests.Request(false).IsCancellationRequested && requests.Current(closed));
        }
        finally { requests.Gate.Release(); }

        var camera = new CameraService();
        camera.ShutdownAsync().GetAwaiter().GetResult();
        camera.StartAsync(null).GetAwaiter().GetResult();
        Check("câmera encerrada rejeita abertura tardia sem ativar hardware", !camera.Requested && !camera.IsOn && camera.Frame == null);
        static CameraService.CameraFormat Size(uint w, uint h, double fps) => new(w, h, fps);
        var offers = new[] { (Size(1280, 720, 30), "MJPG"), (Size(1280, 720, 10), "YUY2"), (Size(1280, 720, 30), "NV12"), (Size(640, 480, 30), "YUY2"), (Size(1920, 1080, 30), "H264") };
        Check("resolução escolhida: mesma taxa, sem compressão no empate", CameraService.Match(offers, Size(1280, 720, 30)) == 2
            && CameraService.Match(offers, Size(1280, 720, 10)) == 1 && CameraService.Match(offers, Size(640, 480, 30)) == 3);
        Check("resolução que a câmera não oferece não troca nada", CameraService.Match(offers, Size(1920, 1080, 30)) == -1
            && CameraService.Match(offers, Size(640, 480, 60)) == -1 && CameraService.Match(offers, Size(800, 600, 30)) == -1);
        Check("câmera em uso explica o motivo", CameraService.Refused(unchecked((int)0x80070020)).Contains("Outro programa")
            && !CameraService.Refused(unchecked((int)0x80004005)).Contains("Outro programa"));
        Check("ícones da barra só esmaecem do lado que esconde mais ícones",
            IslandWindow.NavFade(18, 176, 0, 256) == 1 && IslandWindow.NavFade(162, 176, 0, 256) is > .5 and < .75
            && IslandWindow.NavFade(162, 176, 0, 0) == 1 && IslandWindow.NavFade(198, 176, 0, 256) == 0
            && IslandWindow.NavFade(262, 176, 256, 256) < .2 && IslandWindow.NavFade(418, 176, 256, 256) == 1);
        string viaWindow = DisplayDevice.KeyOfInterface(@"\\?\DISPLAY#AOC2702#5&4c006fa&0&UID4357#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}");
        Check("monitor tem a mesma identidade pelo Windows e pelo WMI", viaWindow == @"AOC2702\5&4c006fa&0&UID4357"
            && viaWindow == DisplayDevice.KeyOfInstance(@"DISPLAY\AOC2702\5&4c006fa&0&UID4357_0")
            && DisplayDevice.KeyOfInterface("") == "" && DisplayDevice.KeyOfInstance("lixo") == "");
        var main = new DisplayDevice { Key = "a", Primary = true, Max = 100 };
        var side = new DisplayDevice { Key = "b", Max = 100 };
        var mute = new DisplayDevice { Key = "c" };
        Check("widget Monitores começa no secundário e respeita a escolha", DisplayDevice.Pick(new[] { main, side }, null) == side
            && DisplayDevice.Pick(new[] { main, side }, "a") == main && DisplayDevice.Pick(new[] { main, side }, "desligado") == side
            && DisplayDevice.Pick(new[] { main }, "b") == main && DisplayDevice.Pick(new[] { mute, main }, "c") == main && DisplayDevice.Pick(Array.Empty<DisplayDevice>(), "a") == null);

        Check("a voz usa o português pedido ou outra variante dele",
            SpeechHelp.Pick("pt-br", new[] { "en-US", "pt-PT", "pt-BR" }) == "pt-BR" && SpeechHelp.Pick("pt-BR", new[] { "en-US", "pt-PT" }) == "pt-PT"
            && SpeechHelp.Pick("pt-BR", new[] { "en-US" }) == null);
        var missing = SpeechHelp.Explain(new System.Runtime.InteropServices.COMException("O texto associado a este código de erro não foi localizado.", unchecked((int)0x800455BC)));
        Check("falta do pacote de fala vira explicação com conserto", missing.Fix == SpeechFix.InstallLanguage && missing.Message.Contains("ortugu") && !missing.Message.Contains("associado"));
        Check("fala desligada e microfone bloqueado levam ao ajuste do Windows",
            SpeechHelp.Explain(new System.Runtime.InteropServices.COMException("", unchecked((int)0x80045509))).Fix == SpeechFix.SpeechPrivacy
            && SpeechHelp.Explain(new UnauthorizedAccessException()).Fix == SpeechFix.Microphone);
        Check("erro sem tradução mostra o código, não o texto cru", SpeechHelp.Explain(new System.Runtime.InteropServices.COMException("cru", unchecked((int)0x80004005))) is { Fix: SpeechFix.None } other
            && other.Message.Contains("80004005") && !other.Message.Contains("cru"));
    }

    static void OrbUnderstanding()
    {
        Console.WriteLine("E aí, Orb: frases, limites e o que não vira ação");
        var g = new OrbGrammar(new[] { "home", "mirror" }, new[] { "Calculadora", "Configurações", "C++ (x64)", "123" }, new[] { "Foco", "Fim do dia" });
        OrbCommand? Ask(string said) => g.Resolve(said)?.Command;

        Check("o chamado sozinho acorda, com ou sem vírgula e acento", g.Resolve("E aí, Orb") is { Called: true, Command.Verb: OrbVerb.Wake }
            && g.Resolve("e ai orbi") is { Called: true, Command.Verb: OrbVerb.Wake });
        Check("com o chamado na frente o pedido é marcado como chamado", g.Resolve("E aí, Orb, diminuir o brilho") is { Called: true, Command: { Verb: OrbVerb.Brightness, By: -20, To: null } }
            && g.Resolve("diminuir o brilho") is { Called: false });
        Check("quanto mudar", Ask("aumentar o brilho um pouco") is { By: 10 } && Ask("abaixar o volume bastante") is { Verb: OrbVerb.Volume, By: -30 }
            && Ask("brilho em trinta e cinco por cento") is { To: 35 } && Ask("contraste no máximo") is { Verb: OrbVerb.Contrast, To: 100 });
        Check("qual tela", Ask("brilho do segundo monitor em vinte por cento") is { To: 20, Screen: OrbScreen.Secondary }
            && Ask("diminuir o brilho do notebook") is { Screen: OrbScreen.Internal } && Ask("diminuir o brilho do monitor") is { Screen: OrbScreen.Default }
            && Ask("aumentar o brilho de todos os monitores") is { Screen: OrbScreen.All } && Ask("aumentar o brilho do monitor principal") is { Screen: OrbScreen.Primary });
        Check("timer em minutos", Ask("timer de um minuto") is { Verb: OrbVerb.Timer, To: 60 } && Ask("timer de vinte e cinco minutos") is { To: 1500 }
            && Ask("timer de meia hora") is { To: 1800 } && Ask("timer de cento e vinte minutos") is { To: 7200 });
        Check("timer em segundos, horas e frações", Ask("timer de cinco segundos") is { Verb: OrbVerb.Timer, To: 5 } && Ask("temporizador de quarenta e cinco segundos") is { To: 45 }
            && Ask("timer de dois minutos e meio") is { To: 150 } && Ask("timer de um minuto e trinta segundos") is { To: 90 } && Ask("timer de uma hora e meia") is { To: 5400 }
            && Ask("timer de três horas") is { To: 10800 } && Ask("timer de dois segundos") == null);
        Check("duração como se fala", OrbGrammar.TimeText(5) == "5 segundos" && OrbGrammar.TimeText(60) == "1 minuto" && OrbGrammar.TimeText(90) == "1 minuto e 30 segundos"
            && OrbGrammar.TimeText(5400) == "1 hora e 30 minutos");
        var installed = new InstalledApp[] { new("Google Chrome", "Chrome"), new("Spotify", "s"), new("Bloco de Notas", "n"), new("Visual Studio Code", "vs"), new("Visual Studio 2022", "v22"), new("Configurações", "cfg") };
        var withApps = new OrbGrammar(new[] { "home" }, new[] { "Spotify" }, Array.Empty<string>(), installed.Select(a => a.Name));
        Check("abre programa instalado pelo nome, sem tomar frase da ilha nem atalho", withApps.Resolve("abrir google chrome")?.Command is { Verb: OrbVerb.App, Arg: "Google Chrome" }
            && withApps.Resolve("abre o chrome")?.Command is { Verb: OrbVerb.App, Arg: "Google Chrome" } && withApps.Resolve("abrir spotify")?.Command is { Verb: OrbVerb.Launch }
            && withApps.Resolve("abrir configurações")?.Command is { Verb: OrbVerb.Settings });
        string? Found(string said) => AppCatalog.Find(installed, said)?.Id;
        Check("acha o programa pelo jeito de dizer", Found("chrome") == "Chrome" && Found("bloco de notas") == "n" && Found("visual studio code") == "vs" && Found("SPOTIFY") == "s"
            && Found("notas") == "n" && Found("photoshop") == null && Found("") == null);
        Check("desinstalador, documento e site ficam fora", !AppCatalog.Usable("Uninstall Foo", "x") && !AppCatalog.Usable("Foo", "https://foo.com") && AppCatalog.Usable("Foo", "foo.exe"));
        Check("só abre seção ligada", Ask("abrir o espelho") is { Verb: OrbVerb.Open, Arg: "mirror" } && Ask("abrir o mixer") == null);
        Check("atalhos e rotinas pelo nome", Ask("abrir calculadora") is { Verb: OrbVerb.Launch, Arg: "Calculadora" }
            && Ask("rotina fim do dia") is { Verb: OrbVerb.Routine, Arg: "Fim do dia" } && Ask("abrir c x64") is { Arg: "C++ (x64)" } && Ask("abrir 123") == null);
        Check("nome do usuário não toma o lugar de uma frase da ilha", Ask("abrir configurações") is { Verb: OrbVerb.Settings });
        Check("frase fora da lista não é nada", new[] { "", "e aí", "orb", "e aí orb me conta uma piada", "eu acho que o brilho dessa tela está bom", "vai chover" }.All(t => g.Resolve(t) == null));
        Check("números por extenso", OrbGrammar.Words(0) == "zero" && OrbGrammar.Words(21) == "vinte e um" && OrbGrammar.Words(100) == "cem" && OrbGrammar.Words(120) == "cento e vinte");
        var lines = g.Lines();
        Check("toda linha enviada ao Windows é entendida de volta, sem repetir", lines.Except(OrbGrammar.Others).Concat(OrbGrammar.CallLines).All(l => g.Resolve(l) != null) && lines.Concat(OrbGrammar.CallLines).Distinct().Count() == lines.Count + OrbGrammar.CallLines.Count(), $"{lines.Count} linhas");
        Check("cumprimento parecido com o chamado não acorda", OrbGrammar.Others.All(o => lines.Contains(o) && g.Resolve(o) == null));

        Check("valor pedido fica entre 0 e 100", OrbActions.Level(new(OrbVerb.Volume, By: -30), 10) == 0 && OrbActions.Level(new(OrbVerb.Volume, By: 15), 95) == 100
            && OrbActions.Level(new(OrbVerb.Volume, 40), 95) == 40 && OrbActions.Level(new(OrbVerb.Volume, By: 5), 40) == 45);
        var main = new DisplayDevice { Key = "a", Primary = true, Max = 100 };
        var laptop = new DisplayDevice { Key = "b", IsInternal = true, Max = 100 };
        var third = new DisplayDevice { Key = "c", Max = 100 };
        var mute = new DisplayDevice { Key = "d" };
        var all = new[] { mute, main, laptop, third };
        string On(OrbScreen where, string? chosen) => string.Concat(OrbActions.Targets(all, where, chosen).Select(d => d.Key));
        Check("cada pedido vai para a tela certa", On(OrbScreen.Default, null) == "c" && On(OrbScreen.Default, "a") == "a" && On(OrbScreen.Primary, "c") == "a"
            && On(OrbScreen.Secondary, "b") == "c" && On(OrbScreen.Secondary, "a") == "a" && On(OrbScreen.Secondary, "c") == "c" && On(OrbScreen.Internal, "c") == "b" && On(OrbScreen.First, "c") == "b" && On(OrbScreen.All, null) == "abc");
        // O caso relatado: notebook com o monitor externo como principal do Windows. "Segundo monitor" mudava o notebook.
        var pair = new[] { laptop, main };
        Check("num notebook, o segundo monitor é o externo, mesmo sendo o principal do Windows", OrbActions.Targets(pair, OrbScreen.Secondary, null) is [var ext] && ext == main
            && OrbActions.Targets(pair, OrbScreen.Secondary, "b") is [var still] && still == main && OrbActions.Targets(pair, OrbScreen.First, null) is [var own] && own == laptop && DisplayDevice.Pick(pair, null) == main);
        Check("num PC de mesa, o segundo é o que não é o principal", OrbActions.Targets(new[] { main, third }, OrbScreen.Secondary, "a") is [var desk] && desk == third
            && OrbActions.Targets(new[] { main, third }, OrbScreen.First, null) is [var one] && one == main);
        Check("externo que não aceita o controle não faz o notebook mudar no lugar dele", OrbActions.Targets(new[] { laptop, mute }, OrbScreen.Secondary, null).Count == 0);
        Check("sem a tela pedida não mexe em outra", OrbActions.Targets(new[] { main }, OrbScreen.Secondary, null).Count == 0 && OrbActions.Targets(new[] { main }, OrbScreen.Internal, "a").Count == 0);

        foreach (var said in new[] { "diminuir o brilho do outro monitor", "diminui um pouco o brilho do monitor dois", "brilho do monitor externo em trinta por cento", "diminuir o brilho da segunda tela para vinte por cento" })
            Check($"\"{said}\" é o segundo monitor", Ask(said) is { Verb: OrbVerb.Brightness, Screen: OrbScreen.Secondary });
        Check("o que a página sugere é entendido", OrbPage.Ideas.Where(i => i.Icon != "bulb").SelectMany(i => i.Lines).Where(l => l.Said.Length > 0 && !l.Said.EndsWith('…')).All(l => Ask(l.Said) != null || WhatsApp.Read(l.Said, false) != null),
            string.Join(", ", OrbPage.Ideas.Where(i => i.Icon != "bulb").SelectMany(i => i.Lines).Where(l => !l.Said.EndsWith('…') && Ask(l.Said) == null && WhatsApp.Read(l.Said, false) == null).Select(l => l.Said)));
        var hours = Enumerable.Range(0, 7 * 24).Select(h => new DateTime(2026, 12, 21).AddHours(h)).ToArray();
        var now = hours.SelectMany(t => Enumerable.Range(0, 64).Select(b => OrbPage.ForNow(t, (b & 1) > 0, (b & 2) > 0, (b & 4) > 0, (b & 8) > 0, (b & 16) > 0, (b & 32) > 0))).ToArray();
        Check("\"Para agora\" traz seis pedidos diferentes, curtos e entendidos", now.All(n => n.Count == 6 && n.Select(i => i.Said).Distinct().Count() == 6 && n.All(i => i.Said.Length <= 24 && Ask(i.Said) != null)),
            string.Join(", ", now.SelectMany(n => n).Select(i => i.Said).Distinct().Where(x => Ask(x) == null)));
        var busy = OrbPage.ForNow(new DateTime(2026, 12, 21, 10, 0, 0), true, true, true, true).Select(n => n.Said).ToArray();
        Check("o que está tocando e contando vem primeiro", busy[..4].SequenceEqual(new[] { "próxima música", "pausar a música", "cancelar o timer", "parar o pomodoro" }) && !busy.Contains("timer de dez minutos"));
        Check("vídeo não é chamado de música", OrbPage.ForNow(new DateTime(2026, 12, 21, 10, 0, 0), true, true, false, false, true).Take(2).Select(n => n.Said).SequenceEqual(new[] { "próximo vídeo", "pausar o vídeo" })
            && new[] { OrbVerb.Play, OrbVerb.Pause, OrbVerb.Next, OrbVerb.Previous }.All(v => OrbActions.Playing(v, true, "T", "").Title.Contains("ídeo") && !OrbActions.Playing(v, false, "T", "").Title.Contains("ídeo")));
        Check("o olhar não passa da borda da esfera", Math.Abs(OrbBody.Near(.2) - .2) < .01 && OrbBody.Near(2) < .6 && OrbBody.Near(-2) > -.6);
        Check("pedidos com \"vídeo\" são entendidos", Ask("pausar vídeo") is { Verb: OrbVerb.Pause } && Ask("pausa o vídeo") is { Verb: OrbVerb.Pause } && Ask("continuar o vídeo") is { Verb: OrbVerb.Play }
            && Ask("próximo vídeo") is { Verb: OrbVerb.Next } && Ask("vídeo anterior") is { Verb: OrbVerb.Previous } && Ask("que vídeo é esse") is { Verb: OrbVerb.NowPlaying });
        Check("cartões: o longo toma a linha, os curtos fazem par e o que sobra se estica", OrbPage.Pack(new[] { false, true, false, false }).SequenceEqual(new[] { (0, 0, 1), (1, 0, 2), (0, 1, 1), (2, 0, 2) }) && OrbPage.Pack(Array.Empty<bool>()).Length == 0);
        Check("barra lateral: um clique anda um ícone, girar rápido tem teto e as pontas seguram", SmoothScroll.Next(0, 0, -120, 36, 300) == 36 && SmoothScroll.Next(36, 10, -120, 36, 300) == 72
            && SmoothScroll.Next(100, 0, -120, 36, 300) == 108 && SmoothScroll.Next(0, 0, 120, 36, 300) == 0 && SmoothScroll.Next(290, 290, -120, 36, 300) == 300 && SmoothScroll.Next(0, 0, -30, 36, 300) == 9);
        Check("outros jeitos de chamar acordam", g.Resolve("oi orb") is { Called: true, Command.Verb: OrbVerb.Wake });

        // A escuta sem microfone: as frases entram por HearAsync e nada é executado de verdade.
        var done = new List<OrbVerb>();
        OrbService Fresh() => new() { Execute = c => { done.Add(c.Verb); return Task.FromResult(("feito", "")); } };
        var orb = Fresh();
        void Hear(string said, Windows.Media.SpeechRecognition.SpeechRecognitionConfidence sure = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High)
            => orb.HearAsync(said, sure).GetAwaiter().GetResult();
        Hear("diminuir o brilho");
        Check("sem o chamado, conversa que parece um pedido é ignorada", done.Count == 0 && !orb.Awake && orb.Heard == "");
        const Windows.Media.SpeechRecognition.SpeechRecognitionConfidence Low = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low, Rejected = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Rejected;
        Hear("e aí orb diminuir o brilho", Low);
        Check("pedido incerto não vira ação nem acorda", done.Count == 0 && !orb.Awake);
        for (int i = 0; i < 4; i++) orb.HearAsync("e aí orb", Rejected, 0).GetAwaiter().GetResult();
        Check("ruído que o Windows rejeita nunca acorda, nem repetido", done.Count == 0 && !orb.Awake);
        orb.HearAsync("e aí orb", Low, 4000).GetAwaiter().GetResult();
        orb.HearAsync("e aí orb", Low, 4000).GetAwaiter().GetResult();
        Check("nem um incerto comprido demais para ser só o chamado", !orb.Awake);
        orb = Fresh();
        orb.HearAsync("e aí orb", Low, 800).GetAwaiter().GetResult();
        Check("um chamado incerto, sozinho, não acorda", !orb.Awake);
        orb.HearAsync("e aí orb", Low, 800).GetAwaiter().GetResult();
        Check("chamar de novo em seguida acorda, com escuta breve", orb is { Awake: true, Attentive: true, Brief: true, Reply.Title: "Me chamou?" });
        orb.Turn();
        Check("e fecha calado se ninguém falar", orb is { Awake: false, Mood: OrbMood.None, Reply.Title: "", Turns.Count: 0 });
        orb = Fresh();
        Hear("e aí orb");
        Check("o chamado deixa o Orb atendendo", orb.Awake && orb.Reply.Title == "Pode falar");
        Hear("silenciar", Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low);
        Check("atendendo, a frase incerta pede para repetir", done.Count == 0 && orb.Awake && orb.Reply.Title == "Não entendi");
        int asked = 0;
        void Asked() { if (orb.Reply.Title == "Não entendi") asked++; }
        orb.Changed += Asked;
        for (int i = 0; i < 5; i++) Hear("silenciar", Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low);
        orb.Changed -= Asked;
        Check("conversa ao fundo não faz ele pedir para repetir sem parar", asked == 0 && done.Count == 0);
        Hear("silenciar"); Hear("mais alto");
        Check("depois de um pedido ele aceita o próximo sem o chamado", done.SequenceEqual(new[] { OrbVerb.Mute, OrbVerb.Volume }) && orb.Awake && orb.Heard == "mais alto");
        Hear("deixa pra lá"); Hear("próxima música");
        Check("desistir encerra o atendimento", done.Count == 2 && !orb.Awake);
        orb.Execute = _ => throw new InvalidOperationException("de propósito");
        Hear("e aí orb silenciar");
        Check("ação que falha é avisada e não derruba a escuta", orb.Reply.Title == "Não consegui fazer isso");

        // Continuar um ajuste sem repetir a frase.
        OrbCommand? Then(string said, OrbCommand? before) => OrbGrammar.Continue(Ask(said)!, before);
        var dim = new OrbCommand(OrbVerb.Brightness, By: -20, Screen: OrbScreen.Secondary);
        Check("\"mais\" segue a direção do último ajuste, na mesma tela", Then("mais", dim) is { Verb: OrbVerb.Brightness, By: -20, Screen: OrbScreen.Secondary }
            && Then("mais um pouco", dim) is { By: -10 } && Then("mais", new(OrbVerb.Volume, 40)) is { By: 15, To: null });
        Check("\"menos\" e \"aumentar\" dizem a direção", Then("menos", new(OrbVerb.Volume, By: 15)) is { Verb: OrbVerb.Volume, By: -15 } && Then("aumentar", dim) is { By: 20, Screen: OrbScreen.Secondary });
        Check("sem ajuste anterior não há o que continuar", Then("mais", null) == null && Then("vai diminuindo", null) == null && Then("silenciar", null) is { Verb: OrbVerb.Mute });
        Check("ajuste contínuo sabe de quê e onde", Then("vai diminuindo o brilho do notebook", null) is { Verb: OrbVerb.Brightness, By: -4, Screen: OrbScreen.Internal }
            && Then("vai aumentando", dim) is { By: 4, Screen: OrbScreen.Secondary });
        int level = 10;
        orb.Execute = c => { level = OrbActions.Level(c, level); return Task.FromResult(($"Brilho em {level}%", "")); };
        Hear("e aí orb vai diminuindo o brilho");
        Check("ajuste contínuo começa e avisa como parar", level == 6 && orb.Reply.Title == "Diminuindo o brilho" && orb.Reply.Text.Contains("para"));
        orb.GlideAsync().GetAwaiter().GetResult();
        Hear("para");
        int held = level;
        orb.GlideAsync().GetAwaiter().GetResult();
        Check("\"para\" segura o valor e responde onde ficou", held == 2 && level == 2 && orb.Reply.Title == "Brilho em 2%" && orb.Awake);
        level = 60;
        Hear("vai diminuindo");
        orb.HearAsync("para", global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low).GetAwaiter().GetResult();
        held = level;
        orb.GlideAsync().GetAwaiter().GetResult();
        Check("\"para\" mal ouvido também para", held == 56 && level == 56 && orb.Reply.Title == "Brilho em 56%");
        level = 10;
        Hear("vai diminuindo");
        for (int i = 0; i < 5; i++) orb.GlideAsync().GetAwaiter().GetResult();
        Check("ajuste contínuo termina sozinho no limite", level == 0 && orb.Reply.Title == "Brilho em 0%");
        Hear("vai aumentando"); orb.Talk();
        held = level;
        orb.GlideAsync().GetAwaiter().GetResult();
        Check("o atalho também para o ajuste contínuo", level == held && !orb.Awake);
        Hear("e aí orb para");
        Check("\"para\" sem nada andando só encerra", !orb.Awake && level == held);

        orb.ShutdownAsync().GetAwaiter().GetResult();
        Hear("deixa pra lá");
        orb.Talk();
        Check("app saindo: o atalho não liga mais o microfone", !orb.Requested && !orb.Listening && !orb.Awake);

        // Ouvir até o fim, sem microfone: o volume entra por EarAsync e as frases por Catch.
        orb = new OrbService();
        done.Clear();
        orb.Execute = c => { done.Add(c.Verb); return Task.FromResult(("fiz " + c.Verb, "")); };
        const Windows.Media.SpeechRecognition.SpeechRecognitionConfidence High = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High;
        void Ear(double peak, int ms) { for (int t = 0; t < ms; t += 50) orb.EarAsync(peak, 50).GetAwaiter().GetResult(); }
        void Phrase(string said, int ms, Windows.Media.SpeechRecognition.SpeechRecognitionConfidence sure = High) => orb.Catch(said, sure, TimeSpan.FromMilliseconds(ms));
        Check("quem ainda não começou a falar tem pelo menos meio minuto", OrbService.FirstWait >= TimeSpan.FromSeconds(30));
        Phrase("e aí orb", 700);
        Check("o chamado abre os ouvidos", orb is { Attentive: true, Speaking: false, Mood: OrbMood.Waiting });
        Ear(.005, 20_000);
        Check("vinte segundos calado não encerram nem viram pedido", orb is { Attentive: true, Mood: OrbMood.Waiting, Reply.Title: "Pode falar" } && done.Count == 0);
        Ear(.3, 1200); Phrase("diminuir o brilho", 1200);
        Check("a frase pronta espera a pessoa terminar", done.Count == 0 && orb is { Mood: OrbMood.Hearing, Voice: > .3 });
        Ear(.005, 700); Ear(.3, 900); Phrase("tocar música", 900); Ear(.005, 900);
        Check("uma pausa no meio não corta", done.Count == 0 && orb.Attentive);
        Ear(.005, 600);
        Check("quando ela se cala, os dois pedidos são feitos na ordem", done.Count == 2 && done[0] == OrbVerb.Brightness && !orb.Attentive && orb.Awake && orb.Reply.Title.Contains(" · "), string.Join(", ", done) + " / " + orb.Reply.Title);
        done.Clear();
        Phrase("e aí orb", 700); Ear(.3, 900); Ear(.005, 1900);
        Check("fala que ninguém entendeu pede para repetir e continua ouvindo", done.Count == 0 && orb is { Attentive: true, Reply.Title: "Não entendi" });
        Ear(.3, 900); Ear(.005, 1900);
        Check("na segunda vez para de ouvir e explica", orb is { Attentive: false, Mood: OrbMood.Answering, Reply.Title: "Não entendi" });
        orb.Turn();
        VoiceWithoutAi();
        Check("depois disso não fica insistindo", orb is { Awake: false, Mood: OrbMood.None });
        Phrase("e aí orb", 700); Ear(.3, 900); Phrase("próxima música", 900); Ear(.005, 1300);
        Check("feito o pedido, a resposta fica em cena com os olhos", orb is { Mood: OrbMood.Answering, Awake: true, Reply.Title: "fiz Next" });
        orb.Reading = () => true; orb.Turn();
        Check("com o mouse em cima ela espera", orb.Mood == OrbMood.Answering);
        orb.Reading = () => false;
        Phrase("silenciar", 700, Low);
        Check("ruído não apaga a resposta", orb.Reply.Title == "fiz Next");
        done.Clear();
        Phrase("e aí orb", 700); Ear(.3, 900); Phrase("deixa pra lá", 900); Ear(.005, 1300);
        Check("desistir encerra e apaga o rosto", orb is { Awake: false, Mood: OrbMood.None } && done.Count == 0);
        foreach (var bye in new[] { "dispensar", "só isso", "Era só isso.", "mais nada" })
        {
            Phrase("e aí orb", 700); Ear(.3, 700); Phrase(bye, 700);
            Check($"\"{bye}\" tira o Orb da tela na hora", orb is { Awake: false, Mood: OrbMood.None, Reply.Title: "" } && done.Count == 0);
        }
        Phrase("e aí orb", 700); Ear(.3, 900); Phrase("próxima música", 900); Ear(.005, 1300); Phrase("só isso", 700);
        Check("com a resposta na tela, também", orb is { Awake: false, Mood: OrbMood.None } && done.SequenceEqual(new[] { OrbVerb.Next }));
        done.Clear();
        Phrase("só isso", 700);
        Check("sem ninguém atendendo, não acorda nada", !orb.Awake && done.Count == 0);
        Phrase("e aí orb", 700); Ear(.3, 900); Phrase("próxima música", 900); Phrase("só isso", 700); Ear(.005, 1300);
        Check("pedido e dispensa na mesma fala: faz e sai", !orb.Awake && done.SequenceEqual(new[] { OrbVerb.Next }));
        done.Clear();
        var slow = new TaskCompletionSource<(string, string)>();
        orb.Execute = c => { done.Add(c.Verb); return slow.Task; };
        Phrase("e aí orb", 700); Ear(.3, 900); Phrase("próxima música", 900);
        for (int t = 0; t < 1300; t += 50) _ = orb.EarAsync(.005, 50);      // sem esperar: o pedido só termina lá embaixo
        Phrase("só isso", 700);
        Check("dispensar não desiste do pedido em andamento", orb is { Awake: true, Mood: OrbMood.Working });
        slow.SetResult(("feito", ""));
        for (int i = 0; i < 100 && orb.Mood != OrbMood.Answering; i++) { Thread.Sleep(5); System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); }
        Check("ele termina e responde", orb is { Mood: OrbMood.Answering, Reply.Title: "feito" });
        orb.Turn();
        Check("e sai", orb is { Awake: false, Mood: OrbMood.None });
        Check("o tempo de ler acompanha o texto", OrbService.ReadTime("Som ligado", "") < TimeSpan.FromSeconds(4) && OrbService.ReadTime("Orb", new string('a', 200)) > TimeSpan.FromSeconds(12) && OrbService.ReadTime("Orb", new string('a', 900)) <= TimeSpan.FromSeconds(16));
        orb.ShutdownAsync().GetAwaiter().GetResult();

        bool Renews(long age, params float[] levels) { var stall = new MicStall(); bool hit = false; foreach (var l in levels) hit |= stall.Step(age, l); return hit; }
        Check("microfone parado no mesmo nível renova a escuta", Renews(6000, 0, 0, 0, 0, 0, 0) && Renews(6000, .5f, .0096f, .0096f, .0096f, .0096f, .0096f, .0096f));
        var idle = new MicStall(); for (int i = 0; i < 6; i++) idle.Step(6000, 0);
        var aged = new MicStall(); for (int i = 0; i < 6; i++) aged.Step(MicStall.Old, .005f + i * .0001f);
        Check("silêncio puro é diferente de sessão velha", idle.Frozen && !aged.Frozen);
        Check("voz, ruído ou sessão nova não renovam", !Renews(6000, .1f, .2f, .1f, .3f, .1f, .2f, .1f, .2f) && !Renews(6000, 0, 0, 0, 0, .001f, 0, 0) && !Renews(2000, 0, 0, 0, 0, 0, 0, 0, 0));

        bool Swaps(long age, float level, bool busy = false) { var stall = new MicStall(); bool hit = false; for (int i = 0; i < 8; i++) hit |= stall.Step(age, level + i * .0001f, busy); return hit; }
        Check("sessão velha é trocada numa pausa, mesmo com o nível andando", Swaps(MicStall.Old, .005f) && !Swaps(MicStall.Old, .2f) && !Swaps(MicStall.Old - 1, .005f));
        Check("sem pausa nenhuma ela é trocada no limite, nunca no meio de um pedido", Swaps(MicStall.Oldest, .2f) && !Swaps(MicStall.Oldest, .2f, true));

        Check("Novidades: a versão publicada mais nova é a do projeto", Changelog.Latest.Version == UpdateService.CurrentText, $"{Changelog.Latest.Version} / {UpdateService.CurrentText}");
        Check("Novidades: em ordem, sem repetir, e toda versão diz algo", Changelog.All.Where(r => r.Date != null).Select(r => Version.Parse(r.Version)).ToList() is var versions && versions.SequenceEqual(versions.Distinct().OrderDescending())
            && Changelog.All.Skip(1).All(r => r.Date != null) && Changelog.All.All(r => r.News.Length > 0));
        Check("Novidades: toda versão tem uma frase, e a atual tem abertura e destaques", Changelog.All.All(r => r.Title.Length is > 0 and <= 52) && Changelog.Latest is { Lead.Length: > 0, Highlights.Length: >= 3 });
        Check("Novidades: frases curtas", Changelog.All.Take(2).SelectMany(r => r.News.Concat(r.Fixes).Concat(r.Highlights.Select(h => h.Text))).Where(t => t.Length > 95).ToList() is { Count: 0 });
        Check("Novidades: todo destaque diz aonde leva, e o ícone existe", Changelog.All.SelectMany(r => r.Highlights).All(h => (h.Go.Length > 0) == (h.Act.Length > 0) && Ico.Has(h.Icon)
            && (h.Go is "" or "ilha:orb" or "ilha:inicio" || SettingsWindow.PageIds.Contains(h.Go.Split('/')[0]))));

        var moved = new AppSettings { Modules = new() { ["dictation"] = false }, NavOrder = new() { "home", "dictation", "media" } };
        Modules.MigrateOrb(moved);
        Check("o Orb herda o lugar e o estado do Ditado", moved.NavOrder.SequenceEqual(new[] { "home", "orb", "media" }) && !moved.IsOn("orb") && !moved.Modules.ContainsKey("dictation"));
        Modules.MigrateOrb(moved);
        Check("migrar de novo não muda nada", moved.NavOrder.Count == 3 && !moved.IsOn("orb"));
        var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"DictationHotkey\":\"Ctrl+Alt+K\"}")!;
        Check("a combinação do Ditado passa para o Orb e a escuta constante começa desligada", old.OrbHotkey == "Ctrl+Alt+K" && !old.OrbAlways);
    }

    /// <summary>Uma IA de mentira: guarda o que recebeu e devolve a próxima resposta da fila.</summary>
    sealed class FakeAi : HttpMessageHandler
    {
        public readonly Queue<(int Status, string Body)> Replies = new();
        public readonly List<(string Url, string? Key, string Body)> Asked = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string body = request.Content == null ? "" : System.Text.Encoding.Latin1.GetString(await request.Content.ReadAsByteArrayAsync(token));
            Asked.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            if (Replies.Count == 0) throw new HttpRequestException("sem rede");
            var (status, text) = Replies.Dequeue();
            return new((System.Net.HttpStatusCode)status) { Content = new StringContent(text) };
        }
        public void Says(string text) => Replies.Enqueue((200, JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = text } } } })));
        public void Calls(params (string Name, string Args)[] calls) => Replies.Enqueue((200, JsonSerializer.Serialize(new
            { choices = new[] { new { message = new { content = (string?)null, tool_calls = calls.Select(c => new { type = "function", function = new { name = c.Name, arguments = c.Args } }) } } } })));
    }

    static void WhatsAppDrafts()
    {
        Console.WriteLine("WhatsApp: número, link, contatos e rascunho");
        Check("número brasileiro ganha o código do país", new[] { "11 91234-5678", "(11) 91234-5678", "011 91234-5678", "+55 11 91234-5678", "5511912345678" }.All(p => WhatsApp.Phone(p) == "5511912345678")
            && WhatsApp.Phone("11 3234-5678") == "551132345678" && WhatsApp.Phone("55 91234-5678") == "5555912345678");
        Check("número de fora precisa do +", WhatsApp.Phone("+351 912 345 678") == "351912345678" && WhatsApp.Phone("00351 912 345 678") == "351912345678" && WhatsApp.Phone("+1 202 555 0123") == "12025550123");
        Check("número incompleto não vira link", new[] { "", "91234-5678", "abc", "+123", "10 91234-5678", "123456789012345678" }.All(p => WhatsApp.Phone(p) == null));
        Check("o texto vai inteiro e não vira outro parâmetro", WhatsApp.Link("5511912345678", "Olá & até já?\r\n100% + #1") == "whatsapp://send?phone=5511912345678&text=Ol%C3%A1%20%26%20at%C3%A9%20j%C3%A1%3F%0A100%25%20%2B%20%231"
            && WhatsApp.Link(null, "oi") == "whatsapp://send?text=oi" && WhatsApp.Link("55", "oi", app: false) == "https://wa.me/55?text=oi");
        Check("texto que o Windows cortaria é recusado", WhatsApp.Link(null, string.Concat(Enumerable.Repeat("😀", 250))) == null && WhatsApp.Link("5511912345678", new string('a', WhatsApp.MaxText)) != null);

        var people = new[] { new Contact { Name = "Maria Silva", Phone = "11 91234-5678" }, new Contact { Name = "Maria", Phone = "21 91234-5678" }, new Contact { Name = "Ana Paula", Phone = "31 91234-5678" }, new Contact { Name = "Ana Júlia", Phone = "errado" } };
        Check("acha pelo nome inteiro, sem acento, ou por parte dele", WhatsApp.Find(people, "maria") is [{ Phone: "21 91234-5678" }] && WhatsApp.Find(people, "silva").Count == 1 && WhatsApp.Find(people, "ana julia").Count == 1);
        Check("nome repetido não é escolhido pela ilha", WhatsApp.Find(people, "Ana").Count == 2 && WhatsApp.Find(people, "").Count == 0 && WhatsApp.Find(people, "Pedro").Count == 0);
        Check("contatos vão e voltam do campo de texto", WhatsApp.Parse(" Maria Silva | 11 91234-5678 \r\n\n|123\nSó Nome") is [{ Name: "Maria Silva", Phone: "11 91234-5678" }, { Name: "Só Nome", Phone: "" }]
            && WhatsApp.Parse(WhatsApp.Lines(people)).Count == 4);
        var g = new OrbGrammar(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), people: WhatsApp.Spoken(people));
        Check("o Orb entende para quem é", g.Resolve("e aí orb mensagem para a maria silva") is { Called: true, Command: { Verb: OrbVerb.Message, Arg: "maria silva" } }
            && g.Resolve("mandar mensagem pra ana")?.Command is { Verb: OrbVerb.Message, Arg: "ana" } && g.Resolve("mandar mensagem no whatsapp")?.Command is { Verb: OrbVerb.Message, Arg: "" });
        Check("a IA preenche o texto, no limite", OrbBrain.Command("mensagem", "{\"para\":\"Maria\",\"texto\":\"Chego às 8.\"}", new Dictionary<string, string>()) is { Verb: OrbVerb.Message, Arg: "Maria", Text: "Chego às 8." }
            && OrbBrain.Command("mensagem", "{\"texto\":\"" + new string('a', 1900) + "\"}", new Dictionary<string, string>()) is { Arg: "", Text.Length: WhatsApp.MaxText });
        using (var ask = JsonDocument.Parse(OrbBrain.AskBody(OrbBrain.Groq, "oi", null, Array.Empty<string>(), DateTime.Now)))
            Check("os contatos não vão para a IA", !ask.RootElement.GetRawText().Contains("Maria"));

        int Row(string said, params string[] rows) => WhatsAppSearch.Choose(rows, said);
        Check("resultado sozinho ou de nome igual é a pessoa", Row("maria", "Maria Silva Disponível") == 0 && Row("Mãe", "Mãe do João", "Mãe") == 1 && Row("maria silva", "Ana Maria Silva", "Maria Silva Ocupada") == 1);
        Check("na dúvida ninguém é escolhido", Row("maria", "Maria Silva", "Família da Maria") == -1 && Row("Mãe", "Mãe", "Mãe") == -1 && Row("maria silva", "Maria Silva A", "Maria Silva B") == -1
            && Row("pedro", "Maria") == -1 && Row("pedro") == -1 && Row("  ", "Maria") == -1);
        Check("grupo ou recado com o nome no meio não é a pessoa", Row("maria", "Família da Maria") == -1 && Row("ana", "João falando com ana") == -1);

        Check("a conversa aberta é a da pessoa escolhida", WhatsAppSearch.Names("Digite uma mensagem para Meu Numero", "Meu Numero (você)") && WhatsAppSearch.Names("Type a message to Maria Silva", "Maria Silva Ocupada")
            && WhatsAppSearch.Names("Digite uma mensagem para 💍", "💍") && !WhatsAppSearch.Names("Digite uma mensagem para Ana Maria Silva Souza", "Maria Silva") && !WhatsAppSearch.Names("Pesquisar", "Maria") && !WhatsAppSearch.Names("Digite uma mensagem para João", "Maria"));
        Check("o nome perde o ponto e o que a fala pôs em volta", WhatsApp.Clean("Meu Numero.") == "Meu Numero" && WhatsApp.Clean(" para o Daniel. ") == "Daniel" && WhatsApp.Clean("é pra minha mãe!") == "mãe"
            && WhatsApp.Clean("@joao_silva") == "joao_silva" && WhatsApp.Clean("O Boticário") == "O Boticário" && WhatsApp.Clean("Paola") == "Paola" && WhatsApp.Clean("...") == "");
        var asks = WhatsApp.Queries("Tiago Luís.");
        Check("a busca começa como foi dito, em minúsculas, e tenta grafias vizinhas", asks[0] == ("tiago luís", true) && asks[1].Text == "tiago luis" && asks.Any(q => q.Text == "thiago luis" && q.Sure) && asks.Any(q => q.Text == "tiago luiz")
            && asks[^1] == ("tiago", false) && asks.Count <= 6, string.Join(" | ", asks));
        Check("nome simples começa pela busca simples", WhatsApp.Queries("Daniel")[0] == ("daniel", true) && WhatsApp.Queries("Daniel").All(q => q.Sure) && WhatsApp.Queries("O Boticário").Any(q => q.Text == "boticario") && WhatsApp.Queries(".").Count == 0);
        Check("maiúscula não faz diferença para achar a pessoa", Row("Daniel", "daniel") == 0 && Row("Daniel", "Daniel Souza", "daniel") == 1 && WhatsAppSearch.Close(new[] { "Família do Daniel", "Daniel Souza", "daniel" }, "Daniel") is ["daniel", "Daniel Souza"]);

        Check("o próprio nome sai bem escrito", OrbText.Own("Esta frase foi enviada pelo Orbe.") == "Esta frase foi enviada pelo Orb." && OrbText.Own("E aí, Órbi, Orby e orb") == "E aí, Orb, Orb e Orb"
            && OrbText.Own("absorbe, orbes, órbita, TzOrbity, forbe") == "absorbe, orbes, órbita, TzOrbity, forbe");
        Check("a dica de grafia devolvida no silêncio não é uma fala", OrbText.Echo("Orb, TzOrbity, WhatsApp") && !OrbText.Echo("abrir o WhatsApp"));
        string Casual(string text) => OrbText.Style(text, true, true);
        Check("jeito informal: minúscula e sem ponto final", Casual("Oi, tudo bem? Já estou saindo.") == "oi, tudo bem? já estou saindo" && Casual("Cheguei agora. Te espero aqui.") == "cheguei agora, te espero aqui"
            && Casual("Esta frase foi enviada pelo Orb.") == "esta frase foi enviada pelo Orb" && Casual("É isso!") == "é isso!", Casual("Cheguei agora. Te espero aqui."));
        Check("siglas, números, abreviações, endereços e reticências ficam", Casual("PIX caiu. O Dr. Paulo pediu 10.5 no site.com.br... Viu") == "PIX caiu, o Dr. Paulo pediu 10.5 no site.com.br... Viu", Casual("PIX caiu. O Dr. Paulo pediu 10.5 no site.com.br... Viu"));
        Check("linhas e aspas também", Casual("Comprar:\n1. Leite.\nPão.\n\"Ok.\"") == "comprar:\n1. leite\npão\n\"ok\"", Casual("Comprar:\n1. Leite.\nPão.\n\"Ok.\"").Replace("\n", "/"));
        Check("cada escolha vale sozinha, e sem elas nada muda", OrbText.Style("Oi. Tudo bem.", true, false) == "oi. tudo bem." && OrbText.Style("Oi. Tudo bem.", false, true) == "Oi, tudo bem" && OrbText.Style(" Oi. Tudo bem. ", false, false) == "Oi. Tudo bem." && OrbText.Style("", true, true) == "" && OrbText.Style(".", true, true) == "");
        (string Who, string Text)? Read(string said, bool ai = false) => WhatsApp.Read(said, ai) is { Verb: OrbVerb.Message } c ? (c.Arg, c.Text) : null;
        Check("abrir o WhatsApp e mandar é um pedido só, com ou sem IA", new[] { false, true }.All(ai =>
            Read("Abra o WhatsApp e envie uma mensagem para o meu número. A mensagem deve ser Teste123.", ai) is ("meu número", "Teste123." or "Teste123")
            && Read("por favor, abre o whats e manda mensagem pra Bia com o texto chego já", ai) == ("Bia", "Chego já")
            && Read("abrir whatsapp e mandar um oi pro Pedro", ai) == ("Pedro", "Oi")
            && Read("envie uma mensagem para o meu número escrito teste 1 2 3", ai) == ("meu número", "Teste 1 2 3"))
            && Read("abrir whatsapp") == null && Read("abra o WhatsApp, por favor") == null, $"{Read("Abra o WhatsApp e envie uma mensagem para o meu número. A mensagem deve ser Teste123.")} {Read("por favor, abre o whats e manda mensagem pra Bia com o texto chego já")} {Read("abrir whatsapp e mandar um oi pro Pedro")} {Read("envie uma mensagem para o meu número escrito teste 1 2 3")}");
        Check("um oi direto é entendido sem IA", Read("Manda um oi pro @joao_silva no whatsapp") == ("joao_silva", "Oi") && Read("envia bom dia pra minha mãe") == ("mãe", "Bom dia")
            && Read("manda um oi pro Meu Numero") == ("Meu Numero", "Oi") && Read("manda \"já saí\" pra Ana Paula") == ("Ana Paula", "Já saí"));
        Check("mensagem com o texto escrito é entendida sem IA", Read("manda mensagem pro João: chego às 8") == ("João", "Chego às 8") && Read("Manda uma mensagem no zap para a Maria dizendo oi, tudo bem?") == ("Maria", "Oi, tudo bem?")
            && Read("manda mensagem pra Ana avisando que chego às 8") == ("Ana", "Chego às 8"));
        Check("com IA, o que pede interpretação fica com ela", Read("manda mensagem pra Ana dizendo que ela esqueceu a chave", true) == null && Read("manda um oi pra Ana e pro João", true) == null && Read("manda um oi pra Ana", true) == ("Ana", "Oi"));
        Check("faltando o texto ou o nome, isso fica claro", Read("manda mensagem pra Ana") == ("Ana", "") && Read("mandar mensagem no whatsapp") == ("", ""));
        Check("o que não é mensagem não vira mensagem", new[] { "manda o relatório pro João", "manda a música parar", "quem mandou mensagem pra Ana", "manda mensagem pra Ana perguntando se ela vem", "diminuir o brilho" }.All(s => Read(s) == null));

        var (launch, search, installed, grace) = (WhatsApp.Launch, WhatsApp.Search, WhatsApp.Installed, OrbService.Grace);
        var before = Svc.Contacts.Items;
        var opened = new List<string>();
        var asked = new List<(string Who, string? Exact)>();
        var result = new WhatsAppFound(WhatsAppPick.Sent, Array.Empty<string>(), "Pedro Souza");
        WhatsApp.Launch = opened.Add;
        WhatsApp.Installed = () => true;
        WhatsApp.Search = (name, exact, _, open, token) => { asked.Add((name, exact)); open(); return Task.FromResult(token.IsCancellationRequested ? new(WhatsAppPick.Cancelled, Array.Empty<string>()) : result); };
        OrbService.Grace = TimeSpan.Zero;
        var orb = new OrbService { Ai = () => new OrbAi(new FakeAi()) };
        string ia = Settings.Current.OrbAi;
        Settings.Current.OrbAi = "";
        try
        {
            Svc.Contacts.Replace(people);
            void Write(string text) => orb.WriteAsync(text).GetAwaiter().GetResult();
            Write("Manda um oi pro Pedro no whatsapp");
            Check("escrever o pedido envia e confirma na conversa", asked is [("Pedro", null)] && opened is ["whatsapp://send?text=Oi"] && orb.Turns is [{ Sent: true, You: "Manda um oi pro Pedro no whatsapp", Title: "Mensagem enviada para Pedro Souza", Text: "Enviei \"Oi\" para Pedro Souza." }] && !orb.Busy);
            Check("escrever não liga o microfone", !orb.Awake && !orb.Requested);
            Check("o nome que deu certo é lembrado uma vez só", Svc.Contacts.Items.Count(c => c.Name == "Pedro") == 1 && Svc.Contacts.Items[0].Name == "Pedro");

            asked.Clear();
            Write("manda mensagem pra Bia");
            Check("sem o texto, o Orb pergunta e nada sai", asked.Count == 0 && orb.Pending is { Who: "Bia", Text: "" } && orb.Reply.Title == "O que escrever para Bia?");
            Write("silenciar o grupo, tá?");
            Check("a frase seguinte é o texto", asked is [("Bia", null)] && opened[^1].EndsWith("text=" + Uri.EscapeDataString("silenciar o grupo, tá?")) && orb.Pending == null);
            asked.Clear();
            Write("manda mensagem pra Bia"); Write("deixa pra lá");
            Check("dá para desistir da pergunta", asked.Count == 0 && orb.Pending == null);

            result = new(WhatsAppPick.Several, new[] { "Caio Lima", "Caio Prado" });
            Write("manda um oi pro Caio");
            Check("com dois resultados, ele pergunta qual e não lembra o nome", orb.Pending is { Options.Count: 2 } && !orb.Turns[^1].Sent && Svc.Contacts.Items.All(c => c.Name != "Caio"));
            asked.Clear();
            result = new(WhatsAppPick.Sent, Array.Empty<string>(), "Caio Prado");
            orb.ChooseAsync("Caio Prado").GetAwaiter().GetResult();
            Check("escolher um nome manda para ele", asked is [("Caio", "Caio Prado")] && orb.Turns[^1] is { Sent: true, You: "Caio Prado" } && orb.Pending == null);
            orb.ChooseAsync("Caio Prado").GetAwaiter().GetResult();
            Check("o mesmo clique não manda duas vezes", asked.Count == 1);
            result = new(WhatsAppPick.Several, new[] { "Caio Lima", "Caio Prado" });
            Write("manda um oi pro Caio"); asked.Clear();
            result = new(WhatsAppPick.Sent, Array.Empty<string>(), "Caio Lima");
            Write("caio lima");
            Check("ou escrever qual deles", asked is [("Caio", "Caio Lima")]);

            Settings.Current.OrbLower = Settings.Current.OrbNoStop = true;
            try
            {
                Write("manda mensagem pra Bia"); Write("Já saí. Te vejo lá.");
                Check("a mensagem sai no jeito escolhido", opened[^1].EndsWith("text=" + Uri.EscapeDataString("já saí, te vejo lá")), opened[^1]);
                asked.Clear();
                Write("mandar mensagem no whatsapp"); Write("para o Daniel."); Write("Oi.");
                Check("o nome respondido vai limpo para a busca", asked is [("Daniel", null)], string.Join(",", asked));
            }
            finally { Settings.Current.OrbLower = Settings.Current.OrbNoStop = false; }

            foreach (var (pick, title) in new[] { (WhatsAppPick.None, "Não achei Zeca"), (WhatsAppPick.Unseen, "Não consegui enviar"), (WhatsAppPick.Unsure, "A mensagem pode não ter ido") })
            {
                result = new(pick, Array.Empty<string>());
                Write("manda um oi pro Zeca");
                Check($"sem certeza ({pick}) nunca diz que enviou", orb.Turns[^1] is { Sent: false } bad && bad.Title.StartsWith(title), orb.Turns[^1].Title);
            }
            result = new(WhatsAppPick.None, Array.Empty<string>());
            Write("manda um oi pra Maria");
            Check("com o número guardado, sobra abrir a conversa pronta", opened[^1].Contains("phone=5521912345678&text=Oi") && orb.Turns[^1] is { Sent: false, Title: "Conversa com Maria aberta" });

            // Por voz há um tempo para desistir, porque o nome pode ter sido mal ouvido.
            result = new(WhatsAppPick.Sent, Array.Empty<string>(), "Ana");
            OrbService.Grace = TimeSpan.FromSeconds(30);
            asked.Clear();
            Svc.Contacts.Replace(new[] { new Contact { Name = "Ana" } });
            var spoken = new OrbCommand(OrbVerb.Message, Arg: "Ana", Text: "Oi");
            var going = orb.SpokenMessageAsync(spoken);
            Check("por voz, espera antes de mandar", !going.IsCompleted && orb.Sending && orb.Reply.Title.StartsWith("Enviando para Ana em") && asked.Count == 0);
            orb.HearAsync("só isso", global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High).GetAwaiter().GetResult();
            Check("dispensar não cancela a mensagem a caminho", orb.Sending && !going.IsCompleted);
            orb.Cancel();
            for (int i = 0; i < 100 && !going.IsCompleted; i++) { Thread.Sleep(5); System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); }
            Check("cancelar nesse tempo não manda nada", going.IsCompleted && asked.Count == 0 && orb.Reply.Title == "Envio cancelado" && !orb.Busy);
            OrbService.Grace = TimeSpan.Zero;

            for (int i = 0; i < 40; i++) Svc.Contacts.Remember("Pessoa " + i);
            Svc.Contacts.Replace(Svc.Contacts.Items.Concat(people).ToList()); Svc.Contacts.Remember("Outra");
            Check("a lista de nomes não cresce sem fim, e quem tem número fica", Svc.Contacts.Items.Count(c => c.Phone.Length == 0) == 30 && people.Where(p => p.Phone.Length > 0).All(p => Svc.Contacts.Items.Contains(p)));

            Write("pergunta sem sentido nenhum");
            Check("sem IA, o que ele não entende é explicado", orb.Reply.Title == "Ainda não entendo isso");
            for (int i = 0; i < 30; i++) Write("frase " + i);
            Check("a conversa guarda só as últimas falas", orb.Turns.Count == 20);
            orb.NewChat();
            Check("nova conversa limpa tudo", orb.Turns.Count == 0 && orb.Pending == null && orb.Reply.Title == "");
        }
        finally
        {
            (WhatsApp.Launch, WhatsApp.Search, WhatsApp.Installed, OrbService.Grace) = (launch, search, installed, grace);
            Settings.Current.OrbAi = ia;
            Svc.Contacts.Replace(before);
        }
    }

    /// <summary>Uma "fala" sintética: vogais com formantes que mudam, sobre um ruído leve. O tom e o ritmo variam como uma pessoa.</summary>
    static byte[] Talk((double F1, double F2, double Ms)[] sounds, double pitch, double pace, int seed, double silence = 700)
    {
        var rng = new Random(seed);
        var pcm = new List<short>();
        void Quiet(double ms) { for (int i = 0; i < ms * 16; i++) pcm.Add((short)(rng.Next(-40, 41))); }
        Quiet(400);
        double phase = 0;
        foreach (var (f1, f2, ms) in sounds)
        {
            int n = (int)(ms * pace * 16);
            for (int i = 0; i < n; i++)
            {
                phase += pitch / 16000;
                double v = 0;
                for (int h = 1; h * pitch < 5000; h++)
                {
                    double f = h * pitch, gain = 1 / (1 + Math.Pow((f - f1) / 110, 2)) + .7 / (1 + Math.Pow((f - f2) / 160, 2)) + .01;
                    v += gain * Math.Sin(2 * Math.PI * h * phase);
                }
                double edge = Math.Min(1, Math.Min(i, n - i) / 240.0);
                pcm.Add((short)Math.Clamp(v * 3500 * (.35 + .65 * edge) + rng.Next(-40, 41), -32000, 32000));
            }
        }
        Quiet(silence);
        var bytes = new byte[pcm.Count * 2];
        Buffer.BlockCopy(pcm.ToArray(), 0, bytes, 0, bytes.Length);
        return bytes;
    }

    static void OrbCallPrint()
    {
        Console.WriteLine("Orb: o chamado reconhecido pela voz de quem ensinou");
        (double, double, double)[] call = { (420, 2000, 150), (750, 1250, 190), (320, 2300, 170), (480, 900, 220), (350, 1100, 90) };
        (double, double, double)[][] others =
        {
            new[] { (420.0, 2000.0, 150.0), (750, 1250, 190), (320, 800, 260), (520, 1900, 180), (330, 2250, 120) },
            new[] { (420.0, 2000.0, 150.0), (750, 1250, 190), (520, 1850, 260), (430, 850, 90), (740, 1300, 260) },
            new[] { (740.0, 1300.0, 180.0), (470, 900, 200), (700, 1400, 240), (420, 1950, 220), (330, 850, 200) }
        };
        var lesson = new CallLesson();
        var steps = new List<LessonStep>();
        var into = new CallFrames((t, l) => { if (lesson.Push(t, l) is not LessonStep.None and var s) steps.Add(s); });
        void Teach((double, double, double)[] what, double pitch, double pace, int seed) => into.Push(Talk(what, pitch, pace, seed));
        Teach(call[..1], 120, 1.6, 1);
        Check("um pedaço curto demais não conta como chamado", lesson.Kept == 0 && !steps.Contains(LessonStep.Kept), string.Join(",", steps));
        double[] tones = { 120, 126, 115, 122, 130, 118 }, rates = { 1, 1.08, .94, 1.03, .97, 1.1 };
        for (int i = 0; i < 6; i++) Teach(call, tones[i], rates[i], 10 + i);
        Check("seis chamados aprendidos", lesson.Kept == CallLesson.Calls && lesson.Profile == null, string.Join(",", steps));
        foreach (var other in others) Teach(other, 121, 1, 30);
        Check("e as outras frases encerram a lição", steps[^1] == LessonStep.Done && lesson.Profile != null, string.Join(",", steps));
        if (lesson.Profile is not { } p) return;
        Check("os limites ficam na faixa segura", p.Strict is >= CallLesson.Least and <= CallLesson.Most && p.Loose >= p.Strict && p.Taught.Count == 6, $"{p.Strict:0.00} / {p.Loose:0.00}");

        double Far(byte[] pcm, CallProfile who)
        {
            var spot = new CallSpotter { Profile = who };
            double best = double.PositiveInfinity;
            new CallFrames((t, l) => best = Math.Min(best, spot.Push(t, l))).Push(pcm);
            return best;
        }
        double again = Far(Talk(call, 124, 1.05, 90), p), wrong = others.Min(o => Far(Talk(o, 119, 1.04, 91), p));
        Check("outro chamado da mesma voz é reconhecido", again <= p.Strict, $"{again:0.00} de {p.Strict:0.00}");
        Check("as outras frases não", wrong > p.Strict, $"{wrong:0.00} de {p.Strict:0.00}");
        var noise = new byte[16000 * 2 * 4];
        new Random(5).NextBytes(noise);
        Check("chiado e silêncio também não", Far(noise, p) > p.Strict && Far(new byte[16000 * 2 * 4], p) > p.Strict);

        // Com "Escutar sempre" esta conta roda o dia inteiro. Medida em tempo do processador por segundo de som.
        double Cost(byte[] pcm)
        {
            Far(pcm, p);        // aquece
            double least = double.PositiveInfinity;
            for (int i = 0; i < 3; i++) { var clock = System.Diagnostics.Stopwatch.StartNew(); Far(pcm, p); least = Math.Min(least, clock.Elapsed.TotalMilliseconds); }
            return least / (pcm.Length / 32000.0) / 10;     // % de um núcleo
        }
        var chatter = Enumerable.Range(0, 14).SelectMany(i => Talk(others[i % 3], 112 + i, 1, 60 + i, 60)).ToArray();
        double calm = Cost(new byte[16000 * 2 * 15]), busy = Cost(chatter);
        Console.WriteLine($"       escuta: {calm:0.00}% de um núcleo na sala quieta, {busy:0.00}% com conversa ao fundo");
        Check("ouvir o dia inteiro quase não gasta: sala quieta e conversa ao fundo", calm < 1 && busy < 6, $"{calm:0.00}% e {busy:0.00}% de um núcleo");

        var back = CallProfile.Load(p.Save());
        Check("a voz guardada volta igual", back != null && back.Taught.Count == 6 && Math.Abs(back.Strict - p.Strict) < 1e-6 && Math.Abs(back.Loose - p.Loose) < 1e-6 && Math.Abs(Far(Talk(call, 124, 1.05, 90), back) - again) < 1e-3);
        Check("arquivo estragado não vira uma voz", CallProfile.Load(new byte[40]) == null && CallProfile.Load(Array.Empty<byte>()) == null && CallProfile.Load(p.Save()[..100]) == null);
        for (int i = 0; i < 9; i++) p.Learn(p.Taught[0]);
        Check("o que aprende sozinho é limitado e não troca o que foi ensinado", p.Learned.Count <= CallProfile.MaxLearned && p.Taught.Count == 6);

        string previous = Settings.DataDir, dir = Path.Combine(Path.GetTempPath(), "tzorbity-voz-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            var ear = new CallEar { Profile = p };
            ear.Save();
            string file = Path.Combine(dir, CallEar.FileName);
            Check("a voz fica cifrada neste PC e volta ao reabrir", File.Exists(file) && CallProfile.Load(File.ReadAllBytes(file)) == null && new CallEar().Knows);
            ear.Save();
            ear.Profile = null; ear.Save();
            Check("esquecer apaga o arquivo e a cópia", !File.Exists(file) && !File.Exists(file + ".bak") && !new CallEar().Knows);

            var orb = new OrbService { Execute = c => Task.FromResult(("feito", "")) };
            orb.Ear.Profile = p;
            const Windows.Media.SpeechRecognition.SpeechRecognitionConfidence High = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High, Low = Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low;
            orb.HearAsync("e aí orb", High, 800).GetAwaiter().GetResult();
            Check("com a voz ensinada, o Windows sozinho não acorda", !orb.Awake);
            orb.HearAsync("e aí orb", High, 800).GetAwaiter().GetResult();
            Check("mas chamar duas vezes com clareza ainda vale", orb.Awake);
            orb.Rest();
            for (int i = 0; i < 3; i++) orb.HearAsync("e aí orb", Low, 800).GetAwaiter().GetResult();
            Check("e o incerto não vale nem repetido", !orb.Awake);
        }
        finally { Settings.DataDir = previous; try { Directory.Delete(dir, true); } catch { } }
    }

    static void OrbLife()
    {
        Console.WriteLine("Orb: os gestos dos olhos");
        var acts = Enum.GetValues<OrbAct>().Where(a => a != OrbAct.None).ToList();
        string jump = "", rest = "", wild = "";
        foreach (var act in acts)
            foreach (double side in new[] { -1d, 1 })
            {
                double end = OrbActs.Length(act);
                if (OrbActs.Pose(act, 0, side) != default || OrbActs.Pose(act, end, side) != default) rest = act.ToString();
                OrbPose last = default;
                for (double t = 0; t <= end + .02; t += .005)
                {
                    var p = OrbActs.Pose(act, t, side);
                    if (Math.Abs(p.X - last.X) > 2.2 || Math.Abs(p.Y - last.Y) > 1.2 || Math.Abs(p.Tilt - last.Tilt) > 2.5 || Math.Abs(p.Left - last.Left) > .2 || Math.Abs(p.Right - last.Right) > .2 || Math.Abs(p.Happy - last.Happy) > .2)
                        jump = $"{act} {t:0.000}";
                    if (Math.Abs(p.X) > 10 || p.Y is < -14 or > 6 || Math.Abs(p.Tilt) > 20 || Math.Abs(p.LookX) > 1.05 || Math.Abs(p.LookY) > 1 || p.Left < -1 || p.Right < -1 || p.Happy is < 0 or > 2.01 || p.Hold is < 0 or > 1.01 || Math.Abs(p.Wide) > .25 || Math.Abs(p.Tall) > .3)
                        wild = $"{act} {t:0.000} {p}";
                    last = p;
                }
            }
        Check("todo gesto começa e termina no repouso", rest == "", rest);
        Check("nenhum gesto dá salto", jump == "", jump);
        Check("nem tira os olhos do lugar deles no balão", wild == "", wild);
        Check("comemora o que enviou e o que aprendeu", OrbActs.For("Mensagem enviada para Marina", true) == OrbAct.Cheer && OrbActs.For("Pronto, já conheço o seu chamado", false) == OrbAct.Cheer);
        Check("fica confuso quando não entende", OrbActs.For("Não entendi", false) == OrbAct.Confused && OrbActs.For("Ainda não entendo isso", false) == OrbAct.Confused);
        Check("sorri quando fez, balança que não quando falhou", OrbActs.For("Brilho em 60%", false) == OrbAct.Proud && OrbActs.For("Não achei Marina no WhatsApp", false) == OrbAct.Refuse && OrbActs.For("Me chamou?", false) == OrbAct.Curious);
        Check("estados e respostas em texto não pedem gesto", new[] { "", "Orb", "Pode falar", "Pensando", "Enviando para Marina em 4 s", "Diga \"E aí, Orb\"" }.All(t => OrbActs.For(t, false) == OrbAct.None));
        Check("sozinho, só gestos calmos, sem comemorar nem ficar confuso à toa", Enum.GetValues<OrbMood>().All(m => Enumerable.Range(0, 21).All(i => OrbActs.Idle(m, i % 2, i / 20.0) is not (OrbAct.Cheer or OrbAct.Confused or OrbAct.Refuse or OrbAct.Proud))));
        var smile = new System.Windows.Point[EyeBall.Points];
        EyeBall.Contour(1, 0, 0, 1, 2, 0, smile);
        Check("a alegria é uma meia-lua: o meio da pálpebra de baixo fica acima dos cantos", smile[6].Y < smile[0].Y && smile[6].Y < smile[3].Y && smile[1].Y < smile[6].Y);

        string L(string text, bool asked = true) => OrbText.Listed(text, asked).Replace("\n", "/");
        Check("lista falada vira linhas", L("lista de compras: arroz, feijão, café e pão") == "Lista de compras:/• arroz/• feijão/• café/• pão" && L("arroz, feijão e café") == "• arroz/• feijão/• café", L("lista de compras: arroz, feijão, café e pão"));
        Check("em ordem, vira números", L("Primeiro acordar cedo, segundo tomar café e terceiro ir pro trabalho.", false) == "1. acordar cedo/2. tomar café/3. ir pro trabalho" && L("1. acordar 2. comer", false) == "1. acordar/2. comer", L("Primeiro acordar cedo, segundo tomar café e terceiro ir pro trabalho.", false));
        Check("conversa comum com vírgulas não vira lista", new[] { "oi, tudo bem, já estou saindo", "o segundo jogo foi melhor", "a primeira vez foi boa, 2 vezes não" }.All(t => OrbText.Listed(t, false) == t) && OrbText.Listed("- a\n- b", true) == "• a\n• b");
        Check("pedido de lista ou de tom é percebido, e o resto não", OrbText.WantsList("faz uma lista de compras") && OrbText.WantsList("coloca em ordem") && OrbText.WantsFormal("escreve uma mensagem formal para o Daniel") && OrbText.WantsFormal("escreva de um jeito mais profissional")
            && !OrbText.WantsFormal("oi, tudo bem?") && !OrbText.WantsFormal("a festa é formal") && !OrbText.Shaped("chego às 8, tá bom?"));
        Check("o balão mantém as linhas de uma lista", OrbBrain.Clean("Para o bolo:\n\n- **3 ovos**\n- farinha\n\n- leite") == "Para o bolo:\n• 3 ovos\n• farinha\n• leite" && OrbBrain.Clean("1. Abrir\n2. Salvar") == "1. Abrir\n2. Salvar" && OrbBrain.Clean("Um.\nDois.") == "Um. Dois.", OrbBrain.Clean("Para o bolo:\n\n- **3 ovos**\n- farinha\n\n- leite"));
        Check("a IA diz quando a mensagem é formal", OrbBrain.Command("mensagem", "{\"para\":\"Daniel\",\"texto\":\"Prezado Daniel,\\nbom dia.\",\"tom\":\"formal\"}", new Dictionary<string, string>()) is { Formal: true, Text: "Prezado Daniel,\nbom dia." }
            && OrbBrain.Command("mensagem", "{\"para\":\"Daniel\",\"texto\":\"oi\"}", new Dictionary<string, string>()) is { Formal: false });
        Check("lista e tom formal vão para a IA; o ditado comum, não", WhatsApp.Read("manda uma mensagem formal para o Daniel dizendo: vou faltar", true) == null && WhatsApp.Read("manda uma mensagem para o Daniel dizendo: vou faltar", true) is { Text.Length: > 0, Formal: false }
            && WhatsApp.Read("manda uma mensagem formal para o Daniel dizendo que vou faltar", false) is { Arg: "Daniel", Formal: true });
    }

    /// <summary>Vários pedidos numa fala. A IA do Groq só devolve uma ferramenta por resposta.</summary>
    static void OrbMany(FakeAi web, OrbService orb, List<OrbCommand> done, Action<string> said, Action speak)
    {
        void Fresh() { done.Clear(); web.Asked.Clear(); web.Replies.Clear(); }
        const string pause = "{\"acao\":\"pausar\"}", spotify = "{\"nome\":\"Spotify\"}";
        Fresh(); said("Pause o vídeo e abra o Spotify."); web.Calls(("musica", pause)); web.Calls(("abrir_programa", spotify)); web.Says(OrbBrain.NotMine);
        speak();
        Check("dois pedidos numa fala: a IA devolve um por vez e os dois são feitos", done is [{ Verb: OrbVerb.Pause }, { Verb: OrbVerb.App, Arg: "Spotify" }] && orb.Reply == ("fiz Pause · fiz App", "") && !orb.Thinking, orb.Reply.ToString());
        using (var last = JsonDocument.Parse(web.Asked[^1].Body))
        {
            var talk = last.RootElement.GetProperty("messages").EnumerateArray().ToList();
            Check("a pergunta seguinte leva o que ela já chamou", talk.Count >= 6 && talk[^4].GetProperty("tool_calls")[0].GetProperty("id").GetString() == talk[^3].GetProperty("tool_call_id").GetString() && talk[^5].GetProperty("role").GetString() == "user" && talk[^1].GetProperty("role").GetString() == "tool");
        }
        Fresh(); said("Silencia o som e abaixa o brilho"); speak();
        Check("na lista, vários pedidos nem passam pela IA", web.Asked.Count == 1 && done is [{ Verb: OrbVerb.Mute }, { Verb: OrbVerb.Brightness, By: < 0 }], string.Join(",", done));
        Fresh(); said("pausa o vídeo e me diz a capital da França"); web.Calls(("musica", pause)); web.Says("Paris.");
        speak();
        Check("ação e pergunta juntas: faz e responde", done is [{ Verb: OrbVerb.Pause }] && orb.Reply == ("fiz Pause", "Paris."), orb.Reply.ToString());
        Fresh(); said("pausa o vídeo e abre aquele programa verde"); web.Calls(("musica", pause));
        speak();
        Check("se a IA some no meio, faz o que entendeu e avisa", done.Count == 1 && orb.Reply.Text.Contains("Peça de novo"), orb.Reply.ToString());
        Fresh(); said("pausa tudo, e já"); for (int i = 0; i < 9; i++) web.Calls(("musica", pause));
        speak();
        Check("IA que repete a mesma ação não a faz duas vezes", done.Count == 1 && web.Asked.Count == 3);
        Fresh(); said("bota um timer de 5 segundos"); web.Calls(("timer", "{\"segundos\":5}")); speak();
        Check("pedido simples não paga outra pergunta", web.Asked.Count == 2 && done.Count == 1);
        var run = orb.Execute;
        orb.Execute = c => { done.Add(c); return c.Verb == OrbVerb.Pause ? throw new InvalidOperationException("de propósito") : Task.FromResult(("Volume em 40%", "")); };
        Fresh(); orb.WriteAsync("pause o vídeo, silencie o som").GetAwaiter().GetResult();
        Check("um que falha não segura o outro, e ele diz que falhou", done.Count == 2 && orb.Reply.Title == "Não consegui fazer uma parte · Volume em 40%" && OrbActs.For(orb.Reply.Title, false) == OrbAct.Refuse, orb.Reply.ToString());
        orb.Execute = run;
        Check("a mesma pessoa não recebe duas mensagens por insistência da IA", !OrbBrain.Fresh(new(OrbVerb.Message, Arg: "Ana", Text: "oi!"), new[] { new OrbCommand(OrbVerb.Message, Arg: "ana", Text: "oi") })
            && OrbBrain.Fresh(new(OrbVerb.Message, Arg: "João", Text: "oi"), new[] { new OrbCommand(OrbVerb.Message, Arg: "Ana", Text: "oi") }));
        Fresh(); web.Calls(("mensagem", "{\"texto\":\"oi\"}")); web.Calls(("abrir_programa", spotify)); web.Says(OrbBrain.NotMine);
        orb.WriteAsync("manda mensagem pra Ana dizendo oi e pause o vídeo").GetAwaiter().GetResult();
        Check("outro pedido atrás de uma mensagem não vai escrito nela, e é feito mesmo se faltar o nome", web.Asked.Count == 3 && orb.Pending is { Who: "", Text: not "" } && done is [{ Verb: OrbVerb.App }], orb.Reply + " " + string.Join(",", done));
        Fresh(); orb.NewChat();
        var g = new OrbGrammar(new[] { "mirror" }, Array.Empty<string>(), new[] { "sair" }, new[] { "Spotify", "Google Chrome" });
        string All(string text) => g.ResolveAll(text) is { } all ? string.Join(",", all.Select(c => c.Verb + (c.To?.ToString() ?? "") + c.Arg)) : "nada";
        Check("a lista separa os pedidos de uma frase", All("Pause o vídeo e abra o Spotify.") == "Pause,AppSpotify" && All("e aí Orb, pausar o vídeo, abrir o Chrome e depois silenciar") == "Pause,AppGoogle Chrome,Mute"
            && All("por favor, abra o espelho") == "Openmirror" && All("inicie rotina sair e também pule o vídeo") == "Routinesair,Next", All("Pause o vídeo e abra o Spotify.") + " / " + All("e aí Orb, pausar o vídeo, abrir o Chrome e depois silenciar") + " / " + All("inicie rotina sair e também pule o vídeo"));
        Check("o \"e\" de um número não separa", All("timer de um minuto e meio e brilho em vinte e cinco por cento") == "Timer90,Brightness25", All("timer de um minuto e meio e brilho em vinte e cinco por cento"));
        Check("com um pedaço desconhecido, nada é feito pela metade", new[] { "pause o vídeo e faz um café", "pausar o vídeo abrir o spotify agora mesmo", "pausar o vídeo e mais", "pausar o vídeo e deixa pra lá", "", "e" }.All(t => All(t) == "nada"));
        Check("verbos de quem escreve valem para um pedido só", g.Resolve("pause o vídeo")?.Command.Verb == OrbVerb.Pause && g.Resolve("abra o spotify")?.Command is { Verb: OrbVerb.App } && g.Resolve("abra a porta") == null);
        Check("percebe um pedido depois da mensagem", g.Trails("mande um oi para a Ana e abra o Spotify") && !g.Trails("mande um oi para a Ana dizendo: pausar o vídeo") && !g.Trails("manda mensagem pra Ana dizendo oi e tchau"));
    }

    static void OrbIntelligence()
    {
        Console.WriteLine("Orb com IA: o que vai, o que volta e o que nunca vira ação");
        var none = new Dictionary<string, string>();
        var sections = new Dictionary<string, string> { ["Espelho"] = "mirror" };
        OrbCommand? Tool(string name, string args) => OrbBrain.Command(name, args, sections);
        Check("ações da IA viram as mesmas ações da lista", Tool("timer", "{\"segundos\":5}") is { Verb: OrbVerb.Timer, To: 5 }
            && Tool("ajustar", "{\"o_que\":\"brilho\",\"valor\":35,\"tela\":\"segunda\"}") is { Verb: OrbVerb.Brightness, To: 35, Screen: OrbScreen.Secondary }
            && Tool("ajustar", "{\"o_que\":\"volume\",\"mudar\":-20}") is { Verb: OrbVerb.Volume, By: -20, To: null }
            && Tool("abrir_programa", "{\"nome\":\"Spotify\"}") is { Verb: OrbVerb.App, Arg: "Spotify" } && Tool("abrir_secao", "{\"secao\":\"Espelho\"}") is { Verb: OrbVerb.Open, Arg: "mirror" }
            && Tool("pesquisar", "{\"pergunta\":\"placar\"}") is { Verb: OrbVerb.Search, Arg: "placar" } && Tool("som", "{\"ligado\":false}") is { Verb: OrbVerb.Mute });
        Check("valor impossível é limitado", Tool("timer", "{\"segundos\":999999}") is { To: 10800 } && Tool("timer", "{\"segundos\":1}") is { To: 5 }
            && Tool("ajustar", "{\"o_que\":\"brilho\",\"valor\":900}") is { To: 100 } && Tool("timer", "{\"segundos\":\"45\"}") is { To: 45 });
        Check("ferramenta inventada, incompleta ou quebrada não é nada", Tool("apagar_arquivos", "{}") == null && Tool("timer", "{}") == null && Tool("timer", "{\"segundos\":-3}") == null
            && Tool("ajustar", "{\"o_que\":\"brilho\"}") == null && Tool("ajustar", "{\"valor\":5}") == null && Tool("timer", "não é json") == null && Tool("timer", "[]") == null && Tool("abrir_secao", "{\"secao\":\"X\"}") == null
            && Tool("abrir_programa", "{\"nome\":\" \"}") == null);
        Check("resposta vazia ou estranha não derruba", OrbBrain.Read("{}", none) is { Text: "", Commands.Count: 0 } && OrbBrain.Read("{\"choices\":[]}", none).Text == "");
        Check("texto da IA sai limpo", OrbBrain.Clean("**Brasil** venceu【1†L2】 por 2 a 1.\n\nVeja [aqui](https://x.y).") == "Brasil venceu por 2 a 1. Veja aqui." && OrbBrain.Clean(new string('a', 900)).Length == 320);
        Check("endereço da IA: https, ou http só neste PC", OrbBrain.Address("https://api.openai.com/v1/") == "https://api.openai.com/v1" && OrbBrain.Address("http://localhost:11434/v1") == "http://localhost:11434/v1"
            && OrbBrain.Address("http://exemplo.com/v1") == null && OrbBrain.Address("https://a:b@exemplo.com") == null && OrbBrain.Address("file:///c:/x") == null && OrbBrain.Address("lixo") == null);
        using (var ask = JsonDocument.Parse(OrbBrain.AskBody(OrbBrain.Groq, "oi", null, new[] { "Espelho" }, DateTime.Now)))
            Check("o pedido leva só a fala, as regras e as ações", ask.RootElement.GetProperty("messages").GetArrayLength() == 2 && ask.RootElement.GetProperty("tools").GetArrayLength() == 13);

        bool Heard(params (double Level, int Ms)[] parts) { var gate = new SpeechGate(); foreach (var (level, ms) in parts) for (int t = 0; t < ms; t += 50) gate.Push(level, 50); return gate.Ended; }
        Check("a fala termina no silêncio", Heard((.003, 500), (.1, 1200), (.003, 1850)) && !Heard((.003, 500), (.1, 1200), (.003, 1500)));
        Check("silêncio, ruído constante ou um estalo não são fala", !Heard((.003, 9000)) && !Heard((.015, 9000)) && !Heard((.003, 500), (.3, 100), (.003, 5000)));
        Check("quem não para de falar é cortado no limite, de um minuto", Heard((.003, 300), (.1, 61000)) && !Heard((.003, 300), (.1, 45000)));
        Check("TV baixa ao fundo não impede o fim da fala", Heard((.003, 500), (.15, 2000), (.012, 1900)));
        byte[] wav = SpeechGate.Wav(new byte[3200], 16000);
        using (var read = new NAudio.Wave.WaveFileReader(new MemoryStream(wav)))
            Check("o áudio é um WAV válido", read.WaveFormat is { SampleRate: 16000, Channels: 1, BitsPerSample: 16 } && read.TotalTime.TotalMilliseconds == 100);

        string previous = Settings.DataDir, dir = Path.Combine(Path.GetTempPath(), "tzorbity-ia-" + Guid.NewGuid().ToString("N"));
        var s = Settings.Current;
        var before = (s.OrbAi, s.OrbAiUrl, s.OrbAiModel, s.OrbAiVoice);
        Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            var web = new FakeAi();
            var ai = new OrbAi(web);
            s.OrbAi = "";
            Check("sem escolha não há IA", !ai.Ready);
            s.OrbAi = "groq";
            Check("IA sem chave não é usada", !ai.Ready);
            ai.SetKey(" chave-de-teste\r\n");
            string file = Path.Combine(dir, OrbAi.FileName);
            Check("a chave fica cifrada e volta depois de reabrir", ai.Ready && !System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file)).Contains("chave-de-teste") && new OrbAi(web).Ready);
            s.OrbAi = "custom"; s.OrbAiUrl = "https://um.exemplo/v1"; s.OrbAiModel = "m"; s.OrbAiVoice = "";
            ai.SetKey("segredo-um");
            s.OrbAiUrl = "https://outro.exemplo/v1";
            Check("trocar o endereço não leva a chave junto", !ai.HasKey);
            s.OrbAiUrl = "https://um.exemplo/v1";
            Check("e a do endereço antigo continua dele", ai.HasKey);

            var orb = new OrbService { Ai = () => ai };
            var done = new List<OrbCommand>();
            orb.Execute = c => { done.Add(c); return Task.FromResult(($"fiz {c.Verb}", "")); };
            void Speak() => orb.AskAsync(wav).GetAwaiter().GetResult();
            s.OrbAi = "groq";
            void Said(string text) => web.Replies.Enqueue((200, JsonSerializer.Serialize(new { text })));

            Said("Diminuir o brilho."); web.Asked.Clear();
            Speak();
            Check("fala que está na lista é atendida por ela, sem perguntar à IA", web.Asked.Count == 1 && web.Asked[0].Url.EndsWith("/audio/transcriptions") && web.Asked[0].Key == "Bearer chave-de-teste"
                && done is [{ Verb: OrbVerb.Brightness, By: -20 }] && orb.Reply.Title == "fiz Brightness" && !orb.Thinking);
            done.Clear(); web.Asked.Clear();
            Said("bota um timer de 5 segundos aí"); web.Calls(("timer", "{\"segundos\":5}"));
            Speak();
            Check("pedido livre vira ação", done is [{ Verb: OrbVerb.Timer, To: 5 }] && orb.Heard.StartsWith("bota um timer") && orb.Awake && web.Asked.Count == 2);
            done.Clear();
            Said("quem foi santos dumont"); web.Says("Inventor brasileiro, pioneiro da aviação.");
            Speak();
            Check("pergunta vira texto na ilha", done.Count == 0 && orb.Reply.Text == "Inventor brasileiro, pioneiro da aviação.");
            web.Asked.Clear();
            Said("quanto foi o jogo"); web.Calls(("pesquisar", "{\"pergunta\":\"placar do jogo\"}"));
            web.Calls(("abrir_programa", "{\"nome\":\"Calculadora\"}"));
            Speak();
            Check("o que vem da pesquisa nunca vira ação", done.Count == 0 && web.Asked.Count == 3 && web.Asked[2].Body.Contains("browser_search") && !web.Asked[2].Body.Contains("abrir_programa") && orb.Reply.Title == "placar do jogo");
            Said("faz tudo"); web.Calls(("som", "{\"ligado\":false}"), ("bebi_agua", "{}"), ("apagar", "{}"), ("timer", "{\"segundos\":60}"), ("cancelar_timer", "{}"), ("pomodoro", "{\"ligar\":true}"), ("musica", "{\"acao\":\"tocar\"}"));
            Speak();
            Check("no máximo cinco ações por fala", done.Select(c => c.Verb).SequenceEqual(new[] { OrbVerb.Mute, OrbVerb.Water, OrbVerb.Timer, OrbVerb.TimerStop, OrbVerb.PomodoroStart }));
            OrbMany(web, orb, done, Said, Speak);
            done.Clear(); web.Asked.Clear();
            Said("oi"); web.Replies.Enqueue((400, "{}")); web.Says("Olá!");
            Speak();
            Check("chamada mal escrita pela IA é tentada mais uma vez", orb.Reply.Text == "Olá!" && web.Asked.Count == 3);
            web.Replies.Enqueue((401, "{}")); Speak();
            Check("chave recusada é explicada", orb.Reply.Title.Contains("chave"));
            web.Replies.Enqueue((400, "{}"));
            Check("o teste da chave explica a recusa e nunca mostra a chave", ai.TestAsync().GetAwaiter().GetResult() is var told && told.Contains("não foi aceita") && !told.Contains("chave-de-teste"));
            web.Replies.Enqueue((429, "{}")); Speak();
            Check("limite grátis atingido é explicado", orb.Reply.Title.Contains("Limite"));
            web.Replies.Clear(); Speak();
            Check("sem internet é explicado e o Orb segue atendendo", orb.Reply.Text.Contains("internet") && orb.Awake && !orb.Thinking);
            Said(""); Speak();
            Check("fala vazia pede para repetir", orb.Reply.Title == "Não entendi");

            // O texto ditado para quem já foi escolhido: a IA escreve a lista ou o tom, sem saber para quem é.
            var (finder, present) = (WhatsApp.Search, WhatsApp.Installed);
            WhatsApp.Installed = () => true;
            var gone = new List<string>();
            WhatsApp.Search = (_, _, text, _, _) => { gone.Add(text); return Task.FromResult(new WhatsAppFound(WhatsAppPick.Sent, new[] { "Marina" }, "Marina")); };
            var style = (s.OrbLower, s.OrbNoStop);
            (s.OrbLower, s.OrbNoStop) = (true, true);
            void Dictate(string ask, string text) { orb.WriteAsync(ask).GetAwaiter().GetResult(); orb.WriteAsync(text).GetAwaiter().GetResult(); }
            web.Replies.Clear(); web.Asked.Clear();
            web.Calls(("mensagem", "{\"texto\":\"Tarefas:\\n1. Estudar\\n2. Treinar\",\"tom\":\"normal\"}"));
            Dictate("manda mensagem pra Marina", "faz uma lista em ordem com estudar e depois treinar");
            Check("a lista ditada chega em linhas, e o nome não vai para a IA", gone is ["tarefas:\n1. estudar\n2. treinar"] && web.Asked.Count == 1 && !web.Asked[0].Body.Contains("Marina"), string.Join("|", gone).Replace("\n", "/"));
            gone.Clear();
            web.Calls(("mensagem", "{\"texto\":\"Prezada, bom dia.\\nNão poderei comparecer.\",\"tom\":\"formal\"}"));
            Dictate("manda uma mensagem formal pra Marina", "não vou poder ir");
            Check("a mensagem formal não perde maiúsculas nem pontos", gone is ["Prezada, bom dia.\nNão poderei comparecer."] && web.Asked[^1].Body.Contains("formal"), string.Join("|", gone).Replace("\n", "/"));
            gone.Clear(); web.Asked.Clear();
            Dictate("manda mensagem pra Marina", "Já estou saindo.");
            Check("texto comum vai como foi dito, sem passar pela IA", gone is ["já estou saindo"] && web.Asked.Count == 0, string.Join("|", gone));
            gone.Clear(); web.Replies.Enqueue((429, "{}"));
            Dictate("manda mensagem pra Marina", "lista de compras: arroz, feijão e café");
            Check("sem a IA, a lista ainda sai em linhas", gone is ["lista de compras:\n• arroz\n• feijão\n• café"], string.Join("|", gone).Replace("\n", "/"));
            (WhatsApp.Search, WhatsApp.Installed) = (finder, present); (s.OrbLower, s.OrbNoStop) = style; web.Replies.Clear(); orb.Rest();

            web.Asked.Clear(); Said("Esta frase foi enviada pelo Orbe"); web.Says("Oi, eu sou o Orbe.");
            Speak();
            Check("a transcrição recebe a grafia do nome, e a resposta sai com ela", web.Asked[0].Body.Contains(OrbText.Hint) && orb.Heard.EndsWith("pelo Orb") && orb.Reply.Text == "Oi, eu sou o Orb.", orb.Heard + " / " + orb.Reply.Text);
            Check("e o pedido comum não diz que a fala pode ser de outra pessoa", !web.Asked[^1].Body.Contains("sem o seu nome"));
            int talk = orb.Turns.Count;
            orb.HearAsync("e aí orb", Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High).GetAwaiter().GetResult(); orb.Rest();
            for (int i = 0; i < 2; i++) orb.HearAsync("e aí orb", Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.Low, 800).GetAwaiter().GetResult();
            Said("passa o sal aí"); web.Says(OrbBrain.NotMine);
            orb.AskAsync(null, wav, null, true).GetAwaiter().GetResult();
            Check("conversa que não era com ele acaba calada e não fica no histórico", orb is { Awake: false, Mood: OrbMood.None } && orb.Turns.Count == talk && orb.Turns.All(t => t.You != "passa o sal aí") && web.Asked[^1].Body.Contains("sem o seu nome"), $"{orb.Mood} {orb.Turns.Count}/{talk}");

            web.Asked.Clear(); web.Says("Oi, como posso ajudar?");
            orb.WriteAsync("me conta uma coisa").GetAwaiter().GetResult();
            Check("o que é escrito vai em texto, sem áudio", web.Asked is [var typed] && typed.Url.EndsWith("/chat/completions") && !typed.Body.Contains("input_audio") && orb.Turns[^1] is { You: "me conta uma coisa", Text: "Oi, como posso ajudar?" });
            web.Asked.Clear(); done.Clear();
            web.Calls(("mensagem", "{\"para\":\"Ana\",\"texto\":\"Você esqueceu a chave.\"}"), ("mensagem", "{\"para\":\"João\",\"texto\":\"Oi\"}")); web.Says(OrbBrain.NotMine);
            var (search, installed) = (WhatsApp.Search, WhatsApp.Installed);
            var sent = new List<string>();
            WhatsApp.Installed = () => true;
            WhatsApp.Search = (name, _, _, _, _) => { sent.Add(name); return Task.FromResult(new WhatsAppFound(WhatsAppPick.Sent, Array.Empty<string>(), name)); };
            try { orb.WriteAsync("avisa a Ana que ela esqueceu a chave e manda um oi pro João").GetAwaiter().GetResult(); }
            finally { (WhatsApp.Search, WhatsApp.Installed) = (search, installed); }
            Check("a IA pode mandar para duas pessoas num pedido só", sent.SequenceEqual(new[] { "Ana", "João" }) && orb.Turns[^1].Sent && orb.Reply.Title == "Mensagem enviada para Ana · Mensagem enviada para João" && !orb.Busy, orb.Reply.Title);

            web.Asked.Clear(); done.Clear(); orb.NewChat();
            web.Says("Paris."); orb.WriteAsync("qual a capital da França").GetAwaiter().GetResult();
            sent.Clear(); WhatsApp.Installed = () => true;
            WhatsApp.Search = (name, _, _, _, _) => { sent.Add(name); return Task.FromResult(new WhatsAppFound(WhatsAppPick.Sent, Array.Empty<string>(), "Nome Completo Secreto")); };
            try
            {
                web.Calls(("abrir_programa", "{\"nome\":\"WhatsApp\"}"), ("mensagem", "{\"para\":\"Ana\",\"texto\":\"Oi\"}"));
                orb.WriteAsync("avisa a Ana que eu mandei um oi").GetAwaiter().GetResult();
            }
            finally { (WhatsApp.Search, WhatsApp.Installed) = (search, installed); }
            Check("pedir para abrir o WhatsApp e mandar só manda", sent.SequenceEqual(new[] { "Ana" }) && done.Count == 0 && orb.Turns[^1].Sent, string.Join(",", done));
            web.Says("Lisboa."); orb.WriteAsync("e a de Portugal").GetAwaiter().GetResult();
            Check("a IA recebe o que já foi dito a ela, mas não o que o WhatsApp devolveu", web.Asked[^1].Body.Contains("Paris.") && web.Asked[^1].Body.Contains("Feito.") && !web.Asked[^1].Body.Contains("Secreto"));
            orb.NewChat(); web.Says("Oi."); orb.WriteAsync("me fala uma coisa").GetAwaiter().GetResult();
            Check("conversa nova não leva nada da anterior", !web.Asked[^1].Body.Contains("Paris."));
            done.Clear();

            web.Asked.Clear(); s.OrbAi = "gemini"; ai.SetKey("g");
            web.Calls(("pesquisar", "{\"pergunta\":\"dólar hoje\"}"));
            Speak();
            Check("IA que ouve o áudio recebe a fala direto; sem pesquisa própria, abre o navegador", web.Asked.Count == 1 && web.Asked[0].Body.Contains("input_audio") && done is [{ Verb: OrbVerb.Browse, Arg: "dólar hoje" }]);
            done.Clear();
            orb.Execute = c => { orb.Talk(); return Task.FromResult(("tarde demais", "")); };
            web.Calls(("bebi_agua", "{}")); Speak();
            Check("desistir no meio descarta a resposta", !orb.Awake && !orb.Thinking && orb.Reply.Title != "tarde demais");
            s.OrbAi = "groq"; ai.SetKey(""); s.OrbAi = "gemini"; ai.SetKey(""); s.OrbAi = "custom"; ai.SetKey("");
            Check("remover todas as chaves apaga o arquivo", !File.Exists(file));
            orb.ShutdownAsync().GetAwaiter().GetResult();
        }
        finally
        {
            Settings.DataDir = previous;
            (s.OrbAi, s.OrbAiUrl, s.OrbAiModel, s.OrbAiVoice) = before;
            Directory.Delete(dir, true);
        }
    }

    static void WindowsNotificationDeduplication()
    {
        Console.WriteLine("notificações do Windows: deduplicação");
        var seen = new HashSet<uint>();
        int published = 0;
        bool threw = false;
        try
        {
            WindowsNotificationService.PublishOnce(seen, 17, () =>
            {
                published++;
                throw new InvalidOperationException("falha do assinante");
            });
        }
        catch (InvalidOperationException) { threw = true; }

        Check("ID é marcado mesmo se a publicação lança", threw && published == 1 && seen.Contains(17));
        WindowsNotificationService.PublishOnce(seen, 17, () => published++);
        Check("ID que falhou após publicar não é repetido", published == 1);
        WindowsNotificationService.PublishOnce(seen, 18, () => published++);
        Check("outro ID ainda pode ser publicado", published == 2 && seen.Contains(18));
    }

    static void WindowsNotificationsWithoutPackage()
    {
        Console.WriteLine("notificações do Windows: leitura e estado");
        if (Application.Current == null) _ = new Application();
        var settings = Settings.Current;
        bool ephemeral = Settings.Ephemeral, preview = settings.NotificationPreview, ask = settings.ReplyWhatsApp;
        bool listen = settings.ListenWindowsNotifications;
        bool hadModule = settings.Modules.TryGetValue("inbox", out bool module);
        Settings.Ephemeral = true;
        WindowsNotificationService? service = null;
        try
        {
            settings.Modules["inbox"] = settings.ListenWindowsNotifications = settings.NotificationPreview = settings.ReplyWhatsApp = true;
            bool allowed = true;
            string muted = "";
            int opened = 0;
            Exception? broken = null;
            var shown = new List<WindowsNotice>();
            var photos = new List<uint>();
            var icons = new List<string>();
            var face = Demo.Portrait();
            WindowsNotice Notice(uint id, string app, string name, params string[] texts) => new(id, () => { opened++; return (app, name, texts); });
            service = new WindowsNotificationService
            {
                Source = new()
                {
                    Allow = _ => Task.FromResult(allowed),
                    Read = _ => broken != null ? Task.FromException<IReadOnlyList<WindowsNotice>>(broken) : Task.FromResult<IReadOnlyList<WindowsNotice>>(shown.ToList()),
                    Muted = () => muted,
                    Icon = (app, _) => { icons.Add(app); return Task.FromResult<ImageSource?>(face); },
                    Photo = id => { photos.Add(id); return Task.FromResult<ImageSource?>(face); }
                }
            };
            void Poll() => service.PollAsync().GetAwaiter().GetResult();
            var statuses = new List<string>();
            service.StatusChanged += () => statuses.Add(service.Status);
            shown.Add(Notice(1, WhatsApp.AppId, "WhatsApp", "Antiga", "Já estava lá"));
            int inbox = Hub.Inbox.Count;
            service.Start();
            var watch = Health.Get("inbox");
            Check("com permissão, a leitura funciona sem MSIX", service.Active && statuses.SequenceEqual(new[] { "Verificando acesso", "Ativo" }), string.Join(" | ", statuses));
            Check("o que já estava no Windows não é repetido nem aberto", Hub.Inbox.Count == inbox && opened == 0);

            shown.Add(Notice(2, WhatsApp.AppId, "WhatsApp", "Marina Costa", "Oi!", "Tudo bem?"));
            shown.Add(Notice(3, "Outro.App", "Outro", "Título", "Texto"));
            Poll(); Poll();
            var mine = Hub.Inbox.Take(2).ToList();
            Check("cada aviso novo chega uma vez", Hub.Inbox.Count == inbox + 2 && opened == 2);
            Check("só a mensagem do WhatsApp dá para responder", mine[1] is { Source: "WhatsApp", Title: "Marina Costa", Text: "Oi! Tudo bem?", Reply: "Marina Costa" } && mine[0] is { Source: "Outro", Reply: "" });
            Check("a foto vem só na mensagem do WhatsApp", photos.SequenceEqual(new uint[] { 2 }) && mine[1].Photo?.Result == face && mine[0].Photo == null);
            Check("cada aviso leva o ícone do aplicativo dele", icons.SequenceEqual(new[] { WhatsApp.AppId, "Outro.App" }) && mine.All(m => m.Icon?.Result == face));
            settings.NotificationPreview = false;
            shown.Add(Notice(4, WhatsApp.AppId, "WhatsApp", "Marina Costa", "Segredo"));
            Poll();
            Check("com o conteúdo oculto, ainda dá para responder sem mostrar quem é nem o texto", Hub.Inbox[0] is { Title: "WhatsApp", Text: "Nova notificação", Reply: "Marina Costa" });
            Check("e a foto, que diria quem é, nem é procurada", Hub.Inbox[0].Photo == null && photos.Count == 1);
            settings.NotificationPreview = true;
            settings.ReplyWhatsApp = false;
            shown.Add(Notice(5, WhatsApp.AppId, "WhatsApp", "Marina Costa", "Oi"));
            Poll();
            Check("com a opção desligada, a mensagem é um aviso comum", Hub.Inbox[0] is { Title: "Marina Costa", Reply: "" });

            settings.Modules["inbox"] = false;
            Settings.Apply(SettingsChange.Modules);
            Check("desligar a seção interrompe a leitura", !service.Active && service.Status == "Desativado" && watch is { Enabled: false });
            settings.Modules["inbox"] = true;
            muted = "Os avisos deste Windows estão desligados.";
            Settings.Apply(SettingsChange.Modules);
            Check("com os avisos do Windows desligados, o estado diz isso", service is { Active: true, Muted: true } && service.Status == muted && watch is { Enabled: true, Broken: false });
            int reads = opened;
            shown.Add(Notice(6, "Outro.App", "Outro", "A", "B"));
            Poll();
            Check("e a ilha não fica perguntando à toa", opened == reads);
            muted = "";
            for (int i = 0; i < 20; i++) Poll();
            Check("quando eles voltam, a leitura volta sozinha", service is { Muted: false, Status: "Ativo" } && opened == reads + 1);

            settings.ListenWindowsNotifications = false;
            Settings.Apply(SettingsChange.Behavior);
            Check("desligar a opção interrompe a leitura", !service.Active && service.Status == "Desativado");
            allowed = false;
            settings.ListenWindowsNotifications = true;
            Settings.Apply(SettingsChange.Behavior);
            Check("sem permissão, o estado diz onde liberar", !service.Active && service.Status.Contains("Privacidade") && watch is { Enabled: true, Broken: false }, service.Status);
            service.Stop();
            allowed = true;
            broken = new System.Runtime.InteropServices.COMException("sem pacote", unchecked((int)0x80073D54));
            service.Start();
            Check("se este Windows exigir pacote, não é tratado como defeito", !service.Active && service.Status.Contains("Store") && watch is { Broken: false }, service.Status);

            statuses.Clear();
            service.Stop(); service.Stop();
            settings.ListenWindowsNotifications = false; Settings.Apply(SettingsChange.Behavior);
            settings.ListenWindowsNotifications = true; Settings.Apply(SettingsChange.Behavior);
            Check("parado, não volta sozinho nem avisa de novo", statuses.SequenceEqual(new[] { "Desativado" }) && !service.Active);
        }
        finally
        {
            service?.Stop();
            if (hadModule) settings.Modules["inbox"] = module;
            else settings.Modules.Remove("inbox");
            (settings.ListenWindowsNotifications, settings.NotificationPreview, settings.ReplyWhatsApp) = (listen, preview, ask);
            Settings.Ephemeral = ephemeral;
        }
    }

    static void AppLogoTests()
    {
        Console.WriteLine("Avisos: ícone do aplicativo");
        static byte[] Png(int size, Color ink, byte alpha = 255)
        {
            var px = new byte[size * size * 4];
            for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (ink.B, ink.G, ink.R, alpha);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4)));
            using var stream = new MemoryStream();
            png.Save(stream);
            return stream.ToArray();
        }
        var green = Color.FromRgb(0x76, 0xB9, 0x00);
        var logo = AppLogo.Decode(Png(200, green));
        Check("ícone grande é reduzido", logo is BitmapSource { PixelWidth: 64, PixelHeight: 64, IsFrozen: true });
        Check("a luz do balão usa a cor do ícone", AppLogo.Tone(logo) is { } tone && Math.Abs(tone.R - green.R) < 4 && Math.Abs(tone.G - green.G) < 4 && tone.B < 4, AppLogo.Tone(logo)?.ToString());
        Check("ladrilho cheio ganha cantos redondos; ícone recortado não muda", AppLogo.Square(logo!) && AppLogo.Picture(logo!, 26).Clip != null
            && !AppLogo.Square(AppLogo.Decode(Png(32, Colors.Transparent, 0))!));
        Check("ícone branco, cinza ou preto não dá cor", new[] { Colors.White, Colors.Gray, Colors.Black }.All(c => AppLogo.Tone(AppLogo.Decode(Png(32, c))) == null) && AppLogo.Tone(null) == null);
        string dir = Path.Combine(Path.GetTempPath(), "tz-logo-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "logo.scale-100.png");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(file, Png(32, green));
            Check("acha o arquivo que o aplicativo registrou, com o tamanho no nome", AppLogo.Files(Path.Combine(dir, "logo.png"), "x").SequenceEqual(new[] { file })
                && AppLogo.Files(new Uri(file).AbsoluteUri, "x").SequenceEqual(new[] { file }));
            Check("caminho de rede, da web ou estragado não é aberto", new[] { @"\\servidor\pasta\logo.png", "file://servidor/logo.png", "https://exemplo.com/logo.png", "ms-resource://x/logo.png", "C:", "", null }.All(p => !AppLogo.Files(p, "x").Any()));
        }
        finally { Directory.Delete(dir, true); }
        int asked = 0;
        Check("sem outro caminho, usa o logotipo do pacote", AppLogo.Find("Exemplo.Nenhum." + Guid.NewGuid(), () => { asked++; return Png(32, green); }) != null && asked == 1);
        Check("sem ícone nenhum, ou com erro, não quebra", AppLogo.Find("Exemplo.Nenhum." + Guid.NewGuid()) == null
            && AppLogo.Find("Exemplo.Nenhum." + Guid.NewGuid(), () => throw new IOException("teste")) == null && AppLogo.For("").Result == null);

        // A rolagem da ilha.
        Check("um clique da roda nunca pula o que estava à vista", new[] { 90d, 190, 300, 700 }.All(v => SmoothScroll.PageStep(v) <= v * .45 && SmoothScroll.PageStep(v) >= 37));
        Check("girar rápido soma, com teto, e as pontas seguram", SmoothScroll.NextPage(0, 0, -120, 190, 900) is var one && Math.Abs(one - SmoothScroll.PageStep(190)) < .01
            && Math.Abs(SmoothScroll.NextPage(one, 5, -120, 190, 900) - 2 * one) < .01 && SmoothScroll.NextPage(380, 0, -120, 190, 900) == 380
            && SmoothScroll.NextPage(0, 0, 120, 190, 900) == 0 && SmoothScroll.NextPage(890, 890, -120, 190, 900) == 900);
        static (double Pos, double Most, double First) Roll(int hz)
        {
            double pos = 0, speed = 0, most = 0, first = 0;
            for (int i = 0; i < hz * .5; i++) { (pos, speed) = SmoothScroll.Ease(pos, speed, 80, 1.0 / hz); most = Math.Max(most, pos); if (i == 0) first = pos; }
            return (pos, most, first);
        }
        var slow = Roll(60); var fast = Roll(240);
        Check("a página sai macia, não passa do ponto e chega em meio segundo", slow.First < 8 && slow.Most <= 80 && slow.Pos > 79 && Math.Abs(slow.Pos - fast.Pos) < .01, $"{slow} {fast}");
        Check("a faixa da borda não cobre uma linha de texto", SoftScroll.Band(900, 700) <= 18 && SoftScroll.Band(900, 190) <= 18);
    }

    static void ToastPhotoTests()
    {
        Console.WriteLine("WhatsApp: foto de quem escreveu");
        static string Toast(string image) => "<toast><visual><binding template=\"ToastGeneric\"><text>Marina</text>" + image + "</binding></visual></toast>";
        static string Logo(string src) => Toast($"<image src=\"{src}\" placement=\"appLogoOverride\" hint-crop=\"circle\"/>");
        const string good = "https://media-gru2-2.cdn.whatsapp.net/v/foto.jpg?a=1&amp;b=2";
        Check("o endereço da foto sai do aviso", ToastPhoto.Address(Logo(good) + "\0")?.AbsoluteUri == good.Replace("&amp;", "&"));
        Check("só vale o retrato, não uma imagem mandada na conversa", ToastPhoto.Address(Toast($"<image placement=\"hero\" src=\"{good}\"/>")) == null);
        Check("só vale por https e do próprio WhatsApp", new[] { "http://a.whatsapp.net/f.jpg", "https://whatsapp.net.exemplo.com/f.jpg", "https://falsowhatsapp.net/f.jpg",
            "https://a.whatsapp.net:8443/f.jpg", "https://a@b.whatsapp.net/f.jpg", "file:///C:/f.png", "//servidor/f.png", "" }.All(a => ToastPhoto.Address(Logo(a)) == null));
        Check("aviso vazio ou estragado fica sem foto", new[] { null, "", "<toast", "texto" }.All(x => ToastPhoto.Address(x) == null));

        string dir = Path.Combine(Path.GetTempPath(), "tz-toast-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "avisos é.db");
        Directory.CreateDirectory(dir);
        try
        {
            Check("sem o banco do Windows, sem foto", ToastPhoto.Payload(file, 7) == null && !File.Exists(file));
            static byte[] Z(string s) => System.Text.Encoding.UTF8.GetBytes(s + "\0");
            sqlite3_open(Z(file), out var db);
            int made = sqlite3_exec(db, Z("create table NotificationHandler(RecordId integer primary key, PrimaryId text); create table Notification(Id integer, HandlerId integer, Type text, Payload blob);"
                + "insert into NotificationHandler values(1,'5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App'),(2,'Outro.App');"
                + "insert into Notification values(7,1,'toast',cast('<a>é</a>' as blob)),(8,2,'toast',cast('<b/>' as blob)),(9,1,'tile',cast('<c/>' as blob)),(10,1,'toast',null);"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Check("acha o aviso pelo número", made == 0 && ToastPhoto.Payload(file, 7) == "<a>é</a>");
            Check("não abre aviso de outro aplicativo, nem o que não é mensagem", ToastPhoto.Payload(file, 8) == null && ToastPhoto.Payload(file, 9) == null && ToastPhoto.Payload(file, 10) == null && ToastPhoto.Payload(file, 99) == null);
            sqlite3_exec(db, Z("alter table Notification rename column Payload to Outro"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Check("se o Windows mudar o formato, fica sem foto", ToastPhoto.Payload(file, 7) == null);
            sqlite3_close(db);
        }
        finally { Directory.Delete(dir, true); }

        // O balão.
        if (Application.Current == null) _ = new Application();
        static void Pump() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        static InboxItem From(string who, Task<ImageSource?>? photo) => new() { Source = "WhatsApp", Title = who, Reply = who, Text = "Oi", Photo = photo };
        var before = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try
        {
            var card = new ChatCard();
            var face = Demo.Portrait();
            card.Say(From("Marina", null));
            Check("sem foto, as iniciais", !card.HasPhoto);
            card.Say(From("Marina", Task.FromResult<ImageSource?>(face)));
            Check("com foto, ela entra no lugar", card.HasPhoto);
            var late = new TaskCompletionSource<ImageSource?>();
            card.Say(From("Marina", late.Task));
            Check("outra mensagem da mesma pessoa mantém a foto", card.HasPhoto);
            card.Say(From("Bruno", new TaskCompletionSource<ImageSource?>().Task));
            Check("outra pessoa não herda a foto", !card.HasPhoto);
            late.SetResult(face); Pump();
            Check("foto atrasada de um aviso anterior não entra", !card.HasPhoto);
            var slow = new TaskCompletionSource<ImageSource?>();
            card.Say(From("Ana", slow.Task));
            slow.SetResult(face); Pump();
            Check("foto que chega depois entra no balão aberto", card.HasPhoto);
            card.Say(From("Caio", Task.FromResult<ImageSource?>(null)));
            Check("quem não tem foto fica com as iniciais", !card.HasPhoto);
        }
        finally { System.Threading.SynchronizationContext.SetSynchronizationContext(before); }
    }

    [DllImport("winsqlite3.dll")] static extern int sqlite3_open(byte[] path, out IntPtr db);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr each, IntPtr state, IntPtr error);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);

    static void ReplyTests()
    {
        Console.WriteLine("WhatsApp: responder pela ilha");
        if (Application.Current == null) _ = new Application();
        string Who(string title) => WhatsApp.Chat(WhatsApp.AppId, title);
        Check("o título do aviso diz com quem é a conversa", Who("Marina Costa") == "Marina Costa" && Who("Marina (2 mensagens)") == "Marina" && Who("Marina (3 new messages)") == "Marina"
            && Who("Ana @ Família") == "Família" && Who("João (trabalho)") == "João (trabalho)" && Who("+55 11 91234-5678") == "+55 11 91234-5678");
        Check("aviso do próprio aplicativo ou de outro não vira resposta", Who("WhatsApp") == "" && Who("") == "" && WhatsApp.Chat("Outro.App", "Marina") == "");
        Check("iniciais de quem escreveu", ChatCard.Initials("Marina Costa") == "MC" && ChatCard.Initials("maria da silva") == "MS" && ChatCard.Initials("Zé") == "Z" && ChatCard.Initials("+55 11 91234-5678") == "");

        static void Pump() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        // O chiclete: estica, rompe uma vez, passa do ponto e assenta.
        bool broke = false, back = false, wild = false;
        double far = 0;
        for (double s = 0; s <= 1; s += 1 / 240d)
        {
            var (gap, age) = Goo.Split(s, 0, ChatCard.Gap);
            back |= broke && age < 0; broke |= age >= 0; far = Math.Max(far, gap); wild |= !double.IsFinite(gap) || gap > Goo.Snap + .01;
        }
        Check("os botões esticam, rompem uma vez só e assentam na distância certa", broke && !back && !wild && far > ChatCard.Gap + 4 && Goo.Split(1, 0, ChatCard.Gap).Gap == ChatCard.Gap && Goo.Split(0, 0, 8) == (0, -1));
        static StreamGeometry Drawn(Action<StreamGeometryContext> draw) { var g = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var c = g.Open()) draw(c); return g; }
        var neck = Drawn(c => { Goo.Body(c, new Rect(0, 0, 80, 36), 18); Goo.Body(c, new Rect(88, 0, 80, 36), 18); Goo.Neck(c, 80, 88, 18, 18); });
        Check("o pescoço liga os dois e afina no meio", neck.FillContains(new Point(84, 18)) && !neck.FillContains(new Point(84, 3)) && neck.Bounds.Height <= 36.01);
        foreach (int side in new[] { 1, -1 })
        {
            double edge = side > 0 ? 80 : 0;
            var tip = Drawn(c => { Goo.Body(c, new Rect(0, 0, 80, 36), 18); Goo.Tip(c, edge, 18, 18, side, .02); });
            Check(side > 0 ? "a ponta direita recolhe sem furar o botão" : "a ponta esquerda recolhe sem furar o botão",
                tip.FillContains(new Point(edge + side * 3, 18)) && Enumerable.Range(1, 17).All(i => tip.FillContains(new Point(edge - side * i, 18))));
        }

        var card = new BannerCard { Width = 420 };
        var chat = card.Chat;
        void Lay() { for (int i = 0; i < 3; i++) { card.Measure(new Size(420, 400)); card.Arrange(new Rect(0, 0, 420, card.Tall)); Pump(); } }
        Button Named(string name) => chat.Children.OfType<Button>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
        void Press(string name) => Named(name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var said = new List<string>();
        chat.Yes += () => said.Add("sim"); chat.No += () => said.Add("não"); chat.Submit += () => said.Add("enviar"); chat.Picked += p => said.Add(p);
        card.Fill(new InboxItem { Source = "Água", Title = "Hora de beber água", Text = "3 de 8" });
        Check("um aviso comum não vira conversa", chat.Visibility == Visibility.Collapsed && card.Tall == BannerCard.High);
        card.Fill(Demo.Message); Lay();
        double asking = card.Tall;
        Check("a mensagem vira conversa e o balão cresce", chat is { Visibility: Visibility.Visible, Stage: ReplyStage.Ask } && asking > BannerCard.High + ChatCard.Row
            && card.Children.OfType<StackPanel>().All(p => p.Visibility == Visibility.Collapsed));
        Press("Não"); Press("Sim, responder");
        Check("os dois botões respondem", said.SequenceEqual(new[] { "não", "sim" }));
        said.Clear();
        chat.Show(ReplyStage.Write, "", false); Lay();
        var go = Named("Enviar");
        Check("o Sim deu lugar ao botão redondo de enviar", Math.Abs(go.ActualWidth - ChatCard.Row) < .5 && chat.Box.IsHitTestVisible && !chat.HasText && Named("Não").Visibility == Visibility.Collapsed);
        chat.Box.Text = "Oi"; Lay();
        double narrow = chat.Box.ActualWidth;
        chat.Box.Text = "Oi, tudo bem com você hoje?"; Lay();
        Check("o seu balão abraça o texto", chat.Box.ActualWidth > narrow + 60 && Math.Abs(card.Tall - asking) < .5, $"{narrow} {chat.Box.ActualWidth} {asking} {card.Tall} {chat.Box.DesiredSize}");
        chat.Box.Text = string.Join(" ", Enumerable.Repeat("uma mensagem comprida", 6)); Lay();
        double writing = card.Tall;
        chat.Box.Text = string.Join(" ", Enumerable.Repeat("uma mensagem comprida", 50)); Lay();
        var box = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(chat.Box);
        var send = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(go);
        Check("e cresce até um limite, sem sair do cartão nem encostar no enviar", writing > asking && card.Tall - asking <= ChatCard.MostField - ChatCard.Row + .5
            && box.Left >= 8 && box.Right <= send.Left - 4, $"{asking} {writing} {card.Tall} {box}");
        Press("Enviar");
        chat.Show(ReplyStage.Sending, "", false); Lay();
        Named("Enviar").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("enviando, um segundo clique não envia de novo", said.SequenceEqual(new[] { "enviar" }) && chat.Box.IsReadOnly);
        chat.Show(ReplyStage.Failed, "Não consegui enviar.", false); Lay();
        Press("Tentar de novo");
        Check("depois da falha dá para tentar de novo com o mesmo texto", said.Count == 2 && chat.HasText);
        chat.Show(ReplyStage.Failed, "Pode não ter ido.", false, app: true); Lay();
        Check("na dúvida não oferece reenviar, só abrir o WhatsApp", Named("Tentar de novo").Visibility == Visibility.Collapsed && Named("Abrir o WhatsApp").Visibility == Visibility.Visible);
        chat.Show(ReplyStage.Choose, "Qual Marina?", false, new[] { "Marina A", "Marina B" }); Lay();
        chat.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("com nomes repetidos, a escolha volta com o nome inteiro", said[^1] == "Marina B");
        card.Fill(Demo.Message); Lay();
        Check("a próxima mensagem começa do zero", chat.Stage == ReplyStage.Ask && !chat.HasText && Math.Abs(card.Tall - asking) < .5);
        chat.Box.Text = "Oi";
        foreach (var (from, to) in new[] { (ReplyStage.Ask, ReplyStage.Write), (ReplyStage.Write, ReplyStage.Sending), (ReplyStage.Sending, ReplyStage.Sent), (ReplyStage.Sending, ReplyStage.Failed) })
        {
            // Cada mudança termina exatamente no desenho parado do ponto novo: nada salta no último quadro.
            chat.Show(from, "", false); chat.Show(to, "x", false); Lay();
            string still = Spot();
            bool fine = true;
            for (double s = 0; s < 1; s += 1 / 60d) { chat.Seek(s, from); fine &= double.IsFinite(chat.Shape0.Left + chat.Shape0.Width + chat.Shape1.Left + chat.Shape1.Width) && chat.Shape0.Right <= 420 && chat.Shape1.Right <= 412; }
            chat.Seek(.93, from);
            Check($"{from} para {to}: movimento finito, dentro do cartão e terminando no lugar", fine && Spot() == still, Spot() + " / " + still);
        }
        string Spot() => FormattableString.Invariant($"{chat.Shape0.Left:0} {chat.Shape0.Right:0} {chat.Shape0.Top:0} {chat.Shape1.Left:0} {chat.Shape1.Right:0}");
        chat.Show(ReplyStage.Sending, "", true);
        for (int i = 0; i < 100; i++) chat.Step(.05);
        Check("enviando, a luz segue até a resposta", chat.Step(.05));
        chat.Show(ReplyStage.Sent, "Enviada", true);
        bool more = true;
        for (int i = 0; i < 40 && more; i++) more = chat.Step(.05);
        Check("e parado não pede quadros", !more);
        chat.Halt();
        card.Fill(new InboxItem { Source = "Água", Title = "Hora de beber água", Text = "3 de 8" }); Lay();
        Check("depois da conversa, o aviso comum volta inteiro", chat.Visibility == Visibility.Collapsed && card.Tall == BannerCard.High && card.Children.OfType<StackPanel>().First().Visibility == Visibility.Visible);

        // O Orb bisbilhotando.
        Check("ele reage ao que acabou de ser escrito", OrbActs.Reading("Morri kk", "Morri kkk") == OrbAct.Giggle && OrbActs.Reading("ha", "haha") == OrbAct.Giggle && OrbActs.Reading("te am", "te amo") == OrbAct.Proud
            && OrbActs.Reading("E aí, or", "E aí, Orb") == OrbAct.Hop && OrbActs.Reading("Vamos", "Vamos?") == OrbAct.Curious && OrbActs.Reading("Oi", "Oi!") == OrbAct.Perk);
        Check("e só uma vez: continuar a mesma risada, escrever à toa ou apagar não repete", OrbActs.Reading("kkk", "kkkk") == OrbAct.None && OrbActs.Reading("", "O") == OrbAct.None && OrbActs.Reading("Oi!", "Oi!!") == OrbAct.None
            && OrbActs.Reading("kkk", "kk") == OrbAct.None && OrbActs.Reading("", "") == OrbAct.None && OrbActs.Reading("absorb", "absorbe") == OrbAct.None);
        var spy = chat.Spy;
        var set = Settings.Current;
        var (snoops, intensity) = (set.OrbSnoops, set.MotionIntensity);
        try
        {
            (set.OrbSnoops, set.MotionIntensity) = (true, MotionIntensity.Natural);
            card.Fill(Demo.Message); Lay();
            Check("na pergunta ele não aparece", !spy.Here);
            chat.Show(ReplyStage.Write, "", false); Lay();
            Check("sem animação, já está no lugar, ao lado do balão e parado", spy.Here && !spy.Awake && Math.Abs(chat.Shape0.Left - OrbSpy.Gap - OrbSpy.Ball - spy.At.X) < .5 && spy.At.X - OrbSpy.Ball >= ChatCard.Side - .5);
            card.Fill(Demo.Message); Lay();
            chat.Show(ReplyStage.Write, "", true);
            if (set.Animate && !SystemMotion.Snap)
            {
                Check("ao tocar em Sim ele acorda", spy.Awake);
                void Run(double seconds) { for (double s = 0; s < seconds; s += 1 / 60d) { chat.Step(1 / 60d); spy.Step(1 / 60d); } }
                Run(3); Lay(); Run(.5);
                bool clear = true, inside = true;
                foreach (string text in new[] { "O", "Oi", "Oi, tudo bem com você?", string.Join(" ", Enumerable.Repeat("uma mensagem comprida", 40)), "", "Oi" })
                {
                    chat.Box.Text = text;
                    Lay();
                    for (int i = 0; i < 90; i++) { spy.Step(1 / 60d); clear &= spy.At.X + OrbSpy.Ball <= chat.Shape0.Left + .01; inside &= spy.At.X - OrbSpy.Ball >= 4 && double.IsFinite(spy.At.X + spy.At.Y); }
                }
                Check("o balão empurra e ele corre atrás, sem encostar no texto nem sair do cartão", clear && inside);
                Check("e para ao lado do balão", Math.Abs(chat.Shape0.Left - OrbSpy.Gap - OrbSpy.Ball - spy.At.X) < 1, $"{chat.Shape0.Left} {spy.At.X}");
                chat.Box.Text = "Oi kkk"; Lay();
                Check("ri junto", spy.Doing == OrbAct.Giggle);
                bool read = false, hid = false, awake = true;
                for (int i = 0; i < 20 * 60 && awake; i++) { awake = spy.Step(1 / 60d); read |= spy.Doing == OrbAct.Read; hid |= read && spy.Doing == OrbAct.Innocent; }
                Check("parou de escrever: ele lê, disfarça e dorme sem pedir quadros", read && hid && !awake && !spy.Awake);
                chat.Box.Text = "Oi kkk a"; Lay();
                Check("escrever de novo acorda", spy.Awake);
                set.MotionIntensity = MotionIntensity.Discreet;
                chat.Box.Text = "Oi kkk a?"; Lay();
                Check("no movimento discreto só acompanha, sem gestos", spy.Doing != OrbAct.Curious);
            }
            chat.Halt();
            Check("guardar o cartão para o Orb", !spy.Awake);
            set.OrbSnoops = false;
            chat.Show(ReplyStage.Write, "", true); Lay();
            Check("desligado, ele não aparece nem pede quadros", !spy.Here && !spy.Awake);
            chat.Halt();
        }
        finally { (set.OrbSnoops, set.MotionIntensity) = (snoops, intensity); }
        double before = OrbSpy.Emerge(0), half = OrbSpy.Emerge(.6);
        Check("sai de trás do balão: escondido, meio rosto, inteiro", before >= OrbSpy.Ball && half is < 0 and > -OrbSpy.Ball && Math.Abs(OrbSpy.Emerge(OrbSpy.Out) + OrbSpy.Gap + OrbSpy.Ball) < .01);

        // Quem não está na agenda aparece pelo número: não achando pelo nome, a conversa abre com o texto pronto.
        var (search, installed, launch) = (WhatsApp.Search, WhatsApp.Installed, WhatsApp.Launch);
        var opened = new List<string>();
        try
        {
            WhatsApp.Installed = () => true;
            WhatsApp.Launch = opened.Add;
            WhatsApp.Search = (_, _, _, _, _) => Task.FromResult(new WhatsAppFound(WhatsAppPick.None, Array.Empty<string>()));
            var (found, _, _) = WhatsApp.SendAsync("+55 11 91234-5678", "Oi", null, default).GetAwaiter().GetResult();
            Check("número fora da agenda abre a conversa com o texto pronto", found.Pick == WhatsAppPick.Opened && opened is [var link] && link.Contains("phone=5511912345678"), string.Join(" ", opened));
            opened.Clear();
            (found, _, _) = WhatsApp.SendAsync("Alguém Desconhecido", "Oi", null, default).GetAwaiter().GetResult();
            Check("nome que não existe não abre nada", found.Pick == WhatsAppPick.None && opened.Count == 0);
        }
        finally { (WhatsApp.Search, WhatsApp.Installed, WhatsApp.Launch) = (search, installed, launch); }
    }

    static void MediaPillTests()
    {
        Console.WriteLine("mídia: pílula e supressão");
        Check("música e timer ficam na pílula com compromisso chegando",
            IslandWindow.PickLive(true, true, true) == IslandWindow.Live.Both
            && IslandWindow.PickLive(true, true, false) == IslandWindow.Live.Media
            && IslandWindow.PickLive(true, false, true) == IslandWindow.Live.Timer);
        Check("compromisso usa a pílula quando ela está livre",
            IslandWindow.PickLive(true, false, false) == IslandWindow.Live.Agenda
            && IslandWindow.PickLive(false, false, false) == IslandWindow.Live.None);
        Check("timeline sem sessão retorna posição e duração zero", MediaService.ReadTimeline(null, true) == (0.0, 0.0, false));
        var now = DateTime.Now;
        var timeout = TimeSpan.FromSeconds(30);
        Check("reprodução sem novos eventos não caracteriza falha de mídia", !MediaService.NeedsRestart(true, false, null, now.AddHours(3), timeout));
        Check("refresh dentro do prazo não caracteriza falha de mídia", !MediaService.NeedsRestart(true, false, now, now.AddSeconds(29), timeout));
        Check("refresh pendente além do prazo caracteriza falha de mídia", MediaService.NeedsRestart(true, false, now, now.AddSeconds(31), timeout));
        Check("player ainda sem faixa não é falha de mídia; os outros erros são", MediaService.NotReady(new System.Runtime.InteropServices.COMException("", unchecked((int)0x80070015)))
            && !MediaService.NotReady(new System.Runtime.InteropServices.COMException("", unchecked((int)0x800706BA))) && !MediaService.NotReady(new OperationCanceledException()));
        Check("a ilha pergunta de novo cada vez mais espaçado, e para", MediaService.AskAgain(0) == TimeSpan.FromSeconds(1) && MediaService.AskAgain(4) == TimeSpan.FromSeconds(16) && MediaService.AskAgain(5) == null);
        Check("SMTC ausente ou erro real exige reinício", MediaService.NeedsRestart(false, false, null, now, timeout)
            && MediaService.NeedsRestart(true, true, null, now, timeout));
        var media = Svc.Media;
        var modules = Settings.Current.Modules;
        bool hadModule = modules.TryGetValue("media", out bool module);
        bool suppressed = MediaService.Suppressed;
        var previous = (media.HasSession, media.Playing, media.Title, media.App);
        try
        {
            MediaService.Suppressed = false;
            media.HasSession = true;
            media.Playing = true;
            media.Title = "Faixa de teste";
            media.App = "";
            modules["media"] = true;
            Check("mídia tocando aparece na pílula", media.ShowInPill);

            modules["media"] = false;
            Check("módulo desligado mantém mídia tocando na pílula", media.ShowInPill);
            Check("módulo desligado mantém serviço de mídia habilitado", Health.Get("media") is { Enabled: true });
            media.Playing = false;
            Check("mídia pausada não aparece na pílula", !media.ShowInPill);
            media.Playing = true;
            media.HasSession = false;
            Check("sem sessão, pílula não exibe mídia mesmo com estado tocando", !media.ShowInPill);

            media.HasSession = true;
            media.Title = "";
            Check("sessão sem título nem aplicativo não aparece", !media.ShowInPill);
            media.App = "Player de teste";
            Check("aplicativo sem título basta para mostrar mídia tocando", media.ShowInPill);

            MediaService.Suppressed = true; // mesma propriedade acionada por --no-media
            Check("--no-media oculta mídia tocando com módulo desligado", !media.ShowInPill);
            modules["media"] = true;
            Check("--no-media oculta mídia tocando com módulo ligado", !media.ShowInPill);
            Check("--no-media desabilita supervisão de mídia", Health.Get("media") is { Enabled: false, Broken: false });
            MediaService.Suppressed = false;
            Check("retirar supressão restaura mídia tocando", media.ShowInPill && Health.Get("media") is { Enabled: true });
        }
        finally
        {
            (media.HasSession, media.Playing, media.Title, media.App) = previous;
            MediaService.Suppressed = suppressed;
            if (hadModule) modules["media"] = module;
            else modules.Remove("media");
        }
    }

    sealed class FakePollingPage : PollingPage
    {
        public int Starts { get; private set; }
        public int Stops { get; private set; }

        protected override void StartPolling() => Starts++;
        protected override void StopPolling() => Stops++;
    }

    static void PageHeadAndButtonTests()
    {
        var action = K.TextBtn("Limpar", () => { });
        var title = new string('W', 100);
        var head = K.PageHead("bell", title, right: action);
        head.Measure(new Size(460, 240));
        head.Arrange(new Rect(0, 0, 460, head.DesiredSize.Height));
        var label = head.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<TextBlock>())
            .Single(t => t.Text == title);
        double end = label.TranslatePoint(new Point(label.ActualWidth, 0), head).X;
        double start = action.TranslatePoint(new Point(), head).X;
        Check("PageHead reserva espaço para a ação", label.ActualWidth > 0 && end <= start &&
            action.ActualWidth > 0 && Math.Abs(start + action.ActualWidth - head.ActualWidth) < 1,
            $"title={label.ActualWidth} end={end} action={start}+{action.ActualWidth} width={head.ActualWidth}");

        action.ApplyTemplate();
        var border = (Border)action.Template.FindName("bd", action);
        action.IsEnabled = false;
        Check("TextBtn desabilitado reduz opacidade", border.Opacity == 0.4);
        action.IsEnabled = true;
        Check("TextBtn reativado restaura opacidade", border.Opacity == 1);
    }

    static void FixedPreviewTests()
    {
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            string Png(int width)
            {
                var image = BitmapSource.Create(width, 4, 96, 96, PixelFormats.Bgra32, null, new byte[width * 16], width * 4);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
                string path = Path.Combine(dir, width + ".png");
                using var file = File.Create(path); png.Save(file);
                return path;
            }
            string small = Png(40), big = Png(2000);
            Check("imagem fixada pequena não é ampliada", ClipboardService.LoadPng(small)?.PixelWidth == 40);
            Check("imagem fixada grande usa prévia, e a cópia sai inteira", ClipboardService.LoadPng(big)?.PixelWidth == 1024 && ClipboardService.LoadPng(big, true)?.PixelWidth == 2000);
        }
        finally { Directory.Delete(dir, true); }
        long errors = Diagnostics.Errors;
        var audio = new AudioService();
        audio.Start();
        Check("seguir a saída de som: sem troca não mexe em nada nem registra erro", !audio.FollowOutput() && Diagnostics.Errors == errors);
        audio.Stop();
    }

    static void AmbienceTimerTests()
    {
        Check("Ambiente estável sem timer de fade dispensa tick",
            !AmbienceService.NeedsTick(null, false, 2, true));
        Check("Fade agendado mantém a contagem regressiva",
            AmbienceService.NeedsTick(new DateTime(2030, 1, 1), false, 1, true));
        Check("Fade em andamento mantém o tick mesmo sem horário agendado",
            AmbienceService.NeedsTick(null, true, 1, true));
        Check("StopAll ou último toggle mantém o tick até liberar a saída",
            AmbienceService.NeedsTick(null, false, 0, true));
        Check("Reativar uma camada sem fade cancela o tick de liberação",
            !AmbienceService.NeedsTick(null, false, 1, true));
        Check("Saída liberada sem camadas dispensa tick",
            !AmbienceService.NeedsTick(null, false, 0, false));
        Check("Som ligado sem saída (fone caiu) mantém o tick para reabrir",
            AmbienceService.NeedsTick(null, false, 1, false));
    }

    static void PollingPageTests()
    {
        var page = new FakePollingPage();
        page.Shown();
        Check("Shown inicia polling", page.Starts == 1 && page.Stops == 0);
        page.Shown();
        Check("Shown repetido preserva polling", page.Starts == 1 && page.Stops == 0);

        page.SyncPolling(false);
        Check("indisponibilidade pausa polling", page.Starts == 1 && page.Stops == 1);
        page.SyncPolling(false);
        Check("pausa repetida não chama StopPolling novamente", page.Starts == 1 && page.Stops == 1);

        page.SyncPolling(true);
        Check("página selecionada retoma polling", page.Starts == 2 && page.Stops == 1);
        page.Hidden();
        Check("Hidden para polling", page.Starts == 2 && page.Stops == 2);
        page.SyncPolling(true);
        Check("página oculta não retoma polling", page.Starts == 2 && page.Stops == 2);
    }

    static void CameraFrameBufferTests()
    {
        static Windows.Graphics.Imaging.SoftwareBitmap Frame(int width, int height, byte[] pixels)
        {
            using var writer = new Windows.Storage.Streams.DataWriter();
            writer.WriteBytes(pixels);
            return Windows.Graphics.Imaging.SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),
                Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, width, height,
                Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
        }

        var buffer = new CameraService.FrameBuffer();
        byte[] redBlue = { 0, 0, 255, 255, 255, 0, 0, 255 };
        byte[] greenYellow = { 0, 255, 0, 255, 0, 255, 255, 255 };
        using var first = Frame(2, 1, redBlue);
        using var second = Frame(2, 1, greenYellow);
        var preview = new WriteableBitmap(2, 1, 96, 96, PixelFormats.Bgra32, null);
        var pixels = buffer.Copy(first);
        Check("Câmera copia vermelho e azul em BGRA", pixels.SequenceEqual(redBlue));
        preview.WritePixels(new Int32Rect(0, 0, 2, 1), pixels, 8, 0);

        var next = buffer.Copy(second);
        Check("Câmera reutiliza o array na mesma resolução", ReferenceEquals(pixels, next));
        Check("Segundo frame substitui os pixels por verde e amarelo", next.SequenceEqual(greenYellow));
        var displayed = new byte[8];
        preview.CopyPixels(displayed, 8, 0);
        Check("WPF preserva o frame exibido após reuso do array", displayed.SequenceEqual(redBlue));
        preview.WritePixels(new Int32Rect(0, 0, 2, 1), next, 8, 0);
        preview.CopyPixels(displayed, 8, 0);
        Check("WPF exibe as cores do segundo frame", displayed.SequenceEqual(greenYellow));

        const int width = 1920, height = 1080, frameBytes = width * height * 4;
        var source = new byte[frameBytes];
        redBlue.CopyTo(source, 0);
        greenYellow.CopyTo(source, frameBytes - greenYellow.Length);
        using var fullHd = Frame(width, height, source);
        var resized = buffer.Copy(fullHd);
        Check("Câmera adapta o array à nova resolução e copia o frame inteiro",
            !ReferenceEquals(resized, next) && resized.AsSpan().SequenceEqual(source));

        for (int i = 0; i < 3; i++) buffer.Copy(fullHd);
        bool reused = true;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
            reused &= ReferenceEquals(resized, buffer.Copy(fullHd));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"  Câmera 1920x1080: {allocated:N0} bytes alocados em 10 cópias");
        Check("Câmera reutiliza o array nas 10 cópias Full HD", reused);
        Check("10 cópias Full HD alocam menos de um frame", allocated < frameBytes);
    }

    static void HomeMediaTimerTests()
    {
        if (Application.Current == null) _ = new Application();
        var media = Svc.Media;
        bool previousSession = media.HasSession;
        var page = new HomePage();
        try
        {
            media.HasSession = true;
            Check("Home inicia com o timer de mídia parado", !page.MediaTimerRunning);
            page.Shown();
            Check("Diariamente inicia o timer ao abrir com sessão", page.MediaTimerRunning);

            page.SelectTab(1);
            Check("Trabalho para o timer de mídia", !page.MediaTimerRunning);
            page.SelectTab(0);
            Check("Voltar a Diariamente retoma o timer", page.MediaTimerRunning);

            page.SyncPolling(false);
            Check("Suspender o polling para o timer de mídia", !page.MediaTimerRunning);
            page.SyncPolling(true);
            Check("Retomar o polling com sessão reinicia o timer", page.MediaTimerRunning);

            page.Hidden();
            Check("Hidden para o timer de mídia", !page.MediaTimerRunning);
            page.SyncPolling(true);
            Check("Home oculta mantém o timer parado mesmo com sessão", !page.MediaTimerRunning);
            page.Shown();
            Check("Reabrir a Home com sessão retoma o timer", page.MediaTimerRunning);

            page.SyncPolling(false);
            media.HasSession = false;
            page.SyncPolling(true);
            Check("Diariamente sem sessão mantém o timer parado", !page.MediaTimerRunning);
        }
        finally
        {
            media.HasSession = previousSession;
            page.Hidden();
        }
    }

    static void NavAndCoverTests()
    {
        Check("eventos frequentes preservam o tick rápido já agendado",
            IslandWindow.KeepTick(950, 1000, 1000, 1000)
            && IslandWindow.KeepTick(50, 1000, 1000, 1000));
        Check("tick de minuto tolera antecipação de até 20 ms",
            IslandWindow.KeepTick(520, 500, 0, 0));
        Check("tick de minuto é reagendado para antecipar 21 ms",
            !IslandWindow.KeepTick(521, 500, 0, 0));
        Check("troca de cadência reagenda mesmo com tick iminente",
            !IslandWindow.KeepTick(10, 1000, 4000, 1000)
            && !IslandWindow.KeepTick(10, 4000, 1000, 4000)
            && !IslandWindow.KeepTick(10, 30000, 4000, 0));
        Check("tick eco vencido só é mantido na mesma cadência",
            IslandWindow.KeepTick(0, 4000, 4000, 4000)
            && IslandWindow.KeepTick(-1, 4000, 4000, 4000)
            && !IslandWindow.KeepTick(-1, 1000, 4000, 1000));

        Check("NextMinuteDelay na virada da meia-noite",
            AyaHeader.NextMinuteDelay(new DateTime(2026, 1, 1, 23, 59, 45, 250)) == TimeSpan.FromMilliseconds(14_770));
        Check("NextMinuteDelay no último milissegundo",
            AyaHeader.NextMinuteDelay(new DateTime(2026, 1, 1, 12, 34, 59, 999)) == TimeSpan.FromMilliseconds(21));
        Check("NextMinuteDelay no minuto exato",
            AyaHeader.NextMinuteDelay(new DateTime(2026, 1, 1, 12, 34, 0)) == TimeSpan.FromMilliseconds(60_020));

        for (int mask = 0; mask < 8; mask++)
        {
            bool shown = (mask & 1) != 0, visible = (mask & 2) != 0, asleep = (mask & 4) != 0;
            Check($"RunPageTimers shown={shown}, visible={visible}, asleep={asleep}",
                IslandWindow.RunPageTimers(shown, visible, asleep) == (mask == 3));
        }

        double peak = IslandWindow.NavProximity(0, 0);
        double near = IslandWindow.NavProximity(0, 12);
        double far = IslandWindow.NavProximity(0, 36);
        Check("magnetismo decai com a distância", peak == .06 && peak > near && near > far && far > 0);
        Check("magnetismo simétrico", IslandWindow.NavProximity(-8, -12) == IslandWindow.NavProximity(8, 12));
        Check("magnetismo cessa fora da lente", IslandWindow.NavProximity(0, 100) == 0
            && IslandWindow.NavProximity(100, 0) == 0);

        static double Progress(double height) => IslandWindow.CoverProgress(height, 35, 306);
        Check("capa recolhida", Progress(35) == 0 && Progress(30) == 0);
        Check("capa expandida", Progress(306) == 1 && Progress(320) == 1);
        Check("trajetória da capa monotônica", Enumerable.Range(35, 271).All(h => Progress(h) <= Progress(h + 1)));
        Check("capa finita com alturas iguais", double.IsFinite(IslandWindow.CoverProgress(35, 35, 35)));
    }

    static void SnakeTests()
    {
        Console.WriteLine("cobrinha do progresso da música");
        Check("tokens da cobrinha definidos", Tz.Snake.Period > 0 && Tz.Snake.Wavelength >= 16
            && Tz.Snake.Taper > 0 && Tz.Snake.Taper < .5 && Tz.Snake.StartRamp > 0);
        if (Application.Current == null) _ = new Application();
        const int W = 200, H = 18;
        static double Amplitude(double progress) => PillSlider.WaveAmplitude(progress, W, H, 4);
        Check("onda inativa sem progresso ou com trecho curto", Amplitude(0) == 0 && Amplitude(.02) == 0);
        Check("onda inativa sem espaço vertical", PillSlider.WaveAmplitude(.5, W, 4, 4) == 0);
        Check("onda visível durante a reprodução", Amplitude(.5) > 0);
        Check("onda inativa no limite final", Amplitude(.999) == 0 && Amplitude(1) == 0);
        Check("mídia oculta não anima", !PillSlider.MediaMotionEnabled(false));
        var slider = new TzOrbity.PillSlider
        {
            Width = W, Height = H, ReadOnly = true, ShowThumb = false, Halo = false,
            TrackHeight = 4, Fill = Brushes.White, Snake = true
        };
        Check("onda limitada a 30 FPS", Math.Abs(((IFrameSink)slider).MinInterval - 1.0 / 30) < 1e-9);
        var host = new Grid { Width = W, Height = H };
        host.Children.Add(slider);
        host.Measure(new Size(W, H)); host.Arrange(new Rect(0, 0, W, H)); host.UpdateLayout();
        try
        {
            double[] Centers()
            {
                host.UpdateLayout();
                var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(host);
                var px = new byte[W * H * 4];
                bmp.CopyPixels(px, W * 4, 0);
                var centers = new double[W];
                Array.Fill(centers, double.NaN);
                for (int x = 0; x < W; x++)
                {
                    int lo = int.MaxValue, hi = -1;
                    for (int y = 0; y < H; y++)
                    {
                        int i = (y * W + x) * 4;
                        if (px[i + 3] < 128 || px[i] < 200 || px[i + 1] < 200 || px[i + 2] < 200) continue;
                        lo = Math.Min(lo, y); hi = Math.Max(hi, y);
                    }
                    if (hi >= 0) centers[x] = (lo + hi) / 2.0;
                }
                return centers;
            }
            double Spread(double[] c, int from, int to)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                for (int x = from; x <= to; x++)
                    if (!double.IsNaN(c[x])) { lo = Math.Min(lo, c[x]); hi = Math.Max(hi, c[x]); }
                return hi >= lo ? hi - lo : 0;
            }

            slider.Value = 0;
            Check("em 0% não há preenchimento", Centers().All(double.IsNaN));

            slider.Value = .4;
            var wave0 = Centers();
            Check("em 40% o preenchimento ondula", Spread(wave0, 12, 76) > 3, $"{Spread(wave0, 12, 76):0.##} px");
            slider.WavePhase = .3;
            var wave1 = Centers();
            int moved = 0;
            for (int x = 12; x <= 76; x++)
                if (!double.IsNaN(wave0[x]) && !double.IsNaN(wave1[x]) && Math.Abs(wave0[x] - wave1[x]) > .5) moved++;
            Check("mudar a fase move a onda (laço contínuo)", moved > 10, $"{moved} colunas");
            slider.WavePhase = 0;

            slider.ReadOnly = false;
            Check("barra editável não vira cobrinha", Spread(Centers(), 12, 76) <= .5);
            slider.ReadOnly = true;

            slider.Value = .95;
            double nearEnd = Spread(Centers(), 12, 185);
            slider.Value = 1;
            var flat = Centers();
            Check("em 95% a onda já está achatando", nearEnd > .5 && nearEnd < Spread(wave0, 12, 76), $"{nearEnd:0.##} px");
            Check("em 100% o preenchimento fica reto", centered(flat, .5) && Spread(flat, 4, W - 5) <= .5);
            bool centered(double[] c, double tol) => c.Where(v => !double.IsNaN(v)).All(v => Math.Abs(v - H / 2.0) <= tol)
                && c.Count(v => !double.IsNaN(v)) >= W - 6;
        }
        finally { slider.Snake = false; }
    }

    static void ShelfTests()
    {
        Console.WriteLine("ambiente unificado Prateleira/Arquivos");
        if (Application.Current == null) _ = new Application();
        var shelf = new TzOrbity.ShelfPage();
        Check("abre no painel Prateleira", shelf.Tab == 0 && shelf.PanelVisible(0) && !shelf.PanelVisible(1));
        shelf.SelectTab(1);
        Check("seletor troca para o painel Arquivos", shelf.Tab == 1 && shelf.PanelVisible(1) && !shelf.PanelVisible(0));
        // Caminhos fictícios, sem criar arquivos nem chamar os métodos que persistem a bandeja.
        var items = Svc.Files.Items;
        var original = items.ToArray();
        var dir = TempDir();
        try
        {
            items.Clear();
            items.Add(new TrayFile { Path = Path.Combine(dir, "primeiro.txt") });
            shelf.Shown();
            Check("Arquivos monta o tile ao abrir", shelf.Polling && shelf.FileTileCount == 1);

            shelf.SyncPolling(false);
            Check("Arquivos libera os tiles ao suspender fora da árvore visual",
                !shelf.Polling && shelf.FileTileCount == 0);
            items.Add(new TrayFile { Path = Path.Combine(dir, "segundo.txt") });
            Check("entrada durante a suspensão não recria tiles", shelf.FileTileCount == 0);

            shelf.SyncPolling(true);
            Check("Arquivos reconstrói os dois tiles ao retomar", shelf.Polling && shelf.FileTileCount == 2);
            shelf.Hidden();
            Check("Arquivos libera os tiles ao sair", !shelf.Polling && shelf.FileTileCount == 0);
        }
        finally
        {
            shelf.Hidden();
            items.Clear();
            foreach (var item in original) items.Add(item);
        }

        shelf.SelectTab(0);
        Check("seletor volta ao painel Prateleira", shelf.Tab == 0 && shelf.PanelVisible(0) && !shelf.PanelVisible(1));
        Check("ids antigos continuam mapeados para a mesma página", IslandWindow.NavId("clipboard") == "clipboard"
            && IslandWindow.NavId("files") == "clipboard" && IslandWindow.NavId("media") == "media");
        ClipboardPanelTests();
        DisabledShelfTests();
    }

    static void ClipboardPanelTests()
    {
        Console.WriteLine("prateleira: vazio, cartões e fixar/remover");
        if (Application.Current == null) _ = new Application();
        var clip = Svc.Clipboard;
        var original = clip.Items.ToList();
        bool oldAnim = Settings.Current.Animations;
        var panel = new TzOrbity.ClipboardPanel();
        try
        {
            Settings.Current.Animations = false;      // sem molas: os cartões nascem no estado final
            clip.Items.Clear();
            panel.Shown();
            Layout(panel);
            Check("sem itens mostra o estado vazio", Cards(panel) == 0 && Texts(panel).Contains("Prateleira vazia"),
                string.Join("|", Texts(panel)));

            clip.Items.Add(new ClipItem { Kind = ClipKind.Text, Text = "primeiro teste" });
            clip.Items.Add(new ClipItem { Kind = ClipKind.Text, Text = "segundo teste" });
            panel.Hidden(); panel.Shown();
            Layout(panel);
            var texts = Texts(panel);
            Check("dois itens viram dois cartões em RECENTES",
                Cards(panel) == 2 && texts.Contains("RECENTES") && !texts.Contains("FIXADOS") && !texts.Contains("Prateleira vazia"),
                $"cartões={Cards(panel)} textos={string.Join("|", texts)}");

            clip.TogglePin(clip.Items[0]);
            Flush();
            Layout(panel);
            texts = Texts(panel);
            Check("fixar move o cartão para FIXADOS sem mudar a contagem",
                Cards(panel) == 2 && texts.Contains("FIXADOS") && texts.Contains("RECENTES"),
                $"cartões={Cards(panel)} textos={string.Join("|", texts)}");

            clip.Remove(clip.Items[0]);
            Flush();
            Layout(panel);
            texts = Texts(panel);
            Check("remover o único fixado some com a seção FIXADOS",
                Cards(panel) == 1 && !texts.Contains("FIXADOS") && texts.Contains("RECENTES"),
                $"cartões={Cards(panel)} textos={string.Join("|", texts)}");

            clip.Remove(clip.Items[0]);
            Flush();
            Layout(panel);
            Check("remover o último item volta ao estado vazio",
                Cards(panel) == 0 && Texts(panel).Contains("Prateleira vazia"));
        }
        finally
        {
            panel.Hidden();
            clip.Items.Clear();
            foreach (var item in original) clip.Items.Add(item);
            Settings.Current.Animations = oldAnim;
        }

        static void Layout(FrameworkElement el)
        {
            el.Measure(new Size(760, 300));
            el.Arrange(new Rect(0, 0, 760, 300));
            el.UpdateLayout();
        }
        static void Flush() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { },
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        static int Cards(DependencyObject root) => Descendants(root).OfType<Border>()
            .Count(b => b.Cursor == System.Windows.Input.Cursors.Hand);
        static List<string> Texts(DependencyObject root)
        {
            // Só o que está visível de fato: um elemento Collapsed continua na árvore visual.
            var list = new List<string>();
            void Walk(DependencyObject d)
            {
                if (d is UIElement u && u.Visibility != Visibility.Visible) return;
                if (d is TextBlock tb) list.Add(tb.Text);
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
            }
            Walk(root);
            return list;
        }
        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                yield return c;
                foreach (var d in Descendants(c)) yield return d;
            }
        }
    }

    static void DisabledShelfTests()
    {
        var settings = Settings.Current;
        var modules = settings.Modules;
        bool ephemeral = Settings.Ephemeral;
        try
        {
            Settings.Ephemeral = true;
            settings.Modules = new(modules) { ["clipboard"] = false };
            var service = new FileTrayService();
            var existing = new TrayFile { Path = "anterior.txt" };
            service.Items.Add(existing);
            service.Add("manual.txt");
            service.Add("automatico.txt", true, "Downloads");
            Check("Prateleira desligada preserva itens e recusa entradas manuais e automáticas",
                service.Items.Count == 1 && service.Items[0] == existing);
            settings.Modules["clipboard"] = true;
            service.Add("manual.txt");
            Check("reativar a Prateleira permite novas entradas",
                service.Items.Count == 2 && service.Items[0].Path == "manual.txt");
        }
        finally
        {
            settings.Modules = modules;
            Settings.Ephemeral = ephemeral;
        }
    }

    static void ShelfMigrationTests()
    {
        Check("Prateleira é um módulo único", Modules.All.Count(m => m.Id == "clipboard") == 1
            && Modules.Title("clipboard") == "Prateleira" && Modules.All.All(m => m.Id != "files"));

        foreach (bool clipboard in new[] { false, true })
        foreach (bool files in new[] { false, true })
        {
            var s = new AppSettings
            {
                Modules = new() { ["clipboard"] = clipboard, ["files"] = files, ["media"] = false },
                NavOrder = new() { "home", "clipboard", "media" }
            };
            Check($"alias files segue clipboard ({clipboard}, {files})", s.IsOn("files") == clipboard);
            Modules.MigrateShelf(s);
            Check($"migração preserva captura do histórico ({clipboard}, {files})",
                s.ClipboardHistoryEnabled == clipboard);
            Check($"migração pelo dicionário ({clipboard}, {files})", !s.Modules.ContainsKey("files")
                && s.IsOn("clipboard") == (clipboard || files) && s.IsOn("files") == (clipboard || files)
                && !s.IsOn("media") && s.NavOrder.SequenceEqual(new[] { "home", "clipboard", "media" }));
        }

        foreach (bool filesFirst in new[] { false, true })
        {
            var s = new AppSettings
            {
                Modules = new() { ["clipboard"] = false },
                NavOrder = new() { "home", filesFirst ? "files" : "clipboard", "media",
                    filesFirst ? "clipboard" : "files", "media" }
            };
            Modules.MigrateShelf(s);
            Check($"files só na ordem, primeiro={filesFirst}: mantém primeira posição e estado implícito",
                s.IsOn("clipboard") && !s.Modules.ContainsKey("files")
                && s.NavOrder.SequenceEqual(new[] { "home", "clipboard", "media" }));
            s.Modules["clipboard"] = false;
            Modules.MigrateShelf(s);
            Check($"nova migração preserva desligamento, primeiro={filesFirst}", !s.IsOn("files") && !s.IsOn("clipboard"));
        }
    }

    static void RepairMediaTests()
    {
        Console.WriteLine("ajustes: reparo da mídia v5");
        foreach (int version in new[] { 0, 1, 2, 3, 4 })
        {
            var legacy = new AppSettings { SettingsVersion = version, Modules = new() { ["media"] = false, ["inbox"] = false } };
            Check($"v{version} migra e religa mídia", Settings.RepairMedia(legacy)
                && legacy.SettingsVersion == 5 && legacy.IsOn("media") && !legacy.IsOn("inbox"));
            legacy.Modules["media"] = false;
            Check($"v{version} migrada respeita desligamento posterior", !Settings.RepairMedia(legacy)
                && legacy.SettingsVersion == 5 && !legacy.IsOn("media"));
        }

        var enabled = new AppSettings { SettingsVersion = 4, Modules = new() { ["media"] = true } };
        Check("mídia legada já ligada também migra a versão", Settings.RepairMedia(enabled)
            && enabled.SettingsVersion == 5 && enabled.IsOn("media"));
        var implicitMedia = new AppSettings { SettingsVersion = 4, Modules = new() };
        Check("mídia legada sem chave migra preservando padrão ligado", Settings.RepairMedia(implicitMedia)
            && implicitMedia.SettingsVersion == 5 && implicitMedia.IsOn("media") && !implicitMedia.Modules.ContainsKey("media"));
        foreach (int version in new[] { 5, 6 })
            foreach (bool choice in new[] { false, true })
            {
                var current = new AppSettings { SettingsVersion = version, Modules = new() { ["media"] = choice } };
                Check($"v{version} preserva escolha de mídia ({choice})", !Settings.RepairMedia(current)
                    && current.SettingsVersion == version && current.Modules["media"] == choice);
            }
    }

    static void Springs()
    {
        Console.WriteLine("molas");
        bool priorReduced = SystemMotion.Reduced;
        try
        {
            SystemMotion.Reduced = false;
            var glide = new Spring(0).Glide(1);
            glide.Step(0.100);
            Check("curva aos 100 ms", Math.Abs(glide.Value - 0.68749) < 0.0001, $"{glide.Value:F6}");
            glide.Step(0.196);
            Check("pico aos 296 ms ainda em movimento", Math.Abs(glide.Value - 1.020408) < 0.0001 && !glide.Settled);
            glide.Step(0.204);
            Check("curva assenta aos 500 ms", glide.Settled && glide.Value == 1 && glide.Velocity == 0);
            glide.Glide(0);
            glide.Step(0.1);
            double interrupted = glide.Value;
            glide.Glide(1);
            Check("inversão preserva posição", glide.Value == interrupted && interrupted > 0 && interrupted < 1);
            glide.Snap(4);
            glide.Step(0.1);
            Check("Snap interrompe a curva", glide.Settled && glide.Value == 4);
            glide.Glide(8).To(0);
            glide.Step(0.1);
            var expected = Spring.Solve(4, 0, glide.Stiffness, glide.Damping, 0.1);
            Check("To recupera a mola física", Math.Abs(glide.Value - expected.value) < 1e-6);
            SystemMotion.Reduced = true;
            glide.Glide(7, delay: 0.12);
            Check("movimento reduzido ignora curva e atraso", glide.Value == 7 && glide.Settled);
        }
        finally { SystemMotion.Reduced = priorReduced; }
        var s = new Spring(0);
        s.To(100, 0, 320, 24);
        for (int i = 0; i < 600; i++) s.Step(1 / 60.0);
        Check("assenta no alvo", s.Settled && Math.Abs(s.Value - 100) < 0.001, $"valor {s.Value:0.###}");

        var o = new Spring(0);
        o.To(100, 0, 320, 8);                      // bem sub-amortecida
        double peak = 0;
        for (int i = 0; i < 900; i++) { o.Step(1 / 60.0); peak = Math.Max(peak, o.Value); }
        Check("passa do ponto e volta", peak > 105 && o.Settled, $"pico {peak:0.#}");

        var d = new Spring(0);
        d.To(1, 0.2, 320, 24);
        for (int i = 0; i < 6; i++) d.Step(1 / 60.0);
        Check("atraso segura o valor", Math.Abs(d.Value) < 0.001, $"valor {d.Value:0.###}");

        for (int i = 0; i < 8; i++) d.Step(1 / 60.0);
        Check("mola em repouso parte após o atraso", d.Value > 0 && d.Velocity > 0);

        var reverse = new Spring(0).To(100);
        reverse.Step(.05);
        double beforeTurn = reverse.Value, speed = reverse.Velocity;
        var reference = new Spring(beforeTurn) { Velocity = speed };
        reference.To(0);
        reverse.To(0, delay: .2);
        reverse.Step(.008);
        reference.Step(.008);
        Check("inversão em movimento preserva a velocidade e ignora o atraso já no próximo passo",
            speed > 0 && reverse.Value > beforeTurn &&
            Math.Abs(reverse.Value - reference.Value) < 1e-8 &&
            Math.Abs(reverse.Velocity - reference.Velocity) < 1e-8);

        var c = new Spring(50);
        c.To(100); c.Step(0.05);
        double mid = c.Value; c.Cancel();
        Check("cancelar preserva o valor visual", Math.Abs(c.Value - mid) < 0.001 && Math.Abs(c.Velocity) < 0.001);

        // Forma fechada: o passo não depende do tamanho do quadro. Um engasgo de 32 ms tem de cair no mesmo
        // ponto que dois quadros de 16 ms — com os sub-passos de Euler isso era só uma aproximação.
        var one = Spring.Solve(100, 0, 320, 24, 0.032);
        var half = Spring.Solve(100, 0, 320, 24, 0.016);
        var two = Spring.Solve(half.value, half.velocity, 320, 24, 0.016);
        Check("passo exato independe do tamanho do quadro",
            Math.Abs(one.value - two.value) < 1e-9 && Math.Abs(one.velocity - two.velocity) < 1e-9,
            $"{one.value:0.######} vs {two.value:0.######}");

        // Contra uma integração bem fina: o erro tem de ser de arredondamento, não de método.
        double ex = 100, ev = 0;
        for (int i = 0; i < 2500; i++)
        {
            double a = -320 * ex - 24 * ev;
            ev += a * 0.00002;
            ex += ev * 0.00002;
        }
        var closed = Spring.Solve(100, 0, 320, 24, 0.05);
        Check("forma fechada bate com a integração fina", Math.Abs(closed.value - ex) < 0.05, $"{closed.value:0.####} vs {ex:0.####}");

        // Amortecimento crítico: volta o mais rápido possível e nunca passa do alvo.
        double cx = 100, cv = 0, worst = 0;
        for (int i = 0; i < 200; i++) { var (nx, nv) = Spring.Solve(cx, cv, 320, 2 * Math.Sqrt(320), 0.008); cx = nx; cv = nv; worst = Math.Min(worst, cx); }
        Check("crítico não ultrapassa o alvo", worst > -1e-6 && Math.Abs(cx) < 1e-3, $"mínimo {worst:0.######}");

        // Super-amortecido: volta sem oscilar (o outro regime real da equação).
        var over = Spring.Solve(100, 0, 170, 60, 0.05);
        Check("super-amortecido volta sem oscilar", over.value > 0 && over.value < 100 && over.velocity < 0, $"{over.value:0.###}");

        // A sobra do atraso já é movimento no mesmo quadro (antes o quadro inteiro era perdido).
        var rem = new Spring(0);
        rem.To(100, 0.01, 320, 24);
        rem.Step(0.016);
        Check("sobra do atraso move no mesmo quadro", rem.Value > 0, $"{rem.Value:0.####}");
        Check("sem tempo não há passo", Spring.Solve(5, 1, 320, 24, 0) == (5, 1));
    }

    static void PageCacheTests()
    {
        Console.WriteLine("páginas soltas ao recolher");
        var cached = new[] { "home", "media", "files", "notes", "system", "focus" };
        var drop = TzOrbity.PageCache.DropOnCollapse(cached, "home", new[] { "focus" }, new[] { "home", "system" });
        Check("a página aberta fica", !drop.Contains("home"));
        Check("a página que serve cartão emprestado fica", !drop.Contains("focus"));
        Check("a página com cartões fica", !drop.Contains("system"));
        Check("solta as escondidas sem cartões", drop.Count == 3 && drop.Contains("media") && drop.Contains("files") && drop.Contains("notes"),
            string.Join(",", drop));
        var none = TzOrbity.PageCache.DropOnCollapse(new[] { "media" }, null, Array.Empty<string>(), Array.Empty<string>());
        Check("sem página aberta, solta o que sobrou", none.Count == 1 && none[0] == "media");
        Check("lista vazia não devolve nada", TzOrbity.PageCache.DropOnCollapse(Array.Empty<string>(), "home", Array.Empty<string>(), Array.Empty<string>()).Count == 0);
        var kept = TzOrbity.PageCache.DropOnCollapse(new[] { "home", "media", "mirror", "mixer" }, "home",
            Array.Empty<string>(), Array.Empty<string>(), new[] { "media" });
        Check("páginas preservadas por estado ficam (keep)",
            !kept.Contains("home") && !kept.Contains("media") && kept.Count == 2 && kept.Contains("mirror") && kept.Contains("mixer"),
            string.Join(",", kept));
    }

    static void ReduceMotion()
    {
        Console.WriteLine("reduzir movimento");
        var s = Settings.Current; bool oldAnim = s.Animations, oldRed = SystemMotion.Reduced;
        try
        {
            s.Animations = true; SystemMotion.Reduced = false;
            Check("sem redutor, as animações seguem a preferência", s.Animate);
            SystemMotion.Reduced = true;
            Check("redutor do Windows desliga as animações", !s.Animate);
            s.Animations = false; SystemMotion.Reduced = false;
            Check("preferência desligada continua desligada", !s.Animate);
            SystemMotion.Reduced = true;
            var sp = new Spring(0);
            sp.To(100, 0.2, 320, 24);
            Check("mola vai direto ao alvo", sp.Value == 100 && sp.Settled, $"valor {sp.Value:0.###}");
        }
        finally { s.Animations = oldAnim; SystemMotion.Reduced = oldRed; }
    }

    static void BatteryRingTests()
    {
        Console.WriteLine("anel da bateria");
        Check("PC sem bateria nunca mostra o anel", !AyaHeader.ShowsBattery(false, true) && !AyaHeader.ShowsBattery(false, false));
        Check("notebook mostra, e a opção desliga", AyaHeader.ShowsBattery(true, true) && !AyaHeader.ShowsBattery(true, false));
        Check("ligado por padrão", new AppSettings().ShowBattery);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RingGauge).TypeHandle);
        Check("o anel de uso não congela a cor de destaque", !K.Accent.IsFrozen);
        bool legible = true;
        foreach (var c in K.Accents.Select(a => a.Color).Append(BatteryRing.LevelColor(1)).Append(((SolidColorBrush)K.Red).Color))
            legible &= BatteryPill.Depth(c) is > .3 and <= .6;
        Check("carga: toda cor de destaque aceita o número branco sem sumir", legible);
        bool survives = true;
        try
        {
            var pill = new BatteryPill();
            foreach (var e in new[] { FrameworkElement.LoadedEvent, FrameworkElement.LoadedEvent, FrameworkElement.UnloadedEvent, FrameworkElement.UnloadedEvent })
                pill.RaiseEvent(new RoutedEventArgs(e));
        }
        catch (ArgumentException) { survives = false; }
        Check("cápsula entra e sai da tela repetidas vezes sem lançar", survives);
        Check("cor: carregando, fim da carga e normal", AyaHeader.BatteryInk(10, true) is SolidColorBrush { Color: { G: > 0xC0, R: < 0x60 } }
            && AyaHeader.BatteryInk(20, false) == K.Red && AyaHeader.BatteryInk(21, false) == K.Accent);
    }

    static void Intensity()
    {
        Console.WriteLine("intensidade");
        var s = Settings.Current;
        var old = s.MotionIntensity;
        s.MotionIntensity = MotionIntensity.Natural; var nat = AnimProfiles.Get(IslandAnim.Fluid);
        s.MotionIntensity = MotionIntensity.Discreet; var dis = AnimProfiles.Get(IslandAnim.Fluid);
        s.MotionIntensity = MotionIntensity.Expressive; var exp = AnimProfiles.Get(IslandAnim.Fluid);
        s.MotionIntensity = old;

        Check("Natural preserva o preset", Math.Abs(nat.YStart - 14) < 1e-9 && Math.Abs(nat.RevealStep - 0.055) < 1e-9);
        Check("Discreto reduz o deslocamento", dis.YStart < nat.YStart, $"{dis.YStart:0.###} < {nat.YStart:0.###}");
        Check("Expressivo amplia o deslocamento", exp.YStart > nat.YStart);
        Check("Discreto aproxima da identidade", Math.Abs(1 - dis.SStart) < Math.Abs(1 - nat.SStart));
        Check("Discreto encurta a cascata", dis.RevealStep < nat.RevealStep);
        Check("Expressivo alonga a cascata", exp.RevealStep > nat.RevealStep);
        try
        {
            foreach (var (label, level) in AnimProfiles.AllIntensity)
            {
                s.MotionIntensity = level;
                foreach (var (name, style) in AnimProfiles.All)
                {
                    var p = AnimProfiles.Get(style);
                    double wide = AnimProfile.Overshoot(p.WK, p.WC), tall = AnimProfile.Overshoot(p.HK, p.HC),
                        shut = AnimProfile.Overshoot(p.CK, AnimProfile.FirmDamping(p.CK, p.CC));
                    // Largura: a barra lateral fica a 6 DIP do corpo. Altura: há folga embaixo. Pílula: não pode amassar.
                    Check($"{name}/{label}: sobra contida", wide < 0.07 && tall < 0.13 && shut < 0.01, $"{wide:P1} {tall:P1} {shut:P1}");
                    if (level == MotionIntensity.Discreet)
                        Check($"{name}/{label}: não arrasta", p.WC <= 2 * Math.Sqrt(p.WK) + 0.1 && p.CC <= 2 * Math.Sqrt(p.CK) + 0.1, $"{p.WC:0.#} {p.CC:0.#}");
                }
            }
        }
        finally { s.MotionIntensity = old; }
        var over = new Spring(0).To(1, 0, 210, 18);
        double top = 0;
        for (int i = 0; i < 400; i++) { over.Step(0.004); top = Math.Max(top, over.Value); }
        Check("Overshoot prevê o pico da mola", Math.Abs(top - 1 - AnimProfile.Overshoot(210, 18)) < 0.002, $"{top - 1:P2}");
        Check("estilo inválido cai no Fluid", AnimProfiles.Get((IslandAnim)99).Name == AnimProfiles.Fluid.Name);
    }

    static void HitRegion()
    {
        Console.WriteLine("região de cliques");
        // Clássico recolhido (36 px de altura, raio 11): o canto de cima tem de ficar de fora, o centro de dentro.
        var rects = TzOrbity.HitRegion.Rectangles(0, 0, 200, 36, 11);
        Check("região tem corpo e degraus", rects.Count > 3, rects.Count.ToString());
        bool topLeftIn = rects.Any(r => r.X == 0 && r.Y == 0);
        bool centerIn = rects.Any(r => r.Y <= 18 && r.Y + r.Height > 18 && r.X <= 100 && r.X + r.Width > 100);
        Check("canto do topo não captura clique", !topLeftIn);
        Check("centro da ilha captura clique", centerIn);
        // toda linha do canto esquerdo tem de começar no arco (nunca em x=0 nas primeiras linhas)
        var firstRows = rects.Where(r => r.Height == 1 && r.Y < 11 && r.X < 11).ToList();
        Check("linhas do arco recuam do canto", firstRows.All(r => r.X > 0), string.Join(",", firstRows.Select(r => r.X)));
        // caixa mais larga que o raio não estoura nem gera retângulo invertido
        var wide = TzOrbity.HitRegion.Rectangles(10, 20, 400, 300, 17);
        Check("retângulos válidos", wide.All(r => r.Width > 0 && r.Height > 0));
        var none = TzOrbity.HitRegion.Rectangles(0, 0, 0, 0, 5);
        Check("tamanho zero não gera retângulo", none.Count == 0);
        // Grow dilata px por lado: a região corta pixels inteiros e precisa incluir o degradê antialiasado da borda
        // (a janela usa 2 px — ver o teste de silhueta abaixo, que confere isso com pixels de verdade).
        var grown = TzOrbity.HitRegion.Grow(rects, 1);
        Check("folga cresce 1 px por lado", grown[0].X == rects[0].X - 1 && grown[0].Y == rects[0].Y - 1
            && grown[0].Width == rects[0].Width + 2 && grown[0].Height == rects[0].Height + 2);
        Check("folga zero mantém a região", ReferenceEquals(TzOrbity.HitRegion.Grow(rects, 0), rects));
        // Silhueta de notch (Clássico): o corpo recua os ombros, então as abas do navegador ao lado da ilha
        // voltam a receber o clique.
        var notch = TzOrbity.HitRegion.Notch(0, 0, 200, 36, 11, 20);
        Check("corpo do notch recua os ombros", notch.Any(r => r.Y == 11 && r.X == 11 && r.Width == 178 && r.Height == 5));
        Check("ombros do notch não capturam clique", notch.Where(r => r.Y >= 1 && r.Y < 11).All(r => r.X >= 1));
        Check("notch não estoura a caixa", notch.All(r => r.X >= 0 && r.Y >= 0 && r.X + r.Width <= 200 && r.Y + r.Height <= 36));
        Check("notch com altura zero não gera retângulo", TzOrbity.HitRegion.Notch(0, 0, 200, 0, 11, 20).Count == 0);
    }

    /// <summary>
    /// Cobertura da região de cliques: desenha a silhueta como o app desenha (clip arredondado no Flutuante,
    /// geometria de notch no Clássico) e confere que o recorte da janela não come nenhum pixel com alfa. É o teste
    /// que pega o bug que já voltou duas vezes — a silhueta da janela divergindo da silhueta desenhada; fora de
    /// 100% a ilha cai no meio do pixel e só 2 px de folga cobrem o degradê da borda.
    /// </summary>
    static void Silhouette()
    {
        Console.WriteLine("silhueta: alfa desenhado × região da janela");
        // Padrão do app (recolhido 150×36, expandido 660×240) MAIS os extremos que o modo livre permite
        // (460×240 / 900×520 e 140×28 / 360×56): são os tamanhos que nenhum teste desenhava e onde raio, ombro do
        // notch e degraus de canto mudam de proporção.
        var states = new (string name, double w, double h, bool collapsed)[]
        {
            ("recolhido padrão", 150, 36, true),
            ("recolhido mínimo", 140, 28, true),
            ("recolhido máximo", 360, 56, true),
            ("expandido padrão", 660, 240, false),
            ("expandido mínimo", 460, 240, false),
            ("expandido máximo", 900, 520, false),
        };
        foreach (var (dpiName, s) in new[] { ("100%", 1.0), ("125%", 1.25), ("150%", 1.5), ("200%", 2.0) })
        {
            foreach (bool floating in new[] { true, false })
            {
                string mode = floating ? "Flutuante" : "Clássico";
                var problems = new List<string>();
                int drawn = 0, cutsExact = 0;
                // 0 = alinhado ao pixel; 0,5 = o caso comum fora de 100% (left*dpi cai no meio do pixel).
                foreach (var st in states)
                    foreach (double off in new[] { 0.0, 0.5 })
                    {
                        double r = st.collapsed ? TzOrbity.HitRegion.CollapsedRadius(floating, st.h) : TzOrbity.HitRegion.ExpandedRadius(floating);
                        var c = Coverage(floating, s, st.w, st.h, r, off);
                        drawn += c.drawn;
                        cutsExact += c.cutExact;
                        if (c.cut > 0 || c.drawn == 0)
                            problems.Add($"{st.name} off {off:0.#}: {c.cut} px cortados (alfa máx {c.max}), {c.drawn} desenhados");
                    }
                Check($"{mode} {dpiName}: região cobre todo pixel desenhado", problems.Count == 0, string.Join("; ", problems));
                Check($"{mode} {dpiName}: teste não é vazio", drawn > 0 && cutsExact > 0, $"desenhados {drawn}, sem folga {cutsExact} cortados");
            }
        }
    }

    /// <summary>
    /// Desenha a silhueta, recorta com a região real e conta os pixels com alfa que ficaram de fora. O raio vem
    /// de <see cref="TzOrbity.HitRegion"/> — as mesmas funções que a janela usa para desenhar (antes o teste
    /// tinha 22/18 fixos, uma silhueta que o app não desenha).
    /// </summary>
    static (int drawn, int cut, int cutExact, int max) Coverage(bool floating, double dpi, double w, double h, double radius, double off)
    {
        double pw = w * dpi, ph = h * dpi;
        int cw = (int)Math.Ceiling(pw) + 8, ch = (int)Math.Ceiling(ph) + 8;

        FrameworkElement shape;
        if (floating)
        {
            double rb = TzOrbity.HitRegion.Radius(radius, w, h) * dpi;
            shape = new Border
            {
                Width = pw,
                Height = ph,
                Background = Brushes.Red,
                Clip = new RectangleGeometry(new Rect(0, 0, pw, ph), rb, rb),
            };
        }
        else
        {
            double ear = TzOrbity.HitRegion.Ear(h);
            var (fill, _) = TzOrbity.NotchGeo.Make(pw, ph, ear * dpi, TzOrbity.HitRegion.NotchBottom(radius, w, h, ear) * dpi);
            shape = new System.Windows.Shapes.Path { Data = fill, Fill = Brushes.Red, Width = pw, Height = ph };
        }

        var canvas = new Canvas { Width = cw, Height = ch, Background = Brushes.Transparent };
        Canvas.SetLeft(shape, off);
        Canvas.SetTop(shape, off);
        canvas.Children.Add(shape);
        canvas.Measure(new Size(cw, ch));
        canvas.Arrange(new Rect(0, 0, cw, ch));
        canvas.UpdateLayout();
        var rtb = new RenderTargetBitmap(cw, ch, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(canvas);
        var px = new byte[cw * ch * 4];
        rtb.CopyPixels(px, cw * 4, 0);

        // A região é a mesma que o BuildHitRgn aplica (grow 0 mostra o que o recorte "cru" comeria).
        var mask = Mask(TzOrbity.HitRegion.Island(floating, dpi, w, h, off / dpi, off / dpi, radius), cw, ch);
        var exact = Mask(TzOrbity.HitRegion.Island(floating, dpi, w, h, off / dpi, off / dpi, radius, 0), cw, ch);

        int drawn = 0, cut = 0, cutExact = 0, max = 0;
        for (int i = 0; i < cw * ch; i++)
        {
            int a = px[i * 4 + 3];
            if (a == 0) continue;
            drawn++;
            if (!exact[i]) cutExact++;
            if (!mask[i]) { cut++; max = Math.Max(max, a); }
        }
        return (drawn, cut, cutExact, max);
    }

    static bool[] Mask(List<Int32Rect> rects, int cw, int ch)
    {
        var m = new bool[cw * ch];
        foreach (var r in rects)
        {
            int x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y);
            int x1 = Math.Min(cw, r.X + r.Width), y1 = Math.Min(ch, r.Y + r.Height);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    m[y * cw + x] = true;
        }
        return m;
    }

    static void Notch()
    {
        Console.WriteLine("geometria");
        var (fill, line) = NotchGeo.Make(200, 36, 11, 17);
        var b = fill.Bounds;
        Check("notch cabe na caixa", b.Left >= -0.5 && b.Top >= -0.5 && b.Right <= 200.5 && b.Bottom <= 36.5, b.ToString());
        Check("borda desenhada", line.Bounds.Width > 0 && line.Bounds.Height > 0);
        bool threw = false;
        try { NotchGeo.Make(1, 1, 11, 17); NotchGeo.Make(0, 0, 0, 0); NotchGeo.Make(4, 0.2, 2, 9); }
        catch (Exception e) { threw = true; Console.WriteLine("    " + e.Message); }
        Check("tamanhos degenerados não lançam", !threw);
    }

    static void Radial()
    {
        Console.WriteLine("cascata radial");
        Check("centro não atrasa", Tz.Radial(100, 100, 100, 100) == 0);
        Check("longe satura", Math.Abs(Tz.Radial(1000, 1000, 100, 100) - 0.22) < 1e-9);
        Check("perto atrasa menos", Tz.Radial(110, 100, 100, 100) < Tz.Radial(200, 100, 100, 100));
    }

    static string TempDir() => Path.Combine(Path.GetTempPath(), "tzi-" + Guid.NewGuid().ToString("N"));

    static string Stored(string path) => AtRest.Text(File.ReadAllBytes(path));

    const string OldNotes = "[{\"Id\":\"old\",\"Text\":\"notas antigas\"}]";
    const string NewNotes = "[{\"Id\":\"new\",\"Text\":\"notas novas\"}]";

    static void FlushAllTests()
    {
        Console.WriteLine("persistência: FlushAll");
        string previous = Settings.DataDir;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        Settings.DataDir = dir;
        try
        {
            string[] names = { "notes", "tasks", "events", "tray", "water", "focus-history" };
            var stores = names.Select(name => new JsonStore<List<int>>(name)).ToArray();
            // Impede que um timer de debounce satisfaça o teste no lugar de FlushAll.
            lock (Settings.WriteGate)
            {
                for (int i = 0; i < stores.Length; i++)
                {
                    var store = stores[i];
                    store.Data.Add(i);
                    store.Save();
                    store.Data.Add(i + 10);
                    store.Save();
                }
                Check("gravações aguardam FlushAll", names.All(name => !File.Exists(Path.Combine(dir, name + ".json"))));
                Settings.FlushAll();
            }
            for (int i = 0; i < stores.Length; i++)
            {
                string path = Path.Combine(dir, names[i] + ".json");
                Check($"FlushAll persiste apenas o snapshot mais recente de {names[i]}", File.Exists(path)
                    && JsonSerializer.Deserialize<List<int>>(AtRest.Text(File.ReadAllBytes(path)))?.SequenceEqual(new[] { i, i + 10 }) == true);
            }
            Check("FlushAll grava ajustes no diretório temporário", File.Exists(Path.Combine(dir, "settings.json")));
            GC.KeepAlive(stores);
        }
        finally
        {
            Settings.DataDir = previous;
            Directory.Delete(dir, true);
        }
    }

    static void DeleteUserDataTests()
    {
        Console.WriteLine("ajustes: excluir dados do usuário");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        try
        {
            string[] data = { "notes.json", "tasks.json", "events.json", "tray.json", "water.json",
                "focus-history.json", "clipboard.json", "clipboard.bin", "contacts.json" };
            string[] restore = { "restore.pending.zip", "restore.pending.zip.staged", "restore.journal", "restore.journal.tmp",
                "restore.pending.zip." + Guid.NewGuid().ToString("N") + ".tmp",
                "notes.json.restore-old", "notes.json.restore-new", "settings.json.restore-old", "settings.json.restore-new",
                "notes.json.bak.restore-old", "notes.json.bak.restore-new", "settings.json.bak.restore-old", "settings.json.bak.restore-new" };
            string[] logs = { "log.txt", "log.txt.1", "log.txt.2", "log.1.txt", "log.2.txt", "doctor.txt" };
            string[] folders = { "clips", "backups", "lyrics" };
            var files = data.Concat(data.Select(name => name + ".bak"))
                .Concat(restore).Concat(logs).ToArray();
            foreach (string name in files) File.WriteAllText(Path.Combine(dir, name), "dados");
            string[] atomicTemps = data.Select(name => Path.Combine(dir, name + "." + Guid.NewGuid().ToString("N") + ".tmp")).ToArray();
            foreach (string path in atomicTemps) File.WriteAllText(path, "dados privados interrompidos");
            string legacy = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            CreateBackupZip(legacy, ("manifest.json", BackupManifestJson("notes.json")), ("notes.json", OldNotes));
            string truncated = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllBytes(truncated, File.ReadAllBytes(legacy)[..43]); // cabeçalho ZIP e nome manifest.json
            string unrelatedZip = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            CreateBackupZip(unrelatedZip, ("relatorio.txt", "arquivo de outro app"));
            string[] unrelated = { Path.Combine(dir, "notes.json.outro.tmp"),
                Path.Combine(dir, "settings.json." + Guid.NewGuid().ToString("N") + ".tmp"),
                Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp") };
            foreach (string path in unrelated) File.WriteAllText(path, "preservar");
            foreach (string name in folders)
            {
                string nested = Path.Combine(dir, name, "cache");
                Directory.CreateDirectory(nested);
                File.WriteAllText(Path.Combine(nested, "arquivo"), "dados");
            }

            string settings = Path.Combine(dir, "settings.json");
            string outside = Path.Combine(root, "notes.json");
            File.WriteAllText(settings, "ajustes preservados");
            File.WriteAllText(settings + ".bak", "backup dos ajustes");
            File.WriteAllText(outside, "arquivo externo");

            Settings.DeleteUserData(dir);

            Check("exclui dados e backups dos stores", data.All(name => !File.Exists(Path.Combine(dir, name))
                && !File.Exists(Path.Combine(dir, name + ".bak"))));
            Check("exclui restauração pendente e arquivos do journal", restore.All(name => !File.Exists(Path.Combine(dir, name))));
            Check("exclui temporários atômicos dos stores privados", atomicTemps.All(path => !File.Exists(path)));
            Check("exclui ZIP de restauração antigo completo ou interrompido", !File.Exists(legacy) && !File.Exists(truncated));
            Check("preserva temporários de ajustes e arquivos não relacionados", unrelated.All(path => File.ReadAllText(path) == "preservar")
                && File.Exists(unrelatedZip));
            Check("exclui logs e diagnóstico", logs.All(name => !File.Exists(Path.Combine(dir, name))));
            Check("exclui clips, backups e letras recursivamente", folders.All(name => !Directory.Exists(Path.Combine(dir, name))));
            Check("preserva conteúdo dos ajustes e seu backup", File.ReadAllText(settings) == "ajustes preservados"
                && File.ReadAllText(settings + ".bak") == "backup dos ajustes");
            Check("preserva arquivo com mesmo nome fora da pasta de dados", File.ReadAllText(outside) == "arquivo externo");

            foreach (string name in folders) File.WriteAllText(Path.Combine(dir, name), "arquivo bloqueando a pasta");
            Settings.DeleteUserData(dir);
            Check("exclui arquivos que bloqueiam clips, backups e letras", folders.All(name =>
                !File.Exists(Path.Combine(dir, name)) && !Directory.Exists(Path.Combine(dir, name))));
            Check("exclusão de arquivos que bloqueiam pastas preserva os ajustes e dados externos",
                File.ReadAllText(settings) == "ajustes preservados" && File.ReadAllText(outside) == "arquivo externo");

            File.WriteAllText(atomicTemps[0], "bloqueado");
            File.WriteAllText(atomicTemps[1], "disponível");
            using (var locked = new FileStream(atomicTemps[0], FileMode.Open, FileAccess.Read, FileShare.None))
            {
                bool failed = false;
                try { Settings.DeleteUserData(dir); }
                catch (AggregateException) { failed = true; }
                Check("temporário bloqueado informa falha e os demais são excluídos", failed
                    && File.Exists(atomicTemps[0]) && !File.Exists(atomicTemps[1]));
            }
            Settings.DeleteUserData(dir);
            Check("temporário liberado é excluído em nova tentativa", !File.Exists(atomicTemps[0]));

            string previous = Settings.DataDir;
            try
            {
                Settings.DataDir = dir;
                Log.Write("antes da exclusão");
                Log.SuppressFileWrites(true);
                Settings.DeleteUserData(dir);
                Log.Write("após a exclusão");
                Check("log não reaparece após iniciar exclusão de dados", !File.Exists(Path.Combine(dir, "log.txt")));
            }
            finally { Log.SuppressFileWrites(false); Settings.DataDir = previous; }
        }
        finally { Directory.Delete(root, true); }
    }

    static Dictionary<string, string> Snapshot(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
        .ToDictionary(path => Path.GetRelativePath(dir, path), path => Convert.ToBase64String(File.ReadAllBytes(path)));

    static void RebrandTests()
    {
        Console.WriteLine("troca de nome: migração dos dados, início com o Windows e backups antigos");
        string root = TempDir();
        Directory.CreateDirectory(root);
        try
        {
            RebrandMigration(root);
            RebrandWipe(root);
            RebrandAutostart(root);
            RebrandBackup(root);
        }
        finally { Directory.Delete(root, true); }
    }

    static void RebrandMigration(string root)
    {
        string old = Path.Combine(root, "OrbiTz"), fresh = Path.Combine(root, "TzOrbity");
        Check("sem pasta antiga não há migração", !Rebrand.NeedsMigration(old, fresh) && Rebrand.Resolve(old, fresh) == fresh);
        Directory.CreateDirectory(Path.Combine(old, "clips"));
        Directory.CreateDirectory(Path.Combine(old, "lyrics", "a", "b"));
        File.WriteAllText(Path.Combine(old, "settings.json"), "ajustes");
        File.WriteAllText(Path.Combine(old, "settings.json.bak"), "ajustes anteriores");
        File.WriteAllText(Path.Combine(old, "notes.json"), OldNotes);
        File.WriteAllText(Path.Combine(old, "lyrics", "a", "b", "letra.txt"), "letra");
        File.WriteAllBytes(Path.Combine(old, "clips", "x.png"), new byte[] { 0, 255, 13, 10, 0 });
        byte[] secret = { 1, 2, 3, 0, 250 };
        File.WriteAllBytes(Path.Combine(old, "clipboard.bin"), Dpapi.Protect(secret));
        File.WriteAllText(Path.Combine(old, "migrado-de-tzisland.txt"), "marcador da troca de nome anterior");
        var original = Snapshot(old);

        Check("Resolve aponta para a antiga sem criar nada", Rebrand.Resolve(old, fresh) == old && !Directory.Exists(fresh));
        Directory.CreateDirectory(fresh);
        File.WriteAllText(Path.Combine(fresh, "log.txt"), "log do harness");
        Check("pasta nova só com log ainda migra", Rebrand.NeedsMigration(old, fresh));

        // Falha no meio: nada de commit, e a segunda tentativa leva o conteúdo atual da antiga.
        File.WriteAllText(Path.Combine(fresh, "notes.json" + Rebrand.TempSuffix), "sobra");
        File.WriteAllText(Path.Combine(fresh, "orfao" + Rebrand.TempSuffix), "sobra");
        using (new FileStream(Path.Combine(old, "lyrics", "a", "b", "letra.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            Check("arquivo travado devolve false", !Rebrand.Migrate(old, fresh));
        Check("falha não publica settings.json e mantém a antiga em uso",
            !File.Exists(Path.Combine(fresh, "settings.json")) && Rebrand.Resolve(old, fresh) == old);
        File.WriteAllText(Path.Combine(old, "notes.json"), NewNotes);
        File.WriteAllText(Path.Combine(fresh, "restore.pending.zip"), "restauração já resolvida na antiga");
        // Apagado na antiga entre as duas tentativas: não pode reaparecer na nova.
        File.WriteAllText(Path.Combine(fresh, "tasks.json"), "tarefa já apagada");
        original = Snapshot(old);

        // Junção para fora dos dados: não é seguida.
        string outside = Path.Combine(root, "fora"), junction = Path.Combine(old, "atalho");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "alheio.txt"), "alheio");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            $"/c mklink /J \"{junction}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            mklink.WaitForExit();
        bool linked = Directory.Exists(junction);

        Check("segunda tentativa conclui", Rebrand.Migrate(old, fresh));
        if (linked)
        {
            Check("junção não é seguida", !Directory.Exists(Path.Combine(fresh, "atalho")));
            Directory.Delete(junction);
        }
        else Console.WriteLine("  --   junção não pôde ser criada: caso não verificado");
        var copy = Snapshot(fresh);
        Check("copia tudo, com subpastas, byte a byte e com o conteúdo atual",
            original.Where(file => file.Key != "migrado-de-tzisland.txt").All(file => copy.TryGetValue(file.Key, out var bytes) && bytes == file.Value));
        Check("o marcador da troca anterior não vem na cópia", !copy.Keys.Any(name => name.Contains("tzisland", StringComparison.OrdinalIgnoreCase)));
        Check("blob DPAPI copiado continua decifrável",
            Dpapi.Unprotect(File.ReadAllBytes(Path.Combine(fresh, "clipboard.bin"))).SequenceEqual(secret));
        Check("original fica intacto", Snapshot(old).Count == original.Count
            && Snapshot(old).All(file => original[file.Key] == file.Value));
        Check("não sobra temporário nem restauração velha", !copy.Keys.Any(name => name.EndsWith(Rebrand.TempSuffix))
            && !copy.ContainsKey("restore.pending.zip") && !copy.ContainsKey("tasks.json"));
        Check("depois de migrar usa a pasta nova", !Rebrand.NeedsMigration(old, fresh) && Rebrand.Resolve(old, fresh) == fresh);

        // O marcador não pôde ser gravado (há uma pasta no lugar dele).
        string partial = Path.Combine(root, "parcial"), blocker = Path.Combine(partial, "migrado.txt");
        Directory.CreateDirectory(blocker);
        Check("sem marcador a cópia não vale", !Rebrand.Migrate(old, partial)
            && !File.Exists(Path.Combine(partial, "settings.json")) && Rebrand.Resolve(old, partial) == old);

        string local = Path.Combine(root, "local"), installed = Path.Combine(local, "TzIsland", "current");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "TzOrbity.exe"), "");
        Check("instalação já atualizada pode migrar", !Rebrand.OldInstallActive(local));
        foreach (string name in Rebrand.OldNames)
        {
            string exe = Path.Combine(installed, name + ".exe");
            File.WriteAllText(exe, "");
            Check($"com a versão {name} instalada, build de teste não migra", Rebrand.OldInstallActive(local));
            File.Delete(exe);
        }

        // Quem passou por duas trocas de nome.
        string roaming = Path.Combine(root, "roaming"), first = Path.Combine(roaming, "TzIsland"), second = Path.Combine(roaming, "OrbiTz");
        Check("sem nenhuma pasta antiga, a mais nova é a candidata", Rebrand.PickOld(roaming) == second);
        Directory.CreateDirectory(first);
        File.WriteAllText(Path.Combine(first, "settings.json"), "primeira");
        Check("quem pulou a versão do meio traz os dados da primeira pasta", Rebrand.PickOld(roaming) == first);
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(second, "log.txt"), "log");
        Check("migração anterior que não terminou: os dados seguem na primeira", Rebrand.PickOld(roaming) == first);
        File.WriteAllText(Path.Combine(second, "settings.json"), "segunda");
        Check("com as duas, vale a que estava em uso", Rebrand.PickOld(roaming) == second);
        File.Delete(Path.Combine(second, "settings.json"));
        File.WriteAllText(Path.Combine(second, "migrado-de-tzisland.txt"), "");
        Check("o marcador anterior confirma a pasta do meio", Rebrand.PickOld(roaming) == second);
        Check("cada versão lê a pasta do nome que tinha", Path.GetFileName(Rebrand.DirFor(new Version(4, 3, 0))) == "TzIsland"
            && Path.GetFileName(Rebrand.DirFor(new Version(4, 4, 0))) == "OrbiTz" && Path.GetFileName(Rebrand.DirFor(new Version(4, 7, 1))) == "OrbiTz"
            && Path.GetFileName(Rebrand.DirFor(new Version(4, 8, 0))) == "TzOrbity");

        string back = Path.Combine(root, "volta");
        Directory.CreateDirectory(back);
        File.WriteAllText(Path.Combine(back, "settings.json"), JsonSerializer.Serialize(
            new AppSettings { ExpandedWidth = 777, UpdateHoldVersion = "" }, Settings.JsonOpt));
        Rebrand.HoldUpdates(back, "4.4.0");
        var held = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(back, "settings.json")), Settings.JsonOpt)!;
        Check("voltar para uma versão de nome antigo leva a pausa e preserva os ajustes", held.UpdateHoldVersion == "4.4.0" && held.ExpandedWidth == 777);

        string other = Path.Combine(root, "com-ajustes");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "settings.json"), "da nova");
        Check("não migra quando a nova já tem settings.json", !Rebrand.NeedsMigration(old, other));
    }

    // Usa as pastas deixadas por RebrandMigration.
    static void RebrandWipe(string root)
    {
        string old = Path.Combine(root, "OrbiTz"), fresh = Path.Combine(root, "TzOrbity");
        File.WriteAllText(Path.Combine(fresh, "notes.json" + Rebrand.TempSuffix), "sobra");
        Settings.DeleteAllUserData(fresh, old, fresh);
        Check("excluir dados limpa a pasta nova e a antiga", new[] { old, fresh }.All(dir =>
            !File.Exists(Path.Combine(dir, "notes.json")) && !File.Exists(Path.Combine(dir, "clipboard.bin"))
            && !Directory.Exists(Path.Combine(dir, "clips")))
            && !File.Exists(Path.Combine(fresh, "notes.json" + Rebrand.TempSuffix)));
        Check("depois de excluir nada volta pela migração", !Rebrand.NeedsMigration(old, fresh));

        File.WriteAllText(Path.Combine(old, "notes.json"), NewNotes);
        File.WriteAllText(Path.Combine(fresh, "notes.json"), NewNotes);
        Settings.DeleteAllUserData(old, old, fresh);
        Check("com a pasta antiga em uso, a cópia parcial também é excluída",
            !File.Exists(Path.Combine(old, "notes.json")) && !File.Exists(Path.Combine(fresh, "notes.json")));

        File.WriteAllText(Path.Combine(fresh, "notes.json"), NewNotes);
        File.WriteAllText(Path.Combine(old, "notes.json"), NewNotes);
        bool failed = false;
        using (new FileStream(Path.Combine(fresh, "notes.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { Settings.DeleteAllUserData(fresh, old, fresh); }
            catch (AggregateException) { failed = true; }
        }
        Check("falha numa pasta é informada e não impede a outra", failed && !File.Exists(Path.Combine(old, "notes.json")));

        string oldest = Path.Combine(root, "TzIsland"), apart = Path.Combine(root, "portatil");
        foreach (string dir in new[] { oldest, apart }) Directory.CreateDirectory(dir);
        foreach (string dir in new[] { oldest, apart, old, fresh }) File.WriteAllText(Path.Combine(dir, "notes.json"), NewNotes);
        Settings.DeleteAllUserData(apart, fresh, old, oldest);
        Check("pasta fora do padrão exclui só os próprios dados", !File.Exists(Path.Combine(apart, "notes.json")) && File.Exists(Path.Combine(fresh, "notes.json")));
        Settings.DeleteAllUserData(fresh, fresh, old, oldest);
        Check("excluir dados alcança as pastas de todos os nomes", new[] { fresh, old, oldest }.All(dir => !File.Exists(Path.Combine(dir, "notes.json"))));
    }

    static void RebrandAutostart(string root)
    {
        const string parent = @"Software\TzOrbity.Tests";
        string key = parent + "\\" + Guid.NewGuid().ToString("N"), run = key + @"\Run", approved = key + @"\Approved";
        string mine = Path.Combine(root, "app"), dev = Path.Combine(root, "dev");
        Directory.CreateDirectory(mine); Directory.CreateDirectory(dev);
        string exe = Path.Combine(mine, "TzOrbity.exe"), sibling = Path.Combine(mine, "TzIsland.exe"),
            foreign = Path.Combine(dev, "TzIsland.exe");
        File.WriteAllText(sibling, ""); File.WriteAllText(foreign, "");
        var hkcu = Microsoft.Win32.Registry.CurrentUser;
        object? Read(string sub, string name) { using var k = hkcu.OpenSubKey(sub); return k?.GetValue(name); }
        void Write(string sub, string name, object value) { using var k = hkcu.CreateSubKey(sub); k.SetValue(name, value); }
        byte[] disabled = { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };
        try
        {
            void Reset(string target)
            {
                hkcu.DeleteSubKeyTree(key, false);
                Write(run, "TzIsland", $"\"{target}\"");
                Write(approved, "TzIsland", disabled);
            }
            bool Migrated() => Equals(Read(run, "TzOrbity"), $"\"{exe}\"") && Read(run, "TzIsland") == null
                && Read(approved, "TzOrbity") is byte[] state && state.SequenceEqual(disabled) && Read(approved, "TzIsland") == null;

            Reset(sibling);
            Autostart.MigrateValue(run, approved, exe);
            Check("autostart: mesma pasta migra e mantém o desativado", Migrated());

            Reset(Path.Combine(root, "sumiu", "TzIsland.exe"));
            Autostart.MigrateValue(run, approved, exe);
            Check("autostart: alvo inexistente migra", Migrated());

            Reset(foreign);
            Autostart.MigrateValue(run, approved, exe);
            Check("autostart: outra pasta existente fica como está", Read(run, "TzOrbity") == null
                && Equals(Read(run, "TzIsland"), $"\"{foreign}\"") && Read(approved, "TzIsland") != null
                && Read(approved, "TzOrbity") == null);

            Autostart.Set(run, approved, exe, true);
            Check("autostart: ligar com outra instalação ativa não cria segunda entrada",
                Read(run, "TzOrbity") == null && Autostart.IsOn(run, exe));
            Autostart.Set(run, approved, exe, false);
            Check("autostart: desligar não apaga o valor de outra instalação",
                Read(run, "TzOrbity") == null && Read(run, "TzIsland") != null);

            Reset(sibling);
            Autostart.Set(run, approved, exe, false);
            Check("autostart: desligar apaga o valor antigo desta instalação",
                Read(run, "TzIsland") == null && Read(approved, "TzIsland") == null);

            // Dois nomes antigos no registro: o mais novo decide se está ativo, e nenhum dos dois sobra.
            Reset(sibling);
            Write(run, "OrbiTz", $"\"{Path.Combine(root, "sumiu", "OrbiTz.exe")}\"");
            Write(approved, "TzIsland", new byte[] { 2, 0, 0, 0 });
            Write(approved, "OrbiTz", disabled);
            Autostart.MigrateValue(run, approved, exe);
            Check("autostart: dois nomes antigos viram um só, com o estado do mais novo", Migrated()
                && Read(run, "OrbiTz") == null && Read(approved, "OrbiTz") == null);
        }
        finally
        {
            hkcu.DeleteSubKeyTree(key, false);
            bool empty;
            using (var k = hkcu.OpenSubKey(parent)) empty = k is { SubKeyCount: 0, ValueCount: 0 };
            if (empty) hkcu.DeleteSubKey(parent, false);
        }
    }

    static void RebrandBackup(string root)
    {
        foreach (var (app, accepted) in new[] { ("TzIsland", true), ("OrbiTz", true), ("TzOrbity", true), ("Outro", false) })
        {
            string zip = Path.Combine(root, app + ".zip"), target = Path.Combine(root, "import-" + app);
            Directory.CreateDirectory(target);
            string manifest = JsonSerializer.Serialize(new Backup.Manifest(Backup.SchemaVersion, app, "4.3.0",
                DateTime.UtcNow, 1, new[] { "notes.json" }));
            CreateBackupZip(zip, ("manifest.json", manifest), ("notes.json", OldNotes));
            int count = Backup.ImportFrom(zip, target);
            Check($"backup com App {app} é {(accepted ? "aceito" : "recusado")}",
                count == (accepted ? 1 : 0) && File.Exists(Path.Combine(target, "notes.json")) == accepted);
            string temp = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp");
            File.Copy(zip, temp);
            Check($"temporário de restauração com App {app}", Backup.IsLegacyRestoreTemp(temp) == accepted);
        }
    }

    static void FileTrayDetectionTests()
    {
        Console.WriteLine("bandeja de arquivos: detecção e cancelamento");
        if (Application.Current == null) _ = new Application();
        string dir = TempDir(); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "captura.png");
        var service = new FileTrayService();
        using var lifetime = new CancellationTokenSource();
        try
        {
            service.DetectedAsync(path, "Capturas de tela", lifetime.Token).GetAwaiter().GetResult();
            File.WriteAllText(path, "dados");
            int inbox = Hub.Inbox.Count;
            // Sem bombear o Dispatcher, a publicação fica pendente até o cancelamento.
            var pending = service.DetectedAsync(path, "Capturas de tela", lifetime.Token);
            Check("caminho é liberado após desaparecer e pode ser detectado novamente", !pending.IsCompleted);
            Check("eventos duplicados aguardam uma única detecção",
                service.DetectedAsync(path, "Capturas de tela", lifetime.Token).IsCompleted);
            long errors = Diagnostics.Errors;
            service.DetectedAsync(dir, "Downloads", lifetime.Token).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            Check("uma pasta nova não vira arquivo nem erro no registro", Diagnostics.Errors == errors && service.Items.Count == 0);
            lifetime.Cancel();
            pending.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            Check("cancelar detecção pendente impede publicação e gravação", service.Items.Count == 0 && Hub.Inbox.Count == inbox);
            Check("eventos de um watcher cancelado são ignorados",
                service.DetectedAsync(path, "Capturas de tela", lifetime.Token).IsCompleted);
        }
        finally { Directory.Delete(dir, true); }
    }

    static void DownloadMonitorTests()
    {
        Console.WriteLine("downloads: progresso, conclusão e pausa");
        var monitor = new DownloadMonitor();
        string directory = Path.Combine(Path.GetTempPath(), "downloads-fixture");
        string first = Path.Combine(directory, "primeiro.zip"), second = Path.Combine(directory, "segundo.zip");
        string a = first + ".crdownload", b = second + ".part";
        DateTime start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime At(int seconds) => start.AddSeconds(seconds);
        int initialGeneration = monitor.Generation;
        Check("configuração inicial inaugura uma geração", monitor.Reconfigure(directory) && monitor.Generation != initialGeneration);
        bool Scan(int seconds, params (string path, long len)[] entries) =>
            monitor.ApplySnapshot(monitor.Generation, entries, At(seconds), seconds * System.Diagnostics.Stopwatch.Frequency);
        try
        {
            Scan(0, (a, 100), (b, 200));
            Check("reconhece dois temporários já presentes no primeiro scan", monitor.Count == 2 && monitor.TotalBytes == 300);
            Scan(1, (a, 200), (b, 400));
            Check("velocidade e bytes somam os downloads ativos", monitor.Count == 2 && monitor.TotalBytes == 600 && monitor.TotalSpeed > 0);
            Check("arquivo final sem relação não conclui downloads", !monitor.ApplyCompletion(Path.Combine(directory, "copiado.txt"), null, At(1))
                && monitor.Count == 2 && monitor.FinishedAt == DateTime.MinValue);

            int beforeRename = monitor.Generation;
            Check("rename do primeiro temporário mantém o segundo ativo", monitor.ApplyCompletion(first, a, At(2))
                && monitor.Count == 1 && monitor.TotalBytes == 400 && monitor.FinishedAt == DateTime.MinValue);
            Check("scan anterior ao rename não repõe o temporário removido", !monitor.ApplySnapshot(beforeRename,
                new[] { (a, 200L), (b, 400L) }, At(2), 2 * System.Diagnostics.Stopwatch.Frequency) && monitor.Count == 1);
            Scan(3, (b, 500));
            Check("arquivo final aparecendo cedo ainda não conclui temporário ativo", monitor.ApplyCompletion(second, null, At(3))
                && monitor.Count == 1 && monitor.FinishedAt == DateTime.MinValue);
            Scan(4);
            Check("último temporário ausente com final associado conclui progresso", monitor.Count == 0 && monitor.FinishedAt == At(4));
            Scan(6);
            Check("brilho de conclusão expira", monitor.FinishedAt == DateTime.MinValue);

            Scan(10, (a, 300));
            Scan(11, (a, 400));
            Scan(12);
            Check("temporário ausente sem arquivo final associado não conclui progresso", monitor.Count == 0 && monitor.FinishedAt == DateTime.MinValue);
            Check("final detectado após scan ainda conclui temporário correspondente", monitor.ApplyCompletion(first, null, At(13))
                && monitor.Count == 0 && monitor.FinishedAt == At(13));

            Scan(20, (b, 100));
            Scan(21, (b, 500));
            for (int secondTick = 27; secondTick <= 30; secondTick++) Scan(secondTick, (b, 500));
            Check("quatro scans sem atividade entram em repouso mesmo com temporário pausado", monitor.IsIdle && monitor.Count == 0);
            Scan(60, (b, 500));
            Check("reativação sem crescimento não sinaliza download ativo", monitor.Count == 0 && monitor.FinishedAt == DateTime.MinValue);
            Scan(61, (b, 600));
            Check("retomada do download usa baseline preservada", monitor.Count == 1 && monitor.TotalBytes == 600 && !monitor.IsIdle);

            int oldGeneration = monitor.Generation;
            Check("trocar pasta limpa estado e invalida scans anteriores", monitor.Reconfigure(directory + "-nova")
                && monitor.Count == 0 && monitor.TotalBytes == 0 && monitor.FinishedAt == DateTime.MinValue
                && !monitor.ApplySnapshot(oldGeneration, new[] { (b, 1000L) }, At(62), 62 * System.Diagnostics.Stopwatch.Frequency));
            Check("configurar novamente a mesma pasta preserva geração", !monitor.Reconfigure(directory + "-nova"));
            monitor.Reconfigure(null);
            Check("desativar progresso ignora scans e conclusão", !Scan(63, (a, 500)) && !monitor.ApplyCompletion(first, a, At(63)));
        }
        finally { monitor.Stop(); }
    }

    static void DownloadSizeTests()
    {
        Console.WriteLine("downloads: tamanho dito pelo navegador");
        const string temp = @"C:\Baixados\Não confirmado 217923.crdownload", part = @"C:\Baixados\video.bz-l8w1B.mp4.part";
        static byte[] Utf(string s) => System.Text.Encoding.UTF8.GetBytes(s);
        string json = JsonSerializer.Serialize(new { list = new object[]
        {
            new { source = "x", target = "C:\\outro.zip", totalBytes = 5 },
            new { target = new { path = @"C:\Baixados\video.mp4", partFilePath = part }, totalBytes = 6_000_000L },
            new { target = new { path = @"C:\Baixados\sem.zip", partFilePath = @"C:\Baixados\sem.part" } }
        } });
        Check("Firefox: acha o total do arquivo temporário", DownloadSize.FromJson(Utf(json), part) == 6_000_000);
        Check("Firefox: outro arquivo ou sem tamanho não recebe número",
            DownloadSize.FromJson(Utf(json), @"C:\Baixados\outro.part") == null && DownloadSize.FromJson(Utf(json), @"C:\Baixados\sem.part") == null
            && DownloadSize.FromJson(Utf("[]"), part) == null);

        // Um registro como o do Chrome: protobuf dentro de um lote do LevelDB, em blocos de 32 KB.
        static byte[] Varint(ulong v) { var o = new List<byte>(); do { byte b = (byte)(v & 127); v >>= 7; o.Add(v > 0 ? (byte)(b | 128) : b); } while (v > 0); return o.ToArray(); }
        static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
        static byte[] Bytes(byte[] data) => Join(Varint((ulong)data.Length), data);
        static byte[] Message(int field, byte[] data) => Join(Varint((ulong)(field << 3 | 2)), Bytes(data));
        static byte[] Number(int field, ulong value) => Join(Varint((ulong)(field << 3)), Varint(value));
        static byte[] PathData(string p) => Join(BitConverter.GetBytes(4 + p.Length * 2), BitConverter.GetBytes(p.Length), System.Text.Encoding.Unicode.GetBytes(p));
        static byte[] Batch(string path, ulong total, int filler = 0)
        {
            var now = Join(Message(1, new byte[filler]), Number(6, 0), Number(10, total), Message(13, PathData(path)), Number(15, 100));
            return Join(new byte[12], new byte[] { 1 }, Bytes(Utf("21_download,guid")), Bytes(Message(1, Join(Message(1, Utf("guid")), Message(4, now)))));
        }
        static byte[] Log(params byte[][] batches)
        {
            var o = new MemoryStream();
            foreach (var batch in batches)
                for (int at = 0; at < batch.Length;)
                {
                    int left = 32768 - (int)(o.Length % 32768);
                    if (left < 7) { o.Write(new byte[left]); continue; }
                    int size = Math.Min(left - 7, batch.Length - at);
                    bool first = at == 0, last = at + size == batch.Length;
                    o.Write(new byte[] { 0, 0, 0, 0, (byte)size, (byte)(size >> 8), (byte)(first ? last ? 1 : 2 : last ? 4 : 3) });
                    o.Write(batch, at, size); at += size;
                }
            return o.ToArray();
        }
        var one = Log(Batch(@"C:\Baixados\outro.crdownload", 9), Batch(temp, 6_000_000));
        Check("Chrome: acha o total do arquivo temporário", DownloadSize.FromLog(one, temp) == 6_000_000 && DownloadSize.FromLog(one, @"C:\Baixados\nada.crdownload") == null);
        Check("Chrome: vale a última anotação", DownloadSize.FromLog(Log(Batch(temp, 10), Batch(temp, 20)), temp) == 20);
        Check("Chrome: anotação partida entre blocos", DownloadSize.FromLog(Log(Batch(temp, 6_000_000, 70_000)), temp) == 6_000_000);
        Check("Chrome: tamanho desconhecido fica sem número", DownloadSize.FromLog(Log(Batch(temp, 0)), temp) == null);
        bool calm = true;
        var dice = new Random(7);
        for (int i = 0; i < 400; i++)
        {
            var broken = one[..dice.Next(one.Length + 1)];
            for (int k = 0; k < 4 && broken.Length > 0; k++) broken[dice.Next(broken.Length)] = (byte)dice.Next(256);
            try { DownloadSize.FromLog(broken, temp); } catch (Exception e) { calm = false; Console.WriteLine("  " + e.GetType().Name); break; }
        }
        Check("Chrome: arquivo cortado ou estragado não derruba a leitura", calm);

        string root = TempDir(), profile = Path.Combine(root, "Default");
        Directory.CreateDirectory(Path.Combine(profile, "shared_proto_db"));
        File.WriteAllBytes(Path.Combine(profile, "shared_proto_db", "000006.log"), one);
        File.WriteAllText(Path.Combine(profile, "downloads.json"), json);
        Check("procura o temporário nos perfis certos", DownloadSize.Of(temp, new[] { root }, Array.Empty<string>()) == 6_000_000
            && DownloadSize.Of(part, Array.Empty<string>(), new[] { root }) == 6_000_000
            && DownloadSize.Of(part, new[] { root }, Array.Empty<string>()) == null && DownloadSize.Of(temp, new[] { Path.Combine(root, "nada") }, Array.Empty<string>()) == null);

        var monitor = new DownloadMonitor();
        string dir = Path.Combine(root, "baixados"), a = Path.Combine(dir, "a.zip.crdownload"), b = Path.Combine(dir, "b.zip.crdownload");
        DateTime start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        void Scan(int s, params (string, long)[] now) => monitor.ApplySnapshot(monitor.Generation, now, start.AddSeconds(s), s * System.Diagnostics.Stopwatch.Frequency);
        try
        {
            monitor.Reconfigure(dir);
            Scan(0, (a, 100)); Scan(1, (a, 200));
            Check("sem o tamanho não há porcentagem", monitor.Active && monitor.Progress == null);
            monitor.ApplyTotals(new Dictionary<string, long> { [a] = 1000 }); Scan(2, (a, 250));
            Check("com o tamanho, a porcentagem é a do arquivo", monitor.Progress == .25 && monitor.Expected == 1000);
            Scan(3, (a, 300), (b, 100));
            Check("falta o tamanho de um: sem porcentagem", monitor.Count == 2 && monitor.Progress == null);
            monitor.ApplyTotals(new Dictionary<string, long> { [b] = 1000 }); Scan(4, (a, 400), (b, 200));
            Check("dois downloads somam", monitor.Progress == .3);
            Scan(5, (a, 1000), (b, 1000));
            Check("não diz 100% antes de o arquivo terminar", monitor.Progress == .99);
            Scan(6, (a, 1500), (b, 1000));
            Check("tamanho menor que o baixado é descartado", monitor.Progress == null);
            monitor.Reconfigure(dir + "2");
            Check("trocar de pasta esquece o tamanho", monitor.Expected == null);
        }
        finally { monitor.Stop(); }
    }

    static void DownloadMiniTests()
    {
        Console.WriteLine("downloads: mini ilha");
        bool fits = true;
        foreach (bool floating in new[] { true, false })
            for (double h = 20; h <= 60; h++)
            {
                var (size, gap) = IslandWindow.MiniFit(h, floating);
                var room = DownloadDot.Room(size, gap);
                fits &= size is >= 24 and <= 44 && gap >= (floating ? 8 : TzOrbity.HitRegion.Ear(h) + 4) && room.Height > size;
                var one = new DownloadDot();
                one.Fit(size, gap, false);
                foreach (var (part, bytes, total, done) in new (double?, long, long, bool)[] { (.42, 0, 1L << 30, false), (.99, 0, 999L << 40, false), (null, 88L << 20, 0, false), (.5, 0, 700L << 20, true) })
                {
                    one.Shot(part, done, bytes, total);
                    fits &= one.Wide > size * 2 && one.Wide < size * 6.4 && one.Body.Right <= room.Width - DownloadDot.Pad + .01;
                }
            }
        Check("o texto cabe na mini ilha, e ela na janela dela, em todas as alturas", fits);
        var dot = new DownloadDot();
        dot.Shot(.42, false, 0, 1L << 30);
        dot.Fit(35, 8, false);
        var right = dot.Body;
        dot.Fit(35, 8, true);
        Check("do outro lado, espelha", Math.Abs(right.X + dot.Body.Right - DownloadDot.Room(35, 8).Width) < .001 && right.Width == dot.Body.Width);
        dot.Shot(.42, false, 0, 1L << 30, 0);
        var born = dot.Pose();
        dot.Shot(.42, false, 0, 1L << 30);
        Check("nasce dentro da ilha como gota, assenta ao lado e se abre", born is (-35, _, 0, 0) && dot.Pose() is (8, _, 1, 1));
        dot.Shot(1, true, 0, 1L << 30, DownloadDot.Leave, true);
        Check("volta inteira para dentro da ilha", dot.Pose().Gap <= -34.9 && dot.Pose().Shown == 0 && dot.Pose().Open == 0);
        dot.Halt(); dot.Forget();
        dot.Set(.4, 400, 1000, false, false, true);
        double first = dot.Level;
        dot.Set(null, 0, 0, true, false, true);
        Check("o anel mostra o andamento e termina cheio", first == .4 && dot.Level == 1 && dot.Said == "");
        dot.Set(.1, 100, 1000, false, false, true);
        Check("outro download recomeça do valor dele", dot.Level == .1);
        double narrow = dot.Wide;
        bool still = true;
        foreach (long mb in new[] { 1, 9, 10, 99, 100, 512, 899 }) { dot.Set(mb / 1024d, mb << 20, 1L << 30, false, false, true); if (mb == 1) narrow = dot.Wide; still &= dot.Wide == narrow; }
        Check("a largura não treme enquanto os números sobem", still);
        Check("tamanhos curtos", DownloadDot.Amount(1_048_576_000, false) == "1 GB" && DownloadDot.Amount(1L << 30, true) == "1,0 GB" && DownloadDot.Amount(1_288_490_189, false) == "1,2 GB"
            && DownloadDot.Amount(88_300_000, true) == "84 MB" && DownloadDot.Amount(5_400_000, true) == "5,1 MB" && DownloadDot.Amount(300, true) == "0 KB");
        var ring = new Rect(0, 0, 110, 30);
        bool whole = true;
        for (double at = 0; at < 1; at += .05)
            for (double part = .01; part < 1; part += .07)
            {
                var piece = PathGeometry.CreateFromGeometry(DownloadDot.Arc(ring, at, part)).Clone();
                foreach (var figure in piece.Figures) figure.IsFilled = true;      // a medida ignora traços sem preenchimento
                double length = 0;
                var flat = piece.GetFlattenedPathGeometry(.001, ToleranceType.Absolute);
                foreach (var figure in flat.Figures)
                {
                    var from = figure.StartPoint;
                    foreach (var segment in figure.Segments) foreach (var to in segment is PolyLineSegment many ? (IEnumerable<Point>)many.Points : new[] { ((LineSegment)segment).Point }) { length += (to - from).Length; from = to; }
                }
                bool same = Math.Abs(length - part * (160 + 30 * Math.PI)) < .5 && Rect.Inflate(ring, .05, .05).Contains(flat.Bounds);
                if (!same && whole) Console.WriteLine($"  borda {at:0.00} + {part:0.00}: {length:0.00} de {part * (160 + 30 * Math.PI):0.00}, {flat.Bounds}");
                whole &= same;
            }
        Check("a borda anda na medida certa em volta da cápsula", whole);
        dot.Halt();
    }

    static void SettingsMigrationTests()
    {
        Console.WriteLine("ajustes: migração real do settings.json");
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string dir = TempDir(), file = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        Settings.Ephemeral = true;   // migrações em memória: o pipeline real lê o arquivo, mas não agenda gravação
        Settings.DataDir = dir;
        try
        {
            void WriteJson(AppSettings s)
            {
                File.WriteAllText(file, JsonSerializer.Serialize(s, Settings.JsonOpt));
                File.Delete(file + ".bak");
                File.Delete(Path.Combine(dir, "settings.bad.json"));
                AtomicFile.Reset();
            }
            void LoadSettings(AppSettings s) { WriteJson(s); Settings.Load(); }

            LoadSettings(new AppSettings { SettingsVersion = 0, ExpandOnClick = true, ExpandOnHover = true });
            Check("v0: ExpandOnClick desliga o hover", Settings.Current.ExpandOnClick && !Settings.Current.ExpandOnHover);
            Check("v0: defaults novos aplicados (660×240, flutuante, mídia ligada, versão 9)",
                Settings.Current.SettingsVersion == 9 && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240
                && Settings.Current.Style == IslandStyle.Floating && Settings.Current.IsOn("media"));
            LoadSettings(new AppSettings { SettingsVersion = 0, ExpandOnClick = false, ExpandOnHover = false });
            Check("v0: sem clique nem hover religa o clique", Settings.Current.ExpandOnClick && !Settings.Current.ExpandOnHover);

            foreach (int version in new[] { 1, 2 })
            {
                LoadSettings(new AppSettings { SettingsVersion = version, HomeOrder = new() { "agenda" }, Modules = new() { ["media"] = false } });
                Check($"v{version}: HomeOrder é resetada para a ordem padrão dos cartões",
                    Settings.Current.HomeOrder.SequenceEqual(HomeWidgets.All.Select(w => w.Id)));
                Check($"v{version}: RepairMedia religa a mídia e a versão passa de 5",
                    Settings.Current.SettingsVersion == 9 && Settings.Current.Modules.TryGetValue("media", out var mediaOn) && mediaOn);
            }

            LoadSettings(new AppSettings { SettingsVersion = 3, Style = IslandStyle.Classic, ExpandedWidth = 500, ExpandedHeight = 350 });
            Check("v3: sem tamanho manual adota o formato flutuante", Settings.Current.Style == IslandStyle.Floating);
            // O passo v4 sobe a altura para 430, mas os passos v7 e v9 em seguida normalizam para 660×240 quando !ManualSize.
            Check("v3: passo v4 é seguido pelo padrão 660×240",
                Settings.Current.SettingsVersion == 9 && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240);

            foreach (int version in new[] { 4, 5, 6 })
            {
                LoadSettings(new AppSettings { SettingsVersion = version, ManualSize = false, ExpandedWidth = 700, ExpandedHeight = 450 });
                Check($"v{version}: sem tamanho manual normaliza para 660×240",
                    Settings.Current.SettingsVersion == 9 && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240);
            }

            foreach (int version in new[] { 3, 4, 5, 6 })
            {
                LoadSettings(new AppSettings { SettingsVersion = version, ManualSize = true, Style = IslandStyle.Classic, ExpandedWidth = 500, ExpandedHeight = 200 });
                Check($"v{version}: com ManualSize preserva tamanho e estilo escolhidos",
                    Settings.Current.ManualSize && Settings.Current.Style == IslandStyle.Classic
                    && Settings.Current.ExpandedWidth == 500 && Settings.Current.ExpandedHeight == 200 && Settings.Current.SettingsVersion == 9);
            }

            LoadSettings(new AppSettings { SettingsVersion = 8, ManualSize = false, ExpandedWidth = 738, ExpandedHeight = 440 });
            Check("v9: quem usa o controle proporcional volta ao padrão compacto uma vez",
                Settings.Current.SettingsVersion == 9 && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240);
            LoadSettings(new AppSettings { SettingsVersion = 9, ManualSize = false, ExpandedWidth = 726, ExpandedHeight = 440 });
            Check("proporcional: a altura fora da proporção não sobrevive à abertura",
                Math.Abs(Settings.Current.ExpandedWidth - 726) < 1e-6 && Math.Abs(Settings.Current.ExpandedHeight - 264) < 1e-6,
                $"{Settings.Current.ExpandedWidth}×{Settings.Current.ExpandedHeight}");
            LoadSettings(new AppSettings { SettingsVersion = 9, ManualSize = false, ExpandedWidth = 100, ExpandedHeight = 100 });
            Check("proporcional: piso de 86% da largura e 240 de altura",
                Math.Abs(Settings.Current.ExpandedWidth - AppSettings.DefaultExpandedWidth * AppSettings.MinScale) < 1e-6
                && Settings.Current.ExpandedHeight == Placement.ManualMinHeight,
                $"{Settings.Current.ExpandedWidth}×{Settings.Current.ExpandedHeight}");
            LoadSettings(new AppSettings { SettingsVersion = 9, ManualSize = false, ExpandedWidth = 900, ExpandedHeight = 520 });
            Check("proporcional: teto de 118%", Math.Abs(Settings.Current.ExpandedWidth - AppSettings.DefaultExpandedWidth * AppSettings.MaxScale) < 1e-6);

            int screens = System.Windows.Forms.Screen.AllScreens.Length;
            LoadSettings(new AppSettings { SettingsVersion = 7, ToggleHotkey = "Ctrl+Alt+Space" });
            Check("v8: o atalho padrão antigo vira Ctrl+Alt+E", Settings.Current.ToggleHotkey == "Ctrl+Alt+E" && Settings.Current.SettingsVersion == 9);
            LoadSettings(new AppSettings { SettingsVersion = 7, ToggleHotkey = "Ctrl+Alt+J" });
            Check("v8: atalho escolhido pelo usuário fica", Settings.Current.ToggleHotkey == "Ctrl+Alt+J");
            LoadSettings(new AppSettings { SettingsVersion = 7, ToggleHotkey = "Ctrl+Alt+Space", OrbHotkey = "Ctrl+Alt+E" });
            Check("v8: não repete um atalho já dado ao Orb", Settings.Current.ToggleHotkey == "Ctrl+Alt+Space");
            LoadSettings(new AppSettings { SettingsVersion = 8, ToggleHotkey = "Ctrl+Alt+Space" });
            Check("v8: quem voltar para Ctrl+Alt+Espaço depois mantém", Settings.Current.ToggleHotkey == "Ctrl+Alt+Space");
            LoadSettings(new AppSettings { SettingsVersion = 7, Monitor = 999 });
            Check("monitor fora da faixa é limitado ao último disponível", Settings.Current.Monitor == Math.Max(0, screens - 1), $"{Settings.Current.Monitor} de {screens}");
            LoadSettings(new AppSettings { SettingsVersion = 7, Monitor = -5 });
            Check("monitor negativo é trazido para o primeiro", Settings.Current.Monitor == 0);

            LoadSettings(new AppSettings { SettingsVersion = 5, Modules = new() { ["media"] = false } });
            Check("v5: escolha de mídia desligada é preservada", !Settings.Current.IsOn("media") && Settings.Current.SettingsVersion == 9);

            LoadSettings(new AppSettings
            {
                SettingsVersion = 7,
                NavOrder = new() { "media", "desconhecido", "media", "home" },
                HomeOrder = new() { "battery", "nao-existe", "battery", "clock" },
                CardOrder = new() { ["home"] = new() { "home.battery", "home.clock" } }
            });
            var nav = Settings.Current.NavOrder;
            Check("NavOrder filtra desconhecidos e duplicados e completa os módulos",
                nav.Count == Modules.All.Length && nav.Distinct().Count() == nav.Count && nav.All(id => Modules.All.Any(m => m.Id == id))
                && nav.Take(2).SequenceEqual(new[] { "media", "home" }), string.Join(",", nav));
            var home = Settings.Current.HomeOrder;
            Check("HomeOrder filtra desconhecidos e duplicados e completa os cartões",
                home.Count == HomeWidgets.All.Length && home.Distinct().Count() == home.Count && home.All(id => HomeWidgets.All.Any(w => w.Id == id))
                && home.Take(2).SequenceEqual(new[] { "battery", "clock" }), string.Join(",", home));
            Check("CardOrder[\"home\"] é sincronizado com a HomeOrder normalizada",
                Settings.Current.CardOrder.TryGetValue("home", out var grade) && grade.SequenceEqual(home.Select(id => "home." + id)),
                grade == null ? "ausente" : string.Join(",", grade));

            // Modo seguro: arquivo corrompido vira settings.bad.json e o app abre dos padrões (com gravação real habilitada).
            Settings.Ephemeral = false;
            string corrupt = "{\"BannerSeconds\": 99, \"City\": \"Cidade Quebrada\"";
            File.WriteAllText(file, corrupt);
            File.Delete(file + ".bak");
            File.Delete(Path.Combine(dir, "settings.bad.json"));
            AtomicFile.Reset();
            bool safeThrew = false;
            try { Settings.Load(safe: true); }
            catch { safeThrew = true; }
            Settings.Ephemeral = true;   // cancela a gravação adiada dos padrões
            Check("modo seguro abre sem lançar", !safeThrew);
            Check("modo seguro preserva o arquivo original em settings.bad.json",
                File.Exists(Path.Combine(dir, "settings.bad.json")) && File.ReadAllText(Path.Combine(dir, "settings.bad.json")) == corrupt);
            Check("modo seguro começa dos padrões",
                Settings.Current.BannerSeconds == 4 && Settings.Current.City == "São Paulo" && !Settings.Current.ManualSize
                && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240);

            // Reset: apaga o arquivo e volta aos padrões.
            Settings.Ephemeral = false;
            WriteJson(new AppSettings
            {
                SettingsVersion = 7, ManualSize = true, Style = IslandStyle.Classic, ExpandedWidth = 500, ExpandedHeight = 400,
                BannerSeconds = 17, City = "Cidade de Teste"
            });
            Settings.Load();
            Check("configuração personalizada carregada antes do Reset",
                Settings.Current.BannerSeconds == 17 && Settings.Current.City == "Cidade de Teste"
                && Settings.Current.ManualSize && Settings.Current.ExpandedWidth == 500);
            var beforeReset = Settings.Current;
            Settings.Reset();
            Settings.Ephemeral = true;   // cancela a gravação adiada dos padrões
            Check("Reset substitui a instância e restaura os padrões",
                !ReferenceEquals(Settings.Current, beforeReset) && Settings.Current.BannerSeconds == 4
                && Settings.Current.City == "São Paulo" && !Settings.Current.ManualSize
                && Settings.Current.ExpandedWidth == 660 && Settings.Current.ExpandedHeight == 240
                && Settings.Current.Style == IslandStyle.Floating && Settings.Current.SettingsVersion == 9);
        }
        finally
        {
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Settings.Ephemeral = previousEphemeral;
            AtomicFile.Reset();
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static void SettingsSearchTests()
    {
        Console.WriteLine("ajustes: busca");
        var all = new[]
        {
            new SettingEntry("aparencia", "Aparência", "Vidro", "Opacidade", "Peso do vidro", "transparência"),
            new SettingEntry("movimento", "Movimento", "Animações", "Animações", "Liga as molas", "mola"),
            new SettingEntry("midia", "Mídia e som", "Sons", "Sons das notificações", "", "volume áudio"),
            new SettingEntry("midia", "Mídia e som", "Sons", "Volume", "Volume do som das notificações"),
            new SettingEntry("geral", "Geral", "Inicialização", "Ícone na bandeja", "Perto do relógio", "")
        };
        string Titles(string q, int max = 12) => string.Join("|", SettingsSearch.Find(q, all, max).Select(e => e.Title));
        Check("busca ignora acento e maiúsculas", Titles("ANIMACOES") == "Animações" && Titles("ícone") == "Ícone na bandeja" && Titles("icone") == "Ícone na bandeja");
        Check("busca exige todas as palavras", Titles("sons notificacoes") == "Sons das notificações|Volume" && Titles("sons bandeja") == "", Titles("sons notificacoes"));
        Check("título vem antes de palavras-chave", Titles("volume") == "Volume|Sons das notificações", Titles("volume"));
        Check("palavras-chave vêm antes da ajuda", Titles("mola") == "Animações" && Titles("transparencia") == "Opacidade");
        Check("começo de palavra vem antes do meio", string.Join("|", SettingsSearch.Find("ban", new[]
            { new SettingEntry("p", "P", "S", "Urbano"), new SettingEntry("p", "P", "S", "Banner") }).Select(e => e.Title)) == "Banner|Urbano");
        Check("palavra inteira na palavra-chave vem antes de começo no título", string.Join("|", SettingsSearch.Find("som", new[]
            { new SettingEntry("p", "P", "S", "Sombra externa"), new SettingEntry("p", "P", "S", "Volume", "", "som áudio") }).Select(e => e.Title)) == "Volume|Sombra externa");
        Check("empate fica na ordem original e max corta", Titles("sons") == "Sons das notificações|Volume" && Titles("sons", 1) == "Sons das notificações", Titles("sons"));
        Check("consulta vazia não devolve nada", Titles("") == "" && Titles("   ") == "" && Titles("—") == "");
    }

    static void HotkeyTests()
    {
        Console.WriteLine("ajustes: atalhos");
        var mods = System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt;
        var keys = new List<System.Windows.Input.Key>
        {
            System.Windows.Input.Key.Space, System.Windows.Input.Key.Left, System.Windows.Input.Key.Right, System.Windows.Input.Key.Up,
            System.Windows.Input.Key.Down, System.Windows.Input.Key.OemComma, System.Windows.Input.Key.OemPlus, System.Windows.Input.Key.OemQuestion,
            System.Windows.Input.Key.Oem1, System.Windows.Input.Key.Return, System.Windows.Input.Key.PageDown
        };
        void Range(System.Windows.Input.Key from, System.Windows.Input.Key to) { for (var k = from; k <= to; k++) keys.Add(k); }
        Range(System.Windows.Input.Key.D0, System.Windows.Input.Key.D9);
        Range(System.Windows.Input.Key.A, System.Windows.Input.Key.Z);
        Range(System.Windows.Input.Key.F1, System.Windows.Input.Key.F24);
        Range(System.Windows.Input.Key.NumPad0, System.Windows.Input.Key.NumPad9);
        var broken = keys.Where(k => !Native.TryParseHotkey(Hotkeys.Format(mods, k), out var m, out var vk) || m != 3
            || vk != (uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(k)).ToList();
        Check("Format volta igual pelo TryParseHotkey", broken.Count == 0, string.Join(",", broken));
        Check("Format escreve os modificadores em ordem e o dígito solto",
            Hotkeys.Format(mods, System.Windows.Input.Key.Space) == "Ctrl+Alt+Space"
            && Hotkeys.Format(System.Windows.Input.ModifierKeys.Windows | System.Windows.Input.ModifierKeys.Shift, System.Windows.Input.Key.D5) == "Shift+Win+5");
        Check("Format recusa sem modificador ou sem tecla",
            Hotkeys.Format(System.Windows.Input.ModifierKeys.None, System.Windows.Input.Key.A) == ""
            && Hotkeys.Format(mods, System.Windows.Input.Key.LeftCtrl) == "" && Hotkeys.Format(mods, System.Windows.Input.Key.System) == ""
            && Hotkeys.Format(mods, System.Windows.Input.Key.None) == "");
        Check("Ctrl+5 é a tecla 5, não o valor 5 do enum", Native.TryParseHotkey("Ctrl+5", out _, out var five) && five == 0x35, five.ToString());
        foreach (var text in new[] { null, "", "5", "A", "Ctrl", "Ctrl+53", "Ctrl+A+B", "Ctrl+LeftShift", "Ctrl+None", "Ctrl+Foo", "Ctrl+A,B", "Ctrl+-1" })
            Check($"atalho inválido recusado: {text ?? "null"}", !Native.TryParseHotkey(text!, out _, out _));

        var calls = 0;
        bool Ok(uint m, uint vk) { calls++; return true; }
        Hotkeys.Clear();
        Check("sem ilha o estado é desconhecido", Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Unknown);
        Hotkeys.Register(Hotkeys.Toggle, "Ctrl+Alt+Space", true, Ok);
        Hotkeys.Register(Hotkeys.Capture, "Alt+Ctrl+Space", true, Ok);
        Check("o segundo atalho igual fica repetido", Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Active
            && Hotkeys.StateOf(Hotkeys.Capture) == HotkeyState.Repeated && calls == 1);
        Hotkeys.Clear();
        Check("os atalhos fixos são Ctrl+Alt+Home e Ctrl+Shift+M",
            Native.TryParseHotkey(Hotkeys.Rescue, out uint rescueMod, out uint rescueKey) && (rescueMod, rescueKey) == (3u, 0x24u)
            && Native.TryParseHotkey(Hotkeys.Stats, out uint statsMod, out uint statsKey) && (statsMod, statsKey) == (6u, 0x4Du));
        Hotkeys.Keep(rescueMod, rescueKey);
        Hotkeys.Register(Hotkeys.Toggle, "Ctrl+Alt+Home", true, Ok);
        Check("atalho igual a um fixo da ilha fica repetido", Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Repeated);
        Check("combinações do sistema e Shift com letra não viram atalho",
            Hotkeys.Format(System.Windows.Input.ModifierKeys.Alt, System.Windows.Input.Key.F4) == ""
            && Hotkeys.Format(System.Windows.Input.ModifierKeys.Alt, System.Windows.Input.Key.Space) == ""
            && Hotkeys.Format(System.Windows.Input.ModifierKeys.Shift, System.Windows.Input.Key.D) == ""
            && Hotkeys.Format(System.Windows.Input.ModifierKeys.Shift, System.Windows.Input.Key.F9) == "Shift+F9");
        Hotkeys.Clear();
        Hotkeys.Register(Hotkeys.Toggle, "", true, Ok);
        Hotkeys.Register(Hotkeys.Orb, "Ctrl+Alt+D", false, Ok);
        Hotkeys.Register(Hotkeys.Capture, "Ctrl+Alt+N", true, (_, _) => false);
        Check("vazio, módulo desligado e recusa do Windows", Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Off
            && Hotkeys.StateOf(Hotkeys.Orb) == HotkeyState.ModuleOff && Hotkeys.StateOf(Hotkeys.Capture) == HotkeyState.Busy);
        Hotkeys.Register(Hotkeys.Toggle, "Ctrl+", true, Ok);
        Check("texto sem tecla fica inválido", Hotkeys.StateOf(Hotkeys.Toggle) == HotkeyState.Invalid);
        Hotkeys.Clear();
    }

    static void ResetKeepsVersionsTests()
    {
        string now = UpdateService.CurrentText;
        Check("bolinha de novidade: só para quem atualizou", News.IsUnread("4.4.0", now) && !News.IsUnread(now, now) && !News.IsUnread("99.0.0", now) && !News.IsUnread("", now));
        Check("versão sem texto publicado não acende a bolinha", !News.IsUnread("4.4.0", "4.4.7"));
        Check("quem instala agora começa em dia; quem vem de antes vê", News.Baseline("", "", "4.6.0") == "4.6.0" && News.Baseline("", "4.5.0", "4.6.0") == "4.5.0" && News.Baseline("4.4.0", "4.5.0", "4.6.0") == "4.4.0");

        Console.WriteLine("ajustes: Reset mantém o histórico de versões");
        bool previousEphemeral = Settings.Ephemeral;
        try
        {
            Settings.Ephemeral = true;
            Settings.Reset();
            var s = Settings.Current;
            (s.LastRunVersion, s.PreviousVersion, s.UpdateHoldVersion, s.UpdateNotifiedTag, s.BannerSeconds) = ("4.1.0", "4.2.0", "4.2.0", "4.2.0", 17);
            s.NewsSeen = "4.4.0";
            Check("há novidade e o aviso ainda não saiu", News.Unread && News.ToTell);
            News.Told();
            Check("o aviso sai uma vez só; a bolinha fica", News.Unread && !News.ToTell);
            Settings.Reset();
            Check("Reset não reacende o aviso nem apaga a bolinha", News.Unread && !News.ToTell);
            int rang = 0;
            Action ring = () => rang++;
            News.Changed += ring;
            News.Read(); News.Read();
            News.Changed -= ring;
            Check("abrir Novidades apaga a bolinha, uma vez", !News.Unread && rang == 1 && Settings.Current.NewsSeen == now);
            (s = Settings.Current).BannerSeconds = 17;
            Settings.Reset();
            var after = Settings.Current;
            Check("Reset volta as preferências e preserva as versões", after.BannerSeconds == 4 && after.LastRunVersion == "4.1.0"
                && after.PreviousVersion == "4.2.0" && after.UpdateHoldVersion == "4.2.0" && after.UpdateNotifiedTag == "4.2.0");
            Settings.Reset();
        }
        finally { Settings.Ephemeral = previousEphemeral; }
    }

    static void CityNameTests()
    {
        Console.WriteLine("ajustes: cidade");
        string city = Settings.Current.City;
        Check("nome de cidade vazio é não encontrado, sem rede e sem gravar",
            WeatherService.SetCityAsync("   ") is { IsCompletedSuccessfully: true, Result: CityResult.NotFound } && Settings.Current.City == city);
    }

    static void SettingsWindowTests()
    {
        Console.WriteLine("ajustes: janela (páginas, busca, nomes e inscrições)");
        if (Application.Current == null) _ = new Application();
        bool previousEphemeral = Settings.Ephemeral;
        var shutdown = Application.Current!.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Settings.Ephemeral = true;
        SettingsWindow? window = null;
        try
        {
            static Delegate[] Subscribers(string name) => ((Delegate?)typeof(Settings)
                .GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null))
                ?.GetInvocationList() ?? Array.Empty<Delegate>();
            static void Pump() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var kindBefore = Subscribers("ChangedKind");

            window = new SettingsWindow
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000,
                ShowInTaskbar = false, ShowActivated = false
            };
            window.Show();
            var unnamed = new List<string>();
            void Walk(DependencyObject node, string page)
            {
                if (node is System.Windows.UIElement { IsVisible: true, Focusable: true } element
                    && element is not (ScrollViewer or Window) && System.Windows.Input.KeyboardNavigation.GetIsTabStop(element)
                    && (element as FrameworkElement)?.TemplatedParent is not Control)
                {
                    var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element);
                    if (string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(element))
                        && string.IsNullOrWhiteSpace(peer?.GetName())
                        && System.Windows.Automation.AutomationProperties.GetLabeledBy(element) == null)
                        unnamed.Add(page + ":" + element.GetType().Name);
                }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i), page);
            }
            foreach (var page in SettingsWindow.PageIds)
            {
                window.SelectPageForShot(page);
                window.UpdateLayout();
                Pump();
                Walk(window, page);
                if (page is not ("novidades" or "orb")) continue;
                static OrbPortrait? Eyes(DependencyObject node)
                {
                    if (node is OrbPortrait found) return found;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) if (Eyes(VisualTreeHelper.GetChild(node, i)) is { } inside) return inside;
                    return null;
                }
                var eyes = Eyes(window);
                bool rests = false;
                for (int i = 0; i < 80 && !rests && eyes != null; i++) rests = !eyes.Step(.1);
                Check($"os olhos da página {page} param de pedir quadros", rests);
            }
            var index = window.IndexForTest();
            Check("há páginas e o índice da busca", SettingsWindow.PageIds.Length > 0 && index.Count > 0);
            Check("todo item do índice tem página válida e título",
                index.All(e => SettingsWindow.PageIds.Contains(e.Page) && !string.IsNullOrWhiteSpace(e.PageTitle) && !string.IsNullOrWhiteSpace(e.Title)));
            var repeated = index.GroupBy(e => (e.Page, e.Section, e.Title)).Where(g => g.Count() > 1).Select(g => $"{g.Key.Page}/{g.Key.Title}").ToList();
            Check("os destaques que apontam para um ajuste o encontram", Changelog.All.SelectMany(r => r.Highlights).Where(h => h.Go.Contains('/'))
                .All(h => index.Any(e => e.Page == h.Go.Split('/')[0] && e.Title == h.Go.Split('/')[1])));
            Check("índice sem duplicata", repeated.Count == 0, string.Join(", ", repeated));
            window.SelectPageForShot("novidades");
            window.UpdateLayout();
            Pump();
            static IEnumerable<T> Inside<T>(DependencyObject node) where T : DependencyObject =>
                Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node)).Select(i => VisualTreeHelper.GetChild(node, i)).SelectMany(c => (c is T hit ? new[] { hit } : Array.Empty<T>()).Concat(Inside<T>(c)));
            Button? See(string verb) => Inside<Button>(window).FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b).StartsWith(verb + " versão"));
            bool Shows(Release r) => Inside<TextBlock>(window).Any(t => t.IsVisible && t.Text == r.News[0]);
            void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); window.UpdateLayout(); }
            var picker = Inside<Dropdown>(window).Single();
            Check("Novidades: sem escolha, não há Ver", picker.Selected == -1 && See("Ver") == null);
            picker.Choose(2); window.UpdateLayout();
            Check("Novidades: escolher mostra o Ver, ainda fechado", See("Ver") != null && !Shows(Changelog.All[2]));
            Click(See("Ver")!);
            Check("Novidades: Ver abre o que mudou na versão escolhida", Shows(Changelog.All[2]) && See("Fechar") != null);
            picker.Choose(3); window.UpdateLayout();
            Check("Novidades: com uma aberta, escolher outra troca o conteúdo", Shows(Changelog.All[3]) && !Shows(Changelog.All[2]));
            Click(See("Fechar")!);
            Check("Novidades: Fechar esconde de novo", !Shows(Changelog.All[3]) && See("Ver") != null);
            Check("todo controle focável tem nome acessível", unnamed.Count == 0, string.Join(", ", unnamed.Distinct()));

            window.Close();
            window = null;
            Pump();
            var left = Subscribers("ChangedKind").Except(kindBefore).Select(d => d.Target?.GetType().Name + "." + d.Method.Name).ToList();
            Check("fechar os Ajustes solta as inscrições", left.Count == 0, string.Join(", ", left));
        }
        catch (Exception ex) { Check("janela de Ajustes abre e percorre as páginas", false, ex.ToString()); }
        finally
        {
            window?.Close();
            Application.Current.ShutdownMode = shutdown;
            Settings.Ephemeral = previousEphemeral;
        }
    }

    static void SettingsSubscriberTests()
    {
        Console.WriteLine("ajustes: falha de um assinante não cala os demais");
        bool previousEphemeral = Settings.Ephemeral;
        Settings.Ephemeral = true;
        Diagnostics.Clear();
        int changed = 0, kind = 0;
        Action faulty = () => throw new InvalidOperationException("assinante com defeito");
        Action healthy = () => changed++;
        Action<SettingsChange> faultyKind = _ => throw new InvalidOperationException("assinante tipado com defeito");
        Action<SettingsChange> healthyKind = k => { if (k == SettingsChange.Behavior) kind++; };
        Settings.Changed += faulty;
        Settings.Changed += healthy;
        Settings.ChangedKind += faultyKind;
        Settings.ChangedKind += healthyKind;
        try
        {
            Settings.Apply(SettingsChange.Behavior);
            Check("assinante de Changed que lança não impede o seguinte", changed == 1);
            Check("assinante de ChangedKind que lança não impede o seguinte", kind == 1);
            Check("as duas falhas de assinante entram no Diagnóstico", Diagnostics.Errors == 2, $"erros {Diagnostics.Errors}");
        }
        finally
        {
            Settings.Changed -= faulty;
            Settings.Changed -= healthy;
            Settings.ChangedKind -= faultyKind;
            Settings.ChangedKind -= healthyKind;
            Diagnostics.Clear();
            Settings.Ephemeral = previousEphemeral;
        }
    }

    static void LoadToolSessionTests()
    {
        Console.WriteLine("ajustes: sessão de ferramenta isolada");
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string root = TempDir(), source = Path.Combine(root, "origem"), isolated = Path.Combine(root, "isolado");
        Directory.CreateDirectory(source);
        try
        {
            string settingsPath = Path.Combine(source, "settings.json"), notesPath = Path.Combine(source, "notes.json");
            string originalSettings = JsonSerializer.Serialize(new AppSettings { SettingsVersion = 5, Latitude = 42.125 }, Settings.JsonOpt);
            File.WriteAllText(settingsPath, originalSettings);
            File.WriteAllText(notesPath, OldNotes);
            Settings.DataDir = source;
            Settings.Ephemeral = false;

            Settings.LoadToolSession(isolated);

            Check("sessão carrega ajustes da origem e usa pasta efêmera", Settings.Ephemeral
                && Settings.DataDir == isolated && Directory.Exists(isolated) && Settings.Current.Latitude == 42.125);
            var notes = new JsonStore<List<Note>>("notes");
            Check("store da ferramenta começa vazio mesmo com notas na origem", notes.Data.Count == 0);
            notes.Data.Add(new Note { Text = "nota temporária" });
            notes.Save();
            Settings.Current.Latitude = 0;
            Settings.Save();
            Settings.FlushAll();
            Check("sessão efêmera não grava ajustes nem stores", !Directory.EnumerateFileSystemEntries(isolated).Any());
            Check("preserva conteúdo dos ajustes e do store original", File.ReadAllText(settingsPath) == originalSettings
                && File.ReadAllText(notesPath) == OldNotes);
        }
        finally
        {
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Settings.Ephemeral = previousEphemeral;
            Directory.Delete(root, true);
        }
    }

    static void ClaudeHooksTests()
    {
        Console.WriteLine("conexão com o Claude Code");
        const string exe = @"C:\Apps\TzOrbity.exe";
        const string mine = """
            {
              "model": "opus",
              "permissions": { "allow": ["Bash(git *)"] },
              "hooks": {
                "Stop": [ { "hooks": [ { "type": "command", "command": "meu-script.sh" } ] } ],
                "PostToolUse": [ { "matcher": "Edit", "hooks": [ { "type": "command", "command": "formatar.sh" } ] } ]
              }
            }
            """;
        string on = AgentHooks.Claude.Merge(mine, exe), off = AgentHooks.Claude.Merge(on, null);
        Check("conectar preserva o que já existe no settings.json", on.Contains("meu-script.sh") && on.Contains("formatar.sh")
            && on.Contains("Bash(git *)") && on.Contains("opus") && on.Contains("permissão"));
        Check("conectar duas vezes não duplica os hooks", AgentHooks.Claude.Merge(on, exe) == on);
        Check("trocar de executável substitui o antigo", !AgentHooks.Claude.Merge(on, @"D:\Nova\TzOrbity.exe").Contains("Apps"));
        Check("desconectar devolve o arquivo ao que era", System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(off), System.Text.Json.Nodes.JsonNode.Parse(mine)) && AgentHooks.Claude.Merge(mine, null) == mine);
        Check("sem arquivo cria só os hooks, e desconectar os tira", AgentHooks.Claude.IsConnected(AgentHooks.Claude.Merge("", exe), _ => true)
            && AgentHooks.Claude.Merge(AgentHooks.Claude.Merge("", exe), null) == "{}");
        Check("conectado só com os dois hooks e o executável no lugar", AgentHooks.Claude.IsConnected(on, _ => true) && !AgentHooks.Claude.IsConnected(on, _ => false)
            && !AgentHooks.Claude.IsConnected(mine, _ => true) && !AgentHooks.Claude.IsConnected(off, _ => true));
        foreach (string name in Rebrand.OldNames)
        {
            string byHand = """{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"\"C:\\x\\NOME.exe\" --agent claude --state done"}]}]}}""".Replace("NOME", name);
            Check($"hook feito à mão com o nome {name} é trocado, não repetido", !AgentHooks.Claude.Merge(byHand, exe).Contains(name + ".exe"));
            Check($"hook gravado pela versão {name} é trocado", !AgentHooks.Claude.Merge(AgentHooks.Claude.Merge(mine, $@"C:\x\{name}.exe"), exe).Contains(name + ".exe"));
        }

        const string theirs = """{"hooks":{"UserPromptSubmit":[{"hooks":[{"type":"command","command":"C:/x/TzOrbity.exe --agent claude --state working"}]}],"Stop":[{"hooks":[{"type":"command","command":"meu.sh && C:/x/TzOrbity.exe --agent claude --state done"}]}]}}""";
        string kept = AgentHooks.Claude.Merge(theirs, exe);
        Check("comando composto e outros eventos continuam com o dono", kept.Contains("meu.sh") && kept.Contains("--state working")
            && AgentHooks.Claude.Merge(theirs, null) == theirs);

        string dir = TempDir(), path = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        try
        {
            Check("arquivo: conecta, desconecta e guarda a cópia anterior", AgentHooks.Claude.Set(path, null) == null && !File.Exists(path)
                && AgentHooks.Claude.Set(path, Environment.ProcessPath!.Replace(Path.GetFileName(Environment.ProcessPath!), "TzOrbity.exe")) == null
                && File.ReadAllText(path).Contains("needs_input") && AgentHooks.Claude.Set(path, null) == null && !AgentHooks.Claude.Connected(path)
                && File.ReadAllText(path + ".tzorbity.bak").Contains("needs_input"));
            File.WriteAllText(path, "{ quebrado");
            string? why = AgentHooks.Claude.Set(path, exe);
            File.WriteAllText(path + "2", "{\"hooks\": []}");
            File.WriteAllText(path + "3", "{\"hooks\": {}, \"hooks\": {}}");
            Check("chave repetida não derruba os Ajustes", !AgentHooks.Claude.Connected(path + "3") && AgentHooks.Claude.Set(path + "3", exe) != null);
            Check("arquivo que a ilha não entende fica intacto", why != null && File.ReadAllText(path) == "{ quebrado"
                && AgentHooks.Claude.Set(path + "2", exe) != null && File.ReadAllText(path + "2") == "{\"hooks\": []}"
                && Directory.GetFiles(dir, "*.tmp").Length == 0);
        }
        finally { Directory.Delete(dir, true); }
    }

    static void AgentHooksTests()
    {
        Console.WriteLine("conexão com Codex e Cursor");
        const string exe = @"C:\Apps\TzOrbity.exe", odd = @"C:\Users\Ana D'Ávila & Cia\TzOrbity.exe";
        var codex = AgentHooks.Codex;
        var cursor = AgentHooks.Cursor;
        const string codexMine = """{"description":"meus","hooks":{"Stop":[{"hooks":[{"type":"command","command":"meu.cmd"}]}],"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"ver.cmd"}]}]}}""";
        const string cursorMine = """{"version":1,"hooks":{"stop":[{"command":"./meu.ps1"}],"afterFileEdit":[{"command":"./format.ps1"}]}}""";
        foreach (var (agent, mine) in new[] { (codex, codexMine), (cursor, cursorMine) })
        {
            string on = agent.Merge(mine, exe);
            Check($"{agent.Name}: conectar preserva o que existe e não duplica", on.Contains("meu.") && on.Contains(mine == codexMine ? "ver.cmd" : "format.ps1") && agent.Merge(on, exe) == on);
            Check($"{agent.Name}: desconectar devolve o arquivo ao que era", System.Text.Json.Nodes.JsonNode.DeepEquals(
                System.Text.Json.Nodes.JsonNode.Parse(agent.Merge(on, null)), System.Text.Json.Nodes.JsonNode.Parse(mine)) && agent.Merge(mine, null) == mine);
            Check($"{agent.Name}: conectado só com todos os avisos e o executável no lugar", agent.IsConnected(on, p => p == exe) && !agent.IsConnected(on, _ => false)
                && !agent.IsConnected(mine, _ => true));
            string strange = agent.Merge(mine, odd);
            Check($"{agent.Name}: caminho com espaço, apóstrofo e & é reconhecido de volta", agent.IsConnected(strange, p => p == odd) && agent.Merge(strange, exe) == on);
            Check($"{agent.Name}: não mexe no hook de outro agente", agent.Merge(AgentHooks.Claude.Merge("", exe), null) == AgentHooks.Claude.Merge("", exe));
        }
        Check("Cursor: arquivo novo leva a versão que ele exige", cursor.Merge("", exe).Contains("\"version\": 1") && !cursor.Merge("", exe).Contains("matcher"));

        // A aprovação do Codex, como ele a grava: aspas simples (barras normais) ou duplas (barras dobradas).
        const string at = @"C:\Users\Ana\.codex\hooks.json";
        string hooks = codex.Merge(codexMine, exe);
        string Trust(char quote, params string[] keys) => string.Concat(keys.Select(k =>
            $"[hooks.state.{quote}{(quote == '"' ? at.Replace(@"\", @"\\") : at)}:{k}{quote}]\ntrusted_hash = \"sha256:00\"\n\n"));
        string[] all = { "user_prompt_submit:0:0", "permission_request:0:0", "stop:1:0", "interrupt:0:0" };
        Check("Codex: sem aprovação, a ilha diz que falta", !codex.Approved(hooks, at, "model = \"x\"") && !codex.Approved(hooks, at, Trust('\'', all[..3])));
        Check("Codex: aprovado nos dois jeitos de escrever", codex.Approved(hooks, at, Trust('\'', all)) && codex.Approved(hooks, at, Trust('"', all)));
        Check("Codex: desligado lá dentro não conta como aprovado", !codex.Approved(hooks, at, Trust('\'', all).Replace("trusted_hash = \"sha256:00\"", "enabled = false")));

        var t0 = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        Check("pedido de permissão some quando o agente volta a andar", AgentMonitor.Keep("codex", AgentState.NeedsInput, t0, t0, t0.AddMinutes(1))
            && !AgentMonitor.Keep("codex", AgentState.NeedsInput, t0, t0.AddSeconds(30), t0.AddMinutes(1)) && !AgentMonitor.Keep("codex", AgentState.NeedsInput, t0, null, t0.AddMinutes(11))
            && AgentMonitor.Keep("claude", AgentState.NeedsInput, t0, null, t0.AddMinutes(11)));
        Check("pedido longo continua como trabalhando enquanto a sessão grava", AgentMonitor.Keep("codex", AgentState.Working, t0, t0.AddMinutes(19), t0.AddMinutes(20))
            && !AgentMonitor.Keep("codex", AgentState.Working, t0, t0.AddMinutes(5), t0.AddMinutes(20)));
        Check("hook do Claude rodado pelo Cursor conta como Cursor", Cli.AgentOf("claude", "3.1") == "cursor" && Cli.AgentOf("claude", null) == "claude" && Cli.AgentOf("codex", "3.1") == "codex");

        string root = TempDir();
        try
        {
            var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Local);
            var adapter = new CodexAdapter(root);
            bool none = adapter.LastWrite(now) == null;
            string day = Path.Combine(root, "2026", "12", "24"); Directory.CreateDirectory(day);
            string one = Path.Combine(day, "a.jsonl"), two = Path.Combine(day, "b.jsonl");
            File.WriteAllText(one, ""); File.WriteAllText(two, "");
            File.SetLastWriteTime(one, now.AddMinutes(-1)); File.SetLastWriteTime(two, now.AddHours(-3));
            bool single = adapter.LastWrite(now) == now.AddMinutes(-1).ToUniversalTime();
            File.SetLastWriteTime(two, now.AddMinutes(-2));
            Check("Codex: hora da sessão ativa, e nada com duas ao mesmo tempo", none && single && adapter.LastWrite(now) == null);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void AtomicFileTests()
    {
        Console.WriteLine("arquivo atômico");
        string dir = TempDir(); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "notes.json");
        try
        {
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(OldNotes);
            byte[] newBytes = System.Text.Encoding.UTF8.GetBytes(NewNotes);
            AtomicFile.Write(path, oldBytes);
            Check("primeira escrita grava todos os bytes", File.ReadAllBytes(path).SequenceEqual(oldBytes));
            AtomicFile.Write(path, newBytes);
            Check("segunda escrita substitui todos os bytes", File.ReadAllBytes(path).SequenceEqual(newBytes));
            Check("escrita conserva versão anterior em .bak", File.Exists(path + ".bak")
                && File.ReadAllBytes(path + ".bak").SequenceEqual(oldBytes));
            Check("leitura prioriza JSON atual válido", AtomicFile.ReadJson<List<Note>>(path)?.SingleOrDefault()?.Id == "new");

            bool failed = false;
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { AtomicFile.Write(path, oldBytes); }
                catch (IOException) { failed = true; }
            }
            Check("escrita bloqueada falha sem alterar o conteúdo atual", failed && File.ReadAllBytes(path).SequenceEqual(newBytes));
            Check("escrita bloqueada conserva o .bak e limpa temporários", File.ReadAllBytes(path + ".bak").SequenceEqual(oldBytes)
                && Directory.GetFiles(dir).Length == 2);

            File.WriteAllText(path, "[");
            Check("JSON atual corrompido recupera .bak", AtomicFile.ReadJson<List<Note>>(path)?.SingleOrDefault()?.Id == "old");
            File.Delete(path);
            Check("JSON atual ausente não ressuscita .bak", AtomicFile.ReadJson<List<Note>>(path).Count == 0);

            AtomicFile.Write(path, oldBytes);
            AtomicFile.Write(path, newBytes);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Check("leitura bloqueada retorna lista padrão", AtomicFile.ReadJson<List<Note>>(path).Count == 0);

            failed = false;
            try { AtomicFile.Write(path, oldBytes); }
            catch (IOException) { failed = true; }
            Check("escrita após leitura bloqueada exige nova leitura", failed);
            Check("leitura bloqueada preserva conteúdo e backup", File.ReadAllBytes(path).SequenceEqual(newBytes)
                && File.ReadAllBytes(path + ".bak").SequenceEqual(oldBytes));
            Check("nova leitura recupera conteúdo atual", AtomicFile.ReadJson<List<Note>>(path).SingleOrDefault()?.Id == "new");
            AtomicFile.Write(path, oldBytes);
            Check("escrita liberada após leitura bem-sucedida", File.ReadAllBytes(path).SequenceEqual(oldBytes)
                && File.ReadAllBytes(path + ".bak").SequenceEqual(newBytes));

            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Check("leitura bloqueada marca o arquivo como ilegível", AtomicFile.ReadJson<List<Note>>(path).Count == 0 && AtomicFile.HasUnreadableFiles);
            AtomicFile.Reset();
            Check("Reset limpa as marcas de leitura e de reparo", !AtomicFile.HasUnreadableFiles);
            AtomicFile.Write(path, oldBytes);
            Check("escrita volta a funcionar após Reset", File.ReadAllBytes(path).SequenceEqual(oldBytes));
        }
        finally { Directory.Delete(dir, true); }
    }

    static void BackupRoundTrip()
    {
        Console.WriteLine("backup");
        string a = TempDir(), b = TempDir();
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(a, "notes.json"), NewNotes);
        File.WriteAllText(Path.Combine(a, "notes.json.bak"), OldNotes);
        File.WriteAllText(Path.Combine(a, "log.txt"), "fora do backup");
        string restoredNotes = Path.Combine(b, "notes.json");
        File.WriteAllText(restoredNotes, OldNotes);
        File.WriteAllText(restoredNotes + ".bak", OldNotes);
        string zip = TempDir() + ".zip";
        Backup.ExportTo(zip, a);
        int n = Backup.ImportFrom(zip, b);
        Check("exporta 2 arquivos (sem o log)", n == 2, $"n={n}");
        Check("conteúdo preservado", Stored(restoredNotes) == NewNotes);
        Check("restauração atualiza cópia anterior e cria cópia ausente",
            Stored(restoredNotes + ".bak") == NewNotes && File.ReadAllText(Path.Combine(b, "settings.json.bak")) == "{}");
        File.WriteAllText(restoredNotes, "{");
        Check("JSON corrompido após restauração recupera os dados importados",
            AtomicFile.ReadJson<List<Note>>(restoredNotes).SingleOrDefault()?.Id == "new");
        Check("log fora do backup", !File.Exists(Path.Combine(b, "log.txt")));
        Directory.Delete(a, true); Directory.Delete(b, true); File.Delete(zip);
    }

    static void BackupRejectsTraversal()
    {
        Console.WriteLine("backup: zip malicioso");
        string root = TempDir();
        string target = Path.Combine(root, "dados");
        Directory.CreateDirectory(target);
        string zip = Path.Combine(root, "backup.zip");
        try
        {
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(z.CreateEntry("../notes.json").Open())) w.Write(NewNotes);
                using (var w = new StreamWriter(z.CreateEntry("settings.json").Open())) w.Write("{}");
                using (var w = new StreamWriter(z.CreateEntry("settings.json.bak").Open())) w.Write("{\"SettingsVersion\":5}");
                using (var w = new StreamWriter(z.CreateEntry("clipboard.json.bak").Open())) w.Write("[]");
            }
            int n = Backup.ImportFrom(zip, target);
            Check("ignora caminho com \"..\"", !File.Exists(Path.Combine(root, "notes.json"))
                && !File.Exists(Path.Combine(target, "notes.json")));
            Check("importa só o arquivo simples", n == 1 && File.Exists(Path.Combine(target, "settings.json")), $"n={n}");
            Check("ZIP não controla cópias de recuperação", File.ReadAllText(Path.Combine(target, "settings.json.bak")) == "{}"
                && !File.Exists(Path.Combine(target, "clipboard.json.bak")));
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupManifest()
    {
        Console.WriteLine("backup: manifest");
        string a = TempDir(), b = TempDir();
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, "notes.json"), NewNotes);
        string zip = TempDir() + ".zip";
        Backup.ExportTo(zip, a);

        using (var z = ZipFile.OpenRead(zip))
            Check("todo backup tem manifest", z.GetEntry("manifest.json") != null);
        int n = Backup.ImportFrom(zip, b);
        Check("manifest não entra como dado", n == 1, $"n={n}");
        Check("importação informa o que leu", !string.IsNullOrEmpty(Backup.LastMessage));

        // Esquema mais novo deve recusar tudo (importação parcial silenciosa é pior que nenhuma).
        string newer = TempDir() + ".zip";
        using (var z = ZipFile.Open(newer, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("manifest.json").Open()))
                w.Write(JsonSerializer.Serialize(new Backup.Manifest(999, "TzOrbity", "9", DateTime.UtcNow, 1, new[] { "notes.json" })));
            using (var w = new StreamWriter(z.CreateEntry("notes.json").Open())) w.Write(NewNotes);
        }
        string c = TempDir(); Directory.CreateDirectory(c);
        Check("esquema mais novo é recusado", Backup.ImportFrom(newer, c) == 0);
        Check("nada foi sobrescrito", !File.Exists(Path.Combine(c, "notes.json")));
        Directory.Delete(a, true); Directory.Delete(b, true); Directory.Delete(c, true);
        try { File.Delete(zip); File.Delete(newer); } catch { }
    }

    static void BackupImages()
    {
        Console.WriteLine("backup: imagens fixadas em clips/");
        string a = TempDir(), b = TempDir();
        Directory.CreateDirectory(Path.Combine(a, "clips"));
        Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, "notes.json"), NewNotes);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4)));
        using (var stream = File.Create(Path.Combine(a, "clips", "fixa.png"))) encoder.Save(stream);
        string zip = TempDir() + ".zip";
        Backup.ExportTo(zip, a);
        using (var z = ZipFile.OpenRead(zip))
            Check("zip leva clips/<id>.png", z.GetEntry("clips/fixa.png") != null);
        int n = Backup.ImportFrom(zip, b);
        Check("importa raiz + imagem", n == 2, $"n={n}");
        Check("PNG restaurado em clips", File.Exists(Path.Combine(b, "clips", "fixa.png")));

        string outra = TempDir() + ".zip";
        CreateBackupZip(outra, ("outra/x.png", "x"), ("outra/notes.json", NewNotes));
        string c = TempDir(); Directory.CreateDirectory(c);
        Check("outra subpasta continua ignorada", Backup.ImportFrom(outra, c) == 0
            && !Directory.Exists(Path.Combine(c, "outra")) && !File.Exists(Path.Combine(c, "notes.json")));

        Directory.Delete(a, true); Directory.Delete(b, true); Directory.Delete(c, true);
        try { File.Delete(zip); File.Delete(outra); } catch { }
    }

    static void CreateBackupZip(string path, params (string Name, string Content)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(content);
        }
    }

    static string BackupManifestJson(params string[] names) => JsonSerializer.Serialize(
        new Backup.Manifest(Backup.SchemaVersion, "TzOrbity", "test", DateTime.UtcNow, names.Length, names));

    static void BackupRejectsInvalid()
    {
        Console.WriteLine("backup: rejeição integral de arquivos inválidos");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), settings = Path.Combine(dir, "settings.json");
        string tasks = Path.Combine(dir, "tasks.json");
        File.WriteAllText(notes, OldNotes);
        File.WriteAllText(settings, "{\"SettingsVersion\":5}");
        File.WriteAllText(tasks, "[{\"Priority\":0}]");
        File.WriteAllText(notes + ".bak", "[]");
        File.WriteAllText(settings + ".bak", "{}");
        File.WriteAllText(tasks + ".bak", "[]");
        try
        {
            void Reject(string name, params (string Name, string Content)[] entries)
            {
                string zip = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
                CreateBackupZip(zip, entries);
                Check(name, Backup.ImportFrom(zip, dir) == 0);
                Check(name + " preserva dados anteriores", File.ReadAllText(notes) == OldNotes
                    && File.ReadAllText(settings) == "{\"SettingsVersion\":5}" && File.ReadAllText(tasks) == "[{\"Priority\":0}]"
                    && File.ReadAllText(notes + ".bak") == "[]" && File.ReadAllText(settings + ".bak") == "{}"
                    && File.ReadAllText(tasks + ".bak") == "[]");
            }

            Reject("manifest JSON malformado retorna 0", ("manifest.json", "{"), ("notes.json", NewNotes));
            Reject("manifest de outro aplicativo retorna 0", ("manifest.json", JsonSerializer.Serialize(
                new Backup.Manifest(Backup.SchemaVersion, "Outro", "test", DateTime.UtcNow, 1, new[] { "notes.json" }))),
                ("notes.json", NewNotes));
            Reject("manifest com nomes divergentes retorna 0", ("manifest.json", BackupManifestJson("notes.json", "tasks.json")),
                ("notes.json", NewNotes), ("settings.json", "{}"));
            Reject("manifest com nomes duplicados retorna 0", ("manifest.json", BackupManifestJson("notes.json", "notes.json")),
                ("notes.json", NewNotes), ("settings.json", "{}"));
            Reject("entradas duplicadas retornam 0", ("notes.json", NewNotes), ("notes.json", "[]"));
            Reject("entradas duplicadas com caixa diferente retornam 0", ("notes.json", NewNotes), ("NOTES.JSON", "[]"));
            Reject("JSON de dados inválido retorna 0", ("manifest.json", BackupManifestJson("notes.json", "settings.json")),
                ("notes.json", NewNotes), ("settings.json", "{"));
            Reject("JSON inválido sem manifesto retorna 0", ("notes.json", NewNotes), ("settings.json", "{"));
            Reject("JSON com tipo de dado inválido retorna 0", ("settings.json", "{}"), ("notes.json", "{}"));
            Reject("ordem de cartões com seção nula retorna 0", ("notes.json", NewNotes), ("settings.json", "{\"CardOrder\":{\"home\":null}}"));
            Reject("ordem de cartões com ID nulo retorna 0", ("notes.json", NewNotes), ("settings.json", "{\"CardOrder\":{\"home\":[null]}}"));
            Reject("ordem de cartões com ID sem separador retorna 0", ("notes.json", NewNotes), ("settings.json", "{\"CardOrder\":{\"home\":[\"clock\"]}}"));
            Reject("tarefa com prioridade negativa retorna 0", ("notes.json", NewNotes), ("tasks.json", "[{\"Priority\":-1}]"));
            Reject("tarefa com prioridade acima de dois retorna 0", ("notes.json", NewNotes), ("tasks.json", "[{\"Priority\":3}]"));

            string valid = Path.Combine(root, "valid.zip");
            CreateBackupZip(valid, ("settings.json", "{\"CardOrder\":{\"home\":[\"future.new-card\"]}}"),
                ("tasks.json", "[{\"Priority\":0},{\"Priority\":1},{\"Priority\":2}]"));
            Check("IDs desconhecidos com separador e todas prioridades válidas são aceitos", Backup.ImportFrom(valid, dir) == 2);
            string legacy = Path.Combine(root, "legacy.zip");
            CreateBackupZip(legacy, ("settings.json", "{\"CardOrder\":null}"));
            Check("ordem de cartões nula no nível superior continua aceita", Backup.ImportFrom(legacy, dir) == 1);
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupClipboardVault()
    {
        Console.WriteLine("backup: validação do cofre do clipboard");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), vault = Path.Combine(dir, "clipboard.bin");
        File.WriteAllText(notes, OldNotes);
        try
        {
            var text = new ClipItem { Kind = ClipKind.Text, Text = "texto fixado", Pinned = true };
            byte[] validVault = Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { text }, Settings.JsonOpt));
            File.WriteAllBytes(vault, validVault);

            string CreateVaultZip(byte[] bytes)
            {
                string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                    writer.Write(BackupManifestJson("notes.json", "clipboard.bin"));
                using (var writer = new StreamWriter(zip.CreateEntry("notes.json").Open())) writer.Write(NewNotes);
                using (var stream = zip.CreateEntry("clipboard.bin").Open()) stream.Write(bytes);
                return path;
            }

            void Reject(string name, byte[] bytes)
            {
                Check(name, Backup.ImportFrom(CreateVaultZip(bytes), dir) == 0);
                Check(name + " preserva notas e cofre anteriores", File.ReadAllText(notes) == OldNotes
                    && File.ReadAllBytes(vault).SequenceEqual(validVault));
            }

            Reject("cofre inválido é recusado", new byte[] { 1, 2, 3 });
            var image = new ClipItem { Kind = ClipKind.Image, Pinned = true };
            image.ImagePath = Path.Combine(dir, "clips", image.Id + ".png");
            Reject("cofre DPAPI sem imagem referenciada é recusado",
                Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { image }, Settings.JsonOpt)));
            string truncated = Path.Combine(root, "truncated.zip");
            using (var z = ZipFile.Open(truncated, ZipArchiveMode.Create))
            {
                using (var entry = z.CreateEntry("clipboard.bin").Open())
                    entry.Write(Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { image }, Settings.JsonOpt)));
                using (var entry = z.CreateEntry($"clips/{image.Id}.png").Open())
                    entry.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            }
            Check("PNG truncado é recusado antes da restauração", Backup.ImportFrom(truncated, dir) == 0
                && File.ReadAllBytes(vault).SequenceEqual(validVault));

            text.Text = "texto restaurado";
            byte[] restoredVault = Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { text }, Settings.JsonOpt));
            Check("cofre DPAPI de texto é aceito", Backup.ImportFrom(CreateVaultZip(restoredVault), dir) == 2);
            Check("cofre de texto e notas são restaurados", File.ReadAllText(notes) == NewNotes
                && File.ReadAllBytes(vault).SequenceEqual(restoredVault));
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupPortable()
    {
        Console.WriteLine("backup: portabilidade entre perfis do Windows");
        string root = TempDir(), source = Path.Combine(root, "origem"), target = Path.Combine(root, "destino");
        string sourceClips = Path.Combine(source, "clips"), targetClips = Path.Combine(target, "clips");
        Directory.CreateDirectory(sourceClips);
        Directory.CreateDirectory(targetClips);
        try
        {
            var general = new Dictionary<string, string>
            {
                ["settings.json"] = "{\"SettingsVersion\":5,\"DownloadsPath\":\"C:\\\\Users\\\\Origem\\\\Downloads\"}",
                ["notes.json"] = NewNotes,
                ["tasks.json"] = "[{\"Text\":\"tarefa de origem\",\"Priority\":1}]",
                ["events.json"] = "[{\"Title\":\"evento da origem\",\"Start\":\"2026-12-12T09:00:00\",\"End\":\"2026-12-12T10:00:00\"}]",
                ["water.json"] = "{\"Date\":\"2026-12-12\",\"Glasses\":5,\"Goal\":8}",
                ["focus-history.json"] = "{\"Days\":{\"2026-12-12\":25}}",
                ["tray.json"] = "[{\"Path\":\"C:\\\\Users\\\\Origem\\\\arquivo.txt\"}]"
            };
            foreach (var (name, content) in general)
                File.WriteAllText(Path.Combine(source, name), content);
            File.WriteAllText(Path.Combine(source, "log.txt"), "registro excluído dos backups");
            string foreignVault = Path.Combine(source, "clipboard.bin");
            string foreignLegacy = Path.Combine(source, "clipboard.json");
            string foreignImage = Path.Combine(sourceClips, "foreign.png");
            File.WriteAllText(foreignVault, "CIFRA DE OUTRO PERFIL");
            File.WriteAllText(foreignLegacy, "[{\"Text\":\"TEXTO LEGADO PRIVADO\"}]");
            File.WriteAllText(foreignImage, "IMAGEM PRIVADA INVÁLIDA NESTE PERFIL");

            // Mantém um cofre válido na máquina de destino e também um legado local como sentinela.
            var localImage = new ClipItem { Kind = ClipKind.Image, Pinned = true };
            string targetVault = Path.Combine(target, "clipboard.bin"), targetLegacy = Path.Combine(target, "clipboard.json");
            string targetImage = Path.Combine(targetClips, localImage.Id + ".png");
            localImage.ImagePath = targetImage;
            byte[] localVault = Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { localImage }, Settings.JsonOpt));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4)));
            using var imageStream = new MemoryStream();
            encoder.Save(imageStream);
            byte[] localPng = Dpapi.Protect(imageStream.ToArray());
            const string localLegacy = "[{\"Text\":\"legado local preservado\"}]";
            File.WriteAllBytes(targetVault, localVault);
            File.WriteAllBytes(targetImage, localPng);
            File.WriteAllText(targetLegacy, localLegacy);
            File.WriteAllText(Path.Combine(target, "notes.json"), OldNotes);
            File.WriteAllText(Path.Combine(target, "notes.json.bak"), "[]");

            bool LocalClipboardPreserved() => File.ReadAllBytes(targetVault).SequenceEqual(localVault)
                && File.ReadAllBytes(targetImage).SequenceEqual(localPng) && File.ReadAllText(targetLegacy) == localLegacy
                && Directory.GetFiles(targetClips).Length == 1;

            bool ArchiveMatches(string zipPath, IEnumerable<string> names, int schema = Backup.LocalSchemaVersion)
            {
                using var zip = ZipFile.OpenRead(zipPath);
                using var manifestStream = zip.GetEntry("manifest.json")!.Open();
                var manifest = JsonSerializer.Deserialize<Backup.Manifest>(manifestStream, Settings.JsonOpt);
                var expected = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var actual = zip.Entries.Where(entry => entry.FullName != "manifest.json").Select(entry => entry.FullName).ToArray();
                return manifest != null && manifest.Schema == schema && manifest.App == "TzOrbity"
                    && manifest.Files == expected.Count && manifest.Names.Length == expected.Count && expected.SetEquals(manifest.Names)
                    && actual.Length == expected.Count && expected.SetEquals(actual);
            }

            string portable = Path.Combine(root, "portatil.zip");
            using (var lockedVault = File.Open(foreignVault, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var lockedLegacy = File.Open(foreignLegacy, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var lockedImage = File.Open(foreignImage, FileMode.Open, FileAccess.Read, FileShare.None))
                Backup.ExportTo(portable, source, portable: true);
            Check("exportação portátil lê todos os stores gerais sem acessar fixados bloqueados",
                ArchiveMatches(portable, general.Keys, Backup.SchemaVersion));

            byte[] portableBytes = File.ReadAllBytes(portable);
            bool fullRejected = false;
            try { Backup.ExportTo(portable, source); }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException or IOException) { fullRejected = true; }
            Check("exportação local recusa cofre ilegível e mantém ZIP anterior", fullRejected && File.ReadAllBytes(portable).SequenceEqual(portableBytes));

            string pending = Path.Combine(target, "restore.pending.zip");
            Check("backup portátil é agendado pela importação normal", Backup.StageRestore(portable, target) == general.Count);
            Check("agendamento não muda dados ativos nem fixados locais", File.ReadAllText(Path.Combine(target, "notes.json")) == OldNotes
                && File.ReadAllText(Path.Combine(target, "notes.json.bak")) == "[]" && LocalClipboardPreserved());
            Check("backup portátil restaura após reiniciar", Backup.ApplyPending(target) == general.Count);
            Check("restauração portátil mantém conteúdo e cópia de recuperação de todos os stores gerais", general.All(item =>
                Stored(Path.Combine(target, item.Key)) == item.Value && Stored(Path.Combine(target, item.Key + ".bak")) == item.Value));
            Check("restauração portátil preserva cofre, imagens e legado locais", LocalClipboardPreserved());

            // Guarda um agendamento anterior para provar que uma tentativa recusada não o substitui.
            Check("novo agendamento válido", Backup.StageRestore(portable, target) == general.Count);
            byte[] previousPending = File.ReadAllBytes(pending);
            bool PreviousStatePreserved() => File.ReadAllBytes(pending).SequenceEqual(previousPending)
                && general.All(item => Stored(Path.Combine(target, item.Key)) == item.Value
                    && Stored(Path.Combine(target, item.Key + ".bak")) == item.Value) && LocalClipboardPreserved();

            string foreign = Path.Combine(root, "outro-perfil.zip");
            const string foreignNotes = "[{\"Id\":\"outro\",\"Text\":\"notas de outro perfil\"}]";
            CreateBackupZip(foreign,
                ("manifest.json", BackupManifestJson("notes.json", "CLIPBOARD.BIN", "Clipboard.Json", "CLIPS/foreign.PNG")),
                ("notes.json", foreignNotes), ("CLIPBOARD.BIN", "CIFRA DE OUTRO PERFIL"),
                ("Clipboard.Json", "[{\"Text\":\"TEXTO LEGADO PRIVADO\"}]"), ("CLIPS/foreign.PNG", "IMAGEM INVÁLIDA"));
            byte[] originalForeign = File.ReadAllBytes(foreign);
            Check("importação completa recusa cofre ilegível de outro perfil", Backup.StageRestore(foreign, target) == 0);
            Check("recusa completa sugere importação sem fixados", Backup.LastMessage?.Contains("sem fixados", StringComparison.OrdinalIgnoreCase) == true);
            Check("recusa completa preserva agendamento anterior e dados locais", PreviousStatePreserved());

            void RejectFiltered(string reason, params (string Name, string Content)[] entries)
            {
                string invalid = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
                CreateBackupZip(invalid, entries);
                Check(reason, Backup.StageRestore(invalid, target, withoutClipboard: true) == 0);
                Check(reason + " preserva agendamento e dados locais", PreviousStatePreserved());
            }

            RejectFiltered("restauração seletiva rejeita store geral inválido",
                ("manifest.json", BackupManifestJson("notes.json", "clipboard.bin")), ("notes.json", "{}"), ("clipboard.bin", "ilegível"));
            RejectFiltered("restauração seletiva rejeita manifesto incompatível com as entradas",
                ("manifest.json", BackupManifestJson("notes.json", "clipboard.bin")), ("notes.json", foreignNotes));
            RejectFiltered("restauração seletiva rejeita duplicatas no cofre mesmo com caixa diferente",
                ("notes.json", foreignNotes), ("clipboard.bin", "ilegível"), ("CLIPBOARD.BIN", "duplicado"));
            RejectFiltered("restauração seletiva rejeita arquivo sem dados gerais",
                ("manifest.json", BackupManifestJson("clipboard.bin")), ("clipboard.bin", "ilegível"));
            string truncated = Path.Combine(root, "truncado.zip");
            File.WriteAllBytes(truncated, new byte[] { 80, 75, 3, 4 });
            Check("restauração seletiva rejeita ZIP truncado", Backup.StageRestore(truncated, target, withoutClipboard: true) == 0);
            Check("ZIP truncado preserva agendamento anterior e dados locais", PreviousStatePreserved());

            Check("importação sem fixados recupera dados de ZIP com cofre ilegível",
                Backup.StageRestore(foreign, target, withoutClipboard: true) == 1);
            Check("ZIP agendado contém manifesto consistente e só os dados gerais", ArchiveMatches(pending, new[] { "notes.json" }));
            Check("agendamento seletivo preserva os dados ativos e o backup original",
                Stored(Path.Combine(target, "notes.json")) == NewNotes
                && LocalClipboardPreserved() && File.ReadAllBytes(foreign).SequenceEqual(originalForeign));
            File.Delete(foreign);
            Check("restauração seletiva aplica após reiniciar sem depender do ZIP original", Backup.ApplyPending(target) == 1
                && Stored(Path.Combine(target, "notes.json")) == foreignNotes
                && Stored(Path.Combine(target, "notes.json.bak")) == foreignNotes);
            Check("restauração seletiva preserva fixados e os demais stores locais", LocalClipboardPreserved()
                && general.Where(item => item.Key != "notes.json").All(item => Stored(Path.Combine(target, item.Key)) == item.Value));

            string legacy = Path.Combine(root, "sem-manifesto.zip");
            CreateBackupZip(legacy, ("notes.json", NewNotes), ("clipboard.json", "[{\"Text\":\"privado\"}]"), ("clips/foreign.png", "ilegível"));
            Check("backup antigo sem manifesto pode ser agendado sem fixados", Backup.StageRestore(legacy, target, withoutClipboard: true) == 1
                && ArchiveMatches(pending, new[] { "notes.json" }));
            Check("backup antigo filtrado restaura dados e preserva cofre local", Backup.ApplyPending(target) == 1
                && Stored(Path.Combine(target, "notes.json")) == NewNotes && LocalClipboardPreserved());
        }
        finally { Directory.Delete(root, true); }
    }

    static void ClipboardVaultReadFailure()
    {
        string previous = Settings.DataDir;
        bool ephemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            Settings.DataDir = dir;
            Settings.Ephemeral = false;
            string path = Path.Combine(dir, "clipboard.bin");
            var bytes = Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { new ClipItem { Text = "teste", Pinned = true } }, Settings.JsonOpt));
            File.WriteAllBytes(path, bytes);
            var service = new ClipboardService();
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                service.Start();
            var item = new ClipItem { Text = "novo" };
            service.Items.Add(item);
            service.TogglePin(item);
            Check("cofre ilegível bloqueia nova fixação e preserva dados", !item.Pinned && File.ReadAllBytes(path).SequenceEqual(bytes));
            var readable = new ClipboardService();
            readable.Start();
            var newItem = new ClipItem { Text = "novo" };
            readable.Items.Add(newItem);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                readable.TogglePin(newItem);
                bool failed = false;
                try { ClipboardService.WaitForImages(); } catch (IOException) { failed = true; }
                Check("falha de gravação do índice impede exportação", failed);
            }
            ClipboardService.WaitForImages();
            var saved = JsonSerializer.Deserialize<List<ClipItem>>(Dpapi.Unprotect(File.ReadAllBytes(path)), Settings.JsonOpt);
            Check("índice pendente é regravado após liberar arquivo", saved?.Any(x => x.Text == "novo") == true);
        }
        finally
        {
            Settings.DataDir = previous;
            Settings.Ephemeral = ephemeral;
            Directory.Delete(dir, true);
        }
    }

    static void ClipboardUnpinCommit()
    {
        string previous = Settings.DataDir;
        bool ephemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            Settings.DataDir = dir;
            Settings.Ephemeral = false;
            var service = new ClipboardService();
            var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4);
            bitmap.Freeze();
            var item = new ClipItem { Kind = ClipKind.Image, Image = bitmap };
            service.Items.Add(item);
            service.TogglePin(item);
            ClipboardService.WaitForImages();
            string png = item.ImagePath;
            using (var locked = new FileStream(Path.Combine(dir, "clipboard.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                service.TogglePin(item);
                Check("desfixar com cofre bloqueado conserva imagem", File.Exists(png));
            }
            ClipboardService.WaitForImages();
            Check("imagem só é apagada após confirmar índice", !File.Exists(png));

            service.TogglePin(item);
            ClipboardService.WaitForImages();
            using (var locked = new FileStream(png, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                service.TogglePin(item);
                bool failed = false;
                try { ClipboardService.WaitForImages(); }
                catch (IOException) { failed = true; }
                Check("imagem bloqueada mantém exclusão pendente", failed && File.Exists(png));
            }
            ClipboardService.WaitForImages();
            Check("liberar imagem permite concluir exclusão pendente", !File.Exists(png));
        }
        finally
        {
            Settings.DataDir = previous;
            Settings.Ephemeral = ephemeral;
            Directory.Delete(dir, true);
        }
    }

    static void ClipboardImageFailure()
    {
        Console.WriteLine("clipboard: falha real ao persistir imagem fixada");
        string previous = Settings.DataDir;
        bool ephemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            Settings.DataDir = dir;
            Settings.Ephemeral = false;
            File.WriteAllText(Path.Combine(dir, "clips"), "bloqueia a criação do diretório");
            var service = new ClipboardService();
            var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4);
            bitmap.Freeze();
            var item = new ClipItem { Kind = ClipKind.Image, Image = bitmap };
            service.Items.Add(item);
            try
            {
                service.TogglePin(item);
                bool failed = false;
                try { ClipboardService.WaitForImages(); }
                catch (IOException) { failed = true; }
                Check("WaitForImages propaga falha real de imagem", failed);
            }
            finally
            {
                if (item.Pinned) service.TogglePin(item);
                service.ClearUnpinned();
            }
            ClipboardService.WaitForImages();
            Check("desfixar imagem com falha limpa o estado pendente", !item.Pinned && service.Items.Count == 0
                && item.ImagePath.Length == 0);

            File.Delete(Path.Combine(dir, "clips"));
            service.Items.Add(item);
            service.TogglePin(item);
            ClipboardService.WaitForImages();
            var saved = JsonSerializer.Deserialize<List<ClipItem>>(
                Dpapi.Unprotect(File.ReadAllBytes(Path.Combine(dir, "clipboard.bin"))), Settings.JsonOpt);
            Check("corrigir o diretório permite fixar novamente", File.Exists(item.ImagePath)
                && saved?.SingleOrDefault()?.Id == item.Id);
        }
        finally
        {
            Settings.DataDir = previous;
            Settings.Ephemeral = ephemeral;
            Directory.Delete(dir, true);
        }
    }

    static void BackupRollback()
    {
        Console.WriteLine("backup: rollback de importação");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), settings = Path.Combine(dir, "settings.json");
        File.WriteAllText(settings, "{\"SettingsVersion\":5}");
        File.WriteAllText(settings + ".bak", "{\"SettingsVersion\":4}");
        File.WriteAllText(notes, OldNotes);
        try
        {
            string zip = Path.Combine(root, "backup.zip");
            CreateBackupZip(zip, ("manifest.json", BackupManifestJson("settings.json", "notes.json")),
                ("settings.json", "{}"), ("notes.json", NewNotes));
            using (var locked = new FileStream(notes, FileMode.Open, FileAccess.Read, FileShare.None))
                Check("segundo arquivo bloqueado faz importação retornar 0", Backup.ImportFrom(zip, dir) == 0);
            Check("rollback restaura primeiro arquivo", File.ReadAllText(settings) == "{\"SettingsVersion\":5}");
            Check("rollback preserva segundo arquivo", File.ReadAllText(notes) == OldNotes);
            bool sawReplacement = false;
            int imported = Backup.ImportFrom(zip, dir, count =>
            {
                if (count != 2) return;
                sawReplacement = File.ReadAllText(settings) == "{}" && File.ReadAllText(settings + ".bak") == "{}"
                    && File.ReadAllText(notes) == NewNotes && File.ReadAllText(notes + ".bak") == NewNotes;
                throw new IOException("Falha simulada após substituir os dois arquivos.");
            });
            Check("rollback após substituição efetiva", sawReplacement && imported == 0
                && File.ReadAllText(settings) == "{\"SettingsVersion\":5}"
                && File.ReadAllText(notes) == OldNotes);
            Check("rollback recupera cópia existente e remove cópia nova", File.ReadAllText(settings + ".bak") == "{\"SettingsVersion\":4}"
                && !File.Exists(notes + ".bak"));

            FileStream? lockedCopy = null;
            bool interrupted = false;
            try
            {
                Backup.ImportFrom(zip, dir, count =>
                {
                    if (count != 1) return;
                    lockedCopy = new FileStream(settings + ".bak", FileMode.Open, FileAccess.Read, FileShare.None);
                    throw new IOException("Falha de rollback simulada com cópia bloqueada.");
                });
            }
            catch (IOException) { interrupted = true; }
            finally { lockedCopy?.Dispose(); }
            Check("rollback interrompido preserva diário e cópia anterior", interrupted
                && File.Exists(Path.Combine(dir, "restore.journal")) && File.Exists(settings + ".bak.restore-old"));
            Check("próxima abertura recupera também a cópia de recuperação", Backup.ApplyPending(dir) == 0
                && File.ReadAllText(settings) == "{\"SettingsVersion\":5}"
                && File.ReadAllText(settings + ".bak") == "{\"SettingsVersion\":4}");

            FileStream? lockedTemp = null;
            try
            {
                imported = Backup.ImportFrom(zip, dir, count =>
                {
                    if (count == 1) lockedTemp = new FileStream(settings + ".bak.restore-old", FileMode.Open, FileAccess.Read, FileShare.None);
                });
                Check("limpeza de temporário bloqueado não invalida restauração confirmada", imported == 2
                    && File.ReadAllText(settings + ".bak") == "{}" && File.ReadAllText(notes + ".bak") == NewNotes);
            }
            finally { lockedTemp?.Dispose(); }
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupExportFailure()
    {
        Console.WriteLine("backup: falha de exportação");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), zip = Path.Combine(root, "backup.zip");
        File.WriteAllText(notes, OldNotes);
        try
        {
            Backup.ExportTo(zip, dir);
            byte[] previousZip = File.ReadAllBytes(zip);
            File.WriteAllText(notes, NewNotes);
            bool failed = false;
            using (var locked = new FileStream(notes, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { Backup.ExportTo(zip, dir); }
                catch (IOException) { failed = true; }
            }
            Check("exportação com origem bloqueada falha", failed);
            Check("falha de exportação conserva ZIP anterior byte a byte", File.Exists(zip)
                && File.ReadAllBytes(zip).SequenceEqual(previousZip));
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupPending()
    {
        Console.WriteLine("backup: restauração pendente");
        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), settings = Path.Combine(dir, "settings.json");
        File.WriteAllText(notes, OldNotes);
        File.WriteAllText(settings, "{\"SettingsVersion\":5}");
        try
        {
            string zip = Path.Combine(root, "backup.zip");
            CreateBackupZip(zip, ("manifest.json", BackupManifestJson("settings.json", "notes.json")),
                ("settings.json", "{}"), ("notes.json", NewNotes));
            Check("StageRestore agenda dois arquivos", Backup.StageRestore(zip, dir) == 2);
            Check("agendamento preserva arquivos ativos", File.ReadAllText(notes) == OldNotes
                && File.ReadAllText(settings) == "{\"SettingsVersion\":5}");

            // Simula uma gravação atrasada do estado antigo durante o encerramento.
            File.WriteAllText(notes, OldNotes);
            File.WriteAllText(settings, "{\"SettingsVersion\":5}");
            File.Delete(zip);
            Check("ApplyPending aplica dois arquivos após a gravação antiga", Backup.ApplyPending(dir) == 2);
            Check("restauração pendente vence a gravação antiga", Stored(notes) == NewNotes
                && File.ReadAllText(settings) == "{}");
            Check("restauração pendente é consumida uma única vez", Backup.ApplyPending(dir) == 0);
        }
        finally { Directory.Delete(root, true); }
    }

    static void BackupInterruptedJournal()
    {
        Console.WriteLine("backup: recuperação de journal interrompido");
        string dir = TempDir(); Directory.CreateDirectory(dir);
        string notes = Path.Combine(dir, "notes.json"), tasks = Path.Combine(dir, "tasks.json");
        string journal = Path.Combine(dir, "restore.journal");
        try
        {
            File.WriteAllText(journal, "{\"notes.json\":true,\"tasks.json\":false}");
            File.WriteAllText(notes + ".restore-old", OldNotes);
            File.WriteAllText(notes, NewNotes);
            File.WriteAllText(tasks, "[]");

            Check("ApplyPending sem ZIP pendente retorna 0 após recuperar journal", Backup.ApplyPending(dir) == 0);
            Check("journal recupera arquivo original", File.ReadAllText(notes) == OldNotes);
            Check("journal remove arquivo criado pela restauração interrompida", !File.Exists(tasks));
            Check("journal recuperado e cópia anterior são removidos", !File.Exists(journal) && !File.Exists(notes + ".restore-old"));
            Check("recuperação concluída pode ser repetida", Backup.ApplyPending(dir) == 0 && File.ReadAllText(notes) == OldNotes);
        }
        finally { Directory.Delete(dir, true); }
    }

    static string Ics(string body) => "BEGIN:VCALENDAR\r\n" + body + "END:VCALENDAR\r\n";

    static void CalendarRecurrence()
    {
        Console.WriteLine("agenda: recorrência e fuso");
        var weekly = Ics("BEGIN:VEVENT\r\nUID:w1\r\nSUMMARY:Semanal\r\nDTSTART:20260302T090000\r\nDTEND:20260302T100000\r\nRRULE:FREQ=WEEKLY;BYDAY=MO,WE,FR\r\nEND:VEVENT\r\n");
        var a = CalendarService.ParseIcs(weekly, "t", new DateTime(2026, 3, 2), new DateTime(2026, 3, 9));
        Check("semanal com BYDAY gera 3 ocorrências", a.Count == 3, $"n={a.Count}");
        Check("horário preservado", a.All(e => e.Start.Hour == 9 && e.End.Hour == 10));

        var counted = Ics("BEGIN:VEVENT\r\nUID:c1\r\nDTSTART:20260302T090000\r\nRRULE:FREQ=DAILY;COUNT=2\r\nEND:VEVENT\r\n");
        Check("COUNT limita as ocorrências", CalendarService.ParseIcs(counted, "t", new DateTime(2026, 3, 1), new DateTime(2026, 3, 20)).Count == 2);

        var withEx = Ics("BEGIN:VEVENT\r\nUID:x1\r\nDTSTART:20260302T090000\r\nRRULE:FREQ=WEEKLY;BYDAY=MO,WE,FR\r\nEXDATE:20260304T090000\r\nEND:VEVENT\r\n");
        Check("EXDATE remove a ocorrência", CalendarService.ParseIcs(withEx, "t", new DateTime(2026, 3, 2), new DateTime(2026, 3, 7)).Count == 2);

        var moved = Ics("BEGIN:VEVENT\r\nUID:r1\r\nDTSTART:20260302T090000\r\nDTEND:20260302T093000\r\nRRULE:FREQ=WEEKLY\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:r1\r\nRECURRENCE-ID:20260309T090000\r\nDTSTART:20260309T140000\r\nDTEND:20260309T143000\r\nEND:VEVENT\r\n");
        var m = CalendarService.ParseIcs(moved, "t", new DateTime(2026, 3, 2), new DateTime(2026, 3, 10));
        Check("remarcação substitui a ocorrência", m.Count == 2, $"n={m.Count}");
        Check("remarcação muda o horário", m.Any(e => e.Start.Hour == 14 && e.Start.Day == 9));

        // ---- regras que mudavam o dia da reunião
        string Days(string start, string rule, DateTime from, DateTime to, string more = "") => string.Join(" ", CalendarService.ParseIcs(
            Ics($"BEGIN:VEVENT\r\nUID:q\r\nDTSTART:{start}\r\nRRULE:{rule}\r\n{more}END:VEVENT\r\n"), "t", from, to).Select(e => e.Start.ToString("MMdd", System.Globalization.CultureInfo.InvariantCulture)));
        void Rule(string name, string want, string got) => Check(name, got == want, got);
        var y0 = new DateTime(2026, 1, 1); var y1 = new DateTime(2026, 7, 1);
        Rule("quinzenal conta por semana do calendário", "0304 0306 0316 0318 0320", Days("20260304T090000", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE,FR", y0, new DateTime(2026, 3, 30)));
        Rule("quinzenal com semana começando no domingo", "0303 0315 0317", Days("20260303T090000", "FREQ=WEEKLY;INTERVAL=2;WKST=SU;BYDAY=SU,TU", y0, new DateTime(2026, 3, 28)));
        Rule("segunda terça do mês", "0113 0210 0310 0414", Days("20260113T090000", "FREQ=MONTHLY;BYDAY=2TU", y0, new DateTime(2026, 5, 1)));
        Rule("última sexta do mês", "0130 0227 0327", Days("20260130T090000", "FREQ=MONTHLY;BYDAY=-1FR", y0, new DateTime(2026, 4, 1)));
        Rule("último dia útil com BYSETPOS", "0130 0227 0331", Days("20260130T090000", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1", y0, new DateTime(2026, 4, 1)));
        Rule("dia 31 pula os meses curtos", "0131 0331 0531", Days("20260131T090000", "FREQ=MONTHLY", y0, y1));
        Rule("último dia do mês", "0131 0228 0331", Days("20260131T090000", "FREQ=MONTHLY;BYMONTHDAY=-1", y0, new DateTime(2026, 4, 1)));
        Rule("diário só em dias úteis", "0302 0303 0304 0305 0306 0309", Days("20260302T090000", "FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR", y0, new DateTime(2026, 3, 10)));
        Rule("UNTIL só com a data inclui o último dia", "0302 0303 0304", Days("20260302T090000", "FREQ=DAILY;UNTIL=20260304", y0, y1));
        Rule("anual no mês pedido", "0510", Days("20200510T090000", "FREQ=YEARLY;BYMONTH=5;BYDAY=2SU", y0, y1));
        Rule("29 de fevereiro só em ano bissexto", "", Days("20240229T090000", "FREQ=YEARLY", y0, y1));
        Rule("COUNT não recomeça na janela", "0309", Days("20260302T090000", "FREQ=WEEKLY;COUNT=2", new DateTime(2026, 3, 5), y1));
        Rule("regra antiga chega na janela de hoje", "0302 0304", Days("20150105T090000", "FREQ=WEEKLY;BYDAY=MO,WE", new DateTime(2026, 3, 1), new DateTime(2026, 3, 6)));
        Rule("intervalo absurdo não trava", "0302", Days("20260302T090000", "FREQ=YEARLY;INTERVAL=2000000000", y0, y1));
        Rule("reunião cancelada some", "", Days("20260302T090000", "FREQ=DAILY", y0, y1, "STATUS:CANCELLED\r\n"));
        var alarm = CalendarService.ParseIcs(Ics("BEGIN:VEVENT\r\nUID:v\r\nSUMMARY:Dentista\r\nDTSTART:20260302T090000\r\nDURATION:PT1H30M\r\nBEGIN:VALARM\r\nSUMMARY:Lembrete\r\nDURATION:PT5M\r\nEND:VALARM\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:o\r\nSUMMARY:Outlook\r\nDTSTART;TZID=\"(UTC-03:00) Brasília\":20260303T090000\r\nEND:VEVENT\r\n"), "t", y0, y1);
        Check("o lembrete não troca o nome do evento e DURATION vale", alarm.Count == 2 && alarm[0].Title == "Dentista" && alarm[0].End - alarm[0].Start == TimeSpan.FromMinutes(90));
        Check("fuso entre aspas com dois-pontos não perde o evento", alarm.Count == 2 && alarm[1].Title == "Outlook");

        bool iana = true;
        try { TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); } catch { iana = false; }
        if (iana)
        {
            var tz = Ics("BEGIN:VEVENT\r\nUID:z1\r\nDTSTART;TZID=America/Sao_Paulo:20260101T090000\r\nEND:VEVENT\r\n");
            var e = CalendarService.ParseIcs(tz, "t", new DateTime(2025, 12, 31), new DateTime(2026, 1, 3));
            var expected = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Local);
            var london = CalendarService.ParseIcs(Ics("BEGIN:VEVENT\r\nUID:l\r\nDTSTART;TZID=Europe/London:20260323T090000\r\nRRULE:FREQ=WEEKLY;COUNT=2\r\nEND:VEVENT\r\n"), "t", y0, y1);
            Check("reunião de outro fuso acompanha o horário de verão de lá", london.Count == 2
                && london.Select(m => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(m.Start, DateTimeKind.Unspecified), TimeZoneInfo.Local).Hour).SequenceEqual(new[] { 9, 8 }));
            Check("TZID converte para o fuso local", e.Count == 1 && Math.Abs((e[0].Start - expected).TotalMinutes) < 1, e.Count == 1 ? e[0].Start.ToString("s") : "sem evento");
        }
        else Console.WriteLine("  skip TZID (runtime sem fusos IANA)");
    }

    static void TaskRecurrence()
    {
        Console.WriteLine("tarefas: recorrência");
        var due = new DateTime(2026, 1, 31, 9, 30, 0);
        var daily = new TaskItem { Repeat = TaskRepeat.Daily, RemindAt = due, FirstOccurrencePending = true };
        Check("lembrete diário abre a tarefa e agenda amanhã", TasksStore.AdvanceDue(daily, due)
            && !daily.Done && daily.RemindAt == due.AddDays(1));
        TasksStore.ToggleDone(daily, due.AddMinutes(5));
        Check("concluir depois do lembrete não pula amanhã", daily.Done && daily.RemindAt == due.AddDays(1));
        TasksStore.ToggleDone(daily, due.AddMinutes(10));
        TasksStore.ToggleDone(daily, due.AddMinutes(15));
        Check("desfazer e concluir novamente não avança o ciclo", daily.Done && daily.RemindAt == due.AddDays(1));
        Check("novo ciclo reabre a tarefa", TasksStore.AdvanceDue(daily, due.AddDays(1))
            && !daily.Done && daily.RemindAt == due.AddDays(2));
        Check("tique repetido não avança uma segunda vez", !TasksStore.AdvanceDue(daily, due.AddDays(1)));
        TasksStore.ToggleDone(daily, due.AddDays(4));
        Check("conclusão antes do tique atrasado salta só os ciclos vencidos", daily.Done
            && daily.RemindAt == due.AddDays(5) && !TasksStore.AdvanceDue(daily, due.AddDays(4)));

        var weekly = new TaskItem { Repeat = TaskRepeat.Weekly, RemindAt = due, FirstOccurrencePending = true };
        TasksStore.ToggleDone(weekly, due.AddHours(-1));
        Check("conclusão antecipada da primeira tarefa semanal agenda a semana seguinte", weekly.Done
            && weekly.RemindAt == due.AddDays(7) && !weekly.FirstOccurrencePending);
        TasksStore.ToggleDone(weekly, due.AddMinutes(-30));
        Check("desfazer antes do lembrete restaura a primeira ocorrência", !weekly.Done
            && weekly.RemindAt == due && weekly.FirstOccurrencePending && weekly.PreviousRemindAt == null);
        TasksStore.ToggleDone(weekly, due.AddMinutes(-15));
        weekly = JsonSerializer.Deserialize<TaskItem>(JsonSerializer.Serialize(weekly, Settings.JsonOpt), Settings.JsonOpt)!;
        TasksStore.ToggleDone(weekly, due);
        Check("desfazer após o horário original mantém o próximo ciclo", !weekly.Done
            && weekly.RemindAt == due.AddDays(7) && !weekly.FirstOccurrencePending && weekly.PreviousRemindAt == null);
        TasksStore.ToggleDone(weekly, due);
        Check("conclusão antecipada repetida conserva a próxima semana", weekly.Done && weekly.RemindAt == due.AddDays(7));
        Check("ciclo posterior reabre sem restaurar o lembrete anterior", TasksStore.AdvanceDue(weekly, due.AddDays(7))
            && !weekly.Done && weekly.RemindAt == due.AddDays(14) && weekly.PreviousRemindAt == null);
        Check("ciclos semanais vencidos avançam até a próxima ocorrência futura", TasksStore.AdvanceDue(weekly, due.AddDays(20))
            && !weekly.Done && weekly.RemindAt == due.AddDays(21));

        var monthly = new TaskItem { Repeat = TaskRepeat.Monthly, RemindAt = due, MonthlyDay = 31 };
        var feb = new DateTime(2026, 2, 28, 9, 30, 0);
        var mar = new DateTime(2026, 3, 31, 9, 30, 0);
        Check("dia 31 é limitado em fevereiro", TasksStore.AdvanceDue(monthly, due) && monthly.RemindAt == feb);
        var reloaded = JsonSerializer.Deserialize<TaskItem>(JsonSerializer.Serialize(monthly, Settings.JsonOpt), Settings.JsonOpt)!;
        Check("dia original sobrevive ao JSON e volta em março", reloaded.MonthlyDay == 31
            && TasksStore.AdvanceDue(reloaded, feb) && reloaded.RemindAt == mar);
        Check("meses perdidos preservam o dia original", TasksStore.AdvanceDue(monthly, new DateTime(2026, 4, 1))
            && monthly.RemindAt == new DateTime(2026, 4, 30, 9, 30, 0));
        Check("fevereiro bissexto preserva o dia e horário", TasksStore.NextRepeat(new DateTime(2028, 1, 30, 9, 30, 0), TaskRepeat.Monthly, 30)
            == new DateTime(2028, 2, 29, 9, 30, 0));
        var legacy = new TaskItem { Created = due, Repeat = TaskRepeat.Monthly, RemindAt = feb };
        Check("tarefa mensal antiga recupera o dia original da criação", TasksStore.AdvanceDue(legacy, feb)
            && legacy.RemindAt == mar && legacy.MonthlyDay == 31);
        TasksStore.ToggleDone(legacy, feb);
        Check("tarefa antiga não pula lembrete futuro ao concluir", legacy.Done && legacy.RemindAt == mar);

        var legacyFirst = JsonSerializer.Deserialize<TaskItem>("""
            {"Created":"2026-01-31T08:00:00","Repeat":"Daily","RemindAt":"2026-01-31T09:30:00"}
            """, Settings.JsonOpt)!;
        Check("JSON legado identifica primeira ocorrência no dia da criação", legacyFirst.FirstOccurrencePending);
        TasksStore.ToggleDone(legacyFirst, due.AddMinutes(-10));
        Check("conclusão antecipada da tarefa legada agenda o próximo ciclo", legacyFirst.Done
            && legacyFirst.RemindAt == due.AddDays(1) && legacyFirst.PreviousRemindAt == due);
        var legacyNext = JsonSerializer.Deserialize<TaskItem>("""
            {"Created":"2026-01-31T10:00:00","Repeat":"Monthly","RemindAt":"2026-02-28T09:30:00"}
            """, Settings.JsonOpt)!;
        Check("JSON legado identifica primeira ocorrência mensal após horário passado", legacyNext.FirstOccurrencePending);
        TasksStore.ToggleDone(legacyNext, due.AddDays(1));
        Check("primeira ocorrência mensal legada mantém dia original", legacyNext.Done && legacyNext.RemindAt == mar);
        var legacyLater = JsonSerializer.Deserialize<TaskItem>("""
            {"Created":"2026-01-31T08:00:00","Repeat":"Daily","RemindAt":"2026-02-01T09:30:00"}
            """, Settings.JsonOpt)!;
        TasksStore.ToggleDone(legacyLater, due);
        Check("JSON legado com ciclo já avançado conserva o lembrete", legacyLater.Done
            && !legacyLater.FirstOccurrencePending && legacyLater.RemindAt == due.AddDays(1));
        var explicitState = JsonSerializer.Deserialize<TaskItem>("""
            {"Created":"2026-01-31T08:00:00","Repeat":"Daily","RemindAt":"2026-01-31T09:30:00","FirstOccurrencePending":false}
            """, Settings.JsonOpt)!;
        Check("JSON novo preserva primeira ocorrência explicitamente processada", !explicitState.FirstOccurrencePending);

        var invalid = JsonSerializer.Deserialize<TaskItem>("""
            {"Created":"2026-01-31T08:00:00","Repeat":99,"RemindAt":"2026-01-31T09:30:00"}
            """, Settings.JsonOpt)!;
        TasksStore.ToggleDone(invalid, due);
        Check("recorrência inválida permite concluir sem avançar", invalid.Done && invalid.RemindAt == due);
        TasksStore.ToggleDone(invalid, due);
        Check("recorrência inválida processa como lembrete único", TasksStore.AdvanceDue(invalid, due)
            && invalid.Alerted && !TasksStore.AdvanceDue(invalid, due.AddDays(1)) && invalid.RemindAt == due);

        var once = new TaskItem { RemindAt = due };
        Check("lembrete único avisa apenas uma vez", TasksStore.AdvanceDue(once, due) && once.Alerted
            && !TasksStore.AdvanceDue(once, due.AddDays(1)) && once.RemindAt == due);
        var completed = new TaskItem { RemindAt = due, Done = true };
        Check("lembrete único concluído não dispara", !TasksStore.AdvanceDue(completed, due));
        var noReminder = new TaskItem { Repeat = TaskRepeat.Daily };
        TasksStore.ToggleDone(noReminder, due);
        Check("tarefa sem lembrete conserva a conclusão normal", noReminder.Done && noReminder.RemindAt == null
            && !TasksStore.AdvanceDue(noReminder, due));
    }

    static void TaskUndoAfterDue()
    {
        Console.WriteLine("tarefas: desfazer após o próximo vencimento");
        if (Application.Current == null) _ = new Application();
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        bool previousBanner = Settings.Current.BannerEnabled;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        const string text = "Regressão do próximo vencimento";
        try
        {
            Settings.DataDir = dir;
            Settings.Ephemeral = true;
            Settings.Current.BannerEnabled = false;
            var due = new DateTime(2026, 2, 1, 9, 30, 0);
            var next = due.AddDays(1);
            var now = next.AddMinutes(5);
            var store = new TasksStore();
            store.Add(text, 1, TaskRepeat.Daily, due);
            var task = store.Items.Single();

            TasksStore.ToggleDone(task, due.AddMinutes(-10));
            Check("conclusão antecipada guarda o vencimento original", task.Done
                && task.RemindAt == next && task.PreviousRemindAt == due);
            TasksStore.ToggleDone(task, now);
            Check("desfazer depois do próximo vencimento mantém o ciclo pendente", !task.Done
                && task.RemindAt == next && task.PreviousRemindAt == null && !task.FirstOccurrencePending);

            var copy = JsonSerializer.Deserialize<TaskItem>(JsonSerializer.Serialize(task, Settings.JsonOpt), Settings.JsonOpt)!;
            Check("próximo vencimento ainda pode ser processado por AdvanceDue", TasksStore.AdvanceDue(copy, now)
                && !copy.Done && copy.RemindAt == next.AddDays(1));

            store.CheckDue(now);
            Check("CheckDue publica o alerta do ciclo vencido", Hub.Inbox.Count(item => item.Source == "Tarefas"
                && item.Text == text && item.Important) == 1 && task.RemindAt == next.AddDays(1));
            store.CheckDue(now);
            Check("tique repetido não duplica o alerta", Hub.Inbox.Count(item => item.Source == "Tarefas" && item.Text == text) == 1);
        }
        finally
        {
            foreach (var item in Hub.Inbox.Where(item => item.Source == "Tarefas" && item.Text == text).ToList())
                Hub.Inbox.Remove(item);
            Settings.Current.BannerEnabled = previousBanner;
            Settings.DataDir = previousDir;
            Settings.Ephemeral = previousEphemeral;
            Directory.Delete(dir, true);
        }
    }

    static void LogRotation()
    {
        Console.WriteLine("log: rotação");
        string dir = TempDir(); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "log.txt");
        File.WriteAllText(path, "a");
        Log.Rotate(path);
        File.WriteAllText(path, "b");
        Log.Rotate(path);
        Check("vira log.1.txt", File.Exists(path + ".1"));
        Check("mantém no máximo dois arquivos girados", File.Exists(path + ".2") && !File.Exists(path + ".3"));
        Check("o arquivo atual foi movido, não apagado", !File.Exists(path));
        Directory.Delete(dir, true);
    }

    static void Durations()
    {
        Console.WriteLine("CLI: durações");
        bool ok;
        ok = Cli.TryDuration("25m", out var a); Check("25m", ok && a == 1500, $"{a}");
        ok = Cli.TryDuration("1h30m", out var b); Check("1h30m", ok && b == 5400, $"{b}");
        ok = Cli.TryDuration("90s", out var c); Check("90s", ok && c == 90, $"{c}");
        ok = Cli.TryDuration("45", out var d); Check("45 (minutos)", ok && d == 2700, $"{d}");
        Check("texto inválido", !Cli.TryDuration("abc", out _));
    }

    static void DiagnosticsGroups()
    {
        Console.WriteLine("diagnóstico");
        Diagnostics.Clear();
        for (int i = 0; i < 3; i++) Diagnostics.Record(new InvalidOperationException("mesma coisa"));
        Diagnostics.Record(new ArgumentException("outra"));
        var top = Diagnostics.Top(5);
        Check("agrupa por assinatura", top.Count == 2, $"grupos {top.Count}");
        Check("conta repetições", top[0].Count == 3, $"n={top[0].Count}");
        Check("total de erros", Diagnostics.Errors == 4);
        Check("relatório cita a exceção", Diagnostics.Report().Contains("InvalidOperationException"));
        Diagnostics.Clear();
    }

    static void IpcReaderTests()
    {
        Console.WriteLine("IPC: leitura limitada e cancelamento");
        string? Read(string text, int limit = 16, CancellationToken token = default)
        {
            using var reader = new StringReader(text);
            return Ipc.ReadBoundedLineAsync(reader, limit, token).GetAwaiter().GetResult();
        }

        Check("IPC aceita linha terminada por LF", Read("mensagem\noutra") == "mensagem");
        Check("IPC aceita linha terminada por CRLF", Read("mensagem\r\noutra") == "mensagem");
        Check("IPC aceita CR sozinho", Read("mensagem\routra") == "mensagem");
        Check("IPC aceita mensagem final sem quebra de linha", Read("mensagem") == "mensagem");
        Check("IPC distingue EOF vazio de linha vazia", Read("") == null && Read("\n") == "");

        string full = new('x', Ipc.MaxMessageChars);
        Check("IPC aceita o limite exato com quebra de linha ou EOF", Read(full + "\r\n", Ipc.MaxMessageChars) == full && Read(full, Ipc.MaxMessageChars) == full);
        bool exceeded = false;
        try { Read(full + "x\n", Ipc.MaxMessageChars); }
        catch (InvalidDataException) { exceeded = true; }
        Check("IPC recusa mais de 256 Ki caracteres sem materializar linha ilimitada", exceeded);

        string command = JsonSerializer.Serialize(new IpcMessage { Type = "notify", Text = new string('\uFFFF', 32767) });
        Check("IPC aceita linha de comando extensa que o JSON escapa", Read(command + "\n", Ipc.MaxMessageChars) == command);

        using var interrupted = new CancellationTokenSource();
        interrupted.Cancel();
        bool cancelled = false;
        try { Read("mensagem", token: interrupted.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check("IPC honra cancelamento antes de iniciar a leitura", cancelled);

        // Nome privado por execução: não disputa o pipe do TzOrbity nem envia mensagens à instância real.
        string pipeName = "TzOrbity.Tests." + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
        using var connectDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var connected = server.WaitForConnectionAsync(connectDeadline.Token);
        client.Connect(3000);
        connected.GetAwaiter().GetResult();
        using var streamReader = new StreamReader(server);
        using var readDeadline = new CancellationTokenSource();
        var reading = Ipc.ReadBoundedLineAsync(streamReader, Ipc.MaxMessageChars, readDeadline.Token);
        readDeadline.CancelAfter(50);
        cancelled = false;
        try { reading.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        catch (TimeoutException) { }
        Check("IPC cancela leitura realmente bloqueada por cliente conectado sem mensagem", cancelled);
    }

    static void Supervisor()
    {
        Console.WriteLine("supervisor de serviços");
        Check("espera dobra a cada tentativa", Health.Backoff(1).TotalSeconds == 60 && Health.Backoff(2).TotalSeconds == 120 && Health.Backoff(3).TotalSeconds == 240);
        Check("espera tem teto de 15 min", Health.Backoff(9).TotalMinutes == 15);

        bool broken = false;
        int calls = 0;
        var w = Health.Track("teste", "Serviço de teste", broken: () => broken, restart: () => { calls++; return Task.CompletedTask; });
        var t0 = DateTime.Now.AddMinutes(-10);   // no passado: deixa o LastOk real ficar depois do reinício

        Health.TickAsync(t0).GetAwaiter().GetResult();
        Check("serviço saudável não é reiniciado", calls == 0);

        broken = true;
        Health.TickAsync(t0).GetAwaiter().GetResult();
        Check("quebrado é reiniciado", calls == 1, $"n={calls}");
        Health.TickAsync(t0.AddSeconds(30)).GetAwaiter().GetResult();
        Check("a espera segura a tentativa seguinte", calls == 1, $"n={calls}");
        Health.TickAsync(t0.AddSeconds(61)).GetAwaiter().GetResult();
        Check("passada a espera, tenta de novo", calls == 2, $"n={calls}");
        Check("conta as tentativas", w.Restarts == 2, $"n={w.Restarts}");
        Check("resumo cita o serviço", w.Summary(DateTime.Now).Contains("Serviço de teste"));

        broken = false;
        Health.Ok("teste");
        Health.TickAsync(t0.AddSeconds(120)).GetAwaiter().GetResult();
        Check("recuperado zera o backoff", w.Restarts == 0, $"n={w.Restarts}");
        Check("último sucesso registrado", w.LastOk != null);

        // Desligado nas configurações: nem reinicia, nem aparece como "ok".
        int offCalls = 0;
        var off = Health.Track("desligado", "Desligado", enabled: () => false, broken: () => true, restart: () => { offCalls++; return Task.CompletedTask; });
        Health.TickAsync(t0.AddHours(1)).GetAwaiter().GetResult();
        Check("serviço desligado não é reiniciado", offCalls == 0, $"n={offCalls}");
        Check("resumo diz desligado, não ok", off.Summary(t0).Contains("desligado"));

        // Limite de tentativas: um serviço que nunca volta não fica reiniciando para sempre.
        int capped = 0;
        var stop = Health.Track("limite", "Limite", broken: () => true, restart: () => { capped++; return Task.CompletedTask; });
        for (int i = 0; i < 12; i++) Health.TickAsync(t0.AddMinutes(i * 5)).GetAwaiter().GetResult();
        Check("para depois do limite de tentativas", capped == ServiceWatch.MaxAttempts, $"n={capped}");
        Check("resumo avisa que desistiu", stop.Summary(t0).Contains("desisti"));

        // Reinício que trava (SMTC pendurado) não pode prender o supervisor.
        Health.RestartTimeout = TimeSpan.FromMilliseconds(50);
        int hangCalls = 0;
        bool hanging = true;
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hang = Health.Track("travado", "Travado", broken: () => hanging,
            restart: () => ++hangCalls == 1 ? pending.Task : Task.CompletedTask);
        var waiting = Health.TickAsync(t0.AddHours(2));
        var overlapping = Health.TickAsync(t0.AddHours(3));
        Check("tique concorrente não abre outro reinício", overlapping.IsCompleted && hangCalls == 1);
        waiting.GetAwaiter().GetResult();
        Check("reinício travado não bloqueia o passo", hangCalls == 1, $"n={hangCalls}");
        Check("o prazo vira uma falha registrada", hang.LastError.Contains("sem resposta"), hang.LastError);
        Health.TickAsync(t0.AddHours(3)).GetAwaiter().GetResult();
        Check("prazo expirado não permite reiniciar enquanto a tarefa original roda", hangCalls == 1 && hang.Restarts == 1 && hang.RestartPending);
        pending.SetException(new IOException("falha tardia do serviço de teste"));
        Health.TickAsync(t0.AddHours(4)).GetAwaiter().GetResult();
        Check("falha tardia libera próxima tentativa sem sobreposição", hangCalls == 2 && hang.Restarts == 2 && !hang.RestartPending);
        hanging = false;
        Health.RestartTimeout = TimeSpan.FromSeconds(30);

        var blocking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int afterStop = 0;
        var blocker = Health.Track("parada-bloqueada", "Parada bloqueada", broken: () => !blocking.Task.IsCompleted, restart: () => blocking.Task);
        Health.Track("depois-da-parada", "Depois da parada", broken: () => true, restart: () => { afterStop++; return Task.CompletedTask; });
        var stopping = Health.TickAsync(t0.AddHours(5));
        Check("supervisor espera tarefa em andamento", blocker.RestartPending);
        Health.Stop();
        blocking.SetResult();
        stopping.GetAwaiter().GetResult();
        Check("parar supervisor impede abrir os próximos reinícios do tique", afterStop == 0);
    }

    static void IsolateTests()
    {
        Console.WriteLine("isolamento de falhas por módulo");
        bool ran = false;
        Check("ação que passa devolve verdadeiro", Isolate.Run("teste", () => ran = true) && ran);

        long errors = TzOrbity.Diagnostics.Errors;
        bool threw = false, ok = true;
        try { ok = Isolate.Run("teste", () => throw new InvalidOperationException("quebrou")); }
        catch { threw = true; }
        Check("ação que lança não propaga e devolve falso", !threw && !ok);
        Check("falha isolada entra no diagnóstico", TzOrbity.Diagnostics.Errors == errors + 1);
        var sig = TzOrbity.Diagnostics.Recent(1).FirstOrDefault()?.Signature ?? "";
        Check("a mensagem registrada nomeia o módulo", sig.Contains("módulo teste") && sig.Contains("quebrou"));

        bool next = false;
        Check("a ação seguinte roda normalmente", Isolate.Run("teste", () => next = true) && next);
        TzOrbity.Diagnostics.Clear();
    }

    sealed class FaultPageStub : IPage
    {
        public int ShownCount, HiddenCount;
        public FrameworkElement View => null!;
        public bool KeepOpen => false;
        public void Shown() => ShownCount++;
        public void Hidden() => HiddenCount++;
    }

    static void FaultTests()
    {
        Console.WriteLine("--fault: falha isolada em Shown e Hidden");
        long errors = TzOrbity.Diagnostics.Errors;
        var page = new FaultPageStub();
        try
        {
            IslandWindow.FaultPage = "teste";
            IslandWindow.FaultPhase = "shown";
            bool threw = false;
            try { IslandWindow.PageShown("teste", page); } catch { threw = true; }
            var shown = TzOrbity.Diagnostics.Recent(1).FirstOrDefault()?.Signature ?? "";
            Check("falha em Shown não propaga, não executa a página e nomeia a fase",
                !threw && page.ShownCount == 0 && TzOrbity.Diagnostics.Errors == errors + 1
                && shown.Contains("(mostrar)") && shown.Contains("falha simulada"));
            IslandWindow.PageHidden("teste", page);
            Check("fase diferente não injeta falha", page.HiddenCount == 1 && TzOrbity.Diagnostics.Errors == errors + 1);

            IslandWindow.FaultPhase = "hidden";
            threw = false;
            try { IslandWindow.PageHidden("teste", page); } catch { threw = true; }
            var hidden = TzOrbity.Diagnostics.Recent(1).FirstOrDefault()?.Signature ?? "";
            Check("falha em Hidden não propaga, não executa a página e nomeia a fase",
                !threw && page.HiddenCount == 1 && TzOrbity.Diagnostics.Errors == errors + 2
                && hidden.Contains("(ocultar)") && hidden.Contains("falha simulada"));

            IslandWindow.PageShown("outra", page);
            Check("outra página não recebe a falha", page.ShownCount == 1 && TzOrbity.Diagnostics.Errors == errors + 2);

            IslandWindow.FaultPage = null;
            IslandWindow.FaultPhase = null;
            IslandWindow.PageShown("teste", page);
            IslandWindow.PageHidden("teste", page);
            Check("sem falha configurada as fases rodam normalmente",
                page.ShownCount == 2 && page.HiddenCount == 2 && TzOrbity.Diagnostics.Errors == errors + 2);
        }
        finally
        {
            IslandWindow.FaultPage = null;
            IslandWindow.FaultPhase = null;
            TzOrbity.Diagnostics.Clear();
        }
    }

    /// <summary>Troca Clássico <-> Flutuante: a mesma ligação do arraste, puxada por mola.</summary>
    static void StyleHopTests()
    {
        Console.WriteLine("troca de formato");
        foreach (double dt in new[] { 1 / 144.0, 1 / 60.0, 1 / 30.0 })
        {
            string hz = $"{1 / dt:0} Hz";
            var bond = new EdgeBond();
            var hop = new StyleHop(bond);
            hop.Start(off: true, fresh: true, edge: 0);
            Check($"{hz}: parte encostada, com os ombros inteiros", bond.Linked && hop.Gap == 0 && hop.Ears == 1);
            int cuts = 0, joins = 0, steps = 0; double top = 0; bool was = true;
            void Run()
            {
                cuts = joins = steps = 0; top = 0; was = bond.Linked;
                while (hop.Step(dt, 0) && steps++ < 2000)
                {
                    top = Math.Max(top, hop.Gap);
                    if (was && !bond.Linked) cuts++;
                    if (!was && bond.Linked) joins++;
                    was = bond.Linked;
                }
            }
            Run();
            Check($"{hz}: descola rompendo uma vez e assenta no respiro do Flutuante", cuts == 1 && joins == 0 && !bond.Linked
                && Math.Abs(hop.Gap - Tz.Bond.Rest) < .01 && hop.Ears < .01, $"rompeu {cuts}, religou {joins}, parou em {hop.Gap:0.00}");
            Check($"{hz}: a puxada cabe na folga da região de clique", top >= Tz.Bond.HopReach && top < Tz.Bond.Rest + Tz.Bond.HopRoom, $"máximo {top:0.0}");
            Check($"{hz}: descolar termina em até 1,2 s", steps * dt <= 1.2, $"{steps * dt:0.00} s");
            hop.End();
            Check($"{hz}: ao terminar, a ligação volta às medidas do arraste", bond.Reach == Tz.Bond.Reach && bond.Contact == Tz.Bond.Contact);

            hop.Start(off: false, fresh: true, edge: 0);
            Check($"{hz}: cola partindo solta", !bond.Linked && hop.Gap == Tz.Bond.Rest);
            Run();
            Check($"{hz}: cola ligando uma vez e assenta na borda", joins == 1 && cuts == 0 && bond.Linked && hop.Gap < .06 && steps * dt <= 1.2,
                $"ligou {joins}, parou em {hop.Gap:0.00}, {steps * dt:0.00} s");

            // Desistir no meio: segue da distância em que está, sem salto, e termina no último formato.
            hop.Start(off: true, fresh: true, edge: 0);
            for (int i = 0; i * dt < .15; i++) hop.Step(dt, 0);
            double mid = hop.Gap;
            hop.Start(off: false, fresh: false, edge: 0);
            Check($"{hz}: inverter no meio não salta", hop.Gap == mid && mid > 0);
            Run();
            Check($"{hz}: inverter no meio volta à borda", bond.Linked && hop.Gap < .06);

            // Ilha solta no meio da tela: só a forma muda.
            hop.Start(off: true, fresh: true, edge: 200);
            for (int i = 0; i < 400 && hop.Step(dt, 200); i++) if (bond.Linked) cuts = -1;
            Check($"{hz}: longe da borda não há pescoço", !bond.Linked && bond.Tip == 0 && cuts != -1);
            hop.End();
        }
        Check("capa da pílula: cheia a partir de 28 DIP e menor abaixo", IslandWindow.PillArt(36) == 22 && IslandWindow.PillArt(28) == 22
            && IslandWindow.PillArt(20) == 14 && IslandWindow.PillArt(5) == 8);
    }

    static void BondTests()
    {
        Console.WriteLine("descolar e grudar: pescoço, ruptura e contato");
        const double body = 89, ear = 10.5, round = 17;
        double Corner(double g) => Math.Max(0, -EdgeBond.Shoulder(g, ear, round));
        bool thins = true, fits = true;
        double last = double.MaxValue;
        for (double g = 0; g <= Tz.Bond.Reach; g += 0.5)
        {
            double n = EdgeBond.Half(g, body, Corner(g));
            thins &= n <= last + 1e-9 && n >= 0;
            fits &= n + EdgeBond.Fillet(g) <= body - Corner(g) + 1e-9;
            last = n;
        }
        Check("pescoço só afina com a distância", thins);
        Check("pé do pescoço cabe na parte reta do topo da ilha", fits);
        Check("encostado cobre o corpo; ao romper fica na largura mínima", EdgeBond.Half(0, body, 0) == body
            && Math.Abs(EdgeBond.Half(Tz.Bond.Reach, body, round) - Tz.Bond.MinHalf) < 1e-9);
        Check("canto vai de ombro côncavo a redondo", EdgeBond.Shoulder(0, ear, round) == ear
            && Math.Abs(EdgeBond.Shoulder(Tz.Bond.EarFade, ear, round)) < 1e-9 && EdgeBond.Shoulder(60, ear, round) == -round);

        Check("solta e parada tem o raio cheio que a região de clique usa", EdgeBond.Shoulder(Tz.Bond.Contact, ear, 28) == -28);

        bool reduced = SystemMotion.Reduced;
        SystemMotion.Reduced = false;
        try
        {
            var b = new EdgeBond();
            b.Reset(0);
            b.Step(Tz.Bond.Reach - 1, 0.016);
            Check("antes do limite segue presa e é puxada de volta", b.Linked && b.Pulls(Tz.Bond.Reach - 1));
            b.Step(Tz.Bond.Reach, 0.016);
            Check("no limite rompe e deixa pontas", !b.Linked && b.Tip > 0 && !b.Pulls(Tz.Bond.Reach));
            b.Step(Tz.Bond.Contact + 1, 0.016);
            Check("não religa logo abaixo do limite (histerese)", !b.Linked);
            for (int i = 0; i < 120; i++) b.Step(Tz.Bond.Contact + 1, 0.016);
            Check("pontas somem e a ligação assenta", b.Settled && b.Tip == 0);
            b.Step(Tz.Bond.Contact, 0.016);
            Check("contato liga começando pelo centro", b.Linked && b.Joint < 0.3);
            for (int i = 0; i < 120; i++) b.Step(Tz.Bond.Contact, 0.016);
            Check("contato abre até a largura toda", b.Settled && Math.Abs(b.Joint - 1) < 1e-9);
            b.Reset(200);
            Check("gesto que parte do meio da tela começa solto", !b.Linked && b.Settled);
        }
        finally { SystemMotion.Reduced = reduced; }

        // Região de clique da ilha solta: cobre o corpo e deixa os ombros livres para o app de baixo.
        foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            var rects = TzOrbity.HitRegion.Island(false, dpi, 200, 35, 0, 0, 19, 0, detached: true);
            bool Hit(double x, double y) => rects.Any(r => x * dpi >= r.X && x * dpi < r.X + r.Width && y * dpi >= r.Y && y * dpi < r.Y + r.Height);
            Check($"região solta a {dpi:0.##}x sem ombros", Hit(100, 1) && Hit(100, 33) && Hit(13, 17) && Hit(187, 17) && !Hit(5, 1) && !Hit(195, 1) && !Hit(11.5, 1));
        }

        // A silhueta mutável continua idêntica ao notch de sempre quando encostada.
        var path = new NotchPath();
        path.Update(200, 36, 11, 17);
        var (fill, _) = NotchGeo.Make(200, 36, 11, 17);
        Check("encostada: mesma silhueta de antes", Math.Abs(path.Fill.GetArea() - fill.GetArea()) < 0.5);
        path.Update(200, 36, 11, 17, 0, -17, true);
        var bounds = path.Fill.Bounds;
        Check("solta: só o corpo, com o topo redondo", Math.Abs(bounds.Left - 11) < 0.01 && Math.Abs(bounds.Right - 189) < 0.01
            && !path.Fill.FillContains(new System.Windows.Point(12, 1)) && path.Fill.FillContains(new System.Windows.Point(100, 1)));
    }

    static void CometTests()
    {
        Console.WriteLine("cometa ao abrir: curva, batida e opções");
        const double w = 1000, h = 800, cx = 500, top = 24;
        var (rx, ry) = CometIntro.Orbit(w, h, cx, top);
        var big = CometIntro.Orbit(1600, 900, 800, top);
        Check("laço tem largura/altura fixas e cabe na área",
            Math.Abs(rx - Tz.Comet.OrbitWidth / 2) < 1e-9 && Math.Abs(ry - Tz.Comet.OrbitHeight / 2) < 1e-9
            && Math.Abs(big.Rx - rx) < 1e-9 && Math.Abs(big.Ry - ry) < 1e-9);
        var small = CometIntro.Orbit(200, 120, 100, 10);
        Check("tela pequena encolhe o laço sem sair da área", small.Rx > 0 && small.Rx < rx
            && CometIntro.Fit(200, 120, 100, 10, rx, ry) < 1);

        var start = CometIntro.Sample(0, w, h, cx, top);
        var end = CometIntro.Sample(1, w, h, cx, top);
        Check("sai e volta ao centro do topo",
            Math.Abs(start.X - cx) < 1e-9 && Math.Abs(start.Y - top) < 1e-9 && start.Scale == 0
            && Math.Abs(end.X - cx) < 1e-9 && Math.Abs(end.Y - top) < 1e-9 && end.Scale == 1);
        double k = Tz.Comet.Skew;
        var early = CometIntro.Sample(1e-3, w, h, cx, top);
        Check("sai para a direita, logo abaixo do topo", early.X > cx && early.Y > top && early.Y < top + 5);

        var right = CometIntro.Around(0.25, cx, top, rx, ry);
        var bottom = CometIntro.Around(0.5, cx, top, rx, ry);
        var left = CometIntro.Around(0.75, cx, top, rx, ry);
        Check("dá uma volta completa na diagonal (direita, baixo, esquerda)",
            Math.Abs(right.X - (cx + rx + k * ry)) < 1e-6
            && Math.Abs(right.Y - (top + ry)) < 1e-6
            && Math.Abs(bottom.X - (cx + 2 * k * ry)) < 1e-6
            && Math.Abs(bottom.Y - (top + 2 * ry)) < 1e-6
            && Math.Abs(left.X - (cx - rx + k * ry)) < 1e-6
            && Math.Abs(left.Y - (top + ry)) < 1e-6,
            $"direita {right.X:0.0},{right.Y:0.0} · baixo {bottom.X:0.0},{bottom.Y:0.0} · esquerda {left.X:0.0},{left.Y:0.0}");
        var apex = CometIntro.Around(0, cx, top, rx, ry);
        Check("o cometa cresce embaixo (perto) e encolhe no topo (longe)", bottom.Depth > 1 && apex.Depth < 1);

        const int steps = 200;
        bool grows = true;
        double slowest = double.MaxValue, slowestAt = 0;
        for (int i = 0; i < steps; i++)
        {
            double v = CometIntro.Sweep((i + 1.0) / steps) - CometIntro.Sweep((double)i / steps);
            grows &= v > 0;
            if (v < slowest) { slowest = v; slowestAt = (i + 0.5) / steps; }
        }
        double leave = CometIntro.Sweep(1.0 / steps), arrive = Math.Tau - CometIntro.Sweep(1 - 1.0 / steps);
        Check("giro vai de 0 a 360° sem voltar", grows && CometIntro.Sweep(0) == 0 && Math.Abs(CometIntro.Sweep(1) - Math.Tau) < 1e-9);
        Check("meio do voo é o trecho mais lento", slowestAt is > 0.25 and < 0.75, $"mais lento em t={slowestAt:0.000}");
        Check("chegada é pelo menos 2x mais rápida que a saída", arrive >= 2 * leave, $"razão {arrive / leave:0.00}");

        bool onOrbit = true, bounded = true, scaleOk = true;
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            var p = CometIntro.Sample(t, w, h, cx, top);
            double px = p.X - cx, py = p.Y - top;
            double bx = px - k * py, ex = bx / rx, ey = (py - ry) / ry;
            onOrbit &= Math.Abs(ex * ex + ey * ey - 1) < 1e-6;
            bounded &= p.X >= 0 && p.X <= w && p.Y >= top - 1e-9 && p.Y <= h;
            scaleOk &= p.Scale is >= 0 and <= 1 && (t >= Tz.Comet.EntryFade || p.Scale < 1);
        }
        Check("todos os pontos ficam na elipse cisalhada, abaixo do topo e dentro da área", onOrbit && bounded);
        Check("escala de entrada fica entre 0 e 1 e completa no início do voo", scaleOk
            && CometIntro.Sample(Tz.Comet.EntryFade, w, h, cx, top).Scale == 1);

        var levels = new[] { MotionIntensity.Discreet, MotionIntensity.Natural, MotionIntensity.Expressive };
        Check("intensidade muda duração, laço e mola sem sair dos limites",
            CometIntro.Duration(MotionIntensity.Discreet) < CometIntro.Duration(MotionIntensity.Natural)
            && CometIntro.Duration(MotionIntensity.Natural) < CometIntro.Duration(MotionIntensity.Expressive)
            && CometIntro.Orbit(w, h, cx, top, MotionIntensity.Discreet).Rx < rx
            && rx < CometIntro.Orbit(w, h, cx, top, MotionIntensity.Expressive).Rx
            && CometIntro.IslandFrom(MotionIntensity.Expressive) < Tz.Comet.ScaleFrom
            && Tz.Comet.ScaleFrom < CometIntro.IslandFrom(MotionIntensity.Discreet)
            && CometIntro.IslandSpring(MotionIntensity.Expressive).K > Tz.Springs.Comet.K
            && CometIntro.IslandSpring(MotionIntensity.Discreet).K < Tz.Springs.Comet.K);
        Check("ilha nasce menos achatada que estreita", levels.All(i =>
            CometIntro.IslandFromY(i) > CometIntro.IslandFrom(i) && CometIntro.IslandFromY(i) < 1));
        Check("intensidade muda a quantidade de grãos e faíscas",
            CometIntro.Amount(Tz.Comet.Motes, MotionIntensity.Discreet) < Tz.Comet.Motes
            && CometIntro.Amount(Tz.Comet.Motes, MotionIntensity.Natural) == Tz.Comet.Motes
            && CometIntro.Amount(Tz.Comet.Motes, MotionIntensity.Expressive) > Tz.Comet.Motes);

        Check("sucção começa em GatherFrom e completa na batida",
            CometIntro.Pull(0) == 0 && CometIntro.Pull(Tz.Comet.GatherFrom) == 0
            && CometIntro.Pull((1 + Tz.Comet.GatherFrom) / 2) is > 0 and < 1 && Math.Abs(CometIntro.Pull(1) - 1) < 1e-9);

        foreach (var level in levels)
        {
            var (orx, ory) = CometIntro.Orbit(w, h, cx, top, level);
            double flight = CometIntro.Duration(level);
            int motes = CometIntro.Amount(Tz.Comet.Motes, level);
            bool valid = true;
            int alive = 0;
            double far = 0;
            for (int i = 0; i < motes; i++)
            {
                for (int j = 0; j <= steps; j++)
                {
                    var m = CometIntro.Mote(i, motes, (double)j / steps, flight, cx, top, orx, ory);
                    valid &= double.IsFinite(m.X) && double.IsFinite(m.Y) && double.IsFinite(m.Size) && m.Size >= 0
                             && m.Light is >= 0 and <= 1;
                }
                var last = CometIntro.Mote(i, motes, 0.999, flight, cx, top, orx, ory);
                if (last.Light <= 0) continue;
                alive++;
                far = Math.Max(far, Math.Sqrt((last.X - cx) * (last.X - cx) + (last.Y - top) * (last.Y - top)));
            }
            Check($"{level}: grãos finitos e com brilho de 0 a 1", valid);
            Check($"{level}: grãos vivos chegam juntos ao ponto de batida", alive > 0 && far < 3, $"vivos {alive} · mais longe {far:0.00} DIP");

            var (half, below) = CometIntro.Extent(orx, ory);
            bool covers = true;
            for (int j = 0; j <= 400; j++)
            {
                var p = CometIntro.Around(j / 400.0, cx, top, orx, ory);
                covers &= Math.Abs(p.X - cx) <= half && p.Y >= top - 1e-9 && p.Y - top <= below;
            }
            Check($"{level}: área de desenho cobre a órbita inteira", covers);

            int sparks = CometIntro.Amount(Tz.Comet.Sparks, level);
            double scale = CometIntro.RadiusScale(level), maxX = 0, maxY = 0, lastLight = 0;
            bool born = true;
            for (int i = 0; i < sparks; i++)
            {
                born &= CometIntro.Spark(i, sparks, 0.1, cx, top, 150, scale).Light > 0;
                double final = 1;
                for (int j = 1; j <= 240; j++)
                {
                    var sp = CometIntro.Spark(i, sparks, j / 240.0, cx, top, 150, scale);
                    if (sp == default) continue;
                    final = sp.Light;
                    maxX = Math.Max(maxX, Math.Max(Math.Abs(sp.X - cx), Math.Abs(sp.TailX - cx)));
                    maxY = Math.Max(maxY, Math.Max(sp.Y - top, sp.TailY - top));
                }
                lastLight = Math.Max(lastLight, final);
                born &= CometIntro.Spark(i, sparks, Tz.Comet.Afterglow, cx, top, 150, scale) == default;
            }
            Check($"{level}: faíscas ficam dentro da área de desenho", maxX <= half && maxY <= below,
                $"lado {maxX:0.0}/{half:0.0} · abaixo {maxY:0.0}/{below:0.0}");
            Check($"{level}: faíscas nascem na batida e apagam no fim da vida", born && lastLight < 0.05, $"brilho final {lastLight:0.000}");
        }

        bool flashOk = true;
        double flashScale = 0, shockScale = 0, streakScale = 0;
        for (int j = 0; j <= steps; j++)
        {
            double s = Tz.Comet.Afterglow * j / steps;
            var flash = CometIntro.Flash(s); var shock = CometIntro.Shock(s); var streak = CometIntro.Streak(s);
            flashOk &= flash.Scale >= flashScale && shock.Scale >= shockScale && streak.Scale >= streakScale
                       && flash.Opacity is >= 0 and <= 1 && shock.Opacity is >= 0 and <= 1 && streak.Opacity is >= 0 and <= 1
                       && CometIntro.Aura(s) is >= 0 and <= 1;
            (flashScale, shockScale, streakScale) = (flash.Scale, shock.Scale, streak.Scale);
        }
        Check("clarão, onda e risco só crescem e têm opacidade de 0 a 1", flashOk);
        Check("clarão, onda, risco e aura terminam apagados",
            CometIntro.Flash(Tz.Comet.Flash).Opacity == 0 && CometIntro.Shock(Tz.Comet.Shock).Opacity == 0
            && CometIntro.Streak(Tz.Comet.Streak).Opacity == 0 && CometIntro.Aura(Tz.Comet.Afterglow) == 0
            && CometIntro.Aura(0) == 0 && CometIntro.Aura(0.06) > 0.5);
        Check("segunda onda entra atrasada",
            CometIntro.Shock(Tz.Comet.ShockGap / 2, Tz.Comet.ShockGap) == (0, 0)
            && CometIntro.Shock(Tz.Comet.ShockGap / 2).Opacity > 0
            && CometIntro.Shock(Tz.Comet.ShockGap * 2, Tz.Comet.ShockGap).Scale < CometIntro.Shock(Tz.Comet.ShockGap * 2).Scale);

        foreach (var (ow, oh, topR, baseR) in new[] { (150.0, 36.0, 0.0, 18.0), (150.0, 36.0, 18.0, 18.0), (220.0, 40.0, 0.0, 14.0) })
        {
            const int n = 400;
            var from = CometIntro.Outline(0, ow, oh, topR, baseR);
            var to = CometIntro.Outline(1, ow, oh, topR, baseR);
            double min = double.MaxValue, max = 0, sum = 0;
            bool inside = true;
            var prev = from;
            for (int j = 1; j <= n; j++)
            {
                var p = CometIntro.Outline((double)j / n, ow, oh, topR, baseR);
                double d = Math.Sqrt((p.X - prev.X) * (p.X - prev.X) + (p.Y - prev.Y) * (p.Y - prev.Y));
                min = Math.Min(min, d); max = Math.Max(max, d); sum += d;
                inside &= p.X >= -1e-9 && p.X <= ow / 2 + 1e-9 && p.Y >= -1e-9 && p.Y <= oh + 1e-9;
                prev = p;
            }
            double mean = sum / n;
            // Canto vivo (topR 0): a corda que atravessa a quina encurta até 1/raiz(2) do passo.
            Check($"contorno {ow:0}x{oh:0} topo {topR:0}: contínuo, do centro do topo ao centro da base",
                from == (0, 0) && Math.Abs(to.X) < 1e-9 && Math.Abs(to.Y - oh) < 1e-9 && inside
                && max <= mean * 1.01 && min >= mean * (topR > 0 ? 0.99 : 0.7),
                $"passo {min:0.000}..{max:0.000} (médio {mean:0.000})");
        }

        bool coronaOff = true, coronaRange = true;
        for (int j = 0; j <= steps; j++)
        {
            double along = (double)j / steps;
            coronaOff &= CometIntro.Corona(along, 0) == 0 && CometIntro.Corona(along, Tz.Comet.Afterglow) == 0;
            for (int q = 1; q < 20; q++) coronaRange &= CometIntro.Corona(along, Tz.Comet.Afterglow * q / 20) is >= 0 and <= 1;
        }
        // A frente é o ponto mais baixo acima do rastro, que nunca passa de 0,7.
        double Front(double s)
        {
            for (int j = steps; j >= 0; j--) if (CometIntro.Corona((double)j / steps, s) > 0.72) return (double)j / steps;
            return -1;
        }
        double f1 = Front(0.02), f2 = Front(0.1), f3 = Front(0.25);
        Check("contorno começa e termina apagado, com brilho de 0 a 1", coronaOff && coronaRange);
        Check("a luz desce do topo para a base", f1 >= 0 && f1 < 0.35 && f2 > f1 && f3 > f2 && f3 > 0.85,
            $"frente {f1:0.00} → {f2:0.00} → {f3:0.00}");

        foreach (var i in new[] { MotionIntensity.Discreet, MotionIntensity.Natural, MotionIntensity.Expressive })
        {
            var (kx, cxs, ky, cys) = (CometIntro.IslandSpring(i).K, CometIntro.IslandSpring(i).C, CometIntro.IslandSpringY(i).K, CometIntro.IslandSpringY(i).C);
            double x = CometIntro.IslandFrom(i) - 1, vx = 0, y = CometIntro.IslandFromY(i) - 1, vy = 0, peakX = 0, peakY = 0;
            for (int q = 0; q < 2000; q++)
            {
                (x, vx) = Spring.Solve(x, vx, kx, cxs, 0.001);
                (y, vy) = Spring.Solve(y, vy, ky, cys, 0.001);
                peakX = Math.Max(peakX, x); peakY = Math.Max(peakY, y);
            }
            Check($"{i}: a folga da região cobre o quique e a altura não passa do ponto",
                Math.Abs(peakX - CometIntro.Overshoot(i)) < 1e-3 && peakY < 0.005, $"pico {peakX:0.000} folga {CometIntro.Overshoot(i):0.000} altura {peakY:0.000}");
        }

        var allowed = new AppSettings();
        bool oldReduced = SystemMotion.Reduced;
        try
        {
            SystemMotion.Reduced = false;
            Check("opção Cometa ao abrir vem ligada por padrão", allowed.CometIntro
                && JsonSerializer.Deserialize<AppSettings>("{}")!.CometIntro);
            Check("cometa toca no caso normal", CometIntro.Allowed(allowed));
            Check("opção desligada impede o cometa", !CometIntro.Allowed(new AppSettings { CometIntro = false }));
            Check("animações desligadas impedem o cometa", !CometIntro.Allowed(new AppSettings { Animations = false }));
            Check("pré-visualização toca com a opção desligada, mas não sem animações",
                CometIntro.Enabled(new AppSettings { CometIntro = false }, force: true)
                && !CometIntro.Enabled(new AppSettings { Animations = false }, force: true));
            SystemMotion.Reduced = true;
            Check("Reduzir movimento impede o cometa", !CometIntro.Allowed(allowed));
            SystemMotion.Reduced = false;
            Check("harness, sessão efêmera, segunda vez ou ilha oculta impedem o cometa",
                !CometIntro.Allowed(allowed, renderOnly: true) && !CometIntro.Allowed(allowed, ephemeral: true)
                && !CometIntro.Allowed(allowed, played: true) && !CometIntro.Allowed(allowed, visible: false));
        }
        finally { SystemMotion.Reduced = oldReduced; }
    }

    static void LevelControlTests()
    {
        Console.WriteLine("cápsulas e dial de nível (Sistema e Mixer)");
        if (Application.Current == null) _ = new Application();
        Check("a cápsula em zero ainda mostra o círculo do ícone", LevelPill.Reach(0, 200, 40) == 40 && LevelPill.Reach(1, 200, 40) == 200);
        Check("o cursor pega o centro da ponta redonda",
            new[] { 0, .25, .5, 1 }.All(v => Math.Abs(LevelPill.ValueAt(LevelPill.Reach(v, 200, 40) - 20, 200, 40) - v) < 1e-9));
        Check("fora da cápsula o valor para nas pontas", LevelPill.ValueAt(-50, 200, 40) == 0 && LevelPill.ValueAt(500, 200, 40) == 1);
        Check("cápsula sem espaço não divide por zero", LevelPill.ValueAt(10, 40, 40) == 0);

        Vector Ring(double turn) { double a = (135 + turn) * Math.PI / 180; return new(Math.Cos(a), Math.Sin(a)); }
        Check("o dial começa embaixo à esquerda e sobe no sentido horário",
            Math.Abs(LevelDial.TurnAt(Ring(0))) < 1e-6 && Math.Abs(LevelDial.TurnAt(new Vector(0, -1)) - 135) < 1e-6 && Math.Abs(LevelDial.TurnAt(Ring(270)) - 270) < 1e-6);
        Check("na abertura vale a ponta mais próxima", LevelDial.TurnAt(Ring(300)) > 270 && LevelDial.TurnAt(Ring(340)) < 0);
        double turn = 0, top = 0;
        bool leaps = false;
        for (int i = 0; i <= 400; i += 5)
        {
            double next = LevelDial.Follow(turn, LevelDial.TurnAt(Ring(i % 360)));
            leaps |= Math.Abs(next - turn) > 6;
            turn = next; top = Math.Max(top, turn);
        }
        Check("arrastar além da ponta não salta de 100% para 0%", !leaps && top > 390, $"{turn:0.#}");

        var pill = new LevelPill(new Border(), "Volume");
        double? got = null;
        pill.Changed += v => got = v;
        pill.Value = .3;
        var range = (System.Windows.Automation.Provider.IRangeValueProvider)System.Windows.Automation.Peers.UIElementAutomationPeer
            .CreatePeerForElement(pill).GetPattern(System.Windows.Automation.Peers.PatternInterface.RangeValue);
        Check("valor de fora não conta como ação do usuário", got == null && range.Value == .3);
        range.SetValue(.8);
        Check("o leitor de tela muda o nível", got == .8 && pill.Value == .8);

        Check("caixa na saída de fone continua caixa; fone da mesma marca continua fone",
            MixerService.IconOf(3, "Edifier (3- High Definition Audio Device)") == "speaker" && MixerService.IconOf(3, "Headset (Edifier W820NB)") == "headphones"
            && MixerService.IconOf(5, "Speakers (HyperX Cloud)") == "headphones");
        Check("as colunas do mixer se aproximam antes de a fileira andar",
            MixerPage.SlotFor(370, 2) == 94 && MixerPage.SlotFor(370, 6) == 61 && MixerPage.SlotFor(370, 12) == 54);
        string Short(string name, params string[] others) => MixerPage.ShortName(name, others.Prepend(name));
        Check("nome curto da saída: tipo genérico mostra o modelo",
            Short("Headset (BBH621)") == "BBH621" && MixerService.IconOf(1, "Headset (BBH621)") == "headphones"
            && Short("Alto-falantes (Realtek Audio)") == "Realtek Audio" && Short("Fones de ouvido (2- WH-1000XM4)") == "WH-1000XM4");
        Check("nome curto da saída: marca fica, número do driver sai",
            Short("Edifier (3- High Definition Audio Device)", "Headset (BBH621)") == "Edifier"
            && Short("Speakers (3- High Definition Audio Device)") == "Speakers" && Short("Alto-falantes (USB Audio Device)") == "Alto-falantes");
        Check("nomes curtos iguais viram os completos",
            Short("Edifier (3- High Definition Audio Device)", "Edifier (USB Audio Device)") == "Edifier (High Definition Audio Device)"
            && Short("Headset (BBH621)", "Headphones (BBH621)") == "Headset (BBH621)");
        Check("ícone pelo tipo e pelo nome da saída",
            MixerService.IconOf(3) == "headphones" && MixerService.IconOf(5) == "headphones" && MixerService.IconOf(9) == "monitor" && MixerService.IconOf(1) == "speaker"
            && MixerService.IconOf(1, "Galaxy Buds2") == "headphones" && MixerService.IconOf(1, "AOC (HDMI)") == "monitor"
            && MixerService.IconOf(1, "Alto-falantes (Realtek Audio)") == "speaker");

        var outs = new[] { new MixerDevice("b", "Headset (BBH621)", false), new MixerDevice("a", "Edifier", true) };
        var mixer = new MixerService();
        mixer.Fixture(Array.Empty<MixerApp>(), MixerService.Order(outs));
        var old = mixer.Devices;
        int readAt = mixer.Version;
        mixer.MarkDefault("b");
        Check("trocar a saída não muda a ordem dos botões",
            mixer.Devices.Select(d => d.Id).SequenceEqual(old.Select(d => d.Id))
            && MixerService.Order(mixer.Devices).Select(d => d.Id).SequenceEqual(old.Select(d => d.Id))
            && mixer.Devices.Single(d => d.IsDefault).Id == "b" && mixer.DeviceName == "Headset (BBH621)");
        Check("leitura começada antes da troca não a desfaz",
            ReferenceEquals(MixerService.Accept(mixer.Devices, old, readAt, mixer.Version), mixer.Devices)
            && ReferenceEquals(MixerService.Accept(mixer.Devices, old, mixer.Version, mixer.Version), old));
    }

    /// <summary>A seção Sistema cabe na menor altura da ilha, com qualquer número de monitores e de aparelhos.</summary>
    static void SystemPageFits(string? shots = null)
    {
        Console.WriteLine("Sistema cabe na ilha sem rolar");
        if (Application.Current == null) _ = new Application();
        var screens = Svc.Brightness.Devices.ToList();
        var linked = Svc.Bluetooth.Devices.ToList();
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        try
        {
            // Cada letra é uma tela: B só tem brilho, C também tem contraste.
            foreach (var (monitors, gadgets) in new[] { ("", 0), ("B", 0), ("C", 1), ("BC", 0), ("BC", 3), ("CC", 3), ("BCC", 2), ("CBCB", 8) })
            {
                Svc.Brightness.Devices.Clear(); Svc.Bluetooth.Devices.Clear();
                for (int i = 0; i < monitors.Length; i++)
                    Svc.Brightness.Devices.Add(new DisplayDevice { Name = i == 0 ? "Tela interna" : "27G2WG" + i, Key = "m" + i, Max = 100, Cur = 70, HasContrast = monitors[i] == 'C', CMax = 100, CCur = 60 });
                for (int i = 0; i < gadgets; i++) Svc.Bluetooth.Devices.Add(new BtDevice("d" + i, "Aparelho número " + i, 50, BtKind.Mouse));
                var page = new SystemPage();
                page.Relayout(force: true);
                foreach (var build in new[] { "BuildDisplays", "BuildDevices" }) typeof(SystemPage).GetMethod(build, Hidden)!.Invoke(page, null);
                void Fit()
                {
                    for (int pass = 0; pass < 3; pass++)
                    {
                        page.View.Measure(new Size(618, 208)); page.View.Arrange(new Rect(0, 0, 618, 208)); page.View.UpdateLayout();
                    }
                }
                Fit();
                string name = $"{(monitors.Length == 0 ? "sem telas" : monitors)}, {gadgets} aparelho(s)";
                Check(name, page.Scroller!.ViewportHeight > 100 && page.Scroller.ScrollableHeight < .5,
                    $"sobram {page.Scroller.ScrollableHeight:0.#} de {page.Scroller.ViewportHeight:0.#}");
                if (shots != null) Photo(name);
                var picker = (Border)typeof(SystemPage).GetField("_screens", Hidden)!.GetValue(page)!;
                bool wanted = monitors.Sum(c => c == 'C' ? 2 : 1) > 4;
                Check("  o seletor só aparece quando as telas não cabem juntas", (picker.Parent != null) == wanted);
                if (!wanted) continue;
                var spots = new HashSet<double>();
                for (int i = 0; i < monitors.Length; i++)
                {
                    typeof(SystemPage).GetMethod("ShowScreen", Hidden)!.Invoke(page, new object?[] { "m" + i });
                    Fit();
                    spots.Add(Math.Round(picker.TranslatePoint(new Point(), page.View).Y, 1));
                    if (shots != null) Photo($"{name}, tela {i + 1}");
                }
                Check("  trocar de tela não tira o seletor do lugar", spots.Count == 1, string.Join(" e ", spots));

                void Photo(string file)
                {
                    var back = new DrawingVisual();
                    using (var dc = back.RenderOpen()) dc.DrawRectangle(K.Bg, null, new Rect(0, 0, 618, 208));
                    var png = new System.Windows.Media.Imaging.RenderTargetBitmap(618, 208, 96, 96, PixelFormats.Pbgra32);
                    png.Render(back); png.Render(page.View);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(png));
                    Directory.CreateDirectory(shots!);
                    using var stream = File.Create(Path.Combine(shots!, file + ".png"));
                    encoder.Save(stream);
                }
            }
        }
        finally
        {
            Svc.Brightness.Devices.Clear(); Svc.Brightness.Devices.AddRange(screens);
            Svc.Bluetooth.Devices.Clear(); Svc.Bluetooth.Devices.AddRange(linked);
        }
    }

    static void MixerTests()
    {
        Console.WriteLine("mixer sem saída de áudio");
        Check("E_NOTFOUND (0x80070490) é ausência normal de saída",
            MixerService.NoAudioEndpoint(new COMException("Element not found.", unchecked((int)0x80070490))));
        Check("outro erro COM ou comum não é ausência de saída",
            !MixerService.NoAudioEndpoint(new COMException("falha", unchecked((int)0x88890004)))
            && !MixerService.NoAudioEndpoint(new InvalidOperationException("falha")));
    }

    static void EnduranceTests()
    {
        Console.WriteLine("corrida longa (--endurance)");
        static Endurance.Sample S(double cpu = 0, double ram = 130, double heap = 10, int gdi = 43, int user = 47,
            int threads = 18, long frames = 0, int sinks = 0, bool idle = true, long errors = 0, string active = "nenhum", long sec = 0)
            => new(sec, cpu, ram, heap, gdi, user, threads, frames, sinks, idle, errors, active);

        var baseline = S(sec: 0, idle: false);
        var end = S(ram: 140, heap: 12, gdi: 44, threads: 19, sec: 3600);
        Check("corrida estável passa", Endurance.Compare(baseline, end).Ok);
        Check("vazamento de GDI reprova", !Endurance.Compare(baseline, S(gdi: 52)).Ok);
        Check("crescimento de RAM acima da folga reprova", !Endurance.Compare(baseline, S(ram: 160)).Ok);
        Check("threads demais reprovam", !Endurance.Compare(baseline, S(threads: 30)).Ok);
        Check("erro novo reprova", !Endurance.Compare(baseline, S(errors: 1)).Ok);
        Check("repouso sem quadro nem consumidor passa", Endurance.Idle(new[] { end }).Ok);
        var moving = S(frames: 10, sinks: 1, active: "EqBars");
        var (idleOk, idleText) = Endurance.Idle(new[] { end, moving });
        Check("quadro/consumidor em repouso reprova", !idleOk && idleText.Contains("EqBars"));
        Check("CPU média alta em repouso reprova", !Endurance.Idle(new[] { S(cpu: 1.5) }).Ok);
        Check("amostra de atividade não entra no repouso", Endurance.Idle(new[] { S(frames: 500, sinks: 2, idle: false, active: "MotionLoop") }).Ok);
    }

    static void WelcomeSetting()
    {
        Console.WriteLine("boas-vindas");
        static bool AllOff(AppSettings s) => !s.WeatherOn && !s.LyricsOn && !s.VideoCoversOn;
        var s = new AppSettings();
        Check("sem resposta nada busca na internet", !s.OnlineAsked && AllOff(s));
        var old = JsonSerializer.Deserialize<AppSettings>("{\"SettingsVersion\":9,\"WelcomeDone\":true,\"LyricsEnabled\":false}", Settings.JsonOpt)!;
        Check("quem já usava o app também responde", !old.OnlineAsked && AllOff(old));
        old.AnswerOnline(true);
        Check("permitir liga clima e capas e respeita as letras já desligadas", old.WeatherOn && old.VideoCoversOn && !old.LyricsOn);
        s.AnswerOnline(false);
        Check("negar desliga os três", s.OnlineAsked && AllOff(s));
        s.ChooseOnline(x => x.LyricsEnabled = true);
        Check("depois de negar dá para ligar um só", s.LyricsOn && !s.WeatherOn && !s.VideoCoversOn);
        var one = new AppSettings();
        one.ChooseOnline(x => x.WeatherEnabled = true);
        Check("ligar um botão antes de responder não liga os outros", one.WeatherOn && !one.LyricsOn && !one.VideoCoversOn);
        string saved = JsonSerializer.Serialize(one, Settings.JsonOpt);
        var back = JsonSerializer.Deserialize<AppSettings>(saved, Settings.JsonOpt)!;
        Check("a resposta e as escolhas persistem", back.OnlineAsked && back.WeatherOn && !back.LyricsOn && !back.VideoCoversOn && !saved.Contains("WeatherOn\""));

        bool answered = Settings.Current.OnlineAsked, tool = Settings.Ephemeral;
        try
        {
            Settings.Ephemeral = true;
            Settings.Current.OnlineAsked = false;
            Task[] asked =
            {
                YouTubeArt.SearchVideoIdAsync("um título comprido de vídeo", default), YouTubeArt.FetchYouTubeAsync("abc", default),
                YouTubeArt.FetchPlatformThumbAsync("https://vimeo.com/1", default)
            };
            Check("com as capas desligadas nenhuma busca chega a sair", asked.All(t => t.IsCompletedSuccessfully));
            var weather = new WeatherService { Ok = true };
            int changed = 0;
            weather.Changed += () => changed++;
            weather.RefreshAsync().GetAwaiter().GetResult();
            Check("desligar o clima limpa o que estava na tela", !weather.Ok && changed == 1);
        }
        finally { Settings.Current.OnlineAsked = answered; Settings.Ephemeral = tool; }
    }

    static void ShotArgs()
    {
        Console.WriteLine("harness --shot");
        var m = Shot.Parse(new[] { "--shot", "shots", "--matrix", "--state", "expanded" });
        Check("--matrix liga a varredura", m is { Matrix: true });
        Check("a varredura cobre 100/125/150/200", Shot.Args.Dpis.SequenceEqual(new[] { 100, 125, 150, 200 }));
        Check("o estado vem do argumento", m!.Value.State == "expanded");

        var d = Shot.Parse(new[] { "--shot", "shots", "--dpi", "150" });
        Check("--dpi 150 vira 1,5x", d!.Value.Dpi == 150 && Math.Abs(d.Value.EffectiveScale - 1.5) < 1e-9);
        Check("sem --dpi, vale o --scale", Shot.Parse(new[] { "--shot", "s", "--scale", "2" })!.Value.EffectiveScale == 2);
        Check("--dpi inválido é ignorado", Shot.Parse(new[] { "--shot", "s", "--dpi", "abc" })!.Value.Dpi == 0);
        Check("--dpi fora da faixa é limitado", Shot.Parse(new[] { "--shot", "s", "--dpi", "900" })!.Value.Dpi == 400);
    }

    /// <summary>
    /// A matriz de DPI só vale como gate se um arquivo vazio for reprovado. `Shot.Inspect` relê o PNG:
    /// aqui um fundo transparente tem de dar tinta 0 e um cartão opaco, tinta 1.
    /// </summary>
    static void ShotInk()
    {
        Console.WriteLine("harness --shot: imagem vazia");
        string dir = Path.Combine(Path.GetTempPath(), "tzshot-" + Guid.NewGuid().ToString("N"));
        try
        {
            FrameworkElement Render(System.Windows.Media.Brush bg)
            {
                var e = new Border { Width = 40, Height = 20, Background = bg };
                e.Measure(new System.Windows.Size(40, 20));
                e.Arrange(new System.Windows.Rect(0, 0, 40, 20));
                return e;
            }

            var blank = Shot.Inspect(Shot.Save(Render(Brushes.Transparent), 40, 20, dir, "blank", 1));
            Check("fundo transparente não conta como desenho", blank.Ink < 0.001, $"tinta {blank.Ink:P0}");
            Check("o tamanho do PNG é o pedido", blank.Width == 40 && blank.Height == 20, $"{blank.Width}x{blank.Height}");

            var solid = Shot.Inspect(Shot.Save(Render(Brushes.White), 40, 20, dir, "solid", 1));
            Check("conteúdo opaco conta como desenho", solid.Ink > 0.99, $"tinta {solid.Ink:P0}");

            var scaled = Shot.Inspect(Shot.Save(Render(Brushes.White), 40, 20, dir, "scaled", 2));
            Check("escala dobra o PNG", scaled.Width == 80 && scaled.Height == 40, $"{scaled.Width}x{scaled.Height}");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    /// <summary>
    /// Modo livre × tela: a área chega em pixels físicos e o tamanho em DIPs, então a conta só fecha com o
    /// DPI do monitor. O proporcional não pode ser tocado por esse caminho.
    /// </summary>
    static void FitSizes()
    {
        Console.WriteLine("modo livre: caber na tela");
        var full = new Int32Rect(0, 0, 1920, 1080);
        var (w, h) = TzOrbity.Placement.FitSize(900, 520, full, 1, 460, 240);
        Check("cabe em 1920x1080 a 100% e não muda", w == 900 && h == 520, $"{w}x{h}");

        (w, h) = TzOrbity.Placement.FitSize(900, 520, new Int32Rect(0, 0, 1366, 728), 2, 460, 240);
        Check("a 200% o limite cai pela metade em DIPs", w == 683 && h == 364, $"{w}x{h}");

        (w, h) = TzOrbity.Placement.FitSize(900, 520, new Int32Rect(0, 0, 400, 300), 1, 460, 240);
        Check("nunca desce abaixo do mínimo do modo livre", w == 460 && h == 300, $"{w}x{h}");

        (w, h) = TzOrbity.Placement.FitSize(900, 520, new Int32Rect(0, 0, 0, 0), 1, 460, 240);
        Check("área desconhecida não mexe no tamanho", w == 900 && h == 520, $"{w}x{h}");

        (w, h) = TzOrbity.Placement.FitSize(900, 520, new Int32Rect(0, 0, 1366, 728), 0, 460, 240);
        Check("DPI inválido vale 100%", w == 900 && h == 520, $"{w}x{h}");

        var s = new AppSettings { ManualSize = false, ExpandedWidth = 900, ExpandedHeight = 520 };
        var layout = new AppSettings { ManualSize = false, ExpandedWidth = 660, ExpandedHeight = 240 };
        Check("Início amplo no limite disponível", IslandWindow.PageSize(layout, "home", 800) == (800d, 196d));
        Check("Início compacto sem espaço adicional", IslandWindow.PageSize(layout, "home", 799) == (660d, 240d));
        Check("Mídia automática compacta", IslandWindow.PageSize(layout, "media", 960) == (560d, 196d));
        Check("Foco conserva o tamanho configurado", IslandWindow.PageSize(layout, "focus", 960) == (660d, 240d));
        layout.ManualSize = true;
        layout.ExpandedWidth = 700;
        layout.ExpandedHeight = 300;
        Check("Início respeita o tamanho manual", IslandWindow.PageSize(layout, "home", 960) == (700d, 300d));
        Check("Mídia respeita o tamanho manual", IslandWindow.PageSize(layout, "media", 960) == (700d, 300d));
        bool changed = TzOrbity.Placement.FitManualSizes(s, new Int32Rect(0, 0, 400, 300), 1);
        Check("proporcional não é ajustado por este caminho", !changed && s.ExpandedWidth == 900 && s.ExpandedHeight == 520);

        var livre = new AppSettings { ManualSize = true, ExpandedWidth = 900, ExpandedHeight = 520, CollapsedWidth = 300, CollapsedHeight = 36 };
        changed = TzOrbity.Placement.FitManualSizes(livre, new Int32Rect(0, 0, 800, 400), 1);
        Check("expandida livre reduz ao que cabe", changed && livre.ExpandedWidth == 800 && livre.ExpandedHeight == 400, $"{livre.ExpandedWidth}x{livre.ExpandedHeight}");
        Check("recolhida que já cabia fica igual", livre.CollapsedWidth == 300 && livre.CollapsedHeight == 36);

        var pequena = new AppSettings { ManualSize = true, ExpandedWidth = 500, ExpandedHeight = 300, CollapsedWidth = 360, CollapsedHeight = 56 };
        changed = TzOrbity.Placement.FitManualSizes(pequena, new Int32Rect(0, 0, 300, 30), 1);
        Check("recolhida reduz junto com a expandida", changed && pequena.CollapsedWidth == 300 && pequena.CollapsedHeight == 30, $"{pequena.CollapsedWidth}x{pequena.CollapsedHeight}");

        var minuscula = new AppSettings { ManualSize = true, ExpandedWidth = 500, ExpandedHeight = 300, CollapsedWidth = 360, CollapsedHeight = 56 };
        TzOrbity.Placement.FitManualSizes(minuscula, new Int32Rect(0, 0, 300, 10), 1);
        Check("numa tela menor que o mínimo, fica no mínimo", minuscula.CollapsedWidth == 300 && minuscula.CollapsedHeight == 20, $"{minuscula.CollapsedWidth}x{minuscula.CollapsedHeight}");

        var jaCabe = new AppSettings { ManualSize = true, ExpandedWidth = 600, ExpandedHeight = 300, CollapsedWidth = 200, CollapsedHeight = 36 };
        changed = TzOrbity.Placement.FitManualSizes(jaCabe, new Int32Rect(0, 0, 1920, 1080), 1);
        Check("sem excesso, nada muda e devolve false", !changed && jaCabe.ExpandedWidth == 600);
    }

    static void CollapsedLimits()
    {
        Console.WriteLine("limites da recolhida");
        Check("mínimo da recolhida é 90x20", TzOrbity.Placement.ManualMinCollapsedWidth == 90 && TzOrbity.Placement.ManualMinCollapsedHeight == 20);
        Check("mínimo fica acima do tamanho degenerado", TzOrbity.Placement.ManualMinCollapsedHeight > IslandHealth.MinSide);
        var full = new Int32Rect(0, 0, 1920, 1080);
        var no = new AppSettings { ManualSize = true, CollapsedWidth = 90, CollapsedHeight = 20 };
        Check("90x20 no modo livre não é alterado", !TzOrbity.Placement.FitManualSizes(no, full, 1.25) && no.CollapsedWidth == 90 && no.CollapsedHeight == 20);
        var abaixo = new AppSettings { ManualSize = true, CollapsedWidth = 40, CollapsedHeight = 5 };
        TzOrbity.Placement.FitManualSizes(abaixo, full, 1);
        Check("abaixo do mínimo sobe para 90x20", abaixo.CollapsedWidth == 90 && abaixo.CollapsedHeight == 20, $"{abaixo.CollapsedWidth}x{abaixo.CollapsedHeight}");
    }

    /// <summary>O lápis do Início do começo ao fim, pelos mesmos botões que o usuário aperta.</summary>
    static void HomeEditTests()
    {
        Console.WriteLine("edição do Início");
        Check("o Esc é da ilha só com ela aberta, fora do Início e com o ponteiro nela", IslandWindow.WantsEscape(true, true, true, false, false)
            && !IslandWindow.WantsEscape(false, true, true, false, false) && !IslandWindow.WantsEscape(true, false, true, false, false) && !IslandWindow.WantsEscape(true, true, false, false, false));
        Check("escrevendo, arrastando ou com menu aberto, a ilha não toma o Esc", !IslandWindow.WantsEscape(true, true, true, true, false) && !IslandWindow.WantsEscape(true, true, true, false, true));
        if (Application.Current == null) _ = new Application();
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        HomePage? page = null;
        bool previousSession = Svc.Media.HasSession;
        // No app, a interface devolve para a própria thread o que vem depois de um await. O teste não roda dentro do
        // Dispatcher: sem isto os widgets que leem o sistema voltavam em outra thread e falhavam de vez em quando.
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(
            System.Windows.Threading.Dispatcher.CurrentDispatcher));
        try
        {
            Settings.Ephemeral = true;
            Settings.DataDir = dir;
            Settings.Load();
            Settings.Current.HomeDaily = Settings.Current.HomeWork = null;
            page = new HomePage();
            Svc.Media.HasSession = true;
            page.Shown();

            IEnumerable<DependencyObject> Walk(DependencyObject node)
            {
                yield return node;
                foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                    foreach (var inner in Walk(child)) yield return inner;
            }
            // O painel fica fora da página: a janela o põe embaixo da ilha.
            List<System.Windows.Controls.Button> Named(string start) => Walk(page!.View).OfType<System.Windows.Controls.Button>()
                .Where(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith(start, StringComparison.Ordinal)).ToList();
            List<System.Windows.Controls.Primitives.ButtonBase> Cards(string start) => page!.TrayView is not { } tray ? new()
                : Walk(tray).OfType<System.Windows.Controls.Primitives.ButtonBase>()
                    .Where(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith(start, StringComparison.Ordinal)).ToList();
            void Tap(string start) => Cards(start).Single().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            void Click(string start) => Named(start).First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            string Board(int tab) => string.Join(",", HomeBoard.Get(tab));

            string Tips(System.Windows.DependencyObject root) => string.Join("|", Walk(root).OfType<System.Windows.Controls.Button>().Select(b => b.ToolTip as string));
            Check("topo do Início: configurações, fixar e lápis, cada um com a sua dica",
                Tips(page.View).Contains("Abrir configurações|Fixar ilha aberta|Editar widgets do Início"), Tips(page.View));
            string plain = Tips(new AyaHeader("Foco"));
            Check("as outras páginas têm a marca e o alfinete, sem o lápis",
                plain.StartsWith("Abrir configurações|", StringComparison.Ordinal) && !plain.Contains("Editar"), plain);
            Settings.Current.OnlineAsked = false;
            Settings.ShowOnline = true;
            Settings.Apply(SettingsChange.Service);
            Check("primeira abertura: a apresentação ocupa o Início e começa por como abrir a ilha",
                page.Tour is { Step: "abrir" } && Named("Permitir").Count == 0 && Named("Continuar").Count == 1);
            Click("Continuar");
            Check("depois vêm as seções, todas menos o Início", page.Tour!.Step == "secoes"
                && Walk(page.View).OfType<System.Windows.Controls.Primitives.ToggleButton>().Count(t => t.Tag is string id && id != "home") == Modules.All.Length - 1);
            var orbChip = Walk(page.View).OfType<System.Windows.Controls.Primitives.ToggleButton>().Single(t => t.Tag as string == "orb");
            orbChip.IsChecked = false;
            orbChip.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check("tirar uma seção vale na hora e não reinicia a apresentação", !Settings.Current.IsOn("orb") && page.Tour!.Step == "secoes");
            Click("Continuar");
            Check("sem o Orb, o passo dele não aparece", page.Tour!.Step == "internet");
            Settings.Current.Modules["orb"] = true;
            Settings.Apply(SettingsChange.Modules);
            page.Tour!.Back();
            Click("Continuar");
            Check("com o Orb, ele tem um passo", page.Tour!.Step == "orb");
            Click("Voltar");
            Click("Pular");
            Check("pular leva à pergunta sobre a internet, sem responder por ninguém",
                Named("Permitir").Count == 1 && Named("Não permitir").Count == 1 && !Settings.Current.OnlineAsked);
            page.BeginEdit();
            Check("editar esconde a pergunta sem responder", Named("Permitir").Count == 0 && !Settings.Current.OnlineAsked);
            page.FinishEdit();
            Check("fechar a edição volta ao mesmo passo", page.Tour?.Step == "internet");
            Click("Não permitir");
            Check("Não permitir devolve os widgets e deixa os três desligados",
                Named("Permitir").Count == 0 && Settings.Current is { OnlineAsked: true, WeatherOn: false, LyricsOn: false, VideoCoversOn: false });
            Settings.Current.OnlineAsked = false;
            Settings.Current.WeatherEnabled = Settings.Current.LyricsEnabled = Settings.Current.VideoCoversEnabled = true;
            Settings.Apply(SettingsChange.Service);
            Click("Pular");
            Click("Permitir");
            Check("Permitir liga os três e não pergunta de novo",
                Named("Permitir").Count == 0 && Settings.Current is { WeatherOn: true, LyricsOn: true, VideoCoversOn: true });
            Settings.ShowOnline = false;
            page.ShowTour();
            Check("rever a apresentação não pergunta de novo", page.Tour is { Step: "abrir" });
            Click("Continuar");
            Click("Continuar");
            Check("ao rever, o Orb é o último passo", page.Tour!.Step == "orb" && Named("Concluir").Count == 1 && Named("Pular").Count == 0);
            Click("Concluir");
            Check("concluir devolve os widgets", page.Tour == null && !Welcome.Pending && Settings.Current is { OnlineAsked: true, WeatherOn: true });
            page.BeginEdit();
            Check("o atalho entra na mesma edição do lápis", page.Editing && page.KeepOpen && Named("Remover ").Count == 4);
            page.FinishEdit();
            Check("e conclui sem prender a ilha", !page.Editing && !page.KeepOpen && Board(0) == "media,calendar,weather,water");
            Check("fora da edição não há botão de remover", Named("Remover ").Count == 0 && !page.Editing);
            Click("Editar widgets");
            Check("o lápis mostra quatro botões de remover", page.Editing && Named("Remover ").Count == 4);
            Click("Remover Tempo");
            Check("remover grava e deixa uma vaga na mesma posição",
                Board(0) == "media,calendar,water" && Named("Remover ").Count == 3 && Named("Adicionar widget na posição 3").Count == 1, Board(0));
            Check("o painel mostra o catálogo inteiro: três para remover, o resto para adicionar",
                Cards("Remover ").Count == 3 && Cards("Adicionar ").Count == HomeBoard.All.Length - 3
                && Cards("Remover Mídia").Count == 1 && Cards("Adicionar Tempo").Count == 1, $"{Cards("Remover ").Count}+{Cards("Adicionar ").Count}");
            List<System.Windows.Controls.Primitives.ButtonBase> Seen() => Cards("Remover ").Concat(Cards("Adicionar ")).Where(b => b.Visibility == Visibility.Visible).ToList();
            double everything = page.TrayHeight(800);
            Check("em Tudo o painel mostra três linhas e o começo da quarta", everything > 3 * 162 && everything < 4 * 162 + 134 && everything == page.TrayFullHeight(800), $"{everything:0}");
            foreach (var kind in HomeBoard.Categories)
            {
                Cards("Mostrar " + kind.Title).Single().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                int rows = (HomeBoard.All.Count(w => w.Kind == kind.Id) + 3) / 4;
                Check($"filtro {kind.Title}: só os dela, numa altura menor que não muda a reservada",
                    Seen().Count == HomeBoard.All.Count(w => w.Kind == kind.Id) && rows <= 2
                    && page.TrayHeight(800) < everything * (rows == 1 ? .5 : .75) && page.TrayFullHeight(800) == everything, $"{Seen().Count} · {page.TrayHeight(800):0}");
            }
            Tap("Mostrar Tudo");
            Check("Tudo traz os outros de volta", Seen().Count == HomeBoard.All.Length && page.TrayHeight(800) == everything);
            Tap("Adicionar Sistema");
            Check("o escolhido entra no lugar do removido", Board(0) == "media,calendar,system,water", Board(0));
            Check("com quatro não há onde adicionar", Named("Adicionar widget").Count == 0 && Cards("Adicionar ").Count == 0 && Cards("Tempo. Quadro cheio").Count == 1);
            Tap("Tempo. Quadro cheio");
            Check("quadro cheio: o toque não troca nada", Board(0) == "media,calendar,system,water", Board(0));
            Tap("Remover Mídia"); Tap("Remover Água");
            Click("Adicionar widget na posição 4");
            Tap("Adicionar Notas");
            Check("a vaga escolhida é a que recebe o widget", Board(0) == "calendar,system,notes" && Named("Adicionar widget na posição 1").Count == 1, Board(0));
            Tap("Remover Notas"); Tap("Adicionar Mídia"); Tap("Adicionar Água");
            Check("sem escolha, vale a primeira vaga", Board(0) == "media,calendar,system,water", Board(0));

            // Trocar de lugar: pela alça (teclado) e pelo arraste, que usam a mesma troca.
            Check("mover troca os dois de lugar", page.Move(0, 1) && Board(0) == "calendar,media,system,water", Board(0));
            Check("fora do quadro não há troca", !page.Move(0, -1) && !page.Move(3, 4) && Board(0) == "calendar,media,system,water");
            page.Move(1, 0);
            var stage = new Border { Child = page.View, Width = 772, Height = 220 };
            stage.Measure(new Size(772, 220)); stage.Arrange(new Rect(0, 0, 772, 220)); stage.UpdateLayout();
            page.DragStart(0, page.SlotCenter(0));
            page.DragTo(page.SlotCenter(0) + 3);
            page.DragEnd();
            Check("um clique com tremor não é arraste", Board(0) == "media,calendar,system,water", Board(0));
            page.DragStart(0, page.SlotCenter(0));
            page.DragTo(page.SlotCenter(1)); page.DragTo(page.SlotCenter(2));
            page.DragEnd();
            Check("arrastar até o terceiro troca só com ele", Board(0) == "system,calendar,media,water", Board(0));
            page.DragStart(2, page.SlotCenter(2));
            page.DragTo(page.SlotCenter(0)); page.DragTo(5000);
            page.DragEnd();
            Check("soltar fora do quadro devolve ao lugar", Board(0) == "system,calendar,media,water", Board(0));
            page.Move(0, 2);
            stage.Child = null;

            Tap("Restaurar os widgets padrão");
            Check("restaurar volta ao padrão da aba", Board(0) == "media,calendar,weather,water" && Cards("Restaurar ").Count == 0, Board(0));
            Tap("Desfazer");
            Check("e o mesmo botão desfaz", Board(0) == "media,calendar,system,water" && Cards("Desfazer").Count == 0, Board(0));
            Tap("Restaurar os widgets padrão"); Tap("Remover Tempo");
            Check("outra mudança encerra o desfazer", Cards("Desfazer").Count == 0 && Cards("Restaurar ").Single().IsEnabled);
            Tap("Adicionar Sistema");

            page.SelectTab(1);
            Click("Remover Tarefas");
            Check("cada aba guarda os seus", Board(1) == "pomodoro,calendar,shelf" && Board(0) == "media,calendar,system,water", Board(1));
            page.SelectTab(0);
            bool ticking = page.MediaTimerRunning;
            Click("Remover Mídia");
            Check("sem o widget de mídia o timer dele para", ticking && !page.MediaTimerRunning);
            foreach (var name in new[] { "Remover Calendário", "Remover Sistema", "Remover Água" }) Click(name);
            page.StepBack();
            page.SelectTab(1);
            Check("Esc encerra a edição nas duas abas", !page.Editing && Named("Remover ").Count == 0 && page.TrayView == null);
            page.SelectTab(0);
            Check("a aba pode ficar vazia e oferece a escolha", Board(0) == "" && Named("Escolher widgets").Count == 1);
            Click("Escolher widgets");
            Check("a aba vazia abre a edição com o painel", page.Editing && Cards("Adicionar Mídia").Count == 1);
            var trayView = page.TrayView!;
            page.ReleaseTray();
            Check("em edição as prévias não são soltas", Cards("Adicionar ").Count + Cards("Remover ").Count == HomeBoard.All.Length);
            page.Hidden();
            Check("fechar a ilha encerra a edição", !page.Editing);
            page.ReleaseTray();
            Check("e depois da saída os cartões são soltos", !Walk(trayView).OfType<System.Windows.Controls.Primitives.ButtonBase>()
                .Any(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Adicionar ", StringComparison.Ordinal)));
            page.Shown();
            Settings.Current.HomeDaily = new() { "timer", "notes" };
            Settings.Apply(SettingsChange.Service);
            Check("um backup restaurado remonta o quadro, com o Timer rápido no Pomodoro", Board(0) == "pomodoro,notes"
                && Named("Iniciar timer de").Count == 6, $"{Board(0)} {Named("Iniciar timer de").Count}");      // as duas abas têm Pomodoro

            // Todo widget do catálogo abre, atualiza e fecha sem erro.
            long before = Diagnostics.Errors;
            foreach (var chunk in HomeBoard.All.Chunk(HomeBoard.Max))
            {
                page.ShotTiles(0, chunk.Select(w => w.Id).ToArray());
                page.Hidden(); page.Shown();
                // As leituras do sistema terminam fora da interface; o widget se atualiza quando elas voltam.
                var reading = Svc.Stats.SampleAsync().ContinueWith(_ => { }, TaskContinuationOptions.ExecuteSynchronously);
                for (int i = 0; i < 1000 && !reading.IsCompleted; i++) Thread.Sleep(5);
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            Check("todos os widgets abrem e fecham sem erro", Diagnostics.Errors == before,
                $"{Diagnostics.Errors - before} erro(s): {string.Join(" · ", Diagnostics.Recent(3).Select(e => e.Signature + " " + e.Detail))}");
        }
        finally
        {
            page?.Hidden();
            SynchronizationContext.SetSynchronizationContext(previousContext);
            Svc.Media.HasSession = previousSession;
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Settings.Load();
            Settings.Ephemeral = previousEphemeral;
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static void HomeBoardTests()
    {
        Console.WriteLine("widgets do Início");
        string previousDir = Settings.DataDir;
        bool previousEphemeral = Settings.Ephemeral;
        string dir = TempDir(); Directory.CreateDirectory(dir);
        try
        {
            Settings.Ephemeral = true;
            Settings.DataDir = dir;
            Settings.Load();
            Check("catálogo sem id repetido e padrões existentes",
                HomeBoard.All.Select(w => w.Id).Distinct().Count() == HomeBoard.All.Length
                && HomeBoard.Default(0).Concat(HomeBoard.Default(1)).All(id => HomeBoard.Find(id).Id == id));
            Settings.Current.HomeDaily = Settings.Current.HomeWork = null;
            Check("null usa o padrão da aba",
                HomeBoard.Get(0).SequenceEqual(new[] { "media", "calendar", "weather", "water" })
                && HomeBoard.Get(1).SequenceEqual(new[] { "pomodoro", "tasks", "calendar", "shelf" }));
            Check("todo widget tem uma categoria existente e nenhuma fica vazia",
                HomeBoard.All.All(w => HomeBoard.Categories.Any(c => c.Id == w.Kind)) && HomeBoard.Categories.All(c => HomeBoard.All.Any(w => w.Kind == c.Id)));
            var board = new string?[] { "media", null, "water", null };
            Check("trocar aceita vaga no destino, não na origem", HomeBoard.Swap(board, 0, 1) && board.SequenceEqual(new[] { null, "media", "water", null })
                && !HomeBoard.Swap(board, 0, 2) && !HomeBoard.Swap(board, 1, 1) && !HomeBoard.Swap(board, 1, 9));
            Check("ids das abas", HomeBoard.TabId(0) == "daily" && HomeBoard.TabId(1) == "work");
            var resolved = HomeBoard.Resolve(new() { "water", "nao-existe", null!, "water", "media", "tasks", "notes", "sound" }, HomeBoard.Default(0));
            Check("descarta desconhecidos, nulos e repetidos, com teto de 4",
                resolved.SequenceEqual(new[] { "water", "media", "tasks", "notes" }), string.Join(",", resolved));
            Check("lista vazia continua vazia", HomeBoard.Resolve(new(), HomeBoard.Default(0)).Count == 0);
            var available = HomeBoard.Available(new[] { "media", null, "nao-existe" });
            Check("disponíveis são todos menos os usados, na ordem da galeria",
                available.Select(w => w.Id).SequenceEqual(HomeBoard.All.Where(w => w.Id != "media").Select(w => w.Id)));

            Settings.Ephemeral = false;
            var kinds = new List<SettingsChange>();
            void OnKind(SettingsChange kind) => kinds.Add(kind);
            Settings.ChangedKind += OnKind;
            try
            {
                HomeBoard.Save(0, new[] { null, "notes", "notes", null, "sound" });
                HomeBoard.Save(1, new string?[] { null, null });
            }
            finally { Settings.ChangedKind -= OnKind; }
            Check("salvar avisa só os serviços", kinds.SequenceEqual(new[] { SettingsChange.Service, SettingsChange.Service }));
            Settings.Flush();
            AtomicFile.Reset();
            Settings.Load();
            Check("salvar ignora nulos e persiste", HomeBoard.Get(0).SequenceEqual(new[] { "notes", "sound" }), string.Join(",", HomeBoard.Get(0)));
            Check("aba esvaziada continua vazia depois de reabrir", Settings.Current.HomeWork is { Count: 0 } && HomeBoard.Get(1).Count == 0);
        }
        finally
        {
            Settings.Ephemeral = true;
            Settings.DataDir = previousDir;
            Settings.Ephemeral = previousEphemeral;
            AtomicFile.Reset();
            Directory.Delete(dir, true);
        }
    }

    static void MeetingLinkTests()
    {
        Console.WriteLine("reunião no Calendário");
        Check("acha o link no meio do convite", MeetingLink.Find("Pauta em https://exemplo.com/doc. Entrar: https://us02web.zoom.us/j/123?pwd=a, até já") == "https://us02web.zoom.us/j/123?pwd=a");
        Check("só serviços conhecidos, só https", new[] { "http://meet.google.com/abc", "https://meet.google.com.golpe.com/abc", "https://golpe.com/meet.google.com",
            "https://meet.google.com@golpe.com/x", "https://falsozoom.us/j/1", "https://zoom.us", "file:///c:/x.exe", "", null }.All(l => !MeetingLink.Allowed(l)));
        Check("convite em HTML não estraga o link", MeetingLink.Find("<a href=\"https://zoom.us/j/1?a=1&amp;pwd=2\">Entrar</a>") == "https://zoom.us/j/1?a=1&pwd=2");
        const string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nSUMMARY:Semanal\r\nDTSTART:20260302T100000\r\nDTEND:20260302T110000\r\nRRULE:FREQ=WEEKLY\r\n"
            + "DESCRIPTION:Pauta\\nhttps://teams.microsoft.com/l/meetup-join/19%3ameeting_\r\n abc/0\\nObrigado\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:b\r\nSUMMARY:Google\r\n"
            + "DTSTART:20260303T100000\r\nDTEND:20260303T110000\r\nX-GOOGLE-CONFERENCE:https://meet.google.com/abc-defg-hij\r\nEND:VEVENT\r\nEND:VCALENDAR";
        var events = CalendarService.ParseIcs(ics, "t", new DateTime(2026, 3, 1), new DateTime(2026, 3, 12));
        Check("lê o link da descrição (com linha dobrada) e o do Google, também nas recorrências", events.Count == 3
            && events[0].Link == "https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc/0" && events[2].Link == events[0].Link
            && events[1].Link == "https://meet.google.com/abc-defg-hij", string.Join(" | ", events.Select(e => e.Link)));

        var now = new DateTime(2026, 3, 2, 10, 0, 0);
        CalEvent Ev(string title, double from, double to, bool link = true, bool allDay = false) => new()
            { Title = title, Start = now.AddMinutes(from), End = now.AddMinutes(to), AllDay = allDay, Link = link ? "https://zoom.us/j/1" : "" };
        string? Now(params CalEvent[] list) => MeetingLink.Joinable(list, now)?.Title;
        Check("entrar aparece de 15 min antes até o fim", Now(Ev("a", 15, 45)) == "a" && Now(Ev("a", 16, 45)) == null
            && Now(Ev("a", -30, 1)) == "a" && Now(Ev("a", -30, 0)) == null);
        Check("dia inteiro e evento sem link não escondem a reunião", Now(Ev("feriado", -600, 800, allDay: true), Ev("almoço", -5, 50, link: false), Ev("a", 5, 30)) == "a");
        Check("entre a que corre e a que vai começar, vale a próxima", Now(Ev("velha", -50, 10), Ev("nova", 8, 40)) == "nova");
        Check("contagem da reunião", CalendarTile.Countdown(Ev("a", 9.2, 40), now) == "em 10 min · 10:09" && CalendarTile.Countdown(Ev("a", -5, 30), now) == "agora · até 10:30");
    }

    static void HomeListTests()
    {
        Console.WriteLine("widgets de lista");
        Check("cópia vira uma linha curta", ShelfTile.OneLine("  linha 1\r\n\tlinha 2 ") == "linha 1 linha 2" && ShelfTile.OneLine(new string('x', 50_000)).Length == 80);
        AgentStatus Agent(string id, AgentState state) => new() { Id = id, Name = id, State = state };
        var picked = AgentsTile.Pick(new[] { Agent("off", AgentState.Offline), Agent("livre", AgentState.Idle), Agent("trabalha", AgentState.Working),
            Agent("fora", AgentState.Unavailable), Agent("espera", AgentState.NeedsInput) });
        Check("agentes: quem espera você vem primeiro, fechados não aparecem", picked.Select(a => a.Id).SequenceEqual(new[] { "espera", "trabalha" }));
        Check("Timer rápido salvo vira Pomodoro; os que saíram deixam a vaga", HomeBoard.Resolve(new() { "worldclock", "timer", "ambience", "pomodoro", "notes" }, HomeBoard.Default(0))
            .SequenceEqual(new[] { "pomodoro", "notes" }));

        static IEnumerable<System.Windows.Controls.Button> Buttons(DependencyObject node) => LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()
            .SelectMany(c => c is System.Windows.Controls.Button b ? new[] { b } : Buttons(c));
        static string Names(HomeTile tile) => string.Join("|", Buttons(tile.View).Where(b => b.Visibility == Visibility.Visible)
            .Select(b => System.Windows.Automation.AutomationProperties.GetName(b)));
        bool ephemeral = Settings.Ephemeral;
        var kept = Svc.Files.Items.ToList();
        var tile = new FilesTile();
        try
        {
            Settings.Ephemeral = true;
            Svc.Files.Items.Clear();
            tile.Start();
            foreach (string name in new[] { "a.pdf", "b.png", "c", "d.txt" }) Svc.Files.Items.Insert(0, new TrayFile { Path = @"C:\x\" + name });
            Check("Arquivos mostra os três mais recentes assim que chegam", Names(tile) == "Abrir Arquivos|Abrir d.txt|Abrir c|Abrir b.png", Names(tile));
            var first = Buttons(tile.View).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Abrir d.txt");
            var menu = first.ContextMenu!;
            first.RaiseEvent((System.Windows.Controls.ContextMenuEventArgs)Activator.CreateInstance(typeof(System.Windows.Controls.ContextMenuEventArgs),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { first, true }, null)!);
            Svc.Files.Items.Insert(0, new TrayFile { Path = @"C:\x\novo.zip" });
            ((System.Windows.Controls.MenuItem)menu.Items[2]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            Check("o menu vale para o arquivo em que foi aberto", Svc.Files.Items.Select(f => f.Name).SequenceEqual(new[] { "novo.zip", "c", "b.png", "a.pdf" }),
                string.Join(",", Svc.Files.Items.Select(f => f.Name)));
            Settings.Current.Modules["clipboard"] = false;
            Settings.Apply(SettingsChange.Service);
            Check("com a Prateleira desligada o widget não lista nem abre nada", Names(tile) == "Abrir Arquivos" && !Buttons(tile.View).First().IsEnabled, Names(tile));
            Settings.Current.Modules["clipboard"] = true;
            Settings.Apply(SettingsChange.Service);
            tile.Stop();
            Svc.Files.Items.Clear();
            Check("desligado ele não escuta mais a bandeja", Names(tile).Contains("novo.zip"));
        }
        finally
        {
            tile.Stop();
            Svc.Files.Items.Clear();
            foreach (var f in kept) Svc.Files.Items.Add(f);
            Settings.Ephemeral = ephemeral;
        }

        var calendar = new CalendarTile();
        var join = Buttons(calendar.View).Single(b => ((System.Windows.Controls.TextBlock)b.Content).Text == "Entrar");
        var at = DateTime.Now;
        var call = new CalEvent { Title = "Semanal", Start = at.AddMinutes(5), End = at.AddMinutes(30), Link = "https://zoom.us/j/1" };
        calendar.Show(call, true, at);
        bool shown = join.Visibility == Visibility.Visible && System.Windows.Automation.AutomationProperties.GetName(join) == "Entrar em Semanal";
        calendar.Show(call, false, at);
        Check("Entrar só aparece na hora da reunião", shown && join.Visibility == Visibility.Collapsed);

        var pomodoro = new PomodoroTile();
        try
        {
            Svc.Focus.TimerSet(10);
            Svc.Focus.TimerStart();
            pomodoro.Start();
            var face = (System.Windows.Controls.Grid)pomodoro.View;
            bool quick = face.Children[0].Visibility == Visibility.Collapsed && face.Children[1].Visibility == Visibility.Visible;
            Buttons(face.Children[1]).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Voltar ao Pomodoro")
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check("com o timer correndo o Pomodoro abre nele, e dá para voltar", quick && face.Children[0].Visibility == Visibility.Visible);
        }
        finally { pomodoro.Stop(); Svc.Focus.TimerReset(); }
    }

    static void HomeSettingsCompat()
    {
        Console.WriteLine("campos novos: JSON antigo e backup");
        var old = JsonSerializer.Deserialize<AppSettings>("{\"SettingsVersion\":7}", Settings.JsonOpt)!;
        Check("JSON antigo sem os campos novos fica nulo", old.HomeDaily == null && old.HomeWork == null);

        string root = TempDir(), dir = Path.Combine(root, "dados");
        Directory.CreateDirectory(dir);
        try
        {
            string nulls = Path.Combine(root, "nulos.zip");
            CreateBackupZip(nulls, ("settings.json", "{\"HomeDaily\":null,\"HomeWork\":null}"));
            Check("backup aceita nulo nos campos novos", Backup.ImportFrom(nulls, dir) == 1);
            string dirty = Path.Combine(root, "sujos.zip");
            CreateBackupZip(dirty, ("settings.json", "{\"HomeDaily\":[null,\"futuro\"]}"));
            Check("backup aceita itens que a leitura descarta", Backup.ImportFrom(dirty, dir) == 1);
            string wrong = Path.Combine(root, "tipo.zip");
            CreateBackupZip(wrong, ("settings.json", "{\"HomeDaily\":{}}"));
            Check("backup recusa tipo errado nos campos novos", Backup.ImportFrom(wrong, dir) == 0);
        }
        finally { Directory.Delete(root, true); }
    }

    sealed class FakeWeb(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) => Task.FromResult(answer());
    }

    static void UpdatePlanTests()
    {
        Console.WriteLine("volta de versão");

        Check("lê versão de três números", TzOrbity.UpdatePlan.TryParse("3.4.0", out var v) && v == new Version(3, 4, 0));
        Check("aceita o prefixo v da tag", TzOrbity.UpdatePlan.TryParse("v3.3.0", out v) && v == new Version(3, 3, 0));
        Check("dois números valem como zero no terceiro", TzOrbity.UpdatePlan.TryParse("3.4", out v) && v == new Version(3, 4, 0));
        Check("texto qualquer não vira versão", !TzOrbity.UpdatePlan.TryParse("mais recente", out _));
        Check("vazio não vira versão", !TzOrbity.UpdatePlan.TryParse("", out _));

        Check("volta leva para a versão anterior", TzOrbity.UpdatePlan.RollbackTarget("3.3.0", "3.4.0") == "3.3.0");
        Check("sem anterior registrada não há volta", TzOrbity.UpdatePlan.RollbackTarget("", "3.4.0") == null);
        Check("anterior igual à atual não há volta", TzOrbity.UpdatePlan.RollbackTarget("3.4.0", "3.4.0") == null);
        Check("depois de voltar, o botão não sobe sozinho", TzOrbity.UpdatePlan.RollbackTarget("3.4.0", "3.3.0") == null);

        // A lista do GitHub atrasa logo depois de publicar: só o Release que não existe mais conta como retirado.
        static bool Withdrawn(Func<HttpResponseMessage> answer) { using var http = new HttpClient(new FakeWeb(answer)); return TzOrbity.UpdatePlan.WithdrawnAsync(http, "https://exemplo.test/feed").GetAwaiter().GetResult(); }
        Check("versão que segue publicada não é trocada por uma menor", !Withdrawn(() => new(System.Net.HttpStatusCode.OK)));
        Check("versão retirada do GitHub deixa voltar", Withdrawn(() => new(System.Net.HttpStatusCode.NotFound)));
        Check("GitHub fora do ar ou limitando não conta como retirada", !Withdrawn(() => new(System.Net.HttpStatusCode.InternalServerError)) && !Withdrawn(() => new(System.Net.HttpStatusCode.Forbidden)) && !Withdrawn(() => throw new HttpRequestException("sem rede")));

        Check("a versão de onde voltou fica retida", TzOrbity.UpdatePlan.IsHeld("3.4.0", "3.4.0"));
        Check("uma versão anterior à retida também fica", TzOrbity.UpdatePlan.IsHeld("3.3.9", "3.4.0"));
        Check("uma versão mais nova passa pela pausa", !TzOrbity.UpdatePlan.IsHeld("3.4.1", "3.4.0"));
        Check("sem pausa, nada é retido", !TzOrbity.UpdatePlan.IsHeld("3.4.1", ""));

        Check("o pacote cheio tem o nome do vpk", TzOrbity.UpdatePlan.PackageName("TzIsland", "3.3.0") == "TzIsland-3.3.0-full.nupkg");
        Check("o endereço aponta para o Release daquela versão",
            TzOrbity.UpdatePlan.PackageUrl("https://github.com/th-alves/TzOrbity", "TzIsland", "3.3.0")
            == "https://github.com/th-alves/TzOrbity/releases/download/v3.3.0/TzIsland-3.3.0-full.nupkg");
        Check("barra sobrando no repositório não duplica",
            TzOrbity.UpdatePlan.PackageUrl("https://github.com/th-alves/TzOrbity/", "TzIsland", "3.3.0")
            == "https://github.com/th-alves/TzOrbity/releases/download/v3.3.0/TzIsland-3.3.0-full.nupkg");
        Check("o feed fica no Release daquela versão",
            TzOrbity.UpdatePlan.FeedUrl("https://github.com/th-alves/TzOrbity", "win", "3.3.0")
            == "https://github.com/th-alves/TzOrbity/releases/download/v3.3.0/releases.win.json");

        const string feed = """
            {"Assets":[
              {"PackageId":"TzIsland","Version":"3.3.0","Type":"Full","FileName":"TzIsland-3.3.0-full.nupkg","SHA1":"AA","SHA256":"BB","Size":72432144},
              {"PackageId":"TzIsland","Version":"3.3.0","Type":"Delta","FileName":"TzIsland-3.3.0-delta.nupkg","SHA1":"CC","SHA256":"DD","Size":1743200}]}
            """;
        Check("o feed entrega o pacote cheio, não o delta",
            TzOrbity.UpdatePlan.TryPickFullAsset(feed, "TzIsland", "3.3.0", out var chosen)
            && chosen.FileName == "TzIsland-3.3.0-full.nupkg" && chosen.Sha256 == "BB" && chosen.Size == 72432144);
        Check("versão errada não acha pacote", !TzOrbity.UpdatePlan.TryPickFullAsset(feed, "TzIsland", "3.4.0", out _));
        Check("json quebrado não derruba a leitura", !TzOrbity.UpdatePlan.TryPickFullAsset("{nada", "TzIsland", "3.3.0", out _));
        Check("checksum bate sem diferenciar maiúsculas", TzOrbity.UpdatePlan.Matches(chosen, "bb", null));
        Check("checksum diferente reprova", !TzOrbity.UpdatePlan.Matches(chosen, "XX", null));

        // A linha das Configurações: é o que responde "tenho a correção?" quando a versão não basta.
        var build = new DateTime(2026, 12, 14, 13, 20, 0);
        var check = new DateTime(2026, 12, 14, 14, 2, 0);
        var line = TzOrbity.UpdatePlan.DescribeLine("3.8.3", build, check, "Você está na versão mais recente (3.8.3).");
        Check("a linha traz versão, data da build e da verificação",
            line == "Versão instalada: 3.8.3 · build de 14/12 às 13:20 · última verificação 14/12 às 14:02 — Você está na versão mais recente (3.8.3).", line);
        Check("sem build e sem verificação a linha não inventa dado",
            TzOrbity.UpdatePlan.DescribeLine("3.8.3", null, null, "")
            == "Versão instalada: 3.8.3 · ainda não verificada nesta sessão");
        Check("status vazio não deixa traço solto",
            !TzOrbity.UpdatePlan.DescribeLine("3.8.3", build, check, "  ").Contains(" — ", StringComparison.Ordinal));
    }

    static void RailHugTests()
    {
        Console.WriteLine("barra de seções");
        // A cápsula encolhe até o conteúdo: 20 de margem + 3 × 36 de ícone.
        Check("poucos módulos encolhem a barra", TzOrbity.IslandWindow.RailHeightFor(3, 356) == 128,
            $"{TzOrbity.IslandWindow.RailHeightFor(3, 356)}");
        Check("dez módulos ocupam a barra inteira", TzOrbity.IslandWindow.RailHeightFor(10, 356) == 356);
        Check("muitos módulos param no tamanho da ilha", TzOrbity.IslandWindow.RailHeightFor(20, 356) == 356);
        Check("sem módulo nenhum a engrenagem continua na barra", TzOrbity.IslandWindow.RailHeightFor(0, 356) == 60);
        Check("um módulo ocupa só o próprio ícone", TzOrbity.IslandWindow.RailHeightFor(1, 356) == 56);
        Check("conta negativa não estoura", TzOrbity.IslandWindow.RailHeightFor(-3, 356) == 60);
        Check("ilha menor que o conteúdo devolve a altura da ilha", TzOrbity.IslandWindow.RailHeightFor(3, 100) == 100);
        // Centrada: a sobra da altura vai metade em cima, metade embaixo. Cheia, não desce nada.
        Check("barra curta fica centrada na ilha", TzOrbity.IslandWindow.RailOffsetFor(3, 356) == 114,
            $"{TzOrbity.IslandWindow.RailOffsetFor(3, 356)}");
        Check("barra cheia não desce", TzOrbity.IslandWindow.RailOffsetFor(10, 356) == 0);
        Check("barra só com a engrenagem também centra", TzOrbity.IslandWindow.RailOffsetFor(0, 100) == 20);
    }

    static void FocusLogTests()
    {
        Console.WriteLine("histórico do foco");
        var today = new DateOnly(2026, 12, 14);          // segunda-feira
        var log = new TzOrbity.FocusLog();
        log.Add(today, 25);
        log.Add(today, 25);
        Check("duas sessões no mesmo dia somam", log.MinutesOn(today) == 50, $"{log.MinutesOn(today)}");
        Check("dia sem sessão conta zero", log.MinutesOn(today.AddDays(1)) == 0);
        log.Add(today, -5);
        Check("minuto negativo é ignorado", log.MinutesOn(today) == 50, $"{log.MinutesOn(today)}");
        var big = new TzOrbity.FocusLog();
        big.Add(today, 5000);
        Check("um dia não passa de 24 h", big.MinutesOn(today) == 24 * 60, $"{big.MinutesOn(today)}");

        log.Add(today.AddDays(-1), 25);
        log.Add(today.AddDays(-2), 25);
        Check("sequência conta os dias seguidos", log.Streak(today) == 3, $"{log.Streak(today)}");
        Check("amanhã sem sessão ainda conta a de hoje", log.Streak(today.AddDays(1)) == 3, $"{log.Streak(today.AddDays(1))}");

        var empty = new TzOrbity.FocusLog();
        Check("sem histórico a sequência é zero", empty.Streak(today) == 0);
        empty.Add(today.AddDays(-1), 25);
        Check("hoje ainda sem sessão não corta a sequência", empty.Streak(today) == 1, $"{empty.Streak(today)}");

        // Semana de segunda a hoje: quarta = segunda + terça + quarta; domingo fica de fora.
        var wed = new DateOnly(2026, 12, 16);
        var week = new TzOrbity.FocusLog();
        week.Add(wed, 30); week.Add(wed.AddDays(-1), 20); week.Add(wed.AddDays(-2), 10); week.Add(wed.AddDays(-3), 99);
        Check("semana soma de segunda até hoje", week.Week(wed) == 60, $"{week.Week(wed)}");

        Check("sem histórico a linha diz que não há sessão", empty.Describe(today.AddDays(5)) == "Sem sessões ainda");
        var one = new TzOrbity.FocusLog();
        one.Add(wed, 30);
        Check("um dia só não é sequência", one.Describe(wed) == "Hoje 30 min · semana 30 min", one.Describe(wed));
        Check("quatro dias seguidos aparecem na linha", week.Describe(wed) == "Hoje 30 min · semana 60 min · 4 dias seguidos", week.Describe(wed));
        Check("linha com sequência mostra os dias", log.Describe(today) == "Hoje 50 min · semana 50 min · 3 dias seguidos", log.Describe(today));
    }

    /// <summary>Atalhos: do que a pessoa digita, cola ou arrasta até o que é aberto.</summary>
    static void ShortcutTests()
    {
        Console.WriteLine("atalhos: busca, caminho colado e arraste");
        var apps = new List<InstalledApp> { new("osu!(lazer)", "osu"), new("Google Chrome", "chrome"), new("Paint", "paint"), new("7-Zip Help", "z") };
        List<ShortcutPick> For(string typed) => ShortcutBook.Suggest(typed, apps);
        string Command(string typed) => For(typed).FirstOrDefault()?.Item.Command ?? "";

        Check("digitar o começo do nome acha o programa", Command("osu") == ShortcutBook.AppsFolder + "osu" && Command("chro") == ShortcutBook.AppsFolder + "chrome");
        Check("sem digitar, a lista vem em ordem e sem arquivos de ajuda", For("").Select(p => p.Label).SequenceEqual(new[] { "Google Chrome", "osu!(lazer)", "Paint" }));
        Check("endereço de site vira atalho com https e nome", For("youtube.com")[0].Item is { Command: "https://youtube.com", Name: "Youtube" } && Command("https://www.x.com/a") == "https://www.x.com/a");
        Check("nome de arquivo não é site", !ShortcutBook.IsSite("jogo.exe") && ShortcutBook.IsSite("github.com/jogo.exe"));
        Check("telas do Windows continuam valendo", Command("ms-settings:display") == "ms-settings:display");
        Check("texto sem resposta não inventa atalho", For("xyzxyz inexistente").Count == 0);
        Check("comando do sistema é achado", Command("notepad").EndsWith("notepad.exe", StringComparison.OrdinalIgnoreCase));
        Check("pasta de rede é oferecida sem consultar a rede", Command(@"\\servidor-ausente\jogos") == @"\\servidor-ausente\jogos");

        string dir = Path.Combine(Path.GetTempPath(), "tz-atalhos-" + Guid.NewGuid().ToString("N"), "Meu Jogo");
        Directory.CreateDirectory(dir);
        try
        {
            string game = Path.Combine(dir, "Meu Jogo.exe");
            foreach (string name in new[] { "Meu Jogo.exe", "Editor.exe", "unins000.exe", "UnityCrashHandler64.exe" }) File.WriteAllText(Path.Combine(dir, name), "");
            Check("colar a pasta oferece o jogo primeiro, sem desinstalador, e a pasta por último",
                For(dir).Select(p => Path.GetFileName(p.Item.Command)).SequenceEqual(new[] { "Meu Jogo.exe", "Editor.exe", "Meu Jogo" }), string.Join(", ", For(dir).Select(p => p.Item.Command)));
            Check("o .exe que falta é completado", Command(Path.Combine(dir, "Meu Jogo")) == game);
            Check("aspas do Copiar como caminho são aceitas", Command("\"" + game + "\"") == game);
            Check("arquivo arrastado vira atalho com o nome dele", ShortcutBook.FromFile(game) is { Name: "Meu Jogo" } item && item.Command == game);

            string link = Path.Combine(dir, "Jogar - Atalho.lnk"), web = Path.Combine(dir, "Loja.url");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic made = shell.CreateShortcut(link);
            made.TargetPath = game; made.Arguments = "-tela cheia"; made.Save();
            File.WriteAllText(web, "[InternetShortcut]\r\nURL=steam://rungameid/10\r\n");
            Check("o ícone da área de trabalho vira o programa para onde aponta", ShortcutBook.FromFile(link) is { Name: "Jogar", Args: "-tela cheia" } l && l.Command == game, ShortcutBook.FromFile(link).Command);
            Check("atalho de internet guarda o endereço", ShortcutBook.FromFile(web) is { Name: "Loja", Command: "steam://rungameid/10" });
            bool wasEphemeral = Settings.Ephemeral;
            var kept = Settings.Current.Shortcuts;
            Settings.Ephemeral = true;      // nada disto pode chegar aos ajustes de verdade
            var bare = SynchronizationContext.Current;
            // O que cliques e arrastes têm no app: a continuação volta à linha da interface.
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            try
            {
                Settings.Current.Shortcuts = new();
                var view = new ShortcutsView();
                bool Dropped(params string[] paths)
                {
                    var task = view.Take(paths);
                    for (int i = 0; i < 300 && !task.IsCompleted; i++)
                    {
                        Thread.Sleep(10);
                        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    }
                    if (task.Exception is { } broke) Console.WriteLine("  erro " + broke.InnerException);
                    return task.IsCompletedSuccessfully;
                }
                Check("arrastar dois arquivos cria dois atalhos, e repetir não duplica", Dropped(link, web) && Dropped(link)
                    && Settings.Current.Shortcuts.Select(s => s.Name).SequenceEqual(new[] { "Jogar", "Loja" }), string.Join(", ", Settings.Current.Shortcuts.Select(s => s.Name)));
            }
            finally { Settings.Current.Shortcuts = kept; Settings.Ephemeral = wasEphemeral; SynchronizationContext.SetSynchronizationContext(bare); }
            Check("o que está na área de trabalho vem antes", ShortcutBook.Suggest("", apps, new[] { link })[0].Label == "Jogar");
        }
        finally { Directory.Delete(Path.GetDirectoryName(dir)!, true); }

        Check("programa do sistema tem ícone com transparência", ShellIcons.Load(ShortcutBook.IconTarget(new() { Command = "explorer.exe" })!) is BitmapSource { PixelWidth: > 0 } icon && icon.Format == PixelFormats.Pbgra32);
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());      // o que quebrava: entrega em outra linha
        try
        {
            int ui = Environment.CurrentManagedThreadId, got = 0;
            ShellIcons.Get("teste-" + Guid.NewGuid(), () => ShortcutBook.Locate("explorer"), _ => got = Environment.CurrentManagedThreadId);
            for (int i = 0; i < 200 && got == 0; i++)
            {
                Thread.Sleep(10);
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            Check("o ícone chega na linha da interface", got == ui, $"{got} / {ui}");
        }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
        Check("site e bloqueio ficam com o desenho", ShortcutBook.IconTarget(new() { Command = "https://x.com" }) == null
            && ShortcutBook.IconTarget(new() { Command = "rundll32.exe", Args = "user32.dll,LockWorkStation" }) == null);
        Check("todo desenho de atalho existe", new[] { "ms-settings:", "ms-screenclip:", "https://x", "rundll32.exe", "calc" }
            .All(c => Ico.Has(ShortcutBook.Glyph(new() { Command = c, Args = c == "rundll32.exe" ? "user32.dll,LockWorkStation" : "" }).Icon)));

        Console.WriteLine("calendário: círculo e evento");
        Check("o destaque do dia cabe na casa em qualquer tamanho, com quatro a seis semanas",
            new[] { 80.0, 120, 145, 260 }.All(h => Enumerable.Range(4, 3).All(w => AgendaView.Disc(236, h, w) is var d && d >= 19 && d <= Math.Max(19, h / w) && d <= 236 / 7.0)));
        var day = new DateTime(2032, 2, 29);
        static IEnumerable<DependencyObject> Inside(DependencyObject root) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i)).SelectMany(c => Inside(c).Prepend(c));
        var month = new AgendaView();
        bool Round(double w, double h)
        {
            month.View.Measure(new Size(w, h));
            month.View.Arrange(new Rect(0, 0, w, h));
            month.View.UpdateLayout();
            var stage = Inside(month.View).OfType<Canvas>().First();
            var days = stage.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList();
            var mark = stage.Children.OfType<Border>().Single();
            var at = (TranslateTransform)mark.RenderTransform;
            return days.All(b => b.ActualWidth == b.ActualHeight && b.ActualHeight >= 12) && mark.ActualWidth == mark.ActualHeight
                && days.Count(b => Math.Abs(Canvas.GetLeft(b) - at.X) < 0.01 && Math.Abs(Canvas.GetTop(b) - at.Y) < 0.01) == 1;
        }
        bool round = true;
        foreach (string date in new[] { "2026-12-25", "2027-02-01", "2027-05-31", "2026-08-31" })
        {
            month.Go(DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture));
            round &= Round(640, 145) && Round(500, 110) && Round(900, 240);
        }
        Check("dia e destaque são círculos, alinhados, em meses de quatro a seis semanas", round);
        Check("evento sem hora vale o dia todo", AgendaView.Compose(day, " Folga ", "") is { AllDay: true, Title: "Folga" } free && free.Start == day && free.End == day.AddDays(1));
        Check("evento com hora dura uma hora, e hora errada não grava", AgendaView.Compose(day, "Dentista", "15:00") is { AllDay: false } at && at.Start == day.AddHours(15) && at.End == day.AddHours(16)
            && AgendaView.Compose(day, "Dentista", "25:00") == null);
        Check("a distância do dia é dita por extenso", new[] { 0, 1, -1, 5, -3 }.Select(n => AgendaView.Distance(day.AddDays(n), day)).SequenceEqual(new[] { "Hoje", "Amanhã", "Ontem", "Em 5 dias", "Há 3 dias" }));
    }

    static void ScheduleInputTests()
    {
        var day = new DateTime(2032, 2, 29);
        var box = new TextBox();
        TasksView.MaskWhen(box);
        box.Text = "1234";
        Check("máscara insere dois-pontos na hora de quatro dígitos", box.Text == "12:34");
        box.Text = "930";
        Check("máscara aceita hora de um dígito", box.Text == "9:30");
        Check("evento usa a data selecionada inclusive em ano bissexto",
            AgendaView.TryEventTime(day, box.Text, out var start) && start == day.AddMinutes(570));
        Check("evento aceita meia-noite e o último minuto do dia",
            AgendaView.TryEventTime(day, "00:00", out start) && start == day
            && AgendaView.TryEventTime(day, "23:59", out start) && start == day.AddMinutes(1439));
        box.Text = "2460";
        Check("máscara não converte hora inválida em outro horário",
            box.Text.Length > 0 && !AgendaView.TryEventTime(day, box.Text, out _));
        Check("evento rejeita horário incompleto, inválido e data embutida",
            new[] { "", "12:", "24:00", "08:60", "01/03 14:00" }.All(s => !AgendaView.TryEventTime(day, s, out _)));
    }

    /// <summary>Contorno medido da ilha: a luz do timer e a da barra andam por ele.</summary>
    static void EdgePathTests()
    {
        Console.WriteLine("contorno medido (EdgePath)");
        var path = new EdgePath();
        string Off = "";
        Check("forma nova pede desenho e a repetida não", path.Body(4, 230, 35, 17.5, 17.5) && !path.Body(4, 230, 35, 17.5, 17.5));
        double round = 2 * (230 - 35) + Math.PI * 35;
        Check("cápsula fechada tem o perímetro certo", path.Closed && Math.Abs(path.Length - round) < 1e-6, $"{path.Length:0.###} / {round:0.###}");
        Check("começa no meio do topo e segue para a direita",
            (path.At(0) - new Point(119, 0)).Length < 1e-6 && path.At(20).X > 119 && path.At(20).Y < 1e-6);
        Check("metade do caminho é o meio da base", (path.At(path.Length / 2) - new Point(119, 35)).Length < 1e-6);
        Check("posição negativa ou além do fim dá a volta", (path.At(-10) - path.At(path.Length - 10)).Length < 1e-6
            && (path.At(path.Length + 10) - path.At(10)).Length < 1e-6);

        path.Body(0, 48, 300, 20, 20);
        var left = path.At(path.LeftAt(120));
        Check("altura da lateral esquerda cai na lateral esquerda", (left - new Point(0, 120)).Length < 1e-6, $"{left}");

        // O notch segue as mesmas medidas do recorte: nenhum ponto fora dele, nenhum salto entre trechos.
        var notch = new NotchPath();
        path.Notch(230, 35, 10.5, 14, 6, 10.5, false);
        notch.Update(230, 35, 10.5, 14, 6, 10.5, false);
        Check("notch encostado é aberto e vai de ponta a ponta por baixo", !path.Closed
            && (path.At(0) - new Point(6, 0)).Length < 1e-6 && (path.At(path.Length) - new Point(236, 0)).Length < 1e-6
            && Math.Abs(path.At(path.Length / 2).Y - 35) < 1e-6);
        Check("contorno do notch é o do recorte", OnOutline(path, notch.Line), Off);
        path.Notch(230, 35, 10.5, 14, 6, -10.5, true);
        notch.Update(230, 35, 10.5, 14, 6, -10.5, true);
        Check("notch solto fecha e continua no recorte", path.Closed && OnOutline(path, notch.Line), Off);
        path.Notch(230, 35, 10.5, 14, 6, -6, false);
        notch.Update(230, 35, 10.5, 14, 6, -6, false);
        Check("notch no meio do descolamento continua no recorte", !path.Closed && OnOutline(path, notch.Line), Off);

        // Trecho desenhado: comprimento e pontas batem com o pedido, inclusive cruzando o começo.
        path.Body(0, 230, 35, 17.5, 17.5);
        foreach (var (from, to) in new[] { (0d, 60d), (-25d, 40d), (path.Length - 12, path.Length + 90), (0d, path.Length) })
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open()) path.Trace(ctx, from, to);
            var filled = PathGeometry.CreateFromGeometry(g);
            foreach (var f in filled.Figures) f.IsFilled = true;      // o achatamento do WPF ignora figura sem preenchimento
            var flat = filled.GetFlattenedPathGeometry(.001, ToleranceType.Absolute);
            flat.GetPointAtFractionLength(0, out var a, out _);
            flat.GetPointAtFractionLength(1, out var b, out _);
            Check($"trecho de {from:0} a {to:0} vai de ponta a ponta",
                (a - path.At(from)).Length < .05 && (b - path.At(to)).Length < .05 && Math.Abs(Run(flat) - (to - from)) < .3, $"{a} {b} {Run(flat):0.##}");
        }
        var none = new StreamGeometry();
        using (var ctx = none.Open()) { path.Trace(ctx, 10, 10); path.Trace(ctx, 10, double.NaN); }
        Check("trecho vazio ou inválido não desenha", none.Bounds.IsEmpty);
        path.Body(0, 0, -3, 40, 40);
        Check("medida impossível não quebra", double.IsFinite(path.Length) && double.IsFinite(path.At(3).X));

        static double Run(PathGeometry g)
        {
            double sum = 0;
            foreach (var f in g.Figures)
            {
                var p = f.StartPoint;
                foreach (var s in f.Segments)
                    foreach (var q in s is PolyLineSegment poly ? poly.Points : new PointCollection { ((LineSegment)s).Point }) { sum += (q - p).Length; p = q; }
                if (f.IsClosed) sum += (f.StartPoint - p).Length;
            }
            return sum;
        }

        bool OnOutline(EdgePath path, Geometry line)
        {
            Off = "";
            // Distância até o contorno achatado, à mão: o StrokeContains do WPF ignora a tolerância pedida nos arcos.
            var copy = PathGeometry.CreateFromGeometry(line);
            foreach (var f in copy.Figures) f.IsFilled = true;
            var corners = new List<Point>();
            foreach (var f in copy.GetFlattenedPathGeometry(.0005, ToleranceType.Absolute).Figures)
            {
                corners.Add(f.StartPoint);
                foreach (var g in f.Segments)
                    if (g is PolyLineSegment poly) corners.AddRange(poly.Points); else corners.Add(((LineSegment)g).Point);
                if (f.IsClosed) corners.Add(f.StartPoint);
            }
            double Gap(Point p)
            {
                double best = double.MaxValue;
                for (int i = 1; i < corners.Count; i++)
                {
                    Vector d = corners[i] - corners[i - 1];
                    double t = d.LengthSquared > 0 ? Math.Clamp((p - corners[i - 1]) * d / d.LengthSquared, 0, 1) : 0;
                    best = Math.Min(best, (p - (corners[i - 1] + d * t)).Length);
                }
                return best;
            }
            var last = path.At(0);
            for (int i = 0; i <= 400; i++)
            {
                var p = path.At(path.Length * i / 400 * .99999);
                if (Gap(p) > .02 || (p - last).Length > path.Length / 400 + .01)
                {
                    Off = $"passo {i}: {p}, a {Gap(p):0.###} do recorte";
                    return false;
                }
                last = p;
            }
            return true;
        }
    }

    static void WaterTankTests()
    {
        Console.WriteLine("tanque de água (WaterTank)");
        const int windows = 12, nodes = 8;
        double Run(WaterTank tank, double seconds, double dt = 1 / 120d)
        {
            double t = 0;
            while (t < seconds) { t += dt; if (!tank.Step(dt)) break; }
            return t;
        }
        double Mean(WaterTank tank, int window) => Enumerable.Range(0, nodes).Average(k => tank.Height(window, k));
        double Highest(WaterTank tank, int from, int to) =>
            Enumerable.Range(from, to - from).SelectMany(w => Enumerable.Range(0, nodes).Select(k => tank.Height(w, k))).Max();

        var tank = new WaterTank(windows, nodes);
        tank.Pour(6, 1);
        Run(tank, .3);
        Check("a água entra pela esquerda e atravessa as barras",
            Mean(tank, 0) > Mean(tank, 1) + .05 && Mean(tank, 1) > Mean(tank, 3) + .05 && Mean(tank, 5) < .02,
            string.Join(" ", Enumerable.Range(0, 6).Select(w => Mean(tank, w).ToString("0.00"))));
        double rest = Run(tank, 9);
        Check("encher assenta sozinho em até 4,5 s, liso e na altura", !tank.Moving && rest < 4.2
            && Enumerable.Range(0, windows).All(w => Mean(tank, w) == (w < 6 ? 1 : 0)), $"{rest + .3:0.00} s");
        Check("tanque parado não pede quadro", !tank.Step(1 / 60d));

        // Volume: no meio da altura nada é cortado pela borda, então a média da ondulação tem de ser zero.
        tank = new WaterTank(windows, nodes);
        tank.Pour(12, .5);
        tank.Settle();
        tank.Splash(.3, Tz.Water.Splash);
        double drift = 0, sway = 0;
        for (int i = 0; i < 240; i++)
        {
            tank.Step(1 / 120d);
            drift = Math.Max(drift, Math.Abs(Enumerable.Range(0, windows).Average(w => Mean(tank, w)) - .5));
            sway = Math.Max(sway, Highest(tank, 0, windows) - .5);
        }
        Check("a ondulação não cria nem some com água", drift < 1e-9 && sway > .02, $"desvio {drift:0.0e0}, crista {sway:0.000}");

        // A onda anda: um respingo na esquerda chega à direita depois, e volta.
        tank = new WaterTank(windows, nodes);
        tank.Pour(12, .5);
        tank.Settle();
        tank.Splash(0, Tz.Water.Splash);
        double reached = 0;
        for (double t = 0; t < 4 && reached == 0; t += 1 / 120d)
        {
            tank.Step(1 / 120d);
            if (Math.Abs(tank.Height(11, 4) - .5) > .003) reached = t;
        }
        Check("a crista leva tempo para atravessar o tanque", reached is > 1.2 and < 3, $"{reached:0.00} s");

        // O mesmo instante em qualquer taxa de quadros.
        double[] At(double dt)
        {
            var other = new WaterTank(windows, nodes);
            other.Pour(6, 1);
            for (int i = 0; i < (int)Math.Round(.5 / dt); i++) other.Step(dt);
            return Enumerable.Range(0, 6).Select(w => Mean(other, w)).ToArray();
        }
        double[] fast = At(1 / 120d), slow = At(1 / 30d);
        Check("a onda é a mesma a 30 e a 120 quadros por segundo", fast.Zip(slow).All(p => Math.Abs(p.First - p.Second) < .03));

        // Inverter no meio continua de onde está; nada fora da faixa nem inválido em nenhuma ordem de pedidos.
        tank = new WaterTank(windows, nodes);
        tank.Pour(9, 1);
        Run(tank, .4);
        double before = Mean(tank, 1);
        tank.Pour(2, .3);
        Check("mudar de ideia no meio continua da altura atual", Mean(tank, 1) == before);
        var random = new Random(7);
        bool sane = true;
        for (int i = 0; i < 4000; i++)
        {
            if (i % 37 == 0) tank.Pour(random.Next(0, 13), random.NextDouble());
            if (i % 91 == 0) tank.Splash(random.NextDouble(), Tz.Water.Splash);
            if (i % 113 == 0) tank.Tide(random.Next(2) == 0);
            tank.Step(random.NextDouble() * .04);
            for (int w = 0; w < windows; w++)
                for (int k = 0; k < nodes; k++)
                    sane &= tank.Height(w, k) is >= 0 and <= 1 && tank.Height(w, k, true) is >= 0 and <= 1;
        }
        tank.Tide(false);
        double end = Run(tank, 20);
        Check("pedidos em qualquer ordem mantêm a água na janela e assentam", sane && !tank.Moving, $"{end:0.0} s");

        // O tempo passando: sobe sem levantar onda, com o mar de fundo só enquanto corre.
        tank = new WaterTank(windows, nodes);
        tank.Pour(6, .4);
        tank.Tide(true);
        tank.Settle();
        double top = Highest(tank, 0, 6);
        tank.Step(.5);
        Check("mar de fundo ondula com o tanque assentado", !tank.Moving && top > .41 && tank.Height(2, 3) != .4 && Highest(tank, 6, 12) == 0);
        tank.Tide(false);
        Run(tank, 3);
        Check("pausar acalma a superfície por inteiro", !tank.Moving && tank.Swell == 0
            && Enumerable.Range(0, nodes).All(k => tank.Height(3, k) == .4));
        tank.Pour(6, .405);
        double rough = 0;
        while (tank.Step(1 / 120d)) rough = Math.Max(rough, Enumerable.Range(0, nodes).Max(k => tank.Height(0, k)) - Enumerable.Range(0, nodes).Min(k => tank.Height(0, k)));
        Check("o tempo passando sobe a água lisa", rough < .001 && tank.Height(5, 7) == .405, $"{rough:0.0000}");

        tank = new WaterTank(windows, nodes);
        tank.Pour(0, .5);
        tank.Splash(.5, Tz.Water.Splash);
        Check("tanque seco não tem onda nem respingo", Enumerable.Range(0, windows).All(w => Enumerable.Range(0, nodes)
            .All(k => tank.Height(w, k) == 0 && tank.Height(w, k, true) == 0)));
        tank.Pour(3, .5);
        tank.Settle();
        tank.Splash(.5, Tz.Water.Splash);
        Run(tank, 9);
        Check("respingo em tanque parcial assenta", !tank.Moving && tank.Height(1, 2) == .5 && Highest(tank, 3, 12) == 0);

        long bytes = GC.GetAllocatedBytesForCurrentThread();
        tank.Pour(12, 1);
        for (int i = 0; i < 200; i++) { tank.Step(1 / 120d); tank.Height(3, 2); }
        Check("a água não aloca por quadro", GC.GetAllocatedBytesForCurrentThread() == bytes);
    }

    static void TimerWaveTests()
    {
        const double dip = 1.25;                       // 125%
        const int width = 455, height = 140;           // 364 × 112 DIPs
        var blocks = FocusPage.BuildBlocks(out var water, _ => { });
        blocks.Width = 364; blocks.Height = 112;
        blocks.Measure(new Size(364, 112));
        blocks.Arrange(new Rect(0, 0, 364, 112));
        blocks.UpdateLayout();
        int baseline = MotionHost.SinksCount;
        int Added() => MotionHost.SinksCount - baseline;
        var buttons = blocks.Children.OfType<Grid>().Select(c => c.TranslatePoint(new Point(0, 0), blocks)).ToArray();
        var sizes = blocks.Children.OfType<Grid>().Select(c => c.RenderSize).ToArray();
        double top = buttons[0].Y, tall = sizes[0].Height;

        // Só a água, sem os trilhos por baixo.
        byte[] Render()
        {
            blocks.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96 * dip, 96 * dip, PixelFormats.Pbgra32);
            image.Render(water);
            var pixels = new byte[width * height * 4];
            image.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }
        Vector origin = VisualTreeHelper.GetOffset(water);
        // Altura opaca (0 a 1) em cada coluna do miolo de uma barra, longe dos cantos arredondados; o vaso e a onda de trás são translúcidos.
        double[] Profile(byte[] pixels, int bar)
        {
            int x0 = (int)Math.Ceiling((buttons[bar].X + 6) * dip), x1 = (int)((buttons[bar].X + sizes[bar].Width - 6) * dip);
            int y0 = (int)Math.Round(top * dip), y1 = (int)Math.Round((top + tall) * dip);
            var heights = new double[x1 - x0];
            for (int x = x0; x < x1; x++)
                for (int y = y0; y < y1; y++)
                    if (pixels[(y * width + x) * 4 + 3] >= 220) { heights[x - x0] = (y1 - y) / (double)(y1 - y0); break; }
            return heights;
        }
        double Mean(byte[] pixels, int bar) => Profile(pixels, bar).Average();
        void Advance(double seconds)
        {
            for (double t = 0; t < seconds; t += 1 / 120d)
                if (!water.Step(1 / 120d)) { MotionHost.Detach(water); break; }
        }

        try
        {
            water.Set(0, 1, false, false, true);
            Check("timer vazio não desenha nem pede quadro", Added() == 0 && Render().All(b => b == 0));
            water.Set(6, 1, false, false, true);
            Check("escolher a duração usa um relógio só", Added() == 1, $"{Added()}");
            Advance(.45);
            var early = Render();
            Check("a água entra pela esquerda e a frente ainda não chegou à última barra",
                Mean(early, 0) > .6 && Mean(early, 0) > Mean(early, 2) + .1 && Mean(early, 5) < .1 && Mean(early, 6) == 0,
                string.Join(" ", Enumerable.Range(0, 7).Select(b => Mean(early, b).ToString("0.00"))));
            var slope = Profile(early, 2);
            Check("a superfície é inclinada dentro da janela, não uma barra que sobe", slope.Max() - slope.Min() > .04, $"{slope.Max() - slope.Min():0.000}");
            Advance(5);
            var full = Render();
            bool flat = true;
            for (int bar = 0; bar < 6; bar++)
            {
                int x = (int)((buttons[bar].X + sizes[bar].Width / 2) * dip), y = (int)((top + tall / 2) * dip), at = (y * width + x) * 4;
                var o = ((SolidColorBrush)K.Orange).Color;
                flat &= full[at] == o.B && full[at + 1] == o.G && full[at + 2] == o.R && full[at + 3] == 255 && Profile(full, bar).Min() > .985;
            }
            Check("cheia e parada, a barra é laranja chapado e nenhum quadro é pedido", flat && Added() == 0);
            // As janelas do desenho coincidem com as barras de verdade, em pixels.
            bool aligned = true;
            for (int bar = 0; bar < 6; bar++)
            {
                int y = (int)((top + tall / 2) * dip), a = width, b = 0;
                for (int x = (int)((buttons[bar].X - 2) * dip); x < (buttons[bar].X + sizes[bar].Width + 2) * dip; x++)
                    if (x >= 0 && full[(y * width + x) * 4 + 3] >= 128) { a = Math.Min(a, x); b = Math.Max(b, x + 1); }
                aligned &= Math.Abs(a - buttons[bar].X * dip) <= .75 && Math.Abs(b - (buttons[bar].X + sizes[bar].Width) * dip) <= .75;
            }
            Check("a água cabe exatamente nas barras a 125%", aligned);

            water.Set(6, 1, false, false, true);
            Check("repetir o mesmo pedido não acorda o relógio", Added() == 0);
            water.Set(6, .3, true, true, true);
            Check("iniciar liga a onda e o mar de fundo", Added() == 2, $"{Added()}");
            Advance(6);
            Check("correndo e assentado, só o mar de fundo pede quadro", Added() == 1 && !water.Tank.Moving && water.Tank.Swell == 1, $"{Added()}");
            var sea = Render();
            Check("correndo, a água fica no nível do tempo e ondula", Math.Abs(Enumerable.Range(0, 6).Average(b => Mean(sea, b)) - .3) < .04
                && Enumerable.Range(0, 6).Max(b => Profile(sea, b).Max()) - Enumerable.Range(0, 6).Min(b => Profile(sea, b).Min()) > .04 && Mean(sea, 7) == 0);
            water.Set(6, .3, true, false, true);
            Advance(6);
            var still = Render();
            Check("pausar deixa a água lisa e zero quadros", Added() == 0
                && Enumerable.Range(0, 6).All(b => Profile(still, b).Max() - Profile(still, b).Min() < .015), $"{Added()}");
            water.Set(6, .3, true, true, true);
            Advance(.2);
            water.Set(6, .3, true, true, false);
            Check("esconder a página solta tudo na hora", Added() == 0 && !water.Tank.Moving && water.Tank.Swell == 0);

            water.Set(12, 1, false, false, true);
            Advance(.4);
            water.Set(3, 1, false, false, true);
            Advance(6);
            var few = Render();
            Check("inverter no meio esvazia as barras que sobraram", Added() == 0 && Mean(few, 2) > .985 && Mean(few, 3) == 0 && Mean(few, 8) == 0);
        }
        finally
        {
            water.Set(0, 1, false, false, false);
            Check("timer não deixa consumidor para trás", Added() == 0);
        }

        Check("parado, as barras mostram a duração escolhida", FocusPage.Fill(false, 30, 0) == (6, 1) && FocusPage.Fill(false, 3, 0) == (0, 1)
            && FocusPage.Fill(false, 180, .5) == (12, 1));
        Check("andando, a água é o tempo que passou, com pelo menos uma barra", FocusPage.Fill(true, 30, .4) == (6, .4)
            && FocusPage.Fill(true, 1, .4) == (1, .4) && FocusPage.Fill(true, 90, 0) == (12, 0));
    }

    static void FocusFillTests()
    {
        var clock = new FocusService();
        int ticks = 0;
        clock.Tick += () => ticks++;
        try
        {
            clock.PomoToggle();
            clock.PomoSelect(false);
            clock.PomoSelect(false);
            Check("trocar para pausa preserva execução e emite um único tick por mudança",
                ticks == 2 && clock.Pomo.Running && clock.Pomo.Phase == FocusPhase.ShortBreak);
            clock.PomoToggle();
            clock.PomoSelect(true);
            Check("voltar ao foco parado atualiza sem iniciar", ticks == 4 && !clock.Pomo.Running
                && clock.Pomo.Phase == FocusPhase.Focus && clock.Pomo.Completed == 0);
        }
        finally { clock.Stop(); }
        Console.WriteLine("preenchimento do foco, meta de água e troca de abas");
        // Água: sobe de baixo para cima (origem no pé da célula).
        Check("água nasce no pé da célula", FocusPage.FillOrigin.X == 0.5 && FocusPage.FillOrigin.Y == 1,
            $"{FocusPage.FillOrigin}");
        // Renderiza uma célula em meia escala: o topo fica vazio e o pé fica preenchido (sobe de baixo).
        var cell = new Grid { Width = 20, Height = 20, ClipToBounds = true };
        cell.Children.Add(new Border
        {
            Background = Brushes.Orange, RenderTransform = new ScaleTransform(1, 0.5),
            RenderTransformOrigin = FocusPage.FillOrigin
        });
        cell.Measure(new System.Windows.Size(20, 20));
        cell.Arrange(new System.Windows.Rect(0, 0, 20, 20));
        cell.UpdateLayout();
        var bmp = new RenderTargetBitmap(20, 20, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(cell);
        var pixels = new byte[20 * 20 * 4];
        bmp.CopyPixels(pixels, 20 * 4, 0);
        int Alpha(int x, int y) => pixels[(y * 20 + x) * 4 + 3];
        Check("meia escala preenche o pé e deixa o topo vazio", Alpha(10, 3) == 0 && Alpha(10, 16) > 200,
            $"topo={Alpha(10, 3)} pé={Alpha(10, 16)}");

        var strip = FocusPage.BuildBlocks(out var water12, _ => { });
        strip.Width = 364; strip.Height = 112;
        strip.Measure(new System.Windows.Size(364, 112));
        strip.Arrange(new System.Windows.Rect(0, 0, 364, 112));
        bool Filled(int index) => Enumerable.Range(0, TimerWater.Nodes).All(k => water12.Tank.Height(index, k) == 1);
        bool Empty(int index) => Enumerable.Range(0, TimerWater.Nodes).All(k => water12.Tank.Height(index, k) == 0);
        water12.Set(2, 1, false, false, false);
        Check("timer preenche somente os blocos ativos", Filled(0) && Filled(1) && Empty(2) && Empty(3));
        bool oldAnim = Settings.Current.Animations, oldReduced = SystemMotion.Reduced;
        try
        {
            Settings.Current.Animations = true;
            SystemMotion.Reduced = false;
            EdgePathTests();
            WaterTankTests();
            TimerWaveTests();
            water12.Set(4, 1, false, false, true);
            water12.Set(1, 1, false, false, true);
            water12.Set(1, 1, false, false, false);
            Check("ocultar resolve a onda invertida", Filled(0) && Empty(1) && Empty(2) && Empty(3));
            SystemMotion.Reduced = true;
            water12.Set(3, 1, false, false, true);
            Check("movimento reduzido preenche imediatamente", Filled(0) && Filled(1) && Filled(2) && Empty(3));
            water12.Set(3, .5, true, true, true);
            Check("movimento reduzido não liga o mar de fundo", water12.Tank.Swell == 0 && water12.Tank.Height(1, 3) == .5);
        }
        finally
        {
            Settings.Current.Animations = oldAnim;
            SystemMotion.Reduced = oldReduced;
        }

        // Iniciar pelo comando rápido ou por IPC (TimerSet + TimerStart) também precisa ligar o relógio do serviço.
        var direct = new FocusService();
        var savedTimer = (Settings.Current.TimerMinutes, Settings.Current.TimerSeconds);
        int beats = 0;
        direct.TimerSet(25);
        direct.Tick += () => beats++;
        direct.TimerStart();
        var beatFrame = new System.Windows.Threading.DispatcherFrame();
        var beatEnd = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        beatEnd.Tick += (_, _) => { beatEnd.Stop(); beatFrame.Continue = false; };
        beatEnd.Start();
        System.Windows.Threading.Dispatcher.PushFrame(beatFrame);
        direct.Timer.Skip(TimeSpan.FromMinutes(20));
        direct.TimerBegin(5);
        Check("um timer novo começa do zero mesmo com outro andando", direct.Timer.Running && direct.Timer.Remaining > TimeSpan.FromSeconds(298), direct.Timer.Remaining.ToString());
        direct.Stop();
        (Settings.Current.TimerMinutes, Settings.Current.TimerSeconds) = savedTimer;
        Check("temporizador iniciado por comando rápido anda", beats >= 2, $"{beats} avisos em 0,7 s");

        // As saídas de som vêm de outra thread: o retorno chega na interface, e com a mesma lista da leitura direta.
        var aside = new MixerService();
        var mixFrame = new System.Windows.Threading.DispatcherFrame();
        var mixEnd = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        mixEnd.Tick += (_, _) => mixFrame.Continue = false;
        mixEnd.Start();
        int home = Environment.CurrentManagedThreadId, came = 0;
        aside.ReadAside(() => { came = Environment.CurrentManagedThreadId; mixFrame.Continue = false; });
        bool early = aside.Known;
        System.Windows.Threading.Dispatcher.PushFrame(mixFrame);
        mixEnd.Stop();
        var far = aside.Devices;
        aside.Refresh(devices: true);
        Check("mixer lê as saídas sem segurar a interface", !early && aside.Known && came == home && far.SequenceEqual(aside.Devices), $"{far.Count} e {aside.Devices.Count} saídas");
        aside.Stop();

        // Meta de água editável e persistida no JSON, sempre limitada a 1..12 copos.
        var water = new WaterTracker();
        int waterChanges = 0;
        water.Changed += () => waterChanges++;
        water.SetGoal(10);
        Check("meta de água muda e notifica", water.Goal == 10 && waterChanges == 1, $"meta={water.Goal} avisos={waterChanges}");
        water.Set(5);
        water.SetGoal(2);
        Check("reduzir a meta limita os copos do dia", water.Goal == 2 && water.Glasses == 2,
            $"meta={water.Goal} copos={water.Glasses}");
        water.SetGoal(99);
        Check("meta máxima é 12 copos (3 L)", water.Goal == 12, $"{water.Goal}");
        water.SetGoal(-4);
        Check("meta mínima é 1 copo (250 ml)", water.Goal == 1, $"{water.Goal}");
        water.Stop();
        var reloaded = new WaterTracker();
        Check("meta de água persiste ao reabrir", reloaded.Goal == 1, $"{reloaded.Goal}");
        reloaded.Stop();

        // Trocar de aba no Foco anima a entrada/saída (e respeita movimento reduzido).
        var focus = new FocusPage();
        focus.Shown();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var waterPanel = typeof(FocusPage).GetField("_pWater", flags)?.GetValue(focus) as Grid;
        var timerPanel = typeof(FocusPage).GetField("_pTimer", flags)?.GetValue(focus) as Grid;
        var pomoPanel = typeof(FocusPage).GetField("_pPomo", flags)?.GetValue(focus) as Grid;
        bool tabAnim = false, tabReduced = false;
        try
        {
            Settings.Current.Animations = true; SystemMotion.Reduced = false;
            focus.SelectTab(3);
            tabAnim = waterPanel != null && timerPanel != null && pomoPanel != null
                && waterPanel.Visibility == Visibility.Visible
                && MotionEngine.IsAnimating(waterPanel, UIElement.OpacityProperty)
                && pomoPanel.Visibility == Visibility.Visible
                && MotionEngine.IsAnimating(pomoPanel, UIElement.OpacityProperty);
            SystemMotion.Reduced = true;
            focus.SelectTab(0);
            tabReduced = timerPanel != null && waterPanel != null
                && timerPanel.Visibility == Visibility.Visible
                && !MotionEngine.IsAnimating(timerPanel, UIElement.OpacityProperty)
                && waterPanel.Visibility == Visibility.Collapsed;
        }
        finally
        {
            focus.Hidden();
            Settings.Current.Animations = oldAnim; SystemMotion.Reduced = oldReduced;
        }
        Check("trocar de aba no Foco anima a saída e a entrada", tabAnim);
        Check("movimento reduzido troca de aba sem animação", tabReduced);

        var ring = new RingArc();
        MotionEngine.Jump(ring, RingArc.ValueProperty, 0.5);
        Check("anel da água tem valor animável", Math.Abs(ring.Value - 0.5) < 1e-9, $"{ring.Value}");
        Check("anel redesenha ao mudar o valor",
            RingArc.ValueProperty.GetMetadata(typeof(RingArc)) is FrameworkPropertyMetadata { AffectsRender: true });

        // Trocar de aba em Produtividade pela notificação do clique (o caminho do mouse) não pode
        // reentrar em Select pela notificação: antes isso estourava a pilha e fechava o app.
        var page = new ProductivityPage();
        page.Shown();
        var field = typeof(ProductivityPage).GetField("_tabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var tabs = field?.GetValue(page) as AyaTabs;
        bool ok = tabs != null;
        if (tabs != null)
            for (int i = 0; i < 4; i++)
            {
                tabs.Select(i, true);
                ok &= tabs.Selected == i;
            }
        page.Hidden();
        Check("trocar de aba em Produtividade notificando uma vez não recursa", ok);
    }

    static void RoutineTests()
    {
        Console.WriteLine("rotinas em um comando");
        var r = TzOrbity.Routine.Parse("dnd on; timer 25m start; page focus");
        Check("três passos viram três comandos", r.Count == 3, $"{r.Count}");
        Check("passo dnd liga o não perturbar", r[0].Type == "dnd" && r[0].Mode == "on");
        Check("passo timer vira 25 min", r[1].Type == "timer" && r[1].Value == 1500, $"{r[1].Value}");
        Check("passo page abre a página", r[2].Type == "page" && r[2].Mode == "focus");
        Check("passo desconhecido não derruba os outros", TzOrbity.Routine.Parse("voar alto; dnd on").Count == 1);
        Check("rotina vazia não tem passo", TzOrbity.Routine.Parse("  ").Count == 0);
        var q = TzOrbity.Routine.Parse("notify \"Oi; tudo bem\"");
        Check("ponto e vírgula dentro de aspas não separa", q.Count == 1 && q[0].Title == "Oi; tudo bem",
            q.Count > 0 ? q[0].Title ?? "" : "vazio");
        var saved = TzOrbity.Routine.Saved("Trabalho = dnd on; page focus\nlinha sem igual\nX = y");
        Check("rotinas salvas leem nome e passos",
            saved.Count == 2 && saved[0].Name == "Trabalho" && saved[0].Steps == "dnd on; page focus", $"{saved.Count}");
        const string config = "Trabalho = dnd on; page focus";
        Check("nome salvo roda os passos dele", TzOrbity.Routine.Resolve("trabalho", config).Count == 2);
        Check("texto livre roda como passos", TzOrbity.Routine.Resolve("mute on", config).Count == 1);
        Check("nome desconhecido não vira passo", TzOrbity.Routine.Resolve("trabalhar", config).Count == 0);
    }

    static void MicDndTests()
    {
        Console.WriteLine("microfone em uso segura os banners");
        static bool D(bool manual, bool focusDnd, bool pomoFocus, bool micDnd, bool micInUse)
            => TzOrbity.Hub.DndRule(manual, focusDnd, pomoFocus, micDnd, micInUse);

        Check("sem nada ligado, os banners passam", !D(false, false, false, false, false));
        Check("microfone em uso liga o não perturbar", D(false, false, false, true, true));
        Check("microfone livre não liga", !D(false, false, false, true, false));
        Check("opção desligada ignora o microfone", !D(false, false, false, false, true));
        Check("não perturbar manual continua valendo", D(true, false, false, false, false));
        Check("foco do Pomodoro continua valendo", D(false, true, true, false, false));
        Check("pausa do Pomodoro não segura", !D(false, true, false, true, false));
        Check("as regras se somam", D(false, true, false, true, true));

        var drawn = new List<TzOrbity.InboxItem> { new() { Source = "Slack" }, new() { Source = "Slack" } };
        var sum = TzOrbity.Hub.Summary(drawn);
        Check("o resumo não culpa o foco", !sum.Title.Contains("foco") && sum.Title.Contains('2'), sum.Title);
    }

    static void BootGuardTests()
    {
        Console.WriteLine("proteção de abertura");
        var dir = Path.Combine(Path.GetTempPath(), "tzorbity-boot-" + Guid.NewGuid().ToString("N"));
        try
        {
            Check("sem marca, nenhuma morte contada", TzOrbity.BootGuard.Fails(dir) == 0);
            Check("primeira abertura conta 1", TzOrbity.BootGuard.RegisterAttempt(dir, "3.4.0") == 1);
            Check("segunda abertura conta 2", TzOrbity.BootGuard.RegisterAttempt(dir, "3.4.0") == 2);
            Check("no limite, o modo seguro entra", TzOrbity.BootGuard.Fails(dir) >= TzOrbity.BootGuard.Limit);
            TzOrbity.BootGuard.Healthy(dir);
            Check("abertura saudável limpa a marca", TzOrbity.BootGuard.Fails(dir) == 0);
            File.WriteAllText(TzOrbity.BootGuard.StatePath(dir), "lixo");
            Check("marca ilegível não bloqueia o app", TzOrbity.BootGuard.Fails(dir) == 0);

            Check("sessão nova não acusa fechamento inesperado", !TzOrbity.BootGuard.WasRunning(dir));
            Check("sem queda, não há aviso", TzOrbity.BootGuard.CrashNotice(false) == null);
            TzOrbity.BootGuard.MarkRunning(dir);
            Check("app rodando deixa a marca da sessão", TzOrbity.BootGuard.WasRunning(dir));
            Check("marca sobrando sem causa (fim à força) não gera aviso",
                TzOrbity.BootGuard.CrashNotice(true) == null);
            TzOrbity.BootGuard.CleanExit(dir);
            Check("fechamento normal limpa a marca da sessão", !TzOrbity.BootGuard.WasRunning(dir));
            TzOrbity.BootGuard.CleanExit(dir);
            Check("limpar sem marca não falha", !TzOrbity.BootGuard.WasRunning(dir));

            TzOrbity.BootGuard.MarkRunning(dir);
            Check("sem causa anotada, a causa é nula", TzOrbity.BootGuard.LastReason(dir) == null);
            string sig = TzOrbity.BootGuard.Signature(new InvalidOperationException("falhou em C:\\Users\\Fulano\\x.txt\nsegunda linha"));
            Check("assinatura traz o tipo e esconde caminho", sig.StartsWith("InvalidOperationException: ") && sig.Contains("<caminho>") && !sig.Contains('\n'), sig);
            Check("assinatura longa é cortada", TzOrbity.BootGuard.Signature(new Exception(new string('x', 300))).Length <= 120);
            Check("assinatura de algo que não é exceção é vazia", TzOrbity.BootGuard.Signature("texto") == "");
            TzOrbity.BootGuard.NoteFail(dir, sig);
            Check("causa fica guardada e a sessão continua marcada", TzOrbity.BootGuard.WasRunning(dir) && TzOrbity.BootGuard.LastReason(dir) == sig);
            var withCause = TzOrbity.BootGuard.CrashNotice(true, sig);
            Check("aviso mostra a causa provável e aponta o relatório",
                withCause is { } wc && wc.Title.Length > 0 && wc.Text.Contains(sig) && wc.Text.Contains("Diagnóstico"), withCause?.Text);
            Check("sessão limpa não tem aviso nem com causa", TzOrbity.BootGuard.CrashNotice(false, sig) == null);
            TzOrbity.BootGuard.CleanExit(dir);
            Check("limpar apaga também a causa", TzOrbity.BootGuard.LastReason(dir) == null);

            // Gravação atômica: temporário órfão ou parcial não substitui nem corrompe o estado.
            TzOrbity.BootGuard.Healthy(dir);
            File.WriteAllText(TzOrbity.BootGuard.StatePath(dir) + ".tmp", "lixo parcial de uma queda");
            Check("tentativa ignora temporário órfão e grava a marca", TzOrbity.BootGuard.RegisterAttempt(dir, "3.4.0") == 1);
            string state = File.ReadAllText(TzOrbity.BootGuard.StatePath(dir)).Replace("\r\n", "\n");
            Check("marca grava contagem e versão em duas linhas", state == "1\n3.4.0", state);
            Check("gravação atômica remove o temporário", !File.Exists(TzOrbity.BootGuard.StatePath(dir) + ".tmp"));

            // Escritas concorrentes não podem deixar estado parcial nem temporário para trás.
            TzOrbity.BootGuard.Healthy(dir);
            var writers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                for (int i = 0; i < 5; i++) TzOrbity.BootGuard.RegisterAttempt(dir, "3.4.0");
            })).ToArray();
            Task.WaitAll(writers);
            var lines = File.ReadAllLines(TzOrbity.BootGuard.StatePath(dir));
            Check("escritas concorrentes mantêm o estado íntegro e não perdem incrementos",
                lines.Length == 2 && int.TryParse(lines[0], out var count) && count == 40 && lines[1] == "3.4.0",
                string.Join("|", lines));
            Check("escritas concorrentes não deixam temporário", !File.Exists(TzOrbity.BootGuard.StatePath(dir) + ".tmp"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void ErrorAlertTests()
    {
        Console.WriteLine("erro recorrente e relatório");
        TzOrbity.Diagnostics.Clear();
        int fired = 0; string? last = null; int lastCount = 0;
        Action<string, int> h = (s, n) => { fired++; last = s; lastCount = n; };
        TzOrbity.Diagnostics.Recurring += h;
        try
        {
            for (int i = 0; i < TzOrbity.Diagnostics.RecurringThreshold - 1; i++)
                TzOrbity.Diagnostics.Record(new IOException("disco cheio"));
            Check("erro isolado não interrompe o usuário", fired == 0);
            TzOrbity.Diagnostics.Record(new IOException("disco cheio"));
            Check("erro repetido avisa uma vez",
                fired == 1 && last!.Contains("IOException") && lastCount == TzOrbity.Diagnostics.RecurringThreshold);
            TzOrbity.Diagnostics.Record(new IOException("disco cheio"));
            Check("o mesmo problema não avisa de novo", fired == 1);
        }
        finally { TzOrbity.Diagnostics.Recurring -= h; }

        var url = TzOrbity.Diagnostics.OpenIssueUrl(new string('x', 9000));
        Check("link da issue cabe numa URL", url.Length < 12000);
        Check("link da issue aponta para o formulário", url.StartsWith(TzOrbity.Diagnostics.IssueUrl + "?title="));
        var caminho = TzOrbity.Diagnostics.Sanitize(@"falhou em C:\Users\Fulano\AppData\log.txt agora");
        Check("caminho do computador sai do relatório", caminho.Contains("<caminho>") && !caminho.Contains("Fulano"));
        string aviso = Uri.UnescapeDataString(TzOrbity.Diagnostics.AiReportUrl());
        Check("aviso sobre a IA abre o formulário e lembra que é público",
            aviso.StartsWith(TzOrbity.Diagnostics.IssueUrl + "?title=") && aviso.Contains("pública"), aviso);
        if (Application.Current == null) _ = new Application();
        var resposta = OrbPage.Reportable(new System.Windows.Controls.Border());
        Check("resposta da IA leva o botão de avisar", resposta.Children.OfType<System.Windows.Controls.Button>()
            .Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Avisar sobre esta resposta da IA"));
        TzOrbity.Diagnostics.Clear();
    }

    static void IslandHealthTests()
    {
        Console.WriteLine("a ilha não aparece");
        var tela = new[] { new Int32Rect(0, 0, 1920, 1080) };
        Check("ilha visível não acusa problema",
            TzOrbity.IslandHealth.Check(860, 20, 200, 36, true, false, tela).Visible);
        var zero = TzOrbity.IslandHealth.Check(860, 20, 0, 0, true, false, tela);
        Check("tamanho zero é diagnosticado e consertável",
            zero.Cause == TzOrbity.IslandHealth.Cause.ZeroSize && zero.Fixable);
        var fora = TzOrbity.IslandHealth.Check(4000, 3000, 200, 36, true, false, tela);
        Check("fora da tela é diagnosticado", fora.Cause == TzOrbity.IslandHealth.Cause.OffScreen && fora.Fixable);
        var meio = TzOrbity.IslandHealth.Check(1810, 20, 200, 36, true, false, tela);
        Check("meio para fora ainda conta como visível", meio.Visible);
        var cheia = TzOrbity.IslandHealth.Check(860, 20, 200, 36, false, true, tela);
        Check("tela cheia explica a ausência sem conserto automático",
            cheia.Cause == TzOrbity.IslandHealth.Cause.Hidden && !cheia.Fixable);
        Check("janela oculta também é diagnosticada",
            TzOrbity.IslandHealth.Check(860, 20, 200, 36, false, false, tela).Cause == TzOrbity.IslandHealth.Cause.Hidden);
        Check("sem lista de monitores não vira alarme falso",
            TzOrbity.IslandHealth.Check(860, 20, 200, 36, true, false, Array.Empty<Int32Rect>()).Visible);
    }

    static void OrderingTests()
    {
        Console.WriteLine("ordem das listas arrastáveis");
        var def = new[] { "a", "b", "c", "d" };

        Check("sem ordem salva, vale a padrão", TzOrbity.Ordering.Resolve(null, def).SequenceEqual(def));
        Check("id desconhecido e repetido saem sem derrubar o resto",
            TzOrbity.Ordering.Resolve(new[] { "c", "x", "c" }, def).SequenceEqual(new[] { "c", "a", "b", "d" }));
        Check("ordem salva vazia cai na padrão", TzOrbity.Ordering.Resolve(Array.Empty<string>(), def).SequenceEqual(def));

        Check("troca com o vizinho", TzOrbity.Ordering.Swap(def, "b", +1)!.SequenceEqual(new[] { "a", "c", "b", "d" }));
        Check("o primeiro não sobe", TzOrbity.Ordering.Swap(def, "a", -1) == null);
        Check("o último não desce", TzOrbity.Ordering.Swap(def, "d", +1) == null);
        Check("id fora da lista não move", TzOrbity.Ordering.Swap(def, "z", +1) == null);

        Check("mover para o mesmo lugar não grava", TzOrbity.Ordering.MoveTo(def, "b", 1) == null);
        Check("soltar depois do último leva ao fim",
            TzOrbity.Ordering.MoveTo(def, "a", 4)!.SequenceEqual(new[] { "b", "c", "d", "a" }));
        Check("para o começo", TzOrbity.Ordering.MoveTo(def, "d", 0)!.SequenceEqual(new[] { "d", "a", "b", "c" }));
        Check("índice além do fim é limitado ao último lugar",
            TzOrbity.Ordering.MoveTo(def, "b", 99)!.SequenceEqual(new[] { "a", "c", "d", "b" }));
        Check("índice negativo vai para o começo",
            TzOrbity.Ordering.MoveTo(def, "c", -3)!.SequenceEqual(new[] { "c", "a", "b", "d" }));
        Check("ir e voltar restaura a ordem",
            TzOrbity.Ordering.MoveTo(TzOrbity.Ordering.MoveTo(def, "a", 3)!, "a", 0)!.SequenceEqual(def));
    }

    /// <summary>
    /// A ordem do Início é escrita duas vezes (lista de Módulos e seção "home" da grade). Os casos abaixo são os
    /// que faziam as duas discordarem na mesma instalação: grade ausente e vão nativo preenchido sem olhar onde o
    /// cartão mora — o cartão deixado em outra seção era copiado de volta para a grade.
    /// </summary>
    static void HomeRefreshTests()
    {
        long before = Diagnostics.Errors;
        int updates = 0;
        HomePage.RefreshComponent("FalhaSimulada", () => throw new ArgumentException("falha de teste"));
        HomePage.RefreshComponent("Seguinte", () => updates++);
        Check("falha no Início não impede a próxima atualização", updates == 1);
        Check("registra uma única falha identificando o componente", Diagnostics.Errors == before + 1
            && Diagnostics.Recent(1).FirstOrDefault()?.Signature.Contains("FalhaSimulada") == true);
        string report = Diagnostics.Report();
        Check("relatório identifica a origem no app sem incluir frames dos testes",
            report.Contains("HomePage.RefreshComponent") && !report.Contains(nameof(HomeRefreshTests)));
    }

    static void HomeSectionTests()
    {
        HomeRefreshTests();
        Console.WriteLine("ordem do Início: lista e grade");
        var nat = new[] { "home.clock", "home.sound", "home.battery" };
        static string Show(List<string> l) => string.Join(",", l);

        // Arquivo sem grade nenhuma: a grade nasce igual à lista (antes a lista dizia 7 cartões e a grade ficava ausente).
        var order = new Dictionary<string, List<string>>();
        TzOrbity.CardCatalog.ReconcileHome(order, nat);
        Check("sem CardOrder, a grade nasce na ordem da lista",
            Show(order["home"]) == "home.clock,home.sound,home.battery", Show(order["home"]));

        // Visitante mantém a posição; os nativos se ordenam nos vãos em volta dele.
        order = new() { ["home"] = new() { "home.sound", "system.controls", "home.clock", "home.battery" } };
        TzOrbity.CardCatalog.ReconcileHome(order, nat);
        Check("visitante fica na posição, nativos na ordem da lista",
            Show(order["home"]) == "home.clock,system.controls,home.sound,home.battery", Show(order["home"]));

        // O bug: o cartão deixado em outra seção era copiado de volta para a grade.
        order = new() { ["home"] = new() { "home.clock", "home.sound" }, ["system"] = new() { "home.battery" } };
        TzOrbity.CardCatalog.ReconcileHome(order, nat);
        Check("cartão que mora em outra seção não é puxado de volta",
            Show(order["home"]) == "home.clock,home.sound" && Show(order["system"]) == "home.battery",
            Show(order["home"]) + " | " + Show(order["system"]));

        var again = order.ToDictionary(kv => kv.Key, v => v.Value.ToList());
        TzOrbity.CardCatalog.ReconcileHome(again, nat);
        Check("reconciliar é idempotente", again.All(kv => kv.Value.SequenceEqual(order[kv.Key])));
    }

    /// <summary>
    /// O corte entre blip de rede e defeito real (`WeatherService.Transient`): só é blip quando o servidor não
    /// respondeu. Um 400/429 teve resposta e precisa continuar chegando ao diagnóstico, senão uma coordenada
    /// inválida no `settings.json` sumia para sempre — o cartão em "—", sem nenhum rastro.
    /// </summary>
    static void WeatherTests()
    {
        Console.WriteLine("clima: blip de rede x defeito");
        Check("sem resposta (DNS, conexão) é blip",
            TzOrbity.WeatherService.Transient(new HttpRequestException("Este host não é conhecido")));
        Check("tempo estourado é blip",
            TzOrbity.WeatherService.Transient(new TaskCanceledException("estourou o tempo")));
        Check("400 tem resposta: não é blip",
            !TzOrbity.WeatherService.Transient(new HttpRequestException("requisição inválida", null, System.Net.HttpStatusCode.BadRequest)));
        Check("429 tem resposta: não é blip",
            !TzOrbity.WeatherService.Transient(new HttpRequestException("limite de uso", null, System.Net.HttpStatusCode.TooManyRequests)));
        Check("defeito de leitura não é blip",
            !TzOrbity.WeatherService.Transient(new JsonException("campo faltando")));
    }

    static void PlacementTests()
    {
        Console.WriteLine("posição da ilha");
        var main = new System.Windows.Int32Rect(0, 0, 1920, 1080);
        var inside = TzOrbity.Placement.Clamp(main, 100, 20, 150, 36);
        Check("posição válida não se move", inside.X == 100 && inside.Y == 20);
        var right = TzOrbity.Placement.Clamp(main, 1900, 20, 150, 36);
        Check("borda direita encosta na área", right.X == 1920 - 150);
        var bottom = TzOrbity.Placement.Clamp(main, 100, 1070, 150, 36);
        Check("borda de baixo encosta na área", bottom.Y == 1080 - 36);
        var off = TzOrbity.Placement.Clamp(main, -400, -90, 150, 36);
        Check("fora de cima/esquerda volta para o canto", off.X == 0 && off.Y == 0);
        var huge = TzOrbity.Placement.Clamp(new System.Windows.Int32Rect(0, 0, 100, 50), 40, 40, 200, 120);
        Check("ilha maior que a tela encosta no canto", huge.X == 0 && huge.Y == 0);
        var left = new System.Windows.Int32Rect(-1920, 0, 1920, 1080);
        var second = TzOrbity.Placement.Clamp(left, -1900, 10, 150, 36);
        Check("monitor à esquerda aceita coordenada negativa", second.X == -1900);

        var screens = new[] { main, left };
        Check("ponto no monitor secundário conta como visível", TzOrbity.Placement.OnAnyScreen(screens, -100, 40));
        Check("monitor desconectado não conta", !TzOrbity.Placement.OnAnyScreen(screens, 5000, 40));
        Check("borda direita já está fora", !TzOrbity.Placement.OnAnyScreen(screens, 1920, 40));
        Check("sem monitores, nada está visível", !TzOrbity.Placement.OnAnyScreen(Array.Empty<System.Windows.Int32Rect>(), 10, 10));

        Check("notch a 3 px do topo cola no topo", TzOrbity.Placement.NotchTopSnap(0, 3, 12) == -3);
        Check("notch já encostado não anda", TzOrbity.Placement.NotchTopSnap(0, 0, 12) == 0);
        Check("notch longe do topo fica onde está", TzOrbity.Placement.NotchTopSnap(0, 40, 12) == 0);
        Check("notch acima do topo não desce", TzOrbity.Placement.NotchTopSnap(0, -5, 12) == 0);
        Check("segundo monitor usa o topo dele", TzOrbity.Placement.NotchTopSnap(-1080, -1078, 12) == -2);
        Check("sem folga, nada cola", TzOrbity.Placement.NotchTopSnap(0, 1, 0) == 0);
    }

    static void PrepareGlassTests()
    {
        const int w = 450, h = 250, stride = w * 4, size = stride * h;
        var pixels = new byte[size + 128];
        new Random(42).NextBytes(pixels);
        var (image, stamp) = IslandWindow.PrepareGlass(pixels, w, h, null);
        Check("primeira captura congelada", image is { IsFrozen: true });
        if (image is null) return;

        BitmapSource CreateDirect()
        {
            var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
            bitmap.Freeze();
            return bitmap;
        }

        var direct = CreateDirect();
        foreach (double sat in new[] { 1.0, 1.35 })
        foreach (var (radius, rows) in new[] { (12, h), (60, 40) })
        {
            var expected = GlassBlur.BoxBlur(direct, radius, rows, sat);
            var actual = GlassBlur.BoxBlur(image, radius, rows, sat);
            var a = new byte[stride * expected.PixelHeight];
            var b = new byte[a.Length];
            expected.CopyPixels(a, stride, 0);
            actual.CopyPixels(b, stride, 0);
            Check($"pixels iguais ao Bgr32 direto, raio {radius}, sat {sat:F2}", a.SequenceEqual(b));
        }

        var same = IslandWindow.PrepareGlass(pixels, w, h, stamp);
        Check("captura igual pula bitmap", same.image is null && stamp.SequenceEqual(same.stamp));
        pixels[size] ^= 1;
        var tail = IslandWindow.PrepareGlass(pixels, w, h, stamp);
        Check("ignora sobra do pool", tail.image is null && stamp.SequenceEqual(tail.stamp));
        pixels[size - 2] ^= 1;
        var changed = IslandWindow.PrepareGlass(pixels, w, h, stamp);
        Check("um byte muda stamp", changed.image is not null && !stamp.SequenceEqual(changed.stamp));
        pixels[size - 2] ^= 1;
        var resized = IslandWindow.PrepareGlass(pixels, h, w, stamp);
        Check("outras dimensões com mesmo total mudam stamp",
            resized.image is not null && !stamp.SequenceEqual(resized.stamp));

        static double AverageMs(Action action)
        {
            action();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 30; i++) action();
            return timer.Elapsed.TotalMilliseconds / 30;
        }

        static void BlurDarkGlass(BitmapSource src)
        {
            GlassBlur.BoxBlur(src, 12, h, 1.0);
            GlassBlur.BoxBlur(src, 60, 40, 1.0);
        }

        double hit = AverageMs(() => IslandWindow.PrepareGlass(pixels, w, h, stamp));
        double full = AverageMs(() => BlurDarkGlass(IslandWindow.PrepareGlass(pixels, w, h, null).image!));
        double baseline = AverageMs(() => BlurDarkGlass(CreateDirect()));
        Console.WriteLine($"  info DarkGlass 450x250, sat 1.0, média de 30 iterações | cache hit {hit:F3} ms | " +
            $"PrepareGlass sem previous + dois BoxBlur {full:F3} ms | Bgr32 direto congelado + dois BoxBlur {baseline:F3} ms");
    }

    static void GlassStateTests()
    {
        byte[] a = { 1 }, b = { 2 }, newA = { 1 };
        Check("chave mudou com imagem", IslandWindow.NeedsGlassRetry(false, true, a, a));
        Check("chave mudou sem imagem", IslandWindow.NeedsGlassRetry(false, false, a, a));
        Check("mesma chave e mesma stamp sem imagem", !IslandWindow.NeedsGlassRetry(true, false, a, a));
        Check("mesma chave e mesma stamp com imagem", !IslandWindow.NeedsGlassRetry(true, true, a, a));
        Check("A/B sem imagem exige retry", IslandWindow.NeedsGlassRetry(true, false, a, b));
        Check("A/B/A sem imagem exige retry por referência", IslandWindow.NeedsGlassRetry(true, false, a, newA));
        Check("A/B/A com imagem dispensa retry", !IslandWindow.NeedsGlassRetry(true, true, a, newA));
        Check("stamp removida sem imagem", IslandWindow.NeedsGlassRetry(true, false, a, null));
        Check("stamp removida com imagem", !IslandWindow.NeedsGlassRetry(true, true, a, null));

        for (int mask = 0; mask < 8; mask++)
        {
            bool expandedAndVisible = (mask & 1) != 0, quiet = (mask & 2) != 0, paused = (mask & 4) != 0;
            Check($"AllowLiveGlass expandedAndVisible={expandedAndVisible}, quiet={quiet}, paused={paused}",
                IslandWindow.AllowLiveGlass(expandedAndVisible, quiet, paused) == (mask == 1));
        }

        var solid = IslandWindow.ToneFor(IslandLook.SolidBlack, 0.85, 0.8);
        Check("tema opaco não depende do fundo", solid == new IslandWindow.GlassTone(1, 1, 1, 0));
        IslandWindow.GlassTone dark0 = IslandWindow.ToneFor(IslandLook.DarkGlass, 0.85, 0), dark1 = IslandWindow.ToneFor(IslandLook.DarkGlass, 0.85, 1);
        IslandWindow.GlassTone liquid0 = IslandWindow.ToneFor(IslandLook.LiquidGlass, 0.85, 0), liquid1 = IslandWindow.ToneFor(IslandLook.LiquidGlass, 0.85, 1);
        Check("fundo mais claro reforça o tint e a borda e apaga o reflexo",
            dark1.Tint > dark0.Tint && dark1.Sheen < dark0.Sheen && liquid1.Tint > liquid0.Tint && liquid1.Rim > liquid0.Rim && liquid1.Sheen < liquid0.Sheen);
        Check("a foto do vidro não deixa fresta para a tela nítida",
            new[] { dark0, dark1, liquid0, liquid1 }.All(t => t.Backdrop == 1));
        foreach (var look in new[] { IslandLook.LiquidGlass, IslandLook.DarkGlass })
        {
            double Cover(double o, double l) => IslandWindow.ToneFor(look, o, l).Tint;
            var steps = Enumerable.Range(1, 100).Select(i => i / 100.0).ToArray();
            Check($"{look}: subir a opacidade sempre cobre mais, em qualquer fundo",
                new[] { 0.0, 0.25, 0.5, 0.75, 1.0 }.All(l => steps.Zip(steps.Skip(1)).All(p => Cover(p.Second, l) > Cover(p.First, l))));
            Check($"{look}: a cobertura não salta quando o fundo clareia",
                new[] { 0.01, 0.5, 0.85, 1.0 }.All(o => steps.Zip(steps.Skip(1)).All(p => Cover(o, p.Second) - Cover(o, p.First) is >= 0 and < 0.05)));
            // Contraste do texto branco sobre a página branca: vidro pronto = foto × (1 − tint) + tint escuro.
            double Contrast(double o)
            {
                double v = 1 - Cover(o, 1) * (1 - 14 / 255.0), lin = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
                return 1.05 / (lin + 0.05);
            }
            Check($"{look}: texto branco legível sobre página branca no padrão e em 30%", Contrast(0.85) >= 7 && Contrast(0.30) >= 4.5,
                $"85%: {Contrast(0.85):0.0}:1 · 30%: {Contrast(0.30):0.0}:1");
        }
        Check("Dark cobre mais que o Liquid no mesmo valor", new[] { 0.01, 0.5, 1 }.All(o => new[] { 0, 0.5, 1.0 }.All(l =>
            IslandWindow.ToneFor(IslandLook.DarkGlass, o, l).Tint > IslandWindow.ToneFor(IslandLook.LiquidGlass, o, l).Tint)));
        Check("pesos do vidro ficam entre 0 e 1",
            new[] { dark0, dark1, liquid0, liquid1 }.All(t =>
                t.Tint is > 0 and <= 1 && t.Backdrop is > 0 and <= 1 && t.Sheen is > 0 and <= 1 && t.Rim is > 0 and <= 1));
        Check("histerese ignora variação menor que 0,02",
            IslandWindow.BlendLuminance(0.50, 0.51) == 0.50 && IslandWindow.BlendLuminance(0.50, 0.53) == 0.53);
        Check("luminância limitada a 0..1", IslandWindow.BlendLuminance(0.5, 1.7) == 1 && IslandWindow.BlendLuminance(0.5, -0.3) == 0);
    }

    static void GlassBlurTests()
    {
        GlassStateTests();
        PrepareGlassTests();
        Console.WriteLine("desfoque do vidro");
        const int w = 64, h = 32, stride = w * 4;
        var px = new byte[stride * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte v = x < w / 2 ? (byte)0 : (byte)255;
                int i = y * stride + x * 4;
                px[i] = px[i + 1] = px[i + 2] = v; px[i + 3] = 255;
            }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, stride);
        src.Freeze();

        var outBmp = TzOrbity.GlassBlur.BoxBlur(src, 12, h);
        Check("tamanho preservado", outBmp.PixelWidth == w && outBmp.PixelHeight == h, $"{outBmp.PixelWidth}x{outBmp.PixelHeight}");
        var o = new byte[stride * h];
        outBmp.CopyPixels(o, stride, 0);
        int mid = o[(h / 2) * stride + (w / 2) * 4];
        Check("borda vira cinza médio", mid >= 90 && mid <= 165, $"valor {mid}");
        int far0 = o[(h / 2) * stride];
        int farN = o[(h / 2) * stride + (w - 1) * 4];
        Check("preto longe da borda intacto", Math.Abs(far0 - 0) <= 3, $"valor {far0}");
        Check("branco longe da borda intacto", Math.Abs(farN - 255) <= 3, $"valor {farN}");
        bool mono = true;
        for (int x = 1; x < w; x++) if (o[(h / 2) * stride + x * 4] < o[(h / 2) * stride + (x - 1) * 4]) mono = false;
        Check("transição monotônica", mono);

        // Realce de cor do Liquid Glass: a saturação afasta os canais do cinza e preserva o brilho.
        var col = new byte[stride * h];
        for (int i = 0; i < col.Length; i += 4) { col[i] = 60; col[i + 1] = 120; col[i + 2] = 200; col[i + 3] = 255; }
        var colSrc = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, col, stride);
        colSrc.Freeze();
        var satBmp = TzOrbity.GlassBlur.BoxBlur(colSrc, 0, h, 1.35);
        var sp = new byte[stride * h];
        satBmp.CopyPixels(sp, stride, 0);
        int satBlue = sp[(h / 2) * stride], satRed = sp[(h / 2) * stride + 2];
        Check("saturação afasta azul e vermelho", satRed >= 215 && satBlue <= 40, $"azul {satBlue}, vermelho {satRed}");

        // Luminância média para o tom adaptativo (Fase 9.2): metade preta/metade branca dá ~0,5; preto dá 0.
        TzOrbity.GlassBlur.BoxBlur(src, 0, h, 1.0, out double lumHalf);
        Check("luminância média de metade preta e metade branca", Math.Abs(lumHalf - 0.5) < 0.01, $"{lumHalf:0.000}");
        var black = new byte[stride * h];
        var blackSrc = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, black, stride);
        blackSrc.Freeze();
        TzOrbity.GlassBlur.BoxBlur(blackSrc, 0, h, 1.0, out double lumBlack);
        Check("luminância de imagem preta é zero", lumBlack == 0, $"{lumBlack:0.000}");

        // Custo real do fundo (900x560, o tamanho de uma captura em meia resolução): só informativo.
        const int bw = 900, bh = 560, bstride = bw * 4;
        var big = new byte[bstride * bh];
        for (int i = 0; i < big.Length; i++) big[i] = (byte)(i % 251);
        var bigSrc = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgr32, null, big, bstride);
        bigSrc.Freeze();
        TzOrbity.GlassBlur.BoxBlur(bigSrc, 60, bh);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        TzOrbity.GlassBlur.BoxBlur(bigSrc, 60, bh);
        sw.Stop();
        Console.WriteLine($"  info desfoque 900x560: {sw.Elapsed.TotalMilliseconds:0.0} ms");
    }

    /// <summary>
    /// As duas correções desta rodada medidas sem tela: a caixa da capa (16:9, retrato, ultrawide) e a moldura do
    /// espelho (4:3, 16:9), nas quatro densidades. Eram os casos que só existiam "no estado vazio" ou num DPI.
    /// </summary>
    static void MediaFitTests()
    {
        Console.WriteLine("capa e espelho: proporção em 4 densidades");
        var dpis = new[] { 100, 125, 150, 200 };

        // Capa: 16:9 encolhe a altura para 99 (preenche sem corte); quadrada fica 176; retrato/ultrawide batem no teto.
        Check("capa 16:9 usa a altura de 99", Math.Abs(TzOrbity.MediaFit.CoverHeight(176, 1600, 900, 99, 176) - 99) < 0.6);
        Check("capa quadrada usa 176", TzOrbity.MediaFit.CoverHeight(176, 500, 500, 99, 176) == 176);
        Check("capa retrato não cresce além de 176", TzOrbity.MediaFit.CoverHeight(176, 600, 1000, 99, 176) == 176);
        Check("capa ultrawide não desce abaixo de 99", TzOrbity.MediaFit.CoverHeight(176, 2100, 900, 99, 176) == 99);
        Check("capa sem bitmap vale o quadrado", TzOrbity.MediaFit.CoverHeight(176, 0, 0, 99, 176) == 176);
        // Início: a coluna de 168 mantém 16:9 e nunca passa do quadrado (o card do player não dita a altura da linha).
        Check("capa 16:9 do Início usa 94–95", TzOrbity.MediaFit.CoverHeight(168, 1600, 900, 168 * 9 / 16.0, 168) is >= 94 and <= 95);
        Check("respiro hora→data e grau→clima = 9 px a 125%", Math.Abs(TzOrbity.HomePage.InkGap * 1.25 - 9) < 1e-9);

        // A caixa não depende da densidade (ela é em DIP); o que a densidade muda é o PNG, não a proporção.
        foreach (var dpi in dpis)
        {
            double px = 176 * dpi / 100.0;
            Check($"capa 16:9 a {dpi}% mantém 16:9 em px", Math.Abs((px / (99 * dpi / 100.0)) - 16.0 / 9) < 0.01, $"coluna {px:0.#} px");
        }

        // Espelho: a moldura tem exatamente a proporção do quadro, encostada no lado que limita.
        Check("quadro 4:3 em área larga", TzOrbity.MediaFit.FrameIn(500, 300, 4.0 / 3) == (400, 300));
        Check("quadro 16:9 em área alta", TzOrbity.MediaFit.FrameIn(500, 400, 16.0 / 9) == (500, 281.25));
        Check("quadro quadrado", TzOrbity.MediaFit.FrameIn(300, 500, 1) == (300, 300));
        Check("área degenerada não lança", TzOrbity.MediaFit.FrameIn(0, 0, 4.0 / 3) == (0, 0));
        Check("proporção inválida mantém a área", TzOrbity.MediaFit.FrameIn(200, 100, 0) == (200, 100));

        foreach (var (name, w, h, ar) in new[] { ("4:3", 1024, 768, 4.0 / 3), ("16:9", 1600, 900, 16.0 / 9), ("retrato", 720, 1280, 720.0 / 1280) })
            foreach (var dpi in dpis)
            {
                double sw = 600 * dpi / 100.0, sh = 340 * dpi / 100.0;
                var (fw, fh) = TzOrbity.MediaFit.FrameIn(sw, sh, ar);
                Check($"moldura {name} a {dpi}% sem corte", Math.Abs(fw / fh - ar) < 1e-9 && fw <= sw + 1e-9 && fh <= sh + 1e-9, $"{fw:0.##}x{fh:0.##}");
            }
        Check("aspecto de quadro degenerado cai em 16:9", Math.Abs(TzOrbity.MediaFit.Aspect(0, 0) - 16.0 / 9) < 1e-9);
    }

    static void YouTubeTests()
    {
        Console.WriteLine("miniatura do YouTube no Chrome");
        const string id = "dQw4w9WgXcQ";
        Check("watch v=...", TzOrbity.YouTubeArt.ParseVideoId($"https://www.youtube.com/watch?v={id}&t=10s") == id);
        Check("youtu.be", TzOrbity.YouTubeArt.ParseVideoId($"https://youtu.be/{id}?t=42") == id);
        Check("shorts", TzOrbity.YouTubeArt.ParseVideoId($"https://www.youtube.com/shorts/{id}") == id);
        Check("live", TzOrbity.YouTubeArt.ParseVideoId($"https://www.youtube.com/live/{id}") == id);
        Check("móvel m.youtube.com", TzOrbity.YouTubeArt.ParseVideoId($"https://m.youtube.com/watch?v={id}") == id);
        Check("YouTube Music fica no SMTC", TzOrbity.YouTubeArt.ParseVideoId($"https://music.youtube.com/watch?v={id}") == null);
        Check("outro site não conta", TzOrbity.YouTubeArt.ParseVideoId($"https://example.com/watch?v={id}") == null);
        Check("id curto é rejeitado", TzOrbity.YouTubeArt.ParseVideoId("https://www.youtube.com/watch?v=abc") == null);
        Check("endereço do Chrome não conta", TzOrbity.YouTubeArt.ParseVideoId("chrome://newtab") == null);
        Check("só navegador usa o fallback",
            TzOrbity.YouTubeArt.IsBrowser("Chrome")
            && TzOrbity.YouTubeArt.IsBrowser("OperaSoftware.OperaGXWebBrowser.1797032842")
            && TzOrbity.YouTubeArt.IsBrowser("MSEdge")
            && TzOrbity.YouTubeArt.IsBrowser("Mozilla.Firefox")
            && !TzOrbity.YouTubeArt.IsBrowser("Spotify.exe")
            && !TzOrbity.YouTubeArt.IsBrowser("Microsoft.Windows.MediaPlayer32"));
        const string html = "{\"videoRenderer\":{\"videoId\":\"Whh7DgCbfKk\",\"title\":{\"runs\":[{\"text\":\"AFONSO PADILHA - COMPILADO MELHORES 2025 - PARTE 2 (stand up comedy)\"}]}},\"videoRenderer\":{\"videoId\":\"dQw4w9WgXcQ\",\"title\":{\"runs\":[{\"text\":\"Outro v\\u00eddeo\"}]}}}";
        Check("busca casa o título exato",
            TzOrbity.YouTubeArt.ParseSearchVideoId(html, "AFONSO PADILHA - COMPILADO MELHORES 2025 - PARTE 2 (stand up comedy)") == "Whh7DgCbfKk");
        Check("busca ignora título diferente",
            TzOrbity.YouTubeArt.ParseSearchVideoId(html, "Outro assunto qualquer") == null);
        Check("normaliza acento e sufixo do YouTube",
            TzOrbity.YouTubeArt.NormalizeTitle("Vídeo - YouTube") == "video");
        Check("plataforma Netflix pela URL", TzOrbity.YouTubeArt.PlatformFromUrl("https://www.netflix.com/watch/80100172") == TzOrbity.VideoPlatform.Netflix);
        Check("plataforma Prime Video pela URL", TzOrbity.YouTubeArt.PlatformFromUrl("https://www.primevideo.com/detail/0ABC") == TzOrbity.VideoPlatform.PrimeVideo);
        Check("plataforma Prime Video na Amazon", TzOrbity.YouTubeArt.PlatformFromUrl("https://www.amazon.com.br/gp/video/detail/0ABC") == TzOrbity.VideoPlatform.PrimeVideo);
        Check("plataforma Crunchyroll pela URL", TzOrbity.YouTubeArt.PlatformFromUrl("https://www.crunchyroll.com/pt-br/watch/G6VQ2X1") == TzOrbity.VideoPlatform.Crunchyroll);
        Check("plataforma Disney+ e Max pela URL", TzOrbity.YouTubeArt.PlatformFromUrl("https://www.disneyplus.com/pt-br/video/abc") == TzOrbity.VideoPlatform.DisneyPlus
            && TzOrbity.YouTubeArt.PlatformFromUrl("https://play.max.com/show/abc") == TzOrbity.VideoPlatform.Max);
        Check("YouTube Music não é plataforma de vídeo", TzOrbity.YouTubeArt.PlatformFromUrl("https://music.youtube.com/watch?v=dQw4w9WgXcQ") == TzOrbity.VideoPlatform.None);
        Check("URL desconhecida ou inválida não vira plataforma", TzOrbity.YouTubeArt.PlatformFromUrl("https://example.com/video") == TzOrbity.VideoPlatform.None
            && TzOrbity.YouTubeArt.PlatformFromUrl("chrome://newtab") == TzOrbity.VideoPlatform.None);
        Check("aplicativo nativo de streaming reconhecido",
            TzOrbity.YouTubeArt.PlatformFromApp("Netflix.exe") == TzOrbity.VideoPlatform.Netflix
            && TzOrbity.YouTubeArt.PlatformFromApp("PrimeVideo") == TzOrbity.VideoPlatform.PrimeVideo
            && TzOrbity.YouTubeArt.PlatformFromApp("Spotify.exe") == TzOrbity.VideoPlatform.None);
        Check("cada plataforma tem ícone e nome de fallback",
            Enum.GetValues<TzOrbity.VideoPlatform>().All(p => p == TzOrbity.VideoPlatform.None
                || (TzOrbity.Ico.PlatformIcon(p).Length > 0 && TzOrbity.Ico.PlatformName(p).Length > 0))
            && TzOrbity.Ico.PlatformIcon(TzOrbity.VideoPlatform.Netflix) == "netflix"
            && TzOrbity.Ico.PlatformName(TzOrbity.VideoPlatform.PrimeVideo) == "Prime Video");
        const string meta = "<html><head><meta property=\"og:image\" content=\"/img/capa.jpg\"><meta name=\"twitter:image\" content=\"https://img.example/fallback.jpg\"></head></html>";
        Check("miniatura oficial da plataforma prefere og:image", TzOrbity.YouTubeArt.FindMetaImage(meta, "https://www.netflix.com/watch/1") == "https://www.netflix.com/img/capa.jpg");
        string sess = Path.GetTempFileName();
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append('x').Append('\0').Append("AFONSO PADILHA - COMPILADO MELHORES 2025 - YouTube").Append('\0')
              .Append("https://www.youtube.com/watch?v=Whh7DgCbfKk").Append('\0');
            File.WriteAllBytes(sess, System.Text.Encoding.Unicode.GetBytes(sb.ToString()));
            var okYt = TzOrbity.YouTubeArt.ScanSessionFile(sess, "AFONSO PADILHA - COMPILADO MELHORES 2025");
            Check("sessão do navegador dá o id do YouTube", okYt.Found && okYt.Id == "Whh7DgCbfKk");
            File.WriteAllBytes(sess, System.Text.Encoding.Unicode.GetBytes(
                "Assistir filme - YouTube\0https://www.netcine.tv/filme/123\0"));
            var other = TzOrbity.YouTubeArt.ScanSessionFile(sess, "Assistir filme");
            Check("sessão de outro site não vira YouTube", other.Found && other.Id == null);
            File.WriteAllBytes(sess, System.Text.Encoding.Unicode.GetBytes(
                "Filme de teste - Netflix\0https://www.netflix.com/watch/80100172\0"));
            var streamed = TzOrbity.YouTubeArt.ScanSessionFileUrl(sess, "Filme de teste - Netflix");
            Check("sessão de streaming devolve a URL da plataforma",
                streamed.Found && TzOrbity.YouTubeArt.PlatformFromUrl(streamed.Url) == TzOrbity.VideoPlatform.Netflix);
        }
        finally { File.Delete(sess); }
    }
}
