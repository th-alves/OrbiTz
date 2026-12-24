using Windows.Media.SpeechRecognition;

namespace TzOrbity;

/// <summary>O que o usuário pode fazer para o Orb voltar a ouvir.</summary>
public enum SpeechFix { None, InstallLanguage, SpeechPrivacy, Microphone }

/// <summary>
/// Traduz as falhas do reconhecimento de voz do Windows. O texto cru vem em duas partes ("O texto associado a este
/// código de erro não foi localizado." e a causa em inglês), e não diz o que fazer.
/// </summary>
public static class SpeechHelp
{
    const uint LanguageNotSupported = 0x800455BC, PrivacyNotAccepted = 0x80045509, AccessDenied = 0x80070005;

    /// <summary>As frases do Orb são em português: não há idioma a escolher.</summary>
    public const string Language = "pt-BR";
    /// <summary>Nome do pacote de fala no Windows.</summary>
    public const string Capability = "Language.Speech~~~" + Language + "~0.0.1.0";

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

    public static readonly (string Message, SpeechFix Fix) MissingLanguage =
        ("O Windows ainda não tem o pacote de fala em português.", SpeechFix.InstallLanguage);

    public static (string Message, SpeechFix Fix) Explain(Exception e) => (uint)e.HResult switch
    {
        LanguageNotSupported => MissingLanguage,
        PrivacyNotAccepted => ("O reconhecimento de fala está desligado no Windows.", SpeechFix.SpeechPrivacy),
        AccessDenied => ("O Windows está bloqueando o microfone para os aplicativos.", SpeechFix.Microphone),
        _ => ($"O reconhecimento de voz do Windows falhou (código {(uint)e.HResult:X8}). Tente de novo.", SpeechFix.None)
    };

    /// <summary>Fim de uma sessão que não foi pedido pelo usuário; null = nada a avisar.</summary>
    public static (string Message, SpeechFix Fix)? Explain(SpeechRecognitionResultStatus status) => status switch
    {
        SpeechRecognitionResultStatus.Success or SpeechRecognitionResultStatus.UserCanceled or SpeechRecognitionResultStatus.TimeoutExceeded => null,
        SpeechRecognitionResultStatus.TopicLanguageNotSupported or SpeechRecognitionResultStatus.GrammarLanguageMismatch => MissingLanguage,
        SpeechRecognitionResultStatus.MicrophoneUnavailable => ("Nenhum microfone disponível. Confira se ele está conectado e liberado para os aplicativos.", SpeechFix.Microphone),
        SpeechRecognitionResultStatus.AudioQualityFailure => ("O som do microfone está baixo ou com muito ruído.", SpeechFix.None),
        _ => ($"O reconhecimento de voz parou ({status}). Tente de novo.", SpeechFix.None)
    };
}
