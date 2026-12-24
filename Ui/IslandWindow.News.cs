namespace TzOrbity;

/// <summary>O aviso de novidades: depois de uma atualização, assim que a ilha estiver livre.</summary>
public partial class IslandWindow
{
    readonly DispatcherTimer _newsT = new() { Interval = TimeSpan.FromSeconds(6) };

    /// <param name="harness">O modo de teste, em que os ajustes são uma cópia e nada seria avisado.</param>
    internal void WatchNews(bool harness = false)
    {
        if (RenderOnly || Settings.Ephemeral && !harness) return;
        _newsT.Tick += (_, _) => TellNews();
        _newsT.Start();
    }

    // Espera a vez: ilha aberta, escondida, em silêncio ou com o Orb em cena.
    void TellNews()
    {
        if (Settings.Current.NewsSeen.Length == 0) return;       // a versão que abriu ainda não foi anotada
        if (!News.ToTell) { _newsT.Stop(); return; }
        if (_st != St.Collapsed || Visibility != Visibility.Visible || Hub.HoldActive || Svc.Orb.Awake || Svc.Orb.Teaching) return;
        var notice = News.Notice(UpdateService.CurrentText);
        ShowBanner(notice);
        if (_st != St.Banner || !ReferenceEquals(_bannerItem, notice)) return;
        _newsT.Stop();
        News.Told();
    }

    void OpenNews()
    {
        SetState(St.Collapsed);
        OpenSettings("novidades");
    }
}
