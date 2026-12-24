using System.Management;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace TzOrbity;

public sealed class BatteryService
{
    public int Percent = -1;
    public bool Charging, HasBattery;
    /// <summary>Alertas de bateria fraca/crítica; o harness de corrida longa desliga para banners não contaminarem o repouso.</summary>
    public bool AlertsEnabled = true;
    public event Action? Changed;
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(30) };
    int _lastNotified = 100;
    bool _started, _stopped;

    /// <summary>Lê já na criação: a ilha e os Ajustes desenham antes do Start.</summary>
    public BatteryService() { if (Read() is { } now) (HasBattery, Percent, Charging) = now; }

    static (bool Has, int Percent, bool Charging)? Read()
    {
        if (!Native.GetSystemPowerStatus(out var s)) return null;
        bool has = (s.BatteryFlag & 128) == 0 && s.BatteryLifePercent != 255;
        return (has, has ? s.BatteryLifePercent : -1, s.ACLineStatus == 1);
    }

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        _t.Tick += OnTick;
        _t.Start();
        Poll();
    }

    void OnTick(object? sender, EventArgs e) => Poll();

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _t.Stop();
        _t.Tick -= OnTick;
    }

    void Poll()
    {
        if (Demo.On) return;
        if (Read() is not var (has, pct, chg)) return;
        if (has != HasBattery || pct != Percent || chg != Charging)
        {
            HasBattery = has; Percent = pct; Charging = chg;
            Changed?.Invoke();
        }
        if (has && !chg && AlertsEnabled)
        {
            if (pct <= 10 && _lastNotified > 10) Hub.Notify("Bateria", "Bateria crítica", $"{pct}% restantes. Conecte o carregador.", true);
            else if (pct <= 20 && _lastNotified > 20) Hub.Notify("Bateria", "Bateria baixa", $"{pct}% restantes.", false);
            _lastNotified = pct;
        }
        else _lastNotified = 100;
    }
}

/// <summary>Volume do sistema e detecção de uso do microfone (Core Audio via NAudio).</summary>
public sealed class AudioService
{
    readonly MMDeviceEnumerator _en = new();
    MMDevice? _render;
    public event Action? VolumeChanged;
    public event Action? MicChanged;
    public IReadOnlyList<string> MicApps { get; private set; } = Array.Empty<string>();
    public bool MicInUse => MicApps.Count > 0;
    readonly DispatcherTimer _mic = new() { Interval = TimeSpan.FromSeconds(4) };
    bool _busy;
    bool _started;
    volatile bool _stopped;

    public void Start()
    {
        if (_started || _stopped) return;
        _started = true;
        FollowOutput();
        try { _en.RegisterEndpointNotificationCallback(_watch = new OutputWatch(OnOutputChanged)); }
        catch (Exception e) { _watch = null; Log.Write(e); }
        _mic.Tick += OnMicTick;
        Settings.Changed += SyncMicPolling;
        // Entrou ou saiu chamada: a regra do Não perturbar depende disso, então reavalia agora.
        MicChanged += Hub.EvaluateDnd;
        SyncMicPolling();
    }

    OutputWatch? _watch;

    // Chega numa thread do Windows, onde não se pode mexer no dispositivo: a troca acontece na interface.
    void OnOutputChanged()
    {
        if (!_stopped) Application.Current?.Dispatcher.InvokeAsync(() => { if (!_stopped && FollowOutput()) VolumeChanged?.Invoke(); });
    }

    /// <summary>Passa a comandar a saída de som padrão de agora (fone ligado, Bluetooth, troca no Windows). True = mudou.</summary>
    internal bool FollowOutput()
    {
        MMDevice? now = null;
        try
        {
            now = _en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (_render != null && now.ID == _render.ID) { now.Dispose(); return false; }
            now.AudioEndpointVolume.OnVolumeNotification += OnVolumeNotification;
        }
        catch (Exception e)
        {
            if (!MixerService.NoAudioEndpoint(e)) Log.Write(e);     // PC sem saída de som não é erro
            now?.Dispose();
            now = null;
            if (_render == null) return false;
        }
        DropOutput();
        _render = now;
        return true;
    }

    void DropOutput()
    {
        if (_render == null) return;
        try { _render.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch (Exception e) { Log.Write(e); }
        try { _render.Dispose(); } catch (Exception e) { Log.Write(e); }
        _render = null;
    }

    sealed class OutputWatch(Action changed) : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id) { if (flow == DataFlow.Render && role == Role.Multimedia) changed(); }
        public void OnDeviceStateChanged(string id, DeviceState state) { }
        public void OnDeviceAdded(string id) { }
        public void OnDeviceRemoved(string id) { }
        public void OnPropertyValueChanged(string id, PropertyKey key) { }
    }

    void OnVolumeNotification(AudioVolumeNotificationData data)
    {
        if (!_stopped) Application.Current?.Dispatcher.InvokeAsync(() => { if (!_stopped) VolumeChanged?.Invoke(); });
    }

    async void OnMicTick(object? sender, EventArgs e) => await PollMicAsync();

    public void Stop()
    {
        if (!_started || _stopped) return;
        _stopped = true;
        _mic.Stop();
        _mic.Tick -= OnMicTick;
        Settings.Changed -= SyncMicPolling;
        MicChanged -= Hub.EvaluateDnd;
        MicApps = Array.Empty<string>();
        if (_watch != null)
            try { _en.UnregisterEndpointNotificationCallback(_watch); } catch (Exception e) { Log.Write(e); }
        _watch = null;
        DropOutput();
        try { _en.Dispose(); } catch (Exception e) { Log.Write(e); }
    }

    /// <summary>Só existe tique de microfone quando a vigilância está ligada (antes eram 15 acordadas/min à toa).</summary>
    void SyncMicPolling()
    {
        if (_stopped) return;
        if (Settings.Current.MonitorMicrophone) { if (!_mic.IsEnabled) _mic.Start(); }
        else { _mic.Stop(); ClearMic(); }
        Hub.EvaluateDnd();     // a opção "microfone em uso" mudou: segura ou entrega os banners agora
    }

    /// <summary>Zera a lista de apps que usam o microfone (só avisa quando havia alguém).</summary>
    void ClearMic()
    {
        if (MicApps.Count == 0) return;
        MicApps = Array.Empty<string>();
        MicChanged?.Invoke();
    }

    public float Volume
    {
        get { try { return _render?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0; } catch { return 0; } }
        set { try { if (_render != null) _render.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0f, 1f); } catch (Exception e) { Log.Write(e); } }
    }

    /// <summary>Volume pedido pela pessoa: com o som mudo, pedir volume é querer ouvir.</summary>
    public void SetLevel(double level)
    {
        Volume = (float)level;
        if (level > 0 && Muted) Muted = false;
    }

    public bool Muted
    {
        get { try { return _render?.AudioEndpointVolume.Mute ?? false; } catch { return false; } }
        set { try { if (_render != null) _render.AudioEndpointVolume.Mute = value; } catch (Exception e) { Log.Write(e); } }
    }

    async Task PollMicAsync()
    {
        if (_stopped || _busy) return;
        if (!Settings.Current.MonitorMicrophone) { ClearMic(); return; }
        _busy = true;
        try
        {
            var apps = await Task.Run(() =>
            {
                var set = new SortedSet<string>();
                try
                {
                    using var en = new MMDeviceEnumerator();
                    foreach (var dev in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                    using (dev)
                    {
                        var mgr = dev.AudioSessionManager;
                        mgr.RefreshSessions();
                        var ss = mgr.Sessions;
                        for (int i = 0; i < ss.Count; i++)
                        {
                            using var s = ss[i];
                            if (s.State != AudioSessionState.AudioSessionStateActive) continue;
                            uint pid = s.GetProcessID;
                            if (pid == 0) continue;
                            try { using var p = Process.GetProcessById((int)pid); set.Add(p.ProcessName); } catch { set.Add("Aplicativo"); }
                        }
                    }
                }
                catch (Exception e) { Log.Write(e); }
                return set.ToList();
            });
            // O Orb ouve pelo serviço de fala do Windows: contar isso como chamada ligaria o Não perturbar para sempre.
            if (Svc.OrbListening) apps.RemoveAll(a => a is "SpeechRuntime" or "TzOrbity");
            if (!_stopped && !apps.SequenceEqual(MicApps)) { MicApps = apps; MicChanged?.Invoke(); }
        }
        finally { _busy = false; }
    }
}

public sealed class DisplayDevice
{
    public string Name = "";
    /// <summary>Identidade que sobrevive a uma nova varredura (os objetos são trocados a cada uma).</summary>
    public string Key = "";
    /// <summary>Monitor principal do Windows; os outros são os secundários.</summary>
    public bool Primary;
    public bool IsInternal;
    public IntPtr Handle;
    public uint Min, Max, Cur;
    public bool HasContrast;
    public uint CMin, CMax, CCur;

    /// <summary>"\\?\DISPLAY#AOC2702#5&amp;4c&amp;0&amp;UID4357#{…}" → "AOC2702\5&amp;4c&amp;0&amp;UID4357", a mesma chave do WMI.</summary>
    public static string KeyOfInterface(string id)
    {
        var parts = (id ?? "").Split('#');
        return parts.Length >= 3 ? parts[1] + "\\" + parts[2] : "";
    }

    /// <summary>"DISPLAY\AOC2702\5&amp;4c&amp;0&amp;UID4357_0" → "AOC2702\5&amp;4c&amp;0&amp;UID4357".</summary>
    public static string KeyOfInstance(string id)
    {
        var parts = (id ?? "").Split('\\');
        if (parts.Length < 3) return "";
        int end = parts[2].LastIndexOf('_');
        return parts[1] + "\\" + (end > 0 ? parts[2][..end] : parts[2]);
    }

    /// <summary>
    /// O que as pessoas chamam de "segundo monitor". Num notebook é o monitor ligado nele, mesmo quando o Windows usa esse
    /// monitor como principal; sem tela interna, é qualquer um que não seja o principal.
    /// </summary>
    public static List<DisplayDevice> Seconds(IReadOnlyList<DisplayDevice> all) =>
        all.Any(d => d.IsInternal) ? all.Where(d => !d.IsInternal).OrderBy(d => d.Primary).ToList() : all.Where(d => !d.Primary).ToList();

    /// <summary>A tela que o widget Monitores mostra: a última escolhida; sem escolha, o segundo monitor.</summary>
    public static DisplayDevice? Pick(IReadOnlyList<DisplayDevice> all, string? key)
    {
        var usable = all.Where(d => d.Max > d.Min).ToList();
        return usable.FirstOrDefault(d => d.Key.Length > 0 && d.Key == key) ?? Seconds(usable).FirstOrDefault() ?? usable.FirstOrDefault();
    }
}

/// <summary>Brilho: tela interna via WMI; monitores externos via DDC/CI (dxva2).</summary>
public sealed class BrightnessService
{
    public List<DisplayDevice> Devices { get; private set; } = new();
    readonly List<Native.PHYSICAL_MONITOR[]> _handles = new();
    readonly SemaphoreSlim _gate = new(1, 1);
    volatile bool _stopping;

    /// <summary>Lista relida ou valor pedido: quem mostra a mesma tela em outro lugar acompanha. Sempre na thread da ilha.</summary>
    public event Action? Changed;
    void NotifyChanged() => CaptureRequests.Notify(() => Changed?.Invoke());

    // Uma varredura por vez e só de vez em quando: o DDC/CI de um monitor externo leva centenas de ms.
    const long ScanEvery = 60_000;
    long _scanned = -ScanEvery;
    Task _scan = Task.CompletedTask;
    /// <summary>Relê os monitores se a última leitura já passou de um minuto. Chamar da thread da ilha.</summary>
    public Task EnsureAsync()
    {
        if (!_scan.IsCompleted || Environment.TickCount64 - _scanned < ScanEvery) return _scan;
        _scanned = Environment.TickCount64;
        return _scan = RefreshAsync();
    }

    void ReleaseHandles()
    {
        foreach (var h in _handles)
            try
            {
                if (!Native.DestroyPhysicalMonitors((uint)h.Length, h)) Log.Write("Falha ao liberar monitor físico.");
            }
            catch (Exception e) { Log.Write(e); }
        _handles.Clear();
    }

    void ReleaseWmi()
    {
        if (_wmi != null)
            foreach (var item in _wmi)
                try { item.Dispose(); } catch (Exception e) { Log.Write(e); }
        _wmi = null;
        _wmiTried = false;
    }

    public async Task StopAsync()
    {
        _stopping = true;
        await _gate.WaitAsync().ConfigureAwait(false);
        try { ReleaseHandles(); ReleaseWmi(); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Relê os monitores. Serializado: a página de sistema e o painel podem chamar ao mesmo tempo, e as
    /// duas varreduras mexiam nos mesmos handles de DDC/CI — um DestroyPhysicalMonitors podia rodar
    /// enquanto a outra ainda lia os monitores da lista.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (Demo.On) return;
        await Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try { if (!_stopping) Devices = ScanDevices(); }
            finally { _gate.Release(); }
        });
        NotifyChanged();
    }

    /// <summary>Nome de fábrica de cada monitor ("27G2WG3-"): a descrição do DDC/CI é quase sempre "Generic PnP Monitor".</summary>
    static Dictionary<string, string> FriendlyNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID");
            foreach (ManagementObject o in s.Get())
                using (o)
                    if (o["UserFriendlyName"] is ushort[] raw)
                    {
                        string name = new string(raw.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim(' ', '-');
                        if (name.Length > 0) names[DisplayDevice.KeyOfInstance(o["InstanceName"] as string ?? "")] = name;
                    }
        }
        catch { /* sem WMI de monitor: fica a descrição do driver */ }
        return names;
    }

    /// <summary>Chave de cada monitor físico de uma tela e se ela é a principal.</summary>
    static (string Key, bool Primary) Identify(IntPtr monitor, uint index)
    {
        var info = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (!Native.GetMonitorInfoEx(monitor, ref info)) return ("", false);
        var device = new Native.DISPLAY_DEVICE { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
        const uint interfaceName = 1;
        return (Native.EnumDisplayDevices(info.szDevice, index, ref device, interfaceName) ? DisplayDevice.KeyOfInterface(device.DeviceID) : "", (info.dwFlags & 1) != 0);
    }

    List<DisplayDevice> ScanDevices()
    {
        var l = new List<DisplayDevice>();
        ReleaseHandles();
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in s.Get())
            {
                l.Add(new DisplayDevice { Name = "Tela interna", Key = DisplayDevice.KeyOfInstance(o["InstanceName"] as string ?? ""), IsInternal = true, Min = 0, Max = 100, Cur = Convert.ToUInt32(o["CurrentBrightness"]) });
                break;
            }
        }
        catch { /* sem painel interno controlável */ }

        var mons = new List<IntPtr>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) => { mons.Add(h); return true; }, IntPtr.Zero);
        var names = mons.Count > 0 ? FriendlyNames() : new();
        foreach (var hm in mons)
        {
            try
            {
                var (first, primary) = Identify(hm, 0);
                foreach (var own in l)
                    if (own.IsInternal && own.Key.Length > 0 && own.Key.Equals(first, StringComparison.OrdinalIgnoreCase)) own.Primary = primary;
                if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint n) || n == 0) continue;
                var arr = new Native.PHYSICAL_MONITOR[n];
                if (!Native.GetPhysicalMonitorsFromHMONITOR(hm, n, arr)) continue;
                _handles.Add(arr);
                for (uint i = 0; i < arr.Length; i++)
                {
                    var pm = arr[i];
                    if (!Native.GetMonitorBrightness(pm.hPhysicalMonitor, out uint mn, out uint cur, out uint mx)) continue;
                    string key = i == 0 ? first : Identify(hm, i).Key;
                    var d = new DisplayDevice
                    {
                        Name = names.TryGetValue(key, out var known) ? known : string.IsNullOrWhiteSpace(pm.szPhysicalMonitorDescription)
                            || pm.szPhysicalMonitorDescription.StartsWith("Generic", StringComparison.OrdinalIgnoreCase) ? "Monitor externo" : pm.szPhysicalMonitorDescription,
                        Key = key, Primary = primary,
                        Handle = pm.hPhysicalMonitor, Min = mn, Max = mx, Cur = cur
                    };
                    if (Native.GetMonitorContrast(pm.hPhysicalMonitor, out uint cmn, out uint ccur, out uint cmx))
                    { d.HasContrast = true; d.CMin = cmn; d.CCur = ccur; d.CMax = cmx; }
                    l.Add(d);
                }
            }
            catch (Exception e) { Log.Write(e); }
        }
        return l;
    }

    public void SetBrightness(DisplayDevice d, uint v)
    {
        // O slider dispara a cada movimento: um worker único envia o ÚLTIMO valor pedido de cada tela, com 90 ms entre gravações.
        // Antes cada gravação criava um ManagementObjectSearcher e o throttle descartava o valor final — soltar o
        // slider dentro da janela deixava a tela num brilho que não era o do controle.
        d.Cur = v;
        _pending[d] = v;
        // Troca atômica do trabalho: só existe um worker, e quem chega depois de ele decidir sair assume no finally.
        if (Interlocked.CompareExchange(ref _pumping, 1, 0) == 0) _ = Task.Run(PumpBrightness);
        NotifyChanged();
    }

    // Por tela: com um lugar só, pedir brilho em duas telas seguidas perdia a primeira.
    readonly System.Collections.Concurrent.ConcurrentDictionary<DisplayDevice, uint> _pending = new();
    int _pumping;                      // 1 = worker ativo (só via Interlocked)

    async Task PumpBrightness()
    {
        try
        {
            while (_pending.Keys.FirstOrDefault() is { } d)
            {
                // Retirar e ler de uma vez: ler e depois apagar podia perder um valor que chegou no meio.
                if (!_pending.TryRemove(d, out uint v)) continue;
                await _gate.WaitAsync().ConfigureAwait(false);
                try { if (!_stopping && Devices.Contains(d)) Write(d, v); }
                finally { _gate.Release(); }
                await Task.Delay(90);
            }
        }
        finally
        {
            Volatile.Write(ref _pumping, 0);
            // Último valor pedido entre a retirada e a saída não pode ficar parado até o próximo clique.
            if (!_pending.IsEmpty && Interlocked.CompareExchange(ref _pumping, 1, 0) == 0)
                _ = Task.Run(PumpBrightness);
        }
    }

    void Write(DisplayDevice d, uint v)
    {
        try
        {
            if (d.IsInternal)
            {
                // Os objetos WMI são caros de montar (searcher + enumeração): ficam guardados e são só invocados.
                // A lista (e não o primeiro) porque cada painel interno tem o seu, e antes todos eram ajustados.
                if (!_wmiTried) { _wmiTried = true; _wmi = FindWmiMethods(); }
                if (_wmi != null) foreach (var o in _wmi) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v });
            }
            else if (!Native.SetMonitorBrightness(d.Handle, v)) Log.Write("Falha ao ajustar o brilho do monitor externo.");
        }
        catch (Exception e)
        {
            Log.Write(e);
            // O objeto WMI pode ficar velho (troca de driver/monitor): sem descartar, o brilho interno ficaria
            // travado até reiniciar. A próxima gravação monta outro.
            ReleaseWmi();
        }
    }

    List<ManagementObject>? _wmi;
    bool _wmiTried;

    static List<ManagementObject>? FindWmiMethods()
    {
        var list = new List<ManagementObject>();
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in s.Get()) list.Add(o);
        }
        catch (Exception e) { Log.Write(e); }
        return list.Count > 0 ? list : null;
    }

    public void SetContrast(DisplayDevice d, uint v)
    {
        if (!d.HasContrast || _stopping) return;
        d.CCur = v;
        // Mesmo com o semáforo livre, DDC/CI pode bloquear por centenas de ms.
        _ = Task.Run(() => ApplyContrastAsync(d, v));
        NotifyChanged();
    }

    async Task ApplyContrastAsync(DisplayDevice d, uint v)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_stopping && Devices.Contains(d) && d.CCur == v && !Native.SetMonitorContrast(d.Handle, v))
                Log.Write("Falha ao ajustar contraste.");
        }
        catch (Exception e) { Log.Write(e); }
        finally { _gate.Release(); }
    }
}

/// <summary>Tipo do aparelho: escolhe o ícone (fone, fone intra, caixa de som, mouse, teclado, controle, celular, relógio…).</summary>
public enum BtKind { Generic, Headphones, Earbuds, Speaker, Mouse, Keyboard, Gamepad, Phone, Watch, Computer, Pen }

public record BtDevice(string Id, string Name, int? Battery, BtKind Kind);

public sealed class BluetoothService
{
    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string ContainerKey = "System.Devices.ContainerId";
    public bool? RadioOn;
    public List<BtDevice> Devices { get; private set; } = new();
    Radio? _radio;
    // Bateria via GATT (BLE) é cara de ler: guarda por 2 minutos por aparelho.
    readonly Dictionary<string, (int? pct, DateTime at)> _gattCache = new();
    bool _radioFailed;   // acesso ao rádio negado: o supervisor tenta de novo com espera crescente

    public BluetoothService() => Health.Track("bluetooth", "Bluetooth", broken: () => _radioFailed, restart: () => RefreshAsync());

    public async Task<bool> SetAsync(bool on)
    {
        try
        {
            _radio ??= (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (_radio == null) return false;
            var r = await _radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
            RadioOn = _radio.State == RadioState.On;
            return r == RadioAccessStatus.Allowed;
        }
        catch (Exception e) { Log.Write(e); return false; }
    }

    public async Task RefreshAsync()
    {
        if (Demo.On) return;
        try
        {
            await Radio.RequestAccessAsync();
            var radios = await Radio.GetRadiosAsync();
            var bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            _radio = bt; RadioOn = bt == null ? null : bt.State == RadioState.On;
            _radioFailed = false;
        }
        catch (Exception e) { Log.Write(e); Health.Fail("bluetooth", e.Message); _radioFailed = true; RadioOn = null; }

        // 1) Bateria por "container": o Windows publica a % (Hands-Free/AVRCP/HID) num nó filho do aparelho,
        //    não no nó Bluetooth em si. Junta tudo que tem a propriedade, indexado pelo ContainerId.
        var batByContainer = new Dictionary<Guid, int>();
        try
        {
            var all = await DeviceInformation.FindAllAsync("System.Devices.Present:=System.StructuredQueryType.Boolean#True",
                new[] { BatteryKey, ContainerKey }, DeviceInformationKind.Device);
            foreach (var i in all)
            {
                if (!i.Properties.TryGetValue(BatteryKey, out var v) || v == null) continue;
                if (!i.Properties.TryGetValue(ContainerKey, out var c) || c is not Guid g) continue;
                try { int pct = Convert.ToInt32(v); if (pct is >= 0 and <= 100) batByContainer[g] = pct; } catch { }
            }
        }
        catch (Exception e) { Log.Write(e); }

        var list = new List<BtDevice>();
        var seen = new HashSet<string>();

        // 2) Bluetooth clássico (fones, caixas, teclados…)
        try
        {
            var infos = await DeviceInformation.FindAllAsync(
                BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                new[] { BatteryKey, ContainerKey });
            foreach (var i in infos)
            {
                if (string.IsNullOrWhiteSpace(i.Name) || !seen.Add(i.Name)) continue;
                int? bat = ReadBat(i, batByContainer);
                var kind = BtKind.Generic;
                try
                {
                    using var dev = await BluetoothDevice.FromIdAsync(i.Id);
                    if (dev != null) kind = KindFromClass(dev.ClassOfDevice);
                }
                catch { }
                list.Add(new BtDevice(i.Id, i.Name, bat, Refine(kind, i.Name)));
            }
        }
        catch (Exception e) { Log.Write(e); }

        // 3) Bluetooth LE (mouses, relógios, fones novos) — se o Windows não souber a %, lê o serviço de bateria (0x180F).
        try
        {
            var infos = await DeviceInformation.FindAllAsync(
                BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                new[] { BatteryKey, ContainerKey });
            foreach (var i in infos)
            {
                if (string.IsNullOrWhiteSpace(i.Name) || !seen.Add(i.Name)) continue;
                int? bat = ReadBat(i, batByContainer);
                var kind = BtKind.Generic;
                try
                {
                    using var le = await BluetoothLEDevice.FromIdAsync(i.Id);
                    if (le != null)
                    {
                        kind = KindFromAppearance(le.Appearance);
                        bat ??= await GattBatteryAsync(i.Id, le);
                    }
                }
                catch { }
                list.Add(new BtDevice(i.Id, i.Name, bat, Refine(kind, i.Name)));
            }
        }
        catch (Exception e) { Log.Write(e); }

        Devices = list;
        Health.Ok("bluetooth");
    }

    static int? ReadBat(DeviceInformation i, Dictionary<Guid, int> byContainer)
    {
        if (i.Properties.TryGetValue(BatteryKey, out var v) && v != null)
            try { int p = Convert.ToInt32(v); if (p is >= 0 and <= 100) return p; } catch { }
        if (i.Properties.TryGetValue(ContainerKey, out var c) && c is Guid g && byContainer.TryGetValue(g, out var pct)) return pct;
        return null;
    }

    async Task<int?> GattBatteryAsync(string id, BluetoothLEDevice le)
    {
        if (_gattCache.TryGetValue(id, out var c) && DateTime.Now - c.at < TimeSpan.FromMinutes(2)) return c.pct;
        int? pct = null;
        try
        {
            var svcTask = le.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached).AsTask();
            if (await Task.WhenAny(svcTask, Task.Delay(2500)) == svcTask && svcTask.Result.Status == GattCommunicationStatus.Success)
            {
                foreach (var svc in svcTask.Result.Services)
                {
                    using (svc)
                    {
                        var chs = await svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached);
                        var ch = chs.Status == GattCommunicationStatus.Success ? chs.Characteristics.FirstOrDefault() : null;
                        if (ch == null) continue;
                        var r = await ch.ReadValueAsync(BluetoothCacheMode.Uncached);
                        if (r.Status == GattCommunicationStatus.Success && r.Value.Length > 0)
                        {
                            using var rd = Windows.Storage.Streams.DataReader.FromBuffer(r.Value);
                            int b = rd.ReadByte(); if (b <= 100) pct = b;
                        }
                        if (pct != null) break;
                    }
                }
            }
        }
        catch { }
        _gattCache[id] = (pct, DateTime.Now);
        return pct;
    }

    static BtKind KindFromClass(BluetoothClassOfDevice? cod)
    {
        if (cod == null) return BtKind.Generic;
        switch (cod.MajorClass)
        {
            case BluetoothMajorClass.AudioVideo:
                return cod.MinorClass switch
                {
                    BluetoothMinorClass.AudioVideoLoudspeaker or BluetoothMinorClass.AudioVideoPortableAudio
                        or BluetoothMinorClass.AudioVideoCarAudio or BluetoothMinorClass.AudioVideoHifiAudioDevice => BtKind.Speaker,
                    BluetoothMinorClass.AudioVideoWearableHeadset or BluetoothMinorClass.AudioVideoHandsFree => BtKind.Earbuds,
                    _ => BtKind.Headphones
                };
            case BluetoothMajorClass.Peripheral:
                int m = (int)cod.MinorClass, hi = (m >> 4) & 3;          // 01 teclado · 10 apontador · 11 combo
                if (hi == 2) return BtKind.Mouse;
                if (hi is 1 or 3) return BtKind.Keyboard;
                return (m & 0x0F) switch { 1 or 2 => BtKind.Gamepad, 5 => BtKind.Pen, _ => BtKind.Generic };
            case BluetoothMajorClass.Phone: return BtKind.Phone;
            case BluetoothMajorClass.Computer: return BtKind.Computer;
            case BluetoothMajorClass.Wearable: return BtKind.Watch;
            case BluetoothMajorClass.Toy: return BtKind.Gamepad;
        }
        return BtKind.Generic;
    }

    static BtKind KindFromAppearance(BluetoothLEAppearance? a)
    {
        if (a == null) return BtKind.Generic;
        var c = a.Category;
        if (c == BluetoothLEAppearanceCategories.HumanInterfaceDevice)
        {
            var s = a.SubCategory;
            if (s == BluetoothLEAppearanceSubcategories.Keyboard) return BtKind.Keyboard;
            if (s == BluetoothLEAppearanceSubcategories.Mouse) return BtKind.Mouse;
            if (s == BluetoothLEAppearanceSubcategories.Gamepad || s == BluetoothLEAppearanceSubcategories.Joystick) return BtKind.Gamepad;
            if (s == BluetoothLEAppearanceSubcategories.DigitizerTablet) return BtKind.Pen;
            return BtKind.Generic;
        }
        if (c == BluetoothLEAppearanceCategories.Watch) return BtKind.Watch;
        if (c == BluetoothLEAppearanceCategories.Phone) return BtKind.Phone;
        if (c == BluetoothLEAppearanceCategories.Computer) return BtKind.Computer;
        if (a.RawValue >> 6 == 0x25) return BtKind.Headphones;   // 0x0940+ = categoria "Audio Sink"/fones (BLE Audio)
        return BtKind.Generic;
    }

    /// <summary>O nome desempata quando a classe é genérica ou imprecisa (ex.: "Buds", "AirPods", "JBL", "Controller").</summary>
    static BtKind Refine(BtKind k, string name)
    {
        string n = name.ToLowerInvariant();
        bool Has(params string[] w) => w.Any(n.Contains);
        if (Has("airpods", "buds", "earbud", "pods", "tws", "freebuds", "wf-", "earfun")) return BtKind.Earbuds;
        if (Has("controller", "gamepad", "xbox", "dualsense", "dualshock", "joy-con", "8bitdo")) return BtKind.Gamepad;
        if (Has("mouse", "mx master", "mx anywhere", "trackpad")) return BtKind.Mouse;
        if (Has("keyboard", "teclado", "keys", "mx keys", "k380")) return BtKind.Keyboard;
        if (Has("watch", "band", "relógio", "relogio")) return BtKind.Watch;
        if (k != BtKind.Generic) return k;
        if (Has("headphone", "headset", "fone", "wh-", "bose", "quietcomfort", "sennheiser", "momentum", "beats", "jabra")) return BtKind.Headphones;
        if (Has("speaker", "jbl", "soundlink", "boom", "flip", "charge", "caixa", "echo", "sonos")) return BtKind.Speaker;
        if (Has("phone", "iphone", "galaxy", "pixel", "xiaomi", "redmi", "motorola", "moto ")) return BtKind.Phone;
        if (Has("pen", "caneta", "stylus")) return BtKind.Pen;
        return k;
    }
}
