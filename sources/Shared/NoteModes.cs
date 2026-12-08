// Contrat partagé des vues de note : NA (niveau actuel sur 20, note principale) et GEN (/99).
// Unité interne : points sur 100, avec décimales. NA = valeur / 5 ; le calcul en jeu fournit la valeur non
// arrondie (colonnes na10 et pot10), un ancien fichier de notes la note entière. Le GEN suit les bandes de NA.
// MT3 applique une calibration d'affichage au GEN des joueurs de champ uniquement.
// Partagé par FM27Explorer (tableaux) et FMAlexjvScoutMetaFM27 (aperçu + fiche).
//
// v141 : surcharge OPTIONNELLE par fm27_notes_display.json (bandes NA->GEN et palette GEN).
// Fichier absent, illisible ou invalide : valeurs par-defaut scellees (fail-closed).
using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace FMAlexjvScoutMt;

internal static class NoteModes
{
    internal static string Mode = "off";  // off | na | gen
    private static string SelectedEngine = "ultime";

    private static MtRepository _world;
    private static bool _worldResolved;

    // Injection optionnelle (plugins) ; sinon chargement paresseux depuis le même TSV.
    internal static void Bind(MtRepository repo)
    {
        if (repo != null) { _world = repo; _worldResolved = true; }
    }

    private static MtRepository World
    {
        get
        {
            if (!_worldResolved)
            {
                _worldResolved = true;
                try
                {
                    var dir = BepInEx.Paths.ConfigPath;
                    _world = MtRepository.Load(Path.Combine(dir, "fm27_notes.tsv"),
                                               Path.Combine(dir, "fm27_notes.meta.json"));
                }
                catch { _world = MtRepository.Empty; }
            }
            return _world != null && _world.ValuesValid ? _world : null;
        }
    }

    // false : un fichier existe mais n'a pas pu être lu ; ce qu'il règle reste en l'état (v220)
    internal static bool Load()
    {
        string[] lignes = null;
        try { lignes = Lecture.Lignes(Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt")); }
        catch (Exception e) when (Lecture.Absent(e)) { }
        catch { return false; }
        Mode = "off";
        SelectedEngine = "ultime";
        EnglishLabels = false;
        bool modeSeen = false, engineSeen = false;
        if (lignes != null)
            foreach (var raw in lignes)
            {
                var t = raw.Trim();
                if (!modeSeen && t.StartsWith("note_mode=", StringComparison.Ordinal))
                {
                    var v = t.Substring("note_mode=".Length).Trim().ToLowerInvariant();
                    if (v == "off" || v == "na" || v == "gen") Mode = v;
                    else if (v == "mt" || v == "na /20") Mode = "na";   // l'ancienne vue MT donne le NA
                    else if (v == "gen /99") Mode = "gen";
                    else if (v == "désactivé" || v == "désactivé (mt)") Mode = "off";
                    modeSeen = true;
                }
                if (t.StartsWith("libelles=", StringComparison.Ordinal))   // v240 : titres de colonnes (fr : NA, GEN, RG ; en : CUR, OVR, RNK)
                    EnglishLabels = t.Substring("libelles=".Length).Trim().ToLowerInvariant() == "en";
                if (!engineSeen && t.StartsWith("mt_engine=", StringComparison.Ordinal))
                {
                    var v = t.Substring("mt_engine=".Length).Trim().ToLowerInvariant();
                    if (v == "v1" || v == "ultime" || v == "mt3") SelectedEngine = v;
                    engineSeen = true;
                }
            }
        return LoadDisplayOverride();
    }

    // v240 : titres en anglais pour un jeu en anglais : NA -> CUR (niveau actuel), GEN -> OVR, POT inchangé, RG -> RNK
    internal static bool EnglishLabels;

    internal static string Title(string field, string fallback)
    {
        if (Mode == "off") return fallback;
        if (field == "note") return Mode == "na" ? (EnglishLabels ? "CUR" : "NA") : (EnglishLabels ? "OVR" : "GEN");
        if (field == "mmax_p90") return "POT";
        if (field == "rg" && EnglishLabels) return "RNK";
        return fallback;
    }

    // Infobulles courtes (decision du 03/12) : plus de long texte explicatif.
    // Le libelle suit le mode actif ; POT et RG gardent leur libelle fixe.
    internal static string Hint(string field, string fallback)
    {
        if (EnglishLabels)
        {
            if (field == "rg") return "Rank (player level compared with the league)";
            if (field == "mmax_p90") return "Potential";
            if (field == "note") return Mode == "gen" ? "Overall" : "Current level";
            return fallback;
        }
        if (field == "rg") return "Rang (Niveau du joueur par rapport au championnat)";
        if (field == "mmax_p90") return "Potentiel";
        if (field == "note") return Mode == "gen" ? "General" : "Niveau actuel";
        return fallback;
    }

    internal static bool IsDisplayModeColumn(string field) =>
        string.Equals(field, "note", StringComparison.OrdinalIgnoreCase)
        || string.Equals(field, "mmax_p90", StringComparison.OrdinalIgnoreCase)
        || string.Equals(field, "rg", StringComparison.OrdinalIgnoreCase);

    internal static bool IsScoutDataEnabled => Mode != "off";

    internal static bool ShouldDisplayColumn(string field) =>
        IsScoutDataEnabled || !IsDisplayModeColumn(field);

    internal static float Display(string field, float note, int personIndex = -1)
    {
        if (!IsScoutDataEnabled && IsDisplayModeColumn(field)) return float.NaN;
        if (float.IsNaN(note)) return note;
        if (Mode == "na" && (field == "note" || field == "mmax_p90"))
            return (float)Na(note); // xx,x uniquement
        if (Mode == "gen" && (field == "note" || field == "mmax_p90"))
        {
            int g = GenForDisplay(field, note, personIndex);
            return g < 0 ? float.NaN : g;   // fail-closed : aucune valeur affichée
        }
        return note;
    }

    // Percentile adapte a la surface : gardien -> population GK, champ -> monde.
    internal static double PercentileFor(MtRepository repo, int personIndex, double value)
    {
        if (repo == null) return double.NaN;
        return personIndex >= 0 && repo.IsGoalkeeper(personIndex)
            ? repo.PercentileInGoalkeepers(value)
            : repo.PercentileInWorld(value);
    }

    // ---- Table GEN/NA et palette (defauts scelles v137/v139, surcharge JSON possible) --------

    private struct GenBand
    {
        internal double NaLo, NaHi;
        internal int GenLo, GenHi;
        internal GenBand(double a, double b, int c, int d) { NaLo = a; NaHi = b; GenLo = c; GenHi = d; }
    }

    private static readonly GenBand[] DefaultBands =
    {
        new GenBand(18.0, 20.0, 95, 99), new GenBand(16.0, 17.9, 90, 94),
        new GenBand(15.0, 15.9, 85, 89), new GenBand(14.0, 14.9, 80, 85),
        new GenBand(13.0, 13.9, 75, 79), new GenBand(12.0, 12.9, 70, 74),
        new GenBand(11.0, 11.9, 65, 69), new GenBand(10.0, 10.9, 60, 65),
        new GenBand(9.0, 9.9, 55, 59),   new GenBand(8.0, 8.9, 50, 54),
        new GenBand(7.0, 7.9, 45, 49),   new GenBand(6.0, 6.9, 40, 45),
        new GenBand(5.0, 5.9, 35, 39),   new GenBand(4.0, 4.9, 30, 34),
        new GenBand(3.0, 3.9, 25, 29),   new GenBand(2.0, 2.9, 20, 25),
        new GenBand(1.0, 1.9, 15, 19),   new GenBand(0.0, 0.9, 10, 14),
    };

    private static GenBand[] _bands = DefaultBands;
    private static string _c90 = "#00B600", _c85 = "#00DA00", _c80 = "#00FF00";
    private static string _ygFrom = "#00FF00", _ygTo = "#DADA00";
    private static string _c60 = "#FFFF00", _c50 = "#EF6C00", _c0 = "#C62828";

    // NA : 7 paliers (percentile >= min -> couleur), ordre decroissant.
    private struct NaStep { internal double Min; internal string Color; }
    private static readonly NaStep[] DefaultNa =
    {
        new NaStep { Min = 99, Color = "#00B600" }, new NaStep { Min = 95, Color = "#00DA00" },
        new NaStep { Min = 85, Color = "#00FF00" }, new NaStep { Min = 70, Color = "#DADA00" },
        new NaStep { Min = 50, Color = "#FFFF00" }, new NaStep { Min = 30, Color = "#FFFFFF" },
        new NaStep { Min = 0,  Color = "#A6A6A6" },
    };
    private static NaStep[] _na = DefaultNa;

    // RG : seuils S/A/B/C/D (E = en dessous de D) et couleurs S/A/B/C/D/E.
    private static readonly string[] RgLetters = { "S", "A", "B", "C", "D", "E" };
    private static readonly int[] DefaultRgThresholds = { 95, 85, 60, 35, 15 };
    private static readonly string[] DefaultRgColors =
        { "#00B600", "#00DA00", "#00FF00", "#DADA00", "#EF6C00", "#C62828" };
    private static int[] _rgThresholds = DefaultRgThresholds;
    private static string[] _rgColors = DefaultRgColors;

    internal static string NaColor(double percentile)
    {
        if (double.IsNaN(percentile)) return null;
        for (int i = 0; i < _na.Length; i++)
            if (percentile >= _na[i].Min) return _na[i].Color;
        return null;
    }

    internal static string RgColor(int code)
    {
        // Codes RG historiques : 5=S, 4=A, 3=B, 2=C, 1=D, 0=E (ordre inverse du tableau).
        int i = 5 - code;
        return i >= 0 && i < _rgColors.Length ? _rgColors[i] : null;
    }

    internal static int RgThreshold(string letter)
    {
        int i = Array.IndexOf(RgLetters, letter);
        return i >= 0 && i < _rgThresholds.Length ? _rgThresholds[i] : 0;
    }

    private static void ResetDisplayDefaults()
    {
        _bands = DefaultBands;
        _c90 = "#00B600"; _c85 = "#00DA00"; _c80 = "#00FF00";
        _ygFrom = "#00FF00"; _ygTo = "#DADA00";
        _c60 = "#FFFF00"; _c50 = "#EF6C00"; _c0 = "#C62828";
        _na = DefaultNa;
        _rgThresholds = DefaultRgThresholds;
        _rgColors = DefaultRgColors;
    }

    private static bool Hex(string s, out string hex)
    {
        hex = null;
        if (string.IsNullOrEmpty(s) || s.Length != 7 || s[0] != '#') return false;
        for (int i = 1; i < 7; i++)
            if (!Uri.IsHexDigit(s[i])) return false;
        hex = s.ToUpperInvariant();
        return true;
    }

    private static bool ReadHex(JsonElement obj, string key, out string value)
    {
        value = null;
        return obj.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.String
               && Hex(e.GetString(), out value);
    }

    private static bool LoadDisplayOverride()
    {
        byte[] octets;
        try { octets = Lecture.Octets(Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes_display.json")); }
        catch (Exception e) when (Lecture.Absent(e)) { ResetDisplayDefaults(); return true; }
        catch { return false; }   // couleurs en cours gardées
        ResetDisplayDefaults();
        ApplyDisplay(octets);
        return true;
    }

    // Contenu invalide : valeurs par défaut
    private static void ApplyDisplay(byte[] octets)
    {
        try
        {
            using var doc = JsonDocument.Parse(octets);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("schema", out var schema)
                || schema.ValueKind != JsonValueKind.String
                || schema.GetString() != "fm27-note-display-v1") return;
            if (root.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.False) return;

            GenBand[] bands = null;
            if (root.TryGetProperty("genBands", out var arr) && arr.ValueKind == JsonValueKind.Array
                && arr.GetArrayLength() == DefaultBands.Length)
            {
                bands = new GenBand[DefaultBands.Length];
                int i = 0;
                foreach (var el in arr.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object
                        || !el.TryGetProperty("naLo", out var a) || a.ValueKind != JsonValueKind.Number
                        || !el.TryGetProperty("naHi", out var b) || b.ValueKind != JsonValueKind.Number
                        || !el.TryGetProperty("genLo", out var c) || c.ValueKind != JsonValueKind.Number
                        || !el.TryGetProperty("genHi", out var d) || d.ValueKind != JsonValueKind.Number) return;
                    double lo = a.GetDouble(), hi = b.GetDouble();
                    int glo = c.GetInt32(), ghi = d.GetInt32();
                    if (lo < 0 || hi > 20 || lo > hi || glo < 1 || ghi > 99 || glo > ghi) return;
                    // Ordre laisse à l'utilisateur : la table par défaut est decroissante
                    // et les bornes repetees (85/65/45/25) sont voulues.
                    bands[i++] = new GenBand(lo, hi, glo, ghi);
                }
            }

            string c90, c85, c80, ygFrom, ygTo, c60, c50, c0;
            if (!root.TryGetProperty("colors", out var col) || col.ValueKind != JsonValueKind.Object) return;
            if (!ReadHex(col, "g90", out c90) || !ReadHex(col, "g85", out c85)
                || !ReadHex(col, "g80", out c80) || !ReadHex(col, "ygFrom", out ygFrom)
                || !ReadHex(col, "ygTo", out ygTo) || !ReadHex(col, "g60", out c60)
                || !ReadHex(col, "g50", out c50) || !ReadHex(col, "g0", out c0)) return;

            // NA : palier optionnel ; 7 entrees min decroissant, derniere a 0.
            NaStep[] na = null;
            if (root.TryGetProperty("naPalette", out var naArr) && naArr.ValueKind == JsonValueKind.Array
                && naArr.GetArrayLength() == DefaultNa.Length)
            {
                na = new NaStep[DefaultNa.Length];
                int j = 0;
                foreach (var el in naArr.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object
                        || !el.TryGetProperty("min", out var mn) || mn.ValueKind != JsonValueKind.Number
                        || !ReadHex(el, "color", out var clr)) return;
                    double min = mn.GetDouble();
                    if (min < 0 || min > 100 || (j > 0 && min >= na[j - 1].Min)) return;
                    na[j++] = new NaStep { Min = min, Color = clr };
                }
            }

            // RG : seuils et couleurs optionnels (6 lettres S..E).
            int[] thresholds = DefaultRgThresholds;
            string[] rgColors = DefaultRgColors;
            if (root.TryGetProperty("rg", out var rg) && rg.ValueKind == JsonValueKind.Object)
            {
                if (rg.TryGetProperty("thresholds", out var th) && th.ValueKind == JsonValueKind.Object)
                {
                    thresholds = new int[5];
                    for (int k = 0; k < 5; k++)
                    {
                        if (!th.TryGetProperty(RgLetters[k], out var t)
                            || t.ValueKind != JsonValueKind.Number) return;
                        thresholds[k] = t.GetInt32();
                        if (thresholds[k] < 0 || thresholds[k] > 100) return;
                        if (k > 0 && thresholds[k] >= thresholds[k - 1]) return;
                    }
                }
                if (rg.TryGetProperty("colors", out var rgc) && rgc.ValueKind == JsonValueKind.Object)
                {
                    rgColors = new string[6];
                    for (int k = 0; k < 6; k++)
                        if (!ReadHex(rgc, RgLetters[k], out rgColors[k])) return;
                }
            }

            _bands = bands ?? DefaultBands;
            _c90 = c90; _c85 = c85; _c80 = c80;
            _ygFrom = ygFrom; _ygTo = ygTo;
            _c60 = c60; _c50 = c50; _c0 = c0;
            _na = na ?? DefaultNa;
            _rgThresholds = thresholds;
            _rgColors = rgColors;
        }
        catch { ResetDisplayDefaults(); }
    }

    // Table LITTERALE demandee (v137) : chaque bande NA -> bande GEN. Les bornes qui se
    // repetent (85, 65, 45, 25) sont conservees telles quelles.
    // Le GEN est tire de la bande NA : NA 14,0 -> 80 (bande 85-80), NA 17,0 -> 92.
    // NA affiché (une décimale) à partir de la valeur sur 100
    internal static double Na(double value) => Math.Round(value / 5.0, 1, MidpointRounding.AwayFromZero);

    internal static int Gen(double value, int personIndex = -1)
    {
        // On lit la bande du NA affiché et on positionne GEN dans la bande au prorata.
        // Aucun percentile, aucune dependance TSV.
        double na = Na(value);
        for (int i = 0; i < _bands.Length; i++)
        {
            var b = _bands[i];
            if (na < b.NaLo || na > b.NaHi) continue;
            int span = (int)Math.Round((na - b.NaLo) / (b.NaHi - b.NaLo) * (b.GenHi - b.GenLo),
                                       MidpointRounding.AwayFromZero);
            return Math.Max(1, Math.Min(99, b.GenLo + span));
        }
        return Math.Max(1, Math.Min(99, (int)Math.Round(value)));
    }

    private static int GenForDisplay(string field, double value, int personIndex)
    {
        int gen = Gen(value, personIndex);
        if (SelectedEngine != "mt3" || field != "note" || personIndex < 0) return gen;

        var repo = World;
        if (repo == null || !repo.ValuesValid || !repo.TryGetMt(personIndex, out _)
            || repo.IsGoalkeeper(personIndex)) return gen;

        return Math.Min(99, gen + 8);
    }

    // Palette GEN v139 (defaut) : 99-90 #00B600 | 89-85 #00DA00 | 84-80 #00FF00 |
    // 79-70 degrade #00FF00 -> #DADA00 | 69-60 #FFFF00 | 59-50 #EF6C00 | 49- #C62828.
    internal static string ColorGen(int gen)
    {
        if (gen >= 90) return _c90;
        if (gen >= 85) return _c85;
        if (gen >= 80) return _c80;
        if (gen >= 70) return GenYellowGreen(gen);
        if (gen >= 60) return _c60;
        if (gen >= 50) return _c50;
        return _c0;
    }

    // 79 -> _ygFrom, 70 -> _ygTo, interpolation lineaire des composantes R/G.
    private static string GenYellowGreen(int gen)
    {
        int t = Math.Max(0, Math.Min(9, 79 - gen));
        int fr = Convert.ToInt32(_ygFrom.Substring(1, 2), 16);
        int fg = Convert.ToInt32(_ygFrom.Substring(3, 2), 16);
        int tr = Convert.ToInt32(_ygTo.Substring(1, 2), 16);
        int tg = Convert.ToInt32(_ygTo.Substring(3, 2), 16);
        int r = (int)Math.Round(fr + (tr - fr) * t / 9.0, MidpointRounding.AwayFromZero);
        int g = (int)Math.Round(fg + (tg - fg) * t / 9.0, MidpointRounding.AwayFromZero);
        return "#" + r.ToString("X2", CultureInfo.InvariantCulture)
                   + g.ToString("X2", CultureInfo.InvariantCulture) + "00";
    }

    internal static string Color(string field, double value, int personIndex = -1)
    {
        if (!IsScoutDataEnabled && IsDisplayModeColumn(field)) return null;
        int g = GenForDisplay(field, value, personIndex);
        return g < 0 ? null : ColorGen(g);
    }

    // Cle de tri unique, identique dans les deux chemins de tri (ProcessSortingDataChanged et
    // reordonnancement des longues listes). Elle suit TOUJOURS la valeur affichée.
    // missing = vrai pour une valeur absente (POT vide chez un gardien, TSV invalide).
    internal static int SortKey(string field, float note, out bool missing, int personIndex = -1)
    {
        if (!IsScoutDataEnabled && IsDisplayModeColumn(field))
        {
            missing = true;
            return 0;
        }
        missing = float.IsNaN(note);
        if (missing) return 0;
        if (Mode == "na" && (field == "note" || field == "mmax_p90"))
            return (int)Math.Round(Na(note) * 10.0);
        if (Mode == "gen" && (field == "note" || field == "mmax_p90"))
        {
            int g = GenForDisplay(field, note, personIndex);
            missing = g < 0;
            return missing ? 0 : g;
        }
        return (int)Math.Round(note);
    }

    internal static string FormatNA(double value)
        => Na(value).ToString("F1", CultureInfo.GetCultureInfo("fr-FR"));

    internal static string FormatValue(string field, double value, int personIndex = -1)
    {
        if (!IsScoutDataEnabled && IsDisplayModeColumn(field)) return string.Empty;
        if (Mode == "na") return FormatNA(value);
        if (Mode == "gen")
        {
            int g = GenForDisplay(field, value, personIndex);
            return g < 0 ? "?" : g.ToString(CultureInfo.InvariantCulture);
        }
        return string.Empty;
    }
}
