using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    static Brush Highlight => B(Season == 4 ? "#735B29" : "#F1D996");
    // Persist only numeric ranges. No arbitrary XAML from imported backups.
    class Formatting
    {
        readonly List<int[]> runs = new();
        readonly Dictionary<int, int> widths = new();
        public Formatting(string data)
        {
            foreach (var raw in data.Split(';'))
            {
                var p = raw.Split(',');
                if (p.Length != 4) continue;
                var n = new int[4];
                if (!Enumerable.Range(0, 4).All(i => int.TryParse(p[i], out n[i]))) continue;
                if (n[0] < 0) continue;
                if (n[1] == -1) widths[n[0]] = Math.Max(80, Math.Min(560, n[2]));
                else if (n[1] > 0 && n[1] <= int.MaxValue - n[0] && n[2] >= 11 && n[2] <= 36) runs.Add(n);
            }
        }
        public int Width(int i) => widths.TryGetValue(i, out int width) ? width : 0;
        public IEnumerable<Run> Text(string text, int offset)
        {
            int end = offset + text.Length;
            foreach (var n in runs)
            {
                int from = Math.Max(offset, n[0]), to = Math.Min(n[0] + n[1], end);
                if (to <= from) continue;
                if (from > offset) yield return new Run(text.Substring(offset - (end - text.Length), from - offset));
                var run = new Run(text.Substring(from - (end - text.Length), to - from)) { FontSize = n[2] };
                if ((n[3] & 1) != 0) run.FontWeight = FontWeights.Bold;
                if ((n[3] & 2) != 0) run.Background = Highlight;
                yield return run;
                offset = to;
            }
            if (end > offset) yield return new Run(text.Substring(text.Length - (end - offset)));
        }
    }
    static StackPanel FormatBar(RichTextBox input)
    {
        void Apply(DependencyProperty prop, object value)
        {
            input.Selection.ApplyPropertyValue(prop, value);
            input.Focus();
        }
        var size = Choice(new[] { "小字", "正文", "大字", "标题" }, 1, 95);
        size.SelectionChanged += (_, _) => { if (size.SelectedIndex >= 0) Apply(TextElement.FontSizeProperty, (double)new[] { 13, 16, 19, 24 }[size.SelectedIndex]); };
        return Row(size, Btn("加粗", () => EditingCommands.ToggleBold.Execute(null, input)), Btn("高亮", () => Apply(TextElement.BackgroundProperty,
            Equals(input.Selection.GetPropertyValue(TextElement.BackgroundProperty), Highlight) ? Brushes.Transparent : Highlight)),
            Btn("引用", () => { input.Selection.Text = "「" + input.Selection.Text + "」"; input.Focus(); }), Txt("图片右键调整大小", 12, Muted).Space(6));
    }
}
