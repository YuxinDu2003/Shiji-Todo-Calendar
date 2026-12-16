using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Shiji;

sealed class TrashItem
{
    public readonly Todo Task;
    public readonly Memo Note;
    public readonly DateTime Deleted;
    public string Kind => Note?.Kind ?? "t";
    public long Id => Task?.Id ?? Note.Id;

    public TrashItem(Todo task, Memo note, DateTime deleted)
    {
        Task = task; Note = note; Deleted = deleted;
    }
    public int? Remaining(DateTime today, int days)
    {
        if (days < 0 || !Options.ValidRetention(days)) return null;
        return Math.Max(0, days - Math.Max(0, (today.Date - Deleted).Days));
    }
}

sealed partial class Store
{
    public TrashItem[] TrashItems { get; private set; }

    static void SetRemoved(Sql db, string kind, long id, bool removed)
    {
        db.Run("INSERT OR IGNORE INTO flags(kind,ref) VALUES(?,?)", kind, id);
        db.Run("UPDATE flags SET removed=?1,removedOn=?2 WHERE kind=?3 AND ref=?4 AND removed<>?1",
            removed ? 1 : 0, removed ? Iso(DateTime.Today) : "", kind, id);
    }

    public TrashItem[] Expired(DateTime today, int days) =>
        TrashItems.Where(entry => entry.Remaining(today, days) == 0).ToArray();

    public int Maintain(DateTime today, int days)
    {
        Daily(today);
        return Purge(Expired(today, days));
    }

    // A separately deleted note can also belong to a deleted task. Count it once.
    sealed class Contents
    {
        public readonly HashSet<Todo> Tasks = new();
        public readonly HashSet<Memo> Notes = new();
        public readonly HashSet<string> Drafts = new();
        public readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase);
        public long TextBytes;

        public Contents(Store store, Sql db, IEnumerable<TrashItem> entries)
        {
            void Count(params string[] fields)
            {
                foreach (var field in fields) TextBytes += Encoding.UTF8.GetByteCount(field ?? "");
            }
            foreach (var item in entries)
            {
                if (item.Note != null) Notes.Add(item.Note);
                else Tasks.Add(item.Task);
            }
            foreach (var task in Tasks)
            {
                Count(task.Title, task.Tag, task.Alarm, task.Due);
                Notes.UnionWith(task.Notes);
                Drafts.Add(DraftKey(task.Id, null, 0));
            }
            Notes.UnionWith(store.RemovedNotes.Where(n => n.Task != null && Tasks.Contains(n.Task)));
            foreach (var note in Notes)
            {
                Count(note.Body, note.Style);
                Images.UnionWith(note.Images);
                Drafts.Add(DraftKey(note.Task?.Id ?? 0, note.JournalDay, note.Id));
            }
            foreach (var row in db.Run(@"SELECT d.key,d.body,d.images,s.style FROM drafts d
                LEFT JOIN styles s ON s.key='q'||d.key"))
            {
                if (!Drafts.Contains(row[0])) continue;
                Count(row[1], row[3]);
                Images.UnionWith(row[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            }
            if (Images.Any(f => !ValidImage(f))) throw new InvalidDataException("回收站图片名无效");
        }
    }

    public (long bytes, int photos) TrashSize()
    {
        if (TrashItems.Length == 0) return (0, 0);
        using var db = new Sql(Database);
        var contents = new Contents(this, db, TrashItems);
        long bytes = contents.TextBytes;
        int photos = 0;
        foreach (var file in contents.Images)
        {
            var info = new FileInfo(Picture(file));
            if (info.Exists) { bytes += info.Length; photos++; }
        }
        return (bytes, photos);
    }

    public int Purge(IEnumerable<TrashItem> selection)
    {
        var entries = selection.Distinct().ToArray();
        if (entries.Length == 0) return 0;
        var current = new HashSet<TrashItem>(TrashItems);
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        foreach (var entry in entries)
        {
            if (!current.Contains(entry) || db.Run(@"SELECT 1 FROM flags
                WHERE kind=? AND ref=? AND removed=1 AND removedOn=?", entry.Kind, entry.Id, Iso(entry.Deleted)).Count == 0)
                throw new InvalidOperationException("回收站内容已变动，请重新打开后再试。");
        }
        var contents = new Contents(this, db, entries);
        foreach (var key in contents.Drafts)
        {
            db.Run("DELETE FROM drafts WHERE key=?", key);
            db.Run("DELETE FROM styles WHERE key=?", "q" + key);
        }
        foreach (var note in contents.Notes)
        {
            db.Run("DELETE FROM styles WHERE key=?", note.Kind + note.Id);
            db.Run("DELETE FROM flags WHERE kind=? AND ref=?", note.Kind, note.Id);
            db.Run(note.JournalDay.HasValue ? "DELETE FROM day_notes WHERE id=?" : "DELETE FROM notes WHERE id=?", note.Id);
        }
        foreach (var task in contents.Tasks)
        {
            // Keep just the scheduled date so Populate cannot recreate this occurrence.
            if (task.Series != 0)
                db.Run("INSERT OR IGNORE INTO omitted VALUES(?,?)", task.Series, task.Origin);
            db.Run("DELETE FROM flags WHERE kind='t' AND ref=?", task.Id);
            db.Run("DELETE FROM tasks WHERE id=?", task.Id);
        }
        foreach (var file in contents.Images)
            db.Run("INSERT OR IGNORE INTO pending_images VALUES(?)", file);
        db.Run("COMMIT");
        history.Clear();
        Reload();
        if (contents.Images.Count > 0)
        {
            try { CleanTrashImages(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                throw new IOException("记录已清理，部分图片暂时无法处理，下次启动时会重试。" + Environment.NewLine + ex.Message, ex);
            }
        }
        return entries.Length;
    }

    string BackupImages => Path.Combine(Backups, "db-images");

    // Daily .db backups originally depended on files in data/images. Keep one
    // copy for backups that still reference a purged photo until they rotate out.
    HashSet<string> BackupPhotos()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.GetFiles(Backups, "daily-????-??-??.db")
            .Concat(Directory.GetFiles(Backups, "before-*.db")))
        {
            using var db = new Sql(path);
            foreach (var row in db.Run("SELECT name FROM sqlite_master WHERE type='table' AND name IN ('drafts','notes','day_notes')"))
                foreach (var files in db.Run("SELECT images FROM " + row[0] + " WHERE images<>''"))
                    result.UnionWith(files[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        }
        return result;
    }

    // Files are handled only after COMMIT. A locked file or interrupted move
    // stays queued and is checked again on the next maintenance pass.
    public void CleanTrashImages(bool rotate = false)
    {
        using var db = new Sql(Database);
        var pending = db.Run("SELECT name FROM pending_images").Select(r => r[0]).ToArray();
        bool trim = rotate && Directory.Exists(BackupImages);
        if (pending.Length == 0 && !trim) return;
        var kept = BackupPhotos();
        if (trim)
        {
            foreach (var file in Directory.GetFiles(BackupImages, "*.png"))
                if (ValidImage(Path.GetFileName(file)) && !kept.Contains(Path.GetFileName(file))) File.Delete(file);
        }
        if (pending.Length == 0) return;
        var live = new HashSet<string>(AllImages(db), StringComparer.OrdinalIgnoreCase);
        db.Run("BEGIN IMMEDIATE");
        foreach (string file in pending)
        {
            if (!ValidImage(file)) throw new InvalidDataException("回收站图片名无效");
            string path = Picture(file);
            if (!live.Contains(file) && File.Exists(path))
            {
                var saved = Path.Combine(BackupImages, file);
                if (kept.Contains(file) && !File.Exists(saved))
                {
                    Directory.CreateDirectory(BackupImages);
                    File.Move(path, saved);
                }
                else File.Delete(path);
            }
            db.Run("DELETE FROM pending_images WHERE name=?", file);
        }
        db.Run("COMMIT");
    }
}
