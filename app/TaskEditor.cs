using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    internal sealed class AlarmField
    {
        readonly TextBox hour, minute;
        bool enabled;
        public readonly FrameworkElement View;
        public string Value => enabled ? Store.ClockTime(hour.Text, minute.Text) : "";

        public AlarmField(string alarm)
        {
            enabled = !string.IsNullOrEmpty(alarm);
            var parts = (enabled ? alarm : "09:00").Split(':');
            hour = PlainInput(parts[0], "小时", 16);
            minute = PlainInput(parts[1], "分钟", 16);
            FrameworkElement Part(TextBox field, int max)
            {
                field.MinWidth = 46; field.MaxLength = 2;
                field.TextAlignment = TextAlignment.Center;
                InputMethod.SetIsInputMethodEnabled(field, false);
                field.GotKeyboardFocus += (_, _) => field.SelectAll();
                field.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    if (!field.IsKeyboardFocusWithin) { field.Focus(); e.Handled = true; }
                };
                field.PreviewTextInput += (_, e) =>
                {
                    e.Handled = true;
                    if (e.Text.Length != 1 || e.Text[0] < '0' || e.Text[0] > '9') return;
                    var text = field.Text.Remove(field.SelectionStart, field.SelectionLength).Insert(field.SelectionStart, e.Text);
                    if (text.Length > 2) text = e.Text;
                    field.Text = text;
                    field.CaretIndex = text.Length;
                    if (field == hour && text.Length == 2 && int.TryParse(text, out int h) && h < max)
                    { minute.Focus(); minute.SelectAll(); }
                };
                // Handle the entire paste before MaxLength can silently drop the minutes.
                DataObject.AddPastingHandler(field, (_, e) =>
                {
                    e.CancelCommand();
                    if (!(e.DataObject.GetData(DataFormats.UnicodeText) is string raw)) return;
                    var text = raw.Trim().Replace('：', ':');
                    if (text.Length <= 2)
                    {
                        if (text.Length > 0 && text.All(c => c >= '0' && c <= '9') &&
                            int.TryParse(text, out int n) && n < max)
                        {
                            field.Text = n.ToString("00");
                            field.SelectAll();
                        }
                        return;
                    }
                    if (text.Length == 4 && !text.Contains(':')) text = text.Insert(2, ":");
                    var pair = text.Split(':');
                    if (pair.Length != 2 || pair[1].Length != 2) return;
                    string time;
                    try { time = Store.ClockTime(pair[0], pair[1]); }
                    catch (ArgumentException) { return; }
                    hour.Text = time.Substring(0, 2);
                    minute.Text = time.Substring(3);
                    field.SelectAll();
                });
                field.LostKeyboardFocus += (_, _) =>
                {
                    if (field.Text.Length == 1 && char.IsDigit(field.Text[0])) field.Text = "0" + field.Text;
                };
                field.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Back && field == minute && field.SelectionStart == 0 && field.SelectionLength == 0)
                    { hour.Focus(); hour.SelectAll(); e.Handled = true; }
                    if (e.Key != Key.Up && e.Key != Key.Down) return;
                    int.TryParse(field.Text, out int n);
                    field.Text = ((n + max + (e.Key == Key.Up ? 1 : -1)) % max).ToString("00");
                    field.SelectAll(); e.Handled = true;
                };
                Button drop = null;
                drop = Btn("▾", () => Picker(drop, close =>
                {
                    int.TryParse(field.Text, out int n);
                    return NumberGrid(0, max, max == 24 ? 6 : 10, n, value =>
                    {
                        close(); field.Text = value.ToString("00");
                        if (field == hour) { minute.Focus(); minute.SelectAll(); }
                    });
                }), Clear, Muted, 14, max == 24 ? "选择小时" : "选择分钟");
                drop.Padding = new Thickness(6);
                return EntryFrame(Row(field, drop));
            }
            var fields = Row(Part(hour, 24), Txt(":", 18).Space(7), Part(minute, 60));
            Button toggle = null;
            void Paint()
            {
                fields.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = enabled ? "关闭提醒" : "＋  添加提醒";
            }
            toggle = Btn("", () =>
            {
                enabled = !enabled; Paint();
                if (enabled) { hour.Focus(); hour.SelectAll(); }
            }, Paper);
            View = Row(fields, toggle.Space(6));
            Paint();
        }
    }

    FrameworkElement TagField(Window owner, Todo task, out Func<string> value, out Func<int> color)
    {
        var input = PlainInput(task?.Tag ?? "", "标签");
        input.ToolTip = "输入新标签，或点右边的箭头选择已有标签";
        int index = task?.Color ?? 0;
        value = () => input.Text;
        color = () => index;
        var sample = Box(null, ColorsByTag[index], 0, 8);
        sample.Width = sample.Height = 16;
        void Pick(int i) { index = i; sample.Background = B(ColorsByTag[i]); }
        input.TextChanged += (_, _) => { if (Db.Tags.TryGetValue(input.Text.Trim(), out int i)) Pick(i); };
        Button palette = null;
        palette = Btn(Row(sample, Txt("▾", 13, Muted).Space(4)), () => Picker(palette, close =>
        {
            string[] names = { "竹青", "湖蓝", "赤陶", "藤紫", "蔷薇", "橄榄", "黛蓝", "琥珀" };
            var grid = new UniformGrid { Columns = 4 };
            for (int i = 0; i < ColorsByTag.Length; i++)
            {
                int n = i;
                var mark = Box(null, ColorsByTag[i], 0, 7);
                mark.Width = mark.Height = 14;
                grid.Children.Add(Btn(Row(mark, Txt(names[i], 13).Space(5)), () => { Pick(n); close(); }, index == n ? Tint : Clear));
            }
            return grid;
        }), Paper, Green, 14, "标签颜色，同名标签共用");
        Button choose = null;
        choose = Btn("▾", () => Picker(choose, close =>
        {
            var rows = Col();
            if (Db.Tags.Count == 0) rows.Children.Add(Txt("可直接输入新标签", 13, Muted).Space(10, 5));
            foreach (var pair in Db.Tags)
            {
                var mark = Box(null, ColorsByTag[pair.Value], 0, 6).Space(6);
                mark.Width = mark.Height = 12;
                rows.Children.Add(LeftButton(Docked(Txt(pair.Key), (Dock.Left, mark)), () =>
                    { input.Text = pair.Key; Pick(pair.Value); close(); }));
            }
            var scroll = Scroll(rows); scroll.Width = 200; scroll.MaxHeight = 230;
            return scroll;
        }), Clear, Muted, 14, "选择标签");
        var manage = Btn("管理", () => ManageTags(owner, (oldName, newName) =>
        {
            if (input.Text.Trim() == oldName) input.Text = newName;
        }), Tint, Green, 13, "重命名或删除标签，立即对所有待办生效");
        var clear = Btn("清除", () => input.Clear(), Clear, Muted, 13, "仅移除本条待办上的标签，保存后生效");
        return Docked(EntryFrame(Docked(input, (Dock.Right, choose))),
            (Dock.Right, Row(palette.Space(4), clear, manage)));
    }

    public void EditTask(Todo task, DateTime day, bool fromWidget = false)
    {
        var w = Dialog(fromWidget ? null : this, task == null ? "添加待办" : "编辑待办", 554, 620);
        w.MinWidth = Math.Min(496, w.MaxWidth);
        w.UseLayoutRounding = true;
        if (fromWidget)
        {
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.ShowInTaskbar = true;
            w.Topmost = Opt.Top;
        }
        UIElement Field(string caption, UIElement field)
        {
            var label = Txt(caption, 14, Muted);
            label.Width = 78;
            return Docked(field, (Dock.Left, label)).Space(0, 5);
        }
        var title = PlainInput(task?.Title ?? "", "待办事项", 17);
        title.TextWrapping = TextWrapping.Wrap;
        title.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var hint = Txt("写下待办事项", 16, Muted).Space(7);
        hint.IsHitTestVisible = false; hint.Opacity = .78;
        var name = new Grid();
        name.Children.Add(title); name.Children.Add(hint);
        void TitleHint() => hint.Visibility = title.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        title.TextChanged += (_, _) => TitleHint();
        TitleHint();
        int state = task?.State ?? 0, priority = task?.Priority ?? 0;
        var legacy = Txt("旧版已取消的待办不会提醒。选择状态后可重新启用。", 12, Muted);
        legacy.Visibility = state == 4 ? Visibility.Visible : Visibility.Collapsed;
        var status = OptionsBar(new[] { "未完成", "已完成" },
            i => state != 4 && (state == 2 ? 1 : 0) == i,
            i => { state = i == 0 ? 0 : 2; legacy.Visibility = Visibility.Collapsed; }, out _);
        var importance = OptionsBar(Todo.Priorities, i => priority == i, i => priority = i, out _, true);
        var basic = Box(Col(EntryFrame(name).Space(0, 4), Field("状态", status), legacy,
            Field("优先级", importance)), Jade, 13, 15);

        bool series = task?.Cycle > 0, future = false;
        var alarm = new AlarmField(task?.Alarm);
        int cycle = task?.Cycle ?? 0;
        DateTime start = day;
        DateTime? stop = task?.RuleStop;
        DateTime? due = string.IsNullOrEmpty(task?.Due) ? null : DateTime.Parse(task.Due);
        int mask = cycle == 2 ? task.Weekdays : Store.WeekBit(start);
        int number = cycle == 3 ? task.MonthDay : start.Day;
        bool pickedWeek = cycle == 2, pickedNumber = cycle == 3;
        bool Scheduling() => !series || future;
        bool Repeating() => Scheduling() && cycle > 0;
        int Repeat() => Scheduling() ? cycle : 0;
        var preview = Txt("", 13, Green);
        var timing = Col();
        var dateLabel = Txt("", 14, Muted);
        dateLabel.Width = 78;
        var weekdays = OptionsBar("一二三四五六日".Select(c => "周" + c).ToArray(),
            i => (mask & (1 << i)) != 0, i =>
            {
                mask ^= 1 << i; pickedWeek = true;
                ShowPreview();
            }, out var paintDays);
        weekdays.ToolTip = "可以选择多个星期几";
        var weekly = Field("每周几", weekdays);
        Action update = null;
        Button monthDay = null;
        monthDay = Btn("", () => Picker(monthDay, close => NumberGrid(1, 31, 7, number, n =>
        {
            number = n; pickedNumber = true; close(); update();
        })), Paper, Ink);
        var monthHint = Txt("若当月没有这一天，取月末", 12, Muted);
        var monthly = Field("每月几号", Row(monthDay, monthHint.Space(10)));
        var ending = DateButton(() => stop, d => { stop = d; ShowPreview(); }, "不设结束日");
        var endBox = Row(Txt("至", 14, Muted).Space(9), ending);
        var startButton = DateButton(() => start, d =>
        {
            start = d.Value;
            if (!pickedWeek && cycle != 2) { mask = Store.WeekBit(start); paintDays(); }
            if (!pickedNumber && cycle != 3) number = start.Day;
            update();
        });
        var dateRow = Docked(Row(startButton, endBox), (Dock.Left, dateLabel)).Space(0, 5);
        var recurrence = Field("重复", OptionsBar(Todo.Cycles, i => cycle == i, i => { cycle = i; update(); }, out _));
        if (series)
        {
            var scope = OptionsBar(new[] { "仅本次", "本次及以后" }, i => future == (i == 1),
                i => { future = i == 1; update(); }, out _);
            timing.Children.Add(Field("修改范围", scope));
        }
        timing.Children.Add(recurrence);
        timing.Children.Add(dateRow);
        timing.Children.Add(weekly);
        timing.Children.Add(monthly);
        timing.Children.Add(preview.Space(0, 4));
        timing.Children.Add(Field("当日提醒", alarm.View));

        var more = Col(Field("标签", TagField(w, task, out var tag, out var color)),
            Field("截止日期", Row(DateButton(() => due, d => due = d, "不设截止日"), Txt("仅本次", 12, Muted).Space(10))));
        bool expanded = Opt.ExpandTaskDetails;
        Button details = null;
        details = Btn("", () => { expanded = !expanded; update(); if (expanded) more.BringIntoView(); }, Clear, Green, 13);
        details.HorizontalAlignment = HorizontalAlignment.Left;
        details.Padding = new Thickness(0, 7, 10, 7);
        timing.Children.Add(details);
        timing.Children.Add(more);
        DateTime[] Next()
        {
            if (!Repeating()) return new[] { start };
            if (cycle == 2 && mask == 0) return Array.Empty<DateTime>();
            return Store.Dates(start, cycle, start, stop ?? DateTime.MaxValue, mask, number).Take(3).ToArray();
        }
        void ShowPreview()
        {
            if (!Repeating())
            {
                preview.Text = series && !future ? task.Frequency + "   ·   仅修改这一次的待办" : "";
                return;
            }
            var next = Next();
            preview.Text = stop < start ? "结束日期不能早于开始日期" :
                cycle == 2 && mask == 0 ? "请选择一个或多个星期几" :
                next.Length == 0 ? "所选范围内没有符合条件的日期" :
                "安排在   " + string.Join("   ·   ", next.Select(d => d.ToString("M月d日 ddd")));
        }
        void Update()
        {
            Visibility Visible(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
            recurrence.Visibility = Visible(Scheduling());
            dateLabel.Text = Repeating() ? "起止日期" : "计划日期";
            endBox.Visibility = Visible(Repeating());
            weekly.Visibility = Visible(Repeat() == 2);
            monthly.Visibility = Visible(Repeat() == 3);
            monthDay.Content = number + " 日    ▾";
            monthHint.Visibility = Visible(number >= 29);
            preview.Visibility = Visible(Repeating() || series && !future);
            details.Content = expanded ? "▴   收起标签和截止日期" : "▾   标签和截止日期" +
                (!string.IsNullOrWhiteSpace(tag()) || due.HasValue ? "  ·  已设置" : "");
            more.Visibility = Visible(expanded);
            ShowPreview();
            w.Height = Math.Min(w.MaxHeight, 555 + (series ? 52 : 0) + (Repeating() ? 28 : 0) +
                (Repeat() >= 2 ? 52 : 0) + (expanded ? 102 : 0) + (state == 4 ? 22 : 0));
            if (w.IsLoaded && w.Top + w.Height > SystemParameters.WorkArea.Bottom && w.Top >= SystemParameters.WorkArea.Top &&
                w.Left >= SystemParameters.WorkArea.Left && w.Left < SystemParameters.WorkArea.Right)
                w.Top = SystemParameters.WorkArea.Bottom - w.Height;
        }
        update = Update;
        update();
        var error = Txt("", 13, "#A05B48");
        error.TextWrapping = TextWrapping.Wrap;
        var save = Btn("保 存", () =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { title.Focus(); error.Text = "请填写待办事项。"; return; }
            var next = Next();
            if (next.Length == 0) { error.Text = preview.Text; return; }
            try
            {
                string time = alarm.Value;
                if (future && !Ask(w, "将从本次起重新安排后续待办。已完成、改期或有记录的待办会保留，不再符合规则的普通待办将移入回收站。继续吗？")) return;
                Db.Plan(task?.Id ?? 0, title.Text, start, tag(), color(), priority, state,
                    time, due, Repeat(), stop, mask, number, future);
            }
            catch (ArgumentException ex) { error.Text = ex.Message; return; }
            selected = next[0];
            w.Close();
            Db.Populate(DateTime.Today);
            RefreshData(state == 2 && task?.Done != true ? selected : null, fromWidget);
            widget?.SelectAfterEdit(selected);
            NotifyDue();
        }, Green, White);
        save.MinWidth = 100; save.IsDefault = true;
        var footer = Docked(error, (Dock.Right, Row(Btn("取消", w.Close, Clear, Muted).Space(6), save)));
        var body = Scroll(Col(basic, Box(timing, Jade, 13, 15).Space(0, 10)));
        w.Content = Docked(body, (Dock.Bottom, footer.Space(0, 5))).Space(18, 12);
        w.Loaded += (_, _) => { title.Focus(); title.SelectAll(); };
        var source = widget;
        if (source != null) source.IsEnabled = false;
        try { w.ShowDialog(); }
        finally { if (source != null) source.IsEnabled = true; }
    }
}
