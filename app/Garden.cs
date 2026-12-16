using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    FrameworkElement Garden(DateTime first, DayProgress[] days)
    {
        bool night = Season == 4;
        var heading = Docked(Txt("时光花园    ·    " + first.ToString("M 月"), 18, Ink, true),
            (Dock.Right, Txt($"已开 {days.Count(d => d.Complete)} 朵", 15, Green, true)));
        var plants = new UniformGrid { Rows = 1 };
        for (int i = 0; i < days.Length; i++)
        {
            DateTime day = first.AddDays(i);
            var p = days[i];
            string description = day.ToString("M 月 d 日 dddd") + "    " +
                (p.Total == 0 ? "没有待办" : $"已完成 {p.Done} / {p.Total}") + (p.Complete ? "    圆满" : "");
            var num = Txt(day.Day.ToString(), 11, day == today || p.Complete ? Green : Muted);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            if (day == today) num.FontWeight = FontWeights.Bold;
            var plant = new GardenPlant(day, p, day > today);
            var button = Btn(Col(plant, num.Space(0, 4)), () => Day(day, true), day == today ? "#26589FAB" : Clear, Ink, 12, description);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(0);
            AutomationProperties.SetName(button, description);
            plants.Children.Add(button);
        }
        var plot = new Grid { ClipToBounds = true };
        plot.Children.Add(new Meadow());
        plot.Children.Add(plants);
        var legend = Txt("一天一朵，未圆满的日子留作青草。点日期查看当天。", 12, Muted);
        legend.TextWrapping = TextWrapping.Wrap;
        var frame = Box(Col(heading, plot.Space(0, 7), legend), night ? Jade : "#FFFEFA", 16, 14);
        frame.Margin = new Thickness(3, 0, 3, 10);
        return frame;
    }
}

sealed class Meadow : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        if (w <= 0) return;
        bool night = Season == 4;
        var sky = new LinearGradientBrush(B(night ? "#172640" : "#00FFFFFF").Color,
            B(night ? "#334969" : Tint).Color, 90);
        dc.DrawRoundedRectangle(sky, null, new Rect(0, 0, w, 87), 10, 10);
        dc.PushTransform(new ScaleTransform(w / 960, 1));
        dc.DrawGeometry(B(night ? "#334C68" : "#40639B86"), null,
            Geometry.Parse("M0 66 Q100 35 220 57 T440 58 Q620 24 730 53 T960 55 L960 83 L0 83Z"));
        dc.DrawGeometry(B(night ? "#27455D" : "#52649A79"), null,
            Geometry.Parse("M0 67 Q170 54 340 72 T630 64 Q760 47 960 74 L960 81 Q960 87 953 87 L7 87 Q0 87 0 80Z"));
        dc.Pop();
        var rng = new Random(175);
        for (int i = 0; i < 64; i++)
        {
            double radius = .4 + rng.NextDouble() * .9;
            dc.DrawEllipse(B(night ? "#9BF8E3B4" : "#ABFFFFFF"), null,
                new Point(6 + (w - 12) * rng.NextDouble(), 6 + 61 * rng.NextDouble()), radius, radius);
        }
    }
}

sealed class GardenPlant : FrameworkElement
{
    static readonly string[][] petals =
    {
        new[] { "#D96C8B", "#F8B9B5", "#E87B70" }, new[] { "#F3A2B6", "#FAF5ED", "#DF6790" },
        new[] { "#E49436", "#C65733", "#F1BE52" }, new[] { "#FFFFFF", "#A24D67", "#E17F91" },
        new[] { "#C5CDF7", "#E7CE93", "#91DFD0" }
    };
    static readonly Geometry leaf = Geometry.Parse("M0 0 Q-9 -1 -9 -11 Q-1 -10 0 0Z");
    static readonly Geometry blade = Geometry.Parse("M0 1 Q-4 -13 -9 -18 Q-2 -16 0 1Z");
    readonly DateTime day;
    readonly DayProgress progress;
    readonly bool future, printing;
    public GardenPlant(DateTime date, DayProgress state, bool later, bool print = false)
    {
        day = date; progress = state; future = later; printing = print;
        Height = 87;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        int i = day.DayOfYear;
        bool night = !printing && Season == 4;
        double height = 33 + (i * 17 % 29);
        double size = Math.Min(1, ActualWidth / 24);
        var green = B(night ? "#8FC5B8" : "#316E58");
        var light = B(night ? "#5A918C" : "#659565");
        dc.PushTransform(new TranslateTransform(ActualWidth / 2, 81));
        dc.PushTransform(new ScaleTransform(size, 1));
        if (progress.Complete)
        {
            double tilt = i % 2 == 0 ? 1 : -1;
            var stem = new StreamGeometry();
            using (var path = stem.Open())
            {
                path.BeginFigure(new Point(), false, false);
                path.BezierTo(new Point(-5 * tilt, -height * .48), new Point(4 * tilt, -height * .55),
                    new Point(0, -height), true, false);
            }
            dc.DrawGeometry(null, new Pen(green, 1.45), stem);
            dc.PushTransform(new TranslateTransform(-tilt, -height * .31));
            dc.DrawGeometry(green, null, leaf);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(0, -height * .54));
            dc.PushTransform(new ScaleTransform(-1, .82));
            dc.DrawGeometry(light, null, leaf);
            dc.Pop(); dc.Pop();
            dc.PushTransform(new TranslateTransform(0, -height));
            var pigment = B(petals[printing ? (day.Month % 12 / 3 + 3) % 4 : Season][i % 3]);
            if (night) dc.DrawEllipse(new RadialGradientBrush(pigment.Color, Colors.Transparent), null, new Point(), 13, 13);
            int count = Season == 2 ? 9 : (5 + i % 3);
            for (int k = 0; k < count; k++)
            {
                dc.PushTransform(new RotateTransform(i * 23 + k * 360d / count));
                dc.DrawEllipse(pigment, new Pen(B("#58FFFFFF"), .6), new Point(0, -5), count > 7 ? 1.9 : 3.3, 4.8);
                dc.Pop();
            }
            dc.DrawEllipse(B("#98513C"), null, new Point(), 3.5, 3.5);
            dc.DrawEllipse(B("#FFE399"), null, new Point(0, -.5), 2.5, 2.5);
            dc.Pop();
        }
        else if (!future)
        {
            dc.PushOpacity(progress.Total > 0 ? .95 : .58);
            for (int k = 0; k < 3; k++)
            {
                dc.PushTransform(new RotateTransform(k * 28 + (i % 9) - 5));
                double factor = .55 + ((i + 2 * k) % 6) * .09;
                dc.PushTransform(new ScaleTransform(factor, factor));
                dc.DrawGeometry(k == 1 ? green : light, null, blade);
                dc.Pop(); dc.Pop();
            }
            dc.Pop();
        }
        else dc.DrawEllipse(B("#70FCFEEC"), null, new Point(0, -1), 2, 2);
        dc.Pop(); dc.Pop();
    }
}
