using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static Shiji.Ui;

namespace Shiji;

sealed class Widget : Window
{
    readonly Home home;
    Options Opt => home.Opt;
    readonly Border surface = Box(null, Clear, 15, 16);
    readonly Grid root = new();
    internal readonly Grid Stage = new();
    readonly Border bodyHost = new();
    bool month;
    int originalStyle;
    DateTime day = DateTime.Today;
    IntPtr hwnd, host;
    readonly DispatcherTimer desktopCheck = new() { Interval = TimeSpan.FromMilliseconds(450) };
    double scale;
    bool floating, wasDesktop;
    public long DisplayedRevision { get; private set; }
    public bool Alive => hwnd != IntPtr.Zero && IsWindow(hwnd);
    public Widget(Home parent)
    {
        home = parent; month = Opt.Month;
        PreviewKeyDown += home.QuickKeys;
        Title = "拾记 · 桌面小窗"; FontFamily = Sans; FontSize = 14;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Topmost = Opt.Top;
        UseLayoutRounding = true;
        SetBounds();
        surface.BorderThickness = new Thickness(1);
        Stage.Children.Add(bodyHost);
        surface.Child = Stage;
        root.Children.Add(surface); Content = root;
        SetGrips();
        MouseEnter += (_, _) => SetTint(); MouseLeave += (_, _) => SetTint();
        Recolor(); Draw();
        desktopCheck.Tick += (_, _) => MaintainDesktop();
        Closed += (_, _) => { desktopCheck.Stop(); hwnd = IntPtr.Zero; };
    }
    void SetBounds()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = month ? 485 : 313; MinHeight = month ? 335 : 275;
        Width = Math.Max(MinWidth, Math.Min(area.Width, month ? Opt.MW : Opt.W));
        Height = Math.Max(MinHeight, Math.Min(area.Height, month ? Opt.MH : Opt.H));
        double x = Opt.X, y = Opt.Y;
        if (x < -90000 || x + 100 < SystemParameters.VirtualScreenLeft || x + Width > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth ||
           y < SystemParameters.VirtualScreenTop || y + 80 > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        { x = area.Right - Width - 20; y = area.Top + 24; }
        Left = x; Top = y;
    }
    void SetGrips()
    {
        if (root.Children.Count > 1) root.Children.RemoveRange(1, root.Children.Count - 1);
        if (!Opt.Locked)
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) root.Children.Add(Grip(dx, dy));
    }
    public void ApplyPreferences()
    {
        if (month != Opt.Month)
        {
            month = Opt.Month;
            day = DateTime.Today;
            SetBounds();
        }
        if (Topmost != Opt.Top) SetPlacement();
        SetGrips();
        Draw();
    }
    public void Recolor()
    {
        surface.BorderBrush = B(Season == 4 ? "#5088B5AD" : "#338AAEA3");
        Resources[Ink] = B(Season == 4 ? "#F1F4FF" : "#F6FCF9");
        Resources[Green] = B(Season == 4 ? "#FFE1AE" : "#DEFAED");
        Resources[Muted] = B(Season == 4 ? "#BDD7D4" : "#C4D8D1");
        SetTint(true);
    }
    public void SetTint(bool animate = false)
    {
        var c = B(Season == 4 ? "#0F262D" : "#1B312F").Color;
        c.A = (byte)(Math.Min(1, Math.Max(Opt.Hover && IsMouseOver ? .89 : .15, Opt.Alpha)) * 255);
        var brush = new SolidColorBrush(c);
        if (animate && surface.Background is SolidColorBrush old && IsLoaded && SystemParameters.ClientAreaAnimation)
            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(old.Color, c, Dusk) { EasingFunction = Gentle() });
        surface.Background = brush;
    }
    public void SelectAfterEdit(DateTime d) { if (month) { day = d; Draw(); } }
    public void NewDay() { day = DateTime.Today; Draw(); }
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (hwnd != IntPtr.Zero || !IsVisible) return;
        hwnd = new WindowInteropHelper(this).Handle;
        scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
        originalStyle = GetWindowLong(hwnd, -20);
        if (!Opt.Top) SetPlacement();
    }

    void SetPlacement()
    {
        desktopCheck.Stop();
        host = IntPtr.Zero;
        floating = false;
        const int exStyle = -20, toolWindow = 0x80, noActivate = 0x08000000;
        if (Opt.Top)
        {
            SetWindowLong(hwnd, exStyle, originalStyle & ~8);
            Topmost = true;
        }
        else
        {
            Topmost = false;
            // Keep a top-level layered WPF window. Reparenting it into Explorer can
            // put it underneath the icon list, or break input after Explorer restarts.
            SetWindowLong(hwnd, exStyle, GetWindowLong(hwnd, exStyle) | toolWindow | noActivate);
            MaintainDesktop();
            desktopCheck.Start();
        }
    }

    public void Draw()
    {
        if (month) home.Db.Populate(day);
        var switcher = Icon(month ? "\uE8FD" : "\uE787", month ? "切换到清单" : "切换到月历", () =>
        {
            Opt.Month = !month; home.EnableWidget(true);
        });
        var pin = Icon(Opt.Top ? "\uE77A" : "\uE718", Opt.Top ? "贴到桌面" : "始终置顶", () =>
        {
            Opt.Top = !Opt.Top; home.EnableWidget(true);
        });
        var menu = new ContextMenu { FontFamily = Sans, FontSize = 14 };
        void Item(string text, Action action)
        {
            var entry = new MenuItem { Header = text };
            entry.Click += (_, _) => action(); menu.Items.Add(entry);
        }
        Item("打开拾记", home.Reveal);
        if (home.Db.UndoName != null) Item("撤销" + home.Db.UndoName, home.UndoLast);
        Item((Opt.Top ? "" : "✓  ") + "固定到桌面", () => { Opt.Top = false; home.EnableWidget(true); });
        Item((Opt.Top ? "✓  " : "") + "始终置顶", () => { Opt.Top = true; home.EnableWidget(true); });
        Item(Opt.Locked ? "解锁位置与大小" : "锁定位置与大小", () => { Opt.Locked = !Opt.Locked; home.EnableWidget(true); });
        Item("透明度与设置", home.WidgetSettings);
        Item("隐藏小窗", () => home.EnableWidget(false));
        var more = Icon("\uE712", "更多", () => menu.IsOpen = true);
        menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom;
        var undo = Btn("撤销", home.UndoLast, Clear, Green, 13);
        undo.Padding = new Thickness(7, 6, 7, 6);
        home.SetupUndoButton(undo);
        var controls = Row(undo, switcher, pin, more);
        if (month)
        {
            controls.Children.Insert(0, Icon("\uE76B", "往前", () => { day = month ? day.AddMonths(-1) : day.AddDays(-1); Draw(); }));
            controls.Children.Insert(1, Btn("今天", NewDay, Clear));
            controls.Children.Insert(2, Icon("\uE76C", "往后", () => { day = month ? day.AddMonths(1) : day.AddDays(1); Draw(); }));
        }
        var label = Txt(month ? day.ToString("yyyy 年 M 月") : "拾 记", 17, Green, true);
        UIElement handle = label;
        if (!Opt.Locked)
        {
            var move = new Grid();
            move.Children.Add(label); move.Children.Add(Grip(0, 0)); handle = move;
        }
        var bar = Docked(handle, (Dock.Right, controls));
        UIElement body;
        if (month)
        {
            string Summary() => $"{day:M}    {home.Db.Items.Count(t => t.Day == day && t.State != 4)} 项   ·   查看全部";
            var detail = Btn(Summary(), () => { home.Reveal(); home.Day(day, true); }, Clear, Green, 13);
            MonthView view = null;
            view = new MonthView(day, home.Db.Items, d =>
            {
                if (d == day) return;
                bool sameMonth = CalendarMath.First(day) == CalendarMath.First(d);
                day = d;
                if (!sameMonth) { Draw(); return; }
                detail.Content = Summary();
                view.Update(d, home.Db);
            }, true, home.Db.DayNotes);
            var add = Icon("\uE710", "为所选日期添加待办", () => home.EditTask(null, day, true));
            body = Docked(view, (Dock.Bottom, Docked(detail, (Dock.Right, add), (Dock.Left, Btn("当日心笺", () => home.OpenJournalDay(day), Clear, Green, 13)))));
        }
        else
        {
            body = home.ListFor(day, true).Space(0, 6);
            if (ContentScroll(bodyHost.Child) is ScrollViewer oldScroll && oldScroll.Content is StackPanel) KeepOffset(body, oldScroll.VerticalOffset);
        }
        var header = Col(bar, new Border { Height = 1, Background = B("#338DAFA5"), Margin = new Thickness(0, 7, 0, 10) });
        if (floating) header.Children.Add(Txt("正在等待桌面，暂用悬浮窗", 12, "#FFDDBA"));
        bodyHost.Child = Docked(body, (Dock.Top, header));
        DisplayedRevision = home.Db.Revision;
    }
    // Use screen coordinates for both desktop children and ordinary top-level windows.
    Thumb Grip(int dx, int dy)
    {
        bool drag = dx == 0 && dy == 0;
        var grip = new Thumb
        {
            Background = Brushes.Transparent,
            Focusable = false,
            Cursor = drag ? Cursors.SizeAll : dx == 0 ? Cursors.SizeNS : dy == 0 ? Cursors.SizeWE : dx == dy ? Cursors.SizeNWSE : Cursors.SizeNESW
        };
        var hit = new FrameworkElementFactory(typeof(Border));
        hit.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        grip.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = hit };
        if (dx != 0) { grip.Width = dy == 0 ? 6 : 14; grip.HorizontalAlignment = dx < 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right; }
        if (dy != 0) { grip.Height = dx == 0 ? 6 : 14; grip.VerticalAlignment = dy < 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom; }
        Pt start = default; RectI initial = default;
        grip.DragStarted += (_, _) => { GetCursorPos(out start); GetWindowRect(hwnd, out initial); };
        grip.DragDelta += (_, _) =>
        {
            if (!Alive) return;
            GetCursorPos(out var pos);
            int ax = pos.X - start.X, ay = pos.Y - start.Y;
            int w = initial.R - initial.L, h = initial.B - initial.T;
            int nw = Math.Max((int)(MinWidth * scale), w + dx * ax), nh = Math.Max((int)(MinHeight * scale), h + dy * ay);
            Move(initial.L + (drag ? ax : dx < 0 ? w - nw : 0), initial.T + (drag ? ay : dy < 0 ? h - nh : 0), nw, nh);
        };
        grip.DragCompleted += (_, _) =>
        {
            if (!GetWindowRect(hwnd, out var rect)) return;
            Opt.X = rect.L / scale; Opt.Y = rect.T / scale;
            if (month) { Opt.MW = (rect.R - rect.L) / scale; Opt.MH = (rect.B - rect.T) / scale; }
            else { Opt.W = (rect.R - rect.L) / scale; Opt.H = (rect.B - rect.T) / scale; }
            home.SaveOptions();
        };
        return grip;
    }
    bool Move(int x, int y, int w, int h) => SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x14);

    static IntPtr DesktopHost()
    {
        var shell = GetShellWindow();
        if (shell == IntPtr.Zero) return IntPtr.Zero;
        if (FindWindowEx(shell, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return shell;
        GetWindowThreadProcessId(shell, out var explorer);
        var worker = IntPtr.Zero;
        while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(worker, out var pid);
            if (pid == explorer && IsWindowVisible(worker) &&
                FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return worker;
        }
        return shell;
    }

    void MaintainDesktop()
    {
        if (!Alive || !IsEnabled) return;
        // Follow the desktop icon host in Z order, including when Show Desktop
        // raises it above ordinary windows. Never activate or cover those windows.
        var target = DesktopHost();
        bool ready = target != IntPtr.Zero && IsWindowVisible(target);
        if (ready)
        {
            if (IsIconic(hwnd) || !IsWindowVisible(hwnd)) ShowWindow(hwnd, 4);
            const int previous = 3, topmost = 8, noSizeMoveActivateOwner = 0x213;
            var foreground = GetForegroundWindow();
            bool desktop = foreground == target || foreground == GetShellWindow();
            var above = GetWindow(target, previous);
            if (above != hwnd && (target != host || desktop != wasDesktop || BelowDesktop(target) || foreground == hwnd || floating))
            {
                if (above != IntPtr.Zero && (GetWindowLong(above, -20) & topmost) != 0)
                    above = IntPtr.Zero;
                ready = SetWindowPos(hwnd, above, 0, 0, 0, 0, noSizeMoveActivateOwner);
            }
            wasDesktop = desktop;
        }
        host = target;
        if (floating != !ready) { floating = !ready; Draw(); }
    }

    bool BelowDesktop(IntPtr target)
    {
        // On a normal desktop there are only a few wallpaper windows below the host.
        var other = target;
        for (int i = 0; i < 128; i++)
        {
            other = GetWindow(other, 2);
            if (other == IntPtr.Zero) break;
            if (other == hwnd) return true;
        }
        return false;
    }
    struct Pt { public int X, Y; }
    struct RectI { public int L, T, R, B; }
    const string User = "user32.dll";
    [DllImport(User)] static extern bool IsWindow(IntPtr window);
    [DllImport(User)] static extern bool IsWindowVisible(IntPtr window);
    [DllImport(User)] static extern IntPtr GetShellWindow();
    [DllImport(User)] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport(User)] static extern IntPtr GetForegroundWindow();
    [DllImport(User)] static extern IntPtr GetWindow(IntPtr window, int command);
    [DllImport(User)] static extern bool IsIconic(IntPtr window);
    [DllImport(User)] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport(User, CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string caption);
    [DllImport(User)] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport(User)] static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport(User)] static extern bool SetWindowPos(IntPtr window, IntPtr z, int x, int y, int w, int h, int flags);
    [DllImport(User)] static extern bool GetWindowRect(IntPtr window, out RectI rect);
    [DllImport(User)] static extern bool GetCursorPos(out Pt point);
}
