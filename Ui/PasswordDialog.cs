using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;

namespace TzOrbity;

/// <summary>Pede a senha de um backup.</summary>
internal static class PasswordDialog
{
    /// <summary>Menos que isto se adivinha rápido demais por quem copiou o arquivo.</summary>
    internal const int MinLength = BackupLock.MinLength;

    internal const string WrongText = "Senha incorreta ou arquivo danificado. Tente de novo.";

    /// <summary>Criar a senha de um backup novo (digitada duas vezes). null = cancelou.</summary>
    internal static string? Create(Window? owner) => Run(new PasswordWindow(create: true, wrong: false), owner);

    /// <summary>A senha de um backup existente. <paramref name="wrong"/> = a anterior não serviu. null = cancelou.</summary>
    internal static string? Ask(Window? owner, bool wrong) => Run(new PasswordWindow(create: false, wrong), owner);

    /// <summary>O que falta para a senha nova valer; null = pode seguir. Espaços contam: a senha vai como foi digitada.</summary>
    internal static string? Problem(string a, string b)
        => BackupLock.Problem(a) ?? (a != b ? "As duas senhas não são iguais." : null);

    static string? Run(PasswordWindow window, Window? owner)
    {
        // Um dono que não está na tela não serve de referência (e o WPF recusa o que nunca abriu).
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.ShowInTaskbar = false;
        }
        window.ShowDialog();
        return window.Result;
    }
}

/// <summary>A janelinha da senha, com a mesma moldura escura dos Ajustes.</summary>
internal sealed class PasswordWindow : Window
{
    const double Corner = 8, Side = 24;

    readonly bool _create;
    readonly TextBlock _error;
    readonly Border _frame = new() { BorderBrush = K.CardStroke, BorderThickness = new Thickness(1) };

    internal PasswordBox First { get; }
    /// <summary>A repetição; só existe ao criar.</summary>
    internal PasswordBox? Second { get; }
    internal Button Confirm { get; }
    internal Button Cancel { get; }
    internal string ErrorShown => _error.Visibility == Visibility.Visible ? _error.Text : "";
    internal string? Result { get; private set; }

    internal PasswordWindow(bool create, bool wrong)
    {
        _create = create;
        Title = create ? "Senha do backup" : "Abrir backup com senha";
        ScreenCapture.Watch(this);
        Icon = AppIcon.Window();
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = false;   // janela opaca: com camada em alpha o Windows desliga o ClearType
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = K.Card;
        Foreground = K.Fg;
        FontFamily = K.Font;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);

        var body = new StackPanel { Margin = new Thickness(Side, 20, Side, 20) };
        var head = SettingsUi.Wrapped(Title, 16, K.Fg, true);
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level1);
        body.Children.Add(head);
        body.Children.Add(SettingsUi.Wrapped(create ? $"Use pelo menos {PasswordDialog.MinLength} caracteres." : "Digite a senha deste backup.",
            12, K.Label).M(0, 4, 0, 0));

        First = Field(body, "Senha");
        if (create) Second = Field(body, "Repita a senha");

        // A linha já tem o lugar dela: os botões não pulam quando o aviso aparece.
        _error = SettingsUi.Wrapped("", 12, K.Orange);
        _error.MinHeight = 16;
        _error.Margin = new Thickness(0, 8, 0, 0);
        _error.Visibility = Visibility.Hidden;
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        body.Children.Add(_error);

        if (create)
            body.Children.Add(new Border
            {
                Background = K.Raised, BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 8, 0, 0),
                Child = SettingsUi.Wrapped("Sem esta senha ninguém abre o backup, nem nós. Se você a esquecer, não há como recuperar.", 12, K.Dim)
            });

        Cancel = SettingsUi.MakeButton("Cancelar", Close);
        Confirm = SettingsUi.MakeButton(create ? "Continuar" : "Abrir", Accept);
        Confirm.Margin = new Thickness(8, 0, 0, 0);
        Confirm.Background = K.Accent;
        Confirm.BorderBrush = Brushes.Transparent;
        ((TextBlock)Confirm.Content).Foreground = K.Ink;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(Cancel);
        buttons.Children.Add(Confirm);
        body.Children.Add(buttons);

        _frame.Child = body;
        Content = _frame;
        if (wrong) Warn(PasswordDialog.WrongText);

        // O botão focado trata o próprio Enter antes de chegar aqui: Enter em "Cancelar" continua cancelando.
        KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Accept();
            else Close();
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        SourceInitialized += (_, _) => Dress();
        Loaded += (_, _) => First.Focus();
        // A senha não fica nos campos depois que a janela some.
        Closed += (_, _) => { First.Clear(); Second?.Clear(); };
    }

    PasswordBox Field(Panel into, string label)
    {
        into.Children.Add(SettingsUi.Wrapped(label, 12.8, K.Dim).M(0, 12, 0, 6));
        var box = new PasswordBox
        {
            Background = K.Clear, BorderThickness = new Thickness(0), Foreground = K.Fg, CaretBrush = K.Fg, FontSize = K.Snap(13),
            SelectionBrush = K.Dim, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0)
        };
        AutomationProperties.SetName(box, label);
        var shell = new Border
        {
            Height = 36, CornerRadius = new CornerRadius(12), Background = K.Bg,
            BorderBrush = K.CardStroke, BorderThickness = new Thickness(1), Child = box
        };
        box.IsKeyboardFocusedChanged += (_, _) => shell.BorderBrush = box.IsKeyboardFocused ? K.Accent : K.CardStroke;
        // Voltou a digitar: o aviso anterior já não vale.
        box.PasswordChanged += (_, _) => { if (box.Password.Length > 0) _error.Visibility = Visibility.Hidden; };
        into.Children.Add(shell);
        return box;
    }

    void Warn(string problem)
    {
        _error.Text = problem;
        _error.Visibility = Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(_error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    void Accept()
    {
        string typed = First.Password;
        var problem = _create ? PasswordDialog.Problem(typed, Second!.Password) : typed.Length == 0 ? "Digite a senha." : null;
        if (problem != null)
        {
            Warn(problem);
            // O cursor volta para onde está o erro.
            (_create && BackupLock.Problem(typed) == null ? Second! : First).Focus();
            return;
        }
        Result = typed;
        Close();
    }

    /// <summary>Canto, borda e tema escuro do sistema, como nos Ajustes.</summary>
    void Dress()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int on = 1, none = unchecked((int)0xFFFFFFFE), round = 2;
            Native.DwmSetWindowAttribute(hwnd, 20, ref on, 4);
            Native.DwmSetWindowAttribute(hwnd, 34, ref none, 4);
            // O Windows 10 recusa o canto redondo e deixa a janela reta: a moldura acompanha.
            _frame.CornerRadius = new CornerRadius(Native.DwmSetWindowAttribute(hwnd, 33, ref round, 4) == 0 ? Corner : 0);
        }
        catch (Exception e) { Log.Write(e); }
    }
}
