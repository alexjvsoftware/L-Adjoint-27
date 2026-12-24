// MT calculé à partir des valeurs lues dans le jeu, sans dump mémoire ni script externe.
// Joueurs de champ : formule d'origine MtV1Engine (FM ALEXJV Scout) : mêmes poids, centres (Crossing)
// et pression (Pressure), et pour un poste gauche/droite le meilleur des deux niveaux de maîtrise. Courbes du moteur v1
// depuis le 19/12/2026 : test HG22 du 05/12 (6 tactiques) ; la combinaison ultime garde l'ancien test (V1Ancien).
// Aucune dépendance au jeu : partagé avec le banc de vérification.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FM27Note;

internal sealed class MtResult
{
    public int MtRaw;          // note brute de la formule
    public int Note;           // note affichée (gardiens : échelle k=1)
    public double Level;       // même note, non arrondie (1 à 100) : tirée des valeurs, pas de la note entière
    // NA en dixièmes (141 = 14,1 sur 20), arrondi une seule fois
    public int Na10 => (int)Math.Round(Level * 2.0, MidpointRounding.AwayFromZero);
    public bool Goalkeeper;
    public string Position;    // poste retenu (GK, CB, FB, WB, DM, CM, AM, WM, WG, ST)
    public bool Masked;        // au moins une valeur reçue en fourchette
}

// Note d'un joueur avec les réglages de la lecture, et avec l'autre choix qui la concerne (moteur pour un joueur de
// champ, profil pour un gardien) : un changement de réglage se recalcule alors sans relire le jeu.
internal sealed record MtChoices(MtResult Read, MtResult Other, bool Ultime, bool MatchLab)
{
    // null : cet autre choix n'a pas pu être calculé pour ce joueur
    public MtResult For(bool ultime, bool matchLab) =>
        (Read.Goalkeeper ? matchLab == MatchLab : ultime == Ultime) ? Read : Other;
}

internal static class MtEngine
{
    public const int GoalkeeperThreshold = 15;   // maîtrise « gardien » à partir de laquelle le joueur est gardien
    private const int MinFamiliarity = 2;

    // Code de la formule -> propriété du jeu
    private static readonly Dictionary<string, string> CodeToProperty = new()
    {
        ["pace"] = "AttributePace", ["acc"] = "AttributeAcceleration", ["sta"] = "AttributeStamina",
        ["wor"] = "AttributeWorkRate", ["ant"] = "AttributeAnticipation", ["str"] = "AttributeStrength",
        ["jum"] = "AttributeJumpingReach", ["pre"] = "AttributePressure", ["bal"] = "AttributeBalance",
        ["cnc"] = "AttributeConcentration", ["nat"] = "AttributeNaturalFitness", ["lon"] = "AttributeLongShots",
        ["imp"] = "ImportantMatches", ["agi"] = "AttributeAgility", ["vis"] = "AttributeVision",
        ["fin"] = "AttributeFinishing", ["dri"] = "AttributeDribbling", ["hea"] = "AttributeHeading",
        ["cons"] = "Consistency", ["det"] = "AttributeDetermination", ["cmp"] = "AttributeComposure",
        ["cro"] = "AttributeCrossing", ["mar"] = "AttributeMarking", ["bra"] = "AttributeBravery",
        ["dec"] = "AttributeDecisions", ["tck"] = "AttributeTackling", ["fla"] = "AttributeFlair",
        ["tec"] = "AttributeTechnique", ["agg"] = "AttributeAggression", ["fir"] = "AttributeFirstTouch",
        ["otb"] = "AttributeMovement", ["pas"] = "AttributePassing", ["pos"] = "AttributePositioning",
    };

    // Gardiens : formule « qualifiée » à partir de laquelle les notes installées et l'échelle k=1 ont été
    // construites (build_gk_candidate.py : poids d'origine, un contre un à 0, division par la somme des poids).
    // La division d'origine (total des poids de champ) écrasait tous les gardiens entre 39 et 43.
    private static readonly (string Property, double Weight)[] GoalkeeperWeights =
    {
        ("AttributeReflexes", 8), ("AttributeAgility", 6), ("AttributeAcceleration", 2),
        ("AttributeAerialReach", 0.1), ("AttributeCommandOfArea", 0.1), ("AttributeCommunication", 0.1),
        ("AttributeHandling", 0.1), ("AttributeAnticipation", 0.1), ("AttributeConcentration", 0.1),
        ("AttributePositioning", 0.1),
    };

    // Profil au choix (gk_profile=matchlab) : points par saison de l'étude FM Match Lab (CAIOGRACO, FM27).
    private static readonly (string Property, double Weight)[] MatchLabWeights =
    {
        ("AttributeAgility", 58), ("AttributeReflexes", 50), ("AttributeAerialReach", 16),
        ("AttributeAcceleration", 16), ("AttributeHandling", 5),
    };

    // Note brute FM Match Lab -> note affichée : calée pour garder la même répartition de notes que le profil
    // historique (2 600 gardiens de la lecture du 04/12/2026). Au-delà des notes vues, un point pour un point.
    public static readonly (int Raw, int Shown)[] MatchLabScale =
    {
        (22, 16), (35, 29), (36, 31), (37, 33), (38, 33), (39, 35), (40, 37), (41, 38), (42, 38), (43, 39), (44, 40), (45, 42), (46, 43), (47, 44), (48, 45), (49, 46), (50, 48), (51, 49), (52, 51), (53, 51), (54, 52), (55, 53), (56, 54), (57, 55), (58, 56), (59, 57), (60, 58), (61, 58), (62, 59), (63, 60), (64, 61), (65, 62), (66, 64), (67, 65), (68, 67), (69, 68), (70, 69), (71, 70), (72, 71), (73, 72), (74, 73), (75, 74), (76, 76), (77, 77), (78, 77), (79, 78), (80, 80), (81, 81), (82, 82), (87, 85), (90, 88)
    };

    private const string GoalkeeperAbility = "AbilityGoalkeeper";

    // Propriété de maîtrise -> poste de la formule
    private static readonly (string Property, string Position)[] Familiarities =
    {
        (GoalkeeperAbility, "GK"), ("AbilityCentreBack", "CB"), ("AbilityLeftBack", "FB"), ("AbilityRightBack", "FB"),
        ("AbilityLeftWingBack", "WB"), ("AbilityRightWingBack", "WB"), ("AbilityDefensiveMidfielder", "DM"),
        ("AbilityCentreMidfielder", "CM"), ("AbilityLeftMidfielder", "WM"), ("AbilityRightMidfielder", "WM"),
        ("AbilityAttackingMidfielder", "AM"), ("AbilityLeftWinger", "WG"), ("AbilityRightWinger", "WG"),
        ("AbilityForward", "ST"),
    };

    private static readonly string[] Priority = { "GK", "CB", "FB", "WB", "DM", "CM", "AM", "WM", "WG", "ST" };

    // Toutes les propriétés à lire pour un joueur
    public static readonly string[] Properties =
        MtTables.Codes.Select(c => CodeToProperty[c])
            .Concat(GoalkeeperWeights.Select(g => g.Property))
            .Concat(MatchLabWeights.Select(g => g.Property))
            .Concat(Familiarities.Select(f => f.Property))
            .Distinct().ToArray();

    public static MtChoices ComputeChoices(Func<string, string> cell, bool ultime, bool matchLabKeepers, out string reason)
    {
        var read = Compute(cell, ultime, out reason, matchLabKeepers);
        if (read == null) return null;
        var other = read.Goalkeeper ? Compute(cell, ultime, out _, !matchLabKeepers) : Compute(cell, !ultime, out _, matchLabKeepers);
        return new MtChoices(read, other, ultime, matchLabKeepers);
    }

    // cell : texte reçu du jeu pour une propriété, « valeur » ou « valeur;min;max ».
    // Renvoie null (et la raison) plutôt qu'une note bâtie sur des valeurs manquantes.
    public static MtResult Compute(Func<string, string> cell, bool ultime, out string reason, bool matchLabKeepers = false)
    {
        reason = null;
        var result = new MtResult();
        var familiarity = new Dictionary<string, int>(StringComparer.Ordinal);
        int goalkeeperAbility = 0;
        foreach (var (property, position) in Familiarities)
        {
            if (!TryRead(cell(property), out int level, ref result.Masked)) { reason = "maîtrise de poste non lue"; return null; }
            if (property == GoalkeeperAbility) goalkeeperAbility = level;
            if (level < MinFamiliarity) continue;
            if (!familiarity.TryGetValue(position, out var best) || level > best) familiarity[position] = level;
        }

        if (goalkeeperAbility >= GoalkeeperThreshold) return Goalkeeper(cell, matchLabKeepers, result, out reason);

        if (familiarity.Count == 0) { reason = "aucun poste maîtrisé"; return null; }
        var levels = new int[MtTables.Codes.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            var text = cell(CodeToProperty[MtTables.Codes[i]]);
            if (!TryRead(text, out int v, ref result.Masked)) { reason = GameValue.Why(text, "attribut non lu"); return null; }
            levels[i] = v <= 0 ? 10 : Math.Min(v, 20);
        }

        int max = familiarity.Values.Max();
        var tables = Curves(ultime);
        double bestNeu = double.MinValue;
        foreach (var position in Priority)
        {
            if (!familiarity.TryGetValue(position, out var f) || f != max) continue;
            if (!MtTables.Weights.TryGetValue(position, out var weights)) continue;
            double neu = SolveNeutral(weights, tables, levels);
            if (neu > bestNeu) { bestNeu = neu; result.Position = position; }
        }
        if (bestNeu == double.MinValue) { reason = "poste non couvert"; return null; }
        result.MtRaw = Clamp((int)Math.Round(bestNeu * 5.0));
        result.Note = result.MtRaw;
        result.Level = Math.Max(1.0, Math.Min(100.0, bestNeu * 5.0));
        return result;
    }

    private static MtResult Goalkeeper(Func<string, string> cell, bool matchLab, MtResult result, out string reason)
    {
        reason = null;
        double points = 0;
        bool any = false;
        var weights = matchLab ? MatchLabWeights : GoalkeeperWeights;
        var scale = matchLab ? MatchLabScale : MtTables.GoalkeeperScale;
        foreach (var (property, weight) in weights)
        {
            var text = cell(property);
            if (!TryRead(text, out int v, ref result.Masked)) { reason = GameValue.Why(text, "attribut de gardien non lu"); return null; }
            if (v > 0) any = true; else v = 10;
            points += weight * (v - 8) / 12.0;
        }
        if (!any) { reason = "gardien sans attributs"; return null; }
        double raw = Math.Max(0, Math.Min(20, 8 + points * 12 / weights.Sum(g => g.Weight)));
        result.Goalkeeper = true;
        result.Position = "GK";
        result.MtRaw = Clamp((int)Math.Floor(raw * 5.0 + 0.5));
        result.Note = Scale(scale, result.MtRaw);
        result.Level = Math.Max(1.0, Math.Min(100.0, ScaleExact(scale, raw * 5.0)));
        return result;
    }

    // Échelle des gardiens (GK_K1_ALIGNED_MAP), interpolation entre deux points connus
    public static int ScaleGoalkeeper(int raw) => Scale(MtTables.GoalkeeperScale, raw);

    private static int Scale((int Raw, int Shown)[] map, int raw)
    {
        if (raw <= map[0].Raw) return map[0].Shown;
        if (raw >= map[^1].Raw) return map[^1].Shown;
        for (int i = 1; i < map.Length; i++)
        {
            if (raw > map[i].Raw) continue;
            var (r1, s1) = map[i];
            if (raw == r1) return s1;
            var (r0, s0) = map[i - 1];
            return (int)Math.Round(s0 + (s1 - s0) * (raw - r0) / (double)(r1 - r0));
        }
        return map[^1].Shown;
    }

    // La même échelle sans arrondi, pour le NA
    private static double ScaleExact((int Raw, int Shown)[] map, double raw)
    {
        if (raw <= map[0].Raw) return map[0].Shown;
        for (int i = 1; i < map.Length; i++)
        {
            if (raw > map[i].Raw) continue;
            var (r0, s0) = map[i - 1];
            var (r1, s1) = map[i];
            return s0 + (s1 - s0) * (raw - r0) / (r1 - r0);
        }
        return map[^1].Shown;
    }

    // ---- v252 : NA de champ à chaque poste (POSTE+ et FORCE) -------------------------------------------------------
    // Même formule que la note, poste par poste. La maîtrise du poste ne change pas la valeur : elle ne sert, dans la
    // note, qu'à choisir parmi les postes les mieux maîtrisés. Ici chaque poste est calculé, et sa maîtrise est rendue à part.
    public static readonly string[] FieldPositions = { "CB", "FB", "WB", "DM", "CM", "AM", "WM", "WG", "ST" };

    // Valeurs lues d'un joueur de champ (attributs bornés 1 à 20, puis maîtrise 0 à 20 par poste de FieldPositions) ;
    // null : gardien ou valeur manquante. Gardé en octets : 74 000 joueurs tiennent en quelques Mo.
    public static byte[] ReadPositionInputs(Func<string, string> cell)
    {
        bool masked = false;
        var data = new byte[MtTables.Codes.Length + FieldPositions.Length];
        foreach (var (property, position) in Familiarities)
        {
            if (!TryRead(cell(property), out int level, ref masked)) return null;
            if (property == GoalkeeperAbility) { if (level >= GoalkeeperThreshold) return null; continue; }
            int at = MtTables.Codes.Length + Array.IndexOf(FieldPositions, position);
            data[at] = (byte)Math.Max(data[at], Math.Max(0, Math.Min(20, level)));
        }
        for (int i = 0; i < MtTables.Codes.Length; i++)
        {
            if (!TryRead(cell(CodeToProperty[MtTables.Codes[i]]), out int v, ref masked)) return null;
            data[i] = (byte)(v <= 0 ? 10 : Math.Min(v, 20));
        }
        return data;
    }

    // NA (dixièmes sur 20, comme na10) à chaque poste de FieldPositions ; 0 si le poste n'a pas de poids
    public static int[] PositionNa10(byte[] inputs, bool ultime)
    {
        var levels = new int[MtTables.Codes.Length];
        for (int i = 0; i < levels.Length; i++) levels[i] = inputs[i];
        var tables = Curves(ultime);
        var na = new int[FieldPositions.Length];
        for (int p = 0; p < FieldPositions.Length; p++)
            if (MtTables.Weights.TryGetValue(FieldPositions[p], out var w))
                na[p] = (int)Math.Round(Math.Max(1.0, Math.Min(100.0, SolveNeutral(w, tables, levels) * 5.0)) * 2.0, MidpointRounding.AwayFromZero);
        return na;
    }

    // v254d : note d'un joueur de champ à un poste choisi dans la fenêtre (« Harit en BU ») : même formule que la note,
    // au poste donné, sans retenue pour un poste mal maîtrisé (décision retenue : marque « hors poste » dans la fenêtre
    // seulement). null : gardien, valeur manquante ou poste sans poids.
    public static (int MtRaw, int Note, double Level, int Na10)? AtPosition(byte[] inputs, bool ultime, string position)
    {
        if (inputs == null || position == null || !MtTables.Weights.TryGetValue(position, out var w)) return null;
        var levels = new int[MtTables.Codes.Length];
        for (int i = 0; i < levels.Length; i++) levels[i] = inputs[i];
        double neu = SolveNeutral(w, Curves(ultime), levels);
        double level = Math.Max(1.0, Math.Min(100.0, neu * 5.0));
        int raw = Clamp((int)Math.Round(neu * 5.0));
        return (raw, raw, level, (int)Math.Round(level * 2.0, MidpointRounding.AwayFromZero));
    }

    // Maîtrise (0 à 20) à chaque poste de FieldPositions
    public static int[] PositionFamiliarity(byte[] inputs) =>
        Enumerable.Range(0, FieldPositions.Length).Select(p => (int)inputs[MtTables.Codes.Length + p]).ToArray();

    private static double[][] Curves(bool ultime) => ultime ? UltimeCurves : MtTables.V1;

    private static readonly double[][] UltimeCurves =
        MtTables.Codes.Select((c, i) => MtTables.Ultime.TryGetValue(c, out var t) ? t : MtTables.V1Ancien[i]).ToArray();

    // Niveau uniforme (1 à 20) qui donnerait le même total au poste
    private static double SolveNeutral(double[] weights, double[][] curves, int[] levels)
    {
        double score = 0;
        for (int i = 0; i < levels.Length; i++) score += weights[i] * curves[i][levels[i] - 1];
        var uniform = new double[21];
        for (int level = 1; level <= 20; level++)
        {
            double s = 0;
            for (int i = 0; i < weights.Length; i++) s += weights[i] * curves[i][level - 1];
            uniform[level] = s;
        }
        double x = 1;
        for (int level = 1; level < 20; level++)
        {
            double low = uniform[level], next = uniform[level + 1];
            if ((score - low) * (score - next) <= 0)
            {
                x = next == low ? level : level + (score - low) / (next - low);
                break;
            }
            if (level == 19) x = 20;
        }
        return Math.Max(1, Math.Min(20, x));
    }

    private static bool TryRead(string cell, out int value, ref bool masked)
    {
        var kind = GameValue.Read(cell, out value);
        if (kind == GameValue.Kind.Range) masked = true;
        return kind is GameValue.Kind.Exact or GameValue.Kind.Range;
    }

    private static int Clamp(int v) => v < 1 ? 1 : v > 100 ? 100 : v;
}
