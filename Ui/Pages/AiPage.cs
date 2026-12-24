using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Shapes;

namespace TzOrbity;

/// <summary>Agentes de IA: um cartão por agente, com o estado num anel em volta da marca e o uso real quando informado.</summary>
public sealed class AiPage : PollingPage, IFrameSink
{
    static readonly Brush WaitingStroke = AyaKit.Soft(K.Orange, 0x59);

    readonly AyaHeader _header;
    readonly StackPanel _list = new() { VerticalAlignment = VerticalAlignment.Top };
    readonly StackPanel _empty, _off;
    readonly TextBlock _foot = K.T("As métricas mostram apenas os dados de uso disponíveis.", 11, K.Faint);
    /// <summary>Altura da página a partir da qual a nota do pé não disputa espaço com os cartões.</summary>
    const double FootRoom = 250;
    bool _roomy, _any;
    readonly Dictionary<string, AgentCard> _cards = new();
    readonly List<StateRing> _spinning = new();
    double _angle;

    public AiPage()
    {
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _header = new AyaHeader("", AyaKit.TitleLeft(Brand.Sparkle(14, K.Fg), "Agentes de IA"));
        Root.Children.Add(_header.M(4, 0, 4, K.Gap / 2));
        _empty = AyaKit.EmptyState(Brand.Sparkle(28, K.Dim), "Nenhum agente detectado",
            "Abra o Claude, o Codex ou o Cursor para acompanhar o status aqui.");
        _off = AyaKit.EmptyState(Brand.Sparkle(28, K.Faint), "Agentes desativados",
            "Módulo de Agentes de IA desativado nas Configurações.");
        var host = new Grid();
        host.Children.Add(K.Scroll(_list));
        host.Children.Add(_empty);
        host.Children.Add(_off);
        Root.Children.Add(host.At(row: 1));
        _foot.Margin = new Thickness(4, 4, 4, 0);
        _foot.ToolTip = _foot.Text;
        Root.Children.Add(_foot.At(row: 2));
        Root.SizeChanged += (_, e) =>
        {
            _header.ShowDate(e.NewSize.Width >= 440);
            _roomy = e.NewSize.Height >= FootRoom;
            SyncFoot();
        };
    }

    void SyncFoot() => _foot.Visibility = _any && _roomy ? Visibility.Visible : Visibility.Collapsed;

    public override IEnumerable<FrameworkElement> RevealTargets =>
        new FrameworkElement[] { _header }.Concat(_list.Children.Count == 0
            ? new FrameworkElement[] { _empty.Visibility == Visibility.Visible ? _empty : _off }
            : _list.Children.OfType<FrameworkElement>().Take(4));

    protected override void StartPolling()
    {
        _header.Start();
        Svc.Agents.Changed += Rebuild;
        Settings.ChangedKind += OnSettings;      // religar as animações volta a girar o anel
        Rebuild();
    }

    protected override void StopPolling()
    {
        _header.Stop();
        Svc.Agents.Changed -= Rebuild;
        Settings.ChangedKind -= OnSettings;
        MotionHost.Detach(this);
    }

    void OnSettings(SettingsChange kind) => Rebuild();

    double IFrameSink.MinInterval => 1.0 / 30;

    bool IFrameSink.Step(double dt)
    {
        if (!Polling || !MotionOn || _spinning.Count == 0) return false;
        _angle = (_angle + dt * 110) % 360;
        for (int i = 0; i < _spinning.Count; i++) _spinning[i].Angle = _angle;
        return true;
    }

    static int Rank(AgentStatus a) => a.State switch { AgentState.NeedsInput => 0, AgentState.Offline => 2, _ => 1 };

    internal static (string Text, Brush Ink) Label(AgentState s) => s switch
    {
        AgentState.Working => ("Em execução", K.Green),
        AgentState.NeedsInput => ("Aguardando você", K.Orange),
        AgentState.Done => ("Concluído", K.Sky),
        AgentState.Idle => ("Disponível", K.Dim),
        AgentState.Unavailable => ("Indisponível", K.Red),
        _ => ("Offline", K.Faint)
    };

    void Rebuild()
    {
        bool on = Settings.Current.IsOn("ai");
        IReadOnlyList<AgentStatus> statuses = on ? Svc.Agents.Statuses : Array.Empty<AgentStatus>();
        _off.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _empty.Visibility = on && statuses.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _any = statuses.Count > 0;
        SyncFoot();

        // Um agente só: cartão maior e no meio, para a página não parecer vazia.
        bool hero = statuses.Count == 1;
        _list.VerticalAlignment = hero ? VerticalAlignment.Center : VerticalAlignment.Top;

        var cards = new List<AgentCard>(statuses.Count);
        foreach (var a in statuses.OrderBy(Rank))
        {
            if (!_cards.TryGetValue(a.Id, out var card) || card.Hero != hero) card = new AgentCard(a, hero);
            _cards[a.Id] = card;
            card.Update(a);
            cards.Add(card);
        }
        foreach (var id in _cards.Keys.Where(k => statuses.All(a => a.Id != k)).ToList()) _cards.Remove(id);

        if (!_list.Children.Cast<UIElement>().SequenceEqual(cards))
        {
            _list.Children.Clear();
            foreach (var card in cards) _list.Children.Add(card);
        }

        _spinning.Clear();
        foreach (var card in cards)
            if (card.Working) _spinning.Add(card.Ring);
        if (_spinning.Count > 0 && Polling && MotionOn) MotionHost.Attach(this);
    }

    /// <summary>Anel de estado em volta da marca. O arco é uma geometria fixa: por quadro só gira a transformação.</summary>
    sealed class StateRing : Grid
    {
        const double Thick = 2.5;
        readonly Ellipse _circle = new() { StrokeThickness = Thick, Stroke = K.Track };
        readonly System.Windows.Shapes.Path _arc;
        readonly RotateTransform _spin;

        public StateRing(double size, UIElement badge)
        {
            Width = Height = size;
            double c = size / 2, r = (size - Thick) / 2, end = 100 * Math.PI / 180;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(c, c - r), false, false);
                ctx.ArcTo(new Point(c + r * Math.Sin(end), c - r * Math.Cos(end)), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            _spin = new RotateTransform(0, c, c);
            _arc = new System.Windows.Shapes.Path
            {
                Data = geo, Width = size, Height = size, StrokeThickness = Thick, RenderTransform = _spin,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            Children.Add(_circle);
            Children.Add(_arc);
            Children.Add(badge);
            if (badge is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
        }

        public double Angle { set => _spin.Angle = value; }

        public void Set(AgentState state, Brush ink)
        {
            bool working = state == AgentState.Working;
            _arc.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            _arc.Stroke = ink;
            _circle.Stroke = state is AgentState.NeedsInput or AgentState.Done or AgentState.Unavailable ? ink : K.Track;
        }
    }

    sealed class AgentCard : Border
    {
        public bool Hero { get; }
        public bool Working { get; private set; }
        public StateRing Ring { get; }

        readonly TextBlock _name = K.T("", 13, K.Fg, true);
        readonly TextBlock _message = K.T("", 12, K.Dim);
        readonly TextBlock _note = K.T("", 11, K.Faint);
        readonly Border _tag = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        readonly Grid _progress = K.Cols("*", "auto");
        readonly ColumnDefinition _done = new(), _left = new();
        readonly TextBlock _percent = K.Num("", 11, K.Dim);
        readonly StackPanel _usage = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly RingGauge _session, _week;
        readonly StackPanel _sessionBox, _weekBox;
        AgentState? _state;

        public AgentCard(AgentStatus a, bool hero)
        {
            Hero = hero;
            Background = K.Card;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(20);
            Padding = hero ? new Thickness(18) : new Thickness(10, 6, 10, 6);
            Margin = new Thickness(0, 0, 0, hero ? 0 : 6);

            Ring = new StateRing(hero ? 60 : 42, Brand.BadgeFor(a.Name, a.Letter, a.ColorHex, hero ? 46 : 32));
            var g = K.Cols("auto", "*", "auto");
            g.Children.Add(Ring.Vc());

            var text = new StackPanel { Margin = new Thickness(hero ? 14 : 10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var head = K.Cols("auto", "auto");
            head.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Add(_name);
            head.Children.Add(_tag.At(col: 1));
            text.Children.Add(head);
            text.Children.Add(_message);

            var bar = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(_done);
            bar.ColumnDefinitions.Add(_left);
            bar.Children.Add(new Border { Background = K.Track, CornerRadius = new CornerRadius(2) }.At(colSpan: 2));
            bar.Children.Add(new Border { Background = K.AccentGradient, CornerRadius = new CornerRadius(2) });
            _progress.Margin = new Thickness(0, 2, 0, 0);
            _progress.Children.Add(bar);
            _progress.Children.Add(_percent.At(col: 1).M(8, 0, 0, 0));
            text.Children.Add(_progress);
            text.Children.Add(_note);
            g.Children.Add(text.At(col: 1));

            (_sessionBox, _session) = Gauge("sessão", hero);
            (_weekBox, _week) = Gauge("semana", hero);
            _usage.Children.Add(_sessionBox);
            _usage.Children.Add(_weekBox);
            g.Children.Add(_usage.At(col: 2));
            Child = g;
        }

        static (StackPanel, RingGauge) Gauge(string caption, bool hero)
        {
            double size = hero ? 56 : 42;
            var gauge = new RingGauge { Width = size, Height = size };
            var s = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            s.Children.Add(gauge);
            var c = K.T(caption, 9, K.Faint); c.HorizontalAlignment = HorizontalAlignment.Center;
            s.Children.Add(c);
            return (s, gauge);
        }

        public void Update(AgentStatus a)
        {
            var (label, ink) = Label(a.State);
            if (_state != a.State)
            {
                _state = a.State;
                _tag.Child = AyaKit.Tag(label, ink);
                Ring.Set(a.State, ink);
                BorderBrush = a.State == AgentState.NeedsInput ? WaitingStroke : K.CardStroke;
            }
            Working = a.State == AgentState.Working;

            _name.Text = a.Name;
            _message.Text = a.Message;
            _message.ToolTip = a.Message.Length > 0 ? a.Message : null;
            _message.Visibility = a.Message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _note.Text = a.Note;
            _note.TextWrapping = TextWrapping.Wrap;
            _note.Visibility = Hero && a.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ToolTip = a.Note.Length > 0 ? a.Note : null;

            _progress.Visibility = a.Progress != null ? Visibility.Visible : Visibility.Collapsed;
            if (a.Progress is { } p)
            {
                p = Math.Clamp(p, 0, 100);
                _done.Width = new GridLength(p, GridUnitType.Star);
                _left.Width = new GridLength(100 - p, GridUnitType.Star);
                _percent.Text = $"{Math.Round(p):0}%";
            }

            _sessionBox.Visibility = a.UsageSession != null ? Visibility.Visible : Visibility.Collapsed;
            _weekBox.Visibility = a.UsageWeekly != null ? Visibility.Visible : Visibility.Collapsed;
            _session.Value = a.UsageSession;
            _week.Value = a.UsageWeekly;

            var summary = $"{a.Name}: {label}";
            if (a.Message.Length > 0) summary += ". " + a.Message;
            if (a.Progress != null) summary += $". Progresso {a.Progress.Value:0}%";
            if (a.UsageSession != null) summary += $". Uso da sessão {a.UsageSession.Value:0}%";
            if (a.UsageWeekly != null) summary += $". Uso da semana {a.UsageWeekly.Value:0}%";
            AutomationProperties.SetName(this, summary);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    }
}
