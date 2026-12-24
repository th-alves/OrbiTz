using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>O texto que passa pelo Orb: o próprio nome bem escrito e as mensagens do jeito que o usuário escreve. Pura.</summary>
public static class OrbText
{
    static readonly Regex Name = new(@"(?<![\p{L}\p{N}])h?[oó]rb[eiy]?(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Quem transcreve ouve "Orbe", "Órbi" ou "Orby": em português, a palavra "orb" ganha uma vogal no fim.</summary>
    public static string Own(string text) => Name.Replace(text, "Orb");

    /// <summary>A dica de grafia para quem transcreve. Com silêncio na gravação ela pode voltar como se fosse a fala.</summary>
    internal const string Hint = "Orb, TzOrbity, WhatsApp.";
    internal static bool Echo(string text) => OrbGrammar.Plain(text) == OrbGrammar.Plain(Hint);

    // ---------------- Listas e tom ----------------

    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly Regex Listy = new(@"\b(?:listas?|itens|t[óo]picos|passo a passo|em ordem|numerad[oa]s?|enumerad[oa]s?|ingredientes)\b", Loose);
    static readonly Regex Polite = new(@"\b(?:(?:mensagem|texto|recado|tom|convite|pedido|aviso)\s+(?:(?:bem|mais|muito)\s+)?(?:formal|profissional|educad[oa]|s[ée]ri[oa])|formalmente|profissionalmente|(?:de(?:\s+uma?)?|numa?|em\s+uma?)\s+(?:jeito|modo|forma|maneira|tom)\s+(?:(?:bem|mais|muito)\s+)?(?:formal|profissional|educad[oa]|s[ée]ri[oa]))\b", Loose);
    /// <summary>A pessoa falou em lista, itens, tópicos ou ordem.</summary>
    public static bool WantsList(string said) => Listy.IsMatch(said);
    /// <summary>A pessoa pediu um texto formal: o jeito informal das Configurações não vale nele.</summary>
    public static bool WantsFormal(string said) => Polite.IsMatch(said);
    /// <summary>Pede mais do que repetir as palavras ditas: com uma IA ligada, é ela quem escreve.</summary>
    public static bool Shaped(string said) => WantsList(said) || WantsFormal(said) || Ordered(said) != null;

    static readonly string[] Ordinals = { "primeiro", "segundo", "terceiro", "quarto", "quinto", "sexto", "sétimo", "oitavo", "nono", "décimo" };
    static readonly Regex Step = new(@"(?:^|(?<=[\s,.;:]))(?:(?:em\s+|o\s+)?(?<word>" + string.Join("|", Ordinals) + @")(?:\s+lugar)?\s*[,:]?|(?<digit>\d{1,2})[.)])\s+", Loose);

    /// <summary>"Primeiro X, segundo Y" ou "1. X 2. Y" em linhas numeradas; null = não está em ordem.</summary>
    static string? Ordered(string text)
    {
        var steps = new List<Match>();
        foreach (Match m in Step.Matches(text))
        {
            int n = m.Groups["digit"].Success ? int.Parse(m.Groups["digit"].Value) : Array.IndexOf(Ordinals, m.Groups["word"].Value.ToLowerInvariant()) + 1;
            if (n == steps.Count + 1) steps.Add(m);
        }
        if (steps.Count < 2) return null;
        var lines = new List<string>();
        if (Intro(text[..steps[0].Index]) is { Length: > 0 } intro) lines.Add(intro + ":");
        for (int i = 0; i < steps.Count; i++)
        {
            int from = steps[i].Index + steps[i].Length, to = i + 1 < steps.Count ? steps[i + 1].Index : text.Length;
            string item = Bare(text[from..to]);
            if (item.Length == 0) return null;
            lines.Add($"{i + 1}. {item}");
        }
        return string.Join("\n", lines);
    }

    static string Intro(string text) => text.Trim(' ', ',', '.', ';', ':', '-', '–');
    static string Bare(string text) => Regex.Replace(text.Trim(' ', ',', '.', ';', ':', '-', '•'), @"\s+e$", "", Loose).Trim(' ', ',', ';');

    /// <summary>
    /// Uma lista dita de uma vez, um item por linha. O que já tem linhas só troca o marcador, e o que não é uma lista fica
    /// como está. O marcador é "•" porque o WhatsApp transforma "- " numa lista dele, e aí o campo devolve o texto
    /// embaralhado: não dá mais para conferir o que vai ser enviado.
    /// </summary>
    /// <param name="asked">A pessoa pediu uma lista: vírgulas separam itens.</param>
    public static string Listed(string text, bool asked)
    {
        text = text.Trim();
        if (text.Contains('\n')) return Regex.Replace(text, @"^[ \t]*[-*–•][ \t]+", "• ", RegexOptions.Multiline);
        if (Ordered(text) is { } steps) return steps;
        if (!asked) return text;
        int colon = text.IndexOf(':');
        string intro = "", rest = text;
        if (colon > 0 && colon < 80) (intro, rest) = (Intro(text[..colon]), text[(colon + 1)..]);
        else if (Regex.Match(text, @"^(?:uma\s+)?(lista\s+(?:de|do|da|dos|das)\s+[\p{L}]+)[\s,.]+", Loose) is { Success: true } named) (intro, rest) = (named.Groups[1].Value, text[named.Length..]);
        var items = Regex.Split(Regex.Replace(rest, @",?\s+e\s+(?=[^,;]*$)", ", ", Loose), @"[,;]|\.\s+").Select(Bare).Where(i => i.Length > 0).ToList();
        if (items.Count < (intro.Length > 0 ? 2 : 3) || items.Any(i => i.Length > 80)) return text;
        if (intro.Length > 0) intro = char.ToUpper(intro[0], CultureInfo.CurrentCulture) + intro[1..] + ":\n";
        return intro + string.Join("\n", items.Select(i => "• " + i));
    }

    static readonly string[] Short = { "dr", "dra", "sr", "sra", "srta", "av", "prof", "profa", "ex", "obs", "tel", "nº", "pág" };

    /// <summary>A mensagem do jeito escolhido nas Configurações.</summary>
    public static string Style(string text) => Style(text, Settings.Current.OrbLower, Settings.Current.OrbNoStop);

    /// <param name="lower">Frases começam com letra minúscula; siglas ficam como estão.</param>
    /// <param name="noStop">Sem ponto final. No meio do texto o ponto vira vírgula, para as frases não se colarem. Reticências, números, siglas e endereços ficam.</param>
    internal static string Style(string text, bool lower, bool noStop)
    {
        text = text.Trim();
        if (!lower && !noStop) return text;
        var sb = new StringBuilder(text.Length);
        bool start = lower;     // a próxima letra começa uma frase
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '.' && noStop && Stop(text, i, out bool last))
            {
                if (last) continue;
                sb.Append(',');
                start = true;
                continue;
            }
            if (char.IsLetter(c))
            {
                bool initials = i + 1 < text.Length && char.IsUpper(text[i + 1]);
                if (start && char.IsUpper(c) && !initials) c = char.ToLower(c, CultureInfo.CurrentCulture);
                start = false;
            }
            else if (char.IsDigit(c)) start = start && Item(text, i);
            else if (lower && (c is '!' or '?' or '…' or '\n' || c == '.' && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])) && !Abbreviated(text, i))) start = true;
            sb.Append(c);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Este ponto encerra uma frase? <paramref name="last"/> = nada mais vem depois dele na linha.</summary>
    static bool Stop(string text, int at, out bool last)
    {
        int next = at + 1;
        while (next < text.Length && text[next] is '"' or '”' or ')' or '\'') next++;
        last = string.IsNullOrWhiteSpace(text[next..].Split('\n')[0]);
        if (at > 0 && text[at - 1] == '.' || at + 1 < text.Length && text[at + 1] == '.') return false;     // reticências
        if (last) return true;
        return char.IsWhiteSpace(text[next]) && !Abbreviated(text, at);
    }

    /// <summary>"1. leite", "2) pão": o número abre um item, e a frase começa depois dele.</summary>
    static bool Item(string text, int at)
    {
        while (at < text.Length && char.IsDigit(text[at])) at++;
        return at + 1 < text.Length && (text[at] is '.' or ')') && char.IsWhiteSpace(text[at + 1]);
    }

    /// <summary>"Dr. Paulo", "1. leite": o ponto faz parte da palavra.</summary>
    static bool Abbreviated(string text, int at)
    {
        int from = at;
        while (from > 0 && char.IsLetterOrDigit(text[from - 1])) from--;
        string word = text[from..at];
        return word.Length == 0 || Short.Contains(word.ToLowerInvariant()) || word.All(char.IsDigit) && (from == 0 || text[from - 1] == '\n');
    }
}
