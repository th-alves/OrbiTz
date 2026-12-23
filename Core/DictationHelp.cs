using System.Text.RegularExpressions;
using Windows.Media.SpeechRecognition;

namespace OrbiTz;

/// <summary>O que o usuário pode fazer para o ditado voltar a funcionar.</summary>
public enum DictationFix { None, InstallLanguage, SpeechPrivacy, Microphone }

/// <summary>
/// Traduz as falhas do reconhecimento de voz do Windows. O texto cru vem em duas partes ("O texto associado a este
/// código de erro não foi localizado." e a causa em inglês), e não diz o que fazer.
/// </summary>
public static class DictationHelp
{
    const uint LanguageNotSupported = 0x800455BC, PrivacyNotAccepted = 0x80045509, AccessDenied = 0x80070005;

    /// <summary>
    /// Idioma instalado que atende ao pedido: o próprio ou outra variante da mesma língua (pt-BR → pt-PT).
    /// null = falta o pacote de fala, que o Windows em português não traz de fábrica.
    /// </summary>
    public static string? Pick(string wanted, IEnumerable<string> installed)
    {
        var tags = installed as IReadOnlyCollection<string> ?? installed.ToList();
        return tags.FirstOrDefault(t => t.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? tags.FirstOrDefault(t => Primary(t).Equals(Primary(wanted), StringComparison.OrdinalIgnoreCase));
    }

    static string Primary(string tag) => tag.Split('-')[0].Trim();

    /// <summary>
    /// Nome do pacote de fala no Windows; null se o código não parece um idioma. O valor vem de um campo livre e vai
    /// para um comando elevado, então só passa letra, número e hífen.
    /// </summary>
    public static string? Capability(string tag) =>
        Regex.IsMatch(tag, @"\A[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8}){1,2}\z") ? $"Language.Speech~~~{tag}~0.0.1.0" : null;

    public static string LanguageName(string tag)
    {
        try { return Capability(tag) == null ? tag : System.Globalization.CultureInfo.GetCultureInfo(tag, true).NativeName; }
        catch (System.Globalization.CultureNotFoundException) { return tag; }
    }

    public static (string Message, DictationFix Fix) MissingLanguage(string tag) => Capability(tag) == null
        ? ($"\"{tag}\" não é um código de idioma. Use pt-BR ou en-US em Configurações > Integrações > Ditado.", DictationFix.None)
        : ($"O Windows ainda não tem o pacote de fala em {LanguageName(tag)}.", DictationFix.InstallLanguage);

    public static (string Message, DictationFix Fix) Explain(Exception e, string language) => (uint)e.HResult switch
    {
        LanguageNotSupported => MissingLanguage(language),
        PrivacyNotAccepted => ("O reconhecimento de fala online está desligado no Windows.", DictationFix.SpeechPrivacy),
        AccessDenied => ("O Windows está bloqueando o microfone para os aplicativos.", DictationFix.Microphone),
        _ => ($"O reconhecimento de voz do Windows falhou (código {(uint)e.HResult:X8}). Tente de novo.", DictationFix.None)
    };

    /// <summary>Fim de uma sessão que não foi pedido pelo usuário; null = nada a avisar.</summary>
    public static (string Message, DictationFix Fix)? Explain(SpeechRecognitionResultStatus status, string language) => status switch
    {
        SpeechRecognitionResultStatus.Success or SpeechRecognitionResultStatus.UserCanceled or SpeechRecognitionResultStatus.TimeoutExceeded => null,
        SpeechRecognitionResultStatus.TopicLanguageNotSupported or SpeechRecognitionResultStatus.GrammarLanguageMismatch => MissingLanguage(language),
        SpeechRecognitionResultStatus.MicrophoneUnavailable => ("Nenhum microfone disponível. Confira se ele está conectado e liberado para os aplicativos.", DictationFix.Microphone),
        SpeechRecognitionResultStatus.NetworkFailure => ("Sem conexão com o serviço de fala da Microsoft. Confira a internet e tente de novo.", DictationFix.None),
        SpeechRecognitionResultStatus.AudioQualityFailure => ("O som do microfone está baixo ou com muito ruído.", DictationFix.None),
        _ => ($"O reconhecimento de voz parou ({status}). Tente de novo.", DictationFix.None)
    };
}
