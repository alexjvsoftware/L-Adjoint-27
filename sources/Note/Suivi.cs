// v252 : suivi des joueurs, par carrière (décision du 20/12/2026).
// À chaque calcul complet réussi :
//  - relevé : une fois par mois de jeu, la NA de tous les joueurs du monde (fm27_suivi\<carrière>\releves\AAAA-MM-JJ.tsv.gz) ;
//    c'est aussi la matière du bilan de fin de saison du POT, fait à part (rien n'est corrigé tout seul) ;
//  - quatre rapports pour le club, lus par la fenêtre de réglages :
//    arrivees.tsv (nouveaux joueurs du club, classés par POT), postes.tsv (POSTE+ : poste où un joueur vaut plus),
//    force.tsv (FORCE : équipes de chaque championnat du club classées par leur meilleur onze),
//    progression.tsv (PROG : NA gagnée ou perdue, comparée aux joueurs du monde de même âge et même écart PA - CA).
// Aucune dépendance au jeu : tout ce qui suit est vérifié par ReglesHarness.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace FM27Note;

// Un joueur lu par le calcul complet. Na10 / Pot10 en dixièmes sur 20 (141 = 14,1). PostesNa10 et PostesMaitrise :
// une case par poste de MtEngine.FieldPositions, null pour un gardien.
internal sealed record SuiviJoueur(string Uid, string Nom, int Age, bool Gk, int Ca, int Pa, int Na10, int? Pot10,
                                   string Equipe, string Pool, int? Minutes, string Poste, int[] PostesNa10, int[] PostesMaitrise);

// Ligne d'un relevé
internal readonly record struct Releve(string Uid, int Age, bool Gk, int Ca, int Pa, int Na10, int? Pot10, string Equipe, int? Minutes);

internal static class Suivi
{
    public const string Folder = "fm27_suivi";
    public const string Schema = "suivi-v1";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Dossier d'une carrière (« 1234567890/123 » -> « 1234567890_123 ») ; null si la carrière est inconnue
    public static string CareerFolder(string config, string career)
    {
        if (string.IsNullOrWhiteSpace(career)) return null;
        var key = new string(career.Trim().Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        return Path.Combine(config, Folder, key);
    }

    // ---- Relevés -----------------------------------------------------------------------------------------------
    public const string ReleveHeader = "uid\tage\tgardien\tca\tpa\tna10\tpot10\tequipe\tminutes";

    // Un relevé par mois de jeu : aucun relevé du même mois
    public static bool ReleveDue(DateTime date, IEnumerable<DateTime> existing) =>
        !existing.Any(d => d.Year == date.Year && d.Month == date.Month);

    public static List<DateTime> ReleveDates(string careerFolder)
    {
        var dir = Path.Combine(careerFolder, "releves");
        var dates = new List<DateTime>();
        if (!Directory.Exists(dir)) return dates;
        foreach (var f in Directory.GetFiles(dir, "*.tsv.gz"))
            if (DateTime.TryParseExact(Path.GetFileName(f).Replace(".tsv.gz", ""), "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) dates.Add(d);
        dates.Sort();
        return dates;
    }

    public static string RelevePath(string careerFolder, DateTime date) =>
        Path.Combine(careerFolder, "releves", date.ToString("yyyy-MM-dd", Inv) + ".tsv.gz");

    public static void WriteReleve(string path, IEnumerable<SuiviJoueur> players)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + ".tmp";
        using (var file = File.Create(tmp))
        using (var gz = new GZipStream(file, CompressionLevel.Optimal))
        using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
        {
            w.Write(ReleveHeader + "\n");
            foreach (var p in players)
                w.Write(string.Join("\t", p.Uid, p.Age.ToString(Inv), p.Gk ? "1" : "0", p.Ca.ToString(Inv), p.Pa.ToString(Inv),
                                    p.Na10.ToString(Inv), p.Pot10?.ToString(Inv) ?? "", p.Equipe ?? "", p.Minutes?.ToString(Inv) ?? "") + "\n");
        }
        File.Move(tmp, path, true);
    }

    // null : fichier absent ou d'un autre format
    public static Dictionary<string, Releve> ReadReleve(string path)
    {
        if (!File.Exists(path)) return null;
        using var file = File.OpenRead(path);
        using var gz = new GZipStream(file, CompressionMode.Decompress);
        using var r = new StreamReader(gz, Encoding.UTF8);
        if (r.ReadLine() != ReleveHeader) return null;
        var map = new Dictionary<string, Releve>(StringComparer.Ordinal);
        for (var line = r.ReadLine(); line != null; line = r.ReadLine())
        {
            var c = line.Split('\t');
            if (c.Length != 9 || !Int(c[1], out var age) || !Int(c[3], out var ca) || !Int(c[4], out var pa) || !Int(c[5], out var na)) continue;
            map[c[0]] = new Releve(c[0], age, c[2] == "1", ca, pa, na, Int(c[6], out var pot) ? pot : null, c[7], Int(c[8], out var m) ? m : null);
        }
        return map;
    }

    private static bool Int(string s, out int v) => int.TryParse(s, NumberStyles.Integer, Inv, out v);

    // ---- Arrivées ----------------------------------------------------------------------------------------------
    // club.tsv : joueurs déjà vus au club, avec la date de première présence (« - » : déjà là au début du suivi)
    public const string Known = "-";

    public static Dictionary<string, string> ReadClub(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return map;
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8).Skip(1))
        {
            var c = line.Split('\t');
            if (c.Length >= 2 && c[0].Length > 0) map[c[0]] = c[1];
        }
        return map;
    }

    // Met à jour la liste des joueurs vus au club ; rend vrai si elle a changé
    public static bool UpdateClub(Dictionary<string, string> known, IEnumerable<SuiviJoueur> club, DateTime date)
    {
        bool start = known.Count == 0, changed = false;
        foreach (var p in club)
            if (!known.ContainsKey(p.Uid)) { known[p.Uid] = start ? Known : date.ToString("yyyy-MM-dd", Inv); changed = true; }
        return changed;
    }

    public static void WriteClub(string path, Dictionary<string, string> known) =>
        WriteText(path, "uid\tpremier\n" + string.Concat(known.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "\t" + k.Value + "\n")));

    // Joueurs du club arrivés depuis le début du suivi, les plus récents d'abord, puis par POT.
    // Promotion de jeunes : au moins PromotionSize joueurs de 17 ans ou moins arrivés le même jour.
    public const int PromotionSize = 4, PromotionAge = 17;

    public sealed record Arrivee(SuiviJoueur Joueur, string Date, bool Promotion);

    public static List<Arrivee> Arrivals(IEnumerable<SuiviJoueur> club, Dictionary<string, string> known)
    {
        var list = club.Where(p => known.TryGetValue(p.Uid, out var d) && d != Known).Select(p => (p, d: known[p.Uid])).ToList();
        var young = list.Where(x => x.p.Age <= PromotionAge).GroupBy(x => x.d).ToDictionary(g => g.Key, g => g.Count());
        return list.OrderByDescending(x => x.d, StringComparer.Ordinal).ThenByDescending(x => x.p.Pot10 ?? x.p.Na10).ThenByDescending(x => x.p.Na10)
            .Select(x => new Arrivee(x.p, x.d, x.p.Age <= PromotionAge && young.TryGetValue(x.d, out var n) && n >= PromotionSize)).ToList();
    }

    // ---- POSTE+ ------------------------------------------------------------------------------------------------
    public const int MinimumGain10 = 3;   // 0,3 sur 20

    public sealed record PosteMieux(SuiviJoueur Joueur, string Poste, int Na10, int Gain10, int Maitrise);

    // Joueurs de champ du club qui valent au moins 0,3 de plus à un autre poste que le leur ; plus gros gain d'abord
    public static List<PosteMieux> BetterPositions(IEnumerable<SuiviJoueur> club)
    {
        var list = new List<PosteMieux>();
        foreach (var p in club)
        {
            if (p.Gk || p.PostesNa10 == null) continue;
            int best = -1;
            for (int i = 0; i < p.PostesNa10.Length; i++)
                if (MtEngine.FieldPositions[i] != p.Poste && (best < 0 || p.PostesNa10[i] > p.PostesNa10[best])) best = i;
            if (best < 0 || p.PostesNa10[best] - p.Na10 < MinimumGain10) continue;
            list.Add(new PosteMieux(p, MtEngine.FieldPositions[best], p.PostesNa10[best], p.PostesNa10[best] - p.Na10, p.PostesMaitrise[best]));
        }
        return list.OrderByDescending(x => x.Gain10).ThenByDescending(x => x.Na10).ToList();
    }

    // ---- FORCE -------------------------------------------------------------------------------------------------
    // Onze en 4-3-3 : postes acceptés par place (le premier de chaque liste est le poste naturel de la place)
    public static readonly (string Place, string[] Postes)[] Onze =
    {
        ("GB", new[] { "GK" }), ("DD", new[] { "FB", "WB" }), ("DC", new[] { "CB" }), ("DC", new[] { "CB" }), ("DG", new[] { "FB", "WB" }),
        ("MDC", new[] { "DM", "CM" }), ("MC", new[] { "CM", "DM", "AM" }), ("MC", new[] { "CM", "AM", "DM" }),
        ("AD", new[] { "WG", "WM", "AM" }), ("AG", new[] { "WG", "WM", "AM" }), ("BU", new[] { "ST" }),
    };

    // Valeur d'un joueur à une place (dixièmes) ; -1 s'il ne peut pas la tenir.
    // v254d : chosen : joueur du club placé à un autre poste dans la fenêtre (note au poste choisi demandée) : il ne tient
    // que les places de ce poste, à sa NA à ce poste.
    private static int Value(SuiviJoueur p, string[] postes, IReadOnlyDictionary<string, string> chosen = null)
    {
        if (postes[0] == "GK") return p.Gk ? p.Na10 : -1;
        if (p.Gk || p.PostesNa10 == null) return -1;
        if (chosen != null && chosen.TryGetValue(p.Uid ?? "", out var choisi))
        {
            int c = Array.IndexOf(MtEngine.FieldPositions, choisi);
            return c >= 0 && Array.IndexOf(postes, choisi) >= 0 ? p.PostesNa10[c] : -1;
        }
        int best = -1;
        foreach (var poste in postes)
        {
            int i = Array.IndexOf(MtEngine.FieldPositions, poste);
            if (i >= 0) best = Math.Max(best, p.PostesNa10[i]);
        }
        return best;
    }

    // Meilleur onze, choisi place par place : la meilleure valeur restante d'abord. Rend la valeur de chaque place
    // (-1 si personne ne peut la tenir) et les joueurs retenus.
    public static (int[] Values, List<SuiviJoueur> Players) BestEleven(IReadOnlyList<SuiviJoueur> squad, ISet<string> excluded = null,
                                                                       IReadOnlyDictionary<string, string> moved = null)
    {
        var values = Enumerable.Repeat(-1, Onze.Length).ToArray();
        var chosen = new SuiviJoueur[Onze.Length];
        var pairs = new List<(int Value, int Place, int Player)>();
        for (int j = 0; j < squad.Count; j++)
        {
            if (excluded != null && excluded.Contains(squad[j].Uid)) continue;
            for (int s = 0; s < Onze.Length; s++)
            {
                int v = Value(squad[j], Onze[s].Postes, moved);
                if (v > 0) pairs.Add((v, s, j));
            }
        }
        var used = new HashSet<int>();
        foreach (var (v, s, j) in pairs.OrderByDescending(x => x.Value).ThenBy(x => x.Place).ThenBy(x => squad[x.Player].Uid, StringComparer.Ordinal))
        {
            if (values[s] >= 0 || used.Contains(j)) continue;
            values[s] = v;
            chosen[s] = squad[j];
            used.Add(j);
        }
        return (values, chosen.Where(c => c != null).ToList());
    }

    public sealed record Force(string Pool, string Equipe, int Rang, int Equipes, double Onze, double Profondeur, double Age, int Places, bool Club);

    // Toutes les équipes du championnat de chaque équipe du club, classées par la moyenne de leur meilleur onze.
    // Profondeur : moyenne du meilleur onze fait avec les joueurs restants. Places : places tenues (11 au mieux).
    public static List<Force> Strength(IEnumerable<SuiviJoueur> all, ISet<string> clubTeams, IReadOnlyDictionary<string, string> chosen = null)
    {
        var byTeam = all.Where(p => !string.IsNullOrEmpty(p.Equipe)).GroupBy(p => p.Equipe, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        // Championnat d'une équipe : celui de la plupart de ses joueurs
        string PoolOf(List<SuiviJoueur> l) => l.Where(p => !string.IsNullOrEmpty(p.Pool)).GroupBy(p => p.Pool, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault() ?? "";
        var poolOfTeam = byTeam.ToDictionary(t => t.Key, t => PoolOf(t.Value), StringComparer.Ordinal);
        var pools = clubTeams.Where(poolOfTeam.ContainsKey).Select(t => poolOfTeam[t]).Where(p => p.Length > 0).Distinct().ToList();
        var result = new List<Force>();
        foreach (var pool in pools)
        {
            var rows = new List<(string Team, double Onze, double Prof, double Age, int Places)>();
            foreach (var team in poolOfTeam.Where(t => t.Value == pool).Select(t => t.Key))
            {
                var squad = byTeam[team];
                var (v1, xi) = BestEleven(squad, null, chosen);
                var (v2, _) = BestEleven(squad, new HashSet<string>(xi.Select(p => p.Uid), StringComparer.Ordinal), chosen);
                double Mean(int[] v) => v.Sum(x => Math.Max(0, x)) / (double)v.Length / 10.0;
                rows.Add((team, Mean(v1), Mean(v2), xi.Count == 0 ? 0 : xi.Average(p => p.Age), v1.Count(x => x >= 0)));
            }
            var ordered = rows.OrderByDescending(r => r.Onze).ThenByDescending(r => r.Prof).ThenBy(r => r.Team, StringComparer.Ordinal).ToList();
            for (int i = 0; i < ordered.Count; i++)
                result.Add(new Force(pool, ordered[i].Team, i + 1, ordered.Count, Math.Round(ordered[i].Onze, 2), Math.Round(ordered[i].Prof, 2),
                                     Math.Round(ordered[i].Age, 1), ordered[i].Places, clubTeams.Contains(ordered[i].Team)));
        }
        return result;
    }

    // ---- PROG --------------------------------------------------------------------------------------------------
    // Périodes : 1 mois, 3 mois, depuis le début de la saison (1er juillet), depuis l'arrivée au club
    public static readonly string[] Periods = { "mois", "trimestre", "saison", "arrivee" };
    public const int MinimumDays = 14, MinimumGroup = 30;
    public const char Ahead = '+', Normal = '=', Behind = '-', Unknown = '?';

    // Relevé de comparaison pour une période, ou null. dates : relevés existants (triés).
    public static DateTime? ReferenceDate(string period, DateTime now, IReadOnlyList<DateTime> dates, DateTime? arrival = null)
    {
        var past = dates.Where(d => (now - d).TotalDays >= MinimumDays).ToList();
        if (past.Count == 0) return null;
        DateTime? Closest(DateTime target, int minDays, int maxDays)
        {
            var ok = past.Where(d => (now - d).TotalDays >= minDays && (now - d).TotalDays <= maxDays).ToList();
            return ok.Count == 0 ? null : ok.OrderBy(d => Math.Abs((d - target).TotalDays)).ThenBy(d => d).First();
        }
        switch (period)
        {
            case "mois": return Closest(now.AddDays(-30), 21, 45);
            case "trimestre": return Closest(now.AddDays(-91), 60, 130);
            case "saison":
                var start = new DateTime(now.Month >= 7 ? now.Year : now.Year - 1, 7, 1);
                var s = past.Where(d => d >= start).ToList();
                return s.Count == 0 ? null : s.Min();
            case "arrivee":
                if (arrival == null) return past.Min();
                var a = past.Where(d => d >= arrival.Value).ToList();
                return a.Count == 0 ? null : a.Min();
        }
        return null;
    }

    public static int GapBand(int gap) => gap <= 5 ? 0 : gap <= 11 ? 1 : gap <= 20 ? 2 : gap <= 35 ? 3 : gap <= 60 ? 4 : 5;

    // Progressions du monde entre un relevé et maintenant, par âge et écart PA - CA au relevé (gains triés)
    public static Dictionary<(int Age, int Band), List<int>> WorldGains(Dictionary<string, Releve> then, IEnumerable<SuiviJoueur> now)
    {
        var groups = new Dictionary<(int, int), List<int>>();
        foreach (var p in now)
        {
            if (!then.TryGetValue(p.Uid, out var r) || r.Gk != p.Gk) continue;
            var key = (r.Age, GapBand(r.Pa - r.Ca));
            if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<int>();
            l.Add(p.Na10 - r.Na10);
        }
        foreach (var l in groups.Values) l.Sort();
        return groups;
    }

    // Tendance : dans le quart du haut de son groupe (même âge, même écart PA - CA au relevé) : en avance ; quart du bas :
    // en retard ; sinon normal. Groupe trop petit : l'âge seul ; encore trop petit : inconnu.
    public static char Trend(int gain10, Releve then, Dictionary<(int Age, int Band), List<int>> world)
    {
        var group = world.TryGetValue((then.Age, GapBand(then.Pa - then.Ca)), out var g) && g.Count >= MinimumGroup ? g
                  : world.Where(k => k.Key.Age == then.Age).SelectMany(k => k.Value).OrderBy(x => x).ToList();
        if (group.Count < MinimumGroup) return Unknown;
        int below = 0, above = 0;
        foreach (var x in group) { if (x < gain10) below++; else if (x > gain10) above++; }
        double low = below / (double)group.Count, high = above / (double)group.Count;
        return high <= 0.25 ? Ahead : low <= 0.25 ? Behind : Normal;
    }

    public sealed record Progres(SuiviJoueur Joueur, string Periode, string Depuis, int? Gain10, char Tendance);

    // ---- Écriture des rapports ---------------------------------------------------------------------------------
    // careerFolder : dossier de la carrière ; date : date du jeu ; clubTeams : références des équipes du club ;
    // names : référence d'équipe -> nom (absent : « équipe n° … »). Rend un résumé pour le journal.
    // v254d : chosen : joueurs du club classés au poste choisi dans la fenêtre (null : réglage « note au poste choisi » coupé)
    public static string Write(string careerFolder, DateTime date, IReadOnlyList<SuiviJoueur> all, ISet<string> clubTeams,
                               IReadOnlyDictionary<string, string> names, Func<string, Dictionary<string, Releve>> readReleve = null,
                               IReadOnlyDictionary<string, string> chosen = null)
    {
        readReleve ??= ReadReleve;
        Directory.CreateDirectory(careerFolder);
        string Name(string team) => names != null && names.TryGetValue(team ?? "", out var n) && !string.IsNullOrWhiteSpace(n) ? n.Trim() : "équipe n° " + team;
        var head = $"# {Schema}\tdate={date:yyyy-MM-dd}\n";
        var club = all.Where(p => clubTeams.Contains(p.Equipe ?? "")).ToList();

        // Relevé du mois (avant les rapports : il ne sert pas de point de comparaison le jour même)
        var dates = ReleveDates(careerFolder);
        bool releve = ReleveDue(date, dates);
        if (releve) WriteReleve(RelevePath(careerFolder, date), all);

        // Arrivées
        var clubPath = Path.Combine(careerFolder, "club.tsv");
        var known = ReadClub(clubPath);
        if (UpdateClub(known, club, date)) WriteClub(clubPath, known);
        var arrivals = Arrivals(club, known);
        WriteText(Path.Combine(careerFolder, "arrivees.tsv"), head + "date\tpromotion\tuid\tnom\tequipe\tage\tna10\tpot10\tposte\n" + string.Concat(arrivals.Select(a =>
            $"{a.Date}\t{(a.Promotion ? 1 : 0)}\t{a.Joueur.Uid}\t{Clean(a.Joueur.Nom)}\t{Clean(Name(a.Joueur.Equipe))}\t{a.Joueur.Age}\t{a.Joueur.Na10}\t{a.Joueur.Pot10?.ToString(Inv)}\t{a.Joueur.Poste}\n")));

        // POSTE+
        var better = BetterPositions(club);
        WriteText(Path.Combine(careerFolder, "postes.tsv"), head + "uid\tnom\tequipe\tage\tposte\tna10\tmeilleur\tna10_meilleur\tgain10\tmaitrise\n" + string.Concat(better.Select(b =>
            $"{b.Joueur.Uid}\t{Clean(b.Joueur.Nom)}\t{Clean(Name(b.Joueur.Equipe))}\t{b.Joueur.Age}\t{b.Joueur.Poste}\t{b.Joueur.Na10}\t{b.Poste}\t{b.Na10}\t{b.Gain10}\t{b.Maitrise}\n")));

        // FORCE
        var force = Strength(all, clubTeams, chosen);
        var poolName = force.Where(f => f.Club).GroupBy(f => f.Pool).ToDictionary(g => g.Key, g => Name(g.OrderBy(f => f.Equipe, StringComparer.Ordinal).First().Equipe));
        WriteText(Path.Combine(careerFolder, "force.tsv"), head + "championnat\trang\tequipes\tequipe\tonze\tprofondeur\tage\tplaces\tclub\n" + string.Concat(force.Select(f =>
            $"{Clean(poolName[f.Pool])}\t{f.Rang}\t{f.Equipes}\t{Clean(Name(f.Equipe))}\t{f.Onze.ToString("0.00", Inv)}\t{f.Profondeur.ToString("0.00", Inv)}\t{f.Age.ToString("0.0", Inv)}\t{f.Places}\t{(f.Club ? 1 : 0)}\n")));

        // v254d : joueurs du club, pour la fenêtre de réglages (onglet « Seuils RG » : choix d'un autre poste). NA et maîtrise
        // à chaque poste de champ, dans l'ordre de MtEngine.FieldPositions ; vides pour un gardien.
        string List(int[] v) => v == null ? "" : string.Join(",", v.Select(x => x.ToString(Inv)));
        WriteText(Path.Combine(careerFolder, ClubPlayersFile), head + ClubPlayersHeader + "\n" + string.Concat(
            club.OrderBy(p => Name(p.Equipe), StringComparer.Ordinal).ThenByDescending(p => p.Na10).ThenBy(p => p.Uid, StringComparer.Ordinal).Select(p =>
                $"{p.Uid}\t{Clean(p.Nom)}\t{Clean(Name(p.Equipe))}\t{p.Age}\t{(p.Gk ? 1 : 0)}\t{p.Poste}\t{p.Na10}\t{List(p.PostesNa10)}\t{List(p.PostesMaitrise)}\n")));

        // PROG
        var past = dates.Where(d => d < date).ToList();
        var cache = new Dictionary<DateTime, (Dictionary<string, Releve> Then, Dictionary<(int, int), List<int>> World)>();
        (Dictionary<string, Releve> Then, Dictionary<(int, int), List<int>> World) Load(DateTime d)
        {
            if (cache.TryGetValue(d, out var c)) return c;
            var then = readReleve(RelevePath(careerFolder, d)) ?? new Dictionary<string, Releve>();
            return cache[d] = (then, WorldGains(then, all));
        }
        var progress = new StringBuilder(head + "uid\tnom\tequipe\tage\tna10\tpot10\tminutes\tperiode\tdepuis\tgain10\ttendance\n");
        int withTrend = 0;
        foreach (var p in club.OrderBy(p => Name(p.Equipe), StringComparer.Ordinal).ThenByDescending(p => p.Na10))
        {
            DateTime? arrival = known.TryGetValue(p.Uid, out var a) && a != Known && DateTime.TryParseExact(a, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var ad) ? ad : null;
            foreach (var period in Periods)
            {
                var refDate = ReferenceDate(period, date, past, arrival);
                int? gain = null;
                char trend = Unknown;
                if (refDate is DateTime d)
                {
                    var (then, world) = Load(d);
                    if (then.TryGetValue(p.Uid, out var r))
                    {
                        gain = p.Na10 - r.Na10;
                        trend = r.Gk == p.Gk ? Trend(gain.Value, r, world) : Unknown;
                        if (trend != Unknown) withTrend++;
                    }
                }
                progress.Append($"{p.Uid}\t{Clean(p.Nom)}\t{Clean(Name(p.Equipe))}\t{p.Age}\t{p.Na10}\t{p.Pot10?.ToString(Inv)}\t{p.Minutes?.ToString(Inv)}\t{period}\t" +
                                $"{(refDate is DateTime rd ? rd.ToString("yyyy-MM-dd", Inv) : "")}\t{gain?.ToString(Inv)}\t{trend}\n");
            }
        }
        WriteText(Path.Combine(careerFolder, "progression.tsv"), progress.ToString());
        return $"{club.Count} joueurs du club, {arrivals.Count} arrivées, {better.Count} POSTE+, {force.Count} équipes classées, " +
               $"{withTrend} tendances ; relevé {(releve ? "écrit" : "déjà fait ce mois-ci")} ({dates.Count + (releve ? 1 : 0)} au total).";
    }

    public const string ClubPlayersFile = "joueurs_club.tsv";
    public const string ClubPlayersHeader = "uid\tnom\tequipe\tage\tgardien\tposte\tna10\tna10_postes\tmaitrise_postes";

    private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
