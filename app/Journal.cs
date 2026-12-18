using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    UIElement Journal(bool search)
    {
        if (!search && Opt.PrivateNotes) return PrivacyCover();
        var list = Col();
        var pane = Scroll(list);
        var query = Input(keyword);
        query.ToolTip = "搜索待办名称或心笺内容";
        if (!Db.Tags.ContainsKey(searchTag)) searchTag = "";
        var tags = Choice(new[] { "全部标签" }.Concat(Db.Tags.Keys).ToArray(), Db.Tags.Keys.ToList().IndexOf(searchTag) + 1, 130);
        var favorites = new CheckBox { Content = "只看收藏", IsChecked = starred, Foreground = B(Ink), VerticalAlignment = VerticalAlignment.Center };
        var date = new DatePicker { SelectedDate = filter, Width = 145, ToolTip = "按日期筛选", VerticalAlignment = VerticalAlignment.Center };
        StyleDate(date);
        void Update()
        {
            pane.ScrollToTop(); list.Children.Clear();
            keyword = query.Text; filter = date.SelectedDate;
            if (filter.HasValue && filter.Value.Year >= 2 && filter.Value.Year <= 9998) Db.Populate(filter.Value);
            bool Hit(string s) => s.IndexOf(keyword.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
            if (search)
            {
                var tasks = Db.Items.Where(t => (filter == null || t.Day == filter) && (searchTag == "" || t.Tag == searchTag) && (Hit(t.Title) || Hit(t.Tag))).OrderByDescending(t => t.Day).ToArray();
                list.Children.Add(Txt("待办   " + tasks.Length, 14, Green).Space(4, 10));
                foreach (var task in tasks)
                {
                    var title = FullText((task.Done ? "✓   " : "○   ") + task.Title, 15);
                    list.Children.Add(LeftButton(Docked(title, (Dock.Right, Txt(task.Day.ToString("yyyy.MM.dd") + (task.Alarm == "" ? "" : "   " + task.Alarm), 13, Muted).Space(6))), () => OpenTask(task), White).Space(0, 2));
                }
            }
            if (Opt.PrivateNotes)
            {
                list.Children.Add(Txt("隐私模式下只搜索待办。", 13, Muted).Space(4, 15));
                return;
            }
            var notes = Db.Notes.Where(n => (filter == null || n.Day == filter) && (Hit(n.Body) || Hit(n.Title) || Hit(n.Task?.Tag ?? "")) && (!starred || n.Star) && (searchTag == "" || n.Task?.Tag == searchTag)).ToList();
            if (notes.Count == 0) list.Children.Add(Txt(Db.Items.Count == 0 ? "选择日期，写下第一则当日心笺。" : "这里还没有心笺。", 15, Muted).Space(5, 30));
            int index = 0;
            void More()
            {
                int end = Math.Min(index + 25, notes.Count);
                for (; index < end; index++)
                {
                    var n = notes[index];
                    if (index == 0 || n.Day != notes[index - 1].Day)
                        list.Children.Add(Txt(n.Day.ToString("yyyy 年 M 月 d 日   dddd"), 18, Green, true).Space(4, 15));
                    list.Children.Add(Card(this, n, false));
                }
                if (index < notes.Count)
                {
                    var more = Btn("再看 25 则", () => { list.Children.RemoveAt(list.Children.Count - 1); More(); }, Tint);
                    list.Children.Add(more);
                }
            }
            More();
        }
        tags.SelectionChanged += (_, _) => { searchTag = tags.SelectedIndex <= 0 ? "" : (string)tags.SelectedItem; Update(); };
        favorites.Click += (_, _) => { starred = favorites.IsChecked == true; Update(); };
        query.TextChanged += (_, _) => Update(); date.SelectedDateChanged += (_, _) => Update();
        if (search) query.Loaded += (_, _) => { query.Focus(); query.SelectAll(); };
        var heading = Row(Txt(search ? "搜 索" : "心 笺", 25, Ink, true).Space(16), Icon("\uE721", "搜索", Update));
        var bar = Docked(query, (Dock.Left, heading), (Dock.Right, Row(date.Space(10), Btn("清空", () => { query.Clear(); date.SelectedDate = null; }, Tint), Btn("当日心笺", () => OpenJournalDay(date.SelectedDate ?? DateTime.Today), Green, White).Space(6))));
        Update();
        var layout = Docked(pane, (Dock.Top, Col(bar.Space(0, 10), Row(tags, favorites.Space(16)).Space(0, 6))));
        layout.MaxWidth = 925;
        return layout;
    }

    Action NoteUndo(Window owner, StackPanel items, Todo task, DateTime? day)
    {
        if (Db.UndoName != "删除心笺" || !Db.RemovedNotes.Any(note => note.Kind + note.Id == Db.UndoKey &&
            note.Task?.Id == task?.Id && note.JournalDay == day)) return null;
        void Restore()
        {
            if (Db.Undo()) ReturnToNotes(owner, task, day);
        }
        items.Children.Add(Btn("撤销删除心笺    Ctrl+Z", Restore, Tint).Space(0, 5));
        return Restore;
    }

    public void OpenJournalDay(DateTime day)
    {
        Reveal();
        var w = Dialog(this, "拾记  ·  当日心笺", 660, 735);
        var notes = Db.DayNotes[day.Date].ToList();
        var top = Col(Txt(day.ToString("yyyy 年 M 月 d 日   dddd"), 22, Ink, true), Rule(),
            Docked(Txt($"当日心笺    {notes.Count} 则", 17, Green, true),
                (Dock.Right, Btn("＋  写心笺", () => Compose(w, null, null, day.Date), Green, White))));
        var items = Col();
        var restore = NoteUndo(w, items, null, day.Date);
        var draft = Btn("继续未完成的草稿", () => Compose(w, null, null, day), Tint);
        w.Activated += (_, _) => draft.Visibility = Db.ReadDraft(Store.DraftKey(0, day, 0)) != null ? Visibility.Visible : Visibility.Collapsed;
        items.Children.Add(draft);
        if (notes.Count == 0) items.Children.Add(Txt("今天有什么值得记住的事？", 15, Muted).Space(5, 25));
        foreach (var note in notes) items.Children.Add(Card(w, note, true));
        w.Content = Docked(Scroll(items).Space(0, 10), (Dock.Top, top)).Space(22, 20);
        ProtectedDialog(w, restore);
    }

    public void OpenTask(Todo t)
    {
        Reveal();
        var w = Dialog(this, "拾记  ·  待办详情", 660, 735);
        var title = FullText(t.Title, 22, Ink, true);
        var toggle = Btn(t.Done ? "✓ 已完成" : "标为完成", () => { Db.Toggle(t.Id); w.Close(); RefreshData(t.Done ? null : t.Day); }, Tint);
        var edit = Btn("编辑与改期", () => { w.Close(); EditTask(t, t.Day); });
        var remove = Btn("删除", () =>
        {
            if (!Ask(w, $"将这项待办和 {t.Notes.Count} 则关联心笺移入回收站？")) return;
            Db.DeleteTask(t.Id); w.Close(); RefreshData();
        }, Clear, "#A05B48");
        var actions = Row(Btn("专注计时", () => FocusTask(w, t), Tint));
        if (t.Cycle > 0) actions.Children.Add(Btn("停止后续重复", () =>
        {
            if (!Ask(w, "停止重复并将这次之后尚未开始、没有记录且未改期的实例移入回收站？")) return;
            Db.StopRule(t.Series, DateTime.Parse(t.Origin)); w.Close(); RefreshData();
        }));
        var commands = new WrapPanel();
        foreach (var item in new UIElement[] { Txt(t.Day.ToString("yyyy.MM.dd"), 13, Muted), toggle.Space(10), edit, remove })
            commands.Children.Add(item);
        var top = Col(title, FullText(t.Details, 13, Muted).Space(0, 6));
        if (!Opt.HideCreationTime && t.CreatedAt.HasValue)
            top.Children.Add(Txt(t.CreationHint, 13, Muted).Space(0, 4));
        top.Children.Add(actions);
        top.Children.Add(commands.Space(0, 10));
        top.Children.Add(Rule());
        var heading = Docked(Txt($"心 笺    {t.Notes.Count} 则", 18, Green, true), (Dock.Right, Btn("＋  写心笺", () => Compose(w, t, null), Green, White)));
        var items = Col();
        var restore = NoteUndo(w, items, t, null);
        var draft = Btn("继续未完成的草稿", () => Compose(w, t, null), Tint);
        w.Activated += (_, _) => draft.Visibility = Db.ReadDraft(Store.DraftKey(t.Id, null, 0)) != null ? Visibility.Visible : Visibility.Collapsed;
        items.Children.Add(draft);
        if (t.Notes.Count == 0) items.Children.Add(Txt("写下此刻的所思所想……", 15, Muted).Space(5, 25));
        foreach (var n in t.Notes) items.Children.Add(Card(w, n, true));
        var section = Box(Col(heading, items.Space(0, 10)), Clear);
        var scroll = Scroll(Col(top, section)).Space(22, 20);
        detailShelf.Attach(w, t.Id, scroll);
        w.Content = scroll;
        ProtectedDialog(w, restore, section);
    }
    UIElement Card(Window owner, Memo n, bool detail)
    {
        if (Opt.PrivateNotes && owner == this) return Box(Txt("心笺已隐藏", 13, Muted), Jade, 10);
        var menu = Row();
        Button star = null;
        star = Btn(n.Star ? "★ 已收藏" : "☆ 收藏", () =>
        {
            Db.Mark(n.Kind, n.Id, !n.Star, true); n.Star = !n.Star;
            star.Content = n.Star ? "★ 已收藏" : "☆ 收藏";
            if (starred || page == 4 || detail) RefreshData();
        });
        menu.Children.Add(star);
        if (detail)
        {
            menu.Children.Add(Btn("编辑", () => Compose(owner, n.Task, n, n.JournalDay)));
            menu.Children.Add(Btn("删除", () =>
            {
                if (!Ask(owner, "将这则心笺移入回收站？")) return;
                Db.DeleteMemo(n); ReturnToNotes(owner, n.Task, n.JournalDay);
            }, Clear, "#A05B48"));
        }
        else if (n.JournalDay.HasValue) menu.Children.Add(Btn("查看当天  ›", () => OpenJournalDay(n.Day)));
        else menu.Children.Add(Btn("查看待办  ›", () => OpenTask(n.Task)));
        string time = n.Day == n.At.Date ? n.At.ToString("HH:mm") : n.At.ToString("yyyy.MM.dd HH:mm") + " 补记";
        var label = FullText(detail ? n.At.ToString("yyyy.MM.dd    HH:mm") : time + "    " + n.Title, 14, Green);
        var body = Col(Docked(label, (Dock.Right, menu)));
        int offset = 0, photo = 0;
        var formatting = new Formatting(n.Style);
        foreach (var part in n.Parts())
        {
            if (part.text.Length > 0)
            {
                var text = Txt("", 16);
                foreach (var run in formatting.Text(part.text, offset)) text.Inlines.Add(run);
                offset += part.text.Length;
                text.TextWrapping = TextWrapping.Wrap;
                text.LineHeight = 26;
                text.TextTrimming = TextTrimming.None;
                body.Children.Add(text.Space(0, 6));
            }
            if (part.image != null) body.Children.Add(Photo(owner, part.image, false, formatting.Width(photo++)));
        }
        return Box(body, "#FFFEFA", 18).Space(0, 5);
    }
    void ViewImage(Window owner, string file)
    {
        var w = Dialog(owner, "查看图片  ·  Esc 返回", 1050, 760);
        w.Background = B("#182F2D");
        w.Content = new Image { Source = ReadImage(Db.Picture(file)), Stretch = Stretch.Uniform };
        ProtectedDialog(w);
    }
    void ReturnToNotes(Window dialog, Todo task, DateTime? day)
    {
        dialog.Close(); RefreshData();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (day.HasValue) OpenJournalDay(day.Value);
            else OpenTask(Db.Items.Single(x => x.Id == task.Id));
        }));
    }
}
