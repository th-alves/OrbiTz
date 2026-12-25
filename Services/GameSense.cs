using System.Diagnostics;
using Microsoft.Win32;

namespace TzOrbity;

/// <summary>
/// O app em tela cheia é um jogo? Vale o que o Windows já sabe: a lista da Barra de Jogos guarda os executáveis que ele
/// reconheceu, inclusive os que a pessoa marcou à mão. Depois, a pasta das lojas e o modo exclusivo do Direct3D. Na dúvida
/// não é jogo: quem usa pode dizer que é, em Configurações, Jogos e energia.
/// </summary>
public static class GameSense
{
    // Navegador, player e programa de trabalho não viram jogo por ocuparem a tela.
    static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "vlc", "mpv", "mpc-hc64", "PotPlayerMini64", "Spotify",
        "POWERPNT", "WINWORD", "EXCEL", "Code", "claude", "Discord", "ms-teams", "Zoom", "obs64", "explorer"
    };
    static readonly string[] Shelves =
    {
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\GOG Games\", @"\GOG Galaxy\Games\", @"\XboxGames\",
        @"\EA Games\", @"\Origin Games\", @"\Ubisoft Game Launcher\games\", @"\.minecraft\"
    };
    // Pastas que qualquer programa pode ter: sozinhas não dizem nada.
    static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase) { "bin", "win64", "x64", "x86", "current", "app", "application", "binaries", "game", "release" };

    /// <summary>A regra, sem tocar no Windows.</summary>
    internal static bool Judge(string path, bool exclusive, IReadOnlyCollection<string> exes, IReadOnlyCollection<string> folders)
    {
        if (path.Length > 0)
        {
            if (exes.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
            string folder = Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
            if (folder.Length > 0 && !Common.Contains(folder) && folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) return true;
            if (Never.Contains(Path.GetFileNameWithoutExtension(path))) return false;
            if (Shelves.Any(s => path.Contains(s, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return exclusive;
    }

    static (uint Pid, bool Game, long At) _last;

    /// <summary>A janela em primeiro plano. Perguntado a cada 2 s em tela cheia, então guarda a resposta por processo.</summary>
    public static bool Now(bool exclusive)
    {
        try
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
            if (pid == 0) return exclusive;
            long now = Environment.TickCount64;
            // O Windows pode reconhecer o jogo depois de aberto: o "não" vence, o "sim" fica.
            if (pid == _last.Pid && (_last.Game || !exclusive && now - _last.At < 20_000)) return _last.Game;
            var (exes, folders) = Known();
            bool game = Judge(MixerService.ImagePath((int)pid) ?? "", exclusive, exes, folders);
            _last = (pid, game, now);
            return game;
        }
        catch (Exception e) { Log.Write(e); return exclusive; }
    }

    /// <summary>O que a Barra de Jogos do Windows guardou.</summary>
    internal static (List<string> Exes, List<string> Folders) Known()
    {
        List<string> exes = new(), folders = new();
        using var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        foreach (string name in root?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            using var one = root!.OpenSubKey(name);
            if (one?.GetValue("MatchedExeFullPath") is string { Length: > 0 } exe) exes.Add(exe);
            else if (one?.GetValue("ExeParentDirectory") is string { Length: > 0 } folder) folders.Add(folder);
        }
        return (exes, folders);
    }
}
