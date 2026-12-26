using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace TzOrbity;

/// <summary>Grupo APLICATIVO: geral, novidades, atalhos, jogos, privacidade e diagnóstico.</summary>
sealed partial class SettingsPage
{
    readonly List<HotkeyButton> _captures = new();

    public void CancelCapture()
    {
        foreach (var capture in _captures) capture.Cancel();
    }

    // ---------------- Geral ----------------

    public void General()
    {
        var start = Section("Inicialização");
        Switch(start, "Iniciar com o Windows", "", () => S.StartWithWindows, v => S.StartWithWindows = v,
            SettingsChange.Behavior, "abrir sozinho logon");
        Switch(start, "Ícone na bandeja", "O ícone perto do relógio, com o menu do app.", () => S.ShowTrayIcon, v => S.ShowTrayIcon = v,
            SettingsChange.Behavior, "tray");

        UpdatesSection();

        var about = Section("Sobre");
        Info(about, "Versão", UpdateService.BuildDate is { } built
            ? $"{UpdateService.CurrentText} · build de {built:dd/MM 'às' HH:mm}"
            : UpdateService.CurrentText, K.Fg, "sobre");
        Row(about, "Apresentação da ilha", "Como abrir, escolher as seções e falar com o Orb.",
            SettingsUi.MakeButton("Ver de novo", () => IslandWindow.Instance?.ShowTour()), "tutorial ajuda começar boas-vindas primeira vez");
        Row(about, "Página do projeto", "Código, novidades e problemas conhecidos.",
            SettingsUi.MakeButton("Abrir página", () => OpenShell(UpdateService.RepoUrl)), "github sobre");

        var reset = Section("Redefinir");
        Row(reset, "Redefinir configurações", "Volta todas as opções ao padrão de fábrica.",
            SettingsUi.MakeButton("Redefinir…", () =>
            {
                if (!Confirm("Deseja redefinir todas as configurações para o padrão de fábrica?", MessageBoxImage.Question) || Dead) return;
                _win.Dispatcher.BeginInvoke(() => _win.ResetAll());
            }, danger: true), "padrão fábrica restaurar reset");
    }

    // ---------------- Atualizações ----------------

    void UpdatesSection()
    {
        var updates = Section("Atualizações");
        if (Packaged.Is)
        {
            Row(updates, "Situação", $"Versão {UpdateService.CurrentText}. As atualizações chegam pela Microsoft Store.",
                SettingsUi.MakeButton("Abrir a Store", () => OpenShell("ms-windows-store://downloadsandupdates")), "procurar atualizar versão instalar atualização");
            return;
        }
        Switch(updates, "Procurar automaticamente", "Consulta as versões publicadas no GitHub.",
            () => S.UpdateCheckEnabled, v => { S.UpdateCheckEnabled = v; Svc.Updates.ApplyInterval(); }, SettingsChange.Service, "atualização versão");
        Slider(updates, "Intervalo entre as buscas", "", 1, 24, () => S.UpdateHours,
            v => { S.UpdateHours = (int)v; Svc.Updates.ApplyInterval(); }, new AppSettings().UpdateHours, "h",
            SettingsChange.Service, keys: "atualização", when: () => S.UpdateCheckEnabled);

        SettingsRow state = null!;
        void Describe()
        {
            if (Dead) return;
            string line = UpdatePlan.DescribeLine(UpdateService.CurrentText, UpdateService.BuildDate, Svc.Updates.LastCheck, Svc.Updates.Status);
            if (!Svc.Updates.IsInstalled) line = line.TrimEnd('.') + ". Esta cópia não foi instalada pelo instalador: a atualização fica desativada.";
            state.SetHelp(line);
        }
        void Later() => state.Dispatcher.BeginInvoke(() => Sync());
        _show.Add(() => { Svc.Updates.Changed += Later; Describe(); });
        _hide.Add(() => Svc.Updates.Changed -= Later);

        Button check = null!;
        async void CheckNow()
        {
            try
            {
                check.IsEnabled = false;
                await Svc.Updates.CheckAsync(true);
            }
            catch (Exception e) { Log.Write(e); }
            finally
            {
                if (!Dead) { check.IsEnabled = true; Sync(); }
            }
        }
        check = SettingsUi.MakeButton("Procurar agora", CheckNow);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(check);
        if (Svc.Updates.IsInstalled)
            buttons.Children.Add(SettingsUi.MakeButton("Atualizar agora", () => _ = Svc.Updates.InstallAsync()).M(8, 0, 0, 0));
        state = Row(updates, "Situação", " ", buttons, "procurar atualizar versão instalar");
        _syncs.Add(Describe);

        var resume = SettingsUi.MakeButton("Retomar", () => { Svc.Updates.ResumeUpdates(); Sync(); });
        AutomationProperties.SetName(resume, "Retomar atualizações");
        var paused = Row(updates, "Atualizações pausadas", " ", resume, "retomar versão");
        _syncs.Add(() =>
        {
            paused.Visibility = S.UpdateHoldVersion.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            paused.SetHelp($"Pausadas na versão {S.UpdateHoldVersion}. Ao retomar, a ilha volta a procurar versões novas.");
        });

        if (Svc.Updates.RollbackVersion is { } prev)
            Row(updates, "Voltar de versão",
                $"Baixa a versão {prev}, reinicia o app e pausa as atualizações. Use só se a atual estiver com problema.",
                SettingsUi.MakeButton($"Voltar para {prev}…", () =>
                {
                    if (!Confirm($"Voltar para a versão {prev}?\n\nO app baixa o pacote daquela versão, reinicia sozinho e pausa as atualizações até aparecer uma versão mais nova.",
                            MessageBoxImage.Warning)) return;
                    _ = Svc.Updates.RollbackAsync();
                }, danger: true), "rollback anterior");
    }

    // ---------------- Atalhos e rotinas ----------------

    public void Shortcuts()
    {
        var global = Section("Em qualquer app");
        Hotkey(global, "Editar o Início", "Abre a ilha já na edição dos widgets. De novo, conclui.", Hotkeys.Toggle,
            () => S.ToggleHotkey, v => S.ToggleHotkey = v, "abrir a ilha editar widgets adicionar");
        Hotkey(global, "Falar com o Orb", "Aperte e fale o pedido, sem o \"E aí, Orb\". De novo, desiste.", Hotkeys.Orb,
            () => S.OrbHotkey, v => S.OrbHotkey = v, "voz fala microfone comando");
        Hotkey(global, "Captura rápida", "Abre uma nota nova, com o cursor pronto.", Hotkeys.Capture,
            () => S.CaptureHotkey, v => S.CaptureHotkey = v, "anotação nota");

        var fixedKeys = Section("Fixos");
        Fixed(fixedKeys, "Trazer a ilha de volta", "Ao topo do monitor principal.", Hotkeys.Rescue);
        Fixed(fixedKeys, "Voltar ao Início", "Com o mouse na ilha.", "Esc");
        Fixed(fixedKeys, "Paleta de comandos", "Com a ilha aberta.", "Ctrl+K");
        Fixed(fixedKeys, "Buscar ajuste", "Nesta janela.", "Ctrl+F");
        Fixed(fixedKeys, "Tela cheia", "Nesta janela.", "F11");
        Fixed(fixedKeys, "Sair da tela cheia", "Nesta janela.", "Esc");

        var routines = Section("Rotinas");
        var box = Field("Rotinas, uma por linha", () => S.Routines, v => S.Routines = v, multiline: true);
        Row(routines, "Vários comandos de uma vez",
            "Uma por linha, no formato Nome = passos separados por \";\". Exemplos de passos: dnd on, timer 25m start, page focus, volume 40, mute on, media play. Aparecem na paleta como \"Rotina: Nome\".",
            keys: "atalho macro automação paleta").Below(box);
    }

    void Fixed(SettingsSection section, string title, string help, string combo)
        => Row(section, title, help, SettingsUi.KeyCaps(combo), "atalho teclado " + combo);

    void Hotkey(SettingsSection section, string title, string help, string id, Func<string> get, Action<string> set, string keys)
    {
        var state = K.T("", 12, K.Label, true);
        state.VerticalAlignment = VerticalAlignment.Center;
        state.Margin = new Thickness(0, 0, 10, 0);
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        var button = new HotkeyButton(title) { VerticalAlignment = VerticalAlignment.Center };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(state);
        panel.Children.Add(button);
        Row(section, title, help, panel, "atalho teclado " + keys);

        // Aplica na hora, sem o timer: o estado só é verdadeiro depois de a ilha registrar.
        button.Captured += value => { set(value); _win.ApplyNow(SettingsChange.Behavior); };
        button.Ended += Sync;
        _captures.Add(button);
        _hide.Add(button.Cancel);
        _syncs.Add(() =>
        {
            button.SetValue(get());
            var (text, tone) = Hotkeys.StateOf(id) switch
            {
                HotkeyState.Active => ("Ativo", (Brush)K.Accent),
                HotkeyState.Busy => ("Em uso por outro app", K.Orange),
                HotkeyState.Repeated => ("Já usado pela ilha", K.Orange),
                HotkeyState.Invalid => ("Inválido", K.Orange),
                HotkeyState.Off => ("Desligado", K.Label),
                HotkeyState.ModuleOff => ("Ligue o módulo E aí, Orb", K.Orange),
                _ => ("", K.Label)
            };
            state.Text = text;
            state.Foreground = tone;
        });
    }

    // ---------------- Jogos e energia ----------------

    public void Games()
    {
        var game = Section("Modo jogo");
        Switch(game, "Modo jogo automático",
            "Quando um jogo ocupa a tela, a ilha aplica as ações abaixo sem tirar o foco. Vídeo e trabalho em tela cheia não contam.",
            () => S.GameMode, v => S.GameMode = v, SettingsChange.Behavior, "tela cheia desempenho");
        void Reduce(string title, string help, GameActions flag) => Switch(game, title, help,
            () => (S.GameDefaultActions & flag) != 0,
            v => S.GameDefaultActions = v ? S.GameDefaultActions | flag : S.GameDefaultActions & ~flag,
            SettingsChange.Behavior, "jogo", () => S.GameMode);
        Reduce("Cortar animações decorativas", "As transições viram corte seco.", GameActions.QuietAnimations);
        Reduce("Desligar os olhos", "Durante a partida.", GameActions.HideEyes);
        Reduce("Segurar avisos", "Ficam em Notificações e chegam num resumo ao sair.", GameActions.HoldBanners);
        Reduce("Pausar consultas", "Clima, calendário, agentes e atualizações.", GameActions.PauseServices);

        ProfilesSection();

        var energy = Section("Energia");
        Switch(energy, "Economia em bateria fraca",
            "Abaixo de 20%, a ilha desliga o espectro e o indicador de volume e pausa clima e calendário até voltar à tomada.",
            () => S.AutoEco, v => S.AutoEco = v, SettingsChange.Service, "bateria desempenho");
    }

    void ProfilesSection()
    {
        var profiles = Section("Perfis por aplicativo");
        var app = K.Box("Processo (ex.: cs2)");
        app.Width = 200;
        app.Height = 34;
        app.Padding = new Thickness(12, 0, 12, 0);
        app.FontSize = K.Snap(13);
        AutomationProperties.SetName(app, "Processo do aplicativo");
        void Add()
        {
            string raw = app.Text.Trim();
            if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) raw = raw[..^4];
            if (raw.Length == 0) return;
            if (!S.GameProfiles.Any(x => string.Equals(x.App, raw, StringComparison.OrdinalIgnoreCase)))
                S.GameProfiles.Add(new GameProfile { App = raw });
            app.Text = "";
            Changed(SettingsChange.Behavior);
        }
        app.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
        var add = SettingsUi.MakeButton("Adicionar perfil", Add);
        add.Margin = new Thickness(8, 0, 0, 0);
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(app);
        panel.Children.Add(add);
        Row(profiles, "Exceções", "Para um jogo que a ilha não reconheceu ou um app que não é jogo. Use o nome do processo, sem .exe; sem nenhuma ação marcada, ele fica fora.",
            panel, "jogo perfil processo");

        var list = new StackPanel();
        Row(profiles, "", index: false).Below(list);
        string? drawn = null;
        _syncs.Add(() =>
        {
            string now = string.Join("|", S.GameProfiles.Select(p => p.App + ":" + (int)p.Actions));
            if (now == drawn) return;
            // Só remonta quando entra ou sai um perfil; marcar uma ação repinta a própria pílula (e mantém o foco).
            if (drawn != null && Apps(drawn) == Apps(now)) { drawn = now; return; }
            drawn = now;
            list.Children.Clear();
            if (S.GameProfiles.Count == 0)
            {
                list.Children.Add(SettingsUi.Wrapped("Nenhum perfil ainda: todos os apps em tela cheia usam as ações acima.", 12, K.Label));
                return;
            }
            foreach (var profile in S.GameProfiles.ToList()) list.Children.Add(ProfileRow(profile));
        });
        static string Apps(string signature) => string.Join("|", signature.Split('|').Select(p => p.Split(':')[0]));
    }

    FrameworkElement ProfileRow(GameProfile profile)
    {
        var name = K.T(profile.App, 13.6, K.Fg, true);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = profile.App;
        name.Margin = new Thickness(0, 0, 12, 0);
        var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        chips.Children.Add(FlagChip(profile, GameActions.HideEyes, "Olhos", "desligar os olhos"));
        chips.Children.Add(FlagChip(profile, GameActions.QuietAnimations, "Animações", "cortar animações decorativas"));
        chips.Children.Add(FlagChip(profile, GameActions.HoldBanners, "Avisos", "segurar avisos"));
        chips.Children.Add(FlagChip(profile, GameActions.PauseServices, "Consultas", "pausar consultas periódicas"));
        var remove = SettingsUi.MakeButton("Remover", () =>
        {
            S.GameProfiles.Remove(profile);
            Changed(SettingsChange.Behavior);
        });
        AutomationProperties.SetName(remove, "Remover o perfil de " + profile.App);
        remove.Margin = new Thickness(8, 0, 0, 0);
        chips.Children.Add(remove);
        var row = K.Cols("*", "auto");
        row.Margin = new Thickness(0, 4, 0, 4);
        row.Children.Add(name);
        row.Children.Add(chips.At(col: 1));
        return row;
    }

    FrameworkElement FlagChip(GameProfile profile, GameActions flag, string label, string what)
    {
        var text = K.Lbl(label, 12, K.Dim, true);
        var face = new Border
        {
            Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(11, 0, 11, 0),
            BorderThickness = new Thickness(1), Child = text
        };
        var chip = new ToggleButton
        {
            Template = SettingsUi.ToggleTemplate, Content = face, FocusVisualStyle = K.Ring, Cursor = Cursors.Hand,
            Margin = new Thickness(4, 0, 0, 0), ToolTip = $"{char.ToUpper(what[0])}{what[1..]} neste app",
            IsChecked = (profile.Actions & flag) != 0
        };
        AutomationProperties.SetName(chip, $"{profile.App}: {what}");
        void Paint()
        {
            bool on = chip.IsChecked == true;
            face.Background = on ? K.AccentTint(0x1F) : chip.IsMouseOver ? K.RowHover : K.Bg;
            face.BorderBrush = on ? K.AccentTint(0x8C) : K.Stroke;
            text.Foreground = on ? K.Accent : K.Dim;
        }
        void Set(bool on)
        {
            profile.Actions = on ? profile.Actions | flag : profile.Actions & ~flag;
            Paint();
            Changed(SettingsChange.Behavior);
        }
        chip.Checked += (_, _) => Set(true);
        chip.Unchecked += (_, _) => Set(false);
        chip.MouseEnter += (_, _) => Paint();
        chip.MouseLeave += (_, _) => Paint();
        Interaction.Press(chip, 0.96);
        Paint();
        return chip;
    }

    // ---------------- Privacidade e dados ----------------

    public void Privacy()
    {
        var mic = Section("Microfone");
        Switch(mic, "Monitorar uso do microfone", "Mostra qual app está usando. O áudio não é gravado.",
            () => S.MonitorMicrophone, v => S.MonitorMicrophone = v, SettingsChange.Service, "sensor privacidade");

        var screen = Section("Tela compartilhada");
        Switch(screen, "Esconder a ilha em gravações",
            "Prints, gravações, chamadas e acesso remoto não mostram a ilha nem esta janela. Você continua vendo tudo.",
            () => S.HideFromCapture, v => { S.HideFromCapture = v; ScreenCapture.ApplyAll(); }, SettingsChange.Service, "print captura reunião transmissão privacidade obs");

        var clipboard = Section("Área de transferência");
        Switch(clipboard, "Guardar histórico",
            "Fica na memória e some ao sair. Só os itens fixados vão para o disco; senhas marcadas como privadas são ignoradas.",
            () => S.ClipboardHistoryEnabled, v => S.ClipboardHistoryEnabled = v, SettingsChange.Service, "copiar prateleira");
        Slider(clipboard, "Itens no histórico", "Sem contar os fixados.", 10, 100, () => S.ClipboardMax, v => S.ClipboardMax = (int)v,
            new AppSettings().ClipboardMax, "", SettingsChange.Service, keys: "copiar", when: () => S.ClipboardHistoryEnabled);
        Action<string> clipStatus = _ => { };
        Row(clipboard, "Limpar histórico", "Apaga o que foi copiado; os itens fixados ficam.", SettingsUi.MakeButton("Limpar", () =>
        {
            Svc.Clipboard.ClearUnpinned();
            clipStatus("Histórico limpo. Os itens fixados ficaram.");
        }), "área de transferência apagar copiar");
        clipStatus = clipboard.Status();

        var net = Section("O que usa a internet");
        Switch(net, "Clima", "Open-Meteo: o nome da cidade e as coordenadas dela.",
            () => S.WeatherOn, v => S.ChooseOnline(s => s.WeatherEnabled = v), SettingsChange.Service, "internet rede envio privacidade");
        Switch(net, "Letras", "LRCLIB: título, artista, álbum e duração da faixa.",
            () => S.LyricsOn, v => S.ChooseOnline(s => s.LyricsEnabled = v), SettingsChange.Service, "internet rede envio privacidade");
        Switch(net, "Capas de vídeo", "O título do que toca no navegador vai para o YouTube, ou o endereço do vídeo para o site dele.",
            () => S.VideoCoversOn, v => S.ChooseOnline(s => s.VideoCoversEnabled = v), SettingsChange.Service, "internet rede envio privacidade miniatura");
        Online(net, "Calendários e agentes de IA", "Só os endereços que você cadastrou.");
        Online(net, "IA do Orb", "Só se você ligar uma: a fala que os comandos prontos não entenderam e a pergunta a pesquisar.");
        Online(net, "Atualizações", Packaged.Is ? "Pela Microsoft Store." : "Consulta e download no GitHub.");

        BackupSection();
        LocalDataSection();
    }

    void Online(SettingsSection section, string title, string help)
        => Row(section, title, help, keys: "internet rede envio privacidade");

    void BackupSection()
    {
        var backup = Section("Backup");
        Switch(backup, "Backup automático diário", "Guarda os 7 mais recentes neste computador. Só servem nesta conta do Windows.",
            () => S.AutoBackup, v => S.AutoBackup = v, SettingsChange.Service, "backup cópia");

        var buttons = new List<Button>();
        Action<string> status = _ => { };
        async void Export(Func<Task<string>> export)
        {
            try
            {
                foreach (var b in buttons) b.IsEnabled = false;
                string file = await export();
                if (Dead) return;
                status(Backup.LastMessage ?? (file.Length > 0 ? $"Backup salvo ({Path.GetFileName(file)})." : "Exportação cancelada."));
            }
            catch (Exception e)
            {
                Log.Write(e);
                if (!Dead) status("Não foi possível exportar.");
            }
            finally
            {
                if (!Dead) foreach (var b in buttons) b.IsEnabled = true;
            }
        }
        void ExportPlain(bool portable)
        {
            _win.Flush();
            Export(() => Backup.ExportAsync(portable));
        }
        void ExportProtected()
        {
            _win.Flush();
            var password = PasswordDialog.Create(_win);
            if (Dead) return;
            if (password == null) status("Exportação cancelada.");
            else Export(() => Backup.ExportProtectedAsync(password));
        }
        void Import(bool withoutClipboard)
        {
            int count = Backup.Import(withoutClipboard, wrong => PasswordDialog.Ask(_win, wrong));
            status(Backup.LastMessage ?? (count > 0 ? $"Restauração agendada ({count} arquivos). Reinicie para aplicar." : "Importação cancelada."));
        }

        var export = Row(backup, "Exportar",
            "Com senha (recomendado): para outro computador ou para guardar uma cópia. Sem a senha, ninguém lê.\n"
            + "Portátil: o mesmo conteúdo, mas quem tiver o arquivo consegue ler.\n"
            + "Local: também leva os itens fixados (os outros dois não) e só serve nesta conta do Windows.",
            keys: "backup salvar cópia portátil local senha criptografado cifrado");
        var import = Row(backup, "Importar",
            "Se o backup tiver senha, ela é pedida. Sem fixados mantém os fixados deste perfil. Atalhos, endereços, contatos e permissões diferentes dos deste PC são perguntados antes. Reinicie para aplicar: arquivos externos são guardados como referências.",
            keys: "backup restaurar senha criptografado cifrado");
        Button Make(string text, Action click)
        {
            var b = SettingsUi.MakeButton(text, click);
            b.Margin = new Thickness(0, 2, 8, 2);
            buttons.Add(b);
            return b;
        }
        var exports = new WrapPanel();
        exports.Children.Add(Make("Exportar com senha…", ExportProtected));
        exports.Children.Add(Make("Exportar portátil…", () => ExportPlain(true)));
        exports.Children.Add(Make("Exportar local…", () => ExportPlain(false)));
        export.Below(exports);
        var imports = new WrapPanel();
        imports.Children.Add(Make("Importar dados…", () => Import(false)));
        imports.Children.Add(Make("Importar sem fixados…", () => Import(true)));
        import.Below(imports);
        status = backup.Status();
    }

    void LocalDataSection()
    {
        var data = Section("Dados neste computador");
        Row(data, "Pasta de dados",
            "Notas, tarefas, agenda, contatos e bandeja ficam cifrados para esta conta do Windows. Se a senha dela for redefinida à força, podem não abrir mais: guarde um backup com senha.",
            SettingsUi.MakeButton("Abrir pasta", () =>
            {
                try { Process.Start(new ProcessStartInfo(Native.Explorer, $"\"{Settings.DataDir}\"") { UseShellExecute = true }); }
                catch (Exception e) { Log.Write(e); }
            }), "arquivos explorador");
        Action<string> status = _ => { };
        Row(data, "Notificações", "Apaga as que a ilha guardou.",
            SettingsUi.MakeButton("Limpar notificações", () => { Hub.ClearInbox(); status("Notificações apagadas."); }), "avisos inbox apagar");
        Row(data, "Excluir dados e backups", "Apaga o que você guardou no app e o fecha. Os ajustes ficam.",
            SettingsUi.MakeButton("Excluir dados e backups…", () =>
            {
                if (Confirm("Apagar permanentemente notas, tarefas, agenda local, histórico de foco e água, bandeja, itens fixados, contatos do WhatsApp, letras em cache, registros e backups automáticos? Os ajustes serão mantidos. O aplicativo será fechado.",
                        MessageBoxImage.Warning) && Application.Current is App app)
                {
                    app.DeleteDataOnExit = true;
                    app.Shutdown();
                }
            }, danger: true), "apagar remover backup");
        status = data.Status();
    }

    // ---------------- Diagnóstico ----------------

    public void DiagnosticsPage()
    {
        HealthSection();
        IslandSection();
    }

    void HealthSection()
    {
        var health = Section("Saúde do app");
        var box = new StackPanel();
        void Refresh()
        {
            box.Children.Clear();
            void Line(string label, string value, Brush tone)
            {
                if (box.Children.Count > 0) box.Children.Add(new Border { Height = 1, Background = K.Stroke });
                var g = K.Cols("*", "auto");
                g.Margin = new Thickness(0, 8, 0, 8);
                var l = K.T(label, 12.8, K.Label);
                l.VerticalAlignment = VerticalAlignment.Center;
                l.ToolTip = label;
                l.Margin = new Thickness(0, 0, 16, 0);
                g.Children.Add(l);
                var v = K.T(value, 12, tone);
                v.VerticalAlignment = VerticalAlignment.Center;
                v.TextAlignment = TextAlignment.Right;
                v.MaxWidth = 440;
                v.ToolTip = value;
                g.Children.Add(v.At(col: 1));
                box.Children.Add(g);
            }

            Line("Sessão", $"{Diagnostics.Uptime:h\\:mm\\:ss} · {Diagnostics.Errors} erro(s) · {MotionStats.LongFrames}/{MotionStats.Frames} quadros longos", K.Fg);
            Line("Desempenho", Perf.Line() + (Eco.Active ? $" · economia: {Eco.Reason}" : ""), K.Fg);
            Line("Modo jogo", Game.Line(), K.Fg);
            // Um serviço pode parar sem lançar exceção: aqui aparece o último sinal de vida.
            foreach (var w in Health.All)
            {
                var summary = w.Summary(DateTime.Now);
                var detail = summary.StartsWith(w.Title, StringComparison.Ordinal) ? summary[w.Title.Length..].TrimStart(' ', '·') : summary;
                Line(w.Title, detail, w.Broken ? K.Red : K.Dim);
            }
            var top = Diagnostics.Top(6);
            if (top.Count == 0) Line("Erros", "nenhum nesta sessão", K.Dim);
            foreach (var (sig, n) in top) Line(sig, $"{n}×", K.Dim);
            var last = Diagnostics.Recent(1).FirstOrDefault();
            if (last != null) Line("Último erro", last.At.ToString("HH:mm:ss"), K.Label);
        }
        Refresh();
        Row(health, "", keys: "erros desempenho memória serviços", searchTitle: "Saúde do app").Below(box);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Refresh();
        _show.Add(() => { Refresh(); timer.Start(); });
        _hide.Add(timer.Stop);

        Action<string> status = _ => { };
        Actions(health, "Relatório de diagnóstico", "copiar issue erro registro log suporte",
            SettingsUi.MakeButton("Copiar relatório", () =>
            {
                try { Clipboard.SetText(Diagnostics.Report()); status("Relatório copiado. Cole numa issue ou mande para quem te atende."); }
                catch (Exception e) { Log.Write(e); status("Não foi possível copiar o relatório."); }
            }),
            SettingsUi.MakeButton("Abrir issue com o relatório", () =>
            {
                try
                {
                    // Nada é enviado sozinho: o navegador abre a issue escrita e o usuário decide.
                    Process.Start(new ProcessStartInfo(Diagnostics.OpenIssueUrl(Diagnostics.Report())) { UseShellExecute = true });
                    status("Relatório montado sem caminhos do seu computador. Confira e envie na aba que abriu.");
                }
                catch (Exception e) { Log.Write(e); status("Não foi possível abrir o navegador."); }
            }),
            SettingsUi.MakeButton("Limpar registro", () => { Diagnostics.Clear(); Refresh(); status("Registro limpo."); }));
        status = health.Status();
    }

    void IslandSection()
    {
        var section = Section("A ilha não aparece?");
        var island = IslandWindow.Instance;
        if (island == null)
        {
            Row(section, "A ilha não está rodando nesta sessão", keys: "sumiu invisível");
            return;
        }
        var seen = island.Health();
        bool broken = seen is { Visible: false };
        Info(section, "Estado", broken ? seen.Text : "Visível, nada a corrigir", broken ? K.Red : K.Fg, "sumiu invisível");
        Info(section, "Posição", island.Describe(), K.Dim, "monitor");
        Action<string> status = _ => { };
        Row(section, "Trazer a ilha de volta", $"Ao topo do monitor principal, como {Hotkeys.Rescue}.", SettingsUi.MakeButton("Trazer", () =>
        {
            // Defeito detectado: conserta só ele. Visível mas não achada: o mesmo resgate do Ctrl+Alt+Home.
            var now = island.Health();
            if (now.Visible) island.Recenter(); else island.Fix(now);
            status("Ilha trazida ao topo do monitor principal.");
        }), "sumiu recuperar");
        status = section.Status();
    }
}
