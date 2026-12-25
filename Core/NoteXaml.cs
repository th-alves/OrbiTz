using System.Xml;

namespace TzOrbity;

/// <summary>
/// A nota formatada é XAML, e XAML pode criar objetos e abrir endereços ao ser lido. Um backup de outra pessoa traz o que
/// quiser: só passa o que o editor grava (texto, listas, tabelas, links e cores), inclusive do que foi colado.
/// </summary>
internal static class NoteXaml
{
    const string Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    const string Language = "http://schemas.microsoft.com/winfx/2006/xaml";
    const int MaxChars = 8 << 20, MaxDepth = 128;

    static HashSet<string> Set(string names) => new(names.Split(' '), StringComparer.Ordinal);

    /// <summary>Só dentro destes há texto solto: em um pincel, o texto viraria valor (e uma cor pode apontar um arquivo).</summary>
    static readonly HashSet<string> Texts = Set("Section Paragraph Run Span Bold Italic Underline Hyperlink LineBreak List ListItem " +
        "Table TableColumn TableRowGroup TableRow TableCell Figure Floater");

    static readonly HashSet<string> Elements = new(Texts.Concat(Set("TextDecorationCollection TextDecoration Pen DashStyle " +
        "SolidColorBrush LinearGradientBrush RadialGradientBrush GradientStop GradientStopCollection " +
        "TransformGroup RotateTransform ScaleTransform SkewTransform TranslateTransform MatrixTransform")), StringComparer.Ordinal);

    static readonly HashSet<string> Properties = Set("TextDecorations Foreground Background BorderBrush Columns Pen DashStyle Brush " +
        "GradientStops Transform RelativeTransform Children");

    // Lista fechada: Cursor, Source e afins carregam arquivos (até de outro computador) só de ler a nota.
    static readonly HashSet<string> Attributes = Set(
        "FontFamily FontStyle FontWeight FontStretch FontSize Foreground Background TextDecorations BaselineAlignment FlowDirection " +
        "Margin Padding BorderThickness BorderBrush TextAlignment LineHeight LineStackingStrategy IsHyphenationEnabled TextIndent " +
        "BreakPageBefore BreakColumnBefore ClearFloaters MinOrphanLines MinWidowLines KeepWithNext KeepTogether " +
        "MarkerStyle MarkerOffset StartIndex CellSpacing Width Height ColumnSpan RowSpan " +
        "HorizontalAnchor VerticalAnchor HorizontalOffset VerticalOffset HorizontalAlignment CanDelayPlacement WrapDirection " +
        "NavigateUri TargetName ToolTip HasTrailingParagraphBreakOnPaste " +
        "Color Opacity StartPoint EndPoint Offset MappingMode SpreadMethod ColorInterpolationMode Center GradientOrigin RadiusX RadiusY " +
        "Angle CenterX CenterY ScaleX ScaleY AngleX AngleY X Y Matrix Brush Thickness Dashes StartLineCap EndLineCap DashCap LineJoin " +
        "MiterLimit PenOffset PenOffsetUnit PenThicknessUnit Location");

    internal static bool Safe(string xaml)
    {
        if (string.IsNullOrEmpty(xaml) || xaml.Length > MaxChars) return false;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xaml),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxChars });
            var open = new Stack<bool>();           // true = aceita texto
            while (reader.Read())
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (reader.Depth > MaxDepth || reader.NamespaceURI != Presentation) return false;
                        string name = reader.LocalName;
                        int dot = name.IndexOf('.');
                        if (dot < 0 ? !Elements.Contains(name) : !Elements.Contains(name[..dot]) || !Properties.Contains(name[(dot + 1)..])) return false;
                        bool empty = reader.IsEmptyElement;
                        while (reader.MoveToNextAttribute())
                            if (!Allowed(reader)) return false;
                        if (!empty) open.Push(dot < 0 && Texts.Contains(name));
                        break;
                    case XmlNodeType.EndElement: open.Pop(); break;
                    case XmlNodeType.Text or XmlNodeType.CDATA:
                        if (open.Count == 0 || !open.Peek()) return false;
                        break;
                    case XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.Comment or XmlNodeType.XmlDeclaration: break;
                    default: return false;          // instrução de processamento, entidade…
                }
            return true;
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException) { return false; }
    }

    static bool Allowed(XmlReader attribute)
    {
        string name = attribute.LocalName, value = attribute.Value;
        if (attribute.Prefix == "xmlns" || attribute.Name == "xmlns") return value is Presentation or Language;
        if (attribute.Prefix == "xml") return name is "space" or "lang";      // xml:base mudaria de onde as coisas vêm
        if (attribute.NamespaceURI.Length > 0) return false;
        // "{…}" no começo é extensão de marcação (x:Static, Binding…).
        if (value.StartsWith('{') && value != "{x:Null}" && !value.StartsWith("{}", StringComparison.Ordinal)) return false;
        if (value.Contains("ContextColor", StringComparison.OrdinalIgnoreCase)) return false;   // perfil de cor vem de um arquivo
        // Propriedades como Typography.Variants: só as de texto.
        if (name.StartsWith("Typography.", StringComparison.Ordinal) || name.StartsWith("NumberSubstitution.", StringComparison.Ordinal)) return true;
        if (!Attributes.Contains(name)) return false;
        return name switch
        {
            "FontFamily" => value.Split(',').All(LocalFont),
            // Só texto: nada no app abre o link de uma nota. Recusar um link do Explorador ou do índice de um documento
            // do Word custaria a formatação da nota inteira.
            "NavigateUri" => Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out _),
            _ => true
        };
    }

    /// <summary>Nome de fonte do Windows ou a do próprio app; um caminho faria o WPF buscar o arquivo onde ele apontar.</summary>
    static bool LocalFont(string family)
    {
        family = family.Trim();
        if (family.StartsWith("./Fonts/#", StringComparison.Ordinal)) family = family[9..];
        return family.IndexOfAny(new[] { '\\', '/', ':', '#', '%' }) < 0;
    }
}
