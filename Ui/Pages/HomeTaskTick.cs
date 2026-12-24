using System.Windows.Automation;

namespace TzOrbity;

/// <summary>Conclui a tarefa exibida e protege a próxima contra o segundo clique.</summary>
internal sealed class HomeTaskTick : Grid
{
    const double SizeDip = 24, Mark = 14;
    static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(HomeTaskTick),
        new PropertyMetadata(0d, (d, e) => ((HomeTaskTick)d).DrawTick((double)e.NewValue)));

    readonly Button _button;
    readonly Border _badge, _halo;
    readonly ScaleTransform _pop = new(), _spread = new();
    readonly RectangleGeometry _reveal = new();
    string? _id;
    bool _busy, _animate;

    public HomeTaskTick()
    {
        Width = Height = SizeDip;
        HorizontalAlignment = HorizontalAlignment.Center;
        _button = AyaKit.Circle("check", "Concluir tarefa", Complete, SizeDip, K.CardStrong, K.Fg, Mark);
        // Com movimento reduzido a próxima tarefa já está ativa no segundo clique.
        _button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount > 1) e.Handled = true;
        };
        Children.Add(_button);
        _halo = new Border
        {
            CornerRadius = new CornerRadius(SizeDip / 2), BorderBrush = K.Accent,
            BorderThickness = new Thickness(1), IsHitTestVisible = false, Opacity = 0,
            RenderTransform = _spread, RenderTransformOrigin = new Point(.5, .5)
        };
        Children.Add(_halo);
        var check = Ico.Make("check", Mark, K.Ink, 2.2);
        check.HorizontalAlignment = HorizontalAlignment.Center;
        check.VerticalAlignment = VerticalAlignment.Center;
        check.Clip = _reveal;
        _badge = new Border
        {
            CornerRadius = new CornerRadius(SizeDip / 2), Background = K.Accent, Child = check,
            IsHitTestVisible = false, Opacity = 0,
            RenderTransform = _pop, RenderTransformOrigin = new Point(.5, .5)
        };
        Children.Add(_badge);
        ShowTask(null, false);
    }

    TaskItem? Pending() => _id == null ? null : Svc.Tasks.Items.FirstOrDefault(t => !t.Done && t.Id == _id);

    public void ShowTask(string? id, bool animate = true)
    {
        _id = id;
        _animate = animate;
        if (_busy && (!animate || !Settings.Current.Animations || SystemMotion.Reduced))
        {
            MotionEngine.Jump(this, ProgressProperty, 0);
            _busy = false;
        }
        var task = Pending();
        string label = task == null ? "Nenhuma tarefa pendente" : $"Concluir tarefa {task.Text}";
        _button.ToolTip = label;
        AutomationProperties.SetName(_button, label);
        _button.IsEnabled = task != null && !_busy;
    }

    void Complete()
    {
        if (_busy || Pending() is not { } task) return;
        // ToggleDone notifica a página de forma síncrona. Guarde o alvo antes
        // de o serviço avançar a lista e preserve o ciclo das tarefas recorrentes.
        if (_animate && Settings.Current.Animations && !SystemMotion.Reduced)
        {
            _busy = true;
            _button.IsEnabled = false;
            MotionEngine.Jump(this, ProgressProperty, 0);
            MotionEngine.To(this, ProgressProperty, 1, Tz.Springs.Settle, done: () =>
            {
                _busy = false;
                _button.IsEnabled = Pending() != null;
            });
        }
        Svc.Tasks.ToggleDone(task);
    }

    void DrawTick(double value)
    {
        double p = Math.Clamp(value, 0, 1);
        double stroke = Math.Clamp((p - .15) / .6, 0, 1);
        _reveal.Rect = new Rect(0, 0, Mark * stroke, Mark);
        _badge.Opacity = Math.Clamp(Math.Min(p * 5, (1 - p) * 12), 0, 1);
        _pop.ScaleX = _pop.ScaleY = 1 - .25 * (1 - p) + .28 * Math.Sin(Math.PI * p);
        _halo.Opacity = Math.Sin(Math.PI * p) * .6;
        _spread.ScaleX = _spread.ScaleY = 1 + p * .5;
    }
}
