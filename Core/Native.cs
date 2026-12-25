using System.Runtime.InteropServices;

namespace TzOrbity;

internal static class Native
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x80;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TRANSPARENT = 0x20;   // a janela inteira (o halo da sombra) atravessa o mouse
    public const int WM_HOTKEY = 0x0312;
    public const int WM_CLIPBOARDUPDATE = 0x031D;
    public const int WM_NCHITTEST = 0x0084;
    public const int HTTRANSPARENT = -1;      // clique atravessa: o halo da sombra não rouba cliques dos apps de baixo
    public const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    public const int RGN_OR = 2;              // CombineRgn: une duas regiões (a silhueta é montada retângulo a retângulo)

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }
    public const int WM_GETMINMAXINFO = 0x0024;
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int L, R, T, B; }
    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription;
    }

    public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    // SetWindowRgn só recorta: a área que sai da região continua com os pixels antigos até algo repintar
    // (o "quadrado preto" que sobrava depois de abrir e fechar).
    [DllImport("user32.dll")] public static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
    public const uint RDW_INVALIDATE = 0x0001, RDW_UPDATENOW = 0x0100, RDW_ERASE = 0x0004, RDW_FRAME = 0x0400, RDW_ALLCHILDREN = 0x0080;
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    /// <summary>Segundos desde a última entrada do usuário (mouse/teclado), para os olhos sonolentos.</summary>
    public static double IdleSeconds()
    {
        try
        {
            var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref li)) return 0;
            return Math.Max(0, unchecked((uint)Environment.TickCount - li.dwTime)) / 1000.0;
        }
        catch { return 0; }
    }
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, out int value, uint winIni);
    /// <summary>
    /// "Mostrar animações no Windows" (Acessibilidade &gt; Efeitos visuais). Falso = o Windows pediu menos movimento.
    /// Falha na leitura conta como ligado: não dá para desligar animações por causa de um erro de chamada.
    /// </summary>
    public static bool AnimationsEnabled()
    {
        try { return !SystemParametersInfoW(0x1042, 0, out int on, 0) || on != 0; }
        catch { return true; }
    }
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr h);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;       // 1 = monitor principal
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoEx(IntPtr h, ref MONITORINFOEX info);
    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE info, uint flags);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    // Região montada de uma vez (ExtCreateRegion) em vez de um CreateRectRgn+CombineRgn por retângulo: a silhueta
    // tem dezenas de faixas e isto era o gasto maior de cada quadro do morph da ilha.
    public const int RDH_RECTANGLES = 1;
    [StructLayout(LayoutKind.Sequential)] public struct RGNDATAHEADER { public int dwSize, iType, nCount, nRgnSize; public RECT rcBound; }
    [DllImport("gdi32.dll")] public static extern IntPtr ExtCreateRegion(IntPtr xform, uint bytes, IntPtr data);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] public static extern int CombineRgn(IntPtr dst, IntPtr src1, IntPtr src2, int mode);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    // Captura do vidro: StretchBlt direto da tela para um DIB de meia resolução (sem bitmap de resolução cheia).
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    public const int HALFTONE = 4, DIB_RGB_COLORS = 0;
    public const uint SRCCOPY = 0x00CC0020;
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] public static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr prev);
    [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    // Diagnóstico da região (TZORBITY_DEBUG_REGION=1): lê de volta o que o sistema guardou para o mouse.
    [DllImport("user32.dll")] public static extern int GetWindowRgn(IntPtr h, IntPtr rgn);
    [DllImport("gdi32.dll")] public static extern bool PtInRegion(IntPtr rgn, int x, int y);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);   // 0x11 = excluir da captura (Win10 2004+)
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
    internal static bool IsPerMonitorV2(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(hwnd), new IntPtr(-4));
    public const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>
    /// Escala (px por DIP) do monitor que contém a área. Serve para posicionar a ilha no monitor escolhido ANTES
    /// de a janela chegar lá: <see cref="VisualTreeHelper.GetDpi"/> responde pela tela atual, então a centralização
    /// era calculada com o DPI da tela de origem e a ilha ficava fora do centro ao trocar de monitor.
    /// Devolve null quando o sistema não informa (aí quem chama usa o DPI atual como antes).
    /// </summary>
    public static double? ScaleFor(System.Drawing.Rectangle area)
    {
        try
        {
            var p = new POINT { X = area.Left + area.Width / 2, Y = area.Top + area.Height / 2 };
            IntPtr monitor = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return null;
            if (GetDpiForMonitor(monitor, 0, out uint dx, out _) != 0 || dx == 0) return null;
            return dx / 96.0;
        }
        catch (Exception e) { Log.Write(e); return null; }
    }

    // DDC/CI (brilho e contraste de monitores externos)
    [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
    [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, [Out] PHYSICAL_MONITOR[] arr);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] arr);
    [DllImport("dxva2.dll")] public static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetMonitorBrightness(IntPtr h, uint v);
    [DllImport("dxva2.dll")] public static extern bool GetMonitorContrast(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetMonitorContrast(IntPtr h, uint v);

    /// <summary>Com o caminho inteiro: só pelo nome, o Windows procura antes na pasta de onde o app foi aberto.</summary>
    public static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    public static bool TryParseHotkey(string s, out uint mod, out uint vk)
    {
        mod = 0; vk = 0;
        if (s == null) return false;
        foreach (var part in s.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": mod |= 2; break;
                case "alt": mod |= 1; break;
                case "shift": mod |= 4; break;
                case "win": mod |= 8; break;
                default:
                    // Só uma tecla. Dígito vira D0–D9: Enum.TryParse<Key>("5") devolveria o VALOR 5 do enum (Tab).
                    if (vk != 0) return false;
                    Key k;
                    if (part.Length == 1 && char.IsAsciiDigit(part[0])) k = Key.D0 + (part[0] - '0');
                    else if (!char.IsAsciiLetter(part[0]) || part.Contains(',') || !Enum.TryParse(part, true, out k)) return false;
                    if (!Hotkeys.IsUsableKey(k)) return false;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(k);
                    break;
            }
        }
        return vk != 0 && mod != 0;
    }
}
