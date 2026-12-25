using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TzOrbity;

/// <summary>
/// O selo de uma atualização: diz qual é o pacote daquela versão, assinado com uma chave que só quem publica tem. O feed e o
/// pacote vêm do GitHub, então quem tomasse a conta trocaria os dois; sem a chave, não faz um selo. Compilado também em
/// <c>tools/selo</c>, que assina: por isso não depende do resto do app.
/// </summary>
internal static class UpdateSeal
{
    internal const string FileName = "selo.win.json";
    // Separa esta assinatura de qualquer outro uso da mesma chave.
    const string Purpose = "TzOrbity atualizacao 1\n";

    /// <param name="Sha256">Do arquivo publicado.</param>
    /// <param name="Content">Dos arquivos de dentro (ver <see cref="ContentOf"/>).</param>
    internal sealed record Package(string Id, string Version, string FileName, string Sha256, string Content);
    sealed record Sealed(string Pacote, string Assinatura);

    static byte[] Signed(byte[] body) => Encoding.UTF8.GetBytes(Purpose).Concat(body).ToArray();

    internal static string Make(Package package, ECDsa key)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(package);
        return JsonSerializer.Serialize(new Sealed(Convert.ToBase64String(body), Convert.ToBase64String(key.SignData(Signed(body), HashAlgorithmName.SHA256))));
    }

    /// <summary>O pacote selado, ou null se nenhuma das chaves assinou ou se o selo é de outra versão (o de uma antiga não vale para a nova).</summary>
    internal static Package? Open(string? json, IEnumerable<string> keys, string id, string version)
    {
        try
        {
            if (json is null || JsonSerializer.Deserialize<Sealed>(json) is not { Pacote: { } text, Assinatura: { } mark }) return null;
            byte[] body = Convert.FromBase64String(text), signature = Convert.FromBase64String(mark);
            if (!keys.Any(k => Signs(k, body, signature))) return null;
            return JsonSerializer.Deserialize<Package>(body) is { Sha256.Length: 64, Content.Length: 64, FileName.Length: > 0 } p
                && p.Id == id && p.Version == version ? p : null;
        }
        catch (Exception e) when (e is JsonException or FormatException or CryptographicException) { return null; }
    }

    /// <summary>
    /// O resumo do que há dentro do pacote. Numa atualização por delta o Velopack remonta o pacote no PC, com os mesmos arquivos
    /// e outra compactação: o SHA256 do arquivo nunca seria o publicado.
    /// </summary>
    internal static string ContentOf(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/') && entry.Length == 0) continue;
            if (!seen.Add(name)) throw new InvalidDataException("arquivo repetido no pacote: " + name);
            using var data = entry.Open();
            files[name] = Convert.ToHexString(SHA256.HashData(data));
        }
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(files)));
    }

    static bool Signs(string key, byte[] body, byte[] signature)
    {
        using var open = ECDsa.Create();
        open.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
        return open.VerifyData(Signed(body), signature, HashAlgorithmName.SHA256);
    }

    /// <summary>
    /// Antes de o Velopack aplicar sozinho o que achar na pasta: um pacote que o app baixou e não chegou a conferir (fechado no
    /// meio, arquivo preso) sai de lá. false = sobrou um que não deu para tirar, e nada deve ser aplicado.
    /// </summary>
    internal static bool Clean(string folder, string current, IReadOnlyList<string> keys, string lastWithout)
    {
        if (keys.Count == 0 || !Directory.Exists(folder)) return true;
        try
        {
            string saved = Path.Combine(folder, FileName);
            string? json = File.Exists(saved) ? File.ReadAllText(saved) : null;
            foreach (string file in Directory.GetFiles(folder, "*.nupkg"))
            {
                // <id>-<versão>-full.nupkg
                string[] parts = Path.GetFileNameWithoutExtension(file).Split('-');
                string id = parts[0], version = parts.Length > 1 ? parts[1] : "";
                if (version == current || !Needed(version, lastWithout)) continue;
                if (Open(json, keys, id, version) is { } seal && seal.Content == TryContent(file)) continue;
                File.Delete(file);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static string? TryContent(string file)
    {
        try { return ContentOf(file); }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>As versões até a que não tinha chave saíram sem selo. Só para voltar a uma delas ele não é exigido.</summary>
    internal static bool Needed(string version, string lastWithout) =>
        !Version.TryParse(version, out var v) || !Version.TryParse(lastWithout, out var last) || v > last;
}
