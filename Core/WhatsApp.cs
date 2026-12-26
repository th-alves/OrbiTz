using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>Alguém para quem o usuário já escreveu. O número é opcional e fica como ele digitou.</summary>
public sealed class Contact
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
}

/// <summary>
/// Mensagens pelo WhatsApp deste PC: o link dele leva o texto e a tela de envio acha a pessoa (<see cref="WhatsAppSearch"/>).
/// Só envia o que o usuário pediu, para quem ele disse. A ilha não abre nem lê conversas: de uma mensagem que chega, sabe
/// só o que o aviso do Windows mostra.
/// </summary>
public static class WhatsApp
{
    /// <summary>Cabe uma mensagem formal inteira; o link ainda recusa o que passar de <see cref="MaxLink"/>.</summary>
    public const int MaxText = 1200;
    /// <summary>Cada nome são 60 frases na lista de voz; acima disto, os demais ficam só na tela.</summary>
    const int MaxSpoken = 100;
    /// <summary>O Windows corta endereços maiores que isto (2083); emojis ocupam até 12 letras cada.</summary>
    const int MaxLink = 2000;

    /// <summary>
    /// O número como o link pede: só algarismos, com o código do país. Sem "+", vale como brasileiro (DDD e número).
    /// null = não dá para usar.
    /// </summary>
    public static string? Phone(string typed)
    {
        typed = typed.Trim();
        string digits = new(typed.Where(char.IsAsciiDigit).ToArray());
        bool abroad = typed.StartsWith('+') || digits.StartsWith("00", StringComparison.Ordinal);
        digits = digits.TrimStart('0');
        if (abroad) return digits.Length is >= 8 and <= 15 ? digits : null;
        if (digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal)) digits = digits[2..];
        return digits.Length is 10 or 11 && digits[0] != '0' && digits[1] != '0' ? "55" + digits : null;
    }

    /// <summary>O link do rascunho; null = o texto não cabe. <paramref name="app"/> false usa o endereço da web.</summary>
    internal static string? Link(string? phone, string text, bool app = true)
    {
        string said = Uri.EscapeDataString(text.Trim().Replace("\r\n", "\n"));
        string link = app ? "whatsapp://send?" + (phone == null ? "" : "phone=" + phone + "&") + "text=" + said
            : "https://wa.me/" + phone + "?text=" + said;
        return link.Length <= MaxLink ? link : null;
    }

    /// <summary>
    /// Os contatos que respondem pelo nome dito: o nome inteiro ou, sem ele, todas as palavras. Mais de um = é preciso
    /// perguntar; a ilha nunca escolhe entre duas Marias.
    /// </summary>
    internal static List<Contact> Find(IEnumerable<Contact> contacts, string said)
    {
        string want = OrbGrammar.Plain(said);
        if (want.Length == 0) return new();
        var named = contacts.Select(c => (Contact: c, Name: OrbGrammar.Plain(c.Name))).ToList();
        var same = named.Where(c => c.Name == want).ToList();
        var words = want.Split(' ');
        return (same.Count > 0 ? same : named.Where(c => words.All(c.Name.Split(' ').Contains))).Select(c => c.Contact).ToList();
    }

    /// <summary>
    /// O que se pode dizer depois de "mensagem para": o nome inteiro e o primeiro nome. O primeiro nome repetido também
    /// entra: a ilha pergunta qual é.
    /// </summary>
    internal static IEnumerable<string> Spoken(IEnumerable<Contact> contacts) => contacts
        .Select(c => OrbGrammar.Speakable(c.Name)).OfType<string>()
        .SelectMany(n => new[] { n, n.Split(' ')[0] }).Where(n => n.Length > 1).Distinct().Take(MaxSpoken);

    /// <summary>
    /// O nome sem o que veio junto da fala: quem transcreve põe ponto no fim ("Meu número."), e quem responde "para quem?" diz
    /// "para o Daniel".
    /// </summary>
    internal static string Clean(string said)
    {
        static string Bare(string s) => s.Trim(' ', '@', '.', ',', '!', '?', ';', ':', '…', '"', '“', '”', '\'');
        said = Bare(Regex.Replace(said, @"\s+", " "));
        string name = Bare(Regex.Replace(said, $@"^(?:é\s+)?{To}", "", Loose));
        return name.Length > 0 ? name : said;
    }

    /// <summary>
    /// O que escrever na busca do WhatsApp, em ordem, até alguém aparecer: como foi dito, em minúsculas; sem acentos; sem o
    /// artigo; e as grafias vizinhas do mesmo som (Tiago e Thiago, Luís e Luiz). A última, só com o primeiro nome, serve
    /// para perguntar: <c>Sure</c> falso nunca escolhe ninguém sozinho.
    /// </summary>
    internal static List<(string Text, bool Sure)> Queries(string who)
    {
        string name = Clean(who).ToLower(CultureInfo.CurrentCulture), plain = Unaccented(name);
        var all = new List<(string Text, bool Sure)> { (name, true), (plain, true) };
        string bare = Regex.Replace(plain, @"^[oa]\s+", "");
        all.Add((bare, true));
        foreach (var (from, to) in Neighbours)
            if (Regex.Replace(bare, from, to) is var other && other != bare) all.Add((other, true));
        int words = bare.Split(' ').Length;
        if (words > 1) all.Add((bare.Split(' ')[0], false));
        var kept = all.Where(q => q.Text.Length > 0).DistinctBy(q => q.Text).ToList();
        return kept.Where(q => q.Sure).Take(5).Concat(kept.Where(q => !q.Sure)).ToList();
    }

    /// <summary>
    /// As outras grafias do mesmo som, para saber se há mais alguém que responde pelo nome. A busca do WhatsApp compara letras:
    /// "tiago" não acha "Thiago".
    /// </summary>
    internal static List<string> Spellings(string who)
    {
        string name = Clean(who).ToLower(CultureInfo.CurrentCulture), plain = Unaccented(name);
        var all = new List<string> { name };
        foreach (string start in new[] { plain, Regex.Replace(plain, @"^[oa]\s+", "") }.Distinct())
        {
            if (start != plain) all.Add(start);
            foreach (var (from, to) in Neighbours.Concat(Similar))
                if (Regex.Replace(start, from, to) is var other && other != start && OrbGrammar.Sound(other) == OrbGrammar.Sound(start)) all.Add(other);
        }
        return all.Where(q => q.Length > 0).Distinct().Take(9).ToList();
    }

    static readonly (string From, string To)[] Similar =
    {
        ("ph", "f"), (@"(?<=\bra)f(?=a)", "ph"), (@"(?<=\b[mn]a)t(?=eu|al)", "th"), (@"(?<=vi)ct(?=or)", "t"), (@"(?<=vi)t(?=or)", "ct"), (@"\bg(?=[ei])", "j"), (@"\bj(?=[ei])", "g"),
        (@"\bh", ""), (@"\b(?=el+en|eitor)", "h"), (@"\bj(?:oh|ho)n", "jon"), (@"\bjon", "jhon"), (@"\bjon", "john"), (@"\bcr(?=is)", "chr"), (@"\bchr", "cr"),
        (@"(?<=[aeiou])s(?=[aeiou])", "z"), (@"(?<=[aeiou])z(?=[aeiou])", "s"), (@"ck\b", "c"), (@"c\b", "ck"), (@"([a-z])\1", "$1"), (@"f(?=erson)", "ff"), (@"(?<=[ae])n(?=[oa]\b)", "nn"),
        (@"\by", "i"), (@"\bi(?=[aeou])", "y"), (@"\byu", "iu"), (@"m\b", "n"), (@"(?<=ia)n\b", "m")
    };

    static readonly (string From, string To)[] Neighbours =
    {
        (@"\bt(?=[aeiou])", "th"), (@"th", "t"), (@"s\b", "z"), (@"z\b", "s"), (@"([lnt])\1", "$1"), (@"(?<=[aeiou])l(?=[aey]\b)", "ll"), (@"y", "i"), (@"i(?=\b|[aeo]\b)", "y"),
        (@"\bc(?=[aou])", "k"), (@"\bk", "c"), (@"\bw", "v"), (@"\bv", "w")
    };

    static string Unaccented(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>"Nome|número" por linha, para os ajustes.</summary>
    internal static List<Contact> Parse(string lines) => lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(l => l.Split('|', 2, StringSplitOptions.TrimEntries))
        .Where(p => p[0].Length > 0)
        .Select(p => new Contact { Name = p[0], Phone = p.Length > 1 ? p[1] : "" }).ToList();

    internal static string Lines(IEnumerable<Contact> contacts) => string.Join("\n", contacts.Select(c => c.Phone.Length > 0 ? c.Name + "|" + c.Phone : c.Name));

    /// <summary>O aplicativo está neste PC. O runner responde por ele.</summary>
    internal static Func<bool> Installed = () =>
    {
        using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("whatsapp");
        return key?.GetValue("URL Protocol") != null;
    };

    /// <summary>Quem abre o link. O runner troca por um que só anota; nas ferramentas nada é aberto.</summary>
    /// <summary>O aplicativo está no ar, com ou sem janela. Encerrado, a primeira mensagem demora mais.</summary>
    internal static Func<bool> Running = () =>
    {
        var all = System.Diagnostics.Process.GetProcessesByName("WhatsApp.Root");
        foreach (var p in all) p.Dispose();
        return all.Length > 0;
    };

    internal static Action<string> Launch = link =>
    {
        if (!Settings.Ephemeral) Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
    };

    /// <summary>Quem procura a pessoa no WhatsApp e envia; o runner troca por um de mentira, e nas ferramentas nada é enviado.</summary>
    internal static Func<string, string?, string, Action, CancellationToken, Task<WhatsAppFound>> Search = (find, exact, text, open, token) =>
        Settings.Ephemeral ? Task.FromResult(new WhatsAppFound(WhatsAppPick.Unseen, Array.Empty<string>())) : WhatsAppSearch.RunAsync(find, exact, text, open, token);

    /// <summary>Abre a conversa pelo número e envia; o runner troca por um de mentira, e nas ferramentas só o link é aberto.</summary>
    internal static Func<string, Action, CancellationToken, Task<bool>> ToNumber = (text, open, token) =>
    {
        if (!Settings.Ephemeral) return WhatsAppSearch.ToNumberAsync(text, open, token);
        open();
        return Task.FromResult(false);
    };

    /// <summary>O número de quem só tem um contato possível guardado, ou o próprio nome quando ele é um número (quem não está na agenda).</summary>
    static string? NumberOf(string who) => Find(Svc.Contacts.Items, who) is [var saved] ? Phone(saved.Phone) : Phone(who);

    /// <summary>
    /// Todos os resultados se escrevem como o nome dito? Com um Tiago e um Thiago, o número guardado de um deles não diz qual a
    /// pessoa quis.
    /// </summary>
    static bool Spelled(IReadOnlyList<string> rows, string who) => rows.All(r => (OrbGrammar.Plain(r) + " ").StartsWith(OrbGrammar.Plain(Clean(who)) + " ", StringComparison.Ordinal));

    /// <summary>Traz o aplicativo para a frente.</summary>
    internal static void Show() => Launch("whatsapp://");

    /// <summary>
    /// Envia a mensagem. Devolve o que aconteceu e o que dizer a quem pediu. Se não der para enviar com certeza de quem é,
    /// nada é enviado; com o número guardado, sobra abrir a conversa com o texto pronto.
    /// </summary>
    /// <param name="exact">O resultado que a pessoa escolheu entre vários.</param>
    /// <param name="known">O nome veio do próprio WhatsApp, letra por letra.</param>
    public static async Task<(WhatsAppFound Found, string Title, string Text)> SendAsync(string who, string text, string? exact, CancellationToken token, bool known = false)
    {
        var none = new WhatsAppFound(WhatsAppPick.Unseen, Array.Empty<string>());
        if (!Installed()) return (none, "O WhatsApp não está neste PC", "Instale o aplicativo pela Microsoft Store.");
        if (Link(null, text) is not { } link) return (none, "Mensagem longa demais", "Escreva um texto mais curto.");
        try
        {
            var found = await Search(who, exact ?? (known ? WhatsAppSearch.Known : null), text, () => Launch(link), token);
            string name = Short(found.Name.Length > 0 ? found.Name : who, 40);
            if (found.Pick == WhatsAppPick.Sent && exact == null) Svc.Contacts.Remember(who);
            if (exact == null && (found.Pick == WhatsAppPick.None || found.Pick == WhatsAppPick.Several && Spelled(found.Rows, who)) && NumberOf(who) is { } phone && Link(phone, text) is { } chat)
            {
                // O número é de quem a pessoa disse: não há dúvida de quem recebe.
                if (await ToNumber(text, () => Launch(chat), token))
                {
                    if (Phone(who) == null) Svc.Contacts.Remember(who);
                    return (none with { Pick = WhatsAppPick.Sent, Name = who }, "Mensagem enviada para " + Short(who, 40), $"Enviei \"{Short(text, 120)}\" para {Short(who, 40)}.");
                }
                return (none with { Pick = WhatsAppPick.Opened }, $"Conversa com {who} aberta", "O texto está pronto: falta você apertar Enviar.");
            }
            return found.Pick switch
            {
                WhatsAppPick.Sent => (found, "Mensagem enviada para " + name, $"Enviei \"{Short(text, 120)}\" para {name}."),
                WhatsAppPick.Several => (found, $"Qual {who}?", "Achei mais de um no WhatsApp. Escolha na ilha."),
                WhatsAppPick.None => (found, $"Não achei {who} no WhatsApp", "Escreva o nome como está lá."),
                WhatsAppPick.Cancelled => (found, "Envio cancelado", "Nada foi enviado."),
                WhatsAppPick.Opened => (found, $"Conversa com {name} aberta", "O texto está pronto: falta você apertar Enviar."),
                WhatsAppPick.Unsure => (found, "A mensagem pode não ter ido", $"Confira a conversa com {name}: o texto pode ter ficado no campo."),
                _ => (found, "Não consegui enviar", "O WhatsApp não mostrou a tela de envio. Nada foi enviado.")
            };
        }
        catch (OperationCanceledException) { return (none with { Pick = WhatsAppPick.Cancelled }, "Envio cancelado", "Nada foi enviado."); }
        catch (Exception e)
        {
            // Nunca a exceção inteira: a do Process.Start traz o link, com o texto e o número.
            Log.Write($"whatsapp: {e.GetType().Name} (0x{e.HResult:X8}{(e is System.ComponentModel.Win32Exception w ? ", " + w.NativeErrorCode : "")})");
            return (none, "Não foi possível abrir o WhatsApp", "Nada foi enviado.");
        }
    }

    /// <summary>O aplicativo da Meta no Windows, como os avisos e o menu Iniciar o identificam.</summary>
    internal const string AppId = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App";

    /// <summary>
    /// Com quem é a conversa de um aviso, pelo título dele: "Marina", "Ana @ Família" (o grupo) ou "Marina (2 mensagens)".
    /// Vazio = não é uma mensagem do WhatsApp, ou o aviso não diz de quem.
    /// </summary>
    internal static string Chat(string appId, string title)
    {
        if (!appId.StartsWith("5319275A.WhatsAppDesktop", StringComparison.OrdinalIgnoreCase)) return "";
        string name = Regex.Replace(title.Trim(), @"\s*\(\d+\s+(?:novas\s+|new\s+)?(?:mensage(?:m|ns)|messages?)\)$", "", RegexOptions.IgnoreCase);
        int group = name.LastIndexOf(" @ ", StringComparison.Ordinal);
        // Dois " @ ": um grupo chamado "x @ Mãe" pareceria o contato "Mãe". Na dúvida, sem resposta rápida.
        if (group > 0 && name.IndexOf(" @ ", StringComparison.Ordinal) != group) return "";
        if (group > 0) name = name[(group + 3)..];
        name = name.Trim();
        return name.StartsWith("WhatsApp", StringComparison.OrdinalIgnoreCase) ? "" : name;
    }

    internal static string Short(string text, int most) => text.Length <= most ? text : text[..(most - 1)].TrimEnd() + "…";

    // ---------------- "manda um oi pra Maria no WhatsApp" ----------------

    const string Verb = @"(?:me\s+)?(?:manda|mande|mandar|envia|envie|enviar|escreve|escreva|escrever)",
        App = @"(?:\s+(?:no|pelo)\s+(?:whatsapp|whats|wpp|zap))?",
        To = @"(?:para|pra|pro|ao|à)\s+(?:[oa]\s+)?(?:(?:minha|meu)\s+(?=(?:mãe|pai|irmã|irmão|avó|avô|vó|vô|tia|tio|esposa|marido|namorad[oa]|filh[oa]|chefe|amor)\b))?",
        Greeting = @"oi+e?|olá|ola|bom dia|boa tarde|boa noite|obrigad[oa]|valeu|parabéns|beijos?|abraços?|tchau|ok|feliz (?:natal|ano novo|aniversário)";
    // "… para Maria. A mensagem deve ser: oi", "… para Maria com o texto oi"
    const string Words = @"\s*[.,;]?\s+(?:e\s+)?(?:(?:a\s+mensagem|o\s+texto)\s+(?:deve\s+ser|deve\s+dizer|vai\s+ser|tem\s+que\s+ser|é|diz)|com\s+[oa]\s+(?:texto|mensagem)|escrito|escrevendo|escreve|escreva)\s*:?\s*";
    // O começo que não muda o pedido: "por favor", "abra o WhatsApp e…". Enviar já abre o WhatsApp.
    static readonly Regex Preamble = new(@"^(?:(?:por\s+favor|orb|ei\s+orb|e\s+aí,?\s+orb)\s*[,.]?\s+)*(?:(?:abr[aei]|abrir|abre)\s+(?:o\s+)?(?:whatsapp|whats|wpp|zap)\s*[,.]?\s+(?:e\s+|para\s+|pra\s+)?(?:depois\s+|então\s+)?)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Note = @"(?:mensagem|msg)(?:\s+(?:(?:bem|mais|muito)\s+)?(?:formal|profissional|educada|séria))?";
    static readonly Regex
        Told = new($@"^{Verb}\s+(?:uma\s+)?{Note}{App}\s+{To}(?<who>.+?){App}(?:\s*:\s*|\s*,?\s+(?:dizendo|falando|avisando)\s*:?\s*|{Words})(?<text>.+)$", Loose),
        Quick = new($@"^{Verb}\s+(?:uma?\s+)?(?:[""“](?<text>[^""”]+)[""”]|(?<text>{Greeting}))\s+{To}(?<who>.+?){App}$", Loose),
        Whom = new($@"^{Verb}\s+(?:uma\s+)?{Note}{App}\s+{To}(?<who>.+?){App}$", Loose),
        Bare = new($@"^{Verb}\s+(?:uma\s+)?{Note}{App}$", Loose);

    /// <summary>
    /// Os jeitos diretos de pedir uma mensagem, sem IA: o nome e o texto não saem do PC. null = não é isso ou, com uma IA
    /// ligada (<paramref name="ai"/>), é um caso que ela entende melhor ("dizendo que ela esqueceu a chave").
    /// </summary>
    internal static OrbCommand? Read(string said, bool ai)
    {
        said = Preamble.Replace(Regex.Replace(said.Trim(), @"\s+", " "), "");
        var hit = Told.Match(said);
        if (!hit.Success) hit = Quick.Match(said);
        if (!hit.Success) hit = Whom.Match(said.TrimEnd('.', '!', '?'));
        if (!hit.Success) return Bare.IsMatch(said.TrimEnd('.', '!', '?')) ? new(OrbVerb.Message) : null;
        // Uma lista ou um texto formal precisam ser escritos, e não só repetidos.
        if (ai && hit.Groups["text"].Value.Length > 0 && OrbText.Shaped(said)) return null;
        string who = Clean(hit.Groups["who"].Value), text = hit.Groups["text"].Value.Trim();
        int words = who.Split(' ').Length;
        if (who.Length == 0 || words > (ai ? 3 : 5) || ai && Regex.IsMatch(who, @"\se\s", Loose)
            || Regex.IsMatch(who, @"\s(?:que|se|perguntando|pedindo)\s", Loose)) return null;
        if (text.StartsWith("que ", StringComparison.OrdinalIgnoreCase)) { if (ai) return null; text = text[4..]; }
        text = text.Trim('"', '“', '”', ' ');
        if (text.Length > 0) text = char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];
        return new(OrbVerb.Message, Arg: who, Text: Short(text, MaxText), Formal: OrbText.WantsFormal(said));
    }
}

/// <summary>Os contatos, num arquivo próprio: são dados de outras pessoas, e "Excluir dados" precisa apagá-los.</summary>
public sealed class ContactsStore
{
    public const string FileName = "contacts.json";
    readonly JsonStore<List<Contact>> _store = new("contacts");

    public IReadOnlyList<Contact> Items => _store.Data.Where(c => !string.IsNullOrWhiteSpace(c?.Name)).ToList();
    public event Action? Changed;

    const int MaxNames = 30;

    /// <summary>
    /// Guarda o nome que deu certo, no começo da lista: fica a um clique e passa a valer na lista de frases do Orb. Os
    /// mais antigos sem número saem.
    /// </summary>
    public void Remember(string name)
    {
        string plain = OrbGrammar.Plain(name);
        var items = Items.ToList();
        var known = items.FirstOrDefault(c => OrbGrammar.Plain(c.Name) == plain);
        if (known != null) items.Remove(known);
        name = WhatsApp.Clean(name).Replace("|", " ");
        if (known != null) known.Name = WhatsApp.Clean(known.Name);     // já houve nome guardado com o ponto da transcrição
        items.Insert(0, known ?? new Contact { Name = name });
        int names = 0;
        items.RemoveAll(c => c.Phone.Length == 0 && ++names > MaxNames);
        Replace(items);
    }

    public void Replace(IReadOnlyList<Contact> contacts)
    {
        _store.Data.Clear();
        _store.Data.AddRange(contacts);
        _store.Save();
        Changed?.Invoke();
    }
}
