using System.Windows.Input;

namespace TzIsland;

public sealed partial class IslandWindow
{
    readonly Dictionary<string, Spring> _hoverSprings = new();

    const double MaxHoverBoost = .06;

    internal static double NavProximity(double offsetX, double offsetY)
    {
        double dx = offsetX / LensW, dy = offsetY / (1.5 * LensH);
        double weight = 1 - dx * dx - dy * dy;
        return weight > 0 ? MaxHoverBoost * weight * weight : 0;
    }

    bool CanHover => _st == St.Expanded && S.Animate && !Game.QuietAnimations
        && _navTrack.IsVisible && _navTrack.IsHitTestVisible && Mouse.LeftButton != MouseButtonState.Pressed;

    double HoverBoost(string id) => CanHover
        && _hoverSprings.TryGetValue(id, out var spring) ? Math.Clamp(spring.Value, 0, MaxHoverBoost) : 0;

    void InitNavHover()
    {
        if (RenderOnly) return;
        var sink = new NavHoverSink(this);
        _navTrack.MouseEnter += (_, _) => Update();
        _navTrack.MouseMove += (_, _) => Update();
        _navTrack.MouseLeave += (_, _) => Update();
        _navTrack.PreviewMouseDown += (_, _) => Reset();
        _navTrack.PreviewMouseUp += (_, _) => Update();
        _navScroll.ScrollChanged += (_, _) => Update();
        _navTrack.IsVisibleChanged += (_, _) => Reset();
        _railHost.IsHitTestVisibleChanged += (_, _) => Reset();
        Unloaded += (_, _) => Reset();
        Closed += (_, _) => Reset();
        _navTrack.LostMouseCapture += (_, _) => Update();

        void Reset()
        {
            if (_hoverSprings.Count == 0) return;
            MotionHost.Detach(sink);
            _hoverSprings.Clear();
            RepaintHover();
        }

        void Update()
        {
            if (!CanHover)
            {
                Reset();
                return;
            }

            // Mesmo espaço dos centros da lente, inclusive durante a rolagem.
            var p = Mouse.GetPosition(_navTrack);
            bool moving = false;
            foreach (var (id, center) in _navCenter)
            {
                double target = _navTrack.IsMouseOver
                    ? NavProximity(p.X - _navTrack.ActualWidth / 2, p.Y - center) : 0;
                if (!_hoverSprings.TryGetValue(id, out var spring))
                {
                    if (target == 0) continue;
                    _hoverSprings[id] = spring = new Spring(0).Tune(.0001, .001);
                }
                if (spring.Target == target) continue;
                spring.To(target, 0, Tz.Springs.Lift);
                moving = true;
            }
            if (moving) MotionHost.Attach(sink);
        }
    }

    void RepaintHover()
    {
        _lastLensC = double.NaN;
        PaintNavIcons();
    }

    sealed class NavHoverSink(IslandWindow owner) : IFrameSink
    {
        public bool Step(double dt)
        {
            if (!owner.CanHover) owner._hoverSprings.Clear();
            bool moving = false;
            foreach (var (id, spring) in owner._hoverSprings)
            {
                if (!owner._navCenter.ContainsKey(id))
                {
                    owner._hoverSprings.Remove(id);
                    continue;
                }
                spring.Step(dt);
                if (!spring.Settled) moving = true;
                else if (spring.Target == 0) owner._hoverSprings.Remove(id);
            }
            owner.RepaintHover();
            return moving;
        }
    }
}
