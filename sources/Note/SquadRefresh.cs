// L'effectif relu chaque jour (v240) : les notes de quelques joueurs (l'effectif, parfois leur championnat) sont relues dans
// le jeu, puis fusionnées dans la dernière lecture complète (fm27_mt_jeu.tsv) ; le RG de tout le monde est recalculé
// avec elles, et les notes publiées sont remplacées. Les seuils des couleurs restent ceux de la dernière lecture complète.
// Aucune dépendance au jeu : tout ce qui suit est vérifié par ReglesHarness.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FM27Note;

// Dernière lecture complète, telle que l'écrit F9 (fm27_mt_jeu.tsv) : une ligne de 16 colonnes par joueur
internal sealed class GameTable
{
    internal const string Header =
        "index\tuid\tmt_raw\tnote\tgardien\tposte\tfourchette\tmmax\trg\tdivision\tequipe\ttype_equipe\tdivision_equipe\tfamille\tna10\tpot10";
    internal const int Index = 0, Uid = 1, MtRaw = 2, Note = 3, Gk = 4, Position = 5, Range = 6, Mmax = 7, Rg = 8,
        Division = 9, Team = 10, TeamType = 11, TeamDivision = 12, Family = 13, Na10 = 14, Pot10 = 15, Columns = 16;

    internal readonly List<string[]> Rows = new();
    private Dictionary<int, int> _at;

    // null : fichier absent, en-tête inconnu, ligne abîmée (pas de fusion sur une table douteuse)
    internal static GameTable Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var table = new GameTable();
        bool header = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (!header)
            {
                if (line != Header) return null;
                header = true;
                continue;
            }
            var cols = line.Split('\t');
            if (cols.Length != Columns || !int.TryParse(cols[Index], NumberStyles.None, CultureInfo.InvariantCulture, out _)) return null;
            table.Rows.Add(cols);
        }
        return header ? table : null;
    }

    internal static GameTable Load(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿')) : null; }
        catch { return null; }
    }

    internal int Find(int index)
    {
        if (_at == null)
        {
            _at = new Dictionary<int, int>(Rows.Count);
            for (int i = 0; i < Rows.Count; i++) _at[int.Parse(Rows[i][Index], CultureInfo.InvariantCulture)] = i;
        }
        return _at.TryGetValue(index, out var at) ? at : -1;
    }

    internal string ToText()
    {
        var text = new StringBuilder(Header).Append('\n');
        foreach (var r in Rows) text.Append(string.Join("\t", r)).Append('\n');
        return text.ToString();
    }

    // Championnat de classement d'une ligne (même règle que le calcul complet)
    internal static string PoolOf(string[] r) => RgEngine.Pool(r[Division], r[TeamDivision], r[TeamType]);
}

// Lecture fraîche d'un joueur (valeurs déjà calculées par les moteurs MT et MMAX)
internal sealed record SquadUpdate(int Index, string Uid, int MtRaw, int Note, bool Goalkeeper, string Position, bool Masked,
                                   int? Mmax, string Division, string Team, string Family, int? Na10, int? Pot10);

internal static class SquadMerge
{
    internal sealed record Result(List<NotesPublish.Line> Lines, int Updated, int Skipped, int[] Ranks);

    // updateNotes faux : rien n'est changé dans les notes (seule la condition est ajoutée aux lignes publiées).
    // updatePot faux : le MMAX et le POT des lignes relues ne sont pas touchés (coût en capacité actuelle inconnu).
    // condition : index du joueur -> condition (0 à 100) ; absent pour les autres joueurs.
    // v254d : chosen : joueurs du club placés à un autre poste (identifiant -> valeurs à ce poste), déjà filtrés par
    // l'appelant (réglage en cours, joueur toujours au club). Leur RG suit le poste choisi, classés à part (ils restent
    // comptés à leur meilleur poste) ; chosenNote vrai : note, NA et POT publiés à ce poste aussi.
    internal static Result Apply(GameTable table, IReadOnlyList<SquadUpdate> updates, bool updateNotes, bool updatePot,
                                 IReadOnlyDictionary<int, int> condition, int[] rgThresholds,
                                 IReadOnlyDictionary<string, FM27Explorer.PosteCalcule> chosen = null, bool chosenNote = true)
    {
        int updated = 0, skipped = 0;
        if (updateNotes)
            foreach (var u in updates)
            {
                int at = table.Find(u.Index);
                if (at < 0 || table.Rows[at][GameTable.Uid] != u.Uid) { skipped++; continue; }   // autre joueur à ce rang : relu au prochain calcul complet
                var r = table.Rows[at];
                string old = r[GameTable.Team];
                r[GameTable.MtRaw] = Text(u.MtRaw);
                r[GameTable.Note] = Text(u.Note);
                r[GameTable.Gk] = u.Goalkeeper ? "1" : "0";
                r[GameTable.Position] = u.Position ?? "";
                r[GameTable.Range] = u.Masked ? "1" : "0";
                if (updatePot) r[GameTable.Mmax] = u.Mmax?.ToString(CultureInfo.InvariantCulture) ?? "";
                r[GameTable.Division] = u.Division ?? "";
                r[GameTable.Team] = u.Team ?? "";
                r[GameTable.Family] = u.Family ?? "";
                r[GameTable.Na10] = u.Na10?.ToString(CultureInfo.InvariantCulture) ?? "";
                if (updatePot) r[GameTable.Pot10] = u.Pot10?.ToString(CultureInfo.InvariantCulture) ?? "";
                // Équipe changée (transfert) : type et division de l'ancienne équipe ne valent plus, on les reprend d'un joueur de la nouvelle
                if (old != r[GameTable.Team])
                {
                    var mate = table.Rows.FirstOrDefault(x => x[GameTable.Team] == r[GameTable.Team] && !ReferenceEquals(x, r));
                    r[GameTable.TeamType] = mate?[GameTable.TeamType] ?? "";
                    r[GameTable.TeamDivision] = mate?[GameTable.TeamDivision] ?? "";
                }
                updated++;
            }
        var players = new List<(string Division, string Position, int Note)>(table.Rows.Count);
        var moved = new FM27Explorer.PosteCalcule[table.Rows.Count];
        var rankedAt = new (string Position, int Note)?[table.Rows.Count];
        for (int i = 0; i < table.Rows.Count; i++)
        {
            var r = table.Rows[i];
            // Poste choisi devenu son meilleur poste : plus rien à changer, ses valeurs fraîches comptent (v254d)
            if (chosen != null && r[GameTable.Gk] != "1" && chosen.TryGetValue(r[GameTable.Uid], out var m) && m.Position != r[GameTable.Position])
            { moved[i] = m; rankedAt[i] = (m.Position, m.Note); }
            players.Add((GameTable.PoolOf(r), r[GameTable.Position], ParseInt(r[GameTable.Note]) ?? 0));
        }
        var ranks = RgEngine.Compute(players, rgThresholds, rankedAt);
        var lines = new List<NotesPublish.Line>(table.Rows.Count);
        for (int i = 0; i < table.Rows.Count; i++)
        {
            var r = table.Rows[i];
            if (updateNotes) r[GameTable.Rg] = Text(ranks[i]);
            int index = int.Parse(r[GameTable.Index], CultureInfo.InvariantCulture);
            int? cond = condition != null && condition.TryGetValue(index, out var c) ? c : null;
            int rank = updateNotes ? ranks[i] : ParseInt(r[GameTable.Rg]) ?? ranks[i];
            var m = moved[i];
            if (m != null && chosenNote)
                lines.Add(new NotesPublish.Line(index, m.Note, m.Mmax, rank, m.MtRaw, m.Na10, m.Pot10, r[GameTable.Uid], cond, Gk: false));
            else
                lines.Add(new NotesPublish.Line(index, ParseInt(r[GameTable.Note]) ?? 0, ParseInt(r[GameTable.Mmax]), rank,
                                                ParseInt(r[GameTable.MtRaw]) ?? 0, ParseInt(r[GameTable.Na10]), ParseInt(r[GameTable.Pot10]),
                                                r[GameTable.Uid], cond, Gk: r[GameTable.Gk] == "1"));
        }
        return new Result(lines, updated, skipped, ranks);
    }

    private static string Text(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static int? ParseInt(string s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    // Joueurs à relire : ceux des équipes données, et, si division est vrai, tous ceux des championnats de classement
    // de ces équipes. Rend les index.
    internal static List<int> Subset(GameTable table, ISet<string> teams, bool division)
    {
        var pools = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<int>();
        foreach (var r in table.Rows)
            if (teams.Contains(r[GameTable.Team]))
            {
                var pool = GameTable.PoolOf(r);
                if (pool.Length > 0) pools.Add(pool);
            }
        foreach (var r in table.Rows)
            if (teams.Contains(r[GameTable.Team]) || (division && pools.Contains(GameTable.PoolOf(r))))
                result.Add(int.Parse(r[GameTable.Index], CultureInfo.InvariantCulture));
        return result;
    }
}

// État gardé entre deux lectures (fm27_effectif.json) : à quoi se fier pour ne relire que l'effectif
internal sealed class SquadState
{
    public const string CurrentSchema = "effectif-v1";
    public string Schema { get; set; } = CurrentSchema;
    public string Career { get; set; } = "";
    public string FullUtc { get; set; } = "";          // fin du dernier calcul complet (heure réelle)
    public string FullGameDate { get; set; } = "";     // date du jeu de ce calcul (AAAA-MM-JJ)
    public string Signature { get; set; } = "";        // réglages du calcul (moteur, gardiens)
    public string PublishedSha { get; set; } = "";     // somme du fichier de notes publié en dernier
    public double[] Coefficients { get; set; } = Array.Empty<double>();   // coût en capacité actuelle (POT)
    public int CaPlayers { get; set; }
    public string[] TeamDrefs { get; set; } = Array.Empty<string>();      // équipes du club : référence de chacune
    public string[] TeamTypes { get; set; } = Array.Empty<string>();      // type de chaque équipe (0 : première)
    public string LastSquadDate { get; set; } = "";
    public string LastDivisionDate { get; set; } = "";

    public static SquadState Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var s = JsonSerializer.Deserialize<SquadState>(File.ReadAllText(path).TrimStart('﻿'));
            return s != null && s.Schema == CurrentSchema ? s : null;
        }
        catch { return null; }
    }

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    public static string DateText(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static DateTime? ParseDate(string s) =>
        DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

// Quand relire quoi : règles pures
internal static class SquadRules
{
    internal const int DefaultAgeWeeks = 4;

    // « hebdo » (défaut), « quotidien », « complet » (seulement avec le calcul complet) ou « manuel » (v248 : Maj+F9)
    internal static string DivisionMode(string value)
    {
        var v = (value ?? "").Trim().ToLowerInvariant();
        return v == "quotidien" || v == "complet" || v == "manuel" ? v : "hebdo";
    }

    internal static int AgeWeeks(string value) =>
        int.TryParse((value ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w >= 1 && w <= 52 ? w : DefaultAgeWeeks;

    // Seuils des couleurs plus vieux que la limite (en semaines de jeu) : un calcul complet est demandé
    internal static bool ThresholdsTooOld(DateTime? fullGameDate, DateTime today, int weeks) =>
        fullGameDate is DateTime f && (today - f).TotalDays >= 7 * weeks;

    // Le championnat doit être relu aujourd'hui
    internal static bool DivisionDue(string mode, DateTime? lastDivision, DateTime today)
    {
        if (mode == "complet" || mode == "manuel") return false;
        if (lastDivision is not DateTime last || today < last) return true;
        return mode == "quotidien" ? today.Date > last.Date : (today - last).TotalDays >= 7;
    }

    // L'effectif doit être relu aujourd'hui : un nouveau jour de jeu depuis la dernière lecture (ou retour en arrière)
    internal static bool SquadDue(DateTime? lastSquad, DateTime today) =>
        lastSquad is not DateTime last || today.Date != last.Date;

    // Âge en jours entiers, pour la fenêtre
    internal static int AgeDays(DateTime? fullGameDate, DateTime today) =>
        fullGameDate is DateTime f ? Math.Max(0, (int)(today - f).TotalDays) : -1;
}
