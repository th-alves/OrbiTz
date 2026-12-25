using System.Runtime.InteropServices;

namespace TzOrbity;

/// <summary>
/// Travas do Windows para este processo. Valem também para as DLLs que as bibliotecas de terceiros carregam, que o
/// <c>DefaultDllImportSearchPaths</c> do app não alcança.
/// </summary>
internal static class Hardening
{
    const int ImageLoad = 10;
    // Nada de uma pasta em rede, nada gravado por um programa de baixa confiança (um navegador invadido), e a do System32 vence.
    const uint NoRemote = 1, NoLowLabel = 2, PreferSystem32 = 4;

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessMitigationPolicy(int policy, ref uint flags, nint size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessMitigationPolicy(IntPtr process, int policy, out uint flags, nint size);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

    internal static void Apply()
    {
        uint flags = NoRemote | NoLowLabel | PreferSystem32;
        // Um Windows antigo não conhece tudo: o app abre do mesmo jeito.
        if (!SetProcessMitigationPolicy(ImageLoad, ref flags, sizeof(uint))) Log.Write("travas do processo: erro " + Marshal.GetLastWin32Error());
    }

    internal static bool Active => GetProcessMitigationPolicy(GetCurrentProcess(), ImageLoad, out uint flags, sizeof(uint)) && (flags & 7) == 7;
}
