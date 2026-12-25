namespace TzOrbity;

/// <summary>
/// As chaves públicas que valem para uma atualização: a do dia a dia e a reserva. Escrito por tools/selo ("nova-chave").
/// Vazio = o selo ainda não é exigido.
/// </summary>
internal static class UpdateKeys
{
    internal static readonly string[] All = { "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEt24OH5CyvPgQWhFoL/jO017GWGAG8niEUL2FerZXbCNeh1pvrczGaITZiJ14LtU2a4jGx5YEI1IMG3ZpfTd3og==", "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEbO6xLx7YqOqOoEyrNIx5tCXRP490UAuquyeIL8KP8o4rZcA0Vwj74JSSSk3kUc0QoL53BV2rwxCgXd6xDDHaAg==" };
    /// <summary>A última versão publicada sem selo.</summary>
    internal const string LastWithout = "4.12.1";
}
