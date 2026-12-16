using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    DateTime reviewing = DateTime.Today;
    bool weekly, starred;
    string searchTag = "";
    UIElement Review()
    {
        DateTime begin = weekly ? reviewing.AddDays(-((int)reviewing.DayOfWeek + 6) % 7) : CalendarMath.First(reviewing);
        DateTime end = weekly ? begin.AddDays(6) : begin.AddMonths(1).AddDays(-1);
        Db.Populate(begin); Db.Populate(end);
        bool Within(DateTime d) => d >= begin && d <= end;
        var tasks = Db.Items.Where(t => Within(t.Day) && t.State != 4).ToArray();
        var notes = Db.Notes.Where(n => !Opt.PrivateNotes && Within(n.Day)).ToList();
        var done = tasks.Count(t => t.Done);
        var minutes = tasks.Sum(t => (long)t.Seconds) / 60;
        string pct = tasks.Length == 0 ? "—" : ((double)done / tasks.Length).ToString("P0");
        string range = weekly ? $"{begin:yyyy.MM.dd} — {end:MM.dd}" : begin.ToString("yyyy 年 M 月");
        var groups = tasks.GroupBy(t => t.Tag == "" ? "未分类" : t.Tag).OrderByDescending(g => g.Count()).ToList();
        string Summary() => $"{range}   ·   {(weekly ? "一周" : "月度")}拾光\n\n计划  {tasks.Length}     已完成  {done}     完成率  {pct}     心笺  {notes.Count}\n专注  {minutes} 分钟     记录  {notes.Select(n => n.Day).Distinct().Count()} 天\n\n" +
            string.Join("\n", groups.Select(g => $"{g.Key}    {g.Count(t => t.Done)} / {g.Count()}")) +
            "\n\n收藏的心笺\n" + string.Join("\n\n", notes.Where(n => n.Star).Select(n => $"{n.Day:M}   {n.Title}\n{n.Body}")) +
            "\n\n待办明细\n" + string.Join("\n", tasks.Select(t => $"{t.Day:MM.dd}   {t.Status}   {t.Title}"));
        void Step(int sign)
        {
            reviewing = weekly ? begin.AddDays(sign * 7) : begin.AddMonths(sign);
            Draw();
        }
        var actions = Row(Btn("年度回忆录", OpenYearbook, Tint).Space(4), Btn(weekly ? "切到月报" : "切到周报", () => { weekly = !weekly; Draw(); }, Tint),
            Icon("\uE76B", "上一期", () => Step(-1)), Btn("本期", () => { reviewing = DateTime.Today; Draw(); }),
            Icon("\uE76C", "下一期", () => Step(1)), Btn("打印 / PDF", () => PrintReview(Summary()), Green, White));
        var header = Docked(Txt(range + "   ·   " + (weekly ? "一周" : "月度") + "拾光", 21, Ink, true), (Dock.Right, actions));
        var stats = new UniformGrid { Rows = 1 };
        foreach (var pair in new[] { ("计划事项", tasks.Length.ToString()), ("已完成", done.ToString()), ("完成率", pct), ("心笺", Opt.PrivateNotes ? "已隐藏" : notes.Count.ToString()), ("专注分钟", minutes.ToString()) })
        {
            stats.Children.Add(Box(Col(Txt(pair.Item1, 13, Muted), Txt(pair.Item2, 26, Green, true).Space(0, 6)), Jade, 16).Space(3, 10));
        }
        var grid = new UniformGrid { Columns = 7 };
        foreach (char s in "一二三四五六日") grid.Children.Add(Txt("周" + s, 12, Muted).Space(8, 6));
        for (int k = 0; k < ((int)begin.DayOfWeek + 6) % 7; k++) grid.Children.Add(new Border());
        var byDay = tasks.ToLookup(t => t.Day);
        var daily = Enumerable.Range(0, (end - begin).Days + 1)
            .Select(i => new DayProgress(byDay[begin.AddDays(i)])).ToArray();
        for (int i = 0; i < daily.Length; i++)
        {
            var d = begin.AddDays(i);
            var p = daily[i];
            bool hasNotes = notes.Any(n => n.Day == d);
            string shade = p.Total == 0 ? Paper : p.Complete ? Green : p.Done > 0 ? Tint : Jade;
            var label = $"{d.Day}" + (hasNotes ? " ·" : "") + (p.Total == 0 ? "" : $"   {p.Done}/{p.Total}");
            var cell = Btn(label, () => Day(d, true), shade, shade == Green ? White : Ink, 12, d.ToString("M月d日") + "  ·  查看当天");
            cell.Padding = new Thickness(3, 9, 3, 9);
            grid.Children.Add(cell.Space(2, 2));
        }
        var days = Box(Col(Txt("每日完成情况", 17, Ink, true), grid, Txt("深色表示全部完成，圆点表示当天有心笺。", 12, Muted).Space(4, 9)), White, 16);
        var labels = Col(Txt("标签分布", 17, Ink, true));
        labels.Width = 231;
        if (groups.Count == 0) labels.Children.Add(Txt("这段时间还没有安排。", 13, Muted).Space(0, 18));
        foreach (var g in groups)
        {
            int count = g.Count();
            var bar = Box(null, ColorsByTag[g.First().Color], 0, 3);
            bar.Height = 5; bar.Width = 210d * count / tasks.Length; bar.HorizontalAlignment = HorizontalAlignment.Left;
            labels.Children.Add(Docked(Txt(g.Key, 14), (Dock.Right, Txt($"{g.Count(t => t.Done)} / {count}", 13, Muted))).Space(0, 8));
            labels.Children.Add(bar);
        }
        var list = Col(stats);
        if (!weekly) list.Children.Add(Garden(begin, daily));
        list.Children.Add(Docked(days, (Dock.Right, Box(labels, White, 16).Space(5))));
        list.Children.Add(Txt(Opt.PrivateNotes ? "心笺已隐藏" : "收藏的心笺", 19, Ink, true).Space(4, 14));
        if (!Opt.PrivateNotes && !notes.Any(n => n.Star)) list.Children.Add(Txt("点心笺上的星标，把想留住的片段放在这里。", 14, Muted).Space(4, 7));
        foreach (var n in notes.Where(n => n.Star)) list.Children.Add(Card(this, n, false));
        var past = Db.Notes.Where(n => !Opt.PrivateNotes && n.Day < today).OrderByDescending(n => n.Day.Month == today.Month && n.Day.Day == today.Day).ToArray();
        if (past.Length > 0)
        {
            var memories = past.Where(n => n.Day.Month == today.Month && n.Day.Day == today.Day).ToArray();
            if (memories.Length == 0) memories = past;
            var n = memories[(int)(today.Ticks / TimeSpan.TicksPerDay % memories.Length)];
            list.Children.Add(Txt("岁月回眸    ·    " + n.Day.ToString("yyyy.MM.dd"), 19, Green, true).Space(4, 18));
            list.Children.Add(Card(this, n, false));
        }
        var root = Docked(Scroll(list), (Dock.Top, header.Space(4, 6)));
        root.MaxWidth = 1010;
        return root;
    }
    void PrintReview(string summary)
    {
        if (Opt.PrivateNotes) { MessageBox.Show(this, "显示心笺后即可打印完整回顾。", "拾记"); return; }
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        var doc = new FlowDocument(new Paragraph(new Run(summary)))
        {
            FontFamily = Sans,
            FontSize = 15,
            PageWidth = dialog.PrintableAreaWidth,
            PageHeight = dialog.PrintableAreaHeight,
            PagePadding = new Thickness(42),
            ColumnWidth = double.PositiveInfinity
        };
        dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, "拾记 · 拾光回顾");
    }
}
