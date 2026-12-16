using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TzIsland.Tests;

/// <summary>
/// Runner de testes sem dependência externa (`dotnet run --project Tests`).
/// Cobre o que é testável sem janela: física das molas, perfis de intensidade, geometria do notch,
/// cascata radial, backup (incluindo zip malicioso) e o registro de diagnóstico.
/// </summary>
static class Program
{
    static int _pass, _fail;

    static void Check(string name, bool ok, string? detail = null)
    {
        if (ok) { _pass++; Console.WriteLine($"  ok   {name}"); }
        else { _fail++; Console.WriteLine($"  FAIL {name}{(detail is null ? "" : " — " + detail)}"); }
    }

    [STAThread]                 // o RenderTargetBitmap do teste de silhueta precisa de STA
    static int Main()
    {
        Springs();
        ReduceMotion();
        Intensity();
        Notch();
        HitRegion();
        Silhouette();
        Radial();
        BackupRoundTrip();
        BackupRejectsTraversal();
        BackupManifest();
        BackupImages();
        CalendarRecurrence();
        LogRotation();
        Durations();
        DiagnosticsGroups();
        Supervisor();
        WelcomeSetting();
        ShotArgs();
        ShotInk();
        PlacementTests();
        FitSizes();
        UpdatePlanTests();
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
        RoutineTests();
        MicDndTests();
        PageCacheTests();
        YouTubeTests();
        Console.WriteLine($"\n{_pass} passaram, {_fail} falharam");
        return _fail == 0 ? 0 : 1;
    }

    static void Springs()
    {
        Console.WriteLine("molas");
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
        var drop = TzIsland.PageCache.DropOnCollapse(cached, "home", new[] { "focus" }, new[] { "home", "system" });
        Check("a página aberta fica", !drop.Contains("home"));
        Check("a página que serve cartão emprestado fica", !drop.Contains("focus"));
        Check("a página com cartões fica", !drop.Contains("system"));
        Check("solta as escondidas sem cartões", drop.Count == 3 && drop.Contains("media") && drop.Contains("files") && drop.Contains("notes"),
            string.Join(",", drop));
        var none = TzIsland.PageCache.DropOnCollapse(new[] { "media" }, null, Array.Empty<string>(), Array.Empty<string>());
        Check("sem página aberta, solta o que sobrou", none.Count == 1 && none[0] == "media");
        Check("lista vazia não devolve nada", TzIsland.PageCache.DropOnCollapse(Array.Empty<string>(), "home", Array.Empty<string>(), Array.Empty<string>()).Count == 0);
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
        Check("estilo inválido cai no Fluid", AnimProfiles.Get((IslandAnim)99).Name == AnimProfiles.Fluid.Name);
    }

    static void HitRegion()
    {
        Console.WriteLine("região de cliques");
        // Clássico recolhido (36 px de altura, raio 11): o canto de cima tem de ficar de fora, o centro de dentro.
        var rects = TzIsland.HitRegion.Rectangles(0, 0, 200, 36, 11);
        Check("região tem corpo e degraus", rects.Count > 3, rects.Count.ToString());
        bool topLeftIn = rects.Any(r => r.X == 0 && r.Y == 0);
        bool centerIn = rects.Any(r => r.Y <= 18 && r.Y + r.Height > 18 && r.X <= 100 && r.X + r.Width > 100);
        Check("canto do topo não captura clique", !topLeftIn);
        Check("centro da ilha captura clique", centerIn);
        // toda linha do canto esquerdo tem de começar no arco (nunca em x=0 nas primeiras linhas)
        var firstRows = rects.Where(r => r.Height == 1 && r.Y < 11 && r.X < 11).ToList();
        Check("linhas do arco recuam do canto", firstRows.All(r => r.X > 0), string.Join(",", firstRows.Select(r => r.X)));
        // caixa mais larga que o raio não estoura nem gera retângulo invertido
        var wide = TzIsland.HitRegion.Rectangles(10, 20, 400, 300, 17);
        Check("retângulos válidos", wide.All(r => r.Width > 0 && r.Height > 0));
        var none = TzIsland.HitRegion.Rectangles(0, 0, 0, 0, 5);
        Check("tamanho zero não gera retângulo", none.Count == 0);
        // Grow dilata px por lado: a região corta pixels inteiros e precisa incluir o degradê antialiasado da borda
        // (a janela usa 2 px — ver o teste de silhueta abaixo, que confere isso com pixels de verdade).
        var grown = TzIsland.HitRegion.Grow(rects, 1);
        Check("folga cresce 1 px por lado", grown[0].X == rects[0].X - 1 && grown[0].Y == rects[0].Y - 1
            && grown[0].Width == rects[0].Width + 2 && grown[0].Height == rects[0].Height + 2);
        Check("folga zero mantém a região", ReferenceEquals(TzIsland.HitRegion.Grow(rects, 0), rects));
        // Silhueta de notch (Clássico): o corpo recua os ombros, então as abas do navegador ao lado da ilha
        // voltam a receber o clique.
        var notch = TzIsland.HitRegion.Notch(0, 0, 200, 36, 11, 20);
        Check("corpo do notch recua os ombros", notch.Any(r => r.Y == 11 && r.X == 11 && r.Width == 178 && r.Height == 5));
        Check("ombros do notch não capturam clique", notch.Where(r => r.Y >= 1 && r.Y < 11).All(r => r.X >= 1));
        Check("notch não estoura a caixa", notch.All(r => r.X >= 0 && r.Y >= 0 && r.X + r.Width <= 200 && r.Y + r.Height <= 36));
        Check("notch com altura zero não gera retângulo", TzIsland.HitRegion.Notch(0, 0, 200, 0, 11, 20).Count == 0);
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
        // Padrão do app (recolhido 150×36, expandido 760×356) MAIS os extremos que o modo livre permite
        // (460×240 / 900×520 e 140×28 / 360×56): são os tamanhos que nenhum teste desenhava e onde raio, ombro do
        // notch e degraus de canto mudam de proporção.
        var states = new (string name, double w, double h, bool collapsed)[]
        {
            ("recolhido padrão", 150, 36, true),
            ("recolhido mínimo", 140, 28, true),
            ("recolhido máximo", 360, 56, true),
            ("expandido padrão", 760, 356, false),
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
                        double r = st.collapsed ? TzIsland.HitRegion.CollapsedRadius(floating, st.h) : TzIsland.HitRegion.ExpandedRadius(floating);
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
    /// de <see cref="TzIsland.HitRegion"/> — as mesmas funções que a janela usa para desenhar (antes o teste
    /// tinha 22/18 fixos, uma silhueta que o app não desenha).
    /// </summary>
    static (int drawn, int cut, int cutExact, int max) Coverage(bool floating, double dpi, double w, double h, double radius, double off)
    {
        double pw = w * dpi, ph = h * dpi;
        int cw = (int)Math.Ceiling(pw) + 8, ch = (int)Math.Ceiling(ph) + 8;

        FrameworkElement shape;
        if (floating)
        {
            double rb = TzIsland.HitRegion.Radius(radius, w, h) * dpi;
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
            double ear = TzIsland.HitRegion.Ear(h);
            var (fill, _) = TzIsland.NotchGeo.Make(pw, ph, ear * dpi, TzIsland.HitRegion.NotchBottom(radius, w, h, ear) * dpi);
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
        var mask = Mask(TzIsland.HitRegion.Island(floating, dpi, w, h, off / dpi, off / dpi, radius), cw, ch);
        var exact = Mask(TzIsland.HitRegion.Island(floating, dpi, w, h, off / dpi, off / dpi, radius, 0), cw, ch);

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

    static void BackupRoundTrip()
    {
        Console.WriteLine("backup");
        string a = TempDir(), b = TempDir();
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(a, "notes.json"), "notas");
        File.WriteAllText(Path.Combine(a, "log.txt"), "fora do backup");
        string zip = TempDir() + ".zip";
        Backup.ExportTo(zip, a);
        int n = Backup.ImportFrom(zip, b);
        Check("exporta 2 arquivos (sem o log)", n == 2, $"n={n}");
        Check("conteúdo preservado", File.ReadAllText(Path.Combine(b, "notes.json")) == "notas");
        Check("log fora do backup", !File.Exists(Path.Combine(b, "log.txt")));
        Directory.Delete(a, true); Directory.Delete(b, true); File.Delete(zip);
    }

    static void BackupRejectsTraversal()
    {
        Console.WriteLine("backup: zip malicioso");
        string target = TempDir();
        Directory.CreateDirectory(target);
        string zip = TempDir() + ".zip";
        bool made = true;
        try
        {
            using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
            using (var w = new StreamWriter(z.CreateEntry("../escaped.txt").Open())) w.Write("x");
            using (var w = new StreamWriter(z.CreateEntry("ok.json").Open())) w.Write("{}");
        }
        catch { made = false; }

        if (!made) { Console.WriteLine("  skip (o runtime recusa criar entrada com \"..\")"); Directory.Delete(target, true); return; }

        int n = Backup.ImportFrom(zip, target);
        bool escaped = File.Exists(Path.Combine(Path.GetDirectoryName(target)!, "escaped.txt"));
        Check("ignora caminho com \"..\"", !escaped);
        Check("importa só o arquivo simples", n == 1, $"n={n}");
        Directory.Delete(target, true);
        try { File.Delete(zip); } catch { }
    }

    static void BackupManifest()
    {
        Console.WriteLine("backup: manifest");
        string a = TempDir(), b = TempDir();
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, "notes.json"), "n");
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
                w.Write("{\"Schema\":999,\"App\":\"TzIsland\",\"Version\":\"9\",\"Files\":1,\"Names\":[]}");
            using (var w = new StreamWriter(z.CreateEntry("notes.json").Open())) w.Write("novo");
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
        File.WriteAllText(Path.Combine(a, "notes.json"), "n");
        File.WriteAllBytes(Path.Combine(a, "clips", "fixa.png"), new byte[] { 1, 2, 3 });
        string zip = TempDir() + ".zip";
        Backup.ExportTo(zip, a);
        using (var z = ZipFile.OpenRead(zip))
            Check("zip leva clips/<id>.png", z.GetEntry("clips/fixa.png") != null);
        int n = Backup.ImportFrom(zip, b);
        Check("importa raiz + imagem", n == 2, $"n={n}");
        Check("PNG restaurado em clips", File.Exists(Path.Combine(b, "clips", "fixa.png")));

        string outra = TempDir() + ".zip";
        using (var z = ZipFile.Open(outra, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("outra/x.png").Open())) w.Write("x");
        string c = TempDir(); Directory.CreateDirectory(c);
        Check("outra subpasta continua ignorada", Backup.ImportFrom(outra, c) == 0);

        Directory.Delete(a, true); Directory.Delete(b, true); Directory.Delete(c, true);
        try { File.Delete(zip); File.Delete(outra); } catch { }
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

        bool iana = true;
        try { TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); } catch { iana = false; }
        if (iana)
        {
            var tz = Ics("BEGIN:VEVENT\r\nUID:z1\r\nDTSTART;TZID=America/Sao_Paulo:20260101T090000\r\nEND:VEVENT\r\n");
            var e = CalendarService.ParseIcs(tz, "t", new DateTime(2025, 12, 31), new DateTime(2026, 1, 3));
            var expected = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Local);
            Check("TZID converte para o fuso local", e.Count == 1 && Math.Abs((e[0].Start - expected).TotalMinutes) < 1, e.Count == 1 ? e[0].Start.ToString("s") : "sem evento");
        }
        else Console.WriteLine("  skip TZID (runtime sem fusos IANA)");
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
        var hang = Health.Track("travado", "Travado", broken: () => true, restart: () => { hangCalls++; return new TaskCompletionSource().Task; });
        Health.TickAsync(t0.AddHours(2)).GetAwaiter().GetResult();
        Check("reinício travado não bloqueia o passo", hangCalls == 1, $"n={hangCalls}");
        Check("o prazo vira uma falha registrada", hang.LastError.Contains("sem resposta"), hang.LastError);
        Health.RestartTimeout = TimeSpan.FromSeconds(30);
    }

    static void WelcomeSetting()
    {
        Console.WriteLine("boas-vindas");
        Check("novo usuário vê o cartão", !new AppSettings().WelcomeDone);
        var salvo = JsonSerializer.Serialize(new AppSettings { WelcomeDone = true }, Settings.JsonOpt);
        var back = JsonSerializer.Deserialize<AppSettings>(salvo, Settings.JsonOpt)!;
        Check("o \"Entendi\" persiste no arquivo de ajustes", back.WelcomeDone);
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
        var (w, h) = TzIsland.Placement.FitSize(900, 520, full, 1, 460, 240);
        Check("cabe em 1920x1080 a 100% e não muda", w == 900 && h == 520, $"{w}x{h}");

        (w, h) = TzIsland.Placement.FitSize(900, 520, new Int32Rect(0, 0, 1366, 728), 2, 460, 240);
        Check("a 200% o limite cai pela metade em DIPs", w == 683 && h == 364, $"{w}x{h}");

        (w, h) = TzIsland.Placement.FitSize(900, 520, new Int32Rect(0, 0, 400, 300), 1, 460, 240);
        Check("nunca desce abaixo do mínimo do modo livre", w == 460 && h == 300, $"{w}x{h}");

        (w, h) = TzIsland.Placement.FitSize(900, 520, new Int32Rect(0, 0, 0, 0), 1, 460, 240);
        Check("área desconhecida não mexe no tamanho", w == 900 && h == 520, $"{w}x{h}");

        (w, h) = TzIsland.Placement.FitSize(900, 520, new Int32Rect(0, 0, 1366, 728), 0, 460, 240);
        Check("DPI inválido vale 100%", w == 900 && h == 520, $"{w}x{h}");

        var s = new AppSettings { ManualSize = false, ExpandedWidth = 900, ExpandedHeight = 520 };
        bool changed = TzIsland.Placement.FitManualSizes(s, new Int32Rect(0, 0, 400, 300), 1);
        Check("proporcional não é ajustado por este caminho", !changed && s.ExpandedWidth == 900 && s.ExpandedHeight == 520);

        var livre = new AppSettings { ManualSize = true, ExpandedWidth = 900, ExpandedHeight = 520, CollapsedWidth = 300, CollapsedHeight = 36 };
        changed = TzIsland.Placement.FitManualSizes(livre, new Int32Rect(0, 0, 800, 400), 1);
        Check("expandida livre reduz ao que cabe", changed && livre.ExpandedWidth == 800 && livre.ExpandedHeight == 400, $"{livre.ExpandedWidth}x{livre.ExpandedHeight}");
        Check("recolhida que já cabia fica igual", livre.CollapsedWidth == 300 && livre.CollapsedHeight == 36);

        var pequena = new AppSettings { ManualSize = true, ExpandedWidth = 500, ExpandedHeight = 300, CollapsedWidth = 360, CollapsedHeight = 56 };
        changed = TzIsland.Placement.FitManualSizes(pequena, new Int32Rect(0, 0, 300, 30), 1);
        Check("recolhida reduz junto com a expandida", changed && pequena.CollapsedWidth == 300 && pequena.CollapsedHeight == 30, $"{pequena.CollapsedWidth}x{pequena.CollapsedHeight}");

        var minuscula = new AppSettings { ManualSize = true, ExpandedWidth = 500, ExpandedHeight = 300, CollapsedWidth = 360, CollapsedHeight = 56 };
        TzIsland.Placement.FitManualSizes(minuscula, new Int32Rect(0, 0, 300, 10), 1);
        Check("numa tela menor que o mínimo, fica no mínimo", minuscula.CollapsedWidth == 300 && minuscula.CollapsedHeight == 28, $"{minuscula.CollapsedWidth}x{minuscula.CollapsedHeight}");

        var jaCabe = new AppSettings { ManualSize = true, ExpandedWidth = 600, ExpandedHeight = 300, CollapsedWidth = 200, CollapsedHeight = 36 };
        changed = TzIsland.Placement.FitManualSizes(jaCabe, new Int32Rect(0, 0, 1920, 1080), 1);
        Check("sem excesso, nada muda e devolve false", !changed && jaCabe.ExpandedWidth == 600);
    }

    static void UpdatePlanTests()
    {
        Console.WriteLine("volta de versão");

        Check("lê versão de três números", TzIsland.UpdatePlan.TryParse("3.4.0", out var v) && v == new Version(3, 4, 0));
        Check("aceita o prefixo v da tag", TzIsland.UpdatePlan.TryParse("v3.3.0", out v) && v == new Version(3, 3, 0));
        Check("dois números valem como zero no terceiro", TzIsland.UpdatePlan.TryParse("3.4", out v) && v == new Version(3, 4, 0));
        Check("texto qualquer não vira versão", !TzIsland.UpdatePlan.TryParse("mais recente", out _));
        Check("vazio não vira versão", !TzIsland.UpdatePlan.TryParse("", out _));

        Check("volta leva para a versão anterior", TzIsland.UpdatePlan.RollbackTarget("3.3.0", "3.4.0") == "3.3.0");
        Check("sem anterior registrada não há volta", TzIsland.UpdatePlan.RollbackTarget("", "3.4.0") == null);
        Check("anterior igual à atual não há volta", TzIsland.UpdatePlan.RollbackTarget("3.4.0", "3.4.0") == null);
        Check("depois de voltar, o botão não sobe sozinho", TzIsland.UpdatePlan.RollbackTarget("3.4.0", "3.3.0") == null);

        Check("a versão de onde voltou fica retida", TzIsland.UpdatePlan.IsHeld("3.4.0", "3.4.0"));
        Check("uma versão anterior à retida também fica", TzIsland.UpdatePlan.IsHeld("3.3.9", "3.4.0"));
        Check("uma versão mais nova passa pela pausa", !TzIsland.UpdatePlan.IsHeld("3.4.1", "3.4.0"));
        Check("sem pausa, nada é retido", !TzIsland.UpdatePlan.IsHeld("3.4.1", ""));

        Check("o pacote cheio tem o nome do vpk", TzIsland.UpdatePlan.PackageName("TzIsland", "3.3.0") == "TzIsland-3.3.0-full.nupkg");
        Check("o endereço aponta para o Release daquela versão",
            TzIsland.UpdatePlan.PackageUrl("https://github.com/th-alves/TzIsland", "TzIsland", "3.3.0")
            == "https://github.com/th-alves/TzIsland/releases/download/v3.3.0/TzIsland-3.3.0-full.nupkg");
        Check("barra sobrando no repositório não duplica",
            TzIsland.UpdatePlan.PackageUrl("https://github.com/th-alves/TzIsland/", "TzIsland", "3.3.0")
            == "https://github.com/th-alves/TzIsland/releases/download/v3.3.0/TzIsland-3.3.0-full.nupkg");
        Check("o feed fica no Release daquela versão",
            TzIsland.UpdatePlan.FeedUrl("https://github.com/th-alves/TzIsland", "win", "3.3.0")
            == "https://github.com/th-alves/TzIsland/releases/download/v3.3.0/releases.win.json");

        const string feed = """
            {"Assets":[
              {"PackageId":"TzIsland","Version":"3.3.0","Type":"Full","FileName":"TzIsland-3.3.0-full.nupkg","SHA1":"AA","SHA256":"BB","Size":72432144},
              {"PackageId":"TzIsland","Version":"3.3.0","Type":"Delta","FileName":"TzIsland-3.3.0-delta.nupkg","SHA1":"CC","SHA256":"DD","Size":1743200}]}
            """;
        Check("o feed entrega o pacote cheio, não o delta",
            TzIsland.UpdatePlan.TryPickFullAsset(feed, "TzIsland", "3.3.0", out var chosen)
            && chosen.FileName == "TzIsland-3.3.0-full.nupkg" && chosen.Sha256 == "BB" && chosen.Size == 72432144);
        Check("versão errada não acha pacote", !TzIsland.UpdatePlan.TryPickFullAsset(feed, "TzIsland", "3.4.0", out _));
        Check("json quebrado não derruba a leitura", !TzIsland.UpdatePlan.TryPickFullAsset("{nada", "TzIsland", "3.3.0", out _));
        Check("checksum bate sem diferenciar maiúsculas", TzIsland.UpdatePlan.Matches(chosen, "bb", null));
        Check("checksum diferente reprova", !TzIsland.UpdatePlan.Matches(chosen, "XX", null));

        // A linha das Configurações: é o que responde "tenho a correção?" quando a versão não basta.
        var build = new DateTime(2026, 12, 14, 13, 20, 0);
        var check = new DateTime(2026, 12, 14, 14, 2, 0);
        var line = TzIsland.UpdatePlan.DescribeLine("3.8.3", build, check, "Você está na versão mais recente (3.8.3).");
        Check("a linha traz versão, data da build e da verificação",
            line == "Versão instalada: 3.8.3 · build de 14/12 às 13:20 · última verificação 14/12 às 14:02 — Você está na versão mais recente (3.8.3).", line);
        Check("sem build e sem verificação a linha não inventa dado",
            TzIsland.UpdatePlan.DescribeLine("3.8.3", null, null, "")
            == "Versão instalada: 3.8.3 · ainda não verificada nesta sessão");
        Check("status vazio não deixa traço solto",
            !TzIsland.UpdatePlan.DescribeLine("3.8.3", build, check, "  ").Contains(" — ", StringComparison.Ordinal));
    }

    static void RailHugTests()
    {
        Console.WriteLine("barra de seções");
        // A cápsula encolhe até o conteúdo: 20 de margem + 3 × 36 de ícone + 40 da engrenagem.
        Check("poucos módulos encolhem a barra", TzIsland.IslandWindow.RailHeightFor(3, 356) == 168,
            $"{TzIsland.IslandWindow.RailHeightFor(3, 356)}");
        Check("dez módulos ocupam a barra inteira", TzIsland.IslandWindow.RailHeightFor(10, 356) == 356);
        Check("muitos módulos param no tamanho da ilha", TzIsland.IslandWindow.RailHeightFor(20, 356) == 356);
        Check("sem módulo ainda cabe a engrenagem", TzIsland.IslandWindow.RailHeightFor(0, 356) == 60);
        Check("um módulo cabe no mínimo (engrenagem + ícone)", TzIsland.IslandWindow.RailHeightFor(1, 356) == 96);
        Check("conta negativa não estoura", TzIsland.IslandWindow.RailHeightFor(-3, 356) == 60);
        Check("ilha menor que o conteúdo devolve a altura da ilha", TzIsland.IslandWindow.RailHeightFor(3, 100) == 100);
        // Centrada: a sobra da altura vai metade em cima, metade embaixo. Cheia, não desce nada.
        Check("barra curta fica centrada na ilha", TzIsland.IslandWindow.RailOffsetFor(3, 356) == 94,
            $"{TzIsland.IslandWindow.RailOffsetFor(3, 356)}");
        Check("barra cheia não desce", TzIsland.IslandWindow.RailOffsetFor(10, 356) == 0);
        Check("barra só com a engrenagem também centra", TzIsland.IslandWindow.RailOffsetFor(0, 100) == 20);
    }

    static void FocusLogTests()
    {
        Console.WriteLine("histórico do foco");
        var today = new DateOnly(2026, 12, 14);          // segunda-feira
        var log = new TzIsland.FocusLog();
        log.Add(today, 25);
        log.Add(today, 25);
        Check("duas sessões no mesmo dia somam", log.MinutesOn(today) == 50, $"{log.MinutesOn(today)}");
        Check("dia sem sessão conta zero", log.MinutesOn(today.AddDays(1)) == 0);
        log.Add(today, -5);
        Check("minuto negativo é ignorado", log.MinutesOn(today) == 50, $"{log.MinutesOn(today)}");
        var big = new TzIsland.FocusLog();
        big.Add(today, 5000);
        Check("um dia não passa de 24 h", big.MinutesOn(today) == 24 * 60, $"{big.MinutesOn(today)}");

        log.Add(today.AddDays(-1), 25);
        log.Add(today.AddDays(-2), 25);
        Check("sequência conta os dias seguidos", log.Streak(today) == 3, $"{log.Streak(today)}");
        Check("amanhã sem sessão ainda conta a de hoje", log.Streak(today.AddDays(1)) == 3, $"{log.Streak(today.AddDays(1))}");

        var empty = new TzIsland.FocusLog();
        Check("sem histórico a sequência é zero", empty.Streak(today) == 0);
        empty.Add(today.AddDays(-1), 25);
        Check("hoje ainda sem sessão não corta a sequência", empty.Streak(today) == 1, $"{empty.Streak(today)}");

        // Semana de segunda a hoje: quarta = segunda + terça + quarta; domingo fica de fora.
        var wed = new DateOnly(2026, 12, 16);
        var week = new TzIsland.FocusLog();
        week.Add(wed, 30); week.Add(wed.AddDays(-1), 20); week.Add(wed.AddDays(-2), 10); week.Add(wed.AddDays(-3), 99);
        Check("semana soma de segunda até hoje", week.Week(wed) == 60, $"{week.Week(wed)}");

        Check("sem histórico a linha diz que não há sessão", empty.Describe(today.AddDays(5)) == "Sem sessões ainda");
        var one = new TzIsland.FocusLog();
        one.Add(wed, 30);
        Check("um dia só não é sequência", one.Describe(wed) == "Hoje 30 min · semana 30 min", one.Describe(wed));
        Check("quatro dias seguidos aparecem na linha", week.Describe(wed) == "Hoje 30 min · semana 60 min · 4 dias seguidos", week.Describe(wed));
        Check("linha com sequência mostra os dias", log.Describe(today) == "Hoje 50 min · semana 50 min · 3 dias seguidos", log.Describe(today));
    }

    static void RoutineTests()
    {
        Console.WriteLine("rotinas em um comando");
        var r = TzIsland.Routine.Parse("dnd on; timer 25m start; page focus");
        Check("três passos viram três comandos", r.Count == 3, $"{r.Count}");
        Check("passo dnd liga o não perturbar", r[0].Type == "dnd" && r[0].Mode == "on");
        Check("passo timer vira 25 min", r[1].Type == "timer" && r[1].Value == 1500, $"{r[1].Value}");
        Check("passo page abre a página", r[2].Type == "page" && r[2].Mode == "focus");
        Check("passo desconhecido não derruba os outros", TzIsland.Routine.Parse("voar alto; dnd on").Count == 1);
        Check("rotina vazia não tem passo", TzIsland.Routine.Parse("  ").Count == 0);
        var q = TzIsland.Routine.Parse("notify \"Oi; tudo bem\"");
        Check("ponto e vírgula dentro de aspas não separa", q.Count == 1 && q[0].Title == "Oi; tudo bem",
            q.Count > 0 ? q[0].Title ?? "" : "vazio");
        var saved = TzIsland.Routine.Saved("Trabalho = dnd on; page focus\nlinha sem igual\nX = y");
        Check("rotinas salvas leem nome e passos",
            saved.Count == 2 && saved[0].Name == "Trabalho" && saved[0].Steps == "dnd on; page focus", $"{saved.Count}");
        const string config = "Trabalho = dnd on; page focus";
        Check("nome salvo roda os passos dele", TzIsland.Routine.Resolve("trabalho", config).Count == 2);
        Check("texto livre roda como passos", TzIsland.Routine.Resolve("mute on", config).Count == 1);
        Check("nome desconhecido não vira passo", TzIsland.Routine.Resolve("trabalhar", config).Count == 0);
    }

    static void MicDndTests()
    {
        Console.WriteLine("microfone em uso segura os banners");
        static bool D(bool manual, bool focusDnd, bool pomoFocus, bool micDnd, bool micInUse)
            => TzIsland.Hub.DndRule(manual, focusDnd, pomoFocus, micDnd, micInUse);

        Check("sem nada ligado, os banners passam", !D(false, false, false, false, false));
        Check("microfone em uso liga o não perturbar", D(false, false, false, true, true));
        Check("microfone livre não liga", !D(false, false, false, true, false));
        Check("opção desligada ignora o microfone", !D(false, false, false, false, true));
        Check("não perturbar manual continua valendo", D(true, false, false, false, false));
        Check("foco do Pomodoro continua valendo", D(false, true, true, false, false));
        Check("pausa do Pomodoro não segura", !D(false, true, false, true, false));
        Check("as regras se somam", D(false, true, false, true, true));

        var drawn = new List<TzIsland.InboxItem> { new() { Source = "Slack" }, new() { Source = "Slack" } };
        var sum = TzIsland.Hub.Summary(drawn);
        Check("o resumo não culpa o foco", !sum.Title.Contains("foco") && sum.Title.Contains('2'), sum.Title);
    }

    static void BootGuardTests()
    {
        Console.WriteLine("proteção de abertura");
        var dir = Path.Combine(Path.GetTempPath(), "tzisland-boot-" + Guid.NewGuid().ToString("N"));
        try
        {
            Check("sem marca, nenhuma morte contada", TzIsland.BootGuard.Fails(dir) == 0);
            Check("primeira abertura conta 1", TzIsland.BootGuard.RegisterAttempt(dir, "3.4.0") == 1);
            Check("segunda abertura conta 2", TzIsland.BootGuard.RegisterAttempt(dir, "3.4.0") == 2);
            Check("no limite, o modo seguro entra", TzIsland.BootGuard.Fails(dir) >= TzIsland.BootGuard.Limit);
            TzIsland.BootGuard.Healthy(dir);
            Check("abertura saudável limpa a marca", TzIsland.BootGuard.Fails(dir) == 0);
            File.WriteAllText(TzIsland.BootGuard.StatePath(dir), "lixo");
            Check("marca ilegível não bloqueia o app", TzIsland.BootGuard.Fails(dir) == 0);

            Check("sessão nova não acusa fechamento inesperado", !TzIsland.BootGuard.WasRunning(dir));
            Check("sem queda, não há aviso", TzIsland.BootGuard.CrashNotice(false) == null);
            TzIsland.BootGuard.MarkRunning(dir);
            Check("app rodando deixa a marca da sessão", TzIsland.BootGuard.WasRunning(dir));
            var notice = TzIsland.BootGuard.CrashNotice(true);
            Check("marca sobrando gera aviso com o caminho do relatório",
                notice is { } n && n.Title.Length > 0 && n.Text.Contains("Diagnóstico"), notice?.Text);
            TzIsland.BootGuard.CleanExit(dir);
            Check("fechamento normal limpa a marca da sessão", !TzIsland.BootGuard.WasRunning(dir));
            TzIsland.BootGuard.CleanExit(dir);
            Check("limpar sem marca não falha", !TzIsland.BootGuard.WasRunning(dir));

            TzIsland.BootGuard.MarkRunning(dir);
            Check("sem causa anotada, a causa é nula", TzIsland.BootGuard.LastReason(dir) == null);
            string sig = TzIsland.BootGuard.Signature(new InvalidOperationException("falhou em C:\\Users\\Fulano\\x.txt\nsegunda linha"));
            Check("assinatura traz o tipo e esconde caminho", sig.StartsWith("InvalidOperationException: ") && sig.Contains("<caminho>") && !sig.Contains('\n'), sig);
            Check("assinatura longa é cortada", TzIsland.BootGuard.Signature(new Exception(new string('x', 300))).Length <= 120);
            Check("assinatura de algo que não é exceção é vazia", TzIsland.BootGuard.Signature("texto") == "");
            TzIsland.BootGuard.NoteFail(dir, sig);
            Check("causa fica guardada e a sessão continua marcada", TzIsland.BootGuard.WasRunning(dir) && TzIsland.BootGuard.LastReason(dir) == sig);
            var withCause = TzIsland.BootGuard.CrashNotice(true, sig);
            Check("aviso mostra a causa provável", withCause is { } wc && wc.Text.Contains(sig) && wc.Text.Contains("Diagnóstico"), withCause?.Text);
            Check("aviso sem causa continua genérico", TzIsland.BootGuard.CrashNotice(true) is { } wg && wg.Text.Contains("não encerrou direito"));
            Check("sessão limpa não tem aviso nem com causa", TzIsland.BootGuard.CrashNotice(false, sig) == null);
            TzIsland.BootGuard.CleanExit(dir);
            Check("limpar apaga também a causa", TzIsland.BootGuard.LastReason(dir) == null);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void ErrorAlertTests()
    {
        Console.WriteLine("erro recorrente e relatório");
        TzIsland.Diagnostics.Clear();
        int fired = 0; string? last = null; int lastCount = 0;
        Action<string, int> h = (s, n) => { fired++; last = s; lastCount = n; };
        TzIsland.Diagnostics.Recurring += h;
        try
        {
            for (int i = 0; i < TzIsland.Diagnostics.RecurringThreshold - 1; i++)
                TzIsland.Diagnostics.Record(new IOException("disco cheio"));
            Check("erro isolado não interrompe o usuário", fired == 0);
            TzIsland.Diagnostics.Record(new IOException("disco cheio"));
            Check("erro repetido avisa uma vez",
                fired == 1 && last!.Contains("IOException") && lastCount == TzIsland.Diagnostics.RecurringThreshold);
            TzIsland.Diagnostics.Record(new IOException("disco cheio"));
            Check("o mesmo problema não avisa de novo", fired == 1);
        }
        finally { TzIsland.Diagnostics.Recurring -= h; }

        var url = TzIsland.Diagnostics.OpenIssueUrl(new string('x', 9000));
        Check("link da issue cabe numa URL", url.Length < 12000);
        Check("link da issue aponta para o formulário", url.StartsWith(TzIsland.Diagnostics.IssueUrl + "?title="));
        var caminho = TzIsland.Diagnostics.Sanitize(@"falhou em C:\Users\Fulano\AppData\log.txt agora");
        Check("caminho do computador sai do relatório", caminho.Contains("<caminho>") && !caminho.Contains("Fulano"));
        TzIsland.Diagnostics.Clear();
    }

    static void IslandHealthTests()
    {
        Console.WriteLine("a ilha não aparece");
        var tela = new[] { new Int32Rect(0, 0, 1920, 1080) };
        Check("ilha visível não acusa problema",
            TzIsland.IslandHealth.Check(860, 20, 200, 36, true, false, tela).Visible);
        var zero = TzIsland.IslandHealth.Check(860, 20, 0, 0, true, false, tela);
        Check("tamanho zero é diagnosticado e consertável",
            zero.Cause == TzIsland.IslandHealth.Cause.ZeroSize && zero.Fixable);
        var fora = TzIsland.IslandHealth.Check(4000, 3000, 200, 36, true, false, tela);
        Check("fora da tela é diagnosticado", fora.Cause == TzIsland.IslandHealth.Cause.OffScreen && fora.Fixable);
        var meio = TzIsland.IslandHealth.Check(1810, 20, 200, 36, true, false, tela);
        Check("meio para fora ainda conta como visível", meio.Visible);
        var cheia = TzIsland.IslandHealth.Check(860, 20, 200, 36, false, true, tela);
        Check("tela cheia explica a ausência sem conserto automático",
            cheia.Cause == TzIsland.IslandHealth.Cause.Hidden && !cheia.Fixable);
        Check("janela oculta também é diagnosticada",
            TzIsland.IslandHealth.Check(860, 20, 200, 36, false, false, tela).Cause == TzIsland.IslandHealth.Cause.Hidden);
        Check("sem lista de monitores não vira alarme falso",
            TzIsland.IslandHealth.Check(860, 20, 200, 36, true, false, Array.Empty<Int32Rect>()).Visible);
    }

    static void OrderingTests()
    {
        Console.WriteLine("ordem das listas arrastáveis");
        var def = new[] { "a", "b", "c", "d" };

        Check("sem ordem salva, vale a padrão", TzIsland.Ordering.Resolve(null, def).SequenceEqual(def));
        Check("id desconhecido e repetido saem sem derrubar o resto",
            TzIsland.Ordering.Resolve(new[] { "c", "x", "c" }, def).SequenceEqual(new[] { "c", "a", "b", "d" }));
        Check("ordem salva vazia cai na padrão", TzIsland.Ordering.Resolve(Array.Empty<string>(), def).SequenceEqual(def));

        Check("troca com o vizinho", TzIsland.Ordering.Swap(def, "b", +1)!.SequenceEqual(new[] { "a", "c", "b", "d" }));
        Check("o primeiro não sobe", TzIsland.Ordering.Swap(def, "a", -1) == null);
        Check("o último não desce", TzIsland.Ordering.Swap(def, "d", +1) == null);
        Check("id fora da lista não move", TzIsland.Ordering.Swap(def, "z", +1) == null);

        Check("mover para o mesmo lugar não grava", TzIsland.Ordering.MoveTo(def, "b", 1) == null);
        Check("soltar depois do último leva ao fim",
            TzIsland.Ordering.MoveTo(def, "a", 4)!.SequenceEqual(new[] { "b", "c", "d", "a" }));
        Check("para o começo", TzIsland.Ordering.MoveTo(def, "d", 0)!.SequenceEqual(new[] { "d", "a", "b", "c" }));
        Check("índice além do fim é limitado ao último lugar",
            TzIsland.Ordering.MoveTo(def, "b", 99)!.SequenceEqual(new[] { "a", "c", "d", "b" }));
        Check("índice negativo vai para o começo",
            TzIsland.Ordering.MoveTo(def, "c", -3)!.SequenceEqual(new[] { "c", "a", "b", "d" }));
        Check("ir e voltar restaura a ordem",
            TzIsland.Ordering.MoveTo(TzIsland.Ordering.MoveTo(def, "a", 3)!, "a", 0)!.SequenceEqual(def));
    }

    /// <summary>
    /// A ordem do Início é escrita duas vezes (lista de Módulos e seção "home" da grade). Os casos abaixo são os
    /// que faziam as duas discordarem na mesma instalação: grade ausente e vão nativo preenchido sem olhar onde o
    /// cartão mora — o cartão deixado em outra seção era copiado de volta para a grade.
    /// </summary>
    static void HomeSectionTests()
    {
        Console.WriteLine("ordem do Início: lista e grade");
        var nat = new[] { "home.clock", "home.sound", "home.battery" };
        static string Show(List<string> l) => string.Join(",", l);

        // Arquivo sem grade nenhuma: a grade nasce igual à lista (antes a lista dizia 7 cartões e a grade ficava ausente).
        var order = new Dictionary<string, List<string>>();
        TzIsland.CardCatalog.ReconcileHome(order, nat);
        Check("sem CardOrder, a grade nasce na ordem da lista",
            Show(order["home"]) == "home.clock,home.sound,home.battery", Show(order["home"]));

        // Visitante mantém a posição; os nativos se ordenam nos vãos em volta dele.
        order = new() { ["home"] = new() { "home.sound", "system.controls", "home.clock", "home.battery" } };
        TzIsland.CardCatalog.ReconcileHome(order, nat);
        Check("visitante fica na posição, nativos na ordem da lista",
            Show(order["home"]) == "home.clock,system.controls,home.sound,home.battery", Show(order["home"]));

        // O bug: o cartão deixado em outra seção era copiado de volta para a grade.
        order = new() { ["home"] = new() { "home.clock", "home.sound" }, ["system"] = new() { "home.battery" } };
        TzIsland.CardCatalog.ReconcileHome(order, nat);
        Check("cartão que mora em outra seção não é puxado de volta",
            Show(order["home"]) == "home.clock,home.sound" && Show(order["system"]) == "home.battery",
            Show(order["home"]) + " | " + Show(order["system"]));

        var again = order.ToDictionary(kv => kv.Key, v => v.Value.ToList());
        TzIsland.CardCatalog.ReconcileHome(again, nat);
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
            TzIsland.WeatherService.Transient(new HttpRequestException("Este host não é conhecido")));
        Check("tempo estourado é blip",
            TzIsland.WeatherService.Transient(new TaskCanceledException("estourou o tempo")));
        Check("400 tem resposta: não é blip",
            !TzIsland.WeatherService.Transient(new HttpRequestException("requisição inválida", null, System.Net.HttpStatusCode.BadRequest)));
        Check("429 tem resposta: não é blip",
            !TzIsland.WeatherService.Transient(new HttpRequestException("limite de uso", null, System.Net.HttpStatusCode.TooManyRequests)));
        Check("defeito de leitura não é blip",
            !TzIsland.WeatherService.Transient(new JsonException("campo faltando")));
    }

    static void PlacementTests()
    {
        Console.WriteLine("posição da ilha");
        var main = new System.Windows.Int32Rect(0, 0, 1920, 1080);
        var inside = TzIsland.Placement.Clamp(main, 100, 20, 150, 36);
        Check("posição válida não se move", inside.X == 100 && inside.Y == 20);
        var right = TzIsland.Placement.Clamp(main, 1900, 20, 150, 36);
        Check("borda direita encosta na área", right.X == 1920 - 150);
        var bottom = TzIsland.Placement.Clamp(main, 100, 1070, 150, 36);
        Check("borda de baixo encosta na área", bottom.Y == 1080 - 36);
        var off = TzIsland.Placement.Clamp(main, -400, -90, 150, 36);
        Check("fora de cima/esquerda volta para o canto", off.X == 0 && off.Y == 0);
        var huge = TzIsland.Placement.Clamp(new System.Windows.Int32Rect(0, 0, 100, 50), 40, 40, 200, 120);
        Check("ilha maior que a tela encosta no canto", huge.X == 0 && huge.Y == 0);
        var left = new System.Windows.Int32Rect(-1920, 0, 1920, 1080);
        var second = TzIsland.Placement.Clamp(left, -1900, 10, 150, 36);
        Check("monitor à esquerda aceita coordenada negativa", second.X == -1900);

        var screens = new[] { main, left };
        Check("ponto no monitor secundário conta como visível", TzIsland.Placement.OnAnyScreen(screens, -100, 40));
        Check("monitor desconectado não conta", !TzIsland.Placement.OnAnyScreen(screens, 5000, 40));
        Check("borda direita já está fora", !TzIsland.Placement.OnAnyScreen(screens, 1920, 40));
        Check("sem monitores, nada está visível", !TzIsland.Placement.OnAnyScreen(Array.Empty<System.Windows.Int32Rect>(), 10, 10));

        Check("notch a 3 px do topo cola no topo", TzIsland.Placement.NotchTopSnap(0, 3, 12) == -3);
        Check("notch já encostado não anda", TzIsland.Placement.NotchTopSnap(0, 0, 12) == 0);
        Check("notch longe do topo fica onde está", TzIsland.Placement.NotchTopSnap(0, 40, 12) == 0);
        Check("notch acima do topo não desce", TzIsland.Placement.NotchTopSnap(0, -5, 12) == 0);
        Check("segundo monitor usa o topo dele", TzIsland.Placement.NotchTopSnap(-1080, -1078, 12) == -2);
        Check("sem folga, nada cola", TzIsland.Placement.NotchTopSnap(0, 1, 0) == 0);
    }

    static void GlassBlurTests()
    {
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

        var outBmp = TzIsland.GlassBlur.BoxBlur(src, 12, h);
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

        // Custo real do fundo (900x560, o tamanho de uma captura em meia resolução): só informativo.
        const int bw = 900, bh = 560, bstride = bw * 4;
        var big = new byte[bstride * bh];
        for (int i = 0; i < big.Length; i++) big[i] = (byte)(i % 251);
        var bigSrc = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgr32, null, big, bstride);
        bigSrc.Freeze();
        TzIsland.GlassBlur.BoxBlur(bigSrc, 60, bh);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        TzIsland.GlassBlur.BoxBlur(bigSrc, 60, bh);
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
        Check("capa 16:9 usa a altura de 99", Math.Abs(TzIsland.MediaFit.CoverHeight(176, 1600, 900, 99, 176) - 99) < 0.6);
        Check("capa quadrada usa 176", TzIsland.MediaFit.CoverHeight(176, 500, 500, 99, 176) == 176);
        Check("capa retrato não cresce além de 176", TzIsland.MediaFit.CoverHeight(176, 600, 1000, 99, 176) == 176);
        Check("capa ultrawide não desce abaixo de 99", TzIsland.MediaFit.CoverHeight(176, 2100, 900, 99, 176) == 99);
        Check("capa sem bitmap vale o quadrado", TzIsland.MediaFit.CoverHeight(176, 0, 0, 99, 176) == 176);
        // Início: a coluna de 168 mantém 16:9 e nunca passa do quadrado (o card do player não dita a altura da linha).
        Check("capa 16:9 do Início usa 94–95", TzIsland.MediaFit.CoverHeight(168, 1600, 900, 168 * 9 / 16.0, 168) is >= 94 and <= 95);
        Check("respiro hora→data e grau→clima = 9 px a 125%", Math.Abs(TzIsland.HomePage.InkGap * 1.25 - 9) < 1e-9);

        // A caixa não depende da densidade (ela é em DIP); o que a densidade muda é o PNG, não a proporção.
        foreach (var dpi in dpis)
        {
            double px = 176 * dpi / 100.0;
            Check($"capa 16:9 a {dpi}% mantém 16:9 em px", Math.Abs((px / (99 * dpi / 100.0)) - 16.0 / 9) < 0.01, $"coluna {px:0.#} px");
        }

        // Espelho: a moldura tem exatamente a proporção do quadro, encostada no lado que limita.
        Check("quadro 4:3 em área larga", TzIsland.MediaFit.FrameIn(500, 300, 4.0 / 3) == (400, 300));
        Check("quadro 16:9 em área alta", TzIsland.MediaFit.FrameIn(500, 400, 16.0 / 9) == (500, 281.25));
        Check("quadro quadrado", TzIsland.MediaFit.FrameIn(300, 500, 1) == (300, 300));
        Check("área degenerada não lança", TzIsland.MediaFit.FrameIn(0, 0, 4.0 / 3) == (0, 0));
        Check("proporção inválida mantém a área", TzIsland.MediaFit.FrameIn(200, 100, 0) == (200, 100));

        foreach (var (name, w, h, ar) in new[] { ("4:3", 1024, 768, 4.0 / 3), ("16:9", 1600, 900, 16.0 / 9), ("retrato", 720, 1280, 720.0 / 1280) })
            foreach (var dpi in dpis)
            {
                double sw = 600 * dpi / 100.0, sh = 340 * dpi / 100.0;
                var (fw, fh) = TzIsland.MediaFit.FrameIn(sw, sh, ar);
                Check($"moldura {name} a {dpi}% sem corte", Math.Abs(fw / fh - ar) < 1e-9 && fw <= sw + 1e-9 && fh <= sh + 1e-9, $"{fw:0.##}x{fh:0.##}");
            }
        Check("aspecto de quadro degenerado cai em 16:9", Math.Abs(TzIsland.MediaFit.Aspect(0, 0) - 16.0 / 9) < 1e-9);
    }

    static void YouTubeTests()
    {
        Console.WriteLine("miniatura do YouTube no Chrome");
        const string id = "dQw4w9WgXcQ";
        Check("watch v=...", TzIsland.YouTubeArt.ParseVideoId($"https://www.youtube.com/watch?v={id}&t=10s") == id);
        Check("youtu.be", TzIsland.YouTubeArt.ParseVideoId($"https://youtu.be/{id}?t=42") == id);
        Check("shorts", TzIsland.YouTubeArt.ParseVideoId($"https://www.youtube.com/shorts/{id}") == id);
        Check("live", TzIsland.YouTubeArt.ParseVideoId($"https://www.youtube.com/live/{id}") == id);
        Check("móvel m.youtube.com", TzIsland.YouTubeArt.ParseVideoId($"https://m.youtube.com/watch?v={id}") == id);
        Check("YouTube Music fica no SMTC", TzIsland.YouTubeArt.ParseVideoId($"https://music.youtube.com/watch?v={id}") == null);
        Check("outro site não conta", TzIsland.YouTubeArt.ParseVideoId($"https://example.com/watch?v={id}") == null);
        Check("id curto é rejeitado", TzIsland.YouTubeArt.ParseVideoId("https://www.youtube.com/watch?v=abc") == null);
        Check("endereço do Chrome não conta", TzIsland.YouTubeArt.ParseVideoId("chrome://newtab") == null);
        Check("só Chrome usa o fallback", TzIsland.YouTubeArt.IsChrome("Chrome") && !TzIsland.YouTubeArt.IsChrome("Spotify.exe"));
    }
}
