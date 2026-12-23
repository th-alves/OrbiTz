using System.Windows.Automation;

namespace TzIsland;

/// <summary>Grupo ILHA: aparência, movimento, comportamento e ilha recolhida.</summary>
sealed partial class SettingsPage
{
    // ---------------- Aparência ----------------

    public void Appearance()
    {
        var preview = Section("Prévia");
        var stage = new IslandPreview();
        Row(preview, "", keys: "vidro amostra", searchTitle: "Prévia da ilha").Below(stage);
        stage.Margin = new Thickness(6);   // vai quase até a borda do cartão, com o raio concêntrico
        _syncs.Add(stage.Sync);

        var style = Section("Estilo");
        Choices(style, "Formato", "", new[] { ("Clássico", IslandStyle.Classic), ("Flutuante", IslandStyle.Floating) },
            () => S.Style, v => S.Style = v, FormatCard, SettingsChange.Look | SettingsChange.Layout, "notch cápsula estilo");
        var theme = Choices(style, "Tema", "", new[] { ("Liquid Glass", IslandLook.LiquidGlass), ("Dark Glass", IslandLook.DarkGlass), ("Solid Black", IslandLook.SolidBlack) },
            () => S.Look, v => S.Look = v, ThemeCard, SettingsChange.Look, "vidro material preto");
        _syncs.Add(() => theme.SetHelp(S.Look switch
        {
            IslandLook.LiquidGlass => "Vidro claro, com reflexo no topo e desfoque amplo.",
            IslandLook.DarkGlass => "Vidro fumê, mais denso e mate, com desfoque curto.",
            _ => "Preto opaco, sem captura da tela nem desfoque."
        }));
        AccentRow(style);

        var glass = Section("Vidro");
        bool Glass() => S.Look != IslandLook.SolidBlack;
        const string Solid = "Não vale no tema Solid Black, que é preto opaco.";
        var opacity = Slider(glass, "Opacidade do vidro", "Quanto o vidro cobre o que está atrás.", 1, 100,
            () => Math.Round(S.Opacity * 100), v => S.Opacity = v / 100, Math.Round(new AppSettings().Opacity * 100), "%",
            SettingsChange.Look, preview: true, keys: "vidro transparência", when: Glass);
        var blur = Slider(glass, "Desfoque", "Quanto o fundo fica borrado. Zero deixa o vidro transparente.", 0, 60,
            () => S.BlurAmount, v => S.BlurAmount = v, new AppSettings().BlurAmount, "px",
            SettingsChange.Look, preview: true, keys: "vidro borrão", when: Glass);
        _syncs.Add(() =>
        {
            opacity.SetHelp(Glass() ? "Quanto o vidro cobre o que está atrás." : Solid);
            blur.SetHelp(Glass() ? "Quanto o fundo fica borrado. Zero deixa o vidro transparente." : Solid);
        });
        Switch(glass, "Sombra externa", "Halo escuro em volta da ilha aberta. Só no formato Flutuante.", () => S.WindowShadow, v => S.WindowShadow = v,
            SettingsChange.Look, "halo", () => S.Style == IslandStyle.Floating);

        var top = Section("Topo da ilha aberta");
        var battery = Switch(top, "Nível da bateria", "", () => S.ShowBattery, v => S.ShowBattery = v,
            SettingsChange.Service, "notebook carga cápsula porcentagem", () => Svc.Battery.HasBattery);
        _syncs.Add(() => battery.SetHelp(Svc.Battery.HasBattery
            ? "Cápsula com a carga, ao lado da data. Fica verde carregando e vermelha com 20% ou menos."
            : "Este PC não tem bateria, então o indicador já fica escondido."));

        SizeSection();
        PositionSection();
    }

    void SizeSection()
    {
        var size = Section("Tamanho");
        var d = new AppSettings();
        var open = Slider(size, "Ilha aberta", "", 86, 118,
            () => Math.Clamp(S.ExpandedWidth / AppSettings.DefaultExpandedWidth * 100, 86, 118),
            pct =>
            {
                S.ExpandedWidth = Math.Clamp(AppSettings.DefaultExpandedWidth * pct / 100, Placement.ManualMinWidth, Placement.ManualMaxWidth);
                S.ExpandedHeight = Math.Clamp(AppSettings.DefaultExpandedHeight * pct / 100, Placement.ManualMinHeight, Placement.ManualMaxHeight);
            }, 100, "%", SettingsChange.Layout, preview: true, keys: "largura altura dimensões escala");
        var closed = Slider(size, "Ilha recolhida", "", 95, 240,
            () => Math.Clamp(S.CollapsedWidth / d.CollapsedWidth * 100, 95, 240),
            pct =>
            {
                S.CollapsedWidth = Math.Clamp(d.CollapsedWidth * pct / 100, Placement.ManualMinCollapsedWidth, Placement.ManualMaxCollapsedWidth);
                S.CollapsedHeight = Math.Clamp(d.CollapsedHeight * pct / 100, Placement.ManualMinCollapsedHeight, Placement.ManualMaxCollapsedHeight);
            }, 100, "%", SettingsChange.Layout, keys: "largura altura dimensões escala");

        var openFields = SizeFields(size, "Ilha aberta: largura e altura", () => S.ExpandedWidth, () => S.ExpandedHeight,
            (w, h) => { S.ExpandedWidth = w; S.ExpandedHeight = h; }, preview: true,
            Placement.ManualMinWidth, Placement.ManualMaxWidth, Placement.ManualMinHeight, Placement.ManualMaxHeight);
        var closedFields = SizeFields(size, "Ilha recolhida: largura e altura", () => S.CollapsedWidth, () => S.CollapsedHeight,
            (w, h) => { S.CollapsedWidth = w; S.CollapsedHeight = h; }, preview: false,
            Placement.ManualMinCollapsedWidth, Placement.ManualMaxCollapsedWidth, Placement.ManualMinCollapsedHeight, Placement.ManualMaxCollapsedHeight);

        Switch(size, "Largura e altura separadas", "Desligado, as duas mudam juntas e o conteúdo continua encaixado.",
            () => S.ManualSize, v => S.ManualSize = v, SettingsChange.Layout, "livre manual pixels");

        var warn = Row(size, "", index: false);
        var warnText = SettingsUi.Wrapped("", 12, K.Orange);
        AutomationProperties.SetLiveSetting(warnText, AutomationLiveSetting.Polite);
        warn.Below(warnText);

        _syncs.Add(() =>
        {
            bool manual = S.ManualSize;
            open.Visibility = closed.Visibility = manual ? Visibility.Collapsed : Visibility.Visible;
            openFields.Visibility = closedFields.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
            open.SetHelp($"Hoje: {S.ExpandedWidth:0} × {S.ExpandedHeight:0} px.");
            closed.SetHelp($"Hoje: {S.CollapsedWidth:0} × {S.CollapsedHeight:0} px.");
            string text = FitWarning();
            warnText.Text = text;
            warn.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        });

        Row(size, "Restaurar tamanho padrão", "Volta a ilha aberta e a recolhida às medidas originais.", SettingsUi.MakeButton("Restaurar…", () =>
        {
            var def = new AppSettings();
            if (!Confirm($"Voltar o tamanho da ilha ao padrão ({def.ExpandedWidth:0}×{def.ExpandedHeight:0} aberta, {def.CollapsedWidth:0}×{def.CollapsedHeight:0} recolhida)?",
                    MessageBoxImage.Question) || Dead) return;
            S.ExpandedWidth = def.ExpandedWidth; S.ExpandedHeight = def.ExpandedHeight;
            S.CollapsedWidth = def.CollapsedWidth; S.CollapsedHeight = def.CollapsedHeight;
            S.ManualSize = def.ManualSize;
            Changed(SettingsChange.Layout, preview: true);
        }), "dimensões voltar");
    }

    /// <summary>Largura × altura em px. Grava só ao sair do campo ou no Enter: a ilha não pula a cada tecla.</summary>
    SettingsRow SizeFields(SettingsSection section, string title, Func<double> getW, Func<double> getH, Action<double, double> set,
        bool preview, double wMin, double wMax, double hMin, double hMax)
    {
        TextBox Number(string name)
        {
            var t = SettingsUi.ValueBox(name);
            t.MaxLength = 5;
            return t;
        }
        var fw = Number(title + ": largura");
        var fh = Number(title + ": altura");
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var times = K.Lbl("×", 12, K.Label, false);
        times.Margin = new Thickness(8, 0, 8, 0);
        var unit = K.Lbl("px", 12, K.Label, false);
        unit.Margin = new Thickness(8, 0, 0, 0);
        panel.Children.Add(SettingsUi.Pill(fw, 64));
        panel.Children.Add(times);
        panel.Children.Add(SettingsUi.Pill(fh, 64));
        panel.Children.Add(unit);
        var row = Row(section, title, $"De {wMin:0}×{hMin:0} a {wMax:0}×{hMax:0}.", panel, "dimensões pixels tamanho");

        string shownW = "", shownH = "";
        void Read()
        {
            fw.Text = shownW = getW().ToString("0", CultureInfo.InvariantCulture);
            fh.Text = shownH = getH().ToString("0", CultureInfo.InvariantCulture);
        }
        void Commit()
        {
            if (Dead || (fw.Text == shownW && fh.Text == shownH)) return;
            if (double.TryParse(fw.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var w)
                && double.TryParse(fh.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
            {
                shownW = fw.Text; shownH = fh.Text;
                set(Math.Round(Math.Clamp(w, wMin, wMax)), Math.Round(Math.Clamp(h, hMin, hMax)));
                Read();
                Changed(SettingsChange.Layout, preview);
            }
            else Read();
        }
        foreach (var field in new[] { fw, fh })
        {
            var f = field;
            f.LostKeyboardFocus += (_, _) => Commit();
            f.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); f.SelectAll(); } };
            f.GotKeyboardFocus += (_, _) => f.SelectAll();
        }
        _commits.Add(Commit);
        _syncs.Add(() => { if (!fw.IsKeyboardFocused && !fh.IsKeyboardFocused) Read(); });
        return row;
    }

    /// <summary>Monitor cujo tamanho vale para os avisos: o escolhido, ou o da posição livre.</summary>
    static System.Windows.Forms.Screen ActiveScreen()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (S.Anchor == IslandAnchor.Custom)
            return System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)S.CustomX, (int)S.CustomY));
        return screens[Math.Clamp(S.Monitor, 0, screens.Length - 1)];
    }

    /// <summary>Aviso do modo livre: o tamanho digitado não cabe no monitor ativo. Em DIPs, como os campos.</summary>
    static string FitWarning()
    {
        if (!S.ManualSize) return "";
        var sc = ActiveScreen();
        double dpi = Native.ScaleFor(sc.Bounds) ?? 1;
        var area = new System.Windows.Int32Rect(sc.Bounds.X, sc.Bounds.Y, sc.Bounds.Width, sc.Bounds.Height);
        var parts = new List<string>();
        void Check(string label, double w, double h, double minW, double minH)
        {
            var (fw, fh) = Placement.FitSize(w, h, area, dpi, minW, minH);
            if (fw >= w && fh >= h) return;
            var fits = new List<string>();
            if (fw < w) fits.Add($"{fw:0} de largura");
            if (fh < h) fits.Add($"{fh:0} de altura");
            parts.Add($"{label} cabe até {string.Join(" e ", fits)}");
        }
        Check("aberta", S.ExpandedWidth, S.ExpandedHeight, Placement.ManualMinWidth, Placement.ManualMinHeight);
        Check("recolhida", S.CollapsedWidth, S.CollapsedHeight, Placement.ManualMinCollapsedWidth, Placement.ManualMinCollapsedHeight);
        if (parts.Count == 0) return "";
        string zoom = Math.Abs(dpi - 1) < 0.01 ? "" : $" a {Math.Round(dpi * 100)}%";
        return $"Não cabe na tela de {sc.Bounds.Width}×{sc.Bounds.Height}{zoom}: {string.Join("; ", parts)}.";
    }

    void PositionSection()
    {
        var position = Section("Posição");
        Segmented(position, "Alinhamento", "Onde a ilha fica no topo da tela.",
            new[] { ("Centro", IslandAnchor.TopCenter), ("Esquerda", IslandAnchor.TopLeft), ("Direita", IslandAnchor.TopRight), ("Livre", IslandAnchor.Custom) },
            () => S.Anchor, v => S.Anchor = v, SettingsChange.Layout, "posição arrastar canto");

        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            var names = screens.Select((s, i) => $"Monitor {i + 1}{(s.Primary ? " (principal)" : "")}").ToArray();
            int primary = Math.Max(0, Array.FindIndex(screens, s => s.Primary));
            int Current() => S.Monitor < 0 ? primary : Math.Min(S.Monitor, names.Length - 1);
            void Pick(int v)
            {
                S.Monitor = v;
                var all = System.Windows.Forms.Screen.AllScreens;
                if (v < 0 || v >= all.Length) return;
                var b = all[v].Bounds;
                // Posição livre: escolher o monitor leva a ilha ao topo centrado nele.
                if (S.Anchor == IslandAnchor.Custom)
                {
                    S.CustomX = b.Left + b.Width / 2.0;
                    S.CustomY = b.Top;
                }
                // O tamanho livre vale para todos os monitores: num menor, a ilha reduz ao que cabe.
                Placement.FitManualSizes(S, new System.Windows.Int32Rect(b.X, b.Y, b.Width, b.Height), Native.ScaleFor(b) ?? 1);
            }
            const string Help = "Em qual tela a ilha aparece.";
            if (names.Length <= 3)
                Segmented(position, "Monitor", Help, names.Select((n, i) => (n, i)).ToArray(), Current, Pick, SettingsChange.Layout, "tela");
            else
            {
                var list = new Dropdown("Monitor") { Width = 200, VerticalAlignment = VerticalAlignment.Center };
                list.Picked += i => { Pick(i); Changed(SettingsChange.Layout); };
                Row(position, "Monitor", Help, list, "tela");
                _syncs.Add(() => list.SetItems(names, Current(), true));
            }
        }

        Switch(position, "Permitir arrastar", "Arraste a ilha para mudá-la de lugar.", () => S.AllowDrag, v => S.AllowDrag = v,
            SettingsChange.Behavior, "mover reposicionar");
    }

    // ---- cartões de escolha com miniatura ----

    SettingsRow Choices<T>(SettingsSection section, string title, string help, (string, T)[] items, Func<T> get, Action<T> set,
        Func<T, FrameworkElement> art, SettingsChange kind, string keys) where T : notnull
    {
        var wrap = new WrapPanel();
        AutomationProperties.SetName(wrap, title);
        var group = new ChoiceGroup<T>(wrap);
        foreach (var (name, value) in items)
        {
            var label = K.Lbl(name, 12, K.Dim, true);
            label.Margin = new Thickness(0, 8, 0, 0);
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(art(value));
            col.Children.Add(label);
            var card = new Border
            {
                Width = 140, Height = 88, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 4), Child = col
            };
            group.Add(value, title + ": " + name, card, (on, hover, enabled) =>
            {
                card.Background = on ? K.AccentTint(0x1F) : hover ? K.RowHover : K.Bg;
                card.BorderBrush = on ? K.Accent : K.Stroke;
                label.Foreground = on ? K.Accent : hover ? K.Fg : K.Dim;
            });
        }
        var row = Row(section, title, help, null, keys);
        row.Below(wrap);
        group.Picked += v => { set(v); Changed(kind); };
        _hovers.Add(group.HoverForShot);
        _syncs.Add(() => group.Set(get()));
        return row;
    }

    /// <summary>Tela em miniatura: o Clássico nasce colado no topo, o Flutuante solto.</summary>
    static FrameworkElement FormatCard(IslandStyle style)
    {
        bool floating = style == IslandStyle.Floating;
        var island = new Border
        {
            Width = 44, Height = 12, Background = K.Fg, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, floating ? 6 : 0, 0, 0),
            CornerRadius = floating ? new CornerRadius(6) : new CornerRadius(0, 0, 7, 7)
        };
        return new Border
        {
            Width = 96, Height = 36, CornerRadius = new CornerRadius(6), Background = K.Raised,
            BorderBrush = K.StrokeHi, BorderThickness = new Thickness(0, 1, 0, 0), Child = island
        };
    }

    /// <summary>Os três materiais sobre o mesmo fundo colorido.</summary>
    static FrameworkElement ThemeCard(IslandLook look)
    {
        Brush material = look switch
        {
            IslandLook.LiquidGlass => new LinearGradientBrush(Color.FromArgb(0x70, 28, 30, 36), Color.FromArgb(0x90, 4, 5, 8), 90),
            IslandLook.DarkGlass => new SolidColorBrush(Color.FromArgb(0xD9, 6, 6, 8)),
            _ => Brushes.Black
        };
        var pill = new Border
        {
            Width = 64, Height = 20, CornerRadius = new CornerRadius(10), Background = material,
            BorderThickness = new Thickness(1), BorderBrush = look == IslandLook.LiquidGlass ? K.CardStrokeHi : K.Stroke
        };
        var stage = new Grid { Width = 96, Height = 36 };
        stage.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = new LinearGradientBrush(((SolidColorBrush)K.Violet).Color, ((SolidColorBrush)K.Sky).Color, 0)
        });
        stage.Children.Add(pill);
        return stage;
    }

    void AccentRow(SettingsSection section)
    {
        var wrap = new WrapPanel();
        AutomationProperties.SetName(wrap, "Cor de destaque");
        var group = new ChoiceGroup<string>(wrap);
        foreach (var (id, name, color) in K.Accents)
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(color) };
            var ring = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center, Child = dot
            };
            var label = K.Lbl(name, 12, K.Label, false);
            label.Margin = new Thickness(0, 6, 0, 0);
            var col = new StackPanel { Width = 78, Background = K.Clear, Margin = new Thickness(0, 0, 4, 4), ToolTip = name };
            col.Children.Add(ring);
            col.Children.Add(label);
            group.Add(id, name, col, (on, hover, enabled) =>
            {
                ring.BorderBrush = on ? K.Fg : hover ? K.CardStrokeHi : K.Clear;
                label.Foreground = on || hover ? K.Fg : K.Label;
            });
        }
        var row = Row(section, "Cor de destaque", "", null, "tema cor");
        row.Below(wrap);
        group.Picked += id =>
        {
            S.AccentId = id;
            K.SetAccent(id);
            Changed(SettingsChange.Look);
        };
        _hovers.Add(group.HoverForShot);
        _syncs.Add(() => group.Set(S.AccentId));
    }

    // ---------------- Movimento ----------------

    public void MotionPage()
    {
        var anim = Section("Transições");
        var system = SettingsUi.MakeButton("Abrir ajuste do Windows", () => OpenShell("ms-settings:easeofaccess-visualeffects"));
        var warn = Row(anim, "Animações desligadas no Windows", "Com os efeitos de animação desligados no sistema, a ilha também fica parada.",
            system, "reduzir movimento");
        _syncs.Add(() => warn.Visibility = SystemMotion.Reduced ? Visibility.Visible : Visibility.Collapsed);

        Switch(anim, "Animações", "Movimento com molas ao abrir, recolher e trocar de página.", () => S.Animations, v => S.Animations = v,
            SettingsChange.Motion, "mola física");
        var style = Segmented(anim, "Estilo ao abrir e fechar", "", AnimProfiles.All, () => S.IslandAnim, v => S.IslandAnim = v,
            SettingsChange.Motion, "mola fluida elástica cristal precisa bolha", () => S.Animations);
        _syncs.Add(() => style.SetHelp(AnimProfiles.Get(S.IslandAnim).Hint));
        Segmented(anim, "Intensidade", "O quanto a mola se mexe.", AnimProfiles.AllIntensity, () => S.MotionIntensity,
            v => S.MotionIntensity = v, SettingsChange.Motion, "mola discreto expressivo", () => S.Animations);
        Segmented(anim, "Velocidade ao recolher", "",
            new[] { ("Instantânea", CollapseMode.Instant), ("Rápida", CollapseMode.Fast), ("Suave", CollapseMode.Smooth) },
            () => S.CollapseSpeed, v => S.CollapseSpeed = v, SettingsChange.Motion, "fechar", () => S.Animations);
        var see = Row(anim, "Ver a animação", "A ilha abre e recolhe uma vez, com as escolhas acima.",
            SettingsUi.MakeButton("Ver agora", () => { _win.Flush(); Settings.RequestPreview(); }), "mola testar prévia");
        _syncs.Add(() => see.SetActive(S.Animations));

        var opening = Section("Abertura");
        Switch(opening, "Cometa ao abrir", "Na abertura do app, um cometa dá uma volta e bate na ilha.", () => S.CometIntro, v => S.CometIntro = v,
            SettingsChange.Service, "intro abertura");
        var comet = Row(opening, "Ver o cometa", "Toca a abertura sem reiniciar o app.",
            SettingsUi.MakeButton("Ver agora", () => { _win.Flush(); Settings.RequestCometPreview(); }), "abertura testar");
        _syncs.Add(() => comet.SetActive(S.Animate));

        var eyes = Section("Olhos");
        Switch(eyes, "Olhos na ilha", "Seguem o cursor com a ilha aberta e ficam mais calmos de madrugada, no foco e em tela cheia.",
            () => S.EyesEnabled, v => S.EyesEnabled = v, SettingsChange.Behavior, "expressões rosto");
        Segmented(eyes, "Frequência das expressões", "", EyeModes.All, () => S.EyesFrequency, v => S.EyesFrequency = v,
            SettingsChange.Behavior, "olhos", () => S.EyesEnabled);
    }

    // ---------------- Comportamento ----------------

    public void Behavior()
    {
        var open = Section("Abrir");
        Segmented(open, "Abrir a ilha ao", "Com \"Clicar\" ela não abre sem querer e os gestos ficam livres.",
            new[] { ("Clicar", 0), ("Passar o mouse", 1), ("Os dois", 2) },
            () => S.ExpandOnHover && S.ExpandOnClick ? 2 : S.ExpandOnHover ? 1 : 0,
            v => { S.ExpandOnHover = v != 0; S.ExpandOnClick = v != 1; }, SettingsChange.Behavior, "clique mouse");
        Slider(open, "Espera ao passar o mouse", "Tempo com o cursor parado antes de abrir.", 0, 600,
            () => S.HoverDelayMs, v => S.HoverDelayMs = (int)v, new AppSettings().HoverDelayMs, "ms",
            SettingsChange.Behavior, keys: "atraso", when: () => S.ExpandOnHover);

        var close = Section("Recolher");
        Switch(close, "Ilha fixa", "Fica aberta até você desligar. O alfinete da ilha e o menu do botão direito nela mudam a mesma opção.",
            () => S.PinIsland, v => S.PinIsland = v, SettingsChange.Behavior, "alfinete fixar");
        Slider(close, "Atraso ao tirar o mouse", "Conta a partir de quando o cursor sai da ilha.", 0, 2000,
            () => S.CollapseDelayMs, v => S.CollapseDelayMs = (int)v, new AppSettings().CollapseDelayMs, "ms",
            SettingsChange.Behavior, keys: "recolher fechar", when: () => !S.PinIsland);
        Slider(close, "Recolher por inatividade", "Fecha mesmo com o cursor parado em cima.", 0, 30,
            () => S.IdleCollapseSeconds, v => S.IdleCollapseSeconds = v, new AppSettings().IdleCollapseSeconds, "s",
            SettingsChange.Behavior, keys: "recolher fechar", when: () => !S.PinIsland, zero: "Nunca");

        var full = Section("Tela cheia");
        Segmented(full, "Em aplicativos em tela inteira", "O que a ilha faz quando um app ocupa a tela toda.",
            new[] { ("Ocultar", FullscreenMode.Hide), ("Sem expandir", FullscreenMode.NoExpand), ("Normal", FullscreenMode.Keep) },
            () => S.Fullscreen, v => S.Fullscreen = v, SettingsChange.Behavior, "jogo vídeo ocultar visível");
    }

    // ---------------- Ilha recolhida ----------------

    public void Collapsed()
    {
        var always = Section("Sempre à vista");
        Row(always, "Música e vídeo", "Capa e espectro ficam na ilha recolhida enquanto algo estiver tocando.",
            keys: "mídia espectro capa thumbnail", icon: SettingsUi.IconBadge("music"));
        Row(always, "Timers", "Timer, Pomodoro e Cronômetro mostram o tempo e a borda laranja em volta da ilha. Com música tocando, o tempo passa para a direita.",
            keys: "cronômetro pomodoro foco", icon: SettingsUi.IconBadge("timer"));

        var room = Section("Quando houver espaço");
        var download = Switch(room, "Download em andamento", "", () => S.ShowDownloadProgress, v => S.ShowDownloadProgress = v,
            SettingsChange.Service, "baixando barra progresso", () => S.WatchDownloads);
        _syncs.Add(() => download.SetHelp(S.WatchDownloads
            ? "Tamanho, velocidade e barra enquanto o arquivo baixa. Fica verde ao terminar."
            : "Para usar, ligue o monitoramento de Downloads em Integrações."));
        Slider(room, "Avisar compromisso da agenda",
            "Título e contagem regressiva antes do horário. Com música ou timer na ilha, chega como aviso.", 0, 60,
            () => S.AgendaAlertMinutes, v => S.AgendaAlertMinutes = (int)v, new AppSettings().AgendaAlertMinutes, "min",
            SettingsChange.Service, keys: "calendário antecedência", zero: "Desligado");

        var gestures = Section("Gestos");
        Switch(gestures, "Ativar gestos", "Funcionam com a ilha recolhida. Os de mídia só valem com algo tocando.",
            () => S.CollapsedGestures, v => S.CollapsedGestures = v, SettingsChange.Service, "mouse arrastar rolar");
        Gesture(gestures, "volume", "Rolar o mouse sobre a ilha", "Volume do sistema", () => S.CollapsedGestures, "som volume");
        Gesture(gestures, "play", "Clique do meio", "Tocar ou pausar", () => S.CollapsedGestures, "mídia play pausa");
        Gesture(gestures, "skip-forward", "Arrastar para a esquerda", "Próxima faixa", () => S.CollapsedGestures, "música pular");
        Gesture(gestures, "skip-back", "Arrastar para a direita", "Faixa anterior", () => S.CollapsedGestures, "música voltar");
        var move = Gesture(gestures, "move", "Ctrl + arrastar", "Mover a ilha", () => S.AllowDrag, "posição");
        _syncs.Add(() => move.SetHelp("Depende de \"Permitir arrastar\", em Aparência."));
    }

    SettingsRow Gesture(SettingsSection section, string icon, string gesture, string action, Func<bool> when, string keys)
    {
        var value = K.T(action, 12.8, K.Dim);
        value.VerticalAlignment = VerticalAlignment.Center;
        var badge = SettingsUi.IconBadge(icon);
        var row = Row(section, gesture, "", value, keys + " " + action, badge);
        row.Dim = on => { value.Foreground = on ? K.Dim : K.Muted; badge.Opacity = on ? 1 : 0.4; };
        _syncs.Add(() => row.SetActive(when()));
        return row;
    }
}
