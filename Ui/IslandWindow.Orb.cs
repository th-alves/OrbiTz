namespace TzOrbity;

/// <summary>O Orb na ilha: os olhos no balão e a aura em volta, do chamado até a resposta.</summary>
public sealed partial class IslandWindow
{
    readonly OrbGlow _glow = new();
    internal OrbGlow Glow => _glow;     // harness
    OrbAuraWindow? _auraWin;
    bool _orbStuck;         // o balão é do Orb e fica até ele terminar de ouvir e pensar

    void BuildOrb()
    {
        _glow.Voice = () => Svc.Orb.Voice;
        _glow.Drowsy = () => Svc.Orb.Drowsy;
        Svc.Orb.Taught += OnTaught;
        Svc.Orb.Reading = () => _st == St.Banner && _orbStuck && CursorOnIsland();
        _glow.Moving = FollowAura;
        _glow.Words = _banner.Words;
        _glow.Gone = () => { if (_auraWin is { IsVisible: true } w) w.Hide(); if (!_closed) SyncShadowWindow(); };
        _banner.Face = _glow.Face;
        Svc.Orb.Changed += OnOrbMood;
    }

    void DropOrb()
    {
        Svc.Orb.Changed -= OnOrbMood;
        Svc.Orb.Taught -= OnTaught;
        _glow.Stop();
        _auraWin?.Close();
        _auraWin = null;
    }

    /// <summary>O Orb está em cena, do chamado ao fim da resposta: o balão dele fica, sem contagem.</summary>
    bool OrbOn => !RenderOnly && !_closed && IsVisible && !_asleep && Svc.Orb.Mood != OrbMood.None;

    void OnOrbMood()
    {
        if (RenderOnly || _closed) return;
        var mood = IsVisible && !_asleep ? Svc.Orb.Mood : OrbMood.None;
        // Com a página aberta a resposta já está na conversa: a luz não precisa ficar.
        if (mood == OrbMood.None && !IsVisible) _glow.Stop(); else _glow.Set(mood == OrbMood.Answering && _st == St.Expanded ? OrbMood.None : mood);
        if (mood == OrbMood.Answering && !ReferenceEquals(_cheered, Svc.Orb.Turns.LastOrDefault()) && Svc.Orb.Turns.LastOrDefault() is { } turn)
        {
            _cheered = turn;
            _glow.Reads = turn.Text.Length > 50;
            // O balão entra primeiro; depois ele reage.
            Dispatcher.InvokeAsync(() => _glow.Act(OrbActs.For(turn.Title, turn.Sent)), DispatcherPriority.Background);
        }
        // Sem resposta nova na conversa: a pergunta de quem foi chamado em dúvida, ou de quem não entendeu.
        else if (mood == OrbMood.Waiting && _asked != Svc.Orb.Reply.Title) Dispatcher.InvokeAsync(() => _glow.Act(OrbActs.For(Svc.Orb.Reply.Title, false)), DispatcherPriority.Background);
        _asked = mood == OrbMood.Waiting ? Svc.Orb.Reply.Title : "";
        if (mood != OrbMood.None && _st == St.Collapsed) { ShowOrb(); return; }     // a aura nunca fica sozinha, sem dizer o que faz
        if (!_orbStuck) return;
        if (mood != OrbMood.None) { CaptionOrb(mood); FitBanner(); return; }
        // Quem avisa do fim costuma trazer a resposta logo em seguida: só recolhe se ela não vier.
        Dispatcher.InvokeAsync(() =>
        {
            if (!_orbStuck || OrbOn) return;
            _orbStuck = false;
            if (_st == St.Banner) SetState(St.Collapsed);
        }, DispatcherPriority.Background);
    }

    string _asked = "";
    void OnTaught(bool done) => _glow.Act(done ? OrbAct.Cheer : OrbAct.Proud);

    OrbTurn? _cheered;       // a última resposta a que os olhos já reagiram

    /// <summary>O balão do Orb de volta: ele seguia trabalhando ou ouvindo depois de outro aviso, ou com a ilha recolhida.</summary>
    void ShowOrb() => ShowBanner(new InboxItem { Source = "Orb", Title = Svc.Orb.Reply.Title, Text = Svc.Orb.Reply.Text, Action = "orb" });

    void CaptionOrb(OrbMood mood)
    {
        var orb = Svc.Orb;
        var (title, text) = mood switch
        {
            OrbMood.Hearing when !orb.Teaching => ("Ouvindo…", "Com calma: só faço quando você terminar."),
            OrbMood.Thinking => (orb.Reply.Title is "Pesquisando" ? "Pesquisando…" : "Pensando…", orb.Heard.Length > 0 ? $"\"{WhatsApp.Short(orb.Heard, 110)}\"" : ""),
            OrbMood.Waiting when orb.Reply.Title is "Ouvindo" => ("Ouvindo…", orb.Reply.Text),
            _ => orb.Reply
        };
        if (_banner.Facing) { if (_banner.Caption(title, text)) _glow.Speak(); }
        // Com os olhos desligados, o aviso comum diz o mesmo.
        else _banner.Fill(new InboxItem { Source = "Orb", Title = title, Text = text, Action = "orb" });
    }

    /// <summary>O balão do Orb enquanto ele ouve ou pensa: os olhos, sem contagem para sair. Devolve false quando o aviso é comum.</summary>
    bool FillOrb(InboxItem it)
    {
        var mood = Svc.Orb.Mood;
        if (it.Action != "orb" || mood == OrbMood.None) return false;
        if (ShowTopEyes || RenderOnly) _banner.Listen(); else _banner.Fill(it);
        CaptionOrb(mood);
        return true;
    }

    // Só com o Orb em cena: segue a ilha pelos pixels do sistema, em qualquer monitor.
    void FollowAura()
    {
        if (!_glow.Lit) return;
        double w = Math.Max(1, _w.Value);
        if (RenderOnly) { _glow.Place(BodyLeft(w), _island.Margin.Top, (_layW - w) / 2); return; }
        if (!IsVisible || _hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var rc)) return;
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int wide = (int)Math.Ceiling((_layW + 2 * OrbGlow.Reach) * dpi), high = (int)Math.Ceiling((_layH + 2 * OrbGlow.Reach) * dpi);
        int left = (rc.Left + rc.Right - wide) / 2, top = rc.Top + (int)Math.Round((_island.Margin.Top - OrbGlow.Reach) * dpi);
        // A luz não vaza para o monitor de cima.
        int roof = System.Windows.Forms.Screen.FromHandle(_hwnd).Bounds.Top, cut = Math.Max(0, roof - top);
        _auraWin ??= new OrbAuraWindow(_glow.Aura);
        _auraWin.Follow(_hwnd, left, top + cut, wide, high - cut, dpi);
        _glow.Place((wide / dpi - w) / 2, OrbGlow.Reach - cut / dpi, (_layW - w) / 2);
    }

    /// <summary>A aura está na tela (harness).</summary>
    internal bool OrbShown => _st == St.Banner && _orbStuck && _banner.Facing;
    internal bool AuraShown => _auraWin is { IsVisible: true };
    internal IntPtr AuraHandle => _auraWin?.Handle ?? IntPtr.Zero;

    /// <summary>Folha de quadros: chama o Orb e anda à mão <paramref name="t"/> segundos; depois troca para <paramref name="then"/> e anda mais.</summary>
    internal void ShotOrb(OrbMood mood, double voice, string title, string text, double t, OrbMood? then = null, double more = 0, OrbAct act = OrbAct.None, double drowsy = 0, bool over = false)
    {
        if (!_root.Children.Contains(_glow.Aura)) _root.Children.Insert(0, _glow.Aura);       // na foto não há segunda janela
        if (!over) SetState(St.Collapsed, true);       // com over, por cima do que já está no balão
        _glow.Stop();
        Svc.Orb.Fixture(mood, voice, title, text);
        ShowBanner(new InboxItem { Source = "Orb", Title = title, Text = text, Action = "orb" });
        _glow.Drowsy = () => drowsy;
        Walk(mood, t);
        if (then is { } next) { Svc.Orb.Fixture(next, 0, title, text); Walk(next, more); }
        _loop.Stop();

        void Walk(OrbMood now, double seconds)
        {
            const double dt = 1 / 120d;
            _glow.Run(now, 0);
            if (act != OrbAct.None) { for (int i = 0; i < 160; i++) _glow.Step(dt); _glow.Act(act); }
            for (double at = 0; at < seconds; at += dt)
            {
                foreach (var s in new[] { _w, _h, _r, _miniO, _bannerO, _expO, _expS, _expY }) s.Step(dt);
                Frame();
                _glow.Step(dt);
            }
        }
    }
}
