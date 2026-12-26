using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Grupo CONTEÚDO: módulos, foco, mídia, notificações e integrações.</summary>
sealed partial class SettingsPage
{
    // ---------------- Módulos ----------------

    static readonly DragGroup ModuleDrag = new("TzOrbity.Module", Modules.Order, Modules.Commit, Modules.MoveTo, Modules.Move,
        "cima", "baixo", "o topo");

    public void ModulesPage()
    {
        var section = Section("Ordem e módulos");
        var preview = new WrapPanel();
        var caption = K.T("Prévia da barra", 12, K.Label, true);
        caption.Margin = new Thickness(0, 0, 0, 8);
        var bar = new StackPanel();
        bar.Children.Add(caption);
        bar.Children.Add(preview);
        string names = string.Join(" ", Modules.All.Select(m => Modules.Title(m.Id)));
        Row(section, "", keys: "barra ícones prévia " + names, searchTitle: "Prévia da barra").Below(bar);

        var tiles = new Grid { Margin = new Thickness(-4, 0, -4, 0) };
        var list = Row(section, "Módulos na barra",
            "Arraste para ordenar, ou use o botão direito e as setas do teclado. Desligados não gastam CPU nem memória.",
            null, "arrastar ordem câmera espelho voz " + names);
        list.Below(tiles);

        // "Desfazer": o gesto já terminou, então a volta precisa de um botão.
        Action? undo = null;
        var message = K.T("", 12, K.Label);
        message.VerticalAlignment = VerticalAlignment.Center;
        message.Margin = new Thickness(0, 0, 12, 0);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        var undoRow = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
        undoRow.Children.Add(message);
        undoRow.Children.Add(SettingsUi.MakeButton("Desfazer", () =>
        {
            undoRow.Visibility = Visibility.Collapsed;
            if (!Dead) undo?.Invoke();
        }));
        list.Below(undoRow);
        void ShowUndo(string text, Action back)
        {
            message.Text = text;
            undo = back;
            undoRow.Visibility = Visibility.Visible;
        }

        string drawn = "";
        string Signature() => string.Join(",", Modules.Order().Select(id => id + (S.IsOn(id) ? "+" : "-")));
        void Preview()
        {
            preview.Children.Clear();
            var on = Modules.Order().Where(S.IsOn).ToList();
            if (on.Count == 0) preview.Children.Add(K.T("Nenhum módulo ligado: a barra da ilha fica só com a engrenagem.", 12, K.Label));
            foreach (var id in on) preview.Children.Add(ModuleChip(id));
        }
        void Fill()
        {
            if (Dead) return;
            string now = Signature();
            if (now == drawn) return;
            drawn = now;
            // Mover pelo teclado mantém o foco no cartão movido.
            string? focused = tiles.IsKeyboardFocusWithin ? FocusedModule() : null;
            Preview();
            FillTwoColumns(tiles, Modules.Order().ToList(), id => ModuleTile(id, Fill, () => { drawn = Signature(); Preview(); }));
            if (focused == null) return;
            tiles.UpdateLayout();
            tiles.Children.OfType<FrameworkElement>().FirstOrDefault(c => (string)c.Tag == focused)?.Focus();
        }
        static string? FocusedModule()
        {
            for (var d = Keyboard.FocusedElement as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
                if (d is Border { Tag: string id }) return id;
            return null;
        }
        _syncs.Add(Fill);

        // Só com a página na árvore: o DragList procura o ScrollViewer no momento em que é ligado.
        bool attached = false;
        tiles.Loaded += (_, _) =>
        {
            if (attached) return;
            attached = true;
            DragList.Attach(tiles, ModuleDrag, false, DragList.Tint, Fill,
                before => ShowUndo("Ordem da barra alterada.", () => { ModuleDrag.Commit(before); Fill(); }));
        };

        Row(section, "Restaurar ordem padrão", "Os módulos ligados continuam ligados.", SettingsUi.MakeButton("Restaurar", () =>
        {
            var before = Modules.Order().ToList();
            S.NavOrder = Modules.All.Select(m => m.Id).ToList();
            Changed(SettingsChange.Modules);
            ShowUndo("Ordem padrão restaurada.", () => { ModuleDrag.Commit(before); Fill(); });
        }), "barra voltar");
    }

    static FrameworkElement ModuleGlyph(string id, double size, Brush tone)
        => id == "ai" ? Brand.Sparkle(size, tone) : Ico.Module(id, size, tone, 1.7);

    static Border ModuleChip(string id)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(ModuleGlyph(id, 12, K.Label).Vc());
        var name = K.Lbl(Modules.Title(id), 12, K.Label, true);
        name.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(name);
        return new Border
        {
            Height = 26, Background = K.Raised, BorderBrush = K.Stroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 0, 10, 0), Margin = new Thickness(0, 0, 6, 6), Child = row
        };
    }

    /// <summary>Duas colunas iguais; a célula sozinha na última linha ocupa as duas.</summary>
    static void FillTwoColumns(Grid g, IReadOnlyList<string> ids, Func<string, FrameworkElement> make)
    {
        g.Children.Clear();
        g.ColumnDefinitions.Clear();
        g.RowDefinitions.Clear();
        for (int c = 0; c < 2; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < (ids.Count + 1) / 2; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < ids.Count; i++)
        {
            var el = make(ids[i]);
            Grid.SetRow(el, i / 2);
            Grid.SetColumn(el, i % 2);
            if (i == ids.Count - 1 && ids.Count % 2 == 1) Grid.SetColumnSpan(el, 2);
            g.Children.Add(el);
        }
    }

    /// <summary>
    /// Cartão arrastável de um módulo: alça, ícone, nome e interruptor. Quem aceita o drop é a lista
    /// (<see cref="DragList"/>), não o cartão. Desligado, continua no lugar para não pular ao ser religado.
    /// </summary>
    Border ModuleTile(string id, Action refresh, Action toggled)
    {
        string title = Modules.Title(id);
        var g = K.Cols("auto", "auto", "*", "auto");
        var grip = Ico.Make("grip", 14, K.Faint, 2).M(0, 0, 8, 0).Vc();
        grip.Cursor = Cursors.SizeAll;
        grip.ToolTip = "Arraste para mudar a ordem";
        var badge = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(8), Background = K.CardStrong,
            Margin = new Thickness(0, 0, 10, 0), Child = ModuleGlyph(id, 15, K.Fg)
        };
        var name = K.T(title, 12.8, K.Fg, true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.ToolTip = title;
        var sw = new SwitchToggle { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }.Named(title);
        sw.SnapTo(S.IsOn(id));
        var tile = new Border
        {
            Height = 40, CornerRadius = new CornerRadius(12), BorderBrush = K.Stroke, BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(4), Cursor = Cursors.Hand, Tag = id
        };
        g.Children.Add(grip);
        g.Children.Add(badge.At(col: 1));
        g.Children.Add(name.At(col: 2));
        g.Children.Add(sw.At(col: 3));
        tile.Child = g;

        void Paint()
        {
            tile.Background = sw.IsOn ? K.Raised : K.Bg;
            name.Foreground = sw.IsOn ? K.Fg : K.Muted;
        }
        Paint();
        sw.Toggled += on =>
        {
            S.Modules[id] = on;
            Paint();
            toggled();
            Changed(SettingsChange.Modules);
        };

        DragList.DragSource(tile, ModuleDrag, id, src => Inside<SwitchToggle>(src));
        tile.Focusable = true;
        tile.FocusVisualStyle = K.Ring;
        AutomationProperties.SetName(tile, title);
        tile.IsKeyboardFocusedChanged += (_, _) => DragList.Tint(tile, tile.IsKeyboardFocused);
        tile.KeyDown += (_, e) =>
        {
            int step = e.Key is Key.Up or Key.Left ? -1 : e.Key is Key.Down or Key.Right ? +1 : 0;
            if (step == 0) return;
            e.Handled = true;
            ModuleDrag.Move(id, step);
            tile.Dispatcher.BeginInvoke(() => refresh());
        };

        var menu = new ContextMenu();
        menu.Items.Add(Item("Mover para " + ModuleDrag.Up, () => { ModuleDrag.Move(id, -1); refresh(); }));
        menu.Items.Add(Item("Mover para " + ModuleDrag.Down, () => { ModuleDrag.Move(id, +1); refresh(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Mover para " + ModuleDrag.First, () => { ModuleDrag.MoveTo(id, 0); refresh(); }));
        tile.ContextMenu = menu;
        return tile;
    }

    static MenuItem Item(string text, Action click)
    {
        var m = new MenuItem { Header = text };
        m.Click += (_, _) => click();
        return m;
    }

    /// <summary>O clique começou dentro de um controle com comportamento próprio?</summary>
    static bool Inside<T>(object? source) where T : DependencyObject
    {
        for (var d = source as DependencyObject; d != null;
             d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is T) return true;
        return false;
    }

    // ---------------- Foco e timers ----------------

    public void FocusPage()
    {
        var pomodoro = Section("Pomodoro");
        var d = new AppSettings();
        Slider(pomodoro, "Foco", "", 5, 90, () => S.FocusMinutes, v => S.FocusMinutes = (int)v, d.FocusMinutes, "min",
            SettingsChange.Service, keys: "duração pomodoro");
        Slider(pomodoro, "Pausa curta", "", 1, 30, () => S.ShortBreakMinutes, v => S.ShortBreakMinutes = (int)v, d.ShortBreakMinutes, "min",
            SettingsChange.Service, keys: "duração pomodoro");
        Slider(pomodoro, "Pausa longa", "", 5, 60, () => S.LongBreakMinutes, v => S.LongBreakMinutes = (int)v, d.LongBreakMinutes, "min",
            SettingsChange.Service, keys: "duração pomodoro");
        Slider(pomodoro, "Ciclos até a pausa longa", "", 2, 8, () => S.SessionsBeforeLongBreak, v => S.SessionsBeforeLongBreak = (int)v,
            d.SessionsBeforeLongBreak, "", SettingsChange.Service, keys: "sessões pomodoro");
        Switch(pomodoro, "Avançar fase automaticamente", "A pausa e o próximo foco começam sozinhos.",
            () => S.AutoStartNextPhase, v => S.AutoStartNextPhase = v, SettingsChange.Service, "pomodoro");

        var quiet = Section("Durante o foco");
        Switch(quiet, "Não perturbar durante o foco",
            "Os avisos ficam em Notificações e você recebe um resumo no fim. Alarmes do Timer e o fim do foco aparecem normalmente.",
            () => S.FocusDnd, v => { S.FocusDnd = v; Hub.EvaluateDnd(); }, SettingsChange.Service, "silêncio dnd notificações");
    }

    // ---------------- Mídia e som ----------------

    public void MediaAndSound()
    {
        var media = Section("Mídia");
        Switch(media, "Fundo com a arte do álbum", "A capa, desfocada, vira o fundo da página de Mídia.",
            () => S.MediaBlurBackground, v => S.MediaBlurBackground = v, SettingsChange.Service, "capa desfoque vidro");
        Switch(media, "Capa inteira", "Mostra a capa sem cortar; imagens altas ou muito largas ficam com faixas.",
            () => S.CoverContain, v => S.CoverContain = v, SettingsChange.Service, "arte thumbnail");
        Switch(media, "Cor da capa no espectro", "O espectro e a barra de progresso usam a cor da capa.",
            () => S.DynamicCoverColor, v => S.DynamicCoverColor = v, SettingsChange.Service, "cor dinâmica");
        Switch(media, "Letras sincronizadas",
            "Busca no LRCLIB com a página de Mídia aberta. São enviados título, artista, álbum e duração da faixa.",
            () => S.LyricsOn, v => S.ChooseOnline(s => s.LyricsEnabled = v), SettingsChange.Service, "música lrclib internet");
        Switch(media, "Capas de vídeo",
            "Busca a miniatura do que toca no navegador. Vai o título para o YouTube, ou o endereço do vídeo para o site dele.",
            () => S.VideoCoversOn, v => S.ChooseOnline(s => s.VideoCoversEnabled = v), SettingsChange.Service, "miniatura youtube internet");

        var sound = Section("Sons");
        Switch(sound, "Sons das notificações", "", () => S.SoundsEnabled, v => S.SoundsEnabled = v, SettingsChange.Service, "som áudio");
        Slider(sound, "Volume", "", 5, 100, () => Math.Round(S.SoundVolume * 100), v => S.SoundVolume = v / 100,
            Math.Round(new AppSettings().SoundVolume * 100), "%", SettingsChange.Service, keys: "som áudio", when: () => S.SoundsEnabled);
        var test = Row(sound, "Testar som", "Toca o alarme no volume escolhido.",
            SettingsUi.MakeButton("Tocar", () => { _win.Flush(); SoundFx.Alarm(); }), "som alarme volume");
        _syncs.Add(() => test.SetActive(S.SoundsEnabled));
    }

    // ---------------- Notificações ----------------

    public void Notifications()
    {
        var alerts = Section("Avisos");
        Switch(alerts, "Mostrar avisos na ilha", "A ilha se abre um pouco quando algo chega.",
            () => S.BannerEnabled, v => S.BannerEnabled = v, SettingsChange.Service, "banner notificação");
        Slider(alerts, "Duração do aviso", "", 2, 12, () => S.BannerSeconds, v => S.BannerSeconds = v, new AppSettings().BannerSeconds, "s",
            SettingsChange.Service, keys: "banner tempo", when: () => S.BannerEnabled, decimals: 1);
        Switch(alerts, "Mostrar o conteúdo do aviso", "Desligado, o texto da mensagem não aparece na tela.",
            () => S.NotificationPreview, v => S.NotificationPreview = v, SettingsChange.Service, "privacidade prévia");
        int sample = 0;
        var see = Row(alerts, "Ver um exemplo", "Mostra na ilha recolhida um aviso de cada tipo, um por clique.",
            SettingsUi.MakeButton("Mostrar", () => { _win.Flush(); Hub.Preview(Demo.Notice(sample++)); }), "testar notificação banner");
        _syncs.Add(() => see.SetActive(S.BannerEnabled));

        var windows = Section("Windows");
        var listen = Switch(windows, "Receber avisos do Windows", "", () => S.ListenWindowsNotifications, v => S.ListenWindowsNotifications = v,
            SettingsChange.Service, "central de notificações");
        void Status() => listen.SetHelp("Estado: " + Svc.WinNotifs.Status + (S.ListenWindowsNotifications && Hub.HoldReason() is { Length: > 0 } why ? $". Agora não aparecem: {why}." : ""));
        void Later() => listen.Dispatcher.BeginInvoke(() => Status());
        _syncs.Add(Status);
        _show.Add(() => { Svc.WinNotifs.StatusChanged += Later; Svc.Audio.MicChanged += Later; Hub.HeldChanged += Later; Status(); });
        _hide.Add(() => { Svc.WinNotifs.StatusChanged -= Later; Svc.Audio.MicChanged -= Later; Hub.HeldChanged -= Later; });
        Row(windows, "Avisos do Windows", "Se um aplicativo não avisa aqui, veja se o Windows deixa ele avisar.",
            SettingsUi.MakeButton("Abrir no Windows", () => { if (!Settings.Ephemeral) Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true })?.Dispose(); }), "permissão central");

        var chat = Section("WhatsApp");
        Switch(chat, "Responder pela ilha", "Quando chega uma mensagem, a ilha pergunta se você quer responder ali mesmo.",
            () => S.ReplyWhatsApp, v => S.ReplyWhatsApp = v, SettingsChange.Service, "whatsapp mensagem resposta", () => S.ListenWindowsNotifications && S.BannerEnabled);
        Switch(chat, "Orb curioso", "Ele espia a sua resposta e reage. É só na tela: o texto não é guardado nem enviado por ele.",
            () => S.OrbSnoops, v => S.OrbSnoops = v, SettingsChange.Behavior, "orb bisbilhotar espiar animação resposta", () => S.ReplyWhatsApp && S.EyesEnabled);
        Row(chat, "Ver como fica", "Mostra uma mensagem de exemplo. Nada é enviado.",
            SettingsUi.MakeButton("Mostrar", () => { _win.Flush(); Hub.Preview(Demo.Message); }), "whatsapp testar exemplo");

        var quiet = Section("Não perturbar");
        Switch(quiet, "Enquanto o microfone estiver em uso",
            "Em chamadas, os avisos ficam retidos e chegam num resumo. Depende de monitorar o microfone, em Privacidade e dados.",
            () => S.MicDnd, v => { S.MicDnd = v; Hub.EvaluateDnd(); }, SettingsChange.Service, "reunião silêncio", () => S.MonitorMicrophone);
        Row(quiet, "Durante o foco", "A opção fica junto do Pomodoro.",
            SettingsUi.MakeButton("Abrir Foco e timers", () => _win.OpenPage("foco")), "pomodoro silêncio");
    }

    // ---------------- Integrações ----------------

    public void Integrations()
    {
        CitySection();

        var calendars = Section("Calendários");
        var ics = Field("Endereços de calendários, um por linha", () => string.Join("\n", S.IcsUrls.Where(u => !SealedList.Locked(u))),
            v => S.IcsUrls = v.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Concat(S.IcsUrls.Where(SealedList.Locked)).ToList(), multiline: true);
        Row(calendars, "Endereços .ics", "Um endereço iCalendar por linha. Grava ao sair do campo. Fora da rede local, http vira https."
            + (S.IcsUrls.Any(SealedList.Locked) ? " Um endereço guardado não abriu nesta conta do Windows: cole-o de novo." : ""), keys: "agenda ical google outlook").Below(ics);

        var agents = Section("Agentes de IA");
        var pick = new Dropdown("Agente para conectar") { Width = 200, VerticalAlignment = VerticalAlignment.Center };
        // Abre no que já está conectado; sem nenhum, no primeiro instalado.
        var agent = AgentHooks.All.FirstOrDefault(a => a.Id == ShotAgent) ?? AgentHooks.All.FirstOrDefault(a => a.Connected()) ?? AgentHooks.All.FirstOrDefault(a => a.Installed) ?? AgentHooks.Claude;
        Button link = null!;
        SettingsRow linked = null!;
        link = SettingsUi.MakeButton("Conectar", () =>
        {
            var problem = agent.Set(!agent.Connected());
            SyncAgents();
            if (problem != null) linked.SetHelp(problem, K.Orange);
        });
        link.Margin = new Thickness(8, 0, 0, 0);
        var choice = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        choice.Children.Add(pick);
        choice.Children.Add(link);
        linked = Row(agents, "Conectar um agente", "Claude Code, Codex ou Cursor: a ilha mostra quando trabalham e avisa quando terminam.", choice, "claude code codex openai cursor grok hooks permissão ia desconectar");
        pick.Picked += i => { agent = AgentHooks.All[i]; SyncAgents(); };
        void SyncAgents()
        {
            var on = AgentHooks.All.Select(a => a.Connected()).ToArray();
            int at = Array.IndexOf(AgentHooks.All, agent);
            pick.SetItems(AgentHooks.All.Select((a, i) => on[i] ? a.Name + " (conectado)" : a.Name).ToArray(), at, true);
            bool approve = on[at] && agent.NeedsApproval();
            linked.SetHelp(AgentHelp(agent, on[at], approve), approve ? K.Orange : null);
            SettingsUi.SetLabel(link, on[at] ? "Desconectar" : "Conectar");
        }
        _syncs.Add(SyncAgents);   // também ao voltar para a janela, depois de aprovar no Codex
        SyncAgents();
        var endpoints = Field("Agentes de IA, um por linha no formato Nome|URL", () => string.Join("\n", S.Endpoints.Select(e => e.Name + "|" + e.Url)),
            v => S.Endpoints = v.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Split('|', 2))
                .Select(a => new EndpointItem { Name = a[0], Url = a.Length > 1 ? a[1] : a[0] }).ToList(), multiline: true);
        Row(agents, "Endereços de agentes", "Ollama e LM Studio deste PC já aparecem sozinhos. Outros, um por linha, como: Sala|http://192.168.0.20:11434/v1/models",
            keys: "ollama lm studio endpoint servidor ia").Below(endpoints);

        var folders = Section("Pastas monitoradas");
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        Folder(folders, "Downloads", "Monitorar a pasta Downloads", () => S.WatchDownloads, v => S.WatchDownloads = v,
            () => S.DownloadsPath, v => S.DownloadsPath = v, Path.Combine(profile, "Downloads"));
        Folder(folders, "Capturas", "Monitorar capturas de tela", () => S.WatchScreenshots, v => S.WatchScreenshots = v,
            () => S.ScreenshotsPath, v => S.ScreenshotsPath = v, Path.Combine(pictures, "Screenshots"));
    }

    internal static string? ShotAgent;   // harness (--pick-agent)

    internal static string AgentHelp(AgentHooks agent, bool on, bool approve)
    {
        if (approve) return "Falta aprovar no Codex: abra Configurações, Hooks (ou digite /hooks no terminal dele) e confie nos avisos do TzOrbity.";
        if (!on && !agent.Installed) return $"Não achei o {agent.Name} neste PC. Se for instalar, já dá para deixar conectado.";
        if (agent == AgentHooks.Cursor) return on ? "Conectado. A ilha avisa quando ele termina. O Cursor não informa pedidos de permissão."
            : "Conecte para a ilha mostrar quando ele está trabalhando e avisar quando termina.";
        if (on) return "Conectado. A ilha avisa quando ele pede permissão e quando termina.";
        return agent == AgentHooks.Claude ? "A ilha já mostra o andamento. Conecte para ela avisar também quando ele pede permissão."
            : "Conecte para a ilha mostrar quando ele está trabalhando e avisar quando pede permissão e quando termina.";
    }

    // ---------------- E aí, Orb ----------------

    void OrbSettings()
    {
        var voice = Section("Ligar e ouvir");
        Switch(voice, "Orb ligado", "Desligado, ele some da ilha e não ouve nada.", () => S.IsOn("orb"), v => S.Modules["orb"] = v,
            SettingsChange.Modules, "orb assistente voz desligar desativar módulo");
        Switch(voice, "Escutar sempre",
            "O microfone fica aberto esperando \"E aí, Orb\". O chamado é reconhecido neste PC. Desligado, o Orb só ouve quando você aperta o atalho.",
            () => S.OrbAlways, v => S.OrbAlways = v, SettingsChange.Behavior, "voz fala microfone comando assistente", () => S.IsOn("orb"));
        const string teachKeys = "voz ensinar treinar chamado reconhecer microfone sozinho orb";
        var forget = SettingsUi.MakeButton("Esquecer", () => Svc.Orb.Unteach());
        var teach = SettingsUi.MakeButton("Ensinar minha voz", () => Svc.Orb.Teach());
        teach.Margin = new Thickness(8, 0, 0, 0);
        var lesson = new StackPanel { Orientation = Orientation.Horizontal };
        lesson.Children.Add(forget);
        lesson.Children.Add(teach);
        var own = Row(voice, "Sua voz", "", lesson, teachKeys);
        void Voice()
        {
            bool on = S.IsOn("orb"), knows = Svc.Orb.Knows, busy = Svc.Orb.Teaching;
            own.SetHelp(busy ? "Siga o que a ilha pede. Fale com a sala quieta."
                : knows ? "O Orb conhece a sua voz e só atende a ela. Trocou de microfone ou ele não ouve o chamado? Ensine de novo. A lição é só do \"E aí, Orb\": os pedidos não precisam dela."
                : "Diga \"E aí, Orb\" seis vezes, e ele passa a reconhecer você: ouve melhor e não ativa sozinho. Leva um minuto e nada sai deste PC. A lição é só do chamado: os pedidos não precisam dela.");
            string act = busy ? "Parar" : knows ? "Ensinar de novo" : "Ensinar minha voz";
            ((TextBlock)teach.Content).Text = act;
            FK.Accessible(teach, act);
            own.SetActive(on);
            forget.Visibility = knows && !busy ? Visibility.Visible : Visibility.Collapsed;
        }
        _show.Add(() => { Svc.Orb.Changed += Voice; Voice(); });
        _hide.Add(() => Svc.Orb.Changed -= Voice);
        _syncs.Add(Voice);
        Switch(voice, "Continuar ouvindo depois de responder",
            "Por uns 8 segundos dá para emendar outro pedido sem chamar de novo. A ilha mostra \"Ouvindo…\" enquanto isso.",
            () => S.OrbFollow, v => S.OrbFollow = v, SettingsChange.Behavior, "voz fala microfone conversa seguida", () => S.IsOn("orb"));
        OrbAiRows(Section("Inteligência artificial"));

        var style = Section("Como o Orb escreve");
        const string styleKeys = "mensagem whatsapp texto estilo jeito digitar letra ponto orb";
        SettingsRow lower = null!, stop = null!;
        void Sample()
        {
            string shown = OrbText.Style("Oi, tudo bem? Já fiz o PIX. Chego às 8.");
            lower.SetHelp("As frases começam com letra minúscula, como quem digita no celular. Siglas ficam como estão.");
            stop.SetHelp($"Vírgulas, interrogações e exclamações ficam; no meio do texto, o ponto vira vírgula. Exemplo: \"{shown}\"");
        }
        lower = Switch(style, "Começar com letra minúscula", "", () => S.OrbLower, v => { S.OrbLower = v; Sample(); }, SettingsChange.Behavior, styleKeys, () => S.IsOn("orb"));
        stop = Switch(style, "Sem ponto final", "", () => S.OrbNoStop, v => { S.OrbNoStop = v; Sample(); }, SettingsChange.Behavior, styleKeys, () => S.IsOn("orb"));
        Sample();

        var people = Section("WhatsApp");
        const string how = "Pessoas para quem você já escreveu pela ilha, uma por linha. O número é opcional: com Nome|número, se a busca não achar a pessoa, a conversa abre com o texto pronto. Fica guardado neste PC.";
        SettingsRow list = null!;
        void Check()
        {
            var wrong = Svc.Contacts.Items.FirstOrDefault(c => c.Phone.Length > 0 && WhatsApp.Phone(c.Phone) == null);
            list.SetHelp(wrong == null ? how : $"Confira o número de {wrong.Name}: DDD e celular, ou + e o código do país.", wrong == null ? null : K.Orange);
        }
        var names = Field("Contatos do WhatsApp, um por linha, com número opcional no formato Nome|número", () => WhatsApp.Lines(Svc.Contacts.Items),
            v => { Svc.Contacts.Replace(WhatsApp.Parse(v)); Check(); }, multiline: true);
        list = Row(people, "Contatos", how, keys: "whatsapp mensagem telefone celular orb");
        list.Below(names);
        Check();
    }

    /// <summary>A IA opcional do Orb: qual usar, a chave do usuário e um teste.</summary>
    void OrbAiRows(SettingsSection voice)
    {
        const string keys = "ia inteligência artificial groq gemini openai chatgpt chave api assistente orb";
        var pick = Segmented(voice, "IA do Orb", "Entende pedidos do seu jeito e responde perguntas. Há opções grátis.", new[] { ("Nenhuma", ""), ("Groq", "groq"), ("Gemini", "gemini"), ("Outra", "custom") },
            () => S.OrbAi, v => S.OrbAi = v, SettingsChange.Behavior, keys, () => S.IsOn("orb"));

        Action<string> status = _ => { };
        SettingsRow Text(string title, string help, Func<string> get, Action<string> set)
        {
            var field = Field(title, get, v => set(v.Trim()));
            field.Width = 260;
            return Row(voice, title, help, field, keys);
        }
        var custom = new[]
        {
            Text("Endereço da IA", "Qualquer serviço compatível com a API da OpenAI, até um no seu PC.", () => S.OrbAiUrl, v => S.OrbAiUrl = v),
            Text("Modelo", "Precisa saber usar ferramentas.", () => S.OrbAiModel, v => S.OrbAiModel = v),
            Text("Modelo de transcrição", "Vazio: o modelo acima ouve o áudio.", () => S.OrbAiVoice, v => S.OrbAiVoice = v)
        };

        var secret = new PasswordBox
        {
            Background = K.Clear, BorderThickness = new Thickness(0), Foreground = K.Fg, CaretBrush = K.Fg, FontSize = K.Snap(13),
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0)
        };
        AutomationProperties.SetName(secret, "Chave da IA");
        void Save()
        {
            string typed = secret.Password;
            secret.Clear();
            if (typed.Trim().Length == 0) { status("Cole a chave antes de salvar."); return; }
            try
            {
                if (OrbAi.Provider == null) { status("Preencha antes um endereço https e o modelo."); return; }
                Svc.OrbAi.SetKey(typed);
                Test();
            }
            catch (Exception e) { Log.Write("orb: chave não salva: " + e.GetType().Name); status("Não foi possível salvar a chave."); }
            Changed(SettingsChange.Behavior);
        }
        async void Test()
        {
            status("Testando…");
            string result = await Svc.OrbAi.TestAsync();
            if (!Dead) status(result);
        }
        secret.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        var save = SettingsUi.MakeButton("Salvar", Save);
        save.Margin = new Thickness(8, 0, 0, 0);
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(SettingsUi.Pill(secret, 210));
        panel.Children.Add(save);
        var key = Row(voice, "Sua chave", "Crie a sua no site e cole aqui. Fica cifrada neste PC.", panel, keys);

        var create = SettingsUi.MakeButton("Criar chave grátis", () => { if (OrbAi.Provider is { KeyPage.Length: > 0 } p) OpenShell(p.KeyPage, status); });
        var test = SettingsUi.MakeButton("Testar", Test);
        var remove = SettingsUi.MakeButton("Remover chave", () => { Svc.OrbAi.SetKey(""); status("Chave removida."); Changed(SettingsChange.Behavior); });
        var buttons = Actions(voice, "Testar a IA do Orb", keys, create, test, remove);
        var report = Row(voice, "Resposta ofensiva ou imprópria", "Abre uma página pública no GitHub para você contar o que houve. Nada é enviado sozinho.",
            SettingsUi.MakeButton("Avisar", OrbPage.ReportAnswer), keys + " denunciar avisar resposta ofensiva");
        status = voice.Status();

        string shown = S.OrbAi;
        _syncs.Add(() =>
        {
            static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
            if (shown != S.OrbAi) { shown = S.OrbAi; status(""); }
            bool any = S.OrbAi.Length > 0, own = S.OrbAi == "custom", saved = any && Svc.OrbAi.HasKey;
            pick.SetHelp(S.OrbAi switch
            {
                "groq" => "Grátis, com limite diário. Entende o que a lista não entende, responde perguntas e pesquisa na internet.",
                "gemini" => "Grátis, com limite diário. No plano grátis o Google usa o que você fala para melhorar os produtos dele. A pesquisa abre no navegador.",
                "custom" => "Use a sua própria IA. O custo, se houver, é com ela.",
                _ => "Entende pedidos do seu jeito e responde perguntas. Há opções grátis."
            } + (any ? " Só vai para a IA o que você escreve para o Orb ou fala depois do chamado ou de uma resposta dele, quando a lista não entende." : ""));
            foreach (var row in custom) row.Visibility = If(own);
            key.Visibility = buttons.Visibility = report.Visibility = If(any);
            key.SetHelp(saved ? "Salva e cifrada neste PC. Cole outra para trocar." : own ? "Se a sua IA pedir uma. Fica cifrada neste PC." : "Crie a sua no site e cole aqui. Fica cifrada neste PC.");
            create.Visibility = If(any && !own && !saved);
            remove.Visibility = If(saved);
        });
    }

    void CitySection()
    {
        var weather = Section("Clima");
        Switch(weather, "Buscar o clima", "Vão o nome da cidade e as coordenadas dela para o Open-Meteo. Sua localização não é usada.",
            () => S.WeatherOn, v => S.ChooseOnline(s => s.WeatherEnabled = v), SettingsChange.Service, "tempo previsão internet");
        var city = K.Box("Nome da cidade");
        city.Width = 220;
        city.Height = 34;
        city.Padding = new Thickness(12, 0, 12, 0);
        city.FontSize = K.Snap(13);
        AutomationProperties.SetName(city, "Cidade");
        Button save = null!;
        Action<string> status = _ => { };
        async void Save()
        {
            string name = city.Text.Trim();
            if (name.Length == 0 || !save.IsEnabled || !S.WeatherOn) return;
            try
            {
                save.IsEnabled = false;
                status("Procurando…");
                var result = await WeatherService.SetCityAsync(name);
                if (Dead) return;
                if (result == CityResult.Ok) city.Text = S.City;
                status(result switch
                {
                    CityResult.Ok => $"Cidade salva: {S.City}.",
                    CityResult.NotFound => "Cidade não encontrada. Confira a grafia.",
                    _ => "Sem conexão agora. Tente de novo."
                });
            }
            catch (Exception e)
            {
                Log.Write(e);
                if (!Dead) status("Não foi possível salvar a cidade.");
            }
            finally
            {
                if (!Dead) save.IsEnabled = true;
            }
        }
        save = SettingsUi.MakeButton("Salvar", Save);
        save.Margin = new Thickness(8, 0, 0, 0);
        city.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(city);
        panel.Children.Add(save);
        var cityRow = Row(weather, "Cidade", "Usada na previsão do tempo. Enter também salva.", panel, "clima tempo localidade");
        _syncs.Add(() => cityRow.SetActive(S.WeatherOn));
        status = weather.Status();
        _syncs.Add(() => { if (!city.IsKeyboardFocused && city.Text.Length == 0) city.Text = S.City; });
    }

    void Folder(SettingsSection section, string name, string title, Func<bool> watching, Action<bool> setWatching,
        Func<string> get, Action<string> set, string standard)
    {
        Switch(section, title, "", watching, setWatching, SettingsChange.Service, "pasta arquivos");

        var warn = SettingsUi.Wrapped("Essa pasta não existe neste computador.", 12, K.Orange);
        warn.Margin = new Thickness(0, 6, 0, 0);
        warn.Visibility = Visibility.Collapsed;
        // Vazio volta ao padrão: gravar vazio desligaria a vigilância.
        var path = Field("Caminho da pasta de " + name, get, v => set(string.IsNullOrWhiteSpace(v) ? standard : v.Trim()));
        var choose = SettingsUi.MakeButton("Escolher…", () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta de " + name };
            if (warn.Visibility != Visibility.Visible) dialog.InitialDirectory = get();
            if (dialog.ShowDialog(_win) != true || Dead) return;
            set(dialog.FolderName);
            Changed(SettingsChange.Service);
        });
        AutomationProperties.SetName(choose, "Escolher a pasta de " + name);
        choose.Margin = new Thickness(8, 0, 0, 0);
        var line = K.Cols("*", "auto");
        line.Children.Add(path);
        line.Children.Add(choose.At(col: 1));
        var box = new StackPanel();
        box.Children.Add(line);
        box.Children.Add(warn);
        var row = Row(section, "Pasta de " + name, "", null, "caminho pasta");
        row.Below(box);
        // Fora da UI e só quando o caminho muda: uma pasta de rede fora do ar demora a responder.
        string? asked = null;
        async void Verify()
        {
            string now = get();
            if (now == asked) return;
            asked = now;
            try
            {
                bool exists = await Task.Run(() => Directory.Exists(now));
                if (!Dead && now == asked) warn.Visibility = exists ? Visibility.Collapsed : Visibility.Visible;
            }
            catch (Exception e) { Log.Write(e); }
        }
        _syncs.Add(Verify);
    }
}
