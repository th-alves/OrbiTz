using System.Text;

namespace TzOrbity;

/// <summary>Uma linha dos Ajustes no índice da busca.</summary>
public sealed record SettingEntry(string Page, string PageTitle, string Section, string Title, string Help = "", string Keywords = "");

/// <summary>
/// Busca dos Ajustes: sem acento e sem maiúsculas, todas as palavras precisam casar. O campo pesa mais que a
/// posição (título &gt; palavras-chave &gt; seção/página &gt; ajuda) e, no mesmo campo, palavra inteira vale mais que começo,
/// que vale mais que meio. Palavra inteira nas palavras-chave passa começo no título: "som" acha Volume antes de Sombra.
/// </summary>
public static class SettingsSearch
{
    public static IReadOnlyList<SettingEntry> Find(string query, IEnumerable<SettingEntry> all, int max = 12)
    {
        var words = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || max <= 0) return Array.Empty<SettingEntry>();
        // OrderByDescending é estável: empate fica na ordem original.
        return all.Select(e => (Entry: e, Score: Score(e, words))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Take(max).Select(x => x.Entry).ToArray();
    }

    static int Score(SettingEntry e, string[] words)
    {
        string title = Fold(e.Title), keys = Fold(e.Keywords), place = Fold(e.Section + " " + e.PageTitle), help = Fold(e.Help);
        int total = 0;
        foreach (var w in words)
        {
            int best = Math.Max(Math.Max(Match(title, w, 100, 45, 25), Match(keys, w, 50, 24, 14)),
                                Math.Max(Match(place, w, 23, 13, 8), Match(help, w, 12, 7, 4)));
            if (best == 0) return 0;
            total += best;
        }
        return total;
    }

    static int Match(string text, string word, int whole, int atStart, int inside)
    {
        int found = 0;
        for (int i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            int end = i + word.Length;
            bool start = i == 0 || text[i - 1] == ' ';
            if (start && (end == text.Length || text[end] == ' ')) return whole;
            found = Math.Max(found, start ? atStart : inside);
        }
        return found;
    }

    /// <summary>Minúsculas, sem acento; tudo que não é letra ou número vira espaço.</summary>
    static string Fold(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return sb.ToString();
    }
}
