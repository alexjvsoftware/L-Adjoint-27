// MMAX calculé à partir des valeurs lues dans le jeu : port du moteur existant (mmax_watcher.compute_player,
// modèle gelé B5_E_BASE, programmes HG22, coût en capacité actuelle ajusté sur les joueurs de la partie).
// Lecture « corrigée » : centres (Crossing), pression (Pressure) et meilleur niveau entre gauche et droite,
// comme pour le MT. La lecture « d'origine » n'est gardée que pour le banc de vérification.
// Aucune dépendance au jeu.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FM27Note;

internal sealed class MmaxPlayer
{
    public int[] Attributes;                           // une case par entrée de MmaxEngine.Slots
    public (string Position, int Level)[] Familiarity; // postes de champ (DC, DL, ST…) de niveau 2 ou plus
    public int Age, Ca, Pa;
}

// Coût en capacité actuelle d'une variation d'attributs : régression linéaire sur les joueurs de champ
internal sealed class CaOracle
{
    public const int MinimumPlayers = 1000;
    public double[] Coefficients;
    public int Players;

    public static CaOracle Fit(IEnumerable<MmaxPlayer> players)
    {
        int k = MmaxTables.Attributes.Length;
        var list = players.ToList();
        if (list.Count < MinimumPlayers) return null;
        var mean = new double[k];
        double meanY = 0;
        foreach (var p in list)
        {
            for (int i = 0; i < k; i++) mean[i] += p.Attributes[i];
            meanY += p.Ca;
        }
        for (int i = 0; i < k; i++) mean[i] /= list.Count;
        meanY /= list.Count;

        var a = new double[k][];
        for (int i = 0; i < k; i++) a[i] = new double[k + 1];
        var x = new double[k];
        foreach (var p in list)
        {
            for (int i = 0; i < k; i++) x[i] = p.Attributes[i] - mean[i];
            double y = p.Ca - meanY;
            for (int i = 0; i < k; i++)
            {
                var row = a[i];
                double xi = x[i];
                for (int j = 0; j < k; j++) row[j] += xi * x[j];
                row[k] += xi * y;
            }
        }

        for (int c = 0; c < k; c++)
        {
            int pivot = c;
            for (int r = c + 1; r < k; r++) if (Math.Abs(a[r][c]) > Math.Abs(a[pivot][c])) pivot = r;
            if (Math.Abs(a[pivot][c]) < 1e-6) return null;   // attribut constant : valeurs mal lues
            (a[c], a[pivot]) = (a[pivot], a[c]);
            for (int r = 0; r < k; r++)
            {
                if (r == c) continue;
                double f = a[r][c] / a[c][c];
                for (int j = c; j <= k; j++) a[r][j] -= f * a[c][j];
            }
        }
        var coefficients = new double[k];
        for (int i = 0; i < k; i++) coefficients[i] = a[i][k] / a[i][i];
        return new CaOracle { Coefficients = coefficients, Players = list.Count };
    }

    public double Cost(int[] before, int[] after)
    {
        double s = 0;
        for (int i = 0; i < Coefficients.Length; i++) s += Coefficients[i] * (after[i] - before[i]);
        return s;
    }
}

internal sealed class MmaxEngine
{
    // Cases d'attributs : les 36 du coût, puis les trois qui ne servent qu'à la note
    public static readonly string[] Slots =
        MmaxTables.Attributes.Concat(new[] { "Consistency", "AttributePressure", "ImportantMatches" }).ToArray();

    // Propriété de maîtrise du jeu -> poste
    private static readonly (string Property, string Position)[] Abilities =
    {
        ("AbilityCentreBack", "DC"), ("AbilityLeftBack", "DL"), ("AbilityRightBack", "DR"),
        ("AbilityLeftWingBack", "WBL"), ("AbilityRightWingBack", "WBR"), ("AbilityDefensiveMidfielder", "DM"),
        ("AbilityCentreMidfielder", "MC"), ("AbilityLeftMidfielder", "ML"), ("AbilityRightMidfielder", "MR"),
        ("AbilityAttackingMidfielder", "AMC"), ("AbilityLeftWinger", "AML"), ("AbilityRightWinger", "AMR"),
        ("AbilityForward", "ST"),
    };

    // Toutes les propriétés à lire en plus de celles du MT
    public static readonly string[] Properties =
        Slots.Concat(new[] { "Age", "PlayerCurrentAbility", "PlayerPotentialAbility" })
            .Concat(Abilities.Select(a => a.Property)).ToArray();

    // Joueur de champ lu dans le jeu. Renvoie null (et la raison) s'il manque une valeur.
    public static MmaxPlayer Read(Func<string, string> cell, out string reason)
    {
        reason = null;
        var p = new MmaxPlayer { Attributes = new int[Slots.Length] };
        for (int i = 0; i < Slots.Length; i++)
            if (!TryRead(cell(Slots[i]), out p.Attributes[i])) { reason = GameValue.Why(cell(Slots[i]), "attribut non lu"); return null; }
        if (!TryRead(cell("Age"), out p.Age) || p.Age <= 0) { reason = "âge non lu"; return null; }
        if (!TryRead(cell("PlayerCurrentAbility"), out p.Ca) || p.Ca <= 0) { reason = GameValue.CaUnreadable; return null; }
        if (!TryRead(cell("PlayerPotentialAbility"), out p.Pa) || p.Pa <= 0) { reason = GameValue.PaUnreadable; return null; }
        var familiarity = new List<(string, int)>();
        foreach (var (property, position) in Abilities)
        {
            if (!TryRead(cell(property), out int level)) { reason = "maîtrise de poste non lue"; return null; }
            if (level >= 2) familiarity.Add((position, level));
        }
        if (familiarity.Count == 0) { reason = "aucun poste de champ"; return null; }
        p.Familiarity = familiarity.ToArray();
        return p;
    }

    // « valeur », « valeur;min;max » ou une fourchette (voir GameValue)
    private static bool TryRead(string cell, out int value) =>
        GameValue.Read(cell, out value) is GameValue.Kind.Exact or GameValue.Kind.Range;

    private static readonly string[] Priority = { "CB", "FB", "WB", "DM", "CM", "AM", "WM", "WG", "ST" };

    private static readonly Dictionary<string, string> PositionFamily = new()
    {
        ["DC"] = "CB", ["DL"] = "FB", ["DR"] = "FB", ["WBL"] = "WB", ["WBR"] = "WB", ["DM"] = "DM", ["MC"] = "CM",
        ["AMC"] = "AM", ["AML"] = "WG", ["AMR"] = "WG", ["ML"] = "WM", ["MR"] = "WM", ["ST"] = "ST",
    };

    private const int NaturalLevel = 18;   // niveau à partir duquel un poste est « naturel »

    private readonly bool _corrected;
    private readonly CaOracle _ca;
    private readonly double[][] _curves;
    private readonly int[] _levelSlot;     // code de la formule -> case lue
    private readonly int[] _deltaCode;     // case -> code dont on applique la variation apprise (-1 = aucune)
    private readonly Dictionary<string, double[]> _uniform = new();
    private readonly int _importantSlot;

    public MmaxEngine(CaOracle ca, bool ultime, bool corrected = true)
    {
        _ca = ca;
        _corrected = corrected;
        _curves = MtTables.Codes
            .Select((c, i) => !ultime ? MtTables.V1[i] : MtTables.Ultime.TryGetValue(c, out var t) ? t : MtTables.V1Ancien[i]).ToArray();
        _importantSlot = Slot("ImportantMatches");

        _levelSlot = MtTables.Codes.Select(c => Slot(Property(c))).ToArray();
        _deltaCode = Enumerable.Repeat(-1, Slots.Length).ToArray();
        for (int i = 0; i < MtTables.Codes.Length; i++)
        {
            var code = MtTables.Codes[i];
            if (code == "imp") continue;
            // Le modèle a appris « pre » sur la concentration : en lecture corrigée, la pression (cachée,
            // jamais modifiée par l'entraînement) ne reçoit rien. Les centres reçoivent la variation « cro »
            // apprise sur les corners, seule disponible.
            if (_corrected && code == "pre") continue;
            int slot = _levelSlot[i];
            if (_deltaCode[slot] < 0) _deltaCode[slot] = i;
        }
        foreach (var position in Priority)
        {
            var w = MtTables.Weights[position];
            var u = new double[21];
            for (int level = 1; level <= 20; level++)
            {
                double s = 0;
                for (int i = 0; i < w.Length; i++) s += w[i] * _curves[i][level - 1];
                u[level] = s;
            }
            _uniform[position] = u;
        }
    }

    private static int Slot(string property) => Array.IndexOf(Slots, property);

    private string Property(string code) => code switch
    {
        "pace" => "AttributePace", "acc" => "AttributeAcceleration", "sta" => "AttributeStamina",
        "wor" => "AttributeWorkRate", "ant" => "AttributeAnticipation", "str" => "AttributeStrength",
        "jum" => "AttributeJumpingReach", "pre" => _corrected ? "AttributePressure" : "AttributeConcentration",
        "bal" => "AttributeBalance", "cnc" => "AttributeConcentration", "nat" => "AttributeNaturalFitness",
        "lon" => "AttributeLongShots", "imp" => "ImportantMatches", "agi" => "AttributeAgility",
        "vis" => "AttributeVision", "fin" => "AttributeFinishing", "dri" => "AttributeDribbling",
        "hea" => "AttributeHeading", "cons" => "Consistency", "det" => "AttributeDetermination",
        "cmp" => "AttributeComposure", "cro" => _corrected ? "AttributeCrossing" : "AttributeCorners",
        "mar" => "AttributeMarking", "bra" => "AttributeBravery", "dec" => "AttributeDecisions",
        "tck" => "AttributeTackling", "fla" => "AttributeFlair", "tec" => "AttributeTechnique",
        "agg" => "AttributeAggression", "fir" => "AttributeFirstTouch", "otb" => "AttributeMovement",
        "pas" => "AttributePassing", "pos" => "AttributePositioning",
        _ => throw new ArgumentException("code inconnu : " + code),
    };

    // MMAX entier : modèle d'origine calé par la table de progression (voir Calibrate)
    public int Compute(MmaxPlayer p, int mt) => (int)Math.Round(Calibrate(p, mt, Best(p, mt, rounded: true)));

    // Modèle d'origine seul, sans calage : réservé au banc de comparaison avec Python
    public int ComputeModel(MmaxPlayer p, int mt) => (int)Math.Round(Best(p, mt, rounded: true));

    // Même calcul sans arrondir la note : part du niveau actuel non arrondi, jamais sous lui (POT affiché)
    public double ComputeFine(MmaxPlayer p, double level) => Calibrate(p, level, Best(p, level, rounded: false));

    // Calage « 9 sur 10 » (v248d, 17/12/2026). Progression de la note (points sur 20) que 90 % des joueurs de champ
    // n'ont pas dépassée, selon l'âge et le potentiel restant PA - CA. Mesurée sur deux carrières : OM 2026-07 -> 2028-07
    // (27.2.0, 2 ans) et Chelsea 2026-08 -> 2029-09 (27.1.1, 3 ans), 46 000 joueurs ; croissante avec PA - CA,
    // décroissante avec l'âge. Contrôle croisé (table calée sur une carrière, essayée sur l'autre) : 9 % et 4 % des
    // joueurs dépassent le POT, contre 16 % et 14 % avant.
    // Moins de 24 ans : le plus haut du modèle (trajectoire vers le PA, qui repère les joueurs qui vont exploser) et de
    // la table. À partir de 24 ans : la table seule (le modèle promettait encore +0,4 à +0,9 à des joueurs de 27 ans et
    // plus qui ne progressent plus).
    // v248e (17/12/2026) : le POT est le plafond au sommet de carrière, pas à 2 ans. Sur 2 ans la table v248d était
    // dépassée par 31 % des 15-17 ans et 24 % des 18-19 ans au sommet (5 à 10 ans plus tard). Jusqu'à 22 ans, chaque case
    // prend le plus haut de la table v248d et de la progression jusqu'au sommet que 90 % des joueurs n'ont pas dépassée :
    // monde public « Unemployed » (27.0.0) relu hors jeu en 2026, 2031 et 2036, 28 000 joueurs de champ, sommet sur 10 ans
    // pour les moins de 22 ans. Contrôle croisé (moitié des joueurs contre l'autre) : 10 % des 15-19 ans dépassent le POT,
    // contre 31 % et 24 % avant. À partir de 23 ans, cases inchangées : les carrières OM et Chelsea y progressent plus
    // que ce monde géré par l'ordinateur.
    private static readonly int[] AgeTop = { 16, 17, 18, 19, 20, 21, 22, 23, 25, 27, 29, 31, int.MaxValue };
    private static readonly int[] GapTop = { 5, 11, 20, 35, 60, int.MaxValue };
    private static readonly double[,] Growth90 =
    {
        { 1.3, 1.6, 2.4, 2.4, 2.9, 3.6 },   // 16 ans et moins
        { 1.3, 1.6, 1.6, 1.9, 2.7, 3.6 },   // 17
        { 1.3, 1.3, 1.3, 1.7, 2.2, 2.2 },   // 18
        { 0.8, 1.0, 1.1, 1.6, 2.1, 2.1 },   // 19
        { 0.6, 1.0, 1.0, 1.2, 1.9, 1.9 },   // 20
        { 0.6, 1.0, 1.0, 1.1, 1.3, 1.3 },   // 21
        { 0.3, 0.6, 0.7, 0.8, 1.1, 1.1 },   // 22
        { 0.3, 0.5, 0.5, 0.6, 0.8, 0.8 },   // 23
        { 0.2, 0.3, 0.4, 0.5, 0.6, 0.6 },   // 24-25
        { 0.2, 0.2, 0.2, 0.3, 0.3, 0.4 },   // 26-27
        { 0.1, 0.1, 0.1, 0.2, 0.2, 0.2 },   // 28-29
        { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 },   // 30-31
        { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 },   // 32 et plus
    };   // colonnes : PA - CA 0-5, 6-11, 12-20, 21-35, 36-60, 61 et plus
    public const int ModelAgeLimit = 24;

    public static double Growth(int age, int gap)
    {
        int i = Array.FindIndex(AgeTop, top => age <= top), j = Array.FindIndex(GapTop, top => Math.Max(0, gap) <= top);
        return Growth90[i, j];
    }

    // v251 (20/12/2026) : POT des gardiens, à partir de 22 ans seulement. Progression de la note (points sur 20) jusqu'au
    // sommet que 92 % des gardiens n'ont pas dépassée, selon l'âge et PA - CA (0-11, 12 et plus) : monde public
    // « Unemployed » (27.0.0) relu hors jeu en 2026, 2031 et 2036, 2 574 gardiens de 22 ans et plus. Contrôle croisé
    // (moitié des gardiens contre l'autre) : 5,8 à 8,6 % dépassent le POT selon la tranche d'âge (22-23, 24-26, 27-29).
    // Moins de 22 ans : pas de POT (100 à 160 gardiens par tranche, 3 à 30 % de dépassement selon la moitié essayée).
    // Pas de MMAX gardien : pas de modèle de trajectoire, le POT est la table seule.
    public const int KeeperMinimumAge = 22;
    private static readonly int[] KeeperAgeTop = { 22, 23, 25, 27 };   // 28 ans et plus : plus de progression
    private static readonly double[,] KeeperGrowth92 =
    {
        { 0.4, 0.9 },   // 22 ans
        { 0.4, 0.9 },   // 23
        { 0.4, 0.6 },   // 24-25
        { 0.4, 0.5 },   // 26-27
    };   // colonnes : PA - CA 0-11, 12 et plus

    public static double KeeperGrowth(int age, int gap)
    {
        int i = Array.FindIndex(KeeperAgeTop, top => age <= top);
        return age < KeeperMinimumAge || i < 0 ? 0.0 : KeeperGrowth92[i, Math.Max(0, gap) <= 11 ? 0 : 1];
    }

    // POT d'un gardien sur 100 (niveau non arrondi), ou null : moins de 22 ans, âge, CA ou PA non lus
    public static double? KeeperPot(double level, int age, int ca, int pa)
    {
        if (age < KeeperMinimumAge || ca <= 0 || pa <= 0) return null;
        return Math.Max(level, Math.Min(100.0, level + KeeperGrowth(age, pa - ca) * 5.0));
    }

    // Âge, CA et PA d'un gardien lus dans le jeu ; null si l'un manque
    public static (int Age, int Ca, int Pa)? ReadKeeper(Func<string, string> cell)
    {
        if (!TryRead(cell("Age"), out int age) || !TryRead(cell("PlayerCurrentAbility"), out int ca)
            || !TryRead(cell("PlayerPotentialAbility"), out int pa)) return null;
        return (age, ca, pa);
    }

    public static double? KeeperPot(Func<string, string> cell, double level) =>
        ReadKeeper(cell) is var (age, ca, pa) ? KeeperPot(level, age, ca, pa) : null;

    private static double Calibrate(MmaxPlayer p, double level, double model)
    {
        double table = Math.Min(100.0, level + Growth(p.Age, p.Pa - p.Ca) * 5.0);
        return Math.Max(level, p.Age < ModelAgeLimit ? Math.Max(model, table) : table);
    }

    private double Best(MmaxPlayer p, double mt, bool rounded)
    {
        int gap = Math.Max(0, p.Pa - p.Ca);
        double best = mt;
        var family = Families(p.Familiarity);
        var key = GroupKey(p, gap);
        var projected = new int[Slots.Length];
        foreach (var trajectory in MmaxTables.Trajectories)
        {
            Project(p.Attributes, trajectory, 1.0, projected);
            double cost = _ca.Cost(p.Attributes, projected);
            if (cost <= 0) continue;
            double f = Math.Max(0.0, Math.Min(1.0, (gap - MmaxTables.Reserve) / cost));
            if (f <= 0) continue;
            Project(p.Attributes, trajectory, f, projected);
            double v = Predict(projected, p.Attributes[_importantSlot], family, key, mt, rounded);
            if (v > best) best = v;
        }
        return Math.Max(1.0, Math.Min(100.0, best));
    }

    private static void Project(int[] attributes, double[] trajectory, double f, int[] output)
    {
        Array.Copy(attributes, output, attributes.Length);
        for (int i = 0; i < trajectory.Length; i++)
        {
            if (double.IsNaN(trajectory[i])) continue;
            double v = attributes[i] + Math.Max(0.0, trajectory[i] * f);
            output[i] = (int)Math.Round(Math.Max(1.0, Math.Min(20.0, v)));
        }
    }

    // Groupe appris : le modèle ne connaît que les joueurs à un seul poste naturel, les autres sont « OTHER »
    private static string GroupKey(MmaxPlayer p, int gap)
    {
        var natural = p.Familiarity.Where(f => f.Level >= NaturalLevel).ToList();
        if (natural.Count == 0 && p.Familiarity.Length > 0)
        {
            int max = p.Familiarity.Max(f => f.Level);
            natural = p.Familiarity.Where(f => f.Level == max).ToList();
        }
        var family = natural.Count == 1 && PositionFamily.TryGetValue(natural[0].Position, out var v) ? v : "OTHER";
        var age = p.Age < 23 ? "A17_22" : p.Age < 30 ? "A23_29" : p.Age < 35 ? "A30_34" : "A35_PLUS";
        var margin = gap < 21 ? "G0_20" : gap < 51 ? "G21_50" : gap < 91 ? "G51_90" : "G91_PLUS";
        return family + "|" + age + "|" + margin;
    }

    // Postes de la formule au meilleur niveau, dans l'ordre de priorité
    private List<string> Families((string Position, int Level)[] familiarity)
    {
        var mapped = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (position, level) in familiarity)
        {
            if (!PositionFamily.TryGetValue(position, out var family)) continue;
            // d'origine : le dernier côté lu écrase l'autre
            if (!_corrected || !mapped.TryGetValue(family, out var current) || level > current) mapped[family] = level;
        }
        if (mapped.Count == 0) return new List<string>();
        int max = mapped.Values.Max();
        return Priority.Where(p => mapped.TryGetValue(p, out var l) && l == max).ToList();
    }

    private double Predict(int[] projected, int important, List<string> positions, string key, double mt, bool rounded)
    {
        bool known = MmaxTables.Groups.TryGetValue(key, out var group);
        var levels = new int[MtTables.Codes.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            if (MtTables.Codes[i] == "imp") { levels[i] = Level(important); continue; }
            int slot = _levelSlot[i];
            int code = _deltaCode[slot];
            double delta = 0;
            if (code >= 0)
                delta = known ? (group.Sums[code] + MmaxTables.Prior * MmaxTables.GlobalDelta[code]) / (group.N + MmaxTables.Prior)
                              : MmaxTables.GlobalDelta[code];
            int adjusted = Math.Max(1, Math.Min(20, (int)Math.Round(projected[slot] + delta)));
            levels[i] = Level(adjusted);
        }
        double? m = Level100(positions, levels);
        if (rounded && m is double whole) m = (int)(whole + 0.5);
        double estimate = Math.Max(1.0, Math.Min(100.0, (m ?? mt) + MmaxTables.Offset));
        double q10 = known ? group.Q10 : 0, q90 = known ? group.Q90 : 0;
        double width = Math.Max(1.0, (q90 - q10) / 2.0) * MmaxTables.Spread;
        return Math.Max(Math.Max(1.0, Math.Min(100.0, estimate + width)), mt);
    }

    private static int Level(int v) => v == 0 ? 10 : Math.Max(1, Math.Min(20, v));

    // Note d'un profil d'attributs (sans variation apprise)
    public int? NoteOf(MmaxPlayer p)
    {
        var levels = MtTables.Codes.Select((c, i) => Level(p.Attributes[_levelSlot[i]])).ToArray();
        return Level100(Families(p.Familiarity), levels) is double v ? (int)(v + 0.5) : null;
    }

    // Meilleur niveau parmi les postes, ramené sur 100, sans arrondi
    private double? Level100(List<string> positions, int[] levels)
    {
        double best = double.MinValue;
        foreach (var position in positions)
        {
            var w = MtTables.Weights[position];
            double score = 0;
            for (int i = 0; i < levels.Length; i++) score += w[i] * _curves[i][levels[i] - 1];
            var u = _uniform[position];
            double x = 1;
            for (int level = 1; level < 20; level++)
            {
                double low = u[level], next = u[level + 1];
                if ((score - low) * (score - next) <= 0)
                {
                    x = next == low ? level : level + (score - low) / (next - low);
                    break;
                }
                if (level == 19) x = 20;
            }
            x = Math.Max(1, Math.Min(20, x));
            if (x > best) best = x;
        }
        if (best == double.MinValue) return null;
        return Math.Max(1.0, Math.Min(100.0, best * 5));
    }
}
