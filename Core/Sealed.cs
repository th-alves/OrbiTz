using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Serialization;

namespace TzOrbity;

/// <summary>
/// Textos cifrados dentro de um JSON (DPAPI, como as chaves da IA). O link privado de um calendário abre a agenda inteira para
/// quem o tiver, de qualquer lugar: não pode ir legível num ajuste copiado, sincronizado ou mandado para alguém.
/// </summary>
internal sealed class SealedList : JsonConverter<List<string>>
{
    const string Mark = "dpapi:";
    // Os ajustes são gravados a cada mudança: cada link é cifrado uma vez só.
    static readonly ConcurrentDictionary<string, string> Done = new(StringComparer.Ordinal);

    public override List<string> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        (JsonSerializer.Deserialize<List<string?>>(ref reader, options) ?? new()).Where(s => s != null).Select(s => Open(s!)).ToList();

    public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Select(Close).ToArray(), options);

    /// <summary>Cifrado por outra conta ou outro PC: aqui não abre. Fica como está, para não se perder se for só uma falha de agora.</summary>
    internal static bool Locked(string text) => text.StartsWith(Mark, StringComparison.Ordinal);

    internal static string Open(string text)
    {
        if (!Locked(text)) return text;
        try
        {
            string plain = Encoding.UTF8.GetString(Dpapi.Unprotect(Convert.FromBase64String(text[Mark.Length..])));
            Done[plain] = text;
            return plain;
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException) { Log.Write("link cifrado não abriu: " + e.Message); return text; }
    }

    static string Close(string text)
    {
        if (string.IsNullOrEmpty(text) || Locked(text)) return text;
        try { return Done.GetOrAdd(text, t => Mark + Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(t)))); }
        // Sem a cifra do Windows, perder o ajuste seria pior.
        catch (InvalidOperationException e) { Log.Write("link não cifrado: " + e.Message); return text; }
    }
}
