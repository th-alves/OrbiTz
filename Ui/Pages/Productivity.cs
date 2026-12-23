namespace TzIsland;

/// <summary>
/// Produtividade no layout do app de referência: abas Notas / Tarefas / Calendário / Atalhos com sublinhado,
/// barra superior comum (data, relógio, alfinete, marca). Tarefas e Calendário seguem o desenho da referência;
/// Notas e Atalhos mantêm as telas do TzIsland.
/// </summary>
public sealed class ProductivityPage : PageBase
{
    readonly AyaHeader _header = AyaKit.Header("pen", "Produtividade");
    readonly Grid _body = new();
    readonly ContentControl _toolbar = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    readonly AyaTabs _tabs = new(new[] { "Notas", "Tarefas", "Calendário", "Atalhos" }, K.Accent);
    IPage? _sub;
    bool _shown;

    static readonly (string id, string label)[] Tabs =
    {
        ("notes", "Notas"),
        ("tasks", "Tarefas"),
        ("agenda", "Calendário"),
        ("shortcuts", "Atalhos")
    };

    public ProductivityPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.Children.Add(_header.M(4, 2, 4, 0));

        _tabs.Picked += i => Select(Tabs[i].id);
        var head = K.Cols("*", "auto");
        head.Margin = new Thickness(0, 2, 4, 6);
        head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            bool stacked = e.NewSize.Width < 580;
            Grid.SetRow(_toolbar, stacked ? 1 : 0);
            Grid.SetColumn(_toolbar, stacked ? 0 : 1);
            _toolbar.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        };
        head.Children.Add(_tabs.Vc());
        head.Children.Add(_toolbar.At(col: 1));
        Root.Children.Add(head.At(row: 1));
        Root.Children.Add(_body.At(row: 2));
        Select("notes", false);
    }

    /// <summary>
    /// Captura rápida: abre a aba Notas (se preciso) numa nota nova, pronta para digitar. Chamada pelo atalho
    /// global e pela paleta.
    /// </summary>
    public void Capture()
    {
        if (_sub is not NotesView) Select("notes", false);
        (_sub as NotesView)?.NewNote();
    }

    /// <summary>Seleciona uma aba ("notes", "tasks", "agenda", "shortcuts"). Usado pelo harness (--page productivity=tasks).</summary>
    public void SelectTab(string id)
    {
        // --page productivity=tasks-new / agenda-new abre o formulário sem gravar dados.
        bool create = id is "tasks-new" or "agenda-new";
        if (create) id = id[..^4];
        if (!Array.Exists(Tabs, t => t.id == id)) return;
        Select(id, false);
        if (create && _sub is TasksView tasks) tasks.ToggleForm(true);
        if (create && _sub is AgendaView agenda) agenda.ToggleForm();
    }

    public override bool KeepOpen => _sub?.KeepOpen ?? false;

    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _tabs, _toolbar }.Concat(_sub is PageBase pb ? pb.RevealTargets : new[] { _body });
    public override void Shown() { _shown = true; _header.Start(); _sub?.Shown(); }
    public override void Hidden() { _shown = false; _header.Stop(); _sub?.Hidden(); }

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
        // Seleciona sem notificar: a troca já nasceu do clique (ou do harness); notificar aqui
        // dispararia Picked de novo e chamaria Select recursivamente até estourar a pilha.
        _tabs.Select(Array.FindIndex(Tabs, t => t.id == id));
    }
}

sealed class TasksView : PageBase
{
    readonly StackPanel _list = new();
    readonly StackPanel _empty = AyaKit.EmptyState(Ico.Make("check-circle", 28, K.Dim, 1.4), "Nenhuma tarefa", "Use o + para adicionar a primeira.");
    readonly RingArc _ring = new() { Stroke = K.Accent, Thickness = 8 };
    readonly TextBlock _count = K.Num("0/0", 26, K.Fg);
    readonly TextBox _input = K.SlimBox("Nova tarefa…");
    readonly TextBox _when = MakeWhenBox();
    readonly TextBlock _hint = K.T("", 10, K.Orange);
    readonly Border _form, _card;
    readonly Grid _listHost = new();
    Button _prioBtn = null!, _repeatBtn = null!;
    TaskItem? _selected;
    bool _shown;
    TextBox? _editor;
    int _prio = 1, _repeat;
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
        b.Width = 70;
        b.ToolTip = "Hora do lembrete: HH:mm. Vazio = sem lembrete.";
        return b;
    }

    static bool OneHour(string dg) => dg.Length is > 0 and < 4 && (dg[0] > '2' || (dg[0] == '2' && dg.Length >= 2 && dg[1] > '3'));

    static string FmtDigits(string dg)
    {
        if (dg.Length <= 1) return dg;
        return OneHour(dg) ? dg[..1] + ":" + dg[1..] : dg[..2] + ":" + dg[2..];
    }

    /// <summary>Máscara automática HH:mm (só dígitos, ':' entra sozinho, hora de um dígito aceita).</summary>
    internal static void MaskWhen(TextBox b)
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
        static string Clamp(string dg) => dg.Length > 4 ? dg[..4] : dg;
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
        DataObject.AddPastingHandler(b, (_, e) =>
        {
            string? text = (e.DataObject.GetData(DataFormats.UnicodeText) as string)?.Trim();
            e.CancelCommand();
            if (string.IsNullOrEmpty(text)) return;
            if (TryParseWhen(text, out var time)) text = time.ToString("HHmm", PtBr);
            else if (text.Length > 4 || !text.All(char.IsAsciiDigit)) return;
            var digits = DigitsOf(b.Text);
            int first = DigitIdx(b.Text, b.SelectionStart);
            int last = DigitIdx(b.Text, b.SelectionStart + b.SelectionLength);
            string next = digits[..first] + text + digits[last..];
            if (next.Length <= 4) Set(next, first + text.Length);
        });
        b.PreviewTextInput += (_, e) =>
        {
            if (e.Text == ":" && b.Text.Length == 1 && b.CaretIndex == 1)
            {
                Set("0" + b.Text, 2);
                e.Handled = true;
                return;
            }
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
                sb[d0] = c0;
                Set(sb.ToString(), d0 + 1);
            }
            else
            {
                sb.Append(c0);
                var nd = Clamp(sb.ToString());
                Set(nd, nd.Length);
            }
        };
        b.PreviewKeyDown += (_, e) =>
        {
            if (b.SelectionLength > 0) return;
            if (e.Key == Key.Back && b.CaretIndex > 0 && b.Text[b.CaretIndex - 1] == ':') b.CaretIndex--;
            else if (e.Key == Key.Delete && b.CaretIndex < b.Text.Length && b.Text[b.CaretIndex] == ':') b.CaretIndex++;
        };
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
            if (!TryParseWhen(b.Text, out var time)) return;
            var norm = time.ToString("HH:mm", PtBr);
            if (b.Text != norm) { b.Text = norm; b.CaretIndex = norm.Length; }
        };
    }

    public TasksView()
    {
        // Coluna esquerda: anel com o progresso e os botões + (adicionar) e lápis (editar).
        _count.HorizontalAlignment = HorizontalAlignment.Center;
        // Rótulo curto: o longo passava por cima do traço do anel.
        var lbl = K.T("feitas", 11, K.Dim); lbl.HorizontalAlignment = HorizontalAlignment.Center;
        var ringHost = new Grid { MaxWidth = 118, MaxHeight = 118 };
        ringHost.Children.Add(_ring);
        var ringTxt = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        ringTxt.Children.Add(_count);
        ringTxt.Children.Add(lbl.M(0, 2, 0, 0));
        ringHost.Children.Add(ringTxt);
        var addBtn = AyaKit.Circle("plus", "Nova tarefa", () => { ToggleForm(true); _input.Focus(); }, 30, AyaKit.Soft(K.Accent, 0x40), K.Accent, 14);
        var editBtn = AyaKit.Circle("pen", "Editar tarefa", () => EditSelected(), 30, K.CardStrong, K.Fg, 14);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        btns.Children.Add(addBtn);
        btns.Children.Add(editBtn.M(8, 0, 0, 0));
        var left = new Grid { Width = 132, MaxHeight = 160 };
        left.RowDefinitions.Add(new RowDefinition());
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.Children.Add(ringHost);
        left.Children.Add(btns.At(row: 1));
        System.Windows.Automation.AutomationProperties.SetName(_count, "Tarefas concluídas");

        // Formulário de nova tarefa (abre no + e fecha ao adicionar ou Esc).
        _prioBtn = K.TextBtn("Média", () => { _prio = (_prio + 2) % 3; SyncPrio(); });
        _repeatBtn = K.TextBtn(RepeatOpts[0].Label, () => { _repeat = (_repeat + 1) % RepeatOpts.Length; SyncRepeat(); });
        MaskWhen(_when);
        var row1 = K.Cols("*", "auto", "auto", "auto", "auto");
        row1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row1.Children.Add(_input);
        row1.Children.Add(_prioBtn.At(col: 1).Vc().M(4, 0, 0, 0));
        row1.Children.Add(_repeatBtn.At(col: 2).Vc().M(4, 0, 0, 0));
        row1.Children.Add(_when.At(col: 3).Vc().M(4, 0, 0, 0));
        row1.Children.Add(AyaKit.Circle("plus", "Adicionar", Add, 28, AyaKit.Soft(K.Accent, 0x40), K.Accent, 13).At(col: 4).M(4, 0, 0, 0));
        var formIn = new StackPanel();
        formIn.Children.Add(row1);
        _hint.Visibility = Visibility.Collapsed;
        _when.TextChanged += (_, _) => _hint.Visibility = Visibility.Collapsed;
        formIn.Children.Add(_hint.M(0, 4, 0, 0));
        _form = AyaKit.Card(formIn, 10, 16);
        _form.Margin = new Thickness(0, 0, 0, 8);
        _form.Visibility = Visibility.Collapsed;

        // Cartão da lista: vazio = frase centralizada; com tarefas = lista rolável.
        _listHost.Children.Add(_empty);
        _listHost.Children.Add(K.Scroll(_list));
        _card = AyaKit.Card(_listHost, 12, 20);
        // A lista pode encolher ao abrir o formulário e mantém a rolagem.

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        right.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            bool narrow = e.NewSize.Width < 370;
            Grid.SetColumnSpan(_input, narrow ? 5 : 1);
            _form.Padding = new Thickness(narrow ? 6 : 10);
            _input.Margin = new Thickness(0, 0, 0, narrow ? 4 : 0);
            foreach (UIElement item in row1.Children)
                if (item != _input) Grid.SetRow(item, narrow ? 1 : 0);
        };
        right.Children.Add(_form);
        right.Children.Add(_card.At(row: 1));

        var root = K.Cols("auto", "*");
        root.Margin = new Thickness(4, 4, 4, 2);
        root.SizeChanged += (_, e) => left.Width = Math.Clamp(e.NewSize.Width - 312, 100, 132);
        root.Children.Add(left);
        root.Children.Add(right.At(col: 1).M(12, 0, 0, 0));
        Root.Children.Add(root);

        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } else if (e.Key == Key.Escape) { e.Handled = true; ToggleForm(false); } };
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

    internal void ToggleForm(bool open)
    {
        _form.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) { _hint.Visibility = Visibility.Collapsed; _hint.Text = ""; _when.Text = ""; }
    }

    void EditSelected()
    {
        var t = _selected != null && Svc.Tasks.Items.Contains(_selected) ? _selected : Svc.Tasks.Sorted().FirstOrDefault(x => !x.Done);
        if (t == null) { ToggleForm(true); _input.Focus(); return; }
        foreach (var c in _list.Children)
            if (c is Grid g && g.Tag == t) { _selected = t; Edit(g, t); return; }
    }

    void SyncPrio() { _prioBtn.Content = K.T(PrioName[_prio], 11, PrioColor[_prio], true); }
    void SyncRepeat() { _repeatBtn.Content = K.T(RepeatOpts[_repeat].Label, 11, _repeat == 0 ? K.Dim : K.Fg, true); }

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
                _hint.Text = "Hora inválida (use HH:mm)"; _hint.Visibility = Visibility.Visible; _when.Focus(); return;
            }
            if (repeat == TaskRepeat.Monthly) monthlyDay = d.Day;
            var now = DateTime.Now;
            if (d <= now)
            {
                if (repeat == TaskRepeat.None) d = d.AddDays(1);
                else do { d = TasksStore.NextRepeat(d, repeat, monthlyDay); } while (d <= now);
            }
            remind = d;
        }
        else if (repeat != TaskRepeat.None)
        {
            _hint.Text = "Informe a hora do lembrete"; _hint.Visibility = Visibility.Visible; _when.Focus(); return;
        }
        Svc.Tasks.Add(t, _prio, repeat, remind, monthlyDay);
        _input.Text = ""; _when.Text = ""; _hint.Text = "";
        ToggleForm(false);
    }

    internal static bool TryParseWhen(string s, out DateTime d)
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
        int total = Svc.Tasks.Items.Count, done = Svc.Tasks.Items.Count(t => t.Done);
        _count.Text = $"{done}/{total}";
        System.Windows.Automation.AutomationProperties.SetName(_count, $"Tarefas concluídas: {done} de {total}");
        _ring.Value = total == 0 ? 0 : done / (double)total;
        if (_editor != null) return;
        _list.Children.Clear();
        var items = Svc.Tasks.Sorted().ToList();
        _empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _card.Padding = items.Count == 0 ? new Thickness(12) : new Thickness(8, 8, 6, 2);
        foreach (var t in items)
        {
            if (_list.Children.Count > 0)
                _list.Children.Add(new Border { Height = 1, Background = K.Stroke, Margin = new Thickness(30, 0, 4, 0), IsHitTestVisible = false });
            _list.Children.Add(Row(t));
        }
    }

    UIElement Row(TaskItem t)
    {
        var g = K.Cols("30", "*", "auto", "auto") ; g.Tag = t;
        g.MinHeight = 38;
        g.Background = Brushes.Transparent;
        var check = K.IconBtn(t.Done ? "\uE73E" : "\uEA3A", "Concluir", () => Svc.Tasks.ToggleDone(t), 14, 26, 26, t.Done ? K.Accent : K.Dim);
        g.Children.Add(check);
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
        var txt = K.T(t.Text, 12.5, t.Done ? K.Faint : K.Fg);
        if (t.Done) txt.TextDecorations = TextDecorations.Strikethrough;
        txt.Cursor = Cursors.IBeam; txt.ToolTip = "Duplo clique para editar";
        txt.MouseLeftButtonDown += (_, e) => { _selected = t; if (e.ClickCount == 2) { e.Handled = true; Edit(g, t); } };
        col.Children.Add(txt);
        var meta = Meta(t);
        if (meta.Length > 0)
        {
            var support = K.Cols("auto", "*");
            support.Children.Add(Ico.Make(t.Repeat == TaskRepeat.None ? "clock" : "repeat", 11, K.Faint, 1.8).Vc().M(0, 0, 5, 0));
            support.Children.Add(K.T(meta, 11, K.Faint).At(col: 1));
            col.Children.Add(support);
        }
        g.Children.Add(col.At(col: 1));
        g.Children.Add(K.IconBtn("\uE91F", "Prioridade: " + PrioName[t.Priority] + " (clique para alterar)", () => { t.Priority = (t.Priority + 2) % 3; Svc.Tasks.Save(); }, 10, 24, 26, PrioColor[t.Priority]).At(col: 2));
        g.Children.Add(K.IconBtn("\uE74D", "Excluir", () => Svc.Tasks.Remove(t), 12, 26, 26, K.Dim).At(col: 3));
        return g;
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
                if (_shown) return;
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
    readonly TextBlock _month = K.T("", 15, K.Accent, true);
    static readonly Brush[] EventInk = { K.Sky, K.Violet, K.Orange };
    readonly Grid _weekHead = new();
    readonly Grid _days = new();
    readonly TextBlock _dayTitle = K.T("Hoje", 11, K.Fg, true);
    readonly TextBlock _daySub = K.T("Adicione um evento ou conecte um calendário.", 10.5, K.Dim);
    readonly StackPanel _events = new();
    readonly TextBox _title = K.Box("Título do evento"), _when = K.Box("HH:mm");
    readonly TextBlock _hint = K.T("", 10, K.Orange);
    readonly Button _eventButton;
    Border _form = null!;
    DateTime _monthStart = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    DateTime _sel = DateTime.Today;
    static readonly CultureInfo PtBr = new("pt-BR");
    static readonly string[] Wd = { "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom" };

    internal void ToggleForm()
    {
        bool open = _form.Visibility != Visibility.Visible;
        _form.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = Visibility.Collapsed;
        Refresh();
    }

    public AgendaView()
    {
        // Esquerda: calendário do mês (semana Seg→Dom; fim de semana um tom abaixo; hoje em círculo no acento).
        var navL = AyaKit.Circle("chevron-left", "Mês anterior", () => ShiftMonth(-1), 24, K.CardStrong, K.Dim, 12);
        var navR = AyaKit.Circle("chevron-right", "Próximo mês", () => ShiftMonth(1), 24, K.CardStrong, K.Dim, 12);
        var monthRow = K.Cols("*", "auto", "auto");
        monthRow.Children.Add(_month.Vc());
        monthRow.Children.Add(navL.At(col: 1));
        monthRow.Children.Add(navR.At(col: 2).M(4, 0, 0, 0));
        for (int c = 0; c < 7; c++)
        {
            _weekHead.ColumnDefinitions.Add(new ColumnDefinition());
            var w = Wd[c];
            var wt = K.T(w, 8.5, w is "Sáb" or "Dom" ? K.Faint : K.Dim, true);
            wt.HorizontalAlignment = HorizontalAlignment.Center;
            _weekHead.Children.Add(wt.At(col: c));
        }
        for (int c = 0; c < 7; c++) _days.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < 6; r++) _days.RowDefinitions.Add(new RowDefinition { MinHeight = 16 });
        var cal = new Grid { Width = 208 };
        cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cal.RowDefinitions.Add(new RowDefinition { MaxHeight = 144 });
        cal.Children.Add(monthRow);
        cal.Children.Add(_weekHead.At(row: 1).M(0, 8, 0, 4));
        cal.Children.Add(_days.At(row: 2));

        // Direita: painel do dia selecionado com o botão de novo evento.
        _dayTitle.Margin = new Thickness(0, 0, 0, 10);
        _events.Margin = new Thickness(0, 4, 0, 0);
        _daySub.TextWrapping = TextWrapping.Wrap;
        _eventButton = AyaKit.Pill("+ Evento", () =>
        {
            ToggleForm();
            if (_form.Visibility == Visibility.Visible) _title.Focus();
        }, K.Accent, AyaKit.Soft(K.Accent), 28, 11, 14);
        TasksView.MaskWhen(_when);
        _when.ToolTip = "Hora do evento no dia selecionado (HH:mm)";
        System.Windows.Automation.AutomationProperties.SetName(_when, "Hora do evento");
        _when.TextChanged += (_, _) => _hint.Visibility = Visibility.Collapsed;
        _hint.Visibility = Visibility.Collapsed;
        _hint.TextWrapping = TextWrapping.Wrap;
        var formRow = K.Cols("*", "74", "auto");
        formRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        formRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        formRow.Children.Add(_title);
        formRow.Children.Add(_when.At(col: 1).M(4, 0, 0, 0));
        formRow.Children.Add(AyaKit.Circle("plus", "Adicionar evento local", Add, 28, AyaKit.Soft(K.Accent, 0x40), K.Accent, 13).At(col: 2).M(4, 0, 0, 0));
        var formIn = new StackPanel();
        formIn.Children.Add(formRow);
        formIn.Children.Add(_hint);
        _form = AyaKit.Card(formIn, 8, 14);
        _form.Margin = new Thickness(0, 8, 0, 0);
        _form.Visibility = Visibility.Collapsed;

        var rightIn = new StackPanel();
        rightIn.Children.Add(_dayTitle);
        rightIn.Children.Add(_events);
        rightIn.Children.Add(_daySub);
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        btnRow.Children.Add(_eventButton);
        var refresh = AyaKit.Circle("timer", "Atualizar calendários externos", () => _ = Svc.Calendar.RefreshIcsAsync(), 26, K.CardStrong, K.Dim, 13);
        refresh.Margin = new Thickness(6, 0, 0, 0);
        btnRow.Children.Add(refresh);
        rightIn.Children.Add(btnRow);
        rightIn.Children.Add(_form);
        var scroll = K.Scroll(rightIn, false);
        _form.IsVisibleChanged += (_, _) => scroll.ScrollToTop();
        var right = AyaKit.Card(scroll, 14, 20);
        right.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 260;
            right.Padding = new Thickness(narrow || e.NewSize.Height < 160 ? 8 : 14);
            Grid.SetColumnSpan(_title, narrow ? 3 : 1);
            Grid.SetRow(_when, narrow ? 1 : 0);
            Grid.SetRow(formRow.Children[2], narrow ? 1 : 0);
            _title.Margin = new Thickness(0, 0, 0, narrow ? 4 : 0);
        };

        var root = K.Cols("auto", "*");
        root.Margin = new Thickness(4, 4, 4, 2);
        root.Children.Add(cal);
        root.Children.Add(right.At(col: 1).M(12, 0, 0, 0));
        Root.Children.Add(root);

        _title.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        _when.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
    }

    public override bool KeepOpen => _title.IsKeyboardFocusWithin || _when.IsKeyboardFocusWithin;
    public override void Shown() { Svc.Calendar.Changed += Refresh; Refresh(); }
    public override void Hidden() { Svc.Calendar.Changed -= Refresh; }

    void ShiftMonth(int delta)
    {
        _monthStart = _monthStart.AddMonths(delta);
        _sel = _monthStart.AddDays(Math.Min(_sel.Day, DateTime.DaysInMonth(_monthStart.Year, _monthStart.Month)) - 1);
        Refresh();
    }

    internal static bool TryEventTime(DateTime selected, string text, out DateTime start)
    {
        start = default;
        if (!TasksView.TryParseWhen(text.Trim(), out var time)) return false;
        start = selected.Date.Add(time.TimeOfDay);
        return start <= DateTime.MaxValue.AddHours(-1);
    }

    void Add()
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) return;
        if (!TryEventTime(_sel, _when.Text, out var d))
        {
            _hint.Text = "Hora inválida (use HH:mm)";
            _hint.Visibility = Visibility.Visible;
            _when.Focus();
            _when.SelectAll();
            return;
        }
        var ev = new CalEvent { Title = _title.Text.Trim(), Start = d, End = d.AddHours(1) };
        Svc.Calendar.AddLocal(ev);
        _title.Text = ""; _when.Text = "";
        _form.Visibility = Visibility.Collapsed;
        Refresh();
    }

    void Refresh()
    {
        var today = DateTime.Today;
        _month.Text = PtBr.TextInfo.ToTitleCase(_monthStart.ToString("MMMM", PtBr));

        // Grade do mês
        bool hadFocus = _days.IsKeyboardFocusWithin;
        Button? selected = null;
        _days.Children.Clear();
        int offset = ((int)_monthStart.DayOfWeek + 6) % 7;   // segunda = 0
        int daysInMonth = DateTime.DaysInMonth(_monthStart.Year, _monthStart.Month);
        var first = _monthStart.AddDays(-offset);
        var busy = new HashSet<DateTime>();
        foreach (var e in Svc.Calendar.Between(first, first.AddDays(42)))
            for (var day = e.Start.Date < first ? first : e.Start.Date; day < e.End && day < first.AddDays(42); day = day.AddDays(1))
                busy.Add(day);
        for (int i = 0; i < 42; i++)
        {
            int dayNum = i - offset + 1;
            var date = _monthStart.AddDays(dayNum - 1);
            bool inMonth = dayNum >= 1 && dayNum <= daysInMonth;
            bool isToday = date == today, isSel = date == _sel;
            bool weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var num = K.T(date.Day.ToString("00", CultureInfo.InvariantCulture), 10,
                isToday ? K.Ink : !inMonth ? K.Muted : weekend ? K.Faint : K.Dim, isToday || isSel);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            num.VerticalAlignment = VerticalAlignment.Center;
            bool marked = busy.Contains(date);
            var face = new Grid { Width = 22, Height = 16 };     // a linha desce a ~18 com a ilha no tamanho mínimo
            face.Children.Add(num);
            if (marked)
                face.Children.Add(new Border
                {
                    Width = 3, Height = 3, CornerRadius = new CornerRadius(1.5), Background = isToday ? K.Ink : K.Accent,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom
                });
            var cell = new Button
            {
                Style = K.Ghost, Width = 24, MaxHeight = 22, Padding = new Thickness(0), Tag = new CornerRadius(11), Content = face,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch,
                Background = isToday ? K.Accent : Brushes.Transparent,
                BorderBrush = isSel && !isToday ? K.Fg : Brushes.Transparent, BorderThickness = new Thickness(1)
            };
            var d = date;
            cell.Click += (_, _) => { _sel = d; Refresh(); };
            FK.Accessible(cell, $"{d.Day:00}/{d.Month:00}" + (isToday ? ", hoje" : "") + (marked ? ", com eventos" : "") + (isSel ? ", selecionado" : ""));
            if (isSel) selected = cell;
            _days.Children.Add(cell.At(row: i / 7, col: i % 7));
        }
        if (hadFocus) selected?.Focus();

        // Painel do dia
        bool creating = _form.Visibility == Visibility.Visible;
        string action = creating ? "Voltar" : "+ Evento";
        ((TextBlock)_eventButton.Content).Text = action;
        System.Windows.Automation.AutomationProperties.SetName(_eventButton, action);
        _dayTitle.Visibility = _events.Visibility = creating ? Visibility.Collapsed : Visibility.Visible;
        _daySub.Visibility = Visibility.Collapsed;
        if (creating) return;
        _events.Children.Clear();
        var evs = Svc.Calendar.Between(_sel, _sel.AddDays(1));
        _dayTitle.Text = _sel == today ? "Hoje" : _sel.ToString("ddd, dd MMM", PtBr).Replace(".", "");
        if (evs.Count == 0)
        {
            var none = K.T("Sem agenda", 15, K.Fg, true);
            _events.Children.Add(none);
            _daySub.Visibility = Visibility.Visible;
        }
        else
        {
            int n = 0;
            foreach (var e in evs)
            {
                var g = K.Cols("48", "11", "*", "auto");
                g.Margin = new Thickness(0, 0, 0, 7);
                g.Children.Add(K.T(e.AllDay ? "dia todo" : e.Start.ToString("HH:mm", PtBr), 11, K.Fg, true).Vc());
                g.Children.Add(new Border
                {
                    Width = 3, MinHeight = 18, CornerRadius = new CornerRadius(1.5), Background = EventInk[n++ % EventInk.Length],
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch
                }.At(col: 1));
                var s = new StackPanel();
                var t = K.T(e.Title, 12, K.Fg, true); t.TextTrimming = TextTrimming.CharacterEllipsis; s.Children.Add(t);
                if (e.Location.Length > 0) s.Children.Add(K.T(e.Location, 10, K.Dim));
                else if (Svc.Calendar.IsLocal(e))
                    s.Margin = new Thickness(0, -0.8, 0, 0.8); // uma linha: compensa a diferença de tinta com o horário
                g.Children.Add(s.Vc().At(col: 2));
                var ev = e;
                if (Svc.Calendar.IsLocal(e)) g.Children.Add(K.IconBtn("\uE711", "Remover", () => Svc.Calendar.RemoveLocal(ev), 10, 22, 22, K.Dim).Vc().At(col: 3));
                _events.Children.Add(g);
            }
        }
    }
}

sealed class ShortcutsView : PageBase
{
    readonly WrapPanel _tiles = new();
    readonly TextBox _name = K.Box("Nome"), _cmd = K.Box("Programa, pasta, site ou ms-settings:…"), _args = K.Box("Argumentos (opcional)");

    const double TileHeight = 66, TileGap = 8;
    readonly TextBlock _hint = K.T("", 11, K.Orange);
    readonly Border _form;
    double _tileWidth = 92;

    public ShortcutsView()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = K.Scroll(_tiles);
        Root.Children.Add(scroll);

        var top = K.Cols("150", "*");
        top.Children.Add(_name);
        top.Children.Add(_cmd.At(col: 1).M(6, 0, 0, 0));
        var bottom = K.Cols("*", "auto", "auto");
        bottom.Margin = new Thickness(0, 6, 0, 0);
        bottom.Children.Add(_args);
        bottom.Children.Add(AyaKit.Pill("Cancelar", () => ToggleForm(false), K.Fg, K.CardStrong, 30, 12, 13).At(col: 1).M(6, 0, 0, 0));
        bottom.Children.Add(AyaKit.Pill("Salvar", Add, K.Accent, AyaKit.Soft(K.Accent, 0x40), 30, 12, 15).At(col: 2).M(6, 0, 0, 0));
        var formIn = new StackPanel();
        formIn.Children.Add(top);
        formIn.Children.Add(bottom);
        _hint.Visibility = Visibility.Collapsed;
        formIn.Children.Add(_hint.M(2, 4, 0, 0));
        _form = AyaKit.Card(formIn, 8, 16);
        _form.Margin = new Thickness(0, 8, 0, 0);
        _form.Visibility = Visibility.Collapsed;
        Root.Children.Add(_form.At(row: 1));

        foreach (var box in new[] { _name, _cmd, _args })
        {
            box.TextChanged += (_, _) => _hint.Visibility = Visibility.Collapsed;
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; Add(); }
                else if (e.Key == Key.Escape) { e.Handled = true; ToggleForm(false); }
            };
        }

        _tiles.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            int columns = Math.Max(3, (int)((e.NewSize.Width + TileGap) / 108));
            // 1 a menos: o arredondamento do layout a 125% empurrava a última coluna para a linha de baixo.
            double width = Math.Floor(e.NewSize.Width / columns) - TileGap - 1;
            if (width <= 0 || Math.Abs(width - _tileWidth) < 0.5) return;
            _tileWidth = width;
            foreach (FrameworkElement tile in _tiles.Children) Fit(tile);
        };
        Refresh();
    }

    public override bool KeepOpen => _name.IsKeyboardFocusWithin || _cmd.IsKeyboardFocusWithin || _args.IsKeyboardFocusWithin;

    void ToggleForm(bool open)
    {
        _form.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = Visibility.Collapsed;
        if (!open) { _name.Text = _cmd.Text = _args.Text = ""; return; }
        IslandWindow.Instance?.EnableKeyboard();
        _form.Dispatcher.BeginInvoke(() => { if (_form.IsVisible) _name.Focus(); }, DispatcherPriority.Input);
    }

    void Add()
    {
        bool noName = string.IsNullOrWhiteSpace(_name.Text), noCommand = string.IsNullOrWhiteSpace(_cmd.Text);
        if (noName || noCommand)
        {
            _hint.Text = "Informe o nome e o que o atalho deve abrir.";
            _hint.Visibility = Visibility.Visible;
            (noName ? _name : _cmd).Focus();
            return;
        }
        Settings.Current.Shortcuts.Add(new ShortcutItem { Name = _name.Text.Trim(), Command = _cmd.Text.Trim(), Args = _args.Text.Trim() });
        Settings.Apply();
        ToggleForm(false);
        Refresh();
    }

    void Fit(FrameworkElement tile)
    {
        tile.Width = _tileWidth;
        if (tile is Button { Content: FrameworkElement content }) content.Width = _tileWidth - 4;
    }

    static (string Icon, Brush Ink) Kind(string command)
    {
        if (command.StartsWith("ms-settings", StringComparison.OrdinalIgnoreCase)) return ("settings", K.Violet);
        if (command.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || command.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || command.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return ("cloud", K.Sky);
        // Caminho de rede fica de fora: consultar um servidor ausente travaria a UI.
        bool local = command.Length > 2 && command[1] == ':' && char.IsAsciiLetter(command[0])
            && new DriveInfo(command[..1]).DriveType is DriveType.Fixed or DriveType.Removable;
        return local && Directory.Exists(command) ? ("folder", K.Orange) : ("zap", K.Accent);
    }

    Button Tile(UIElement content, string name)
    {
        var b = new Button
        {
            Style = K.Ghost, Content = content, Height = TileHeight, Padding = new Thickness(0), Tag = new CornerRadius(16),
            Margin = new Thickness(0, 0, TileGap, TileGap)
        };
        FK.Accessible(b, name);
        Interaction.Press(b, 0.97);
        return b;
    }

    static StackPanel TileFace(string icon, Brush ink, string label)
    {
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var badge = AyaKit.Badge(icon, ink, 30, 15);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(badge);
        var text = K.T(label, 12, K.Fg, true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        face.Children.Add(text.M(3, 5, 3, 0));
        return face;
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
            var (icon, ink) = Kind(s.Command);
            var b = Tile(TileFace(icon, ink, s.Name), s.Name);
            b.Background = K.Card;
            Fit(b);
            b.Click += (_, _) => Run(s);
            var menu = new ContextMenu();
            var del = new MenuItem { Header = "Remover atalho" };
            del.Click += (_, _) => { Settings.Current.Shortcuts.Remove(s); Settings.Apply(); Refresh(); };
            menu.Items.Add(del);
            b.ContextMenu = menu;
            b.ToolTip = s.Command + (s.Args.Length > 0 ? " " + s.Args : "") + " (clique direito para remover)";
            _tiles.Children.Add(b);
        }

        var dashed = AyaKit.Dashed(TileFace("plus", K.Dim, "Adicionar"), 16);
        dashed.Height = TileHeight;
        var add = Tile(dashed, "Adicionar atalho");
        add.Click += (_, _) => ToggleForm(true);
        Fit(add);
        _tiles.Children.Add(add);
    }
}
