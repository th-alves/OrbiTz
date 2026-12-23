using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;
using Windows.Media.SpeechRecognition;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Storage.Streams;

namespace OrbiTz;

/// <summary>Serializa operações nativas e cancela a intenção anterior antes de esperar pelo dispositivo.</summary>
internal sealed class CaptureRequests
{
    readonly object _sync = new();
    CancellationTokenSource _request = new();
    bool _wanted, _closed;
    public SemaphoreSlim Gate { get; } = new(1, 1);
    public bool Wanted { get { lock (_sync) return _wanted; } }

    public CancellationToken Request(bool wanted, bool close = false)
    {
        CancellationTokenSource old;
        CancellationToken token;
        lock (_sync)
        {
            if (_closed) return new CancellationToken(true);
            _closed |= close;
            _wanted = wanted;
            old = _request;
            _request = new CancellationTokenSource();
            token = _request.Token;
        }
        // Cancela fora da trava: a operação WinRT pode chamar callbacks durante Cancel().
        try { old.Cancel(); } catch (Exception e) { Log.Write(e); }
        finally { old.Dispose(); }
        return token;
    }

    public bool Current(CancellationToken token)
    {
        lock (_sync) return token == _request.Token && !token.IsCancellationRequested;
    }

    public void Failed(CancellationToken token)
    {
        lock (_sync) if (token == _request.Token) _wanted = false;
    }

    // InitializeAsync da câmera precisa começar no STA. As esperas nativas seguintes não dependem
    // do Dispatcher, que pode estar bloqueado aguardando o desligamento dos serviços.
    public static async Task<T> OnUiAsync<T>(Func<T> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ui = Application.Current?.Dispatcher ?? throw new InvalidOperationException("Interface indisponível.");
        if (ui.CheckAccess()) return action();
        return await ui.InvokeAsync(action, DispatcherPriority.Normal, token).Task.ConfigureAwait(false);
    }

    public static void Notify(Action action)
    {
        var ui = Application.Current?.Dispatcher;
        if (ui == null || ui.HasShutdownStarted) return;
        void Publish() { try { action(); } catch (Exception e) { Log.Write(e); } }
        if (ui.CheckAccess()) Publish();
        else try { _ = ui.InvokeAsync(Publish); } catch (Exception e) { Log.Write(e); }
    }

    public static async Task StopNativeAsync(Func<CancellationToken, Task> stop)
    {
        // Libera o dispositivo mesmo quando o driver não confirma o Stop dentro do prazo do app.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var task = stop(deadline.Token);
        try { await task.WaitAsync(deadline.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            Log.Write("Captura: prazo de desligamento do dispositivo excedido.");
            _ = task.ContinueWith(t => Log.Write(t.Exception!), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}

/// <summary>
/// Mirror: a câmera só é aberta quando o usuário liga o espelho e é liberada ao desligar/sair da tela.
/// Nada é gravado, salvo em disco ou transmitido — os quadros existem apenas na memória para exibição.
/// </summary>
public sealed class CameraService
{
    MediaCapture? _cap;
    volatile MediaFrameReader? _reader;
    readonly CaptureRequests _requests = new();
    readonly object _frameGate = new();
    FrameBuffer? _frameBuffer;
    int _pending;
    string? _deviceId;
    string? _requestedDeviceId;
    CameraFormat? _activeFormat;
    public bool IsOn { get; private set; }
    public bool Requested => _requests.Wanted;
    public WriteableBitmap? Frame { get; private set; }
    /// <summary>Formatos de prévia que o dispositivo oferece (resolução × taxa), do maior para o menor.</summary>
    public IReadOnlyList<CameraFormat> Formats { get; private set; } = Array.Empty<CameraFormat>();
    /// <summary>Formato pedido; null = automático (o que o Windows escolher).</summary>
    public CameraFormat? Format { get => _format as CameraFormat?; private set => _format = value; }
    volatile object? _format;      // numa referência só: é escrito fora da thread da UI, que o lê
    public event Action? FrameUpdated;
    public event Action? StateChanged;

    public async Task<List<(string Id, string Name)>> ListAsync()
    {
        try
        {
            var d = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
            return d.Select(x => (x.Id, x.Name)).ToList();
        }
        catch (Exception e) { Log.Write(e); return new(); }
    }

    /// <summary>Um formato de prévia da câmera (o que o Windows oferece em MediaStreamProperties).</summary>
    public readonly record struct CameraFormat(uint Width, uint Height, double Fps)
    {
        public string Label => Fps > 0 ? $"{Width}×{Height} · {Fps:0} fps" : $"{Width}×{Height}";
        public override string ToString() => Label;
    }

    /// <returns>null se abriu; senão a mensagem de erro para exibir.</returns>
    public Task<string?> StartAsync(string? deviceId)
    {
        _requestedDeviceId = deviceId;
        return StartRequestedAsync(deviceId, Format);
    }

    async Task<string?> StartRequestedAsync(string? deviceId, CameraFormat? format)
    {
        var token = _requests.Request(true);
        NotifyState();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }
        try
        {
            token.ThrowIfCancellationRequested();
            if (IsOn && _deviceId == deviceId && _activeFormat == format) return null;
            await StopCoreAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            _deviceId = deviceId;
            var (cap, src, applied, notice) = await OpenAsync(deviceId, format, token).ConfigureAwait(false);
            _cap = cap;
            token.ThrowIfCancellationRequested();
            Formats = List(src);
            _reader = await cap.CreateFrameReaderAsync(src, MediaEncodingSubtypes.Bgra8).AsTask(token).ConfigureAwait(false);
            _reader.FrameArrived += OnFrame;
            var st = await _reader.StartAsync().AsTask(token).ConfigureAwait(false);
            if (st != MediaFrameReaderStartStatus.Success) throw new InvalidOperationException("Não foi possível iniciar a câmera (" + st + ").");
            token.ThrowIfCancellationRequested();
            // A lista mostra o que está valendo, não um pedido que a câmera recusou.
            _activeFormat = applied;
            if (_requests.Current(token)) Format = applied;
            IsOn = true;
            return notice;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await StopCoreAsync().ConfigureAwait(false);
            return null;
        }
        catch (Exception e)
        {
            if (e is not UnauthorizedAccessException) Log.Write(e);
            _requests.Failed(token);
            await StopCoreAsync().ConfigureAwait(false);
            if (!_requests.Current(token)) return null;
            return e is UnauthorizedAccessException
                ? "Acesso negado. Habilite a câmera para apps de desktop em Configurações do Windows > Privacidade > Câmera."
                : e.Message;
        }
        finally { _requests.Gate.Release(); NotifyState(); }
    }

    void NotifyState() => CaptureRequests.Notify(() => StateChanged?.Invoke());

    static MediaFrameSource Color(MediaCapture cap) =>
        cap.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color)
        ?? throw new InvalidOperationException("A câmera não oferece vídeo em cores.");

    static async Task<MediaCapture> InitializeAsync(string? deviceId, bool exclusive, CancellationToken token)
    {
        var cfg = new MediaCaptureInitializationSettings
        {
            StreamingCaptureMode = StreamingCaptureMode.Video,
            SharingMode = exclusive ? MediaCaptureSharingMode.ExclusiveControl : MediaCaptureSharingMode.SharedReadOnly,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu
        };
        if (!string.IsNullOrEmpty(deviceId)) cfg.VideoDeviceId = deviceId;
        MediaCapture? cap = null;
        try
        {
            var initialize = await CaptureRequests.OnUiAsync(() =>
            {
                cap = new MediaCapture();
                return cap.InitializeAsync(cfg).AsTask(token);
            }, token).ConfigureAwait(false);
            await initialize.ConfigureAwait(false);
            return cap!;
        }
        catch { cap?.Dispose(); throw; }
    }

    /// <summary>
    /// Abre a câmera. No modo compartilhado o Windows recusa trocar a resolução, então só um formato escolhido a reserva
    /// para o OrbiTz; se outro programa já a usa, ela abre compartilhada no formato em que estiver e o aviso explica.
    /// </summary>
    static async Task<(MediaCapture Cap, MediaFrameSource Source, CameraFormat? Applied, string? Notice)> OpenAsync(
        string? deviceId, CameraFormat? want, CancellationToken token)
    {
        string? notice = null;
        if (want is { } format)
        {
            MediaCapture? own = null;
            try
            {
                own = await InitializeAsync(deviceId, true, token).ConfigureAwait(false);
                var source = Color(own);
                var offers = source.SupportedFormats.ToList();
                int at = Match(offers.Select(Describe).ToList(), format);
                if (at >= 0)
                {
                    await source.SetFormatAsync(offers[at]).AsTask(token).ConfigureAwait(false);
                    var done = own;
                    own = null;
                    return (done, source, format, null);
                }
                notice = Refused(0);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                Log.Write(e);
                notice = Refused(e.HResult);
            }
            finally { own?.Dispose(); }
        }
        var cap = await InitializeAsync(deviceId, false, token).ConfigureAwait(false);
        try { return (cap, Color(cap), null, notice); }
        catch { cap.Dispose(); throw; }
    }

    /// <summary>Por que a resolução não mudou: 0x80070020, 0x800700AA e 0xC00D3EA2/A3 são a câmera em uso por outro programa.</summary>
    internal static string Refused(int code) => unchecked((uint)code) is 0x80070020 or 0x800700AA or 0xC00D3EA2 or 0xC00D3EA3
        ? "Outro programa está usando a câmera. Feche-o e escolha a resolução de novo."
        : "A câmera não aceitou essa resolução.";

    static (CameraFormat Format, string Kind) Describe(MediaFrameFormat f) => (new CameraFormat(f.VideoFormat.Width, f.VideoFormat.Height,
        f.FrameRate.Denominator > 0 ? Math.Round(f.FrameRate.Numerator / (double)f.FrameRate.Denominator) : 0), f.Subtype ?? "");

    /// <summary>Vídeo já comprimido em H.264/HEVC não vira quadro na tela por este caminho.</summary>
    static bool Shows(string kind) => !kind.StartsWith("H26", StringComparison.OrdinalIgnoreCase) && !kind.StartsWith("HEVC", StringComparison.OrdinalIgnoreCase);

    /// <summary>Oferta da câmera para o formato pedido: mesmo tamanho, a taxa mais próxima e, no empate, sem compressão. -1 = não há.</summary>
    internal static int Match(IReadOnlyList<(CameraFormat Format, string Kind)> offers, CameraFormat want)
    {
        int best = -1;
        double bestGap = double.MaxValue;
        for (int i = 0; i < offers.Count; i++)
        {
            var (f, kind) = offers[i];
            if (f.Width != want.Width || f.Height != want.Height || !Shows(kind)) continue;
            double gap = (want.Fps <= 0 || f.Fps <= 0 ? 0 : Math.Abs(f.Fps - want.Fps)) + (kind.Equals("MJPG", StringComparison.OrdinalIgnoreCase) ? .1 : 0);
            if (gap < 1.5 && gap < bestGap) { best = i; bestGap = gap; }
        }
        return best;
    }

    /// <summary>Resoluções e taxas da própria fonte que a prévia lê, da maior para a menor.</summary>
    static IReadOnlyList<CameraFormat> List(MediaFrameSource source)
    {
        try
        {
            return source.SupportedFormats.Select(Describe).Where(o => o.Format.Width > 0 && o.Format.Height > 0 && Shows(o.Kind))
                .Select(o => o.Format).Distinct()
                .OrderByDescending(f => (long)f.Width * f.Height).ThenByDescending(f => f.Fps).ToList();
        }
        catch (Exception e) { Log.Write(e); return Array.Empty<CameraFormat>(); }
    }

    /// <summary>Troca resolução/FPS: a câmera é reaberta para o leitor nascer no formato escolhido.</summary>
    public Task<string?> SetFormatAsync(CameraFormat? format)
    {
        Format = format;
        return Requested ? StartRequestedAsync(_requestedDeviceId, format) : Task.FromResult<string?>(null);
    }

    /// <summary>
    /// Harness (--camera): abre a webcam pelo mesmo caminho do Espelho e confere a troca de cada resolução, sem criar leitor
    /// nem ler quadro.
    /// </summary>
    internal static async Task<List<string>> ProbeAsync()
    {
        var none = CancellationToken.None;
        static string Now(MediaFrameSource s) => s.CurrentFormat is { } f ? $"{Describe(f).Format.Label} {f.Subtype}" : "-";
        var lines = new List<string>();
        var (first, source, _, _) = await OpenAsync(null, null, none);
        var formats = List(source);
        lines.Add($"automática: {Now(source)}");
        first.Dispose();
        foreach (var want in formats)
        {
            var (cap, src, applied, notice) = await OpenAsync(null, want, none);
            bool good = applied == want && src.CurrentFormat is { } f && Describe(f).Format == want;
            lines.Add($"{(good ? "ok    " : "FALHOU")} {want.Label}: ficou {Now(src)} {notice}");
            cap.Dispose();
        }
        return lines;
    }

    /// <summary>Harness (--fixture): injeta um quadro sintético sem webcam. Não é usado pelo app.</summary>
    public void FixtureFrame(BitmapSource? frame)
    {
        Frame = frame as WriteableBitmap;
        IsOn = frame != null;
        _ = _requests.Request(frame != null);
        StateChanged?.Invoke();
        FrameUpdated?.Invoke();
    }

    // _pending reserva este buffer até o WritePixels terminar, inclusive em cancelamentos.
    internal sealed class FrameBuffer
    {
        byte[] _pixels = Array.Empty<byte>();
        IBuffer? _target;

        internal byte[] Copy(SoftwareBitmap bitmap)
        {
            int length = checked(bitmap.PixelWidth * bitmap.PixelHeight * 4);
            if (_target == null || _pixels.Length != length)
            {
                var pixels = new byte[length];
                _target = pixels.AsBuffer();
                _pixels = pixels;
            }
            bitmap.CopyToBuffer(_target);
            return _pixels;
        }
    }

    void OnFrame(MediaFrameReader r, MediaFrameArrivedEventArgs a)
    {
        if (!ReferenceEquals(r, _reader) || Interlocked.CompareExchange(ref _pending, 1, 0) != 0) return;
        bool posted = false;
        try
        {
            using var f = r.TryAcquireLatestFrame();
            using var sb = f?.VideoMediaFrame?.SoftwareBitmap;
            if (sb == null) return;
            var bmp = sb;
            using var conv = sb.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || sb.BitmapAlphaMode == BitmapAlphaMode.Straight
                ? SoftwareBitmap.Convert(sb, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied) : null;
            if (conv != null) bmp = conv;
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            FrameBuffer buffer;
            lock (_frameGate)
            {
                if (!ReferenceEquals(r, _reader)) return;
                buffer = _frameBuffer ??= new FrameBuffer();
            }
            var bytes = buffer.Copy(bmp);
            var ui = Application.Current?.Dispatcher;
            if (ui == null || ui.HasShutdownStarted) return;
            var operation = ui.InvokeAsync(() =>
            {
                lock (_frameGate)
                {
                    if (!Requested || !IsOn || !ReferenceEquals(r, _reader)) return;
                    var frame = Frame;
                    if (frame == null || frame.PixelWidth != w || frame.PixelHeight != h)
                        frame = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                    frame.WritePixels(new Int32Rect(0, 0, w, h), bytes, w * 4, 0);
                    Frame = frame;
                }
                FrameUpdated?.Invoke();
            });
            posted = true;
            _ = ReleaseFrameAsync(operation.Task);
        }
        catch (Exception e) { Log.Write(e); }
        finally { if (!posted) Interlocked.Exchange(ref _pending, 0); }
    }

    async Task ReleaseFrameAsync(Task operation)
    {
        try { await operation.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Write(e); }
        finally { Interlocked.Exchange(ref _pending, 0); }
    }

    public Task StopAsync() => StopRequestedAsync(false);
    public Task ShutdownAsync() => StopRequestedAsync(true);

    async Task StopRequestedAsync(bool shutdown)
    {
        var token = _requests.Request(false, shutdown);
        NotifyState();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        try { if (_requests.Current(token)) await StopCoreAsync().ConfigureAwait(false); }
        finally { _requests.Gate.Release(); NotifyState(); }
    }

    async Task StopCoreAsync()
    {
        var reader = _reader;
        var cap = _cap;
        lock (_frameGate) { _reader = null; IsOn = false; Frame = null; _frameBuffer = null; }
        _cap = null;
        Formats = Array.Empty<CameraFormat>();
        try
        {
            if (reader != null)
            {
                try { reader.FrameArrived -= OnFrame; } catch (Exception e) { Log.Write(e); }
                try { await CaptureRequests.StopNativeAsync(token => reader.StopAsync().AsTask(token)).ConfigureAwait(false); }
                catch (Exception e) { Log.Write(e); }
                finally { try { reader.Dispose(); } catch (Exception e) { Log.Write(e); } }
            }
        }
        finally { try { cap?.Dispose(); } catch (Exception e) { Log.Write(e); } }
    }
}

/// <summary>Ditado por voz com o reconhecimento de fala do Windows (idiomas conforme instalados no sistema).</summary>
public sealed class DictationService
{
    sealed class Recognition(SpeechRecognizer recognizer, CancellationToken token)
    {
        public SpeechRecognizer Recognizer { get; } = recognizer;
        public CancellationToken Token { get; } = token;
        public SpeechContinuousRecognitionSession? Session;
        public bool Started;
    }

    readonly CaptureRequests _requests = new();
    volatile Recognition? _recognition;
    public bool Listening { get; private set; }
    public bool Requested => _requests.Wanted;
    public string Text { get; private set; } = "";
    public string Hypothesis { get; private set; } = "";
    public string? Error { get; private set; }
    public DictationFix Fix { get; private set; }
    /// <summary>O Windows está baixando o pacote de fala pedido em <see cref="InstallLanguageAsync"/>.</summary>
    public bool Installing { get; private set; }
    public event Action? Changed;
    /// <summary>Harness (--dictation-error): a página com o aviso, sem tocar no microfone.</summary>
    internal void Fixture((string Message, DictationFix Fix) problem) { (Error, Fix) = problem; Changed?.Invoke(); }
    /// <summary>Harness (--demo): texto de mentira, sem microfone.</summary>
    internal void Fixture(string text, string hypothesis) { Text = text; Hypothesis = hypothesis; Listening = true; _ = _requests.Request(true); }
    public Task StartAsync() => Requested ? Task.CompletedTask : StartRequestedAsync();

    async Task StartRequestedAsync()
    {
        var token = _requests.Request(true);
        string language = Settings.Current.DictationLanguage;
        Error = null; Fix = DictationFix.None;
        NotifyChanged();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        try
        {
            token.ThrowIfCancellationRequested();
            await StopCoreAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            // Perguntar antes evita a exceção do construtor, e outra variante da mesma língua já serve.
            string? spoken = DictationHelp.Pick(language, SpeechRecognizer.SupportedTopicLanguages.Select(l => l.LanguageTag));
            if (spoken == null) { Fail(token, DictationHelp.MissingLanguage(language)); return; }
            var compiling = await CaptureRequests.OnUiAsync(() =>
            {
                var rec = new SpeechRecognizer(new Windows.Globalization.Language(spoken));
                _recognition = new Recognition(rec, token);
                rec.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.Dictation, "dictation"));
                return rec.CompileConstraintsAsync().AsTask(token);
            }, token).ConfigureAwait(false);
            var comp = await compiling.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (comp.Status != SpeechRecognitionResultStatus.Success)
            {
                Log.Write("ditado: preparação terminou em " + comp.Status);
                Fail(token, DictationHelp.Explain(comp.Status, language) ?? ("O reconhecimento de voz não pôde ser preparado. Tente de novo.", DictationFix.None));
                await StopCoreAsync().ConfigureAwait(false);
                return;
            }
            var active = _recognition!;
            active.Session = active.Recognizer.ContinuousRecognitionSession;
            active.Recognizer.HypothesisGenerated += OnHypothesis;
            active.Session.ResultGenerated += OnResult;
            active.Session.Completed += OnCompleted;
            // Mesmo quando Start for cancelado logo após liberar o microfone, StopCore deve tentar parar.
            active.Started = true;
            await active.Session.StartAsync().AsTask(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Listening = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await StopCoreAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.Write(e);
            Fail(token, DictationHelp.Explain(e, language));
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally { _requests.Gate.Release(); NotifyChanged(); }
    }

    void Fail(CancellationToken token, (string Message, DictationFix Fix) problem)
    {
        if (_requests.Current(token)) (Error, Fix) = problem;
        _requests.Failed(token);
    }

    /// <summary>
    /// Pede ao Windows o pacote de fala do idioma escolhido. O download é do próprio Windows (DISM), numa janela que
    /// mostra o andamento, depois que o usuário aceita o pedido de administrador.
    /// </summary>
    public async Task InstallLanguageAsync()
    {
        string language = Settings.Current.DictationLanguage;
        if (Installing || DictationHelp.Capability(language) is not { } capability) return;
        Installing = true;
        NotifyChanged();
        try
        {
            string dism = Path.Combine(Environment.SystemDirectory, "dism.exe");
            var ask = new System.Diagnostics.ProcessStartInfo(dism, $"/Online /Add-Capability /CapabilityName:{capability}") { UseShellExecute = true, Verb = "runas" };
            // Fora da thread da ilha: a chamada só volta quando o usuário responde ao pedido de administrador.
            using var setup = await Task.Run(() => System.Diagnostics.Process.Start(ask)).ConfigureAwait(false);
            if (setup == null) return;
            await setup.WaitForExitAsync().ConfigureAwait(false);
            Log.Write($"ditado: instalação de {capability} terminou com {setup.ExitCode}");
            (Error, Fix) = setup.ExitCode switch
            {
                0 => ((string?)null, DictationFix.None),
                3010 => ("Pacote de fala instalado. Reinicie o computador para usar o ditado.", DictationFix.None),
                _ => ("O Windows não conseguiu baixar o pacote de fala. Confira a internet e tente de novo.", DictationFix.InstallLanguage)
            };
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }     // recusou o pedido de administrador
        catch (Exception e)
        {
            Log.Write(e);
            (Error, Fix) = ("Não foi possível iniciar a instalação do pacote de fala.", DictationFix.InstallLanguage);
        }
        finally { Installing = false; NotifyChanged(); }
    }

    bool IsCurrent(Recognition active) => ReferenceEquals(active, _recognition) && _requests.Current(active.Token);

    void NotifyChanged() => CaptureRequests.Notify(() => Changed?.Invoke());

    void OnHypothesis(SpeechRecognizer sender, SpeechRecognitionHypothesisGeneratedEventArgs args)
    {
        var active = _recognition;
        if (active == null || !ReferenceEquals(sender, active.Recognizer)) return;
        string text = args.Hypothesis.Text;
        CaptureRequests.Notify(() =>
        {
            if (!IsCurrent(active)) return;
            Hypothesis = text;
            Changed?.Invoke();
        });
    }

    void OnResult(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionResultGeneratedEventArgs args)
    {
        var active = _recognition;
        if (active == null || !ReferenceEquals(sender, active.Session)) return;
        var result = args.Result;
        string text = result.Status == SpeechRecognitionResultStatus.Success ? result.Text : "";
        CaptureRequests.Notify(() =>
        {
            if (!IsCurrent(active)) return;
            if (!string.IsNullOrWhiteSpace(text)) Text += (Text.Length > 0 ? " " : "") + text;
            Hypothesis = "";
            Changed?.Invoke();
        });
    }

    void OnCompleted(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionCompletedEventArgs args)
    {
        var active = _recognition;
        if (active == null || !ReferenceEquals(sender, active.Session)) return;
        var status = args.Status;
        CaptureRequests.Notify(() =>
        {
            if (!IsCurrent(active)) return;
            active.Started = false;
            Listening = false;
            Hypothesis = "";
            // Um timeout só retoma se o pedido vigente ainda for ouvir.
            if (Requested && status == SpeechRecognitionResultStatus.TimeoutExceeded) _ = StartRequestedAsync();
            else
            {
                // Antes o ditado só parava, sem dizer que a rede caiu ou que o microfone saiu.
                if (Requested && DictationHelp.Explain(status, Settings.Current.DictationLanguage) is { } problem)
                {
                    Log.Write("ditado: a sessão terminou em " + status);
                    (Error, Fix) = problem;
                }
                _ = StopAsync();
            }
        });
    }

    public Task StopAsync() => StopRequestedAsync(false);
    public Task ShutdownAsync() => StopRequestedAsync(true);

    async Task StopRequestedAsync(bool shutdown)
    {
        var token = _requests.Request(false, shutdown);
        NotifyChanged();
        try { await _requests.Gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        try { if (_requests.Current(token)) await StopCoreAsync().ConfigureAwait(false); }
        finally { _requests.Gate.Release(); NotifyChanged(); }
    }

    async Task StopCoreAsync()
    {
        var active = _recognition;
        _recognition = null;
        Listening = false; Hypothesis = "";
        if (active == null) return;
        try
        {
            try { active.Recognizer.HypothesisGenerated -= OnHypothesis; } catch (Exception e) { Log.Write(e); }
            if (active.Session is { } session)
            {
                try { session.ResultGenerated -= OnResult; } catch (Exception e) { Log.Write(e); }
                try { session.Completed -= OnCompleted; } catch (Exception e) { Log.Write(e); }
                if (active.Started)
                    try { await CaptureRequests.StopNativeAsync(token => session.StopAsync().AsTask(token)).ConfigureAwait(false); } catch (Exception e) { Log.Write(e); }
            }
        }
        finally { try { active.Recognizer.Dispose(); } catch (Exception e) { Log.Write(e); } }
    }

    public Task ToggleAsync() => Requested ? StopAsync() : StartAsync();
    public void Clear() { Text = ""; Hypothesis = ""; Changed?.Invoke(); }

    public void PasteToActiveWindow()
    {
        if (string.IsNullOrWhiteSpace(Text)) return;
        try
        {
            Clipboard.SetText(Text);
            Native.keybd_event(0x11, 0, 0, UIntPtr.Zero);       // Ctrl
            Native.keybd_event(0x56, 0, 0, UIntPtr.Zero);       // V
            Native.keybd_event(0x56, 0, 2, UIntPtr.Zero);
            Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }
        catch (Exception e) { Log.Write(e); }
    }
}
