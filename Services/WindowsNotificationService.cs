using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TzOrbity;

/// <summary>Um aviso do Windows. O conteúdo só é aberto quando o aviso é novo.</summary>
internal sealed record WindowsNotice(uint Id, Func<(string AppId, string App, IReadOnlyList<string> Texts)> Open, Func<byte[]?>? Logo = null);

/// <summary>O que o Windows responde sobre os avisos, separado para o runner responder no lugar dele.</summary>
internal sealed class WindowsNoticeSource
{
    public Func<CancellationToken, Task<bool>> Allow { get; init; } = async token =>
    {
        var listener = UserNotificationListener.Current;
        // Pedir de novo o que já foi dado custa uma ida ao Windows; sem pacote ele responde direto.
        return listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed
            || await listener.RequestAccessAsync().AsTask(token) == UserNotificationListenerAccessStatus.Allowed;
    };

    public Func<CancellationToken, Task<IReadOnlyList<WindowsNotice>>> Read { get; init; } = async token =>
        (await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast).AsTask(token)).Select(n => new WindowsNotice(n.Id, () =>
        {
            // Há aplicativos de que o Windows não sabe dizer o nome: o aviso vale mesmo assim.
            string id = "", name = "Windows";
            try { id = n.AppInfo?.AppUserModelId ?? ""; } catch (Exception e) { Log.Write($"Inbox: aplicativo sem id ({e.HResult:X8})"); }
            try { name = n.AppInfo?.DisplayInfo?.DisplayName is { Length: > 0 } said ? said : name; } catch (Exception e) { Log.Write($"Inbox: aplicativo sem nome ({e.HResult:X8})"); }
            var texts = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
            return (id, name, texts?.Select(t => t.Text).ToList() ?? new List<string>());
        }, () => LogoOf(n))).ToList();

    /// <summary>O logotipo do pacote. Chamado fora da interface: a espera não trava nada.</summary>
    static byte[]? LogoOf(UserNotification n)
    {
        if (n.AppInfo?.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64)) is not { } logo) return null;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var source = logo.OpenReadAsync().AsTask(stop.Token).GetAwaiter().GetResult();
        if (source.Size is 0 or > 1 << 20) return null;
        using var stream = source.AsStreamForRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>O ícone do aplicativo que avisou.</summary>
    public Func<string, Func<byte[]?>?, Task<ImageSource?>> Icon { get; init; } = AppLogo.For;

    /// <summary>A foto de quem escreveu no WhatsApp, pelo número do aviso.</summary>
    public Func<uint, Task<ImageSource?>> Photo { get; init; } = ToastPhoto.LoadAsync;

    /// <summary>Por que nenhum aplicativo consegue avisar neste Windows; vazio = os avisos estão ligados.</summary>
    public Func<string> Muted { get; init; } = () =>
    {
        try
        {
            var state = ToastNotificationManager.CreateToastNotifier("Windows.SystemToast.Explorer").Setting;
            if (state is not (NotificationSetting.DisabledForUser or NotificationSetting.DisabledByGroupPolicy)) return "";
            using var service = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WpnService");
            return service?.GetValue("Start") is 4 ? "O serviço de notificações deste Windows está desativado. Nenhum aplicativo consegue avisar."
                : "Os avisos deste Windows estão desligados. Nenhum aplicativo consegue avisar.";
        }
        catch (Exception e) { Log.Write($"avisos do Windows: estado não lido ({e.HResult:X8})"); return ""; }      // sem saber, a leitura segue
    };
}

/// <summary>
/// Lê os avisos que os outros aplicativos mandam ao Windows. Não precisa de pacote (MSIX): basta a permissão em
/// Configurações, Privacidade, Notificações. Se o Windows não deixa, ou se os avisos dele estão desligados, o estado
/// diz isso em vez de fingir que funciona.
/// </summary>
public sealed class WindowsNotificationService
{
    string _status = "Desativado";
    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            foreach (Action handler in StatusChanged?.GetInvocationList() ?? Array.Empty<Delegate>())
                try { handler(); } catch (Exception e) { Log.Write(e); }
        }
    }
    public event Action? StatusChanged;
    public bool Active { get; private set; }
    /// <summary>O Windows está com os avisos de todos os aplicativos desligados: não há o que ler.</summary>
    public bool Muted { get; private set; }
    internal WindowsNoticeSource Source { get; init; } = new();
    readonly HashSet<uint> _seen = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    /// <summary>Com os avisos do Windows desligados, só vale olhar de vez em quando se voltaram (30 s).</summary>
    const int MutedTicks = 20;
    /// <summary>Quanto um aviso espera pelo ícone do aplicativo (ms).</summary>
    const int IconWait = 300;
    bool _enabled, _retry, _initialized, _busy;
    int _generation, _ticks;
    CancellationTokenSource? _cycle;

    public WindowsNotificationService() => Health.Track("inbox", "Notificações do Windows",
        enabled: () => _enabled, broken: () => _retry, restart: StartAsync);

    public void Start()
    {
        Settings.Changed -= Configure;
        Settings.Changed += Configure;
        Configure();
    }

    void Configure()
    {
        bool enabled = Settings.Current.IsOn("inbox") && Settings.Current.ListenWindowsNotifications;
        if (enabled == _enabled) return;
        Reset();
        _enabled = enabled;
        if (enabled) _ = StartAsync();
    }

    public void Stop()
    {
        Settings.Changed -= Configure;
        Reset();
    }

    void Reset()
    {
        ++_generation;
        StopPolling();
        _enabled = _retry = _initialized = Muted = false;
        _seen.Clear();
        Status = "Desativado";
    }

    void StopPolling()
    {
        _cycle?.Cancel();
        _cycle?.Dispose();
        _cycle = null;
        _timer.Stop();
        _timer.Tick -= Tick;
        Active = _busy = false;
    }

    async Task StartAsync()
    {
        if (!_enabled) return;
        int generation = ++_generation;
        _retry = false;
        Status = "Verificando acesso";
        try
        {
            _cycle = new CancellationTokenSource();
            bool allowed = await Source.Allow(_cycle.Token).WaitAsync(Health.RestartTimeout);
            if (generation != _generation) return;
            if (!allowed)
            {
                Fail(new UnauthorizedAccessException());
                return;
            }
            await ReadAsync(generation);
            if (generation != _generation) return;
            Active = true;
            CheckMuted();
            Health.Ok("inbox");
            _timer.Tick += Tick;
            _timer.Start();
        }
        catch (Exception e) { if (generation == _generation) Fail(e); }
    }

    void CheckMuted()
    {
        string why = Source.Muted();
        Muted = why.Length > 0;
        Status = Muted ? why : "Ativo";
    }

    void Fail(Exception e)
    {
        StopPolling();
        Status = e switch
        {
            { HResult: unchecked((int)0x80073D54) } => "Este Windows só libera a leitura para aplicativos da Store.",
            UnauthorizedAccessException => "Sem permissão do Windows. Confira Privacidade > Notificações.",
            _ => "Falha ao consultar o Windows. Veja Configurações > Diagnóstico."
        };
        _retry = e is not UnauthorizedAccessException && e.HResult != unchecked((int)0x80073D54);
        if (_retry) Log.Write(e);
        Health.Fail("inbox", Status);
    }

    async void Tick(object? sender, EventArgs args) => await PollAsync();

    /// <summary>Uma olhada nos avisos: o relógio chama a cada 1,5 s.</summary>
    internal async Task PollAsync()
    {
        if (_busy || !Active) return;
        int generation = _generation;
        _busy = true;
        try
        {
            if (++_ticks % MutedTicks == 0) CheckMuted();
            if (!Muted) await ReadAsync(generation);
        }
        catch (Exception e) { if (generation == _generation) Fail(e); }
        finally { if (generation == _generation) _busy = false; }
    }

    async Task ReadAsync(int generation)
    {
        var list = await Source.Read(_cycle!.Token).WaitAsync(Health.RestartTimeout);
        if (generation != _generation) return;
        var ids = new HashSet<uint>();
        foreach (var n in list)
        {
            if (generation != _generation) return;
            try
            {
                ids.Add(n.Id);
                if (!_initialized || _seen.Contains(n.Id)) { _seen.Add(n.Id); continue; }
                var (appId, app, texts) = n.Open();
                string title = texts.Count > 0 ? texts[0] : app;
                string body = texts.Count > 1 ? string.Join(" ", texts.Skip(1)) : "";
                string reply = Settings.Current.ReplyWhatsApp ? WhatsApp.Chat(appId, title) : "";
                (title, body) = PreviewText(app, title, body, Settings.Current.NotificationPreview);
                // Marca antes da publicação: mesmo que um assinante falhe, a página já pode ter recebido o item.
                // O ícone costuma chegar em milésimos: vale esperar um instante para o balão já nascer com ele e com a cor dele.
                var icon = Source.Icon(appId, n.Logo);
                if (!icon.IsCompleted)
                {
                    await Task.WhenAny(icon, Task.Delay(IconWait, _cycle!.Token));
                    if (generation != _generation) return;
                }
                // Com o conteúdo oculto, a foto diria de quem é a mensagem.
                var photo = reply.Length > 0 && Settings.Current.NotificationPreview ? Source.Photo(n.Id) : null;
                PublishOnce(_seen, n.Id, () => Hub.Notify(app, title, body, reply: reply, photo: photo, icon: icon));
                if (generation != _generation) return;
            }
            // Marcado como visto: sem isso, o mesmo aviso falharia de novo a cada volta.
            catch (Exception e) { _seen.Add(n.Id); Log.Write($"Inbox: item inválido ({e.HResult:X8})"); }
        }
        if (generation != _generation) return;
        _seen.IntersectWith(ids);
        _initialized = true;
    }

    internal static void PublishOnce(HashSet<uint> seen, uint id, Action publish)
    {
        if (seen.Add(id)) publish();
    }

    internal static (string title, string body) PreviewText(string app, string title, string body, bool show) =>
        show ? (title, body) : (app, "Nova notificação");
}
