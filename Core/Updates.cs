using System.Globalization;
using System.Text.Json;

namespace TzOrbity;

/// <summary>
/// Regras puras do "caminho de volta": qual versão é a anterior, quando uma oferta deve ser ignorada e
/// onde o pacote daquela versão está publicado. Fica fora do <see cref="UpdateService"/> porque assim é
/// testável sem uma instalação Velopack.
/// </summary>
public static class UpdatePlan
{
    /// <summary>Lê "3.4.0" (aceita "v3.4.0" e "3.4"). Devolve sempre três números, para a comparação não depender da escrita.</summary>
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        var s = (text ?? "").Trim().TrimStart('v', 'V');
        var parts = s.Split('.');
        if (parts.Length is < 2 or > 4) return false;

        var n = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return false;

        version = new Version(n[0], n[1], parts.Length > 2 ? n[2] : 0);
        return true;
    }

    /// <summary>
    /// Versão para a qual "Voltar" leva: a última que abriu o app antes desta. Null quando não há
    /// anterior registrada ou quando ela não é mais antiga (depois de voltar, o botão não vira um vai-e-vem).
    /// </summary>
    public static string? RollbackTarget(string? previous, string current)
        => TryParse(previous, out var p) && TryParse(current, out var c) && p < c ? p.ToString(3) : null;

    /// <summary>Aquela versão recusa os arquivos cifrados? Uma versão que não dá para ler conta como antiga.</summary>
    public static bool NeedsPlainData(string? target) => !TryParse(target, out var version) || version < AtRest.Since;

    /// <summary>
    /// True quando a oferta não deve ser feita: o usuário voltou de <paramref name="hold"/> e essa versão
    /// (ou uma anterior a ela) seria aplicada de novo, desfazendo a volta. Uma versão mais nova passa.
    /// </summary>
    public static bool IsHeld(string offered, string? hold)
        => TryParse(offered, out var o) && TryParse(hold, out var h) && o <= h;

    /// <summary>
    /// Linha de estado das Configurações → Atualizações: o que está instalado, de quando é a build, quando se
    /// olhou por último e o que aconteceu. Sem a data da build, "estou na 3.8.2" não responde à pergunta que
    /// importa ("tenho a correção que acabou de sair?"): duas builds diferentes podem ter o mesmo número.
    /// </summary>
    public static string DescribeLine(string installed, DateTime? build, DateTime? lastCheck, string? status)
    {
        var parts = new List<string> { "Versão instalada: " + installed };
        if (build is { } b) parts.Add("build de " + b.ToString("dd/MM 'às' HH:mm", CultureInfo.InvariantCulture));
        parts.Add(lastCheck is { } l
            ? "última verificação " + l.ToString("dd/MM 'às' HH:mm", CultureInfo.InvariantCulture)
            : "ainda não verificada nesta sessão");

        var line = string.Join(" · ", parts);
        return string.IsNullOrWhiteSpace(status) ? line : line + " — " + status.Trim();
    }

    /// <summary>Nome do pacote cheio publicado pelo `vpk pack` no Release.</summary>
    public static string PackageName(string id, string version) => $"{id}-{version}-full.nupkg";

    /// <summary>Endereço do pacote cheio naquele Release (os assets do GitHub ficam em /download/&lt;tag&gt;/&lt;arquivo&gt;).</summary>
    public static string PackageUrl(string repoUrl, string id, string version)
        => $"{repoUrl.TrimEnd('/')}/releases/download/v{version}/{PackageName(id, version)}";

    /// <summary>Feed daquele Release: é de onde saem os checksums publicados do pacote.</summary>
    public static string FeedUrl(string repoUrl, string channel, string version)
        => $"{repoUrl.TrimEnd('/')}/releases/download/v{version}/releases.{channel}.json";

    /// <summary>
    /// A versão instalada saiu mesmo do ar? Logo depois de uma publicação a lista do GitHub alterna entre a nova e a antiga, e a
    /// antiga parecia uma retirada: o app recém-atualizado baixava a versão anterior. Só um "não existe" do próprio Release vale.
    /// </summary>
    public static async Task<bool> WithdrawnAsync(HttpClient http, string feedUrl)
    {
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Head, feedUrl);
            using var answer = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead);
            return answer.StatusCode == System.Net.HttpStatusCode.NotFound;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }

    /// <summary>Um pacote cheio e o que o Release diz sobre ele.</summary>
    public readonly record struct Asset(string FileName, string? Sha256, string? Sha1, long Size);

    /// <summary>
    /// Acha o pacote **cheio** da versão no feed. É o que permite conferir o download do rollback contra o
    /// que o Release publica — sem isso, a integridade de um pacote aplicado sobre a instalação dependeria
    /// só do TLS do caminho. Pega um download corrompido ou trocado no caminho; quem controla o Release controla os dois.
    /// </summary>
    public static bool TryPickFullAsset(string json, string id, string version, out Asset asset)
    {
        asset = default;
        if (!TryParse(version, out var wanted)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Assets", out var list) || list.ValueKind != JsonValueKind.Array) return false;
            foreach (var a in list.EnumerateArray())
            {
                if (!string.Equals(Str(a, "Type"), "Full", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(Str(a, "PackageId"), id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!TryParse(Str(a, "Version"), out var v) || v != wanted) continue;
                if (Str(a, "FileName") is not { Length: > 0 } name) continue;
                long size = a.TryGetProperty("Size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                asset = new Asset(name, Str(a, "SHA256"), Str(a, "SHA1"), size);
                return true;
            }
        }
        catch (JsonException) { }
        return false;
    }

    /// <summary>O arquivo baixado é exatamente o que o Release publicou? O SHA1 só vale num feed antigo, que não tem SHA256.</summary>
    public static bool Matches(Asset expected, string? sha256, string? sha1)
        => expected.Sha256 is { Length: > 0 } s256 ? string.Equals(s256, sha256, StringComparison.OrdinalIgnoreCase)
        : expected.Sha1 is { Length: > 0 } s1 && string.Equals(s1, sha1, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Os pacotes que saem da pasta do Velopack numa volta de versão: todos, menos o de destino. Ao abrir, ele aplica o mais
    /// novo que achar ali, e o da versão de onde o usuário está saindo continua guardado: a volta se desfaria sozinha.
    /// </summary>
    public static IEnumerable<string> Leftovers(IEnumerable<string> files, string keep)
        => files.Where(f => Path.GetExtension(f).Equals(".nupkg", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(f).Equals(keep, StringComparison.OrdinalIgnoreCase));

    static string? Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
