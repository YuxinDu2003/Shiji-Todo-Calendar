using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    static Todo dragging;
    static Action clearTarget;

    // Own the mouse until release so a drag never also opens the task.
    public static void DragSource(FrameworkElement item, Todo task, Action click = null)
    {
        Point? down = null;
        item.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (dragging != null || !item.CaptureMouse()) return;
            down = e.GetPosition(null);
            e.Handled = true;
        };
        item.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!down.HasValue) return;
            down = null;
            item.ReleaseMouseCapture();
            e.Handled = true;
            if (new Rect(item.RenderSize).Contains(e.GetPosition(item))) click?.Invoke();
        };
        item.LostMouseCapture += (_, _) => down = null;
        item.PreviewMouseMove += (_, e) =>
        {
            if (!down.HasValue || e.LeftButton != MouseButtonState.Pressed || dragging != null) return;
            var delta = e.GetPosition(null) - down.Value;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            down = null;
            item.ReleaseMouseCapture();
            dragging = task;
            double original = item.Opacity;
            item.Opacity = .4;
            try { DragDrop.DoDragDrop(item, new DataObject("Shiji.Task", task.Id.ToString()), DragDropEffects.Move); }
            finally
            {
                clearTarget?.Invoke();
                item.Opacity = original;
                dragging = null;
            }
        };
    }

    internal static FrameworkElement SortGrip()
    {
        var handle = new Grid
        {
            Width = 16, Height = 34, Background = Brushes.Transparent, Cursor = Cursors.SizeAll,
            VerticalAlignment = VerticalAlignment.Top, ToolTip = "按住拖动排序，右键选择移动位置"
        };
        var dots = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Width = 10, Height = 15, Opacity = .7 };
        for (int i = 0; i < 6; i++)
        {
            var dot = new Border { Width = 2.5, Height = 2.5, CornerRadius = new CornerRadius(2) };
            dot.SetResourceReference(Border.BackgroundProperty, Muted);
            dots.Children.Add(dot);
        }
        handle.Children.Add(dots);
        return handle;
    }

    void FillOrderMenu(ContextMenu menu, IReadOnlyList<Todo> tasks, int index)
    {
        if (menu.HasItems) return;
        var task = tasks[index];
        void Add(string name, int slot)
        {
            var option = new MenuItem { Header = name, IsEnabled = TaskOrder.Changes(tasks, task.Id, slot) };
            option.Click += (_, _) => MoveTo(task, task.Day, tasks, slot);
            menu.Items.Add(option);
        }
        Add("上移一位", index - 1);
        Add("下移一位", index + 2);
        Add("移到最前", 0);
        Add("移到最后", tasks.Count);
    }

    void MoveTo(Todo task, DateTime day, IReadOnlyList<Todo> tasks, int slot)
    {
        if (!TaskOrder.Changes(tasks, task.Id, slot)) return;
        long? before = slot < tasks.Count ? tasks[slot].Id : (long?)null;
        if (!Db.Move(task.Id, day, before)) return;
        RefreshData();
        // A drag from the calendar can leave the date editor holding Ctrl+Z.
        if (IsActive && Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) undo.Focus();
    }

    // One hit area covers the whole list (including row margins) or one calendar
    // cell. The line is painted over the content without changing its layout.
    public static Grid DropZone(FrameworkElement body, DateTime day, IReadOnlyList<Todo> tasks,
        IReadOnlyList<FrameworkElement> rows, FrameworkElement overdue = null)
    {
        var pane = body as ScrollViewer;
        var zone = new Grid { Background = Brushes.Transparent, AllowDrop = true, ClipToBounds = true };
        zone.Children.Add(body);
        var shift = new TranslateTransform();
        var line = new Border
        {
            Height = 3, Margin = new Thickness(3, 0, 3, 0), CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            RenderTransform = shift, Visibility = Visibility.Hidden
        };
        line.SetResourceReference(Border.BackgroundProperty, Green);
        zone.Children.Add(line);
        double pointer = 0;
        DispatcherTimer scroll = null;
        void Clear()
        {
            scroll?.Stop();
            line.Visibility = Visibility.Hidden;
            if (clearTarget == Clear) clearTarget = null;
        }
        double Top(FrameworkElement row) => row.TranslatePoint(new Point(), zone).Y;
        double Center(int i) => Top(rows[i]) + rows[i].ActualHeight / 2;
        int Preview()
        {
            line.Visibility = Visibility.Hidden;
            if (dragging == null || !zone.IsVisible || pointer < 0 || pointer > zone.ActualHeight ||
                (overdue != null && pointer >= Top(overdue))) return -1;
            int slot = TaskOrder.Slot(rows.Count, pointer, Center);
            double bottom = rows.Count > 0 ? Top(rows[rows.Count - 1]) + rows[rows.Count - 1].ActualHeight : 0;
            double y = slot < rows.Count ? Top(rows[slot]) : bottom;
            if (pane == null && (rows.Count == 0 || (rows.Count < tasks.Count && pointer > bottom)))
            {
                // A drop on "+ N 项" goes after the undisplayed items too.
                slot = tasks.Count;
                y = zone.ActualHeight - 4;
            }
            // Show the current slot softly without recording a move on release.
            line.Opacity = TaskOrder.Changes(tasks, dragging.Id, slot) ? 1 : .35;
            shift.Y = Math.Max(0, Math.Min(zone.ActualHeight - 3, y - (slot == rows.Count ? 0 : 3)));
            line.Visibility = Visibility.Visible;
            return slot;
        }
        double Step()
        {
            if (pane == null || pane.ScrollableHeight <= 0) return 0;
            double edge = Math.Min(32, pane.ActualHeight / 4);
            if (pointer < edge && pane.VerticalOffset > 0) return -10;
            if (pointer > pane.ActualHeight - edge && pane.VerticalOffset < pane.ScrollableHeight &&
                (overdue == null || Top(overdue) > pane.ActualHeight)) return 10;
            return 0;
        }
        void Over(object sender, DragEventArgs e)
        {
            if (dragging == null) return;
            e.Handled = true;
            if (clearTarget != Clear) { clearTarget?.Invoke(); clearTarget = Clear; }
            pointer = e.GetPosition(zone).Y;
            e.Effects = Preview() < 0 ? DragDropEffects.None : DragDropEffects.Move;
            if (Step() == 0) { scroll?.Stop(); return; }
            if (scroll == null)
            {
                scroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                scroll.Tick += (_, _) =>
                {
                    if (dragging == null || !zone.IsVisible) { Clear(); return; }
                    var step = Step();
                    if (step == 0) { scroll.Stop(); return; }
                    pane.ScrollToVerticalOffset(pane.VerticalOffset + step);
                    pane.UpdateLayout();
                    Preview();
                };
            }
            scroll.Start();
        }
        zone.PreviewDragEnter += Over;
        zone.PreviewDragOver += Over;
        zone.PreviewDragLeave += (_, _) => Clear();
        zone.PreviewDrop += (_, e) =>
        {
            if (dragging == null || !(Application.Current.MainWindow is Home home)) return;
            e.Handled = true;
            pointer = e.GetPosition(zone).Y;
            int slot = Preview();
            Clear();
            e.Effects = slot < 0 ? DragDropEffects.None : DragDropEffects.Move;
            if (slot >= 0) home.MoveTo(dragging, day, tasks, slot);
        };
        return zone;
    }
}
