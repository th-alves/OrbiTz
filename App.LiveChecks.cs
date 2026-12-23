using System.Diagnostics;
using System.Windows.Interop;

namespace OrbiTz;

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
            Title = "OrbiTz: janela de teste do vidro", Background = new SolidColorBrush(Color.FromRgb(230, 20, 20)),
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

    /// <summary>
    /// --home-edit: o que o Ctrl+Alt+E faz, na tela e com o teclado de verdade da janela: abre no Início em
    /// edição, Esc volta um passo por vez, clicar em outra janela encerra, e a marca do topo abre as Configurações.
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
            var other = new Window { Width = 420, Height = 240, Left = 40, Top = SystemParameters.PrimaryScreenHeight - 320, Title = "OrbiTz: outra janela", ShowInTaskbar = false };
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
            Say(brand != null && brand.ToolTip is string, $"a marca do topo tem dica: {brand?.ToolTip}");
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
            Say(tip, "parar o ponteiro na marca mostra a dica");
            brand.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(900);
            Say(Windows.OfType<SettingsWindow>().Any(w => w.IsVisible), "clicar na marca abre as Configurações");
            Say(Buttons(win).All(b => System.Windows.Automation.AutomationProperties.GetName(b) != "Configurações"), "a barra lateral não tem mais a engrenagem");
            code = ok ? 0 : 1;
        }
        catch (Exception e) { Log.Write(e); Console.WriteLine(e); }
        finally { System.Windows.Forms.Cursor.Position = mouse; ExitHarness(code); }
    }
}
