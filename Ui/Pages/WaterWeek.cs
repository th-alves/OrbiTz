namespace TzIsland;

/// <summary>Histórico de hidratação. O bit zero representa hoje, na última coluna.</summary>
internal sealed class WaterWeek : Grid
{
    static readonly CultureInfo Pt = new("pt-BR");
    readonly TextBlock[] _labels = new TextBlock[7];
    readonly ScaleTransform[] _fills = new ScaleTransform[7];
    DateTime _today;
    int _mask = -1;
    bool _animated;

    internal WaterWeek()
    {
        for (int i = 0; i < 7; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            var day = new StackPanel { Background = Brushes.Transparent };
            var fill = new Border
            {
                Background = K.Sky, CornerRadius = new CornerRadius(2.5),
                RenderTransform = _fills[i] = new ScaleTransform(1, 0),
                RenderTransformOrigin = FocusPage.FillOrigin
            };
            day.Children.Add(new Border
            {
                Height = 5, Background = K.Track, CornerRadius = new CornerRadius(2.5),
                Margin = new Thickness(i == 0 ? 0 : 2, 0, i == 6 ? 0 : 2, 2),
                Child = fill
            });
            _labels[i] = K.T("", 10, K.Dim, i == 6);
            _labels[i].HorizontalAlignment = HorizontalAlignment.Center;
            day.Children.Add(_labels[i]);
            Children.Add(day.At(col: i));
        }
    }

    internal void Set(int mask, bool animate)
    {
        var today = DateTime.Today;
        mask &= 0x7f;
        animate = animate && Settings.Current.Animations && !SystemMotion.Reduced && _mask >= 0;
        if (today == _today && mask == _mask && (animate || !_animated)) return;
        for (int i = 0; i < 7; i++)
        {
            int age = 6 - i, bit = 1 << age;
            var date = today.AddDays(-age);
            bool drank = (mask & bit) != 0;
            var label = _labels[i];
            label.Text = age == 0 ? "Hoje" : date.ToString("ddd", Pt).TrimEnd('.');
            label.Foreground = drank ? K.Sky : age == 0 ? K.Fg : K.Dim;
            string description = date.ToString("dddd, dd/MM", Pt) +
                (drank ? " — água registrada" : " — sem registro de água");
            label.Named(description);
            ToolTipService.SetToolTip(Children[i], description);
            if (!animate)
                MotionEngine.Jump(_fills[i], ScaleTransform.ScaleYProperty, drank ? 1 : 0);
            else if (((mask ^ _mask) & bit) != 0)
                MotionEngine.To(_fills[i], ScaleTransform.ScaleYProperty, drank ? 1 : 0,
                    Tz.Springs.Liquid, Tz.Stagger(age, Tz.Delays.Wave));
        }
        _today = today;
        _mask = mask;
        _animated = animate;
    }
}
