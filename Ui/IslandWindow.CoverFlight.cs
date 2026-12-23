namespace TzIsland;

public sealed partial class IslandWindow
{
    // A altura já animada é a linha do tempo, inclusive quando o gesto se inverte.
    bool _carryArt;
    readonly CoverFlight _flyingCover = new() { IsHitTestVisible = false, Opacity = 0 };
    FrameworkElement? _flightStart, _flightEnd;

    internal static double CoverProgress(double height, double mini, double large)
    {
        if (!double.IsFinite(height) || !double.IsFinite(mini) || !double.IsFinite(large) || large <= mini) return 0;
        return Math.Clamp((height - mini) / (large - mini), 0, 1);
    }

    void EndCoverFlight()
    {
        _carryArt = false;
        RestoreCover();
    }

    void RestoreCover()
    {
        if (_flightStart != null) _flightStart.Opacity = 1;
        if (_flightEnd != null) _flightEnd.Opacity = 1;
        _flightStart = _flightEnd = null;
        _flyingCover.Opacity = 0;
        _flyingCover.Art.ImageSource = null;
    }

    const double Handoff = .08;     // fração do percurso em que a capa em voo e a parada se revezam

    void UpdateCoverFlight(double height)
    {
        if (!_carryArt) return;
        if (_phase == Phase.Settled || !S.Animate || _live is not (Live.Media or Live.Both)
            || Svc.Media.Cover is not { } art || !ReferenceEquals(art, _liveArt))
        {
            EndCoverFlight();
            return;
        }

        var page = CurrentPage();
        FrameworkElement? slot = page switch
        {
            HomePage home => home.AlbumSlot,
            MediaPage media => media.Hero,
            _ => null
        };
        if (slot == null || !slot.IsVisible || !_layers.IsAncestorOf(slot)
            || _mIcon.Child is not FrameworkElement thumb || !thumb.IsVisible
            || slot.ActualWidth < 1 || slot.ActualHeight < 1 || thumb.ActualWidth < 1 || thumb.ActualHeight < 1)
        {
            RestoreCover();
            return;
        }

        double t = CoverProgress(height, S.CollapsedHeight, PageHeight);
        // Sai e chega antes de trocar de dono: o cruzamento de opacidade só acontece com as duas capas no mesmo lugar.
        double alpha = Math.Clamp(Math.Min(t, 1 - t) / Handoff, 0, 1);
        if (alpha == 0) { RestoreCover(); return; }
        if (_flightStart != thumb || _flightEnd != slot)
        {
            RestoreCover();
            _flightStart = thumb;
            _flightEnd = slot;
        }

        t = Math.Clamp((t - Handoff) / (1 - 2 * Handoff), 0, 1);
        t = t * t * (3 - 2 * t);
        // Medir os centros evita aumentar o diâmetro do vinil durante sua rotação.
        Point a = thumb.TranslatePoint(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), _layers);
        Point b = slot.TranslatePoint(new Point(slot.ActualWidth / 2, slot.ActualHeight / 2), _layers);
        double side = Math.Min(slot.ActualWidth, slot.ActualHeight) * _expScale.ScaleX;
        double width = thumb.ActualWidth + (side - thumb.ActualWidth) * t;
        double h = thumb.ActualHeight + (side - thumb.ActualHeight) * t;
        var center = a + (b - a) * t;
        double radius = slot is Border box ? box.CornerRadius.TopLeft : side / 2;
        _flyingCover.Place(art, new Rect(center.X - width / 2, center.Y - h / 2, width, h),
            7 + (radius - 7) * t, page is MediaPage && S.CoverContain);
        _flyingCover.Opacity = alpha;
        thumb.Opacity = slot.Opacity = 1 - alpha;
    }

    sealed class CoverFlight : FrameworkElement
    {
        internal readonly ImageBrush Art = new();
        Rect _bounds;
        double _radius;

        public void Place(ImageSource art, Rect bounds, double radius, bool contain)
        {
            if (Art.ImageSource != art) Art.ImageSource = art;
            Art.Stretch = contain ? Stretch.Uniform : Stretch.UniformToFill;
            _bounds = bounds;
            _radius = radius;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Art.ImageSource == null) return;
            dc.DrawRoundedRectangle(K.CardStrong, null, _bounds, _radius, _radius);
            dc.DrawRoundedRectangle(Art, null, _bounds, _radius, _radius);
        }
    }
}
