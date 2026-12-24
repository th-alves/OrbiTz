using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace TzOrbity;

/// <summary>
/// Harness de verificação visual (uso de desenvolvimento). Renderiza a ilha em PNG no estado pedido,
/// sem depender de alguém olhando a tela a cada mudança:
///   TzOrbity.exe --shot pasta\ [--state collapsed|banner|expanded] [--page media] [--scale 1.5] [--style floating]
///   TzOrbity.exe --shot pasta\ --look liquid|dark|solid                (confere um tema sem mexer nas preferências)
///   TzOrbity.exe --shot pasta\ --dpi 150                       (um caso, em 150% de DPI)
///   TzOrbity.exe --shot pasta\ --matrix [--state expanded]     (4 DPIs × Clássico/Flutuante)
///   TzOrbity.exe --shot pasta\ --comet [--intensity discreet|natural|expressive] [--accent id] [--style classic]
///       (abertura com cometa, offscreen: quadros e folha-escuro/claro.png)
///   TzOrbity.exe --shot pasta\ --state expanded --page mixer --demo [--battery 15|80+|none]   (seção com dados de mentira)
///   TzOrbity.exe --shot pasta\ --state expanded --page ai --live-agents   (agentes de IA reais deste PC)
///   TzOrbity.exe --shot pasta\ --cycle pasta\ --offscreen [--anim fluid|elastic|crystal|precise|bubble] [--motion discreet|natural|expressive] [--collapse instant|fast|smooth]
///   TzOrbity.exe --shot pasta\ --eyes [--scale 2]             (olhos da pílula, offscreen: folha-olhos.png)
///   TzOrbity.exe --shot pasta\ --comet --live                  (na tela: capturas, custo e interrupções em comet.txt)
/// A janela é criada fora do fluxo normal (sem mutex, sem bandeja, sem serviços) e fecha ao terminar.
/// A matriz roda com <see cref="IslandWindow.RenderOnly"/>: nenhuma janela aparece no desktop e a tela não é
/// capturada, então é seguro rodar em CI (e o código de saída vira 1 se algum caso sair em branco).
public static class Shot
{
    /// <summary>--hover: pinta já no primeiro quadro os realces de mouse que o app desenha em camada própria
    /// (linhas de Volume/Brilho e células de aparelho). O estado de hover de botão por template do WPF depende do
    /// IsMouseOver, que é somente leitura e dirigido pelo gerenciador de entrada — esse não sai em PNG.
    public static bool ForcedHover { get; private set; }

    public readonly record struct Args(string Dir, string State, string? Page, double Scale, double Dpi, bool Matrix, string? Look, bool Fixture, bool Hover, bool Dump, string? FocusName)
    {
        /// <summary>Densidades que o Windows entrega de verdade (100%, 125%, 150% e 200%).</summary>
        public static readonly int[] Dpis = { 100, 125, 150, 200 };
        /// <summary>Pixels por DIP: --dpi tem prioridade sobre --scale.</summary>
        public double EffectiveScale => Dpi > 0 ? Dpi / 100 : Scale;
    }

    public static Args? Parse(string[] a)
    {
        int i = Array.IndexOf(a, "--shot");
        if (i < 0 || i + 1 >= a.Length) return null;
        string? Val(string k) { int j = Array.IndexOf(a, k); return j >= 0 && j + 1 < a.Length ? a[j + 1] : null; }
        double scale = double.TryParse(Val("--scale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sc) && sc > 0 ? sc : 1;
        double dpi = double.TryParse(Val("--dpi"), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Clamp(d, 50, 400) : 0;
        ForcedHover = a.Contains("--hover");
        return new Args(a[i + 1], (Val("--state") ?? "collapsed").ToLowerInvariant(), Val("--page"),
            Math.Clamp(scale, 0.5, 3), dpi, a.Contains("--matrix"), Val("--look")?.ToLowerInvariant(), a.Contains("--fixture"),
            ForcedHover, a.Contains("--dump"), Val("--focus"));
    }

    /// <summary>
    /// Dump da árvore visual em texto: a régua objetiva de padronização (padding, raio, espessura de borda,
    /// altura de botão/pílula, tamanho e peso de texto de cada cartão). Comparar páginas por PNG é aproximado;
    /// isto lê os valores que o layout usou de verdade.
    /// </summary>
    public static string DumpTree(FrameworkElement root, string path)
    {
        var sb = new StringBuilder();
        Walk(root, 0);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
        return path;

        void Walk(DependencyObject node, int depth)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is FrameworkElement fe) Line(fe, depth);
                Walk(child, depth + 1);
            }
        }

        void Line(FrameworkElement fe, int depth)
        {
            // Clip de layout: quando um filho é maior que o espaço que recebeu, o WPF o recorta em
            // retângulo (sempre à direita/embaixo). É a causa de traço de anel/borda "comido" num
            // canto só — invisível em dump de tamanhos, visível aqui.
            var clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(fe)?.Bounds
                       ?? fe.Clip?.Bounds;
            if (clip is { } r && r.Width > 0 && r.Height > 0)
                sb.Append(new string(' ', depth * 2)).Append("CLIP ").Append(fe.GetType().Name)
                  .Append($" {fe.ActualWidth:0.#}x{fe.ActualHeight:0.#} ").AppendLine($"em {r.Left:0.#},{r.Top:0.#} {r.Width:0.#}x{r.Height:0.#}");
            string? extra = fe switch
            {
                // Camada de realce de mouse (Tag "hover-row"): a régua do hover. Sem isto o dump não via o
                // Border transparente (sem altura fixa, sem texto) e a comparação Volume × Brilho ficava no olho.
                Border b when b.Tag is "hover-row" =>
                    $"REALCE DE HOVER classe={b.GetType().Name} raio={b.CornerRadius.TopLeft:0.#} inset={T(b.Margin)}",
                Border b when b.CornerRadius.TopLeft >= 18 =>
                    $"CARD raio={b.CornerRadius.TopLeft:0.#} pad={T(b.Padding)} borda={b.BorderThickness.Left:0.#}",
                Border b when b.CornerRadius.TopLeft >= 10 && b.Height is > 0 and <= 34 =>
                    $"pilula h={b.Height:0.#} raio={b.CornerRadius.TopLeft:0.#}",
                Button bt => $"btn h={(double.IsNaN(bt.Height) ? bt.ActualHeight : bt.Height):0.#} pad={T(bt.Padding)}",
                TextBlock t => $"txt {t.FontSize:0.#}/{t.FontWeight}",
                PillSlider s => $"slider h={s.Height:0.#}",
                _ => null
            };
            if (extra == null) return;
            // Y absoluto em DIP: é a régua dos vãos. Medir vão por pixel depende de threshold e de tinta
            // (texto tem entrelinha, pílula escura não passa do limite) — aqui o valor é o do layout.
            double x = 0, y = 0;
            try { var p = fe.TranslatePoint(new Point(0, 0), root); x = p.X; y = p.Y; } catch (InvalidOperationException) { }
            sb.Append(new string(' ', depth * 2)).Append(fe.GetType().Name).Append(' ')
              .Append($"{fe.ActualWidth:0.#}x{fe.ActualHeight:0.#} ").Append($"em {x:0.#},{y:0.#} ").AppendLine(extra);
        }

        static string T(Thickness t) => $"{t.Left:0.#},{t.Top:0.#},{t.Right:0.#},{t.Bottom:0.#}";
    }

    /// <summary>
    /// --measure: um retângulo por controle com rótulo (chip, botão, item da barra lateral) e o retângulo do
    /// TextBlock dele, os dois em px de tela. É a régua da centralização: o script de medição lê a tinta do texto
    /// dentro do retângulo do controle no mesmo PNG e compara as folgas de cima e de baixo.
    /// </summary>
    public static string DumpLabels(FrameworkElement root, string path, double scale)
    {
        var sb = new StringBuilder();
        sb.AppendLine("texto|cx|cy|cw|ch|borda|tx|ty|tw|th");
        var seen = new HashSet<string>();
        Walk(root, false);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
        return path;

        // A prévia da ilha é um desenho, não um controle com rótulo: a subárvore dela fica de fora.
        void Walk(DependencyObject node, bool inPreview)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                bool skip = inPreview || child is IslandPreview;
                if (child is FrameworkElement fe && !skip) Line(fe);
                Walk(child, skip);
            }
        }

        void Line(FrameworkElement fe)
        {
            double h = fe.ActualHeight, w = fe.ActualWidth;
            // Controle com rótulo: chip, pílula, tile e botão. Container de linha (Grid/StackPanel) fica de fora:
            // dentro de um cartão ele muda de altura conforme o conteúdo e não é um controle com rótulo só.
            bool isControl = fe is Border or Button;
            if (!isControl || h < 20 || h > 60 || w < 30) return;
            var tb = Text(fe);
            if (tb == null || fe is IslandPreview) return;
            // Linha com ícone + rótulo + valor (Início, Mixer, Sistema): a régua vale para a linha inteira,
            // então o retângulo do texto é a união dos textos dela.
            var (tx, ty, tw, th2) = Union(fe);
            if (th2 <= 0 || th2 > 26) return;   // duas linhas (nome + estado) não medem centragem de rótulo
            var (cx, cy) = At(fe);
            int border = fe is Border b ? (int)Math.Round(b.BorderThickness.Left * scale) : 0;
            string line = $"{tb.Text}|{Px(cx)},{Px(cy)},{Px(w)},{Px(h)}|{border}|{Px(tx)},{Px(ty)},{Px(tw)},{Px(th2)}|{Layer(tb)}";
            if (seen.Add(line)) sb.AppendLine(line);
        }

        // Camada sobre o texto: OpacityMask, Opacity parcial ou RenderTransform em qualquer ancestral
        // rasterizam a subárvore e desligam o ClearType. É o outro defeito do print (texto com AA cinza).
        string Layer(Visual leaf)
        {
            for (DependencyObject? p = VisualTreeHelper.GetParent(leaf); p != null && !ReferenceEquals(p, root); p = VisualTreeHelper.GetParent(p))
            {
                if (p is not FrameworkElement fe) continue;
                if (fe.OpacityMask != null) return "MASK:" + fe.GetType().Name;
                if (fe.Opacity < 0.99) return "OPAC";
                if (fe.RenderTransform is { } rt && !IsIdentity(rt)) return "XFORM";
            }
            return "ok";
        }

        static bool IsIdentity(Transform t)
        {
            var m = t.Value;
            return Math.Abs(m.M11 - 1) < 0.001 && Math.Abs(m.M22 - 1) < 0.001
                && Math.Abs(m.M12) < 0.001 && Math.Abs(m.M21) < 0.001
                && Math.Abs(m.OffsetX) < 0.01 && Math.Abs(m.OffsetY) < 0.01;
        }

        (double X, double Y) At(FrameworkElement fe)
        {
            try { var p = fe.TranslatePoint(new Point(0, 0), root); return (p.X, p.Y); }
            catch (InvalidOperationException) { return (0, 0); }
        }

        int Px(double dip) => (int)Math.Round(dip * scale);

        (double X, double Y, double W, double H) Union(FrameworkElement fe)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            void Acc(DependencyObject node)
            {
                int n = VisualTreeHelper.GetChildrenCount(node);
                for (int i = 0; i < n; i++)
                {
                    var ch = VisualTreeHelper.GetChild(node, i);
                    if (ch is TextBlock t && t.Text.Length > 0 && t.FontSize >= 9 && !t.FontFamily.Source.Contains("Fluent"))
                    {
                        var (x, y) = At(t);
                        x0 = Math.Min(x0, x); y0 = Math.Min(y0, y);
                        x1 = Math.Max(x1, x + t.ActualWidth); y1 = Math.Max(y1, y + t.ActualHeight);
                    }
                    Acc(ch);
                }
            }
            Acc(fe);
            if (x1 < x0) { var (x, y) = At(fe); return (x, y, 0, 0); }
            return (x0, y0, x1 - x0, y1 - y0);
        }

        static bool HasShape(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var ch = VisualTreeHelper.GetChild(node, i);
                if (ch is System.Windows.Shapes.Path or IslandPreview) return true;
                if (HasShape(ch)) return true;
            }
            return false;
        }

        static int Texts(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node), c = 0;
            for (int i = 0; i < n; i++)
            {
                var ch = VisualTreeHelper.GetChild(node, i);
                if (ch is TextBlock t && t.Text.Length > 0 && !t.FontFamily.Source.Contains("Fluent")) c++;
                c += Texts(ch);
            }
            return c;
        }

        // O rótulo é o primeiro texto visível do controle; glifos de ícone (Segoe Fluent) não contam.
        static TextBlock? Text(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(node, i);
                if (c is TextBlock t && t.Text.Length > 0 && t.FontSize >= 9
                    && !t.FontFamily.Source.Contains("Fluent") && !t.FontFamily.Source.Contains("MDL2"))
                    return t;
                if (c is Button bt && bt.Content is string s && s.Length > 0) return null;
                if (Text(c) is { } found) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// --measure: um registro por cartão de Configurações (raio 24 + CardPad) com a altura real, a altura do
    /// conteúdo e as sobras. É a régua do "cartão com muito espaço sobrando": o cartão fecha logo depois do
    /// conteúdo (sobra no fim = CardPad.Bottom) e o conteúdo usa a largura útil (sobra lateral = CardPad.Left).
    /// </summary>
    public static string DumpCards(FrameworkElement root, string path, double scale)
    {
        var sb = new StringBuilder();
        sb.AppendLine("cartao|altura_dip|altura_px|conteudo_dip|sobra_fim_dip|sobra_fim_px|sobra_esq_dip|sobra_dir_dip|filhos");
        Walk(root);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
        return path;

        void Walk(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var ch = VisualTreeHelper.GetChild(node, i);
                if (ch is Border b && IsCard(b)) Line(b);
                Walk(ch);
            }
        }

        static bool IsCard(Border b) =>
            b.Child is StackPanel && (b.CornerRadius.TopLeft == SettingsUi.CardRadius
            || b.CornerRadius.TopLeft >= K.Radius - 0.5
            && Math.Abs(b.Padding.Left - K.CardPad.Left) < 0.01 && Math.Abs(b.Padding.Top - K.CardPad.Top) < 0.01);

        void Line(Border card)
        {
            var inner = (FrameworkElement)card.Child;
            var (cx, cy) = At(card);
            var (ix, iy) = At(inner);
            double h = card.ActualHeight, w = card.ActualWidth;
            double bottom = cy + h - (iy + inner.ActualHeight);
            sb.AppendLine($"{Title(card) ?? "?"}|{h:0.#}|{Math.Round(h * scale)}|{inner.ActualHeight:0.#}|" +
                          $"{bottom:0.#}|{Math.Round(bottom * scale)}|{ix - cx:0.#}|{cx + w - (ix + inner.ActualWidth):0.#}|{((Panel)inner).Children.Count}");
        }

        (double X, double Y) At(FrameworkElement fe)
        {
            try { var p = fe.TranslatePoint(new Point(0, 0), root); return (p.X, p.Y); }
            catch (InvalidOperationException) { return (0, 0); }
        }

        // Título do cartão: o primeiro texto visível (os glifos de ícone usam a fonte Fluent e não contam).
        static string? Title(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(node, i);
                if (c is TextBlock t && t.Text.Length > 0 && !t.FontFamily.Source.Contains("Fluent") && !t.FontFamily.Source.Contains("MDL2"))
                    return t.Text;
                if (Title(c) is { } found) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// --measure: por cartão, cada linha (filho direto do corpo) com a ocupação horizontal em % da largura útil.
    /// A ocupação é o vão entre a PRIMEIRA e a ÚLTIMA tinta da linha (texto, chip, pílula, campo), não a caixa do
    /// painel: um Grid estica até a borda mesmo com o conteúdo só à esquerda, e a caixa mentiria. Linha com
    /// ocupação abaixo de 90% é uma faixa vazia à direita.
    /// </summary>
    public static string DumpRows(FrameworkElement root, string path, double scale)
    {
        var sb = new StringBuilder();
        sb.AppendLine("cartao|linha|rotulo|ocupacao_pct|inicio_dip|fim_dip|largura_util_dip|largura_util_px");
        Walk(root);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
        return path;

        void Walk(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var ch = VisualTreeHelper.GetChild(node, i);
                if (ch is Border b && IsCard(b)) Lines(b);
                Walk(ch);
            }
        }

        static bool IsCard(Border b) =>
            b.Child is StackPanel && (b.CornerRadius.TopLeft == SettingsUi.CardRadius
            || b.CornerRadius.TopLeft >= K.Radius - 0.5
            && Math.Abs(b.Padding.Left - K.CardPad.Left) < 0.01 && Math.Abs(b.Padding.Top - K.CardPad.Top) < 0.01);

        (double X, double Y) At(FrameworkElement fe)
        {
            try { var p = fe.TranslatePoint(new Point(0, 0), root); return (p.X, p.Y); }
            catch (InvalidOperationException) { return (0, 0); }
        }

        void Lines(Border card)
        {
            if (card.Child is not StackPanel outer) return;
            var body = outer.Children.OfType<Panel>().LastOrDefault();
            if (body == null) return;
            var (ix, _) = At(body);
            double width = body.ActualWidth;
            if (width <= 0) return;
            string title = Title(card) ?? "?";
            int row = 0;
            foreach (UIElement child in body.Children)
            {
                row++;
                if (Ink(child) is not { } ink) { sb.AppendLine($"{title}|{row}|(oculto)|0|0|0|{width:0.#}|{Math.Round(width * scale)}"); continue; }
                double left = ink.Left - ix, right = ink.Right - ix;
                double span = Math.Max(0, right - left);
                double pct = Math.Clamp(span / width * 100, 0, 100);
                sb.AppendLine($"{title}|{row}|{Label(child)}|{pct:0}|{left:0.#}|{right:0.#}|{width:0.#}|{Math.Round(width * scale)}");
            }
        }

        // Título do cartão: o primeiro texto visível (os glifos de ícone usam a fonte Fluent e não contam).
        static string? Title(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(node, i);
                if (c is TextBlock t && t.Text.Length > 0 && !t.FontFamily.Source.Contains("Fluent") && !t.FontFamily.Source.Contains("MDL2"))
                    return t.Text;
                if (Title(c) is { } found) return found;
            }
            return null;
        }

        // Tinta da linha: menor esquerda e maior direita entre as folhas visíveis. Um painel com filhos conta pelos
        // filhos, nunca pela própria caixa esticada.
        (double Left, double Right)? Ink(DependencyObject node)
        {
            if (node is FrameworkElement fe && (fe.ActualWidth <= 0 || fe.ActualHeight <= 0 || fe.Visibility != Visibility.Visible)) return null;
            (double Left, double Right)? res = null;
            int n = VisualTreeHelper.GetChildrenCount(node);
            if (n == 0 && node is UIElement u)
            {
                var a = Bounds(u);
                return a.Width > 0 ? (a.Left, a.Right) : null;
            }
            for (int i = 0; i < n; i++)
                if (Ink(VisualTreeHelper.GetChild(node, i)) is { } r)
                    res = res is { } cur ? (Math.Min(cur.Left, r.Left), Math.Max(cur.Right, r.Right)) : r;
            return res;
        }

        Rect Bounds(UIElement u)
        {
            try
            {
                var p0 = u.TranslatePoint(new Point(0, 0), root);
                var p1 = u.TranslatePoint(new Point(((FrameworkElement)u).ActualWidth, ((FrameworkElement)u).ActualHeight), root);
                return new Rect(p0, p1);
            }
            catch (InvalidOperationException) { return Rect.Empty; }
        }

        static string Label(DependencyObject node)
        {
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(node, i);
                if (c is TextBlock t && t.Text.Length > 0 && !t.FontFamily.Source.Contains("Fluent") && !t.FontFamily.Source.Contains("MDL2"))
                    return t.Text.Length > 34 ? t.Text[..34] : t.Text;
                string s = Label(c);
                if (s.Length > 0) return s;
            }
            return "";
        }
    }

    /// <summary>--focus &lt;nome&gt;: leva o foco de teclado a um controle pelo nome de automação e liga as pistas
    /// de teclado, para o anel de foco sair no PNG como sairia depois de um Tab.</summary>
    public static bool FocusBy(FrameworkElement root, string name)
    {
        if (Find(root) is not { } el) return false;
        ShowCues(root);
        if (Window.GetWindow(root) is { } win)
        {
            win.Activate();
            win.Focus();
            FocusManager.SetFocusedElement(win, el);
        }
        bool ok = el.Focus();
        Keyboard.Focus(el);
        var layerEl = System.Windows.Documents.AdornerLayer.GetAdornerLayer(el);
        var layerRoot = System.Windows.Documents.AdornerLayer.GetAdornerLayer(root);
        Log.Write($"shot: focus {el.GetType().Name} ok={ok} kbFocus={el.IsKeyboardFocused} ativo={Window.GetWindow(root)?.IsActive} " +
                  $"camadaEl={(layerEl != null)} camadaRoot={(layerRoot != null)} adornos={layerEl?.GetAdorners(el)?.Length ?? -1}");
        return true;

        FrameworkElement? Find(DependencyObject node)
        {
            if (node is FrameworkElement fe && fe.Focusable && string.Equals(AutomationProperties.GetName(fe), name, StringComparison.CurrentCultureIgnoreCase))
                return fe;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                if (Find(VisualTreeHelper.GetChild(node, i)) is { } hit) return hit;
            return null;
        }
    }

    /// <summary>
    /// Liga as pistas de teclado (o que o WPF chama de ShowKeyboardCues) para o anel de foco sair no PNG como
    /// depois de um Tab. A propriedade é interna no WPF e o WPF só a liga pelo gerenciador de entrada, então o
    /// harness a escreve por reflexão — é código de desenvolvimento, não caminho de produto.
    /// </summary>
    static void ShowCues(DependencyObject root)
    {
        const BindingFlags F = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        // EnableKeyboardCues(elemento, true) é o caminho que o próprio WPF usa quando chega um Tab; é ele que
        // faz o anel de foco ser desenhado. Escrever só o DP (ShowKeyboardCuesProperty) é coagido de volta.
        if (typeof(KeyboardNavigation).GetMethod("EnableKeyboardCues", F) is { } m)
        {
            m.Invoke(null, new object[] { root, true });
            Log.Write("shot: pistas de teclado ligadas");
            return;
        }
        var prop = typeof(KeyboardNavigation).GetField("ShowKeyboardCuesProperty", F)?.GetValue(null) as DependencyProperty;
        if (prop != null) { root.SetValue(prop, true); Log.Write("shot: pistas de teclado ligadas (DP)"); }
        else Log.Write("shot: ShowKeyboardCuesProperty nao encontrada");
    }

    /// <summary>
    /// Recorta um PNG já salvo. É o método de comparação por painel do harness: a medida sai do mesmo arquivo
    /// que o render, então crop e tela inteira nunca discordam.
    /// </summary>
    public static string Crop(string source, string path, Int32Rect rect)
    {
        using var fs = File.OpenRead(source);
        var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var r = new Int32Rect(
            Math.Clamp(rect.X, 0, Math.Max(0, frame.PixelWidth - 1)),
            Math.Clamp(rect.Y, 0, Math.Max(0, frame.PixelHeight - 1)),
            Math.Clamp(rect.Width, 1, Math.Max(1, frame.PixelWidth - Math.Clamp(rect.X, 0, frame.PixelWidth - 1))),
            Math.Clamp(rect.Height, 1, Math.Max(1, frame.PixelHeight - Math.Clamp(rect.Y, 0, frame.PixelHeight - 1))));
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new CroppedBitmap(frame, r)));
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var outFs = File.Create(path);
        enc.Save(outFs);
        return path;
    }

    /// <summary>Tamanho real do PNG e fração de pixels com alfa (o quanto foi de fato desenhado).</summary>
    public readonly record struct Info(int Width, int Height, double Ink);

    /// <summary>
    /// Relê um PNG do harness para provar que ele não saiu em branco. Sem isto a matriz "passava" mesmo
    /// quando a janela era criada e nada era desenhado — o arquivo existia, só com o fundo transparente.
    /// </summary>
    public static Info Inspect(string path)
    {
        using var fs = File.OpenRead(path);
        var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);
        int ink = 0, total = 0;
        for (int y = 0; y < h; y += 3)                 // amostragem: o suficiente para detectar tela vazia
            for (int x = 0; x < w; x += 3)
            {
                total++;
                if (px[y * stride + x * 4 + 3] > 8) ink++;
            }
        return new Info(w, h, total == 0 ? 0 : (double)ink / total);
    }

    /// <summary>
    /// Capa sintética para o harness de fixtures: um degradê reconhecível, sem depender de Spotify/YouTube.
    /// Devolve exatamente a proporção pedida (é ela que a tela de Mídia usa para dimensionar a caixa).
    /// </summary>
    public static BitmapImage SyntheticCover(int width, int height)
    {
        var bmp = Pixels(width, height);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        ms.Position = 0;
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }

    /// <summary>Quadro falso de câmera (4:3, 16:9...) para o espelho ser verificável sem webcam.</summary>
    public static WriteableBitmap SyntheticFrame(int width, int height) => Pixels(width, height);

    static WriteableBitmap Pixels(int width, int height)
    {
        int w = Math.Max(1, width), h = Math.Max(1, height), stride = w * 4;
        var px = new byte[stride * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * stride + x * 4;
                px[i] = (byte)(40 + 190 * x / w);          // B
                px[i + 1] = (byte)(30 + 170 * y / h);      // G
                px[i + 2] = (byte)(210 - 150 * y / h);     // R
                px[i + 3] = 255;
            }
        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, w, h), px, stride, 0);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>
    /// Renderiza sem composição de tela (RenderTargetBitmap). Com scale &gt; 1 o mesmo layout é desenhado
    /// com mais pixels — é o que um monitor de 150% faz com a ilha de verdade.
    /// Com <paramref name="tag"/> o nome vira "nome-tag.png" (é o que a matriz de DPI usa).
    /// </summary>
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    /// <summary>
    /// Captura o HWND já composto pelo DWM, em pixels de dispositivo e COM ClearType. O RenderTargetBitmap (Save)
    /// rasteriza em superfície transparente e só produz AA cinza: para conferir nitidez a 125% é preciso o quadro real.
    /// </summary>
    public static string CaptureWindow(Window win, string dir, string name)
    {
        var hwnd = new WindowInteropHelper(win).Handle;
        GetWindowRect(hwnd, out var r);
        int w = Math.Max(1, r.R - r.L), h = Math.Max(1, r.B - r.T);
        using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            IntPtr hdc = g.GetHdc();
            PrintWindow(hwnd, hdc, 2);   // PW_RENDERFULLCONTENT
            g.ReleaseHdc(hdc);
        }
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name + ".png");
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    /// <summary>Recorta em pixels do arquivo e amplia com vizinho mais próximo (para enxergar o AA, não borrar).</summary>
    public static string ZoomCrop(string src, string dst, System.Windows.Int32Rect rect, int factor)
    {
        using var img = new System.Drawing.Bitmap(src);
        var area = new System.Drawing.Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width), Math.Max(1, rect.Height));
        using var big = new System.Drawing.Bitmap(area.Width * factor, area.Height * factor);
        using (var g = System.Drawing.Graphics.FromImage(big))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.DrawImage(img, new System.Drawing.Rectangle(0, 0, big.Width, big.Height), area, System.Drawing.GraphicsUnit.Pixel);
        }
        big.Save(dst, System.Drawing.Imaging.ImageFormat.Png);
        return dst;
    }

    /// <summary>
    /// Captura a TELA em volta da janela (não o HWND): é a única forma de ver o que a região da janela realmente
    /// mostra — o PrintWindow desenha a janela inteira, inclusive a parte que a região recortou.
    /// </summary>
    public static string CaptureWindowArea(Window win, string dir, string name, int pad = 15)
        => CaptureArea(new WindowInteropHelper(win).Handle, dir, name, pad);

    /// <summary>
    /// Mesma captura, por HWND: pode rodar fora da thread da interface. O <c>--cycle</c> precisa disto para
    /// fotografar o meio do morph — capturar na thread da interface travava o app e os quadros saíam todos iguais.
    /// </summary>
    public static string CaptureArea(IntPtr hwnd, string dir, string name, int pad = 15)
    {
        GetWindowRect(hwnd, out var r);
        // Pixels físicos: as coordenadas de tela já vêm assim do GetWindowRect.
        return CaptureRect(new System.Drawing.Rectangle(r.L - pad, r.T - pad,
            Math.Max(1, r.R - r.L + pad * 2), Math.Max(1, r.B - r.T + pad * 2)), dir, name);
    }

    /// <summary>Recorte da tela em pixels físicos.</summary>
    public static string CaptureRect(System.Drawing.Rectangle rect, string dir, string name)
    {
        using var bmp = new System.Drawing.Bitmap(rect.Width, rect.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
            g.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name + ".png");
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    /// <summary>
    /// Pixels escuros que a captura de base (janela escondida) não tinha e que estão FORA da silhueta: é o resto
    /// preto que o recorte deixou para trás. Devolve a contagem e a caixa da área afetada, em pixels da janela.
    /// </summary>
    public static (int Count, string Box) BlackOutside(string baseline, string shot, System.Windows.Int32Rect island, int pad = 15)
    {
        using var a = new System.Drawing.Bitmap(baseline);
        using var b = new System.Drawing.Bitmap(shot);
        int n = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        // Passo 2: amostra suficiente para achar uma área grande, e 4x mais rápido no GetPixel.
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2)
            {
                int wx = x - pad, wy = y - pad;
                if (wx >= island.X && wx < island.X + island.Width && wy >= island.Y && wy < island.Y + island.Height) continue;
                var pb = b.GetPixel(x, y); var pa = a.GetPixel(x, y);
                // PRETO PURO: é a cor da superfície da janela onde nada foi desenhado. O fundo (vídeo, papel de
                // parede) nunca è exatamente 0,0,0 — usar "escuro" daria falso positivo em toda cena escura.
                int lb = pb.R + pb.G + pb.B, la = pa.R + pa.G + pa.B;
                if (lb <= 6 && la > 40)
                {
                    n++;
                    x0 = Math.Min(x0, wx); y0 = Math.Min(y0, wy); x1 = Math.Max(x1, wx); y1 = Math.Max(y1, wy);
                }
            }
        return (n, n == 0 ? "-" : $"{x0},{y0}..{x1},{y1}");
    }

    /// <summary>Elemento já medido e arranjado, rasterizado na escala pedida (sem janela).</summary>
    public static BitmapSource Rasterize(FrameworkElement root, double width, double height, double scale)
    {
        var (pw, ph) = PixelSize(width, height, scale);
        var rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(root);
        rtb.Freeze();
        return rtb;
    }

    public static void SavePng(BitmapSource image, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>
    /// --eyes: folha determinística dos olhos da pílula (150×36): nove olhares, cinco aberturas e cada expressão em
    /// seis instantes. Devolve o caminho e quantas células que deveriam mostrar os olhos saíram sem tinta branca.
    /// </summary>
    public static (string Path, int Blank) EyesSheet(string dir, double scale)
    {
        const double cellW = 170, cellH = 72, pillW = 150, pillH = 36;
        const int columns = 6;
        var cells = new List<(BitmapSource, string)>();
        int blank = 0;
        var eyes = new BlinkEyes();
        var pill = new Border
        {
            Width = pillW, Height = pillH, Background = Brushes.Black, CornerRadius = new CornerRadius(pillH / 2),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0), Child = eyes
        };
        var back = new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x3C));
        back.Freeze();
        var root = new Grid { Width = cellW, Height = cellH, Background = back, Children = { pill } };
        root.Measure(new Size(cellW, cellH));
        root.Arrange(new Rect(0, 0, cellW, cellH));

        void Add(string label, double open, double x = 0, double y = 0, double happy = 0, double squint = 0, double opacity = 1)
        {
            eyes.SetPose(open, x, happy, squint, y);
            eyes.Opacity = opacity;
            root.UpdateLayout();
            var image = Rasterize(root, cellW, cellH, scale);
            if (opacity >= .5 && !HasWhite(image, 200 * opacity)) blank++;
            cells.Add((image, label));
        }

        // Cada grupo começa numa linha nova.
        void NewRow()
        {
            if (cells.Count % columns == 0) return;
            root.Children.Remove(pill);
            root.UpdateLayout();
            var empty = Rasterize(root, cellW, cellH, scale);
            while (cells.Count % columns != 0) cells.Add((empty, ""));
            root.Children.Add(pill);
        }

        foreach (var (name, x, y) in new[]
                 {
                     ("centro", 0, 0), ("esquerda", -1, 0), ("direita", 1, 0), ("cima", 0, -1), ("baixo", 0, 1),
                     ("cima-esq.", -1, -1), ("cima-dir.", 1, -1), ("baixo-esq.", -1, 1), ("baixo-dir.", 1, 1)
                 })
            Add($"olhar {name}", 1, x, y);
        NewRow();
        foreach (double open in new[] { 1, .6, .3, 0, 1.3 })
            Add(string.Create(CultureInfo.InvariantCulture, $"abertura {open:0.0}"), open);
        NewRow();
        foreach (var (mood, times) in new[]
                 {
                     (EyeMood.Blink, new[] { .12, .85, 1.6, 2.1, 2.43, 3.35 }),
                     (EyeMood.Glance, new[] { .15, .55, 1.1, 1.75, 2.07, 2.45 }),
                     (EyeMood.Curious, new[] { .1, .3, .7, 1.2, 2.0, 2.45 }),
                     (EyeMood.Happy, new[] { .1, .2, .5, .9, 1.45, 1.65 }),
                     (EyeMood.Startled, new[] { .05, .15, .4, .7, 1.0, 1.35 }),
                     (EyeMood.Sleepy, new[] { .2, .72, 1.5, 2.4, 2.75, 3.05 }),
                     (EyeMood.Suspicious, new[] { .2, .5, 1.0, 1.5, 2.3, 2.65 }),
                     (EyeMood.Wake, new[] { .1, .5, .85, 1.33, 1.5, 2.3 })
                 })
        {
            double target = mood is EyeMood.Glance or EyeMood.Curious or EyeMood.Suspicious ? .8 : double.NaN;
            foreach (double t in times)
            {
                var (open, alpha, gaze, happy, squint) = Tz.Blink.Sample(mood, t, target);
                Add(string.Create(CultureInfo.InvariantCulture, $"{mood} {t:0.00} s"), open, gaze, 0, happy, squint, alpha);
            }
            NewRow();
        }

        Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "folha-olhos.png");
        ContactSheet(cells, path, cells[0].Item1.PixelWidth, columns, Colors.White);
        return (path, blank);

        // O branco esmaece com a opacidade; o fundo escuro fica bem abaixo do limite e a legenda entra depois.
        static bool HasWhite(BitmapSource image, double min)
        {
            var px = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(px, image.PixelWidth * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
                if (px[i] > min && px[i + 1] > min && px[i + 2] > min) return true;
            return false;
        }
    }

    /// <summary>
    /// Folha da água dos timers (<c>--waves</c>): cada linha é um momento (escolher, mudar, iniciar, correr, pausar, zerar,
    /// beber) em seis instantes. Devolve o caminho e quantas células que deveriam ter água saíram vazias.
    /// </summary>
    public static (string Path, int Dry) WavesSheet(string dir, double scale)
    {
        const double cellW = 400, cellH = 150;
        var cells = new List<(BitmapSource, string)>();
        int dry = 0;
        var back = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2C));
        back.Freeze();
        var stage = new Grid { Width = cellW, Height = cellH, Background = back };
        stage.Measure(new Size(cellW, cellH));
        stage.Arrange(new Rect(0, 0, cellW, cellH));

        void Take(string label, bool water = true)
        {
            stage.UpdateLayout();
            var image = Rasterize(stage, cellW, cellH, scale);
            if (water && !Colored(image)) dry++;
            cells.Add((image, label));
        }
        void Frames(string name, WaterTank tank, UIElement surface, double[] times, bool startsEmpty = false)
        {
            double now = 0;
            foreach (double t in times)
            {
                for (; now < t - 1e-9; now += 1 / 120d) tank.Step(1 / 120d);
                surface.InvalidateVisual();
                Take(string.Create(CultureInfo.InvariantCulture, $"{name} {t:0.00} s"), !startsEmpty || t > .1);
            }
        }

        var blocks = FocusPage.BuildBlocks(out var water, _ => { });
        blocks.Width = 364; blocks.Height = 112; blocks.VerticalAlignment = VerticalAlignment.Top;
        blocks.Margin = new Thickness(0, 6, 0, 0);
        stage.Children.Add(blocks);
        stage.UpdateLayout();
        try
        {
            double[] flood = { .1, .25, .45, .7, 1.0, 1.6 };
            water.Set(0, 1, false, false, false);
            water.Set(6, 1, false, false, true); Frames("escolher 30", water.Tank, water, flood, true);
            water.Tank.Settle();
            water.Set(12, 1, false, false, true); Frames("30 para 60", water.Tank, water, flood);
            water.Tank.Settle();
            water.Set(4, 1, false, false, true); Frames("60 para 20", water.Tank, water, flood);
            water.Tank.Settle();
            water.Set(8, 1, false, false, true); water.Tank.Settle();
            water.Set(8, .04, true, true, true); Frames("iniciar", water.Tank, water, flood);
            foreach (double level in new[] { .12, .3, .5, .7, .88, .97 })
            {
                water.Set(8, level, true, true, true);
                water.Tank.Settle();
                Frames($"correndo {level * 100:0}%", water.Tank, water, new[] { 1.3 * level * 6 });
            }
            water.Set(8, .5, true, true, true); water.Tank.Settle();
            water.Set(8, .5, true, false, true); Frames("pausar", water.Tank, water, new[] { .05, .3, .6, .9, 1.2, 2.5 });
            water.Set(8, 1, false, false, true); Frames("zerar", water.Tank, water, flood);
        }
        finally { water.Set(0, 1, false, false, false); }

        stage.Children.Remove(blocks);
        var cup = new WaterSurface { Width = 112, Height = 112, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
        stage.Children.Add(cup);
        stage.UpdateLayout();
        try
        {
            cup.Set(.25, false);
            cup.Set(.5, true); Frames("beber", cup.Tank, cup, new[] { .08, .2, .4, .7, 1.1, 2.2 });
        }
        finally { cup.Set(0, false); }

        Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "folha-ondas.png");
        ContactSheet(cells, path, (int)(cellW * Math.Min(scale, 1.5)), 6, Colors.White);
        return (path, dry);

        // Água é cor: algum ponto com os canais bem separados. O fundo, os rótulos e o fio de luz são neutros.
        static bool Colored(BitmapSource image)
        {
            var px = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(px, image.PixelWidth * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
                if (Math.Abs(px[i] - px[i + 2]) > 20) return true;
            return false;
        }
    }

    /// <summary>
    /// Folhas da borda do timer e da gota da barra (<c>--edges</c>). A primeira traz, nas duas silhuetas, o
    /// enchimento, o acender, a volta do cronômetro e o clarão; a segunda, um salto longo e um curto da gota com a luz
    /// da borda. Devolve os caminhos e quantas células saíram sem cor.
    /// </summary>
    public static (string Path, int Dry) EdgesSheet(string dir, double scale)
    {
        const double w = 230, h = 35, cellW = 260, cellH = 52, railW = 80, railH = 300;
        var back = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2C));
        back.Freeze();
        var cells = new List<(BitmapSource, string)>();
        var drops = new List<(BitmapSource, string)>();
        int dry = 0;

        static Grid Stage(double width, double height, Brush fill, UIElement content)
        {
            var stage = new Grid { Width = width, Height = height, Background = fill };
            stage.Children.Add(content);
            stage.Measure(new Size(width, height));
            stage.Arrange(new Rect(0, 0, width, height));
            return stage;
        }
        void Take(Grid stage, List<(BitmapSource, string)> into, string label)
        {
            stage.UpdateLayout();
            var image = Rasterize(stage, stage.Width, stage.Height, scale);
            if (!Colored(image)) dry++;
            into.Add((image, label));
        }
        // O mesmo tempo e a mesma mola do app, andada à mão: a folha não depende do relógio.
        static double At(double from, double to, SpringSpec spec, double seconds)
        {
            var spring = new Spring(from).Tune(spec.Eps, spec.VelEps);
            spring.To(to, 0, spec);
            for (double t = 0; t < seconds - 1e-9; t += 1 / 120d) spring.Step(1 / 120d);
            return spring.Value;
        }
        static string Label(string name, double value) => string.Create(CultureInfo.InvariantCulture, $"{name} {value:0.00}");

        foreach (bool floating in new[] { true, false })
        {
            var edge = new EdgeTimer();
            var body = new Grid { Width = w, Height = h, Background = K.Bg, VerticalAlignment = VerticalAlignment.Top };
            body.Children.Add(edge);
            edge.Show(1, 0);
            if (floating)
            {
                double r = HitRegion.CollapsedRadius(true, h);
                body.Clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
                edge.Body(0, w, h, r);
            }
            else
            {
                double ear = HitRegion.Ear(h), bottom = HitRegion.NotchBottom(HitRegion.CollapsedRadius(false, h), w, h, ear);
                var notch = new NotchPath();
                notch.Update(w, h, ear, bottom, 0, ear);
                body.Clip = notch.Fill;
                edge.Notch(w, h, ear, bottom, 0, ear, false);
            }
            var stage = Stage(cellW, cellH, back, body);
            string mode = floating ? "flutuante" : "clássico";
            foreach (double value in new[] { 0, .1, .35, .7, .95, 1 })
            {
                edge.Set(LiveKind.Timer, value, 600, false, false);
                Take(stage, cells, Label(mode, value));
            }
            edge.Set(LiveKind.Timer, .7, 600, false, false);
            foreach (double t in new[] { .08, .2, .35, .5, .7, .9 })
            {
                MotionEngine.Jump(edge, EdgeTimer.SweepProperty, At(0, 1, Tz.Springs.EdgeSweep, t));
                Take(stage, cells, Label("acender", t));
            }
            edge.Set(LiveKind.Stopwatch, .03, 60, false, false);
            foreach (double t in new[] { 0, .08, .16, .26, .4, .65 })
            {
                MotionEngine.Jump(edge, EdgeTimer.LapProperty, At(1, 0, Tz.Springs.EdgeLap, t));
                Take(stage, cells, Label("volta", t));
            }
            MotionEngine.Jump(edge, EdgeTimer.LapProperty, 0);
            edge.Set(LiveKind.Timer, 1, 600, false, false);
            foreach (double t in new[] { 0, .35, .7, 1.2 })
            {
                MotionEngine.Jump(edge, EdgeTimer.FlashProperty, At(1, 0, Tz.Springs.EdgeFlash, t));
                Take(stage, cells, Label("clarão", t));
            }
            edge.Stop();
        }

        const double pad = 10, item = 32;
        var drop = new NavDrop { BlobWidth = 36, BlobHeight = item, Radius = 11, Margin = new Thickness(0, pad, 0, pad) };
        var light = new RailLight
        {
            Radius = 20,
            Span = () => (Math.Min(drop.Head, drop.Tail) + pad - Tz.Edge.RailPad,
                          Math.Max(drop.Head, drop.Tail) + pad + item + Tz.Edge.RailPad, pad, railH - 20 - pad)
        };
        drop.Moved += light.InvalidateVisual;
        var rail = new Grid { Width = 48, Height = railH - 20 };
        rail.Children.Add(new Border { Background = IslandWindow.SolidTint, CornerRadius = new CornerRadius(20) });
        rail.Children.Add(light);
        rail.Children.Add(drop);
        var column = Stage(railW, railH, back, rail);
        void Travel(string name, double from, double to, double[] times)
        {
            drop.To(from, false);
            drop.To(to, true);
            double now = 0;
            foreach (double t in times)
            {
                for (; now < t - 1e-9; now += 1 / 120d) drop.Step(1 / 120d);
                light.InvalidateVisual();
                Take(column, drops, Label(name, t));
            }
        }
        try
        {
            Travel("longo", 4, 220, new[] { .02, .05, .08, .12, .18, .26, .4, .8 });
            Travel("curto", 40, 76, new[] { .02, .06, .12, .22, .6 });
        }
        finally { drop.Stop(); }

        Directory.CreateDirectory(dir);
        string edges = System.IO.Path.Combine(dir, "folha-borda.png"), drips = System.IO.Path.Combine(dir, "folha-gota.png");
        ContactSheet(cells, edges, (int)(cellW * Math.Min(scale, 1.5)), 6, Colors.White);
        ContactSheet(drops, drips, (int)(railW * Math.Min(scale, 1.5)), 8, Colors.White);
        return (edges + " e " + drips, dry);

        // Laranja e acento têm os canais bem separados; o fundo e os materiais, não.
        static bool Colored(BitmapSource image)
        {
            var px = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(px, image.PixelWidth * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
                if (Math.Abs(px[i] - px[i + 2]) > 20 || Math.Abs(px[i + 1] - px[i]) > 20) return true;
            return false;
        }
    }

    /// <summary>Folha de contato: células de <paramref name="cell"/> px de largura com a legenda no canto.</summary>
    public static void ContactSheet(IReadOnlyList<(BitmapSource Image, string Label)> cells, string path, int cell, int columns, Color ink)
    {
        const int gap = 6;
        int ch = (int)Math.Ceiling(cell * (double)cells[0].Image.PixelHeight / cells[0].Image.PixelWidth);
        int rows = (cells.Count + columns - 1) / columns;
        int w = columns * cell + (columns - 1) * gap, h = rows * ch + (rows - 1) * gap;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, w, h));
            var brush = new SolidColorBrush(ink);
            var face = new Typeface("Segoe UI");
            for (int i = 0; i < cells.Count; i++)
            {
                double x = i % columns * (cell + gap), y = i / columns * (ch + gap);
                dc.DrawImage(cells[i].Image, new Rect(x, y, cell, ch));
                dc.DrawText(new FormattedText(cells[i].Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 14, brush, 1),
                    new Point(x + 8, y + ch - 22));
            }
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        SavePng(rtb, path);
    }

    // O render e sua validação usam a mesma escala e o mesmo arredondamento de DIP para pixels.
    internal static (int Width, int Height) PixelSize(double width, double height, double scale)
        => (Math.Max(1, (int)Math.Ceiling(width * scale)), Math.Max(1, (int)Math.Ceiling(height * scale)));

    public static string Save(FrameworkElement root, double width, double height, string dir, string name, double scale, string? tag = null)
    {
        Directory.CreateDirectory(dir);
        var (pw, ph) = PixelSize(width, height, scale);
        var rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        string path = Path.Combine(dir, tag != null ? $"{name}-{tag}.png" : $"{name}@{scale:0.##}x.png");
        using (var fs = File.Create(path)) enc.Save(fs);
        return path;
    }
}
