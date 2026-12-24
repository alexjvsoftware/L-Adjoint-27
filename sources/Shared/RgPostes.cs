// v254d : règle du RG, décidée le 24/12/2026. Partagée par le module (calcul complet, effectif relu chaque
// jour) et la fenêtre de réglages (onglet « Seuils RG »), pour que les lettres du jeu et les seuils affichés suivent la
// même règle. Aucune dépendance au jeu ni à une version de .NET.
//
// Chaque joueur est classé parmi les joueurs de son championnat, à son meilleur poste (celui de sa note, choisi parmi
// ses postes les mieux maîtrisés). Échelle, dans l'ordre, jusqu'au premier groupe d'au moins 30 joueurs :
//   1. le poste seul ;
//   2. le groupe voisin : côtés avant MO (D/G) + M (D/G), côtés arrière AL + D (D/G), milieu MO (C) + MC + MD ;
//   3. pour les quatre postes de côté : le couloir entier (MO (D/G), M (D/G), AL, D (D/G)) ;
//   4. tout le championnat.
// BU, DC et GB n'ont pas de groupe : poste seul, sinon tout le championnat.
// Un joueur du club placé à un autre poste dans la fenêtre reste compté à son meilleur poste, avec sa note (les effectifs
// sont ceux de tout le championnat, comme dans l'onglet « Seuils RG »), et il est classé à part au poste choisi, avec sa
// note à ce poste, sans entrer dans cet effectif : son choix ne change le rang de personne.
// Vérifié sur une partie d'essai (78 035 joueurs) avant d'être codé : 85 % des lettres inchangées, écart entre postes
// le plus faible des règles essayées.
using System;
using System.Collections.Generic;

namespace FM27Explorer;

internal static class RgPostes
{
    public const int Minimum = 30;
    public static readonly int[] DefaultThresholds = { 95, 85, 60, 35, 15 };   // S, A, B, C, D (centiles)
    public static readonly string[] Positions = { "GK", "CB", "FB", "WB", "DM", "CM", "AM", "WM", "WG", "ST" };
    public static readonly string[] FieldPositions = { "CB", "FB", "WB", "DM", "CM", "AM", "WM", "WG", "ST" };

    // Niveau de l'échelle retenu pour un joueur
    public const int AtPosition = 0, AtNeighbour = 1, AtCorridor = 2, AtDivision = 3;

    public static string Neighbour(string position)
    {
        switch (position)
        {
            case "WG": case "WM": return "COTE_AVANT";
            case "WB": case "FB": return "COTE_ARRIERE";
            case "AM": case "CM": case "DM": return "MILIEU";
            default: return null;
        }
    }

    public static string Corridor(string position) =>
        position == "WG" || position == "WM" || position == "WB" || position == "FB" ? "COULOIR" : null;

    private static readonly HashSet<string> YouthTeamTypes = new HashSet<string>(StringComparer.Ordinal) { "10", "11", "12", "18" };

    // Une référence absente arrive vide, « 0 », ou sous le nom de son type (« SI.Bindable.NullReference », vu en jeu)
    public static string Reference(string cell) =>
        string.IsNullOrEmpty(cell) || cell == "0" || cell.StartsWith("SI.", StringComparison.Ordinal) ? "" : cell;

    // Championnat dans lequel le joueur est classé. En jeu, un joueur d'une équipe de jeunes reçoit la division de
    // l'équipe première : on prend celle de son équipe si le jeu en donne une différente, sinon les joueurs du même
    // type dans ce championnat sont classés entre eux.
    public static string Pool(string playerDivision, string teamDivision, string teamType)
    {
        playerDivision = Reference(playerDivision);
        teamDivision = Reference(teamDivision);
        var type = (teamType ?? "").Trim();
        if (!YouthTeamTypes.Contains(type)) return playerDivision;
        if (teamDivision.Length > 0 && teamDivision != playerDivision) return teamDivision;
        return playerDivision.Length == 0 ? "" : playerDivision + "#" + type;
    }

    private static string Division(string d) => string.IsNullOrEmpty(d) ? "UNKNOWN" : d;

    // Effectifs par note (0 à 100, total en case 101) de chaque championnat, poste, groupe voisin et couloir
    public sealed class Pools
    {
        private readonly Dictionary<string, int[]> _pools = new Dictionary<string, int[]>(StringComparer.Ordinal);
        private static readonly int[] Empty = new int[102];

        private void Add(string key, int note)
        {
            if (!_pools.TryGetValue(key, out var pool)) _pools[key] = pool = new int[102];
            pool[Math.Max(0, Math.Min(100, note))]++;
            pool[101]++;
        }

        public void Add(string division, string position, int note)
        {
            var d = Division(division);
            Add("D|" + d, note);
            Add("P|" + d + "|" + position, note);
            var n = Neighbour(position);
            if (n != null) Add("V|" + d + "|" + n, note);
            var c = Corridor(position);
            if (c != null) Add("C|" + d + "|" + c, note);
        }

        private int[] Get(string key) => _pools.TryGetValue(key, out var p) ? p : Empty;

        // Effectif de comparaison d'un joueur à ce poste : le premier de l'échelle qui compte au moins 30 joueurs
        public int[] For(string division, string position, out int level)
        {
            var d = Division(division);
            var pool = Get("P|" + d + "|" + position);
            level = AtPosition;
            if (pool[101] >= Minimum) return pool;
            var n = Neighbour(position);
            if (n != null) { pool = Get("V|" + d + "|" + n); level = AtNeighbour; if (pool[101] >= Minimum) return pool; }
            var c = Corridor(position);
            if (c != null) { pool = Get("C|" + d + "|" + c); level = AtCorridor; if (pool[101] >= Minimum) return pool; }
            level = AtDivision;
            return Get("D|" + d);
        }

        public int Count(string division, string position) => Get("P|" + Division(division) + "|" + position)[101];
    }

    // Centile (0 à 100) d'une note dans un effectif : joueurs en dessous, plus la moitié des joueurs à égalité
    public static double Centile(int[] pool, int note)
    {
        if (pool == null || pool[101] == 0) return 0;
        note = Math.Max(0, Math.Min(100, note));
        int less = 0;
        for (int n = 0; n < note; n++) less += pool[n];
        return 100.0 * (less + 0.5 * pool[note]) / pool[101];
    }

    // 5 (S), 4 (A), 3 (B), 2 (C), 1 (D) ou 0 (E)
    public static int Code(double centile, int[] thresholds)
    {
        for (int t = 0; t < thresholds.Length; t++)
            if (centile >= thresholds[t]) return 5 - t;
        return 0;
    }

    // Renvoie pour chaque joueur 5 (S), 4 (A), 3 (B), 2 (C), 1 (D) ou 0 (E). players : meilleur poste et note de chacun
    // (les effectifs) ; rankedAt[i] : poste choisi et note à ce poste d'un joueur placé ailleurs (null : son meilleur poste).
    public static int[] Compute(IReadOnlyList<(string Division, string Position, int Note)> players, int[] thresholds = null,
                                IReadOnlyList<(string Position, int Note)?> rankedAt = null)
    {
        thresholds = thresholds ?? DefaultThresholds;
        var pools = new Pools();
        foreach (var p in players) pools.Add(p.Division, p.Position ?? "", p.Note);
        var codes = new int[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var at = rankedAt != null && i < rankedAt.Count ? rankedAt[i] : null;
            codes[i] = at.HasValue
                ? Code(Centile(pools.For(p.Division, at.Value.Position ?? "", out _), at.Value.Note), thresholds)
                : Code(Centile(pools.For(p.Division, p.Position ?? "", out _), p.Note), thresholds);
        }
        return codes;
    }

    // Note minimale pour chaque lettre S, A, B, C, D à ce poste (null : effectif vide). Même calcul qu'un joueur classé
    // hors effectif : c'est la note qu'il faut avoir pour atteindre la lettre.
    public static int?[] MinimumNotes(int[] pool, int[] thresholds)
    {
        thresholds = thresholds ?? DefaultThresholds;
        var result = new int?[thresholds.Length];
        if (pool == null || pool[101] == 0) return result;
        for (int t = 0; t < thresholds.Length; t++)
            for (int n = 0; n <= 100; n++)
                if (Centile(pool, n) >= thresholds[t]) { result[t] = n; break; }
        return result;
    }
}
