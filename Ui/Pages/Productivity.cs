namespace TzIsland;

/// <summary>
/// Productivity Suite: Corporate dashboard featuring Notes, Task Management,
/// Focus/Pomodoro sessions, Calendar Agenda and Quick Launch Shortcuts.
/// </summary>
public sealed class ProductivityPage : PageBase
{
    readonly Grid _body = new();
    readonly ContentControl _toolbar = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    readonly ChipRow _chipRow;
    IPage? _sub;
    bool _shown;

    static readonly (string id, string label)[] Tabs =
    {
        ("notes", "Notas"),
        ("tasks", "Tarefas"),
        ("agenda", "Agenda"),
        ("shortcuts", "Atalhos")
    };

    public ProductivityPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });

        // Mesmo cabeçalho de página das outras telas; as abas e a barra de ações vêm logo abaixo.
        Root.Children.Add(K.PageHead("pen", "Produtividade"));

        // Abas como "chips" com destaque branco que desliza (mesmo componente do Timer)
        _chipRow = new ChipRow(Tabs.Select(t => t.label), 74, 6) { HorizontalAlignment = HorizontalAlignment.Left };
        _chipRow.Picked += i => Select(Tabs[i].id);
        var head = K.Cols("auto", "*");
        head.Margin = new Thickness(0, 0, 0, 10);
        head.Children.Add(_chipRow);
        head.Children.Add(_toolbar.At(col: 1).M(10, 0, 0, 0));
        Root.Children.Add(head.At(row: 1));
        Root.Children.Add(_body.At(row: 2));
        Select("notes", false);
    }

    /// <summary>
    /// Captura rápida: abre a aba Notas (se preciso) numa nota nova, pronta para digitar. Chamada pelo atalho
    /// global e pela paleta — antes, anotar algo custava abrir a ilha, achar Produtividade, achar Notas e clicar.
    /// </summary>
    public void Capture()
    {
        if (_sub is not NotesView) Select("notes", false);
        (_sub as NotesView)?.NewNote();
    }

    /// <summary>Seleciona uma aba ("notes", "tasks", "agenda", "shortcuts"). Usado pelo harness visual (--page productivity=tasks).</summary>
    public void SelectTab(string id) { if (Array.Exists(Tabs, t => t.id == id)) Select(id, false); }

    public override bool KeepOpen => _sub?.KeepOpen ?? false;

    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _chipRow, _toolbar }.Concat(_sub is PageBase pb ? pb.RevealTargets : new[] { _body });
    public override void Shown() { _shown = true; _sub?.Shown(); }
    public override void Hidden() { _shown = false; _sub?.Hidden(); }

    void Select(string id, bool animate = true)
    {
        if (_sub != null) { if (_shown) _sub.Hidden(); _body.Children.Clear(); }
        _sub = id switch
        {
            "notes" => new NotesView(),
            "tasks" => new TasksView(),
            "agenda" => new AgendaView(),
            _ => new ShortcutsView()
        };
        _body.Children.Add(_sub.View);
        _toolbar.Content = (_sub as NotesView)?.Toolbar;
        _sub.View.BeginAnimation(UIElement.OpacityProperty, null); _sub.View.Opacity = 1;
        if (animate && Settings.Current.Animations && _sub is PageBase sp) Motion.RevealAll(sp.RevealTargets, 0.0, 0.05, 14, 0.96);
        if (_shown) _sub.Shown();
        _chipRow.Select(Array.FindIndex(Tabs, t => t.id == id), animate);
    }
}

sealed class TasksView : PageBase
{
    readonly StackPanel _list = new();
    readonly TextBox _input = K.SlimBox("Nova tarefa… (Enter para adicionar)");
    readonly TextBox _when = MakeWhenBox();
    readonly TextBlock _count = K.T("", 11, K.Dim);
    readonly TextBlock _hint = K.T("", 11, K.Orange);
    bool _shown;
    TextBox? _editor;
    int _prio = 1, _repeat;
    readonly Button _prioBtn, _repeatBtn;
    static readonly string[] PrioName = { "Alta", "Média", "Baixa" };
    static readonly Brush[] PrioColor = { K.Red, K.Orange, K.Cyan };
    static readonly (string Label, TaskRepeat Value)[] RepeatOpts =
    {
        ("Não repete", TaskRepeat.None),
        ("Diária", TaskRepeat.Daily),
        ("Semanal", TaskRepeat.Weekly),
        ("Mensal", TaskRepeat.Monthly)
    };
    static readonly CultureInfo PtBr = new("pt-BR");

    static TextBox MakeWhenBox()
    {
        var b = K.SlimBox("HH:mm");
        b.Width = 84;
        b.ToolTip = "Hora do lembrete: HH:mm. Vazio = sem lembrete.";
        return b;
    }

    /// <summary>Hora de um dígito: "3".."9" sozinho já é hora; "2" seguido de minuto 4..9 (25, 27...) também.</summary>
    static bool OneHour(string dg) => dg.Length > 0 && (dg[0] > '2' || (dg[0] == '2' && dg.Length >= 2 && dg[1] > '3'));

    /// <summary>Formata os dígitos como H:mm / HH:mm (ou parcial), sem inventar zero à esquerda durante a digitação:
    /// "930" → "9:30", "93" → "9:3", "13" → "13:". O zero entra ao sair do campo ("09:30").</summary>
    static string FmtDigits(string dg)
    {
        if (dg.Length <= 1) return dg;
        return OneHour(dg) ? dg[..1] + ":" + dg[1..] : dg[..2] + ":" + dg[2..];
    }

    /// <summary>
    /// Máscara automática HH:mm: só dígitos; aceita hora de um dígito ("9" + "30" → "09:30");
    /// ':' entra sozinho; ao digitar no meio o dígito sob o cursor é substituído e o cursor avança um dígito.
    /// </summary>
    static void MaskWhen(TextBox b)
    {
        bool busy = false;

        static int DigitIdx(string s, int pos)
        {
            int n = 0;
            for (int i = 0; i < pos && i < s.Length; i++) if (char.IsDigit(s[i])) n++;
            return n;
        }
        static string DigitsOf(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in s)
                if (char.IsDigit(c) && sb.Length < 4) sb.Append(c);
            return sb.ToString();
        }
        // Máximo de dígitos: hora de um dígito usa 3 (h + 2 min); hora de dois dígitos usa 4.
        static string Clamp(string dg) => OneHour(dg) ? (dg.Length > 3 ? dg[..3] : dg) : (dg.Length > 4 ? dg[..4] : dg);

        // Aplica o texto formatado e põe o cursor logo depois do n-ésimo dígito (pulando o ':' seguinte).
        void Set(string dg, int afterDigit)
        {
            busy = true;
            try
            {
                var fmt = FmtDigits(dg);
                if (b.Text != fmt) b.Text = fmt;
                int pos;
                if (afterDigit <= 0) pos = 0;
                else
                {
                    int seen = 0; pos = fmt.Length;
                    for (int i = 0; i < fmt.Length; i++)
                        if (char.IsDigit(fmt[i]) && ++seen == afterDigit)
                        {
                            pos = i + 1;
                            if (pos < fmt.Length && fmt[pos] == ':') pos++;
                            break;
                        }
                }
                b.CaretIndex = pos;
                b.SelectionLength = 0;
            }
            finally { busy = false; }
        }

        b.PreviewTextInput += (_, e) =>
        {
            if (e.Text.Length == 0 || e.Text.Any(c => !char.IsDigit(c))) { e.Handled = true; return; }
            e.Handled = true;
            char c0 = e.Text[0];
            var cur = b.Text;
            var all = DigitsOf(cur);
            int ss = b.SelectionStart, se = ss + b.SelectionLength;
            int d0 = Math.Min(DigitIdx(cur, ss), all.Length);
            int d1 = b.SelectionLength > 0 ? Math.Min(DigitIdx(cur, se), all.Length) : d0;
            var sb = new System.Text.StringBuilder(all);
            if (b.SelectionLength > 0)
            {
                if (d1 > d0) sb.Remove(d0, d1 - d0);
                sb.Insert(d0, c0);
                var nd = Clamp(sb.ToString());
                Set(nd, Math.Min(d0 + 1, nd.Length));
            }
            else if (d0 < sb.Length)
            {
                sb[d0] = c0;                                   // sobrescreve o dígito sob o cursor
                Set(sb.ToString(), d0 + 1);
            }
            else
            {
                sb.Append(c0);
                var nd = Clamp(sb.ToString());
                Set(nd, nd.Length);
            }
        };

        // Backspace logo após o ':' apaga o dígito da hora; Delete antes do ':' apaga o primeiro minuto.
        b.PreviewKeyDown += (_, e) =>
        {
            if (b.SelectionLength > 0) return;
            if (e.Key == Key.Back && b.CaretIndex > 0 && b.Text[b.CaretIndex - 1] == ':') b.CaretIndex--;
            else if (e.Key == Key.Delete && b.CaretIndex < b.Text.Length && b.Text[b.CaretIndex] == ':') b.CaretIndex++;
        };

        // Caminho genérico (colar, recortar, apagar): refaz a máscara mantendo o cursor no mesmo dígito.
        b.TextChanged += (_, _) =>
        {
            if (busy) return;
            var cur = b.Text;
            var dg = Clamp(DigitsOf(cur));
            int k = Math.Min(DigitIdx(cur, Math.Clamp(b.CaretIndex, 0, cur.Length)), dg.Length);
            Set(dg, k);
        };

        b.LostKeyboardFocus += (_, _) =>
        {
            var dg = DigitsOf(b.Text);
            if (dg.Length == 0) return;
            string hh, mm;
            if (OneHour(dg)) { hh = "0" + dg[..1]; mm = dg.Length > 1 ? dg[1..] : ""; }
            else { hh = dg.Length >= 2 ? dg[..2] : "0" + dg; mm = dg.Length > 2 ? dg[2..] : ""; }
            var norm = hh + ":" + mm.PadRight(2, '0');
            if (b.Text != norm) { b.Text = norm; b.CaretIndex = norm.Length; }
        };
    }

    public TasksView()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var top = K.Cols("*", "auto", "auto");
        top.Children.Add(_input);
        top.Children.Add(K.IconBtn("\uE710", "Adicionar tarefa", Add, 14, 36, 30).At(col: 1).M(4, 0, 0, 0));
        top.Children.Add(_count.At(col: 2).Vc().M(10, 0, 4, 0));
        head.Children.Add(top);
        var opts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _prioBtn = K.TextBtn("Média", () => { _prio = (_prio + 2) % 3; SyncPrio(); });
        _prioBtn.VerticalAlignment = VerticalAlignment.Center;
        opts.Children.Add(_prioBtn);
        _repeatBtn = K.TextBtn(RepeatOpts[0].Label, () => { _repeat = (_repeat + 1) % RepeatOpts.Length; SyncRepeat(); });
        _repeatBtn.VerticalAlignment = VerticalAlignment.Center;
        opts.Children.Add(_repeatBtn.M(6, 0, 0, 0));
        opts.Children.Add(K.T("Lembrete", 11, K.Faint).Vc().M(8, 0, 4, 0));
        MaskWhen(_when);
        _when.VerticalAlignment = VerticalAlignment.Center;
        opts.Children.Add(_when);
        opts.Children.Add(_hint.Vc().M(8, 0, 0, 0));
        head.Children.Add(opts);
        Root.Children.Add(head);
        Root.Children.Add(K.Scroll(_list).At(row: 1));
        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        _when.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        SyncPrio(); SyncRepeat();
    }

    public override bool KeepOpen => _input.IsKeyboardFocusWithin || _when.IsKeyboardFocusWithin || _editor != null;

    public override void Shown()
    {
        if (_shown) return;
        _shown = true;
        Svc.Tasks.Changed += Refresh;
        Refresh();
    }

    public override void Hidden()
    {
        if (!_shown) return;
        _shown = false;
        Svc.Tasks.Changed -= Refresh;
    }

    void SyncPrio() { _prioBtn.Content = K.T(PrioName[_prio], 12, PrioColor[_prio], true); }
    void SyncRepeat() { _repeatBtn.Content = K.T(RepeatOpts[_repeat].Label, 12, _repeat == 0 ? K.Dim : K.Fg, true); }

    void Add()
    {
        var t = _input.Text.Trim();
        if (t.Length == 0) return;
        var repeat = RepeatOpts[_repeat].Value;
        DateTime? remind = null;
        int? monthlyDay = null;
        var whenText = _when.Text.Trim();
        if (whenText.Length > 0)
        {
            if (!TryParseWhen(whenText, out var d))
            {
                _hint.Text = "Hora inválida (use HH:mm)"; _when.Focus(); return;
            }
            if (repeat == TaskRepeat.Monthly) monthlyDay = d.Day;
            var now = DateTime.Now;
            if (d <= now)
            {
                if (repeat == TaskRepeat.None) d = d.AddDays(1);   // hora já passou hoje: agenda para amanhã
                else do { d = TasksStore.NextRepeat(d, repeat, monthlyDay); } while (d <= now);
            }
            remind = d;
        }
        else if (repeat != TaskRepeat.None)
        {
            _hint.Text = "Informe a hora do lembrete"; _when.Focus(); return;
        }
        Svc.Tasks.Add(t, _prio, repeat, remind, monthlyDay);
        _input.Text = ""; _when.Text = ""; _hint.Text = "";
    }

    static bool TryParseWhen(string s, out DateTime d)
    {
        if (DateTime.TryParseExact(s, new[] { "HH:mm", "H:mm" }, PtBr, DateTimeStyles.None, out d))
        {
            d = DateTime.Today.Add(d.TimeOfDay);
            return true;
        }
        d = default;
        return false;
    }

    static string Meta(TaskItem t)
    {
        if (t.RemindAt is not { } r) return "";
        var time = r.ToString("HH:mm", PtBr);
        return t.Repeat switch
        {
            TaskRepeat.Daily => $"Diária · {time}",
            TaskRepeat.Weekly => $"Semanal · {r.ToString("ddd", PtBr)} {time}",
            TaskRepeat.Monthly => $"Mensal · dia {TasksStore.MonthlyDayOf(t)} {time}",
            _ => $"Lembrete · {r.ToString("dd/MM", PtBr)} {time}"
        };
    }

    void Refresh()
    {
        _count.Text = $"{Svc.Tasks.Pending} pendentes";
        // Um alarme pode chegar enquanto o usuário edita. A lista é reposta ao sair da edição.
        if (_editor != null) return;
        _list.Children.Clear();
        if (Svc.Tasks.Items.Count == 0) _list.Children.Add(K.T("Nenhuma tarefa. Adicione sua primeira atividade acima.", 12, K.Dim).M(4, 12, 0, 0));
        foreach (var t in Svc.Tasks.Sorted()) _list.Children.Add(Row(t));
    }

    UIElement Row(TaskItem t)
    {
        var g = K.Cols("32", "*", "auto", "auto");
        var check = K.IconBtn(t.Done ? "\uE73E" : "\uEA3A", "Concluir", () => Svc.Tasks.ToggleDone(t), 15, 28, 28, t.Done ? K.Green : K.Dim);
        g.Children.Add(check);
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var txt = K.T(t.Text, 13, t.Done ? K.Faint : K.Fg);
        if (t.Done) txt.TextDecorations = TextDecorations.Strikethrough;
        txt.Cursor = Cursors.IBeam; txt.ToolTip = "Duplo clique para editar";
        txt.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { e.Handled = true; Edit(g, t); } };
        col.Children.Add(txt);
        var meta = Meta(t);
        if (meta.Length > 0) col.Children.Add(K.T(meta, 10, K.Faint));
        g.Children.Add(col.At(col: 1));
        var pb = K.IconBtn("\uE91F", "Prioridade: " + PrioName[t.Priority] + " (clique para alterar)", () => { t.Priority = (t.Priority + 2) % 3; Svc.Tasks.Save(); }, 10, 24, 28, PrioColor[t.Priority]);
        g.Children.Add(pb.At(col: 2));
        g.Children.Add(K.IconBtn("\uE74D", "Excluir", () => Svc.Tasks.Remove(t), 12, 28, 28, K.Dim).At(col: 3));
        return new Border
        {
            Background = K.Surface,
            CornerRadius = new CornerRadius(16),
            BorderBrush = K.CardStroke,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 5, 7, 5),
            Margin = new Thickness(0, 0, 0, 6),
            Child = g
        };
    }

    void Edit(Grid row, TaskItem t)
    {
        if (_editor != null) return;
        var tb = K.Box(); tb.Text = t.Text; tb.Padding = new Thickness(8, 4, 8, 4);
        _editor = tb;
        void Finish(bool commit)
        {
            if (_editor != tb) return;
            _editor = null;
            var v = tb.Text.Trim();
            if (commit && v.Length > 0 && v != t.Text && Svc.Tasks.Items.Contains(t))
            {
                t.Text = v;
                Svc.Tasks.Save();
                if (_shown) return; // Changed já atualizou a lista.
            }
            Refresh();
        }
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
        };
        tb.LostKeyboardFocus += (_, _) => Finish(true);
        row.Children.RemoveAt(1);
        row.Children.Add(tb.At(col: 1));
        IslandWindow.Instance?.EnableKeyboard();
        tb.Focus(); tb.SelectAll();
    }
}

sealed class AgendaView : PageBase
{
    readonly StackPanel _list = new();
    readonly TextBox _title = K.Box("Título do evento corporativo"), _when = K.Box("dd/MM HH:mm");

    public AgendaView()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(K.Scroll(_list));
        var add = K.Cols("*", "120", "auto", "auto");
        add.Children.Add(_title);
        add.Children.Add(_when.At(col: 1).M(6, 0, 0, 0));
        add.Children.Add(K.IconBtn("\uE710", "Adicionar evento local", Add, 14, 36, 30).At(col: 2).M(4, 0, 0, 0));
        add.Children.Add(K.IconBtn("\uE72C", "Atualizar calendários externos", () => _ = Svc.Calendar.RefreshIcsAsync(), 13, 36, 30).At(col: 3));
        add.Margin = new Thickness(0, 8, 0, 0);
        Root.Children.Add(add.At(row: 1));
    }

    public override bool KeepOpen => _title.IsKeyboardFocusWithin || _when.IsKeyboardFocusWithin;
    public override void Shown() { Svc.Calendar.Changed += Refresh; Refresh(); }
    public override void Hidden() { Svc.Calendar.Changed -= Refresh; }

    void Add()
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) return;
        if (!DateTime.TryParseExact(_when.Text.Trim(), new[] { "dd/MM HH:mm", "dd/MM/yyyy HH:mm", "HH:mm" }, new CultureInfo("pt-BR"), DateTimeStyles.None, out var d))
        { _when.Text = ""; _when.Tag = "Use dd/MM HH:mm"; return; }
        if (d.Year == 1) d = DateTime.Today.Add(d.TimeOfDay);
        Svc.Calendar.AddLocal(new CalEvent { Title = _title.Text.Trim(), Start = d, End = d.AddHours(1) });
        _title.Text = ""; _when.Text = "";
    }

    void Refresh()
    {
        _list.Children.Clear();
        var today = DateTime.Today;
        var events = Svc.Calendar.Between(today, today.AddDays(8));
        if (Svc.Calendar.ExternalCount == 0 && Settings.Current.IcsUrls.Count == 0)
            _list.Children.Add(K.T("Dica: adicione o link ICS do calendário em Configurações > Integrações.", 11, K.Faint).M(4, 0, 0, 6));
        if (events.Count == 0) _list.Children.Add(K.T("Sem compromissos agendados nos próximos 7 dias.", 12, K.Dim).M(4, 8, 0, 0));
        foreach (var grp in events.GroupBy(e => e.Start.Date))
        {
            var isToday = grp.Key == today;
            var headerText = isToday ? "HOJE" : grp.Key.ToString("dddd, dd/MM", new CultureInfo("pt-BR")).ToUpperInvariant();
            var headerColor = isToday ? K.Sky : K.Faint;
            _list.Children.Add(K.T(headerText, 10, headerColor, true).M(4, 8, 0, 4));
            foreach (var e in grp)
            {
                var g = K.Cols("66", "*", "auto");
                g.Children.Add(K.T(e.AllDay ? "dia todo" : e.Start.ToString("HH:mm"), 12, K.Sky, true).Vc());
                var s = new StackPanel();
                s.Children.Add(K.T(e.Title, 13, K.Fg, true));
                if (e.Location.Length > 0) s.Children.Add(K.T(e.Location, 11, K.Dim));
                g.Children.Add(s.At(col: 1));
                var ev = e;
                if (Svc.Calendar.IsLocal(e)) g.Children.Add(K.IconBtn("\uE711", "Remover", () => Svc.Calendar.RemoveLocal(ev), 11, 26, 24, K.Dim).At(col: 2));
                _list.Children.Add(new Border
                {
                    Background = K.Surface,
                    CornerRadius = new CornerRadius(16),
                    BorderBrush = K.CardStroke,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(13, 8, 9, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    Child = g
                });
            }
        }
    }
}

sealed class ShortcutsView : PageBase
{
    readonly WrapPanel _tiles = new();
    readonly TextBox _name = K.Box("Nome"), _cmd = K.Box("Programa, pasta, site ou ms-settings:…"), _args = K.Box("Argumentos (opcional)");

    public ShortcutsView()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(K.Scroll(_tiles));
        var f = K.Cols("120", "*", "120", "auto");
        f.Children.Add(_name);
        f.Children.Add(_cmd.At(col: 1).M(6, 0, 0, 0));
        f.Children.Add(_args.At(col: 2).M(6, 0, 0, 0));
        f.Children.Add(K.IconBtn("\uE710", "Criar atalho", Add, 14, 36, 30).At(col: 3).M(4, 0, 0, 0));
        f.Margin = new Thickness(0, 8, 0, 0);
        Root.Children.Add(f.At(row: 1));
        Refresh();
    }

    public override bool KeepOpen => _name.IsKeyboardFocusWithin || _cmd.IsKeyboardFocusWithin || _args.IsKeyboardFocusWithin;

    void Add()
    {
        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_cmd.Text)) return;
        Settings.Current.Shortcuts.Add(new ShortcutItem { Name = _name.Text.Trim(), Command = _cmd.Text.Trim(), Args = _args.Text.Trim() });
        Settings.Apply();
        _name.Text = _cmd.Text = _args.Text = "";
        Refresh();
    }

    static void Run(ShortcutItem s)
    {
        try { Process.Start(new ProcessStartInfo(s.Command, s.Args) { UseShellExecute = true }); }
        catch (Exception e) { Hub.Notify("Atalhos", "Não foi possível executar", s.Name + ": " + e.Message, false); }
    }

    void Refresh()
    {
        _tiles.Children.Clear();
        foreach (var sc in Settings.Current.Shortcuts.ToList())
        {
            var s = sc;
            var g = K.Cols("24", "*");
            g.Children.Add(K.Glyph("\uE71B", 13, K.Sky));
            g.Children.Add(K.T(s.Name, 12, K.Fg, true).Vc().At(col: 1));

            var b = new Button
            {
                Style = K.Ghost,
                Content = g,
                Width = 142,
                Height = 40,
                Margin = new Thickness(0, 0, 6, 6),
                Background = K.Card,
                Tag = new CornerRadius(10),
                Padding = new Thickness(8, 0, 8, 0)
            };
            FK.Accessible(b, s.Name);
            b.Click += (_, _) => Run(s);
            var menu = new ContextMenu();
            var del = new MenuItem { Header = "Remover atalho" };
            del.Click += (_, _) => { Settings.Current.Shortcuts.Remove(s); Settings.Apply(); Refresh(); };
            menu.Items.Add(del);
            b.ContextMenu = menu;
            b.ToolTip = s.Command + (s.Args.Length > 0 ? " " + s.Args : "") + " (clique direito para remover)";
            _tiles.Children.Add(b);
        }
    }
}
