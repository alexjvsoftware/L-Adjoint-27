// v254f : trêve de l'effectif pour la pré-saison automatique (règle décidée le 24/12/2026).
// Lit, pour l'équipe 1, le texte de semaine du calendrier (Phase10Verify.WeekOverride) des semaines qui précèdent le premier
// match officiel ; Phase10Rules.AfterTreve en tire le premier lundi sans trêve. Lecture seule : les projections du module,
// déjà utilisées pour relire les matchs. Les textes lus sont gardés pour la date de jeu ; une nouvelle date les relit.
// Tant qu'une semaine n'est pas lue, la prépa attend (20 s au plus) plutôt que d'envoyer un programme qu'elle corrigerait
// ensuite ; passé ce délai, la règle d'avant s'applique (six semaines avant le premier officiel), et le journal le dit.
using System;
using System.Collections.Generic;
using System.Globalization;
using FM.UI;

namespace FM27Explorer;

internal static class PrepaTreve
{
    private const int Grace = 20000;
    private static readonly Dictionary<DateTime, string> Known = new();
    private static readonly HashSet<string> Logged = new(StringComparer.Ordinal);
    private static string _key = "";
    private static long _since;
    private static CalendarReference _cal;
    private static long _calDref;

    // Une nouvelle date de jeu, un autre premier officiel ou une autre partie : tout est relu
    internal static void Begin(DateTime firstOfficial)
    {
        var main = TeamFixtures.Teams.Find(t => t.Type == 0);
        long dref = main?.Dref ?? 0;
        var date = GameDate.Date.HasValue ? GameDate.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        var key = CalendarRefs.SessionId() + "|" + dref + "|" + date + "|" + firstOfficial.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (key == _key) return;
        _key = key;
        Known.Clear();
        _since = Environment.TickCount64;
        if (dref != _calDref) { _cal = null; _calDref = dref; }
    }

    internal static bool GraceOver => Environment.TickCount64 - _since >= Grace;

    // Texte de la semaine de ce lundi : "" séances normales, autre texte = trêve, null = pas encore lu
    internal static string Text(DateTime monday)
    {
        monday = monday.Date;
        if (Known.TryGetValue(monday, out var known)) return known;
        try
        {
            if (_cal == null)
            {
                var main = TeamFixtures.Teams.Find(t => t.Type == 0);
                if (main == null) return null;
                _cal = CalendarRefs.For(main);
                if (_cal == null) return null;
            }
            var text = Phase10Verify.WeekOverride(_cal, monday);
            if (text == null) return null;
            Known[monday] = text;
            if (text.Trim().Length > 0 && Logged.Add(_calDref + "|" + monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
                Plugin.L.LogMessage("PREPA trêve : semaine du " + monday.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                                    + " en trêve (« " + text.Trim() + " »).");
            return text;
        }
        catch { return null; }
    }

    // Nouvelle partie : la référence du calendrier appartenait à l'ancienne
    internal static void Reset()
    {
        _key = ""; _cal = null; _calDref = 0; Known.Clear(); Logged.Clear();
    }
}
