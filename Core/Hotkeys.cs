using System.Windows.Input;

namespace OrbiTz;

/// <summary>Off = vazio; Busy = outro programa; Repeated = outro atalho da ilha; Unknown = ilha não está rodando.</summary>
public enum HotkeyState { Active, Off, Invalid, Busy, Repeated, ModuleOff, Unknown }

/// <summary>
/// Texto dos atalhos globais e o resultado do registro de cada um. Quem registra é a ilha, dentro do
/// <see cref="Settings.Apply"/>; os Ajustes só perguntam.
/// </summary>
public static class Hotkeys
{
    public const string Toggle = "toggle", Dictation = "dictation", Capture = "capture";

    /// <summary>Fixos: medidor de quadro e "Trazer a ilha de volta". Os Ajustes mostram este mesmo texto.</summary>
    public const string Stats = "Ctrl+Shift+M", Rescue = "Ctrl+Alt+Home";

    static readonly Dictionary<string, HotkeyState> States = new();
    static readonly HashSet<(uint Mod, uint Vk)> Taken = new();

    /// <summary>"Ctrl+Alt+Space"; "" se a combinação não serve (sem modificador ou sem tecla).</summary>
    public static string Format(ModifierKeys mods, Key key)
    {
        if (mods == ModifierKeys.None || !IsUsableKey(key) || IsReserved(mods, key)) return "";
        // Só Shift com tecla de texto tiraria a letra de todos os programas.
        if (mods == ModifierKeys.Shift && key is not (>= Key.F1 and <= Key.F24)) return "";
        var parts = new List<string>(5);
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0) return "";
        parts.Add(key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (key - Key.D0))).ToString() : key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>Combinações do Windows e de edição: registradas, parariam de funcionar em todos os programas.</summary>
    public static bool IsReserved(ModifierKeys mods, Key key) => mods switch
    {
        ModifierKeys.Alt => key is Key.F4 or Key.Space or Key.Tab or Key.Escape,
        ModifierKeys.Control => key is Key.Escape or Key.A or Key.C or Key.S or Key.V or Key.X or Key.Z,
        ModifierKeys.Control | ModifierKeys.Shift => key == Key.Escape,
        ModifierKeys.Control | ModifierKeys.Alt => key == Key.Delete,
        _ => false
    };

    /// <summary>Modificadores e as pseudo-teclas do WPF não servem como a tecla do atalho.</summary>
    internal static bool IsUsableKey(Key key) => key is not (Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed
        or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin);

    public static HotkeyState StateOf(string id) => States.TryGetValue(id, out var s) ? s : HotkeyState.Unknown;

    /// <summary>
    /// Solta os atalhos do usuário enquanto os Ajustes gravam uma combinação nova: registrado, o Windows entregaria a
    /// tecla à ilha e ela nunca chegaria ao campo. Quem liga tem de desligar ao perder o foco e ao fechar.
    /// </summary>
    public static void Record(bool on) => IslandWindow.Instance?.PauseHotkeys(on);

    /// <summary>Começo de uma rodada de registro (e fim da ilha): volta tudo a Unknown.</summary>
    internal static void Clear() { States.Clear(); Taken.Clear(); }

    /// <summary>Atalho fixo da ilha: o do usuário não pode repetir.</summary>
    internal static void Keep(uint mod, uint vk) => Taken.Add((mod, vk));

    /// <summary>Registra um atalho do usuário e guarda o resultado.</summary>
    internal static void Register(string id, string? text, bool moduleOn, Func<uint, uint, bool> register, HotkeyState previous = HotkeyState.Unknown)
    {
        HotkeyState state;
        if (string.IsNullOrWhiteSpace(text)) state = HotkeyState.Off;
        else if (!moduleOn) state = HotkeyState.ModuleOff;
        else if (!Native.TryParseHotkey(text, out var mod, out var vk)) state = HotkeyState.Invalid;
        else if (!Taken.Add((mod, vk))) state = HotkeyState.Repeated;
        else state = register(mod, vk) ? HotkeyState.Active : HotkeyState.Busy;
        States[id] = state;
        // Só na mudança: o registro se repete a cada ajuste de comportamento.
        if (state != previous && state is HotkeyState.Busy or HotkeyState.Repeated or HotkeyState.Invalid)
            Log.Write($"atalho {id} ({text}): {(state switch { HotkeyState.Busy => "em uso por outro programa", HotkeyState.Repeated => "repetido", _ => "inválido" })}");
    }
}
