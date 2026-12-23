using System.Windows.Automation;
using System.Windows.Media.Effects;

namespace TzIsland;

/// <summary>
/// Palco da Aparência: a ilha recolhida no tamanho real sobre um fundo colorido, com o formato, o material, a cor
/// e o tamanho escolhidos (o halo só existe na ilha aberta). A silhueta muda por mola; parada, não desenha nada.
/// </summary>
sealed class IslandPreview : Grid
{
    const double StageH = 148, StageRadius = 12, FloatTop = 14;

    static DependencyProperty Animated(string name) => DependencyProperty.Register(name, typeof(double), typeof(IslandPreview),
        new PropertyMetadata(0.0, (d, _) => ((IslandPreview)d).Reshape()));

    static readonly DependencyProperty BodyWProperty = Animated("BodyW"), BodyHProperty = Animated("BodyH"),
        SideProperty = Animated("Side"), ShoulderProperty = Animated("Shoulder"), RoundProperty = Animated("Round"),
        TopProperty = Animated("Top");

    readonly NotchPath _shape = new();
    readonly TranslateTransform _offset = new();
    readonly Grid _blurHost = new() { IsHitTestVisible = false };
    readonly BlurEffect _blur = new() { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
    readonly Wallpaper _back = new(), _blurred = new();
    readonly Face _face;
    string? _painted;
    bool _placed, _floating;

    public IslandPreview()
    {
        Height = StageH;
        Margin = new Thickness(0);
        ClipToBounds = true;
        _shape.Fill.Transform = _offset;
        _shape.Line.Transform = _offset;
        _blurred.Effect = _blur;
        _blurHost.Children.Add(_blurred);
        _blurHost.Clip = _shape.Fill;
        _face = new Face(this);
        Children.Add(_back);
        Children.Add(_blurHost);
        Children.Add(_face);
        AutomationProperties.SetName(this, "Prévia da ilha recolhida");
    }

    public void Sync()
    {
        var s = Settings.Current;
        _floating = s.Style == IslandStyle.Floating;
        double w = s.CollapsedWidth, h = s.CollapsedHeight;
        double ear = _floating ? 0 : HitRegion.Ear(h);
        double round = HitRegion.CollapsedRadius(_floating, h);

        bool glass = s.Look != IslandLook.SolidBlack && s.BlurAmount > 0;
        _blurHost.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
        _blur.Radius = glass ? s.BlurAmount * 0.5 : 0;
        _face.Material(s);
        if (_painted != s.AccentId)
        {
            _painted = s.AccentId;
            _back.InvalidateVisual();
            _blurred.InvalidateVisual();
        }

        bool animate = _placed && IsLoaded && SettingsUi.Animate;
        _placed = true;
        void Go(DependencyProperty p, double to)
        {
            if (animate) MotionEngine.To(this, p, to, Tz.Springs.Sheet);
            else MotionEngine.Jump(this, p, to);
        }
        Go(BodyWProperty, w);
        Go(BodyHProperty, h);
        Go(SideProperty, ear);
        Go(ShoulderProperty, _floating ? -h / 2 : ear);
        Go(RoundProperty, round);
        Go(TopProperty, _floating ? FloatTop : 0);
        Reshape();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Clip = new RectangleGeometry(new Rect(sizeInfo.NewSize), StageRadius, StageRadius);
        Reshape();
    }

    void Reshape()
    {
        if (ActualWidth <= 0) return;
        double side = (double)GetValue(SideProperty), body = (double)GetValue(BodyWProperty);
        double h = (double)GetValue(BodyHProperty), total = body + 2 * side;
        _offset.Y = (double)GetValue(TopProperty);
        _shape.Update(total, h, side, (double)GetValue(RoundProperty), (ActualWidth - total) / 2,
            (double)GetValue(ShoulderProperty), _floating);
        _face.InvalidateVisual();
    }

    /// <summary>Papel de parede de mentira: colinas nas cores da casa e discos de borda viva, para o desfoque aparecer.</summary>
    sealed class Wallpaper : FrameworkElement
    {
        static readonly Brush Base = K.Card;

        public Wallpaper()
        {
            IsHitTestVisible = false;
            IsVisibleChanged += (_, _) => InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, c = w / 2;
            if (w <= 0 || h <= 0) return;
            var accent = K.Accent.Color;
            var violet = ((SolidColorBrush)K.Violet).Color;
            var sky = ((SolidColorBrush)K.Sky).Color;
            var all = new Rect(0, 0, w, h);
            dc.DrawRectangle(Base, null, all);
            dc.DrawRectangle(new LinearGradientBrush(Fade(violet, 0x8C), Fade(sky, 0x73), 20), null, all);
            Hill(dc, violet, 0x59, new Point(w * 0.16, h * 1.5), w * 0.42, h * 1.05);
            Hill(dc, sky, 0x4D, new Point(w * 0.86, h * 1.55), w * 0.46, h * 1.2);
            Hill(dc, accent, 0x59, new Point(w * 0.52, h * 1.75), w * 0.5, h * 1.15);
            Hill(dc, sky, 0x99, new Point(c + 74, 40), 26, 26);
            Hill(dc, violet, 0x99, new Point(c - 78, 34), 18, 18);
        }

        static Color Fade(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

        static void Hill(DrawingContext dc, Color color, byte alpha, Point at, double rx, double ry)
            => dc.DrawEllipse(new LinearGradientBrush(Fade(color, alpha), Fade(color, (byte)(alpha / 4)), 90), null, at, rx, ry);
    }

    /// <summary>Material, contorno e o conteúdo da ilha. Pincéis prontos no Material: nada novo por quadro.</summary>
    sealed class Face : FrameworkElement
    {
        static readonly Brush SheenDark = Sheen(14, 0), SheenLiquid = Sheen(52, 16);
        static readonly Brush Cover = new LinearGradientBrush(((SolidColorBrush)K.Violet).Color, ((SolidColorBrush)K.Sky).Color, 45);
        static readonly double[] Bars = { 0.45, 0.85, 0.6, 1, 0.35 };

        readonly IslandPreview _owner;
        readonly Pen _rim = new() { Thickness = 0.8 };
        Brush _material = Brushes.Black;
        Brush? _sheen;
        double _sheenH;
        FormattedText? _time;

        public Face(IslandPreview owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        static Brush Sheen(byte top, byte middle)
        {
            var g = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(top, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(middle, 255, 255, 255), 0.45),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
            }, 90);
            g.Freeze();
            return g;
        }

        static Color Tint(double alpha, byte r, byte g, byte b) => Color.FromArgb((byte)Math.Round(255 * alpha), r, g, b);

        // Os mesmos pesos de IslandWindow.ApplyLook.
        public void Material(AppSettings s)
        {
            double a = Math.Clamp(s.Opacity, 0.01, 1);
            _rim.Brush = s.Look switch
            {
                IslandLook.LiquidGlass => IslandWindow.SpecularRim(72),
                IslandLook.DarkGlass => IslandWindow.Rim(26),
                _ => IslandWindow.Rim(18)
            };
            switch (s.Look)
            {
                case IslandLook.LiquidGlass:
                    _material = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Tint(0.16 + 0.34 * a, 28, 30, 36), 0),
                        new GradientStop(Tint(0.28 + 0.42 * a, 12, 13, 16), 0.55),
                        new GradientStop(Tint(0.30 + 0.44 * a, 4, 5, 8), 1)
                    }, 90);
                    _sheen = SheenLiquid;
                    _sheenH = 64;
                    break;
                case IslandLook.DarkGlass:
                    _material = new SolidColorBrush(Tint(0.45 + 0.47 * a, 6, 6, 8));
                    _sheen = SheenDark;
                    _sheenH = 34;
                    break;
                default:
                    _material = IslandWindow.SolidTint;
                    _sheen = null;
                    break;
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double side = (double)_owner.GetValue(SideProperty), w = (double)_owner.GetValue(BodyWProperty);
            double h = (double)_owner.GetValue(BodyHProperty), top = (double)_owner.GetValue(TopProperty);
            if (ActualWidth <= 0 || w <= 1 || h <= 1) return;
            var shape = _owner._shape;
            dc.DrawGeometry(_material, null, shape.Fill);
            if (_sheen != null)
            {
                dc.PushClip(shape.Fill);
                dc.DrawRectangle(_sheen, null, new Rect((ActualWidth - w) / 2 - side, top, w + 2 * side, Math.Min(_sheenH, h)));
                dc.Pop();
            }
            dc.DrawGeometry(null, _rim, shape.Line);

            double x = (ActualWidth - w) / 2, mid = top + h / 2;
            double cover = Math.Min(22, Math.Max(8, h - 14));
            dc.DrawRoundedRectangle(Cover, null, new Rect(x + 12, mid - cover / 2, cover, cover), 6, 6);

            double bar = Math.Min(14, h - 14);
            if (bar > 2)
                for (int i = 0; i < Bars.Length; i++)
                {
                    double bh = bar * Bars[i];
                    dc.DrawRoundedRectangle(K.Accent, null, new Rect(x + w - 12 - (Bars.Length - i) * 5 + 2, mid - bh / 2, 3, bh), 1.5, 1.5);
                }

            _time ??= new FormattedText(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), SettingsUi.Br,
                FlowDirection.LeftToRight, new Typeface(K.FontSemi, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                12.8, K.Fg, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(_time, new Point(x + (w - _time.Width) / 2, mid - _time.Height / 2));
        }
    }
}
