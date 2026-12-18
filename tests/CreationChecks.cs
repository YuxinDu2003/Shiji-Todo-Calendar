using System;
using System.IO;
using System.Linq;
using Shiji;

static class CreationChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var s = new Store(Path.Combine(root, "待办创建时间"));
        var day = new DateTime(2024, 2, 29);
        var before = DateTimeOffset.Now;
        var id = s.Plan(0, "读书", day, "学习", 1, 1, 0, "", day.AddDays(3), 0, null);
        var after = DateTimeOffset.Now;
        s = new Store(s.Root);
        var initial = s.Items.Single();
        check(initial.CreatedAt >= before && initial.CreatedAt <= after &&
            initial.CreationTime.Length == 5 && initial.Alarm == "" && !s.Reminders(day.AddHours(23)).Any(),
            "首次保存记录本地时分，与计划日期和提醒无关");

        // Use a distinct wall clock and offset to expose accidental rewriting or conversion.
        using (var db = new Sql(s.Database))
            db.Run("UPDATE tasks SET createdAt=? WHERE id=?", "2023-12-31T22:36:12.1234567+08:00", id);
        s.Reload();
        var created = s.Items.Single().CreatedAt.Value;
        bool Same() => s.Items.Single(t => t.Id == id).CreatedAt.Value.EqualsExact(created);
        check(s.Items.Single().CreationTime == "22:36" && s.Items.Single().CreationHint == "创建于 2023.12.31 22:36",
            "换时区读取仍显示创建时的本地时间");
        s.Plan(id, "读一章", day, "学习", 1, 1, 0, "15:30", day.AddDays(3), 0, null);
        s.Reload();
        check(Same() && s.Items.Single().Alarm == "15:30" && s.Items.Single().Tag == "学习" &&
            s.Items.Single().Due == "2024-03-03" && s.Reminders(day.AddHours(16)).Length == 1,
            "修改提醒不改变创建时间，保留标签与截止日期");
        s.Toggle(id); s.Reload();
        check(Same() && s.Undo() && Same() && s.Move(id, day.AddDays(-1)) && s.Undo() && Same(),
            "勾选、改期与撤销保留创建时刻");
        check(s.Carry(new[] { id }, day.AddDays(1), day.AddDays(1)) == 1 && Same() &&
            s.Items.Single().Alarm == "15:30", "顺延保留创建时刻和提醒");
        s.DeleteTask(id); s.Reload();
        s.Mark("t", id, false); s.Reload();
        check(Same(), "回收站恢复保留创建时刻");
        var archive = Path.Combine(root, "创建时刻.zip");
        File.WriteAllText(s.Settings, "{\"Layout\":2}");
        var opt = Options.Load(s.Settings);
        check(!opt.HideCreationTime && !opt.ExpandTaskDetails, "旧设置默认显示创建时间并收起标签与截止日期");
        opt.HideCreationTime = true;
        opt.ExpandTaskDetails = true;
        opt.Save(s.Settings);
        s.Export(archive);
        s = new Store(Path.Combine(root, "创建时间迁移"));
        s.Restore(archive);
        var loaded = Options.Load(s.Settings);
        check(loaded.HideCreationTime && loaded.ExpandTaskDetails && Same(), "完整备份恢复两个偏好和创建时刻");
        var repeated = s.Plan(0, "每周读书", day, "", 0, 0, 0, "", null, 2, null);
        s.Reload();
        var stamp = s.Items.Single(t => t.Id == repeated).CreatedAt;
        s.Populate(day.AddMonths(4));
        check(stamp.HasValue && s.Items.Count(t => t.Series > 0) > 5 &&
            s.Items.Where(t => t.Series > 0).All(t => t.CreatedAt == stamp),
            "翻到未打开的月份时重复项沿用原始创建时间");

        var previous = new Store(Path.Combine(root, "旧版无创建时间"));
        var oldId = previous.Plan(0, "旧任务", day, "旧标签", 2, 0, 0, "08:00", null, 1, null);
        using (var db = new Sql(previous.Database))
        {
            db.Run("ALTER TABLE tasks DROP COLUMN createdAt");
            db.Run("ALTER TABLE rules DROP COLUMN createdAt");
        }
        previous = new Store(previous.Root);
        previous.Populate(day.AddMonths(2));
        previous.Plan(oldId, "旧任务编辑", day, "旧标签", 2, 0, 0, "08:00", null, 0, null);
        previous.Reload();
        check(previous.Items.All(t => t.CreationTime == "" && t.Alarm == "08:00") &&
            Directory.GetFiles(previous.Backups, "before-1.6.0-*.db").Length == 1,
            "升级前留备份，旧任务不补造创建时刻，不影响已有提醒");
        var newId = previous.SaveTask(0, "刚刚添加", day);
        previous = new Store(previous.Root);
        check(previous.Items.Single(t => t.Id == newId).CreatedAt.HasValue &&
            Directory.GetFiles(previous.Backups, "before-1.6.0-*.db").Length == 1, "升级后新增待办正常计时且重启不重复升级");
    }
}
