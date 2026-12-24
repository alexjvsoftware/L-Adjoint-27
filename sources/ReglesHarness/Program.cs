// Banc hors jeu des règles automatiques (Explorer/AutoRules.cs) et de l'installation neuve.
// Usage : ReglesHarness <racine des sources> <dossier de travail neuf>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FM27Explorer;
using FM27Note;
using FMAlexjvScoutMetaFM27;
using FMAlexjvScoutMt;

internal static class Program
{
    private static int _pass, _fail;

    // Entraînement automatique : choix du programme d'une équipe 2 ou de jeunes
    private static void Training()
    {
        var index = new Dictionary<string, string>
        {
            ["Sam|Sam"] = "19 - Sam - Sam.fmf",
            ["Sam|Mer,Sam"] = "13 - Sam - Mer - Sam.fmf",
            ["Sam|Dim"] = "20 - Sam - Dim.fmf",
            ["Dim|Dim"] = "07 - Dim - Dim.fmf",
            ["Dim|Sam"] = "06 - Dim - Sam.fmf",
        };
        var monday = new DateTime(2026, 9, 14);
        DateTime Day(int offset) => monday.AddDays(offset);
        var none = new List<DateTime>();
        Phase10Rules.Week Decide(bool observed, IReadOnlyCollection<DateTime> listed, params int[] days)
        {
            var dates = days.Select(Day).ToList();
            return Phase10Rules.Decide(index, dates, listed, monday, observed);
        }

        var saved = new DateTime(2026, 8, 12);
        Check("aucune date de jeu : jamais de remise à zéro, avec ou sans état enregistré",
            !Phase10Rules.NewTimeline(DateTime.MinValue, DateTime.MinValue) && !Phase10Rules.NewTimeline(DateTime.MinValue, saved));
        Check("première date lue : chronologie neuve, une fois l'état enregistré à cette date",
            Phase10Rules.NewTimeline(saved, DateTime.MinValue) && !Phase10Rules.NewTimeline(saved, saved));
        Check("retour en arrière ou saut de plus de 120 jours : chronologie neuve ; simulation : non",
            Phase10Rules.NewTimeline(saved.AddDays(-1), saved) && Phase10Rules.NewTimeline(saved.AddDays(121), saved)
            && !Phase10Rules.NewTimeline(saved.AddDays(1), saved) && !Phase10Rules.NewTimeline(saved.AddDays(120), saved));
        Check("catégories d'équipe : 1re, 2, jeunes (U18 à U23 et inconnues)",
            Phase10Rules.CategoryOf(0) == Phase10Rules.Category.First &&
            Phase10Rules.CategoryOf(16) == Phase10Rules.Category.Second &&
            new[] { 11, 12, 10, 18, 3, 1 }.All(x => Phase10Rules.CategoryOf(x) == Phase10Rules.Category.Youth));

        var w = Decide(true, none, -2, 5);
        Check("programme exact de la semaine", w.Known && w.File == "19 - Sam - Sam.fmf" && w.Matches == "Sam", w.File);
        w = Decide(true, none, -2, 2, 5);
        Check("match reporté en milieu de semaine : autre programme", w.File == "13 - Sam - Mer - Sam.fmf" && w.Matches == "Mer,Sam", w.File);
        foreach (var (offset, day) in new[] { (-7, "Lun"), (-6, "Mar"), (-5, "Mer"), (-4, "Jeu"), (-3, "Ven") })
        {
            w = Decide(true, none, offset, 6);
            Check("dernier match " + day + " sans programme à ce jour : départ samedi", w.File == "20 - Sam - Dim.fmf", w.File + " " + w.Why);
        }
        w = Decide(true, none, -1, 5);
        Check("le dernier match de la semaine précédente est pris en compte", w.File == "06 - Dim - Sam.fmf", w.File);
        w = Decide(true, none, -1, 1, 3, 5);
        Check("trois matchs : repos complet", w.File == Phase10Rules.FullRest, w.File);
        w = Decide(true, none, -2);
        Check("semaine sans match après un samedi : Sam-Sam", w.Known && w.File == Phase10Rules.SamSam, w.File);
        w = Decide(true, none, -1);
        Check("semaine sans match après un dimanche : Dim-Sam", w.Known && w.File == "06 - Dim - Sam.fmf" && w.Matches == "", w.File + " " + w.Why);
        w = Decide(true, none, -4);
        Check("semaine sans match après un jeudi, sans programme à ce jour : Sam-Sam", w.File == Phase10Rules.SamSam, w.File + " " + w.Why);
        w = Decide(true, none, -1, 1);
        Check("dernier match dimanche sans programme adapté : rien", w.Known && w.File == "", w.File + " " + w.Why);
        w = Decide(true, none, 5);
        Check("pas de match la semaine précédente : départ samedi", w.File == "19 - Sam - Sam.fmf", w.File);

        w = Decide(false, none);
        Check("matchs illisibles : semaine inconnue, rien de décidé", !w.Known && w.File == "", w.Why);
        var shortList = new List<DateTime> { Day(-20), Day(-13), Day(-6) };
        w = Decide(false, shortList);
        Check("liste arrêtée avant la semaine : inconnue", !w.Known);
        var longList = new List<DateTime> { Day(-9), Day(-2), Day(12) };
        w = Decide(false, longList, -2);
        Check("liste qui encadre une semaine vide : Sam-Sam", w.Known && w.File == Phase10Rules.SamSam, w.Why);

        Check("jours d'une semaine, dans l'ordre et sans doublon",
            Phase10Rules.WeekDays(new[] { Day(5), Day(2), Day(5), Day(-1), Day(7) }, monday) == "Mer,Sam");
        Check("modes à programme fixe",
            Phase10Rules.FixedFile("physical") == Phase10Rules.PhysicalYouth && Phase10Rules.FixedFile("youth") == Phase10Rules.V1Youth &&
            Phase10Rules.FixedFile("semipro") == "SEMI PRO.fmf" && Phase10Rules.FixedFile("matches") == "" && Phase10Rules.FixedFile("off") == "");
        Check("v238 : programmes écrits par le joueur",
            Phase10Rules.FixedFile("semiprep") == "SEMI PRO PREPA.fmf" && Phase10Rules.FixedFile("prep1") == "PREPA SEM 1.fmf" &&
            Phase10Rules.FixedFile("prep2") == "PREPA SEM 2.fmf" && Phase10Rules.FixedFile("prep36") == "PREPA SEM 3-6.fmf" &&
            Phase10Rules.FixedFile("myyouth") == "MON YOUTH.fmf" && Phase10Rules.Personal("mon youth.fmf") &&
            !Phase10Rules.Personal(Phase10Rules.SemiPro) && !Phase10Rules.Personal(Phase10Rules.V1Youth) &&
            Phase10Sessions.Verdict("PREPA SEM 1.fmf", new Dictionary<string, int> { ["PHYS"] = 9 }, 9) == Phase10Sessions.OwnSchedule);
        // v239a : programmes de prépa du pack d'Alex, pris s'ils sont dans le dossier, sinon ceux du joueur
        {
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Phase10Rules.PackExists = name => present.Contains(name);
            Phase10Rules.ResetPackCache();
            bool sansPack = Phase10Rules.FixedFile("prep1") == "PREPA SEM 1.fmf" && Phase10Rules.FixedFile("prep36") == "PREPA SEM 3-6.fmf";
            Phase10Rules.ResetPackCache();
            present.Add(Phase10Rules.PackPreSeason1); present.Add(Phase10Rules.PackPreSeason36);
            bool pack = Phase10Rules.FixedFile("prep1") == "PREP - Dim - SEM 1 - AJV.fmf" &&
                        Phase10Rules.FixedFile("prep36") == "PREP - Mer Dim - SEM 3-6 - AJV.fmf" &&
                        Phase10Rules.FixedFile("prep2") == "PREPA SEM 2.fmf";   // la semaine 2 du pack est absente : celle du joueur
            Phase10Rules.ResetPackCache();
            present.Add(Phase10Rules.PackPreSeason2);
            bool all = Phase10Rules.FixedFile("prep2") == "PREP - Dim - SEM 2 - AJV.fmf";
            var packIndex = new Dictionary<string, string>();
            foreach (var f in new[] { "PREP - Dim - SEM 1 - AJV.fmf", "PREP - Dim - SEM 2 - AJV.fmf", "PREP - Mer Dim - SEM 3-6 - AJV.fmf", "07 - Dim - Dim.fmf" })
                Phase10Rules.AddToIndex(packIndex, f, "");
            bool indexed = packIndex.Count == 1 && packIndex.ContainsKey(Phase10Rules.Key("Dim", new[] { "Dim" }));
            bool own = Phase10Rules.Personal("prep - dim - sem 1 - ajv.fmf") && Phase10Rules.Personal(Phase10Rules.PackPreSeason36) &&
                       Phase10Sessions.Verdict(Phase10Rules.PackPreSeason2, new Dictionary<string, int> { ["PHYS"] = 9 }, 9) == Phase10Sessions.OwnSchedule;
            Phase10Rules.PackExists = null;
            Phase10Rules.ResetPackCache();
            Check("v239a : prépa du pack d'Alex prise si présente, sinon celle du joueur, jamais indexée comme semaine de match",
                sansPack && pack && all && indexed && own, $"sans pack {sansPack} ; deux fichiers {pack} ; trois fichiers {all} ; index {indexed} ; personnel {own}");
        }
        // v240 : prépa chaînée (début mercredi 15 juillet 2026 : première semaine = lundi 13 juillet)
        {
            var start = new DateTime(2026, 7, 15);
            string M(int week, string weeks, string matches = "", bool guard = true) =>
                Phase10Rules.PrepaMode(start, weeks, new DateTime(2026, 7, 13).AddDays(7 * week), matches, guard, out _);
            Check("v240 : prépa de 6 semaines = SEM 1, SEM 2, puis SEM 3-6 quatre fois, puis le style reprend",
                M(-1, "6") == "" && M(0, "6") == "prep1" && M(1, "6") == "prep2" && M(2, "6") == "prep36" && M(5, "6") == "prep36" && M(6, "6") == "",
                string.Join(",", new[] { M(-1, "6"), M(0, "6"), M(1, "6"), M(2, "6"), M(5, "6"), M(6, "6") }));
            Check("v240 : 5 semaines saute la semaine 2, 4 semaines saute les semaines 1 et 2",
                M(0, "5") == "prep1" && M(1, "5") == "prep36" && M(4, "5") == "prep36" && M(5, "5") == ""
                && M(0, "4") == "prep36" && M(3, "4") == "prep36" && M(4, "4") == "");
            var conseil = new[] { "gameDate=2026-07-13", "S+0 S+0 | L=Sam | M= | DEV 19", "S+1 S+1 | L=Sam | M= | FULL REST" };
            var avant = Phase10Rules.DispatchKey(conseil, "DEV 19 - Sam - Sam.fmf", "FULL REST.fmf");
            Check("v243h : prépa réglée en cours de partie, même conseil : l'envoi repart",
                avant.Length > 0 && avant != Phase10Rules.DispatchKey(conseil, Phase10Rules.PackPreSeason1, Phase10Rules.PackPreSeason2)
                && avant == Phase10Rules.DispatchKey(conseil, "DEV 19 - Sam - Sam.fmf", "FULL REST.fmf")
                && Phase10Rules.DispatchKey(new[] { "gameDate=2026-07-13" }, "a", "b") == "");
            Check("v240 : durée inconnue ou pas de date : rien",
                M(0, "7") == "" && M(0, "") == "" && Phase10Rules.PrepaMode(DateTime.MinValue, "6", start, "", true, out _) == "");
            // v254b : prépa automatique, sur les vraies dates de l'OM (amicaux du 05/07 au 30/07/2028, Ligue 1 le samedi 05/08/2028)
            var l1 = new DateTime(2028, 8, 5);
            string A(int day, int month, string matches = "", bool guard = false, bool semi = false) =>
                Phase10Rules.PrepaWeek(DateTime.MinValue, l1, new DateTime(2028, month, day), matches, guard, semi, out _);
            Check("v254b : sans date, les 6 semaines avant la semaine du premier officiel : SEM 1 (19/06), SEM 2, SEM 3-6, puis la saison",
                A(12, 6) == "" && A(19, 6) == "prep1" && A(26, 6) == "prep2" && A(3, 7) == "prep36" && A(24, 7) == "prep36" && A(31, 7) == "" && A(7, 8) == "",
                string.Join(",", new[] { A(12, 6), A(19, 6), A(26, 6), A(3, 7), A(24, 7), A(31, 7), A(7, 8) }));
            Phase10Rules.PrepaWeek(DateTime.MinValue, l1, new DateTime(2028, 7, 31), "Sam", false, false, out var pourquoi);
            Check("v254b : semaine du premier officiel = saison, la raison le dit", pourquoi.StartsWith("saison") && pourquoi.Contains("05/08/2028"), pourquoi);
            Check("v254b : semi-pro : SEMI PRO PREPA pendant toute la prépa, rien après ; la garde ne s'applique pas",
                A(19, 6, semi: true) == "semiprep" && A(10, 7, "Mar", true, true) == "semiprep" && A(31, 7, semi: true) == "" && A(12, 6, semi: true) == "");
            string D(int day, int month, int wd, int wm) =>
                Phase10Rules.PrepaWeek(new DateTime(2028, month, day), l1, new DateTime(2028, wm, wd), "", false, false, out _);
            Check("v254b : date à la main prime ; 5 semaines saute SEM 2 ; 4 ou moins : SEM 3-6 ; plus de 6 : six semaines puis le style",
                D(26, 6, 26, 6) == "prep1" && D(26, 6, 3, 7) == "prep36" && D(26, 6, 24, 7) == "prep36" && D(26, 6, 31, 7) == ""
                && D(3, 7, 3, 7) == "prep36" && D(17, 7, 17, 7) == "prep36" && D(17, 7, 10, 7) == ""
                && D(5, 6, 5, 6) == "prep1" && D(5, 6, 12, 6) == "prep2" && D(5, 6, 10, 7) == "prep36" && D(5, 6, 17, 7) == "" && D(5, 6, 31, 7) == "",
                string.Join(",", new[] { D(26, 6, 26, 6), D(26, 6, 3, 7), D(3, 7, 3, 7), D(5, 6, 12, 6), D(5, 6, 24, 7) }));
            Check("v254b : date à la main après le premier officiel : rien ; date périmée (2026) : rien, l'automatique ne la remplace pas",
                D(14, 8, 14, 8) == "" && Phase10Rules.PrepaWeek(new DateTime(2026, 7, 29), l1, new DateTime(2028, 7, 3), "", false, false, out _) == "");
            Check("v254b : premier officiel pas lu : rien sans date ; avec une date, les six semaines d'avant",
                Phase10Rules.PrepaWeek(DateTime.MinValue, DateTime.MinValue, new DateTime(2028, 7, 3), "", false, false, out var pasLu) == "" && pasLu.Contains("pas encore lu")
                && Phase10Rules.PrepaWeek(new DateTime(2028, 7, 3), DateTime.MinValue, new DateTime(2028, 7, 10), "", false, false, out _) == "prep2"
                && Phase10Rules.PrepaWeek(new DateTime(2028, 7, 3), DateTime.MinValue, new DateTime(2028, 7, 10), "", false, true, out _) == "semiprep");
            // v254f : trêve de l'effectif, sur les vraies dates de l'OM 2026 (trêve jusqu'au 28/06, texte lu en jeu sur la semaine du
            // 22/06 ; amicaux du 05/07 au 02/08 ; Ligue 1 le samedi 08/08/2026 face à Lens)
            var l1b = new DateTime(2026, 8, 8);
            var treve = "Trêve de fin saison de l'effectif";
            Func<DateTime, string> retour2906 = m => m < new DateTime(2026, 6, 29) ? treve : "";
            DateTime Apres(DateTime monday, Func<DateTime, string> lu) => Phase10Rules.AfterTreve(l1b, monday, lu, out _);
            string T(int day, int month, Func<DateTime, string> lu, bool semi = false)
            {
                var monday = new DateTime(2026, month, day);
                return Phase10Rules.PrepaWeek(DateTime.MinValue, l1b, monday, "", false, semi, out _, Apres(monday, lu));
            }
            Check("v254f : semaines lues : les six avant la semaine du premier officiel, jusqu'à la semaine décidée",
                string.Join(",", Phase10Rules.TreveWeeks(l1b, new DateTime(2026, 7, 6)).ConvertAll(d => d.ToString("dd/MM"))) == "22/06,29/06,06/07"
                && Phase10Rules.TreveWeeks(l1b, new DateTime(2026, 8, 10)).Count == 6 && Phase10Rules.TreveWeeks(l1b, new DateTime(2026, 6, 15)).Count == 0
                && Phase10Rules.TreveWeeks(DateTime.MinValue, new DateTime(2026, 7, 6)).Count == 0,
                string.Join(",", Phase10Rules.TreveWeeks(l1b, new DateTime(2026, 7, 6)).ConvertAll(d => d.ToString("dd/MM"))));
            Check("v254f : OM 2026, trêve jusqu'au 28/06 : rien pendant la trêve, SEM 1 le 29/06, SEM 3-6 du 06/07 au 27/07, saison le 03/08",
                T(22, 6, retour2906) == "" && T(29, 6, retour2906) == "prep1" && T(6, 7, retour2906) == "prep36" && T(27, 7, retour2906) == "prep36"
                && T(3, 8, retour2906) == "",
                string.Join(",", new[] { T(22, 6, retour2906), T(29, 6, retour2906), T(6, 7, retour2906), T(27, 7, retour2906), T(3, 8, retour2906) }));
            Phase10Rules.PrepaWeek(DateTime.MinValue, l1b, new DateTime(2026, 6, 29), "", false, false, out var pourquoiTreve, Apres(new DateTime(2026, 6, 29), retour2906));
            Check("v254f : la raison dit « après la trêve » et compte 5 semaines", pourquoiTreve.Contains("après la trêve") && pourquoiTreve.Contains("1/5"), pourquoiTreve);
            Check("v254f : aucune trêve lue (textes vides) : la règle d'avant, SEM 1 le 22/06 et SEM 2 le 29/06",
                T(22, 6, m => "") == "prep1" && T(29, 6, m => "") == "prep2" && T(6, 7, m => "") == "prep36");
            Check("v254f : semaine pas encore lue : « inconnue » est signalé, les semaines lues comptent quand même",
                Phase10Rules.AfterTreve(l1b, new DateTime(2026, 6, 29), m => m == new DateTime(2026, 6, 29) ? null : retour2906(m), out var inconnue) == new DateTime(2026, 6, 29)
                && inconnue
                && Phase10Rules.AfterTreve(l1b, new DateTime(2026, 6, 29), retour2906, out var connue) == new DateTime(2026, 6, 29) && !connue);
            Func<DateTime, string> retour2007 = m => m < new DateTime(2026, 7, 20) ? treve : "";
            Func<DateTime, string> jusquauMatch = m => treve;
            Check("v254f : trêve jusqu'au 19/07 : deux semaines, SEM 3-6 ; trêve jusqu'à la semaine du premier officiel : pas de prépa",
                T(13, 7, retour2007) == "" && T(20, 7, retour2007) == "prep36" && T(27, 7, retour2007) == "prep36" && T(27, 7, jusquauMatch) == "");
            Phase10Rules.PrepaWeek(DateTime.MinValue, l1b, new DateTime(2026, 7, 27), "", false, false, out var pourquoiLong, Apres(new DateTime(2026, 7, 27), jusquauMatch));
            Check("v254f : trêve jusqu'au premier officiel : la raison le dit", pourquoiLong.Contains("trêve"), pourquoiLong);
            Check("v254f : trêve finie avant les six semaines : rien ne change ; date à la main : elle prime, trêve ou pas",
                Phase10Rules.PrepaWeek(DateTime.MinValue, l1b, new DateTime(2026, 6, 22), "", false, false, out _, new DateTime(2026, 6, 15)) == "prep1"
                && Phase10Rules.PrepaWeek(new DateTime(2026, 6, 22), l1b, new DateTime(2026, 6, 22), "", false, false, out _, new DateTime(2026, 6, 29)) == "prep1"
                && Phase10Rules.PrepaWeek(new DateTime(2026, 6, 22), l1b, new DateTime(2026, 6, 29), "", false, false, out _, new DateTime(2026, 6, 29)) == "prep2");
            Check("v254f : semi-pro : SEMI PRO PREPA dès le retour de trêve, rien pendant",
                T(22, 6, retour2906, true) == "" && T(29, 6, retour2906, true) == "semiprep" && T(27, 7, retour2906, true) == "semiprep");
            Check("v254f : lundi de reprise donné en milieu de semaine : ramené au lundi",
                Phase10Rules.PrepaWeek(DateTime.MinValue, l1b, new DateTime(2026, 6, 29), "", false, false, out _, new DateTime(2026, 7, 1)) == "prep1");
            Check("v254b : garde : un match un samedi en SEM 3-6 garde le style ; un amical le mercredi passe",
                A(10, 7, "Sam", true) == "" && A(10, 7, "Mer,Dim", true) == "prep36");
            Check("v240 : un dimanche ouvre la semaine suivante ; un mardi appartient à sa semaine",
                Phase10Rules.PrepaFirstMonday(new DateTime(2026, 7, 19)) == new DateTime(2026, 7, 20)
                && Phase10Rules.PrepaFirstMonday(new DateTime(2026, 7, 14)) == new DateTime(2026, 7, 13)
                && Phase10Rules.PrepaFirstMonday(new DateTime(2026, 7, 13)) == new DateTime(2026, 7, 13));
            Check("v240 : garde : SEM 3-6 accepte mercredi et dimanche, refuse un autre jour ; SEM 1 et 2 refusent tout match",
                M(2, "6", "Mer,Dim") == "prep36" && M(2, "6", "Sam") == "" && M(0, "6", "Dim") == "" && M(1, "6", "Mer") == ""
                && M(0, "6", "") == "prep1");
            Check("v240 : garde coupée : le programme de prépa s'applique malgré les matchs", M(2, "6", "Sam", false) == "prep36" && M(0, "6", "Dim", false) == "prep1");
        }
        var plain = new Dictionary<string, string>();
        var dev = new Dictionary<string, string>();
        foreach (var file in new[] { "07 - Dim - Dim.fmf", "DEV 07 - Dim - Dim.fmf", "DEV 19 - Sam - Sam.fmf", "SEMI PRO PREPA.fmf",
                                     "PREPA SEM 3-6.fmf", "MON YOUTH.fmf" })
        {
            Phase10Rules.AddToIndex(plain, file, Phase10Rules.StylePrefix("efficacite"));
            Phase10Rules.AddToIndex(dev, file, Phase10Rules.StylePrefix(" FullDev "));
        }
        Check("v238 : chaque style ne voit que ses programmes",
            plain.Count == 1 && plain["Dim|Dim"] == "07 - Dim - Dim.fmf" &&
            dev.Count == 2 && dev["Dim|Dim"] == "DEV 07 - Dim - Dim.fmf" && dev["Sam|Sam"] == "DEV 19 - Sam - Sam.fmf" &&
            Phase10Rules.StylePrefix("") == "" && Phase10Rules.StylePrefix(null) == "");
        var devDim = new Dictionary<string, string>(dev);
        Phase10Rules.AddToIndex(devDim, "DEV 06 - Dim - Sam.fmf", Phase10Rules.FullDevPrefix);
        Check("semaine sans match : le programme du style choisi, sinon son Sam-Sam",
            Phase10Rules.Resolve(devDim, "Dim", new string[0], out _, Phase10Rules.FullDevPrefix) == "DEV 06 - Dim - Sam.fmf" &&
            Phase10Rules.Resolve(dev, "Dim", new string[0], out _, Phase10Rules.FullDevPrefix) == "DEV 19 - Sam - Sam.fmf" &&
            Phase10Rules.Resolve(dev, "Sam", new string[0], out _, Phase10Rules.FullDevPrefix) == "DEV 19 - Sam - Sam.fmf" &&
            Phase10Rules.Resolve(plain, "Sam", new string[0], out _) == Phase10Rules.SamSam &&
            Phase10Rules.Resolve(dev, "Dim", new[] { "Mer", "Sam", "Dim" }, out _, Phase10Rules.FullDevPrefix) == Phase10Rules.FullRest);
        Check("séance « Match » du calendrier, et elle seule",
            Phase10Rules.IsMatchLabel("Match") && Phase10Rules.IsMatchLabel(" match ") &&
            !Phase10Rules.IsMatchLabel("Match Practice") && !Phase10Rules.IsMatchLabel("Repos") &&
            !Phase10Rules.IsMatchLabel("") && !Phase10Rules.IsMatchLabel(null));

        // Équipe 2 relevée le 04/12 : quatre matchs, tous après les deux semaines à poser
        var july = new DateTime(2026, 7, 13);
        var reserve = new List<DateTime> { new(2026, 7, 29), new(2026, 8, 5), new(2026, 8, 12), new(2026, 8, 15) };
        foreach (var start in new[] { july, july.AddDays(7) })
        {
            w = Phase10Rules.Decide(index, new List<DateTime>(reserve), reserve, start, false);
            Check("début de saison, premier match plus tard (" + start.ToString("dd/MM") + ") : Sam-Sam",
                w.Known && w.File == Phase10Rules.SamSam, w.File + " " + w.Why);
        }
        w = Phase10Rules.Decide(index, new List<DateTime>(reserve), reserve, july.AddDays(-35), false);
        Check("liste qui ne commence que plus d'un mois après : inconnue", !w.Known, w.Why);

        var memory = new Phase10Rules.CalendarMemory();
        bool seen = true;
        var read = new List<DateTime> { Day(2) };
        memory.Week(monday, read, ref seen, "Sam");
        seen = false;
        var recalled = memory.Week(monday, new List<DateTime>(), ref seen, "Sam");
        Check("calendrier refermé : dernière lecture gardée", seen && recalled.Count == 1 && recalled[0] == Day(2));
        seen = false;
        recalled = memory.Week(monday, new List<DateTime>(), ref seen, "Mer,Sam");
        Check("liste changée pour la semaine : lecture oubliée", !seen && recalled.Count == 0);
        seen = false;
        memory.Week(monday, new List<DateTime>(), ref seen, "Sam");
        Check("lecture oubliée pour de bon", !seen);
        seen = true;
        memory.Week(monday, read, ref seen, "Sam");
        memory.Clear();
        seen = false;
        memory.Week(monday, new List<DateTime>(), ref seen, "Sam");
        Check("nouvelle partie : mémoire du calendrier vidée", !seen);

        var loads = new Phase10Rules.LoadWatch();
        Check("premier chargement depuis le lancement du jeu : remise à zéro", loads.Observe(11, 0));
        Check("même partie : rien", !loads.Observe(11, 1000) && !loads.Observe(11, 9000));
        Check("menu (partie illisible) : rien", !loads.Observe(0, 10000));
        Check("autre partie, pas encore stable : rien", !loads.Observe(22, 11000) && !loads.Observe(22, 12000));
        Check("autre partie stable : remise à zéro, une seule fois", loads.Observe(22, 14000) && !loads.Observe(22, 15000) && loads.Current == 22);
        Check("valeur passagère ignorée", !loads.Observe(33, 16000) && !loads.Observe(22, 17000) && !loads.Observe(33, 25000));
        var late = new Phase10Rules.LoadWatch();
        Check("partie lisible un peu après le premier regard : une seule remise à zéro",
            late.Observe(0, 0) && !late.Observe(44, 1000) && !late.Observe(44, 9000) && late.Current == 44);

        // Report relevé le 04/12 : match avancé de samedi à dimanche, liste restée au samedi
        var week24 = new DateTime(2026, 8, 24);
        var stale = new List<DateTime> { new(2026, 8, 15), new(2026, 8, 22), new(2026, 8, 29), new(2026, 9, 5) };
        var kept = new List<DateTime>(stale);
        Phase10Rules.ApplyCalendar(kept, new List<DateTime> { new(2026, 8, 30) }, week24, true);
        Check("semaine relue : le calendrier remplace la liste", Phase10Rules.WeekDays(kept, week24) == "Dim", Phase10Rules.WeekDays(kept, week24));
        Check("les autres semaines gardent la liste", kept.Contains(new DateTime(2026, 8, 22)) && kept.Contains(new DateTime(2026, 9, 5)));
        w = Phase10Rules.Decide(index, kept, stale, week24, true);
        Check("report : programme Sam puis Dim", w.File == "20 - Sam - Dim.fmf" && w.Matches == "Dim", w.File + " " + w.Why);
        var partly = new List<DateTime>(stale);
        Phase10Rules.ApplyCalendar(partly, new List<DateTime> { new(2026, 8, 30) }, week24, false);
        Check("semaine relue en partie : liste et lecture réunies", Phase10Rules.WeekDays(partly, week24) == "Sam,Dim");
        var emptied = new List<DateTime>(stale);
        Phase10Rules.ApplyCalendar(emptied, new List<DateTime>(), week24, true);
        Check("match sorti de la semaine : plus de match fantôme", Phase10Rules.WeekDays(emptied, week24) == "");

        Check("vue qui ne montre que les matchs : pas une preuve de pose",
            !Phase10Rules.HasTraining(new Dictionary<string, int> { ["MATCH"] = 3 }) &&
            !Phase10Rules.HasTraining(new Dictionary<string, int> { ["MATCH"] = 1, ["EXTRA"] = 2 }) &&
            !Phase10Rules.HasTraining(new Dictionary<string, int>()));
        Check("semaine avec séances : relecture exploitable",
            Phase10Rules.HasTraining(new Dictionary<string, int> { ["PHYS"] = 9, ["EXTRA"] = 7 }) &&
            Phase10Rules.HasTraining(new Dictionary<string, int> { ["TU"] = 5, ["MATCH"] = 1 }));

        // Équipe 2 après son dernier match connu (15/08)
        var august = new DateTime(2026, 8, 17);
        foreach (var start in new[] { august, august.AddDays(7), august.AddDays(14) })
        {
            w = Phase10Rules.Decide(index, new List<DateTime>(reserve), reserve, start, false, true);
            Check("liste stable arrêtée avant la semaine (" + start.ToString("dd/MM") + ") : Sam-Sam",
                w.Known && w.File == Phase10Rules.SamSam, w.File + " " + w.Why);
        }
        w = Phase10Rules.Decide(index, new List<DateTime>(reserve), reserve, august, false);
        Check("liste pas encore stable : rien", !w.Known, w.Why);
        w = Phase10Rules.Decide(index, none, none, august, false, true);
        Check("liste vide : rien, même stable", !w.Known, w.Why);
        var settle = new Phase10Rules.ListWatch();
        Check("liste stable après dix secondes seulement",
            !settle.Observe(reserve, 0) && !settle.Observe(reserve, 9000) && settle.Observe(reserve, 10000));
        var longer = new List<DateTime>(reserve) { new(2026, 8, 29) };
        Check("liste qui change : on recommence", !settle.Observe(longer, 11000) && settle.Observe(longer, 21000));
        Check("lecture vide passagère : stabilité gardée", !settle.Observe(none, 22000) && settle.Observe(longer, 23000));
    }

    private static void VacancesParTouches()
    {
        // Elements tels que releves dans le jeu le 07/12 (PROBE_V239_VACANCES.txt)
        const string fin = ",PropertyValue=SI.Core.DynamicNumber:";
        var liste = new[]
        {
            "{DisplayValue=System.String:Next week (11/17/26)" + fin + "0}",
            "{DisplayValue=System.String:Next month (12/10/26)" + fin + "1}",
            "{DisplayValue=System.String:Next match (11/21/26)" + fin + "2}",
            "{DisplayValue=System.String:Choose..." + fin + "4}",
        };
        var raccourcis = VacancesTouches.Raccourcis;
        Check("v243d : vacances : touches par défaut inchangées, une par durée",
            raccourcis.Select(r => r.Option).SequenceEqual(new[] { 2, 1, 0 })
            && raccourcis.All(r => VacancesTouches.Normaliser("", r.Defaut) == r.Defaut && VacancesTouches.Normaliser(r.Defaut, "x") == r.Defaut));
        Check("v243d : vacances : raccourci choisi relu quelle que soit sa casse ; touche seule, F4, F9 ou texte inconnu : aucune",
            VacancesTouches.Normaliser(" altgr + f12 ", "Ctrl+F12") == "AltGr+F12" && VacancesTouches.Normaliser("AltGr+Maj+v", "Ctrl+F12") == "AltGr+Maj+V"
            && new[] { "F12", "Maj+F12", "Alt+F4", "Ctrl+F9", "Ctrl+F10", "Ctrl+F11", "Ctrl+A", "aucune", "n'importe quoi" }.All(x => VacancesTouches.Normaliser(x, "Ctrl+F12") == "aucune")
            && VacancesTouches.Separer("AltGr+Maj+V", out var m, out var k) && m == "AltGr+Maj" && k == "V" && !VacancesTouches.Separer("aucune", out _, out _));
        // (Ctrl gauche, Ctrl droit, Maj, Alt gauche, Alt droit) ; AltGr sous Windows = Alt droit + Ctrl gauche
        Check("v243d : vacances : AltGr reconnu avec le Ctrl que Windows lui ajoute, et jamais pris pour Ctrl+Alt",
            VacancesTouches.Memes("AltGr", true, false, false, false, true) && VacancesTouches.Memes("AltGr", false, false, false, false, true)
            && !VacancesTouches.Memes("Ctrl+Alt", true, false, false, false, true) && !VacancesTouches.Memes("Ctrl", true, false, false, false, true)
            && VacancesTouches.Memes("AltGr+Maj", true, false, true, false, true));
        Check("v243d : vacances : les modificateurs doivent être exactement ceux choisis",
            VacancesTouches.Memes("Ctrl", true, false, false, false, false) && VacancesTouches.Memes("Ctrl", false, true, false, false, false)
            && VacancesTouches.Memes("Ctrl+Maj", true, false, true, false, false) && VacancesTouches.Memes("Ctrl+Alt", true, false, false, true, false)
            && !VacancesTouches.Memes("Ctrl", true, false, true, false, false) && !VacancesTouches.Memes("Ctrl", false, false, false, false, false)
            && VacancesTouches.Memes("Alt", false, false, false, true, false));
        var le13 = new DateTime(2026, 7, 13);
        Check("v243g : vacances : prochain match le jour même reconnu (jeu en français et en anglais)",
            VacancesRegles.MatchAujourdhui("Pour le prochain match (13/7/26)", "Dans une semaine (20/7/26)", le13) == true
            && VacancesRegles.MatchAujourdhui("Next match (7/13/26)", "Next week (7/20/26)", le13) == true
            && VacancesRegles.MatchAujourdhui("Next match (2026-07-13)", "Next week (2026-07-20)", le13) == true);
        Check("v243g : vacances : match un autre jour : pas de refus",
            VacancesRegles.MatchAujourdhui("Pour le prochain match (18/7/26)", "Dans une semaine (20/7/26)", le13) == false
            && VacancesRegles.MatchAujourdhui("Next match (11/21/26)", "Next week (11/24/26)", new DateTime(2026, 11, 17)) == false);
        Check("v243g : vacances : date illisible, liste périmée ou date inconnue : on ne sait pas (la touche est refusée)",
            VacancesRegles.MatchAujourdhui("Pour le prochain match (18 juil. 2026)", "Dans une semaine (20 juil. 2026)", le13) == null
            && VacancesRegles.MatchAujourdhui("Pour le prochain match (18/7/26)", "Dans une semaine (27/7/26)", le13) == null
            && VacancesRegles.MatchAujourdhui("Pour le prochain match", "Dans une semaine (20/7/26)", le13) == null
            && VacancesRegles.MatchAujourdhui("Pour le prochain match (18/7/26)", null, le13) == null
            && VacancesRegles.MatchAujourdhui("Pour le prochain match (18/7/26)", "Dans une semaine (20/7/26)", null) == null);
        Check("v244 : vacances : le jour d'un match, aucune durée ; sans date lisible, pas de « prochain match »",
            VacancesRegles.MatchRefuse(0, true) && VacancesRegles.MatchRefuse(1, true) && VacancesRegles.MatchRefuse(2, true)
            && !VacancesRegles.MatchRefuse(0, null) && !VacancesRegles.MatchRefuse(1, null) && VacancesRegles.MatchRefuse(2, null)
            && !VacancesRegles.MatchRefuse(0, false) && !VacancesRegles.MatchRefuse(2, false));
        Check("v244 : vacances : départ au second appui de la même touche, dans le délai",
            VacancesRegles.Confirme(2, 2, 900) && VacancesRegles.Confirme(0, 0, VacancesRegles.ConfirmationMs)
            && !VacancesRegles.Confirme(1, 2, 900) && !VacancesRegles.Confirme(2, -1, 900)
            && !VacancesRegles.Confirme(2, 2, VacancesRegles.ConfirmationMs + 1));
        const string non = "System.Boolean:False", oui = "System.Boolean:True";
        Check("v244b : vacances : départ seulement si offres, joueurs listés et candidatures sont ceux voulus",
            VacancesRegles.ReglagesSurs(2, false, "SI.Core.DynamicNumber:2", non, non)
            && VacancesRegles.ReglagesSurs(2, true, "SI.Core.DynamicNumber:2", non, non)
            && VacancesRegles.ReglagesSurs(1, true, "SI.Core.DynamicNumber:1", oui, non)
            && !VacancesRegles.ReglagesSurs(1, true, "SI.Core.DynamicNumber:1", non, non)
            && !VacancesRegles.ReglagesSurs(1, true, "SI.Core.DynamicNumber:0", oui, non)
            && !VacancesRegles.ReglagesSurs(2, false, "SI.Core.DynamicNumber:2", non, oui)
            && !VacancesRegles.ReglagesSurs(2, false, null, null, null));
        Check("v245d : vacances : liaisons gardées pendant une demande, un départ ou l'attente du second appui",
            !VacancesRegles.Refermer(1, false, -1, 0) && !VacancesRegles.Refermer(2, false, -1, 0) && !VacancesRegles.Refermer(3, false, -1, 0)
            && !VacancesRegles.Refermer(0, true, -1, 0)
            && !VacancesRegles.Refermer(0, false, 2, 0) && !VacancesRegles.Refermer(0, false, 2, VacancesRegles.ConfirmationMs));
        Check("v245d : vacances : liaisons refermées dès que plus rien n'est en cours",
            VacancesRegles.Refermer(0, false, -1, 0) && VacancesRegles.Refermer(0, false, -1, 99999)
            && VacancesRegles.Refermer(0, false, 2, VacancesRegles.ConfirmationMs + 1) && VacancesRegles.Refermer(0, false, 0, -5));
        Check("v244b : vacances : offres refusées par défaut, résumé affiché selon les choix",
            VacancesTouches.Offres(null) == 2 && VacancesTouches.Offres("") == 2 && VacancesTouches.Offres("5") == 2
            && VacancesTouches.Offres(" 0 ") == 0 && VacancesTouches.Offres("1") == 1
            && VacancesRegles.Resume(2, true, false, false, false) == "offres refusées"
            && VacancesRegles.Resume(1, true, true, false, false) == "offres au prix demandé acceptées, joueurs listés seulement, tactique actuelle"
            && VacancesRegles.Resume(0, false, false, true, true) == "all offers accepted, team selection");
        Check("v243 : vacances : la durée est cherchée par sa valeur dans la liste du jeu",
            VacancesRegles.Rang(liste, 0) == 0 && VacancesRegles.Rang(liste, 2) == 2 && VacancesRegles.Rang(liste, 3) == -1 && VacancesRegles.Rang(null, 0) == -1
            && VacancesRegles.Rang(new[] { "{DisplayValue=System.String:x" + fin + "12}" }, 2) == -1
            && VacancesRegles.TexteElement(liste[2]) == "Next match (11/21/26)" && VacancesRegles.TexteElement("null") == null
            && VacancesRegles.TexteElement("{DisplayValue=System.String:" + fin + "2}") == null);
        Check("v243 : vacances : départ envoyé seulement si le texte de retour du jeu est celui de la durée choisie",
            VacancesRegles.DureePrise("System.String:Next match (11/21/26)", liste[2])
            && !VacancesRegles.DureePrise("System.String:Next week (11/24/26)", liste[2])
            && !VacancesRegles.DureePrise("null", liste[2]) && !VacancesRegles.DureePrise("System.String:Next match (11/21/26)", null)
            && !VacancesRegles.DureePrise(null, "null"));
        Check("v243 : vacances : refus déjà en vacances, trop tôt, en cours, jeu muet ou refusant",
            VacancesRegles.Refus(true, false, 60000, false) == null && VacancesRegles.Refus(null, false, 60000, false) == null
            && VacancesRegles.Refus(true, true, 60000, false) != null && VacancesRegles.Refus(true, null, 60000, false) != null
            && VacancesRegles.Refus(false, false, 60000, false) != null && VacancesRegles.Refus(true, false, 29999, false) != null
            && VacancesRegles.Refus(true, false, 60000, true) != null
            && VacancesRegles.Booleen("System.Boolean:True") == true && VacancesRegles.Booleen("System.Boolean:False") == false && VacancesRegles.Booleen("null") == null);
    }

    // v245 : dossier que le jeu utilise vraiment (Documents, ou repli si Windows bloque Documents)
    private static void DossierDuJeu()
    {
        var t = Path.Combine(Path.GetTempPath(), "adj27_dossier_" + Guid.NewGuid().ToString("N"));
        var docs = Path.Combine(t, "Documents"); var profil = Path.Combine(t, "profil");
        Directory.CreateDirectory(docs);
        var vraiDocs = DossierJeu.Documents; var vraiProfil = DossierJeu.Profil; var vraiEssai = DossierJeu.Inscriptible;
        try
        {
            DossierJeu.Documents = () => docs; DossierJeu.Profil = () => profil;

            DossierJeu.Inscriptible = _ => true; DossierJeu.Oublier();
            DossierJeu.Detecter();
            Check("v245 : Documents accessible -> le jeu et l'Adjoint utilisent Documents",
                !DossierJeu.EnRepli && DossierJeu.Programmes == Path.Combine(docs, "Sports Interactive", "Football Manager 27", "schedules"));

            DossierJeu.Inscriptible = _ => false; DossierJeu.Oublier();
            var phrase = DossierJeu.Detecter();
            Check("v245 : Documents bloqué -> dossier de repli du profil, comme le jeu",
                DossierJeu.EnRepli && DossierJeu.Programmes == Path.Combine(profil, "Sports Interactive", "Football Manager 27", "schedules")
                && phrase.Contains("bloque"), DossierJeu.Programmes);

            Check("v245 : essai d'écriture réel dans un dossier ouvert = accessible, sans laisser de fichier",
                DossierJeu.EssaiEcriture(docs) && Directory.GetFiles(docs).Length == 0);

            var src = Path.Combine(docs, "Sports Interactive", "Football Manager 27", "schedules");
            var dst = DossierJeu.Programmes;
            Directory.CreateDirectory(src); Directory.CreateDirectory(dst);
            File.WriteAllText(Path.Combine(src, "A.fmf"), "doc-A");
            File.WriteAllText(Path.Combine(src, "B.fmf"), "doc-B");
            File.WriteAllText(Path.Combine(src, "notes.txt"), "x");
            File.WriteAllText(Path.Combine(dst, "B.fmf"), "jeu-B");
            var copies = new List<string>();
            int n = DossierJeu.CompleterProgrammes(DossierJeu.ProgrammesDocuments, dst, copies);
            Check("v245 : en repli, les programmes manquants sont recopiés (fmf seulement)",
                n == 1 && copies.Count == 1 && copies[0] == "A.fmf" && File.ReadAllText(Path.Combine(dst, "A.fmf")) == "doc-A"
                && !File.Exists(Path.Combine(dst, "notes.txt")), "n=" + n);
            Check("v245 : un programme déjà dans le dossier du jeu n'est jamais écrasé",
                File.ReadAllText(Path.Combine(dst, "B.fmf")) == "jeu-B");
            Check("v245 : deuxième passage = rien à recopier", DossierJeu.CompleterProgrammes(src, dst) == 0);
            Check("v245 : même dossier source et cible = rien", DossierJeu.CompleterProgrammes(src, src + Path.DirectorySeparatorChar) == 0);
            Check("v245 : Documents sans dossier de programmes = rien, sans erreur",
                DossierJeu.CompleterProgrammes(Path.Combine(t, "absent"), dst) == 0);

            File.WriteAllText(Path.Combine(dst, "SeulementRepli.fmf"), "r");
            Check("v245 : la fenêtre de réglages trouve un programme dans l'un ou l'autre dossier",
                DossierJeu.ProgrammeQuelquePart("A.fmf") && DossierJeu.ProgrammeQuelquePart("SeulementRepli.fmf")
                && !DossierJeu.ProgrammeQuelquePart("Inconnu.fmf"));
        }
        finally
        {
            DossierJeu.Documents = vraiDocs; DossierJeu.Profil = vraiProfil; DossierJeu.Inscriptible = vraiEssai; DossierJeu.Oublier();
            try { Directory.Delete(t, true); } catch { }
        }
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine($"{(ok ? "OK   " : "ÉCHEC")} {name}{(detail == "" ? "" : " : " + detail)}");
    }

    private static readonly string[] Ours = { "alexjv-meta-mt", "alexjv-meta-mmax", "alexjv-meta-rg" };

    private static void Attach(string name, AutoRules.Attach want, string table, int available, params string[] columns)
    {
        var got = AutoRules.Decide(table, columns, Ours, available, out var why);
        Check(name, got == want, $"{got} ({why})");
    }

    private static string[] Cols(int count, params string[] first) =>
        first.Concat(Enumerable.Range(0, count - first.Length).Select(i => "col-" + i)).ToArray();

    private static void Due(string name, string want, DateTime? last, string lastCareer, DateTime date, string career)
    {
        var got = AutoRules.Due(last, lastCareer, date, career, DayOfWeek.Monday);
        Check(name, got == want, got ?? "rien à faire");
    }

    // v219 : rythme du calcul, interrupteurs, désactivation par équipe, relecture sans redémarrer
    private static void Options(string root)
    {
        Console.WriteLine("— rythme du calcul automatique (v219)");
        Check("réglage absent ou inconnu : chaque semaine", Rythme.Lire(null) == "1s" && Rythme.Lire("5x") == "1s" && Rythme.Lire(" 3M ") == "3m");
        var mardi = new DateTime(2026, 8, 11);
        var lundi = new DateTime(2026, 8, 10);
        DateTime Next(DateTime d, string code) => Rythme.Prochaine(d, DayOfWeek.Monday, code);
        Check("chaque semaine : le lundi suivant", Next(mardi, "1s") == new DateTime(2026, 8, 17) && Next(lundi, "1s") == new DateTime(2026, 8, 17));
        Check("toutes les 2 semaines : le deuxième lundi", Next(mardi, "2s") == new DateTime(2026, 8, 24) && Next(lundi, "2s") == new DateTime(2026, 8, 24));
        Check("chaque mois : le lundi le plus proche de la date anniversaire", Next(lundi, "1m") == new DateTime(2026, 9, 7), Next(lundi, "1m").ToString("dd/MM/yyyy"));
        bool aligned = true;
        for (int offset = 0; offset < 800; offset++)
            foreach (var (code, months) in new[] { ("1m", 1), ("3m", 3), ("6m", 6), ("1a", 12) })
                foreach (DayOfWeek day in Enum.GetValues(typeof(DayOfWeek)))
                {
                    var from = lundi.AddDays(offset);
                    var next = Rythme.Prochaine(from, day, code);
                    aligned &= next.DayOfWeek == day && Math.Abs((next - from.AddMonths(months)).TotalDays) <= 3 && next > from;
                }
        Check("mois et année, sur 800 dates et 7 jours : le jour choisi, à 3 jours près", aligned);
        string Why(DateTime last, DateTime date, string code) => AutoRules.Due(last, "1/2", date, "1/2", DayOfWeek.Monday, null, null, code);
        Check("2 semaines : rien au premier lundi", Why(lundi, lundi.AddDays(7), "2s") == null);
        Check("2 semaines : dû au deuxième", Why(lundi, lundi.AddDays(14), "2s") == "échéance atteinte (toutes les 2 semaines)", Why(lundi, lundi.AddDays(14), "2s") ?? "rien");
        Check("un an : rien après six mois, dû après un an", Why(lundi, lundi.AddMonths(6), "1a") == null && Why(lundi, lundi.AddMonths(12).AddDays(3), "1a") != null);
        var vendredi = new DateTime(2026, 8, 14);
        Check("lundi sauté pendant une simulation : toujours dû", Why(vendredi, vendredi.AddDays(4), "1s") == "nouvelle semaine");
        Check("autre carrière : recalcul même avec un rythme long",
              AutoRules.Due(lundi, "1/2", lundi.AddDays(1), "9/9", DayOfWeek.Monday, null, null, "1a") == AutoRules.OtherCareer);

        Console.WriteLine("— interrupteurs (v219)");
        Check("équipe désactivée seule", !Phase10Rules.TeamEnabled("off") && Phase10Rules.TeamEnabled("matches") && Phase10Rules.TeamEnabled("semipro"));
        Check("interrupteur de chaque colonne", AutoRules.ColumnSwitch("note") == "colonne_note" && AutoRules.ColumnSwitch("mmax_p90") == "colonne_potentiel"
              && AutoRules.ColumnSwitch("rg") == "colonne_rang" && AutoRules.ColumnSwitch("autre") == "");
        var table = new[] { "name", Ours[0], "age", Ours[2], "height" };
        var back = AutoRules.ToRestore(table, Ours, new[] { Ours[1] });
        Check("colonne rallumée : après la dernière des nôtres", back.Count == 1 && back[0].Id == Ours[1] && back[0].Index == 4);
        Check("colonne déjà là ou tableau sans les nôtres : rien",
              AutoRules.ToRestore(table, Ours, new[] { Ours[0] }).Count == 0 && AutoRules.ToRestore(new[] { "name", "age" }, Ours, new[] { Ours[1] }).Count == 0);
        Check("palette changée : cellules redemandées",
              AutoRules.NewGeneration(AutoRules.ColumnSignature("na", Ours, 1, 2, 3), AutoRules.ColumnSignature("na", Ours, 1, 2, 4)));
        var lines = new[] { "# fiche_badges=1", " fiche_badges=0 ", "fiche_badges=1", "apercu_rg=oui" };
        Check("première ligne « clé= » retenue, commentaire ignoré", !Interrupteurs.Actif(lines, "fiche_badges", true));
        Check("clé absente : valeur par défaut ; autre que 1 : coupé", Interrupteurs.Actif(lines, "fiche_rang", true) && !Interrupteurs.Actif(lines, "apercu_mt", false)
              && !Interrupteurs.Actif(lines, "apercu_rg", true));

        Console.WriteLine("— date du calcul (v221)");
        int echecs = 0;
        Check("calcul abouti : date retenue", AutoRules.KeepDate(true, ref echecs) && echecs == 0);
        Check("premier échec : date non retenue, calcul à refaire", !AutoRules.KeepDate(false, ref echecs) && echecs == 1);
        Check("deuxième échec de suite : date retenue, compteur remis", AutoRules.KeepDate(false, ref echecs) && echecs == 0);
        Check("une réussite entre deux échecs remet le compteur", !AutoRules.KeepDate(false, ref echecs) && AutoRules.KeepDate(true, ref echecs)
              && !AutoRules.KeepDate(false, ref echecs));
        var calcul = Source("Explorer", "ExtractMt.cs");
        Check("date enregistrée après le calcul, sur le fil du jeu",
              !Source("Explorer", "Auto.cs").Contains("MarkDone(") && Source("Explorer", "Auto.cs").Contains("Extract.EndMt();")
              && calcul.Contains("finally { run.Ended = true; }") && calcul.Contains("if (keep && run.Date is DateTime date) NoteAuto.MarkComputed("));

        Console.WriteLine("— rechargement réuni (v221)");
        var calme = new AutoRules.Settle();
        Check("rien n'a changé : rien à relire", !calme.Due(1000));
        calme.Changed(1000);
        calme.Changed(1100);
        Check("changements rapprochés : on attend le calme", !calme.Due(1100) && !calme.Due(1100 + AutoRules.Settle.QuietMs - 1));
        Check("calme revenu : une seule relecture", calme.Due(1100 + AutoRules.Settle.QuietMs) && !calme.Due(5000));
        bool tot = false;
        long instant = 10000;
        for (; instant < 10000 + AutoRules.Settle.LongestMs; instant += 100) { calme.Changed(instant); tot |= calme.Due(instant); }
        calme.Changed(instant);
        Check("changements sans fin : relecture quand même au bout du délai maximal", !tot && calme.Due(instant));

        Console.WriteLine("— prise en compte sans redémarrer (v219, contrôle des sources)");
        string Source(params string[] path) => File.ReadAllText(Path.Combine(root, Path.Combine(path)));
        var auto = Source("Explorer", "Auto.cs");
        var defaults = Settings(Constant(auto, "DefaultConfig"));
        Check("installation neuve : chaque semaine, F9 et F11 actives", defaults["frequence"][0] == "1s" && defaults["touche_f9"][0] == "1" && defaults["touche_f11"][0] == "1");
        Check("réglages des notes relus quand le fichier change, avec le rythme",
              auto.Contains("ReloadIfChanged();") && auto.Contains("_lastSignature, signature, _period)"));
        var plugin = Source("Explorer", "Plugin.cs");
        Check("F9 désactivable", plugin.Contains("NoteAuto.F9Enabled && Keys.CalcPressed(NoteAuto.CalcKeyName)"));
        // v254c : touche du calcul au choix (un autre mod peut se servir de F9) ; F9 par défaut ; F10, F11, F12 jamais
        Check("v254c : touche du calcul F9 par défaut, choix F5 à F9 seulement",
              defaults["touche_calcul"][0] == "F9" && auto.Contains("CalcKeys = { \"F5\", \"F6\", \"F7\", \"F8\", \"F9\" }")
              && auto.Contains("Array.IndexOf(CalcKeys, v.ToUpperInvariant()) >= 0 ? v.ToUpperInvariant() : \"F9\""));
        Check("v254c : chaque touche admise est lue (ancien et nouveau clavier), F9 sinon",
              new[] { "F5", "F6", "F7", "F8" }.All(k => plugin.Contains("case \"" + k + "\": return Pressed(KeyCode." + k + ", k => k." + k.ToLowerInvariant() + "Key);"))
              && plugin.Contains("default: return Pressed(KeyCode.F9, k => k.f9Key);"));
        Check("v254c : même liste de touches dans la fenêtre",
              Source("Configurateur", "Reglages.cs").Contains("Touches = { \"F5\", \"F6\", \"F7\", \"F8\", \"F9\" }"));
        Check("palettes surveillées par les deux modules", plugin.Contains("fm27_notes_display.json") && Source("Mission1", "Plugin.cs").Contains("ColorsStamp()"));
        var apply = Source("Explorer", "Phase10Apply.cs");
        Check("v243h : l'envoi compare les programmes retenus après le calendrier et la prépa",
              apply.Contains("Phase10Rules.DispatchKey(lines, Files[0], Files[1])")
              && apply.IndexOf("ApplyPrepa();", StringComparison.Ordinal) < apply.IndexOf("Phase10Rules.DispatchKey(lines, Files[0], Files[1])", StringComparison.Ordinal));
        Check("équipe 1 désactivée : ni envoi ni vérification",
              apply.Contains("if (!Phase10Rules.TeamEnabled(mode)) { _dispatch = false; return false; }")
              && apply.Contains("if (!Phase10Rules.TeamEnabled(ColonneSettings.Value(\"phase10_team1_mode\", \"matches\"))) return;"));
    }

    // v220 : lecture des réglages pendant que la fenêtre les écrit ou les remplace
    private static void Partage(string root, string work)
    {
        Console.WriteLine("— lecture pendant une écriture (v220, défaut vu au journal de la v219)");
        var dossier = Directory.CreateDirectory(Path.Combine(work, "partage")).FullName;
        var chemin = Path.Combine(dossier, "fm27explorer_colonne.txt");
        File.WriteAllText(chemin, "\uFEFFactif=1\r\nnote_mode=gen\r\n");
        string Essai() { try { return string.Join("|", Lecture.Lignes(chemin)); } catch (Exception e) { return e.GetType().Name; } }
        const string attendu = "actif=1|note_mode=gen";
        Check("lecture simple, marque d'encodage ôtée", Essai() == attendu, Essai());
        using (new FileStream(chemin, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            bool ancienne = false;
            try { File.ReadAllLines(chemin); } catch (IOException) { ancienne = true; }
            Check("fichier ouvert en écriture : l'ancienne lecture échoue, la nouvelle passe", ancienne && Essai() == attendu, ancienne + " " + Essai());
        }
        var pris = new FileStream(chemin, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var libere = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(50); pris.Dispose(); });
        libere.Start();
        var apres = Essai();
        libere.Join();
        Check("fichier pris un court instant : relu après attente", apres == attendu, apres);
        using (new FileStream(chemin, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check("fichier pris longtemps : erreur, qui n'est pas « absent »", Essai() == "IOException", Essai());
        bool absent = false;
        try { Lecture.Octets(Path.Combine(dossier, "absent.txt")); } catch (Exception e) { absent = Lecture.Absent(e); }
        Check("fichier absent : reconnu comme tel", absent);

        bool fini = false;
        int remplacements = 0;
        var ecrivain = new System.Threading.Thread(() =>
        {
            for (int i = 0; i < 300; i++)
            {
                File.WriteAllText(chemin + ".tmp", "actif=1\r\nnote_mode=" + (i % 2 == 0 ? "na" : "gen") + "\r\n");
                for (int essai = 0; ; essai++)
                {
                    try { File.Replace(chemin + ".tmp", chemin, null); remplacements++; break; }
                    catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && essai < 50) { System.Threading.Thread.Sleep(5); }
                }
                System.Threading.Thread.Sleep(1);
            }
            fini = true;
        });
        ecrivain.Start();
        int lectures = 0;
        var ratees = new List<string>();
        while (!System.Threading.Volatile.Read(ref fini))
        {
            var lu = Essai();
            lectures++;
            if (lu != attendu && lu != "actif=1|note_mode=na") ratees.Add(lu);
        }
        ecrivain.Join();
        Check("300 remplacements pendant des lectures : toutes entières", remplacements == 300 && lectures > 100 && ratees.Count == 0,
              $"{remplacements} remplacements, {lectures} lectures, {ratees.Count} ratées {ratees.FirstOrDefault()}");

        string Source(params string[] path) => File.ReadAllText(Path.Combine(root, Path.Combine(path)));
        var colonne = Source("Explorer", "Colonne.cs");
        Check("colonnes : lues avant d'être effacées, nouvelle tentative sinon",
              colonne.IndexOf("Lecture.Lignes(ConfigPath)") > 0 && colonne.IndexOf("Lecture.Lignes(ConfigPath)") < colonne.IndexOf("Defs.Clear()")
              && !colonne.Contains("in File.ReadAllLines(ConfigPath)") && Source("Explorer", "Plugin.cs").Contains("bool retry = Colonne.ARelire"));
        Check("fiche et aperçu : même lecture partagée, nouvelle tentative sinon",
              Source("Mission1", "NativeMetaUi.cs").Contains("Lecture.Lignes(") && Source("Mission1", "HoverBadges.cs").Contains("Lecture.Lignes(")
              && Source("Mission1", "Plugin.cs").Contains("if (!lu) _displayColorsLastWriteUtc = DateTime.MaxValue;"));
        Check("notes : lues avant d'être effacées, nouvelle tentative sinon (v221)",
              colonne.IndexOf("Lecture.Lignes(path)") > 0 && colonne.IndexOf("Lecture.Lignes(path)") < colonne.IndexOf("Notes.Clear()")
              && !colonne.Contains("File.ReadLines(path)") && colonne.Contains("if (LoadNotes()) _notesStamps = stamps; else ARelire = true;"));
        Check("fenêtre : ne rouvre plus le fichier qu'elle vient de remplacer", !Source("Configurateur", "Reglages.cs").Contains("SetLastWriteTimeUtc"));
    }

    // NA et POT non arrondis, et recalcul quand les réglages du calcul changent
    private static void Fine(string work)
    {
        Console.WriteLine("— réglages du calcul");
        var day = new DateTime(2026, 11, 10);
        const string now = "2;ultime;matchlab";
        string Why(string before, string after) => AutoRules.Due(day, "1/2", day, "1/2", DayOfWeek.Monday, before, after);
        Check("notes d'avant la v208 (réglages non retenus) : recalcul", Why("", now) == AutoRules.OtherSettings);
        Check("mêmes réglages : rien", Why(now, now) == null);
        Check("profil des gardiens changé : recalcul", Why(now, "2;ultime;historique") == AutoRules.OtherSettings);
        Check("moteur changé : recalcul", Why(now, "2;v1;matchlab") == AutoRules.OtherSettings);
        Check("calcul de vérification seule : réglages ignorés", Why("", null) == null);

        Console.WriteLine("— recalcul sans relire le jeu");
        Check("même date, même carrière : dernière lecture réutilisée", AutoRules.CanReuse(day, "1/2", day, "1/2"));
        Check("date du jeu avancée : relecture", !AutoRules.CanReuse(day, "1/2", day.AddDays(1), "1/2"));
        Check("date du jeu revenue en arrière : relecture", !AutoRules.CanReuse(day, "1/2", day.AddDays(-7), "1/2"));
        Check("autre carrière : relecture", !AutoRules.CanReuse(day, "1/2", day, "3/4"));
        Check("autre club : relecture", !AutoRules.CanReuse(day, "1/2", day, "1/9"));
        Check("carrière pas encore reconnue : relecture", !AutoRules.CanReuse(day, "1/2", day, ""));
        Check("carrière jamais reconnue : la date suffit", AutoRules.CanReuse(day, "", day, ""));

        Console.WriteLine("— NA et POT dans le fichier de notes");
        var folder = Path.Combine(work, "na");
        Directory.CreateDirectory(folder);
        var lines = Enumerable.Range(1, 1200).Select(i => new NotesPublish.Line(i, 70, i % 10 == 0 ? null : 75, 2, 70,
            i == 2 ? null : 141, i % 10 == 0 ? null : 153)).ToList();
        NotesPublish.Publish(folder, lines, true, DateTime.UtcNow);
        var repo = MtRepository.Load(Path.Combine(folder, "fm27_notes.tsv"), Path.Combine(folder, "fm27_notes.meta.json"));
        Check("NA 14,1 relu comme 70,5 sur 100", repo.TryGetMt(1, out var a) && a == 70.5 && repo.ColorValid, a.ToString("0.00"));
        Check("POT 15,3 relu comme 76,5 sur 100", repo.TryGetMmax(1, out var p) && p == 76.5, p.ToString("0.00"));
        Check("sans NA dans la ligne : note entière", repo.TryGetMt(2, out var b) && b == 70);
        Check("fichier sans colonne gardien : MMAX vide = gardien (ancienne règle)", !repo.TryGetMmax(10, out _) && repo.IsGoalkeeper(10) && !repo.IsGoalkeeper(1));

        Console.WriteLine("— v251 : POT des gardiens à partir de 22 ans");
        Check("gardien de 21 ans : pas de POT", MmaxEngine.KeeperPot(70.0, 21, 100, 150) == null);
        Check("gardien de 22 ans, PA-CA 5 : +0,4 sur 20 = 72 sur 100", MmaxEngine.KeeperPot(70.0, 22, 100, 105) == 72.0);
        Check("gardien de 22 ans, PA-CA 12 : +0,9 sur 20 = 74,5", MmaxEngine.KeeperPot(70.0, 22, 100, 112) == 74.5);
        Check("gardien de 23 ans, PA-CA 11 : +0,4 (limite de colonne)", MmaxEngine.KeeperPot(70.0, 23, 100, 111) == 72.0);
        Check("gardien de 25 ans, PA-CA 40 : +0,6", MmaxEngine.KeeperPot(70.0, 25, 100, 140) == 73.0);
        Check("gardien de 27 ans, PA-CA 40 : +0,5", MmaxEngine.KeeperPot(70.0, 27, 100, 140) == 72.5);
        Check("gardien de 28 ans : POT = NA", MmaxEngine.KeeperPot(70.0, 28, 100, 140) == 70.0);
        Check("PA sous la CA : écart compté 0", MmaxEngine.KeeperPot(70.0, 24, 120, 110) == 72.0);
        Check("plafond à 100", MmaxEngine.KeeperPot(99.0, 22, 100, 160) == 100.0);
        Check("CA ou PA non lue : pas de POT", MmaxEngine.KeeperPot(70.0, 24, 0, 140) == null && MmaxEngine.KeeperPot(70.0, 24, 100, 0) == null);
        var gkCells = new Dictionary<string, string> { ["Age"] = "24", ["PlayerCurrentAbility"] = "130", ["PlayerPotentialAbility"] = "150" };
        Check("lecture âge, CA, PA dans le jeu", MmaxEngine.KeeperPot(p => gkCells.TryGetValue(p, out var v) ? v : null, 70.0) == 73.0);
        gkCells["PlayerPotentialAbility"] = "";
        Check("PA absente dans le jeu : pas de POT", MmaxEngine.KeeperPot(p => gkCells.TryGetValue(p, out var v) ? v : null, 70.0) == null);
        Check("valeurs publiées : POT 72,3 -> MMAX 72, dixièmes 145", NotesPublish.KeeperValues(72.3, 70) == (72, 145));
        Check("valeurs publiées : pas de POT -> vides", NotesPublish.KeeperValues(null, 70) == (null, null));

        var gkFolder = Path.Combine(work, "na_gk");
        Directory.CreateDirectory(gkFolder);
        // 1 200 joueurs : tous les 10 un gardien ; un sur deux de ces gardiens a un POT (22 ans et plus)
        var gkLines = Enumerable.Range(1, 1200).Select(i => i % 10 == 0
            ? new NotesPublish.Line(i, 60, i % 20 == 0 ? 63 : null, 2, 60, 120, i % 20 == 0 ? 126 : null, Gk: true)
            : new NotesPublish.Line(i, 70, 75, 2, 70, 141, 153, Gk: false)).ToList();
        NotesPublish.Publish(gkFolder, gkLines, true, DateTime.UtcNow);
        var gkText = File.ReadAllText(Path.Combine(gkFolder, "fm27_notes.tsv"));
        Check("colonne « gardien » écrite", gkText.StartsWith("index\tnote\tmmax_p90\trg\tmt_raw\tna10\tpot10\tuid\tgardien\n"));
        var gkRepo = MtRepository.Load(Path.Combine(gkFolder, "fm27_notes.tsv"), Path.Combine(gkFolder, "fm27_notes.meta.json"));
        bool gkPot = gkRepo.TryGetMmax(20, out var gp);
        Check("gardien avec POT : reconnu gardien, POT 12,6 relu 63", gkRepo.IsGoalkeeper(20) && gkPot && gp == 63.0, gp.ToString("0.00"));
        Check("gardien sans POT : reconnu gardien, POT vide", gkRepo.IsGoalkeeper(10) && !gkRepo.TryGetMmax(10, out _));
        Check("joueur de champ : pas gardien", !gkRepo.IsGoalkeeper(1) && gkRepo.ColorValid);
        Check("centile des joueurs de champ sans les gardiens", gkRepo.PercentileInWorld(70.5) == 0 && gkRepo.PercentileInWorld(71) == 100);
        Check("centile des gardiens parmi les gardiens", gkRepo.PercentileInGoalkeepers(60) == 0 && gkRepo.PercentileInGoalkeepers(61) == 100);
        Check("sans gardien marqué : pas de colonne", !System.Text.Encoding.UTF8.GetString(NotesPublish.BuildTsv(lines)).Contains("gardien"));
    }

    private static void Columns(string root, string work)
    {
        Console.WriteLine("— colonnes : retrait, recoloration, couleurs");
        var ours = new[] { "alexjv-meta-mt", "alexjv-meta-mmax", "alexjv-meta-rg" };
        var removed = AutoRules.ToRemove(new[] { "portrait-name", "alexjv-meta-mt", "age", "alexjv-meta-mt" }, ours);
        Check("retrait : seulement les colonnes affichées, une fois", removed.SequenceEqual(new[] { "alexjv-meta-mt" }), string.Join(",", removed));
        Check("retrait : tableau sans nos colonnes, ou liste illisible : rien",
            AutoRules.ToRemove(new[] { "age" }, ours).Count == 0 && AutoRules.ToRemove(null, ours).Count == 0);

        IntPtr t1 = 1, t2 = 2;
        var rows = new BoundRows<string>(3);
        rows.Set(t1, 11, "a");
        rows.Set(t1, 12, "b");
        rows.Set(t2, 21, "c");
        Check("lignes rangées par tableau", rows.Of(t1).SequenceEqual(new[] { "a", "b" }) && rows.Of(t2).SequenceEqual(new[] { "c" }));
        rows.Set(t2, 11, "a2");
        Check("ligne réutilisée : ancienne fiche remplacée", rows.Of(t1).SequenceEqual(new[] { "b" }) && rows.Of(t2).SequenceEqual(new[] { "c", "a2" }) && rows.Count == 3);
        rows.Set(t1, 13, "d");
        Check("capacité : la liaison la plus ancienne est oubliée", rows.Count == 3 && rows.Of(t1).SequenceEqual(new[] { "d" }));
        Check("tableaux connus", rows.Tables().OrderBy(x => (long)x).SequenceEqual(new[] { t1, t2 }));

        var plan = new RecolorPlan(250, 3000);
        Check("rien de demandé", plan.Due(0) == null);
        plan.Ask(t1, 1000);
        Check("pas avant le premier délai", plan.Due(1100) == null);
        var first = plan.Due(1250);
        Check("premier passage, pas le dernier", first != null && first.Count == 1 && first[0].Table == t1 && !first[0].Last);
        Check("passage suivant seulement après le délai", plan.Due(1300) == null && plan.Due(1500) != null);
        var last = plan.Due(4000);
        Check("fin de la durée : dernier passage puis plus rien", last != null && last[0].Last && plan.Count == 0 && plan.Due(9000) == null);
        plan.Ask(t1, 10000);
        plan.Ask(t1, 12900);
        var again = plan.Due(13200);
        Check("nouvelle demande : la durée repart", again != null && !again[0].Last);
        int passes = 0;
        plan = new RecolorPlan(250, 3000);
        plan.Ask(t2, 0);
        for (long now = 0; now <= 20000; now += 16)
            if (plan.Due(now) != null) passes++;
        Check("à 60 images par seconde : une douzaine de passages, pas un par image", passes >= 10 && passes <= 13, passes.ToString());

        // Gardien comparé aux gardiens sur les trois surfaces
        var folder = Path.Combine(work, "gardiens");
        Directory.CreateDirectory(folder);
        var lines = Enumerable.Range(1, 1200).Select(i => i % 10 == 0
            ? new NotesPublish.Line(i, 20 + i % 40, null, 2, 20 + i % 40)
            : new NotesPublish.Line(i, 40 + i % 50, 95, 2, 40 + i % 50)).ToList();
        NotesPublish.Publish(folder, lines, true, DateTime.UtcNow);
        var repo = MtRepository.Load(Path.Combine(folder, "fm27_notes.tsv"), Path.Combine(folder, "fm27_notes.meta.json"));
        double gk = NoteModes.PercentileFor(repo, 10, 55), field = NoteModes.PercentileFor(repo, 11, 55);
        Check("même note : centile du gardien parmi les gardiens", gk == repo.PercentileInGoalkeepers(55) && field == repo.PercentileInWorld(55) && gk > field, gk.ToString("0") + " / " + field.ToString("0"));
        string Source(string folderName, string file) => File.ReadAllText(Path.Combine(root, folderName, file));
        var cells = Source("Explorer", "CellColors.cs");
        Check("tableaux : même règle que l'aperçu et la fiche",
            cells.Split("NoteModes.PercentileFor(_repo, person").Length == 2 && cells.Split("!Look(id, person, out var fg").Length == 3
            && !cells.Contains("PercentileInWorld"));
        var profile = Source("Mission1", "NativeMetaUi.cs");
        Check("fiche : palette réglée, plus de palette fixe",
            profile.Contains("ScoutAttributeTextColor(percentile)") && !profile.Contains("ScoutPercentileColor(") && !profile.Contains("ScoutPercentileTextColor("));
        var columns = Source("Explorer", "Colonne.cs");
        Check("recoloration demandée après F11, ajout automatique, vue déjà équipée et remise des colonnes",
            columns.Split("CellColors.Recolor(t)").Length == 5);
    }

    private static void Refresh(string root)
    {
        Console.WriteLine("— colonnes : nouveaux noms quand l'affichage change");
        var ids = new[] { "alexjv-meta-mt", "alexjv-meta-mmax" };
        string na = AutoRules.ColumnSignature("na", ids, 10, 20), gen = AutoRules.ColumnSignature("gen", ids, 10, 20);
        string off = AutoRules.ColumnSignature("off", Array.Empty<string>(), 10, 20);
        // Suite de l'essai du 04/12 : NA, GEN, NA, Désactivé, NA, puis rien de changé
        var seen = new List<int>();
        string previous = null;
        int generation = 0;
        foreach (var current in new[] { na, gen, na, off, na, na })
        {
            if (AutoRules.NewGeneration(previous, current)) generation++;
            previous = current;
            seen.Add(generation);
        }
        Check("NA, GEN, NA, Désactivé, NA, inchangé : noms 0,1,2,2,3,3", seen.SequenceEqual(new[] { 0, 1, 2, 2, 3, 3 }), string.Join(",", seen));
        Check("nouvelles notes (joueurs ou préparateurs) : nouveaux noms",
            AutoRules.NewGeneration(na, AutoRules.ColumnSignature("na", ids, 11, 20)) && AutoRules.NewGeneration(na, AutoRules.ColumnSignature("na", ids, 10, 21)));
        Check("colonnes réglées différentes : nouveaux noms", AutoRules.NewGeneration(na, AutoRules.ColumnSignature("na", new[] { ids[0] }, 10, 20)));
        var names = Enumerable.Range(0, 30).Select(i => AutoRules.GenerationName("fm27alexjvmetamt", i)).ToList();
        Check("premier nom inchangé, les suivants tous différents", names[0] == "fm27alexjvmetamt" && names[2] == "fm27alexjvmetamtv2" && names.Distinct().Count() == 30);
        Check("aucun nom de colonne note ne devient un nom RG ou MMAX",
            names.All(n => !n.Contains("rg") && !n.Contains("mmax")));
        var table = new[] { "select", "alexjv-meta-mt", "position", "alexjv-meta-mmax", "age", "alexjv-meta-mt" };
        var places = AutoRules.ToRefresh(table, ids);
        Check("remise : nos colonnes affichées, une fois, avec leur place",
            places.Count == 2 && places[0] == ("alexjv-meta-mt", 1) && places[1] == ("alexjv-meta-mmax", 3));
        var list = table.Take(5).ToList();
        foreach (var p in places) list.Remove(p.Id);
        foreach (var p in places) list.Insert(p.Index, p.Id);
        Check("retirer puis remettre dans cet ordre rend la même vue", list.SequenceEqual(table.Take(5)), string.Join(" ", list));
        Check("tableau sans nos colonnes, ou illisible : rien à remettre",
            AutoRules.ToRefresh(new[] { "age" }, ids).Count == 0 && AutoRules.ToRefresh(null, ids).Count == 0);

        Console.WriteLine("— lecture F9 : petits lots pendant l'utilisation");
        Check("geste récent : petits lots ; 4 s sans geste : pleine vitesse",
            AutoRules.Gentle(true, 0.2) && AutoRules.Gentle(true, 3.9) && !AutoRules.Gentle(true, 4) && !AutoRules.Gentle(true, double.MaxValue));
        Check("réglage calcul_discret=0 : jamais de petits lots", !AutoRules.Gentle(false, 0));
        Check("taille des lots : plafonnée seulement pendant l'utilisation, jamais agrandie",
            AutoRules.BatchChannels(12000, true) == 2000 && AutoRules.BatchChannels(12000, false) == 12000 && AutoRules.BatchChannels(1000, true) == 1000);

        // v247 : lots accrochés au tableau affiché : bien plus petits pendant l'utilisation
        Check("v247 : tableau affiché + utilisation : 500 au plus ; nœud permanent : 2000 ; sans geste : pleine taille",
            AutoRules.BatchChannels(12000, true, onUi: true) == 500 && AutoRules.BatchChannels(12000, true, onUi: false) == 2000
            && AutoRules.BatchChannels(12000, false, onUi: true) == 12000 && AutoRules.BatchChannels(300, true, onUi: true) == 300);

        double idle = UserActivity.SecondsSinceInput();
        Check("instant du dernier geste lu dans Windows", idle >= 0 && idle < 30 * 86400, idle.ToString("0.0") + " s");

        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        var columns = Source("Colonne.cs");
        Check("anciens noms toujours traduits pour le moteur", columns.Contains("ByOwnId[kv.Key] = Current(kv.Value) ?? Retired(kv.Value);"));
        var loop = Source("Plugin.cs");
        int declare = loop.IndexOf("Colonne.EnsureProperties();", StringComparison.Ordinal), put = loop.IndexOf("Colonne.TickRefresh();", StringComparison.Ordinal),
            add = loop.IndexOf("Colonne.TickAutoAdd();", StringComparison.Ordinal);
        Check("boucle : noms déclarés, puis colonnes remises, puis ajout automatique", declare > 0 && put > declare && add > put);
        var read = Source("Extract.cs");
        Check("lecture : pause et petits lots seulement pendant l'utilisation",
            read.Contains("if (_gentle && now < _resumeAt) return;") && read.Contains("AutoRules.BatchChannels(_channels, _gentle, Anchor.OnUi(parentKey)) / perItem"));
        var squadSrc = Source("ExtractEffectif.cs");
        var mtSrc = Source("ExtractMt.cs");
        var autoSrc = Source("Auto.cs");
        Check("v247 : lectures de joueurs accrochées au nœud permanent d'abord (aucune au tableau affiché par défaut)",
            !read.Contains("Parent = () => Anchor.PersonParent,") && !mtSrc.Contains("Parent = () => Anchor.PersonParent,")
            && !squadSrc.Contains("Parent = () => Anchor.PersonParent,")
            && autoSrc.Contains("public static ulong ReadParent => Permanent != 0 ? Permanent : PersonParent;"));
        Check("v247 : nœud permanent essayé au départ du calcul complet", mtSrc.Contains("if (Anchor.CanTest) Anchor.TryNextCandidate();"));
        Check("v247 : condition relue entre deux lots, phase mise de côté puis reprise",
            read.Contains("if (TryDetour()) return;") && read.Contains("if (_detour != null) EndDetour();")
            && read.Contains("if (_detour != null) AbandonDetour(reason);") && squadSrc.Contains("RestoreDetour(d);"));
        Check("v247 : une seule publication à la fois, relecture jamais publiée après de nouvelles notes",
            squadSrc.Contains("lock (PublishLock) PublishSquadLocked(job);") && mtSrc.Contains("lock (PublishLock)")
            && squadSrc.Contains("les notes ont été remplacées pendant la relecture"));
        // v248 : calcul discret coupé = aucun ralentissement ; championnat manuel (Maj+F9) ; avancement pour la fenêtre
        Check("v248 : discret coupé : une image longue ne réduit plus les lots et le repos n'empêche plus de les doubler",
            AutoRules.NextChannels(8000, 1000, 12000, true, 1, true, false, quiet: false) == 12000
            && AutoRules.NextChannels(8000, 1000, 12000, true, 1, false, true, quiet: false) == 12000
            && AutoRules.NextChannels(8000, 1000, 12000, true, 1, true, false) == AutoRules.GentleChannels
            && AutoRules.NextChannels(8000, 1000, 12000, true, 1, false, true) == 8000
            && AutoRules.NextChannels(8000, 1000, 12000, false, 1, false, false, quiet: false) == 4000
            && read.Contains("_longFrame, DateTime.Now < _calmUntil, Quiet);"));
        Check("v248 : message de départ selon le réglage discret, avec la durée estimée et le conseil",
            mtSrc.Contains("(Quiet ? \"Calcul discret : plus lent") && mtSrc.Contains("Calcul discret coupé : vitesse pleine")
            && mtSrc.Contains("il est conseillé de ne pas jouer"));
        var d248 = new DateTime(2027, 3, 3);
        Check("v248 : championnat « manuel » : jamais relu tout seul",
            SquadRules.DivisionMode("Manuel") == "manuel" && !SquadRules.DivisionDue("manuel", null, d248) && !SquadRules.DivisionDue("manuel", d248.AddDays(-30), d248));
        Check("v248 : Maj+F9 relit le championnat à la demande, F9 seul inchangé",
            Source("Plugin.cs").Contains("Keys.Held(KeyCode.LeftShift, KeyCode.RightShift, k => k.shiftKey)) Effectif.RequestDivision();")
            && squadSrc.Contains("bool division = notes && (_forceDivision || SquadRules.DivisionDue(")
            && squadSrc.Contains("if (!force && !SquadRules.SquadDue("));
        var prog = Source("ExtractProgress.cs");
        Check("v248 : avancement écrit pour la fenêtre (début, chaque étape, fin) sans gêner la relecture glissée",
            mtSrc.Contains("ProgressBegin(\"complet\");") && squadSrc.Contains("if (job.Division) ProgressBegin(\"championnat\");")
            && read.Contains("ProgressTick();") && read.Contains("ProgressStepEnded(_phase, t);") && read.Contains("ProgressEnd(reason);")
            && prog.Contains("if (_progressKind == null || _detour != null) return;") && prog.Contains("File.Move(tmp, StatePath2, true);"));
        // v248b : Ctrl+F9 relit la condition à la demande ; pastilles d'aperçu seulement dans un popup nommé
        Check("v248b : Ctrl+F9 = condition (avant Maj+F9 et F9 seul), hors calcul comme pendant F9",
            Source("Plugin.cs").Contains("k => k.ctrlKey)) Effectif.RequestCondition();\n                else if (Keys.Held(KeyCode.LeftShift")
            && squadSrc.Contains("bool force = _forceDivision || _forceCond;") && squadSrc.Contains("bool division = notes && (_forceDivision || SquadRules.DivisionDue(")
            && squadSrc.Contains("if (!force && !SquadRules.SquadDue(SquadState.ParseDate(state.LastSquadDate), date)) { _detourDecided = key; return null; }")
            && squadSrc.Contains("_detourDecided = \"\";") && squadSrc.Contains("Ctrl+F9 : condition PAS relue"));
        var hover = File.ReadAllText(Path.Combine(root, "Mission1", "HoverBadges.cs"));
        Check("v248b : écran d'offre ou de contrat (objectID sans popup) : aucune petite pastille",
            hover.Contains("if (popup == null) { TraceRoot(e); return; }") && !hover.Contains("bestWidth")
            && FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName("PlayerReportHeaderTooltip") && FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName("PreviewPopup")
            && !FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName("GridLayoutElementContent") && !FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName("Frame")
            && !FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName("") && !FMAlexjvScoutMetaFM27.PreviewSettle.IsPopupName(null));
    }

    // v222 : colonnes dans le tableau de la vue tactique, et sonde du terrain
    private static void Tactics(string root)
    {
        Console.WriteLine("— vue tactique (v222)");
        var players = new[] { "name", "job", "international-youth-goals", "goals" };
        var tactics = new[] { "tactic-ability", "goals", "apps" };
        Check("tableau de joueurs : le modèle réglé, même s'il a aussi « Buts »",
            AutoRules.Donor("job", players) == "job" && AutoRules.Donor("international-youth-goals", players) == "international-youth-goals");
        Check("vue tactique : les trois colonnes copient « Buts »",
            AutoRules.Donor("job", tactics) == "goals" && AutoRules.Donor("international-youth-goals", tactics) == "goals");
        Check("autre tableau avec « Buts », sans la marque tactique : rien",
            AutoRules.Donor("job", new[] { "goals", "apps" }) == null);
        Check("marque tactique sans « Buts » : rien", AutoRules.Donor("job", new[] { "tactic-ability" }) == null);
        Check("liaison du joueur reconnue : préfixe gardé",
            AutoRules.PlayerBinding("binding.Player.goals", out var prefix) && prefix == "binding.Player.");
        Check("autres formes de liaison refusées",
            new[] { "binding.goals", "binding.Player.", "binding.Player.stats.goals", "Player.goals", null }
                .All(x => !AutoRules.PlayerBinding(x, out _)));
        Check("ligne en fiche (vue tactique) : le joueur d'abord, sinon la personne",
            AutoRules.RowPlayer(new[] { "Person", "Player", "Tactic" }) == "Player" && AutoRules.RowPlayer(new[] { "Tactic", "Person" }) == "Person");
        Check("fiche sans joueur : rien à colorer", AutoRules.RowPlayer(new[] { "Tactic", "MatchPlayer" }) == null);
        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        Check("couleurs : le joueur d'une ligne en fiche est cherché dans ses champs",
            Source("CellColors.cs").Contains("if (r == null) { r = RowPlayer(o); fromRecord = r != null; }"));
        var columns = Source("Colonne.cs");
        Check("vue tactique : colonne ajoutée seulement liée à notre propriété, jamais sous « Buts »",
            columns.Contains("if (!_own || !AutoRules.PlayerBinding(to, out _)) continue;")
            && columns.Contains("if (tactic != null && !bound)") && columns.Contains("bound = tactic == null;"));
        Check("tri : ligne sans personne, valeur du canal gardée", columns.Contains("if (dref == 0) return null;"));
        var declared = new System.Collections.Generic.Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
            { [AutoRules.GenerationName("fm27x", 0)] = 7, [AutoRules.GenerationName("fm27x", 1)] = 9 };
        Check("nom de colonne pas encore déclaré : aucun identifiant, il sera déclaré",
            AutoRules.DeclaredId(declared, AutoRules.GenerationName("fm27x", 1)) == 9
            && AutoRules.DeclaredId(declared, AutoRules.GenerationName("fm27x", 2)) == 0 && AutoRules.DeclaredId(declared, "FM27X") == 7);
        Check("colonnes redemandées : l'identifiant suit le nouveau nom, jamais l'ancien",
            columns.Contains("d.OwnId = AutoRules.DeclaredId(Registered, d.OwnName);")
            && columns.Contains("COLONNE_NOM : "));
        Check("terrain : valeur dans sa couleur ; couleurs coupées : blanc ; aucune valeur : rien",
            AutoRules.PitchText("5,9", "#111111") == "<color=#111111>5,9</color>" && AutoRules.PitchText("D", null) == "<color=#FFFFFF>D</color>"
            && AutoRules.PitchText("", "#222222") == "" && AutoRules.PitchText(null, null) == "");
        Check("terrain : écrit sur la ligne des étoiles, dans la carte",
            AutoRules.PitchRow(15.5f, 10.6f) == (15.5f, 10.6f));
        Check("terrain : mise en page inconnue ou invraisemblable, place relevée sur les captures",
            new[] { (0f, 0f), (float.NaN, float.NaN), (-9f, 11f), (60f, 11f), (15f, 44f) }.All(p => AutoRules.PitchRow(p.Item1, p.Item2) == (15f, 11f)));
        var pitch = Source("PitchNotes.cs");
        Check("terrain : terrain_notes=0 au lancement, aucun crochet",
            pitch.Contains("ColonneSettings.Value(\"terrain_notes\", \"1\") != \"0\"")
            && System.Text.RegularExpressions.Regex.IsMatch(Source("Plugin.cs"), @"if \(PitchNotes\.Wanted\)\s+PatchEach\([^;]*typeof\(PitchNotePatches\)"));
        Check("terrain : étiquette transparente à la souris, aucun écouteur d'interface",
            pitch.Contains("label.pickingMode = PickingMode.Ignore;") && !pitch.Contains("RegisterCallback")
            && !pitch.Contains("EventCallbackRegistry") && !pitch.Contains("TooltipEvent"));
        var advisor = Source("TrainingAdvisor.cs");
        Check("conseil : chronométré autour, décisions dans la même fonction qu'avant",
            advisor.Contains("try { return RunTeamAuto(frame); }") && advisor.Contains("if (TickTeamAuto(_frames)) _adviceDate = GameDate.Date.Value.Date;"));
        Check("conseil et décision : aucune écriture sur le fil du jeu, tout est confié au fil d'écriture",
            !System.Text.RegularExpressions.Regex.IsMatch(advisor, @"File\.WriteAllText\([^;]*PHASE10_(WEEKLY_ADVICE|DECISION)")
            && advisor.Split("WriteAdvice(").Length - 1 == 5 && advisor.Contains("private static readonly BackgroundFiles _files = new();")
            && advisor.Contains("_files.Post(Path.Combine(BepInEx.Paths.ConfigPath, \"PHASE10_DECISION.txt\"), decision, decision);"));
        var applying = Source("Phase10Apply.cs");
        Check("application : conseil de la session lu en mémoire avant tout accès au fichier",
            applying.Contains("var posted = TrainingAdvisor.LatestAdvice;")
            && applying.Contains("if (posted == null && !File.Exists(path))")
            && applying.Contains("var lines = posted != null ? posted.Lines : AdviceLines(path);")
            && applying.Contains("(DateTime.UtcNow - (posted != null ? posted.At : File.GetLastWriteTimeUtc(path))).TotalSeconds < 180;")
            && applying.Split("AdviceLines(path)").Length == 2);
        Check("terrain : note plus petite, collée au bord",
            AutoRules.PitchFont == 8.5f && AutoRules.PitchLeft == 0f && pitch.Contains("label.style.fontSize = AutoRules.PitchFont;")
            && pitch.Contains("label.style.left = AutoRules.PitchLeft;"));
        Advice(work: Path.Combine(Path.GetTempPath(), "alexjv-conseil-" + Guid.NewGuid().ToString("N")));
        Check("terrain : même règle de valeur et de couleur que les tableaux, liaison refermée",
            pitch.Contains("CellColors.Look(") && !pitch.Contains("PercentileFor") && pitch.Contains("BindingUtils.UnbindIfValid(ref key, _none);"));
    }

    // Conseil réécrit seulement quand il change, et mesure d'un passage lent
    private static void Advice(string work)
    {
        Console.WriteLine("— conseil réécrit seulement quand il change ; mesure d'un passage lent");
        string Team(string stamp, string week) => "PHASE10_WEEKLY_ADVICE TEAM " + stamp + " gameDate=2026-09-11 fixtures=40 maxFixture=2027-05-20\n" + week + "\n";
        string one = Team("2026-12-04T22:00:00.1234567Z", "S+0 | A"), same = Team("2026-12-04T22:05:09.7654321Z", "S+0 | A");
        string other = Team("2026-12-04T22:05:09.7654321Z", "S+0 | B");
        Check("conseil : l'horodatage seul ne compte pas",
            AutoRules.AdviceKey(one) != null && AutoRules.AdviceKey(one) == AutoRules.AdviceKey(same) && !AutoRules.AdviceKey(one).Contains("22:00"));
        Check("conseil : une semaine changée ou une autre date de jeu comptent",
            AutoRules.AdviceKey(one) != AutoRules.AdviceKey(other)
            && AutoRules.AdviceKey(one) != AutoRules.AdviceKey(one.Replace("gameDate=2026-09-11", "gameDate=2026-09-12")));
        Check("conseil saisi à la main, sans date de jeu : réécrit à chaque fois, sa fraîcheur est celle du fichier",
            AutoRules.AdviceKey("PHASE10_WEEKLY_ADVICE MANUAL 2026-12-04T22:00:00Z\nS+0 | A\n") == null && AutoRules.AdviceKey(null) == null);
        const string stop = "PHASE10_WEEKLY_ADVICE STOP | equipe du manager introuvable\n";
        Check("message d'arrêt : écrit une seule fois", AutoRules.AdviceKey(stop) == stop);

        Directory.CreateDirectory(work);
        try
        {
            var path = Path.Combine(work, "conseil.txt");
            var files = new AutoRules.FileOnChange();
            Check("premier passage : écrit", files.Write(path, one, AutoRules.AdviceKey(one)) && File.ReadAllText(path) == one);
            Check("même conseil : fichier laissé tel quel", !files.Write(path, same, AutoRules.AdviceKey(same)) && File.ReadAllText(path) == one);
            Check("conseil changé : écrit", files.Write(path, other, AutoRules.AdviceKey(other)) && File.ReadAllText(path) == other);
            File.Delete(path);
            Check("fichier supprimé : réécrit", files.Write(path, other, AutoRules.AdviceKey(other)) && File.Exists(path));
            File.WriteAllText(path, "changé ailleurs");
            File.SetLastWriteTimeUtc(path, System.DateTime.UtcNow.AddMinutes(3));
            Check("fichier changé par ailleurs : réécrit", files.Write(path, other, AutoRules.AdviceKey(other)) && File.ReadAllText(path) == other);
            Check("sans clé : écrit à chaque fois", files.Write(path, "STOP", null) && files.Write(path, "STOP", null));
            Check("après un écrit sans clé, le conseil revient", files.Write(path, other, AutoRules.AdviceKey(other)) && File.ReadAllText(path) == other);
            bool failed = false;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { files.Write(path, one, AutoRules.AdviceKey(one)); } catch (IOException) { failed = true; }
            }
            Check("écriture impossible : erreur rendue comme avant, retentée ensuite",
                failed && files.Write(path, one, AutoRules.AdviceKey(one)) && File.ReadAllText(path) == one);
            Check("octets inchangés par rapport à la v224 (même encodage)", File.ReadAllBytes(path)[0] == 0xEF);
        }
        finally { try { Directory.Delete(work, true); } catch { } }

        Background(work + "-fond", one, other);

        var trace = new SlowTrace();
        trace.Start();
        System.Threading.Thread.Sleep(300);
        trace.Step("attente");
        long waited = trace.Stop();
        var report = trace.Report();
        int Processor(string text) => int.Parse(System.Text.RegularExpressions.Regex.Match(text, @"processeur (\d+) ms").Groups[1].Value);
        Check("passage qui attend : processeur presque nul", waited >= 280 && Processor(report) < 100, report);
        Check("rapport : étapes, ramasse-miettes, défauts de page, mémoire libre",
            report.Contains("attente=") && report.Contains("ramasse-miettes +") && System.Text.RegularExpressions.Regex.IsMatch(report, @"défauts de page \+\d+")
            && System.Text.RegularExpressions.Regex.IsMatch(report, @"mémoire libre \d+\.\d Go sur \d+\.\d"), report);
        int idle = Processor(report);
        trace.Start();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double sink = 0;
        while (clock.ElapsedMilliseconds < 600) sink += Math.Sqrt(clock.ElapsedTicks);
        trace.Stop();
        report = trace.Report();
        Check("passage qui calcule : processeur compté, anciennes étapes oubliées", sink > 0 && Processor(report) >= 90 && Processor(report) > idle && !report.Contains("attente="), report);
    }

    // Écritures hors du fil du jeu (v226)
    private static void Background(string work, string one, string other)
    {
        Console.WriteLine("— conseil écrit hors du fil du jeu");
        Directory.CreateDirectory(work);
        try
        {
            string path = Path.Combine(work, "conseil.txt"), second = Path.Combine(work, "decision.txt");

            // Disque qui retient la première écriture 1,5 s (04/12 : jusqu'à 12,9 s)
            var written = new List<string>();
            int writer = -1;
            var release = new System.Threading.ManualResetEventSlim();
            var entered = new System.Threading.ManualResetEventSlim();
            var slow = new BackgroundFiles((p, text, key) =>
            {
                writer = Environment.CurrentManagedThreadId;
                entered.Set();
                release.Wait(10000);
                lock (written) written.Add(text);
            });
            var clock = System.Diagnostics.Stopwatch.StartNew();
            slow.Post(path, one, "a");
            entered.Wait(5000);
            for (int i = 0; i < 5; i++) slow.Post(path, "intermédiaire " + i, "i" + i);
            slow.Post(path, other, "b");
            long posting = clock.ElapsedMilliseconds;
            Check("disque retenu : le fil du jeu confie et repart", posting < 500 && written.Count == 0, posting + " ms");
            Check("disque retenu : le dernier conseil est déjà lisible en mémoire",
                slow.Latest(path)?.Text == other && slow.Latest(path.ToUpperInvariant())?.Text == other && slow.Latest(second) == null);
            Check("attente bornée quand le disque ne rend pas la main", !slow.Wait(100));
            System.Threading.Thread.Sleep(700);
            release.Set();
            Check("disque revenu : seuls le premier et le dernier contenu sont écrits",
                slow.Wait(5000) && written.Count == 2 && written[0] == one && written[1] == other, string.Join(" / ", written.Count));
            Check("écriture faite par un autre fil", writer != -1 && writer != Environment.CurrentManagedThreadId);
            var message = slow.TakeMessage();
            Check("écriture lente : dite au fil du jeu, avec sa durée et le fichier",
                message != null && System.Text.RegularExpressions.Regex.IsMatch(message, @"^écriture lente, hors du jeu : \d{3,} ms \(conseil\.txt\)$")
                && slow.TakeMessage() == null, message);

            // Écrivain ordinaire : fichier écrit, réécrit seulement au changement, lignes identiques à la relecture
            var files = new BackgroundFiles();
            var before = System.DateTime.UtcNow;
            files.Post(path, one, AutoRules.AdviceKey(one));
            files.Post(second, "gameDate=2026-09-11\n", "gameDate=2026-09-11\n");
            Check("deux fichiers écrits", files.Wait(5000) && File.ReadAllText(path) == one && File.ReadAllText(second) == "gameDate=2026-09-11\n");
            var posted = files.Latest(path);
            Check("mémoire et fichier : mêmes lignes", posted.Lines.SequenceEqual(File.ReadAllLines(path)) && posted.Lines.Length == 2);
            Check("instant du contenu confié", posted.At >= before.AddSeconds(-1) && posted.At <= System.DateTime.UtcNow.AddSeconds(1));
            File.SetLastWriteTimeUtc(path, new System.DateTime(2020, 1, 1, 0, 0, 0, System.DateTimeKind.Utc));
            var kept = new BackgroundFiles();
            kept.Post(path, one, AutoRules.AdviceKey(one));
            kept.Wait(5000);
            var stamp = File.GetLastWriteTimeUtc(path);
            kept.Post(path, one.Replace("22:00:00", "22:30:00"), AutoRules.AdviceKey(one));
            Check("même conseil confié à nouveau : fichier laissé tel quel",
                kept.Wait(5000) && File.GetLastWriteTimeUtc(path) == stamp && File.ReadAllText(path) == one);

            // Écriture impossible : dite, sans arrêter le fil ; le passage suivant réussit
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                kept.Post(path, other, AutoRules.AdviceKey(other));
                kept.Wait(5000);
            }
            message = kept.TakeMessage();
            Check("écriture impossible : dite au fil du jeu", message != null && message.StartsWith("écriture impossible (conseil.txt) : IOException"), message);
            kept.Post(path, other, AutoRules.AdviceKey(other));
            Check("écriture suivante réussie", kept.Wait(5000) && File.ReadAllText(path) == other);

            var failing = new BackgroundFiles((p, text, key) => throw new IOException("x"));
            for (int i = 0; i < BackgroundFiles.MaxMessages + 10; i++) { failing.Post(path, one, null); failing.Wait(1000); }
            int count = 0;
            while (failing.TakeMessage() != null) count++;
            Check("messages bornés", count == BackgroundFiles.MaxMessages, count.ToString());
        }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    // Semaines envoyées : le calendrier (parcours de l'interface) n'est cherché qu'au moment de relire
    private static void Weeks(string root, string work)
    {
        Console.WriteLine("— entraînement : calendrier cherché seulement pour relire");
        string before = BepInEx.Paths.ConfigPath;
        var monday = new DateTime(2026, 8, 10);
        GameDate.Date = new DateTime(2026, 8, 12);
        int searches = 0;
        Func<FM.UI.CalendarReference> find = () => { searches++; return new FM.UI.CalendarReference(); };
        void Folder(string name, string team, string state, string categories = "")
        {
            var folder = Path.Combine(work, "semaines_" + name);
            Directory.CreateDirectory(folder);
            BepInEx.Paths.ConfigPath = folder;
            ColonneSettings.Invalidate();
            File.WriteAllText(Path.Combine(folder, "PHASE10_WEEK_RECORDS.txt"),
                state == null ? "" : $"2026-08-12T10:00:00.0000000Z|{team}|2026-08-10|a.fmf|{state}|0|{categories}||0||0\n");
            File.SetLastWriteTimeUtc(Path.Combine(folder, "PHASE10_WEEK_RECORDS.txt"), DateTime.UtcNow.AddSeconds(-searches - name.Length * 60));
            searches = 0;
            Phase10Verify.Reads = 0;
        }
        void Frames(string team, int count) { for (int i = 0; i < count; i++) Phase10WeekRecords.VerifyTeam(team, find); }
        try
        {
            Folder("aucune", "1", null);
            Frames("1", 1000);
            Check("aucune semaine envoyée : calendrier jamais cherché", searches == 0, searches.ToString());
            Folder("verifiee", "2", "VERIFIED", "TU6");
            Frames("2", 1000);
            Check("semaine déjà vérifiée : jamais cherché", searches == 0, searches.ToString());
            Folder("recente", "3", null);
            Phase10WeekRecords.MarkSent("3", monday, "a.fmf");
            Frames("3", 1000);
            Check("envoi de moins de 5 s : pas encore cherché", searches == 0, searches.ToString());
            Folder("attente", "4", "SENT");
            Phase10Verify.Next = () => new Phase10Verify.Acc();      // semaine pas encore lisible
            Frames("4", 1000);
            Check("semaine en attente, 1000 images rapprochées : une seule recherche, une lecture", searches == 1 && Phase10Verify.Reads == 1, searches + " / " + Phase10Verify.Reads);
            System.Threading.Thread.Sleep(1100);
            Phase10Verify.Next = () => { var a = new Phase10Verify.Acc { DaysRead = 7, DatesOk = 7, Events = 6 }; a.Categories["TU"] = 6; return a; };
            Frames("4", 1000);
            Check("une seconde plus tard : relue et vérifiée comme avant",
                searches == 2 && File.ReadAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_WEEK_RECORDS.txt")).Contains("|VERIFIED|0|TU6|"), searches.ToString());
            System.Threading.Thread.Sleep(1100);
            Frames("4", 1000);
            Check("vérifiée : plus aucune recherche", searches == 2, searches.ToString());
            Folder("rapide", "5", "SENT");
            Phase10WeekRecords.SimRapide = true;
            Frames("5", 1000);
            Check("simulation rapide : jamais cherché", searches == 0, searches.ToString());
            Phase10WeekRecords.SimRapide = false;
            Folder("absent", "6", "SENT");
            int empty = 0;
            for (int i = 0; i < 3; i++) Phase10WeekRecords.VerifyTeam("6", () => { empty++; return null; });
            Check("calendrier introuvable : redemandé à l'image suivante, comme avant", empty == 3, empty.ToString());
            // v254g : programme personnel : la preuve vient du nom du programme posé, lu dans le calendrier
            Phase10Verify.Next = () => { var a = new Phase10Verify.Acc { DaysRead = 7, DatesOk = 7, Events = 6 }; a.Categories["TU"] = 6; return a; };
            Phase10Verify.NextVerdict = () => "NON_VERIFIABLE (programme personnel : contenu inconnu du module)";
            string Etat() => File.ReadAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_WEEK_RECORDS.txt"));
            Folder("perso_nom", "7", "SENT");
            Phase10Verify.Name = () => "A ";
            Frames("7", 5);
            Check("v254g : programme personnel, nom lu identique au fichier (casse et espaces ignorés) : vérifié, catégories gardées",
                Etat().Contains("|7|2026-08-10|a.fmf|VERIFIED|0|TU6|"), Etat());
            Folder("perso_autre", "8", "SENT");
            Phase10Verify.Name = () => "Autre programme";
            Frames("8", 5);
            Check("v254g : autre nom lu : non prouvé comme avant, le nom lu est noté",
                Etat().Contains("|8|2026-08-10|a.fmf|UNPROVEN|") && Etat().Contains("« Autre programme »"), Etat());
            Folder("perso_rien", "9", "SENT");
            Phase10Verify.Name = () => null;
            Frames("9", 5);
            Check("v254g : nom jamais lu, envoi ancien : non prouvé comme avant, sans attendre",
                Etat().Contains("|9|2026-08-10|a.fmf|UNPROVEN|") && !Etat().Contains("programme lu"), Etat());
            Folder("perso_attente", "10", null);
            Phase10WeekRecords.MarkSent("10", monday, "a.fmf");
            System.Threading.Thread.Sleep(5100);
            Frames("10", 5);
            bool attend = Etat().Contains("|10|2026-08-10|a.fmf|SENT|");
            Phase10Verify.Name = () => "a";
            System.Threading.Thread.Sleep(1100);
            Frames("10", 5);
            Check("v254g : nom pas encore lu juste après l'envoi : on attend, puis vérifié dès qu'il est lu",
                attend && Etat().Contains("|10|2026-08-10|a.fmf|VERIFIED|"), attend + " " + Etat());
            Folder("perso_ancien", "11", null);
            Phase10WeekRecords.MarkSent("11", monday, "a.fmf");
            Phase10Verify.Name = () => "programme d'avant";
            System.Threading.Thread.Sleep(5100);
            Frames("11", 5);
            bool encore = Etat().Contains("|11|2026-08-10|a.fmf|SENT|");
            Phase10Verify.Name = () => "a";
            System.Threading.Thread.Sleep(1100);
            Frames("11", 5);
            Check("v254g : ancien programme encore lu juste après l'envoi : on attend, puis vérifié quand le nouveau nom est lu",
                encore && Etat().Contains("|11|2026-08-10|a.fmf|VERIFIED|"), encore + " " + Etat());
            Check("v254g : comparaison des noms",
                Phase10Rules.SameSchedule("PREP - Dim - SEM 1 - AJV.fmf", "PREP - Dim - SEM 1 - AJV")
                && Phase10Rules.SameSchedule(" prep - dim - sem 1 - ajv.FMF ", "PREP - Dim - SEM 1 - AJV ")
                && !Phase10Rules.SameSchedule("PREP - Dim - SEM 1 - AJV.fmf", "PREP - Dim - SEM 2 - AJV")
                && !Phase10Rules.SameSchedule("PREP - Dim - SEM 1 - AJV.fmf", "") && !Phase10Rules.SameSchedule("PREP - Dim - SEM 1 - AJV.fmf", null)
                && !Phase10Rules.SameSchedule("", "x") && Phase10Rules.WaitScheduleName(19.9) && !Phase10Rules.WaitScheduleName(20));
        }
        finally
        {
            Phase10WeekRecords.SimRapide = false;
            Phase10Verify.NextVerdict = () => "CONFORME (heuristique)";
            Phase10Verify.Name = () => null;
            BepInEx.Paths.ConfigPath = before;
            ColonneSettings.Invalidate();
        }
        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        Check("les deux appels ne cherchent plus le calendrier d'avance",
            Source("Phase10Apply.cs").Contains("VerifyTeam(TeamId(), FindCalendar);") &&
            Source("Phase10Teams.cs").Contains("VerifyTeam(team, () => Phase10Verify.Pick(CalendarFor(s), team));"));
    }

    // Lectures du calendrier gardées quelques secondes (v218)
    private static void Reads(string root)
    {
        Console.WriteLine("— matchs : une lecture complète sert quelques secondes");
        var reads = new Phase10Rules.CalendarReads();
        var day = new DateTime(2026, 8, 12);
        var monday = new DateTime(2026, 8, 10);
        var seen = new List<DateTime> { new DateTime(2026, 8, 15) };
        const int settle = Phase10Rules.CalendarReads.SettleMs, keep = Phase10Rules.CalendarReads.KeepMs;
        bool Get(long at, string listed = "Sam", long team = 1, long session = 7, DateTime? on = null) =>
            reads.TryGet(team, session, monday, on ?? day, listed, at, out _);
        long t = 100000;
        Check("rien de gardé au départ", !Get(t));
        reads.Keep(1, 7, monday, day, "Sam", t + settle - 1, seen);
        Check("juste après un nouveau jour : rien n'est retenu", !Get(t + settle));
        t += settle;
        reads.Keep(1, 7, monday, day, "Sam", t, seen);
        Check("une lecture complète est réutilisée", reads.TryGet(1, 7, monday, day, "Sam", t + keep - 1, out var kept) && kept.Count == 1 && kept[0] == seen[0]);
        kept.Clear();
        Check("la réponse est une copie", reads.TryGet(1, 7, monday, day, "Sam", t + 1, out var again) && again.Count == 1);
        Check("au bout de 10 s : relue", !Get(t + keep));
        Check("liste des matchs changée cette semaine (report) : relue tout de suite", !Get(t + 1, "Dim"));
        Check("autre équipe, autre partie, autre semaine : jamais partagée",
              !Get(t + 1, team: 2) && !Get(t + 1, session: 8) && !reads.TryGet(1, 7, monday.AddDays(7), day, "Sam", t + 1, out _));
        Check("nouveau jour de jeu : relue tout de suite", !Get(t + 2, on: day.AddDays(1)));
        Check("retour au jour précédent : rien ne revient", !Get(t + 3));
        t += 3 + settle;
        reads.Keep(1, 7, monday, day, "Sam", t, seen);
        reads.Clear(t + 1);
        Check("partie rechargée ou lecteurs relus : tout est oublié", !Get(t + 2));
        reads.Keep(1, 7, monday, day, "Sam", t + 3, seen);
        Check("et rien n'est retenu dans les secondes qui suivent", !Get(t + 4));

        var doubt = new Phase10Rules.LibraryDoubt();
        const long pause = Phase10Rules.LibraryDoubt.PauseMs;
        long u = 500000;
        Check("liste des programmes illisible : pas d'import, nouvelle lecture après une pause",
              doubt.Again("19.fmf", u) && doubt.Resting("19.fmf", u + pause - 1) && !doubt.Resting("19.fmf", u + pause));
        Check("deuxième lecture illisible : encore une pause", doubt.Again("19.fmf", u + pause));
        Check("troisième : le programme est traité comme absent", !doubt.Again("19.fmf", u + 2 * pause) && !doubt.Resting("19.fmf", u + 2 * pause));
        Check("chaque programme a son compte", doubt.Again("19.fmf", u) && doubt.Again("19.fmf", u + pause) && doubt.Again("V1.fmf", u + pause));
        doubt.Known("19.fmf");
        Check("liste relue entre-temps : le compte repart", !doubt.Resting("19.fmf", u + pause) && doubt.Again("19.fmf", u + 2 * pause) && doubt.Again("19.fmf", u + 3 * pause));
        Check("compte ancien oublié", doubt.Again("19.fmf", u + 3 * pause + Phase10Rules.LibraryDoubt.ForgetMs + pause));

        // v238d : programme dont le nom écrit dans le fichier n'est pas celui du fichier
        var watch = new Phase10Rules.ImportWatch();
        const long wait = Phase10Rules.ImportWatch.WaitMs;
        long x0 = 900000;
        Check("nom absent sans import envoyé par le module : jamais de refus",
              !watch.Absent("DEV 18 - Sam - Ven.fmf", x0) && !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + 10 * wait) &&
              !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + 20 * wait));
        watch.Sent("DEV 18 - Sam - Ven.fmf", x0);
        Check("import envoyé : pas de refus avant le délai, même après trois lectures",
              !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + 1000) && !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + 2000) &&
              !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + 3000) && !watch.Absent("DEV 18 - Sam - Ven.fmf", x0 + wait - 1));
        Check("import envoyé, délai écoulé, nom toujours absent : refus", watch.Absent("dev 18 - sam - ven.fmf", x0 + wait));
        watch.Sent("A.fmf", x0); watch.Seen("A.fmf");
        Check("nom retrouvé dans la liste : plus de surveillance", !watch.Absent("A.fmf", x0 + 5 * wait) && !watch.Absent("A.fmf", x0 + 6 * wait) && !watch.Absent("A.fmf", x0 + 7 * wait));
        watch.Sent("B.fmf", x0); watch.Sent("B.fmf", x0 + 10 * wait);
        Check("le premier envoi compte, pas les suivants", !watch.Absent("B.fmf", x0 + wait) && !watch.Absent("B.fmf", x0 + wait) && watch.Absent("B.fmf", x0 + wait));

        var before = Phase10Rules.RefusedVersion;
        Check("un programme refusé est enregistré une seule fois",
              Phase10Rules.AddRefused("DEV 18 - Sam - Ven.fmf") && !Phase10Rules.AddRefused("dev 18 - sam - ven.fmf") &&
              Phase10Rules.RefusedVersion == before + 1 && Phase10Rules.IsRefused("DEV 18 - SAM - VEN.FMF") && !Phase10Rules.IsRefused("DEV 06 - Dim - Sam.fmf"));
        var refusedIndex = new Dictionary<string, string>();
        Phase10Rules.AddToIndex(refusedIndex, "DEV 18 - Sam - Ven.fmf", Phase10Rules.FullDevPrefix);
        Phase10Rules.AddToIndex(refusedIndex, "DEV 19 - Sam - Sam.fmf", Phase10Rules.FullDevPrefix);
        Check("l'index ignore un programme refusé", refusedIndex.Count == 1 && refusedIndex["Sam|Sam"] == "DEV 19 - Sam - Sam.fmf");
        var withRefused = new Dictionary<string, string> { ["Ven|Sam"] = "DEV 18 - Sam - Ven.fmf" };
        Check("jamais un programme refusé comme résultat, même par le repli Sam-Sam",
              Phase10Rules.Resolve(withRefused, "Ven", new[] { "Sam" }, out var refusedWhy, Phase10Rules.FullDevPrefix) == "" && refusedWhy.Contains("refusé"));
        Phase10Rules.AddRefused("DEV 19 - Sam - Sam.fmf");
        Check("semaine sans match avec Sam-Sam refusé : rien plutôt que le refusé",
              Phase10Rules.Resolve(new Dictionary<string, string>(), "Dim", new string[0], out _, Phase10Rules.FullDevPrefix) == "");
        Phase10Rules.ClearRefused();
        Check("liste des refusés vidée : tout redevient possible",
              !Phase10Rules.IsRefused("DEV 18 - Sam - Ven.fmf") &&
              Phase10Rules.Resolve(new Dictionary<string, string>(), "Dim", new string[0], out _, Phase10Rules.FullDevPrefix) == "DEV 19 - Sam - Sam.fmf");

        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        var applySource = Source("Phase10Apply.cs");
        var teamsSource = Source("Phase10Teams.cs");
        Check("v238d : les deux circuits surveillent l'import et écartent le programme introuvable",
              applySource.Contains("Phase10Refusals.Watch.Sent(_targetFile") && applySource.Contains("Phase10Refusals.Watch.Absent(_targetFile") &&
              applySource.Contains("Phase10Refusals.Refuse(refused)") && applySource.Contains("Phase10Rules.IsRefused(file)") && applySource.Contains("!Phase10Rules.IsRefused(f)") &&
              teamsSource.Contains("Phase10Refusals.Watch.Sent(s.File") && teamsSource.Contains("Phase10Refusals.Watch.Absent(s.File") &&
              teamsSource.Contains("Phase10Refusals.Refuse(refused)") && teamsSource.Contains("Phase10Rules.IsRefused(file)"));
        Check("v238e : le style de l'équipe 1 et celui de l'équipe 2 se règlent à part",
              Source("TrainingAdvisor.cs").Contains("\"phase10_style\"") && !Source("TrainingAdvisor.cs").Contains("\"phase10_style_b\"") &&
              teamsSource.Contains("\"phase10_style_b\"") && !teamsSource.Contains("Config(\"phase10_style\"") &&
              File.ReadAllText(Path.Combine(root, "Configurateur", "Reglages.cs")).Contains("\"phase10_style_b\""));
        Check("v238d : les index se refont après un refus et la mémoire est lue au démarrage",
              Source("TrainingAdvisor.cs").Contains("_indexRefused == Phase10Rules.RefusedVersion") && teamsSource.Contains("_indexRefused == Phase10Rules.RefusedVersion") &&
              Source("TrainingAdvisor.cs").Contains("Phase10Refusals.EnsureLoaded()") && teamsSource.Contains("Phase10Refusals.EnsureLoaded()"));
        Check("un échec de lecture de la liste passe par ces essais",
              Source("Phase10Apply.cs").Split("return Unreadable(file, p, b, reason, out pending);").Length == 3);
        var verify = Source("Phase10Verify.cs");
        int quick = verify.IndexOf("internal static Acc ReadQuick(", StringComparison.Ordinal);
        Check("la vérification des semaines posées relit toujours",
              quick > 0 && !verify.Substring(quick, verify.IndexOf("internal struct Result", quick, StringComparison.Ordinal) - quick).Contains("Kept"));
        var advisor = Source("TrainingAdvisor.cs");
        var teams = Source("Phase10Teams.cs");
        Check("conseil et équipe 2 décident avec les lectures gardées, liste des matchs comprise",
              advisor.Contains("MatchDaysKept(cal, start, Phase10Rules.WeekDays(listed, start), out bool seen)") &&
              teams.Contains("MatchDaysKept(cal, monday, Phase10Rules.WeekDays(listed, monday), out observed)") &&
              !teams.Contains("Phase10Verify.MatchDays(cal"));
        Check("réinitialisations : lectures oubliées",
              Source("Phase10Capture.cs").Contains("Phase10Verify.ForgetReads();") && teams.Contains("Phase10Verify.ForgetReads();") &&
              verify.Contains("ForgetReads();\n        foreach (var week in LiveWeeks.Values)") | verify.Contains("ForgetReads();\r\n        foreach (var week in LiveWeeks.Values)"));
        Check("sonde quotidienne de mise au point : seulement en diagnostic",
              advisor.Contains("if (Phase10Capture.DatePurgeEnabled) LogCalendarProbe("));
    }

    // Préparation d'un paquet (v227) : auteurs nommés, rien de propre à une carrière dans le code livré
    private static void Publication(string root)
    {
        Console.WriteLine("— publication : attributions, rien de propre à une carrière");
        var livres = new[] { "Explorer", "Mission1", "Shared", "Note", "Configurateur" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Tests" + Path.DirectorySeparatorChar))
            .ToDictionary(f => f, File.ReadAllText);
        string Qui(string texte) => string.Join(", ", livres.Where(f => f.Value.Contains(texte)).Select(f => Path.GetFileName(f.Key)));
        Check("aucun identifiant d'une équipe précise dans le code livré", Qui("48038840") == "" && Qui("PHASE10_B_FIXTURELIST") == "", Qui("48038840"));
        Check("nom CAIOGRACO écrit juste", Qui("Caiegraco") == "", Qui("Caiegraco"));
        var notice = File.ReadAllText(Path.Combine(root, "NOTICE.txt"));
        var auteurs = new[] { "fredGob", "LaurMods", "HarvestGreen22", "Purity", "CAIOGRACO", "Sem Hiel", "BepInEx", "SEGA" };
        var credits = string.Join("\n", Credits.Rubriques.Select(r => r[0] + " " + r[1]));
        Check("onglet Crédits et NOTICE : mêmes auteurs", auteurs.All(a => credits.Contains(a) && notice.Contains(a)),
              string.Join(", ", auteurs.Where(a => !credits.Contains(a) || !notice.Contains(a))));
        Check("NOTICE : texte de la licence MIT de fm27-trainer", notice.Contains("Copyright (c) 2026 Sem Hiel") && notice.Contains("THE SOFTWARE IS PROVIDED \"AS IS\""));
        Check("journal du jeu : une ligne de crédits au démarrage",
              livres.Single(f => f.Key.EndsWith(Path.Combine("Explorer", "Plugin.cs"))).Value.Contains("L.LogMessage(Credits.Journal);"));
        Check("crédits : aucune affirmation d'accord obtenu", !credits.Contains("autoris") && !Credits.Journal.Contains("autoris") && !credits.Contains("avec l'accord"));
    }

    // v230 : journaux écrits hors du fil du jeu, et relevés de mise au point coupés en usage normal
    private static void Journaux(string root, string work)
    {
        Console.WriteLine("— journaux hors du fil du jeu");
        var folder = Path.Combine(work, "journaux");
        Directory.CreateDirectory(folder);
        var a = Path.Combine(folder, "a.txt");
        var b = Path.Combine(folder, "b.txt");
        var queue = new JournalQueue();
        queue.WriteAllText(a, "entête\n", System.Text.Encoding.UTF8);
        for (int i = 0; i < 200; i++) queue.AppendAllText(a, i + "\n", System.Text.Encoding.UTF8);
        queue.AppendAllText(b, "autre\n", System.Text.Encoding.UTF8);
        queue.WriteAllText(b, "remplacé\n", System.Text.Encoding.UTF8);
        Check("journaux : tout est écrit, dans l'ordre demandé",
              queue.Wait(10000) && File.ReadAllLines(a).Length == 201 && File.ReadAllLines(a)[1] == "0" && File.ReadAllLines(a)[200] == "199"
              && File.ReadAllText(b) == "remplacé\n" && queue.TakeMessage() == null);

        using (var gate = new System.Threading.ManualResetEventSlim(false))
        {
            int done = 0;
            var slow = new JournalQueue((p, text, e, append) => { gate.Wait(5000); done++; }, capacity: 5);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) slow.AppendAllText(a, "x", System.Text.Encoding.UTF8);
            long took = clock.ElapsedMilliseconds;
            Check("journaux : le fil du jeu n'attend pas un disque bloqué", took < 500 && done == 0, took + " ms");
            gate.Set();
            Check("journaux : file bornée, pertes comptées et dites",
                  slow.Wait(10000) && done >= 5 && done <= 6 && slow.Lost == 20 - done && slow.TakeMessage() != null, done + " écrites, " + slow.Lost + " perdues");
        }

        int tries = 0;
        var busy = new JournalQueue((p, text, e, append) => { if (tries++ == 0) throw new IOException("occupé"); });
        busy.AppendAllText(a, "x", System.Text.Encoding.UTF8);
        Check("journaux : fichier tenu un instant, second essai réussi", busy.Wait(5000) && tries == 2 && busy.TakeMessage() == null, tries.ToString());
        var broken = new JournalQueue((p, text, e, append) => throw new IOException("x"));
        broken.AppendAllText(a, "x", System.Text.Encoding.UTF8);
        broken.Wait(5000);
        var said = broken.TakeMessage();
        Check("journaux : écriture impossible dite au fil du jeu", said != null && said.StartsWith("écriture impossible (a.txt) : IOException"), said);

        // Sur le fil du jeu, il ne reste que les fichiers d'état (relus par le module)
        var restent = new[] { "Phase10Apply.cs", "Phase10Capture.cs", "Phase10Journal.cs", "Phase10Teams.cs", "Phase10Verify.cs", "Phase10WeekRecords.cs",
                              "TeamFixtures.cs", "TeamProbe.cs", "TrainingAdvisor.cs", "CalendarRefs.cs" }
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, "Explorer", f)), @"(?<![\w.])File\.(Write|Append)All\w+\(\s*[^,]+")
                .Select(m => f + " " + (m.Value.Contains("PHASE10") ? m.Value : "état"))).ToList();
        Check("entraînement : plus aucun journal écrit sur le fil du jeu", restent.Count == 5 && restent.All(r => r.EndsWith(" état")), string.Join(" | ", restent));
        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file)).Replace("\r\n", "\n");
        var verify = Source("Phase10Verify.cs");
        var fixtures = Source("TeamFixtures.cs");
        Check("relevés de mise au point : seulement avec diagnostics=1",
              verify.Contains("if (acc.DaysRead == 0 && NoteAuto.Diagnostics)\n") && verify.Contains("if (NoteAuto.Diagnostics && InplaceDumpedTeams.Add(dref))")
              && verify.Contains("if (!NoteAuto.Diagnostics || PickDiagLines >= PickDiagMax) return;")
              && fixtures.Contains("if (_codeCount >= 400 || !NoteAuto.Diagnostics) return;") && fixtures.Contains("if (_pathsProbed || !NoteAuto.Diagnostics) return;")
              && Source("TrainingAdvisor.cs").Contains("if (NoteAuto.Diagnostics) TeamProbe.Tick();"));
        Check("relevés de mise au point : les touches de développement ne les activent plus",
              !verify.Contains("NoteAuto.DevKeys") && !fixtures.Contains("NoteAuto.DevKeys") && !Source("TrainingAdvisor.cs").Contains("NoteAuto.DevKeys"));
        var auto = Source("Auto.cs");
        Check("relevés de mise au point : réglage « diagnostics » lu, à 0 sur une installation neuve",
              auto.Contains("\ndiagnostics=0\n") && auto.Contains("case \"diagnostics\": _diagnostics = ") && auto.Contains("_devKeys = false; _diagnostics = false;"));
    }

    // v230 : masquage des attributs. Le 05/12, 434 joueurs notés sur 8 224 : les fourchettes n'étaient pas lues
    // v239a : capacités illisibles pour tous les joueurs de champ (copie Steam d'un joueur anglais) : publication sans POT
    // v240 : calendrier des programmes (phases par dates, portée par carrière, refus visibles)
    private static void CalendrierPhasesEssais()
    {
        var lines = new[]
        {
            "# calendrier", "",
            "phase=12/34|1|2026-07-01|2026-08-09|prep36",          // 1 : admise
            "phase=12/34|1|2026-08-03|2026-08-16|physical",         // 2 : chevauche la 1
            "phase=*|2|2026-07-01|2026-07-31|semipro",              // 3 : admise (équipe 2)
            "phase=12/34|2|2026-07-20|2026-08-02|physical",         // 4 : chevauche la 3 (« * » couvre toutes les carrières)
            "phase=99/88|1|2026-07-01|2026-08-09|prep1",            // 5 : autre carrière, même dates : admise
            "phase=12/34|jeunes|2026-07-01|2026-07-31|youth",       // 6 : admise
            "phase=12/34|1|2026-09-01|2026-09-07|youth",            // 7 : youth non permis à l'équipe 1
            "phase=12/34|2|2026-09-01|2026-09-07|off",              // 8 : off refusé
            "phase=12/34|3|2026-09-01|2026-09-07|physical",         // 9 : équipe inconnue
            "phase=12/34|1|2026-09-10|2026-09-01|physical",         // 10 : fin avant début
            "phase=12/34|1|pas une date|2026-09-01|physical",       // 11 : date illisible
            "phase=12/34|1|2026-09-01|physical",                    // 12 : champs manquants
            "autre chose",                                          // 13 : ligne inconnue
            "phase=12/34|1|2026-10-04|2026-10-04|physical",         // 14 : dimanche seul : aucune semaine entière
        };
        var file = CalendarPhases.Parse(lines);
        Check("v240 calendrier : phases admises et refus comptés", file.Phases.Count == 4 && file.Refused.Count == 10,
            file.Phases.Count + " admises, " + file.Refused.Count + " refus : " + string.Join(" ; ", file.Refused));
        Check("v240 calendrier : chaque refus dit sa ligne et sa raison",
            file.Refused.Any(r => r.StartsWith("ligne 4 :") && r.Contains("chevauche")) && file.Refused.Any(r => r.StartsWith("ligne 6 :") && r.Contains("chevauche")) && file.Refused.Any(r => r.StartsWith("ligne 10 :") && r.Contains("Désactivé")) && file.Refused.Any(r => r.Contains("équipe inconnue"))
            && file.Refused.Any(r => r.Contains("la fin est avant le début")) && file.Refused.Any(r => r.Contains("début illisible")) && file.Refused.Any(r => r.Contains("champs attendus"))
            && file.Refused.Any(r => r.Contains("non permis")) && file.Refused.Any(r => r.Contains("ligne non reconnue")) && file.Refused.Any(r => r.Contains("aucune semaine")),
            string.Join(" ; ", file.Refused));
        Check("v240 calendrier : un refus garde son texte brut pour la fenêtre", file.RefusedLines.Count == 10 && file.RefusedLines.Any(r => r[0] == "autre chose"));
        var d = new DateTime(2026, 7, 6);   // lundi
        string At(string career, string team, DateTime monday) => CalendarPhases.Find(file.Phases, career, team, monday)?.Mode ?? "-";
        Check("v240 calendrier : le programme d'une semaine suit la phase, la carrière et l'équipe",
            At("12/34", "1", d) == "prep36" && At("99/88", "1", d) == "prep1" && At("12/34", "2", d) == "semipro" && At("77/66", "2", d) == "semipro"
            && At("12/34", "jeunes", d) == "youth" && At("77/66", "1", d) == "-" && At("12/34", "jeunes", d.AddDays(35)) == "-");
        Check("v240 calendrier : carrière non lue : seules les phases « toutes les carrières » s'appliquent",
            At("", "1", d) == "-" && At("", "2", d) == "semipro" && At(null, "2", d) == "semipro");
        Check("v240 calendrier : bornes : la semaine du début, la semaine de la fin, la semaine d'après",
            At("12/34", "1", new DateTime(2026, 6, 29)) == "prep36"        // début mercredi 1er juillet : la semaine du 29 juin
            && At("12/34", "1", new DateTime(2026, 8, 3)) == "prep36"      // fin dimanche 9 août : la semaine du 3 août
            && At("12/34", "1", new DateTime(2026, 8, 10)) == "-" && At("12/34", "1", new DateTime(2026, 6, 22)) == "-");
        var dimanche = CalendarPhases.Parse(new[] { "phase=*|1|2026-07-05|2026-07-12|physical" }).Phases;
        Check("v240 calendrier : un début en dimanche ouvre la semaine suivante ; une phase d'une semaine ne couvre que cette semaine",
            CalendarPhases.Find(dimanche, "", "1", new DateTime(2026, 6, 29)) == null && CalendarPhases.Find(dimanche, "", "1", new DateTime(2026, 7, 6)) != null
            && CalendarPhases.Find(dimanche, "", "1", new DateTime(2026, 7, 13)) == null);
        var tour = CalendarPhases.Parse(new[] { CalendarPhases.Format(file.Phases[0]) });
        Check("v240 calendrier : écrire puis relire une phase la redonne à l'identique",
            tour.Phases.Count == 1 && tour.Phases[0].Career == "12/34" && tour.Phases[0].Team == "1" && tour.Phases[0].Start == new DateTime(2026, 7, 1)
            && tour.Phases[0].End == new DateTime(2026, 8, 9) && tour.Phases[0].Mode == "prep36");
        Check("v240 calendrier : fichier absent ou vide : rien, rien de refusé", CalendarPhases.Parse(null).Phases.Count == 0 && CalendarPhases.Parse(new string[0]).Refused.Count == 0);
        Check("v240 calendrier : programmes permis : jeunes en plus de youth et myyouth, jamais off",
            CalendarPhases.ModesFor("jeunes").Contains("myyouth") && !CalendarPhases.ModesFor("1").Contains("youth") && !CalendarPhases.ModesFor("2").Contains("off") && !CalendarPhases.ModesFor("jeunes").Contains("off"));
    }

    // v240 : relecture de l'effectif : fusion dans la dernière lecture complète, RG recalculé, seuils gardés, règles de relecture
    // v252 : suivi des joueurs (Note/Suivi.cs) et NA à chaque poste (MtEngine)
    private static void SuiviJoueurs(string work)
    {
        Console.WriteLine("— v252 : NA à chaque poste");
        Dictionary<string, string> Field(string natural, int level = 12)
        {
            var d = MtEngine.Properties.ToDictionary(p => p, p => level.ToString());
            foreach (var p in MtEngine.Properties.Where(p => p.StartsWith("Ability"))) d[p] = "1";
            d[natural] = "20";
            return d;
        }
        var cb = Field("AbilityCentreBack");
        cb["AttributeTackling"] = "18"; cb["AttributeMarking"] = "17"; cb["AttributeFinishing"] = "4";
        var res = MtEngine.Compute(p => cb.TryGetValue(p, out var v) ? v : null, false, out _);
        var inputs = MtEngine.ReadPositionInputs(p => cb.TryGetValue(p, out var v) ? v : null);
        var na = MtEngine.PositionNa10(inputs, false);
        int iCb = Array.IndexOf(MtEngine.FieldPositions, "CB"), iSt = Array.IndexOf(MtEngine.FieldPositions, "ST");
        Check("NA au poste retenu = NA du joueur (même formule)", res != null && res.Position == "CB" && na[iCb] == res.Na10, $"{na[iCb]} / {res?.Na10}");
        Check("défenseur : vaut moins en attaque", na[iSt] < na[iCb], $"BU {na[iSt]} DC {na[iCb]}");
        Check("maîtrise relue par poste", MtEngine.PositionFamiliarity(inputs)[iCb] == 20 && MtEngine.PositionFamiliarity(inputs)[iSt] == 1);
        var resU = MtEngine.Compute(p => cb.TryGetValue(p, out var v) ? v : null, true, out _);
        Check("moteur ultime : même accord", MtEngine.PositionNa10(inputs, true)[iCb] == resU.Na10);
        var gk = Field("AbilityGoalkeeper");
        Check("gardien : pas de NA par poste", MtEngine.ReadPositionInputs(p => gk.TryGetValue(p, out var v) ? v : null) == null);
        cb.Remove("AttributePace");
        Check("valeur manquante : pas de NA par poste", MtEngine.ReadPositionInputs(p => cb.TryGetValue(p, out var v) ? v : null) == null);

        Console.WriteLine("— v252 : suivi des joueurs");
        int[] Pos(params (string P, int Na)[] v) { var a = new int[MtEngine.FieldPositions.Length]; foreach (var (p, n) in v) a[Array.IndexOf(MtEngine.FieldPositions, p)] = n; return a; }
        SuiviJoueur J(string uid, int age, int na, string team, string pool = "D1", string poste = "CM", int[] pos = null, bool g = false, int ca = 100, int pa = 140, int? pot = null, int[] fam = null) =>
            new SuiviJoueur(uid, "Joueur " + uid, age, g, ca, pa, na, pot ?? na + 10, team, pool, 900, g ? "GK" : poste,
                            g ? null : pos ?? Pos(("CM", na)), g ? null : fam ?? new int[MtEngine.FieldPositions.Length]);
        Check("dossier de carrière : séparateurs remplacés ; carrière inconnue : rien",
            Suivi.CareerFolder(@"C:\c", "1234567890/123").EndsWith(@"fm27_suivi\1234567890_123") && Suivi.CareerFolder(@"C:\c", "") == null);
        var d0 = new DateTime(2028, 3, 8);
        Check("relevé : un par mois de jeu", Suivi.ReleveDue(d0, new[] { new DateTime(2028, 2, 28) }) && !Suivi.ReleveDue(d0, new[] { new DateTime(2028, 3, 1) }));

        // Relevé écrit puis relu
        var folder = Path.Combine(work, "suivi");
        var rp = Suivi.RelevePath(folder, d0);
        Suivi.WriteReleve(rp, new[] { J("1", 18, 120, "T1"), J("2", 25, 150, "T2", g: true, pot: null) with { Pot10 = null, Minutes = null } });
        var back = Suivi.ReadReleve(rp);
        Check("relevé écrit puis relu à l'identique", back.Count == 2 && back["1"].Na10 == 120 && back["1"].Age == 18 && back["1"].Pa == 140 && back["1"].Minutes == 900
              && back["2"].Gk && back["2"].Pot10 == null && back["2"].Minutes == null && Suivi.ReleveDates(folder).SequenceEqual(new[] { d0 }));
        Check("relevé absent : rien", Suivi.ReadReleve(Path.Combine(folder, "absent.tsv.gz")) == null);

        // Arrivées
        var known = new Dictionary<string, string>();
        Suivi.UpdateClub(known, new[] { J("1", 18, 120, "C") }, d0);
        var newcomers = new[] { J("1", 18, 120, "C"), J("10", 16, 90, "C", pot: 150), J("11", 16, 95, "C", pot: 130), J("12", 15, 80, "C", pot: 140), J("13", 16, 85, "C", pot: 120), J("14", 24, 130, "C", pot: 135) };
        bool changed = Suivi.UpdateClub(known, newcomers, d0.AddDays(10));
        var arr = Suivi.Arrivals(newcomers, known);
        Check("arrivées : déjà là au début du suivi : pas une arrivée", known["1"] == Suivi.Known && changed && arr.All(a => a.Joueur.Uid != "1"));
        Check("arrivées : classées par POT ; 4 jeunes le même jour : promotion ; un adulte : non",
            arr.Select(a => a.Joueur.Uid).SequenceEqual(new[] { "10", "12", "14", "11", "13" }) && arr.Where(a => a.Joueur.Age <= 17).All(a => a.Promotion) && !arr.First(a => a.Joueur.Uid == "14").Promotion,
            string.Join(",", arr.Select(a => a.Joueur.Uid)));
        Suivi.WriteClub(Path.Combine(folder, "club.tsv"), known);
        Check("liste du club écrite puis relue", Suivi.ReadClub(Path.Combine(folder, "club.tsv")).Count == 6 && Suivi.ReadClub(Path.Combine(folder, "club.tsv"))["10"] == "2028-03-18");

        // POSTE+
        var fam = new int[MtEngine.FieldPositions.Length]; fam[Array.IndexOf(MtEngine.FieldPositions, "DM")] = 11;
        var better = Suivi.BetterPositions(new[] {
            J("20", 20, 118, "C", poste: "ST", pos: Pos(("ST", 118), ("DM", 134), ("CM", 125)), fam: fam),
            J("21", 20, 118, "C", poste: "ST", pos: Pos(("ST", 118), ("WG", 120))),
            J("22", 30, 100, "C", g: true) });
        Check("POSTE+ : gain de 0,3 et plus seulement, meilleur autre poste, maîtrise donnée",
            better.Count == 1 && better[0].Poste == "DM" && better[0].Gain10 == 16 && better[0].Maitrise == 11);

        // FORCE
        var squadA = new List<SuiviJoueur> { J("a0", 28, 140, "A", g: true) };
        foreach (var (p, i) in new[] { "FB", "CB", "CB", "FB", "DM", "CM", "CM", "WG", "WG", "ST" }.Select((p, i) => (p, i)))
            squadA.Add(J("a" + (i + 1), 25, 140, "A", poste: p, pos: Pos((p, 140))));
        var squadB = squadA.Select(x => x with { Uid = "b" + x.Uid, Equipe = "B", Na10 = x.Na10 - 10, PostesNa10 = x.PostesNa10?.Select(v => v == 0 ? 0 : v - 10).ToArray() }).ToList();
        squadB.Add(J("b99", 22, 135, "B", poste: "ST", pos: Pos(("ST", 135))));
        var others = new List<SuiviJoueur> { J("x1", 20, 160, "X", pool: "D2", poste: "ST", pos: Pos(("ST", 160))) };
        var (vals, xi) = Suivi.BestEleven(squadA);
        Check("onze : les 11 places tenues, gardien au but", vals.All(v => v == 140) && xi.Count == 11 && xi[0].Gk);
        var force = Suivi.Strength(squadA.Concat(squadB).Concat(others).ToList(), new HashSet<string> { "B" });
        Check("FORCE : seul le championnat du club ; classement par le onze ; profondeur ; club marqué",
            force.Count == 2 && force[0].Equipe == "A" && force[0].Rang == 1 && force[0].Onze == 14.0 && force[1].Equipe == "B" && force[1].Club
            && force[1].Profondeur > 0 && force[0].Profondeur == 0 && force.All(f => f.Equipes == 2 && f.Places == 11),
            string.Join(" | ", force.Select(f => $"{f.Equipe} {f.Rang} {f.Onze} {f.Profondeur} {f.Places}")));

        // PROG : périodes
        var dates = new List<DateTime> { new(2027, 7, 3), new(2027, 12, 1), new(2028, 1, 2), new(2028, 2, 5), new(2028, 3, 1) };
        Check("période 1 mois : relevé de 21 à 45 jours le plus proche de 30", Suivi.ReferenceDate("mois", d0, dates) == new DateTime(2028, 2, 5));
        Check("période 3 mois : relevé de 60 à 130 jours le plus proche de 91", Suivi.ReferenceDate("trimestre", d0, dates) == new DateTime(2027, 12, 1));
        Check("période saison : premier relevé depuis le 1er juillet", Suivi.ReferenceDate("saison", d0, dates) == new DateTime(2027, 7, 3));
        Check("période arrivée : premier relevé depuis l'arrivée ; relevé de moins de 14 jours ignoré",
            Suivi.ReferenceDate("arrivee", d0, dates, new DateTime(2028, 1, 10)) == new DateTime(2028, 2, 5)
            && Suivi.ReferenceDate("arrivee", d0, dates, new DateTime(2028, 2, 25)) == null && Suivi.ReferenceDate("mois", new DateTime(2027, 7, 10), dates) == null);
        // Tendance
        var world = new Dictionary<(int Age, int Band), List<int>> { [(18, 3)] = Enumerable.Range(0, 40).Select(i => i / 2).ToList() };
        var then = new Releve("1", 18, false, 100, 130, 120, 140, "C", 0);
        Check("tendance : quart du haut en avance, quart du bas en retard, sinon normal",
            Suivi.Trend(19, then, world) == Suivi.Ahead && Suivi.Trend(1, then, world) == Suivi.Behind && Suivi.Trend(10, then, world) == Suivi.Normal);
        Check("tendance : groupe trop petit : inconnue", Suivi.Trend(10, then with { Age = 30 }, world) == Suivi.Unknown);

        // Bout à bout : deux calculs complets, un mois d'écart
        var career = Path.Combine(work, "suivi_carriere");
        var monde = Enumerable.Range(0, 400).Select(i => J("m" + i, 18, 100 + i % 20, "W" + i % 20, pool: "D9", pos: Pos(("CM", 100 + i % 20)))).ToList();
        var clubA = new[] { J("c1", 18, 120, "C", pos: Pos(("CM", 120), ("DM", 126))), J("c2", 18, 120, "C") };
        var names = new Dictionary<string, string> { ["C"] = "Club", ["W0"] = "Monde 0" };
        var r1 = Suivi.Write(career, new DateTime(2028, 2, 1), monde.Concat(clubA).ToList(), new HashSet<string> { "C" }, names);
        var monde2 = monde.Select(x => x with { Na10 = x.Na10 + 2 }).ToList();
        var clubB = new[] { clubA[0] with { Na10 = 130 }, clubA[1] with { Na10 = 120 }, J("c3", 16, 90, "C") };
        var r2 = Suivi.Write(career, new DateTime(2028, 3, 3), monde2.Concat(clubB).ToList(), new HashSet<string> { "C" }, names);
        var prog = File.ReadAllLines(Path.Combine(career, "progression.tsv"));
        string Line(string uid, string per) => prog.FirstOrDefault(l => l.StartsWith(uid + "\t") && l.Split('\t')[7] == per) ?? "";
        Check("bout à bout : deux relevés (un par mois), rapports écrits", Suivi.ReleveDates(career).Count == 2
              && new[] { "arrivees.tsv", "postes.tsv", "force.tsv", "progression.tsv", "club.tsv" }.All(f => File.Exists(Path.Combine(career, f))), r2);
        Check("bout à bout : +1,0 en un mois = en avance ; 0 = en retard (le monde a pris +0,2)",
            Line("c1", "mois").EndsWith("\t2028-02-01\t10\t+") && Line("c2", "mois").EndsWith("\t2028-02-01\t0\t-"), Line("c1", "mois") + " | " + Line("c2", "mois"));
        Check("bout à bout : nouveau joueur sans relevé : gain vide", Line("c3", "mois").EndsWith("\t\t?"), Line("c3", "mois"));
        var arrLines = File.ReadAllLines(Path.Combine(career, "arrivees.tsv"));
        Check("bout à bout : arrivée datée, nom d'équipe ; en-tête daté", arrLines[0] == "# suivi-v1\tdate=2028-03-03" && arrLines.Length == 3 && arrLines[2].StartsWith("2028-03-03\t0\tc3\tJoueur c3\tClub\t16\t"),
              string.Join(" | ", arrLines));
        var postes = File.ReadAllLines(Path.Combine(career, "postes.tsv"));
        Check("bout à bout : POSTE+ vide quand l'autre poste vaut moins (MC 13,0 contre MDC 12,6)", postes.Length == 2, string.Join(" | ", postes));
        var forceLines = File.ReadAllLines(Path.Combine(career, "force.tsv"));
        Check("bout à bout : FORCE du championnat du club, nom de l'équipe", forceLines.Length >= 3 && forceLines.Skip(2).All(l => l.StartsWith("Club\t")), string.Join(" | ", forceLines.Take(3)));
    }

    // v254d : RG par meilleur poste (voisins, couloir, championnat), seuils, joueurs du club placés à un autre poste
    private static void PostesEtRg(string work)
    {
        Console.WriteLine("— v254d : RG par poste et postes choisis");
        var players = new List<(string Division, string Position, int Note)>();
        void Add(string pos, int count, int from, string div = "L1") { for (int i = 0; i < count; i++) players.Add((div, pos, from + i)); }
        Add("ST", 40, 30); Add("WG", 40, 30); Add("WM", 5, 60); Add("WB", 8, 40); Add("FB", 10, 40); Add("CB", 12, 40); Add("GK", 10, 40);
        Add("AM", 20, 40); Add("CM", 5, 40); Add("DM", 6, 40); Add("WB", 3, 50, "L2"); Add("WM", 3, 50, "L2"); Add("ST", 20, 40, "L2");
        var pools = new RgPostes.Pools();
        foreach (var p in players) pools.Add(p.Division, p.Position, p.Note);
        int Level(string pos, string div = "L1") { pools.For(div, pos, out var l); return l; }
        Check("v254d RG : poste seul à 30 joueurs et plus", Level("ST") == RgPostes.AtPosition && Level("WG") == RgPostes.AtPosition && pools.For("L1", "ST", out _)[101] == 40);
        Check("v254d RG : moins de 30 : groupe voisin (M (D/G) avec MO (D/G) = 45 ; MO (C) + M (C) + MD = 31)",
            Level("WM") == RgPostes.AtNeighbour && pools.For("L1", "WM", out _)[101] == 45 && Level("AM") == RgPostes.AtNeighbour && Level("DM") == RgPostes.AtNeighbour
            && pools.For("L1", "CM", out _)[101] == 31);
        Check("v254d RG : AL + D (D/G) = 18 : tout le couloir (côtés avant et arrière, 63)", Level("WB") == RgPostes.AtCorridor && Level("FB") == RgPostes.AtCorridor
            && pools.For("L1", "WB", out _)[101] == 63);
        Check("v254d RG : BU, DC et GB sans groupe ; couloir trop petit : tout le championnat",
            Level("CB") == RgPostes.AtDivision && Level("GK") == RgPostes.AtDivision && Level("WB", "L2") == RgPostes.AtDivision && Level("ST", "L2") == RgPostes.AtDivision
            && pools.For("L1", "GK", out _)[101] == players.Count(p => p.Division == "L1"));
        var codes = RgPostes.Compute(players);
        var legacy = RgEngine.ComputeLegacy(players.Select(p => (p.Division, p.Position, p.Note)).ToList());
        Check("v254d RG : poste seul : mêmes lettres que l'ancienne règle quand sa famille est ce poste",
            Enumerable.Range(0, 80).All(i => codes[i] == legacy[i]) && codes.Take(40).Max() == 5 && codes.Take(40).Min() == 0);
        Check("v254d RG : RgEngine.Compute est la règle partagée", RgEngine.Compute(players).SequenceEqual(codes));

        // Seuils (onglet « Seuils RG ») : la note minimale de chaque lettre donne exactement la lettre du RG
        bool coherent = true;
        foreach (var div in new[] { "L1", "L2" })
            foreach (var pos in RgPostes.Positions)
            {
                var pool = pools.For(div, pos, out _);
                var min = RgPostes.MinimumNotes(pool, RgPostes.DefaultThresholds);
                for (int n = 0; n <= 100; n++)
                    if (RgPostes.Code(RgPostes.Centile(pool, n), RgPostes.DefaultThresholds) != min.Count(m => m is int v && n >= v)) coherent = false;
            }
        Check("v254d seuils : chaque note, chaque poste : lettre du RG = lettres dont elle atteint le seuil", coherent);
        var stMin = RgPostes.MinimumNotes(pools.For("L1", "ST", out _), RgPostes.DefaultThresholds);
        Check("v254d seuils : BU de L1 (notes 30 à 69) : S dès 68, D dès 36 ; effectif vide : rien",
            stMin[0] == 68 && stMin[4] == 36 && RgPostes.MinimumNotes(pools.For("L9", "ST", out _), null).All(m => m == null), string.Join(",", stMin));
        var strict = RgPostes.MinimumNotes(pools.For("L1", "ST", out _), new[] { 99, 90, 50, 20, 10 });
        Check("v254d seuils : centiles du fichier des couleurs suivis (S à 99 : 70)", strict[0] == 70 && strict[4] == 34, string.Join(",", strict));

        // Joueur placé ailleurs : classé au poste choisi, toujours compté à son meilleur poste
        var rankedAt = players.Select((p, i) => i == 0 ? ((string, int)?)("WG", 69) : null).ToList();
        var moved = RgPostes.Compute(players, null, rankedAt);
        Check("v254d poste choisi : BU à 30 (E) placé MO (D/G) à 69 : S parmi les MO (D/G) ; le RG des autres ne bouge pas",
            codes[0] == 0 && moved[0] == 5 && Enumerable.Range(1, players.Count - 1).All(i => moved[i] == codes[i]));

        // Effectif relu chaque jour : même règle, mêmes lettres que le calcul complet ; valeurs au poste choisi publiées
        string Row(int i, (string Division, string Position, int Note) p) => string.Join("\t", i, 1000 + i, p.Note, p.Note, p.Position == "GK" ? 1 : 0, p.Position, 0, "70", "0",
            p.Division, i < 3 ? "T1" : "T9", "0", p.Division, p.Position, p.Note * 2, "140");
        var text = new System.Text.StringBuilder(GameTable.Header).Append('\n');
        for (int i = 0; i < players.Count; i++) text.Append(Row(i, players[i])).Append('\n');
        var th = RgEngine.DefaultThresholds;
        var daily = SquadMerge.Apply(GameTable.Parse(text.ToString()), new List<SquadUpdate>(), true, true, null, th);
        Check("v254d calcul complet et effectif relu : mêmes lettres", daily.Lines.Select(l => l.Rg).SequenceEqual(codes));
        var pc = new PosteCalcule { Index = 0, Uid = "1000", Position = "WG", MtRaw = 69, Note = 69, Na10 = 138, Mmax = 75, Pot10 = 150, Team = "T1" };
        var chosen = new Dictionary<string, PosteCalcule>(StringComparer.Ordinal) { ["1000"] = pc };
        var table1 = GameTable.Parse(text.ToString());
        var withNote = SquadMerge.Apply(table1, new List<SquadUpdate>(), true, true, null, th, chosen, true);
        var rgOnly = SquadMerge.Apply(GameTable.Parse(text.ToString()), new List<SquadUpdate>(), true, true, null, th, chosen, false);
        var l1 = withNote.Lines[0]; var l0 = rgOnly.Lines[0];
        Check("v254d poste choisi, case cochée : RG, note, NA, MMAX et POT au poste choisi", l1.Rg == 5 && l1.Note == 69 && l1.Na10 == 138 && l1.Mmax == 75 && l1.Pot10 == 150 && l1.MtRaw == 69,
            $"{l1.Rg} {l1.Note} {l1.Na10} {l1.Mmax} {l1.Pot10}");
        Check("v254d poste choisi, case décochée : RG au poste choisi, note, NA et POT du meilleur poste", l0.Rg == 5 && l0.Note == 30 && l0.Na10 == 60 && l0.Pot10 == 140 && l0.Mmax == 70);
        Check("v254d poste choisi : effectif relu = calcul complet (mêmes lettres) ; table gardée au meilleur poste, RG du poste choisi",
            withNote.Lines.Select(l => l.Rg).SequenceEqual(moved) && table1.Rows[0][GameTable.Position] == "ST" && table1.Rows[0][GameTable.Note] == "30" && table1.Rows[0][GameTable.Rg] == "5");
        var gkRow = players.FindIndex(p => p.Position == "GK");
        var gkMove = SquadMerge.Apply(GameTable.Parse(text.ToString()), new List<SquadUpdate>(), true, true, null, th,
            new Dictionary<string, PosteCalcule>(StringComparer.Ordinal) { [(1000 + gkRow).ToString()] = new PosteCalcule { Uid = (1000 + gkRow).ToString(), Position = "ST", Note = 99, MtRaw = 99, Na10 = 198 } }, true);
        Check("v254d poste choisi : jamais pour un gardien", gkMove.Lines[gkRow].Note == players[gkRow].Note && gkMove.Lines[gkRow].Gk == true && gkMove.Lines.Select(l => l.Rg).SequenceEqual(codes));
        var stale = SquadMerge.Apply(GameTable.Parse(text.ToString()), new List<SquadUpdate>(), true, true, null, th,
            new Dictionary<string, PosteCalcule>(StringComparer.Ordinal) { ["1000"] = new PosteCalcule { Uid = "1000", Position = "ST", Note = 99, MtRaw = 99, Na10 = 198, Team = "T1" } }, true);
        Check("v254d poste choisi devenu le meilleur poste : valeurs d'avant ignorées (note et RG du jour)",
            stale.Lines[0].Note == players[0].Note && stale.Lines[0].Na10 == players[0].Note * 2 && stale.Lines.Select(l => l.Rg).SequenceEqual(codes));

        // Réglage de la fenêtre
        var choix = PostesChoisis.Parse(new[] { "# commentaire", "note_poste_choisi=0", "85137101=st", "123=GK", "abc=ST", "999=XX", "85137101=WG", "  19158043 = WM ", "bad" });
        Check("v254d réglage : identifiant = poste de champ ; gardien, inconnus et lignes abîmées ignorés ; la dernière l'emporte ; case décochée",
            !choix.Note && choix.Joueurs.Count == 2 && choix.Joueurs["85137101"] == "WG" && choix.Joueurs["19158043"] == "WM");
        var back = PostesChoisis.Parse(choix.Text("1234567890/123").Split('\n'));
        Check("v254d réglage : écrit puis relu à l'identique ; fichier propre à la carrière, distinct des réglages d'entraînement",
            back.Empreinte() == choix.Empreinte() && PostesChoisis.FileName("1234567890/123") == "1234567890_123.postes.txt"
            && PostesChoisis.FileName("1234567890/123") != CareerSettings.FileName("1234567890/123") && PostesChoisis.FileName("") == "");
        Check("v254d réglage : par défaut la note suit le poste choisi ; fichier absent : aucun joueur",
            PostesChoisis.Parse(new string[0]).Note && PostesChoisis.Read(work, "1/2").Joueurs.Count == 0 && PostesChoisis.Read(work, "1/2").Note);
        var many = PostesChoisis.Parse(Enumerable.Range(1, 300).Select(i => (100000 + i) + "=ST"));
        Check("v254d réglage : 200 joueurs au plus", many.Joueurs.Count == PostesChoisis.MaxPlayers);
        var calc = PostesCalcules.Text("1/2", new[] { pc, new PosteCalcule { Index = 7, Uid = "77", Position = "CM", MtRaw = 50, Note = 50, Na10 = 101, Team = "T2" } });
        var calcBack = PostesCalcules.Parse(calc, "1/2");
        Check("v254d valeurs calculées : écrites puis relues (POT vide gardé vide) ; autre carrière ou autre format : rien",
            calcBack.Count == 2 && calcBack["1000"].Note == 69 && calcBack["1000"].Pot10 == 150 && calcBack["77"].Pot10 == null && calcBack["77"].Mmax == null && calcBack["77"].Index == 7
            && PostesCalcules.Parse(calc, "3/4").Count == 0 && PostesCalcules.Parse(calc.Replace("postes-choisis-v1", "x"), "1/2").Count == 0);

        // Valeurs au poste choisi : même formule que la note ; filtre des joueurs encore au club, au poste encore demandé
        Dictionary<string, string> Field(string natural)
        {
            var d = MtEngine.Properties.ToDictionary(p => p, p => "12");
            foreach (var p in MtEngine.Properties.Where(p => p.StartsWith("Ability"))) d[p] = "1";
            d[natural] = "20";
            return d;
        }
        var wg = Field("AbilityRightWinger");
        wg["AttributeDribbling"] = "18"; wg["AttributeCrossing"] = "17"; wg["AttributeTackling"] = "4";
        Func<string, string> cell = p => wg.TryGetValue(p, out var v) ? v : null;
        var res = MtEngine.Compute(cell, false, out _);
        var inputs = MtEngine.ReadPositionInputs(cell);
        var atBest = MtEngine.AtPosition(inputs, false, res?.Position);
        var atSt = MtEngine.AtPosition(inputs, false, "ST");
        var na = MtEngine.PositionNa10(inputs, false);
        Check("v254d note au poste choisi : au meilleur poste, la note du joueur ; ailleurs, la NA par poste (POSTE+)",
            res != null && atBest != null && atBest.Value.MtRaw == res.MtRaw && atBest.Value.Note == res.Note && Math.Abs(atBest.Value.Level - res.Level) < 1e-9 && atBest.Value.Na10 == res.Na10
            && atSt != null && atSt.Value.Na10 == na[Array.IndexOf(MtEngine.FieldPositions, "ST")] && atSt.Value.Note != res.Note,
            $"{res?.Position} {res?.Note} / ST {atSt?.Note}");
        var pcSt = PosteChoisi.Compute(4, "44", "T1", inputs, false, "ST", res?.Position, null, null);
        Check("v254d valeurs au poste choisi : note et NA à ce poste ; sans moteur MMAX, POT vide ; meilleur poste, gardien ou poste inconnu : rien",
            pcSt != null && pcSt.Note == atSt.Value.Note && pcSt.Na10 == atSt.Value.Na10 && pcSt.Pot10 == null && pcSt.Mmax == null && pcSt.Position == "ST" && pcSt.Team == "T1"
            && PosteChoisi.Compute(4, "44", "T1", inputs, false, res?.Position, res?.Position, null, null) == null
            && PosteChoisi.Compute(4, "44", "T1", null, false, "ST", "GK", null, null) == null && PosteChoisi.Compute(4, "44", "T1", inputs, false, "GK", res?.Position, null, null) == null);
        var actifs = PosteChoisi.Active(new[] { pc, new PosteCalcule { Uid = "2000", Position = "ST", Team = "T1" }, new PosteCalcule { Uid = "3000", Position = "WG", Team = "T1" },
                                                new PosteCalcule { Uid = "4000", Position = "WG", Team = "T1" } },
            PostesChoisis.Parse(new[] { "1000=WG", "2000=CM", "3000=WG" }), new HashSet<string> { "T1", "T2" }, uid => uid == "3000" ? "X" : null);
        Check("v254d valeurs appliquées : réglage encore demandé et joueur encore au club seulement (autre poste choisi, parti, réglage retiré : non)",
            actifs.Count == 1 && actifs.ContainsKey("1000"));

        // Force des équipes : un joueur placé ailleurs ne tient que les places de ce poste
        int[] Pos(params (string P, int Na)[] v) { var a = new int[MtEngine.FieldPositions.Length]; foreach (var (p, n) in v) a[Array.IndexOf(MtEngine.FieldPositions, p)] = n; return a; }
        SuiviJoueur J(string uid, string poste, int[] pos, bool g = false) =>
            new SuiviJoueur(uid, "Joueur " + uid, 25, g, 100, 140, g ? 140 : pos.Max(), 150, "A", "D1", 900, g ? "GK" : poste, g ? null : pos, g ? null : new int[MtEngine.FieldPositions.Length]);
        var squad = new List<SuiviJoueur> { J("g", "GK", null, true), J("w", "WG", Pos(("WG", 150), ("ST", 120))), J("s", "ST", Pos(("ST", 130))) };
        var (libre, _) = Suivi.BestEleven(squad);
        var (place, xi) = Suivi.BestEleven(squad, null, new Dictionary<string, string> { ["w"] = "ST" });
        int iAd = 8, iBu = 10;
        Check("v254d force : l'ailier placé BU ne tient plus l'aile ; il prend la pointe à sa NA de BU s'il y vaut plus",
            libre[iAd] == 150 && libre[iBu] == 130 && place[iAd] != 150 && place[iBu] == 130 && xi.Any(p => p.Uid == "s"),
            string.Join(",", place));
        var (place2, _) = Suivi.BestEleven(squad.Where(p => p.Uid != "s").ToList(), null, new Dictionary<string, string> { ["w"] = "ST" });
        Check("v254d force : seul BU, il tient la pointe à sa NA de BU", place2[iBu] == 120 && place2[iAd] == -1, string.Join(",", place2));

        // Liste des joueurs du club écrite pour la fenêtre
        var folder = Path.Combine(work, "suivi_v254d");
        Suivi.Write(folder, new DateTime(2028, 7, 12), squad.Concat(new[] { J("x", "CM", Pos(("CM", 100))) with { Equipe = "Z" } }).ToList(), new HashSet<string> { "A" },
                    new Dictionary<string, string> { ["A"] = "Club" });
        var list = File.ReadAllLines(Path.Combine(folder, Suivi.ClubPlayersFile));
        Check("v254d liste du club : en-tête daté, joueurs du club seuls, NA et maîtrise à chaque poste (vides pour un gardien)",
            list.Length == 5 && list[0] == "# suivi-v1\tdate=2028-07-12" && list[1] == Suivi.ClubPlayersHeader && list.Skip(2).All(l => l.Split('\t').Length == 9)
            && list.Any(l => l.StartsWith("w\tJoueur w\tClub\t25\t0\tWG\t150\t0,0,0,0,0,0,0,150,120\t0,0,0,0,0,0,0,0,0"))
            && list.Any(l => l.StartsWith("g\t") && l.EndsWith("\t1\tGK\t140\t\t")) && !list.Any(l => l.StartsWith("x\t")), string.Join(" | ", list));
    }

    private static void EffectifQuotidien(string work)
    {
        // 60 joueurs de la division « D1 » (milieux), équipe « T1 » pour les 20 premiers, « T2 » pour les 40 autres
        string Row(int i, int note, string team, string mmax = "70", string rg = "0") =>
            string.Join("\t", i, 1000 + i, note, note, 0, "MC", 0, mmax, rg, "D1", team, "0", "D1", "CM", note * 2, mmax == "" ? "" : "140");
        var text = new System.Text.StringBuilder(GameTable.Header).Append('\n');
        for (int i = 0; i < 60; i++) text.Append(Row(i, 20 + i, i < 20 ? "T1" : "T2")).Append('\n');
        var table = GameTable.Parse(text.ToString());
        Check("v240 : table de la lecture complète relue, puis réécrite à l'identique",
            table != null && table.Rows.Count == 60 && table.ToText() == text.ToString());
        Check("v240 : table abîmée ou en-tête inconnu : rien (pas de fusion sur une table douteuse)",
            GameTable.Parse(text.ToString().Replace("\tD1\tT1\t0\tD1\tCM\t", "\tD1\tT1\t0\tD1\t")) == null
            && GameTable.Parse("index\tnote\n1\t2\n") == null && GameTable.Parse("") == null);
        var squad = SquadMerge.Subset(table, new HashSet<string> { "T1" }, false);
        var withDivision = SquadMerge.Subset(table, new HashSet<string> { "T1" }, true);
        Check("v240 : joueurs à relire : l'effectif seul, ou tout son championnat",
            squad.Count == 20 && squad.Min() == 0 && squad.Max() == 19 && withDivision.Count == 60);
        var thresholds = RgEngine.DefaultThresholds;
        var before = SquadMerge.Apply(GameTable.Parse(text.ToString()), new List<SquadUpdate>(), false, true, null, thresholds);
        int rgBefore = before.Lines.First(l => l.Index == 5).Rg;
        // Le joueur 5 (note 25) passe à 80 : meilleur de son championnat
        var fresh = new SquadUpdate(5, "1005", 80, 80, false, "MC", false, 85, "D1", "T1", "CM", 160, 170);
        var merged = SquadMerge.Apply(GameTable.Parse(text.ToString()), new[] { fresh }, true, true, new Dictionary<int, int> { [5] = 93 }, thresholds);
        var line5 = merged.Lines.First(l => l.Index == 5);
        Check("v240 : un joueur relu prend ses nouvelles notes (note, POT, NA et POT en dixièmes) et son rang monte",
            merged.Updated == 1 && line5.Note == 80 && line5.Mmax == 85 && line5.Na10 == 160 && line5.Pot10 == 170 && line5.Rg == 5 && rgBefore < 5,
            $"note {line5.Note} mmax {line5.Mmax} rg {line5.Rg} (avant {rgBefore})");
        Check("v240 : les autres joueurs gardent leurs notes ; la condition n'est portée que par l'effectif relu",
            merged.Lines.Count == 60 && merged.Lines.First(l => l.Index == 6).Note == 26 && merged.Lines.First(l => l.Index == 6).Cond == null && line5.Cond == 93);
        var other = SquadMerge.Apply(GameTable.Parse(text.ToString()), new[] { fresh with { Uid = "9999" } }, true, true, null, thresholds);
        Check("v240 : autre joueur à ce rang (identifiant différent) : ligne non touchée", other.Updated == 0 && other.Skipped == 1
            && other.Lines.First(l => l.Index == 5).Note == 25);
        var noPot = SquadMerge.Apply(GameTable.Parse(text.ToString()), new[] { fresh }, true, false, null, thresholds);
        Check("v240 : coût en capacité inconnu : les notes sont mises à jour, le POT reste celui d'avant",
            noPot.Lines.First(l => l.Index == 5).Note == 80 && noPot.Lines.First(l => l.Index == 5).Mmax == 70 && noPot.Lines.First(l => l.Index == 5).Pot10 == 140);
        var condOnly = SquadMerge.Apply(GameTable.Parse(text.ToString()), new[] { fresh }, false, true, new Dictionary<int, int> { [5] = 50 }, thresholds);
        Check("v240 : condition seule : notes inchangées, condition ajoutée",
            condOnly.Updated == 0 && condOnly.Lines.First(l => l.Index == 5).Note == 25 && condOnly.Lines.First(l => l.Index == 5).Cond == 50);
        // Fichier publié : colonne « cond » seulement quand une condition existe
        var plainTsv = System.Text.Encoding.UTF8.GetString(NotesPublish.BuildTsv(before.Lines));
        var condTsv = System.Text.Encoding.UTF8.GetString(NotesPublish.BuildTsv(merged.Lines));
        var condLines = condTsv.Split('\n');
        // v251 : la colonne « gardien » suit toujours (la table de la lecture complète dit qui est gardien)
        Check("v240 : colonne cond écrite seulement avec une condition ; format habituel sinon",
            plainTsv.StartsWith("index\tnote\tmmax_p90\trg\tmt_raw\tna10\tpot10\tuid\tgardien\n") && !plainTsv.Contains("cond")
            && condLines[0].EndsWith("\tuid\tcond\tgardien") && condLines[6].EndsWith("\t1005\t93\t0") && condLines[7].EndsWith("\t1006\t\t0"),
            condLines[0] + " | " + condLines[6]);
        var keeper = new SquadUpdate(7, "1007", 60, 60, true, "GK", false, 63, "D1", "T1", "GK", 120, 126);
        var keeperMerged = SquadMerge.Apply(GameTable.Parse(text.ToString()), new[] { keeper }, true, true, null, thresholds);
        var line7 = keeperMerged.Lines.First(l => l.Index == 7);
        Check("v251 : gardien relu : marqué gardien, POT des 22 ans et plus gardé ; les autres restent joueurs de champ",
            line7.Gk == true && line7.Mmax == 63 && line7.Pot10 == 126 && keeperMerged.Lines.First(l => l.Index == 6).Gk == false
            && System.Text.Encoding.UTF8.GetString(NotesPublish.BuildTsv(keeperMerged.Lines)).Split('\n')[8].EndsWith("\t1007\t1"));
        // Seuils de couleurs : ceux de la dernière lecture complète, gardés
        var meta = new MtMetadata { Schema = MtMetadata.CurrentSchema, TsvSha256 = new string('a', 64), PlayerCount = 60, P99 = 90, P95 = 80, P80 = 70, P50 = 60, P20 = 50,
                                    TiePolicy = MtMetadata.CurrentTiePolicy, GeneratedAtUtc = "2026-01-01T00:00:00.000Z", ModelVersion = "x", IsValid = true };
        var kept = NotesPublish.BuildMeta(System.Text.Encoding.UTF8.GetBytes(condTsv), merged.Lines, true, new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc), meta);
        var fresher = NotesPublish.BuildMeta(System.Text.Encoding.UTF8.GetBytes(condTsv), merged.Lines, true, new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc));
        Check("v240 : seuils des couleurs gardés tels quels (sans eux, ils seraient recalculés)",
            kept.Contains("\"p99\":90") && kept.Contains("\"p50\":60") && !fresher.Contains("\"p99\":90"), kept);
        // État gardé entre deux lectures
        var path = Path.Combine(work, "effectif_essai.json");
        new SquadState { Career = "12-34", FullGameDate = "2026-07-15", Signature = "2;ultime;matchlab", PublishedSha = "ab", Coefficients = new[] { 1.5, -2.0 }, CaPlayers = 5000,
                         TeamDrefs = new[] { "402661249" }, TeamTypes = new[] { "0" }, LastSquadDate = "2026-07-16" }.Save(path);
        var back = SquadState.Load(path);
        File.WriteAllText(path, "pas du json");
        Check("v240 : état de la lecture complète enregistré et relu ; fichier abîmé : aucun état",
            back != null && back.Career == "12-34" && back.Coefficients.Length == 2 && back.Coefficients[1] == -2.0 && back.TeamDrefs[0] == "402661249"
            && SquadState.Load(path) == null && SquadState.Load(Path.Combine(work, "absent.json")) == null);
        // Quand relire
        var d = new DateTime(2026, 8, 1);
        Check("v240 : seuils trop vieux après la limite en semaines de jeu (4 par défaut)",
            !SquadRules.ThresholdsTooOld(d, d.AddDays(27), 4) && SquadRules.ThresholdsTooOld(d, d.AddDays(28), 4)
            && !SquadRules.ThresholdsTooOld(null, d.AddDays(400), 4) && SquadRules.AgeWeeks("") == 4 && SquadRules.AgeWeeks("6") == 6 && SquadRules.AgeWeeks("0") == 4);
        Check("v240 : championnat relu chaque semaine (défaut), chaque jour, ou seulement avec le calcul complet ; jamais lu : à lire",
            SquadRules.DivisionMode("") == "hebdo" && SquadRules.DivisionMode("Quotidien") == "quotidien" && SquadRules.DivisionMode("complet") == "complet"
            && SquadRules.DivisionDue("hebdo", null, d) && !SquadRules.DivisionDue("hebdo", d, d.AddDays(6)) && SquadRules.DivisionDue("hebdo", d, d.AddDays(7))
            && SquadRules.DivisionDue("quotidien", d, d.AddDays(1)) && !SquadRules.DivisionDue("quotidien", d, d)
            && !SquadRules.DivisionDue("complet", null, d) && SquadRules.DivisionDue("hebdo", d.AddDays(5), d));
        Check("v240 : l'effectif est relu à chaque nouveau jour de jeu, et après un retour en arrière",
            SquadRules.SquadDue(null, d) && !SquadRules.SquadDue(d, d) && SquadRules.SquadDue(d, d.AddDays(1)) && SquadRules.SquadDue(d.AddDays(3), d));
    }

    private static void PotIndisponible()
    {
        var caOnly = new Dictionary<string, int> { [GameValue.CaUnreadable] = 51000 };
        var other = new Dictionary<string, int> { ["attribut non lu"] = 51000 };
        var scattered = new Dictionary<string, int> { [GameValue.CaUnreadable] = 21000 };
        var mixed = new Dictionary<string, int> { [GameValue.CaUnreadable] = 40000, ["attribut non lu"] = 11000 };
        var small = new Dictionary<string, int> { [GameValue.CaUnreadable] = 600 };
        var r1 = NotesPublish.Refusal(57000, 57000, 51000, 0, 0, 0, caOnly, out var pot1);
        var r2 = NotesPublish.Refusal(57000, 57000, 51000, 0, 0, 0, other, out var pot2);
        var r3 = NotesPublish.Refusal(57000, 57000, 51000, 30000, 0, 0, scattered, out var pot3);
        var r4 = NotesPublish.Refusal(57000, 500, 400, 0, 0, 0, caOnly, out var pot4);
        var r5 = NotesPublish.Refusal(57000, 56900, 50900, 50900, 0, 0, null, out var pot5);
        var r6 = NotesPublish.Refusal(57000, 57000, 600, 0, 0, 0, small, out var pot6);
        var r7 = NotesPublish.Refusal(57000, 57000, 51000, 0, 0, 0, mixed, out var pot7);
        var r8 = NotesPublish.Refusal(57000, 56000, 51000, 0, 0, 0, caOnly, out var pot8);
        Check("POT indisponible : publication permise sans POT quand les capacités ne sont lues pour personne", r1 == null && pot1, $"r1={r1 ?? "null"} pot={pot1}");
        Check("POT indisponible : autre cause (attributs non lus) : refus gardé", r2 != null && !pot2, $"r2={r2 ?? "null"}");
        Check("POT indisponible : MMAX manquant pour une partie seulement des joueurs : refus gardé", r3 != null && !pot3, $"r3={r3 ?? "null"}");
        Check("POT indisponible : trop peu de joueurs notés : refus gardé", r4 != null && !pot4, $"r4={r4 ?? "null"}");
        Check("POT indisponible : résultat complet : aucun drapeau", r5 == null && !pot5, $"r5={r5 ?? "null"} pot={pot5}");
        Check("POT indisponible : trop peu de joueurs de champ : refus gardé", r6 != null && !pot6, $"r6={r6 ?? "null"}");
        Check("POT indisponible : cause mélangée sous 95 % : refus gardé", r7 != null && !pot7, $"r7={r7 ?? "null"}");
        Check("POT indisponible : plus de 1 % des joueurs sans MT : refus gardé", r8 != null && !pot8, $"r8={r8 ?? "null"}");
        Check("POT indisponible : l'ancienne règle est inchangée",
            NotesPublish.Refusal(57000, 57000, 51000, 0) != null && NotesPublish.Refusal(57000, 56900, 50900, 50900) == null);
    }

    private static void AttributsMasques()
    {
        Console.WriteLine("— attributs masqués");
        bool Lu(string texte, GameValue.Kind genre, int valeur) =>
            GameValue.Read(texte, out var v) == genre && (genre is not (GameValue.Kind.Exact or GameValue.Kind.Range) || v == valeur);
        Check("valeur exacte, seule ou avec ses bornes", Lu("12", GameValue.Kind.Exact, 12) && Lu("12;12;12", GameValue.Kind.Exact, 12));
        Check("valeur avec fourchette : la valeur donnée", Lu("12;10;14", GameValue.Kind.Range, 12));
        Check("fourchette à la place de la valeur : le milieu", Lu("5-11;5;11", GameValue.Kind.Range, 8) && Lu("15-20;15;20", GameValue.Kind.Range, 18)
                                                              && Lu("5/11", GameValue.Kind.Range, 8) && Lu("10-16", GameValue.Kind.Range, 13));
        Check("attribut inconnu : jamais de valeur inventée", Lu("-;-1;-1", GameValue.Kind.Hidden, 0) && Lu("-", GameValue.Kind.Hidden, 0));
        Check("vide, absent, texte : distingués", Lu("", GameValue.Kind.Empty, 0) && Lu(null, GameValue.Kind.Unreadable, 0)
                                                 && Lu("abc", GameValue.Kind.Unreadable, 0) && Lu("11-5", GameValue.Kind.Unreadable, 0));
        Check("nombre négatif : lu comme avant", Lu("-1", GameValue.Kind.Exact, -1));

        // Alassane Diatta, capture du 13/08 : milieu défensif, tous les attributs visibles en fourchette. Les
        // attributs cachés (pression, régularité, grands matchs) ne sont pas à l'écran : supposés à 10 ici
        var fourchettes = new Dictionary<string, string>
        {
            ["AttributeCrossing"] = "5-11", ["AttributeFirstTouch"] = "11-15", ["AttributeDribbling"] = "9-15",
            ["AttributeFinishing"] = "8-12", ["AttributeHeading"] = "13-17", ["AttributeMarking"] = "9-13",
            ["AttributePassing"] = "10-16", ["AttributeTackling"] = "11-15", ["AttributeTechnique"] = "10-14",
            ["AttributeLongShots"] = "8-12", ["AttributeAggression"] = "10-16", ["AttributeAnticipation"] = "12-18",
            ["AttributeMovement"] = "14-20", ["AttributeConcentration"] = "10-14", ["AttributeBravery"] = "11-15",
            ["AttributeDecisions"] = "8-12", ["AttributeDetermination"] = "14-18", ["AttributeFlair"] = "9-13",
            ["AttributePositioning"] = "10-14", ["AttributeComposure"] = "10-14", ["AttributeVision"] = "11-15",
            ["AttributeWorkRate"] = "14-18", ["AttributeAcceleration"] = "10-16", ["AttributeAgility"] = "9-15",
            ["AttributeJumpingReach"] = "14-18", ["AttributeStamina"] = "14-18", ["AttributeBalance"] = "7-11",
            ["AttributeStrength"] = "14-18", ["AttributeNaturalFitness"] = "12-18", ["AttributePace"] = "16-20",
        };
        string Case(string p, string pour = null, string valeur = null)
        {
            if (p == pour) return valeur;
            if (fourchettes.TryGetValue(p, out var f)) { var b = f.Split('-'); return $"{f};{b[0]};{b[1]}"; }
            if (p.StartsWith("Ability", StringComparison.Ordinal)) return p == "AbilityDefensiveMidfielder" ? "20" : p == "AbilityCentreMidfielder" ? "15" : "1";
            return "10";
        }
        var note = MtEngine.Compute(p => Case(p), true, out var pourquoi);
        Check("joueur tout en fourchettes : noté, et signalé comme tel", note != null && note.Masked, pourquoi);
        if (note != null)
            Console.WriteLine($"       Diatta, milieux des fourchettes : NA {note.Na10 / 10.0:0.0} (pastille du 13/07 : 13,9)");
        var inconnu = MtEngine.Compute(p => Case(p, "AttributePace", "-;-1;-1"), true, out var raisonInconnu);
        var vide = MtEngine.Compute(p => Case(p, "AttributePace", ""), true, out var raisonVide);
        var casse = MtEngine.Compute(p => Case(p, "AttributePace", "??"), true, out var raisonCasse);
        Check("attribut inconnu, vide ou illisible : pas de note, raisons distinctes",
              inconnu == null && vide == null && casse == null && raisonInconnu == GameValue.HiddenAttribute
              && raisonVide == GameValue.EmptyAttribute && raisonCasse == "attribut non lu", $"{raisonInconnu} / {raisonVide} / {raisonCasse}");

        var vides = new Dictionary<string, int> { [GameValue.EmptyAttribute] = 5 };
        var connus = new Dictionary<string, int> { [GameValue.HiddenAttribute] = 3, [GameValue.EmptyAttribute] = 2, ["attribut non lu"] = 9 };
        Check("vides comptés comme masqués seulement si la lecture montre un masquage",
              NotesPublish.HiddenPlayers(vides, false) == 0 && NotesPublish.HiddenPlayers(vides, true) == 5
              && NotesPublish.HiddenPlayers(connus, false) == 5 && NotesPublish.HiddenPlayers(new Dictionary<string, int>(), true) == 0);
        Check("masquage : les joueurs inconnus du jeu ne bloquent pas la publication",
              NotesPublish.Refusal(8224, 7000, 6300, 6300, 1224) == null && NotesPublish.Refusal(8224, 7000, 6300, 6300) != null);
        Check("masquage : les autres manques bloquent toujours",
              NotesPublish.Refusal(8224, 6000, 5400, 5400, 1224) != null && NotesPublish.Refusal(8224, 7000, 6300, 100, 1224) != null
              && NotesPublish.Refusal(8224, 434, 401, 0, 7790) != null);
        Check("masquage des seuls attributs cachés : MMAX absent admis pour eux seuls",
              NotesPublish.Refusal(7000, 7000, 6300, 5000, 0, 1300) == null && NotesPublish.Refusal(7000, 7000, 6300, 5000, 0, 100) != null);
    }

    // v229 : notes d'une autre partie. Elles sont rattachées au rang dans la base : le 05/12, aucun des 2 327 rangs
    // communs à deux carrières ne désignait le même joueur
    private static void AutrePartie(string work)
    {
        Console.WriteLine("— notes d'une autre partie");
        var dossier = Path.Combine(work, "autre_partie");
        Directory.CreateDirectory(dossier);
        var tsv = Path.Combine(dossier, "fm27_notes.tsv");
        var meta = Path.Combine(dossier, "fm27_notes.meta.json");
        var lines = Enumerable.Range(1, 2000)
            .Select(i => new NotesPublish.Line(i * 3, 30 + i % 60, 40 + i % 55, i % 6, 30 + i % 60, null, null, (900000 + i).ToString())).ToList();
        NotesPublish.Publish(dossier, lines, true, DateTime.UtcNow);
        var contenu = Lecture.Lignes(tsv);
        Check("fichier des notes : colonne uid en dernier", contenu[0].EndsWith("\tpot10\tuid") && contenu[1].EndsWith("\t900001"), contenu[0]);
        var temoins = NotesGate.Witnesses(contenu);
        Check("40 joueurs témoins répartis sur tout le fichier",
              temoins.Count == 40 && temoins[0].Index < 200 && temoins[39].Index > 5800 && temoins.Select(t => t.Index).Distinct().Count() == 40,
              $"{temoins.Count} {temoins.FirstOrDefault().Index} {temoins.LastOrDefault().Index}");
        Check("chaque témoin porte l'UniqueId de son rang", temoins.All(t => t.Uid == (900000 + t.Index / 3).ToString()));
        Check("fichier d'avant la v229 (sans uid) : aucun témoin",
              NotesGate.Witnesses(new[] { "index\tnote\tmmax_p90\trg\tmt_raw\tna10\tpot10", "1\t70\t75\t2\t70\t\t" }).Count == 0);
        Check("petit fichier : tous les joueurs, uid vide ou nul écarté",
              NotesGate.Witnesses(new[] { "index\tnote\tuid", "1\t70\t11", "2\t70\t", "3\t70\t0", "4\t70\t44" }).Select(t => t.Index).SequenceEqual(new[] { 1, 4 }));
        Check("fichier vide : aucun témoin", NotesGate.Witnesses(Array.Empty<string>()).Count == 0);

        Check("40 reconnus sur 40 : même partie", NotesGate.Judge(40, 40, 40) == NotesGate.Verdict.Same);
        Check("36 sur 40 : même partie", NotesGate.Judge(40, 40, 36) == NotesGate.Verdict.Same);
        Check("35 sur 40 : autre partie", NotesGate.Judge(40, 40, 35) == NotesGate.Verdict.Other);
        Check("aucun reconnu, tous répondus : autre partie", NotesGate.Judge(40, 40, 0) == NotesGate.Verdict.Other);
        Check("moins de la moitié de réponses : à redemander", NotesGate.Judge(40, 13, 0) == NotesGate.Verdict.Silent
                                                               && NotesGate.Judge(40, 0, 0) == NotesGate.Verdict.Silent);
        Check("aucun témoin : jamais « même partie »", NotesGate.Judge(0, 0, 0) == NotesGate.Verdict.Other);

        var suivi = new NotesWatch();
        NotesGate.Open();
        Check("aucune partie vue : rien n'est montré, rien n'est lu",
              !suivi.Tick(true, 0, "a", 40, true, 0) && suivi.State == NotesWatch.Phase.Waiting && !NotesGate.Allows("a"));
        Check("partie vue : une seconde d'attente avant la lecture", !suivi.Tick(true, 5, "a", 40, true, 100) && !suivi.Tick(true, 5, "a", 40, true, 1099));
        Check("sans joueur à l'écran : pas de lecture", !suivi.Tick(true, 5, "a", 40, false, 1200));
        Check("puis lecture des témoins", suivi.Tick(true, 5, "a", 40, true, 1200) && suivi.State == NotesWatch.Phase.Reading && !NotesGate.Allows("a"));
        suivi.Result(40, 40, 40, 1300);
        Check("témoins reconnus : ce fichier admis, lui seul", suivi.State == NotesWatch.Phase.Same && NotesGate.Allows("a") && NotesGate.Allows("A")
                                                               && !NotesGate.Allows("b") && !NotesGate.Allows(null));
        int numero = NotesGate.Version;
        Check("rien de changé : pas de nouvelle lecture", !suivi.Tick(true, 5, "a", 40, true, 9000) && NotesGate.Version == numero);
        Check("nouveau fichier de notes : fermé, relu sans attendre",
              suivi.Tick(true, 5, "b", 40, true, 9100) && !NotesGate.Allows("a") && !NotesGate.Allows("b") && NotesGate.Version != numero);
        suivi.Result(40, 40, 40, 9200);
        Check("admis à son tour", NotesGate.Allows("b"));
        Check("autre partie chargée : fermé aussitôt", !suivi.Tick(true, 7, "b", 40, true, 20000) && !NotesGate.Allows("b"));
        Check("autre partie : lecture après l'attente", suivi.Tick(true, 7, "b", 40, true, 21000));
        suivi.Result(40, 40, 0, 21100);
        Check("témoins inconnus : notes masquées, à recalculer", suivi.State == NotesWatch.Phase.Other && !NotesGate.Allows("b"));
        Check("masquées : pas de relecture en boucle", !suivi.Tick(true, 7, "b", 40, true, 90000));

        suivi.Tick(true, 8, "b", 40, true, 100000);
        suivi.Tick(true, 8, "b", 40, true, 101000);
        suivi.Result(40, 0, 0, 106000);
        Check("jeu muet : redemandé trois secondes plus tard", suivi.State == NotesWatch.Phase.Waiting && !suivi.Tick(true, 8, "b", 40, true, 108999)
                                                              && suivi.Tick(true, 8, "b", 40, true, 109000));
        suivi.Result(40, 3, 3, 114000);
        suivi.Tick(true, 8, "b", 40, true, 117000);
        suivi.Result(40, 0, 0, 122000);
        Check("trois silences : tenu pour une autre partie (le calcul est relancé)", suivi.State == NotesWatch.Phase.Other && !NotesGate.Allows("b"));

        suivi.Tick(true, 9, "b", 40, true, 130000);
        suivi.Tick(true, 9, "b", 40, true, 131000);
        suivi.Tick(true, 10, "b", 40, true, 131500);
        suivi.Result(40, 40, 40, 131600);
        Check("partie changée pendant la lecture : résultat ignoré", suivi.State == NotesWatch.Phase.Waiting && !NotesGate.Allows("b"));
        suivi.Tick(true, 10, "b", 40, true, 132500);
        suivi.Postpone(132600);
        Check("lecture impossible à lancer : reportée", suivi.State == NotesWatch.Phase.Waiting && suivi.Tick(true, 10, "b", 40, true, 135600));
        Check("notes sans identité : à recalculer dès la partie connue",
              !suivi.Tick(true, 10, "vieux", 0, false, 140000) && suivi.State == NotesWatch.Phase.Other && !NotesGate.Allows("vieux"));
        Check("aucun fichier de notes : rien à recalculer pour ce motif",
              !suivi.Tick(true, 10, null, 0, true, 150000) && suivi.State == NotesWatch.Phase.Waiting);
        suivi.Tick(true, 11, "b", 40, true, 151000);
        suivi.Tick(true, 11, "b", 40, true, 152000);
        suivi.Result(40, 40, 40, 152100);
        int tour = suivi.Round;
        suivi.Forget();
        Check("autre partie entrevue puis retour à la précédente : fermé, puis recontrôlé",
              !NotesGate.Allows("b") && !suivi.Tick(true, 11, "b", 40, true, 153000) && suivi.Round == tour + 1
              && suivi.Tick(true, 11, "b", 40, true, 154000), $"{suivi.State} {suivi.Round - tour}");
        Check("calcul hors du jeu (calcul_jeu différent de 2) : tout reste admis",
              !suivi.Tick(false, 10, "vieux", 0, true, 160000) && suivi.State == NotesWatch.Phase.Off && NotesGate.Allows("vieux") && NotesGate.Allows(null));

        var depot = MtRepository.Load(tsv, meta);
        NotesGate.Close();
        bool ferme = !depot.TryGetMt(3, out _) && !depot.TryGetMmax(3, out _) && !depot.TryGetRg(3, out _) && depot.GetMt(3) == null;
        NotesGate.OpenFor(new string('0', 64));
        bool autre = !depot.TryGetMt(3, out _);
        NotesGate.OpenFor(depot.LoadedTsvSha256);
        bool admis = depot.TryGetMt(3, out _) && depot.TryGetMmax(3, out _) && depot.TryGetRg(3, out _);
        NotesGate.Open();
        Check("pastilles, couleurs et terrain : aucune valeur sans admission du fichier", ferme && autre && admis, $"{ferme} {autre} {admis}");
        Check("empreinte d'un contenu lu = empreinte du fichier", MtRepository.ComputeSha256(Lecture.Octets(tsv)) == depot.LoadedTsvSha256);
    }

    // v228 : semaines des U19 telles que l'écran Entraînement les montrait le 05/12 (programme V1 YOUTH)
    private static void SeancesJeunes(string root)
    {
        Console.WriteLine("— relecture des semaines : séances des jeunes");
        const string recup = "Récupération physique", repos = "Repos";
        List<string> Semaine(string avantMatch, string apresMatch) => new()
        {
            recup, repos, repos,
            recup, recup, recup,
            recup, "Phase de transition - presser", "Transition - Progrès",
            "Théorie - Jeu d'ombres offensif", "Phase de transition - restreindre", "Condition physique",
            repos, repos, repos,
            repos, repos, repos,
            avantMatch, "Match", apresMatch,
        };
        (string Categories, string Verdict, int Reconnues) Lire(string fichier, IEnumerable<string> seances)
        {
            var codes = new List<string>();
            var categories = new Dictionary<string, int>();
            foreach (var s in seances) Phase10Sessions.Add(new[] { s }, codes, categories);
            return (Phase10Sessions.Describe(categories), Phase10Sessions.Verdict(fichier, categories, codes.Count), codes.Count);
        }
        const string jeunes = "V1 YOUTH - AlexJeuVideal.fmf", bon = "CONFORME (heuristique)", mauvais = "NON_CONFORME (heuristique)";
        var domicile = Lire(jeunes, Semaine(repos, repos));
        Check("U19 semaine du 14/09 : les 21 séances reconnues, conforme",
              domicile == ("PREP4|PHYS16|MATCH1", bon, 21), domicile.ToString());
        var exterieur = Lire(jeunes, Semaine("En déplacement", "En déplacement"));
        Check("U19 semaine du 21/09, à l'extérieur : conforme",
              exterieur == ("PREP4|PHYS14|EXTRA2|MATCH1", bon, 21), exterieur.ToString());
        Check("programme de jeunes avec développement individuel : toujours conforme",
              Lire(jeunes, new[] { "Développement individuel", repos }).Verdict == bon);
        Check("semaine de jeunes sans préparation ni développement : refusée",
              Lire(jeunes, new[] { repos, repos, "Condition physique", "Match" }).Verdict == mauvais);
        Check("semaine de jeunes sans physique : refusée", Lire(jeunes, new[] { "Transition - Progrès" }).Verdict == mauvais);
        const string premiere = "19 - Sam - Sam.fmf";
        Check("équipe première : règle inchangée (compréhension tactique et physique)",
              Lire(premiere, new[] { "Construction", repos }).Verdict == bon &&
              Lire(premiere, new[] { "Transition - Progrès", repos }).Verdict == mauvais);
        Check("repos complet : règle inchangée",
              Lire("FULL REST.fmf", new[] { repos, repos }).Verdict == bon &&
              Lire("FULL REST.fmf", new[] { "Construction", repos }).Verdict == mauvais);
        // v230 : U18 du 20/07, extérieur, préparation absente : 18 séances physiques et 2 déplacements
        var sansPreparation = Enumerable.Repeat(recup, 9).Concat(Enumerable.Repeat(repos, 9)).Append("En déplacement").Append("En déplacement").ToList();
        var aveugle = Lire(jeunes, sansPreparation);
        var codesLus = new List<string>();
        var comptes = new Dictionary<string, int>();
        foreach (var s in sansPreparation) Phase10Sessions.Add(new[] { s }, codesLus, comptes);
        Check("semaine à l'extérieur sans préparation : non vérifiable avec les codes lus, jamais déclarée conforme",
              aveugle.Categories == "PHYS18|EXTRA2" && Phase10Sessions.Verdict(jeunes, comptes, codesLus.Count, codesLus) == Phase10Sessions.AwayWeek
              && !Phase10Sessions.AwayWeek.StartsWith("CONFORME", StringComparison.Ordinal));
        Check("sans déplacement, ou pour l'équipe première : le refus reste",
              Phase10Sessions.Verdict(jeunes, new Dictionary<string, int> { ["PHYS"] = 18 }, 18, Enumerable.Repeat("300", 18).ToList()) == mauvais
              && Phase10Sessions.Verdict("19 - Sam - Sam.fmf", comptes, codesLus.Count, codesLus) == mauvais
              && Phase10Sessions.Verdict("FULL REST.fmf", comptes, codesLus.Count, codesLus) == bon);
        // v248d : PHYSICAL YOUTH (équipe B en mode physique) relu 19-20 séances physiques sur 20
        Check("v248d programme physique : semaine toute physique conforme (avec ou sans déplacement)",
              Phase10Sessions.Verdict(Phase10Rules.PhysicalYouth, new Dictionary<string, int> { ["PHYS"] = 20 }, 20) == bon
              && Phase10Sessions.Verdict(Phase10Rules.PhysicalYouth, new Dictionary<string, int> { ["PHYS"] = 17, ["EXTRA"] = 2 }, 19) == bon);
        Check("v248d programme physique : semaine avec tactique ou développement refusée",
              Phase10Sessions.Verdict(Phase10Rules.PhysicalYouth, new Dictionary<string, int> { ["TU"] = 6, ["DEV"] = 2, ["PHYS"] = 13 }, 21) == mauvais
              && Phase10Sessions.Verdict(Phase10Rules.PhysicalYouth, new Dictionary<string, int> { ["DEV"] = 4, ["PHYS"] = 13 }, 17) == mauvais);
        var inconnue = Lire(jeunes, new[] { "Éviter le pressing", "30 derniers mètres" });
        Check("séance non relevée : ni comptée ni jugée", inconnue == ("-", "INDETERMINE", 0), inconnue.ToString());
        Check("semaine de préparation seule : c'est un entraînement",
              Phase10Rules.HasTraining(new Dictionary<string, int> { ["PREP"] = 4, ["MATCH"] = 1 }));
        var verify = File.ReadAllText(Path.Combine(root, "Explorer", "Phase10Verify.cs"));
        Check("la relecture en jeu passe par ces règles",
              verify.Contains("Phase10Sessions.Add(") && verify.Contains("Phase10Sessions.Describe(") && verify.Contains("Phase10Sessions.Verdict("));
    }

    private static string Constant(string source, string name)
    {
        int at = source.IndexOf("private const string " + name + " =", StringComparison.Ordinal);
        int start = source.IndexOf("@\"", at, StringComparison.Ordinal) + 2;
        int end = source.IndexOf("\";", start, StringComparison.Ordinal);
        return source.Substring(start, end - start).Replace("\r\n", "\n");
    }

    private static Dictionary<string, List<string>> Settings(string text) =>
        text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#") && l.Contains('='))
            .GroupBy(l => l.Substring(0, l.IndexOf('=')))
            .ToDictionary(g => g.Key, g => g.Select(l => l.Substring(l.IndexOf('=') + 1)).ToList());

    private static void Speed(string work)
    {
        Console.WriteLine("— vitesse : réglages gardés en mémoire");
        var path = Path.Combine(work, "reglages.txt");
        long now = 1000;
        var file = new CachedFile(() => path, () => now);
        Check("fichier absent : valeur par défaut", file.Value("phase10_keep", "1") == "1" && file.Lines.Length == 0);
        File.WriteAllLines(path, new[] { "# commentaire", "  phase10_probe= 1 ", "couleurs_cellules=1", "phase10_probe=0", "phase10_probe_x=7" });
        Check("apparition vue seulement après le délai", file.Value("phase10_probe", "") == "");
        now += 500;
        Check("espaces ignorés, première ligne retenue, clé exacte", file.Value("phase10_probe", "") == "1" && file.Value("phase10", "absent") == "absent");
        for (int i = 0; i < 100000; i++) { now += 1; file.Value("couleurs_cellules", ""); }
        Check("100 000 demandes sans changement : une seule lecture", file.Reads == 1, file.Reads + " lecture(s)");
        int version = file.Version;
        File.WriteAllLines(path, new[] { "couleurs_cellules=0" });
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));
        now += 100;
        Check("dans le délai : ancienne valeur", file.Value("couleurs_cellules", "") == "1");
        now += 500;
        Check("après le délai : nouvelle valeur et nouvelle version", file.Value("couleurs_cellules", "") == "0" && file.Version > version);
        File.WriteAllLines(path, new[] { "couleurs_cellules=1" });
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(10));
        file.Invalidate();
        Check("changement signalé : relu tout de suite", file.Value("couleurs_cellules", "") == "1");
        int failures = 0;
        file.OnFailure = _ => failures++;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            file.Invalidate();
            Check("fichier verrouillé : dernière lecture gardée", file.Value("couleurs_cellules", "") == "1");
            now += 500;
            file.Value("couleurs_cellules", "");
        }
        Check("échec signalé une seule fois", failures == 1, failures.ToString());
        File.Move(path, path + ".ecarte");
        now += 500;
        Check("fichier absent un instant : dernière lecture gardée", file.Value("couleurs_cellules", "non") == "1");
        File.Move(path + ".ecarte", path);
        now += 500;
        Check("revenu : toujours lu", file.Value("couleurs_cellules", "non") == "1");
        File.Delete(path);
        now += 500;
        file.Value("couleurs_cellules", "non");
        now += 500;
        Check("fichier supprimé : valeur par défaut au second regard", file.Value("couleurs_cellules", "non") == "non");

        Console.WriteLine("— vitesse : cellules colorées");
        var screen = new HashSet<int>();
        var painted = new List<int>();
        var cells = new ShownRegistry<int>(100, 10);
        Func<int, bool> onScreen = v => screen.Contains(v);
        Action<int> paint = v => painted.Add(v);
        for (int i = 1; i <= 30; i++) { cells.Set((IntPtr)i, i); screen.Add(i); }
        cells.Pass(onScreen, paint);
        Check("tableau affiché : toutes repeintes", painted.Count == 30 && cells.Shown == 30);
        screen.Clear();
        painted.Clear();
        cells.Pass(onScreen, paint);
        Check("tableau fermé : plus rien de repeint, mises de côté", painted.Count == 0 && cells.Shown == 0 && cells.Aside == 30);
        for (int i = 1; i <= 30; i++) screen.Add(i);
        for (int pass = 0; pass < 3; pass++) cells.Pass(onScreen, paint);
        Check("retour sans nouvelle liaison : retrouvées en trois images", cells.Shown == 30 && cells.Aside == 0);
        for (int turn = 0; turn < 200; turn++)
        {
            int first = 1000 + turn * 30;
            screen.Clear();
            for (int i = first; i < first + 30; i++) { cells.Set((IntPtr)i, i); screen.Add(i); }
            painted.Clear();
            cells.Pass(onScreen, paint);
        }
        Check("200 tableaux successifs : repeint et mémoire bornés", painted.Count == 30 && cells.Shown == 30 && cells.Aside <= 100 && cells.Queued <= 110,
            $"affichées {cells.Shown}, de côté {cells.Aside}, file {cells.Queued}");
        var one = new ShownRegistry<int>(100, 10);
        for (int turn = 0; turn < 500; turn++) { one.Set((IntPtr)1, 1); screen.Clear(); one.Pass(onScreen, paint); one.Set((IntPtr)1, 1); }
        Check("cellule recyclée 500 fois : file bornée", one.Queued <= 1, one.Queued.ToString());
        cells.Remove((IntPtr)(1000 + 199 * 30));
        int held = cells.Shown + cells.Aside;
        var drained = cells.Drain();
        Check("retrait d'une cellule, puis vidage complet", held >= 29 && drained.Count == held && !drained.Contains(1000 + 199 * 30) &&
            cells.Shown + cells.Aside + cells.Queued == 0, $"{held} tenues, {drained.Count} rendues");

        Console.WriteLine("— vitesse : essais espacés et bilan");
        var pace = new RetryPace(60, 30);
        int allowed = Enumerable.Range(0, 660).Count(_ => pace.Allow());
        Check("60 essais rapprochés puis un sur 30", allowed == 80, allowed.ToString());
        pace.Reset();
        Check("remise à zéro : essai immédiat", pace.Allow());
        var stats = new FrameStats(1000);
        string line = null;
        int frames = 0;
        while (line == null) { line = stats.Add(20, 2, 100); frames++; }
        Check("un bilan par période", frames == 50 && line == "Vitesse : 50 images en 1 s (20.0 ms par image) ; plugin 2.00 ms par image en moyenne, 2 ms au pire ; 100 appels de crochets par image", line);
        Check("compteurs remis à zéro après le bilan", stats.Add(20, 2, 100) == null);
    }

    // v233 : notes gardées par partie, remises au retour au lieu d'un nouveau calcul
    private static void NotesGardees(string root, string work)
    {
        Console.WriteLine("— notes gardées par partie");
        string dossier = Path.Combine(work, "parties"), tsv = Path.Combine(dossier, "fm27_notes.tsv"), meta = Path.Combine(dossier, "fm27_notes.meta.json");
        Directory.CreateDirectory(dossier);
        File.WriteAllText(Path.Combine(dossier, "fm27explorer_colonne.txt"), "actif=1\n");
        List<NotesPublish.Line> Partie(int premier, int joueurs = 1500) => Enumerable.Range(1, joueurs)
            .Select(i => new NotesPublish.Line(i * 2, 30 + (i + premier) % 60, 40 + i % 55, i % 6, 30 + i % 60, null, null, (premier + i).ToString())).ToList();
        string Empreinte() => MtRepository.ComputeSha256(tsv);
        var t0 = new DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc);
        var jeu = new DateTime(2026, 9, 12);
        Check("nom de dossier : chiffres seulement, jamais un chemin",
            NotesStore.Name("2002068371/630") == "2002068371-630" && NotesStore.Name("5/") == "5-sans"
            && new[] { "", null, "5", "a/1", "1/b", "../1/2", "1/2/3", "/1" }.All(c => NotesStore.Name(c) == null));

        NotesPublish.Publish(dossier, Partie(900000), true, t0);
        var a = File.ReadAllBytes(tsv);
        var sha = Empreinte();
        Check("empreinte différente de celle vérifiée : rien n'est gardé",
            !NotesStore.Save(dossier, jeu, "s", "11/630", "2;ultime;matchlab", new string('0', 64), t0) && NotesStore.Load(dossier, "11/630") == null);
        Check("notes vérifiées gardées une fois ; les mêmes ne sont pas réécrites",
            NotesStore.Save(dossier, jeu, "2026-12-05_08-00-00", "11/630", "2;ultime;matchlab", sha, t0)
            && !NotesStore.Save(dossier, jeu, "2026-12-05_08-00-00", "11/630", "2;ultime;matchlab", sha, t0.AddMinutes(1)));
        var gardee = NotesStore.Load(dossier, "11/630");
        Check("copie relue : date, extraction, réglages, empreinte",
            gardee != null && gardee.Date == jeu && gardee.Stamp == "2026-12-05_08-00-00" && gardee.Signature == "2;ultime;matchlab"
            && string.Equals(gardee.Sha, sha, StringComparison.OrdinalIgnoreCase));
        Check("autre carrière : aucune copie", NotesStore.Load(dossier, "11/631") == null && NotesStore.Load(dossier, "") == null);

        NotesPublish.Publish(dossier, Partie(700000), true, t0.AddMinutes(2));
        var b = File.ReadAllBytes(tsv);
        var colonnes = Path.Combine(dossier, "fm27explorer_colonne.txt");
        File.SetLastWriteTimeUtc(colonnes, t0);
        NotesStore.Restore(dossier, gardee, t0.AddMinutes(3));
        var repo = MtRepository.Load(tsv, meta);
        Check("remise : les notes gardées reviennent, valides, avec leurs témoins",
            File.ReadAllBytes(tsv).SequenceEqual(a) && repo.ValuesValid && repo.ColorValid && repo.PlayerCount == 1500
            && NotesGate.Witnesses(Lecture.Lignes(tsv)).All(t => t.Uid.StartsWith("90", StringComparison.Ordinal)), repo.Diagnostic);
        Check("remise : les notes remplacées restent en « .precedent », le moteur et les colonnes suivent",
            File.ReadAllBytes(tsv + ".precedent").SequenceEqual(b)
            && File.ReadAllBytes(Path.Combine(dossier, "fm27_notes.ultime.tsv")).SequenceEqual(a)
            && File.GetLastWriteTimeUtc(colonnes) > t0);
        NotesStore.Restore(dossier, gardee with { Signature = "2;v1;matchlab" }, t0.AddMinutes(4));
        Check("remise de notes du moteur v1 : sa copie est la sienne",
            File.ReadAllBytes(Path.Combine(dossier, "fm27_notes.v1.tsv")).SequenceEqual(a));

        var abimee = Path.Combine(dossier, NotesStore.Folder, "11-630", "fm27_notes.tsv");
        File.AppendAllText(abimee, "9\t1\t1\t1\t1\t\t\t1\n");
        Check("copie abîmée : ignorée", NotesStore.Load(dossier, "11/630") == null);
        NotesPublish.Publish(dossier, Partie(900000).Select(l => l with { Uid = null }).ToList(), true, t0.AddMinutes(5));
        Check("notes sans identité des joueurs : jamais gardées", !NotesStore.Save(dossier, jeu, "s", "12/630", "2;ultime;matchlab", Empreinte(), t0));

        NotesPublish.Publish(dossier, Partie(500000), true, t0.AddMinutes(6));
        var autre = Path.Combine(dossier, NotesStore.Folder, "a-conserver");
        Directory.CreateDirectory(autre);
        File.WriteAllText(Path.Combine(autre, "partie.txt"), "x");
        for (int k = 0; k < NotesStore.Keep + 3; k++)
            NotesStore.Save(dossier, jeu, "s", $"{100 + k}/1", "2;ultime;matchlab", Empreinte(), t0.AddHours(1 + k));
        var parties = Directory.GetDirectories(Path.Combine(dossier, NotesStore.Folder)).Select(Path.GetFileName).ToList();
        Check("douze parties au plus, les plus récentes ; un dossier inconnu n'est jamais supprimé",
            parties.Count == NotesStore.Keep + 1 && parties.Contains("a-conserver") && parties.Contains($"{100 + NotesStore.Keep + 2}-1")
            && !parties.Contains("100-1") && !parties.Any(p => p.EndsWith(".tmp") || p.EndsWith(".old")), string.Join(" ", parties));

        bool Remet(DateTime date, string signature = "2;ultime;matchlab", bool auto = true, string carriere = "11/630", string rythme = "1s") =>
            AutoRules.CanRestore(jeu, "2;ultime;matchlab", date, carriere, signature, auto, DayOfWeek.Monday, rythme);
        Check("remise : même date ou même semaine", Remet(jeu) && Remet(jeu.AddDays(1)));
        Check("remise : jamais des notes d'une date pas encore atteinte", !Remet(jeu.AddDays(-1)));
        Check("remise : échéance passée, on recalcule ; F9 seul, elles sont remises",
            !Remet(jeu.AddDays(14)) && Remet(jeu.AddDays(14), auto: false));
        Check("remise : réglages de calcul changés ou carrière inconnue, jamais",
            !Remet(jeu, "2;v1;matchlab") && !Remet(jeu, carriere: "") && !Remet(jeu, "2;v1;matchlab", false));

        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        var auto233 = Source("Auto.cs");
        var kept = Source("AutoKept.cs");
        Check("remise tentée avant le calcul, et rien ne démarre pendant qu'elle travaille",
            auto233.Contains("if (Restoring()) return;") && auto233.Contains("if (TryKept(why, date, career, signature)) return;")
            && auto233.IndexOf("if (TryKept(why, date, career, signature)) return;", StringComparison.Ordinal)
               < auto233.IndexOf("Extract.Start(auto: true);", StringComparison.Ordinal));
        Check("notes jugées d'une autre partie : jamais remises à nouveau ; copie faite des seules notes vérifiées",
            kept.Contains("string.Equals(kept.Sha, current, StringComparison.OrdinalIgnoreCase)") && kept.Contains("!NotesCheck.Verified"));
        Check("réglage notes_gardees écrit dans une installation neuve", auto233.Contains("\nnotes_gardees=1"));
    }

    // v233 : gels mesurés le 05/12 (conseil jusqu'à 1,6 s dans une image, gros lots du calcul jusqu'à 2,2 s)
    private static void Gels(string root)
    {
        Console.WriteLine("— images longues : calendrier étalé, lots adaptés");
        var p = new Phase10Rules.CalendarPass();
        var lundi = new DateTime(2026, 9, 7);
        var matchs = new List<DateTime> { lundi.AddDays(5) };
        Check("aucune passe : rien à reprendre", !p.Waiting(0));
        p.Open("a", 0);
        Check("passe ouverte : première lecture permise", p.Waiting(0) && p.MayRead(1) && !p.TryGet(lundi, out _, out _));
        p.Read(lundi, matchs, true, 1, 600);
        Check("après une lecture longue : la suite attend l'image suivante", !p.MayRead(1) && p.MayRead(2));
        p.Open("a", 100);
        bool garde = p.TryGet(lundi, out var relu, out var vu);
        relu?.Clear();
        Check("semaine déjà lue conservée dans la passe, rendue en copie",
            garde && vu && p.TryGet(lundi, out var encore, out _) && encore.Count == 1);
        p.Open("b", 200);
        Check("demande changée : la passe repart de zéro", !p.TryGet(lundi, out _, out _));
        p.Read(lundi, matchs, false, 3, 0);
        Check("lectures brèves : plusieurs dans la même image", p.MayRead(3));
        p.Read(lundi.AddDays(7), matchs, false, 3, Phase10Rules.CalendarPass.BudgetMs);
        p.Close();
        Check("passe finie : plus rien à reprendre, le temps de l'image reste compté", !p.Waiting(200) && !p.MayRead(3) && p.MayRead(4));
        p.Open("b", 1000);
        p.Read(lundi, matchs, true, 5, 600);
        Check("passe qui traîne : abandonnée et refaite",
            !p.Waiting(1000 + Phase10Rules.CalendarPass.MaxAgeMs));
        p.Open("b", 1000 + Phase10Rules.CalendarPass.MaxAgeMs);
        Check("passe refaite : rien de l'ancienne", !p.TryGet(lundi, out _, out _));

        Check("petits lots aussi quand la date vient de changer ou après une image longue",
            AutoRules.Gentle(true, 100, 5) && !AutoRules.Gentle(true, 100, AutoRules.RecentDateSeconds)
            && AutoRules.Gentle(true, 100, 100, true) && !AutoRules.Gentle(false, 0, 0, true));
        int Suite(int lot, bool complet = true, double s = 0.5, bool longue = false, bool repos = false) =>
            AutoRules.NextChannels(lot, 1000, 12000, complet, s, longue, repos);
        Check("image longue : lots ramenés à la petite taille, sans passer sous le plancher",
            Suite(12000, longue: true, repos: true) == AutoRules.GentleChannels && Suite(1000, longue: true) == 1000);
        Check("pendant le repos : les lots ne grandissent pas", Suite(2000, repos: true) == 2000);
        Check("sinon comme avant : doublés quand vite revenus, divisés quand incomplets",
            Suite(3000) == 6000 && Suite(12000) == 12000 && Suite(3000, s: 3) == 3000 && Suite(3000, complet: false) == 1500);

        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        var advisor = Source("TrainingAdvisor.cs");
        Check("conseil : passe reprise à l'image suivante, jamais deux fois dans la même",
            advisor.Contains("_calendarPass.Waiting(Environment.TickCount64)") && advisor.Contains("if (!advised) using")
            && advisor.Contains("if (!_calendarPass.MayRead(UnityEngine.Time.frameCount)) return false;"));
        Check("conseil : la mémoire du calendrier n'est mise à jour qu'une fois, la passe complète",
            advisor.Split("_calendarMemory.Week(").Length == 2
            && advisor.IndexOf("_calendarMemory.Week(", StringComparison.Ordinal) > advisor.IndexOf("_calendarPass.Read(", StringComparison.Ordinal));
        var extract = Source("Extract.cs");
        Check("calcul : date récente et image longue prises en compte",
            extract.Contains("(now - GameDate.LastChange).TotalSeconds, now < _calmUntil)") && extract.Contains("_channels = AutoRules.NextChannels("));
        // v255b : références sur le nœud permanent accepté, repli sur l'interface s'il se tait
        Check("v255b : références sur le nœud permanent accepté ; refusé ou absent : accroche de l'interface",
            AutoRules.ReferenceParent(7, 0, 3) == 7 && AutoRules.ReferenceParent(7, 7, 3) == 3 && AutoRules.ReferenceParent(0, 0, 3) == 3
            && AutoRules.ReferenceParent(8, 7, 3) == 8 && AutoRules.ReferenceParent(0, 0, 0) == 0);
        Check("v255b : nœud permanent muet seulement si lot sur lui, ouvert, sans aucune réponse",
            AutoRules.SilentForReferences(7, 7, 100, 0) && !AutoRules.SilentForReferences(7, 7, 100, 1) && !AutoRules.SilentForReferences(3, 7, 100, 0)
            && !AutoRules.SilentForReferences(7, 7, 0, 0) && !AutoRules.SilentForReferences(0, 0, 100, 0));
        Check("v255b : clubs, équipes et contrats lus sur GenericReadParent, lot muet relu avant toute relecture comptée",
            extract.Split("Parent = () => Anchor.GenericReadParent,").Length == 3 && !extract.Contains("Parent = () => Anchor.GenericParent,")
            && extract.IndexOf("Anchor.MuetPourReferences(", StringComparison.Ordinal) < extract.IndexOf("AutoRules.RetryBatch(", StringComparison.Ordinal)
            && extract.IndexOf("Anchor.MuetPourReferences(", StringComparison.Ordinal) > 0);
        Check("v255b : relevé remis à zéro au départ des trois calculs, juste avant Active = true",
            new[] { "Extract.cs", "ExtractMt.cs", "ExtractEffectif.cs" }.All(f =>
            {
                var s = Source(f);
                int d = s.IndexOf("AttenteJeu.Debut();", StringComparison.Ordinal);
                int a = d < 0 ? -1 : s.IndexOf("Active = true;", d, StringComparison.Ordinal);
                return d >= 0 && a > d && a - d < 200;
            }));
        Check("v255 : l'interface d'abord avant d'ouvrir un lot (après la relecture de condition)",
            extract.IndexOf("if (AttenteJeu.Ceder()) return;", StringComparison.Ordinal) is var c && c > extract.IndexOf("if (TryDetour()) return;", StringComparison.Ordinal)
            && c < extract.IndexOf("OpenBatch();", c, StringComparison.Ordinal));
    }

    // v233 : encadré « Remplaçants » de la vue tactique
    private static void Remplacants(string root)
    {
        Console.WriteLine("— notes des remplaçants");
        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        var subs = Source("SubNotes.cs");
        Check("remplaçants : remplacants_notes=0 au lancement, aucun crochet",
            subs.Contains("ColonneSettings.Value(\"remplacants_notes\", \"1\") != \"0\"")
            && System.Text.RegularExpressions.Regex.IsMatch(Source("Plugin.cs"), @"if \(SubNotes\.Wanted\)\s+PatchEach\([^;]*typeof\(SubNotePatches\)"));
        Check("remplaçants : texte transparent à la souris, aucun écouteur d'interface, liaison refermée",
            subs.Contains("label.pickingMode = PickingMode.Ignore;") && !subs.Contains("RegisterCallback") && !subs.Contains("EventCallbackRegistry")
            && !subs.Contains("TooltipEvent") && subs.Contains("BindingUtils.UnbindIfValid(ref key, _none);"));
        Check("remplaçants : seulement une référence de personne ; mêmes valeurs et couleurs que le terrain",
            subs.Contains("\"person\", StringComparison.OrdinalIgnoreCase)) return -1;") && subs.Contains("PitchNotes.Compose(person, true)"));
        Check("remplaçants : sonde de la v231 retirée, réglage écrit dans une installation neuve",
            !File.Exists(Path.Combine(root, "Explorer", "SubsProbe.cs")) && !Source("PitchNotes.cs").Contains("SubsProbe")
            && Source("Auto.cs").Contains("\nremplacants_notes=1"));
    }

    // v234 : interrupteurs de la vue tactique et fenêtre de BepInEx
    private static void RelectureApresNouvelleCarriere(string root)
    {
        var source = File.ReadAllText(Path.Combine(root, "Explorer", "ExtractEffectif.cs"));
        Check("v243 : notes calculées avant que l'équipe soit connue : même carrière pour la relecture de l'effectif",
            !AutoRules.CareerChanged("7/", "7/602") && AutoRules.CareerChanged("7/602", "8/866")
            && source.Contains("AutoRules.CareerChanged(state.Career, career)") && !source.Contains("state.Career != career"));
    }

    private static void DeplacementDeColonnes()
    {
        Console.WriteLine("— déplacement de nos colonnes (v243)");
        var nos = new[] { "fm27-na", "fm27-rg" };
        // Comme le tableau du jeu : des colonnes sans nom et plusieurs séparateurs
        var jeu = new[] { "select", "position", "name", "age", "sep", "", "", "determination", "sep", "pace", "", "wage" };
        var avant = new[] { "select", "fm27-na", "fm27-rg", "position", "name", "age", "sep", "", "", "determination", "sep", "pace", "", "wage" };
        int Place(List<string> vue, string id)
        {
            var cur = jeu.ToList();
            foreach (var n in nos.OrderBy(x => vue.IndexOf(x)))
                cur.Insert(AutoRules.PlaceFromLayout(n, cur, vue), n);
            return cur.IndexOf(id);
        }
        var apres = AutoRules.Move(avant, "fm27-rg", "pace");
        Check("v243 : colonne déplacée après un second séparateur : elle y reste",
            apres.IndexOf("fm27-rg") == 11 && Place(apres, "fm27-rg") == 11);
        var vide = AutoRules.Move(avant, "fm27-rg", "", 12);
        Check("v243d : posée après la troisième colonne sans nom (place donnée par le jeu)",
            vide.IndexOf("fm27-rg") == 12 && Place(vide, "fm27-rg") == 12);
        // Le cas vu en jeu : NA, juste après la première colonne, tirée à gauche ; le jeu donne « » comme colonne de devant
        var debut = AutoRules.Move(avant, "fm27-na", "");
        Check("v243d : rien devant : tout à gauche, pas au bout du tableau",
            debut.IndexOf("fm27-na") == 0 && Place(debut, "fm27-na") == 0
            && AutoRules.Move(avant, "fm27-na", "", 0).IndexOf("fm27-na") == 0);
        // Vu en jeu aussi : « » donné alors que la colonne n'est pas tirée au début ; la place d'arrivée décide
        var milieu = AutoRules.Move(avant, "fm27-na", "", 5);
        Check("v243d : rien devant mais place d'arrivée donnée : la colonne va à cette place",
            milieu.IndexOf("fm27-na") == 5 && Place(milieu, "fm27-na") == 5 && AutoRules.Move(avant, "fm27-na", "", 99).IndexOf("fm27-na") == 13);
        Check("v243d : colonne de devant introuvable ou colonne absente : on ne bouge rien",
            AutoRules.Move(avant, "fm27-rg", "inconnue") == null && AutoRules.Move(avant, "inconnue", "age") == null);
        var gauche = AutoRules.Move(apres, "fm27-rg", "select");
        Check("v243d : ramenée à gauche : juste après la colonne donnée", gauche.IndexOf("fm27-rg") == 1 && Place(gauche, "fm27-rg") == 1);
        // Titres à l'écran : case 0-40, NA 40-100, RG 100-160, liste 160-190, infos 190-230, nom 230-430, poste 430-500
        var titres = new (string, float, float)[] { ("default-selection-column", 0, 40), ("fm27-na", 40, 60), ("fm27-rg", 100, 60),
            ("position-dropdown", 160, 30), ("inf-team", 190, 40), ("name", 230, 200), ("position", 430, 70) };
        Check("v243e : lâchée à droite d'un titre : après lui ; à droite de tout : au bout",
            AutoRules.Drop(titres, "fm27-na", 480) == ("position", 6) && AutoRules.Drop(titres, "fm27-na", 340) == ("name", 5)
            && AutoRules.Drop(titres, "fm27-na", 9999) == ("position", 6) && AutoRules.Drop(titres, "fm27-na", 140) == ("fm27-rg", 2));
        Check("v243e : lâchée tout à gauche : juste après la case de sélection, jamais avant",
            AutoRules.Drop(titres, "fm27-na", 5) == ("default-selection-column", 1)
            && AutoRules.Drop(titres, "name", -50) == ("default-selection-column", 1));
        // Les titres du jeu le 07/12 : NA 85-145, RG 145-345. Lâchée à 180 et 195, elle revenait à sa place
        var vus = new (string, float, float)[] { ("default-selection-column", 41, 44), ("fm27-na", 85, 60), ("fm27-rg", 145, 200), ("position-dropdown", 345, 140) };
        Check("v243f : il suffit d'entrer sur la colonne voisine pour passer de l'autre côté",
            AutoRules.Drop(vus, "fm27-na", 180) == ("fm27-rg", 2) && AutoRules.Drop(vus, "fm27-na", 195) == ("fm27-rg", 2)
            && AutoRules.Drop(vus, "fm27-na", 146) == ("fm27-rg", 2) && AutoRules.Drop(vus, "fm27-rg", 140) == ("default-selection-column", 1));
        Check("v243f : lâchée sur elle-même : elle reste ; vers la gauche : devant la colonne visée",
            AutoRules.Drop(vus, "fm27-na", 120) == ("default-selection-column", 1) && AutoRules.Drop(titres, "name", 120) == ("fm27-na", 2));
        var lache = AutoRules.Drop(titres, "fm27-na", 340);
        var posee = AutoRules.Move(titres.Select(e => e.Item1).ToList(), "fm27-na", lache.Devant, lache.Rang);
        Check("v243e : la vue obtenue met la colonne là où elle a été lâchée",
            posee.IndexOf("fm27-na") == 5 && posee[4] == "name" && posee[6] == "position");
        var gardees = new Dictionary<string, List<string>> { ["playertable"] = new() { "select", "", "name", "fm27-na", "Séparateur épais", "" }, ["Table"] = new() { "fm27-rg" } };
        var relues = AutoRules.ReadLayouts("﻿" + AutoRules.LayoutsText(gardees).Replace("\n", "\r\n"));
        Check("v243g : places des colonnes écrites puis relues à l'identique (colonnes sans nom comprises)",
            relues.Count == 2 && relues["playertable"].SequenceEqual(gardees["playertable"]) && relues["Table"].SequenceEqual(gardees["Table"]));
        Check("v243g : fichier absent, vide ou abîmé : aucune place, sans erreur",
            AutoRules.ReadLayouts(null).Count == 0 && AutoRules.ReadLayouts("n'importe quoi\n\t\nplayertable\t").Count == 0);
        Check("v243g : au lancement suivant, la colonne revient après la même colonne du jeu",
            AutoRules.PlaceFromLayout("fm27-na", new[] { "select", "", "name", "age" }, relues["playertable"]) == 3);
        Check("v243 : le même tableau est reconnu sans ses colonnes à nous, un autre non",
            AutoRules.SameColumns(jeu, avant, nos) && !AutoRules.SameColumns(new[] { "select", "name", "age" }, avant, nos)
            && !AutoRules.SameColumns(jeu.Take(11).Append("autre").ToArray(), avant, nos));
    }

    private static void VueEtConsole(string root)
    {
        Console.WriteLine("— vue tactique et fenêtre de BepInEx");
        string Source(string file) => File.ReadAllText(Path.Combine(root, "Explorer", file));
        Check("tactique : un interrupteur par endroit et par valeur",
            AutoRules.TacticSwitch(false, "note") == "terrain_note" && AutoRules.TacticSwitch(false, "rg") == "terrain_rang"
            && AutoRules.TacticSwitch(true, "note") == "remplacants_note" && AutoRules.TacticSwitch(true, "rg") == "remplacants_rang"
            && AutoRules.TacticSwitch(true, "mmax_p90") == "");
        var pitch = Source("PitchNotes.cs");
        Check("tactique : terrain et remplaçants lisent chacun les leurs, sans dépendre des colonnes",
            pitch.Contains("var (level, rank) = Compose(person, false);") && Source("SubNotes.cs").Contains("PitchNotes.Compose(person, true)")
            && pitch.Contains("ColonneSettings.Value(AutoRules.TacticSwitch(substitutes, field), \"1\") != \"0\"") && !pitch.Contains("ColumnSwitch"));
        Check("console : au lancement, seulement si demandé",
            AutoRules.ConsoleStep(null, true) == AutoRules.ConsoleMove.Hide && AutoRules.ConsoleStep(null, false) == AutoRules.ConsoleMove.None);
        Check("console : ensuite, seulement quand le réglage change",
            AutoRules.ConsoleStep(true, true) == AutoRules.ConsoleMove.None && AutoRules.ConsoleStep(false, false) == AutoRules.ConsoleMove.None
            && AutoRules.ConsoleStep(false, true) == AutoRules.ConsoleMove.Hide && AutoRules.ConsoleStep(true, false) == AutoRules.ConsoleMove.Show);
        var window = Source("ConsoleWindow.cs");
        Check("console : non affichée (BepInEx.cfg par BepInEx, fenêtre masquée), jamais fermée ni détachée",
            window.Contains("ColonneSettings.Value(\"console_arriere\", \"0\") == \"1\"")
            && window.Contains("ConsoleManager.ConfigConsoleEnabled.Value = !hide;") && window.Contains("Hide = 0, ShowInactive = 4")
            && window.Contains("ConsoleManager.ConsoleActive ? GetConsoleWindow()") && !window.Contains("DestroyWindow")
            && !window.Contains("FreeConsole") && !window.Contains("DetachConsole") && !window.Contains("PostMessage")
            && !window.Contains("SendMessage"));
        var plugin = Source("Plugin.cs");
        Check("console : suivie au chargement et en cours de jeu ; installation neuve : masquée, réglages créés avant",
            plugin.Split("ConsoleWindow.Tick();").Length == 3 && Source("Auto.cs").Contains("\nconsole_arriere=1")
            && plugin.IndexOf("NoteAuto.EnsureColumnConfig();") is var cree && cree >= 0 && cree < plugin.IndexOf("ConsoleWindow.Tick();")
            && new[] { "terrain_note=1", "terrain_rang=1", "remplacants_note=1", "remplacants_rang=1" }.All(k => Source("Auto.cs").Contains("\n" + k)));
    }

    private static int Main(string[] args)
    {
        string root = args[0], work = args[1];
        if (Directory.Exists(work)) throw new InvalidOperationException("le dossier de travail existe déjà : " + work);

        Console.WriteLine("— ajout automatique des colonnes");
        Attach("effectif : ajout", AutoRules.Attach.Add, "playertable", 3, Cols(38, "portrait-name", "position"));
        Attach("recherche avec d'autres identifiants de nom : ajout", AutoRules.Attach.Add, "table", 3, Cols(18, "name-playingtime"));
        Attach("tableau sans nom Unity : ajout", AutoRules.Attach.Add, "?", 3, Cols(8, "position"));
        Attach("l'ancien cas (liste encore vide) n'ajoute rien", AutoRules.Attach.Refuse, "playertable", 3);
        Attach("petit encart : refus", AutoRules.Attach.Refuse, "?", 3, Cols(7, "name"));
        Attach("prêts : refus", AutoRules.Attach.Refuse, "loan-list", 3, Cols(20, "name"));
        Attach("prêts en français : refus", AutoRules.Attach.Refuse, "tableau-prêts", 3, Cols(20, "name"));
        Attach("autre catalogue (staff, calendrier) : refus", AutoRules.Attach.Refuse, "table", 0, Cols(20, "name"));
        Attach("sans nom ni poste : refus", AutoRules.Attach.Refuse, "table", 3, Cols(20));
        Attach("nos trois déjà là : rien", AutoRules.Attach.Present, "playertable", 3, Cols(38, "name", Ours[0], Ours[1], Ours[2]));
        Attach("vue enregistrée avec une seule des nôtres : respectée", AutoRules.Attach.Present, "playertable", 3, Cols(38, "name", Ours[0]));

        Console.WriteLine("— déclenchement du calcul");
        DateTime monday = new(2026, 11, 9), tuesday = new(2026, 11, 10);
        const string mine = "2000000001/866", other = "2000000002/12", moved = "2000000001/900", jobless = "2000000001/";
        Due("jamais calculé", "premier calcul", null, "", tuesday, mine);
        Due("même jour, même carrière : rien", null, tuesday, mine, tuesday, mine);
        Due("trois jours plus tard, hors lundi : rien", null, tuesday, mine, tuesday.AddDays(3), mine);
        Due("lundi suivant", "nouvelle semaine", tuesday, mine, monday.AddDays(7), mine);
        Due("sept jours", "nouvelle semaine", tuesday, mine, tuesday.AddDays(7), mine);
        Due("autre carrière à trois jours, hors lundi", AutoRules.OtherCareer, tuesday, mine, tuesday.AddDays(3), other);
        Due("autre carrière à la même date", AutoRules.OtherCareer, tuesday, mine, tuesday, other);
        Due("changement de club", AutoRules.OtherCareer, tuesday, mine, tuesday.AddDays(1), moved);
        Due("sans club : rien", null, tuesday, mine, tuesday.AddDays(1), jobless);
        Due("sauvegarde plus ancienne", "date du jeu revenue en arrière", tuesday, mine, tuesday.AddDays(-2), mine);
        Due("état d'avant, sans carrière retenue : rien", null, tuesday, "", tuesday.AddDays(1), mine);
        Due("carrière illisible : les dates seules", null, tuesday, mine, tuesday.AddDays(1), "");
        Check("carrière sans entraîneur = illisible", AutoRules.Career("", "866") == "" && AutoRules.Career("5", "") == "5/");

        Console.WriteLine("— lecture par lots");
        Check("lot resté sans réponse (04/12, 190 joueurs) : relu", AutoRules.RetryBatch(11970, 0));
        Check("une seule valeur manquante : relu", AutoRules.RetryBatch(1, 1));
        Check("après deux relectures : on continue", !AutoRules.RetryBatch(11970, AutoRules.BatchRetries));
        Check("lot complet : pas de relecture", !AutoRules.RetryBatch(0, 0));
        Check("balayage de la base coupé pendant une simulation (04/12, 9915 valeurs) : relu", AutoRules.RetryBatch(9915, 0));
        Check("balayage : après trois lots muets malgré les relectures, on n'insiste plus", !AutoRules.RetryBatch(500, 0, AutoRules.StubbornLots) && AutoRules.RetryBatch(500, 0, AutoRules.StubbornLots - 1));
        string extraction = File.ReadAllText(Path.Combine(root, "Explorer", "Extract.cs"));
        Check("lecture F9 : le balayage passe par la règle de relecture, avec sa borne",
              extraction.Contains("AutoRules.RetryBatch(_opened - _answered, _tries, _phase.Scan ? _stubborn : 0)") &&
              extraction.Contains("if (_phase.Scan) _stubborn = missing > 0 ? _stubborn + 1 : 0;"));

        Console.WriteLine("— mesure des suivis");
        Sections.Frame(true);
        using (Sections.Measure("entraînement")) { }
        using (Sections.Measure("parcours des matchs", true)) System.Threading.Thread.Sleep(5);
        using (Sections.Measure("parcours des matchs", true)) { }
        Sections.Frame(false);
        var bilan = Sections.Frame(true);
        Check("parcours : nombre et durée moyenne", bilan.Contains("parcours des matchs ") && bilan.Contains("(2 fois, "), bilan);
        Check("suivi ordinaire : sans compte", bilan.Contains("entraînement 0") && !bilan.Split("entraînement")[1].Contains("fois"), bilan);
        Check("tout repart à zéro après le bilan", Sections.Frame(true) == " ; suivis (ms par image) : ");
        using (Sections.Measure("dont conseil")) System.Threading.Thread.Sleep(80);
        using (Sections.Measure("couleurs")) { }
        var lents = Sections.Slowest();
        Check("image longue : le suivi lent est nommé, pas les autres", lents.StartsWith("dont conseil ") && !lents.Contains("couleurs"), lents);
        Sections.Frame(false);
        Check("image suivante : rien de l'image précédente", Sections.Slowest() == "");
        Sections.Frame(true);
        Check("silence attendu 2 puis 6 puis 10 s", AutoRules.BatchSilence(0) == 2 && AutoRules.BatchSilence(1) == 6 && AutoRules.BatchSilence(2) == 10);

        Console.WriteLine("— pastilles de l'aperçu");
        var s = new PreviewSettle();
        Check("première position : cachées", !s.Update(128, 93, 0.00) && !s.Shown);
        bool early = false;
        for (double t = 0.016; t < 0.2; t += 0.016) early |= s.Update(128, 93, t);
        Check("position provisoire (93) tenue 0,2 s : jamais montrée", !early);
        Check("le drapeau descend à 105 : toujours cachées", !s.Update(128, 105, 0.2) && s.Y == 105);
        double shownAt = -1;
        for (double t = 0.216; t < 1.0 && shownAt < 0; t += 0.016) if (s.Update(128, 105, t)) shownAt = t;
        Check("montrées à 105 après 0,3 s immobile", shownAt >= 0.2 + PreviewSettle.HoldSeconds && shownAt < 0.2 + PreviewSettle.HoldSeconds + 0.05, shownAt.ToString("0.000"));
        Check("restent affichées sur place, tremblement d'un pixel compris", s.Update(128.5f, 105.5f, 2.0) && s.Shown);
        Check("déplacement après affichage : recachées jusqu'à la nouvelle place", !s.Update(128, 120, 2.1) && !s.Shown);
        s.Reset();
        Check("images longues : il faut aussi trois images", !s.Update(1, 1, 0) && !s.Update(1, 1, 1) && !s.Update(1, 1, 2) && s.Update(1, 1, 3));
        Check("position illisible : tout recommence", !s.Update(float.NaN, 1, 4) && !s.Seen && !s.Update(1, 1, 5));

        Check("popup d'aperçu (805) : pastilles", PreviewSettle.IsPreviewHost(805));
        Check("en-tête de la fiche (1200) : pas de petites pastilles", !PreviewSettle.IsPreviewHost(1200));
        Check("hôte sans taille ou illisible : rien", !PreviewSettle.IsPreviewHost(0) && !PreviewSettle.IsPreviewHost(float.NaN));
        Check("v238 : en-tête de fiche découpé par un skin : pas de petites pastilles",
            PreviewSettle.InProfileHeader(new[] { "", "", "UIPickerEnteteTuile-v45", "report-player-full-header-max-body" }) &&
            PreviewSettle.InProfileHeader(new[] { "binding_expect", null, "PlayerReportHeaderSetter" }));
        Check("v238 : popup d'aperçu : pastilles gardées",
            !PreviewSettle.InProfileHeader(new[] { "PlayerReportHeaderTooltip", "PlayerReportHeaderSetter" }) &&
            !PreviewSettle.InProfileHeader(new[] { "", "GridLayoutElementContent", null }) &&
            !PreviewSettle.InProfileHeader(new string[0]));

        Console.WriteLine("— protection d'un fichier MT");
        foreach (var schema in new[] { "mt-v1", MtMetadata.CurrentSchema, "mt-v2-thresholds" })
            Check("métadonnées protégées " + schema, AutoRules.IsMtMeta("{\"schema\":\"" + schema + "\"}"));
        Check("autre fichier non protégé", !AutoRules.IsMtMeta("{}") && !AutoRules.IsMtMeta("") && !AutoRules.IsMtMeta(null));

        Console.WriteLine("— installation neuve");
        var source = File.ReadAllText(Path.Combine(root, "Explorer", "Auto.cs"));
        var notes = Settings(Constant(source, "DefaultConfig"));
        Check("calcul en jeu affiché et automatique", notes["calcul_jeu"][0] == "2" && notes["auto"][0] == "1");
        Check("F11 active, touches de développement coupées", notes["touche_f11"][0] == "1" && notes["touches_dev"][0] == "0");
        var columns = Constant(source, "DefaultColumns");
        var c = Settings(columns);
        Check("trois colonnes MT, MMAX, RG", c["colonne"].Count == 3 && c["colonne"].Select(v => v.Split('|')[0]).SequenceEqual(Ours));
        Check("colonnes actives, ajout automatique, vue NA, moteur v1 (HG22 du 05/12), gardiens FM Match Lab",
            c["actif"][0] == "1" && c["ajout_auto"][0] == "1" && c["note_mode"][0] == "na" && c["mt_engine"][0] == "v1"
            && c["gk_profile"][0] == "matchlab");
        Check("aucune fonction d'entraînement activée", !c.Keys.Any(k => k.StartsWith("phase10")));

        // Premier calcul sur un dossier qui ne contient que le réglage des colonnes
        Directory.CreateDirectory(work);
        var configPath = Path.Combine(work, "fm27explorer_colonne.txt");
        File.WriteAllText(configPath, columns);
        File.SetLastWriteTimeUtc(configPath, DateTime.UtcNow.AddHours(-1));
        var before = File.GetLastWriteTimeUtc(configPath);
        var lines = Enumerable.Range(1, 2000).Select(i => new NotesPublish.Line(i, 30 + i % 60, i % 10 == 0 ? null : 40 + i % 55, i % 6, 30 + i % 60)).ToList();
        NotesPublish.Publish(work, lines, true, DateTime.UtcNow);
        var repo = MtRepository.Load(Path.Combine(work, "fm27_notes.tsv"), Path.Combine(work, "fm27_notes.meta.json"));
        Check("premier calcul sans aucune note existante", repo.ValuesValid && repo.ColorValid && repo.PlayerCount == lines.Count, $"{repo.PlayerCount} joueurs {repo.Diagnostic}");
        Check("réglage des colonnes redaté (le jeu recharge)", File.GetLastWriteTimeUtc(configPath) > before && File.ReadAllText(configPath) == columns);
        Check("le fichier produit est ensuite protégé de l'ancien calcul", AutoRules.IsMtMeta(File.ReadAllText(Path.Combine(work, "fm27_notes.meta.json"))));

        // v221 : un programme tient le fichier des notes sans permettre son remplacement
        var notesPath = Path.Combine(work, "fm27_notes.tsv");
        var held = new FileStream(notesPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        File.WriteAllText(notesPath + ".essai", "x");
        bool refused = false;
        try { File.Move(notesPath + ".essai", notesPath, true); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { refused = true; }
        var release = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(200); held.Dispose(); });
        release.Start();
        var second = lines.Take(1500).ToList();
        string published = "";
        try { NotesPublish.Publish(work, second, true, DateTime.UtcNow); }
        catch (Exception e) { published = e.GetType().Name; }
        release.Join();
        repo = MtRepository.Load(notesPath, Path.Combine(work, "fm27_notes.meta.json"));
        Check("fichier tenu un court instant : remplacement refusé d'abord, publication réussie ensuite",
              refused && published == "" && repo.ColorValid && repo.PlayerCount == second.Count, $"{refused} {published} {repo.PlayerCount} {repo.Diagnostic}");
        using (new FileStream(notesPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            repo = MtRepository.Load(notesPath, Path.Combine(work, "fm27_notes.meta.json"));
            Check("fichier des notes pris : dit illisible, pas absent", repo.Unreadable && !repo.ValuesValid, repo.Diagnostic);
        }
        Check("fichier des notes absent : dit absent", !MtRepository.Load(notesPath + ".absent", "").Unreadable);

        Speed(work);
        Fine(work);
        Columns(root, work);
        Refresh(root);
        Weeks(root, work);
        Reads(root);
        Options(root);
        Partage(root, work);
        Tactics(root);
        Publication(root);
        SeancesJeunes(root);
        AutrePartie(work);
        AttributsMasques();
        PotIndisponible();
        EffectifQuotidien(work);
        SuiviJoueurs(work);
        PostesEtRg(work);   // v254d
        CalendrierPhasesEssais();
        Check("v241e : fichiers de prépa : les noms de la fenêtre sont ceux du module ; absents nommés",
            CalendarPhases.PrepaRoles[0][0] == Phase10Rules.PackPreSeason1 && CalendarPhases.PrepaRoles[0][1] == Phase10Rules.PreSeason1
            && CalendarPhases.PrepaRoles[1][0] == Phase10Rules.PackPreSeason2 && CalendarPhases.PrepaRoles[1][1] == Phase10Rules.PreSeason2
            && CalendarPhases.PrepaRoles[2][0] == Phase10Rules.PackPreSeason36 && CalendarPhases.PrepaRoles[2][1] == Phase10Rules.PreSeason36
            && CalendarPhases.MissingPrepa(n => false).Count == 3 && CalendarPhases.MissingPrepa(n => true).Count == 0
            && CalendarPhases.MissingPrepa(n => n == Phase10Rules.PreSeason1 || n == Phase10Rules.PackPreSeason36).Count == 1
            && CalendarPhases.MissingPrepa(n => n == Phase10Rules.PreSeason1 || n == Phase10Rules.PackPreSeason36)[0].Contains("SEM 2"));
        {
            var vue = new[] { "name", "position", "fm27-a", "condition", "fm27-b", "age", "club", "ca" };
            var actuel = new[] { "name", "position", "condition", "age", "club", "ca" };
            Check("v241c : place retenue : une colonne déplacée revient juste après celle qui la précédait",
                AutoRules.PlaceFromLayout("fm27-b", actuel, vue) == 3 && AutoRules.PlaceFromLayout("fm27-a", actuel, vue) == 2
                && AutoRules.PlaceFromLayout("fm27-b", new[] { "name", "age" }, vue) == 1);
            Check("v241c : place retenue : sans précédente, avant la suivante ; sans souvenir, -1",
                AutoRules.PlaceFromLayout("fm27-a", new[] { "club", "ca" }, new[] { "fm27-a", "club", "ca" }) == 0
                && AutoRules.PlaceFromLayout("fm27-a", actuel, new[] { "x", "fm27-a" }) == -1
                && AutoRules.PlaceFromLayout("inconnue", actuel, vue) == -1 && AutoRules.PlaceFromLayout("fm27-a", actuel, null) == -1);
            Check("v241c : place retenue : une vue sans nos colonnes ou trop petite n'est pas gardée",
                AutoRules.WorthRemembering(vue, new[] { "fm27-a" }) && !AutoRules.WorthRemembering(actuel, new[] { "fm27-a" })
                && !AutoRules.WorthRemembering(new[] { "fm27-a", "name" }, new[] { "fm27-a" }) && !AutoRules.WorthRemembering(null, new[] { "fm27-a" }));
        }
        Check("v241c : style d'une phase : Dev Meta ajoute « DEV », Belle fiche le retire, seulement si l'autre fichier existe",
            Phase10Rules.RestyleFile("19 - Sam - Sam.fmf", "fulldev", n => n == "DEV 19 - Sam - Sam.fmf") == "DEV 19 - Sam - Sam.fmf"
            && Phase10Rules.RestyleFile("DEV 19 - Sam - Sam.fmf", "efficacite", n => n == "19 - Sam - Sam.fmf") == "19 - Sam - Sam.fmf"
            && Phase10Rules.RestyleFile("19 - Sam - Sam.fmf", "fulldev", n => false) == "19 - Sam - Sam.fmf"
            && Phase10Rules.RestyleFile("DEV 19 - Sam - Sam.fmf", "fulldev", n => true) == "DEV 19 - Sam - Sam.fmf"
            && Phase10Rules.RestyleFile("19 - Sam - Sam.fmf", "", n => true) == "19 - Sam - Sam.fmf"
            && Phase10Rules.RestyleFile("", "fulldev", n => true) == "");
        var styled = CalendarPhases.Parse(new[]
        {
            "phase=*|1|2026-07-01|2026-07-12|matches|fulldev", "phase=*|1|2026-07-13|2026-07-19|matches|efficacite", "phase=*|1|2026-07-20|2026-07-26|matches",
            "phase=*|2|2026-07-01|2026-07-12|physical|fulldev", "phase=*|2|2026-07-13|2026-07-19|matches|autre", "phase=*|2|2026-07-20|2026-07-26|matches|fulldev|en trop",
        });
        Check("v241c : calendrier : style lu et écrit ; refusé sur un programme fixe, inconnu, ou avec trop de champs",
            styled.Phases.Count == 3 && styled.Refused.Count == 3 && styled.Phases[0].Style == "fulldev" && styled.Phases[1].Style == "efficacite" && styled.Phases[2].Style == ""
            && CalendarPhases.Format(styled.Phases[0]) == "phase=*|1|2026-07-01|2026-07-12|matches|fulldev" && CalendarPhases.Format(styled.Phases[2]) == "phase=*|1|2026-07-20|2026-07-26|matches"
            && styled.Refused[0].Contains("semaines de match") && styled.Refused[1].Contains("style inconnu") && styled.Refused[2].Contains("cinq ou six"));
        Check("v240 : séances inconnues : un libellé simple est noté, rencontres et données encodées non",
            Phase10Rules.UnknownSessionLine(new[] { "Tir", "Gym" }) == "Tir / Gym" && Phase10Rules.UnknownSessionLine(new[] { "Paris SG v Lyon" }) == null
            && Phase10Rules.UnknownSessionLine(new[] { "abc", new string('A', 20) + new string('b', 20) + "9" }) == null
            && Phase10Rules.UnknownSessionLine(new[] { new string('x', 81) }) == null && Phase10Rules.UnknownSessionLine(new string[0]) == null);
        Journaux(root, work);
        NotesGardees(root, work);
        Gels(root);
        Remplacants(root);
        VueEtConsole(root);
        VacancesParTouches();
        DeplacementDeColonnes();
        RelectureApresNouvelleCarriere(root);


        DossierDuJeu();
        Training();

        Console.WriteLine($"SUMMARY pass={_pass} fail={_fail}");
        return _fail == 0 ? 0 : 1;
    }
}
