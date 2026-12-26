using System.Runtime.CompilerServices;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TzOrbity;

/// <summary>Controles globais de mídia do Windows (SMTC): Spotify, Apple Music, navegadores, players...</summary>
public sealed class MediaService
{
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    GlobalSystemMediaTransportControlsSession? _s;
    readonly List<GlobalSystemMediaTransportControlsSession> _attached = new();
    int _gen;   // geração do refresh: um pedido mais novo descarta o resultado atrasado do anterior
    readonly CancellationTokenSource _lifetime = new();
    Task? _startTask;
    CancellationTokenSource? _refreshCancellation;
    DateTime? _refreshSince;
    bool _managerFailed, _refreshFailed, _playbackFailed;
    // Status "tocando" por sessão: GetPlaybackInfo() é uma chamada ao player e não pode ser repetida a cada Pick().
    readonly Dictionary<GlobalSystemMediaTransportControlsSession, bool> _playing = new(RefSession.Instance);
    bool _dirtyProps, _dirtyPlayback;   // o que mudou desde o último refresh (só na thread de UI)
    volatile bool _started;
    volatile bool _stopped;

    sealed class RefSession : IEqualityComparer<GlobalSystemMediaTransportControlsSession>
    {
        public static readonly RefSession Instance = new();
        public bool Equals(GlobalSystemMediaTransportControlsSession? a, GlobalSystemMediaTransportControlsSession? b) => ReferenceEquals(a, b);
        public int GetHashCode(GlobalSystemMediaTransportControlsSession o) => RuntimeHelpers.GetHashCode(o);
    }

    public string Title = "", Artist = "", Album = "", App = "";
    /// <summary>AUMID do app da sessão escolhida (usado pelo espectro para capturar só esse processo).</summary>
    public string AppId = "";
    /// <summary>Plataforma de vídeo reconhecida (YouTube, Netflix, Prime Video, Crunchyroll...), usada na capa e no ícone de fallback.</summary>
    public VideoPlatform Platform = VideoPlatform.None;
    public BitmapImage? Cover;
    /// <summary>Cor dominante da capa, já ajustada para ficar viva sobre fundo preto (branco quando não há capa ou a opção está desligada).</summary>
    public Color Accent = Colors.White;
    public bool HasSession, Playing, Shuffle, CanShuffle, CanRepeat, CanPrev = true, CanNext = true;
    public MediaPlaybackAutoRepeatMode Repeat = MediaPlaybackAutoRepeatMode.None;
    public event Action? Changed;

    /// <summary>Heurística: miniatura em formato paisagem (vídeo) ou player de vídeo conhecido.</summary>
    public bool IsVideo
    {
        get
        {
            if (Cover != null && Cover.PixelHeight > 0 && Cover.PixelWidth / (double)Cover.PixelHeight > 1.3) return true;
            var a = App.ToLowerInvariant();
            return a.Contains("vlc") || a.Contains("mpc") || a.Contains("potplayer") || a.Contains("zunevideo") || a.Contains("netflix") || a.Contains("primevideo") || a.Contains("plex");
        }
    }

    /// <summary>É um vídeo, também quando a capa ainda não chegou mas o site já é conhecido.</summary>
    public bool Watching => IsVideo || Platform != VideoPlatform.None;

    /// <summary>Só no ensaio: de quais programas ouvir, para o que toca no PC não entrar na conta.</summary>
    internal Func<string, bool>? Only { get; init; }

    static Dispatcher Ui => Application.Current.Dispatcher;

    /// <summary>Só o --bench --no-media desliga o serviço (simula repouso sem SMTC). O módulo Mídia controla
    /// apenas a página e o ícone da barra; pílula recolhida e cartão do Início seguem com capa e espectro.</summary>
    public static bool Suppressed { get; set; }
    public bool ShowInPill => !Suppressed && HasSession && Playing && (Title.Length > 0 || App.Length > 0);

    /// <summary>Prévias: uma faixa tocando, sem depender do que toca no computador.</summary>
    internal void Fixture(string title, BitmapImage? cover)
    {
        HasSession = Playing = title.Length > 0;
        Title = title; Cover = cover;
        Changed?.Invoke();
    }

    public MediaService() => Health.Track("media", "Mídia (SMTC)",
        enabled: () => !Suppressed && !_stopped, broken: Broken, restart: () => StartAsync());

    // Uma faixa longa pode tocar normalmente sem emitir eventos. Só uma falha real ou uma
    // operação que não retornou no prazo sinaliza que é preciso recuperar o serviço.
    bool Broken() => NeedsRestart(_mgr != null, _managerFailed || _refreshFailed || _playbackFailed, _refreshSince, DateTime.Now, Health.RestartTimeout);

    internal static bool NeedsRestart(bool hasManager, bool failed, DateTime? refreshSince, DateTime now, TimeSpan timeout) =>
        !hasManager || failed || (refreshSince is { } start && now - start >= timeout);

    void MarkOk()
    {
        if (!_managerFailed && !_refreshFailed && !_playbackFailed) Health.Ok("media");
    }

    void ReportFailure(Exception error)
    {
        if (_stopped) return;
        Log.Write(error);
        Health.Fail("media", error.Message);
    }

    /// <summary>
    /// O programa já se anunciou como player, mas ainda não disse o que toca (Mystify e outros, ao abrir): o Windows responde
    /// "o dispositivo não está pronto". O serviço está bem; só falta esperar.
    /// </summary>
    internal static bool NotReady(Exception e) => e.HResult == unchecked((int)0x80070015);

    /// <summary>Quanto esperar para perguntar de novo; null = parar, porque o player avisa quando tiver a faixa.</summary>
    internal static TimeSpan? AskAgain(int tries) => tries < 5 ? TimeSpan.FromSeconds(1 << tries) : null;

    int _waits;             // perguntas seguidas sem faixa pronta, neste player
    string _waitApp = "";

    /// <summary>Player sem faixa: mostra só o programa, sem herdar o título do anterior, e pergunta de novo daqui a pouco.</summary>
    void AwaitTrack(GlobalSystemMediaTransportControlsSession s, int gen)
    {
        string app = s.SourceAppUserModelId ?? "";
        if (_waitApp != app) { _waitApp = app; _waits = 0; }
        if (AppId != app)
        {
            Title = Artist = Album = ""; Cover = null; Platform = VideoPlatform.None;
            _coverKey = default; _dom = null;
            App = Friendly(app); AppId = app;
            RefreshAccent();
        }
        _refreshFailed = false;
        try { ReadPlayback(s); _playbackFailed = false; MarkOk(); }
        catch (Exception e) { _playbackFailed = true; ReportFailure(e); _sig = null; }
        if (AskAgain(_waits) is { } wait) { _waits++; _ = AgainAsync(wait, gen); }
    }

    async Task AgainAsync(TimeSpan wait, int gen)
    {
        try { await Task.Delay(wait, _lifetime.Token); } catch (OperationCanceledException) { return; }
        if (!_stopped && gen == _gen) await RefreshAsync();
    }

    int InvalidateRefresh()
    {
        int gen = ++_gen;
        var cancellation = _refreshCancellation;
        _refreshCancellation = null;
        _refreshSince = null;
        try { cancellation?.Cancel(); } catch (Exception e) { Log.Write(e); }
        return gen;
    }

    public Task StartAsync()
    {
        if (_stopped) return Task.CompletedTask;
        if (!_started) { _covers = Settings.Current.VideoCoversOn; Settings.Changed += OnSettings; }
        _started = true;   // pedido de início: libera o supervisor a reiniciar (antes do Start não há o que reiniciar)
        // A inicialização e os reinícios do supervisor partem do mesmo Dispatcher.
        if (_startTask is { IsCompleted: false }) return _startTask;
        return _startTask = StartCoreAsync();
    }

    bool _covers;
    /// <summary>Ligar ou desligar as capas de vídeo vale para o que já está tocando.</summary>
    void OnSettings()
    {
        if (_covers == Settings.Current.VideoCoversOn) return;
        _covers = !_covers;
        if (_s == null || !YouTubeArt.IsBrowser(AppId)) return;
        _coverKey = default;
        _ = RefreshAsync();
    }

    async Task StartCoreAsync()
    {
        try
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            cancellation.CancelAfter(Health.RestartTimeout);
            var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellation.Token);
            if (_stopped) return;
            // O gerenciador do SMTC é um singleton do processo: reiniciar não pode empilhar handlers no mesmo objeto.
            if (!ReferenceEquals(mgr, _mgr))
            {
                if (_mgr != null) { _mgr.CurrentSessionChanged -= OnManagerSession; _mgr.SessionsChanged -= OnManagerSessions; }
                mgr.CurrentSessionChanged += OnManagerSession;
                mgr.SessionsChanged += OnManagerSessions;
                _mgr = mgr;
            }
            Attach();
        }
        catch (Exception e) { _managerFailed = true; ReportFailure(e); }
    }

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        Settings.Changed -= OnSettings;
        try { _lifetime.Cancel(); } catch (Exception e) { Log.Write(e); }
        InvalidateRefresh();
        if (_debT != null)
        {
            _debT.Stop();
            _debT.Tick -= OnDebounceTick;
            _debT = null;
        }
        if (_mgr != null)
        {
            try { _mgr.CurrentSessionChanged -= OnManagerSession; } catch (Exception e) { Log.Write(e); }
            try { _mgr.SessionsChanged -= OnManagerSessions; } catch (Exception e) { Log.Write(e); }
            _mgr = null;
        }
        foreach (var session in _attached)
        {
            try { session.MediaPropertiesChanged -= OnProps; } catch (Exception e) { Log.Write(e); }
            try { session.PlaybackInfoChanged -= OnPlayback; } catch (Exception e) { Log.Write(e); }
        }
        _attached.Clear();
        _playing.Clear();
        _s = null;
        HasSession = Playing = false;
        Cover = null;
        Platform = VideoPlatform.None;
        _sig = null;
    }

    void OnManagerSession(GlobalSystemMediaTransportControlsSessionManager m, CurrentSessionChangedEventArgs a)
    { if (!_stopped) _ = Ui.InvokeAsync(() => { if (ReferenceEquals(m, _mgr)) Attach(); }); }
    void OnManagerSessions(GlobalSystemMediaTransportControlsSessionManager m, SessionsChangedEventArgs a)
    { if (!_stopped) _ = Ui.InvokeAsync(() => { if (ReferenceEquals(m, _mgr)) Attach(); }); }

    /// <summary>
    /// O Windows tem UMA "sessão atual", mas navegadores (YouTube) e players convivem: se o Spotify estiver aberto/pausado,
    /// ele pode continuar sendo a sessão atual enquanto o vídeo toca no Chrome. Por isso escutamos TODAS as sessões
    /// e damos preferência à que está de fato tocando.
    /// </summary>
    void Attach()
    {
        if (_stopped) return;
        InvalidateRefresh();
        try
        {
            foreach (var o in _attached) { o.MediaPropertiesChanged -= OnProps; o.PlaybackInfoChanged -= OnPlayback; }
            _attached.Clear();
            if (_mgr != null)
                foreach (var n in _mgr.GetSessions().Where(n => Only?.Invoke(n.SourceAppUserModelId ?? "") ?? true)) { n.MediaPropertiesChanged += OnProps; n.PlaybackInfoChanged += OnPlayback; _attached.Add(n); }
            _playing.Clear();
            foreach (var n in _attached) _playing[n] = ReadPlaying(n);
            _dirtyProps = _dirtyPlayback = false;
            _managerFailed = false;
            _s = Pick();
            _ = RefreshAsync();
        }
        catch (Exception e) { _managerFailed = true; ReportFailure(e); }
    }

    /// <summary>Lê o status "tocando" de uma sessão; falha de leitura conta como pausada.</summary>
    static bool ReadPlaying(GlobalSystemMediaTransportControlsSession x)
    {
        try { return x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { return false; }
    }

    bool IsPlaying(GlobalSystemMediaTransportControlsSession x)
    {
        if (_playing.TryGetValue(x, out bool p)) return p;
        p = ReadPlaying(x);
        _playing[x] = p;
        return p;
    }

    GlobalSystemMediaTransportControlsSession? Pick()
    {
        GlobalSystemMediaTransportControlsSession? cur = null;
        try { cur = Only == null ? _mgr?.GetCurrentSession() : null; }
        catch (Exception e) { _managerFailed = true; ReportFailure(e); }
        try
        {
            var playing = _attached.Where(IsPlaying).ToList();
            if (playing.Count > 0)
            {
                var same = cur == null ? null : playing.FirstOrDefault(x => x.SourceAppUserModelId == cur.SourceAppUserModelId);
                return same ?? playing[0];
            }
        }
        catch (Exception e) { Log.Write(e); }
        return cur ?? _attached.FirstOrDefault();
    }

    // Eventos do SMTC chegam em rajada (play, seek, troca de faixa disparam vários): agrupa em uma só atualização.
    System.Windows.Threading.DispatcherTimer? _debT;
    (string, string, string, string) _coverKey;   // (app, título, artista, álbum) da capa que está carregada
    DateTime _coverTryAt;   // quando a capa pode ser pedida de novo (ela pode chegar depois da sessão)
    int _coverTries;        // tentativas seguidas sem capa: o espaçamento dobra (2, 4, 8, 16 e 30 s)
    Color? _dom;                                   // cor dominante da capa carregada (calculada uma vez por capa)
    (string, string, string, string, bool, bool, MediaPlaybackAutoRepeatMode, bool, bool, bool, bool, BitmapImage?, Color, bool, VideoPlatform)? _sig;

    void Debounce()
    {
        if (_stopped) return;
        _debT ??= MakeDebounce();
        if (!_debT.IsEnabled) _debT.Start();
    }

    System.Windows.Threading.DispatcherTimer MakeDebounce()
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        t.Tick += OnDebounceTick;
        return t;
    }

    void OnDebounceTick(object? sender, EventArgs e)
    {
        _debT?.Stop();
        if (_stopped) return;
        var pick = Pick();
        bool sel = !ReferenceEquals(pick, _s);
        _s = pick;
        if (sel || _dirtyProps) { _dirtyProps = _dirtyPlayback = false; _ = RefreshAsync(); }
        else if (_dirtyPlayback) { _dirtyPlayback = false; RefreshPlayback(); }
    }

    void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a)
    {
        if (_stopped) return;
        _ = Ui.InvokeAsync(() =>
        {
            if (_stopped) return;
            // Propriedades de uma sessão que não é a escolhida não mudam qual sessão é escolhida, e trocar de sessão já
            // dispara um refresh completo.
            if (_s == null || ReferenceEquals(s, _s) || s.SourceAppUserModelId == _s.SourceAppUserModelId) { _dirtyProps = true; Debounce(); }
        });
    }

    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a)
    {
        if (_stopped) return;
        bool p = false, ok = true;
        try { p = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { ok = false; }
        _ = Ui.InvokeAsync(() =>
        {
            if (_stopped) return;
            if (ok) _playing[s] = p;
            _dirtyPlayback = true;
            Debounce();
        });
    }

    /// <summary>Play/pause, seek e shuffle: só o estado de reprodução mudou, a capa e as propriedades não.</summary>
    void RefreshPlayback()
    {
        if (_s == null) { _ = RefreshAsync(); return; }
        try { ReadPlayback(_s); _playbackFailed = false; MarkOk(); }
        catch (Exception e) { _playbackFailed = true; ReportFailure(e); _sig = null; }
        Emit();
    }

    void ReadPlayback(GlobalSystemMediaTransportControlsSession s)
    {
        var info = s.GetPlaybackInfo();
        Playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        Shuffle = info.IsShuffleActive ?? false;
        Repeat = info.AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None;
        var c = info.Controls;
        CanShuffle = c.IsShuffleEnabled; CanRepeat = c.IsRepeatEnabled;
        CanPrev = c.IsPreviousEnabled; CanNext = c.IsNextEnabled;
        _playing[s] = Playing;
    }

    /// <summary>Evento repetido sem nada novo (comum em navegadores) não acorda a interface à toa.</summary>
    void Emit()
    {
        var sig = (Title, Artist, Album, App, Playing, Shuffle, Repeat, CanShuffle, CanRepeat, CanPrev, CanNext, Cover, Accent, HasSession, Platform);
        if (_sig is { } prev && prev == sig) return;
        _sig = sig;
        Changed?.Invoke();
    }

    async Task RefreshAsync()
    {
        if (_stopped) return;
        int gen = InvalidateRefresh();
        var s = _s;
        HasSession = s != null;
        if (s == null)
        {
            Title = Artist = Album = App = AppId = ""; Cover = null; Playing = false; Accent = Colors.White;
            Platform = VideoPlatform.None;
            _sig = null; _coverKey = default; _dom = null;
            _refreshFailed = _playbackFailed = false;
            if (_mgr != null) MarkOk();   // "sem sessão" é um estado válido, não uma falha
            Changed?.Invoke();
            return;
        }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _refreshCancellation = cancellation;
        _refreshSince = DateTime.Now;
        cancellation.CancelAfter(Health.RestartTimeout);
        try
        {
            var p = await s.TryGetMediaPropertiesAsync().AsTask(cancellation.Token);
            if (_stopped || gen != _gen) return;
            // A capa só é copiada e decodificada (e a cor dominante recalculada) quando a faixa muda: play/pause,
            // seek e eventos repetidos do navegador reaproveitam a capa que já está na memória.
            var key = (s.SourceAppUserModelId ?? "", p.Title ?? "", p.Artist ?? "", p.AlbumTitle ?? "");
            var cover = _coverKey == key && Cover != null ? Cover : null;
            // Plataforma da faixa atual (não da anterior): a mesma chave preserva o valor; chave nova zera.
            var platform = _coverKey == key ? Platform : VideoPlatform.None;
            var appId = s.SourceAppUserModelId ?? "";
            bool reload = cover == null;
            if (reload)
            {
                cover = await LoadAsync(p.Thumbnail, cancellation.Token);
                if (_stopped || gen != _gen) return;
                // Navegadores mandam o próprio logotipo ou uma miniatura pequena no lugar da arte quando o site
                // não publica uma. Pelo endereço ativo/sessão descobrimos a plataforma (YouTube, Netflix, Prime
                // Video, Crunchyroll...): o YouTube recebe a arte HD de i.ytimg.com; as demais plataformas buscam
                // a imagem oficial da própria página e, sem ela, o ícone da plataforma fica de fallback. Nunca
                // buscamos um vídeo homônimo no YouTube para outra plataforma.
                if (!Settings.Ephemeral && YouTubeArt.IsBrowser(s.SourceAppUserModelId))
                {
                    var (plat, video) = await YouTubeArt.ResolveAsync(p.Title, cancellation.Token);
                    platform = plat;
                    if (video != null && (cover == null || cover.PixelWidth <= cover.PixelHeight || video.PixelWidth > cover.PixelWidth))
                        cover = video;
                }
                else if (!YouTubeArt.IsBrowser(s.SourceAppUserModelId))
                    platform = YouTubeArt.PlatformFromApp(appId);
            }
            if (gen != _gen) return;        // pedido mais novo já partiu: não mistura capa nova com título velho
            cancellation.Token.ThrowIfCancellationRequested();
            if (reload) { _coverKey = key; _dom = null; }
            if (cover != null) { _coverTries = 0; _coverTryAt = default; }   // chegou: zera o espaçamento da próxima espera
            Title = p.Title ?? ""; Artist = p.Artist ?? ""; Album = p.AlbumTitle ?? "";
            App = Friendly(s.SourceAppUserModelId);
            AppId = s.SourceAppUserModelId ?? "";
            Platform = platform;
            Cover = cover;
            RefreshAccent();
            ReadPlayback(s);
            _refreshFailed = _playbackFailed = false;
            _waits = 0;
            MarkOk();
        }
        catch (Exception e) when (NotReady(e)) { if (_stopped || gen != _gen) return; AwaitTrack(s, gen); }
        catch (Exception e) { if (_stopped || gen != _gen) return; _refreshFailed = true; ReportFailure(e); _sig = null; }   // o Changed abaixo repinta o estado atual
        finally
        {
            if (ReferenceEquals(_refreshCancellation, cancellation))
            {
                _refreshCancellation = null;
                _refreshSince = null;
            }
        }
        Emit();
    }

    /// <summary>Cor do espectro segundo a capa atual e a opção "Cor da capa".</summary>
    public void RefreshAccent()
    {
        if (!Settings.Current.DynamicCoverColor || Cover is not { } cover) Accent = Colors.White;
        else { _dom ??= CoverColor.Dominant(cover); Accent = _dom.Value; }
    }

    static string Friendly(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var n = id.Split('!')[0].Split('_')[0];
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return n.Contains('.') ? n[(n.LastIndexOf('.') + 1)..] : n;
    }

    static async Task<BitmapImage?> LoadAsync(IRandomAccessStreamReference? r, CancellationToken token)
    {
        if (r == null) return null;
        try
        {
            using var rs = await r.OpenReadAsync().AsTask(token);
            using var st = rs.AsStreamForRead();
            using var ms = new MemoryStream();   // OnLoad já decodificou: o buffer pode ser liberado ao sair
            await st.CopyToAsync(ms, token);
            ms.Position = 0;
            return await Task.Run(() => Decode(ms), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    internal static BitmapImage? Decode(Stream ms)
    {
        try
        {
            // Inspeciona apenas o cabeçalho e evita ampliar miniaturas pequenas na decodificação.
            const int maxEdge = 1280;
            var frame = BitmapFrame.Create(ms, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            int width = frame.PixelWidth, height = frame.PixelHeight;
            ms.Position = 0;
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            if (Math.Max(width, height) > maxEdge)
            {
                if (width >= height) b.DecodePixelWidth = maxEdge;
                else b.DecodePixelHeight = maxEdge;
            }
            b.StreamSource = ms;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    /// <summary>Ainda vale acelerar o tique da pílula: falta capa e ainda estamos nas primeiras tentativas (~30 s).</summary>
    public bool WantsCoverRetry => Cover == null && _coverTries < 5;

    /// <summary>
    /// A arte pode chegar depois da sessão (um navegador publica a miniatura atrasada): enquanto não há capa, pede
    /// outra leitura, com espaçamento que dobra até 30 s. O slot da pílula chama a cada tique; fora da hora não faz nada.
    /// </summary>
    public void PollCover()
    {
        if (_stopped || _refreshCancellation != null || _s == null || Cover != null || DateTime.Now < _coverTryAt) return;
        _coverTryAt = DateTime.Now.AddSeconds(Math.Min(30, 2 << Math.Min(_coverTries++, 4)));
        _ = RefreshAsync();
    }

    /// <summary>
    /// Posição e duração em segundos (duração 0 = o player não informou o tamanho; a posição ainda vale).
    /// A duração pode faltar no começo do vídeo; aguarda a publicação da linha do tempo pela sessão escolhida.
    /// </summary>
    public (double pos, double dur) Timeline()
    {
        var (pos, dur, session) = ReadTimeline(_s, Playing);
        return session ? (pos, dur) : (0, 0);
    }

    /// <summary>Lê a linha do tempo de uma sessão. session=false quando a sessão não respondeu.</summary>
    internal static (double pos, double dur, bool session) ReadTimeline(GlobalSystemMediaTransportControlsSession? s, bool playing)
    {
        if (s == null) return (0, 0, false);
        try
        {
            var t = s.GetTimelineProperties();
            double dur = (t.EndTime - t.StartTime).TotalSeconds;
            var at = t.Position;
            // O player publica a posição de vez em quando: com o som tocando, o tempo anda entre um aviso e outro.
            if (playing) at += DateTimeOffset.Now - t.LastUpdatedTime;
            double pos = Math.Max(0, (at - t.StartTime).TotalSeconds);
            if (dur <= 0) return (pos, 0, true);
            return (Math.Clamp(pos, 0, dur), dur, true);
        }
        catch { return (0, 0, false); }
    }

    public void PlayPause() => _ = ExecuteAsync("reproduzir/pausar", s => s.TryTogglePlayPauseAsync());
    public void Next() => _ = ExecuteAsync("próxima faixa", s => s.TrySkipNextAsync());
    public void Prev() => _ = ExecuteAsync("faixa anterior", s => s.TrySkipPreviousAsync());
    public void ToggleShuffle() => _ = ExecuteAsync("modo aleatório", s => s.TryChangeShuffleActiveAsync(!Shuffle));
    public void CycleRepeat()
    {
        if (_s == null) return;
        var next = Repeat switch
        {
            MediaPlaybackAutoRepeatMode.None => MediaPlaybackAutoRepeatMode.List,
            MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
            _ => MediaPlaybackAutoRepeatMode.None
        };
        _ = ExecuteAsync("repetição", s => s.TryChangeAutoRepeatModeAsync(next));
    }

    async Task ExecuteAsync(string description, Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> command)
    {
        var session = _s;
        if (_stopped || session == null) return;
        try
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            cancellation.CancelAfter(Health.RestartTimeout);
            if (await command(session).AsTask(cancellation.Token) || _stopped || !ReferenceEquals(session, _s)) return;
            // Uma recusa do player (por exemplo, próxima faixa indisponível) não derruba o SMTC.
            string message = "O player recusou o comando de " + description + ".";
            Health.Fail("media", message);
            Log.Write("mídia: " + message);
        }
        catch (Exception e)
        {
            if (!_stopped && ReferenceEquals(session, _s)) { _playbackFailed = true; ReportFailure(e); }
        }
    }
}

/// <summary>Extrai a cor dominante "viva" da capa do álbum.</summary>
public static class CoverColor
{
    public static Color Dominant(BitmapSource src)
    {
        try
        {
            double sc = 48.0 / Math.Max(src.PixelWidth, src.PixelHeight);
            BitmapSource small = sc < 1 ? new TransformedBitmap(src, new ScaleTransform(sc, sc)) : src;
            var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);

            const int Bins = 12;
            var wsum = new double[Bins]; var rs = new double[Bins]; var gs = new double[Bins]; var bs = new double[Bins];
            double total = 0, chroma = 0, lumSum = 0; int cnt = 0;
            for (int i = 0; i + 3 < px.Length; i += 4)
            {
                if (px[i + 3] < 128) continue;
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
                cnt++; lumSum += mx; total += 1;
                double sat = mx <= 0 ? 0 : d / mx;
                if (sat < 0.22 || mx < 0.2) continue;           // ignora cinzas e quase-pretos
                double hue = d == 0 ? 0 : mx == r ? ((g - b) / d + 6) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
                int bin = Math.Min(Bins - 1, (int)(hue / 6 * Bins));
                double wgt = sat * (0.35 + mx);                 // cores saturadas e claras pesam mais
                wsum[bin] += wgt; rs[bin] += r * wgt; gs[bin] += g * wgt; bs[bin] += b * wgt; chroma += wgt;
            }
            if (cnt == 0) return Colors.White;
            int best = 0;
            for (int k = 1; k < Bins; k++) if (wsum[k] > wsum[best]) best = k;
            if (chroma < cnt * 0.04 || wsum[best] <= 0)         // capa praticamente cinza/preta: acento neutro
            {
                byte v = (byte)Math.Clamp(170 + lumSum / cnt * 85, 170, 245);
                return Color.FromRgb(v, v, v);
            }
            double rr = rs[best] / wsum[best], gg = gs[best] / wsum[best], bb = bs[best] / wsum[best];
            return Vivid(rr, gg, bb);
        }
        catch { return Colors.White; }
    }

    /// <summary>Garante saturação e brilho bons sobre o preto, mantendo o matiz.</summary>
    static Color Vivid(double r, double g, double b)
    {
        double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
        double h = d == 0 ? 0 : mx == r ? ((g - b) / d + 6) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
        double s = Math.Clamp(mx <= 0 ? 0 : d / mx, 0.5, 0.92), v = Math.Clamp(mx, 0.82, 1.0);
        double c = v * s, x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c, r1, g1, b1;
        switch ((int)h % 6)
        {
            case 0: (r1, g1, b1) = (c, x, 0); break;
            case 1: (r1, g1, b1) = (x, c, 0); break;
            case 2: (r1, g1, b1) = (0, c, x); break;
            case 3: (r1, g1, b1) = (0, x, c); break;
            case 4: (r1, g1, b1) = (x, 0, c); break;
            default: (r1, g1, b1) = (c, 0, x); break;
        }
        return Color.FromRgb((byte)((r1 + m) * 255), (byte)((g1 + m) * 255), (byte)((b1 + m) * 255));
    }
}
