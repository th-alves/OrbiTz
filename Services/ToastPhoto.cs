using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace TzOrbity;

/// <summary>
/// A foto de quem escreveu no WhatsApp. O leitor de avisos do Windows só entrega os textos; o aviso inteiro, com o endereço da
/// foto, fica no banco local de avisos do próprio Windows, sob o mesmo número. A ilha abre esse banco só para leitura, busca só
/// o aviso que acabou de chegar e baixa a mesma imagem que o Windows baixaria para mostrá-lo. Nada vai para o disco.
/// O formato do banco não é documentado: qualquer surpresa vira "sem foto", e o balão fica com as iniciais.
/// </summary>
internal static class ToastPhoto
{
    const int MaxBytes = 1 << 20, Kept = 24;
#pragma warning disable CA5399 // consultar a revogação atrasaria o balão, e isto é só a foto dele
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = MaxBytes };
#pragma warning restore CA5399
    static readonly Dictionary<string, ImageSource> Recent = new();      // quem escreve várias vezes não baixa de novo

    public static Task<ImageSource?> LoadAsync(uint id) => Task.Run(async () =>
    {
        try
        {
            string? xml = Payload(id);
            if (xml == null) { await Task.Delay(400); xml = Payload(id); }   // o aviso pode ser lido antes de o banco terminar de gravar
            if (Address(xml) is not { } address) return null;
            lock (Recent) if (Recent.TryGetValue(address.AbsoluteUri, out var known)) return known;
            var image = Decode(await Http.GetByteArrayAsync(address));
            lock (Recent)
            {
                if (Recent.Count >= Kept) Recent.Clear();
                Recent[address.AbsoluteUri] = image;
            }
            return image;
        }
        catch (Exception e) { Log.Write($"foto do WhatsApp: não veio ({e.GetType().Name})"); return null; }     // o endereço não vai para o log
    });

    /// <summary>O endereço da foto no aviso; null = sem foto, ou de um lugar que não é o WhatsApp.</summary>
    internal static Uri? Address(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try
        {
            string? src = XDocument.Parse(xml.Trim('\0', '\uFEFF', ' ')).Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "image" && string.Equals((string?)e.Attribute("placement"), "appLogoOverride", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("src")?.Value;
            return Uri.TryCreate(src, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0
                && uri.Host.EndsWith(".whatsapp.net", StringComparison.OrdinalIgnoreCase) ? uri : null;
        }
        catch (System.Xml.XmlException) { return null; }
    }

    internal static ImageSource Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.DecodePixelWidth = 96;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    // ---------------- Banco de avisos ----------------

    static string Database => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");

    static string? Payload(uint id) => Payload(Database, id);

    internal static string? Payload(string path, uint id)
    {
        if (!File.Exists(path)) return null;
        IntPtr db = IntPtr.Zero, query = IntPtr.Zero;
        try
        {
            if (sqlite3_open_v2(Utf8(path), out db, ReadOnly, IntPtr.Zero) != 0) return null;
            sqlite3_busy_timeout(db, 300);
            const string sql = "select n.Payload from Notification n join NotificationHandler h on h.RecordId = n.HandlerId "
                + "where n.Id = ? and n.Type = 'toast' and h.PrimaryId like '5319275A.WhatsAppDesktop%' limit 1";
            if (sqlite3_prepare_v2(db, Utf8(sql), -1, out query, IntPtr.Zero) != 0 || sqlite3_bind_int64(query, 1, id) != 0
                || sqlite3_step(query) != Row) return null;
            var data = sqlite3_column_blob(query, 0);
            int size = sqlite3_column_bytes(query, 0);
            if (data == IntPtr.Zero || size is <= 0 or > MaxBytes) return null;
            var bytes = new byte[size];
            Marshal.Copy(data, bytes, 0, size);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            if (query != IntPtr.Zero) sqlite3_finalize(query);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
    }

    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    // O SQLite que vem com o Windows 10 e 11.
    const string Sqlite = "winsqlite3.dll";
    const int ReadOnly = 1, Row = 100;
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr query, IntPtr tail);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_bind_int64(IntPtr query, int index, long value);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_step(IntPtr query);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr sqlite3_column_blob(IntPtr query, int column);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_column_bytes(IntPtr query, int column);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_finalize(IntPtr query);
    [DllImport(Sqlite), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int sqlite3_close(IntPtr db);
}
