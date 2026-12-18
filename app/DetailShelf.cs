using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using static Shiji.Ui;

namespace Shiji;

// Retain only the position and the task key. Reopening always reads current data,
// including changes made in the desktop widget while the details were tucked away.
sealed class DetailShelf : ScrollViewer
{
    readonly Dictionary<long, double> offsets = new();
    readonly Func<IEnumerable<Todo>> items;
    readonly Action<Todo> open;
    readonly StackPanel strip = Row();

    public DetailShelf(Func<IEnumerable<Todo>> items, Action<Todo> open)
    {
        this.items = items;
        this.open = open;
        Content = strip;
        Visibility = Visibility.Collapsed;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Margin = new Thickness(18, 0, 18, 10);
    }

    public void Reset()
    {
        offsets.Clear();
        Refresh();
    }

    public void Refresh()
    {
        strip.Children.Clear();
        if (offsets.Count > 0)
        {
            var active = items().Where(t => offsets.ContainsKey(t.Id)).ToDictionary(t => t.Id);
            foreach (var id in offsets.Keys.ToArray())
            {
                if (!active.TryGetValue(id, out var task)) { offsets.Remove(id); continue; }
                var title = Txt(task.Title, 13, Ink);
                title.MaxWidth = 180;
                var restore = Btn(Row(Txt("待办详情", 12, Green).Space(5), title), () =>
                {
                    var current = items().FirstOrDefault(t => t.Id == id);
                    if (current != null) open(current); else Refresh();
                }, Clear, Green, 13, "恢复详情 · " + task.Title);
                var dismiss = Icon("\uE711", "关闭详情，保留待办", () => { offsets.Remove(id); Refresh(); });
                dismiss.Padding = new Thickness(7);
                strip.Children.Add(Box(Row(restore, dismiss), Jade, 2, 10).Space(4));
            }
        }
        Visibility = offsets.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Attach(Window dialog, long id, ScrollViewer scroll)
    {
        if (offsets.TryGetValue(id, out double offset))
        {
            offsets.Remove(id);
            Refresh();
            KeepOffset(scroll, offset);
        }

        // A native minimize on an owned modal window can leave the owner disabled.
        // Eat SC_MINIMIZE before Windows handles it and end just this modal loop.
        const int WmSysCommand = 0x0112, ScMinimize = 0xF020;
        bool pending = false;
        void Fold()
        {
            if (pending || !dialog.IsEnabled) return;
            pending = true;
            dialog.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!dialog.IsVisible || !dialog.IsEnabled) { pending = false; return; }
                offsets[id] = scroll.VerticalOffset;
                dialog.Close();
                Refresh();
                ScrollToRightEnd();
            }));
        }
        IntPtr Intercept(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmSysCommand && (wParam.ToInt64() & 0xfff0) == ScMinimize)
            {
                handled = true;
                Fold();
            }
            return IntPtr.Zero;
        }
        dialog.SourceInitialized += (_, _) =>
            HwndSource.FromHwnd(new WindowInteropHelper(dialog).Handle).AddHook(Intercept);
        dialog.StateChanged += (_, _) =>
        {
            if (dialog.WindowState == WindowState.Minimized && dialog.Owner?.WindowState != WindowState.Minimized)
                Fold();
        };
    }
}
