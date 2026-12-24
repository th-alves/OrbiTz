using System.Windows.Automation;
namespace TzOrbity;

/// <summary>
/// "Há novidades": fica aceso depois de uma atualização até a pessoa abrir Configurações → Novidades. Quem instala agora já
/// começa em dia, e voltar para uma versão antiga não acende nada.
/// </summary>
public static class News
{
    public static event Action? Changed;

    public static bool Unread => IsUnread(Settings.Current.NewsSeen, UpdateService.CurrentText);
    internal static bool IsUnread(string seen, string now)
        => Version.TryParse(seen, out var old) && Version.TryParse(now, out var current) && current > old
            && Changelog.All.Any(r => r.Version == now && r.Date != null);

    /// <summary>A última versão cujas novidades a pessoa já tinha: a que abriu antes desta ou, na primeira vez, a própria.</summary>
    internal static string Baseline(string seen, string lastRun, string now) => seen.Length > 0 ? seen : lastRun.Length > 0 ? lastRun : now;

    /// <summary>A versão que abriu foi anotada (<see cref="UpdateService"/>), logo depois do primeiro quadro da ilha.</summary>
    internal static void Start(string lastRun, string now)
    {
        Settings.Current.NewsSeen = Baseline(Settings.Current.NewsSeen, lastRun, now);
        Changed?.Invoke();
    }

    /// <summary>A página foi aberta: apaga as bolinhas e o aviso não sai mais.</summary>
    public static void Read()
    {
        if (!Unread) return;
        Settings.Current.NewsSeen = UpdateService.CurrentText;
        Settings.Save();
        Changed?.Invoke();
    }

    /// <summary>O aviso na ilha sai uma vez por versão; quem não clicar ainda tem a bolinha.</summary>
    public static bool ToTell => Unread && Settings.Current.BannerEnabled && Settings.Current.NewsTold != UpdateService.CurrentText;
    public static void Told()
    {
        Settings.Current.NewsTold = UpdateService.CurrentText;
        Settings.Save();
    }

    public static InboxItem Notice(string version)
        => new() { Source = "Novidades", Title = $"TzOrbity {version}", Text = Changelog.All.FirstOrDefault(r => r.Version == version)?.Title ?? "Veja o que mudou.", Action = "news" };
}

/// <summary>A bolinha de novidade. Só escuta enquanto está na tela, então pode ir em páginas que são refeitas.</summary>
public sealed class NewsDot : Border
{
    readonly FrameworkElement? _host;

    /// <param name="host">O botão que leva a bolinha: quem usa leitor de tela ouve o aviso nele.</param>
    public NewsDot(FrameworkElement? host = null)
    {
        _host = host;
        Width = Height = 8;
        CornerRadius = new CornerRadius(4);
        Background = K.Accent;
        IsHitTestVisible = false;
        Sync();
        Loaded += (_, _) => { News.Changed -= Sync; News.Changed += Sync; Sync(); };
        Unloaded += (_, _) => News.Changed -= Sync;
    }

    void Sync()
    {
        bool on = News.Unread;
        Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (_host != null) AutomationProperties.SetHelpText(_host, on ? "Há novidades que você ainda não viu" : "");
    }

    /// <summary>O desenho de um botão com a bolinha no canto de cima, à direita.</summary>
    public static Grid On(FrameworkElement icon, FrameworkElement host)
    {
        var both = new Grid();
        both.Children.Add(icon);
        both.Children.Add(new NewsDot(host) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -2, -3, 0) });
        return both;
    }
}
