using System.IO;
using System.Text;


namespace TzOrbity;

/// <summary>
/// Texto que veio de fora (avisos de outros programas, nomes de arquivo, convites, a IA) antes de ir para a tela ou para uma
/// mensagem. Uma marca invisível de direção faz "fatura\u202Efdp.exe" aparecer como "faturaexe.pdf", e a pessoa confirma
/// uma coisa vendo outra.
/// </summary>
internal static class Outside
{
    internal static string Line(string? text, int max = 200) => Clean(text, max, false);
    internal static string Body(string? text, int max = 2000) => Clean(text, max, true);

    static string Clean(string? text, int max, bool lines)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(Math.Min(text.Length, max));
        bool flag = false;
        foreach (var r in text.EnumerateRunes())
        {
            int c = r.Value;
            bool tag = c is >= 0xE0020 and <= 0xE007F;
            // Essas letras invisíveis só têm uso na bandeira da Inglaterra, da Escócia e do País de Gales.
            if (tag && flag) { if (sb.Length + 2 > max) break; sb.Append(r); continue; }
            flag = c == 0x1F3F4;
            if (c == '\r') continue;
            string s = c is '\n' or 0x2028 or 0x2029 or 0x85 or 0x0B or 0x0C ? lines ? "\n" : " " : c == '\t' ? " " : r.ToString();
            // O que junta emojis e letras (200C, 200D) fica: sem ele uma família vira três pessoas.
            // As marcas leves (061C, 200E, 200F) ordenam o árabe e o hebraico de verdade: num texto corrido também ficam.
            if (s[0] is not ('\n' or ' ') && (Rune.IsControl(r) || !lines && c is 0x061C or 0x200E or 0x200F || c is 0x200B or 0x2060 or 0xFEFF
                or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069 or >= 0xE0000 and <= 0xE007F)) continue;
            if (sb.Length + s.Length > max) { sb.Append('…'); break; }
            sb.Append(s);
        }
        return sb.ToString();
    }

    /// <summary>Nome de arquivo que cabe em <paramref name="max"/> letras sem esconder a extensão de verdade.</summary>
    internal static string FileName(string name, int max)
    {
        name = Line(name, 260);
        if (name.Length <= max) return name;
        string ext = Path.GetExtension(name);
        if (ext.Length is 0 || ext.Length > max / 2) ext = "";
        int head = max - 1 - ext.Length;
        if (char.IsHighSurrogate(name[head - 1])) head--;
        return name[..head] + "…" + ext;
    }

    static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".msi", ".msp", ".mst",
        ".msix", ".appx", ".msixbundle", ".appxbundle", ".appinstaller", ".application", ".appref-ms", ".lnk", ".url", ".website", ".scf", ".reg", ".jar",
        ".py", ".pyw", ".cpl", ".msc", ".chm", ".inf", ".gadget", ".settingcontent-ms", ".library-ms", ".search-ms", ".iso", ".img", ".vhd", ".vhdx", ".diagcab", ".xll", ".ppkg"
    };

    /// <summary>Abrir este arquivo roda um programa, em vez de mostrar um documento? O Windows ignora ponto e espaço no fim do nome.</summary>
    internal static bool Runs(string path) => Programs.Contains(Path.GetExtension(path.TrimEnd(' ', '.')));

    /// <summary>O Windows anotou que este arquivo veio da internet?</summary>
    internal static bool Downloaded(string path)
    {
        try
        {
            return !BackupReview.IsNetwork(path) && File.Exists(path)
                && File.ReadLines(path + ":Zone.Identifier").Take(20).Any(l => l.Trim() is "ZoneId=3" or "ZoneId=4");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
    }

    /// <summary>Colar isto num terminal já executa: há uma quebra de linha ou um caractere de controle.</summary>
    internal static bool RunsWhenPasted(string text) => text.Any(c => char.IsControl(c) && c != '\t');

    static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
        { "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "PseudoConsoleWindow", "VirtualConsoleClass", "mintty", "PuTTY", "org.wezfurlong.wezterm" };

    internal static bool IsTerminal(string windowClass) => Terminals.Contains(windowClass);

    /// <summary>
    /// Nenhuma expressão regular segura a ilha para sempre com um texto feito para isso. É uma rede de segurança: as que
    /// leem texto de fora têm limites próprios. Precisa valer antes da primeira.
    /// </summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void LimitRegex() => AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(5));
}
