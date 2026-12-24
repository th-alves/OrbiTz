namespace TzOrbity;

/// <summary>
/// Primeira abertura: pergunta se a ilha pode buscar clima, letras e capas de vídeo, dizendo o que vai e para quem.
/// Nada é enviado antes da resposta (<see cref="AppSettings.OnlineAsked"/>).
/// </summary>
public sealed class OnlineAsk : Grid
{
    internal Button Allow { get; }
    internal Button Deny { get; }

    public OnlineAsk()
    {
        Margin = new Thickness(8, 4, 8, 4);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = K.GL("*") });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(K.T("A ilha pode buscar isto na internet?", 15, K.Fg, true));

        var what = new Grid { VerticalAlignment = VerticalAlignment.Center };
        void Item(int col, string icon, Brush ink, string title, string text)
        {
            what.ColumnDefinitions.Add(new ColumnDefinition { Width = K.GL("*") });
            var g = K.Cols("auto", "*");
            g.Margin = new Thickness(col == 0 ? 0 : 10, 0, 0, 0);
            var badge = AyaKit.Badge(icon, ink, 30, 15);
            badge.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(badge);
            var words = new StackPanel { Margin = new Thickness(9, 0, 0, 0) };
            words.Children.Add(K.T(title, 12.5, K.Fg, true));
            var help = K.T(text, 11, K.Dim);
            help.TextWrapping = TextWrapping.Wrap;
            help.TextTrimming = TextTrimming.None;
            words.Children.Add(help.M(0, 2, 0, 0));
            g.Children.Add(words.At(col: 1));
            what.Children.Add(g.At(col: col));
        }
        Item(0, "partly", K.Sky, "Clima", "O Open-Meteo recebe a cidade escolhida, não a sua localização.");
        Item(1, "lyrics", K.Green, "Letras", "O LRCLIB recebe título, artista, álbum e duração da música.");
        Item(2, "video", K.Red, "Capas de vídeo", "O YouTube recebe o título. Outros sites, o endereço do vídeo.");
        Children.Add(what.At(row: 1));

        var foot = K.Cols("*", "auto", "auto");
        var later = K.T("Dá para mudar cada um em Configurações, Privacidade e dados.", 11, K.Dim);
        later.TextWrapping = TextWrapping.Wrap;
        later.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(later);
        Deny = AyaKit.Pill("Não permitir", () => Answer(false), K.Fg, K.CardStrong, 32, 12, 16);
        Allow = AyaKit.Pill("Permitir", () => Answer(true), K.Accent, null, 32, 12, 16);
        foot.Children.Add(Deny.M(12, 0, 0, 0).At(col: 1));
        foot.Children.Add(Allow.M(8, 0, 0, 0).At(col: 2));
        Children.Add(foot.At(row: 2));
    }

    static void Answer(bool allow)
    {
        Settings.Current.AnswerOnline(allow);
        Settings.Apply(SettingsChange.Service);
    }
}
