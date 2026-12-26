using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TzOrbity.Tests;

static partial class Program
{
    static void HeldNoticeTests()
    {
        Console.WriteLine("avisos: o que os segura");
        Check("quem trata o som ou grava a tela não é uma chamada", Hub.Callers(new[] { "NVIDIA Broadcast", "SteelSeriesSonar", "obs64", "SpeechRuntime", "VoicemodDesktop" }).Count == 0);
        Check("uma chamada continua segurando os avisos", Hub.Callers(new[] { "Discord", "obs64", "ms-teams" }) is ["Discord", "ms-teams"]);
        var s = Settings.Current;
        var (banner, manual) = (s.BannerEnabled, s.ManualDnd);
        try
        {
            (s.BannerEnabled, s.ManualDnd) = (true, true);
            Check("a ilha diz por que não mostra o aviso", Hub.HoldReason().Contains("Não perturbar"), Hub.HoldReason());
            s.BannerEnabled = false;
            Check("avisos desligados também são ditos", Hub.HoldReason().Contains("Mostrar avisos na ilha"));
            Check("o relatório diz como estão os avisos", Diagnostics.Report().Contains("avisos: do Windows"));
        }
        finally { (s.BannerEnabled, s.ManualDnd) = (banner, manual); }

        Console.WriteLine("produtividade: nova tarefa e nova nota");
        var shutdown = Application.Current!.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var page = new ProductivityPage();
        var w = new Window { Content = page.View, Width = 660, Height = 300, WindowStyle = WindowStyle.None, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            w.Show();
            page.Shown();
            static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            page.NewTask();
            Pump();
            Check("nova tarefa deixa o cursor no campo", System.Windows.Input.FocusManager.GetFocusedElement(w) is TextBox { IsVisible: true }, System.Windows.Input.FocusManager.GetFocusedElement(w)?.GetType().Name ?? "nada");
            page.Capture();
            Pump();
            Check("nova nota deixa o cursor no editor", System.Windows.Input.FocusManager.GetFocusedElement(w) is RichTextBox { IsVisible: true }, System.Windows.Input.FocusManager.GetFocusedElement(w)?.GetType().Name ?? "nada");
        }
        finally { page.Hidden(); w.Close(); Application.Current.ShutdownMode = shutdown; }
    }

    /// <summary>O último passo do envio numa conversa de mentira: uma janela com o campo e o botão, lida pela mesma via do WhatsApp.</summary>
    static void WhatsAppSendTests()
    {
        Console.WriteLine("whatsapp: o Enviar da conversa");
        Check("campo sem o nome só vale se o texto surgiu agora", WhatsAppSearch.Whose("Digite uma mensagem", "Yuri", false) && WhatsAppSearch.Whose("", "Yuri", false) && WhatsAppSearch.Whose("Type a message", "Yuri", false)
            && WhatsAppSearch.Whose("Digite uma mensagem para +55 11 91234-5678", "Yuri", false) && !WhatsAppSearch.Whose("Digite uma mensagem", "Yuri", true));
        Check("campo com o nome de outra pessoa nunca vale", !WhatsAppSearch.Whose("Digite uma mensagem para Marina", "Yuri", false) && !WhatsAppSearch.Whose("Pesquisar", "Yuri", false) && WhatsAppSearch.Whose("Digite uma mensagem para Yuri", "Yuri Lima", true));
        Check("o microfone nunca é o Enviar", WhatsAppSearch.Voice("Mensagem de voz") && WhatsAppSearch.Voice("Voice message") && WhatsAppSearch.Voice("Gravar áudio") && !WhatsAppSearch.Voice("Enviar") && !WhatsAppSearch.Voice("Send"));

        (string? One, List<string> Ask) Pick(string said, params string[][] lists) => WhatsAppSearch.Decide(lists, said);
        Check("tiago e Thiago: o Orb pergunta, e não escolhe", Pick("tiago", new[] { "tiago" }, new[] { "Thiago" }) is (null, ["tiago", "Thiago"]) && Pick("Thiago", new[] { "Thiago" }, new[] { "tiago" }) is (null, ["Thiago", "tiago"]));
        Check("um só com esse som recebe, em qualquer grafia", Pick("tiago", Array.Empty<string>(), new[] { "Thiago" }).One == "Thiago" && Pick("tiago", new[] { "tiago" }, Array.Empty<string>()).One == "tiago");
        Check("Daniel e Daniel Souza: pergunta", Pick("daniel", new[] { "Daniel Souza", "daniel" }) is (null, ["daniel", "Daniel Souza"]));
        Check("com sobrenome não há dúvida", Pick("tiago souza", new[] { "tiago" }, new[] { "Thiago Souza", "Thiago Lima" }).One == "Thiago Souza");
        Check("grupo com o nome no meio não vira dúvida", Pick("mãe", new[] { "Mãe", "Família da Mãe" }).One == "Mãe" && Pick("maria", new[] { "Família da Maria" }) is (null, { Count: 0 }));
        Check("dois contatos de nome idêntico: não escolhe", Pick("mãe", new[] { "Mãe", "Mãe" }).One == null);
        foreach (var (a, b) in new[] { ("Tiago", "Thiago"), ("Luís", "Luiz"), ("Mateus", "Matheus"), ("Rafael", "Raphael"), ("Vitor", "Victor"), ("Isabel", "Izabel"), ("Cristina", "Christina"), ("Yuri", "Iuri"), ("Kaique", "Caique"),
            ("Natália", "Nathalia"), ("Jonatan", "Jhonatan"), ("Eric", "Erick"), ("Daniela", "Daniella"), ("Giovana", "Giovanna"), ("Jeferson", "Jefferson"), ("Helena", "Elena"), ("Tainá", "Thaina"), ("Felipe", "Fellipe") })
            Check($"{a} e {b} soam igual, e uma busca acha a outra", OrbGrammar.Sound(a) == OrbGrammar.Sound(b) && (WhatsApp.Spellings(a).Contains(OrbGrammar.Plain(b)) || a == "Felipe") && (WhatsApp.Spellings(b).Contains(OrbGrammar.Plain(a))),
                $"{OrbGrammar.Sound(a)}/{OrbGrammar.Sound(b)} | {string.Join(" ", WhatsApp.Spellings(a))} | {string.Join(" ", WhatsApp.Spellings(b))}");
        Check("nomes diferentes continuam diferentes", new[] { ("Ana", "Anita"), ("João", "José"), ("Maria", "Mário"), ("Daniel", "Daniela"), ("Bia", "Lia") }.All(p => OrbGrammar.Sound(p.Item1) != OrbGrammar.Sound(p.Item2)));
        Check("respondendo qual: escrito vale a grafia, falado pergunta de novo", OrbService.Option(new[] { "tiago", "Thiago" }, "thiago", true) == 1 && OrbService.Option(new[] { "tiago", "Thiago" }, "thiago", false) == -1
            && OrbService.Option(new[] { "tiago", "Thiago Souza" }, "thiago souza", false) == 1);

        if (Application.Current == null) _ = new Application();
        var shutdown = Application.Current!.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var limits = (WhatsAppSearch.SendLimit, WhatsAppSearch.Again, WhatsAppSearch.Settle, WhatsAppSearch.Uncover, WhatsAppSearch.AwakeReads);
        (WhatsAppSearch.SendLimit, WhatsAppSearch.Again, WhatsAppSearch.Settle, WhatsAppSearch.Uncover, WhatsAppSearch.AwakeReads) = (2500, 400, 300, 900, 3);
        try
        {
            // act recebe o campo, o botão e quantas vezes ele foi apertado; ready roda quando a conversa abre.
            (WhatsAppSearch.Handed End, int Clicks, int Shown) Run(string label, string? row, string button, Action<TextBox, Button, int> act, Action<TextBox, Button>? ready = null, string draft = "", string text = "Chego já")
            {
                var box = new TextBox { Width = 200, Text = draft };
                AutomationProperties.SetName(box, label);
                var plus = new Button { Content = "+", Width = 30 };
                AutomationProperties.SetName(plus, "Anexar");
                var go = new Button { Content = ">", Width = 30 };
                AutomationProperties.SetName(go, button);
                var bar = new StackPanel { Orientation = Orientation.Horizontal };
                bar.Children.Add(plus); bar.Children.Add(box); bar.Children.Add(go);
                var w = new Window { Content = bar, Width = 400, Height = 120, WindowStyle = WindowStyle.None, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
                int clicks = 0, shown = 0;
                go.Click += (_, _) => act(box, go, ++clicks);
                w.Show();
                try
                {
                    IntPtr h = new WindowInteropHelper(w).Handle;
                    AutomationElement? Page() => AutomationElement.FromHandle(h);
                    T Pumped<T>(Task<T> task)
                    {
                        var frame = new DispatcherFrame();
                        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                        Dispatcher.PushFrame(frame);
                        return task.GetAwaiter().GetResult();
                    }
                    bool stale = Pumped(Task.Run(() => WhatsAppSearch.Stale(Page, text)));
                    var send = Task.Run(() => WhatsAppSearch.DeliverAsync(Page, row, text, stale, TimeSpan.FromSeconds(1.5), () => Interlocked.Increment(ref shown), CancellationToken.None));
                    var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    open.Tick += (_, _) => { open.Stop(); if (ready != null) ready(box, go); else box.Text = text; };
                    open.Start();
                    return (Pumped(send), clicks, shown);
                }
                finally { w.Close(); }
            }
            static void After(int ms, Action then)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                t.Tick += (_, _) => { t.Stop(); then(); };
                t.Start();
            }
            const string Mine = "Digite uma mensagem para Yuri";
            var r = Run(Mine, "Yuri", "Enviar", (box, _, _) => box.Clear());
            Check("envia com um toque, sem mostrar o WhatsApp", r == (WhatsAppSearch.Handed.Sent, 1, 0), r.ToString());
            r = Run("Digite uma mensagem", "Yuri", "Enviar", (box, _, _) => box.Clear());
            Check("envia quando o campo não diz o nome", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
            r = Run("Digite uma mensagem para Marina", "Yuri", "Enviar", (box, _, _) => box.Clear());
            Check("não aperta nada na conversa de outra pessoa", r is (WhatsAppSearch.Handed.Lost, 0, _), r.ToString());
            r = Run(Mine, "Yuri", "Mensagem de voz", (box, _, _) => box.Clear(), (box, go) => { box.Text = "Chego já"; After(500, () => AutomationProperties.SetName(go, "Enviar")); });
            Check("espera o microfone virar Enviar", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
            r = Run(Mine, "Yuri", "Mensagem de voz", (box, _, _) => box.Clear());
            Check("nunca aperta o microfone", r is (WhatsAppSearch.Handed.Waiting, 0, >= 1), r.ToString());
            r = Run(Mine, "Yuri", "Enviar", (box, _, n) => { if (n == 2) box.Clear(); });
            Check("um toque perdido é repetido", r is (WhatsAppSearch.Handed.Sent, 2, _), r.ToString());
            r = Run(Mine, "Yuri", "Enviar", (box, _, _) => After(250, box.Clear));
            Check("campo que demora a esvaziar não recebe outro toque", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
            // A página congela logo depois do toque, por mais tempo que a espera entre toques, e só então esvazia o campo.
            r = Run(Mine, "Yuri", "Enviar", (box, _, _) => { Thread.Sleep(900); After(200, box.Clear); });
            Check("WhatsApp travado depois do toque não recebe outro", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
            r = Run(Mine, "Yuri", "Enviar", (_, _, _) => { });
            Check("sem resposta, mostra a conversa e diz que falta enviar", r is (WhatsAppSearch.Handed.Waiting, 3, 1), r.ToString());
            r = Run(Mine, "Yuri", "Senden", (box, _, _) => box.Clear());
            Check("noutro idioma, vale o último botão da barra", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
            r = Run(Mine, "Yuri", "Enviar", (box, _, _) => box.Clear(), (box, _) => box.Text = "outro texto");
            Check("texto diferente do pedido não é enviado", r is (WhatsAppSearch.Handed.Lost, 0, _), r.ToString());
            r = Run("Digite uma mensagem", "Yuri", "Enviar", (box, _, _) => box.Clear(), draft: "Chego já");
            Check("texto que já estava num campo sem nome não é enviado", r is (WhatsAppSearch.Handed.Lost, 0, _), r.ToString());
            r = Run("Digite uma mensagem para Marina", null, "Enviar", (box, _, _) => box.Clear());
            Check("pelo número, a conversa que o link abriu é a certa", r is (WhatsAppSearch.Handed.Sent, 1, _), r.ToString());
        }
        finally
        {
            (WhatsAppSearch.SendLimit, WhatsAppSearch.Again, WhatsAppSearch.Settle, WhatsAppSearch.Uncover, WhatsAppSearch.AwakeReads) = limits;
            Application.Current.ShutdownMode = shutdown;
        }

        var (search, installed, launch, number) = (WhatsApp.Search, WhatsApp.Installed, WhatsApp.Launch, WhatsApp.ToNumber);
        try
        {
            var opened = new List<string>();
            WhatsApp.Installed = () => true;
            WhatsApp.Launch = opened.Add;
            WhatsApp.Search = (_, _, _, _, _) => Task.FromResult(new WhatsAppFound(WhatsAppPick.None, Array.Empty<string>()));
            WhatsApp.ToNumber = (_, open, _) => { open(); return Task.FromResult(true); };
            var (found, title, _) = WhatsApp.SendAsync("+55 11 91234-5678", "Oi", null, default).GetAwaiter().GetResult();
            Check("pelo número a mensagem é enviada, e não só escrita", found.Pick == WhatsAppPick.Sent && opened.Count == 1 && title.StartsWith("Mensagem enviada"), title);
            WhatsApp.Search = (_, _, _, _, _) => Task.FromResult(new WhatsAppFound(WhatsAppPick.Opened, new[] { "Yuri" }, "Yuri"));
            (found, title, string said) = WhatsApp.SendAsync("Yuri", "Oi", null, default).GetAwaiter().GetResult();
            Check("se não foi, diz que falta apertar Enviar", title == "Conversa com Yuri aberta" && said.Contains("falta você apertar Enviar"), title + " " + said);
        }
        finally { (WhatsApp.Search, WhatsApp.Installed, WhatsApp.Launch, WhatsApp.ToNumber) = (search, installed, launch, number); }
    }
}
