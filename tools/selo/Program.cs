using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TzOrbity;

// dotnet run --project tools/selo -- nova-chave <pasta da reserva>     cria as duas chaves e escreve Core/UpdateKeys.cs
// dotnet run --project tools/selo -- assinar <versão> [reserva.pem]    escreve releases/selo.win.json
const string KeyName = "TzOrbity - atualizacoes", Id = "TzIsland";
string root = Directory.GetCurrentDirectory(), keysFile = Path.Combine(root, "Core", "UpdateKeys.cs");
Console.OutputEncoding = Encoding.UTF8;
try
{
    if (!File.Exists(keysFile)) throw new InvalidOperationException("rode na pasta do projeto.");
    switch (args)
    {
        case ["nova-chave", var folder]: NewKeys(folder); return 0;
        case ["assinar", var version]: Sign(version, null); return 0;
        case ["assinar", var version, var pem]: Sign(version, pem); return 0;
        default: Console.WriteLine("Uso: nova-chave <pasta da reserva> | assinar <versão> [reserva.pem]"); return 2;
    }
}
catch (Exception e) when (e is InvalidOperationException or IOException or CryptographicException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("ERRO: " + e.Message);
    return 1;
}

void NewKeys(string folder)
{
    // Trocar as chaves deixaria de fora quem já tem o app: só as antigas valem para ele.
    if (UpdateKeys.All.Length > 0 || CngKey.Exists(KeyName)) throw new InvalidOperationException("já existe uma chave. Nada foi mudado.");
    if (!Directory.Exists(folder)) throw new InvalidOperationException("a pasta da reserva não existe: " + folder);
    string backup = Path.Combine(folder, "tzorbity-chave-reserva.pem");
    if (File.Exists(backup)) throw new InvalidOperationException("já existe " + backup);
    var current = Regex.Match(File.ReadAllText(Path.Combine(root, "TzOrbity.csproj")), @"<Version>(\d+\.\d+\.\d+)</Version>").Groups[1].Value;
    if (current.Length == 0) throw new InvalidOperationException("versão não encontrada no TzOrbity.csproj");

    string password = Ask("Crie uma senha para a chave reserva (12 letras ou mais): ");
    if (password.Length < 12) throw new InvalidOperationException("senha curta demais.");
    if (Ask("Repita a senha: ") != password) throw new InvalidOperationException("as senhas são diferentes.");

    using var spare = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var how = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000);
    File.WriteAllText(backup, spare.ExportEncryptedPkcs8PrivateKeyPem(password, how));
    using (var test = ECDsa.Create()) test.ImportFromEncryptedPem(File.ReadAllText(backup), password);

    // A do dia a dia fica guardada pelo Windows nesta conta, e nem ele a entrega de volta: só assina.
    using var key = CngKey.Create(CngAlgorithm.ECDsaP256, KeyName, new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.None });
    using var daily = new ECDsaCng(key);
    string text = File.ReadAllText(keysFile);
    string both = string.Join(", ", new ECDsa[] { daily, spare }.Select(k => $"\"{Convert.ToBase64String(k.ExportSubjectPublicKeyInfo())}\""));
    text = text.Replace("All = { };", $"All = {{ {both} }};").Replace("LastWithout = \"\";", $"LastWithout = \"{current}\";");
    if (!text.Contains(both)) throw new InvalidOperationException("Core/UpdateKeys.cs mudou de forma: escreva as chaves à mão: " + both);
    File.WriteAllText(keysFile, text);
    Console.WriteLine($"Pronto. Toda versão depois da {current} precisa do selo.\nReserva: {backup}\nGuarde esse arquivo fora deste PC e a senha em outro lugar. Sem as duas chaves, quem já tem o app nunca mais atualiza.");
}

void Sign(string version, string? pem)
{
    string package = $"{Id}-{version}-full.nupkg", path = Path.Combine(root, "releases", package), seal = Path.Combine(root, "releases", UpdateSeal.FileName);
    if (!File.Exists(path)) throw new InvalidOperationException("falta " + path);
    using ECDsa key = pem == null ? Daily() : Spare(pem);
    string hash;
    using (var file = File.OpenRead(path)) hash = Convert.ToHexString(SHA256.HashData(file));
    string json = UpdateSeal.Make(new(Id, version, package, hash, UpdateSeal.ContentOf(path)), key);
    if (UpdateSeal.Open(json, UpdateKeys.All, Id, version) == null) throw new InvalidOperationException("esta chave não é nenhuma das que o app conhece.");
    File.WriteAllText(seal, json);
    Console.WriteLine($"selo da {version}: {hash}");
}

ECDsa Daily() => CngKey.Exists(KeyName) ? new ECDsaCng(CngKey.Open(KeyName))
    : throw new InvalidOperationException("a chave não está nesta conta do Windows. Use a reserva: assinar <versão> <reserva.pem>");

ECDsa Spare(string file)
{
    var key = ECDsa.Create();
    key.ImportFromEncryptedPem(File.ReadAllText(file), Ask("Senha da chave reserva: "));
    return key;
}

static string Ask(string what)
{
    Console.Write(what);
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var typed = new StringBuilder();
    while (Console.ReadKey(true) is var k && k.Key != ConsoleKey.Enter)
        if (k.Key == ConsoleKey.Backspace) { if (typed.Length > 0) typed.Length--; }
        else if (!char.IsControl(k.KeyChar)) typed.Append(k.KeyChar);
    Console.WriteLine();
    return typed.ToString();
}
