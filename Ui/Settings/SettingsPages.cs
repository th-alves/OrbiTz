using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Uma linha da tabela de páginas da barra lateral.</summary>
sealed record PageDef(string Id, string Group, string Title, string Subtitle, string Glyph, Action<SettingsPage> Build);

/// <summary>
/// Uma página montada: conteúdo, linhas (índice da busca) e o que reler quando os ajustes mudam. Montar não tem
/// efeito colateral: inscrições e timers só entram em <see cref="Show"/>, porque a busca monta páginas soltas.
/// </summary>
sealed partial class SettingsPage
{
    static AppSettings S => Settings.Current;

    readonly SettingsWindow _win;
    readonly PageDef _def;
    readonly List<SettingsSection> _sections = new();
    readonly List<Action> _syncs = new(), _commits = new(), _show = new(), _hide = new(), _hovers = new();
    bool _shown, _syncing;

    public StackPanel Root { get; } = new();
    public List<SettingsRow> Rows { get; } = new();
    /// <summary>Descartada: perda de foco atrasada não pode regravar o texto velho.</summary>
    public bool Retired { get; set; }
    bool Dead => Retired || _win.Gone;

    public SettingsPage(SettingsWindow win, PageDef def)
    {
        _win = win;
        _def = def;
    }

    public void Sync()
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            foreach (var sync in _syncs) sync();
            foreach (var section in _sections) section.Dividers();
        }
        finally { _syncing = false; }
    }

    /// <summary>Grava os campos de texto ainda em edição.</summary>
    public void Commit()
    {
        foreach (var commit in _commits) commit();
    }

    public void Show()
    {
        if (_shown || Dead) return;
        _shown = true;
        foreach (var a in _show) a();
    }

    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        foreach (var a in _hide) a();
    }

    public void HoverForShot()
    {
        var row = Rows.FirstOrDefault(r => r.Activate != null);
        row?.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        if (_hovers.Count > 0) _hovers[0]();
    }

    void Changed(SettingsChange kind, bool preview = false)
    {
        _win.Queue(kind, preview);
        Sync();
    }

    // ---------------- estrutura ----------------

    SettingsSection Section(string title)
    {
        var section = new SettingsSection(title);
        _sections.Add(section);
        Root.Children.Add(section.View);
        return section;
    }

    SettingsRow Row(SettingsSection section, string title, string help = "", FrameworkElement? control = null,
        string keys = "", FrameworkElement? icon = null, string? searchTitle = null, bool index = true)
    {
        var entry = new SettingEntry(_def.Id, _def.Title, section.Title, searchTitle ?? title, help, keys);
        var row = new SettingsRow(entry, title, help, control, icon);
        section.Add(row);
        if (index && entry.Title.Length > 0) Rows.Add(row);
        return row;
    }

    /// <summary>Linha só de botões; entra na busca pelo nome dado.</summary>
    SettingsRow Actions(SettingsSection section, string searchTitle, string keys, params Button[] buttons)
    {
        var row = Row(section, "", keys: keys, searchTitle: searchTitle);
        var wrap = new WrapPanel();
        foreach (var b in buttons)
        {
            b.Margin = new Thickness(0, 2, 8, 2);
            wrap.Children.Add(b);
        }
        row.Below(wrap);
        return row;
    }

    SettingsRow Info(SettingsSection section, string title, string value, Brush? tone = null, string keys = "")
    {
        var v = K.T(value, 12.8, tone ?? K.Dim);
        v.MaxWidth = 380;
        v.ToolTip = value;
        return Row(section, title, "", v, keys);
    }

    // ---------------- controles ----------------

    SettingsRow Switch(SettingsSection section, string title, string help, Func<bool> get, Action<bool> set,
        SettingsChange kind, string keys = "", Func<bool>? when = null)
    {
        var sw = new SwitchToggle { VerticalAlignment = VerticalAlignment.Center }.Named(title);
        sw.SnapTo(get());
        var row = Row(section, title, help, sw, keys);
        row.Dim = on => sw.Opacity = on ? 1 : 0.4;
        row.Activate = sw.Toggle;
        sw.Toggled += on => { set(on); Changed(kind); };
        _syncs.Add(() =>
        {
            sw.IsOn = get();
            if (when != null) row.SetActive(when());
        });
        return row;
    }

    SettingsRow Slider(SettingsSection section, string title, string help, double min, double max, Func<double> get,
        Action<double> set, double def, string unit, SettingsChange kind, bool preview = false, string keys = "",
        Func<bool>? when = null, int decimals = 0, string? zero = null)
    {
        string number = decimals == 0 ? "0" : "0." + new string('0', decimals);
        string Format(double v) => zero != null && v == 0 ? zero
            : v.ToString(number, SettingsUi.Br) + (unit.Length == 0 ? "" : unit == "%" ? "%" : " " + unit);

        var slider = new PillSlider
        {
            Width = 200, Height = 20, TrackHeight = 4, ThumbRadius = 7, Halo = false, ShowThumb = true,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
            KeyStep = Math.Max(0.02, Math.Pow(10, -decimals) / Math.Max(1e-6, max - min)),   // a seta anda ao menos uma unidade
            ToolTip = "Duplo clique volta ao padrão"
        }.Named(title);
        var box = SettingsUi.ValueBox(title + ", valor");
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(slider);
        panel.Children.Add(SettingsUi.Pill(box, 82));

        string shown = "";
        void Place() => slider.Value = max > min ? (get() - min) / (max - min) : 0;
        void Read()
        {
            shown = Format(get());
            box.Text = shown;
            Place();
        }
        void Write(double v)
        {
            set(Math.Round(Math.Clamp(v, min, max), decimals));
            Changed(kind, preview);
        }
        void CommitBox()
        {
            if (Dead || box.Text == shown) return;
            string text = box.Text.Trim();
            double v;
            if (zero != null && text.Equals(zero, StringComparison.OrdinalIgnoreCase)) v = 0;
            else
            {
                var digits = new string(text.Replace(',', '.').Where(c => char.IsDigit(c) || c is '.' or '-').ToArray());
                if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { Read(); return; }
            }
            shown = box.Text;
            Write(v);
        }

        slider.Changed += x =>
        {
            Write(min + x * (max - min));
            shown = Format(get());
            box.Text = shown;
        };
        slider.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2) return;
            e.Handled = true;
            Write(def);
            Read();
        };
        box.GotKeyboardFocus += (_, _) =>
        {
            shown = get().ToString(number, SettingsUi.Br);
            box.Text = shown;
            box.SelectAll();
        };
        box.LostKeyboardFocus += (_, _) => { CommitBox(); Read(); };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            CommitBox();
            shown = get().ToString(number, SettingsUi.Br);
            box.Text = shown;
            box.SelectAll();
            Place();
        };

        var row = Row(section, title, help, panel, keys);
        row.Dim = on => slider.Opacity = on ? 1 : 0.4;
        _commits.Add(CommitBox);
        _syncs.Add(() =>
        {
            if (!box.IsKeyboardFocused) Read();
            if (when != null) row.SetActive(when());
        });
        return row;
    }

    SettingsRow Segmented<T>(SettingsSection section, string title, string help, (string, T)[] items, Func<T> get,
        Action<T> set, SettingsChange kind, string keys = "", Func<bool>? when = null) where T : notnull
    {
        var control = new SegmentedControl<T>(items, title);
        var row = Row(section, title, help, control, keys);
        control.Group.Picked += v => { set(v); Changed(kind); };
        _hovers.Add(control.Group.HoverForShot);
        _syncs.Add(() =>
        {
            control.Group.Set(get());
            if (when != null) row.SetActive(when());
        });
        return row;
    }

    /// <summary>
    /// Campo de texto que grava ao sair, no Enter (uma linha) ou quando a janela fecha/troca de página.
    /// <paramref name="commit"/> recebe o texto com quebras "\n".
    /// </summary>
    TextBox Field(string name, Func<string> get, Action<string> commit, bool multiline = false)
    {
        var t = K.Box("", multiline);
        t.FontSize = K.Snap(13);
        AutomationProperties.SetName(t, name);
        if (multiline) { t.MinHeight = 76; t.MaxHeight = 180; t.Padding = new Thickness(12, 9, 12, 9); }
        else { t.Height = 34; t.Padding = new Thickness(12, 0, 12, 0); }
        static string Normal(string s) => s.Replace("\r\n", "\n");
        // O que a tela mostrou por último: sem edição do usuário nada é regravado.
        string shown = "";
        void Read()
        {
            shown = Normal(get());
            if (Normal(t.Text) != shown) t.Text = shown;
        }
        void Commit()
        {
            if (Dead || Normal(t.Text) == shown) return;
            shown = Normal(t.Text);
            commit(shown);
            Read();
            Changed(SettingsChange.Service);
        }
        Read();
        // Sem foco novo (Alt+Tab) ou no menu do próprio campo (Colar) a edição continua: regravar aqui comeria a linha nova.
        t.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not (null or ContextMenu or MenuItem)) Commit(); };
        if (!multiline)
            t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
        _commits.Add(Commit);
        _syncs.Add(() => { if (!t.IsKeyboardFocused && Normal(t.Text) == shown) Read(); });
        return t;
    }

    static void OpenShell(string target, Action<string>? failed = null)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e)
        {
            Log.Write(e);
            failed?.Invoke("Não foi possível abrir.");
        }
    }

    static bool Confirm(string message, MessageBoxImage icon)
        => MessageBox.Show(message, "TzOrbity", MessageBoxButton.YesNo, icon) == MessageBoxResult.Yes;
}
