using System.Runtime.InteropServices;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TzOrbity.Tests")]
// Toda DLL que o app chama é do Windows. Sem isto a busca começa pela pasta do programa, onde uma dwmapi.dll falsa entraria no lugar.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
