// Types du jeu et lecture du calendrier remplacés pour essayer hors jeu les semaines envoyées (Phase10WeekRecords).
using System;
using System.Collections.Generic;
using System.Linq;

namespace FM.UI
{
    internal sealed class CalendarReference { }
}

namespace FM.GamePlugin
{
    internal static class Absent { }
}

namespace FM27Explorer
{
    internal static class GameDate
    {
        public static DateTime? Date;
    }

    internal static class Phase10Journal
    {
        internal static void Forget(string team, string monday, string file, string kind) { }
    }

    internal static class Phase10Verify
    {
        internal sealed class Acc
        {
            internal int DaysRead, DatesOk, Events;
            internal readonly Dictionary<string, int> Categories = new();
        }

        internal static int Reads;
        internal static Func<Acc> Next = () => new Acc();

        internal static Acc ReadQuick(FM.UI.CalendarReference calendar, DateTime monday) { Reads++; return Next(); }
        internal static string CategoriesOf(Acc acc) => string.Join("|", acc.Categories.Select(c => c.Key + c.Value));
        internal static Func<string> NextVerdict = () => "CONFORME (heuristique)";
        internal static string Verdict(string file, Acc acc) => NextVerdict();
        internal static Func<string> Name = () => null;   // v254g : nom du programme posé, lu dans le calendrier
        internal static string ScheduleName(FM.UI.CalendarReference calendar, DateTime monday) => Name();
    }
}
