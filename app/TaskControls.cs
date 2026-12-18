using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

namespace Shiji;

static partial class Ui
{
    static readonly string[] levels = { "#367767", "#9B691F", "#AC5147" };
    static readonly string[] lightLevels = { "#97DBBE", "#F4CB83", "#FFA99A" };

    public static TextBlock FullText(string value, double size = 14, string color = Ink, bool heading = false)
    {
        var text = Txt(value, size, color, heading);
        text.TextTrimming = TextTrimming.None;
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    public static TextBlock AlarmText(Todo task, double size)
    {
        var clock = Txt(task.Alarm, size, task.Done || task.State == 4 ? Muted : Green);
        clock.TextTrimming = TextTrimming.None;
        clock.TextWrapping = TextWrapping.NoWrap;
        clock.FontWeight = FontWeights.SemiBold;
        clock.ToolTip = "提醒时间 " + task.Alarm;
        return clock;
    }

    public static FrameworkElement TaskLine(Todo task, bool late, bool small, bool showCreation = true)
    {
        bool created = showCreation && task.CreatedAt.HasValue;
        bool reminder = !string.IsNullOrEmpty(task.Alarm);
        var title = FullText(task.Title, 14, task.Done ? Muted : Ink);
        var hint = FullText(task.Details + (created ? "\n" + task.CreationHint : "") + "\n点击查看详情，按住拖到插入线处或拖至其他日期", 13);
        hint.MaxWidth = 360;
        title.ToolTip = hint;
        if (task.Done) title.TextDecorations = TextDecorations.Strikethrough;
        var content = Col(title);
        var priority = Strength(task.Priority, small);
        priority.VerticalAlignment = VerticalAlignment.Top;
        priority.Margin = new Thickness(3, 4, 6, 0);

        // Keep the tag flush with the clock. Only the middle column wraps the
        // tag, so the clock always gets its full natural width.
        if (late || task.Notes.Count > 0 || task.Tag != "" || created || reminder)
        {
            var details = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            details.ColumnDefinitions.Add(new ColumnDefinition());
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labels = new WrapPanel { VerticalAlignment = VerticalAlignment.Top };
            if (task.Tag != "") labels.MaxWidth = 48;
            if (late) labels.Children.Add(Txt(task.Day.ToString("M/d"), 12, Muted));
            if (task.Notes.Count > 0) labels.Children.Add(Txt(task.Notes.Count + " 笺", 12, Muted));
            foreach (FrameworkElement part in labels.Children)
                part.Margin = new Thickness(0, 2, 6, 1);
            details.Children.Add(labels);
            if (task.Tag != "")
            {
                var tag = Box(FullText(task.Tag, 11, White), ColorsByTag[task.Color], 0, 5);
                tag.Padding = new Thickness(6, 2, 6, 2);
                tag.HorizontalAlignment = HorizontalAlignment.Right;
                tag.VerticalAlignment = VerticalAlignment.Top;
                tag.Margin = new Thickness(0, 1, 2, 1);
                Grid.SetColumn(tag, 1);
                details.Children.Add(tag);
            }
            if (created || reminder)
            {
                var clock = created ? Txt(task.CreationTime, 13, Muted) : AlarmText(task, 13);
                if (created)
                {
                    clock.TextTrimming = TextTrimming.None;
                    clock.TextWrapping = TextWrapping.NoWrap;
                    clock.ToolTip = task.CreationHint;
                    AutomationProperties.SetName(clock, task.CreationHint);
                }
                clock.Margin = new Thickness(4, 2, 2, 1);
                clock.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumn(clock, 2);
                details.Children.Add(clock);
            }
            content.Children.Add(details);
            if (created && reminder)
            {
                var alarm = Row(Txt("提醒", 12, Muted).Space(5), AlarmText(task, 13));
                alarm.HorizontalAlignment = HorizontalAlignment.Right;
                alarm.Margin = new Thickness(0, 2, 2, 0);
                content.Children.Add(alarm);
            }
        }
        return Docked(content, (Dock.Left, priority));
    }

    // Bar count carries the same information as the colour, even in monochrome.
    public static FrameworkElement Strength(int level, bool light = false)
    {
        var mark = Row();
        mark.ToolTip = Todo.Priorities[level] + "优先级";
        var color = (light || Season == 4 ? lightLevels : levels)[level];
        for (int i = 0; i < 3; i++)
        {
            var bar = Box(null, color, 0, 1.4);
            bar.Height = 5 + i * 4; bar.Width = 3;
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            bar.Margin = new Thickness(0, 0, 2, 0);
            bar.Opacity = i <= level ? 1 : .19;
            mark.Children.Add(bar);
        }
        return mark;
    }

    public static Border OptionsBar(string[] labels, Func<int, bool> selected, Action<int> choose,
        out Action redraw, bool strength = false)
    {
        var slots = new UniformGrid { Rows = 1 };
        var keys = new Button[labels.Length];
        void Paint()
        {
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                bool active = selected(i);
                string bg = active ? (strength ? levels[i] : Green) : key.IsMouseOver ? Tint : Clear;
                key.Background = B(bg);
                var text = Txt(labels[i], 14, active ? White : Muted);
                if (active) text.FontWeight = FontWeights.SemiBold;
                key.Content = strength ? Row(Strength(i, active), text.Space(5)) : text;
                AutomationProperties.SetItemStatus(key, active ? "已选中" : "未选中");
            }
        }
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var key = new Button
            {
                Template = template, Padding = new Thickness(3, 7, 3, 7), Margin = new Thickness(1),
                Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(key, labels[i]);
            key.Click += (_, _) => { choose(index); Paint(); };
            key.MouseEnter += (_, _) => { if (!selected(index)) key.Background = B(Tint); };
            key.MouseLeave += (_, _) => { if (!selected(index)) key.Background = B(Clear); };
            slots.Children.Add(keys[i] = key);
        }
        redraw = Paint; Paint();
        return Box(slots, Paper, 2, 10);
    }

    public static Border EntryFrame(UIElement field)
    {
        var frame = Box(field, "#FCFDFB", 3, 9);
        frame.BorderThickness = new Thickness(1);
        frame.BorderBrush = B(Line);
        frame.IsKeyboardFocusWithinChanged += (_, _) => frame.BorderBrush = B(frame.IsKeyboardFocusWithin ? Green : Line);
        return frame;
    }

    public static TextBox PlainInput(string value, string label, int size = 14)
    {
        var input = Input(value, size);
        input.Background = Brushes.Transparent;
        input.BorderThickness = new Thickness(0);
        input.Padding = new Thickness(5, 3, 5, 3);
        input.MinHeight = 30;
        input.CaretBrush = B(Ink);
        AutomationProperties.SetName(input, label);
        return input;
    }

    public static void Picker(Button anchor, Func<Action, FrameworkElement> build)
    {
        var popup = new Popup
        {
            PlacementTarget = anchor, Placement = PlacementMode.Bottom, VerticalOffset = 4,
            StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade
        };
        void Close() { popup.IsOpen = false; }
        var frame = Box(build(Close), Jade, 9, 11);
        frame.BorderBrush = B(Line); frame.BorderThickness = new Thickness(1);
        frame.SetValue(KeyboardNavigation.TabNavigationProperty, KeyboardNavigationMode.Cycle);
        frame.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); anchor.Focus(); e.Handled = true; } };
        popup.Child = frame;
        var host = Window.GetWindow(anchor);
        void Dismiss(object sender, EventArgs e) => Close();
        if (host != null)
        {
            host.Deactivated += Dismiss;
            host.LocationChanged += Dismiss;
            host.Closed += Dismiss;
            popup.Closed += (_, _) =>
            {
                host.Deactivated -= Dismiss;
                host.LocationChanged -= Dismiss;
                host.Closed -= Dismiss;
            };
        }
        popup.IsOpen = true;
    }

    public static UniformGrid NumberGrid(int first, int count, int columns, int current, Action<int> changed)
    {
        var grid = new UniformGrid { Columns = columns };
        for (int i = first; i < count + first; i++)
        {
            int n = i;
            var button = Btn(n.ToString(first == 0 ? "00" : "0"), () => changed(n),
                current == n ? Green : Clear, current == n ? White : Ink, 13);
            button.Width = 37; button.Height = 31; button.Padding = new Thickness(1);
            grid.Children.Add(button);
        }
        return grid;
    }

    public static Button DateButton(Func<DateTime?> current, Action<DateTime?> select, string empty = "")
    {
        Button anchor = null;
        anchor = Btn("", Open, Paper, Ink);
        void Paint() => anchor.Content = (current()?.ToString("yyyy.MM.dd") ?? empty) + "   ▾";
        Paint();
        void Open() => Picker(anchor, close =>
        {
            var month = CalendarMath.First(current() ?? DateTime.Today);
            var middle = Txt("", 15, Ink, true);
            middle.HorizontalAlignment = HorizontalAlignment.Center;
            var calendar = new Border();
            void Chosen(DateTime? value) { close(); select(value); Paint(); }
            void Change(int steps)
            {
                var next = month.AddMonths(steps);
                if (next.Year < 2 || next.Year > 9998) return;
                month = next;
                middle.Text = next.ToString("yyyy 年 M 月");
                var grid = NumberGrid(1, DateTime.DaysInMonth(next.Year, next.Month), 7,
                    current().HasValue && CalendarMath.First(current().Value) == next ? current().Value.Day : -1,
                    d => Chosen(next.AddDays(d - 1)));
                grid.FirstColumn = ((int)next.DayOfWeek + 6) % 7;
                grid.Rows = 6;
                calendar.Child = grid;
            }
            Change(0);
            var head = Docked(middle,
                (Dock.Left, Row(Btn("«", () => Change(-12)), Btn("‹", () => Change(-1)))),
                (Dock.Right, Row(Btn("›", () => Change(1)), Btn("»", () => Change(12)))));
            var days = new UniformGrid { Rows = 1 };
            foreach (var c in "一二三四五六日")
                days.Children.Add(new TextBlock { Text = c.ToString(), Foreground = B(Muted), HorizontalAlignment = HorizontalAlignment.Center });
            var foot = Row(Btn("今天", () => Chosen(DateTime.Today), Tint));
            if (empty != "") foot.Children.Add(Btn(empty, () => Chosen(null)));
            return Col(head, days.Space(0, 6), calendar, foot);
        });
        return anchor;
    }
}
