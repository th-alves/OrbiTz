using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TzOrbity;

/// <summary>
/// O que muda entre as listas arrastáveis: formato do arraste (para uma não aceitar o item da outra), ordem atual,
/// os dois movimentos e as palavras do menu.
/// </summary>
public sealed record DragGroup(string Format, Func<IEnumerable<string>> Order, Action<IEnumerable<string>> Commit,
    Action<string, int> MoveTo, Action<string, int> Move, string Up, string Down, string First);

/// <summary>
/// Lista arrastável, sem saber o que há dentro dela: o item pode ser solto em qualquer ponto do painel — sobre outro
/// item, no vão entre dois ou no espaço vazio do fim. Quem usa diz em que eixo a lista cresce e como acender o vizinho
/// como destino.
/// Nasceu em Configurações &gt; Módulos e agora serve também à barra da ilha: um gesto só para o app inteiro, em vez de
/// um arraste por tela.
/// </summary>
public static class DragList
{
    /// <summary>
    /// Liga o painel inteiro ao arraste. Quem aceita o drop é o painel, nunca o item: sem <c>AllowDrop</c> aqui o WPF
    /// pede o destino ao painel de trás (que só aceita arquivos) e o cursor vira o sinal de bloqueio.
    /// </summary>
    /// <param name="vertical">Lista em coluna (a barra da ilha): a metade que decide o destino é a de cima/baixo.</param>
    /// <param name="mark">Acende o item vizinho como destino (e apaga o anterior).</param>
    /// <param name="refresh">Remonta a lista. Pode ser <c>null</c> quando a própria gravação já remonta — é o caso
    /// da barra da ilha, que se reconstrói no `Settings.Apply` do `Commit`; pedir de novo montava duas vezes.</param>
    public static void Attach(Panel panel, DragGroup group, bool vertical, Action<UIElement, bool> mark,
        Action? refresh, Action<List<string>> onMoved)
    {
        panel.AllowDrop = true;
        panel.Background = Brushes.Transparent;      // sem pincel o vão entre dois itens não recebe o arraste
        if (!vertical) panel.MinHeight = 44;         // faixa livre abaixo da última linha: também é destino válido

        UIElement? hot = null;
        var sv = Ancestor<ScrollViewer>(panel);
        Point ptr = default;                          // última posição do ponteiro, medida na rolagem da lista
        long beat = 0;
        var scroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };

        void ClearHot() { if (hot != null) { mark(hot, false); hot = null; } }

        // Índice de inserção: o item sob o ponteiro manda; fora de todos (vão, espaço vazio, além do último) vale o
        // mais próximo, pela borda mais perto do ponteiro.
        int InsertAt(Point p)
        {
            int at = 0, best = -1;
            double bestDist = double.MaxValue;
            for (int i = 0; i < panel.Children.Count; i++)
            {
                if (panel.Children[i] is not FrameworkElement el) continue;
                var r = el.TransformToAncestor(panel).TransformBounds(new Rect(el.RenderSize));
                bool after = vertical ? p.Y > r.Top + r.Height / 2 : p.X > r.Left + r.Width / 2;
                if (r.Contains(p)) return i + (after ? 1 : 0);
                double dx = Math.Max(Math.Max(r.Left - p.X, 0), p.X - r.Right);
                double dy = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
                double d = dx * dx + dy * dy;
                if (d >= bestDist) continue;
                bestDist = d; best = i;
                at = vertical ? (p.Y > r.Bottom ? i + 1 : i)
                              : (p.Y > r.Bottom ? i + 1 : p.Y < r.Top ? i : i + (after ? 1 : 0));
            }
            return best < 0 ? 0 : at;
        }

        // Uma lista mais alta que a área visível (a seção do Início, a barra com muitos módulos) não deixa levar um
        // item de cima para baixo num gesto só. O tique para sozinho quando o arraste para de mandar posições.
        scroll.Tick += (_, _) =>
        {
            if (sv == null || Environment.TickCount64 - beat > 400) { scroll.Stop(); return; }
            const double edge = 46, step = 16;
            double dy = ptr.Y < edge ? -step : ptr.Y > sv.ActualHeight - edge ? step : 0;
            if (Math.Abs(dy) < 0.1) return;
            double to = Math.Clamp(sv.VerticalOffset + dy, 0, sv.ScrollableHeight);
            if (Math.Abs(to - sv.VerticalOffset) < 0.5) return;
            sv.ScrollToVerticalOffset(to);
        };

        panel.DragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(group.Format)) return;      // outro arraste (arquivo, texto) segue o caminho normal
            e.Effects = DragDropEffects.Move;                      // nunca "bloqueado" dentro da própria lista
            e.Handled = true;
            beat = Environment.TickCount64;
            if (sv != null) ptr = e.GetPosition(sv);
            if (!scroll.IsEnabled) scroll.Start();
            int at = InsertAt(e.GetPosition(panel));
            var want = panel.Children.Count == 0 ? null : panel.Children[Math.Min(at, panel.Children.Count - 1)];
            if (ReferenceEquals(want, hot)) return;
            ClearHot();
            hot = want;
            if (hot != null) mark(hot, true);
        };
        panel.DragLeave += (_, _) => { ClearHot(); scroll.Stop(); };
        panel.Drop += (_, e) =>
        {
            ClearHot();
            scroll.Stop();
            if (e.Data.GetData(group.Format) is not string src) return;
            e.Handled = true;
            var before = group.Order().ToList();
            int at = InsertAt(e.GetPosition(panel));       // o ponteiro só existe neste evento
            // Gravar e remontar só depois que o drop terminar: o item de origem ainda está na árvore agora, e a
            // gravação pode remontar a lista (a barra da ilha remonta pelo `Settings.Apply` do próprio `Commit`).
            panel.Dispatcher.InvokeAsync(() =>
            {
                group.MoveTo(src, at);
                refresh?.Invoke();
                if (!group.Order().SequenceEqual(before)) onMoved(before);
            });
        };
    }

    /// <summary>
    /// Começa o arraste do item depois de 6 px, para um clique curto continuar sendo clique — na barra da ilha clicar
    /// continua trocando de página; só o gesto arrastado reordena.
    /// </summary>
    /// <param name="skip">Parte do item que não arrasta: o interruptor do cartão continua sendo só interruptor.</param>
    public static void DragSource(FrameworkElement el, DragGroup group, string id, Func<object, bool>? skip = null)
    {
        Point down = default; bool armed = false;
        el.PreviewMouseLeftButtonDown += (_, e) => { armed = skip?.Invoke(e.OriginalSource) != true; down = e.GetPosition(el); };
        // Soltar sem arrastar desarma: senão um clique antigo voltaria a valer quando o mouse passasse por cima
        // deste item com o botão pressionado (arrastando outro).
        el.PreviewMouseLeftButtonUp += (_, _) => armed = false;
        el.PreviewMouseMove += (_, e) =>
        {
            if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
            var d = e.GetPosition(el) - down;
            if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
            armed = false;
            DragDrop.DoDragDrop(el, new DataObject(group.Format, id), DragDropEffects.Move);
        };
    }

    /// <summary>Destino do arraste e foco do teclado num cartão: borda acesa (os itens da barra usam outro marcador).</summary>
    public static void Tint(UIElement el, bool hot)
    {
        if (el is not Border b) return;
        b.BorderBrush = hot ? K.Accent : K.Stroke;
        b.BorderThickness = new Thickness(hot ? 1.5 : 1);
    }

    /// <summary>Primeiro ancestral do tipo pedido (a rolagem da lista, por exemplo).</summary>
    public static T? Ancestor<T>(DependencyObject? d)
        where T : DependencyObject
    {
        for (var p = d; p != null; p = p is Visual ? VisualTreeHelper.GetParent(p) : LogicalTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }
}
