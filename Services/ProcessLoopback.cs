using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace TzOrbity;

/// <summary>
/// Acha o processo de um app pelo AppUserModelID (o mesmo que a sessão do SMTC informa). O Windows grava o
/// AUMID como propriedade da janela; para navegadores e apps Win32 é por ali que o Zen/Chrome aparecem.
/// </summary>
static class AppProcess
{
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
    static readonly PROPERTYKEY AppIdKey = new() { fmtid = new Guid("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), pid = 5 };

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PROPERTYKEY key);
        void GetValue(ref PROPERTYKEY key, IntPtr value);   // PROPVARIANT* na memória crua (tamanho x64/x86)
    }

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("shell32.dll", PreserveSig = false)] static extern void SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr value);

    /// <summary>PID do processo dono de uma janela com esse AUMID; 0 quando nenhum app corresponde.</summary>
    public static uint FindByAppUserModelId(string aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return 0;
        uint found = 0;
        EnumWindows((hwnd, _) =>
        {
            if (!string.Equals(WindowAppId(hwnd), aumid, StringComparison.OrdinalIgnoreCase)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return true;
            found = pid;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    static string? WindowAppId(IntPtr hwnd)
    {
        IPropertyStore? store = null;
        IntPtr pv = IntPtr.Zero;
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            SHGetPropertyStoreForWindow(hwnd, ref iid, out store);
            if (store == null) return null;
            // PROPVARIANT: 8 bytes de cabeçalho + união de 16 bytes no x64 (8 no x86). O ponteiro fica no offset 8.
            pv = Marshal.AllocHGlobal(IntPtr.Size == 8 ? 24 : 16);
            var key = AppIdKey;
            store.GetValue(ref key, pv);
            if (Marshal.ReadInt16(pv, 0) != 31) return null;   // VT_LPWSTR
            IntPtr s = Marshal.ReadIntPtr(pv, 8);
            return s == IntPtr.Zero ? null : Marshal.PtrToStringUni(s);
        }
        catch { return null; }
        finally
        {
            if (pv != IntPtr.Zero) { PropVariantClear(pv); Marshal.FreeHGlobal(pv); }
            if (store != null) Marshal.ReleaseComObject(store);
        }
    }
}

/// <summary>
/// Loopback de UM processo e seus filhos (Windows 10 20348+ / Windows 11): captura o áudio que o app da sessão
/// de mídia está tocando, sem a voz do Discord nem os outros sons do PC. É o mesmo WASAPI de loopback, ativado
/// pelo dispositivo virtual "VAD\Process_Loopback". Falha se o Windows for antigo ou o processo não renderizar
/// nada; o <see cref="SpectrumService"/> cai então no loopback do dispositivo padrão.
/// </summary>
sealed class ProcessLoopbackCapture : IDisposable
{
    public static readonly WaveFormat Format = new(48000, 16, 2);

    public event Action<byte[], int>? Data;
    public event Action? Ready;
    public event Action<Exception>? Failed;

    readonly uint _pid;
    volatile bool _stop;
    Thread? _thread;

    public ProcessLoopbackCapture(uint pid) => _pid = pid;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "TzOrbity.SpectrumProc" };
        _thread.Start();
    }

    void Run()
    {
        AudioClient? ac = null;
        try
        {
            ac = Activate(_pid);
            if (_stop) return;
            var cap = ac.AudioCaptureClient;
            ac.Start();
            if (_stop) { ac.Stop(); return; }
            Ready?.Invoke();
            var buf = Array.Empty<byte>();
            while (!_stop)
            {
                bool any = false;
                while (!_stop && cap.GetNextPacketSize() > 0)
                {
                    any = true;
                    IntPtr p = cap.GetBuffer(out int frames, out var flags);
                    int bytes = frames * Format.BlockAlign;
                    if (bytes > 0)
                    {
                        if (buf.Length < bytes) buf = new byte[bytes];
                        if ((flags & AudioClientBufferFlags.Silent) != 0 || p == IntPtr.Zero) Array.Clear(buf, 0, bytes);
                        else Marshal.Copy(p, buf, 0, bytes);
                        Data?.Invoke(buf, bytes);          // reutiliza o buffer: quem recebe processa na hora
                    }
                    cap.ReleaseBuffer(frames);
                }
                if (!any) Thread.Sleep(15);
            }
            ac.Stop();
        }
        catch (Exception e) { if (!_stop) Failed?.Invoke(e); }
        finally { try { ac?.Dispose(); } catch { } }
    }

    public void Dispose() => _stop = true;

    // ---------------- Ativação do WASAPI de processo ----------------

    const string DevicePath = @"VAD\Process_Loopback";

    [StructLayout(LayoutKind.Sequential)] struct BlobPropVariant { public ushort Vt, R1, R2, R3; public uint Size; public IntPtr Data; }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileCallback { }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    sealed class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileCallback
    {
        public readonly ManualResetEventSlim Done = new(false);
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => Done.Set();
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int ActivateAudioInterfaceAsync(string deviceInterfacePath, ref Guid riid, IntPtr activationParams,
        [MarshalAs(UnmanagedType.Interface)] IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    static AudioClient Activate(uint pid)
    {
        IntPtr paramsPtr = Marshal.AllocHGlobal(12);
        IntPtr blobPtr = IntPtr.Zero;
        try
        {
            Marshal.WriteInt32(paramsPtr, 0, 1);                    // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
            Marshal.WriteInt32(paramsPtr, 4, (int)pid);             // TargetProcessId
            Marshal.WriteInt32(paramsPtr, 8, 0);                    // INCLUDE_TARGET_PROCESS_TREE
            var blob = new BlobPropVariant { Vt = 65, Size = 12, Data = paramsPtr };   // VT_BLOB
            blobPtr = Marshal.AllocHGlobal(Marshal.SizeOf<BlobPropVariant>());
            Marshal.StructureToPtr(blob, blobPtr, false);
            var iid = typeof(IAudioClient).GUID;
            var handler = new ActivationHandler();
            int hr = ActivateAudioInterfaceAsync(DevicePath, ref iid, blobPtr, handler, out var operation);
            if (hr != 0) throw Marshal.GetExceptionForHR(hr)!;
            if (!handler.Done.Wait(5000)) throw new TimeoutException("loopback do processo: ativação sem resposta");
            operation.GetActivateResult(out int res, out object iface);
            if (res != 0) throw Marshal.GetExceptionForHR(res)!;
            var ac = new AudioClient((IAudioClient)iface);
            try
            {
                ac.Initialize(AudioClientShareMode.Shared,
                    AudioClientStreamFlags.Loopback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                    10_000_000, 0, Format, Guid.Empty);
                return ac;
            }
            catch { ac.Dispose(); throw; }
        }
        finally
        {
            if (blobPtr != IntPtr.Zero) Marshal.FreeHGlobal(blobPtr);
            Marshal.FreeHGlobal(paramsPtr);
        }
    }
}
