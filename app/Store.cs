using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;

namespace Shiji;

public class Options
{
    public bool Widget, Month, Top, Locked, Hover, Quick;
    public int Theme;
    public int TrashDays = 30;
    public static bool ValidRetention(int days) => days == 7 || days == 30 || days == 90 || days == -1;
    public int Layout, ThemeVersion, LightMode;
    public bool QuietBloom, StillBackground, PrivateNotes;
    public bool HideCreationTime, ExpandTaskDetails;
    public string LastBloom;

    // Zero is automatic, including for settings written before this preference existed.
    public int ThemeAt(DateTime local)
    {
        if (LightMode == 2 || (LightMode == 0 && (local.Hour < 6 || local.Hour >= 18))) return 4;
        if (Theme == 5) return (local.Month % 12 / 3 + 3) % 4;
        return Theme >= 0 && Theme < 4 ? Theme : 0;
    }

    internal bool TryBloom(DateTime day, DateTime now, DayProgress progress)
    {
        string key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (QuietBloom || day.Date != now.Date || !progress.Complete || LastBloom == key) return false;
        LastBloom = key;
        return true;
    }

    public double Alpha = .54, X = -99999, Y = -99999, W = 355, H = 432, MW = 875, MH = 655;

    public static Options Load(string path)
    {
        if (!File.Exists(path)) return new Options();
        using var input = File.OpenRead(path);
        var value = (Options)new DataContractJsonSerializer(typeof(Options)).ReadObject(input);
        if (value.ThemeVersion == 0 && Math.Abs(value.Alpha - .72) < .001) value.Alpha = .54;
        value.ThemeVersion = 1;
        if (value.LightMode < 0 || value.LightMode > 2) value.LightMode = 0;
        if (value.Layout < 0 || value.Layout > 2) value.Layout = 0;
        if (!ValidRetention(value.TrashDays)) value.TrashDays = value.TrashDays == 0 ? 30 : -1;
        return value;
    }
    public void Save(string path)
    {
        ThemeVersion = 1;
        using (var file = File.Create(path + ".tmp"))
            new DataContractJsonSerializer(typeof(Options)).WriteObject(file, this);
        if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
        else File.Move(path + ".tmp", path);
    }
}

readonly struct DayProgress
{
    public readonly int Total, Done;
    public bool Complete => Total > 0 && Done == Total;

    public DayProgress(IEnumerable<Todo> tasks)
    {
        Total = Done = 0;
        foreach (var task in tasks)
        {
            if (task.State == 4) continue;
            Total++;
            if (task.Done) Done++;
        }
    }
}

class Todo
{
    public long Id;
    public string Title;
    public DateTime Day;
    public DateTimeOffset? CreatedAt;
    public string CreationTime => CreatedAt?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "";
    public string CreationHint => CreatedAt.HasValue ? "创建于 " + CreatedAt.Value.ToString("yyyy.MM.dd HH:mm", CultureInfo.InvariantCulture) : "";
    public bool Done, Sent;
    public string Tag, Alarm, Due, Origin;
    public int Color, State, Priority, Seconds, Cycle;
    public long Series;
    public DateTime? RuleStop, RuleStart;
    public int Weekdays, MonthDay;
    public string Status => Done ? "已完成" : State == 4 ? "已取消" : "未完成";
    public static readonly string[] Priorities = { "低", "中", "高" };
    public static readonly string[] Cycles = { "不重复", "每天", "每周", "每月" };
    public string Frequency => Cycle switch
    {
        2 => "每周" + string.Join("、", "一二三四五六日".Where((c, i) => (Weekdays & (1 << i)) != 0)),
        3 => $"每月 {MonthDay} 日",
        _ => Cycles[Cycle]
    };
    public static string FocusDuration(int seconds) =>
        $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    public string Details => string.Join("   ", new[] { Tag, Status, Priorities[Priority] + "优先级", Cycle > 0 ? Frequency : "", string.IsNullOrEmpty(Alarm) ? "" : "提醒 " + Alarm, Due != "" ? "截止 " + Due : "", Seconds > 0 ? "专注 " + FocusDuration(Seconds) : "" }.Where(v => v != ""));
    public List<Memo> Notes = new();
}

class Memo
{
    public long Id;
    public Todo Task;
    public DateTime At;
    public bool Star;
    public string Kind => JournalDay.HasValue ? "d" : "n";
    public DateTime? JournalDay;
    public DateTime Day => JournalDay ?? At.Date;
    public string Title => Task?.Title ?? "当日心笺";
    public string Body;
    public string Style = "";
    public string[] Images;
    // UTF-16 offsets into Body, in display order. Several photos may share a position.
    public int[] Positions;
    public IEnumerable<(string text, string image)> Parts()
    {
        int start = 0;
        for (int i = 0; i < Images.Length; i++)
        {
            yield return (Body.Substring(start, Positions[i] - start), Images[i]);
            start = Positions[i];
        }
        yield return (Body.Substring(start), null);
    }
    public static int[] CheckPositions(string text, int count, int[] positions)
    {
        if (positions == null) return Enumerable.Repeat(text.Length, count).ToArray();
        if (positions.Length != count) throw new InvalidDataException("图片位置数量不符");
        int prev = 0;
        foreach (int pos in positions)
        {
            if (pos < prev || pos > text.Length || (pos < text.Length && char.IsLowSurrogate(text[pos])))
                throw new InvalidDataException("图片位置超出正文范围");
            prev = pos;
        }
        return positions;
    }
}

static class CalendarMath
{
    public static DateTime First(DateTime day) => new(day.Year, day.Month, 1);
    public static DateTime Start(DateTime day) => First(day).AddDays(-((int)First(day).DayOfWeek + 6) % 7);
    public static int Weeks(DateTime day) => ((First(day).AddMonths(1) - Start(day)).Days + 6) / 7;
    public static int Capacity(double height, int count, bool small)
    {
        var slots = (int)((height - (small ? 26 : 30)) / (small ? 17 : 19));
        return Math.Max(small ? 0 : 4, slots - (count > slots ? 1 : 0));
    }
}

// One short-lived connection per operation. Backups run on the same UI thread after close.
sealed class Sql : IDisposable
{
#if NETFRAMEWORK
    const string Lib = "winsqlite3.dll";
#else
    const string Lib = "libsqlite3.so.0";
#endif
    const CallingConvention C = CallingConvention.Cdecl;
    [DllImport(Lib, CallingConvention = C, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_open16(string file, out IntPtr db);
    [DllImport(Lib, CallingConvention = C)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib, CallingConvention = C, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int len, out IntPtr st, IntPtr tail);
    [DllImport(Lib, CallingConvention = C, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr st, int n, string s, int len, IntPtr free);
    [DllImport(Lib, CallingConvention = C)] static extern int sqlite3_step(IntPtr st);
    [DllImport(Lib, CallingConvention = C)] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
    [DllImport(Lib, CallingConvention = C)] static extern int sqlite3_column_count(IntPtr st);
    [DllImport(Lib, CallingConvention = C)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport(Lib, CallingConvention = C)] static extern long sqlite3_last_insert_rowid(IntPtr db);
    IntPtr db;
    public long Last => sqlite3_last_insert_rowid(db);
    public Sql(string path)
    {
        try { Check(sqlite3_open16(path, out db)); Run("PRAGMA foreign_keys=ON"); }
        catch { Dispose(); throw; }
    }
    void Check(int code)
    {
        if (code != 0) throw new IOException(db == IntPtr.Zero ? "无法打开数据库" : Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }
    public List<string[]> Run(string sql, params object[] args)
    {
        Check(sqlite3_prepare16_v2(db, sql, -1, out var st, IntPtr.Zero));
        try
        {
            for (int i = 0; i < args.Length; i++)
                Check(sqlite3_bind_text16(st, i + 1, Convert.ToString(args[i], CultureInfo.InvariantCulture), -1, new IntPtr(-1)));
            var data = new List<string[]>();
            int rc;
            while ((rc = sqlite3_step(st)) == 100)
            {
                string[] row = new string[sqlite3_column_count(st)];
                for (int i = 0; i < row.Length; i++) row[i] = Marshal.PtrToStringUni(sqlite3_column_text16(st, i));
                data.Add(row);
            }
            if (rc != 101) Check(rc);
            return data;
        }
        finally { sqlite3_finalize(st); }
    }
    public void Dispose() { if (db != IntPtr.Zero) sqlite3_close(db); db = IntPtr.Zero; }
}

sealed partial class Store
{
    public readonly string Root, Data, Images, Database, Backups, Settings;
    public string Cover => Path.Combine(Data, "cover.jpg");
    public long Revision { get; private set; }
    public List<Todo> Items { get; private set; }
    public ILookup<DateTime, Memo> DayNotes { get; private set; }
    public IEnumerable<Memo> Notes => Items.SelectMany(t => t.Notes).Concat(DayNotes.SelectMany(group => group))
        .OrderByDescending(n => n.Day).ThenByDescending(n => n.At).ThenByDescending(n => n.Id);
    public Store(string root, bool create = true)
    {
        Root = root;
        Data = Path.Combine(root, "data");
        Images = Path.Combine(Data, "images");
        Database = Path.Combine(Data, "todo.db");
        Settings = Path.Combine(Data, "settings.json");
        Backups = Path.Combine(root, "backups");
        if (!create && !File.Exists(Database)) throw new InvalidDataException("缺少拾记数据库");
        Directory.CreateDirectory(Images);
        Directory.CreateDirectory(Backups);
        if (create && File.Exists(Database))
        {
            string version;
            using (var live = new Sql(Database))
            {
                var fields = live.Run("PRAGMA table_info(rules)");
                version = fields.Count == 0 ? "1.2" : !fields.Any(r => r[1] == "weekdays") ? "1.3" :
                    !live.Run("PRAGMA table_info(flags)").Any(r => r[1] == "removedOn") ? "1.5" :
                    !fields.Any(r => r[1] == "createdAt") || !live.Run("PRAGMA table_info(tasks)").Any(r => r[1] == "createdAt") ? "1.6.0" : null;
            }
            if (version != null) File.Copy(Database, Path.Combine(Backups, $"before-{version}-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".db"));
        }
        using var db = new Sql(Database);
        if (create)
        {
            db.Run("CREATE TABLE IF NOT EXISTS tasks(id INTEGER PRIMARY KEY, title TEXT NOT NULL, day TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0)");
            db.Run("CREATE TABLE IF NOT EXISTS notes(id INTEGER PRIMARY KEY, task INTEGER NOT NULL REFERENCES tasks(id) ON DELETE CASCADE, at TEXT NOT NULL, body TEXT NOT NULL, images TEXT NOT NULL)");
        }
        else if (db.Run("PRAGMA integrity_check").Single()[0] != "ok" || db.Run("PRAGMA foreign_key_check").Count != 0)
            throw new InvalidDataException("备份文件已损坏");
        Prepare(db);
        db.Run("CREATE TABLE IF NOT EXISTS day_notes(id INTEGER PRIMARY KEY, day TEXT NOT NULL, at TEXT NOT NULL, body TEXT NOT NULL, images TEXT NOT NULL, positions TEXT NOT NULL)");
        Reload();
    }
    public void Reload()
    {
        using var db = new Sql(Database);
        var styles = db.Run("SELECT key,style FROM styles").ToDictionary(x => x[0], x => x[1]);
        var flags = db.Run("SELECT kind,ref,removed,star,removedOn FROM flags").ToDictionary(x => x[0] + x[1]);
        bool Removed(string key) => flags.TryGetValue(key, out var f) && f[2] == "1";
        Tags = db.Run("SELECT name,color FROM labels ORDER BY name").ToDictionary(r => r[0], r => int.Parse(r[1]));
        RemovedNotes = new List<Memo>();
        var all = db.Run(@"SELECT t.id,t.title,t.day,t.done,t.tag,t.priority,t.alarm,t.sent,t.state,t.due,t.series,t.origin,t.seconds,
                coalesce(r.cycle,0),r.start,r.stop,r.weekdays,r.monthday,t.createdAt FROM tasks t LEFT JOIN rules r ON r.id=t.series AND r.active=1
                ORDER BY day, CASE WHEN rankno=0 THEN 2147483647 ELSE rankno END,t.priority DESC,t.id")
            .Select(r => new Todo
            {
                Id = long.Parse(r[0]),
                Title = r[1],
                CreatedAt = string.IsNullOrEmpty(r[18]) ? (DateTimeOffset?)null :
                    DateTimeOffset.ParseExact(r[18], "O", CultureInfo.InvariantCulture, DateTimeStyles.None),
                Day = DateTime.ParseExact(r[2], "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Done = r[3] == "1",
                Tag = r[4],
                Priority = int.Parse(r[5]),
                Alarm = r[6],
                Sent = r[7] == "1",
                State = r[3] == "1" ? 2 : int.Parse(r[8]),
                Due = r[9],
                Series = long.Parse(r[10]),
                Origin = r[11],
                Seconds = int.Parse(r[12]),
                Cycle = int.Parse(r[13]),
                RuleStart = string.IsNullOrEmpty(r[14]) ? null : ParseDay(r[14]),
                RuleStop = string.IsNullOrEmpty(r[15]) ? null : ParseDay(r[15]),
                Weekdays = r[13] == "2" ? (r[16] == "0" ? WeekBit(ParseDay(r[14])) : int.Parse(r[16])) : 0,
                MonthDay = r[13] == "3" ? (r[17] == "0" ? ParseDay(r[14]).Day : int.Parse(r[17])) : 0,
                Color = Tags.TryGetValue(r[4], out int color) ? color : 0
            }).ToList();
        var map = all.ToDictionary(x => x.Id);
        bool InTrash(Memo n)
        {
            var key = n.Kind + n.Id;
            if (styles.TryGetValue(key, out string style)) n.Style = style;
            n.Star = flags.TryGetValue(key, out var f) && f[3] == "1";
            if (!Removed(key)) return false;
            RemovedNotes.Add(n);
            return true;
        }
        string positions = HasPositions(db) ? "positions" : "''";
        Memo Read(string[] r)
        {
            var files = r[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (files.Any(f => !ValidImage(f))) throw new InvalidDataException("图片名称无效");
            return new Memo
            {
                Id = long.Parse(r[0]),
                At = DateTime.ParseExact(r[2], "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Body = r[3],
                Images = files,
                Positions = Memo.CheckPositions(r[3], files.Length, string.IsNullOrEmpty(r[5]) ? null : r[5].Split(',').Select(int.Parse).ToArray())
            };
        }
        foreach (var r in db.Run("SELECT id,task,at,body,images," + positions + " FROM notes ORDER BY id DESC"))
        {
            var note = Read(r);
            note.Task = map[long.Parse(r[1])];
            if (!InTrash(note)) note.Task.Notes.Add(note);
        }
        var journal = new List<Memo>();
        if (db.Run("PRAGMA table_info(day_notes)").Count > 0)
        {
            foreach (var r in db.Run("SELECT id,day,at,body,images,positions FROM day_notes ORDER BY id DESC"))
            {
                var note = Read(r);
                note.JournalDay = DateTime.ParseExact(r[1], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!InTrash(note)) journal.Add(note);
            }
        }
        DayNotes = journal.ToLookup(n => n.Day);
        RemovedTasks = all.Where(t => Removed("t" + t.Id)).ToList();
        Items = all.Where(t => !Removed("t" + t.Id)).ToList();
        TrashItems = RemovedTasks.Select(t => new TrashItem(t, null, ParseDay(flags["t" + t.Id][4])))
            .Concat(RemovedNotes.Select(n => new TrashItem(null, n, ParseDay(flags[n.Kind + n.Id][4]))))
            .OrderByDescending(entry => entry.Deleted).ToArray();
        Revision++;
    }
    static bool ValidImage(string f) => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f), "N", out _) && Path.GetExtension(f) == ".png" && f.Length == 36;
    public string Picture(string name) => Path.Combine(Images, name);
    // Store the wall clock and offset at first save, even for a different planned day.
    static string CreationStamp() => DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture);

    public long SaveTask(long id, string title, DateTime day)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("请填写待办名称");
        using var db = new Sql(Database);
        string d = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (id == 0) db.Run("INSERT INTO tasks(title,day,createdAt) VALUES(?,?,?)", title.Trim(), d, CreationStamp());
        else db.Run(@"UPDATE tasks SET title=?,day=?,rankno=CASE WHEN day=? THEN rankno ELSE 0 END,
            sent=CASE WHEN day=? THEN sent ELSE 0 END WHERE id=?", title.Trim(), d, d, d, id);
        return id == 0 ? db.Last : id;
    }
    public void Toggle(long id)
    {
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        var old = db.Run("SELECT done,state FROM tasks WHERE id=?", id).Single();
        db.Run("UPDATE tasks SET done=1-done,state=0 WHERE id=?", id);
        db.Run("COMMIT");
        Remember("勾选待办", c => c.Run("UPDATE tasks SET done=?,state=? WHERE id=?", old[0], old[1], id));
    }
    public void DeleteTask(long id) => Mark("t", id, true);
    public void DeleteMemo(Memo note) => Mark(note.Kind, note.Id, true);
    static bool HasPositions(Sql db) => db.Run("PRAGMA table_info(notes)").Any(row => row[1] == "positions");
    public void SaveNote(long id, long task, string body, IEnumerable<string> images, int[] offsets = null, DateTime? day = null, string style = "")
    {
        if (day.HasValue != (task == 0)) throw new ArgumentException("心笺需要关联日期或待办");
        var list = images.ToArray();
        if (string.IsNullOrWhiteSpace(body) && list.Length == 0) throw new ArgumentException("请写下心笺或添加图片");
        if (list.Any(x => !ValidImage(x))) throw new ArgumentException("图片名称无效");
        var names = string.Join(",", list);
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        string positions = string.Join(",", Memo.CheckPositions(body, list.Length, offsets));
        void Finish()
        {
            string entry = (day.HasValue ? "d" : "n") + (id == 0 ? db.Last : id);
            db.Run("INSERT OR REPLACE INTO styles VALUES(?,?)", entry, style);
            string key = DraftKey(task, day, id);
            db.Run("DELETE FROM drafts WHERE key=?", key);
            db.Run("DELETE FROM styles WHERE key=?", "q" + key);
            db.Run("COMMIT");
        }
        if (day.HasValue)
        {
            db.Run("CREATE TABLE IF NOT EXISTS day_notes(id INTEGER PRIMARY KEY, day TEXT NOT NULL, at TEXT NOT NULL, body TEXT NOT NULL, images TEXT NOT NULL, positions TEXT NOT NULL)");
            string date = day.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (id == 0) db.Run("INSERT INTO day_notes(day,at,body,images,positions) VALUES(?,?,?,?,?)", date, DateTime.Now.ToString("O"), body, names, positions);
            else db.Run("UPDATE day_notes SET body=?,images=?,positions=? WHERE id=? AND day=?", body, names, positions, id, date);
            Finish();
            return;
        }
        if (!HasPositions(db)) db.Run("ALTER TABLE notes ADD COLUMN positions TEXT NOT NULL DEFAULT ''");
        if (id == 0) db.Run("INSERT INTO notes(task,at,body,images,positions) VALUES(?,?,?,?,?)", task, DateTime.Now.ToString("O"), body, names, positions);
        else db.Run("UPDATE notes SET body=?,images=?,positions=? WHERE id=?", body, names, positions, id);
        Finish();
    }
    public void Daily(DateTime day)
    {
        var path = Path.Combine(Backups, "daily-" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".db");
        if (File.Exists(path)) { CleanTrashImages(); return; }
        File.Copy(Database, path + ".tmp", true);
        File.Move(path + ".tmp", path);
        foreach (string f in Directory.GetFiles(Backups, "daily-????-??-??.db").OrderByDescending(x => x).Skip(30)) File.Delete(f);
        CleanTrashImages(true);
    }
    public void Export(string path)
    {
        var tmp = path + ".partial";
        try
        {
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(Database, "todo.db");
                if (File.Exists(Cover)) zip.CreateEntryFromFile(Cover, "cover.jpg");
                if (File.Exists(Settings)) zip.CreateEntryFromFile(Settings, "settings.json");
                foreach (var f in AllImages())
                    zip.CreateEntryFromFile(Picture(f), "images/" + f);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public void Restore(string path)
    {
        string temp = Path.Combine(Root, "restore-" + Guid.NewGuid().ToString("N"));
        string staged = Path.Combine(temp, "data");
        Directory.CreateDirectory(Path.Combine(staged, "images"));
        try
        {
            if (Path.GetExtension(path).Equals(".db", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(path, Path.Combine(staged, "todo.db"));
                if (File.Exists(Cover)) File.Copy(Cover, Path.Combine(staged, "cover.jpg"));
                if (File.Exists(Settings)) File.Copy(Settings, Path.Combine(staged, "settings.json"));
                foreach (var f in Directory.GetFiles(Images, "*.png")) File.Copy(f, Path.Combine(staged, "images", Path.GetFileName(f)));
            }
            else
            {
                using var zip = ZipFile.OpenRead(path);
                foreach (var e in zip.Entries)
                {
                    string name = e.FullName;
                    if (name != "todo.db" && name != "cover.jpg" && name != "settings.json" && !(name.StartsWith("images/", StringComparison.Ordinal) && ValidImage(name.Substring(7))))
                        throw new InvalidDataException("不是拾记备份");
                    e.ExtractToFile(Path.Combine(staged, name));
                }
            }
            var test = new Store(temp, false);
            Options.Load(test.Settings);
            foreach (var image in test.AllImages())
            {
                if (File.Exists(test.Picture(image))) continue;
                var saved = Path.Combine(BackupImages, image);
                if (Path.GetExtension(path).Equals(".db", StringComparison.OrdinalIgnoreCase) && File.Exists(saved))
                    File.Copy(saved, test.Picture(image));
                else throw new IOException("缺少心笺图片，恢复已取消");
            }
            var old = Path.Combine(Backups, "before-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            Directory.Move(Data, old);
            try { Directory.Move(staged, Data); }
            catch { Directory.Move(old, Data); throw; }
            history.Clear();
            filled.Clear();
            Reload();
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}
