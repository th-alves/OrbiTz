using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TzOrbity;

/// <summary>
/// Lê as notificações do Windows via UserNotificationListener. Esta API exige "identidade de pacote" (MSIX)
/// e a permissão do usuário em Configurações > Privacidade > Notificações. Sem isso, o Windows nega o acesso
/// e o app mostra o motivo em vez de fingir que funciona.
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
    readonly HashSet<uint> _seen = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    bool _enabled, _retry, _initialized, _busy;
    int _generation;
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
        _enabled = _retry = _initialized = false;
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
            // Sem identidade de pacote, repetir a solicitação não resolve.
            _ = Windows.ApplicationModel.Package.Current.Id;
            var listener = UserNotificationListener.Current;
            _cycle = new CancellationTokenSource();
            var access = await listener.RequestAccessAsync().AsTask(_cycle.Token).WaitAsync(Health.RestartTimeout);
            if (generation != _generation) return;
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                Fail(new UnauthorizedAccessException());
                return;
            }
            await ReadAsync(listener, generation);
            if (generation != _generation) return;
            Active = true;
            Status = "Ativo";
            Health.Ok("inbox");
            _timer.Tick += Tick;
            _timer.Start();
        }
        catch (Exception e) { if (generation == _generation) Fail(e); }
    }

    void Fail(Exception e)
    {
        StopPolling();
        Status = e switch
        {
            { HResult: unchecked((int)0x80073D54) } => "Indisponível sem identidade de pacote (MSIX).",
            UnauthorizedAccessException => "Sem permissão do Windows. Confira Privacidade > Notificações.",
            _ => "Falha ao consultar o Windows. Veja Configurações > Diagnóstico."
        };
        _retry = e is not UnauthorizedAccessException && e.HResult != unchecked((int)0x80073D54);
        if (_retry) Log.Write(e);
        Health.Fail("inbox", Status);
    }

    async void Tick(object? sender, EventArgs args)
    {
        if (_busy || !Active) return;
        int generation = _generation;
        _busy = true;
        try { await ReadAsync(UserNotificationListener.Current, generation); }
        catch (Exception e) { if (generation == _generation) Fail(e); }
        finally { if (generation == _generation) _busy = false; }
    }

    async Task ReadAsync(UserNotificationListener listener, int generation)
    {
        var list = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(_cycle!.Token).WaitAsync(Health.RestartTimeout);
        if (generation != _generation) return;
        var ids = new HashSet<uint>();
        foreach (var n in list)
        {
            if (generation != _generation) return;
            try
            {
                uint id = n.Id;
                ids.Add(id);
                if (!_initialized || _seen.Contains(id)) { _seen.Add(id); continue; }
                string app = n.AppInfo?.DisplayInfo?.DisplayName ?? "Windows";
                var texts = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
                string title = texts != null && texts.Count > 0 ? texts[0].Text : app;
                string body = texts != null && texts.Count > 1 ? string.Join(" ", texts.Skip(1).Select(x => x.Text)) : "";
                (title, body) = PreviewText(app, title, body, Settings.Current.NotificationPreview);
                // Marca antes da publicação: mesmo que um assinante falhe, a Inbox já pode ter recebido o item.
                PublishOnce(_seen, id, () => Hub.Notify(app, title, body));
                if (generation != _generation) return;
            }
            catch (Exception e) { Log.Write($"Inbox: item inválido ({e.HResult:X8})"); }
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
