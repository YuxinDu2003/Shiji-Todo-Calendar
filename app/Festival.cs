using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static Shiji.Ui;

namespace Shiji;

static partial class Ui
{
    public static Border Seal(bool mini, bool animate)
    {
        var pigment = Season == 4 || mini ? "#F9947B" : "#B04638";
        var type = Txt("圆满", mini ? 9 : 11, pigment, true);
        type.TextTrimming = TextTrimming.None;
        var stamp = Box(type, Season == 4 ? "#402B1C24" : "#12DB6541", 0, 3);
        stamp.Padding = new Thickness(2, 1, 2, 1);
        stamp.BorderThickness = new Thickness(1);
        stamp.BorderBrush = B(pigment);
        stamp.VerticalAlignment = VerticalAlignment.Center;
        stamp.ToolTip = "当天待办全部完成";
        stamp.RenderTransformOrigin = new Point(.5, .5);
        var scale = new ScaleTransform();
        var transform = new TransformGroup();
        transform.Children.Add(scale);
        transform.Children.Add(new RotateTransform(-7));
        stamp.RenderTransform = transform;
        if (animate)
        {
            var drop = new DoubleAnimation(1.75, 1, TimeSpan.FromMilliseconds(360))
            {
                BeginTime = TimeSpan.FromMilliseconds(270),
                EasingFunction = new BackEase { Amplitude = .48, EasingMode = EasingMode.EaseOut }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, drop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, drop);
            stamp.Opacity = 0;
            stamp.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
                { BeginTime = TimeSpan.FromMilliseconds(270) });
        }
        return stamp;
    }
}

// One short, non-interactive scene. No background timer or external assets.
sealed class Festival : FrameworkElement
{
    static readonly string[][] verses =
    {
        new[] { "春风有信，努力有期", "花开一朵，春满一笺", "今日事了，晚风正好" },
        new[] { "清风入怀，万事从容", "一灯如豆，满院流萤", "荷风吹尽一日忙" },
        new[] { "一叶知秋，满载而归", "林间拾得一枚秋", "一日耕耘，满纸秋光" },
        new[] { "岁暮天寒，心有暖阳", "窗外落雪，灯下心安", "且温一盏茶，静听雪落" },
        new[] { "星河入梦，今夜好眠", "今夜星光，落在你的书页上", "月上枝头，心事轻舟" }
    };
    static readonly Random random = new();
    static readonly Geometry petal = Geometry.Parse("M0 9 C-10 1 -8 -11 -1 -8 L0 -5 L2 -8 C9 -10 9 3 0 9Z");
    static readonly Geometry maple = Geometry.Parse("M0 8 L-7 9 -6 6 -13 0 -9 -1 -10 -6 -4 -3 -5 -10 -2 -8 0 -15 3 -8 6 -10 5 -2 10 -6 9 0 13 1 6 6 7 9Z");
    static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(Festival),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    readonly int theme;
    readonly bool compact;
    Festival(int season, bool small) { theme = season; compact = small; }

    public static void Sweep(Border bar, int total)
    {
        var scale = new ScaleTransform();
        bar.RenderTransform = scale;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1 - 1d / total, 1,
            TimeSpan.FromMilliseconds(640)) { EasingFunction = Gentle() });
        var glint = new Border
        {
            Width = 74, HorizontalAlignment = HorizontalAlignment.Left,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops = { new GradientStop(Colors.Transparent, 0), new GradientStop(B("#E6FFF2C8").Color, .5),
                    new GradientStop(Colors.Transparent, 1) }
            }
        };
        bar.ClipToBounds = true;
        bar.Child = glint;
        bar.Loaded += (_, _) =>
        {
            var slide = new TranslateTransform();
            glint.RenderTransform = slide;
            var light = new DoubleAnimation(-74, bar.ActualWidth + 4, TimeSpan.FromMilliseconds(940))
                { EasingFunction = Gentle() };
            light.Completed += (_, _) => bar.Child = null;
            slide.BeginAnimation(TranslateTransform.XProperty, light);
        };
    }

    sealed class Layer : Grid { }
    public static void Play(Grid host, int season, bool small)
    {
        for (int i = host.Children.Count - 1; i >= 0; i--)
            if (host.Children[i] is Layer) host.Children.RemoveAt(i);
        var scene = new Layer { IsHitTestVisible = false, ClipToBounds = true };
        Panel.SetZIndex(scene, 50);
        var dust = new Festival(season, small);
        var verse = verses[season][random.Next(verses[season].Length)];
        var text = FullText(verse, small ? 15 : 20, Ink, true);
        text.TextAlignment = TextAlignment.Center;
        var mark = Seal(false, true);
        var card = Box(Docked(text, (Dock.Left, mark.Space(9))), Jade, small ? 8 : 16, 16);
        card.MaxWidth = 485;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new Thickness(9, small ? 45 : 134, 9, 0);
        card.BorderThickness = new Thickness(1); card.BorderBrush = B(Line);
        // Widget resources favour light text over transparent wallpaper. This card is opaque.
        card.Resources[Ink] = B(Ink);
        card.Opacity = 0;
        var drift = new TranslateTransform();
        card.RenderTransform = drift;
        scene.Children.Add(dust); scene.Children.Add(card); host.Children.Add(scene);
        drift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(540)) { EasingFunction = Gentle() });
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(430))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2400))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3140))));
        fade.Completed += (_, _) => host.Children.Remove(scene);
        card.BeginAnimation(OpacityProperty, fade);
        dust.BeginAnimation(PhaseProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(2350)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double u = (double)GetValue(PhaseProperty);
        if (u <= 0 || u >= 1) return;
        double width = Math.Min(ActualWidth, 1120), height = Math.Min(ActualHeight, compact ? 370 : 670);
        double left = (ActualWidth - width) / 2;
        var rng = new Random(73);
        int n = theme == 4 ? 6 : compact ? 13 : 26;
        for (int i = 0; i < n; i++)
        {
            double x = rng.NextDouble(), y = rng.NextDouble(), seed = rng.NextDouble(), z = rng.NextDouble();
            double t = (u - .26 * seed) / (.54 + .2 * z);
            if (t <= 0 || t >= 1) continue;
            double alpha = Math.Min(1, 6 * Math.Min(t, 1 - t));
            double angle = 6.28 * (x + t);
            dc.PushOpacity(alpha * (.65 + z * .35));
            if (theme == 4)
            {
                double distance = t * (.6 + t * .4) * width * .65;
                var head = new Point(left + width * (.5 + .54 * x) - distance, height * (.08 + .32 * y) + distance * .46);
                double length = Math.Min(135, width * .26) * Math.Min(1, 5 * t);
                var tail = new Point(head.X + length, head.Y - length * .46);
                var trail = new LinearGradientBrush(B("#FFF2D4").Color, B("#00B9DEFF").Color, new Point(0, 1), new Point(1, 0));
                dc.DrawLine(new Pen(trail, 1.5), head, tail);
                dc.DrawEllipse(B("#50E0F3FF"), null, head, 5, 5);
                dc.DrawEllipse(B("#FFF3D7"), null, head, 2, 2);
            }
            else if (theme == 1)
            {
                var p = new Point(left + x * width + 26 * Math.Sin(angle), height * (.45 + .55 * y - .42 * t) + 13 * Math.Cos(angle * 2));
                double r = (9 + 7 * z) * (.85 + .15 * Math.Sin(angle * 3));
                dc.DrawEllipse(new RadialGradientBrush(B("#EAFFE886").Color, B("#00FFDF77").Color), null, p, r, r);
                dc.DrawEllipse(B("#FFFFEB"), null, p, 2, 2);
            }
            else
            {
                double px = left + x * width + 35 * Math.Sin(angle) + t * 52;
                double py = height * (.1 * y + t * (.55 + .37 * z) + .1 * t * t);
                dc.PushTransform(new TranslateTransform(px, py));
                dc.PushTransform(new RotateTransform(340 * y + 188 * t + 32 * Math.Sin(angle)));
                double size = (compact ? .48 : .65) + z * .46;
                dc.PushTransform(new ScaleTransform(size * (.65 + .35 * Math.Cos(angle * 2)), size));
                if (theme == 3)
                {
                    var pen = new Pen(B("#F8FCFF"), 1.4);
                    for (int j = 0; j < 3; j++)
                    {
                        dc.PushTransform(new RotateTransform(60 * j));
                        dc.DrawLine(pen, new Point(-6, 0), new Point(6, 0));
                        dc.Pop();
                    }
                    dc.DrawEllipse(B("#F5FAFF"), null, new Point(), 2, 2);
                }
                else if (theme == 2)
                {
                    dc.DrawGeometry(B(i % 2 == 0 ? "#C85C35" : "#DF9539"), null, maple);
                    dc.DrawLine(new Pen(B("#965038"), 1), new Point(0, -7), new Point(0, 14));
                }
                else
                {
                    dc.DrawGeometry(B(i % 2 == 0 ? "#F6AFC1" : "#FFE1E1"), new Pen(B("#CCDF8EA3"), .65), petal);
                    dc.DrawLine(new Pen(B("#AAEC8BA2"), 1), new Point(0, 8), new Point(0, 2));
                }
                dc.Pop(); dc.Pop(); dc.Pop();
            }
            dc.Pop();
        }
    }
}
