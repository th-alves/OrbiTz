namespace TzOrbity;

/// <summary>
/// Responder a uma mensagem do WhatsApp sem sair do que se está fazendo: o balão pergunta, "Sim" abre o campo e o teclado
/// vem para a ilha; ao enviar, ou desistir, ele volta para quem o tinha. O desenho é do <see cref="ChatCard"/>.
/// </summary>
public sealed partial class IslandWindow
{
    /// <summary>Quanto o balão espera (s): a pergunta sem resposta, o campo abandonado com texto e vazio, e o "Enviada".</summary>
    internal const double AskSeconds = 10, DraftSeconds = 30, EmptySeconds = 4, DoneSeconds = 2.2;

    /// <summary>O que ficou escrito para cada pessoa sem ser enviado. Só na memória.</summary>
    readonly Dictionary<string, string> _drafts = new();
    bool _replyPinned;          // respondendo a partir da ilha fixada aberta: ela volta depois

    internal ChatCard Chat => _banner.Chat;
    /// <summary>Uma resposta em andamento: outro aviso não toma o lugar dela.</summary>
    internal bool Replying => _st == St.Banner && _bannerItem is { Reply.Length: > 0 } && Chat.Stage is not (ReplyStage.Ask or ReplyStage.Sent);
    bool ReplyBusy => Replying && (Chat.Stage == ReplyStage.Sending || Chat.Box.IsKeyboardFocusWithin);

    void WatchReply()
    {
        Chat.Yes += () => StartReply(LiveBanner);
        Chat.No += CloseBanner;
        Chat.Submit += () => _ = SendReply(null);
        Chat.Picked += name => _ = SendReply(name);
        Chat.OpenApp += () => { WhatsApp.Show(); CloseBanner(); };
        Chat.Box.GotKeyboardFocus += (_, _) => { if (Replying) StayForReply(); };
        _banner.Resized += FitBanner;
    }

    /// <summary>Outra mensagem da mesma pessoa entra no cartão; o resto fica só em Notificações. O Orb foi chamado agora: ele passa.</summary>
    bool KeepReply(InboxItem it)
    {
        if (!Replying || it.Action == "orb") return false;
        if (it.Reply == _bannerItem!.Reply && it.Sample == _bannerItem.Sample) _banner.Say(it);
        return true;
    }

    void StayForReply()
    {
        _bannerT.Stop();
        _bannerHeld = false;
        _bannerHoldUntil = _bannerEnd = DateTime.MinValue;       // quem fecha agora é a pessoa, não o mouse
        if (LiveBanner) _banner.Hold();
    }

    void LeaveIn(double seconds)
    {
        _bannerT.Stop();
        _bannerT.Interval = TimeSpan.FromSeconds(seconds);
        _bannerT.Start();
        if (LiveBanner) _banner.Countdown(seconds);
    }

    /// <summary>Responder a um aviso guardado, pela página Notificações.</summary>
    internal void Answer(InboxItem it)
    {
        if (_closed || it.Reply.Length == 0) return;
        bool pinned = _st == St.Expanded && S.PinIsland;
        _collapseT.Stop();
        _bannerItem = it;
        _orbStuck = false;
        _banner.Fill(it);
        SetState(St.Banner);
        _replyPinned = pinned;
        _banner.Settle();
        StartReply(false);
    }

    void StartReply(bool live)
    {
        if (_st != St.Banner || _bannerItem is not { Reply.Length: > 0 } it) return;
        Chat.Box.Tag = "Mensagem para " + it.Reply;
        System.Windows.Automation.AutomationProperties.SetName(Chat.Box, "Mensagem para " + it.Reply);
        Chat.Box.Text = _drafts.GetValueOrDefault(it.Reply, "");
        Chat.Box.CaretIndex = Chat.Box.Text.Length;
        Chat.Show(ReplyStage.Write, "", live);
        StayForReply();
        if (RenderOnly) return;
        BorrowKeyboard();
        Chat.Box.Focus();
        Keyboard.Focus(Chat.Box);
    }

    /// <summary>O teclado foi para outro programa: o campo espera um pouco e sai; o texto fica guardado.</summary>
    void ReplyAway()
    {
        if (!Replying || Chat.Stage != ReplyStage.Write) return;
        LeaveIn(Chat.HasText ? DraftSeconds : EmptySeconds);
    }

    async Task SendReply(string? exact)
    {
        if (_bannerItem is not { Reply.Length: > 0 } it || !Chat.HasText || Chat.Stage == ReplyStage.Sending) return;
        string said = Chat.Box.Text.Trim();
        _drafts[it.Reply] = said;
        Chat.Show(ReplyStage.Sending, "", LiveBanner);
        StayForReply();
        // O WhatsApp precisa abrir a tela dele: o teclado já volta agora para quem o tinha.
        DropTextFocus(null);
        ReturnFocus();
        WhatsAppFound found;
        string title, text;
        try
        {
            if (it.Sample)
            {
                await Task.Delay(LiveBanner ? 1500 : 1);
                (found, title, text) = (new(WhatsAppPick.Sent, new[] { it.Reply }, it.Reply), "", "");
            }
            else (found, title, text) = await WhatsApp.SendAsync(it.Reply, said, exact, CancellationToken.None, known: true);
        }
        catch (Exception e) { Log.Write(e); (found, title, text) = (new(WhatsAppPick.Unseen, Array.Empty<string>()), "Não consegui enviar", "Nada foi enviado."); }
        if (_closed) return;
        if (found.Pick is WhatsAppPick.Sent or WhatsAppPick.Opened) _drafts.Remove(it.Reply);
        if (!Replying || !ReferenceEquals(_bannerItem, it))
        {
            // O cartão já saiu de cena: só o que deu errado precisa ser contado.
            if (found.Pick is not (WhatsAppPick.Sent or WhatsAppPick.Opened))
                Hub.Notify("WhatsApp", found.Pick == WhatsAppPick.Several ? $"Há mais de um contato {it.Reply}" : title, "Sua resposta está guardada. Abra o aviso para tentar de novo.", reply: it.Reply, icon: AppLogo.For(WhatsApp.AppId));
            return;
        }
        ShowOutcome(found, title, text, it);
    }

    void ShowOutcome(WhatsAppFound found, string title, string text, InboxItem it)
    {
        bool live = LiveBanner;
        switch (found.Pick)
        {
            case WhatsAppPick.Sent:
                Chat.Show(ReplyStage.Sent, it.Sample ? "Exemplo: nada foi enviado" : "Enviada para " + WhatsApp.Short(found.Name.Length > 0 ? found.Name : it.Reply, 28), live);
                LeaveIn(DoneSeconds);
                return;
            case WhatsAppPick.Opened:
                CloseBanner();
                return;
            case WhatsAppPick.Several:
                Chat.Show(ReplyStage.Choose, $"Qual {WhatsApp.Short(it.Reply, 24)}?", live, found.Rows.Distinct().Take(3).ToList());
                break;
            case WhatsAppPick.None:
                Chat.Show(ReplyStage.Failed, $"Não achei {WhatsApp.Short(it.Reply, 30)} na busca do WhatsApp. Nada foi enviado.", live, app: true);
                break;
            case WhatsAppPick.Unsure:
                // Tentar de novo aqui poderia mandar a mesma mensagem duas vezes.
                Chat.Show(ReplyStage.Failed, title + ". Confira a conversa antes de reenviar.", live, app: true);
                break;
            default:
                Chat.Show(ReplyStage.Failed, title + ". " + text, live);
                break;
        }
        LeaveIn(DraftSeconds);
    }

    /// <summary>Recolhe o balão; se a resposta começou com a ilha fixada aberta, ela volta.</summary>
    internal void CloseBanner()
    {
        bool back = _replyPinned && S.PinIsland;
        _replyPinned = false;
        if (back) Expand(); else SetState(St.Collapsed);
    }

    /// <summary>O balão saiu de cena, por qualquer motivo: guarda o rascunho e devolve o teclado.</summary>
    void LeaveReply(St to)
    {
        if (_bannerItem is not { Reply.Length: > 0 } it) return;
        if (Chat.Stage is ReplyStage.Write or ReplyStage.Failed or ReplyStage.Choose)
        {
            if (Chat.HasText) _drafts[it.Reply] = Chat.Box.Text.Trim(); else _drafts.Remove(it.Reply);
        }
        Chat.Spy.Rest();
        DropTextFocus(null);
        if (to == St.Collapsed) ReturnFocus();
    }

    /// <summary>Harness: o cartão da conversa num ponto, ou <paramref name="t"/> segundos depois de sair de <paramref name="from"/>.</summary>
    internal void ShotReply(ReplyStage stage, string typed, string note = "", IReadOnlyList<string>? options = null, bool app = false, double t = -1, ReplyStage from = ReplyStage.Ask)
    {
        ShotBanner(Demo.Message, 9);
        Chat.Box.Tag = "Mensagem para " + Demo.Message.Reply;
        Chat.Box.Text = typed;
        Chat.Show(stage, note, false, options, app);
        UpdateLayout();
        Dispatcher.Invoke(() => { }, DispatcherPriority.Background);       // a altura nova chega depois da medida
        SetState(St.Banner, true);
        if (t >= 0) Chat.Seek(t, from);
        _loop.Stop();
    }
}
