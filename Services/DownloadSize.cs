using System.Text;
using System.Text.Json;

namespace TzOrbity;

/// <summary>
/// O tamanho final de um download em andamento. A pasta só mostra o que já chegou; quem sabe o total é o navegador, que o anota no
/// perfil dele assim que o download começa. A ilha lê só essa anotação, só do arquivo que ela já viu na pasta, e só o número:
/// Firefox e parentes em <c>downloads.json</c>; Chrome e parentes no registro de downloads em andamento (<c>shared_proto_db</c>).
/// Os formatos não são documentados para terceiros: qualquer surpresa vira "não sei", e a ilha mostra o andamento sem número.
/// </summary>
internal static class DownloadSize
{
    const int MaxLog = 8 << 20;
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static readonly string[] Chromium =
    {
        Path.Combine(Local, @"Google\Chrome\User Data"), Path.Combine(Local, @"Microsoft\Edge\User Data"), Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"),
        Path.Combine(Local, @"Vivaldi\User Data"), Path.Combine(Local, @"Chromium\User Data"), Path.Combine(Roaming, "Opera Software")
    };
    static readonly string[] Gecko =
    {
        Path.Combine(Roaming, @"Mozilla\Firefox\Profiles"), Path.Combine(Roaming, @"zen\Profiles"), Path.Combine(Roaming, @"librewolf\Profiles"),
        Path.Combine(Roaming, @"Waterfox\Profiles"), Path.Combine(Roaming, @"Floorp\Profiles")
    };

    /// <summary>Total em bytes do arquivo temporário <paramref name="temp"/>; null = o navegador não disse.</summary>
    public static long? Of(string temp) => Of(temp, Chromium, Gecko);

    internal static long? Of(string temp, IEnumerable<string> chromium, IEnumerable<string> gecko)
    {
        bool part = temp.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
        foreach (string root in part ? gecko : chromium)
            foreach (string profile in Folders(root))
                try
                {
                    if (part)
                    {
                        if (Read(Path.Combine(profile, "downloads.json"), MaxLog) is { } json && FromJson(json, temp) is { } total) return total;
                        continue;
                    }
                    string notes = Path.Combine(profile, "shared_proto_db");
                    if (!Directory.Exists(notes)) continue;
                    foreach (string log in Directory.EnumerateFiles(notes, "*.log"))
                        if (Read(log, MaxLog) is { } bytes && FromLog(bytes, temp) is { } size) return size;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { }
        return null;
    }

    static IEnumerable<string> Folders(string root)
    {
        try { return Directory.Exists(root) ? Directory.GetDirectories(root) : Array.Empty<string>(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>O navegador está escrevendo no arquivo: abre sem impedir nada a ele.</summary>
    static byte[]? Read(string path, int most)
    {
        if (!File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length is 0 || file.Length > most) return null;
        var bytes = new byte[file.Length];
        int got = file.ReadAtLeast(bytes, bytes.Length, false);
        return got == bytes.Length ? bytes : bytes[..got];
    }

    internal static long? FromJson(byte[] json, string temp)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        foreach (var one in list.EnumerateArray())
            if (one.ValueKind == JsonValueKind.Object && one.TryGetProperty("target", out var target) && target.ValueKind == JsonValueKind.Object
                && target.TryGetProperty("partFilePath", out var at) && at.ValueKind == JsonValueKind.String && string.Equals(at.GetString(), temp, StringComparison.OrdinalIgnoreCase)
                && one.TryGetProperty("totalBytes", out var total) && total.ValueKind == JsonValueKind.Number && total.TryGetInt64(out long size) && size > 0) return size;
        return null;
    }

    // ---------------- Registro do Chrome (LevelDB) ----------------

    /// <summary>
    /// O arquivo é uma fila de blocos de 32 KB com pedaços de registros; cada registro é um lote de pares chave e valor, e o valor
    /// de um download é um protobuf. Vale a última anotação do arquivo pedido.
    /// </summary>
    internal static long? FromLog(byte[] log, string temp)
    {
        if (log.AsSpan().IndexOf(Encoding.Unicode.GetBytes(Path.GetFileName(temp))) < 0 && !Split(log)) return null;
        long? found = null;
        foreach (var batch in Batches(log))
            try { if (InBatch(batch, temp) is { } size) found = size; }
            catch (InvalidDataException) { }      // um registro pela metade não esconde os outros
        return found;
    }

    /// <summary>Com mais de um bloco, o nome pode estar partido entre dois.</summary>
    static bool Split(byte[] log) => log.Length > Block;
    const int Block = 32768;

    static IEnumerable<byte[]> Batches(byte[] log)
    {
        var open = new MemoryStream();
        for (int p = 0; p + 7 <= log.Length;)
        {
            int left = Block - p % Block;
            if (left < 7) { p += left; continue; }
            int size = log[p + 4] | log[p + 5] << 8, kind = log[p + 6];
            if (kind is < 1 or > 4 || size > left - 7 || p + 7 + size > log.Length) yield break;
            if (kind is 1 or 2) open.SetLength(0);
            open.Write(log, p + 7, size);
            p += 7 + size;
            if (kind is 1 or 4) yield return open.ToArray();
        }
    }

    static long? InBatch(byte[] batch, string temp)
    {
        long? found = null;
        for (int p = 12; p < batch.Length;)
        {
            byte kind = batch[p++];
            var key = Slice(batch, ref p);
            if (kind == 0) continue;
            if (kind != 1) throw new InvalidDataException();
            var value = Slice(batch, ref p);
            if (key.Span.IndexOf("_download,"u8) < 0) continue;
            // DownloadDBEntry.download_info (1) → DownloadInfo.in_progress_info (4) → total_bytes (10) e current_path (13).
            if (Field(value, 1).Data is { Length: > 0 } info && Field(info, 4).Data is { Length: > 0 } now
                && string.Equals(PathOf(Field(now, 13).Data), temp, StringComparison.OrdinalIgnoreCase) && Field(now, 10).Number is > 0 and var total) found = total;
        }
        return found;
    }

    static ulong Varint(ReadOnlySpan<byte> data, ref int p)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (p >= data.Length) throw new InvalidDataException();
            byte b = data[p++];
            value |= (ulong)(b & 127) << shift;
            if (b < 128) return value;
        }
        throw new InvalidDataException();
    }

    static ReadOnlyMemory<byte> Slice(ReadOnlyMemory<byte> data, ref int p)
    {
        ulong size = Varint(data.Span, ref p);
        if (size > (ulong)(data.Length - p)) throw new InvalidDataException();
        p += (int)size;
        return data.Slice(p - (int)size, (int)size);
    }

    static (long Number, ReadOnlyMemory<byte> Data) Field(ReadOnlyMemory<byte> message, int wanted)
    {
        for (int p = 0; p < message.Length;)
        {
            ulong tag = Varint(message.Span, ref p);
            long number = 0;
            ReadOnlyMemory<byte> data = default;
            switch (tag & 7)
            {
                case 0: number = unchecked((long)Varint(message.Span, ref p)); break;
                case 1: p += 8; break;
                case 2: data = Slice(message, ref p); break;
                case 5: p += 4; break;
                default: throw new InvalidDataException();
            }
            if ((int)(tag >> 3) == wanted) return (number, data);
        }
        return default;
    }

    /// <summary>Caminho guardado pelo Chrome: tamanho do bloco, quantidade de letras e as letras em UTF-16.</summary>
    static string PathOf(ReadOnlyMemory<byte> pickle)
    {
        if (pickle.Length < 8) return "";
        int letters = BitConverter.ToInt32(pickle.Span[4..8]);
        return letters is > 0 and < 32768 && 8 + letters * 2 <= pickle.Length ? Encoding.Unicode.GetString(pickle.Span.Slice(8, letters * 2)) : "";
    }
}
