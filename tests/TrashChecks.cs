using System;
using System.IO;
using System.Linq;
using Shiji;

static class TrashChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var now = DateTime.Today;
        var old = new Store(Path.Combine(root, "旧回收站"));
        var id = old.SaveTask(0, "旧日记录", now.AddYears(-3));
        using (var db = new Sql(old.Database))
        {
            db.Run("DROP TABLE flags");
            db.Run("CREATE TABLE flags(kind TEXT,ref INTEGER,removed INTEGER DEFAULT 0,star INTEGER DEFAULT 0,PRIMARY KEY(kind,ref))");
            db.Run("INSERT INTO flags VALUES('t',?,1,0)", id);
        }
        old = new Store(old.Root);
        check(old.TrashItems.Single().Deleted == now && Directory.GetFiles(old.Backups, "before-1.5-*.db").Length == 1,
            "旧回收站升级先留备份，按升级日起算");
        File.WriteAllText(old.Settings, "{\"Widget\":true}");
        check(Options.Load(old.Settings).TrashDays == 30 && new Options().TrashDays == 30, "全新安装及旧设置默认保留 30 天");
        foreach (int retention in new[] { 7, 30, 90, -1 })
        {
            new Options { TrashDays = retention }.Save(old.Settings);
            if (Options.Load(old.Settings).TrashDays != retention) throw new Exception("保留期限保存错误");
            if (retention > 0 && (old.Expired(now.AddDays(retention - 1), retention).Any() ||
                old.Expired(now.AddDays(retention), retention).Length != 1)) throw new Exception("清理边界有误");
        }
        check(old.TrashItems[0].Remaining(now.AddDays(27), 30) == 3 && old.Maintain(now.AddYears(2), -1) == 0 &&
            !old.Expired(now.AddYears(2), 0).Any(), "四种期限可持久化，按自然日到期，永久保留及无效期限不自动清理");
        var stale = old.TrashItems[0];
        old.Mark("t", id, false);
        try { old.Purge(new[] { stale }); throw new Exception("不应删除已恢复的记录"); }
        catch (InvalidOperationException) { }
        old.Reload();
        check(old.Items.Single().Id == id && !old.TrashItems.Any(), "过期窗口不能彻底删除已经恢复的待办");
        old.DeleteTask(id); old.Reload();
        check(old.TrashItems.Single().Deleted == now && old.Undo() && !old.TrashItems.Any(), "再次移入重新计时，撤销后移出清理范围");

        var store = new Store(Path.Combine(root, "混合图文清理"));
        string Photo()
        {
            string name = Guid.NewGuid().ToString("N") + ".png";
            File.WriteAllBytes(store.Picture(name), new byte[1024]);
            return name;
        }
        string shared = Photo(), unique = Photo(), draftOnly = Photo(), liveDraft = Photo(), untouched = Photo();
        long task = store.SaveTask(0, "待清理", now);
        long keep = store.SaveTask(0, "保留", now);
        store.SaveNote(0, task, "任务甲", new[] { shared, unique }, style: "test");
        store.SaveNote(0, task, "任务乙", new[] { shared, liveDraft });
        store.SaveNote(0, 0, "当天", new[] { shared }, day: now);
        store.Reload();
        var first = store.Notes.Single(n => n.Body == "任务甲");
        var daily = store.DayNotes[now].Single();
        string edit = Store.DraftKey(task, null, first.Id), fresh = Store.DraftKey(task, null, 0);
        string live = Store.DraftKey(keep, null, 0), dayEdit = Store.DraftKey(0, now, daily.Id);
        void Draft(string key, string file) => store.Draft(key, new Memo
            { Body = "草稿", Images = new[] { file }, Positions = new[] { 0 }, Style = "style" });
        Draft(edit, unique); Draft(fresh, draftOnly); Draft(live, liveDraft); Draft(dayEdit, shared);
        store.Mark(first.Kind, first.Id, true, true);
        store.DeleteMemo(first); store.DeleteTask(task); store.Reload();
        var stats = store.TrashSize();
        check(stats.photos == 4 && stats.bytes > 4096 && stats.bytes < 4200 && store.TrashItems.Length == 2,
            "空间统计包含关联心笺和草稿，对重复图片和独立删除的心笺去重");
        using (var db = new Sql(store.Database))
            db.Run("CREATE TRIGGER fail_delete BEFORE DELETE ON tasks BEGIN SELECT RAISE(ABORT,'fail'); END");
        try { store.Purge(store.TrashItems); throw new Exception("应触发清理失败"); } catch (IOException) { }
        using (var db = new Sql(store.Database)) db.Run("DROP TRIGGER fail_delete");
        store.Reload();
        check(store.TrashItems.Length == 2 && store.ReadDraft(fresh) != null && File.Exists(store.Picture(unique)) &&
            store.RemovedNotes.Single().Star, "清空中途出错时数据库回滚，图片仍然可用");
        store.Purge(store.TrashItems.Where(x => x.Task != null));
        check(!store.TrashItems.Any() && !store.Undo() && store.ReadDraft(edit) == null && store.ReadDraft(fresh) == null &&
            !File.Exists(store.Picture(unique)) && !File.Exists(store.Picture(draftOnly)) && File.Exists(store.Picture(untouched)),
            "彻底删除待办同时清理关联记录及独占图片，保留无关文件并清空撤销历史");
        check(store.Items.Single().Id == keep && store.Notes.Single().JournalDay == now &&
            File.Exists(store.Picture(shared)) && File.Exists(store.Picture(liveDraft)) && store.ReadDraft(live) != null,
            "其他心笺和草稿仍引用的图片不能被清理");
        store.DeleteMemo(store.DayNotes[now].Single()); store.Reload();
        store.Purge(store.TrashItems);
        check(!store.DayNotes.Any() && !File.Exists(store.Picture(shared)) && store.ReadDraft(dayEdit) == null &&
            store.TrashSize() == (0L, 0), "最后一条引用清理后再删除图片，当日心笺编辑草稿同步清理");
        using (var db = new Sql(store.Database))
            check(!db.Run("SELECT 1 FROM flags").Any() && db.Run("SELECT key FROM styles").Single()[0] == "q" + live &&
                !db.Run("PRAGMA foreign_key_check").Any(), "清理收藏、样式和关联标识，不影响其他草稿格式");
        store.SaveNote(0, keep, "独立清理", Array.Empty<string>());
        store.Reload();
        store.DeleteMemo(store.Notes.Single()); store.Reload();
        store.Purge(store.TrashItems);
        check(store.Items.Single().Id == keep && !store.Notes.Any(), "单独彻底删除心笺不删除所属待办");

        store = new Store(Path.Combine(root, "到期清理"));
        var image = Photo();
        var older = store.SaveTask(0, "旧", now);
        var newer = store.SaveTask(0, "新", now);
        store.SaveNote(0, older, "照片", new[] { image });
        store.DeleteTask(older); store.DeleteTask(newer);
        using (var db = new Sql(store.Database))
            db.Run("UPDATE flags SET removedOn=? WHERE ref=?", now.AddDays(-30).ToString("yyyy-MM-dd"), older);
        store = new Store(store.Root);
        check(store.Maintain(now, 30) == 1 && store.Maintain(now, 30) == 0 && store.TrashItems.Single().Id == newer &&
            !File.Exists(store.Picture(image)), "日常维护只清理已到期记录，多次运行结果一致");
        string backupFile = Directory.GetFiles(store.Backups, "daily-*.db").Single();
        var saved = Path.Combine(store.Backups, "db-images", image);
        store.Restore(backupFile);
        check(store.TrashItems.Length == 2 && File.Exists(store.Picture(image)) &&
            store.TrashItems.Last().Deleted == now.AddDays(-30), "清理后可从原有日备份恢复图文和删除日期");
        store.Maintain(now, 30);
        for (int i = 1; i <= 30; i++) store.Daily(now.AddDays(i));
        check(!File.Exists(saved), "最后一份依赖图片的数据库备份轮换后释放图片");
        var full = Path.Combine(root, "回收站.zip");
        new Options { TrashDays = -1 }.Save(store.Settings);
        var restored = new Store(Path.Combine(root, "回收站还原"));
        store.Export(full); restored.Restore(full);
        check(restored.TrashItems.Single().Id == newer && Options.Load(restored.Settings).TrashDays == -1,
            "完整备份还原回收站及永久保留偏好");

        var repeat = new Store(Path.Combine(root, "清理重复项"));
        var day = new DateTime(2024, 5, 1);
        var start = repeat.Plan(0, "每天", day, "", 0, 0, 0, "", null, 1, day.AddDays(4));
        repeat.Reload();
        repeat.DeleteTask(repeat.Items[2].Id); repeat.Reload(); repeat.Purge(repeat.TrashItems);
        repeat = new Store(repeat.Root); repeat.Populate(day);
        check(repeat.Items.Count == 4 && repeat.Items.All(t => t.Day != day.AddDays(2)) &&
            repeat.Yearbook(2024, day.AddDays(10)).Total == 4, "永久删除的重复待办不会在翻月、重启和年册中复活");
        repeat.Plan(start, "调整", day, "", 0, 0, 0, "", null, 1, day.AddDays(5), replaceFuture: true);
        repeat.Reload();
        check(repeat.Items.Count == 5 && !repeat.Items.Any(t => t.Day == day.AddDays(2)),
            "重排后续重复时保留已永久删除的日期");
        repeat.StopRule(repeat.Items.First().Series, day);
        repeat.Reload();
        check(repeat.TrashItems.Length == 4 && repeat.TrashItems.All(t => t.Deleted == now),
            "停止重复时移入回收站的待办也记录移入日期");
    }
}
