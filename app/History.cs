using System;
using System.Collections.Generic;
using System.Linq;

namespace Shiji;

sealed partial class Store
{
    // Only record inverse edits after COMMIT. Never replace the database to undo
    // a UI action: drafts, new notes and focus sessions can change independently.
    readonly List<(string name, Action<Sql> apply, string key)> history = new();
    public string UndoName => history.Count == 0 ? null : history[history.Count - 1].name;
    public string UndoKey => history.Count == 0 ? null : history[history.Count - 1].key;
    void Remember(string name, Action<Sql> apply, string key = null)
    {
        if (history.Count >= 20) history.RemoveAt(0);
        history.Add((name, apply, key));
    }
    public bool Undo()
    {
        if (history.Count == 0) return false;
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        history[history.Count - 1].apply(db);
        db.Run("COMMIT");
        history.RemoveAt(history.Count - 1);
        Reload();
        return true;
    }

    static Action<Sql> PreviousTask(Sql db, long id, string label, string title, DateTime day,
        int priority, int state, DateTime? due, string alarm, int color)
    {
        var row = db.Run("SELECT title,day,tag,priority,state,due,alarm,sent,done,rankno FROM tasks WHERE id=?", id).Single();
        var oldColor = db.Run("SELECT color FROM labels WHERE name=?", label).FirstOrDefault();
        if (row[0] == title && row[1] == Iso(day) && row[2] == label && row[3] == priority.ToString() &&
            (row[8] == "1" ? state == 2 : row[4] == state.ToString()) && row[5] == (due.HasValue ? Iso(due.Value) : "") &&
            row[6] == alarm && row[8] == (state == 2 ? "1" : "0") &&
            (label == "" || oldColor?[0] == color.ToString())) return null;
        return connection =>
        {
            connection.Run(@"UPDATE tasks SET title=?,day=?,tag=?,priority=?,state=?,due=?,alarm=?,
                sent=CASE WHEN day=? AND alarm=? THEN sent ELSE ? END,done=?,rankno=? WHERE id=?",
                row[0], row[1], row[2], row[3], row[4], row[5], row[6], row[1], row[6], row[7], row[8], row[9], id);
            if (oldColor != null) connection.Run("UPDATE labels SET color=? WHERE name=?", oldColor[0], label);
            else if (label != "") connection.Run(@"DELETE FROM labels WHERE name=?
                AND NOT EXISTS(SELECT 1 FROM tasks WHERE tag=?) AND NOT EXISTS(SELECT 1 FROM rules WHERE tag=?)",
                label, label, label);
        };
    }

    static void RestoreDates(Sql db, IEnumerable<string[]> rows)
    {
        foreach (var row in rows)
            db.Run(@"UPDATE tasks SET day=?,rankno=?,sent=CASE WHEN day=? THEN sent ELSE ? END WHERE id=?",
                row[1], row[2], row[1], row[3], row[0]);
    }

    public int Carry(IEnumerable<long> ids, DateTime today, DateTime destination)
    {
        today = today.Date; destination = destination.Date;
        if (destination != today && destination != today.AddDays(1))
            throw new ArgumentException("只能顺延到今天或明天。");
        Populate(destination);
        var wanted = new HashSet<string>(ids.Select(id => id.ToString()));
        using var db = new Sql(Database);
        db.Run("BEGIN IMMEDIATE");
        const string active = "NOT EXISTS(SELECT 1 FROM flags WHERE kind='t' AND ref=tasks.id AND removed=1)";
        var occupied = new HashSet<string>(db.Run("SELECT series FROM tasks WHERE day=? AND series>0 AND state<>4 AND " + active,
            Iso(destination)).Select(r => r[0]));
        var changed = new List<string[]>();
        var rows = db.Run(@"SELECT id,day,rankno,sent,series FROM tasks WHERE day<? AND done=0 AND state<>4 AND " +
            active + " ORDER BY day DESC,id", Iso(today));
        foreach (var row in rows)
        {
            if (!wanted.Contains(row[0]) || (row[4] != "0" && !occupied.Add(row[4]))) continue;
            db.Run("UPDATE tasks SET day=?,sent=0,rankno=0 WHERE id=?", Iso(destination), row[0]);
            changed.Add(row);
        }
        db.Run("COMMIT");
        if (changed.Count > 0)
        {
            Remember($"顺延 {changed.Count} 项待办", c => RestoreDates(c, changed));
            Reload();
        }
        return changed.Count;
    }
}
