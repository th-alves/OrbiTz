using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TzOrbity.Tests;

static partial class Program
{
    static void PasswordDialogTests()
    {
        Console.WriteLine("backup: diálogo da senha");
        string ten = "abcdefghij";
        Check("o mínimo é 10", PasswordDialog.MinLength == 10);
        Check("senha curta é recusada", PasswordDialog.Problem("abcdefghi", "abcdefghi")?.Contains("pelo menos 10") == true);
        Check("senha vazia é recusada como curta", PasswordDialog.Problem("", "")?.Contains("pelo menos") == true);
        string five = string.Concat(Enumerable.Repeat("e\u0301", 5));
        Check("emoji e acento decomposto valem um caractere cada", PasswordDialog.Problem("😀😀😀😀😀", "😀😀😀😀😀") != null
            && PasswordDialog.Problem(five, five) != null && PasswordDialog.Problem(five + five, five + five) == null);
        Check("caractere pela metade é recusado com uma frase", PasswordDialog.Problem("abcdefghij\ud83d", "abcdefghij\ud83d")?.Contains("inválido") == true);
        Check("senhas diferentes são recusadas", PasswordDialog.Problem(ten, ten + "x")?.Contains("não são iguais") == true);
        Check("exatamente 10 caracteres vale", PasswordDialog.Problem(ten, ten) == null);
        Check("espaços contam e não são aparados", PasswordDialog.Problem("  abc     ", "  abc     ") == null
            && PasswordDialog.Problem(ten + " ", ten) != null);
        Check("acentos valem e diferenciam", PasswordDialog.Problem("ação não é", "ação não é") == null
            && PasswordDialog.Problem("ação não é", "acao nao e") != null);

        // Fechar a última janela encerraria a aplicação dos testes.
        if (Application.Current == null) _ = new Application();
        var shutdown = Application.Current!.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var open = new List<Window>();
        try
        {
            static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            static void Press(UIElement on, Key key) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(on), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
            PasswordWindow Shown(bool create, bool wrong)
            {
                var w = new PasswordWindow(create, wrong) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
                open.Add(w);
                w.Show();
                Pump();
                return w;
            }
            static List<UIElement> Stops(DependencyObject node, List<UIElement>? found = null)
            {
                found ??= new();
                if (node is UIElement { Focusable: true, IsVisible: true } element && element is not Window
                    && KeyboardNavigation.GetIsTabStop(element) && (element as FrameworkElement)?.TemplatedParent is not Control) found.Add(element);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Stops(VisualTreeHelper.GetChild(node, i), found);
                return found;
            }
            static string Names(IEnumerable<UIElement> elements) => string.Join("|", elements.Select(AutomationProperties.GetName));

            var create = Shown(true, false);
            Check("criar: título, nomes e ordem do Tab", create.Title == "Senha do backup" && Names(Stops(create)) == "Senha|Repita a senha|Cancelar|Continuar", Names(Stops(create)));
            Check("criar: abre sem aviso", create.ErrorShown == "");
            create.First.Password = create.Second!.Password = "curta";
            Press(create.First, Key.Enter);
            Check("Enter com senha curta avisa e não fecha", create.IsVisible && create.Result == null && create.ErrorShown.Contains("pelo menos 10"), create.ErrorShown);
            create.First.Password = ten;
            Check("voltar a digitar tira o aviso", create.ErrorShown == "");
            create.Second.Password = ten + "x";
            create.Confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check("Continuar com senhas diferentes avisa e não fecha", create.IsVisible && create.ErrorShown.Contains("não são iguais"), create.ErrorShown);
            string exact = " senha com acentuação ";
            create.First.Password = create.Second.Password = exact;
            Press(create.Second, Key.Enter);
            Check("Enter com a senha válida devolve exatamente o digitado", !create.IsVisible && create.Result == exact, $"[{create.Result}]");
            Check("ao fechar, os campos são limpos", create.First.Password == "" && create.Second.Password == "");

            var ask = Shown(false, false);
            Check("abrir: um campo só, sem aviso", ask.Title == "Abrir backup com senha" && ask.Second == null && ask.ErrorShown == "" && Names(Stops(ask)) == "Senha|Cancelar|Abrir", Names(Stops(ask)));
            Press(ask.First, Key.Enter);
            Check("abrir: senha vazia não passa", ask.IsVisible && ask.ErrorShown.Length > 0);
            ask.First.Password = "abc";
            Press(ask.First, Key.Escape);
            Check("Esc fecha sem devolver nada", !ask.IsVisible && ask.Result == null && ask.First.Password == "");

            var again = Shown(false, true);
            Check("senha errada mostra o aviso", again.ErrorShown == "Senha incorreta ou arquivo danificado. Tente de novo.", again.ErrorShown);
            again.Cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check("Cancelar devolve nada", !again.IsVisible && again.Result == null);

            // O caminho de verdade: modal sobre um dono, respondido pela fila do dispatcher.
            var owner = new Window { Width = 600, Height = 500, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
            open.Add(owner);
            owner.Show();
            string? Answer(Func<string?> dialog, Action<PasswordWindow> act)
            {
                bool owned = false;
                Dispatcher.CurrentDispatcher.BeginInvoke(() =>
                {
                    var w = Application.Current!.Windows.OfType<PasswordWindow>().Single(x => x.IsVisible);
                    owned = w.Owner == owner && !w.ShowInTaskbar;
                    try { act(w); }
                    finally { w.Close(); }
                }, DispatcherPriority.ApplicationIdle);
                var result = dialog();
                Check("o diálogo abre preso à janela de quem pediu", owned);
                return result;
            }
            Check("Create devolve a senha confirmada", Answer(() => PasswordDialog.Create(owner),
                w => { w.First.Password = w.Second!.Password = ten; Press(w.First, Key.Enter); }) == ten);
            Check("Ask devolve null no Esc", Answer(() => PasswordDialog.Ask(owner, false), w => Press(w.First, Key.Escape)) == null);
        }
        finally
        {
            foreach (var w in open) w.Close();
            Application.Current.ShutdownMode = shutdown;
        }
    }
}
