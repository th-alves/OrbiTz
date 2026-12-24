using System.Windows.Automation;

namespace OrbiTz;

public sealed partial class IslandWindow
{
    // ---------------- Paleta de comandos (Ctrl+K) ----------------
    // Os módulos e as ações dependiam de saber onde clicar. Reaproveita o padrão de busca
    // das Notas e vira a porta de entrada para o controle por teclado e por CLI.
    sealed record PalCmd(string Title, string Hint, Action Run);
    readonly Border _palette = new()
    {
        Visibility = Visibility.Collapsed, Width = 430, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 26, 0, 0),
        Background = K.Hex("#F5141417"), BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(16), Padding = new Thickness(12)
    };
    TextBox? _palQuery;
    readonly StackPanel _palRows = new();
    readonly List<PalCmd> _palCmds = new();
    readonly List<PalCmd> _palShown = new();
    int _palSel;

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_palQuery))]
    void EnsurePalette()
    {
        if (_palQuery != null) return;
        _palQuery = K.Box("Digite um comando… (Ctrl+K)");
        _palQuery.FontSize = K.Snap(13); _palQuery.Height = 34; _palQuery.Margin = new Thickness(0, 0, 0, 8);
        AutomationProperties.SetName(_palQuery, "Buscar comando");
        _palQuery.TextChanged += (_, _) => FilterPalette();
        _palQuery.PreviewKeyDown += PaletteKeys;
        var stack = new StackPanel();
        stack.Children.Add(_palQuery);
        stack.Children.Add(_palRows);
        _palette.Child = stack;
    }

    public void TogglePalette()
    {
        if (_palette.Visibility == Visibility.Visible) ClosePalette(); else OpenPalette();
    }

    void OpenPalette()
    {
        EnsurePalette();
        if (_st != St.Expanded) Expand();
        BorrowKeyboard();
        FillPalette();
        _palQuery.Text = "";
        _palSel = 0;
        FilterPalette();
        _palette.Visibility = Visibility.Visible;
        _collapseT.Stop();
        Dispatcher.InvokeAsync(() => Keyboard.Focus(_palQuery), DispatcherPriority.Input);
    }

    void ClosePalette()
    {
        _palette.Visibility = Visibility.Collapsed;
        _palRows.Children.Clear();
    }

    void FillPalette()
    {
        _palCmds.Clear();
        foreach (var id in Modules.Order().Where(S.IsOn))
        {
            var pid = id;
            _palCmds.Add(new("Ir para " + Modules.Title(pid), "Página", () => ShowPage(pid)));
        }
        _palCmds.Add(new("Nova nota (captura rápida)", "Produtividade", QuickCapture));
        _palCmds.Add(new(Svc.Focus.Pomo.Running ? "Pausar Pomodoro" : "Iniciar Pomodoro", "Foco", () => { Svc.Focus.PomoToggle(); ShowPage("focus"); }));
        _palCmds.Add(new("Reiniciar Pomodoro", "Foco", () => Svc.Focus.PomoReset()));
        _palCmds.Add(new("Iniciar temporizador de 25 min", "Foco", () => { Svc.Focus.TimerSet(25); Svc.Focus.TimerStart(); ShowPage("focus"); }));
        _palCmds.Add(new("Parar temporizador", "Foco", () => Svc.Focus.TimerReset()));
        _palCmds.Add(new(Settings.Current.ManualDnd ? "Desligar Não perturbar" : "Ligar Não perturbar", "Notificações", () =>
        {
            Settings.Current.ManualDnd = !Settings.Current.ManualDnd;
            Settings.Save();
            Hub.EvaluateDnd();
        }));
        _palCmds.Add(new(Svc.Audio.Muted ? "Ativar som do sistema" : "Silenciar o sistema", "Som", () => Svc.Audio.Muted = !Svc.Audio.Muted));
        _palCmds.Add(new("Volume em 40%", "Som", () => Svc.Audio.Volume = 0.4f));
        _palCmds.Add(new("Trocar saída de áudio", "Som", () => ShowPage("mixer")));
        _palCmds.Add(new("Colar o último item fixado", "Área de transferência", () =>
        {
            var it = Svc.Clipboard.Items.FirstOrDefault(x => x.Pinned) ?? Svc.Clipboard.Items.FirstOrDefault();
            if (it == null) return;
            if (Svc.Clipboard.Copy(it)) Hub.Notify("Área de transferência", "Copiado", it.Preview.Length > 60 ? it.Preview[..60] + "…" : it.Preview);
        }));
        // Rotinas salvas (Configurações → Atalhos): cada uma é um comando na paleta.
        foreach (var r in Routine.Saved(Settings.Current.Routines)) _palCmds.Add(new("Rotina: " + r.Name, "Rotina", () => Hub.RunRoutine(r.Name)));
        if (Settings.Current.IsOn("home")) _palCmds.Add(new("Editar widgets do Início", "App", EditHome));
        if (Settings.Current.IsOn("orb")) _palCmds.Add(new("Falar com o Orb", "Voz", () => Svc.Orb.Talk()));
        if (Settings.Current.IsOn("orb")) _palCmds.Add(new("Escrever para o Orb", "Orb", () => OpenOrb()));
        if (Settings.Current.IsOn("orb")) _palCmds.Add(new("Mensagem no WhatsApp", "Orb", () => OpenOrb("Manda mensagem pra ")));
        _palCmds.Add(new("Editar cartões", "App", () => EnterEdit()));
        _palCmds.Add(new("Verificar atualizações", "App", () => _ = Svc.Updates.CheckAsync(true)));
        _palCmds.Add(new("Abrir Configurações", "App", () => OpenSettings()));
        _palCmds.Add(new("Recolher a ilha", "App", Collapse));
    }

    void FilterPalette()
    {
        if (_palQuery == null) return;
        string q = _palQuery.Text.Trim();
        _palShown.Clear();
        _palShown.AddRange(_palCmds.Where(c => q.Length == 0
            || c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
            || c.Hint.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(8));
        if (_palShown.Count == 0) _palSel = -1;
        else _palSel = Math.Clamp(_palSel, 0, _palShown.Count - 1);
        RenderPalette();
    }

    void RenderPalette()
    {
        _palRows.Children.Clear();
        if (_palShown.Count == 0)
        {
            _palRows.Children.Add(K.T("Nenhum comando encontrado", 11.5, K.Label).M(10, 8, 10, 8));
            return;
        }
        for (int i = 0; i < _palShown.Count; i++)
        {
            int idx = i;
            var cmd = _palShown[i];
            var grid = K.Cols("*", "auto");
            var title = K.T(cmd.Title, 12.5, K.Fg); title.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(title);
            var hint = K.T(cmd.Hint, 10.5, i == _palSel ? K.Accent : K.Label); hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = new Thickness(10, 0, 2, 0);
            grid.Children.Add(hint.At(col: 1));
            var b = new Button
            {
                Style = K.Ghost, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 8, 10, 8), Tag = new CornerRadius(9), Content = grid,
                Background = i == _palSel ? K.Raised : K.Clear, Margin = new Thickness(0, 1, 0, 1)
            };
            AutomationProperties.SetName(b, cmd.Title);
            Interaction.Press(b);
            b.Click += (_, _) => RunPalette(idx);
            _palRows.Children.Add(b);
        }
    }

    void PaletteKeys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { ClosePalette(); e.Handled = true; }
        else if (e.Key == Key.Down) { if (_palShown.Count > 0) _palSel = Math.Min(_palSel + 1, _palShown.Count - 1); RenderPalette(); e.Handled = true; }
        else if (e.Key == Key.Up) { if (_palShown.Count > 0) _palSel = Math.Max(_palSel - 1, 0); RenderPalette(); e.Handled = true; }
        else if (e.Key == Key.Enter && _palSel >= 0) { RunPalette(_palSel); e.Handled = true; }
    }

    void RunPalette(int i)
    {
        if (i < 0 || i >= _palShown.Count) return;
        var cmd = _palShown[i];
        ClosePalette();
        cmd.Run();
    }
}
