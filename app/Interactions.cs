using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    Window reminder;
    void NotifyDue()
    {
        var now = DateTime.Now;
        var names = Db.Reminders(now);
        if (names.Length == 0) return;
        reminder?.Close();
        var area = SystemParameters.WorkArea;
        var toast = new Window
        {
            Title = "拾记 · 待办提醒", FontFamily = Sans,
            Width = Math.Min(350, area.Width - 24), SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowActivated = false, ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
            UseLayoutRounding = true, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = area.Right - Math.Min(350, area.Width - 24) - 12, Top = area.Bottom - 170
        };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        void ShowToday()
        {
            if (!IsEnabled || System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
            toast.Close();
            Reveal(); Day(now.Date, true);
        }
        var title = Txt("拾记   ·   待办提醒", 15, Green, true);
        var close = Icon("\uE711", "关闭提醒", toast.Close);
        var heading = Docked(title, (Dock.Right, close), (Dock.Right, Txt(now.ToString("HH:mm"), 13, Muted)));
        var list = Col();
        foreach (var name in names)
        {
            list.Children.Add(FullText(name, 16).Space(2, 4));
        }
        var pane = Scroll(list);
        pane.MaxHeight = Math.Min(180, area.Height / 3);
        var body = Col(heading, pane);
        if (IsEnabled && !System.Windows.Interop.ComponentDispatcher.IsThreadModal)
        {
            var open = Btn("查看当天待办   ›", ShowToday, Tint, Green, 13);
            open.HorizontalAlignment = HorizontalAlignment.Right;
            open.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(open);
        }
        var border = Box(body, Jade, 15, 15);
        border.BorderBrush = B(Line);
        border.BorderThickness = new Thickness(1);
        toast.Content = border;
        toast.SizeChanged += (_, _) => toast.Top = area.Bottom - toast.ActualHeight - 12;
        toast.MouseEnter += (_, _) => timeout.Stop();
        toast.MouseLeave += (_, _) => timeout.Start();
        timeout.Tick += (_, _) => toast.Close();
        toast.Closed += (_, _) => { timeout.Stop(); reminder = null; };
        reminder = toast;
        toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        toast.Show();
        if (!toast.IsMouseOver) timeout.Start();
    }

    void FocusTask(Window owner, Todo task)
    {
        var w = Dialog(owner, "专注 · " + task.Title, 450, 310);
        var elapsed = new Stopwatch();
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        var mode = Choice(new[] { "正计时", "番茄钟 · 25 分钟" }, 0, 190);
        var clock = Txt("00:00:00", 37, Green, true);
        clock.HorizontalAlignment = HorizontalAlignment.Center;
        Button toggle = null;
        int stored = 0;
        void Record()
        {
            int total = (int)elapsed.Elapsed.TotalSeconds;
            if (mode.SelectedIndex == 1) total = Math.Min(total, 1500);
            if (total <= stored) return;
            Db.RecordFocus(task.Id, total - stored);
            task.Seconds += total - stored; stored = total;
        }
        void ShowClock()
        {
            var seconds = (int)elapsed.Elapsed.TotalSeconds;
            if (seconds >= stored + 15) Record();
            if (mode.SelectedIndex == 1)
            {
                seconds = Math.Max(0, 1500 - seconds);
                if (seconds == 0 && elapsed.IsRunning)
                {
                    elapsed.Stop(); Record(); toggle.IsEnabled = false; toggle.Content = "完成";
                    tray.ShowBalloonTip(5000, "专注完成", "休息一下吧。", Forms.ToolTipIcon.Info);
                }
            }
            clock.Text = TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
        }
        mode.SelectionChanged += (_, _) => ShowClock();
        toggle = Btn("开始", () =>
        {
            mode.IsEnabled = false;
            if (elapsed.IsRunning) { elapsed.Stop(); Record(); toggle.Content = "继续"; }
            else { elapsed.Start(); toggle.Content = "暂停"; }
        }, Green, White);
        tick.Tick += (_, _) => ShowClock();
        var controls = Col(mode.Space(0, 12), clock.Space(0, 12),
            Row(toggle, Btn("结束并记录", w.Close, Tint).Space(12)));
        w.Content = Docked(Scroll(FullText(task.Title, 18, Ink, true)), (Dock.Bottom, controls)).Space(25, 18);
        w.Closed += (_, _) => { tick.Stop(); elapsed.Stop(); Record(); };
        tick.Start(); w.ShowDialog();
        if (stored > 0) ReturnToNotes(owner, task, null);
    }
}
