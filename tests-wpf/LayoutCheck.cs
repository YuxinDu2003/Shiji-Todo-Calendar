using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shiji;

// Measure the actual WPF controls without creating a Home or opening a user database.
static class LayoutCheck
{
    static IEnumerable<TextBlock> Texts(DependencyObject parent)
    {
        if (parent is TextBlock label) yield return label;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var text in Texts(VisualTreeHelper.GetChild(parent, i))) yield return text;
    }

    static void Check(bool ok, string failure)
    {
        if (!ok) throw new Exception(failure);
    }

    static void CheckClock(FrameworkElement root, Todo task)
    {
        var clock = Texts(root).Single(t => t.Text == task.Alarm);
        var natural = Ui.AlarmText(task, clock.FontSize);
        natural.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var offset = clock.TranslatePoint(new Point(), root);
        Check(clock.ActualWidth + 1 >= natural.DesiredSize.Width && offset.X >= -1 &&
            offset.X + clock.ActualWidth <= root.ActualWidth + 1 && clock.TextTrimming == TextTrimming.None,
            "时间被挤出可用宽度");
    }

    [STAThread]
    static void Main()
    {
        Ui.RegisterColors(new Application());
        var host = new Window { ShowInTaskbar = false, ShowActivated = false, Opacity = 0, Width = 1060, Height = 720 };
        host.Show();
        try
        {
            foreach (bool small in new[] { false, true })
            foreach (bool done in new[] { false, true })
            {
                var task = new Todo { Title = new string('读', 60) + new string('W', 100) + "终",
                    Day = DateTime.Today, Tag = new string('签', 24), Alarm = "23:59", Done = done, Priority = 2, Due = "" };
                task.Notes.Add(new Memo());
                var line = Ui.LeftButton(Ui.TaskLine(task, true, small), () => { });
                var grip = Home.SortGrip();
                var row = Ui.Docked(line, (Dock.Left, grip), (Dock.Left, Ui.Icon("✓", "完成", () => { })));
                var pane = Home.DropZone(Ui.Scroll(Ui.Col(row)), task.Day, new[] { task }, new[] { row });
                host.Content = pane;
                double narrow = 0;
                foreach (var width in new[] { 205, 330, 875, 205 })
                {
                    pane.Width = width;
                    host.UpdateLayout();
                    Check(pane.AllowDrop && line.AllowDrop && grip.AllowDrop && grip.ActualWidth > 0,
                        "待办和拖动手柄应允许放置");
                    var title = Texts(row).Single(t => t.Text == task.Title);
                    var tag = Texts(row).Single(t => t.Text == task.Tag);
                    var clock = Texts(row).Single(t => t.Text == task.Alarm);
                    CheckClock(row, task);
                    Check(title.TextWrapping == TextWrapping.Wrap && title.TextTrimming == TextTrimming.None &&
                        title.ActualHeight > 30 && title.TranslatePoint(new Point(0, title.ActualHeight), row).Y <=
                        clock.TranslatePoint(new Point(), row).Y, "标题折行或时间位置错误");
                    var badge = (Border)tag.Parent;
                    var right = badge.TranslatePoint(new Point(badge.ActualWidth, 0), row);
                    var left = clock.TranslatePoint(new Point(), row);
                    Check(Math.Abs(left.X - right.X - 6) <= 2 && Math.Abs(left.Y - right.Y) <= 3,
                        "标签应紧挨时间左侧且顶部对齐");
                    if (width == 205) narrow = title.ActualHeight;
                    if (width == 875) Check(title.ActualHeight < narrow, "调整宽度后未重新排版");
                }
                foreach (var time in new[] { "09:30", "" })
                {
                    var shortTask = new Todo { Title = "读书", Tag = "学习", Alarm = time };
                    var taskLine = Ui.TaskLine(shortTask, false, small);
                    taskLine.Width = 875;
                    host.Content = taskLine;
                    host.UpdateLayout();
                    var badge = (Border)Texts(taskLine).Single(t => t.Text == shortTask.Tag).Parent;
                    var right = badge.TranslatePoint(new Point(badge.ActualWidth, 0), taskLine).X;
                    if (time == "")
                        Check(Math.Abs(taskLine.ActualWidth - right - 2) <= 2, "未设置提醒时标签应靠右");
                    else
                    {
                        var clock = Texts(taskLine).Single(t => t.Text == time);
                        Check(Math.Abs(clock.TranslatePoint(new Point(), taskLine).X - right - 6) <= 2,
                            "宽窗口里的短标签与时间距离过大");
                    }
                }
                var month = new MonthView(task.Day, new[] { task }, _ => { }, small, Array.Empty<Memo>().ToLookup(n => n.Day));
                month.Width = small ? 445 : 530;
                host.Content = month;
                host.UpdateLayout();
                var grid = (Grid)Ui.ContentScroll(month).Content;
                CheckClock(grid, task);
                var index = (task.Day - CalendarMath.Start(task.Day)).Days / 7;
                Check(grid.RowDefinitions[index].ActualHeight > 129, "长标题未撑高所在周");
            }
            Console.WriteLine("PASS Windows list and calendar layout");
            var stage = new Grid();
            host.Content = stage;
            for (int season = 0; season <= 4; season++)
            {
                Ui.Theme(season);
                stage.Background = Ui.B(Ui.Paper);
                var header = new Grid { Height = 118, VerticalAlignment = VerticalAlignment.Top };
                header.Children.Add(new RiverSky(Ui.Landscape(), false, true) { Width = 940 });
                Ui.SeasonalAccent(header);
                stage.Children.Add(header);
                var d = DateTime.Today;
                var task = new Todo { Done = true, Title = "全部完成", Day = d, Tag = "", Alarm = "", Due = "" };
                var plant = new GardenPlant(d, new DayProgress(new[] { task }), false) { Width = 26 };
                stage.Children.Add(plant);
                var month = new MonthView(d, new[] { task }, _ => { }, false, Array.Empty<Memo>().ToLookup(n => n.Day));
                month.Margin = new Thickness(0, 120, 0, 0);
                stage.Children.Add(month);
                host.UpdateLayout();
                Check(Texts(month).Any(t => t.Text == "圆满"), "月历缺少圆满章");
                Ui.Veil(stage);
                Festival.Play(stage, season, false);
                host.UpdateLayout();
                var frame = new System.Windows.Media.Imaging.RenderTargetBitmap(1060, 720, 96, 96, PixelFormats.Pbgra32);
                frame.Render(stage);
                stage.Children.Remove(plant);
                stage.Children.Remove(header);
                stage.Children.Remove(month);
            }
            Console.WriteLine("PASS Windows theme and celebration surfaces");
        }
        finally { host.Close(); }
    }
}
