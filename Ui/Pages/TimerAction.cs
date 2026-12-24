using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Um único botão mantém o foco enquanto a pílula vira o controle do timer.</summary>
internal sealed class TimerAction : Grid
{
    const double Diameter = 30, SpanWidth = Diameter * 2 + K.Gap;
    static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(TimerAction),
        new PropertyMetadata(0d, (d, e) => ((TimerAction)d).DrawProgress((double)e.NewValue)));

    readonly Button _toggle, _reset;
    readonly RectangleGeometry _clip = new(new Rect(0, 0, SpanWidth, Diameter), Diameter / 2, Diameter / 2);
    readonly TranslateTransform _slide = new();
    readonly TextBlock _label;
    readonly Grid _symbols = new();
    readonly FrameworkElement _play = Ico.Make("play", 14, K.Orange, 1.8);
    readonly FrameworkElement _pause = Ico.Make("pause", 14, K.Orange, 1.8);
    bool _running, _started, _animated, _focus = true;
    readonly bool _pomodoro;
    readonly TranslateTransform _resetShift = new();
    readonly double _diameter;

    public TimerAction(Action toggle, Action reset, bool pomodoro = false)
    {
        _pomodoro = pomodoro;
        if (!pomodoro) Width = SpanWidth;
        Height = _diameter = pomodoro ? 28 : Diameter;
        _reset = FK.RoundButton("\uE72C", pomodoro ? "Reiniciar Pomodoro" : "Reiniciar timer", reset, _diameter, K.CardStrong, K.Fg, 12);
        if (pomodoro)
        {
            var (_, shift) = Motion.Channels(_reset);
            _resetShift = shift;
            SizeChanged += (_, _) => { SetPhase(_focus); DrawProgress((double)GetValue(ProgressProperty)); };
        }
        _reset.HorizontalAlignment = HorizontalAlignment.Left;
        _reset.IsEnabled = false;
        Children.Add(_reset);

        _toggle = AyaKit.Pill("Iniciar", toggle, K.Orange, h: _diameter, size: pomodoro ? 11 : 12, padX: 0);
        _clip.RadiusX = _clip.RadiusY = _diameter / 2;
        _toggle.Clip = _clip;
        _label = (TextBlock)_toggle.Content;
        _toggle.Content = null;
        _label.Margin = new Thickness(-0.8, 0, 0.8, 0);
        _pause.Opacity = 0;
        var face = new Grid { RenderTransform = _slide };
        face.Children.Add(_label);
        _symbols.Children.Add(_play);
        _symbols.Children.Add(_pause);
        face.Children.Add(_symbols);
        _toggle.Content = face;
        Children.Add(_toggle);
        DrawProgress(0);
    }

    public void SetPhase(bool focus)
    {
        _focus = focus;
        string name = focus ? "Iniciar foco" : "Iniciar pausa";
        _label.Text = ActualWidth < 96 ? "Iniciar" : name;
        if (!_started) NameAction(name);
    }

    public void SetResetLabel(string label)
    {
        _reset.ToolTip = label;
        AutomationProperties.SetName(_reset, label);
    }

    void NameAction(string name)
    {
        _toggle.ToolTip = name;
        AutomationProperties.SetName(_toggle, name);
    }

    void DrawProgress(double value)
    {
        double p = Math.Clamp(value, 0, 1);
        double width = _pomodoro && ActualWidth > 0 ? ActualWidth : SpanWidth;
        double inset = _pomodoro ? Math.Max(0, (width - 2 * _diameter - K.Gap) / 2) * p : 0;
        double left = (width - _diameter) * p - inset;
        _resetShift.X = inset;
        _clip.Rect = new Rect(left, 0, width * (1 - p) + _diameter * p, _diameter);
        _slide.X = (left - inset) / 2;
        _label.Opacity = Math.Max(0, 1 - 2 * p);
        _symbols.Opacity = _reset.Opacity = Math.Max(0, 2 * p - 1);
    }

    void ShowAction()
    {
        if (_animated && Settings.Current.Animations && !SystemMotion.Reduced)
        {
            MotionEngine.To(_play, OpacityProperty, _running ? 0 : 1, Tz.Springs.Fade);
            MotionEngine.To(_pause, OpacityProperty, _running ? 1 : 0, Tz.Springs.Fade);
        }
        else
        {
            MotionEngine.Jump(_play, OpacityProperty, _running ? 0 : 1);
            MotionEngine.Jump(_pause, OpacityProperty, _running ? 1 : 0);
        }
    }

    public void Set(bool running, bool started, bool animate)
    {
        started |= running;
        animate &= Settings.Current.Animations && !SystemMotion.Reduced;
        if (_started == started && _running == running && (!_animated || animate)) return;
        bool changeShape = _started != started;
        _started = started;
        _running = running;
        _animated = animate;
        if (!started && _reset.IsKeyboardFocusWithin) _toggle.Focus();
        _reset.IsEnabled = started;
        string name = running ? "Pausar" : started ? "Retomar" : "Iniciar";
        NameAction(!started && _pomodoro ? (_focus ? "Iniciar foco" : "Iniciar pausa") : name);
        if (!animate)
        {
            MotionEngine.Jump(this, ProgressProperty, started ? 1 : 0);
            ShowAction();
        }
        else if (changeShape)
        {
            // Na partida, o triângulo acompanha a pílula até ela assentar.
            // O callback lê o estado atual, inclusive se o usuário já pausou.
            if (!started) ShowAction();
            MotionEngine.To(this, ProgressProperty, started ? 1 : 0, Tz.Springs.Fade,
                done: started ? ShowAction : null);
        }
        else if (!MotionEngine.IsAnimating(this, ProgressProperty)) ShowAction();
    }
}
