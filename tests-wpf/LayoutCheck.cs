using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;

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

    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr hwnd);

    static void CheckDetailMinimize(Window host)
    {
        var item = new Todo { Id = 42, Title = "收起后仍能使用主窗口" };
        var tasks = new List<Todo> { item };
        Todo restored = null;
        var shelf = new DetailShelf(() => tasks, t => restored = t);
        host.Content = Ui.Docked(new Grid(), (Dock.Bottom, shelf));
        var state = host.WindowState;
        bool timedOut = false;
        double restoredOffset = -1;
        void Open(bool minimize)
        {
            var w = Ui.Dialog(host, "详情测试", 480, 350);
            w.Opacity = 0;
            var scroll = Ui.Scroll(new Border { Height = 1600 });
            w.Content = scroll;
            shelf.Attach(w, item.Id, scroll);
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timeout.Tick += (_, _) => { timeout.Stop(); timedOut = true; w.Close(); };
            w.ContentRendered += (_, _) =>
            {
                if (minimize)
                {
                    scroll.ScrollToVerticalOffset(180);
                    scroll.UpdateLayout();
                    SystemCommands.MinimizeWindow(w);
                }
                else
                {
                    scroll.UpdateLayout();
                    restoredOffset = scroll.VerticalOffset;
                    w.Close();
                }
            };
            timeout.Start();
            try { w.ShowDialog(); }
            finally { timeout.Stop(); }
            host.UpdateLayout();
        }
        Open(true);
        Check(!timedOut && host.IsVisible && host.WindowState == state &&
            IsWindowEnabled(new WindowInteropHelper(host).Handle) && shelf.IsVisible,
            "详情最小化后主窗口应保持可用，底部应显示恢复入口");
        tasks[0] = new Todo { Id = item.Id, Title = "更新后的标题" };
        var card = (Border)((StackPanel)shelf.Content).Children[0];
        var resume = (Button)((StackPanel)card.Child).Children[0];
        resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(restored == tasks[0], "恢复详情时应获取最新数据");
        Open(false);
        Check(!timedOut && !shelf.IsVisible && Math.Abs(restoredOffset - 180) < 2,
            "恢复详情应回到收起前的滚动位置");
        Open(true);
        tasks.Clear();
        shelf.Refresh();
        Check(!timedOut && !shelf.IsVisible, "删除待办后清理对应的恢复入口");
        Console.WriteLine("PASS Windows detail minimize, restore and owner input");
    }

    static void CheckAlarmPaste(Window host)
    {
        var alarm = new Home.AlarmField("09:00");
        host.Content = alarm.View;
        host.UpdateLayout();
        IEnumerable<TextBox> Inputs(DependencyObject node)
        {
            if (node is TextBox input) yield return input;
            else foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach (var box in Inputs(child)) yield return box;
        }
        var fields = Inputs(alarm.View).ToArray();
        void Paste(int index, string text, string expected)
        {
            var data = new DataObject(DataFormats.UnicodeText, text);
            var e = new DataObjectPastingEventArgs(data, false, DataFormats.UnicodeText);
            fields[index].RaiseEvent(e);
            Check(e.CommandCancelled && alarm.Value == expected, "粘贴提醒时间错误 " + text);
        }
        Paste(0, "18:35", "18:35");
        Paste(1, "7：08", "07:08");
        Paste(0, "2359", "23:59");
        Paste(0, "24:00", "23:59");
        Paste(1, "02:61", "23:59");
        Paste(0, "a", "23:59");
        Paste(1, "6", "23:06");
        Console.WriteLine("PASS Windows reminder paste");
    }

    [STAThread]
    static void Main()
    {
        Ui.RegisterColors(new Application());
        var host = new Window { ShowInTaskbar = false, ShowActivated = false, Opacity = 0, Width = 1060, Height = 720 };
        host.Show();
        try
        {
            CheckDetailMinimize(host);
            CheckAlarmPaste(host);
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
                task.CreatedAt = new DateTimeOffset(2026, 12, 19, 22, 36, 0, TimeSpan.FromHours(8));
                foreach (bool show in new[] { true, false })
                foreach (string reminder in new[] { "15:30", "" })
                foreach (int width in new[] { 205, 360 })
                {
                    task.Alarm = reminder;
                    var details = Ui.TaskLine(task, true, small, show);
                    details.Width = width;
                    host.Content = details;
                    host.UpdateLayout();
                    var texts = Texts(details).ToList();
                    var created = texts.SingleOrDefault(t => t.Text == "22:36");
                    Check((created != null) == show, "创建时间开关与实际显示不符");
                    if (show)
                    {
                        var tag = (Border)texts.Single(t => t.Text == task.Tag).Parent;
                        var right = tag.TranslatePoint(new Point(tag.ActualWidth, 0), details);
                        var point = created.TranslatePoint(new Point(), details);
                        Check(Math.Abs(point.X - right.X - 6) <= 2 && Math.Abs(point.Y - right.Y) <= 3 &&
                            point.X + created.ActualWidth <= width + 1 && created.TextTrimming == TextTrimming.None &&
                            (string)created.ToolTip == task.CreationHint, "创建时分应紧挨标签右侧并能显示完整日期");
                    }
                    if (reminder != "")
                    {
                        CheckClock(details, task);
                        if (show)
                        {
                            var alarm = texts.Single(t => t.Text == reminder);
                            Check(texts.Any(t => t.Text == "提醒") && alarm.TranslatePoint(new Point(), details).Y >=
                                created.TranslatePoint(new Point(0, created.ActualHeight), details).Y - 1, "提醒需独立标识并与创建时间分行");
                        }
                    }
                }
                task.Alarm = "23:59";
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
