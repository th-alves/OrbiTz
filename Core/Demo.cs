namespace TzOrbity;

/// <summary>
/// Harness <c>--demo</c>: preenche os serviços com dados de mentira para fotografar cada seção cheia, sem rede, som,
/// Bluetooth ou agente nenhum. Só roda na sessão isolada (<see cref="Settings.Ephemeral"/>): nunca toca no perfil real.
/// </summary>
static class Demo
{
    /// <summary>Com dados de mentira, as varreduras de rede, Bluetooth, telas e bateria não os substituem pelos reais.</summary>
    public static bool On { get; private set; }

    public static void Fill()
    {
        if (!Settings.Ephemeral) return;
        On = true;
        var now = DateTime.Now;

        Battery(76, false);
        Svc.Network.WifiOn = Svc.Network.Connected = true;
        Svc.Network.Ssid = "Casa 5G"; Svc.Network.Bars = 4;
        Svc.Bluetooth.RadioOn = true;
        Svc.Bluetooth.Devices.AddRange(new[]
        {
            new BtDevice("d1", "Galaxy Buds2", 82, BtKind.Earbuds), new BtDevice("d2", "MX Master 3S", 45, BtKind.Mouse),
            new BtDevice("d3", "Controle Xbox", 14, BtKind.Gamepad)
        });
        Svc.Brightness.Devices.Add(new DisplayDevice { Name = "Tela interna", Key = "demo-1", IsInternal = true, Primary = true, Max = 100, Cur = 70 });
        Svc.Brightness.Devices.Add(new DisplayDevice { Name = "AOC 27G2", Key = "demo-2", Max = 100, Cur = 45, HasContrast = true, CMax = 100, CCur = 60 });

        MixerApp App(string key, string name, float volume, bool active, bool muted = false, bool system = false) =>
            new() { Key = key, Name = name, Volume = volume, Active = active, Muted = muted, IsSystem = system };
        Svc.Mixer.Fixture(new[]
        {
            App("a", "Spotify", .72f, true), App("b", "Google Chrome", .5f, true),
            App("c", "Discord", .9f, false, true), App("#system", "Sons do sistema", .35f, false, system: true)
        }, new[] { new MixerDevice("1", "Alto-falantes (Realtek Audio)", true), new MixerDevice("2", "Fones (Galaxy Buds2)", false, "headphones"),
            new MixerDevice("3", "AOC 27G2 (NVIDIA High Definition Audio)", false, "monitor") });

        Svc.Contacts.Replace(new[] { new Contact { Name = "Marina Costa", Phone = "" }, new Contact { Name = "Trabalho", Phone = "" } });
        Settings.Current.AmbienceLevels["rain"] = .7;
        Settings.Current.AmbienceFadeMinutes = 30;
        Svc.Ambience.Fixture("rain", "fire");

        AgentStatus Agent(string id, string name, string letter, string color, AgentState state, string message, double? progress = null,
            double? session = null, double? week = null, string note = "") => new()
        {
            Id = id, Name = name, Letter = letter, ColorHex = color, State = state, Message = message, Progress = progress,
            UsageSession = session, UsageWeekly = week, Note = note
        };
        Svc.Agents.Fixture = new[]
        {
            Agent("claude", "Claude Code", "C", "#D97757", AgentState.Working, "Editando IslandWindow.cs", 62, 48, 31),
            Agent("codex", "OpenAI Codex", "X", "#10A37F", AgentState.NeedsInput, "Aprovar a execução dos testes"),
            Agent("cursor", "Cursor", "▲", "#C9C9C9", AgentState.Idle, "Aberto", note: "Detectado pelo processo.")
        };

        void Mail(string source, string title, string text, int minutes, bool important = false) =>
            Hub.Inbox.Add(new InboxItem { Source = source, Title = title, Text = text, Time = now.AddMinutes(-minutes), Important = important });
        Mail("Bateria", "Bateria baixa", "18% restantes.", 4, true);
        Mail("Slack", "Marina Costa", "Subi a versão nova do layout, dá uma olhada quando puder?", 12);
        Mail("Slack", "Canal produto", "Reunião movida para as 16h.", 38);
        Mail("Agenda", "Reunião de equipe em 10 min", "Sala 2, 14:30 às 15:30.", 55);
        // --apps: avisos com o ícone de aplicativos instalados neste computador.
        if (Environment.GetCommandLineArgs().Contains("--apps"))
        {
            Hub.Inbox.Clear();
            foreach (var one in AppNotices()) { one.Time = now.AddMinutes(-3 * Hub.Inbox.Count); Hub.Inbox.Add(one); }
        }

        Svc.Tasks.Add("Revisar proposta do cliente", 0, TaskRepeat.None, now.Date.AddHours(17));
        Svc.Tasks.Add("Enviar relatório semanal", 1, TaskRepeat.Weekly, now.Date.AddDays(1).AddHours(9));
        Svc.Tasks.Add("Comprar café", 2);
        Svc.Calendar.AddLocal(new CalEvent { Title = "Reunião de equipe", Start = now.Date.AddHours(14.5), End = now.Date.AddHours(15.5), Location = "Sala 2" });
        Svc.Calendar.AddLocal(new CalEvent { Title = "Dentista", Start = now.Date.AddDays(1).AddHours(10), End = now.Date.AddDays(1).AddHours(11) });

        Svc.Orb.Fixture("diminuir o brilho do segundo monitor", "Brilho em 35%", "AOC 27G2");
        Svc.Orb.Fixture("manda um oi pra Marina no whatsapp", "Mensagem enviada para Marina Costa", "Enviei \"Oi\" para Marina Costa.", sent: true);
        foreach (string path in new[] { @"C:\Exemplos\Contrato de aluguel.pdf", @"C:\Exemplos\Captura de tela 2026-12-23.png", @"C:\Exemplos\Projeto TzOrbity" })
            Svc.Files.Items.Add(new TrayFile { Path = path });
        Svc.Clipboard.Items.Add(new ClipItem { Text = "Rua das Flores, 120, apto 34", Time = now.AddMinutes(-1) });
        Svc.Clipboard.Items.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Exemplos\Orçamento.xlsx", Time = now.AddMinutes(-6) });
        Svc.Clipboard.Items.Add(new ClipItem { Text = "https://github.com/th-alves/TzOrbity", Time = now.AddMinutes(-9) });
    }

    /// <summary>Avisos de exemplo de aplicativos comuns. O ícone vem do que está instalado; sem o aplicativo, fica o símbolo da ilha.</summary>
    public static List<InboxItem> AppNotices() => new (string App, string Id, string Title, string Text)[]
    {
        ("Ferramenta de Captura", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App", "Captura salva", "A imagem está na área de transferência."),
        ("WhatsApp", WhatsApp.AppId, "Marina Costa", "Subi a versão nova do layout."),
        ("NVIDIA App", "com.nvidia.nvapp", "Driver novo disponível", "Pronto para instalar."),
        ("Discord", "com.squirrel.Discord.Discord", "Canal produto", "Reunião movida para as 16h."),
        ("Claude", "Claude_pzs8sxrjxfjjc!Claude", "Tarefa concluída", "Resposta pronta."),
        ("Windows Update", "Windows.SystemToast.WindowsUpdate.MoNotification2", "Reinicialização necessária", "Escolha um horário."),
        ("Spotify", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Lista nova", "Feita para você."),
        ("Programa sem ícone", "Exemplo.Nenhum", "Aviso", "Fica o sino.")
    }.Select(a => new InboxItem { Source = a.App, Title = a.Title, Text = a.Text, Icon = Task.FromResult(AppLogo.Find(a.Id)) }).ToList();

    static readonly InboxItem[] Notices =
    {
        new() { Source = "Claude Code", Title = "Tarefa concluída", Text = "Redesign do balão pronto · TzOrbity" },
        new() { Source = "WhatsApp", Title = "Marina Costa", Reply = "Marina Costa", Sample = true, Text = "Subi a versão nova do layout, dá uma olhada quando puder? Fiz também os ajustes de ontem." },
        new() { Source = "Bateria", Title = "Bateria crítica", Text = "8% restantes. Conecte o carregador.", Important = true },
        new() { Source = "Água", Title = "Hora de beber água", Text = "3 de 8 copos hoje." },
        new() { Source = "Agenda", Title = "Reunião de equipe em 10 min", Text = "Sala 2, 14:30 às 15:30.", Important = true },
        new() { Source = "Atualização", Title = "Nova versão v4.3.0 disponível", Text = "Toque para instalar agora.", Action = "update-sample" },   // só o desenho: "update" instalaria de verdade
        News.Notice("4.6.0"),
        new() { Source = "Timer", Title = "Timer finalizado", Text = "25:00 concluídos.", Important = true },
        new() { Source = "Orb", Title = "Brilho em 35%", Text = "Tela interna", Action = "orb" },
        new() { Source = "Orb", Title = "Quem descobriu o Brasil?", Text = "A expedição de Pedro Álvares Cabral chegou à costa da Bahia em 22 de abril de 1500. Milhões de indígenas já viviam aqui quando os portugueses desembarcaram.", Action = "orb" }
    };
    /// <summary>A mensagem de exemplo do WhatsApp, que dá para responder sem enviar nada.</summary>
    public static InboxItem Message => Notices.First(n => n.Sample);
    /// <summary>Um retrato desenhado, para as fotos do balão: não é de ninguém.</summary>
    public static ImageSource Portrait()
    {
        static Brush Of(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        var all = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 96, 96)) };
        void Add(string hex, Geometry shape) => all.Children.Add(new GeometryDrawing(Of(hex), null, shape));
        Add("#F2B36B", new RectangleGeometry(new Rect(0, 0, 96, 96)));
        Add("#4A2C2A", new EllipseGeometry(new Point(48, 44), 25, 29));
        Add("#2F7F86", new EllipseGeometry(new Point(48, 98), 35, 26));
        Add("#C98A64", new RectangleGeometry(new Rect(41, 56, 14, 20), 6, 6));
        Add("#DDA07A", new EllipseGeometry(new Point(48, 45), 17, 20));
        Add("#4A2C2A", new EllipseGeometry(new Point(43, 28), 21, 10));
        var image = new DrawingImage(all);
        image.Freeze();
        return image;
    }
    public static int NoticeCount => Notices.Length;
    /// <summary>Avisos de exemplo para fotografar o balão.</summary>
    public static InboxItem Notice(int i) => Notices[i % Notices.Length];

    /// <summary>Bateria de mentira; <paramref name="percent"/> negativo = PC sem bateria.</summary>
    public static void Battery(int percent, bool charging)
    {
        if (!Settings.Ephemeral) return;
        On = true;
        var b = Svc.Battery;
        b.HasBattery = percent >= 0; b.Percent = percent; b.Charging = charging;
    }
}
