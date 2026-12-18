using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using static Shiji.Ui;

namespace Shiji;

partial class Home : Window
{
    [STAThread]
    static void Main(string[] args)
    {
        using var guard = new Mutex(true, @"Local\Shiji.Calendar.Portable.v1", out var first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Shiji.Calendar.Show.v1");
        if (!first) { show.Set(); return; }
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("zh-CN");
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Error(e.Exception); };
            Options options;
            try { options = Options.Load(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "settings.json")); }
            catch (Exception e) { Error(e); options = new Options { TrashDays = -1 }; }
            Theme(options.ThemeAt(DateTime.Now));
            if (!CheckGate()) { app.Shutdown(); return; }
            var home = new Home(options);
            app.MainWindow = home;
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var listener = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => home.Dispatcher.BeginInvoke(new Action(home.Reveal)), null, -1, false);
            app.Run(home);
            listener.Unregister(null);
        }
        catch (Exception e) { Error(e); }
    }

    public readonly Store Db = new(AppDomain.CurrentDomain.BaseDirectory);
    public Options Opt;
    readonly Forms.NotifyIcon tray = new();
    readonly Grid content = new(), stage = new();
    readonly DockPanel shell;
    readonly DetailShelf detailShelf;
    StackPanel nav = Row();
    Button launch;
    long displayedRevision;
    bool syncPending;
    int shownPage = -1;
    int shownLayout;
    DateTime shownMonth;
    Action refreshCalendar;
    ImageSource art;
    Widget widget;
    bool quit, peek, prompting;
    DateTime selected = DateTime.Today, today = DateTime.Today;
    int page;
    string keyword = "";
    DateTime? filter;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(30) };

    Home(Options options)
    {
        Opt = options;
        Title = "拾记"; FontFamily = Sans; FontSize = 14;
        stage.Background = Background = B(Paper); Foreground = B(Ink);
        WindowState = WindowState.Maximized; Width = 1180; Height = 800; MinWidth = 850; MinHeight = 500;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        LoadCover();
        detailShelf = new DetailShelf(() => Db.Items, OpenTask);
        shell = Docked(content.Space(22, 15), (Dock.Top, BuildHeader()), (Dock.Bottom, detailShelf));
        stage.Children.Add(shell);
        Content = stage;
        PreviewKeyDown += QuickKeys;
        System.Windows.Interop.ComponentDispatcher.ThreadFilterMessage += UnfocusedKey;
        Closed += (_, _) => System.Windows.Interop.ComponentDispatcher.ThreadFilterMessage -= UnfocusedKey;
        Db.Expanded += QueueSync;
        Db.Populate(today);
        MaintainTrash();
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        tray.Text = "拾记 · 日历与心笺";
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) Reveal();
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开拾记", null, (_, _) => Reveal());
        menu.Items.Add("显示 / 隐藏桌面小窗", null, (_, _) => EnableWidget(!Opt.Widget));
        menu.Items.Add("退出拾记", null, (_, _) => { if (IsEnabled) { quit = true; Close(); } });
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        Application.Current.SessionEnding += (_, _) => quit = true;
        SourceInitialized += (_, _) => SetupKey();
        Closing += ChooseClose;
        Closed += (_, _) => { quit = true; timer.Stop(); reminder?.Close(); widget?.Close(); tray.Dispose(); };
        void ScheduleCheck()
        {
            var now = DateTime.Now;
            timer.Interval = TimeSpan.FromMilliseconds(30100 - (now.Second % 30) * 1000 - now.Millisecond);
        }
        Loaded += (_, _) => { if (Opt.Widget && widget == null) EnableWidget(true); NotifyDue(); };
        Activated += (_, _) => Dispatcher.BeginInvoke(new Action(CheckLight));
        timer.Tick += (_, _) =>
        {
            ScheduleCheck();
            if (today != DateTime.Today)
            {
                if (selected == today) selected = DateTime.Today;
                today = DateTime.Today;
                Db.Populate(today);
                if (page == 0 || page == 4) Draw();
                widget?.NewDay();
            }
            if (lastMaintenance != today && dragging == null && !System.Windows.Interop.ComponentDispatcher.IsThreadModal)
            {
                var previous = Db.Revision;
                MaintainTrash();
                if (Db.Revision != previous) { Draw(); widget?.Draw(); }
            }
            CheckLight();
            NotifyDue();
            if (Opt.Widget && IsEnabled && (widget == null || !widget.Alive)) EnableWidget(true);
        };
        ScheduleCheck();
        timer.Start();
        KeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) Go(2);
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N) EditTask(null, selected);
        };
        Draw();
    }

    void ChooseClose(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (quit) return;
        e.Cancel = true;
        if (prompting) return;
        prompting = true;
        try
        {
            var dialog = Dialog(this, "关闭拾记", 465, 260);
            dialog.ResizeMode = ResizeMode.NoResize;
            bool hide = false;
            var minimize = Btn("收起到托盘", () => { hide = true; dialog.Close(); }, Green, White);
            minimize.IsDefault = true;
            var exit = Btn("完全退出", () => { quit = true; dialog.Close(); }, Tint);
            var cancel = Btn("取消", dialog.Close);
            var hint = Txt("收起后可单击右下角图标打开，右键可完全退出。", 14, Muted);
            hint.TextWrapping = TextWrapping.Wrap;
            dialog.Content = Col(Txt("要把拾记收进托盘吗？", 20, Ink, true).Space(0, 12),
                hint.Space(0, 6), Row(minimize, exit.Space(9), cancel).Space(0, 16)).Space(25, 20);
            dialog.ShowDialog();
            if (quit) e.Cancel = false;
            else if (hide) Dispatcher.BeginInvoke(new Action(Hide));
        }
        finally { prompting = false; }
    }

    void CheckLight()
    {
        // Keep existing editor brushes and inputs consistent until its dialog closes.
        if (!quit && Season != Opt.ThemeAt(DateTime.Now) && !System.Windows.Interop.ComponentDispatcher.IsThreadModal)
            ApplyTheme();
    }
    public void Reveal()
    {
        if (!IsEnabled) return;
        CheckLight();
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Activate();
    }
    public void EnableWidget(bool on)
    {
        Opt.Widget = on;
        if (on && widget != null && widget.Alive) widget.ApplyPreferences();
        else
        {
            widget?.Close(); widget = null;
            if (on)
            {
                widget = new Widget(this);
                widget.Show();
            }
        }
        launch.Content = Opt.Widget ? "隐藏小窗" : "显示小窗";
        SaveOptions();
        if (page == 3) Draw();
    }
    public void SaveOptions() => Opt.Save(Db.Settings);
    void QueueSync()
    {
        if (syncPending) return;
        syncPending = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            syncPending = false;
            if (quit) return;
            if (displayedRevision != Db.Revision) Draw();
            if (widget != null && widget.DisplayedRevision != Db.Revision) widget.Draw();
        }));
    }
    DateTime? bloomDay;
    bool inWidget;
    internal bool Celebrating(DateTime day, bool small) => bloomDay == day.Date && inWidget == small;
    public void RefreshData(DateTime? finished = null, bool small = false)
    {
        Db.Reload();
        var now = DateTime.Now;
        inWidget = small && widget != null && widget.IsVisible;
        var host = inWidget ? widget.Stage : stage;
        bool bloom = finished.HasValue && host.IsVisible && SystemParameters.ClientAreaAnimation &&
            Opt.TryBloom(finished.Value, now, new DayProgress(Db.Items.Where(t => t.Day == now.Date)));
        bloomDay = bloom ? now.Date : null;
        try { Draw(); widget?.Draw(); }
        finally { bloomDay = null; }
        if (bloom)
        {
            Festival.Play(host, Season, inWidget);
            SaveOptions();
        }
    }
    void Go(int tab) { if (page == tab && !peek) return; peek = false; if (tab == 4) reviewing = selected; page = tab; Draw(); }
    public void Day(DateTime date, bool open = false)
    {
        if (date.Year < 2 || date.Year > 9998) return;
        bool nextPeek = open && Opt.Layout == 1;
        if (page == 0 && date.Date == selected && nextPeek == peek) return;
        selected = date.Date;
        peek = nextPeek;
        page = 0; Draw();
    }
    Grid BuildHeader()
    {
        var header = new Grid { Height = 118, Background = B("#D9E2DB") };
        bool custom = System.IO.File.Exists(Db.Cover);
        var picture = new RiverSky((System.Windows.Media.Imaging.BitmapSource)art, custom, !Opt.StillBackground);
        header.SizeChanged += (_, _) => picture.Width = Math.Min(1110, Math.Max(0, header.ActualWidth - 200));
        header.Children.Add(picture);
        if (!custom) SeasonalAccent(header);
        var brand = Col(Txt("拾 记", 31, Green, true), Txt(Season == 4 ? "月色入窗，星河落笺" : "山色入窗，心事落笺", 12, Muted).Space(1, 5));
        brand.VerticalAlignment = VerticalAlignment.Center;
        launch = Btn("显示小窗", () =>
        {
            EnableWidget(!Opt.Widget);
            if (Opt.Widget && !Opt.Top)
                tray.ShowBalloonTip(3000, "小窗已开启", "按 Win + D 查看桌面。也可以在设置中切换为始终置顶。", Forms.ToolTipIcon.Info);
        }, "#DADBE8DE", Green, 13, "显示或隐藏小窗");
        launch.VerticalAlignment = VerticalAlignment.Center;
        undo = Btn("撤销", UndoLast, "#DADBE8DE", Green, 13);
        privacy = Btn("", TogglePrivacy, "#DADBE8DE", Green, 13, "隐私模式  Ctrl+Shift+H");
        var controls = Docked(new Grid(), (Dock.Left, brand), (Dock.Left, nav.Space(12)),
            (Dock.Right, Row(undo, privacy.Space(5), launch)));
        header.Children.Add(controls.Space(30));
        return header;
    }
    void Draw()
    {
        UpdateActions();
        detailShelf.Refresh();
        bool changed = page != shownPage;
        if (page == 0) Db.Populate(selected);
        DateTime month = CalendarMath.First(selected);
        bool turnMonth = page == 0 && shownPage == 0 && shownMonth != month && Opt.Layout != 2;
        if (!changed && page == 0 && month == shownMonth && Opt.Layout == shownLayout && refreshCalendar != null)
        {
            refreshCalendar();
            displayedRevision = Db.Revision;
            return;
        }
        if (changed)
        {
            nav.Children.Clear();
            string[] names = { "日历", "心笺", "搜索", "设置", "拾光" };
            foreach (int i in new[] { 0, 1, 4, 2, 3 })
            {
                int tab = i;
                nav.Children.Add(Btn(names[i], () => Go(tab), i == page ? Green : Clear, i == page ? White : Ink, 15).Space(3));
            }
        }
        refreshCalendar = null;
        UIElement body = page switch { 0 => CalendarPage(), 1 => Journal(false), 2 => Journal(true), 4 => Review(), _ => Preferences() };
        if (page == 3 && !changed) KeepOffset(body, ContentScroll(content)?.VerticalOffset ?? 0);
        SwapPage(content, body, stage.Tag == null && (changed || turnMonth));
        displayedRevision = Db.Revision;
        shownPage = page;
        shownMonth = month;
        shownLayout = Opt.Layout;
    }
    Grid CalendarPage()
    {
        DateTime d = selected;
        var dp = new DatePicker { SelectedDate = d, Width = 134, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, ToolTip = "输入日期或展开选择" };
        StyleDate(dp);
        dp.DisplayDateStart = new DateTime(2, 1, 1); dp.DisplayDateEnd = new DateTime(9998, 12, 31);
        dp.SelectedDateChanged += (_, _) => { if (dp.SelectedDate is DateTime day && day != selected) Day(day); };
        bool listOnly = Opt.Layout == 2;
        var tools = Row(Icon("\uE76B", listOnly ? "前一天" : "上个月", () => Day(listOnly ? d.AddDays(-1) : d.AddMonths(-1))),
            Btn("今天", () => Day(DateTime.Today), Tint), Icon("\uE76C", listOnly ? "后一天" : "下个月", () => Day(listOnly ? d.AddDays(1) : d.AddMonths(1))), dp.Space(6));
        var modes = Row();
        string[] names = { "并排", "只看月历", "只看待办" };
        for (int i = 0; i < names.Length; i++)
        {
            int mode = i;
            modes.Children.Add(Btn(names[i], () => { if (mode == Opt.Layout) return; Opt.Layout = mode; peek = false; SaveOptions(); Draw(); },
                mode == Opt.Layout ? Green : Clear, mode == Opt.Layout ? White : Ink, 13).Space(2));
        }
        var title = Txt(d.ToString("yyyy 年  M 月"), 22, Ink, true);
        var head = Docked(title, (Dock.Right, modes), (Dock.Right, tools.Space(12))).Space(6, 5);
        var body = new Grid();
        MonthView view = null;
        if (!listOnly)
        {
            view = new MonthView(d, Db.Items, date => Day(date, true), false, Db.DayNotes);
            body.Children.Add(Box(view, Jade, 11, 16));
        }
        if (Opt.Layout == 0)
        {
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 275, Width = new GridLength(1, GridUnitType.Star) });
        }

        var panel = Box(null, Jade, listOnly ? 21 : 17, 16);
        Border shade = null;
        if (Opt.Layout == 0)
        {
            panel.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(panel, 1);
        }
        else if (listOnly) panel.MaxWidth = 875;
        else
        {
            shade = Box(null, "#330B2723");
            shade.MouseLeftButtonDown += (_, _) => Day(d);
            body.Children.Add(shade);
            panel.Width = 376;
            panel.HorizontalAlignment = HorizontalAlignment.Right;
        }
        body.Children.Add(panel);

        refreshCalendar = () =>
        {
            bool sameDay = d == selected;
            d = selected;
            if (dp.SelectedDate != d) dp.SelectedDate = d;
            view?.Update(d, Db);
            if (shade != null)
            {
                shade.Visibility = panel.Visibility = peek ? Visibility.Visible : Visibility.Collapsed;
                if (!peek) { panel.Child = null; return; }
            }
            double offset = sameDay ? ContentScroll(panel.Child)?.VerticalOffset ?? 0 : 0;
            var list = ListFor(d, false);
            KeepOffset(list, offset);
            panel.Child = shade == null ? list : Docked(list, (Dock.Top, Btn("返回月历  ×", () => Day(d), Tint).Space(0, 10)));
        };
        refreshCalendar();
        var layout = new Grid();
        layout.Children.Add(Docked(body, (Dock.Top, head.Space(0, 7))));
        return layout;
    }
    public DockPanel ListFor(DateTime day, bool small)
    {
        var items = Db.Items.Where(t => t.Day == day).ToList();
        var daily = new DayProgress(items);
        int count = daily.Done, total = daily.Total;
        bool animate = Celebrating(day, small);
        var progress = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 10) };
        progress.Children.Add(Box(null, small ? "#4F6E958C" : Tint, 0, 2));
        if (count > 0)
        {
            var bar = Box(null, small ? "#A5D9C9" : Green, 0, 2);
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            progress.SizeChanged += (_, _) => bar.Width = progress.ActualWidth * count / total;
            progress.Children.Add(bar);
            if (animate) Festival.Sweep(bar, total);
        }
        var score = Row();
        if (daily.Complete) score.Children.Add(Seal(false, animate).Space(7));
        score.Children.Add(Txt(count + " / " + total, 13, Green));
        var title = Docked(Txt(day.ToString("M 月 d 日  ddd"), small ? 18 : 20, Ink, true),
            (Dock.Right, score));
        var stack = Col();
        if (items.Count == 0)
            stack.Children.Add(Txt("留一隅闲白，等清风来", 14, Muted).Space(3, 16));
        var rows = new List<FrameworkElement>();
        FrameworkElement overdue = null;
        void Add(Todo t, bool late)
        {
            var box = Icon(t.Done ? "\uE73E" : "\uE739", t.Done ? "取消完成" : "完成", () =>
            {
                Db.Toggle(t.Id); RefreshData(t.Done ? null : t.Day, small);
            });
            box.VerticalAlignment = VerticalAlignment.Top;
            var entry = LeftButton(TaskLine(t, late, small, !Opt.HideCreationTime), () => OpenTask(t));
            entry.Padding = new Thickness(4, 7, 4, 7);
            DragSource(entry, t, () => OpenTask(t));
            var row = Docked(entry, (Dock.Left, box)).Space(0, 2);
            if (!late)
            {
                var grip = SortGrip();
                DragSource(grip, t);
                DockPanel.SetDock(grip, Dock.Left);
                row.Children.Insert(0, grip);
                int index = rows.Count;
                row.ContextMenu = new ContextMenu { FontFamily = Sans, FontSize = 14 };
                row.ContextMenuOpening += (_, _) => FillOrderMenu(row.ContextMenu, items, index);
                rows.Add(row);
            }
            stack.Children.Add(row);
        }
        foreach (var t in items) Add(t, false);
        if (day == DateTime.Today)
        {
            var late = Db.Items.Where(t => !t.Done && t.State != 4 && t.Day < day).OrderByDescending(t => t.Day).ToArray();
            if (late.Length > 0)
            {
                overdue = Rule();
                stack.Children.Add(overdue);
                stack.Children.Add(Docked(Txt("之前未完成   " + late.Length, 13, Muted),
                    (Dock.Right, Btn("顺延", () => CarryDialog(late, small), small ? Clear : Tint, Green, 13))).Space(3, 4));
                foreach (var t in late) Add(t, true);
            }
        }
        var add = Btn("＋   添加待办", () => EditTask(null, day, small), small ? "#3C709589" : Tint).Space(0, 6);
        int countNotes = Db.DayNotes[day.Date].Count();
        var journal = Btn(Opt.PrivateNotes ? "当日心笺  ·  已隐藏" : "当日心笺" + (countNotes == 0 ? "" : $"  ·  {countNotes} 则"), () => OpenJournalDay(day),
            small ? Clear : "#CFDFD6", Green, 13);
        var pane = DropZone(Scroll(stack), day, items, rows, overdue);
        return Docked(pane, (Dock.Top, Col(title, progress)), (Dock.Bottom, Col(add, journal)));
    }
}
