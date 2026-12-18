using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Shiji;

// A slot is a boundary in the original visible order, before removing the source.
static class TaskOrder
{
    public static int Slot(int count, double y, Func<int, double> center)
    {
        int lo = 0, hi = count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (y < center(mid)) hi = mid;
            else lo = mid + 1;
        }
        return lo;
    }

    public static bool Changes(IReadOnlyList<Todo> rows, long id, int slot) =>
        slot >= 0 && slot <= rows.Count &&
        (slot == rows.Count || rows[slot].Id != id) && (slot == 0 || rows[slot - 1].Id != id);
}

sealed partial class Store
{
    static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static DateTime ParseDay(string s) => DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    public List<Todo> RemovedTasks { get; private set; } = new();
    public List<Memo> RemovedNotes { get; private set; } = new();
    public Dictionary<string, int> Tags { get; private set; } = new();

    public void DeleteTag(string name) => ChangeTag(name, "");

    public void RenameTag(string name, string replacement)
    {
        if (string.IsNullOrWhiteSpace(replacement)) throw new ArgumentException("请填写标签名称。");
        ChangeTag(name, replacement.Trim());
    }

    void ChangeTag(string name, string replacement)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("请选择标签。");
        if (name == replacement) return;
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        if (db.Run("SELECT 1 FROM labels WHERE name=?", name).Count == 0)
            throw new InvalidOperationException("这个标签已不存在。");
        if (replacement == "")
            db.Run("DELETE FROM labels WHERE name=?", name);
        else
        {
            if (db.Run("SELECT 1 FROM labels WHERE name=?", replacement).Count > 0)
                throw new ArgumentException("已有同名标签，请换一个名称。");
            db.Run("UPDATE labels SET name=? WHERE name=?", replacement, name);
        }
        // Include archived tasks and recurrence templates so a restore or new month
        // cannot bring back the previous label.
        db.Run("UPDATE tasks SET tag=? WHERE tag=?", replacement, name);
        db.Run("UPDATE rules SET tag=? WHERE tag=?", replacement, name);
        db.Run("COMMIT");
        history.Clear();
        Reload();
    }

    static void Prepare(Sql db)
    {
        db.Run("BEGIN IMMEDIATE");
        var columns = db.Run("PRAGMA table_info(tasks)").Select(x => x[1]).ToList();
        foreach (var name in new[] { "tag", "alarm", "due", "origin", "createdAt" })
            if (!columns.Contains(name)) db.Run($"ALTER TABLE tasks ADD COLUMN {name} TEXT NOT NULL DEFAULT ''");
        foreach (var name in new[] { "rankno", "series", "priority", "state", "sent", "seconds" })
            if (!columns.Contains(name)) db.Run($"ALTER TABLE tasks ADD COLUMN {name} INTEGER NOT NULL DEFAULT 0");
        db.Run("CREATE UNIQUE INDEX IF NOT EXISTS one_instance ON tasks(series,origin) WHERE series>0");
        db.Run("CREATE TABLE IF NOT EXISTS labels(name TEXT PRIMARY KEY, color INTEGER NOT NULL)");
        db.Run("CREATE TABLE IF NOT EXISTS rules(id INTEGER PRIMARY KEY, start TEXT, cycle INTEGER, title TEXT, tag TEXT, priority INTEGER, alarm TEXT, stop TEXT, active INTEGER DEFAULT 1)");
        var ruleColumns = db.Run("PRAGMA table_info(rules)").Select(r => r[1]).ToArray();
        if (!ruleColumns.Contains("createdAt"))
            db.Run("ALTER TABLE rules ADD COLUMN createdAt TEXT NOT NULL DEFAULT ''");
        foreach (var field in new[] { "weekdays", "monthday" })
            if (!ruleColumns.Contains(field)) db.Run($"ALTER TABLE rules ADD COLUMN {field} INTEGER NOT NULL DEFAULT 0");
        db.Run("CREATE TABLE IF NOT EXISTS flags(kind TEXT, ref INTEGER, removed INTEGER DEFAULT 0, star INTEGER DEFAULT 0, PRIMARY KEY(kind,ref))");
        if (!db.Run("PRAGMA table_info(flags)").Any(r => r[1] == "removedOn"))
            db.Run("ALTER TABLE flags ADD COLUMN removedOn TEXT NOT NULL DEFAULT ''");
        db.Run("UPDATE flags SET removedOn=? WHERE removed=1 AND removedOn=''", Iso(DateTime.Today));
        db.Run("CREATE TABLE IF NOT EXISTS omitted(series INTEGER,origin TEXT,PRIMARY KEY(series,origin))");
        db.Run("CREATE TABLE IF NOT EXISTS pending_images(name TEXT PRIMARY KEY)");
        db.Run("CREATE TABLE IF NOT EXISTS styles(key TEXT PRIMARY KEY,style TEXT)");
        db.Run("CREATE TABLE IF NOT EXISTS drafts(key TEXT PRIMARY KEY, body TEXT, images TEXT, positions TEXT)");
        db.Run("COMMIT");
    }
    // Bit zero is Monday. Zero in a stored rule means use its original start day (v1.2).
    public static int WeekBit(DateTime day) => 1 << (((int)day.DayOfWeek + 6) % 7);
    public static IEnumerable<DateTime> Dates(DateTime first, int cycle, DateTime from, DateTime end,
        int weekdays = 0, int monthDay = 0)
    {
        if (cycle < 1 || cycle > 3 || weekdays < 0 || weekdays > 127 || monthDay < 0 || monthDay > 31)
            throw new ArgumentException("请检查重复日期。");
        DateTime cursor = (from < first ? first : from).Date;
        if (cycle == 3)
        {
            int number = monthDay == 0 ? first.Day : monthDay;
            for (var m = CalendarMath.First(cursor); m <= end; m = m.AddMonths(1))
            {
                var d = m.AddDays(Math.Min(number, DateTime.DaysInMonth(m.Year, m.Month)) - 1);
                if (d >= cursor && d <= end) yield return d;
                if (m.Year == 9999 && m.Month == 12) break;
            }
            yield break;
        }
        if (weekdays == 0) weekdays = WeekBit(first);
        for (var d = cursor; d <= end; d = d.AddDays(1))
        {
            if (cycle == 1 || (weekdays & WeekBit(d)) != 0) yield return d;
            if (d == DateTime.MaxValue.Date) break;
        }
    }

    public static string ClockTime(string hours, string minutes)
    {
        int Read(string value, int limit)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 2 ||
                !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 0 || n > limit)
                throw new ArgumentException("小时请填 0–23，分钟请填 0–59。");
            return n;
        }
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", Read(hours, 23), Read(minutes, 59));
    }

    readonly HashSet<DateTime> filled = new();
    // A month first visited in one window can materialize rows needed in the other.
    public event Action Expanded;
    public void Populate(DateTime day)
    {
        var month = CalendarMath.First(day);
        if (filled.Contains(month)) return;
        using var db = new Sql(Database);
        var rules = db.Run("SELECT id,start,cycle,title,tag,priority,alarm,stop,weekdays,monthday,createdAt FROM rules WHERE active=1");
        bool changed = false;
        if (rules.Count > 0)
        {
            db.Run("BEGIN IMMEDIATE");
            foreach (var rule in rules)
            {
                var start = ParseDay(rule[1]);
                var stop = rule[7] == "" ? DateTime.MaxValue : ParseDay(rule[7]);
                var from = CalendarMath.Start(month);
                var end = from.AddDays(41);
                foreach (var d in Dates(start, int.Parse(rule[2]), from, stop < end ? stop : end, int.Parse(rule[8]), int.Parse(rule[9])))
                {
                    db.Run(@"INSERT OR IGNORE INTO tasks(title,day,tag,priority,alarm,series,origin,createdAt)
                        SELECT ?1,?2,?3,?4,?5,?6,?7,?8 WHERE NOT EXISTS(SELECT 1 FROM omitted WHERE series=?6 AND origin=?7)",
                        rule[3], Iso(d), rule[4], rule[5], rule[6], rule[0], Iso(d), rule[10]);
                    if (db.Run("SELECT changes()")[0][0] == "1") changed = true;
                }
            }
            db.Run("COMMIT");
        }
        filled.Add(month);
        if (changed) { Reload(); Expanded?.Invoke(); }
    }

    public long Plan(long id, string title, DateTime day, string tag, int color, int priority, int state,
        string alarm, DateTime? due, int repeat, DateTime? stop, int weekdays = 0, int monthDay = 0, bool replaceFuture = false)
    {
        title = title.Trim(); tag = tag.Trim(); alarm = alarm.Trim();
        if (title.Length == 0) throw new ArgumentException("请填写待办名称");
        if (alarm != "" && !DateTime.TryParseExact(alarm, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException("提醒时间请用 24 小时格式，如 09:30");
        DateTime start = day.Date;
        if (repeat != 2) weekdays = 0;
        if (repeat != 3) monthDay = 0;
        if (repeat != 0)
        {
            if (stop < start) throw new ArgumentException("结束日期不能早于开始日期。");
            var dates = Dates(start, repeat, start, stop ?? DateTime.MaxValue, weekdays, monthDay);
            day = dates.FirstOrDefault();
            if (day == default) throw new ArgumentException("这段时间内没有符合条件的日期，请调整日期或重复选项。");
        }
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        bool creating = id == 0;
        bool single = repeat == 0 && !replaceFuture;
        var restore = single && !creating ? PreviousTask(db, id, tag, title, day, priority, state, due, alarm, color) : null;
        var priorColor = single && creating && tag != "" ?
            db.Run("SELECT color FROM labels WHERE name=?", tag).FirstOrDefault() : null;
        long series = 0;
        // Repeating occurrences inherit the time the user scheduled them, never the time a month is opened.
        var created = creating ? CreationStamp() : null;
        if (repeat > 0)
        {
            if (replaceFuture)
                created = db.Run("SELECT createdAt FROM tasks WHERE id=?", id).Single()[0];
            db.Run("INSERT INTO rules(start,cycle,title,tag,priority,alarm,stop,weekdays,monthday,createdAt) VALUES(?,?,?,?,?,?,?,?,?,?)",
                Iso(start), repeat, title, tag, priority, alarm, stop.HasValue ? Iso(stop.Value) : "", weekdays, monthDay, created ?? CreationStamp());
            series = db.Last;
        }
        if (replaceFuture)
            SplitSeries(db, id, series, day, start, repeat, stop, weekdays, monthDay);
        if (tag != "") db.Run("INSERT OR REPLACE INTO labels(name,color) VALUES(?,?)", tag, color);
        if (id == 0)
        {
            db.Run("INSERT INTO tasks(title,day,createdAt) VALUES(?,?,?)", title, Iso(day), created);
            id = db.Last;
        }
        db.Run(@"UPDATE tasks SET title=?,day=?,tag=?,priority=?,state=?,due=?,alarm=?,
            rankno=CASE WHEN day=? THEN rankno ELSE 0 END,
            sent=CASE WHEN day=? AND alarm=? THEN sent ELSE 0 END,done=? WHERE id=?",
            title, Iso(day), tag, priority, state, due.HasValue ? Iso(due.Value) : "", alarm,
            Iso(day), Iso(day), alarm, state == 2 ? 1 : 0, id);
        if (series > 0 || replaceFuture)
            db.Run("UPDATE tasks SET series=?,origin=? WHERE id=?", series, series == 0 ? "" : Iso(day), id);
        db.Run("COMMIT");
        if (!single) history.Clear();
        else if (creating)
        {
            // Keep notes, drafts and timers recoverable even if added after creation.
            Remember("新建待办", c =>
            {
                SetRemoved(c, "t", id, true);
                if (priorColor != null) c.Run("UPDATE labels SET color=? WHERE name=?", priorColor[0], tag);
            }, "t" + id);
        }
        else if (restore != null) Remember("编辑待办", restore, "t" + id);
        filled.Clear();
        Populate(day);
        return id;
    }

    // Split at the original occurrence, not at the possibly moved calendar date.
    // Reuse the current row (including its notes), and preserve later exceptions.
    static void SplitSeries(Sql db, long id, long next, DateTime first, DateTime start,
        int cycle, DateTime? stop, int weekdays, int monthDay)
    {
        var previous = db.Run(@"SELECT t.series,t.origin,r.start FROM tasks t JOIN rules r ON r.id=t.series
            WHERE t.id=? AND r.active=1", id).SingleOrDefault();
        if (previous == null) throw new ArgumentException("重复规则已结束，请重新打开待办。");
        var cut = ParseDay(previous[1]);
        if (cycle != 0 && start < cut && ParseDay(previous[2]) < cut &&
            db.Run("SELECT 1 FROM tasks WHERE series=? AND origin<? LIMIT 1", previous[0], previous[1]).Count > 0)
            throw new ArgumentException("为保留之前的安排，开始日期不能早于本次原定日期。");
        db.Run("UPDATE rules SET stop=?,active=? WHERE id=?", Iso(cut.AddDays(-1)),
            ParseDay(previous[2]) < cut ? 1 : 0, previous[0]);
        bool Matches(DateTime origin) => cycle > 0 && origin >= first && (!stop.HasValue || origin <= stop.Value) &&
            Dates(start, cycle, origin, origin, weekdays, monthDay).Any();
        foreach (var skipped in db.Run("SELECT origin FROM omitted WHERE series=? AND origin>?", previous[0], previous[1]))
        {
            var date = ParseDay(skipped[0]);
            if (date != first && Matches(date))
                db.Run("INSERT OR IGNORE INTO omitted VALUES(?,?)", next, skipped[0]);
        }
        var future = db.Run(@"SELECT t.id,t.origin,
            (t.day=t.origin AND t.done=0 AND t.state=0 AND t.seconds=0 AND t.sent=0 AND t.due=''
             AND t.title=r.title AND t.tag=r.tag AND t.priority=r.priority AND t.alarm=r.alarm
             AND NOT EXISTS (SELECT 1 FROM notes WHERE task=t.id)
             AND NOT EXISTS (SELECT 1 FROM drafts WHERE key='t'||t.id||':0')),
            EXISTS (SELECT 1 FROM flags WHERE kind='t' AND ref=t.id AND removed=1)
            FROM tasks t JOIN rules r ON t.series=r.id WHERE t.series=? AND t.origin>?", previous[0], previous[1]);
        foreach (var row in future)
        {
            var origin = ParseDay(row[1]);
            bool matches = Matches(origin);
            if (row[3] == "1")
            {
                // Keep a deleted date excluded from a replacement series as well.
                if (matches && origin != first)
                    db.Run("UPDATE tasks SET series=? WHERE id=?", next, row[0]);
                continue;
            }
            if (row[2] == "1")
            {
                if (matches && origin != first)
                    db.Run(@"UPDATE tasks SET series=?,(title,tag,priority,alarm)=
                        (SELECT title,tag,priority,alarm FROM rules WHERE id=?) WHERE id=?", next, next, row[0]);
                else
                    SetRemoved(db, "t", long.Parse(row[0]), true);
            }
            else
            {
                if (matches && origin == first)
                    throw new ArgumentException("首日已有单独编辑过的重复待办，请另选开始日期。");
                db.Run("UPDATE tasks SET series=?,origin=? WHERE id=?", matches ? next : 0, matches ? row[1] : "", row[0]);
            }
        }
    }

    public void StopRule(long series, DateTime after)
    {
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        db.Run("UPDATE rules SET active=0 WHERE id=?", series);
        db.Run(@"INSERT OR REPLACE INTO flags(kind,ref,removed,removedOn)
            SELECT 't',id,1,? FROM tasks WHERE series=? AND origin>? AND day=origin AND done=0 AND state=0 AND seconds=0
            AND NOT EXISTS (SELECT 1 FROM notes WHERE task=tasks.id)
            AND NOT EXISTS (SELECT 1 FROM flags WHERE kind='t' AND ref=tasks.id AND removed=1)
            AND NOT EXISTS (SELECT 1 FROM drafts WHERE key='t'||tasks.id||':0')", Iso(DateTime.Today), series, Iso(after));
        db.Run("COMMIT");
        history.Clear();
        filled.Clear();
    }

    public bool Move(long id, DateTime day, long? before = null)
    {
        day = day.Date;
        var task = Items.FirstOrDefault(t => t.Id == id);
        if (task == null) return false;
        var rows = Items.Where(t => t.Day == day).ToList();
        int slot = before.HasValue ? rows.FindIndex(t => t.Id == before.Value) : rows.Count;
        if (!TaskOrder.Changes(rows, id, slot)) return false;
        int source = rows.IndexOf(task);
        if (source >= 0) rows.RemoveAt(source);
        rows.Insert(source >= 0 && source < slot ? slot - 1 : slot, task);
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        var previous = db.Run("SELECT id,day,rankno,sent FROM tasks WHERE id=? OR day=?", id, Iso(day));
        if (task.Day != day) db.Run("UPDATE tasks SET sent=0,day=? WHERE id=?", Iso(day), id);
        for (int i = 0; i < rows.Count; i++) db.Run("UPDATE tasks SET rankno=? WHERE id=?", i + 1, rows[i].Id);
        db.Run("COMMIT");
        Remember(task.Day == day ? "待办排序" : "待办改期", c => RestoreDates(c, previous));
        return true;
    }
    public void Mark(string kind, long id, bool value, bool favorite = false)
    {
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        string field = favorite ? "star" : "removed";
        db.Run("INSERT OR IGNORE INTO flags(kind,ref) VALUES(?,?)", kind, id);
        string old = db.Run($"SELECT {field} FROM flags WHERE kind=? AND ref=?", kind, id)[0][0];
        if (favorite) db.Run("UPDATE flags SET star=? WHERE kind=? AND ref=?", value ? 1 : 0, kind, id);
        else SetRemoved(db, kind, id, value);
        db.Run("COMMIT");
        if ((old == "1") == value || favorite) return;
        if (!value) { history.Clear(); return; }
        Remember(kind == "t" ? "删除待办" : "删除心笺",
            c => SetRemoved(c, kind, id, false), kind + id);
    }

    public static string DraftKey(long task, DateTime? day, long id) => (day.HasValue ? "d" + Iso(day.Value) : "t" + task) + ":" + id;
    public void Draft(string key, Memo memo)
    {
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        db.Run("DELETE FROM styles WHERE key=?", "q" + key);
        if (memo == null) { db.Run("DELETE FROM drafts WHERE key=?", key); db.Run("COMMIT"); return; }
        db.Run("INSERT INTO styles VALUES(?,?)", "q" + key, memo.Style);
        if (memo.Images.Any(f => !ValidImage(f))) throw new InvalidDataException("草稿图片名无效");
        db.Run("INSERT OR REPLACE INTO drafts VALUES(?,?,?,?)", key, memo.Body, string.Join(",", memo.Images), string.Join(",", memo.Positions));
        db.Run("COMMIT");
    }
    public Memo ReadDraft(string key)
    {
        using var db = new Sql(Database);
        var row = db.Run("SELECT body,images,positions FROM drafts WHERE key=?", key).FirstOrDefault();
        if (row == null) return null;
        var files = row[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (files.Any(f => !ValidImage(f))) throw new InvalidDataException("草稿图片名无效");
        return new Memo
        {
            Style = db.Run("SELECT style FROM styles WHERE key=?", "q" + key).FirstOrDefault()?[0] ?? "",
            Body = row[0],
            Images = files,
            Positions = Memo.CheckPositions(row[0], files.Length,
            row[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray())
        };
    }

    IEnumerable<string> AllImages()
    {
        using var db = new Sql(Database);
        return AllImages(db);
    }
    static string[] AllImages(Sql db)
    {
        var names = db.Run("SELECT images FROM drafts UNION SELECT images FROM notes UNION SELECT images FROM day_notes")
            .SelectMany(row => row[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)).Distinct().ToArray();
        if (names.Any(f => !ValidImage(f))) throw new InvalidDataException("图片名无效");
        return names;
    }
    public string[] Reminders(DateTime now)
    {
        var due = Items.Where(t => t.Day == now.Date && !t.Done && t.State != 4 && !t.Sent && t.Alarm != "" &&
            string.CompareOrdinal(t.Alarm, now.ToString("HH:mm", CultureInfo.InvariantCulture)) <= 0).ToArray();
        if (due.Length == 0) return Array.Empty<string>();
        using var db = new Sql(Database);
        foreach (var t in due) { db.Run("UPDATE tasks SET sent=1 WHERE id=?", t.Id); t.Sent = true; }
        return due.Select(t => t.Title).ToArray();
    }
    public void RecordFocus(long id, int seconds)
    {
        using var db = new Sql(Database);
        db.Run("UPDATE tasks SET seconds=seconds+? WHERE id=?", seconds, id);
    }
}
