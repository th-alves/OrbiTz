using System.Net;
using System.Net.Http.Headers;
using System.Text;
using NAudio.Wave;

namespace TzOrbity;

/// <summary>Por que a IA não atendeu, já em palavras para o balão.</summary>
public sealed class OrbAiException(HttpStatusCode? status, (string Title, string Text) why) : Exception(why.Title)
{
    public HttpStatusCode? Status { get; } = status;
    public (string Title, string Text) Why { get; } = why;
}

/// <summary>
/// A IA opcional do Orb, com a chave do próprio usuário. Só recebe o que ele escreveu para o Orb ou falou logo depois do
/// chamado, e só quando a lista do PC não entendeu. A chave fica cifrada pelo Windows (DPAPI) em orb-ai.bin, fora dos ajustes e dos backups.
/// </summary>
public sealed class OrbAi
{
    public const string FileName = "orb-ai.bin";
    static string KeyFile => Path.Combine(Settings.DataDir, FileName);

    readonly HttpClient _http;
    Dictionary<string, string>? _keys;

    public OrbAi() : this(new HttpClientHandler { AllowAutoRedirect = false }) { }      // redirecionar levaria a chave a outro endereço
    internal OrbAi(HttpMessageHandler handler) =>
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 4 << 20 };

    public static OrbProvider? Provider => OrbBrain.Pick(Settings.Current);
    /// <summary>Escolhida e pronta para responder. A do usuário pode não ter chave (um servidor no próprio PC).</summary>
    public bool Ready => Provider is { } p && (p.Id == "custom" || Key(p).Length > 0);
    /// <summary>Devolve em texto o que ouviu; sem isso, a fala vai direto para o modelo.</summary>
    public bool Hears => Provider is { Voice.Length: > 0 };
    public bool HasKey => Provider is { } p && Key(p).Length > 0;

    // ---------------- Chave ----------------

    // A chave da IA do usuário vale só para o endereço em que foi dada: trocar o endereço não a leva junto.
    internal static string Slot(OrbProvider p) => p.Id == "custom" ? "custom|" + new Uri(p.Url).Authority : p.Id;

    Dictionary<string, string> Keys()
    {
        if (_keys != null) return _keys;
        try
        {
            if (File.Exists(KeyFile))
                return _keys = JsonSerializer.Deserialize<Dictionary<string, string>>(Dpapi.Unprotect(File.ReadAllBytes(KeyFile))) ?? new();
        }
        catch (Exception e) { Log.Write("orb: chave da IA ilegível: " + e.GetType().Name); }
        return _keys = new();
    }

    string Key(OrbProvider p) => Keys().GetValueOrDefault(Slot(p), "");

    /// <summary>Guarda a chave da IA escolhida; vazia apaga.</summary>
    public void SetKey(string key)
    {
        if (Provider is not { } p) return;
        key = new string(key.Where(c => c is > ' ' and < (char)127).ToArray());
        var keys = Keys();
        if (key.Length > 0) keys[Slot(p)] = key; else keys.Remove(Slot(p));
        if (keys.Count == 0) { File.Delete(KeyFile); File.Delete(KeyFile + ".bak"); }
        else AtomicFile.Write(KeyFile, Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(keys)));
    }

    // ---------------- Rede ----------------

    async Task<string> SendAsync(OrbProvider p, HttpMethod method, string path, Func<HttpContent>? content, CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(method, p.Url + path) { Content = content?.Invoke() };
            if (Key(p) is { Length: > 0 } key) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await _http.SendAsync(request, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            // O corpo do erro pode repetir o que foi falado: no registro fica só o código.
            Log.Write($"orb: {p.Name} respondeu {(int)response.StatusCode} em {path}");
            throw new OrbAiException(response.StatusCode, OrbBrain.Explain(response.StatusCode, p));
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !token.IsCancellationRequested)
        {
            Log.Write($"orb: {p.Name} sem resposta ({e.GetType().Name})");
            throw new OrbAiException(null, OrbBrain.Explain(null, p));
        }
    }

    static OrbProvider Need() => Provider ?? throw new OrbAiException(null, ("Nenhuma IA configurada", "Escolha uma em Configurações."));
    static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    /// <summary>A fala em texto; null = esta IA ouve o áudio direto, no <see cref="AskAsync"/>.</summary>
    public async Task<string?> HearAsync(byte[] wav, CancellationToken token)
    {
        var p = Need();
        if (p.Voice.Length == 0) return null;
        string json = await SendAsync(p, HttpMethod.Post, "/audio/transcriptions", () =>
        {
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            return new MultipartFormDataContent { { file, "file", "pedido.wav" }, { new StringContent(p.Voice), "model" }, { new StringContent("pt"), "language" }, { new StringContent(OrbText.Hint), "prompt" } };
        }, token).ConfigureAwait(false);
        string heard = Parse(p, json, root => root.TryGetProperty("text", out var t) ? t.GetString()?.Trim() ?? "" : "");
        return OrbText.Echo(heard) ? "" : OrbText.Own(heard);
    }

    /// <summary>
    /// O que fazer com o pedido. Se ele parece ter várias ações, pergunta de novo até a IA dizer que não falta nenhuma; só
    /// então a ilha começa a agir.
    /// </summary>
    /// <param name="one">Só se quer uma ação: o texto de uma mensagem.</param>
    public async Task<OrbAnswer> AskAsync(string? text, byte[]? wav, IReadOnlyDictionary<string, string> sections, CancellationToken token, bool typed = false, IReadOnlyList<(string Said, string Answer)>? before = null, bool unsure = false, bool one = false)
    {
        var now = DateTime.Now;
        Task<OrbAnswer> Once(IReadOnlyList<OrbAnswer>? steps) => SendAskAsync(p => OrbBrain.AskBody(p, text, wav, sections.Keys.ToList(), now, typed, before, unsure, steps), sections, token);
        var answer = await Once(null).ConfigureAwait(false);
        if (one || text == null || answer.Commands.Count == 0 || !OrbBrain.Several(text)) return answer;
        var steps = new List<OrbAnswer> { answer };
        var commands = answer.Commands.ToList();
        while (commands.Count < OrbBrain.MostActions)
        {
            OrbAnswer next;
            // O que ela já entendeu vale, mas a pessoa fica sabendo.
            try { next = await Once(steps).ConfigureAwait(false); }
            catch (OrbAiException) { return answer with { Commands = commands, Cut = true }; }
            var fresh = next.Commands.Where(c => OrbBrain.Fresh(c, commands)).ToList();
            if (fresh.Count == 0) return answer with { Commands = commands, More = next.Calls.Count > 0 || next.Text == OrbBrain.NotMine ? "" : next.Text };
            commands.AddRange(fresh);
            steps.Add(next);
        }
        return answer with { Commands = commands.Take(OrbBrain.MostActions).ToList() };
    }

    async Task<OrbAnswer> SendAskAsync(Func<OrbProvider, string> ask, IReadOnlyDictionary<string, string> sections, CancellationToken token)
    {
        var p = Need();
        string body = ask(p), json;
        try { json = await SendAsync(p, HttpMethod.Post, "/chat/completions", () => Json(body), token).ConfigureAwait(false); }
        // 400 aqui costuma ser uma chamada de ferramenta mal escrita pelo modelo: a segunda tentativa resolve.
        catch (OrbAiException e) when (e.Status == HttpStatusCode.BadRequest)
        {
            json = await SendAsync(p, HttpMethod.Post, "/chat/completions", () => Json(body), token).ConfigureAwait(false);
        }
        try { return OrbBrain.Read(json, sections); }
        catch (JsonException) { throw new OrbAiException(null, ("A IA não respondeu direito", "Tente de novo.")); }
    }

    /// <summary>Pesquisa na web; null = esta IA não pesquisa. O que vem da web só vira texto no balão, nunca ação.</summary>
    public async Task<string?> SearchAsync(string question, CancellationToken token)
    {
        var p = Need();
        if (p.Finder.Length == 0) return null;
        string json = await SendAsync(p, HttpMethod.Post, "/chat/completions", () => Json(OrbBrain.SearchBody(p, question, DateTime.Now)), token).ConfigureAwait(false);
        try { return OrbBrain.Read(json, new Dictionary<string, string>()).Text; }
        catch (JsonException) { return ""; }
    }

    /// <summary>Confere a chave sem gastar pedidos: só pede a lista de modelos.</summary>
    public async Task<string> TestAsync()
    {
        try
        {
            var p = Need();
            await SendAsync(p, HttpMethod.Get, "/models", null, CancellationToken.None).ConfigureAwait(false);
            return $"{p.Name} respondeu. O Orb já pode usar.";
        }
        // O Gemini responde 400, e não 401, a uma chave errada.
        catch (OrbAiException e) when (e.Status == HttpStatusCode.BadRequest) { return "A chave da IA não foi aceita. Confira se copiou inteira."; }
        catch (OrbAiException e) { return e.Why.Title + ". " + e.Why.Text; }
    }

    static T Parse<T>(OrbProvider p, string json, Func<JsonElement, T> read)
    {
        try { using var doc = JsonDocument.Parse(json); return read(doc.RootElement); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new OrbAiException(null, ("A IA não respondeu direito", "Tente de novo.")); }
    }
}

/// <summary>
/// Grava um pedido na memória, do chamado até a pessoa parar de falar, para a IA. Nunca vai para o disco.
/// </summary>
internal sealed class VoiceClip
{
    const int Rate = 16000, Lead = 400, Tail = 300;      // o que se guarda antes da primeira palavra e depois da última, em ms
    readonly MemoryStream _pcm = new();
    readonly SpeechGate _gate;
    readonly Action _started;
    readonly Action<byte[]> _done;
    readonly object _sync = new();
    WaveInEvent? _in;
    bool _stopped, _told;
    /// <summary>O microfone não abriu: esta fala não vai chegar.</summary>
    public volatile bool Failed;

    public VoiceClip(Action started, Action<byte[]> done, int longest = SpeechGate.Longest)
    {
        _gate = new(longest);
        _started = started; _done = done;
        // Abrir o microfone pode demorar: fora da interface.
        _ = Task.Run(() =>
        {
            try
            {
                var mic = new WaveInEvent { DeviceNumber = -1, WaveFormat = new WaveFormat(Rate, 16, 1), BufferMilliseconds = 50 };
                mic.DataAvailable += OnData;
                mic.RecordingStopped += (_, _) => mic.Dispose();
                lock (_sync)
                {
                    if (_stopped) { mic.Dispose(); return; }
                    _in = mic;
                    mic.StartRecording();
                }
            }
            catch (Exception e) { Failed = true; Log.Write("orb: gravação do pedido: " + e.Message); }
        });
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        bool begin = false;
        byte[]? wav = null;
        lock (_sync)
        {
            if (_stopped) return;
            var chunk = e.Buffer.AsSpan(0, e.BytesRecorded);
            _pcm.Write(chunk);
            _gate.Push(SpeechGate.Level(chunk), chunk.Length * 1000 / (Rate * 2));
            if (!_gate.Started)
            {
                // Antes da fala guarda só um instante, para não cortar a primeira sílaba.
                int keep = Rate * 2 * (Lead + SpeechGate.Speech) / 1000;
                if (_pcm.Length > keep * 2)
                {
                    var tail = _pcm.GetBuffer().AsSpan((int)_pcm.Length - keep, keep).ToArray();
                    _pcm.SetLength(0);
                    _pcm.Write(tail);
                }
            }
            else if (!_told) _told = begin = true;
            // Sem o silêncio do fim: nele, quem transcreve às vezes inventa uma frase.
            if (_gate.Ended) wav = SpeechGate.Wav(_pcm.GetBuffer().AsSpan(0, (int)_pcm.Length - Rate * 2 / 1000 * Math.Max(0, _gate.Quiet - Tail)), Rate);
        }
        if (begin) _started();
        if (wav != null) { Stop(); _done(wav); }
    }

    public void Stop()
    {
        WaveInEvent? mic;
        lock (_sync)
        {
            if (_stopped) return;
            _stopped = true;
            mic = _in;
            _in = null;
            _pcm.SetLength(0);
        }
        try { mic?.StopRecording(); } catch (Exception e) { Log.Write("orb: gravação do pedido: " + e.Message); }
    }
}
