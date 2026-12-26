namespace TzOrbity;

/// <summary>
/// Produtividade no layout do app de referência: abas Notas / Tarefas / Calendário / Atalhos com sublinhado,
/// barra superior comum (data, relógio, alfinete, marca). Tarefas segue o desenho da referência; Notas, Calendário
/// e Atalhos são telas do TzOrbity.
/// </summary>
public sealed class ProductivityPage : PageBase
{
    readonly AyaHeader _header = AyaKit.Header("pen", "Produtividade");
    readonly Grid _body = new();
    readonly ContentControl _toolbar = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    readonly AyaTabs _tabs = new(new[] { "Notas", "Tarefas", "Calendário", "Atalhos" }, K.Accent);
    Grid _head = null!;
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
            if (e.WidthChanged) FitToolbar(e.NewSize.Width);
        };
        _head = head;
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

    public void NewTask()
    {
        if (_sub is not TasksView) Select("tasks", false);
        (_sub as TasksView)?.StartTask();
    }

    /// <summary>Seleciona uma aba ("notes", "tasks", "agenda", "shortcuts"). Usado pelo harness (--page productivity=tasks).</summary>
    public void SelectTab(string id)
    {
        // --page productivity=tasks-new / agenda-new / shortcuts-new abre a criação sem gravar dados; shortcuts-new+osu já busca; agenda+2027-05-12 abre no dia; shortcuts-edit edita o primeiro.
        string typed = id.StartsWith("shortcuts-new+", StringComparison.Ordinal) ? id[14..] : "";
        if (typed.Length > 0) id = "shortcuts-new";
        if (id.StartsWith("agenda+", StringComparison.Ordinal) && DateTime.TryParse(id[7..], CultureInfo.InvariantCulture, out var day))
        {
            Select("agenda", false);
            (_sub as AgendaView)?.Go(day);
            return;
        }
        if (id == "shortcuts-edit")
        {
            Select("shortcuts", false);
            (_sub as ShortcutsView)?.EditFirst();
            return;
        }
        bool create = id is "tasks-new" or "agenda-new" or "shortcuts-new";
        if (create) id = id[..^4];
        if (!Array.Exists(Tabs, t => t.id == id)) return;
        Select(id, false);
        if (create && _sub is TasksView tasks) tasks.ToggleForm(true);
        if (create && _sub is AgendaView agenda) agenda.StartEvent();
        if (create && _sub is ShortcutsView shortcuts) shortcuts.Pick(typed);
    }

    public override bool KeepOpen => _sub?.KeepOpen ?? false;

    /// <summary>Na aba Atalhos, o que for arrastado para a ilha vira atalho em vez de ir para a Prateleira.</summary>
    public bool TakesFiles => _sub is ShortcutsView;

    public async void Take(string[] paths)
    {
        try { if (_sub is ShortcutsView shortcuts) await shortcuts.Take(paths); }
        catch (Exception e) { Log.Write(e); }
    }

    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _tabs, _toolbar }.Concat(_sub is PageBase pb ? pb.RevealTargets : new[] { _body });
    public override void Shown() { _shown = true; _header.Start(); _sub?.Shown(); }
    public override void Hidden() { _shown = false; _header.Stop(); _sub?.Hidden(); }

    /// <summary>A barra das Notas desce uma linha na ilha estreita. A do Calendário cabe ao lado das abas e fica: a altura é dos dias.</summary>
    void FitToolbar(double width)
    {
        if (width <= 0) return;
        (_sub as AgendaView)?.Fit(width);
        bool stacked = width < (_sub is AgendaView ? 430 : 580);
        Grid.SetRow(_toolbar, stacked ? 1 : 0);
        Grid.SetColumn(_toolbar, stacked ? 0 : 1);
        _toolbar.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
    }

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
        _toolbar.Content = _sub switch { NotesView notes => notes.Toolbar, AgendaView agenda => agenda.Toolbar, _ => null };
        FitToolbar(_head.ActualWidth);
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
        var addBtn = AyaKit.Circle("plus", "Nova tarefa", StartTask, 30, AyaKit.Soft(K.Accent, 0x40), K.Accent, 14);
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

    /// <summary>
    /// Abre o formulário com o cursor no campo. A ilha não toma o teclado ao ser clicada: sem pedir, o que se digita ia para o
    /// programa que estava na frente.
    /// </summary>
    internal void StartTask()
    {
        ToggleForm(true);
        IslandWindow.Instance?.EnableKeyboard();
        _input.Dispatcher.BeginInvoke(() => { if (_shown && _input.IsVisible) { _input.Focus(); Keyboard.Focus(_input); } }, DispatcherPriority.Input);
    }

    internal void ToggleForm(bool open)
    {
        _form.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) { _hint.Visibility = Visibility.Collapsed; _hint.Text = ""; _when.Text = ""; }
    }

    void EditSelected()
    {
        var t = _selected != null && Svc.Tasks.Items.Contains(_selected) ? _selected : Svc.Tasks.Sorted().FirstOrDefault(x => !x.Done);
        if (t == null) { StartTask(); return; }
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
