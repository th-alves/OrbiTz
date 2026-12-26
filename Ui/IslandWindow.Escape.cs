using System.Windows;
using System.Windows.Input;

namespace TzOrbity;

public partial class IslandWindow
{
    // ---------------- Esc: a volta rápida ao Início ----------------
    // Quem abre a ilha com o mouse não dá o teclado a ela: o Esc iria para o programa de baixo. Com o ponteiro sobre a
    // ilha, fora do Início, ela pede a tecla ao Windows; saiu o ponteiro, a tecla volta a ser de todos.

    const int EscapeKey = 7;
    bool _escapeOn;
    /// <summary>Sessão de teste não registra atalhos; o ensaio do Esc (--escape) liga este.</summary>
    internal bool EscapeInTest { get; init; }
    internal bool EscapeHeld => _escapeOn;

    /// <summary>
    /// A ilha pode ficar com o Esc agora? <paramref name="typing"/>: ela já tem o teclado, e a tecla chega sozinha.
    /// <paramref name="busy"/>: arrasto, menu ou paleta, em que o Esc quer dizer outra coisa.
    /// </summary>
    internal static bool WantsEscape(bool open, bool awayFromHome, bool pointer, bool typing, bool busy) => open && awayFromHome && pointer && !typing && !busy;

    bool AwayFromHome => _pageId != null && _pageId != "home" && S.IsOn("home");

    void SyncEscape()
    {
        if (_hwnd == IntPtr.Zero || RenderOnly || Settings.Ephemeral && !EscapeInTest) return;
        bool want = !_closed && WantsEscape(_st == St.Expanded && CanPollPages, AwayFromHome, _st == St.Expanded && CursorOnIsland(), IsActive,
            _held != null || _hotkeysPaused || _palette.Visibility == Visibility.Visible || _island.ContextMenu?.IsOpen == true
            || System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None);
        if (want == _escapeOn) return;
        if (want) _escapeOn = Native.RegisterHotKey(_hwnd, EscapeKey, 0x4000, 0x1B);
        else { Native.UnregisterHotKey(_hwnd, EscapeKey); _escapeOn = false; }
    }

    /// <summary>Volta ao Início. false = já está nele, ou ele está desligado.</summary>
    internal bool GoHome()
    {
        if (_st != St.Expanded || !AwayFromHome || _held != null) return false;
        if (CurrentPage() is FocusPage { IsPickerOpen: true } focus) { focus.ClosePicker(); return true; }
        if (_edit) { ExitEdit(); return true; }            // arrumando os ícones: primeiro conclui
        DropTextFocus(null);                               // o que estava sendo escrito é guardado como ao clicar fora
        // O Início pode ser menor que a seção: com o ponteiro parado onde estava, a ilha não recolhe no meio da volta.
        if (CursorOnIsland() && Native.GetCursorPos(out var at)) { _railClick = PointFromScreen(new Point(at.X, at.Y)); _collapseT.Stop(); }
        _activity = DateTime.Now;
        ShowPage("home");
        SyncEscape();
        return true;
    }

    /// <summary>
    /// O Esc que ninguém usou: campos, listas e formulários abertos ficam com ele antes. Fora do Início, volta a ele. No Início
    /// recolhe, para quem usa só o teclado; segurar a tecla não faz as duas coisas.
    /// </summary>
    void OnEscape(KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape || _st != St.Expanded) return;
        if (GoHome()) { e.Handled = true; return; }
        if (e.IsRepeat || S.PinIsland || TypingInText(e.OriginalSource)) return;
        Collapse();
        e.Handled = true;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        SyncEscape();                                      // com o teclado, o Esc é primeiro do campo em uso
    }
}
