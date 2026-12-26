using System.Diagnostics;
using System.Windows.Interop;

namespace TzOrbity;

/// <summary>
/// Provas que só existem na tela de verdade: outra janela por trás do vidro e a troca de formato ao vivo.
/// --shot pasta --glass-live: prova, na tela de verdade, que o vidro não guarda uma janela que já foi minimizada.
/// Outro processo (este mesmo exe com --glass-prop) abre uma janela vermelha grande, a ilha abre e recolhe
/// sobre ela, a janela é minimizada e a ilha abre de novo: o vermelho não pode sobrar no vidro.
/// </summary>
public partial class App
{
    /// <summary>Janela de teste: vermelha, quase do tamanho da tela; obedece "min"/"max"/"quit" na entrada padrão.</summary>
    void RunGlassProp()
    {
        var prop = new Window
        {
            Title = "TzOrbity: janela de teste do vidro", Background = new SolidColorBrush(Color.FromRgb(230, 20, 20)),
            // Quase a tela toda, mas não ela inteira: cobrindo o monitor contaria como tela cheia e a ilha se esconderia.
            WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0,
            Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight - 120,
            WindowStyle = WindowStyle.None, ShowActivated = true, ShowInTaskbar = true
        };
        prop.Closed += (_, _) => Shutdown();
        prop.Show();
        Task.Run(() =>
        {
            while (Console.In.ReadLine() is { } line)
                Dispatcher.Invoke(() =>
                {
                    if (line == "min") prop.WindowState = WindowState.Minimized;
                    else if (line == "max") { prop.WindowState = WindowState.Normal; prop.Activate(); }
                    else if (line == "quit") prop.Close();
                });
            Dispatcher.Invoke(Shutdown);     // quem mandava morreu: não deixe a janela órfã na tela
        });
    }

    /// <summary>Quanto o recorte puxa para o vermelho da janela de teste (0..255).</summary>
    static double Redness(System.Drawing.Rectangle area)
    {
        using var bmp = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
        double sum = 0; int n = 0;
        for (int y = 0; y < bmp.Height; y += 4)
            for (int x = 0; x < bmp.Width; x += 4) { var c = bmp.GetPixel(x, y); sum += c.R - Math.Max(c.G, c.B); n++; }
        return sum / Math.Max(1, n);
    }

    async void RunGlassLive(string dir)
    {
        int code = 1;
        Process? prop = null;
        try
        {
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            if (s.Look == IslandLook.SolidBlack) s.Look = IslandLook.LiquidGlass;
            s.Opacity = 0.2; s.BlurAmount = 30;                    // vidro fino: o fundo pesa na medida
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1200);
            var hwnd = new WindowInteropHelper(win).Handle;
            double dpi = VisualTreeHelper.GetDpi(win).DpiScaleX;
            bool floating = s.Style == IslandStyle.Floating;
            // À direita do relógio e dos olhos: serve recolhida (pílula) e aberta (acima do cabeçalho).
            System.Drawing.Rectangle Area()
            {
                Native.GetWindowRect(hwnd, out var r);
                return new((r.Left + r.Right) / 2 + (int)(48 * dpi), r.Top + (int)((floating ? 14 : 4) * dpi), (int)(28 * dpi), (int)(8 * dpi));
            }
            double clean = Redness(Area());
            prop = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--shot \"" + dir + "\" --glass-prop")
                { UseShellExecute = false, RedirectStandardInput = true })!;
            await Task.Delay(2500);

            bool ok = true;
            foreach (int wait in new[] { 1200, 350, 60 })          // com calma, logo em seguida e quase junto
            {
                prop.StandardInput.WriteLine("max"); await Task.Delay(900);
                win.CycleToggle(); await Task.Delay(1500);
                double over = Redness(Area());
                Shot.CaptureArea(hwnd, dir, $"sobre-{wait}", 0);
                win.CycleToggle(); await Task.Delay(1300);
                double pill = Redness(Area());
                prop.StandardInput.WriteLine("min"); await Task.Delay(wait);
                double after = Redness(Area());
                win.CycleToggle();
                var clock = Stopwatch.StartNew();
                double gone = -1, worst = 0, last = 0;
                double limit = clean + (over - clean) * 0.25;
                for (int k = 0; clock.ElapsedMilliseconds < 1600; k++)
                {
                    last = await Task.Run(() => Redness(Area()));
                    if (k % 4 == 0) await Task.Run(() => Shot.CaptureArea(hwnd, dir, $"fantasma-{wait}-{clock.ElapsedMilliseconds:0000}", 0));
                    worst = Math.Max(worst, last);
                    if (last > limit) gone = -1; else if (gone < 0) gone = clock.ElapsedMilliseconds;
                    await Task.Delay(20);
                }
                bool sees = over - clean > 25;                     // sem isto o teste passaria sem ter visto o vermelho
                bool pass = sees && gone is >= 0 and <= 250 && (wait < 1000 || after <= limit);
                ok &= pass;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{(pass ? "ok    " : "FALHOU")} espera {wait} ms: limpo {clean:0} · aberta sobre a janela {over:0} · pílula {pill:0} · pílula após minimizar {after:0} · pico ao reabrir {worst:0} · vermelho sumiu em {gone:0} ms · fim {last:0}"));
                win.CycleToggle(); await Task.Delay(1200);
            }
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally
        {
            try { prop?.StandardInput.WriteLine("quit"); prop?.WaitForExit(2000); } catch { }
            ExitHarness(code);
        }
    }

    /// <summary>
    /// Troca de formato ao vivo: capturas da tela nos dois sentidos, custo sem captura e interrupções. Um fundo liso
    /// cobre a tela para as imagens não levarem nada do que o usuário tem aberto.
    /// </summary>
    async void RunHop(string dir, bool open)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            s.Style = IslandStyle.Classic; s.Anchor = IslandAnchor.TopCenter; s.PinIsland = open;
            var back = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false,
                Topmost = true, Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight / 2,
                Background = new LinearGradientBrush(Color.FromRgb(0x8F, 0xB4, 0xD9), Color.FromRgb(0xE9, 0xD9, 0xC4), 0)
            };
            back.Show();
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1500);
            if (open) { win.CycleToggle(); await Task.Delay(1200); }
            var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle).Bounds;
            double dpi = Native.ScaleFor(area) ?? 1;
            int cw = (int)((open ? 940 : 320) * dpi), ch = (int)((open ? 380 : 90) * dpi);
            var rect = new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, ch);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            void Swap(IslandStyle to) { s.Style = to; Settings.Apply(SettingsChange.Look | SettingsChange.Layout); }

            foreach (var to in new[] { IslandStyle.Floating, IslandStyle.Classic })
            {
                await Task.Run(() => Shot.CaptureRect(rect, dir, $"{to}-000-antes"));
                Swap(to);
                var clock = Stopwatch.StartNew();
                double top = 0, end = -1;
                bool neck = false;
                while (clock.ElapsedMilliseconds < 1300)
                {
                    long at = clock.ElapsedMilliseconds;
                    double gap = win.HopGap;
                    top = Math.Max(top, gap); neck |= win.NeckVisible;
                    if (!win.Hopping && end < 0) end = at;
                    if (at < 900) await Task.Run(() => Shot.CaptureRect(rect, dir, $"{to}-{at + 1:000}-{gap:00.0}"));
                    await Task.Delay(8);
                }
                double rest = to == IslandStyle.Floating ? Tz.Bond.Rest : 0;
                Say(neck, $"{to}: o pescoço apareceu");
                Say(to == IslandStyle.Classic || top >= Tz.Bond.HopReach, $"{to}: distância máxima {top:0.0} DIP");
                Say(!win.Hopping && !win.NeckVisible && Math.Abs(win.HopGap - rest) < .01, $"{to}: assentou em {win.HopGap:0.0} DIP, {end} ms, sem pescoço");
                await Task.Run(() => Shot.CaptureRect(rect, dir, $"{to}-999-depois"));
            }
            // Custo: sem captura no meio.
            MotionStats.Reset();
            for (int k = 0; k < 6; k++) { Swap(k % 2 == 0 ? IslandStyle.Floating : IslandStyle.Classic); await Task.Delay(900); }
            Console.WriteLine(MotionStats.Line());
            // Trocas em cima umas das outras: termina no último formato pedido, parada.
            foreach (int wait in new[] { 60, 140, 90, 230, 30 }) { Swap(s.Style == IslandStyle.Classic ? IslandStyle.Floating : IslandStyle.Classic); await Task.Delay(wait); }
            await Task.Delay(1400);
            Say(!win.Hopping && !win.NeckVisible && Math.Abs(win.HopGap - (s.Style == IslandStyle.Floating ? Tz.Bond.Rest : 0)) < .01, $"cinco trocas seguidas param em {s.Style}");
            // Esconder no meio.
            Swap(s.Style == IslandStyle.Classic ? IslandStyle.Floating : IslandStyle.Classic);
            await Task.Delay(80);
            win.Visibility = Visibility.Hidden;
            await Task.Delay(120);
            Say(!win.Hopping && !win.NeckVisible, "esconder no meio da troca termina na hora");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>Intervalos entre quadros enquanto está ligado ao relógio do app.</summary>
    sealed class FrameLog : IFrameSink
    {
        public readonly List<double> Gaps = new(512);
        public bool On = true;
        public bool Step(double dt) { Gaps.Add(dt * 1000); return On; }
    }

    static IEnumerable<FrameworkElement> Focusables(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is FrameworkElement { Focusable: true, IsVisible: true } f) yield return f;
            foreach (var inner in Focusables(child)) yield return inner;
        }
    }

    async void RunCamera()
    {
        int code = 1;
        try
        {
            var lines = await Task.Run(CameraService.ProbeAsync);
            foreach (string line in lines) Console.WriteLine(line);
            code = lines.Any(l => l.StartsWith("FALHOU", StringComparison.Ordinal)) ? 1 : 0;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --sections: com um quadro sintético no lugar da câmera, o Espelho cresce, encolhe e volta ao lugar sem piscar; e
    /// a rolagem das seções mantém o ritmo com as beiradas suaves.
    /// </summary>
    async void RunSections(string dir)
    {
        int code = 1;
        var mouse = System.Windows.Forms.Cursor.Position;
        try
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen!;
            System.Windows.Forms.Cursor.Position = new System.Drawing.Point(screen.Bounds.Left + 40, screen.Bounds.Bottom - 120);
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            s.PinIsland = true;
            s.Modules["mirror"] = s.Modules["ai"] = s.Modules["inbox"] = true;
            Demo.Fill();
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1200);
            double dpi = Native.ScaleFor(screen.Bounds) ?? 1;
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            double High() => win.BodyOnScreen().Body.Height / dpi;
            async Task Photo(string name)
            {
                int cw = (int)(1000 * dpi), ch = (int)(520 * dpi);
                for (int i = 0; i < 40 && win.GlassBusy; i++) await Task.Delay(15);
                await Task.Run(() => Shot.CaptureRect(new System.Drawing.Rectangle(screen.Bounds.Left + (screen.Bounds.Width - cw) / 2, screen.Bounds.Top, cw, ch), dir, name));
            }

            win.OpenPage("mirror");
            await Task.Delay(1500);
            double rest = High(), canvas = win.BodyOnScreen().Canvas;
            var (idle, room) = (win.ShotMirror(), win.ShotMirror(stage: true));
            Say(idle.Width > 300 && Math.Abs(idle.Width - room.Width) < .6 && Math.Abs(idle.Height - room.Height) < .6, $"desligado, o painel usa a coluna inteira: {idle.Width:0}×{idle.Height:0} de {room.Width:0}×{room.Height:0}");
            await Photo("0-desligado");
            var spot = win.NavSpot("mirror");
            var seen = new List<System.Drawing.Color>();
            bool watching = true;
            var watcher = Task.Run(() =>
            {
                using var dot = new System.Drawing.Bitmap(1, 1);
                using var g = System.Drawing.Graphics.FromImage(dot);
                while (watching)
                {
                    g.CopyFromScreen((int)spot.X, (int)spot.Y, 0, 0, new System.Drawing.Size(1, 1));
                    seen.Add(dot.GetPixel(0, 0));
                }
            });
            await Task.Delay(200);
            Svc.Camera.FixtureFrame(Shot.SyntheticFrame(640, 480));
            await Task.Delay(1000);
            double four = High();
            var size = win.ShotMirror();
            Say(four > rest + 100 && size.Height > 300, $"ligar a câmera faz a ilha crescer: {rest:0} -> {four:0}, imagem {size.Width:0}×{size.Height:0}");
            await Photo("1-espelho");
            Svc.Camera.FixtureFrame(Shot.SyntheticFrame(1280, 720));
            await Task.Delay(1000);
            double wide = High();
            size = win.ShotMirror();
            Say(wide > rest && wide < four && Math.Abs(size.Width / size.Height - 16 / 9d) < .02, $"quadro 16:9: {wide:0}, imagem {size.Width:0}×{size.Height:0}");
            Svc.Camera.FixtureFrame(null);
            await Task.Delay(1200);
            Say(Math.Abs(High() - rest) < 1 && Math.Abs(win.BodyOnScreen().Canvas - canvas) < 1, $"desligar devolve o tamanho: {High():0}, janela {win.BodyOnScreen().Canvas:0} de {canvas:0}");
            watching = false;
            await watcher;
            int lost = seen.Count(c => Math.Abs(c.G - seen[0].G) > 24);
            Say(s.Look != IslandLook.SolidBlack || seen[0].G > 40 && lost == 0, $"crescer e encolher não pisca a ilha: {lost} de {seen.Count} leituras (vale no preto sólido)");

            Svc.Camera.FixtureFrame(Shot.SyntheticFrame(640, 480));
            await Task.Delay(900);
            win.OpenPage("ai");
            await Task.Delay(1200);
            Say(Math.Abs(High() - rest) < 1 && Math.Abs(win.BodyOnScreen().Canvas - canvas) < 1 && !Svc.Camera.Requested, $"sair com a câmera ligada desliga a câmera e devolve o tamanho: {High():0}");

            // Ilha solta perto do pé da tela.
            s.Anchor = IslandAnchor.Custom; s.CustomX = screen.Bounds.Left + screen.Bounds.Width / 2; s.CustomY = screen.WorkingArea.Bottom - (int)(rest + 30);
            Settings.Apply(SettingsChange.Layout);
            win.OpenPage("mirror");
            await Task.Delay(1000);
            double top = win.BodyOnScreen().Body.Top;
            Svc.Camera.FixtureFrame(Shot.SyntheticFrame(640, 480));
            await Task.Delay(1000);
            var low = win.BodyOnScreen().Body;
            Say(low.Bottom <= screen.WorkingArea.Bottom + 1 && low.Top < top, $"no pé da tela a ilha sobe para a imagem caber: {low.Bottom:0} de {screen.WorkingArea.Bottom}");
            Svc.Camera.FixtureFrame(null);
            await Task.Delay(1200);
            Say(Math.Abs(win.BodyOnScreen().Body.Top - top) < 2, "e volta ao lugar ao desligar");
            s.Animations = false;
            Svc.Camera.FixtureFrame(Shot.SyntheticFrame(640, 480));
            await Task.Delay(500);
            low = win.BodyOnScreen().Body;
            bool grew = low.Height / dpi > rest + 100 && low.Bottom <= screen.WorkingArea.Bottom + 1;
            Svc.Camera.FixtureFrame(null);
            await Task.Delay(500);
            Say(grew && Math.Abs(win.BodyOnScreen().Body.Top - top) < 2 && Math.Abs(win.BodyOnScreen().Canvas - canvas) < 1, "sem animações, o mesmo vai e volta");
            s.Animations = true;
            s.Anchor = IslandAnchor.TopCenter;
            Settings.Apply(SettingsChange.Layout);

            foreach (string page in new[] { "ai", "inbox" })
            {
                win.OpenPage(page);
                await Task.Delay(1300);
                if (win.PageScroll() is not { } sv) { Say(false, $"{page}: nada para rolar"); continue; }
                var p95 = new double[2];
                int frames = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    SoftScroll.Plain = pass == 0;
                    sv.ScrollToVerticalOffset(0);
                    await Task.Delay(300);
                    var log = new FrameLog();
                    MotionHost.Attach(log);
                    for (int i = 0; i < 8; i++)
                    {
                        sv.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, i % 2 == 0 ? -120 : 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
                        await Task.Delay(350);
                    }
                    log.On = false;
                    var gaps = log.Gaps.Skip(2).OrderBy(g => g).ToList();
                    p95[pass] = gaps[(int)(gaps.Count * .95)];
                    frames = gaps.Count;
                }
                Say(frames > 60 && p95[1] < Math.Max(25, p95[0] * 1.25), $"{page}: rolagem com p95 de {p95[1]:0.0} ms em {frames} quadros (sem as faixas, {p95[0]:0.0} ms)");
                // O último item focável da lista, trazido como o Tab traz: fica acima da faixa, não embaixo dela.
                sv.ScrollToVerticalOffset(0);
                await Task.Delay(100);
                var hidden = Focusables((DependencyObject)sv.Content).FirstOrDefault(b => b.TranslatePoint(new Point(0, b.ActualHeight), sv).Y > sv.ViewportHeight - 4);
                if (hidden != null)
                {
                    hidden.BringIntoView();
                    await Task.Delay(200);
                    double foot = hidden.TranslatePoint(new Point(0, hidden.ActualHeight), sv).Y, band = SoftScroll.Band(sv.ScrollableHeight, sv.ActualHeight);
                    bool atEnd = sv.VerticalOffset > sv.ScrollableHeight - 1;
                    Say(atEnd || foot <= sv.ViewportHeight - Math.Min(band, (sv.ViewportHeight - hidden.ActualHeight) / 2) + 1, $"{page}: item trazido pelo teclado para antes da faixa: {foot:0} de {sv.ViewportHeight:0}");
                }
                sv.ScrollToVerticalOffset(sv.ScrollableHeight / 2);
                await Task.Delay(300);
                await Photo("2-" + page);
            }
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { System.Windows.Forms.Cursor.Position = mouse; ExitHarness(code); }
    }

    /// <summary>
    /// --orb-page: na tela de verdade, a roda anda um ícone por clique na barra, e a página do Orb se mexe, responde a uma
    /// sugestão e adormece. Não mexe no mouse, no teclado nem no microfone, e nenhum pedido é executado.
    /// </summary>
    async void RunOrbPage(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            s.PinIsland = true; s.OrbAlways = false; s.Animations = true;
            foreach (string id in s.Modules.Keys.ToList()) s.Modules[id] = true;
            Svc.Orb.Execute = c => Task.FromResult(("Brilho em 70%", "Tela interna"));
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1000);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            var handle = new WindowInteropHelper(win).Handle;
            double dpi = VisualTreeHelper.GetDpi(win).DpiScaleX;
            async Task Photo(string name)
            {
                var area = System.Windows.Forms.Screen.FromHandle(handle).Bounds;
                int cw = Math.Min(area.Width, (int)(860 * dpi));
                await Task.Run(() => Shot.CaptureRect(new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, Math.Min(area.Height, (int)(340 * dpi))), dir, name));
            }

            win.OpenPage("home");
            await Task.Delay(900);
            var rail = win.NavScroller;
            void Wheel(int delta) => rail.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            double item = IslandWindow.NavItemH, room = rail.ScrollableHeight;
            Say(room > item, $"barra com todas as seções rola {room:0} de altura ({room / item:0.0} ícones)");
            rail.ScrollToVerticalOffset(0);
            await Task.Delay(100);
            Wheel(-120);
            await Task.Delay(700);
            Say(Math.Abs(rail.VerticalOffset - item) < .5, $"um clique da roda anda um ícone: {rail.VerticalOffset:0.0} de {item:0}");
            rail.ScrollToVerticalOffset(0);
            await Task.Delay(100);
            for (int i = 0; i < 12; i++) Wheel(-120);
            await Task.Delay(900);
            Say(rail.VerticalOffset <= Math.Min(room, 3 * item) + .5 && rail.VerticalOffset > item, $"12 cliques de uma vez não disparam: {rail.VerticalOffset / item:0.0} ícones");
            for (int i = 0; i < 3; i++) { Wheel(120); await Task.Delay(500); }
            Say(rail.VerticalOffset < .5, "e três cliques voltam ao topo");

            win.OpenPage("orb");
            await Task.Delay(1500);
            bool awake = MotionHost.Active.Contains(nameof(OrbSphere));
            Say(awake, $"página aberta, o Orb se mexe ({MotionHost.Active})");
            await Photo("1-parado");
            var view = (DependencyObject)rail.Dispatcher.Invoke(() => win.PageView("orb"));
            var tile = Focusables(view).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Pedir: ", StringComparison.Ordinal) && b.IsVisible);
            Say(tile != null, "há sugestões que se fazem com um clique");
            tile?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(900);
            Say(Svc.Orb.Turns.LastOrDefault() is { You.Length: > 0, Title: "Brilho em 70%" }, "o clique pede e a resposta entra na conversa");
            await Photo("2-resposta");
            // A mesma aura no Início é a régua: o que a página do Orb custa a mais.
            double plain = 0;
            foreach (var (mood, voice, name) in new[] { (OrbMood.Hearing, .8, "0-inicio"), (OrbMood.Hearing, .8, "3-ouvindo"), (OrbMood.Thinking, 0d, "4-pensando") })
            {
                win.OpenPage(name == "0-inicio" ? "home" : "orb");
                await Task.Delay(1200);
                Svc.Orb.Fixture(mood, voice, "Ouvindo", "");
                var log = new FrameLog();
                await Task.Delay(400);
                MotionHost.Attach(log);
                await Task.Delay(1200);
                log.On = false;
                var gaps = log.Gaps.Skip(2).OrderBy(g => g).ToList();
                double p95 = gaps[(int)(gaps.Count * .95)];
                if (plain == 0) plain = p95;
                Say(p95 < Math.Max(25, plain * 1.25), $"{name}: p95 de {p95:0.0} ms em {gaps.Count} quadros (no Início, {plain:0.0} ms)");
                await Photo(name);
            }
            Svc.Orb.Fixture(OrbMood.None, 0, "", "");
            s.EyesEnabled = false;
            Settings.Apply(SettingsChange.Behavior);
            await Task.Delay(500);
            await Photo("5-sem-olhos");
            s.EyesEnabled = true;
            Settings.Apply(SettingsChange.Behavior);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (MotionHost.Active.Contains(nameof(OrbSphere)) && clock.Elapsed.TotalSeconds < Tz.Eyes.AwakeFor + 6) await Task.Delay(250);
            Say(!MotionHost.Active.Contains(nameof(OrbSphere)), $"sem ninguém por perto, adormece em {clock.Elapsed.TotalSeconds:0} s ({MotionHost.Active})");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --tray: na tela de verdade, o painel de widgets encolhe e cresce com o filtro sem mudar a janela de tamanho, e a
    /// ilha volta à altura de antes. Não mexe no mouse, no teclado nem no foco: pode rodar com o PC em uso.
    /// </summary>
    async void RunTray(string dir)
    {
        int code = 1;
        try
        {
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            s.PinIsland = true; s.HomeDaily = null; s.HomeWork = null;
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1200);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            var handle = new WindowInteropHelper(win).Handle;
            double dpi = VisualTreeHelper.GetDpi(win).DpiScaleX;
            async Task Photo(string name)
            {
                var area = System.Windows.Forms.Screen.FromHandle(handle).Bounds;
                int cw = Math.Min(area.Width, (int)(1000 * dpi));
                for (int i = 0; i < 40 && win.GlassBusy; i++) await Task.Delay(15);
                await Task.Run(() => Shot.CaptureRect(new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, area.Height), dir, name));
            }
            bool Mine(Point p) { var at = win.PointToScreen(p); return Native.WindowFromPoint(new Native.POINT { X = (int)at.X, Y = (int)at.Y }) == handle; }

            win.OpenPage("home");
            await Task.Delay(1200);
            double rest = win.CycleBox().Height;
            win.ShotEdit(false);
            await Task.Delay(1500);
            var full = win.TrayBox();
            double canvas = win.Height, grown = win.CycleBox().Height;
            Say(grown > rest + 20 * dpi, $"em edição a ilha cresce: {rest:0} para {grown:0} px");
            Say(full.Top >= grown / dpi, "e o painel fica abaixo dela");
            await Photo("1-tudo");

            var pace = System.Diagnostics.Stopwatch.StartNew();
            var gaps = new List<double>();
            void Beat(object? o, EventArgs e) { gaps.Add(pace.Elapsed.TotalMilliseconds); pace.Restart(); }
            CompositionTarget.Rendering += Beat;
            foreach (var kind in HomeBoard.Categories)
            {
                win.ShotKind(kind.Id);
                await Task.Delay(kind.Id == "plan" ? 90 : 700);      // uma troca no meio da outra
            }
            CompositionTarget.Rendering -= Beat;
            gaps.Sort();
            var small = win.TrayBox();
            Say(small.Height < full.Height * .7 && small.Top == full.Top, $"o filtro encolhe o painel: {full.Height:0} para {small.Height:0}");
            Say(win.Height == canvas, "sem mudar a janela de tamanho");
            Say(gaps.Count > 60 && gaps[(int)(gaps.Count * .95)] < 40, $"p95 de {gaps[(int)(gaps.Count * .95)]:0.0} ms em {gaps.Count} quadros");
            var below = new Point(small.X + small.Width / 2, small.Bottom + 40);
            Say(Mine(new Point(small.X + small.Width / 2, small.Y + 12)) && !Mine(below), "o que ele deixou volta a ser do app de baixo");
            await Photo("2-filtro");
            win.ShotKind(null);
            await Task.Delay(900);
            Say(Math.Abs(win.TrayBox().Height - full.Height) < 1 && Mine(below), "Tudo devolve a altura e o clique");

            win.ShotEditEnd();
            await Task.Delay(1500);
            Say(win.TrayBox().IsEmpty && Math.Abs(win.CycleBox().Height - rest) < 2, $"ao concluir, a ilha volta a {win.CycleBox().Height:0} px");
            Say(win.Height < canvas, "e a janela encolhe");
            await Photo("3-concluido");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice: carregar o reconhecimento de voz não pode segurar a ilha, desistir no meio tem de ser imediato e, depois
    /// de carregado, tem de ficar pronto. Também lê os monitores (sem mudar nada). NÃO abre o microfone.
    /// </summary>
    async void RunVoice()
    {
        int code = 1;
        try
        {
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            var beat = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            var pulse = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) };
            pulse.Tick += (_, _) => { worst = Math.Max(worst, beat.Elapsed.TotalMilliseconds); beat.Restart(); };
            pulse.Start();
            await Task.Delay(200);
            worst = 0;

            var load = System.Diagnostics.Stopwatch.StartNew();
            Svc.Orb.Execute = c => Task.FromResult(("teste", c.Verb.ToString()));     // nenhum pedido vira ação aqui
            var first = Svc.Orb.PrepareAsync();
            await Task.Delay(400);
            if (first.IsCompleted) Console.WriteLine("aviso  o Windows já estava com a voz carregada: a desistência não foi testada");
            else
            {
                Svc.Orb.Talk();
                await Task.Delay(300);
                Say(Svc.Orb is { Requested: true, Awake: true, Preparing: true, Listening: false }, "tocar no microfone durante a carga mostra que está preparando");
                var quit = System.Diagnostics.Stopwatch.StartNew();
                Svc.Orb.Talk();
                while (Svc.Orb is not { Requested: false, Preparing: false } && quit.ElapsedMilliseconds < 2000) await Task.Delay(10);
                Say(quit.ElapsedMilliseconds < 500 && Svc.Orb is { Requested: false, Awake: false, Preparing: false, Listening: false }, $"desistir no meio volta em {quit.ElapsedMilliseconds} ms");
            }
            await first;
            long cold = load.ElapsedMilliseconds;
            load.Restart();
            await Svc.Orb.PrepareAsync();
            Say(load.ElapsedMilliseconds < 200, $"carga: {cold} ms na primeira vez, {load.ElapsedMilliseconds} ms depois");
            Say(worst < 250, $"maior pausa da interface: {worst:0} ms");

            // Os programas instalados entram na lista: ela tem de continuar rápida de preparar e achar os nomes.
            worst = 0;
            load.Restart();
            var apps = await AppCatalog.LoadAsync();
            long read = load.ElapsedMilliseconds;
            Say(apps.Count > 0 && worst < 250, $"{apps.Count} programas lidos do menu Iniciar em {read} ms; maior pausa {worst:0} ms");
            var lines = OrbService.Build().Lines();
            load.Restart();
            var status = await Task.Run(async () =>
            {
                using var rec = new global::Windows.Media.SpeechRecognition.SpeechRecognizer(new global::Windows.Globalization.Language(SpeechHelp.Language));
                rec.Constraints.Add(new global::Windows.Media.SpeechRecognition.SpeechRecognitionListConstraint(lines, "orb"));
                return (await rec.CompileConstraintsAsync()).Status;
            });
            Say(status == global::Windows.Media.SpeechRecognition.SpeechRecognitionResultStatus.Success && load.ElapsedMilliseconds < 1500, $"{lines.Count} frases preparadas em {load.ElapsedMilliseconds} ms ({status})");
            worst = 0;
            await Svc.Brightness.EnsureAsync();
            foreach (var d in Svc.Brightness.Devices)
                Console.WriteLine($"tela   {d.Name} · {(d.Primary ? "principal" : "secundária")} · brilho {d.Cur}/{d.Max}{(d.HasContrast ? $" · contraste {d.CCur}/{d.CMax}" : "")}");
            Say(Svc.Brightness.Devices.All(d => d.Key.Length > 0) && worst < 250, $"telas lidas com identidade; maior pausa {worst:0} ms");
            Console.WriteLine($"widget começa em: {DisplayDevice.Pick(Svc.Brightness.Devices, null)?.Name ?? "nenhuma"}");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice ouvir: abre o microfone de verdade por cerca de um minuto. A escuta constante tem de atravessar o silêncio, não pode
    /// contar como chamada para o Não perturbar, e o pedido pelo atalho tem de fechar o microfone sozinho. Nenhuma frase é
    /// executada, mostrada ou guardada.
    /// </summary>
    /// <summary>
    /// Mede o chamado pela voz em silêncio (dev): as vozes do Windows dizem o chamado e outras frases direto na memória, em
    /// ritmos e tons diferentes, com e sem ruído. Não abre o microfone nem toca som. <c>--voice chamado</c>
    /// </summary>
    async void RunCall()
    {
        int code = 1;
        try
        {
            var rng = new Random(7);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            string[] calls = { "E aí, Orb", "E aí Orb!", "E aí, órbi", "e aí orbe" };
            string[] others =
            {
                "e aí, tudo bem?", "e aí, beleza?", "e aí, pessoal, tudo certo com vocês hoje?", "eu acho que a hora de sair é agora", "agora não dá, depois eu vejo isso", "e agora, o que a gente faz?",
                "a órbita do planeta é bem longa", "ele absorve muito rápido o conteúdo", "o jogo de ontem foi muito bom, você viu o gol no final?", "preciso comprar arroz, feijão, café e pão", "e aí ele foi embora sem falar nada",
                "e aí o Jorge chegou atrasado", "ei, olha só isso aqui", "que horas são? acho que já são quase nove horas", "o Orlando mora em Olinda", "e aí, amor, chegou bem?", "hoje eu vou dormir mais cedo porque amanhã acordo às seis", "ai, que dor de cabeça"
            };
            var voices = global::Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.Where(v => v.Language == "pt-BR").ToList();
            if (voices.Count == 0) { Console.WriteLine("aviso  sem voz em português no Windows: nada para medir"); ExitHarness(0); return; }
            async Task<byte[]> Speak(global::Windows.Media.SpeechSynthesis.VoiceInformation voice, string text, double rate, double pitch, double noise)
            {
                using var synth = new global::Windows.Media.SpeechSynthesis.SpeechSynthesizer { Voice = voice };
                string ssml = string.Create(CultureInfo.InvariantCulture, $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='pt-BR'><prosody rate='{rate}' pitch='{pitch:+0;-0}%'>{text}</prosody></speak>");
                using var made = await synth.SynthesizeSsmlToStreamAsync(ssml);
                using var ms = new MemoryStream();
                await made.AsStreamForRead().CopyToAsync(ms);
                var wav = ms.ToArray();
                if (BitConverter.ToInt32(wav, 24) != CallPrint.Rate) throw new InvalidOperationException("a voz do Windows não veio em 16 kHz");
                const int lead = 24000;
                var pcm = new byte[wav.Length - 44 + lead + 32000];
                double gain = .25 + rng.NextDouble() * .7;
                for (int i = 0; i + 1 < pcm.Length; i += 2)
                {
                    int k = i - lead + 44;
                    double v = (k >= 44 && k + 1 < wav.Length ? BitConverter.ToInt16(wav, k) / 32768.0 * gain : 0) + noise * (rng.NextDouble() * 2 - 1);
                    BitConverter.TryWriteBytes(pcm.AsSpan(i), (short)Math.Clamp(v * 32767, -32767, 32767));
                }
                return pcm;
            }
            foreach (var me in voices)
            {
                var lesson = new CallLesson();
                var into = new CallFrames((t, l) => lesson.Push(t, l));
                foreach (var (text, rate, pitch) in new[] { (0, 1.0, 0.0), (0, .88, 6.0), (1, 1.12, -5.0), (0, 1.05, 10.0), (2, 1.0, -8.0), (1, .95, 3.0) }) into.Push(await Speak(me, calls[text], rate, pitch, .003));
                foreach (string other in CallLesson.Others) into.Push(await Speak(me, other, 1, 0, .003));
                if (lesson.Profile is not { } profile) { Say(false, $"{me.DisplayName}: a lição não terminou ({lesson.Kept} chamados, {lesson.Told} frases)"); continue; }
                async Task<(double Alone, double Backed)> Rate(IEnumerable<(global::Windows.Media.SpeechSynthesis.VoiceInformation Who, string Text, double Rate, double Pitch)> said, double noise)
                {
                    var heard = new List<byte[]>();
                    foreach (var s in said) heard.Add(await Speak(s.Who, s.Text, s.Rate, s.Pitch, noise));
                    var far = await Task.Run(() => heard.AsParallel().WithDegreeOfParallelism(4).Select(pcm =>
                    {
                        var spot = new CallSpotter { Profile = profile };
                        double best = double.PositiveInfinity;
                        new CallFrames((t, l) => best = Math.Min(best, spot.Push(t, l))).Push(pcm);
                        return best;
                    }).ToList());
                    return ((double)far.Count(f => f <= profile.Strict) / far.Count, (double)far.Count(f => f <= profile.Loose) / far.Count);
                }
                var ways = (from c in calls from r in new[] { .85, 1.0, 1.2 } from p in new[] { -10.0, 8 } select (me, c, r, p)).ToList();
                var (quiet, _) = await Rate(ways, .003);
                var (noisy, backed) = await Rate(ways, .008);
                var (glued, _) = await Rate(new[] { "E aí, Orb, manda mensagem para o Daniel", "E aí, Orb, aumenta o volume", "então tá bom. E aí, Orb!" }.Select(t => (me, t, 1.0, 0.0)), .004);
                var (wrong, close) = await Rate(from o in others from r in new[] { .95, 1.15 } select (me, o, r, 2.0), .004);
                var strangers = voices.Where(v => v.Id != me.Id).ToList();
                var (foreign, _) = strangers.Count == 0 ? (0, 0) : await Rate(from v in strangers from t in others.Concat(calls) select (v, t, 1.0, 0.0), .004);
                Say(quiet >= .9 && glued >= .9, $"{me.DisplayName}: atende {quiet:P0} dos chamados, {noisy:P0} com ruído ({backed:P0} se o Windows também ouvir) e {glued:P0} colados a um pedido");
                Say(wrong <= .03 && foreign <= .03, $"{me.DisplayName}: confunde {wrong:P0} das outras frases ({close:P0} só se o Windows também errar) e {foreign:P0} do que outra pessoa diz");
            }
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    async void RunListen()
    {
        int code = 1;
        try
        {
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            async Task<long> Until(Func<bool> when, int limit)
            {
                var t = System.Diagnostics.Stopwatch.StartNew();
                while (!when() && t.ElapsedMilliseconds < limit) await Task.Delay(20);
                return t.ElapsedMilliseconds;
            }
            static List<string> Holders()
            {
                using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                var names = new List<string>();
                foreach (var dev in en.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active))
                    for (int i = 0; i < dev.AudioSessionManager.Sessions.Count; i++)
                        if (dev.AudioSessionManager.Sessions[i] is { State: NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive } s && s.GetProcessID != 0)
                            names.Add(System.Diagnostics.Process.GetProcessById((int)s.GetProcessID).ProcessName);
                return names;
            }
            int asked = 0;
            Svc.Orb.Execute = _ => { asked++; return Task.FromResult(("teste", "")); };
            MicStall.Old = 12_000;
            OrbService.FirstWait = TimeSpan.FromSeconds(8);
            Svc.Audio.Start();
            var quiet = await Task.Run(Holders);
            Console.WriteLine($"microfone antes: {(quiet.Count == 0 ? "livre" : string.Join(", ", quiet))}");

            Settings.Current.OrbAlways = true;
            Svc.Orb.Start();
            long first = await Until(() => Svc.Orb.Listening || Svc.Orb.Error != null, 20000);
            Say(Svc.Orb is { Listening: true, Awake: false }, $"\"Escutar sempre\" abre o microfone em {first} ms, sem atender ninguém {Svc.Orb.Error}");
            // Quanto do tempo a escuta fica fechada nas renovações, visto de fora a cada 5 ms.
            var span = System.Diagnostics.Stopwatch.StartNew();
            var self = System.Diagnostics.Process.GetCurrentProcess();
            double Cpu() { self.Refresh(); return self.TotalProcessorTime.TotalMilliseconds + System.Diagnostics.Process.GetProcessesByName("SpeechRuntime").Sum(p => p.TotalProcessorTime.TotalMilliseconds); }
            double cpu = Cpu(), shut = 0, last = 0;
            while (span.ElapsedMilliseconds < 24000)
            {
                await Task.Delay(5);
                double now = span.Elapsed.TotalMilliseconds;
                if (!Svc.Orb.Listening) shut += now - last;
                last = now;
            }
            Say(Svc.Orb.Listening && shut < 2000, $"continua ouvindo depois de 24 s; {Svc.Orb.Renewals} renovações, {shut:0} ms fechado, processador {(Cpu() - cpu) / span.ElapsedMilliseconds * 100:0.0}% de um núcleo");
            Console.WriteLine($"microfone agora: {string.Join(", ", await Task.Run(Holders))}");
            Say(Svc.Audio.MicApps.Except(quiet).Count() == 0, $"a escuta do Orb não conta como chamada (vistos: {string.Join(", ", Svc.Audio.MicApps)})");

            // A lição usa o ouvido do chamado, e não o reconhecedor do Windows. Aqui ninguém fala: basta entrar som e desistir.
            int heard = 0;
            bool shown = false;
            Svc.Orb.Teach();
            for (int i = 0; i < 40; i++) { await Task.Delay(100); if (Svc.Orb.Ear.Hears) heard++; shown |= Svc.Orb.Reply.Title.StartsWith("Diga ", StringComparison.Ordinal) && Svc.Orb.Mood is OrbMood.Waiting or OrbMood.Hearing; }
            Say(Svc.Orb.Teaching && shown && heard > 5 && (await Task.Run(Holders)).Contains(self.ProcessName), $"ensinar a voz abre o microfone e pede o chamado (som em {heard} de 40 medidas; {(Svc.Orb.Teaching ? "ensinando" : "parado")}, \"{Svc.Orb.Reply.Title}\", {Svc.Orb.Mood})");
            Svc.Orb.Teach();
            long after = await Until(() => Svc.Orb.Listening, 15000);
            Say(!Svc.Orb.Teaching && Svc.Orb is { Listening: true, Awake: false } && !(await Task.Run(Holders)).Contains(self.ProcessName), $"desistir fecha a lição, e a escuta volta em {after} ms");

            // A gravação para a IA divide o microfone com a escuta. O que ela ouvir aqui é descartado.
            var clip = new VoiceClip(() => { }, _ => { });
            await Task.Delay(1500);
            bool shared = !clip.Failed && Svc.Orb.Listening && (await Task.Run(Holders)).Contains(self.ProcessName);
            clip.Stop();
            await Task.Delay(400);
            Say(shared && !(await Task.Run(Holders)).Contains(self.ProcessName), "a gravação para a IA abre junto com a escuta e fecha ao parar");

            // O defeito que obrigava a religar a chave: a sessão renovada no meio de um pedido desligava o vigia. Agora o
            // fim de cada pedido troca a sessão, e o vigia segue ligado com ou sem alguém falando.
            await Until(() => !Svc.Orb.Awake, 60000);
            int fresh = Svc.Orb.Renewals;
            Svc.Orb.Talk();
            await Until(() => Svc.Orb.Listening, 5000);
            _ = Svc.Orb.StartAsync();
            await Until(() => !Svc.Orb.Listening, 1000);
            await Until(() => Svc.Orb.Listening, 5000);
            bool kept = Svc.Orb is { Awake: true, Watched: true };
            long ended = await Until(() => !Svc.Orb.Awake, 60000);
            await Task.Delay(300);
            await Until(() => Svc.Orb.Listening, 5000);
            Say(kept && Svc.Orb is { Listening: true, Watched: true } && Svc.Orb.Renewals > fresh, $"renovada no meio do pedido, segue vigiada; o pedido acabou em {ended} ms e a escuta recomeçou");
            int later = Svc.Orb.Renewals;
            await Until(() => Svc.Orb.Renewals > later, 20000);
            Say(Svc.Orb.Renewals > later, "sem ninguém falar, a sessão volta a ser trocada sozinha");

            // Alguém falou com o Orb durante o teste: atendendo, ele fica aberto de propósito. Espera terminar.
            if (Svc.Orb.Awake) Console.WriteLine($"atendendo um pedido de verdade; terminou em {await Until(() => !Svc.Orb.Awake, 12000)} ms");
            Settings.Current.OrbAlways = false;
            Settings.Apply(SettingsChange.Behavior);
            long off = await Until(() => Svc.Orb is { Listening: false, Requested: false }, 5000);
            Say(!Svc.Orb.Listening && off < 500, $"desligar fecha o microfone em {off} ms");
            Svc.Orb.Talk();
            long tap = await Until(() => Svc.Orb is { Listening: true, Reply.Title: "Pode falar" }, 5000);
            Say(Svc.Orb is { Listening: true, Awake: true, Reply.Title: "Pode falar" }, $"o atalho está pronto para ouvir em {tap} ms");
            long rest = await Until(() => Svc.Orb is { Listening: false, Awake: false }, 20000);      // só sem escuta seria a troca de sessão
            Say(!Svc.Orb.Listening && !Svc.Orb.Awake && (asked > 0 || Svc.Orb.Reply.Title == "Não entendi" || rest is > 7000 and < 10000), $"sem pedido, o microfone fecha sozinho em {rest} ms{(Svc.Orb.Awake ? "; seguia atendendo" : "")} \"{Svc.Orb.Reply.Title}\"");
            Console.WriteLine($"pedidos entendidos durante o teste (não executados): {asked}");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice whatsapp-ilha "Nome": ENVIA de verdade quatro mensagens de teste a essa pessoa pelo caminho da ilha (o
    /// pedido escrito): texto comum, uma lista com emoji, passos numerados e parágrafos.
    /// </summary>
    async void RunWhatsAppChat(string name)
    {
        int code = 1;
        try
        {
            WhatsApp.Search = (find, exact, text, open, token) => WhatsAppSearch.RunAsync(find, exact, text, open, token);
            WhatsApp.Launch = link => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
            var orb = Svc.Orb;
            bool ok = true;
            WhatsAppSearch.Trace = (shown, want) => Console.WriteLine($"  campo: {JsonSerializer.Serialize(shown)}\n  texto: {JsonSerializer.Serialize(want)}");
            foreach (string text in new[] { $"teste pela ilha às {DateTime.Now:HH:mm:ss}", "lista de compras: arroz, feijão, café 😀 e pão 100%", "primeiro acordar, segundo tomar café e terceiro ir trabalhar", "Prezado,\n\nConfirmo a reunião.\n\nAtenciosamente." })
            {
                var time = System.Diagnostics.Stopwatch.StartNew();
                await orb.WriteAsync($"manda mensagem pro {name}");
                await orb.WriteAsync(text);
                ok &= orb.Turns[^1].Sent && !WhatsAppSearch.Joined;
                if (WhatsAppSearch.Joined) Console.WriteLine("FALHOU as linhas se juntaram no campo");
                Console.WriteLine($"{(orb.Turns[^1].Sent ? "ok    " : "FALHOU")} {time.ElapsedMilliseconds} ms: {orb.Turns[^1].Title}. {orb.Turns[^1].Text.Replace("\n", " / ")}");
            }
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice whatsapp "Nome": no WhatsApp de verdade, faz tudo menos apertar Enviar, e fecha a tela. Com "enviar" no
    /// fim, ENVIA "Teste do Orb às …" para essa pessoa.
    /// </summary>
    async void RunWhatsApp(string name, bool send)
    {
        int code = 1;
        try
        {
            var time = System.Diagnostics.Stopwatch.StartNew();
            string text = $"Teste do Orb às {DateTime.Now:HH:mm:ss}";
            // Quem fica na frente, a cada 10 ms: o WhatsApp deve aparecer só por um instante.
            IntPtr first = Native.GetForegroundWindow();
            using var stop = new CancellationTokenSource();
            var fronts = Task.Run(() =>
            {
                var seen = new List<(IntPtr Window, long At)>();
                while (!stop.IsCancellationRequested)
                {
                    IntPtr now = Native.GetForegroundWindow();
                    if (seen.Count == 0 || seen[^1].Window != now) seen.Add((now, time.ElapsedMilliseconds));
                    Thread.Sleep(5);
                }
                return seen;
            });
            var found = await WhatsAppSearch.RunAsync(name, null, text, () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WhatsApp.Link(null, text)!) { UseShellExecute = true })?.Dispose(), CancellationToken.None, press: send);
            Console.WriteLine($"{found.Pick}{(send ? "" : " (sem apertar)")}, {found.Rows.Count} resultado(s), em {time.ElapsedMilliseconds} ms; é a própria pessoa: {(found.Name.Contains("(você)") || found.Name.Contains("(you)") ? "sim" : "não")}");
            await Task.Delay(300);
            stop.Cancel();
            foreach (var (window, at) in await fronts)
            {
                Native.GetWindowThreadProcessId(window, out uint pid);
                string who = "ninguém";
                try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); if (pid != 0) who = p.ProcessName; } catch (ArgumentException) { }
                Console.WriteLine($"  +{at} ms na frente: {who}{(window == first ? " (a de antes)" : "")}");
            }
            code = found.Pick is WhatsAppPick.Unseen or WhatsAppPick.Unsure ? 1 : 0;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice troca: em silêncio, compara a sessão aberta do zero com a que substitui outra: o microfone chega nas duas?
    /// Abre o microfone por cerca de um minuto. Não executa nem mostra o que ouvir.
    /// </summary>
    async void RunSwap()
    {
        int code = 1;
        try
        {
            var orb = Svc.Orb;
            orb.Execute = _ => Task.FromResult(("teste", ""));
            Settings.Current.OrbAlways = true;
            MicStall.Old = 600_000;
            var events = new System.Collections.Concurrent.ConcurrentQueue<string>();
            orb.Trace = events.Enqueue;
            orb.Raw = (_, sure) => events.Enqueue("resultado " + sure);
            async Task Until(Func<bool> when, int limit) { for (int w = 0; w < limit && !when(); w += 20) await Task.Delay(20); }
            static List<(NAudio.CoreAudioApi.AudioSessionControl Session, string Name)> Speech()
            {
                using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                var list = new List<(NAudio.CoreAudioApi.AudioSessionControl, string)>();
                foreach (var dev in en.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active))
                    for (int i = 0; i < dev.AudioSessionManager.Sessions.Count; i++)
                    {
                        var s = dev.AudioSessionManager.Sessions[i];
                        try { if (System.Diagnostics.Process.GetProcessById((int)s.GetProcessID).ProcessName == "SpeechRuntime") list.Add((s, dev.FriendlyName)); } catch { }
                    }
                return list;
            }
            async Task Observe(string what)
            {
                var began = System.Diagnostics.Stopwatch.StartNew();
                await Until(() => orb.Listening, 5000);
                long opened = began.ElapsedMilliseconds;
                await Task.Delay(700);
                var found = await Task.Run(Speech);
                var peaks = new List<float>();
                for (int i = 0; i < 60; i++)
                {
                    peaks.Add(found.Select(f => { try { return f.Session.AudioMeterInformation.MasterPeakValue; } catch { return -1f; } }).DefaultIfEmpty(-2).Max());
                    await Task.Delay(50);
                }
                Console.WriteLine($"{what}: ouvindo em {opened} ms; fluxos {string.Join(", ", found.Select(f => f.Session.State.ToString().Replace("AudioSessionState", "")))}; "
                    + $"vigia: {MicLevel.Flowing()?.ToString() ?? "não sabe"}; {orb.Renewals} renovações; nível {peaks.Average():0.0000} (máx {peaks.Max():0.0000}, {peaks.Distinct().Count()} valores); {string.Join(", ", events)}");
                events.Clear();
            }
            orb.Start();
            await Until(() => orb.Listening, 30000);
            await Observe("primeira   ");
            for (int round = 0; round < 3; round++)
            {
                await orb.StartAsync();
                await Observe("substituta ");
                await orb.StopAsync();
                await Task.Delay(1000);
                events.Clear();
                await orb.StartAsync();
                await Observe("do zero    ");
            }
            // Trocas seguidas até aparecer sessão surda: em quanto tempo o vigia a troca por uma que ouve?
            int born = 0, healed = 0;
            for (int i = 0; i < 16; i++)
            {
                await orb.StartAsync();
                await Task.Delay(900);
                if (await Task.Run(MicLevel.Flowing) != false) continue;
                born++;
                var t = System.Diagnostics.Stopwatch.StartNew();
                bool heard = false;
                while (!heard && t.ElapsedMilliseconds < 12000) { await Task.Delay(100); heard = orb.Listening && await Task.Run(MicLevel.Flowing) == true; }
                if (heard) healed++;
                Console.WriteLine($"  troca {i + 1}: nasceu surda; {(heard ? $"voltou a ouvir em {t.ElapsedMilliseconds} ms" : "NÃO voltou em 12 s")}");
            }
            Console.WriteLine($"{(born == healed ? "ok     " : "FALHOU ")}16 trocas seguidas: {born} nasceram surdas, {healed} voltaram a ouvir sozinhas");
            // Surdez de mentira: duas sessões seguidas "não ouvem" e a terceira sim.
            await orb.StartAsync();
            int before = orb.Renewals;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            orb.Flows = () => orb.Renewals - before >= 2;
            await Until(() => orb.Renewals > before, 10000);
            long one = clock.ElapsedMilliseconds;
            await Until(() => orb.Renewals > before + 1, 15000);
            long two = clock.ElapsedMilliseconds;
            await Task.Delay(9000);
            bool cured = orb.Renewals == before + 2 && orb.Listening && one < 4000;
            Console.WriteLine($"{(cured ? "ok     " : "FALHOU ")}sessão surda é trocada em {one} ms, a segunda em {two} ms, e quando ouve ele para de trocar ({orb.Renewals - before})");
            code = born == healed && cured ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice leitura: as frases aparecem na tela e quem lê é a pessoa, com a voz e o microfone dela; sai o placar de
    /// acertos. Nada é executado.
    /// </summary>
    async void RunReading()
    {
        int code = 1;
        try
        {
            OrbCommand? got = null;
            Settings.Current.OrbAlways = true;
            Settings.Current.OrbFollow = false;
            Svc.Orb.Execute = c => { got = c; return Task.FromResult(("teste", "")); };
            Svc.Orb.Start();
            async Task<bool> Until(Func<bool> when, int limit)
            {
                for (int waited = 0; waited < limit; waited += 50) { if (when()) return true; await Task.Delay(50); }
                return when();
            }
            if (!await Until(() => Svc.Orb.Listening, 30000)) { Console.WriteLine("FALHOU o microfone não abriu: " + Svc.Orb.Error); return; }
            var raw = new List<string>();
            Svc.Orb.Raw = (text, sure) => raw.Add($"\"{text}\" ({sure})");
            var grammar = OrbService.Build();
            int right = 0, wrong = 0, missed = 0;
            foreach (var said in new[] { "enviar mensagem", "enviar mensagem no whatsapp", "enviar mensagem para yuri", "manda mensagem pro daniel", "diminuir o brilho do segundo monitor", "brilho do notebook em trinta por cento", "aumentar o brilho do monitor externo", "volume em quarenta por cento",
                "timer de quarenta e cinco segundos", "próxima música", "abrir o espelho" })
            {
                await Until(() => Svc.Orb is { Awake: false, Listening: true }, 9000);
                got = null; raw.Clear();
                Console.WriteLine($"\nLEIA: \"E aí, Orb, {said}\"");
                // A mensagem não é executada: ela vira uma pergunta.
                await Until(() => (got ??= Svc.Orb.Pending is { } p ? new(OrbVerb.Message, Arg: p.Who.ToLowerInvariant()) : null) != null, 9000);
                var wanted = grammar.Resolve(said)!.Value.Command;
                bool hit = got == wanted;
                if (hit) right++; else if (got == null) missed++; else wrong++;
                Console.WriteLine($"{(hit ? "ok    " : got == null ? "nada  " : "ERRADO")} \"{said}\"{(hit || got == null ? "" : " → ouviu \"" + Svc.Orb.Heard + "\"")} [{string.Join(", ", raw)}]");
                if (Svc.Orb.Awake) Svc.Orb.Rest();
                Svc.Orb.NewChat();
            }
            Console.WriteLine($"certos {right}, sem resposta {missed}, errados {wrong}");
            code = wrong == 0 && right > 0 ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { ExitHarness(code); }
    }

    /// <summary>
    /// --voice brilho: a frase entra como se tivesse sido ouvida (sem microfone) e muda as telas de verdade; o valor é lido
    /// de volta do aparelho e o original volta no fim.
    /// </summary>
    async void RunVoiceBrightness()
    {
        int code = 1;
        var before = new Dictionary<string, uint>();
        try
        {
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            async Task<Dictionary<string, uint>> Read() { await Svc.Brightness.RefreshAsync(); return Svc.Brightness.Devices.ToDictionary(d => d.Key, d => d.Cur); }
            string Show(Dictionary<string, uint> v) => string.Join(", ", Svc.Brightness.Devices.Select(d => $"{d.Name} {v[d.Key]}"));
            await Svc.Brightness.EnsureAsync();
            before = await Read();
            Console.WriteLine("antes  " + Show(before));
            foreach (var said in new[] { "e aí orb brilho do segundo monitor em oitenta por cento", "e aí orb brilho de todos os monitores em noventa por cento" })
            {
                await Svc.Orb.HearAsync(said, global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High);
                await Task.Delay(900);
                var now = await Read();
                bool all = said.Contains("todos");
                Say(Svc.Brightness.Devices.All(d => now[d.Key] == (all ? 90 : ReferenceEquals(d, DisplayDevice.Seconds(Svc.Brightness.Devices).FirstOrDefault()) ? 80u : before[d.Key])), $"\"{said}\" → {Svc.Orb.Reply.Title}: {Show(now)}");
            }
            // Contínuo na tela secundária: anda sozinho e para na hora.
            var sure = global::Windows.Media.SpeechRecognition.SpeechRecognitionConfidence.High;
            await Svc.Orb.HearAsync("vai diminuindo o brilho do segundo monitor", sure);
            await Task.Delay(2500);
            await Svc.Orb.HearAsync("para", sure);
            string reply = Svc.Orb.Reply.Title;
            await Task.Delay(900);
            var held = await Read();
            var side = DisplayDevice.Seconds(Svc.Brightness.Devices).First();
            Say(held[side.Key] is > 50 and < 85 && reply == $"Brilho em {held[side.Key]}%" && Svc.Brightness.Devices.All(d => d == side || held[d.Key] == 90), $"\"vai diminuindo\" por 2,5 s e \"para\" → {reply}: {Show(held)}");
            await Svc.Orb.HearAsync("mais", sure);
            await Task.Delay(900);
            var more = await Read();
            Say(more[side.Key] == held[side.Key] - 20, $"\"mais\" → {Svc.Orb.Reply.Title}: {Show(more)}");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally
        {
            foreach (var d in Svc.Brightness.Devices) if (before.TryGetValue(d.Key, out uint was)) Svc.Brightness.SetBrightness(d, was);
            await Task.Delay(900);
            await Svc.Brightness.RefreshAsync();
            Console.WriteLine("depois " + string.Join(", ", Svc.Brightness.Devices.Select(d => $"{d.Name} {d.Cur}")));
            ExitHarness(code);
        }
    }

    /// <summary>
    /// Modo de teste (<c>--shot pasta --escape</c>): o Esc na ilha de verdade, com o mouse e o teclado do Windows. Com o ponteiro
    /// nela, volta ao Início de qualquer seção sem tomar o teclado; com o ponteiro fora, a tecla é do programa da frente.
    /// </summary>
    async void RunEscape()
    {
        int code = 1;
        var mouse = System.Windows.Forms.Cursor.Position;
        try
        {
            var desk = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            var away = new System.Drawing.Point(desk.Left + desk.Width / 2, desk.Bottom - 120);
            System.Windows.Forms.Cursor.Position = away;
            var s = Settings.Current;
            s.PinIsland = false; s.CollapseDelayMs = 300;
            int got = 0;
            var other = new Window { Width = 420, Height = 240, Left = 40, Top = SystemParameters.PrimaryScreenHeight - 320, Title = "TzOrbity: outra janela", ShowInTaskbar = false };
            other.KeyDown += (_, e) => { if (e.Key == Key.Escape) got++; };
            other.Show();
            var win = new IslandWindow { EscapeInTest = true };
            win.Show();
            await Task.Delay(1500);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            async Task Type(string keys, int wait = 350) { await Task.Run(() => System.Windows.Forms.SendKeys.SendWait(keys)); await Task.Delay(wait); }
            void Over() { var p = win.PointToScreen(new Point(win.ActualWidth / 2, 60)); System.Windows.Forms.Cursor.Position = new((int)p.X, (int)p.Y); }

            other.Activate();
            // Sem o Espelho: abrir a página ligaria a câmera.
            foreach (string id in Modules.Order().Where(id => id is not ("home" or "mirror") && s.IsOn(id)).ToList())
            {
                win.OpenPage(id); Over();
                await Task.Delay(550);
                if (win.CurrentPageId != id) continue;       // Arquivos mora em Área de transferência
                bool held = win.EscapeHeld;
                await Type("{ESC}");
                Say(held && win.CurrentPageId == "home" && !win.CycleCollapsed && other.IsActive, $"{id}: Esc volta ao Início e o teclado continua no outro programa");
            }
            Say(got == 0, "nenhum desses Esc chegou ao programa de baixo");
            await Task.Delay(1200);
            Say(!win.CycleCollapsed && !win.EscapeHeld, "no Início a ilha segue aberta e solta a tecla");
            await Type("{ESC}");
            Say(got == 1 && !win.CycleCollapsed, "no Início, com o teclado em outro programa, o Esc é dele");

            s.PinIsland = true;
            win.OpenPage("system"); Over();
            await Task.Delay(500);
            System.Windows.Forms.Cursor.Position = away;
            await Task.Delay(500);
            await Type("{ESC}");
            Say(got == 2 && win.CurrentPageId == "system" && !win.EscapeHeld, "ilha fixada e ponteiro fora: a tecla é do outro programa");
            Over(); await Task.Delay(500);
            await Type("{ESC}");
            Say(got == 2 && win.CurrentPageId == "home", "ilha fixada e ponteiro nela: volta ao Início");
            s.PinIsland = false;

            win.QuickCapture(); Over();
            await Task.Delay(700);
            await Type("nota do ensaio");
            Say(win.IsActive && !win.EscapeHeld, "escrevendo, a tecla chega pela própria ilha");
            await Type("{ESC}", 900);
            Say(win.CurrentPageId == "home" && Svc.Notes.Items.Any(n => n.Text.Contains("nota do ensaio")), "da nota, Esc volta ao Início e o texto fica guardado");
            win.NewTask(); Over();
            await Task.Delay(700);
            await Type("{ESC}");
            Say(win.CurrentPageId == "productivity", "com o campo de tarefa aberto, o primeiro Esc só o fecha");
            await Type("{ESC}");
            Say(win.CurrentPageId == "home", "e o segundo volta ao Início");
            win.Close(); other.Close();
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine("FALHOU " + e); }
        finally { System.Windows.Forms.Cursor.Position = mouse; Shutdown(code); }
    }

    /// <summary>
    /// --home-edit: o que o Ctrl+Alt+E faz, na tela e com o teclado de verdade da janela: abre no Início em
    /// edição, Esc volta um passo por vez, clicar em outra janela encerra, e a engrenagem do topo abre as Configurações.
    /// </summary>
    async void RunHomeEdit(string dir)
    {
        int code = 1;
        var mouse = System.Windows.Forms.Cursor.Position;       // sai de cima da ilha durante o teste e volta no fim
        try
        {
            var desk = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            var away = new System.Drawing.Point(desk.Left + desk.Width / 2, desk.Bottom - 120);
            System.Windows.Forms.Cursor.Position = away;
            Directory.CreateDirectory(dir);
            var s = Settings.Current;
            s.PinIsland = false; s.CollapseDelayMs = 300; s.HomeDaily = null; s.HomeWork = null;
            var other = new Window { Width = 420, Height = 240, Left = 40, Top = SystemParameters.PrimaryScreenHeight - 320, Title = "TzOrbity: outra janela", ShowInTaskbar = false };
            other.Show();
            var win = new IslandWindow();
            win.Show();
            await Task.Delay(1500);
            bool ok = true;
            void Say(bool good, string what) { ok &= good; Console.WriteLine($"{(good ? "ok    " : "FALHOU")} {what}"); }
            IEnumerable<Button> Buttons(DependencyObject node)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                {
                    var child = VisualTreeHelper.GetChild(node, i);
                    if (child is Button b && b.IsVisible) yield return b;
                    foreach (var inner in Buttons(child)) yield return inner;
                }
            }
            Button? Named(string start) => Buttons(win).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith(start, StringComparison.Ordinal));
            async Task Press(Key key)
            {
                var source = PresentationSource.FromVisual(win)!;
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                await Task.Delay(250);
            }
            async Task Photo(string name)
            {
                var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle).Bounds;
                double dpi = Native.ScaleFor(area) ?? 1;
                int cw = (int)(1000 * dpi), ch = (int)(760 * dpi);
                // Durante a foto do vidro a ilha fica fora de qualquer captura, esta inclusive.
                for (int i = 0; i < 40 && win.GlassBusy; i++) await Task.Delay(15);
                await Task.Run(() => Shot.CaptureRect(new System.Drawing.Rectangle(area.Left + (area.Width - cw) / 2, area.Top, cw, ch), dir, name));
            }
            bool Editing() => Named("Concluir edição") != null;
            // De outra thread: nesta, o SendWait roda o laço do WinForms, que engole Tab e Enter antes do WPF.
            Task Type(string keys) => Task.Run(() => System.Windows.Forms.SendKeys.SendWait(keys));

            other.Activate();
            await Task.Delay(300);
            // Sessão de teste não registra atalhos: aqui o Windows recebe o registro e as teclas de verdade.
            var handle = new WindowInteropHelper(win).Handle;
            bool free = Native.TryParseHotkey(s.ToggleHotkey, out uint mod, out uint vk) && Native.RegisterHotKey(handle, 1, mod | 0x4000, vk);
            Say(free, $"{s.ToggleHotkey} está livre neste PC");
            if (free) await Type("^%e");
            else win.ToggleHomeEdit();
            await Task.Delay(1200);
            Say(win.CurrentPageId == "home" && Editing() && Named("Remover ") != null, "com a ilha recolhida, o atalho abre o Início já em edição");
            Say(win.IsActive && win.IsKeyboardFocusWithin, "a ilha recebe o teclado");
            string FocusName() => Keyboard.FocusedElement is DependencyObject f ? System.Windows.Automation.AutomationProperties.GetName(f) : "";
            string first = FocusName();
            Say(first == "Concluir edição", $"com o quadro cheio o foco começa no lápis, não em remover: {first}");
            await Photo("1-edicao");
            for (int i = 0; i < 3; i++) { await Type("{TAB}"); await Task.Delay(150); }
            Say(Editing() && win.CurrentPageId == "home" && FocusName() != first && win.IsKeyboardFocusWithin, $"Tab anda entre os botões sem sair da edição: {FocusName()}");
            await Type("{DOWN}"); await Task.Delay(250);
            Say(Editing() && win.CurrentPageId == "home", "as setas também não trocam de página");
            Named("Remover Tempo")!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(400);
            var card = Named("Adicionar Tempo");
            Say(card != null, "o painel de baixo passa a oferecer o widget removido");
            // O Windows é quem diz de qual janela é cada ponto: o cartão é da ilha, o vão e a lateral são do app de baixo.
            IntPtr At(Point p) => Native.WindowFromPoint(new Native.POINT { X = (int)p.X, Y = (int)p.Y });
            if (card != null)
            {
                var box = win.TrayBox();
                Say(At(card.PointToScreen(new Point(card.ActualWidth / 2, card.ActualHeight / 2))) == handle, "o cartão recebe o clique");
                Say(At(win.PointToScreen(new Point(box.X + box.Width / 2, box.Y - 3))) != handle
                    && At(win.PointToScreen(new Point(box.X - 12, box.Y + box.Height / 2))) != handle, "o vão e a lateral do painel deixam o clique passar");
            }
            await Photo("2-vaga");
            card?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(400);
            Say(Named("Adicionar Tempo") == null && Named("Remover Tempo") != null && Named("Adicionar widget") == null, "um toque no cartão devolve o widget à vaga");
            await Press(Key.Escape);
            Say(!Editing(), "Esc encerra a edição");
            await Task.Delay(500);
            Say(win.TrayBox().IsEmpty, "e o painel sai da tela");
            Say(other.IsActive && !win.IsActive, "o teclado volta para a janela de antes");
            await Task.Delay(1800);
            Say(win.CycleCollapsed, "com o mouse longe, a ilha recolhe depois de concluir");

            win.ToggleHomeEdit();
            await Task.Delay(1000);
            if (free) await Type("^%e");
            else win.ToggleHomeEdit();
            await Task.Delay(400);
            Say(!Editing(), "o atalho de novo conclui a edição");
            Native.UnregisterHotKey(handle, 1);

            // Enter no lápis também conclui: o teclado volta e a ilha recolhe, como no Esc.
            win.ToggleHomeEdit();
            await Task.Delay(1000);
            Named("Concluir edição")!.Focus();
            await Type("{ENTER}");
            await Task.Delay(400);
            Say(!Editing() && other.IsActive, "Enter no lápis conclui e devolve o teclado");
            await Task.Delay(1800);
            Say(win.CycleCollapsed, "e a ilha recolhe");
            // Pela paleta quem toma o teclado é ela: a janela de antes é a mesma.
            win.TogglePalette();
            await Task.Delay(700);
            bool typing = win.IsActive;
            win.EditHome();
            await Task.Delay(1000);
            bool opened = Editing();
            win.ToggleHomeEdit();
            await Task.Delay(400);
            Say(typing && opened && other.IsActive, "aberta pela paleta, também devolve o teclado");

            win.ToggleHomeEdit();
            await Task.Delay(1000);
            Say(Editing(), "e reabre");
            await Task.Delay(1500);
            Say(Editing(), "a edição segura a ilha aberta com o mouse longe");
            bool moved = other.Activate();
            await Task.Delay(400);
            Say(moved && !Editing(), "ir para outra janela encerra a edição");

            // "Trazer a ilha de volta", pelo mesmo registro do app; Ctrl+Shift+Home (selecionar até o começo) fica com os outros programas.
            win.RegisterFixedHotkeys();
            s.Anchor = IslandAnchor.TopRight;
            Settings.Apply(SettingsChange.Layout);
            await Task.Delay(300);
            await Type("^+{HOME}");
            await Task.Delay(400);
            Say(s.Anchor == IslandAnchor.TopRight, "Ctrl+Shift+Home não mexe na ilha");
            await Type("^%{HOME}");
            await Task.Delay(400);
            Say(s.Anchor == IslandAnchor.TopCenter, $"{Hotkeys.Rescue} traz a ilha de volta ao topo");
            Native.UnregisterHotKey(handle, 3); Native.UnregisterHotKey(handle, 5);

            // Pelo mouse a ilha não recebe o foco: quem larga a edição e vai para outro app não a deixa presa na tela.
            win.OpenPage("home");
            await Task.Delay(1000);
            Named("Editar widgets")!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(3000);
            Say(Editing() && !win.IsActive, "pelo lápis a edição abre sem tomar o teclado e tolera o mouse fora");
            await Task.Delay(IslandWindow.EditAwayMs - 3000 + 1800);
            Say(win.CycleCollapsed, "abandonada, ela conclui e a ilha recolhe");

            s.PinIsland = true;
            win.OpenPage("home");
            await Task.Delay(1200);
            // Abrir e fechar o painel muda a altura da janela: um ponto aceso da barra não pode apagar nem por um quadro.
            var spot = win.NavSpot("home");
            var seen = new List<System.Drawing.Color>();
            bool watching = true;
            var watcher = Task.Run(() =>
            {
                using var dot = new System.Drawing.Bitmap(1, 1);
                using var g = System.Drawing.Graphics.FromImage(dot);
                while (watching)
                {
                    g.CopyFromScreen((int)spot.X, (int)spot.Y, 0, 0, new System.Drawing.Size(1, 1));
                    seen.Add(dot.GetPixel(0, 0));
                }
            });
            await Task.Delay(200);
            for (int i = 0; i < 3; i++) { win.ToggleHomeEdit(); await Task.Delay(700); }
            win.ToggleHomeEdit();
            await Task.Delay(700);
            watching = false;
            await watcher;
            int lost = seen.Count(c => Math.Abs(c.G - seen[0].G) > 24);
            Say(s.Look != IslandLook.SolidBlack || seen[0].G > 40 && lost == 0, $"abrir e fechar o painel não pisca a ilha: {lost} de {seen.Count} leituras (vale no preto sólido)");
            // Ilha solta perto do pé da tela: ela sobe para o painel caber, continua assim depois de um ajuste e volta no fim.
            var work = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            s.Anchor = IslandAnchor.Custom; s.CustomX = desk.Left + desk.Width / 2; s.CustomY = work.Bottom - 330;
            Settings.Apply(SettingsChange.Layout);
            await Task.Delay(600);
            double Top() { Native.GetWindowRect(handle, out var r); return r.Top; }
            double Foot() { var b = win.TrayBox(); return b.IsEmpty ? double.MaxValue : win.PointToScreen(b.BottomLeft).Y; }
            double rest = Top();
            win.ToggleHomeEdit();
            await Task.Delay(700);
            double foot = Foot();
            Settings.Apply(SettingsChange.Layout);
            await Task.Delay(300);
            Say(foot <= work.Bottom + 1 && Foot() <= work.Bottom + 1 && Top() < rest, $"no pé da tela a ilha sobe para o painel caber: {foot:0} e {Foot():0} de {work.Bottom}");
            win.ToggleHomeEdit();
            await Task.Delay(700);
            Say(Math.Abs(Top() - rest) < 2, "e volta ao lugar ao concluir");
            s.Anchor = IslandAnchor.TopCenter;
            Settings.Apply(SettingsChange.Layout);
            await Task.Delay(500);
            var brand = Named("Abrir configurações");
            Say(brand != null && brand.ToolTip is string, $"a engrenagem do topo tem dica: {brand?.ToolTip}");
            // Ponteiro de verdade em cima do ícone (volta para onde estava): a ilha nunca é ativada, e a dica precisa sair assim mesmo.
            var at = brand!.PointToScreen(new Point(brand.ActualWidth / 2, brand.ActualHeight / 2));
            System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)at.X - 3, (int)at.Y);
            await Task.Delay(60);
            System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)at.X, (int)at.Y);
            await Task.Delay(1600);
            bool tip = ToolTipService.GetIsEnabled(brand) && brand.IsMouseOver && PresentationSource.CurrentSources.OfType<HwndSource>()
                .Any(h => h.RootVisual is FrameworkElement { Parent: System.Windows.Controls.Primitives.Popup { Child: ToolTip { IsOpen: true } } });
            await Photo("3-dica");
            System.Windows.Forms.Cursor.Position = away;
            Say(tip, "parar o ponteiro na engrenagem mostra a dica");
            brand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(900);
            Say(Windows.OfType<SettingsWindow>().Any(w => w.IsVisible), "clicar na engrenagem abre as Configurações");
            Say(Buttons(win).All(b => System.Windows.Automation.AutomationProperties.GetName(b) != "Configurações"), "a barra lateral não tem mais a engrenagem");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { System.Windows.Forms.Cursor.Position = mouse; ExitHarness(code); }
    }
}
