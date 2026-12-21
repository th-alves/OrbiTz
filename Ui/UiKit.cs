using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media.Animation;

namespace TzIsland;

/// <summary>Apple-inspired futuristic design system: refined typography, glassmorphic surfaces, elastic micro-interactions.</summary>
public static class K
{
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // Inter embutida, em INSTÂNCIAS ESTÁTICAS (Fonts/Inter-Regular|Medium|SemiBold|Bold.ttf): um arquivo por peso.
    // A Manrope que estava aqui é uma fonte variável (tabela fvar): o WPF não instancia os eixos, então todo peso
    // que não fosse o padrão era SINTETIZADO a partir do Regular — o traço engorda e perde a grade de pixels, que é
    // o texto "pixelado" do print. Com arquivos estáticos, o peso vem do arquivo e não há síntese.
    // Se por algum motivo não carregar, cai para a fonte do Windows.
    static readonly Uri FontBase = new("pack://application:,,,/");
    public static readonly FontFamily Font = new(FontBase, "./Fonts/#Inter, Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily FontMedium = Font;
    public static readonly FontFamily FontSemi = Font;

    /// <summary>Faces que o WPF registrou para a família embutida: prova de que cada peso vem de um arquivo
    /// (400 Regular, 500 Medium, 600 SemiBold, 700 Bold) e não de síntese sobre o Regular.</summary>
    public static string Faces() => string.Join(", ", Font.GetTypefaces()
        .Where(t => t.TryGetGlyphTypeface(out _))
        .Select(t => t.Weight.ToOpenTypeWeight() + (t.Style == FontStyles.Italic ? "i" : ""))
        .Distinct().OrderBy(x => x));
    public static readonly FontFamily DisplayFont = FontSemi;
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    static SolidColorBrush Mk(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    // ---- Paleta "Cupertino Dark": cinzas neutros da Apple, hierarquia por tom e traço em branco translúcido.
    // Branco puro sobre preto puro "irradia" (o texto parece mais fino e qualquer degrau de pixel aparece):
    // o texto é um branco levemente suavizado sobre um fundo cinza muito escuro, como nos apps nativos.
    // ---- Design System "Dark Luxury": preto profundo, vidro fumê e um único acento neon lime.
    // Hierarquia por tom (texto → secundário → terciário → desativado), nunca por borda branca forte.
    public static readonly Brush Fg = Mk("#FFF3F4F6"), Dim = Mk("#FFB7B9C0"), Faint = Mk("#FF92949A"),
        Card = Mk("#FF141518"), CardStrong = Mk("#FF1E1F23"),
        Red = Mk("#FFFF5A4E"), Orange = Mk("#FFFFB020"), Clear = Brushes.Transparent,
        Cyan = Mk("#FF8FE4FF"), Purple = Mk("#FFC08CFF");

    public static readonly (string Id, string Name, Color Color)[] Accents =
    {
        ("lime", "Verde lime", Color.FromRgb(0xA5, 0xF5, 0x2B)),
        ("sky", "Azul céu", Color.FromRgb(0x72, 0xCC, 0xFF)),
        ("lavender", "Lavanda", Color.FromRgb(0xC4, 0xA5, 0xFF)),
        ("peach", "Pêssego", Color.FromRgb(0xFF, 0xAC, 0x88)),
        ("mint", "Menta", Color.FromRgb(0x5E, 0xE7, 0xBE))
    };

    // O WPF propaga a mudança dos pincéis até as páginas em cache. Não congelar esses recursos.
    static readonly Dictionary<byte, SolidColorBrush> Tints = new();
    public static readonly SolidColorBrush Accent = new(Accents[0].Color);
    public static readonly Brush Green = Accent, Neon = Accent;
    public static readonly SolidColorBrush AccentDeep = new(Color.FromRgb(0x8C, 0xCF, 0x25));
    public static readonly Brush AccentSoft = AccentTint(0x26), AccentGlow = AccentTint(0x33);

    public static SolidColorBrush AccentTint(byte alpha)
    {
        if (!Tints.TryGetValue(alpha, out var brush))
            Tints[alpha] = brush = new(Accent.Color with { A = alpha });
        return brush;
    }

    public static GradientStop AccentStop(byte alpha, double offset)
    {
        var stop = new GradientStop { Offset = offset };
        System.Windows.Data.BindingOperations.SetBinding(stop, GradientStop.ColorProperty,
            new System.Windows.Data.Binding("Color") { Source = AccentTint(alpha) });
        return stop;
    }

    public static string SetAccent(string? id)
    {
        var option = Accents.FirstOrDefault(x => x.Id == id, Accents[0]);
        var c = option.Color;
        // O dicionário da aplicação pode congelar recursos. O anel de foco recebe uma cópia.
        if (Application.Current is { } app && (app.Resources["TzAccent"] as SolidColorBrush)?.Color != c)
            app.Resources["TzAccent"] = new SolidColorBrush(c);
        if (Accent.Color == c) return option.Id;
        Accent.Color = c;
        AccentDeep.Color = option.Id == "lime" ? Color.FromRgb(0x8C, 0xCF, 0x25)
            : Color.FromRgb((byte)(c.R * .85), (byte)(c.G * .85), (byte)(c.B * .85));
        foreach (var (alpha, brush) in Tints) brush.Color = c with { A = alpha };
        AccentGradient.GradientStops[0].Color = c;
        AccentGradient.GradientStops[1].Color = AccentDeep.Color;
        return option.Id;
    }

    // Cores secundárias de conteúdo (capa da mídia, água): não competem com o lime.
    public static readonly Brush Violet = Mk("#FFC08CFF"), Sky = Mk("#FF8FE4FF");

    // ---- Grade de composição: todo cartão do app nasce do MESMO raio, do mesmo respiro interno e do mesmo vão.
    // Mudar aqui muda Início, Mídia, Foco, Sistema... de uma vez, sem cada tela inventar o próprio espaçamento.
    public const double Radius = 24;      // raio do cartão
    // Respiro interno medido na referência congelada: conteúdo 32 px à esquerda do cartão (25,6 DIP) e 23 px no topo.
    public const double Pad = 25.6;
    public const double Gap = 16;         // vão entre cartões (20 px a 125%)
    public static readonly Thickness CardPad = new(Pad, 18.4, Pad, 15.2);

    // ---- Ritmo vertical único das Configurações: um só conjunto de vãos para todos os cartões.
    // Nenhum cartão escreve o próprio número: quem monta usa estes três e o cartão fecha logo depois do
    // conteúdo (sobra no fim = CardPad.Bottom, nunca espaço para "preencher" a janela).
    public const double GapLabel = 9.6;   // rótulo → controle, controle → texto de ajuda (12 px)
    public const double GapRow = 9.6;     // entre linhas do mesmo grupo
    public const double GapGroup = 16;    // entre grupos do cartão (2× o passo)
    // Linha que carrega uma chave ou um controle segmentado: o controle tem 30 DIP de altura e o rótulo é centrado
    // nele, então o respiro das outras linhas (9,6) deixava o texto encostado no controle e na linha de baixo.
    public const double GapToggle = 16;   // acima de uma linha com chave/segmentos (20 px a 125%)

    public static readonly Brush Surface = Elevation(), Stroke = Mk("#12FFFFFF"), StrokeHi = Mk("#1FFFFFFF"),
        // Bordas dos painéis: branco a 15% (medido na referência: a borda do cartão sai #363636 sobre #171717).
        // Continua longe de branco cheio; é o que lê como material e não como contorno.
        CardStroke = Mk("#26FFFFFF"), CardStrokeHi = Mk("#3DFFFFFF"),
        // Realce de mouse de uma linha inteira (Volume, Brilho, aparelhos). Um só pincel para o app todo.
        RowHover = Mk("#1AFFFFFF"),
        Label = Mk("#FF92949A"), Muted = Mk("#FF66686E"),
        Track = Mk("#FF232529"), Raised = Mk("#FF1C1D21"), Knob = Mk("#FF2E3036"),
        White = Mk("#FFFFFFFF"), Ink = Mk("#FF0A0A0B"), Bg = Mk("#FF08090B");

    /// <summary>Fundo da ilha no visual Solid Black: preto profundo (nunca #000000, que gera serrilhado óptico no texto).</summary>
    public static readonly Color BgColor = Color.FromRgb(0x08, 0x09, 0x0B);

    /// <summary>Superfície de painel: vidro fumê translúcido com gradiente quase imperceptível de cima para baixo.</summary>
    static Brush Elevation()
    {
        // Cinza neutro com um sopro verde (a ref 1 mede #171717 no miolo do cartão; a ref 2 mede #2A2F22,
        // porque o wallpaper verde-lima transparece no vidro. O tom azulado de antes saía #16171B).
        var g = new LinearGradientBrush(Color.FromArgb(0xD9, 0x19, 0x1A, 0x18), Color.FromArgb(0xD2, 0x0E, 0x0F, 0x0D), 90);
        g.Freeze();
        return g;
    }

    /// <summary>
    /// Palco dentro do cartão (relógio, faixa de dispositivos): branco a 3–4% que some para baixo, sem borda.
    /// É mais suave que o branco chapado de antes, que desenhava um retângulo visível dentro do cartão.
    /// </summary>
    public static readonly Brush Inset = MakeInset();

    static Brush MakeInset()
    {
        // A referência mede o palco interno quase no tom do cartão (#171716 sobre cartão #171717), separado
        // só pela hairline: o branco a 4% de antes deixava o palco visivelmente mais claro que o cartão.
        var g = new LinearGradientBrush(Color.FromArgb(0x05, 255, 255, 255), Color.FromArgb(0x00, 255, 255, 255), 90);
        g.Freeze();
        return g;
    }


    public static SolidColorBrush Hex(string hex) => Mk(hex);

    public static readonly LinearGradientBrush AccentGradient = new(Accent.Color, AccentDeep.Color, 0);
    public static LinearGradientBrush VioletGradient => new(Color.FromRgb(0xD0, 0x8C, 0xFF), Color.FromRgb(0xA8, 0x55, 0xF7), 0);

    const string Ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    static Style MakeButtonStyle(bool ghost)
    {
        var feedback = ghost ? RowHover : Ink;
        string xaml = $$"""
<Style {{Ns}} TargetType="Button">
  <Setter Property="Foreground" Value="White"/>
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Background" Value="Transparent"/>
  <!-- O template agora respeita BorderBrush/Thickness (pílula de contorno do Iniciar). Sem estes dois
       setters o botão herdava a borda cinza do tema do Windows e TODO botão ganhava contorno. -->
  <Setter Property="BorderBrush" Value="Transparent"/>
  <Setter Property="BorderThickness" Value="0"/>
  <Setter Property="Focusable" Value="False"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="Button">
        <Border x:Name="bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="{TemplateBinding Tag}">
          <Grid>
            <Border x:Name="feedback" IsHitTestVisible="False" CornerRadius="{TemplateBinding Tag}" Background="{{feedback}}" Opacity="0"/>
            <Border Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="feedback" Property="Opacity" Value="{{(ghost ? "0.6" : "0.10")}}"/>
          </Trigger>
          <Trigger Property="IsPressed" Value="True">
            <Setter TargetName="feedback" Property="Opacity" Value="{{(ghost ? "1" : "0.18")}}"/>
          </Trigger>
          <Trigger Property="IsEnabled" Value="False">
            <Setter TargetName="feedback" Property="Opacity" Value="0"/>
            <Setter TargetName="bd" Property="Opacity" Value="0.4"/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""";
        return (Style)XamlReader.Parse(xaml);
    }

    static readonly Style GhostStyle = MakeButtonStyle(true);
    static readonly Style FillStyle = MakeButtonStyle(false);
    public static Style Ghost => GhostStyle;

    /// <summary>Anel de foco compartilhado: os controles desenhados à mão também precisam mostrar onde o teclado está.</summary>
    public static Style Ring => FocusRing;
    public static Style Fill => FillStyle;

    static readonly Style BoxStyle = (Style)XamlReader.Parse($$"""
<Style {{Ns}} TargetType="TextBox">
  <Setter Property="Foreground" Value="White"/>
  <Setter Property="CaretBrush" Value="White"/>
  <Setter Property="SelectionBrush" Value="#55FFFFFF"/>
  <Setter Property="Background" Value="#FF0E0E10"/>
  <Setter Property="Padding" Value="12,8"/>
  <Setter Property="FontSize" Value="12"/>
  <Setter Property="VerticalContentAlignment" Value="Center"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="TextBox">
        <Grid>
          <Border Background="{TemplateBinding Background}" CornerRadius="12" BorderBrush="#FF1D1D20" BorderThickness="1"/>
          <!-- Sem Margin=Padding aqui: o TextBoxView já aplica o Padding do TextBox. Ele ainda soma 2 DIP fixos à
               esquerda do texto (medido: cursor em 14 com Padding 12 e dica em 12); o -2/ +2 devolve texto e cursor ao
               mesmo eixo da dica. -->
          <ScrollViewer x:Name="PART_ContentHost" Margin="-2,0,2,0" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Hidden"/>
          <TextBlock x:Name="hint" Text="{TemplateBinding Tag}" Foreground="#FF92949A" Margin="{TemplateBinding Padding}" IsHitTestVisible="False" Visibility="Collapsed" FontSize="{TemplateBinding FontSize}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="Text" Value=""><Setter TargetName="hint" Property="Visibility" Value="Visible"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    // Campo de texto de uma linha mais fino (cápsula de 30 DIP, raio 15): usado nos formulários compactos como Tarefas.
    // Mesmo visual do Box, só que mais baixo e mais arredondado para não parecer um bloco quadrado.
    static readonly Style SlimBoxStyle = (Style)XamlReader.Parse($$"""
<Style {{Ns}} TargetType="TextBox">
  <Setter Property="Foreground" Value="White"/>
  <Setter Property="CaretBrush" Value="White"/>
  <Setter Property="SelectionBrush" Value="#55FFFFFF"/>
  <Setter Property="Background" Value="#FF0E0E10"/>
  <Setter Property="Padding" Value="12,0"/>
  <Setter Property="FontSize" Value="12"/>
  <Setter Property="Height" Value="30"/>
  <Setter Property="VerticalContentAlignment" Value="Center"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="TextBox">
        <Grid>
          <Border Background="{TemplateBinding Background}" CornerRadius="15" BorderBrush="#FF1D1D20" BorderThickness="1"/>
          <!-- Mesmo ajuste de -2/ +2 do BoxStyle: alinha o cursor à dica. -->
          <ScrollViewer x:Name="PART_ContentHost" Margin="-2,0,2,0" VerticalAlignment="Center" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Hidden"/>
          <TextBlock x:Name="hint" Text="{TemplateBinding Tag}" Foreground="#FF92949A" Margin="{TemplateBinding Padding}" IsHitTestVisible="False" Visibility="Collapsed" FontSize="{TemplateBinding FontSize}" VerticalAlignment="Center"/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="Text" Value=""><Setter TargetName="hint" Property="Visibility" Value="Visible"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    public static TextBox SlimBox(string hint = "") => MakeBox(SlimBoxStyle, hint);

    // Campo numérico compacto (usado ao lado dos sliders das Configurações): o texto fica centralizado na vertical,
    // sem depender de padding, para nunca ser cortado nem desalinhado.
    static readonly Style NumBoxStyle = (Style)XamlReader.Parse($$"""
<Style {{Ns}} TargetType="TextBox">
  <Setter Property="Foreground" Value="White"/>
  <Setter Property="CaretBrush" Value="White"/>
  <Setter Property="SelectionBrush" Value="#55FFFFFF"/>
  <Setter Property="Background" Value="#FF0E0E10"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="TextBox">
        <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="10" BorderBrush="#FF1D1D20" BorderThickness="1" Padding="8,0">
          <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center" Focusable="False" VerticalScrollBarVisibility="Hidden" HorizontalScrollBarVisibility="Hidden"/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="bd" Property="BorderBrush" Value="#FF4A4A50"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    public static TextBox NumBox(string text = "")
        => new() { Style = NumBoxStyle, Text = text, Width = 72, Height = 30, FontFamily = Mono, FontSize = 12, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };

    // ---------- constructors ----------

    /// <summary>
    /// Tamanho de fonte que cai em pixel inteiro nas densidades reais do Windows (múltiplo de 4 DIP: 12 → 15 px a
    /// 125%). Um corpo de 11,5 DIP vira 14,375 px e o ClearType não tem como assentar a letra no pixel — é o texto
    /// "pixelado" do print. Números de display (≥ 20 DIP) ficam como estão: são grandes e não têm o problema.
    /// Abaixo de 9 DIP o corpo é legenda mínima e não muda.
    /// </summary>
    public static double Snap(double size) => size switch
    {
        >= 20 => size,
        <= 9 => size,
        < 12.4 => 12,      // 15 px a 125%
        < 13.2 => 12.8,    // 16 px
        < 14 => 13.6,      // 17 px
        < 14.8 => 14.4,    // 18 px
        _ => 16            // 20 px
    };

    /// <summary>Corpo do rótulo e do título de cartão: 18 px a 125% (medido na referência congelada).</summary>
    public const double ButtonLabelSize = 12, CompactTitleSize = 13;
    public const double LabelSize = 14.4, TitleSize = 14.4;

    /// <summary>Altura da caixa de linha dos rótulos de controle. Zero = a caixa natural da fonte.
    /// Era 17,6 DIP com a Manrope; com a Inter a caixa natural a 12,8 DIP é ~15,5, e a altura forçada jogava a
    /// tinta ~1,5 DIP abaixo do centro (o medidor acusou 18/15 nas abas laterais e 13/11 nos botões).</summary>
    public const double LabelLine = 0;

    /// <summary>
    /// Rótulo de controle (chip, botão, item de barra lateral, pílula de valor): UM componente para todos.
    /// A caixa de linha é fixa e o texto fica centrado por ela — nunca por padding ou margem óptica de cada
    /// controle. Antes, um TextBlock dentro de um Border mais alto desenhava no topo da caixa, e cada chip tinha
    /// um respiro vertical diferente; daí o texto baixo e com mais espaço embaixo do que em cima.
    /// </summary>
    public static TextBlock Lbl(string text, double size = LabelSize, Brush? fg = null, bool bold = true, double line = LabelLine)
    {
        var t = T(text, size, fg ?? Fg, bold);
        t.TextTrimming = TextTrimming.None;
        if (line > 0)
        {
            t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            t.LineHeight = line;
        }
        else
        {
            // A caixa natural da Inter põe a tinta ~1,5% do corpo abaixo do centro do controle (medido: 2 px
            // num chip de 38 px). O respiro embaixo sobe a tinta exatamente essa metade — sem mexer em fonte.
            // Corpo pequeno (chip, item da barra): a tinta cai ~1 px abaixo do centro do controle. Uma margem
            // embaixo de 1,6 DIP sobe o texto exatamente 1 px (metade da margem), sem tocar na fonte.
            if (size < 14) t.Margin = new Thickness(0, 0, 0, 0.8);
        }
        t.VerticalAlignment = VerticalAlignment.Center;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }

    public static TextBlock T(string text, double size = 12, Brush? fg = null, bool bold = false)
    {
        size = Snap(size);
        return new TextBlock
        {
            Text = text, FontSize = size, Foreground = fg ?? Fg,
            // Texto comum em Medium e títulos em SemiBold: cada peso é um arquivo estático da Inter, então o WPF
            // escolhe o desenho certo em vez de engrossar o Regular.
            FontFamily = Font,
            FontWeight = bold ? FontWeights.SemiBold : (size >= 20 ? FontWeights.Normal : FontWeights.Medium), TextTrimming = TextTrimming.CharacterEllipsis,
            // Texto dentro de um controle mais alto (chip, pílula, botão) ficava colado no topo da caixa: o
            // alinhamento padrão de TextBlock é topo. Centrado aqui, todo rótulo cai no meio do controle.
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true
        };
    }

    /// <summary>Números grandes (timers, relógio): Manrope SemiBold com algarismos tabulares, que não "pulam" ao mudar.</summary>
    public static TextBlock Num(string text, double size, Brush? fg = null)
    {
        var t = T(text, size, fg ?? Fg, true);
        t.TextTrimming = TextTrimming.None;
        System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        return t;
    }

    /// <summary>Espaçamento entre letras simulado com "hair space" (usado só onde o tracking é intencional).</summary>
    public static string Spaced(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length * 2);
        for (int i = 0; i < text.Length; i++) { sb.Append(text[i]); if (i < text.Length - 1 && text[i] != ' ' && text[i + 1] != ' ') sb.Append('\u200A'); }
        return sb.ToString();
    }

    /// <summary>Rótulo de cartão: cinza secundário, peso moderado e caixa normal (sem caixa alta espaçada).</summary>
    public static TextBlock Cap(string text, double size = 11.5, Brush? fg = null)
    {
        var t = T(text, Math.Max(size, 10.5), fg ?? Label, false);
        t.TextTrimming = TextTrimming.None;
        return t;
    }

    public static TextBlock Glyph(string g, double size = 15, Brush? fg = null) => new()
    {
        Text = g, FontFamily = Icons, FontSize = size, Foreground = fg ?? Fg,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    /// <summary>Anel de foco visível nos alvos só de ícone (Tab/teclado). Antes a ilha era mouse-only.
    /// <para>O `Style` não tem `TargetType` e o setter é `Control.Template`: `Template` só existe em `Control`, então
    /// `TargetType="FrameworkElement"` (e `Property="Template"`) fazia o `XamlReader.Parse` lançar dentro do
    /// construtor estático de `K` — o app morria ao abrir. Com `Control.Template` o mesmo template continua valendo
    /// para os controles desenhados à mão (interruptor, opções de escolha, botão de letra), que não são `Control`.</para></summary>
    static readonly Style FocusRing = (Style)XamlReader.Parse($$"""
<Style {{Ns}}>
  <Setter Property="Control.Template">
    <Setter.Value>
      <ControlTemplate>
        <Border BorderBrush="{DynamicResource TzAccent}" BorderThickness="2" CornerRadius="10" Margin="-3"/>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
""");

    public static Button IconBtn(string glyph, string tip, Action click, double size = 15, double w = 34, double h = 30, Brush? fg = null)
    {
        var b = new Button
        {
            Style = GhostStyle, Width = w, Height = h, ToolTip = tip, Tag = new CornerRadius(h / 2),
            Content = glyph.Length > 1 ? (object)T(glyph, size - 2, fg, true) : Glyph(glyph, size, fg)
        };
        // O template não traz nome acessível: os 13 botões só de ícone da barra eram invisíveis para leitores de tela.
        AutomationProperties.SetName(b, tip);
        AutomationProperties.SetHelpText(b, tip);
        b.Focusable = true;
        b.FocusVisualStyle = FocusRing;
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button TextBtn(string text, Action click, bool accent = false, double size = ButtonLabelSize)
    {
        // Altura fixa de 28 DIP (35 px a 125%) e rótulo K.Lbl: a caixa de linha é que centraliza, não o padding
        // vertical — era ele que deixava o texto 2 px alto nos botões de ação ("Limpar histórico", "Downloads").
        // Borda de 1 DIP transparente: a caixa de conteúdo fica 2 DIP menor (26 DIP = 32,5 px), então a linha de
        // 20 px cai com a mesma folga em cima e embaixo. Sem ela, 35 px - 20 px davam 7,5 px de cada lado e o
        // arredondamento empurrava o rótulo 1 px para baixo (o que a medição via como 2 px de diferença).
        var b = new Button
        {
            Style = accent ? FillStyle : GhostStyle, Height = 28, Padding = new Thickness(13, 0, 13, 0), Tag = new CornerRadius(10),
            BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
            Background = accent ? White : Card, Content = Lbl(text, size, accent ? Ink : Fg, true)
        };
        FK.Accessible(b, text);
        Interaction.Press(b);
        b.Click += (_, _) => click();
        return b;
    }

    static TextBox MakeBox(Style style, string hint)
    {
        var t = new TextBox { Style = style, Tag = hint, FontFamily = Font };
        // O campo não tem rótulo visível: o nome acessível vem da dica que já está dentro dele.
        if (hint.Length > 0) System.Windows.Automation.AutomationProperties.SetName(t, hint);
        return t;
    }

    public static TextBox Box(string hint = "", bool multiline = false)
    {
        var t = MakeBox(BoxStyle, hint);
        if (multiline) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.VerticalContentAlignment = VerticalAlignment.Top; }
        return t;
    }

    /// <summary>Brilho de topo dos painéis: branco a 8% no alto, caindo para nada. Pincel congelado, custo zero
    /// por quadro — é o material de todos os cartões (o mesmo da referência do Início).</summary>
    public static readonly Brush CardGlow = MakeCardGlow();

    static Brush MakeCardGlow()
    {
        var b = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(4, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(1, 255, 255, 255), 0.45),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
        })
        { Center = new Point(0.5, 0), GradientOrigin = new Point(0.5, 0), RadiusX = 0.7, RadiusY = 0.85 };
        b.Freeze();
        return b;
    }

    /// <summary>Palco do painel: o halo de topo atrás do conteúdo. Todo cartão passa por aqui.</summary>
    /// <param name="radius">Raio do cartão: o halo acompanha os cantos (um retângulo mostraria a quina por dentro).</param>
    public static Grid GlassStage(UIElement content, double radius = 0)
    {
        var g = new Grid();
        g.Children.Add(new Border { Background = CardGlow, CornerRadius = new CornerRadius(radius), IsHitTestVisible = false });
        g.Children.Add(content);
        return g;
    }

    /// <summary>
    /// Linha de ações com colunas iguais: cada item cai no centro do próprio quinhão, então os controles ficam
    /// espaçados por igual em qualquer largura — o padrão dos botões do player e do rodapé de ações.
    /// </summary>
    public static Grid Even(params UIElement[] items)
    {
        var g = new Grid();
        for (int i = 0; i < items.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var fe = (FrameworkElement)items[i];
            fe.HorizontalAlignment = HorizontalAlignment.Center;
            fe.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(fe.At(col: i));
        }
        return g;
    }

    /// <summary>
    /// Cabeçalho padrão de página: ícone + título e, à direita, um complemento (contagem, ação). É o mesmo do Início
    /// em todas as telas — margem, tamanhos e peso de fonte saem daqui.
    /// </summary>
    public static Grid PageHead(string icon, string title, string? meta = null, UIElement? right = null)
    {
        var head = K.Cols("*", "auto");
        head.Margin = new Thickness(4, 0, 4, 10);
        var left = K.Cols("auto", "*", "auto");
        if (right != null) left.Margin = new Thickness(0, 0, GapLabel, 0);
        left.Children.Add(Ico.Make(icon, 14, Fg, 1.8).Vc());
        left.Children.Add(T(title, CompactTitleSize, Fg, true).M(7, 0, 0, 0).Vc().At(col: 1));
        if (meta is { Length: > 0 }) left.Children.Add(T(meta, 11.5, Muted).M(9, 1, 0, 0).Vc().At(col: 2));
        head.Children.Add(left);
        if (right != null)
        {
            ((FrameworkElement)right).HorizontalAlignment = HorizontalAlignment.Right;
            ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(right.At(col: 1));
        }
        return head;
    }

    public static Border CardBox(UIElement? child = null, double radius = Radius, Thickness? pad = null) => new()
    {
        Background = Surface, CornerRadius = new CornerRadius(Math.Max(radius, 12)), Padding = pad ?? CardPad, Child = child,
        BorderBrush = CardStroke, BorderThickness = new Thickness(1)
    };

    public static GridLength GL(string s) =>
        s == "auto" ? GridLength.Auto
        : s.EndsWith('*') ? new GridLength(s.Length == 1 ? 1 : double.Parse(s[..^1], CultureInfo.InvariantCulture), GridUnitType.Star)
        : new GridLength(double.Parse(s, CultureInfo.InvariantCulture));

    public static Grid Cols(params string[] w)
    {
        var g = new Grid();
        foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GL(x) });
        return g;
    }

    public static Grid Rows(params string[] h)
    {
        var g = new Grid();
        foreach (var x in h) g.RowDefinitions.Add(new RowDefinition { Height = GL(x) });
        return g;
    }

    public static T At<T>(this T el, int row = 0, int col = 0, int rowSpan = 1, int colSpan = 1) where T : UIElement
    {
        Grid.SetRow(el, row); Grid.SetColumn(el, col);
        if (rowSpan > 1) Grid.SetRowSpan(el, rowSpan);
        if (colSpan > 1) Grid.SetColumnSpan(el, colSpan);
        return el;
    }

    public static T M<T>(this T el, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement
    { el.Margin = new Thickness(l, t, r, b); return el; }

    public static T Vc<T>(this T el) where T : FrameworkElement { el.VerticalAlignment = VerticalAlignment.Center; return el; }

    /// <summary>Peso leve para números de display: o relógio e o temporizador da referência são finos, não pesados.</summary>
    public static T Light<T>(this T el) where T : TextBlock { el.FontWeight = FontWeights.Light; return el; }

    /// <summary>Peso explícito (o número de display de cada superfície segue a referência).</summary>
    public static T Weight<T>(this T el, FontWeight w) where T : TextBlock { el.FontWeight = w; return el; }

    public static ScrollViewer Scroll(UIElement content, bool edgeFade = true) => SmoothScroll.Create(content, edgeFade);

    /// <summary>
    /// Recorta o elemento com cantos arredondados de verdade. ClipToBounds num Border com CornerRadius recorta em retângulo,
    /// então imagens e fundos "vazam" pelos cantos; este recorte acompanha o tamanho do elemento.
    /// </summary>
    public static T RoundClip<T>(T el, double radius) where T : FrameworkElement
    {
        void Apply()
        {
            if (el.ActualWidth <= 0 || el.ActualHeight <= 0) return;
            var g = new RectangleGeometry(new Rect(0, 0, el.ActualWidth, el.ActualHeight), radius, radius);
            g.Freeze(); el.Clip = g;
        }
        el.SizeChanged += (_, _) => Apply();
        Apply();
        return el;
    }

    public static void FadeIn(UIElement el, int delayMs = 0, double fromY = 10) => Motion.FadeIn(el, delayMs, fromY);

    public static string Fmt(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    public static string Fmt(double seconds) => Fmt(TimeSpan.FromSeconds(seconds));
}

/// <summary>
/// Rolagem suave: cada giro da roda soma ao alvo acumulado (girar rápido anda mais) e a posição o persegue
/// com suavização exponencial a cada frame — sem reiniciar animações.
/// </summary>
/// <summary>
/// Degradê de fim de rolagem desenhado ACIMA do conteúdo, na camada de adorners. Faz o mesmo trabalho do
/// OpacityMask sem custar o ClearType: o texto continua desenhado direto na tela, não num bitmap intermediário.
/// </summary>
sealed class EdgeFadeAdorner : Adorner
{
    public bool Top, Bottom;
    public EdgeFadeAdorner(UIElement target) : base(target) { IsHitTestVisible = false; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = AdornedElement.RenderSize.Width, h = AdornedElement.RenderSize.Height;
        if (h < 40 || (!Top && !Bottom)) return;
        double f = Math.Min(26, h * 0.14);
        var c = K.BgColor;
        if (Top) dc.DrawRectangle(Fade(c, 255, 0), null, new Rect(0, 0, w, f));
        if (Bottom) dc.DrawRectangle(Fade(c, 0, 255), null, new Rect(0, h - f, w, f));
    }

    static Brush Fade(Color c, byte from, byte to)
    {
        var b = new LinearGradientBrush(Color.FromArgb(from, c.R, c.G, c.B), Color.FromArgb(to, c.R, c.G, c.B), 90);
        b.Freeze();
        return b;
    }
}

public static class SmoothScroll
{
    const double PixelsPerDelta = 1.9;   // 120 de delta ≈ 228 px por "clique"
    const double Smoothing = 15;         // maior = mais responsivo

    /// <summary>Suavização por quadro registrada no relógio único do app (sem assinatura própria).</summary>
    sealed class Sink : IFrameSink
    {
        readonly ScrollViewer _sv;
        double _target, _pos;

        public Sink(ScrollViewer sv) { _sv = sv; }

        public void Home() { _pos = _sv.VerticalOffset; _target = _pos; }

        public void Add(double delta)
        {
            _target = Math.Clamp(_target - delta, 0, _sv.ScrollableHeight);
            MotionHost.Attach(this);
        }

        public bool Step(double dt)
        {
            _target = Math.Clamp(_target, 0, _sv.ScrollableHeight);
            _pos += (_target - _pos) * (1 - Math.Exp(-dt * Smoothing));
            if (Math.Abs(_target - _pos) < 0.35)
            {
                _pos = _target;
                _sv.ScrollToVerticalOffset(_pos);
                return false;
            }
            _sv.ScrollToVerticalOffset(_pos);
            return true;
        }
    }

    public static ScrollViewer Create(UIElement content, bool edgeFade = true)
    {
        var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content };
        // O conteúdo de um ScrollViewer continua sendo desenhado FORA da viewport: ao rolar, os pés dos cartões
        // apareciam por cima do cabeçalho da página e na borda da ilha. O recorte prende o conteúdo à área visível.
        sv.ClipToBounds = true;

        // Bordas suaves: em vez de a próxima linha de cartões ser cortada a seco, ela some em degradê. Cada
        // borda só é esmaecida quando existe mais conteúdo para aquele lado (no topo do conteúdo nada é apagado).
        // O degradê é um adorner DESENHADO POR CIMA, nunca um OpacityMask: a máscara rasteriza a subárvore num
        // bitmap e o ClearType morre (texto com AA cinza, o "pixelado" do print). Antes só as Configurações
        // escapavam disso; agora Início, Mídia, Foco, Clipboard e o resto usam este mesmo caminho.
        var fade = new EdgeFadeAdorner(sv);
        bool fadeTop = false, fadeBottom = false;
        void SyncFade()
        {
            if (!edgeFade) return;
            double h = sv.ActualHeight;
            bool top = sv.VerticalOffset > 0.5 && sv.ScrollableHeight > 0.5;
            bool bottom = sv.ScrollableHeight - sv.VerticalOffset > 0.5;
            if (h < 40 || (!top && !bottom)) { top = bottom = false; }
            if (top == fadeTop && bottom == fadeBottom) return;
            fadeTop = top; fadeBottom = bottom;
            fade.Top = top; fade.Bottom = bottom;
            fade.InvalidateVisual();
        }
        sv.Loaded += (_, _) =>
        {
            if (!edgeFade) return;
            // GetAdorners devolve null quando não há nenhum: sem esta checagem o app morria no Loaded.
            if (AdornerLayer.GetAdornerLayer(sv) is { } layer)
            {
                var list = layer.GetAdorners(sv);
                if (list == null || !list.Contains(fade)) layer.Add(fade);
            }
            SyncFade();
        };
        sv.SizeChanged += (_, _) => SyncFade();
        sv.ScrollChanged += (_, _) => SyncFade();
        var sink = new Sink(sv);

        sv.PreviewMouseWheel += (_, e) =>
        {
            if (sv.ScrollableHeight <= 0.5) return;       // nada para rolar: deixa o evento seguir
            e.Handled = true;
            sink.Home();
            sink.Add(e.Delta * PixelsPerDelta);
        };
        sv.Unloaded += (_, _) => MotionHost.Detach(sink);
        return sv;
    }
}

/// <summary>Pill-shaped slider with gradient fill. `Changed` dispara em toda mudança: arraste, setas, leitor de tela.</summary>
public sealed class PillSlider : FrameworkElement, IFrameSink
{
    /// <summary>Passo das setas; `Jump` é o passo com Shift e o de PageUp/PageDown.</summary>
    const double Step = 0.02, Jump = 0.10;

    double _v;
    bool _drag;
    bool _ro;
    /// <summary>Barra só de leitura (o progresso da música) não tem o que o teclado faça nem o que o mouse arraste:
    /// sai do foco e da tabulação, e o cursor volta a ser a seta.</summary>
    public bool ReadOnly
    {
        get => _ro;
        set
        {
            _ro = value;
            Focusable = !value;
            KeyboardNavigation.SetIsTabStop(this, !value);
            Cursor = value ? Cursors.Arrow : Cursors.Hand;
            if (_snake) { SyncFlow(); InvalidateVisual(); }
        }
    }
    public event Action<double>? Changed;
    Brush _fill = K.AccentGradient;
    public Brush Fill { get => _fill; set { _fill = value; InvalidateVisual(); } }
    bool _showThumb;
    public bool ShowThumb { get => _showThumb; set { _showThumb = value; InvalidateVisual(); } }
    /// <summary>Espessura do trilho (6 por padrão; as Configurações pedem o trilho fino da referência).</summary>
    public double TrackHeight
    {
        get => _trackHeight;
        set
        {
            if (_trackHeight == value) return;
            _trackHeight = value;
            if (_snake) SyncFlow();
            InvalidateVisual();
        }
    }
    double _trackHeight = 6;
    /// <summary>Raio do thumb branco (6 por padrão).</summary>
    public double ThumbRadius { get; set; } = 6;
    /// <summary>Halo lime em volta do thumb (true por padrão; as Configurações usam só a bolinha branca).</summary>
    public bool Halo { get; set; } = true;
    /// <summary>Cor do "bolinha" (por padrão branca); a página de Mídia usa a cor da capa.</summary>
    public Brush ThumbBrush { get; set; } = K.White;

    // ---- efeito "cobrinha" (barras de progresso somente leitura) ----
    const double WaveStep = Tz.Snake.Wavelength / 16;
    const double FlatAt = 0.999;
    readonly PathGeometry _waveGeo = new();
    readonly PathFigure _waveFig = new() { IsClosed = false, IsFilled = false };
    readonly PolyLineSegment _waveSeg = new();
    readonly Pen _wavePen = new(Brushes.White, 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
    const double FrameInterval = 1.0 / 30;
    double _elapsed;
    bool _attached;
    bool _snake, _flowing;

    /// <summary>Primeiro argumento da ondulação (0..1): o laço contínuo escreve aqui a cada quadro.</summary>
    public static readonly DependencyProperty WavePhaseProperty = DependencyProperty.Register(
        nameof(WavePhase), typeof(double), typeof(PillSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double WavePhase { get => (double)GetValue(WavePhaseProperty); set => SetValue(WavePhaseProperty, value); }

    /// <summary>Desenha o preenchimento como uma linha ondulada que se achata ao chegar em 100%.</summary>
    public bool Snake
    {
        get => _snake;
        set
        {
            if (_snake == value) return;
            _snake = value;
            InvalidateVisual(); SyncFlow();
        }
    }

    void OnSettingsChanged() => SyncFlow();

    /// <summary>Liga o laço contínuo da onda (a página abre/fecha conforme toca, fica visível e respeita as animações).</summary>
    public bool Flowing
    {
        get => _flowing;
        set { if (_flowing == value) return; _flowing = value; SyncFlow(); }
    }

    internal static bool MediaMotionEnabled(bool shown) =>
        shown && Svc.Media.HasSession && Svc.Media.Playing && Settings.Current.Animations
        && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;

    internal static double WaveAmplitude(double progress, double width, double height, double trackHeight)
    {
        double h = Math.Clamp(trackHeight, 1, 20);
        if (!(progress > 0.0005 && progress < FlatAt && progress * width > h)) return 0;
        double span = Math.Min(progress * width, width - h / 2) - h / 2;
        if (span <= WaveStep) return 0;
        double amp = Math.Min(h * 0.7, (height - h) / 2) * Math.Min(1, (1 - progress) / Tz.Snake.Taper);
        return amp >= 0.04 ? amp : 0;
    }

    void SyncFlow()
    {
        bool active = _snake && _ro && _flowing && IsLoaded && IsVisible
            && WaveAmplitude(_v, ActualWidth, ActualHeight, TrackHeight) > 0
            && Settings.Current.Animations && !SystemMotion.Snap && IslandWindow.Instance?.RenderOnly != true;
        if (active != _attached)
        {
            _attached = active;
            _elapsed = 0;
            if (active) MotionHost.Attach(this);
            else MotionHost.Detach(this);
        }
        if (_snake && (!Settings.Current.Animations || SystemMotion.Snap) && WavePhase != 0) WavePhase = 0;
    }

    double IFrameSink.MinInterval => FrameInterval;

    bool IFrameSink.Step(double dt)
    {
        if (!_attached) return false;
        _elapsed += dt;
        if (_elapsed >= FrameInterval)
        {
            int frames = (int)(_elapsed / FrameInterval);
            double elapsed = frames * FrameInterval;
            _elapsed -= elapsed;
            WavePhase = (WavePhase + elapsed / Tz.Snake.Period) % 1;
        }
        return true;
    }

    public PillSlider()
    {
        Height = 22; Cursor = Cursors.Hand;
        FK.Focusable(this, null);      // foco, tab stop e o anel; o nome chega de `Named(...)`, no ponto de uso
        _waveFig.Segments.Add(_waveSeg);
        _waveGeo.Figures.Add(_waveFig);
        // A página pode ser descartada ao recolher (PageCache): o ajuste global só segura o laço enquanto
        // o controle está na árvore; a página também avisa quando Animations/Reduced mudam (Shown/Hidden).
        Loaded += (_, _) =>
        {
            Settings.Changed -= OnSettingsChanged;
            Settings.Changed += OnSettingsChanged;
            SyncFlow();
        };
        Unloaded += (_, _) =>
        {
            Settings.Changed -= OnSettingsChanged;
            if (_attached) MotionHost.Detach(this);
            _attached = false;
        };
        SizeChanged += (_, _) => { if (_snake) SyncFlow(); };
        IsVisibleChanged += (_, _) => SyncFlow();
    }

    public double Value
    {
        get => _v;
        set
        {
            value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            if (!_drag && value != _v && (_snake || Math.Abs(value - _v) > 0.0005))
            {
                _v = value;
                InvalidateVisual();
                if (_snake && _flowing) SyncFlow();   // mudanças de preferência/visibilidade também param o laço
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = Math.Clamp(TrackHeight, 1, 20), y = (ActualHeight - h) / 2, r = Math.Max(1, ThumbRadius);
        double trackStart = _snake && _ro ? _v * w : 0;
        if (trackStart < w)
            dc.DrawRoundedRectangle(K.Track, null, new Rect(trackStart, y, w - trackStart, h), h / 2, h / 2);
        // A barra de leitura (o progresso) não tem ponto: em 0:00 ele parecia um botão para arrastar, e não dá para
        // mover. Nas barras que o usuário move o mínimo continua: o disco é o único indicador de posição delas
        // (Volume e Brilho não têm thumb) e, sem ele, em 0% sobrava um trilho vazio, sem onde pegar.
        double fw = _ro ? _v * w : Math.Max(h, _v * w);
        double thumbY = ActualHeight / 2;
        if (_snake && _ro) DrawSnake(dc, w, h, y);
        else if (fw > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, fw, h), h / 2, h / 2);
        if (_showThumb)
        {
            double lo = Math.Min(r + 1, w / 2), hi = Math.Max(lo, w - r - 1);   // controle estreito: sem máximo negativo
            double half = Halo ? r + 4 : r;
            double tLo = Math.Min(half + 1, ActualHeight / 2), tHi = Math.Max(tLo, ActualHeight - half - 1);
            var c = new Point(Math.Clamp(_v * w, lo, hi), Math.Clamp(thumbY, tLo, tHi));
            // Halo lime + bolinha branca: o indicador lê como peça física, sem borda dura.
            if (Halo) dc.DrawEllipse(K.AccentGlow, null, c, r + 4, r + 4);
            dc.DrawEllipse(ThumbBrush, null, c, r, r);
        }
    }

    /// <summary>
    /// Preenchimento ondulado: linha central com senoide e amplitude que suaviza no começo, acompanha o
    /// progresso e zera nos últimos 14% (em 100% vira o preenchimento reto de sempre).
    /// </summary>
    void DrawSnake(DrawingContext dc, double w, double h, double y)
    {
        double p = Math.Clamp(_v, 0, 1);
        if (p <= 0.0005) return;
        double fw = p * w;
        double cy = ActualHeight / 2;
        double amp = WaveAmplitude(p, w, ActualHeight, h);
        if (amp == 0)
        {
            dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, fw, h), h / 2, h / 2);
            return;
        }
        double x0 = h / 2, x1 = Math.Min(fw, w - h / 2);
        double span = x1 - x0;
        double k = 2 * Math.PI / Tz.Snake.Wavelength;
        double phase = WavePhase * 2 * Math.PI;
        // Amostragem fixa em DIPs: o avanço da faixa não desloca as cristas.
        int count = (int)Math.Ceiling(span / WaveStep);
        var points = _waveSeg.Points;
        while (points.Count < count) points.Add(new Point());
        while (points.Count > count) points.RemoveAt(points.Count - 1);
        _waveFig.StartPoint = new Point(x0, cy);
        for (int i = 0; i < count; i++)
        {
            double x = Math.Min(x1, x0 + (i + 1) * WaveStep);
            double ramp = Math.Clamp(Math.Min(x - x0, x1 - x) / Tz.Snake.StartRamp, 0, 1);
            double a = amp * ramp * ramp * (3 - 2 * ramp);
            double dy = a * Math.Sin((x - x0) * k - phase);
            points[i] = new Point(x, cy + dy);
        }
        _wavePen.Brush = Fill;
        _wavePen.Thickness = h;
        dc.DrawGeometry(null, _wavePen, _waveGeo);
    }

    void Set(Point p) => Apply(p.X / Math.Max(1, ActualWidth));

    /// <summary>Único caminho de mudança: arraste, teclado e leitor de tela passam todos por aqui.</summary>
    void Apply(double v)
    {
        _v = Math.Clamp(v, 0, 1);
        if (_snake && _flowing) SyncFlow();
        InvalidateVisual();
        Changed?.Invoke(_v);
    }

    /// <summary>Setas andam 2%, com Shift 10% (o mesmo par que o resto do app usa para passos grandes).</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (ReadOnly) { base.OnKeyDown(e); return; }
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? Jump : Step;
        double? to = e.Key switch
        {
            Key.Left or Key.Down => _v - step,
            Key.Right or Key.Up => _v + step,
            Key.PageDown => _v - Jump,
            Key.PageUp => _v + Jump,
            Key.Home => 0,
            Key.End => 1,
            _ => null,
        };
        if (to is not double v) { base.OnKeyDown(e); return; }
        e.Handled = true;
        Apply(v);
    }

    /// <summary>Sem o par de automação o leitor de tela vê a barra como um retângulo sem valor nem ação.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PillSliderPeer(this);

    sealed class PillSliderPeer : FrameworkElementAutomationPeer, IRangeValueProvider
    {
        public PillSliderPeer(PillSlider owner) : base(owner) { }
        PillSlider Sl => (PillSlider)Owner;
        protected override string GetClassNameCore() => nameof(PillSlider);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => Sl.Value;
        public bool IsReadOnly => Sl.ReadOnly;
        public double Minimum => 0;
        public double Maximum => 1;
        public double SmallChange => Step;
        public double LargeChange => Jump;
        public void SetValue(double value) => Sl.Apply(value);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (ReadOnly) return;
        _drag = true; CaptureMouse(); Set(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Set(e.GetPosition(this)); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_drag) { _drag = false; ReleaseMouseCapture(); } e.Handled = true; }
}

/// <summary>Circular usage ring gauge. Null value renders dashed track with "—" (never fabricates data).</summary>
public sealed class RingGauge : FrameworkElement
{
    readonly Spring _shown = new(0);
    readonly MotionLoop _loop;
    double? _v;
    bool _fresh = true;
    public string Caption { get; set; } = "";
    /// <summary>Deslocamento vertical do percentual (deixa espaço para o ícone no topo do anel).</summary>
    public double PercentOffsetY { get; set; }

    // Lápis e arco recriados a cada quadro antes (custo de rasterização/GC); agora congelados/estáveis.
    static readonly Pen TrackPen = MakePen(K.Track, 5), DashPen = MakeDash(), RedPen = MakePen(K.Red, 5, true),
        OrangePen = MakePen(K.Orange, 5, true), AccentPen = MakePen(K.Accent, 5, true);
    static readonly Typeface Face = new(K.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    readonly PathGeometry _arcGeo = new();
    readonly PathFigure _arcFig = new();
    readonly ArcSegment _arcSeg = new() { SweepDirection = SweepDirection.Clockwise };
    FormattedText? _ft;
    string _ftText = "";
    double _ftSize = -1;
    float _ftDpi;

    static Pen MakePen(Brush b, double t, bool round = false)
    {
        var p = new Pen(b, t);
        if (round) { p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round; }
        if (p.CanFreeze) p.Freeze();
        return p;
    }

    static Pen MakeDash()
    {
        var p = new Pen(K.Track, 5);
        p.DashStyle = new DashStyle(new double[] { 1.2, 1.6 }, 0);
        if (p.CanFreeze) p.Freeze();
        return p;
    }

    public RingGauge()
    {
        Width = 64; Height = 64;
        _arcFig.Segments.Add(_arcSeg);
        _arcGeo.Figures.Add(_arcFig);
        // Anel animado: o valor persegue o alvo com mola e o laço para sozinho quando assenta.
        _loop = new MotionLoop(InvalidateVisual);
        _loop.Add(_shown);
    }

    public double? Value
    {
        get => _v;
        set
        {
            _v = value;
            if (value == null) { _fresh = true; InvalidateVisual(); return; }
            double v = Math.Clamp(value.Value, 0, 100);
            if (_fresh || !Settings.Current.Animations) { _shown.Snap(v); _fresh = false; InvalidateVisual(); return; }
            _shown.To(v, 0, 620, 44);
            _loop.Kick();
        }
    }

    /// <summary>0 = 100% (para testar/forçar o mínimo); o desenho parte do topo e anda no sentido horário.</summary>
    double Shown => _fresh ? Math.Clamp(_v ?? 0, 0, 100) : Math.Clamp(_shown.Value, 0, 100);

    protected override void OnRender(DrawingContext dc)
    {
        float dpi = (float)VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double s = Math.Min(ActualWidth, ActualHeight), r = s / 2 - 5.5;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        if (_v == null)
        {
            dc.DrawEllipse(null, DashPen, c, r, r);
        }
        else
        {
            dc.DrawEllipse(null, TrackPen, c, r, r);
            double pct = Shown;
            var pen = pct >= 95 ? RedPen : pct >= 88 ? OrangePen : AccentPen;
            if (pct > 0.4)
            {
                double ang = pct / 100 * 359.9 - 90;
                var start = new Point(c.X, c.Y - r);
                var end = new Point(c.X + r * Math.Cos(ang * Math.PI / 180), c.Y + r * Math.Sin(ang * Math.PI / 180));
                _arcFig.StartPoint = start;
                _arcSeg.Point = end;
                _arcSeg.Size = new Size(r, r);
                _arcSeg.IsLargeArc = pct > 50;
                dc.DrawGeometry(null, pen, _arcGeo);
            }
        }
        string txt = _v == null ? "—" : $"{Math.Round(Shown):0}%";
        double size = Math.Max(11, s * 0.2);
        if (_ft == null || _ftText != txt || Math.Abs(_ftSize - size) > 0.01 || Math.Abs(_ftDpi - dpi) > 0.001)
        {
            _ftText = txt; _ftSize = size; _ftDpi = dpi;
            _ft = new FormattedText(txt, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                Face, size, K.Fg, dpi);
        }
        var ft = _ft!;
        dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2 + PercentOffsetY));
    }
}

/// <summary>
/// Seletor suspenso do tema: mostra a opção atual e abre a lista completa num popup escuro.
/// <para>Substitui o botão que ciclava as opções um clique por vez: numa webcam com 10 formatos, chegar ao
/// último custava até 10 cliques — e cada clique reabria o dispositivo no formato intermediário. Aqui a lista
/// mostra tudo de uma vez e a escolha vai direto ao formato pedido.</para>
/// <para>Desenhado à mão (Border + Popup) em vez de ComboBox porque o ComboBox nativo traz o cromo claro do
/// Windows, que não existe em nenhuma outra superfície do app.</para>
/// </summary>
public sealed class Dropdown : Border
{
    readonly string _name;
    readonly TextBlock _value = K.T("", 11.5, K.Fg, true);
    readonly Popup _popup;
    readonly Border _panel;
    readonly StackPanel _rows = new();
    readonly List<(Border Row, TextBlock Text, TextBlock Check)> _itemRows = new();
    string[] _items = { "Automática" };
    int _sel;
    bool _enabled = true;
    long _closedTick;

    /// <summary>Índice escolhido (0 = primeira opção). Dispara também nas setas do teclado.</summary>
    public event Action<int>? Picked;
    public int Selected => _sel;

    /// <summary>Dica exibida quando o seletor está desabilitado (ex.: câmera desligada).</summary>
    public string? DisabledHint { get; set; }

    public Dropdown(string name)
    {
        _name = name;
        Background = K.Card; BorderBrush = K.Stroke; BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10); Padding = new Thickness(10, 0, 8, 0); Height = 30; Cursor = Cursors.Hand;

        _value.VerticalAlignment = VerticalAlignment.Center;
        _value.TextTrimming = TextTrimming.CharacterEllipsis;
        var face = K.Cols("*", "auto");
        face.Children.Add(_value);
        face.Children.Add(K.Glyph("\uE70D", 9, K.Faint).At(col: 1).Vc().M(6, 0, 0, 0));
        Child = face;

        // O Border não recebe foco ao clique: sem o Focus() explícito, o teclado perdia o seletor depois de usar.
        FK.Focusable(this, name);
        MouseLeftButtonUp += (_, e) => { e.Handled = true; Focus(); if (_enabled) Tap(); };
        MouseEnter += (_, _) => Background = K.CardStrong;
        MouseLeave += (_, _) => Background = K.Card;
        KeyDown += OnKey;

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 236, Content = _rows
        };
        _panel = new Border
        {
            Background = K.CardStrong, BorderBrush = K.StrokeHi, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(4), MinWidth = 180, Child = scroll
        };
        _popup = new Popup
        {
            PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 6,
            StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
            Child = _panel
        };
        // O clique que fecha o popup (fora dele) também chega no campo: sem este respiro, o seletor fecharia e
        // reabriria no mesmo gesto.
        _popup.Closed += (_, _) => _closedTick = Environment.TickCount64;
    }

    /// <summary>Troca rótulos e seleção. Rótulos iguais não reconstroem as linhas (reconstruir com o popup aberto perde o foco).</summary>
    public void SetItems(IReadOnlyList<string> items, int selected, bool enabled)
    {
        if (!_items.SequenceEqual(items))
        {
            _items = items.ToArray();
            _rows.Children.Clear(); _itemRows.Clear();
            for (int i = 0; i < _items.Length; i++) AddRow(i);
        }
        _enabled = enabled;
        Opacity = enabled ? 1 : 0.45;
        ToolTip = enabled ? null : DisabledHint;
        KeyboardNavigation.SetIsTabStop(this, enabled);
        if (!enabled) Close();
        _sel = Math.Clamp(selected, 0, Math.Max(0, _items.Length - 1));
        Sync();
    }

    public void Close() => _popup.IsOpen = false;

    void AddRow(int i)
    {
        var text = K.T(_items[i], 11.5, K.Dim);
        var check = K.Glyph("\uE73E", 11, K.Accent);
        check.Visibility = Visibility.Collapsed;
        var g = K.Cols("*", "auto");
        g.Children.Add(text.Vc());
        g.Children.Add(check.At(col: 1).Vc().M(8, 0, 0, 0));
        var row = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 0, 6, 0), Height = 28, Child = g,
            Background = Brushes.Transparent, Cursor = Cursors.Hand
        };
        FK.Focusable(row, _items[i]);
        int idx = i;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; Pick(idx); };
        row.MouseEnter += (_, _) => row.Background = K.RowHover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter or Key.Space: e.Handled = true; Pick(idx); break;
                case Key.Escape: e.Handled = true; Close(); Focus(); break;
                case Key.Down or Key.Up: e.Handled = true; Move(e.Key == Key.Down ? 1 : -1); break;
            }
        };
        _rows.Children.Add(row);
        _itemRows.Add((row, text, check));
    }

    void Sync()
    {
        string label = _items.Length == 0 ? "" : _items[_sel];
        _value.Text = label;
        AutomationProperties.SetName(this, _name + ": " + label);
        for (int i = 0; i < _itemRows.Count; i++)
        {
            bool on = i == _sel;
            var (row, text, check) = _itemRows[i];
            text.Foreground = on ? K.Fg : K.Dim;
            text.FontWeight = on ? FontWeights.SemiBold : FontWeights.Medium;
            check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetItemStatus(row, on ? "selecionado" : "");
        }
    }

    void Tap()
    {
        // Reabrir no mesmo gesto que fechou é o único caso a evitar; fora dele o clique sempre alterna.
        if (Environment.TickCount64 - _closedTick < 180) return;
        if (_popup.IsOpen) { Close(); return; }
        Open();
    }

    void Open()
    {
        if (_items.Length == 0) return;
        _panel.Width = Math.Max(180, ActualWidth);
        _popup.IsOpen = true;
        if (_sel < _itemRows.Count) _itemRows[_sel].Row.Focus();
    }

    void Move(int d)
    {
        if (_items.Length == 0) return;
        Pick((_sel + d + _items.Length) % _items.Length);
    }

    void Pick(int i)
    {
        bool changed = i >= 0 && i < _items.Length && i != _sel;
        Close();
        Focus();
        if (!changed) { Sync(); return; }
        _sel = i;
        Sync();
        Picked?.Invoke(i);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (!_enabled) return;
        switch (e.Key)
        {
            case Key.Enter or Key.Space: e.Handled = true; Tap(); break;
            case Key.Escape: if (_popup.IsOpen) { e.Handled = true; Close(); } break;
            case Key.Down or Key.Up: e.Handled = true; Move(e.Key == Key.Down ? 1 : -1); break;
        }
    }
}

public interface IPage
{
    FrameworkElement View { get; }
    void Shown();
    void Hidden();
    bool KeepOpen { get; }
}

public abstract class PageBase : IPage
{
    public Grid Root { get; } = new();
    public FrameworkElement View => Root;
    public virtual void Shown() { }
    public virtual void Hidden() { }
    public virtual bool KeepOpen => false;
    /// <summary>Elemento que recebe o portador do matched geometry (o ícone/tempo recolhido viaja até ele).</summary>
    public virtual FrameworkElement? Hero => null;
    /// <summary>Animações ligadas, sem redução de movimento do Windows e com desenho real (fora do --shot).</summary>
    protected static bool MotionOn => Settings.Current.Animate && IslandWindow.Instance?.RenderOnly != true;
    /// <summary>Elementos que entram em cascata quando a página aparece (padrão: cartões e blocos de primeiro nível).</summary>
    public virtual IEnumerable<FrameworkElement> RevealTargets => Motion.Targets(Root);
}

// A aba pode continuar selecionada enquanto o Windows oculta ou suspende a ilha.
// Só páginas com atualizações visuais periódicas participam desta pausa.
public abstract class PollingPage : PageBase
{
    bool _selected;
    protected internal bool Polling { get; private set; }

    public sealed override void Shown()
    {
        _selected = true;
        SyncPolling((Window.GetWindow(View) as IslandWindow ?? IslandWindow.Instance)?.CanPollPages ?? true);
    }

    public sealed override void Hidden()
    {
        _selected = false;
        SyncPolling(false);
    }

    internal void SyncPolling(bool available)
    {
        bool run = _selected && available;
        if (Polling == run) return;
        Polling = run;
        if (run) StartPolling(); else StopPolling();
    }

    protected abstract void StartPolling();
    protected abstract void StopPolling();
}
