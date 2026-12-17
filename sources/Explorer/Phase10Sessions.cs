// Séances reconnues dans le calendrier d'entraînement et verdict « heuristique » sur une semaine relue.
// Fonctions pures, essayées hors jeu (ReglesHarness).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FM27Explorer;

internal static class Phase10Sessions
{
    // Codes de séances FM27 (repo SemHiel2003/fm27-trainer, docs/TECHNICAL.md) :
    // 0-7 compréhension tactique, 100-108 préparation, 200-228 développement,
    // 300-307 physique/récup, 400-402 extra, 500 match. Les libellés FR viennent des
    // captures réelles (PHASE10_VERIFY.txt) ; les libellés EN couvrent un jeu anglais.
    // Les codes « x1 » à « x5 » sont des repères du journal : le code du jeu n'est pas relevé. Ces cinq
    // libellés ont été lus sur l'écran Entraînement des U19 le 05/12 (programme V1 YOUTH).
    private static readonly string[,] Table = {
        { "Passing Style", "0", "TU" }, { "Style de passe", "0", "TU" }, { "Style de passes", "0", "TU" },
        { "Build Up", "1", "TU" }, { "Construction", "1", "TU" },
        { "Chance Creation", "2", "TU" }, { "Création d'occasions", "2", "TU" },
        { "In Possession Shape", "3", "TU" }, { "Organisation avec le ballon", "3", "TU" },
        { "Line of Engagement", "4", "TU" }, { "Ligne de engagement", "4", "TU" },
        { "Pressing Intensity", "5", "TU" }, { "Hauteur du pressing", "5", "TU" }, { "Intensité du pressing", "5", "TU" },
        { "Pressing Trap", "6", "TU" }, { "Piège du pressing", "6", "TU" },
        { "Out Of Possession Shape", "7", "TU" }, { "Organisation sans le ballon", "7", "TU" }, { "Positionnement sans le ballon", "7", "TU" },
        { "Phase de transition - presser", "x1", "PREP" }, { "Phase de transition - restreindre", "x2", "PREP" },
        { "Transition - Progrès", "x3", "PREP" }, { "Théorie - Jeu d'ombres offensif", "x4", "PREP" },
        { "Individual Development", "200", "DEV" }, { "Développement individuel", "200", "DEV" },
        { "Attacking Ball Work", "201", "DEV" }, { "Travail offensif avec ballon", "201", "DEV" },
        { "Defensive Ball Work", "202", "DEV" }, { "Travail défensif avec ballon", "202", "DEV" },
        { "Possession Ball Work", "203", "DEV" }, { "Travail de possession", "203", "DEV" },
        { "Rest", "300", "PHYS" }, { "Repos", "300", "PHYS" },
        { "Recovery", "301", "PHYS" }, { "Récupération", "301", "PHYS" }, { "Récupération physique", "x5", "PHYS" },
        { "Conditioning", "303", "PHYS" }, { "Condition physique", "303", "PHYS" },
        { "Team Bonding", "400", "EXTRA" }, { "Cohésion d'équipe", "400", "EXTRA" },
        { "Travel", "402", "EXTRA" }, { "En déplacement", "402", "EXTRA" },
        { "Match Practice", "500", "MATCH" }, { "Match", "500", "MATCH" }
    };

    private const int MaxSignature = 64;
    private static readonly string[] Order = { "TU", "PREP", "DEV", "PHYS", "EXTRA", "MATCH" };

    // Un événement = une séance : seul le premier libellé connu est retenu, pour qu'il ne compte qu'une fois.
    internal static bool Add(IReadOnlyList<string> texts, List<string> codes, Dictionary<string, int> categories)
    {
        if (texts == null) return false;
        for (int i = 0; i < Table.GetLength(0); i++)
        {
            bool hit = false;
            foreach (var t in texts)
                if (!string.IsNullOrEmpty(t) && string.Equals(t.Trim(), Table[i, 0], StringComparison.OrdinalIgnoreCase))
                { hit = true; break; }
            if (!hit) continue;
            if (codes.Count < MaxSignature) codes.Add(Table[i, 1]);
            categories.TryGetValue(Table[i, 2], out int n);
            categories[Table[i, 2]] = n + 1;
            return true;
        }
        return false;
    }

    internal static string Describe(IReadOnlyDictionary<string, int> categories)
    {
        if (categories == null) return "-";
        var parts = new List<string>();
        foreach (var name in Order)
            if (categories.TryGetValue(name, out int n)) parts.Add(name + n);
        return parts.Count == 0 ? "-" : string.Join("|", parts);
    }

    internal const string TravelCode = "402";
    internal const string AwayWeek = "NON_VERIFIABLE (semaine avec déplacement, sans préparation ni développement : comparaison impossible)";

    internal const string OwnSchedule = "NON_VERIFIABLE (programme personnel : contenu inconnu du module)";

    // Vérification HEURISTIQUE : le contenu du .fmf (chiffré) n'est pas lu, la semaine relue est comparée à la
    // FAMILLE du fichier. « sessions » = nombre de séances reconnues ; « codes » : leurs codes, s'ils sont connus.
    internal static string Verdict(string file, IReadOnlyDictionary<string, int> categories, int sessions,
                                   IReadOnlyCollection<string> codes = null)
    {
        if (categories == null || sessions == 0) return "INDETERMINE";
        if (Phase10Rules.Personal(file)) return OwnSchedule;
        int Count(string name) => categories.TryGetValue(name, out int n) ? n : 0;
        var title = Path.GetFileNameWithoutExtension(file ?? "").Trim();
        bool ok;
        if (title.StartsWith("FULL REST", StringComparison.OrdinalIgnoreCase))
            ok = Count("PHYS") >= 1 && Count("TU") == 0 && Count("DEV") == 0;
        else if (title.StartsWith("PHYSICAL", StringComparison.OrdinalIgnoreCase))
            // PHYSICAL YOUTH (mode « physique », équipe 2 ou jeunes) ne contient que du physique : relevé le 17/12 sur
            // l'équipe B, 19 ou 20 séances physiques sur 20 chaque semaine. La règle « YOUTH » ci-dessous attendait du
            // développement et déclarait ces semaines non conformes à tort (214 alertes depuis juillet 2026)
            ok = Count("PHYS") >= 1 && Count("TU") == 0 && Count("DEV") + Count("PREP") == 0;
        else if (title.IndexOf("YOUTH", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // V1 YOUTH n'a aucune séance de développement individuel : préparation ou développement suffit
            ok = Count("PHYS") >= 1 && Count("DEV") + Count("PREP") >= 1;
            // Relevé le 05/12 (U18, semaine du 20/07, match à l'extérieur) : programme bien sélectionné, mais le
            // jour qui porte la préparation montrait du physique. La semaine ne prouve alors rien, dans les deux sens
            if (!ok && Count("PHYS") >= 1 && codes != null && codes.Contains(TravelCode)) return AwayWeek;
        }
        else
            ok = Count("TU") >= 1 && Count("PHYS") >= 1 && Count("PHYS") < sessions;
        return ok ? "CONFORME (heuristique)" : "NON_CONFORME (heuristique)";
    }
}
