using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Shiji;

static partial class Ui
{
    public const string Ink = "#273F3C", Muted = "#4F6962", Green = "#316E61", Tint = "#C1DBD0", Paper = "#CFDCD6", Line = "#B9CBC3", Jade = "#DEE8E1", White = "#FFFFFF", Clear = "#00000000";
    // Theme keys are resolved at the window, so the desktop can use light text
    // without applying opacity to any of the text or controls.
    public static void RegisterColors(Application app)
    {
        foreach (var color in new[] { Ink, Green, Muted }) app.Resources[color] = B(color);
    }
    public static readonly FontFamily Song = new("SimSun, Microsoft YaHei UI");
    public static readonly FontFamily Sans = new("Microsoft YaHei UI, Segoe UI");
    static readonly Dictionary<string, SolidColorBrush> colors = new();
    public static SolidColorBrush B(string hex)
    {
        if (palette.TryGetValue(hex, out var themed)) hex = themed;
        if (!colors.TryGetValue(hex, out var brush))
        {
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze(); colors[hex] = brush;
        }
        return brush;
    }
    public static BitmapImage Landscape()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("hills.jpg");
        var bm = new BitmapImage();
        bm.BeginInit(); bm.CacheOption = BitmapCacheOption.OnLoad; bm.StreamSource = stream; bm.EndInit(); bm.Freeze();
        return bm;
    }
    public static TextBlock Txt(string value, double size = 14, string color = Ink, bool heading = false)
    {
        var label = new TextBlock
        {
            Text = value,
            FontFamily = heading ? Song : Sans,
            FontSize = size,
            Foreground = B(color),
            FontWeight = heading ? FontWeights.Bold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (color == Ink || color == Green || color == Muted)
            label.SetResourceReference(TextBlock.ForegroundProperty, color);
        return label;
    }
    public static T Space<T>(this T c, double x, double y = 0) where T : FrameworkElement
    { c.Margin = new Thickness(x, y, x, y); return c; }
    public static Border Box(UIElement child, string fill = White, double pad = 0, double round = 12)
        => new() { Background = B(Season == 4 && fill == White ? Jade : fill), Child = child, Padding = new Thickness(pad), CornerRadius = new CornerRadius(round) };
    public static Border Rule() => new Border { Height = 1, Background = B(Line), Margin = new Thickness(0, 9, 0, 9) };
    public static StackPanel Col(params UIElement[] items)
    {
        var c = new StackPanel();
        foreach (var i in items) c.Children.Add(i);
        return c;
    }
    public static StackPanel Row(params UIElement[] items)
    {
        var c = Col(items);
        c.Orientation = Orientation.Horizontal;
        c.VerticalAlignment = VerticalAlignment.Center;
        return c;
    }
    public static DockPanel Docked(UIElement fill, params (Dock side, UIElement item)[] parts)
    {
        var p = new DockPanel();
        foreach (var part in parts) { DockPanel.SetDock(part.item, part.side); p.Children.Add(part.item); }
        p.Children.Add(fill);
        return p;
    }
    public static ScrollViewer Scroll(UIElement child)
        => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    public static TextBox Input(string value = "", int size = 14)
        => new()
        {
            Text = value,
            FontSize = size,
            Foreground = B(Ink), CaretBrush = B(Ink),
            Background = B("#FCFDFB"),
            BorderBrush = B(Line),
            Padding = new Thickness(10, 8, 10, 8),
            VerticalContentAlignment = VerticalAlignment.Center,
            MinHeight = 35
        };

    static ControlTemplate BuildTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
        border.AppendChild(cp);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
    static readonly ControlTemplate template = BuildTemplate();
    public static Button Btn(object title, Action click, string bg = Clear, string fg = Green, double size = 14, string hint = null)
    {
        var b = new Button
        {
            Content = title,
            Template = template,
            Cursor = Cursors.Hand,
            FontSize = size,
            Padding = new Thickness(12, 7, 12, 7),
            Background = B(bg),
            Foreground = B(fg),
            ToolTip = hint,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (fg == Green || fg == Ink || fg == Muted) b.SetResourceReference(Control.ForegroundProperty, fg);
        b.MouseEnter += (_, _) => b.Background = B(bg == Green ? "#25584F" : bg == Clear || bg.StartsWith("#3C") || bg.StartsWith("#66") ? "#5579A899" : "#CFE6DD");
        b.MouseLeave += (_, _) => b.Background = B(bg);
        b.Click += (_, e) => { e.Handled = true; click(); };
        return b;
    }
    public static Button Icon(string glyph, string hint, Action click)
    {
        var b = Btn(glyph, click, Clear, Green, 16, hint);
        b.FontFamily = new FontFamily("Segoe MDL2 Assets");
        b.Padding = new Thickness(9);
        return b;
    }
    public static Button LeftButton(UIElement item, Action click, string color = Clear)
    {
        var b = Btn(item, click, color);
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Padding = new Thickness(4, 5, 4, 5);
        return b;
    }
    // Keep the new page fully opaque underneath the outgoing page. At no
    // point does the bare window background flash through the two layers.
    public static void SwapPage(Grid host, UIElement next, bool transition)
    {
        while (host.Children.Count > 1) host.Children.RemoveAt(1);
        var old = host.Children.Count == 0 ? null : host.Children[0];
        var current = Box(next, Paper, 0, 0);
        host.Children.Insert(0, current);
        if (old == null) return;
        if (!transition || !SystemParameters.ClientAreaAnimation || !host.IsVisible)
        {
            host.Children.Remove(old);
            return;
        }
        old.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(old, KeyboardNavigationMode.None);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(145))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fade.Completed += (_, _) => { if (host.Children.Contains(old)) host.Children.Remove(old); };
        old.BeginAnimation(UIElement.OpacityProperty, fade);
    }
    public static ScrollViewer ContentScroll(DependencyObject parent)
    {
        if (parent is ScrollViewer sc) return sc;
        if (parent == null) return null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var found = ContentScroll(VisualTreeHelper.GetChild(parent, i));
            if (found != null) return found;
        }
        return null;
    }
    public static void KeepOffset(UIElement replacement, double offset)
    {
        if (offset > 0 && ContentScroll(replacement) is ScrollViewer sc)
            sc.Loaded += (_, _) => sc.ScrollToVerticalOffset(offset);
    }
    public static Window Dialog(Window owner, string title, int width, int height)
    {
        var w = new Window
        {
            Owner = owner,
            Title = title,
            Width = width,
            Height = height,
            MinWidth = Math.Min(width, 380),
            MinHeight = Math.Min(height, 260),
            MaxHeight = SystemParameters.WorkArea.Height,
            MaxWidth = SystemParameters.WorkArea.Width,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = B(Paper), Foreground = B(Ink),
            ShowInTaskbar = false,
            FontFamily = Sans,
            FontSize = 14
        };
        if (Application.Current?.MainWindow is Home home) w.PreviewKeyDown += home.QuickKeys;
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        return w;
    }
    public static bool Ask(Window owner, string text) => MessageBox.Show(owner, text, "拾记", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    public static void Error(Exception ex) => MessageBox.Show(ex.Message, "拾记 · 操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
}

sealed class MonthView : Grid
{
    readonly bool mini;
    DateTime date;
    DateTime renderedToday = DateTime.Today;
    readonly ScrollViewer sc;
    readonly Action<DateTime> pick;
    ILookup<DateTime, Todo> items;
    ILookup<DateTime, Memo> notes;
    readonly Grid days = new();
    readonly int weeks;
    int last = -1;
    public MonthView(DateTime selected, IEnumerable<Todo> all, Action<DateTime> select, bool small, ILookup<DateTime, Memo> journal)
    {
        notes = journal; date = selected; mini = small; pick = select; items = all.ToLookup(t => t.Day);
        weeks = CalendarMath.Weeks(date);
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(mini ? 24 : 32) });
        RowDefinitions.Add(new RowDefinition());
        var header = new Grid();
        for (int i = 0; i < 7; i++)
        {
            days.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition());
            var label = Ui.Txt((mini ? "" : "周") + "一二三四五六日"[i], mini ? 12 : 13, i < 5 ? Ui.Muted : mini ? "#FFDFBE" : "#915C3C");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            SetColumn(label, i); header.Children.Add(label);
        }
        for (int i = 0; i < weeks; i++)
            days.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(header);
        sc = Ui.Scroll(days);
        sc.VerticalContentAlignment = VerticalAlignment.Top;
        SetRow(sc, 1); Children.Add(sc);
        sc.SizeChanged += (_, _) => RenderDays();
        sc.Loaded += (_, _) => { RenderDays(); RevealSelection(); };
    }
    void RevealSelection()
    {
        var row = (date - CalendarMath.Start(date)).Days / 7;
        sc.UpdateLayout();
        var height = days.RowDefinitions[row].ActualHeight;
        var top = days.RowDefinitions[row].Offset;
        if (top < sc.VerticalOffset || height > sc.ViewportHeight) sc.ScrollToVerticalOffset(top);
        else if (top + height > sc.VerticalOffset + sc.ViewportHeight)
            sc.ScrollToVerticalOffset(top + height - sc.ViewportHeight);
    }
    public void Update(DateTime next, Store store)
    {
        var previous = date;
        date = next;
        bool reload = !ReferenceEquals(notes, store.DayNotes) || renderedToday != DateTime.Today;
        if (reload)
        {
            notes = store.DayNotes;
            items = store.Items.ToLookup(t => t.Day);
            renderedToday = DateTime.Today;
        }
        if (days.Children.Count == 0) return;
        if (reload) RenderDays(true);
        else if (previous != date)
        {
            var start = CalendarMath.Start(date);
            foreach (var day in new[] { previous, date })
            {
                int index = (day - start).Days;
                days.Children.RemoveAt(index);
                days.Children.Insert(index, Cell(index, day, last));
            }
        }
        if (date != previous) RevealSelection();
    }
    void RenderDays(bool force = false)
    {
        // Use the viewport for task capacity, never the height added by wrapped titles.
        int height = Math.Max(mini ? 64 : 129, (int)(sc.ActualHeight / weeks));
        if (!force && height == last) return;
        foreach (var row in days.RowDefinitions) row.MinHeight = height;
        last = height;
        days.Children.Clear();
        var start = CalendarMath.Start(date);
        for (int i = 0; i < weeks * 7; i++) days.Children.Add(Cell(i, start.AddDays(i), height));
    }
    Grid Cell(int i, DateTime d, int height)
    {
        var arr = items[d].ToArray();
        bool today = d == DateTime.Today, selected = d == date, other = d.Month != date.Month;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        var num = Ui.Txt(d.Day.ToString(), mini ? 12 : 14, today ? Ui.White : other ? (mini ? Ui.Muted : "#627A71") : Ui.Ink);
        num.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = Ui.Box(num, today ? Ui.Green : Ui.Clear, 0, 12);
        badge.Width = badge.Height = mini ? 20 : 24;
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        var dateLine = new WrapPanel();
        dateLine.Children.Add(badge);
        if (notes.Contains(d))
        {
            var mark = Ui.Txt("笺", 11, Ui.Green);
            mark.ToolTip = $"当日心笺 {notes[d].Count()} 则";
            dateLine.Children.Add(mark.Space(2));
        }
        if (new DayProgress(arr).Complete)
        {
            bool animate = Application.Current?.MainWindow is Home home && home.Celebrating(d, mini);
            dateLine.Children.Add(Ui.Seal(mini, animate).Space(2, 2));
        }
        stack.Children.Add(dateLine);
        int count = CalendarMath.Capacity(height, arr.Length, mini);
        var rows = new List<FrameworkElement>();
        foreach (var t in arr.Take(count))
        {
            var marks = Ui.Row(Ui.Strength(t.Priority, mini).Space(1));
            if (t.Tag != "")
            {
                marks.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = mini ? 6 : 7, Height = mini ? 6 : 7,
                    Fill = Ui.B(Ui.ColorsByTag[t.Color]), Margin = new Thickness(2, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center, ToolTip = "标签 · " + t.Tag
                });
            }
            var entry = Ui.FullText("", mini ? 11 : 12.5, t.Done ? Ui.Muted : Ui.Ink);
            entry.MinHeight = mini ? 17 : 19;
            entry.ToolTip = t.Details;
            entry.Inlines.Add(new InlineUIContainer(marks) { BaselineAlignment = BaselineAlignment.Center });
            var title = new Run((t.Done ? "✓  " : "") + t.Title);
            if (t.Done) title.TextDecorations = TextDecorations.Strikethrough;
            entry.Inlines.Add(title);
            if (t.Alarm != "")
            {
                var clock = Ui.AlarmText(t, mini ? 10 : 11);
                clock.Margin = new Thickness(3, 0, 1, 0);
                entry.Inlines.Add(new InlineUIContainer(clock) { BaselineAlignment = BaselineAlignment.Center });
            }
            entry.Background = Brushes.Transparent;
            Home.DragSource(entry, t, () => pick(d));
            rows.Add(entry);
            stack.Children.Add(entry);
        }
        if (arr.Length > count) stack.Children.Add(Ui.Txt($"+{arr.Length - count} 项", mini ? 11 : 12, Ui.Green));
        var b = Ui.LeftButton(stack, () => pick(d), selected ? (mini ? "#667DB8A5" : Ui.Tint) : other ? "#134C8475" : Ui.Clear);
        b.VerticalContentAlignment = VerticalAlignment.Top;
        b.Padding = new Thickness(mini ? 3 : 7, 2, 3, 2);
        var line = Ui.Box(b, Ui.Clear, 0, 0);
        var zone = Home.DropZone(line, d, arr, rows);
        line.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2 && Application.Current.MainWindow is Home home) { e.Handled = true; home.EditTask(null, d, mini); }
        };
        line.BorderBrush = Ui.B(mini ? "#33829C92" : Ui.Line);
        line.BorderThickness = new Thickness(0, 1, i % 7 == 6 ? 0 : 1, 0);
        SetColumn(zone, i % 7); SetRow(zone, i / 7); return zone;
    }
}
