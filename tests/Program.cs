using Shiji;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

var root = Path.Combine(Path.GetTempPath(), "拾记测试-" + Guid.NewGuid());
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
try
{
    var s = new Store(root);
    File.WriteAllText(s.Settings, "{\"Alpha\":0.72,\"Month\":true,\"Widget\":true,\"W\":595}");
    var legacyOptions = Options.Load(s.Settings);
    Check(legacyOptions.Alpha == .54 && legacyOptions.W == 595 && legacyOptions.Month, "旧版默认底色升级、窗口尺寸保留");
    File.WriteAllText(s.Settings, "{\"Alpha\":0.37}");
    Check(Options.Load(s.Settings).Alpha == .37, "保留自定义透明度");
    var opt = new Options { Month = true, Widget = true, W = 701, Layout = 2 };
    opt.Save(s.Settings); opt.Save(s.Settings);
    Check(Options.Load(s.Settings).Layout == 2, "记忆单独待办视图");
    var date = new DateTime(2024, 2, 29);
    Check(Todo.FocusDuration(0) == "00:00:00" && Todo.FocusDuration(1500) == "00:25:00" &&
        new Todo { Seconds = 25 * 3600 + 123 }.Details.Contains("专注 25:02:03"), "专注总时长超过一天仍显示累计小时数");
    var light = new Options { Theme = 2 };
    Check(light.ThemeAt(date.AddHours(6).AddSeconds(-1)) == 4 &&
        light.ThemeAt(date.AddHours(6)) == 2 && light.ThemeAt(date.AddHours(18).AddSeconds(-1)) == 2 &&
        light.ThemeAt(date.AddHours(18)) == 4 && light.ThemeAt(date) == 4,
        "跟随时间以本地 06:00 和 18:00 为界");
    light.LightMode = 1;
    Check(Enumerable.Range(0, 24).All(h => light.ThemeAt(date.AddHours(h)) == 2), "始终白天保留原配色");
    light.LightMode = 2;
    Check(Enumerable.Range(0, 24).All(h => light.ThemeAt(date.AddHours(h)) == 4), "始终夜晚不随时间切换");
    light.Theme = 5; light.LightMode = 0;
    Check(Enumerable.Range(1, 12).Select(m => light.ThemeAt(new DateTime(2025, m, 1, 12, 0, 0)))
        .SequenceEqual(new[] { 3, 3, 0, 0, 0, 1, 1, 1, 2, 2, 2, 3 }) &&
        light.ThemeAt(date.AddHours(19)) == 4, "白天自动四季和夜间月色互相独立");
    Check(legacyOptions.LightMode == 0 && !legacyOptions.QuietBloom && legacyOptions.ThemeAt(date) == 4,
        "旧设置默认自动昼夜并开启动效");
    var flower = new Store(Path.Combine(root, "时光花园"));
    DayProgress GardenDay() => new DayProgress(flower.Items.Where(t => t.Day == date));
    Check(!GardenDay().Complete, "空白日期不盖章");
    flower.Plan(0, "不参与", date, "", 0, 0, 4, "", null, 0, null);
    flower.Reload();
    Check(!GardenDay().Complete && GardenDay().Total == 0, "只有取消事项的日期不盖章");
    long seed = flower.Plan(0, "读书", date, "", 0, 0, 0, "", null, 0, null);
    long bud = flower.Plan(0, "写字", date, "", 0, 0, 2, "", null, 0, null);
    flower.Reload();
    Check(!GardenDay().Complete && GardenDay().Total == 2 && GardenDay().Done == 1 &&
        !light.TryBloom(date, date, GardenDay()), "部分完成不播放也不占用当日动效");
    flower.Toggle(seed); flower.Reload();
    Check(GardenDay().Complete && !light.TryBloom(date, date.AddDays(1), GardenDay()) &&
        !light.TryBloom(date, date.AddDays(-1), GardenDay()), "过去或未来日期可有花与印章但不播放当日动画");
    light.QuietBloom = true;
    Check(!light.TryBloom(date, date, GardenDay()) && GardenDay().Complete, "关闭动画保留印章与花园");
    light.QuietBloom = false;
    Check(light.TryBloom(date, date.AddHours(6), GardenDay()) && !light.TryBloom(date, date.AddHours(18), GardenDay()),
        "同日切换昼夜或多个窗口只庆祝一次");
    light.LightMode = 2;
    light.Save(flower.Settings);
    flower.Toggle(seed); flower.Reload();
    Check(!GardenDay().Complete, "撤销完成时收起印章与花朵");
    flower.Toggle(seed);
    flower = new Store(flower.Root);
    light = Options.Load(flower.Settings);
    Check(GardenDay().Complete && light.LightMode == 2 && light.Theme == 5 && !light.TryBloom(date, date, GardenDay()),
        "重启和重新勾选不会重播，保留固定夜晚和白天主题");
    flower.DeleteTask(bud); flower.DeleteTask(seed); flower.Reload();
    Check(!GardenDay().Complete, "回收站中的事项不计入圆满日");
    flower.Mark("t", seed, false);
    flower.Reload();
    Check(GardenDay().Complete && light.TryBloom(date.AddDays(1), date.AddDays(1), GardenDay()),
        "恢复后重新计算历史花园，跨月新一天可再次播放");
    light.QuietBloom = true; light.Save(flower.Settings);
    var gardenBackup = Path.Combine(root, "花园.zip");
    flower.Export(gardenBackup);
    var newGarden = new Store(Path.Combine(root, "恢复花园"));
    newGarden.Restore(gardenBackup);
    var restoredBloom = Options.Load(newGarden.Settings);
    Check(new DayProgress(newGarden.Items).Complete && restoredBloom.LastBloom == "2024-03-01" &&
        restoredBloom.QuietBloom && restoredBloom.LightMode == 2, "完整备份保留圆满日期、主题和动画偏好");
    var t = s.SaveTask(0, "今天的 '测试' 🌿", date);
    var file = Guid.NewGuid().ToString("N") + ".png";
    File.WriteAllText(s.Picture(file), "image");
    s.SaveNote(0, t, "第一则\n换行", new[] { file });
    s.Toggle(t);
    s.SaveNote(0, t, "第二则", Array.Empty<string>());
    s.Reload();
    var at = s.Notes.First().At;
    Check(s.Items.Single().Title.EndsWith("🌿") && s.Items.Single().Done && s.Notes.Count() == 2, "中文路径、Unicode、完成后追加");
    s.SaveTask(t, "新的任务", date.AddDays(1));
    s.SaveNote(s.Notes.First().Id, t, "更新", Array.Empty<string>());
    s = new Store(root);
    Check(s.Notes.First().At == at && s.Notes.First().Body == "更新" && s.Notes.All(n => n.Task.Day.Month == 3), "改期、编辑保留时间和关联");
    for (int i = 0; i < 33; i++) s.Daily(date.AddDays(i));
    var daily = Directory.GetFiles(s.Backups, "*.db");
    Check(daily.Length == 30, "备份轮换");
    var zip = Path.Combine(root, "完整.zip");
    s.Export(zip);
    s.DeleteTask(t); s.Reload();
    Check(!s.Items.Any() && !s.Notes.Any(), "关联删除");
    s.Restore(daily.Last());
    Check(s.Notes.Count() == 2, "数据库恢复");
    File.Delete(s.Picture(file));
    s.Restore(zip);
    Check(File.ReadAllText(s.Picture(file)) == "image" && s.Notes.Count() == 2 && Options.Load(s.Settings).W == 701, "图文和设置恢复");
    var moved = new Store(Path.Combine(root, "新 目录"));
    moved.Restore(zip);
    Check(moved.Items.Single().Notes.Count == 2 && File.Exists(moved.Picture(file)), "独立目录迁移");
    var broken = Path.Combine(root, "broken.zip");
    File.Copy(zip, broken);
    using (var z = ZipFile.Open(broken, ZipArchiveMode.Update)) z.GetEntry("images/" + file).Delete();
    bool missing = false;
    try { s.Restore(broken); } catch (IOException) { missing = true; }
    Check(missing && File.Exists(s.Picture(file)) && new Store(root).Notes.Count() == 2, "缺图恢复回退");
    s.Toggle(t);
    s.Reload();
    Check(!s.Items.Single().Done, "撤销完成");
    using (var z = ZipFile.Open(zip, ZipArchiveMode.Update)) z.CreateEntry("../bad");
    bool rejected = false;
    try { s.Restore(zip); } catch (InvalidDataException) { rejected = true; }
    Check(rejected && new Store(root).Notes.Count() == 2, "拒绝非法路径并保留现有数据");
    var old = new Store(Path.Combine(root, "旧版升级"));
    var oldId = old.SaveTask(0, "旧版", date);
    var file2 = Guid.NewGuid().ToString("N") + ".png";
    var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/aZkAAAAASUVORK5CYII=");
    File.WriteAllBytes(old.Picture(file), png);
    File.WriteAllBytes(old.Picture(file2), png);
    using (var db = new Sql(old.Database))
        db.Run("INSERT INTO notes(task,at,body,images) VALUES(?,?,?,?)", oldId, DateTime.Now.ToString("O"), "原文", file);
    old.Reload();
    var original = old.Notes.Single();
    Check(original.Parts().First() == ("原文", file), "原始旧库无须迁移即可查看");
    var leading = "开头 🌿\n";
    var middle = "中间\n下一行";
    var text = leading + middle + "末尾";
    old.SaveNote(0, oldId, text, new[] { file2, file }, new[] { leading.Length, leading.Length + middle.Length });
    old = new Store(old.Root);
    var mixed = old.Notes.First(n => n.Id != original.Id);
    Check(mixed.Parts().SequenceEqual(new[] { (leading, file2), (middle, file), ("末尾", (string)null) }) &&
          old.Notes.Single(n => n.Id == original.Id).Body == "原文", "图文交错、换行和 emoji 持久化");
    old.SaveNote(mixed.Id, oldId, text, new[] { file, file2 }, new[] { 0, 0 });
    old.Reload();
    old.Export(zip);
    moved.Restore(zip);
    var restored = moved.Notes.Single(n => n.Id == mixed.Id);
    Check(restored.Parts().SequenceEqual(new[] { ("", file), ("", file2), (text, (string)null) }) &&
        File.ReadAllBytes(moved.Picture(file2)).SequenceEqual(png), "连续插图、改序和备份还原");
    bool invalid = false;
    try { old.SaveNote(mixed.Id, oldId, text, new[] { file, file2 }, new[] { 4, 1 }); }
    catch (InvalidDataException) { invalid = true; }
    Check(invalid && new Store(old.Root).Notes.Count() == 2, "拒绝异常图片位置");
    var diary = new Store(Path.Combine(root, "无待办的一天"));
    File.WriteAllBytes(diary.Picture(file), png);
    diary.SaveNote(0, 0, "早晚", new[] { file }, new[] { 1 }, date);
    diary.SaveNote(0, 0, "夜晚", Array.Empty<string>(), day: date);
    diary.Reload();
    var first = diary.DayNotes[date].Last();
    Check(!diary.Items.Any() && diary.DayNotes[date].Count() == 2 && first.Task == null &&
        first.Parts().First() == ("早", file), "无待办日期可独立写多则图文");
    diary.SaveNote(first.Id, 0, "晨昏", new[] { file }, new[] { 1 }, date);
    var tid = diary.SaveTask(0, "同一天", date);
    diary.SaveNote(0, tid, "任务心笺", Array.Empty<string>());
    diary.Reload();
    Check(diary.DayNotes[date].Last().At == first.At && diary.Notes.Count() == 3 &&
        diary.Notes.Single(n => n.Task != null).Day == DateTime.Today, "当日归档和任务时间线独立");
    diary.DeleteMemo(diary.DayNotes[date].First());
    diary.DeleteTask(tid);
    diary.Reload();
    Check(diary.Notes.Single().Body == "晨昏" && diary.Notes.Single().Day == date, "删除任务不影响当天记录");
    diary.Export(zip);
    moved.Restore(zip);
    Check(moved.DayNotes[date].Single().Positions.Single() == 1 &&
        File.ReadAllBytes(moved.Picture(file)).SequenceEqual(png), "当日心笺图文跨目录恢复");
    var plan = new Store(Path.Combine(root, "时间管理"));
    var begin = new DateTime(2024, 1, 31);
    var cycleEnd = new DateTime(2024, 4, 30);
    long monthly = plan.Plan(0, "月底读书", begin, "读书", 3, 2, 0, "08:30", null, 3, cycleEnd);
    foreach (var d in new[] { begin, begin.AddMonths(1), begin.AddMonths(2), cycleEnd, cycleEnd.AddMonths(1), begin }) plan.Populate(d);
    plan.Reload();
    Check(plan.Items.Select(t => t.Day.Day).SequenceEqual(new[] { 31, 29, 31, 30 }) && plan.Items.All(t => t.Cycle == 3 && t.Color == 3),
        "按原日期每月重复，闰月、截止、跨月去重和标签颜色");
    Check(Store.Dates(begin, 2, begin.AddDays(2), begin.AddDays(18)).SequenceEqual(new[] { begin.AddDays(7), begin.AddDays(14) }), "每周按原星期重复");
    Check(!plan.Reminders(begin.AddHours(8)).Any() && plan.Reminders(begin.AddHours(9)).Single() == "月底读书" &&
        !new Store(plan.Root).Reminders(begin.AddHours(10)).Any(), "提醒按时触发且重启不重复");
    plan.Move(monthly, date);
    plan.Toggle(monthly);
    plan.SaveNote(0, monthly, "只属于本次", Array.Empty<string>());
    plan.Populate(cycleEnd); plan.Populate(begin); plan.Reload();
    Check(plan.Items.Count(t => t.Day == date) == 2 && plan.Items.Count == 4 && plan.Items.Count(t => t.Done) == 1 &&
        plan.Items.Single(t => t.Id == monthly).Notes.Count == 1, "移动、完成当次不影响后续且不重新生成");
    var other = plan.Items.Single(t => t.Id != monthly && t.Day == date);
    plan.Move(monthly, date, other.Id); plan.Reload();
    Check(plan.Items.First().Id == monthly, "同日拖拽排序");
    plan.RecordFocus(other.Id, 72);
    plan.StopRule(other.Series, date);
    plan.Reload();
    Check(plan.Items.Count == 2 && plan.Items.Last().Seconds == 72 && plan.RemovedTasks.Count == 2, "停止重复及专注时长");
    plan.Mark("n", plan.Notes.Single().Id, true, true);
    plan.DeleteTask(monthly); plan.Reload();
    Check(!plan.Notes.Any() && plan.RemovedTasks.Any(t => t.Id == monthly), "回收站隐藏关联心笺");
    plan.Mark("t", monthly, false); plan.Reload();
    Check(plan.Notes.Single().Star, "恢复待办及收藏状态");
    long dailyId = plan.Plan(0, "练习", date, "练习", 2, 0, 1, "", null, 1, date.AddDays(2));
    plan.Reload();
    Check(plan.Items.Count(t => t.Title == "练习") == 3, "每日重复含结束日");
    string draftKey = Store.DraftKey(dailyId, null, 0);
    File.WriteAllBytes(plan.Picture(file), png);
    plan.Draft(draftKey, new Memo { Body = "未完成", Images = new[] { file }, Positions = new[] { 1 } });
    plan.Export(zip);
    moved.Restore(zip);
    Check(moved.ReadDraft(draftKey).Positions.Single() == 1 && File.Exists(moved.Picture(file)), "带图草稿跨目录恢复");
    moved.SaveNote(0, dailyId, "正式记录", new[] { file }, new[] { 1 });
    Check(moved.ReadDraft(draftKey) == null, "保存心笺同时清理草稿");
    var legacy = Path.Combine(root, "1.1.1");
    Directory.CreateDirectory(Path.Combine(legacy, "data"));
    using (var v1 = new Sql(Path.Combine(legacy, "data", "todo.db")))
    {
        v1.Run("CREATE TABLE tasks(id INTEGER PRIMARY KEY,title TEXT,day TEXT,done INTEGER)");
        v1.Run("INSERT INTO tasks VALUES(1,'旧任务','2024-01-31',1)");
    }
    Check(new Store(legacy).Items.Single().State == 2, "旧版待办表升级保留完成状态");
    Check(Directory.GetFiles(Path.Combine(legacy, "backups"), "before-1.2-*.db").Length == 1, "升级前自动保留原库");
    var syncRoot = Path.Combine(root, "窗口共享与重启");
    var shared = new Store(syncRoot);
    var tagged = shared.Plan(0, "实验", date, "科研", 5, 2, 1, "16:20", date.AddDays(3), 2, null);
    shared.Reload();
    var revision = shared.Revision;
    int expanded = 0;
    shared.Expanded += () => expanded++;
    shared.Populate(date.AddMonths(3));
    shared.Populate(date.AddMonths(3));
    Check(expanded == 1 && shared.Revision > revision, "小窗跨月生成只发送一次刷新通知");
    shared.Toggle(tagged);
    shared.Reload();
    var originalTask = shared.Items.Single(x => x.Id == tagged);
    Check(originalTask.Done && originalTask.State == 2, "勾选后同一数据源的月历与列表状态一致");
    shared.Move(tagged, date.AddDays(2));
    shared.Reload();
    Check(!shared.Items.Any(x => x.Id == tagged && x.Day == date) && shared.Items.Single(x => x.Id == tagged).Day == date.AddDays(2), "跨日拖拽旧日移除、新日只有一项");
    File.WriteAllBytes(shared.Picture(file), png);
    File.WriteAllBytes(shared.Cover, png);
    var format = "0,2,19,3;0,-1,220,0";
    shared.SaveNote(0, tagged, "图文", new[] { file }, new[] { 1 }, null, format);
    shared.SaveNote(0, 0, "日记", Array.Empty<string>(), day: date);
    shared.Reload();
    var taskNote = shared.Notes.Single(n => n.Task != null);
    shared.Mark(taskNote.Kind, taskNote.Id, true, true);
    shared.RecordFocus(tagged, 90);
    shared.Draft(draftKey, new Memo { Body = "草稿", Images = new[] { file }, Positions = new[] { 0 }, Style = format });
    new Options { Month = true, Widget = true, Theme = 4, Layout = 1 }.Save(shared.Settings);
    shared = new Store(syncRoot);
    shared.Populate(date);
    shared.Populate(date.AddMonths(3));
    var current = shared.Items.Single(x => x.Id == tagged);
    Check(current.Done && current.Seconds == 90 && current.Tag == "科研" && current.Color == 5 && current.Alarm == "16:20" && current.Due == "2024-03-03", "重启保留进度、专注、标签、截止日和提醒");
    Check(current.Notes.Single().Star && current.Notes.Single().Style == format && !shared.DayNotes[date].Single().Star &&
        shared.ReadDraft(draftKey).Style == format, "同号当日与任务心笺收藏互不覆盖，图文样式和草稿保留");
    shared.Export(zip);
    moved.Populate(date);
    moved.Restore(zip);
    moved.Populate(date);
    moved.Populate(date.AddMonths(3));
    Check(moved.Items.Count == shared.Items.Count && moved.Items.All(x => x.Title == "实验") && moved.Notes.Count() == 2 &&
        moved.Notes.Single(x => x.Star).Style == format && moved.ReadDraft(draftKey).Style == format &&
        File.ReadAllBytes(moved.Cover).SequenceEqual(png) && Options.Load(moved.Settings).Theme == 4,
        "恢复清除旧视图数据，规则无重复，收藏、草稿、背景和设置一致");
    moved.Populate(date.AddMonths(6));
    Check(moved.Items.Any(x => x.Day.Month == 8), "恢复后新月份继续生成重复实例");
    var labelRoot = Path.Combine(root, "标签管理");
    var labels = new Store(labelRoot);
    var cleared = labels.Plan(0, "随记", date, "闲置", 1, 0, 0, "", null, 0, null);
    labels.Plan(cleared, "随记", date, "", 0, 0, 0, "", null, 0, null);
    labels.Reload();
    Check(labels.Items.Single().Tag == "" && labels.Tags.ContainsKey("闲置"), "单条清除保留可复用的标签");
    labels.DeleteTag("闲置");
    labels = new Store(labelRoot);
    Check(labels.Tags.Count == 0 && labels.Items.Single().Id == cleared, "删除闲置标签后重启不再出现在列表中");
    const string typo = "错'签🌱";
    var seriesTask = labels.Plan(0, "读书", date, typo, 4, 1, 2, "", null, 2, null);
    var inBin = labels.Plan(0, "摘录", date, typo, 4, 0, 0, "", null, 0, null);
    var otherTask = labels.Plan(0, "散步", date, "生活", 3, 0, 0, "", null, 0, null);
    labels.DeleteTask(inBin);
    File.WriteAllBytes(labels.Picture(file), png);
    labels.SaveNote(0, seriesTask, "图文", new[] { file }, new[] { 1 });
    labels.RenameTag(typo, " 阅读 ");
    labels.Populate(date.AddMonths(4));
    Check(!labels.Tags.ContainsKey(typo) && labels.Tags["阅读"] == 4 && labels.RemovedTasks.Single().Tag == "阅读" &&
        labels.Items.Any(t => t.Title == "读书" && t.Day.Month == 6) &&
        labels.Items.Where(t => t.Title == "读书").All(t => t.Tag == "阅读" && t.Color == 4),
        "重命名保留颜色，同步回收站和以后月份的重复待办");
    foreach (var invalidName in new[] { "  ", " 生活 " })
    {
        try { labels.RenameTag("阅读", invalidName); throw new Exception("不应接受空名或重名"); }
        catch (ArgumentException) { }
    }
    labels = new Store(labelRoot);
    Check(labels.Tags.Count == 2 && labels.Tags["阅读"] == 4 && labels.Tags["生活"] == 3, "拒绝空名和重复标签，原数据不变");
    using (var db = new Sql(labels.Database))
        db.Run("CREATE TRIGGER fail_tag BEFORE UPDATE OF tag ON rules BEGIN SELECT RAISE(ABORT,'test'); END");
    try { labels.DeleteTag("阅读"); throw new Exception("应模拟删除失败"); }
    catch (IOException) { }
    using (var db = new Sql(labels.Database)) db.Run("DROP TRIGGER fail_tag");
    labels.Reload();
    Check(labels.Tags.ContainsKey("阅读") && labels.RemovedTasks.Single().Tag == "阅读" &&
        labels.Items.Single(t => t.Id == seriesTask).Tag == "阅读", "更新重复规则失败时回滚标签及所有待办的更改");
    labels.DeleteTag("阅读");
    Check(!labels.Tags.ContainsKey("阅读") && labels.RemovedTasks.Single().Tag == "", "删除后立即刷新标签列表和回收站");
    labels.Mark("t", inBin, false);
    labels = new Store(labelRoot);
    labels.Populate(date.AddMonths(8));
    var kept = labels.Items.Single(t => t.Id == seriesTask);
    Check(kept.Done && kept.Notes.Single().Body == "图文" && kept.Notes.Single().Images.Single() == file &&
        File.ReadAllBytes(labels.Picture(file)).SequenceEqual(png), "删除标签保留待办进度、心笺和图片");
    Check(labels.Items.Any(t => t.Id == inBin) && labels.Items.Any(t => t.Title == "读书" && t.Day.Month == 10) &&
        labels.Items.Where(t => t.Id != otherTask).All(t => t.Tag == "") &&
        labels.Items.Single(t => t.Id == otherTask).Tag == "生活" && labels.Tags.Single().Key == "生活",
        "恢复、重启和生成新月份不会带回已删除的标签，也不影响其他标签");
    var scheduleRoot = Path.Combine(root, "重复安排");
    var schedule = new Store(scheduleRoot);
    var thursday = new DateTime(2024, 2, 1);
    var monFri = Store.WeekBit(thursday.AddDays(4)) | Store.WeekBit(thursday.AddDays(1));
    var weeklyId = schedule.Plan(0, "游泳", thursday, "", 0, 1, 0, "09:06", null, 2, thursday.AddDays(11), monFri);
    schedule = new Store(scheduleRoot);
    schedule.Populate(thursday);
    Check(schedule.Items.Select(t => t.Day.Day).SequenceEqual(new[] { 2, 5, 9, 12 }) &&
        schedule.Items.First().Id == weeklyId && schedule.Items.All(t => t.Frequency == "每周一、五" && t.Alarm == "09:06" &&
        t.RuleStart == thursday && t.RuleStop == thursday.AddDays(11)), "每周多选，首日不符合时顺延，包含结束日，重启保留规则");
    var customMonth = schedule.Plan(0, "汇报", thursday, "", 0, 2, 0, "", null, 3, new DateTime(2024, 5, 15), 0, 31);
    schedule.Populate(thursday.AddMonths(1)); schedule.Populate(thursday.AddMonths(2)); schedule.Populate(thursday); schedule.Reload();
    Check(schedule.Items.Where(t => t.Title == "汇报").Select(t => t.Day.Day).SequenceEqual(new[] { 29, 31, 30 }) &&
        schedule.Items.Single(t => t.Id == customMonth).Frequency == "每月 31 日", "自选月日遇闰月取月末，下月恢复原日号");
    Check(Store.Dates(date, 3, date, date.AddMonths(3), 0, 15).First() == new DateTime(2024, 3, 15) &&
        Store.Dates(new DateTime(2025, 2, 1), 3, new DateTime(2025, 2, 1), new DateTime(2025, 3, 30), 0, 31).Single().Day == 28,
        "指定日期已过时从下月开始，平年二月正确回退");
    try { schedule.Plan(0, "空区间", thursday, "", 0, 1, 0, "", null, 2, thursday, monFri); throw new Exception(); }
    catch (ArgumentException) { }
    try { schedule.Plan(0, "逆序", thursday, "", 0, 1, 0, "", null, 1, thursday.AddDays(-1)); throw new Exception(); }
    catch (ArgumentException) { }
    schedule.Reload();
    Check(schedule.Items.Count == 7, "拒绝结束早于开始以及范围内无匹配的规则，不写入多余任务");
    Check(Store.ClockTime("9","6") == "09:06" && Store.ClockTime("0","0") == "00:00" && Store.ClockTime("23","59") == "23:59",
        "时分独立输入，自动补零和冒号");
    foreach (var pair in new[] { ("24","00"), ("2","60"), ("a","1"), ("","0"), ("9","-1"), ("001","2") })
    {
        try { Store.ClockTime(pair.Item1, pair.Item2); throw new Exception(); } catch (ArgumentException) { }
    }
    Check(true, "拒绝非法的时分输入");
    var dayTwo = thursday.AddDays(1);
    schedule.Plan(0, "已完成", dayTwo, "", 0, 2, 2, "08:00", null, 0, null);
    schedule.Plan(0, "取消", dayTwo, "", 0, 0, 4, "08:00", null, 0, null);
    var hiddenId = schedule.Plan(0, "已删除", dayTwo, "", 0, 0, 0, "08:00", null, 0, null);
    schedule.DeleteTask(hiddenId); schedule.Reload();
    Check(!schedule.Reminders(dayTwo.AddHours(9)).Any() && schedule.Reminders(dayTwo.AddHours(9).AddMinutes(6)).Single() == "游泳" &&
        !schedule.Reminders(dayTwo.AddHours(12)).Any(), "到点提醒一次，完成、取消、回收站不提醒");
    schedule.Plan(weeklyId, "游泳", dayTwo, "", 0, 1, 0, "10:30", null, 0, null);
    schedule.Reload();
    Check(schedule.Reminders(dayTwo.AddHours(11)).Single() == "游泳" &&
        schedule.Items.Single(t => t.Id == weeklyId).Cycle == 2 && schedule.Items.Any(t => t.Title == "游泳" && t.Alarm == "09:06"),
        "仅本次修改提醒重新触发，不改写其余实例");
    var branch = new Store(Path.Combine(root, "本次及以后"));
    branch.Plan(0, "晨跑", thursday, "", 0, 0, 0, "", null, 1, thursday.AddDays(10));
    branch.Reload();
    var splitAt = branch.Items.Single(t => t.Day.Day == 3).Id;
    var saved = branch.Items.Single(t => t.Day.Day == 4).Id;
    var finished = branch.Items.Single(t => t.Day.Day == 5).Id;
    branch.SaveNote(0, splitAt, "起点心笺", Array.Empty<string>());
    branch.SaveNote(0, saved, "保留记录", Array.Empty<string>());
    branch.Toggle(finished);
    try { branch.Plan(splitAt, "冲突", thursday.AddDays(2), "", 0, 0, 0, "", null, 2, null, monFri, 0, true); throw new Exception(); }
    catch (ArgumentException) { }
    branch.Reload();
    Check(branch.Items.Count == 11 && branch.Items.All(t => t.Cycle == 1 && t.Title == "晨跑"), "调整后首日与已完成实例冲突时整体回滚");
    branch.Plan(splitAt, "健身", thursday.AddDays(2), "", 0, 2, 0, "07:00", null, 2, thursday.AddDays(12),
        monFri | Store.WeekBit(thursday.AddDays(2)), 0, true);
    branch = new Store(branch.Root);
    branch.Populate(thursday);
    Check(branch.Items.Select(t => t.Day.Day).SequenceEqual(new[] { 1, 2, 3, 4, 5, 9, 10, 12 }) &&
        branch.Items.Single(t => t.Id == saved).Notes.Single().Body == "保留记录" &&
        branch.Items.Single(t => t.Id == splitAt).Notes.Single().Body == "起点心笺" &&
        branch.Items.Single(t => t.Id == finished).Done && branch.Items.Where(t => t.Day.Day >= 9).All(t => t.Priority == 2 && t.Alarm == "07:00"),
        "本次及以后重排保留历史、已完成与心笺，重启后无重复");
    branch.Plan(splitAt, "健身", thursday.AddDays(2), "", 0, 2, 0, "", null, 0, null, replaceFuture: true);
    branch = new Store(branch.Root);
    branch.Populate(thursday);
    Check(branch.Items.Count == 5 && branch.Items.Single(t => t.Id == splitAt).Cycle == 0 && branch.Notes.Count() == 2,
        "取消后续重复时保留记录");
    var exclusions = new Store(Path.Combine(root, "单次排除"));
    var initial = exclusions.Plan(0, "散步", thursday, "", 0, 0, 0, "", null, 1, thursday.AddDays(4));
    exclusions.Reload();
    exclusions.DeleteTask(exclusions.Items[2].Id);
    exclusions.Plan(initial, "走路", thursday, "", 0, 1, 0, "12:40", null, 1, thursday.AddDays(6), replaceFuture: true);
    exclusions = new Store(exclusions.Root);
    exclusions.Populate(thursday);
    Check(exclusions.Items.Count == 6 && exclusions.Items.All(t => t.Day != thursday.AddDays(2)), "调整后续安排不恢复之前单独删除的日期");
    var previous = new Store(Path.Combine(root, "旧版重复"));
    using (var db = new Sql(previous.Database))
    {
        db.Run("DROP TABLE rules");
        db.Run("CREATE TABLE rules(id INTEGER PRIMARY KEY,start TEXT,cycle INTEGER,title TEXT,tag TEXT,priority INTEGER,alarm TEXT,stop TEXT,active INTEGER DEFAULT 1)");
        db.Run("INSERT INTO rules VALUES(1,'2024-01-31',3,'月末','',0,'','2024-03-31',1)");
        db.Run("INSERT INTO rules VALUES(2,'2024-02-04',2,'周日','',1,'','2024-02-29',1)");
    }
    previous = new Store(previous.Root); previous.Populate(thursday);
    Check(Directory.GetFiles(previous.Backups, "before-1.3-*.db").Length == 1, "升级 1.2 重复规则前备份数据库");
    Check(previous.Items.Where(t => t.Series == 1).All(t => t.MonthDay == 31) && previous.Items.Any(t => t.Day == date) &&
        previous.Items.Count(t => t.Series == 2 && t.Weekdays == 64 && t.Day.DayOfWeek == DayOfWeek.Sunday) == 4,
        "原版重复数据库自动升级，保留原星期几和月末规则");
    schedule.Export(zip);
    previous.Restore(zip); previous.Populate(thursday);
    Check(previous.Items.Single(t => t.Id == customMonth).MonthDay == 31 && previous.Items.Single(t => t.Id == weeklyId).Weekdays == monFri,
        "备份还原自选星期和每月日期");
    var wide = new Store(Path.Combine(root, "长标题与提醒"));
    string longTitle = string.Concat(Enumerable.Repeat("阅读论文和整理笔记", 30)) + new string('W', 200) + "终";
    string longTag = new string('签', 60);
    var wideId = wide.Plan(0, longTitle, date, longTag, 2, 2, 0, "23:59", null, 0, null);
    wide.SaveNote(0, wideId, "心笺", Array.Empty<string>());
    wide = new Store(wide.Root);
    var fullTask = wide.Items.Single();
    Check(fullTask.Title == longTitle && fullTask.Tag == longTag && fullTask.Alarm == "23:59" && fullTask.Notes.Count == 1 &&
        wide.Reminders(date.AddHours(23).AddMinutes(59)).Single() == longTitle, "长中文、连续英文、长标签和心笺共存时标题与时间完整保存和提醒");
    wide.Plan(0, longTitle, date, longTag, 2, 0, 2, "00:00", null, 0, null);
    wide = new Store(wide.Root);
    Check(wide.Items.Single(t => t.Done).Alarm == "00:00" && !wide.Reminders(date).Any(), "已完成长待办仍可读取时间且不发提醒");
    {
        var order = new Store(Path.Combine(root, "排序与连续撤销"));
        var centers = new double[] { 18, 99, 181, 225 };
        int Slot(double y) => TaskOrder.Slot(centers.Length, y, i => centers[i]);
        Check(Slot(0) == 0 && Slot(37) == 1 && Slot(98) == 1 && Slot(100) == 2 && Slot(166) == 2 &&
            Slot(200) == 3 && Slot(250) == 4 && TaskOrder.Slot(0, 20, _ => throw new Exception()) == 0,
            "按实际行高识别空白、长标题上下半行、首尾和空清单");
        var morningId = order.Plan(0, "晨读", date, "日常", 1, 2, 0, "08:30", null, 0, null);
        var second = order.Plan(0, "练字", date, "", 0, 1, 0, "", null, 0, null);
        var third = order.Plan(0, "复盘", date, "", 0, 1, 2, "", null, 0, null);
        var fourth = order.Plan(0, "晚安", date, "", 0, 0, 0, "", null, 0, null);
        order.Reload();
        var originalOrder = new[] { morningId, second, third, fourth };
        long[] Sequence(Store db) => db.Items.Where(x => x.Day == date).Select(t => t.Id).ToArray();
        Check(Sequence(order).SequenceEqual(originalOrder), "未手动排序时按优先级排列");
        order.Reminders(date.AddHours(9));
        order.SaveNote(0, morningId, "随清单一起移动", Array.Empty<string>());
        order.Reload();
        for (int source = 0; source < originalOrder.Length; source++)
        for (int slot = 0; slot <= originalOrder.Length; slot++)
        {
            long id = originalOrder[source];
            long? anchor = slot == originalOrder.Length ? null : originalOrder[slot];
            var expect = originalOrder.ToList();
            expect.RemoveAt(source);
            expect.Insert(source < slot ? slot - 1 : slot, id);
            bool changed = !originalOrder.SequenceEqual(expect);
            if (TaskOrder.Changes(order.Items, id, slot) != changed || order.Move(id, date, anchor) != changed)
                throw new Exception($"错误落点 {source} -> {slot}");
            if (!changed) continue;
            order.Reload();
            if (!Sequence(order).SequenceEqual(expect) || !Sequence(new Store(order.Root)).SequenceEqual(expect) ||
                !order.Items.Single(x => x.Id == morningId).Sent || !order.Undo() || !Sequence(order).SequenceEqual(originalOrder))
                throw new Exception($"顺序或撤销错误 {source} -> {slot}");
        }
        Check(order.Notes.Single().Task.Id == morningId && order.UndoKey == "t" + fourth, "穷举四项的全部二十种拖动落点、重启排序及逐次撤销，保留提醒和心笺");
        order.Toggle(second); order.Reload();
        Check(!order.Move(second, date, third) && !order.Move(second, date, second) && !order.Move(fourth, date) &&
            !order.Move(morningId, date, -1) && !order.Move(-1, date) && order.Undo() && !order.Items.Single(t => t.Id == second).Done,
            "原位放下和失效落点不占用撤销步骤");
        order.Move(morningId, date); order.Reload();
        order.Move(second, date, fourth); order.Reload();
        Check(Sequence(order).SequenceEqual(new[] { third, second, fourth, morningId }) && order.Undo() &&
            Sequence(order).SequenceEqual(new[] { second, third, fourth, morningId }) && order.Undo() && Sequence(order).SequenceEqual(originalOrder),
            "连续下移和撤销按实际显示顺序逐步还原");
        order.Toggle(morningId); order.Reload();
        order.Plan(morningId, "晨读", date, "日常", 1, 2, 2, "08:30", null, 0, null);
        Check(order.UndoName == "勾选待办", "保存未改变的待办不占用撤销步骤");
        var newId = order.Plan(0, "随笔", date, "日常", 4, 1, 0, "", null, 0, null);
        order.SaveNote(0, newId, "新建后的记录", Array.Empty<string>());
        order.RecordFocus(newId, 78);
        order.Reload();
        Check(order.UndoName == "新建待办" && order.Undo() && !order.Items.Any(t => t.Id == newId) &&
            order.RemovedTasks.Single().Notes.Single().Body == "新建后的记录" && order.RemovedTasks.Single().Seconds == 78 &&
            order.Tags["日常"] == 1, "撤销普通新建移到回收站，保留关联数据和原标签颜色");
        Check(order.Undo() && !order.Items.Single(t => t.Id == morningId).Done, "新建普通待办后仍可继续撤销之前的操作");
        var tomorrow = date.AddDays(1);
        var a = order.SaveTask(0, "明天第二项", tomorrow);
        var b = order.SaveTask(0, "明天第一项", tomorrow);
        order.Reload();
        order.Move(b, tomorrow, a); order.Reload();
        order.Move(fourth, date, morningId); order.Reload();
        var arranged = Sequence(order);
        order.Plan(fourth, "晚安", tomorrow, "", 0, 0, 0, "", null, 0, null);
        order.Reload();
        Check(order.Items.Where(t => t.Day == tomorrow).Select(t => t.Id).SequenceEqual(new[] { b, a, fourth }),
            "编辑改期不挤占另一天已排好的位置");
        Check(order.Undo() && Sequence(order).SequenceEqual(arranged), "撤销改期回到原来的手动排序位置");
    }
    {
        var book = new Store(Path.Combine(root, "顺延与撤销"));
        var pastDay = date.AddDays(-1);
        long read = book.Plan(0, "读书", pastDay, "积累", 3, 2, 1, "08:10", date, 0, null);
        long paint = book.Plan(0, "临摹", pastDay, "", 0, 0, 0, "", null, 0, null);
        long skipped = book.Plan(0, "已取消", pastDay, "", 0, 0, 4, "", null, 0, null);
        long finishedId = book.Plan(0, "已做", pastDay, "", 0, 0, 2, "", null, 0, null);
        long bin = book.Plan(0, "已删", pastDay, "", 0, 0, 0, "", null, 0, null);
        long repeated = book.Plan(0, "每天", pastDay, "", 0, 0, 0, "", null, 1, date.AddDays(1));
        long present = book.Plan(0, "今天", date, "", 0, 0, 0, "", null, 0, null);
        book.Reload();
        book.DeleteTask(bin);
        book.SaveNote(0, read, "从昨日带过来的记录", Array.Empty<string>());
        book.RecordFocus(read, 3600);
        book.Reload();
        Check(book.Reminders(pastDay.AddHours(10)).Single() == "读书", "顺延前提醒已发送");
        var ids = new[] { read, paint, bin, repeated, present, skipped, finishedId, read };
        Check(book.Carry(ids, date, date) == 2 && book.Items.Single(x => x.Id == read).Day == date &&
            book.Items.Single(x => x.Id == paint).Day == date && book.Items.Single(x => x.Id == repeated).Day == pastDay &&
            book.Items.Count(x => x.Title == "每天" && x.Day == date) == 1 && book.RemovedTasks.Any(x => x.Id == bin),
            "批量顺延排除已完成、取消、已删除、当天及重复冲突项");
        var item = book.Items.Single(x => x.Id == read);
        Check(!item.Sent && item.Seconds == 3600 && item.Alarm == "08:10" && item.Due == "2024-02-29" &&
            item.Priority == 2 && item.Tag == "积累" && item.Notes.Single().Body == "从昨日带过来的记录", "顺延保留原任务属性、心笺和专注");
        book.RecordFocus(read, 120);
        Check(book.Undo() && book.Items.Single(x => x.Id == read).Sent && book.Items.Single(x => x.Id == read).Seconds == 3720 &&
            book.Items.Single(x => x.Id == paint).Day == pastDay, "整批一步撤销，恢复提醒状态且保留新计时");
        Check(book.Undo() && book.Items.Any(x => x.Id == bin), "撤销删除待办");
        book.Toggle(read);
        Check(book.Undo() && book.Items.Single(x => x.Id == read).State == 1 && !book.Items.Single(x => x.Id == read).Done, "撤销勾选恢复原状态");
        var beforeOrder = book.Items.Select(x => x.Id).ToArray();
        book.Move(read, date, present);
        Check(book.Undo() && book.Items.Select(x => x.Id).SequenceEqual(beforeOrder), "撤销拖拽恢复原日排序与目标日排序");
        var note = book.Notes.Single();
        book.DeleteMemo(note); book.Reload();
        Check(!book.Notes.Any() && book.Undo() && book.Notes.Single().Task.Id == read, "撤销删除心笺及关联");
        book.Plan(read, "编辑", date.AddMonths(1), "临时", 1, 0, 2, "12:21", null, 0, null);
        Check(book.Undo() && !book.Tags.ContainsKey("临时") && book.Items.Single(x => x.Id == read).Title == "读书" &&
            book.Items.Single(x => x.Id == read).Day == pastDay, "撤销编辑和改期");
        book.Carry(new[] { read, paint }, date, date.AddDays(1));
        using (var db = new Sql(book.Database))
            db.Run($"CREATE TRIGGER fail_back BEFORE UPDATE OF day ON tasks WHEN OLD.id={paint} BEGIN SELECT RAISE(ABORT,'fail'); END");
        try { book.Undo(); throw new Exception("未模拟撤销失败"); } catch (IOException) { }
        using (var db = new Sql(book.Database)) db.Run("DROP TRIGGER fail_back");
        book.Reload();
        Check(book.Items.Single(x => x.Id == read).Day == date.AddDays(1) && book.Undo() && book.Items.Single(x => x.Id == read).Day == pastDay,
            "批量撤销失败整体回滚且可以重试");
        for (int j = 0; j < 24; j++) book.Toggle(read);
        for (int j = 0; j < 20; j++) if (!book.Undo()) throw new Exception("撤销历史意外丢失");
        Check(!book.Undo(), "保留最近二十次撤销");
        book.Toggle(read);
        var path = Path.Combine(root, "顺延备份.zip");
        book.Export(path); book.Restore(path);
        Check(!book.Undo(), "恢复备份后清空撤销历史");
    }
    {
        var archive = new Store(Path.Combine(root, "年册"));
        var jan = new DateTime(2024, 1, 1);
        var monthlyId = archive.Plan(0, "每月", jan, "", 0, 0, 2, "", null, 3, jan.AddYears(1));
        var singleId = archive.Plan(0, "二月", date, "", 0, 0, 2, "", null, 0, null);
        archive.Plan(0, "去年", jan.AddDays(-1), "", 0, 0, 2, "", null, 0, null);
        archive.Plan(0, "取消", date, "", 0, 0, 4, "", null, 0, null);
        archive.RecordFocus(monthlyId, 3661);
        archive.SaveNote(0, singleId, "闰日", Array.Empty<string>());
        // Task notes belong to the date written, independent of the task's schedule.
        using (var db = new Sql(archive.Database)) db.Run("UPDATE notes SET at=?", date.ToString("O"));
        archive.SaveNote(0, 0, "岁末", Array.Empty<string>(), day: jan.AddYears(1).AddDays(-1));
        archive.Reload();
        var n = archive.Notes.Single(x => x.Task != null);
        archive.Mark(n.Kind, n.Id, true, true); archive.Reload();
        int actual = archive.Items.Count;
        var annual = archive.Yearbook(2024, jan.AddYears(1));
        Check(annual.Total == 13 && annual.Completed == 2 && annual.FocusSeconds == 3661 && annual.FullDays == 2 &&
            annual.Months[1].Length == 29 && annual.PeakMonths.SequenceEqual(new[] { 1, 2 }), "年册统计闰年、跨年、并列高峰和专注秒数");
        Check(annual.WrittenDays == 2 && annual.Notes.Count(x => x.Star) == 1 && annual.Months[1][28].Complete &&
            archive.Yearbook(2024, date).Total == 3, "十二个月的花园与两类心笺，年中只统计截至当天");
        archive.Reload();
        Check(archive.Items.Count == actual, "年册计算未浏览的重复日期且不生成额外待办");
        archive.Move(monthlyId, jan.AddYears(1)); archive.DeleteTask(singleId); archive.Reload();
        Check(archive.Yearbook(2024, jan.AddYears(1)).Total == 11 &&
            !archive.Yearbook(2024, jan.AddYears(1)).PeakMonths.Any(), "年册不复活已改期或删除的任务");
        new Options { PrivateNotes = true, StillBackground = true }.Save(archive.Settings);
        var savedOptions = Options.Load(archive.Settings);
        Check(savedOptions.PrivateNotes && savedOptions.StillBackground && !legacyOptions.PrivateNotes && !legacyOptions.StillBackground,
            "隐私和动态背景偏好可持久化，兼容旧设置");
    }
    TrashChecks.Run(root, Check);
    CreationChecks.Run(root, Check);
    for (int i = 0; i < 240; i++)
    {
        DateTime d = date.AddMonths(i), start = CalendarMath.Start(d);
        var end = start.AddDays(7 * CalendarMath.Weeks(d) - 1);
        if (start.DayOfWeek != DayOfWeek.Monday || end.DayOfWeek != DayOfWeek.Sunday || start > CalendarMath.First(d) || end < CalendarMath.First(d).AddMonths(1).AddDays(-1)) throw new Exception();
    }
    Check(CalendarMath.Capacity(127, 12, false) >= 4 && CalendarMath.Capacity(190, 12, true) > CalendarMath.Capacity(100, 12, true), "240 个月的日历边界、缩放容量");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
