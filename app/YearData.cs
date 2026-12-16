using System;
using System.Collections.Generic;
using System.Linq;

namespace Shiji;

sealed class YearData
{
    public int Year, Completed, Total, FullDays, WrittenDays;
    public long FocusSeconds;
    public int[] MonthlyDone = new int[12];
    public DayProgress[][] Months = new DayProgress[12][];
    public Memo[] Notes;
    public int[] PeakMonths => Completed == 0 ? Array.Empty<int>() :
        Enumerable.Range(1, 12).Where(m => MonthlyDone[m - 1] == MonthlyDone.Max()).ToArray();
}

sealed partial class Store
{
    public YearData Yearbook(int year, DateTime asOf)
    {
        if (year < 2 || year > 9998) throw new ArgumentOutOfRangeException(nameof(year));
        var first = new DateTime(year, 1, 1);
        var last = first.AddYears(1).AddDays(-1);
        if (asOf.Date < last) last = asOf.Date;
        bool Within(DateTime d) => d >= first && d <= last;
        var tasks = Items.Where(t => Within(t.Day) && t.State != 4).ToList();

        // Count unvisited recurring dates without writing months of old tasks into
        // the live calendar. A moved or recycled occurrence still owns its origin.
        var known = new HashSet<string>(Items.Concat(RemovedTasks).Where(t => t.Series > 0)
            .Select(t => t.Series + ":" + t.Origin));
        using (var db = new Sql(Database))
        {
            foreach (var excluded in db.Run("SELECT series,origin FROM omitted WHERE origin BETWEEN ? AND ?", Iso(first), Iso(last)))
                known.Add(excluded[0] + ":" + excluded[1]);
            foreach (var r in db.Run("SELECT id,start,cycle,stop,weekdays,monthday FROM rules WHERE active=1"))
            {
                var end = r[3] == "" ? last : ParseDay(r[3]);
                foreach (var day in Dates(ParseDay(r[1]), int.Parse(r[2]), first, end < last ? end : last,
                    int.Parse(r[4]), int.Parse(r[5])))
                    if (!known.Contains(r[0] + ":" + Iso(day))) tasks.Add(new Todo { Day = day });
            }
        }
        var yearNotes = Notes.Where(n => Within(n.Day)).OrderBy(n => n.Day).ThenBy(n => n.At).ToArray();
        var result = new YearData
        {
            Year = year, Total = tasks.Count, Completed = tasks.Count(t => t.Done),
            FocusSeconds = tasks.Sum(t => (long)t.Seconds), Notes = yearNotes,
            WrittenDays = yearNotes.Select(n => n.Day).Distinct().Count()
        };
        var byDay = tasks.ToLookup(t => t.Day);
        for (int month = 1; month <= 12; month++)
        {
            var days = Enumerable.Range(1, DateTime.DaysInMonth(year, month))
                .Select(d => new DayProgress(byDay[new DateTime(year, month, d)])).ToArray();
            result.Months[month - 1] = days;
            result.MonthlyDone[month - 1] = days.Sum(p => p.Done);
            result.FullDays += days.Count(p => p.Complete);
        }
        return result;
    }
}
