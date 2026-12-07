// Calendrier des programmes (v240) : des phases « de telle date à telle date, cette équipe suit tel programme ».
// Partagé entre le plugin (qui l'applique semaine par semaine) et la fenêtre de réglages (qui l'édite) : aucune
// dépendance au jeu ni à une version de .NET. Fichier : fm27_calendrier.txt, une phase par ligne :
//   phase=<carrière>|<équipe>|<début>|<fin>|<programme>[|<style>]
// carrière : « * » (toutes) ou l'identité lue par le module (entraîneur/équipe) ; équipe : 1, 2 ou jeunes ;
// début et fin : AAAA-MM-JJ (date du jeu, fin comprise) ; programme : un des programmes de l'équipe, jamais « off ».
// style (v241c, facultatif) : « efficacite » (Belle fiche) ou « fulldev » (Dev Meta), seulement pour le programme « matches » ;
// absent : le style réglé dans l'onglet Entraînement.
// Une ligne refusée l'est avec sa raison, visible dans la fenêtre et dans le journal ; rien n'est appliqué de travers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FM27Explorer;

internal sealed class CalendarPhase
{
    internal string Career = "*", Team = "1", Mode = "matches", Style = "";
    internal DateTime Start, End;
    internal int Line;   // numéro de ligne dans le fichier (1 pour la première), 0 si créée dans la fenêtre

    internal CalendarPhase Copy() => (CalendarPhase)MemberwiseClone();
}

internal sealed class CalendarFile
{
    internal readonly List<CalendarPhase> Phases = new List<CalendarPhase>();
    internal readonly List<string> Refused = new List<string>();      // « ligne 4 : raison »
    internal readonly List<string[]> RefusedLines = new List<string[]>();   // { texte brut, raison } : gardés par la fenêtre
}

internal static class CalendarPhases
{
    internal const string FileName = "fm27_calendrier.txt";
    internal const string CareerFileName = "fm27_carriere.txt";   // écrit par le module : « carriere=… » (entraîneur/équipe vus)
    internal const string AllCareers = "*";
    internal static readonly string[] Teams = { "1", "2", "jeunes" };
    internal static readonly string[] Styles = { "", "efficacite", "fulldev" };   // "" : celui de l'onglet Entraînement

    private static readonly string[] Common = { "matches", "physical", "semipro", "semiprep", "prep1", "prep2", "prep36" };

    // Programmes permis à une équipe dans le calendrier (« off » se règle dans l'onglet Entraînement, pas par dates)
    internal static string[] ModesFor(string team) =>
        team == "jeunes" ? new[] { "youth", "myyouth" }.Concat(Common).ToArray() : Common;

    // v241e : les trois programmes de la prépa chaînée : celui du pack d'AlexJeuVideal ou, à défaut, le même rôle créé par la personne
    // (semaine 1, semaine 2, semaines 3 à 6). Sans eux dans le dossier des programmes du jeu, la prépa ne peut pas s'appliquer.
    internal static readonly string[][] PrepaRoles =
    {
        new[] { "PREP - Dim - SEM 1 - AJV.fmf", "PREPA SEM 1.fmf" },
        new[] { "PREP - Dim - SEM 2 - AJV.fmf", "PREPA SEM 2.fmf" },
        new[] { "PREP - Mer Dim - SEM 3-6 - AJV.fmf", "PREPA SEM 3-6.fmf" },
    };

    // Rôles de prépa dont aucun des deux fichiers n'existe (texte lisible) ; vide si tout est là
    internal static List<string> MissingPrepa(Func<string, bool> exists) =>
        PrepaRoles.Where(r => !r.Any(exists)).Select(r => r[0] + " / " + r[1]).ToList();

    internal static DateTime FirstMonday(DateTime start)
    {
        var d = start.Date;
        int dow = ((int)d.DayOfWeek + 6) % 7;   // lundi = 0
        return dow == 6 ? d.AddDays(1) : d.AddDays(-dow);   // un dimanche ouvre la semaine suivante
    }

    internal static DateTime LastMonday(DateTime end)
    {
        var d = end.Date;
        return d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    }

    internal static bool TryDate(string text, out DateTime date) =>
        DateTime.TryParseExact((text ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    internal static string DateText(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static string Format(CalendarPhase p) =>
        "phase=" + p.Career + "|" + p.Team + "|" + DateText(p.Start) + "|" + DateText(p.End) + "|" + p.Mode
        + (string.IsNullOrEmpty(p.Style) ? "" : "|" + p.Style);

    // La phase est-elle admissible seule ? null si oui, sinon la raison
    internal static string Invalid(CalendarPhase p)
    {
        if (string.IsNullOrWhiteSpace(p.Career) || p.Career.Contains("|")) return "carrière absente ou illisible";
        if (Array.IndexOf(Teams, p.Team) < 0) return "équipe inconnue « " + p.Team + " » (1, 2 ou jeunes)";
        if (p.Mode == "off") return "« off » ne se règle pas par dates : utilisez « Désactivé » dans l'onglet Entraînement";
        if (Array.IndexOf(ModesFor(p.Team), p.Mode) < 0) return "programme « " + p.Mode + " » inconnu ou non permis à cette équipe";
        if (Array.IndexOf(Styles, p.Style ?? "") < 0) return "style inconnu « " + p.Style + " » (efficacite ou fulldev)";
        if (!string.IsNullOrEmpty(p.Style) && p.Mode != "matches") return "le style (Dev Meta ou Belle fiche) ne vaut que pour le programme « semaines de match »";
        if (p.End.Date < p.Start.Date) return "la fin est avant le début";
        if (LastMonday(p.End) < FirstMonday(p.Start)) return "aucune semaine de lundi à dimanche entre ces dates";
        return null;
    }

    // Deux phases de la même équipe se partagent-elles une semaine pour une même carrière (ou « toutes ») ?
    internal static bool Overlap(CalendarPhase a, CalendarPhase b) =>
        a.Team == b.Team && (a.Career == b.Career || a.Career == AllCareers || b.Career == AllCareers)
        && FirstMonday(a.Start) <= LastMonday(b.End) && FirstMonday(b.Start) <= LastMonday(a.End);

    internal static string Invalid(CalendarPhase p, IEnumerable<CalendarPhase> accepted)
    {
        var own = Invalid(p);
        if (own != null) return own;
        var other = accepted.FirstOrDefault(x => !ReferenceEquals(x, p) && Overlap(x, p));
        return other == null ? null : "chevauche la phase " + DateText(other.Start) + " → " + DateText(other.End) + " de la même équipe";
    }

    // v241c : la prépa chaînée dure six semaines à partir de son début ; une phase de l'équipe 1 qui en touche une semaine la remplace
    // sur cette semaine (le module le fait déjà : la phase l'emporte). Vrai si les semaines se recouvrent.
    internal static bool OverlapsPrep(CalendarPhase p, DateTime prepStart) =>
        p.Team == "1" && FirstMonday(p.Start) <= FirstMonday(prepStart).AddDays(7 * 5) && FirstMonday(prepStart) <= LastMonday(p.End);

    // Lit les lignes du fichier : les phases admissibles, les refus avec leur raison. Les lignes vides et « # » sont ignorées.
    internal static CalendarFile Parse(IEnumerable<string> lines)
    {
        var file = new CalendarFile();
        int n = 0;
        foreach (var raw in lines ?? Enumerable.Empty<string>())
        {
            n++;
            var line = (raw ?? "").Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            string reason = null;
            CalendarPhase phase = null;
            if (!line.StartsWith("phase=", StringComparison.OrdinalIgnoreCase)) reason = "ligne non reconnue (attendu : phase=carrière|équipe|début|fin|programme[|style])";
            else
            {
                var f = line.Substring(6).Split('|').Select(x => x.Trim()).ToArray();
                if (f.Length != 5 && f.Length != 6) reason = "cinq ou six champs attendus (carrière|équipe|début|fin|programme[|style]), " + f.Length + " trouvé(s)";
                else if (!TryDate(f[2], out var start)) reason = "date de début illisible « " + f[2] + " » (AAAA-MM-JJ)";
                else if (!TryDate(f[3], out var end)) reason = "date de fin illisible « " + f[3] + " » (AAAA-MM-JJ)";
                else
                {
                    phase = new CalendarPhase { Career = f[0], Team = f[1].ToLowerInvariant(), Start = start, End = end, Mode = f[4].ToLowerInvariant(), Style = f.Length == 6 ? f[5].ToLowerInvariant() : "", Line = n };
                    reason = Invalid(phase, file.Phases);
                }
            }
            if (reason == null) file.Phases.Add(phase);
            else
            {
                file.Refused.Add("ligne " + n + " : " + reason);
                file.RefusedLines.Add(new[] { line, reason });
            }
        }
        return file;
    }

    // La phase qui s'applique à une équipe pour la semaine commençant ce lundi, pour cette carrière. Carrière inconnue ("") :
    // seules les phases « toutes les carrières » s'appliquent. null : aucune.
    internal static CalendarPhase Find(IEnumerable<CalendarPhase> phases, string career, string team, DateTime monday)
    {
        monday = monday.Date;
        career = career ?? "";
        return phases.FirstOrDefault(p => p.Team == team && (p.Career == AllCareers || (career.Length > 0 && p.Career == career))
                                          && FirstMonday(p.Start) <= monday && monday <= LastMonday(p.End));
    }
}
