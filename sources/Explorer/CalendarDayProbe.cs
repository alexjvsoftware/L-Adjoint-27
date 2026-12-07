// Phase 10 — sonde LECTURE SEULE des événements du calendrier d'entraînement.
// Mécanisme identique à Save My Time : TrainingScheduleWeek.<jour> contient une Record
// avec la date (1131498817) et une liste d'événements (1764833643) dont le type 1001
// correspond à un match. Permet de comparer avec team.FixtureList.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class CalendarDayProbe
{
    private const uint DateKey = 1131498817u, EventsKey = 1764833643u, MatchType = 1332900694u;
    private static readonly string[] Days = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> Kept = new();
    private static Bindings _b;
    private static Bindings.Key[] _dayKeys;
    private static string _root;
    private static bool _built, _done;

    private static Bindings.Key Bind(string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = _b.Bind(ref span, (Il2CppSystem.Object)(object)_b, cb);
        Kept[key] = cb;
        return key;
    }

    private static void Create(string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = _b.Create(ref span, Bindings.NodeFlags.None);
        _b.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
    }

    internal static void Tick()
    {
        if (_done || !GameDate.Date.HasValue || TeamFixtures.Teams.Count == 0) return;
        try
        {
            if (!_built)
            {
                BindingSubsystem subsystem = default;
                if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return;
                _b = subsystem;
                var team = TeamFixtures.Teams.Find(t => t.Type == 0) ?? TeamFixtures.Teams[0];
                // Prendre la vraie référence vue dans l'UI si disponible : elle expose
                // les enfants TrainingScheduleWeek, contrairement à une référence reconstruite.
                var cal = Phase10Capture.CalendarTarget != null
                    ? Phase10Capture.CalendarTarget.TryCast<FM.UI.CalendarReference>()
                    : CalendarRefs.For(team);
                if (cal == null) return;
                _root = "ScoutCalendarDay" + Guid.NewGuid().ToString("N");
                Create(_root, TypedValue.Create(""));
                Create(_root + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(new FM.GamePlugin.GameDate(
                    new Il2CppSystem.DateTime(GameDate.Date.Value.Year, GameDate.Date.Value.Month, GameDate.Date.Value.Day))));
                Create(_root + ".calendar", TypedValue.Create(cal));
                _dayKeys = new Bindings.Key[7];
                for (int i = 0; i < 7; i++)
                    _dayKeys[i] = Bind(_root + ".calendar.TrainingScheduleWeek." + Days[i]);
                _built = true;
                return;
            }

            int[] counts = new int[7];
            string[] dates = new string[7];
            for (int i = 0; i < 7; i++)
            {
                var k = _dayKeys[i];
                var v = _b.Get(ref k);
                if (v == null || v.IsNull) continue;
                var rec = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
                if (rec == null) continue;
                var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                if (d.ContainsKey(DateKey))
                {
                    var dv = d[DateKey];
                    var gd = dv.Get<FM.GamePlugin.GameDate>();
                    var dt = FM.GamePlugin.GameDate.ToDateTime(gd);
                    dates[i] = dt.Year + "-" + dt.Month.ToString("00") + "-" + dt.Day.ToString("00");
                }
                if (!d.ContainsKey(EventsKey)) continue;
                var ev = ((Il2CppObjectBase)d[EventsKey].Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
                if (ev == null) continue;
                foreach (var item in ev)
                {
                    var e = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
                    if (e == null) continue;
                    var ed = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)e;
                    if (ed.ContainsKey(MatchType) && ed[MatchType].AsString() == "1001") counts[i]++;
                }
            }
            var sb = new StringBuilder("CALENDAR DAY PROBE | gameDate=" + GameDate.Date.Value.ToString("yyyy-MM-dd") + "\n");
            foreach (var path in new[] { "game.NextManagedFixture", "game.NextFixture", "game.GameSummaryDate",
                                         "game.GameCurrentManagerClubTeam.NextFixture" })
            {
                try
                {
                    var k = Bind(path);
                    var v = _b.Get(ref k);
                    sb.Append("GLOBAL ").Append(path).Append(" = ")
                      .Append(v == null || v.IsNull ? "null" : (v.AsString() ?? "")).Append('\n');
                }
                catch (Exception e) { sb.Append("GLOBAL ").Append(path).Append(" | ERREUR ").Append(e.GetType().Name).Append('\n'); }
            }
            for (int i = 0; i < 7; i++)
                sb.Append(Days[i]).Append(" | ").Append(dates[i] ?? "?").Append(" | matchEvents=").Append(counts[i]).Append('\n');
            File.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_CALENDAR_DAYS.txt"), sb.ToString(), Encoding.UTF8);
            if (counts != null && Array.Exists(counts, c => c > 0) && Array.Exists(dates, d => d != null)) _done = true;
        }
        catch { }
    }
}
