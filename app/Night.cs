using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using static Shiji.Ui;

namespace Shiji;

static partial class Ui
{
    public static readonly TimeSpan Dusk = TimeSpan.FromMilliseconds(760);
    public static IEasingFunction Gentle() => new SineEase { EasingMode = EasingMode.EaseInOut };

    // Capture before changing shared brushes. Keep just one temporary layer and
    // limit its resolution on very large screens. The live controls stay usable.
    public static void Veil(Grid stage)
    {
        if (stage == null || !stage.IsVisible || !stage.IsLoaded || !SystemParameters.ClientAreaAnimation ||
            stage.ActualWidth < 1 || stage.ActualHeight < 1 || Window.GetWindow(stage)?.WindowState == WindowState.Minimized) return;
        double w = stage.ActualWidth, h = stage.ActualHeight;
        double scale = Math.Min(VisualTreeHelper.GetDpi(stage).DpiScaleX, Math.Sqrt(3200000 / (w * h)));
        RenderTargetBitmap frame;
        try
        {
            frame = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            frame.Render(stage);
            frame.Freeze();
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is OutOfMemoryException ||
            ex is System.Runtime.InteropServices.COMException) { return; }
        if (stage.Tag is Border prior)
        {
            prior.BeginAnimation(UIElement.OpacityProperty, null);
            stage.Children.Remove(prior);
            prior.Background = null;
        }
        var veil = new Border { IsHitTestVisible = false, Background = new ImageBrush(frame) { Stretch = Stretch.Fill } };
        Panel.SetZIndex(veil, 100);
        stage.Children.Add(veil);
        stage.Tag = veil;
        var fade = new DoubleAnimation(1, 0, Dusk) { EasingFunction = Gentle() };
        fade.Completed += (_, _) =>
        {
            if (ReferenceEquals(stage.Tag, veil)) stage.Tag = null;
            stage.Children.Remove(veil);
            veil.Background = null;
        };
        veil.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}

// The two skies share one paper texture, horizon, pine tree and fishing boat.
sealed class RiverSky : Grid
{
    readonly bool night, custom;
    readonly Action<bool> motion;
    Window owner;
    static BitmapSource ink;
    static BitmapSource Moonlight(BitmapSource source)
    {
        if (ink != null) return ink;
        // A one-byte luminance map keeps the original brush strokes visible at night.
        var grey = new FormatConvertedBitmap(source, PixelFormats.Gray8, null, 0);
        var values = new byte[grey.PixelWidth * grey.PixelHeight];
        grey.CopyPixels(values, grey.PixelWidth, 0);
        var tones = new System.Collections.Generic.List<Color>();
        for (int i = 0; i < 256; i++)
        {
            double t = Math.Pow(i / 255d, 2.3);
            tones.Add(Color.FromRgb((byte)(8 + 87 * t), (byte)(23 + 107 * t), (byte)(30 + 109 * t)));
        }
        ink = BitmapSource.Create(grey.PixelWidth, grey.PixelHeight, 96, 96, PixelFormats.Indexed8,
            new BitmapPalette(tones), values, grey.PixelWidth);
        ink.Freeze();
        return ink;
    }

    public RiverSky(BitmapSource image, bool userCover, bool enabled)
    {
        night = Season == 4;
        custom = userCover;
        IsHitTestVisible = false;
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Right;
        OpacityMask = new LinearGradientBrush(Colors.Transparent, Colors.White, new Point(.04, 0), new Point(.54, 0));
        var brush = new ImageBrush(night && !custom ? Moonlight(image) : image)
        {
            Viewbox = custom ? new Rect(0, .21, 1, .56) : new Rect(0, .032, 1, .764), Stretch = Stretch.Fill
        };
        Children.Add(new Border { Background = brush, Opacity = night ? (custom ? .38 : .97) : Season == 2 ? .39 : .72 });
        if (night && !custom)
        {
            Children.Add(new Border { Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), GradientStops =
                {
                    new GradientStop(B("#EC0D2533").Color, 0), new GradientStop(B("#A8133440").Color, .39),
                    new GradientStop(B("#44153339").Color, .74), new GradientStop(B("#AA102931").Color, 1)
                }
            }});
            Children.Add(new MoonRiver());
        }
        if (!enabled || !SystemParameters.ClientAreaAnimation) return;
        Action<bool> tracks = null;
        void Loop(Animatable target, DependencyProperty property, double a, double b, double seconds)
        {
            var animation = new DoubleAnimation(a, b, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Gentle()
            };
            Timeline.SetDesiredFrameRate(animation, 18);
            tracks += play => target.BeginAnimation(property, play ? animation : null);
        }
        for (int i = 0; i < 2; i++)
        {
            var mist = new RadialGradientBrush(B(night ? "#4097C4C5" : "#80FFFEF2").Color, Colors.Transparent);
            var drift = new TranslateTransform();
            var band = new Border
            {
                Background = mist, RenderTransform = drift, Width = i == 0 ? 285 : 390, Height = i == 0 ? 21 : 28,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(i == 0 ? 154 : -30, i == 0 ? 51 : 69, 0, 0)
            };
            Children.Add(band);
            Loop(drift, TranslateTransform.XProperty, i == 0 ? -105 : 82, i == 0 ? 114 : -116, 17 + 8 * i);
        }
        if (night)
        {
            var random = new Random(198);
            for (int i = 0; i < 15; i++)
            {
                var glow = new SolidColorBrush(B(i % 3 == 0 ? "#FFF1C8" : "#CFEDFF").Color);
                double size = i % 4 == 0 ? 2.3 : 1.5;
                var star = new System.Windows.Shapes.Ellipse
                {
                    Fill = glow, Height = size, Width = size, HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top
                };
                double x = .24 + random.NextDouble() * .48, y = 3 + random.NextDouble() * 33;
                SizeChanged += (_, _) => star.Margin = new Thickness(ActualWidth * x, y, 0, 0);
                Children.Add(star);
                Loop(glow, Brush.OpacityProperty, .14, .95, 1.9 + random.NextDouble() * 4);
            }
        }
        motion = tracks;
        Loaded += (_, _) =>
        {
            owner = Window.GetWindow(this);
            if (owner != null) owner.StateChanged += Changed;
            Changed(null, null);
        };
        IsVisibleChanged += (_, _) => Changed(null, null);
        Unloaded += (_, _) =>
        {
            if (owner != null) owner.StateChanged -= Changed;
            owner = null;
            motion(false);
        };
    }

    void Changed(object sender, EventArgs e) =>
        motion(owner != null && IsVisible && owner.WindowState != WindowState.Minimized);
}

sealed class MoonRiver : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var moon = new Point(w * .607, h * .188);
        var boat = new Point(w * .642, h * .79);
        var light = new RadialGradientBrush(B("#97FFF2B9").Color, B("#00FFE6AA").Color);
        dc.DrawEllipse(light, null, moon, 47, 43);
        dc.DrawEllipse(new LinearGradientBrush(B("#FFFEEC").Color, B("#EAD7A4").Color, 96), null, moon, 13, 13);
        dc.DrawEllipse(null, new Pen(B("#58FFEEC7"), .7), moon, 15.5, 15.5);
        dc.DrawEllipse(light, null, boat, 9, 8);
        dc.DrawEllipse(B("#FFD48D"), null, boat, 1.8, 1.8);
        var random = new Random(33);
        for (int i = 0; i < 27; i++)
        {
            double y = 97 + random.NextDouble() * 21;
            double x = moon.X + (random.NextDouble() - .5) * (y - 85);
            double half = 1 + random.NextDouble() * 6;
            dc.DrawLine(new Pen(B(i % 4 == 0 ? "#C4FFF1B5" : "#5DFFECB6"), .7), new Point(x - half, y), new Point(x + half, y));
        }
    }
}
