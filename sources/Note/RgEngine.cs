// RG : rang S à E du joueur parmi ceux de son championnat.
// v254d : règle par meilleur poste, groupe voisin, couloir puis championnat (Shared/RgPostes.cs, décision du
// 24/12/2026). L'ancienne règle (famille de poste naturel, sinon championnat ; port de rg_layer.compute) reste sous le
// nom ComputeLegacy pour les comparaisons hors jeu (MmaxGameHarness).
// Aucune dépendance au jeu.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FM27Note;

internal static class RgEngine
{
    public const int MinimumFamily = 30;
    private const int NaturalLevel = 18;
    public static readonly int[] DefaultThresholds = { 95, 85, 60, 35, 15 };   // S, A, B, C, D (centiles)

    private static readonly (string Property, string Family)[] Abilities =
    {
        ("AbilityGoalkeeper", "GK"), ("AbilityCentreBack", "CB"), ("AbilityLeftBack", "FB"), ("AbilityRightBack", "FB"),
        ("AbilityLeftWingBack", "WB"), ("AbilityRightWingBack", "WB"), ("AbilityDefensiveMidfielder", "DM"),
        ("AbilityCentreMidfielder", "CM"), ("AbilityLeftMidfielder", "WM"), ("AbilityRightMidfielder", "WM"),
        ("AbilityAttackingMidfielder", "AM"), ("AbilityLeftWinger", "WG"), ("AbilityRightWinger", "WG"),
        ("AbilityForward", "ST"),
    };

    public static readonly string[] Properties = Abilities.Select(a => a.Property).ToArray();


    // Une référence absente arrive vide, « 0 », ou sous le nom de son type (« SI.Bindable.NullReference », vu en jeu)
    public static string Reference(string cell) => FM27Explorer.RgPostes.Reference(cell);

    // Championnat dans lequel le joueur est classé. En jeu, un joueur d'une équipe de jeunes reçoit la division de
    // l'équipe première : on prend celle de son équipe si le jeu en donne une différente, sinon les joueurs du même
    // type dans ce championnat sont classés entre eux.
    public static string Pool(string playerDivision, string teamDivision, string teamType) =>
        FM27Explorer.RgPostes.Pool(playerDivision, teamDivision, teamType);

    // Famille de poste du joueur : celle de son unique poste naturel, « OTHER » s'il en a plusieurs
    // (règle d'origine, y compris DL + DR naturels).
    public static string Family(Func<string, string> cell)
    {
        var levels = new List<(string Family, int Level)>();
        foreach (var (property, family) in Abilities)
        {
            var text = cell(property);
            if (string.IsNullOrEmpty(text)) continue;
            int cut = text.IndexOf(';');
            if (double.TryParse(cut < 0 ? text : text.Substring(0, cut), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                levels.Add((family, (int)d));
        }
        return Family(levels);
    }

    public static string Family(IReadOnlyCollection<(string Family, int Level)> levels)
    {
        if (levels.Count == 0) return "OTHER";
        var natural = levels.Where(l => l.Level >= NaturalLevel).ToList();
        if (natural.Count == 0)
        {
            int max = levels.Max(l => l.Level);
            natural = levels.Where(l => l.Level == max).ToList();
        }
        return natural.Count == 1 ? natural[0].Family : "OTHER";
    }

    // v254d : position = meilleur poste du joueur (colonne « poste ») ; rankedAt[i] : poste choisi et note à ce poste d'un
    // joueur du club placé ailleurs, classé à part. Renvoie pour chaque joueur 5 (S), 4 (A), 3 (B), 2 (C), 1 (D) ou 0 (E).
    public static int[] Compute(IReadOnlyList<(string Division, string Position, int Note)> players, int[] thresholds = null,
                                IReadOnlyList<(string Position, int Note)?> rankedAt = null) =>
        FM27Explorer.RgPostes.Compute(players, thresholds ?? DefaultThresholds, rankedAt);

    // Ancienne règle (jusqu'à la v254c) : famille de poste naturel si elle compte 30 joueurs, sinon tout le championnat
    public static int[] ComputeLegacy(IReadOnlyList<(string Division, string Family, int Note)> players, int[] thresholds = null)
    {
        thresholds ??= DefaultThresholds;
        var byDivision = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var byFamily = new Dictionary<(string, string), int[]>();
        string Division(string d) => string.IsNullOrEmpty(d) ? "UNKNOWN" : d;
        foreach (var p in players)
        {
            Add(byDivision, Division(p.Division), p.Note);
            Add(byFamily, (Division(p.Division), p.Family), p.Note);
        }
        var codes = new int[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var pool = byFamily[(Division(p.Division), p.Family)];
            if (Total(pool) < MinimumFamily) pool = byDivision[Division(p.Division)];
            int note = Math.Max(0, Math.Min(100, p.Note));
            int less = 0;
            for (int n = 0; n < note; n++) less += pool[n];
            double centile = 100.0 * (less + 0.5 * pool[note]) / Total(pool);
            int code = 0;
            for (int t = 0; t < thresholds.Length; t++)
                if (centile >= thresholds[t]) { code = 5 - t; break; }
            codes[i] = code;
        }
        return codes;
    }

    // Effectifs par note (0 à 100)
    private static void Add<TKey>(Dictionary<TKey, int[]> pools, TKey key, int note)
    {
        if (!pools.TryGetValue(key, out var pool)) pools[key] = pool = new int[102];
        pool[Math.Max(0, Math.Min(100, note))]++;
        pool[101]++;
    }

    private static int Total(int[] pool) => pool[101];

    // Seuils choisis dans le configurateur des couleurs (fm27_notes_display.json), sinon les valeurs d'origine
    public static int[] ReadThresholds(string path)
    {
        try
        {
            if (!File.Exists(path)) return DefaultThresholds;
            using var doc = JsonDocument.Parse(File.ReadAllText(path).TrimStart('﻿'));
            var t = doc.RootElement.GetProperty("rg").GetProperty("thresholds");
            var values = new[] { "S", "A", "B", "C", "D" }.Select(k => t.GetProperty(k).GetInt32()).ToArray();
            for (int i = 0; i < values.Length; i++)
                if (values[i] < 0 || values[i] > 100 || (i > 0 && values[i] > values[i - 1])) return DefaultThresholds;
            return values;
        }
        catch { return DefaultThresholds; }
    }
}
