using System.Windows.Automation;

namespace OrbiTz;

/// <summary>"E aí, Orb": o que é, como chamar, o que pedir e, embaixo, os ajustes dele.</summary>
sealed partial class SettingsPage
{
    static void TryOrb(string start = "") => IslandWindow.Instance?.OpenOrb(start);

    public void Orb()
    {
        var write = SettingsUi.MakeButton("Escrever para o Orb", () => TryOrb());
        var talk = SettingsUi.MakeButton("Falar agora", () => Svc.Orb.Talk());
        write.ToolTip = "Abre o Orb na ilha";
        talk.ToolTip = "Liga o microfone para um pedido";
        _syncs.Add(() => write.IsEnabled = talk.IsEnabled = S.IsOn("orb"));
        Block("", SettingsCards.Hero("O assistente da sua ilha", "É só pedir", "Em voz alta ou escrevendo: brilho, música, timers, programas e mensagens.", write, talk));

        var ways = new TilePanel();
        ways.Children.Add(SettingsCards.Tile("mic", K.Accent, "Diga “E aí, Orb”", "Com “Escutar sempre” ligado, chame quando quiser.", S.OrbAlways ? "Ajustar a escuta" : "Ligar a escuta", () => _win.OpenPage("orb", "Escutar sempre")));
        ways.Children.Add(SettingsCards.Tile("keyboard", K.Sky, S.OrbHotkey.Length > 0 ? "Aperte " + S.OrbHotkey : "Use um atalho",
            "E fale direto, sem chamar pelo nome.", "Mudar atalho", () => _win.OpenPage("atalhos")));
        ways.Children.Add(SettingsCards.Tile("chat", K.Violet, "Ou escreva", "Na ilha, sem usar o microfone.", "Abrir a conversa", () => TryOrb()));
        Block("Três jeitos de chamar", ways);

        string[] inks = { "violet", "pink", "orange", "blue", "sky", "accent", "orange" };
        var ideas = new TilePanel { MaxColumns = 4 };
        for (int i = 0; i < OrbPage.Ideas.Length; i++)
        {
            var (icon, title, lines) = OrbPage.Ideas[i];
            var said = lines.Where(l => l.Said.Length > 0).Select(l => l.Said).ToArray();
            string first = said[0].EndsWith('…') ? said[0][..^1] + " " : said[0];
            // Programas: a frase sozinha não diz nada; o exemplo, sim.
            if (icon == "zap") said = new[] { "abrir a calculadora", "rotina trabalho" };
            bool ai = icon == "bulb";
            ideas.Children.Add(SettingsCards.Tile(icon, SettingsCards.Ink(inks[i % inks.Length]), title, "", ai ? "Escolher a IA" : "Experimentar",
                ai ? () => _win.OpenPage("orb", "IA do Orb") : () => TryOrb(first), said.Take(3).ToArray()));
        }
        Block("O que dá para pedir", ideas);

        OrbSettings();
    }
}
