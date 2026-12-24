using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Novidades: a versão atual em destaque, com cartões que levam ao que é novo; as antigas ficam fechadas.</summary>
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

        var older = Section("Outras versões");
        foreach (var release in Changelog.All.Where(r => r != now)) Folded(older, release);
        Row(older, "Histórico completo", "Todas as versões publicadas, na página do projeto.",
            SettingsUi.MakeButton("Abrir página", () => OpenShell(UpdateService.RepoUrl + "/releases")), "changelog novidades correções o que mudou versão notas lançamento");
    }

    /// <summary>Uma versão numa linha; abre ao clicar. Só então a lista é montada.</summary>
    void Folded(SettingsSection section, Release release)
    {
        string name = release.Date == null ? release.Version : "Versão " + release.Version;
        SettingsRow row = null!;
        Button open = null!;
        StackPanel? list = null;
        open = SettingsUi.MakeButton("Ver", Toggle);
        AutomationProperties.SetName(open, "Ver " + name);
        // Fora da busca: procurar "brilho" deve achar o ajuste, não uma nota antiga.
        row = Row(section, name, release.Date is { } date ? $"{release.Title}  ·  {Day(date)}" : release.Title, open, index: false);
        row.Activate = Toggle;
        void Toggle()
        {
            if (list == null)
            {
                list = SettingsCards.Lines("plus", K.Accent, release.News);
                if (release.Fixes.Length > 0) list.Children.Add(SettingsCards.Lines("check", K.Sky, release.Fixes));
                list.Visibility = Visibility.Collapsed;
                row.Below(list);
            }
            bool show = list.Visibility != Visibility.Visible;
            list.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            SettingsUi.SetLabel(open, show ? "Fechar" : "Ver");
            AutomationProperties.SetName(open, (show ? "Fechar " : "Ver ") + name);
        }
    }

    /// <summary>Leva a uma novidade: uma página daqui, ou um lugar da ilha.</summary>
    void Follow(string go)
    {
        if (go == "ilha:inicio") IslandWindow.Instance?.EditHome();
        else if (go == "ilha:orb") TryOrb();
        else _win.OpenPage(go.Split('/')[0], go.Contains('/') ? go.Split('/')[1] : "");
    }
}
