using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    void OpenYearbook()
    {
        int year = Math.Min(reviewing.Year, today.Year);
        var w = Dialog(this, "拾记    ·    年度回忆录", 915, 810);
        var book = new FlowDocumentScrollViewer { IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var heading = Txt("", 20, Ink, true);
        YearData data = null;
        void Show(int next)
        {
            if (next < 2 || next > today.Year) return;
            year = next;
            heading.Text = $"{year}   ·   年度回忆录";
            if (Opt.PrivateNotes) return;
            data = Db.Yearbook(year, DateTime.Today);
            book.Document = Album(data, false);
        }
        void Print()
        {
            if (Opt.PrivateNotes || data == null) return;
            var printer = new PrintDialog();
            if (printer.ShowDialog() != true || Opt.PrivateNotes) return;
            var pages = Album(data, true);
            pages.PageWidth = printer.PrintableAreaWidth;
            pages.PageHeight = printer.PrintableAreaHeight;
            pages.PagePadding = new Thickness(42);
            pages.ColumnWidth = double.PositiveInfinity;
            printer.PrintDocument(((IDocumentPaginatorSource)pages).DocumentPaginator, $"拾记 · {year} 年度回忆录");
        }
        var actions = Row(Icon("\uE76B", "上一年", () => Show(year - 1)),
            Btn("今年", () => Show(today.Year)), Icon("\uE76C", "下一年", () => Show(year + 1)),
            Btn("打印 / PDF", Print, Green, White, 13, "选择 Microsoft Print to PDF 保存年册"));
        var header = Docked(heading, (Dock.Right, actions));
        w.Content = Docked(Box(book, Jade, 5), (Dock.Top, header.Space(0, 10))).Space(18, 14);
        Show(year);
        // The curtain can be lifted while this window stays open.
        void RefreshBook() { if (!Opt.PrivateNotes && data == null) Show(year); }
        curtains.Add(RefreshBook);
        try { ProtectedDialog(w); }
        finally { curtains.Remove(RefreshBook); }
    }

    FlowDocument Album(YearData data, bool print)
    {
        Brush ink = print ? Brushes.Black : B(Ink);
        Brush accent = print ? B("#315F55") : (Brush)Application.Current.Resources[Green];
        var doc = new FlowDocument { FontFamily = Sans, FontSize = 15, Foreground = ink, PagePadding = new Thickness(20) };
        Paragraph Line(string value, double size = 15, bool heading = false)
        {
            var para = new Paragraph(new Run(value))
            {
                FontFamily = heading ? Song : Sans, FontSize = size,
                FontWeight = heading ? FontWeights.Bold : FontWeights.Normal, Foreground = heading ? accent : ink,
                Margin = new Thickness(0, heading ? 13 : 3, 0, 6), KeepWithNext = heading
            };
            doc.Blocks.Add(para);
            return para;
        }
        var cover = new RiverSky((System.Windows.Media.Imaging.BitmapSource)art, File.Exists(Db.Cover), false)
        {
            Height = 103, HorizontalAlignment = HorizontalAlignment.Stretch, OpacityMask = null
        };
        doc.Blocks.Add(new BlockUIContainer(cover) { Margin = new Thickness(0) });
        Line($"{data.Year}    岁岁留笺", 32, true);
        Line("山水有重逢，日子有回声", 16);
        Line($"完成 {data.Completed} / {data.Total} 项待办    ·    圆满 {data.FullDays} 天    ·    心笺 {data.Notes.Length} 则");
        Line($"专注 {data.FocusSeconds / 3600} 小时 {data.FocusSeconds / 60 % 60} 分钟    ·    落笔 {data.WrittenDays} 天");
        if (data.Completed > 0)
            Line($"完成待办最多的月份    {string.Join("、", data.PeakMonths.Select(m => m + " 月"))}    ·    {data.MonthlyDone.Max()} 项");
        Line("十二个月的时光花园", 20, true);
        for (int m = 1; m <= 12; m++)
        {
            var days = data.Months[m - 1];
            var plants = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            for (int i = 0; i < days.Length; i++)
            {
                var d = new DateTime(data.Year, m, i + 1);
                var plant = new GardenPlant(d, days[i], d > DateTime.Today, print);
                plant.IsHitTestVisible = true;
                plant.ToolTip = $"{m} 月 {i + 1} 日    {days[i].Done}/{days[i].Total}";
                plants.Children.Add(plant);
            }
            FrameworkElement Label(string value, int width)
            {
                return new TextBlock { Text = value, Width = width, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
            }
            plants.LayoutTransform = new ScaleTransform(1, .59);
            var strip = Docked(plants, (Dock.Left, Label($"{m} 月", 43)),
                (Dock.Right, Label($"  {data.MonthlyDone[m - 1]} / {days.Sum(d => d.Total)} 项", 94)));
            doc.Blocks.Add(new BlockUIContainer(strip) { Margin = new Thickness(0, 1, 0, 1) });
        }
        Line("每行从 1 日开始，一朵花代表一天圆满。按计划日期统计，专注时长随待办归档。", 12);
        var favorites = data.Notes.Where(n => n.Star).ToArray();
        Line($"珍藏的心笺    ·    {favorites.Length} 则", 23, true).BreakPageBefore = print && favorites.Length > 0;
        if (favorites.Length == 0) Line("这一年还没有收藏的心笺。");
        foreach (var note in favorites)
        {
            Line($"{note.Day:M月d日}   ·   {note.Title}", 18, true);
            foreach (var part in note.Parts())
            {
                if (part.text.Length != 0) Line(part.text);
                if (part.image == null) continue;
                try
                {
                    var source = ReadImage(Db.Picture(part.image), print ? 1024 : 640);
                    var image = new Image { Source = source, MaxWidth = 410, MaxHeight = 265, Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Left };
                    doc.Blocks.Add(new BlockUIContainer(image) { Margin = new Thickness(0, 5, 0, 8) });
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException ||
                    e is NotSupportedException || e is FormatException || e is System.Runtime.InteropServices.COMException)
                { Line("此处图片暂时无法读取", 12); }
            }
        }
        return doc;
    }
}
