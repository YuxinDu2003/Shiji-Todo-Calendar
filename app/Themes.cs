using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Shiji.Ui;

namespace Shiji;

static partial class Ui
{
    public static readonly string[] Seasons = { "春 · 青山薄雾", "夏 · 荷风清影", "秋 · 枫林晚照", "冬 · 雪落松间", "跟随四季" };
    public static readonly string[] ColorsByTag = { "#448775", "#457FAC", "#BB7550", "#9463AA", "#BF587D", "#8F9340", "#6B789C", "#AB863A" };
    static readonly Dictionary<string, string> palette = new();
    public static int Season { get; private set; }
    public static void Theme(int resolved)
    {
        Season = resolved;
        string[] shades = Season switch
        {
            1 => new[] { "#D0E2E3", "#DFECEB", "#B0D8D8", "#286E77", "#223E47", "#46676B", "#AEC7CA", "#C4DFE2" },
            2 => new[] { "#E5D8C8", "#F0E6D8", "#E5C6A5", "#8C5034", "#49362E", "#735848", "#D6C4B0", "#EDD6BC" },
            3 => new[] { "#D1DBE5", "#E2EAF1", "#BBCFE4", "#4A627F", "#283948", "#506477", "#BBCAD6", "#D3E1EF" },
            4 => new[] { "#112329", "#1B343A", "#2E5054", "#376C67", "#E6EFE8", "#A2BEBB", "#315158", "#102C34" },
            _ => new[] { Paper, Jade, Tint, Green, Ink, Muted, Line, "#D9E2DB" }
        };
        palette.Clear();
        var keys = new[] { Paper, Jade, Tint, Green, Ink, Muted, Line, "#D9E2DB" };
        for (int i = 0; i < keys.Length; i++) palette[keys[i]] = shades[i];
        palette["#CFDFD6"] = shades[2];
        palette["#DADBE8DE"] = shades[1];
        palette["#25584F"] = shades[3];
        palette["#CFE6DD"] = shades[2];
        if (Season == 4)
        {
            foreach (string key in new[] { "#FFFEFA", "#FCFDFB", "#F4F6F0", "#DEE6E1" }) palette[key] = "#223F44";
            palette["#25584F"] = "#49857E";
            palette["#5579A899"] = "#655777A5";
            palette["#134C8475"] = "#28101A2D";
            palette["#667DB8A5"] = "#775577AA";
            palette["#33829C92"] = "#55718FB3";
            palette["#4F6E958C"] = "#66536C9A";
            palette["#3C709589"] = "#66536C9A";
            palette["#A5D9C9"] = "#F3D5A1";
            palette["#627A71"] = "#85A6A3";
            palette["#915C3C"] = palette["#A05B48"] = "#F7BB97";
        }
        RegisterColors(Application.Current);
        if (Season == 4) Application.Current.Resources[Green] = B("#EFD8A5");
    }
    public static void SeasonalAccent(Grid header)
    {
        if (Season == 0) return;
        if (Season == 4) return;
        var scene = new Canvas
        {
            Width = 275,
            Height = 118,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsHitTestVisible = false,
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 135, 0)
        };
        void Place(Shape shape, double x, double y)
        { Canvas.SetLeft(shape, x); Canvas.SetTop(shape, y); scene.Children.Add(shape); }
        if (Season == 3)
        {
            var rnd = new Random(203);
            for (int i = 0; i < 46; i++)
            {
                double size = 1 + rnd.NextDouble() * 3;
                Place(new Ellipse { Width = size, Height = size, Fill = B(White), Opacity = .45 + .5 * rnd.NextDouble() }, rnd.Next(275), rnd.Next(110));
            }
        }
        if (Season == 2)
        {
            for (int i = 0; i < 5; i++)
                Place(new Path
                {
                    Data = Geometry.Parse("M 0 0 Q 5 13 24 9 Q 13 -6 0 0Z"),
                    Fill = B(i % 2 == 0 ? "#AAAB5528" : "#B8D28A3F"),
                    RenderTransform = new RotateTransform(i * 55)
                }, 20 + i * 46, 23 + (i * 49) % 70);
        }
        if (Season == 1)
        {
            for (int i = 0; i < 5; i++) Place(new Ellipse { Width = 62, Height = 9, Fill = B("#77538778") }, 63 + i * 34, 87 + (i % 2) * 13);
            for (int i = -2; i <= 2; i++) Place(new Path
            {
                Data = Geometry.Parse("M0 0 Q-14 -10 0 -28 Q14 -10 0 0Z"),
                Fill = B("#DDF1C7BC"),
                RenderTransform = new RotateTransform(31 * i)
            }, 176, 91);
        }
        header.Children.Add(scene);
    }
    public static void StyleDate(DatePicker date)
    {
        if (Season != 4) return;
        date.Background = B(Jade);
        date.Foreground = B(Ink);
        date.BorderBrush = B(Line);
        date.Loaded += (_, _) =>
        {
            if (date.Template?.FindName("PART_TextBox", date) is TextBox input)
            {
                input.Foreground = input.CaretBrush = B(Ink);
                input.Background = B("#223F44");
            }
        };
    }
    public static ComboBox Choice(string[] items, int index, double width = 175)
        => new() { ItemsSource = items, SelectedIndex = index, Width = width, FontSize = 14, Padding = new Thickness(8, 5, 8, 5), VerticalAlignment = VerticalAlignment.Center };
}

partial class Home
{
    // Restore both panes independently when a timed theme change rebuilds them.
    static IEnumerable<ScrollViewer> ScrollPanes(DependencyObject node)
    {
        if (node is ScrollViewer viewer)
        {
            if (viewer.Content is Panel) yield return viewer;
            yield break;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var pane in ScrollPanes(VisualTreeHelper.GetChild(node, i))) yield return pane;
    }

    void ApplyTheme()
    {
        var offsets = ScrollPanes(content).Select(p => p.VerticalOffset).ToArray();
        Veil(stage);
        Veil(widget?.Stage);
        Theme(Opt.ThemeAt(DateTime.Now));
        stage.Background = Background = B(Paper);
        Foreground = B(Ink);
        shell.Children.RemoveAt(0);
        nav = Row();
        var header = BuildHeader();
        DockPanel.SetDock(header, Dock.Top);
        shell.Children.Insert(0, header);
        launch.Content = Opt.Widget ? "隐藏小窗" : "显示小窗";
        shownPage = -1;
        Draw();
        int index = 0;
        foreach (var pane in ScrollPanes(content))
        {
            if (index == offsets.Length) break;
            double offset = offsets[index++];
            pane.Loaded += (_, _) => pane.ScrollToVerticalOffset(offset);
        }
        widget?.Recolor();
        widget?.Draw();
    }
}
