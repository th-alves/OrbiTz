namespace TzOrbity;

/// <summary>O que a ilha tem a dizer por conta própria: as boas-vindas na primeira abertura e as novidades depois de uma atualização.</summary>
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

    readonly DispatcherTimer _helloT = new() { Interval = TimeSpan.FromSeconds(2) };

    /// <summary>
    /// Quem acabou de instalar vê só uma pílula com a hora. Um convite por abertura, enquanto a apresentação não terminar;
    /// quem abrir a ilha antes já a encontra lá.
    /// </summary>
    internal void WatchWelcome(bool harness = false)
    {
        if (!Settings.OnlinePending || RenderOnly || Settings.Ephemeral && !harness) return;
        _helloT.Tick += (_, _) =>
        {
            if (!Settings.OnlinePending || _st == St.Expanded || _closed) { _helloT.Stop(); return; }
            if (_st != St.Collapsed || _introOn || _cometIntro != null || Visibility != Visibility.Visible || Hub.HoldActive || !S.IsOn("home")) return;
            _helloT.Stop();
            ShowBanner(new InboxItem { Source = "Boas-vindas", Title = "Sua ilha está pronta", Text = "Clique aqui para conhecer.", Action = "welcome" });
        };
        _helloT.Start();
    }

    internal bool IsBanner => _st == St.Banner;
    /// <summary>O Início à vista, para a conferência ao vivo.</summary>
    internal HomePage? HomeShown => CurrentPage() as HomePage;

    /// <summary>Configurações, Geral: rever a apresentação.</summary>
    internal void ShowTour()
    {
        if (_closed || _noExpand || !S.IsOn("home")) return;
        OpenPage("home");
        if (CurrentPage() is HomePage home) home.ShowTour();
    }

    void OpenNews()
    {
        SetState(St.Collapsed);
        OpenSettings("novidades");
    }
}
