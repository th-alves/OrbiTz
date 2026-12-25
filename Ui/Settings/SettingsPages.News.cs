using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Novidades: a versão atual em destaque, com cartões que levam ao que é novo; as outras ficam num seletor.</summary>
sealed partial class SettingsPage
{
    /// <summary>Um bloco sem o cartão das linhas de ajuste.</summary>
    void Block(string title, FrameworkElement content)
    {
        var view = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        if (title.Length > 0)
        {
            var head = K.T(title, K.TitleSize, K.Fg, true);
            AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
            view.Children.Add(head.M(4, 0, 0, 10));
        }
        view.Children.Add(content);
        Root.Children.Add(view);
    }

    static string Day(DateOnly date) => date.ToString(date.Year == DateTime.Today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", SettingsUi.Br);

    public void News()
    {
        var now = Changelog.Latest;
        var first = now.Highlights.FirstOrDefault(h => h.Go.Length > 0);
        Block("", SettingsCards.Hero($"Versão {now.Version}  ·  {Day(now.Date!.Value)}", now.Title, now.Lead,
            first == null ? Array.Empty<Button>() : new[] { SettingsUi.MakeButton(first.Act, () => Follow(first.Go)) }));

        if (now.Highlights.Length > 0)
        {
            var tiles = new TilePanel();
            foreach (var h in now.Highlights)
                tiles.Children.Add(SettingsCards.Tile(h.Icon, SettingsCards.Ink(h.Ink), h.Title, h.Text, h.Act, h.Go.Length > 0 ? () => Follow(h.Go) : null));
            Block("Destaques", tiles);
        }

        var lists = new TilePanel { MinTile = 280, MaxColumns = 2 };
        if (now.News.Length > 0) lists.Children.Add(SettingsCards.Checklist("Também mudou", "plus", K.Accent, now.News));
        if (now.Fixes.Length > 0) lists.Children.Add(SettingsCards.Checklist("Corrigido", "check", K.Sky, now.Fixes));
        if (lists.Children.Count > 0) Block("", lists);

        var versions = Section("Versões");
        Versions(versions);
        Row(versions, "Histórico completo", "Todas as versões publicadas, na página do projeto.",
            SettingsUi.MakeButton("Abrir página", () => OpenShell(UpdateService.RepoUrl + "/releases")), "changelog novidades correções o que mudou versão notas lançamento");
    }

    internal static string? ShotVersion;   // harness (--pick-version)

    /// <summary>Todas as versões num seletor. Escolher uma mostra o Ver; ele abre embaixo o que mudou nela.</summary>
    void Versions(SettingsSection section)
    {
        var all = Changelog.All;
        var pick = new Dropdown("Versão para ver") { Width = 200, VerticalAlignment = VerticalAlignment.Center, Hint = "Escolha uma versão" };
        pick.SetItems(all.Select(r => r.Version + (r == Changelog.Latest ? " (atual)" : "")).ToArray(), -1, true);
        var details = new StackPanel { Visibility = Visibility.Collapsed };
        Button open = null!;
        open = SettingsUi.MakeButton("Ver", () => Show(details.Visibility != Visibility.Visible));
        open.Margin = new Thickness(8, 0, 0, 0);
        open.Visibility = Visibility.Collapsed;
        var choice = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        choice.Children.Add(pick);
        choice.Children.Add(open);
        var row = Row(section, "O que mudou em uma versão", "Escolha uma versão e toque em Ver.", choice, "changelog novidades correções versão antiga anterior");
        row.Below(details);

        pick.Picked += i =>
        {
            var release = all[i];
            row.SetHelp(release.Date is { } date ? $"{release.Title}  ·  {Day(date)}" : release.Title);
            details.Children.Clear();
            details.Children.Add(SettingsCards.Lines("plus", K.Accent, release.News));
            if (release.Fixes.Length > 0) details.Children.Add(SettingsCards.Lines("check", K.Sky, release.Fixes));
            open.Visibility = Visibility.Visible;
            Show(details.Visibility == Visibility.Visible);   // aberta, já troca para a versão escolhida
        };
        void Show(bool on)
        {
            details.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            SettingsUi.SetLabel(open, on ? "Fechar" : "Ver");
            AutomationProperties.SetName(open, (on ? "Fechar versão " : "Ver versão ") + all[pick.Selected].Version);
        }
        if (Array.FindIndex(all, r => r.Version == ShotVersion) is >= 0 and var shot) { pick.Choose(shot); Show(true); }
    }

    /// <summary>Leva a uma novidade: uma página daqui, ou um lugar da ilha.</summary>
    void Follow(string go)
    {
        if (go == "ilha:inicio") IslandWindow.Instance?.EditHome();
        else if (go == "ilha:orb") TryOrb();
        else _win.OpenPage(go.Split('/')[0], go.Contains('/') ? go.Split('/')[1] : "");
    }
}
