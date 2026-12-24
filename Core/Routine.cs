namespace TzOrbity;

/// <summary>
/// Rotina: vários comandos numa ordem só, separados por ";" (ou linha). Cada passo é escrito como o
/// comando de linha de comando sem o "TzOrbity.exe", então existe um vocabulário só (ver <see cref="Cli"/>):
///   dnd on; timer 25m start; page focus
/// Rotinas salvas ficam em Configurações → Atalhos, uma por linha: "Trabalho = dnd on; page focus".
/// A conta é pura (sem arquivo e sem janela), para dar para testar no runner.
/// </summary>
public static class Routine
{
    /// <summary>Passos reconhecidos. Um passo errado é só ignorado: não derruba os outros.</summary>
    public static List<IpcMessage> Parse(string? text)
    {
        var list = new List<IpcMessage>();
        foreach (var step in Split(text, ";\n", spaces: false))
        {
            var w = Split(step, "", spaces: true).Select(x => x.Replace("\"", "")).ToList();
            if (w.Count == 0) continue;
            w[0] = "--" + w[0].TrimStart('-');     // "dnd on" vira --dnd on, e o Cli valida
            if (Cli.Parse(w.ToArray()) is { } m) list.Add(m);
        }
        return list;
    }

    /// <summary>Rotinas salvas: uma por linha, "Nome = passos". Linha sem nome ou sem passos é ignorada.</summary>
    public static List<(string Name, string Steps)> Saved(string? config)
    {
        var list = new List<(string, string)>();
        foreach (var line in Split(config, "\n", spaces: false))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string name = line[..eq].Trim(), steps = line[(eq + 1)..].Trim();
            if (name.Length > 0 && steps.Length > 0) list.Add((name, steps));
        }
        return list;
    }

    /// <summary>
    /// Nome salvo → os passos dele; texto livre → os próprios passos. Assim o mesmo comando serve para
    /// "--routine trabalho" e para "--routine \"dnd on; page focus\"". O texto das rotinas entra por
    /// parâmetro: a conta não lê os ajustes.
    /// </summary>
    public static List<IpcMessage> Resolve(string? text, string? saved)
    {
        string t = (text ?? "").Trim();
        var hit = Saved(saved).FirstOrDefault(r => r.Name.Equals(t, StringComparison.OrdinalIgnoreCase));
        return Parse(hit.Steps ?? t);
    }

    /// <summary>
    /// Corta em <paramref name="separators"/> e, com <paramref name="spaces"/>, nos espaços. As aspas nunca
    /// são cortadas (e ficam no texto): quem quer as palavras limpas tira as aspas depois.
    /// </summary>
    static List<string> Split(string? text, string separators, bool spaces)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(text)) return list;
        var sb = new System.Text.StringBuilder();
        bool quote = false;
        void Cut() { if (sb.Length > 0) { list.Add(sb.ToString()); sb.Clear(); } }
        foreach (char c in text)
        {
            if (c == '"') quote = !quote;
            if (!quote && (separators.Contains(c) || (spaces && char.IsWhiteSpace(c)))) { Cut(); continue; }
            sb.Append(c);
        }
        Cut();
        return list;
    }
}
