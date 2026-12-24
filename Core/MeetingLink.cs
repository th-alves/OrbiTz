using System.Text.RegularExpressions;

namespace TzOrbity;

/// <summary>
/// Link de videochamada de um compromisso. O texto vem de calendários externos, então só vale endereço https de
/// serviços conhecidos: qualquer outro link do convite nunca vira botão.
/// </summary>
public static class MeetingLink
{
    static readonly string[] Hosts =
    {
        "meet.google.com", "zoom.us", "zoomgov.com", "teams.microsoft.com", "teams.live.com", "teams.cloud.microsoft",
        "webex.com", "whereby.com", "meet.jit.si"
    };

    static readonly Regex Url = new("""https://[^\s<>"'\\]+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Primeiro link de chamada nos textos, ou vazio.</summary>
    public static string Find(params string?[] texts)
    {
        foreach (string? text in texts)
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (Match m in Url.Matches(System.Net.WebUtility.HtmlDecode(text)))
            {
                string link = m.Value.TrimEnd('.', ',', ';', ')', ']', '>');
                if (Allowed(link)) return link;
            }
        }
        return "";
    }

    public static bool Allowed(string? link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
        && uri.AbsolutePath.Length > 1
        && Hosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    /// <summary>Link do evento: o do convite ou, num compromisso criado à mão, o que estiver no título ou no local.</summary>
    public static string Of(CalEvent e) => Allowed(e.Link) ? e.Link : Find(e.Location, e.Title);

    /// <summary>Quanto antes do início o botão de entrar aparece.</summary>
    public static readonly TimeSpan Early = TimeSpan.FromMinutes(15);

    /// <summary>Reunião para entrar agora: começa em até 15 min ou está em andamento. A que começa por último vence a que já corre.</summary>
    public static CalEvent? Joinable(IEnumerable<CalEvent> events, DateTime now) =>
        events.Where(e => !e.AllDay && now >= e.Start - Early && now < e.End && Of(e).Length > 0).OrderByDescending(e => e.Start).FirstOrDefault();
}
