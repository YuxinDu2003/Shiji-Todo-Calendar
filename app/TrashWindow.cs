using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using static Shiji.Ui;

namespace Shiji;

partial class Home
{
    DateTime lastMaintenance;
    void MaintainTrash()
    {
        lastMaintenance = today;
        try { Db.Maintain(today, Opt.TrashDays); }
        catch (Exception e) { Error(e); }
    }

    static string SizeText(long bytes)
    {
        var units = new[] { "B", "KB", "MB", "GB", "TB" };
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
        return size.ToString("0.#") + " " + units[unit];
    }

    void Trash()
    {
        var w = Dialog(this, "拾记    ·    回收站", 725, 640);
        w.MinWidth = Math.Min(480, w.MaxWidth);
        w.MinHeight = Math.Min(400, w.MaxHeight);
        var list = Col();
        ILookup<Todo, Memo> removedByTask = null;
        var pane = Scroll(list);
        var total = FullText("", 14, Green);
        var hint = FullText("按移入回收站的日期计算，到期后自动清理。彻底删除无法撤销，已有备份单独保留。", 13, Muted);
        Button clear = null;
        clear = Btn("清空回收站", ClearAll, Clear, "#A05B48");
        int[] choices = { 7, 30, 90, -1 };
        var policy = OptionsBar(new[] { "7 天", "30 天", "90 天", "永久保留" },
            i => Opt.TrashDays == choices[i], ChangePolicy, out _);
        policy.Width = 310;

        void ChangePolicy(int index)
        {
            int days = choices[index], old = Opt.TrashDays;
            if (days == old) return;
            var expired = Db.Expired(DateTime.Today, days);
            if (expired.Length > 0 && !Ask(w, $"改为保留 {days} 天后，已有 {expired.Length} 项到期，将立即彻底删除这些记录和关联心笺、草稿。此操作无法撤销。继续吗？")) return;
            Opt.TrashDays = days;
            try { SaveOptions(); }
            catch { Opt.TrashDays = old; throw; }
            Delete(expired);
        }
        void Delete(TrashItem[] entries)
        {
            try { Db.Purge(entries); }
            finally { Draw(); widget?.Draw(); Render(); }
        }
        void ClearAll()
        {
            var entries = Db.TrashItems;
            if (entries.Length == 0 || !Ask(w, $"确认清空回收站中的全部 {entries.Length} 项吗？关联心笺、草稿和专注记录也会一并清理。")) return;
            if (Ask(w, "清空后无法撤销，也无法从回收站恢复。确定要彻底删除全部内容吗？")) Delete(entries);
        }
        void Restore(TrashItem item)
        {
            var parent = item.Note?.Task;
            if (parent != null && Db.RemovedTasks.Contains(parent))
            {
                if (!Ask(w, "关联的待办也在回收站。一起恢复？")) return;
                Db.Mark("t", parent.Id, false);
            }
            Db.Mark(item.Kind, item.Id, false);
            RefreshData(); Render();
        }
        void Entry(TrashItem item)
        {
            var task = item.Task;
            var note = item.Note;
            string title = task != null ? $"待办    {task.Day:yyyy.MM.dd}    {task.Title}" :
                $"心笺    {note.Day:yyyy.MM.dd}    {note.Title}";
            int related = task == null ? 0 : task.Notes.Count + removedByTask[task].Count();
            var body = Col(FullText(title, 15, Ink, true));
            if (task != null && related > 0)
                body.Children.Add(Txt($"关联 {related} 则心笺", 13, Muted).Space(0, 3));
            if (note != null)
            {
                var excerpt = note.Body.Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (note.Images.Length > 0) excerpt = $"图片 {note.Images.Length} 张    " + excerpt;
                if (excerpt != "") body.Children.Add(Txt(excerpt, 13, Muted).Space(0, 3));
            }
            int? left = item.Remaining(DateTime.Today, Opt.TrashDays);
            string status = !left.HasValue ? "永久保留" : left == 0 ? "已到期，待清理" : $"剩余 {left} 天";
            body.Children.Add(FullText($"{item.Deleted:yyyy.MM.dd} 移入    ·    {status}", 13,
                left <= 3 ? "#A05B48" : Muted).Space(0, 4));
            var remove = Btn("彻底删除", () =>
            {
                string detail = task != null ? $"同时删除关联的 {related} 则心笺、草稿和专注记录。" : "同时删除该心笺的编辑草稿。";
                string summary = title.Length > 130 ? title.Substring(0, 130) + "…" : title;
                if (Ask(w, $"彻底删除这条记录吗？\n\n{summary}\n\n{detail}此操作无法撤销。")) Delete(new[] { item });
            }, Clear, "#A05B48", 13);
            var buttons = Row(Btn("恢复", () => Restore(item), Tint, Green, 13), remove.Space(3));
            list.Children.Add(Box(Docked(body, (Dock.Right, buttons)), White, 13).Space(0, 4));
        }
        void Render()
        {
            list.Children.Clear();
            var size = Db.TrashSize();
            total.Text = $"共 {Db.TrashItems.Length} 项    ·    {size.photos} 张图片    ·    约 {SizeText(size.bytes)}";
            total.ToolTip = "按文字、样式和去重后的图片估算。共享图片、已有备份和数据库预留空间可能影响实际释放量。";
            clear.IsEnabled = Db.TrashItems.Length > 0;
            clear.Opacity = clear.IsEnabled ? 1 : .45;
            removedByTask = Db.RemovedNotes.Where(n => n.Task != null).ToLookup(n => n.Task);
            var entries = Db.TrashItems;
            int index = 0;
            void More()
            {
                int end = Math.Min(index + 60, entries.Length);
                for (; index < end; index++) Entry(entries[index]);
                if (index < entries.Length)
                    list.Children.Add(Btn("查看更多", () => { list.Children.RemoveAt(list.Children.Count - 1); More(); }, Tint));
            }
            More();
            if (!clear.IsEnabled) list.Children.Add(Txt("回收站是空的。", 15, Muted).Space(5, 24));
        }
        Render();
        var head = Col(Docked(Txt("回收站", 23, Ink, true), (Dock.Right, clear)),
            total.Space(0, 9), Docked(Txt("保留期限", 14), (Dock.Right, policy)), hint.Space(0, 10), Rule());
        w.Content = Docked(pane, (Dock.Top, head)).Space(22, 16);
        ProtectedDialog(w);
    }
}
