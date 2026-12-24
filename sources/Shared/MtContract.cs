// Contrat MT v1 - couche pure, sans dependance BepInEx / Unity / Il2Cpp.
//
// Regles structurantes :
//   - les seuils de percentile sont des DONNEES (metadata), jamais des constantes de production ;
//   - 67 / 61 / 55 / 48 / 41 ne sont que des temoins de la campagne 2026-11-19, utilises par les tests ;
//   - toute metadata absente, illisible, incomplete, non monotone ou liee a un autre TSV est
//     FAIL-CLOSED : la valeur MT reste visible, la couleur n'est pas produite, un diagnostic
//     explicite est retourne ; aucun repli silencieux, aucun recalcul de percentile au runtime.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FMAlexjvScoutMt;

internal enum MtBand
{
    Missing = 0,
    Bottom20 = 1,
    Lower = 2,
    Middle = 3,
    Top20 = 4,
    Top5 = 5,
    Top1 = 6,
}

internal enum MtSurface
{
    None = 0,
    TableColumn = 1,
    ProfileBadge = 2,
    TacticsRightTable = 3,
    SearchColumn = 4,
}

internal sealed class MtThresholds
{
    public int P99 { get; }
    public int P95 { get; }
    public int P80 { get; }
    public int P50 { get; }
    public int P20 { get; }

    public MtThresholds(int p99, int p95, int p80, int p50, int p20)
    {
        if (p99 < p95 || p95 < p80 || p80 < p50 || p50 < p20)
            throw new ArgumentException("MT_THRESHOLDS_NOT_MONOTONIC");
        if (p20 < 0 || p99 > 100)
            throw new ArgumentException("MT_THRESHOLDS_OUT_OF_RANGE");
        P99 = p99;
        P95 = p95;
        P80 = p80;
        P50 = p50;
        P20 = p20;
    }

    public int[] ToArray() => new[] { P99, P95, P80, P50, P20 };
}

internal sealed class MtMetadata
{
    public const string CurrentSchema = "mt-v2-thresholds";
    public const string CurrentTiePolicy = "NEAREST_RANK_ASC";

    public string Schema { get; set; } = "";
    public string TsvSha256 { get; set; } = "";
    public int PlayerCount { get; set; }
    public int P99 { get; set; }
    public int P95 { get; set; }
    public int P80 { get; set; }
    public int P50 { get; set; }
    public int P20 { get; set; }
    public string TiePolicy { get; set; } = "";
    public string GeneratedAtUtc { get; set; } = "";
    public string ModelVersion { get; set; } = "";
    public bool IsValid { get; set; }
    public string Diagnostic { get; set; } = "MT_METADATA_MISSING";

    public MtThresholds Thresholds =>
        IsValid ? new MtThresholds(P99, P95, P80, P50, P20) : null;
}

internal static class MtContract
{
    public const string TiePolicyNearestRankAsc = MtMetadata.CurrentTiePolicy;

    // Colonnes du fichier de notes : NA et POT en dixièmes (141 = 14,1 sur 20), soit 70,5 points sur 100
    public const string NaTenths = "na10", PotTenths = "pot10";
    // v251 : 1 = gardien, 0 = joueur de champ. Absente (fichiers plus anciens, notes hors jeu) : gardien = MMAX vide
    public const string Goalkeeper = "gardien";
    public static double FromTenths(double tenths) => tenths / 2.0;

    // ---------------------------------------------------------------------
    // Bandes de couleur
    // ---------------------------------------------------------------------

    public static MtBand GetMtVisualBand(int mt, MtThresholds thresholds)
    {
        if (thresholds == null) return MtBand.Missing;
        if (mt >= thresholds.P99) return MtBand.Top1;
        if (mt >= thresholds.P95) return MtBand.Top5;
        if (mt >= thresholds.P80) return MtBand.Top20;
        if (mt >= thresholds.P50) return MtBand.Middle;
        if (mt >= thresholds.P20) return MtBand.Lower;
        return MtBand.Bottom20;
    }

    public static MtBand GetMtVisualBand(int? mt, MtThresholds thresholds)
        => mt.HasValue ? GetMtVisualBand(mt.Value, thresholds) : MtBand.Missing;

    // Palette ARGB stable. MISSING ne produit AUCUNE couleur (fail-closed).
    public static string MtStyleColor(MtBand band, MtSurface surface)
    {
        if (band == MtBand.Missing) return null;
        bool badge = surface == MtSurface.ProfileBadge;
        switch (band)
        {
            case MtBand.Top1: return badge ? "#1E8E3EE6" : "#1E8E3EFF";
            case MtBand.Top5: return badge ? "#43A047E6" : "#43A047FF";
            case MtBand.Top20: return badge ? "#9E9D24E6" : "#9E9D24FF";
            case MtBand.Middle: return badge ? "#F9A825E6" : "#F9A825FF";
            case MtBand.Lower: return badge ? "#EF6C00E6" : "#EF6C00FF";
            case MtBand.Bottom20: return badge ? "#C62828E6" : "#C62828FF";
            default: return null;
        }
    }

    // Nouvelle echelle "monde" : MT et MMAX partagent la MEME distribution de reference.
    // 8 niveaux ; couleur + chiffre (accessibilite). Fail-closed : NaN => aucune couleur.
    public static string ScoutPercentileColor(double percentile)
    {
        if (double.IsNaN(percentile)) return null;
        if (percentile >= 99d) return "#1B5E20";   // vert profond
        if (percentile >= 95d) return "#2E7D32";   // vert
        if (percentile >= 85d) return "#388E3C";   // vert clair
        if (percentile >= 70d) return "#F9A825";   // jaune
        if (percentile >= 50d) return "#FDE68A";   // jaune clair
        if (percentile >= 30d) return "#FFFFFF";   // blanc
        if (percentile >= 15d) return "#9E9E9E";   // gris
        return "#424242";                          // gris fonce
    }

    // Texte sombre sur fond clair, blanc sur fond sombre : contraste suffisant partout.
    public static string ScoutPercentileTextColor(double percentile)
        => double.IsNaN(percentile) || percentile >= 85d || percentile < 15d ? "#FFFFFF" : "#212121";

    // Palette FM "couleur du texte des attributs" pour les cellules MT / MMAX.
    // Valeurs extraites des preferences FM27 (approximation de capture, tres proches).
    // Le fond reste vide : seul le chiffre est colore, comme un attribut natif.
    public static string ScoutAttributeTextColor(double percentile)
        => NoteModes.NaColor(percentile);   // palette NA surchargeable (v141)

    // RG avec la meme palette d'attributs FM (texte seulement).
    // S=elite, A=tres bon, B=bon, C=moyen, D=correct, E=inadapte.
    public static string RgAttributeTextColor(int code)
        => NoteModes.RgColor(code);   // palette RG surchargeable (v141)

    // RG : S vert profond, A vert, B vert clair, C jaune, D orange, E rouge.
    public static string RgScoutColor(int code)
    {
        switch (code)
        {
            case 5: return "#1B5E20";
            case 4: return "#2E7D32";
            case 3: return "#81C784";
            case 2: return "#F9A825";
            case 1: return "#EF6C00";
            case 0: return "#C62828";
            default: return null;
        }
    }

    // Resolution complete et fail-closed : pas de valeur => pas de couleur ;
    // metadata absente/invalide => pas de couleur + diagnostic explicite.
    public static bool TryResolveColor(int? mt, MtMetadata metadata, MtSurface surface,
        out string color, out string diagnostic)
    {
        color = null;
        if (!mt.HasValue)
        {
            diagnostic = "MT_VALUE_MISSING";
            return false;
        }
        if (metadata == null)
        {
            diagnostic = "MT_METADATA_MISSING";
            return false;
        }
        if (!metadata.IsValid)
        {
            diagnostic = string.IsNullOrEmpty(metadata.Diagnostic)
                ? "MT_METADATA_INVALID" : metadata.Diagnostic;
            return false;
        }
        var band = GetMtVisualBand(mt.Value, metadata.Thresholds);
        color = MtStyleColor(band, surface);
        if (color == null)
        {
            diagnostic = "MT_COLOR_UNAVAILABLE";
            return false;
        }
        diagnostic = "";
        return true;
    }

    // ---------------------------------------------------------------------
    // Metadata : lecture stricte du contrat
    // ---------------------------------------------------------------------

    public static bool TryParseMetadata(string json, out MtMetadata metadata, out string diagnostic)
    {
        metadata = new MtMetadata();
        diagnostic = "MT_METADATA_UNREADABLE";
        if (string.IsNullOrWhiteSpace(json)) return false;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch { return false; }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            if (!TryString(root, "schema", out var schema))
                return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:schema");
            if (!string.Equals(schema, MtMetadata.CurrentSchema, StringComparison.Ordinal))
                return Fail(metadata, out diagnostic, "MT_METADATA_SCHEMA_UNSUPPORTED:" + schema);

            if (!TryString(root, "tsvSha256", out var sha))
                return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:tsvSha256");
            if (!IsSha256Hex(sha))
                return Fail(metadata, out diagnostic, "MT_METADATA_TSV_SHA_INVALID");

            if (!TryInt(root, "playerCount", out var playerCount))
                return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:playerCount");
            if (playerCount <= 0)
                return Fail(metadata, out diagnostic, "MT_METADATA_PLAYER_COUNT_INVALID");

            if (!TryInt(root, "p99", out var p99)) return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:p99");
            if (!TryInt(root, "p95", out var p95)) return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:p95");
            if (!TryInt(root, "p80", out var p80)) return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:p80");
            if (!TryInt(root, "p50", out var p50)) return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:p50");
            if (!TryInt(root, "p20", out var p20)) return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:p20");

            MtThresholds thresholds;
            try { thresholds = new MtThresholds(p99, p95, p80, p50, p20); }
            catch (ArgumentException ex) { return Fail(metadata, out diagnostic, ex.Message); }

            if (!TryString(root, "tiePolicy", out var tiePolicy))
                return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:tiePolicy");
            if (!string.Equals(tiePolicy, MtMetadata.CurrentTiePolicy, StringComparison.Ordinal))
                return Fail(metadata, out diagnostic, "MT_METADATA_TIE_POLICY_UNSUPPORTED:" + tiePolicy);

            if (!TryString(root, "generatedAtUtc", out var generated))
                return Fail(metadata, out diagnostic, "MT_METADATA_FIELD_MISSING:generatedAtUtc");
            if (!DateTimeOffset.TryParse(generated, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _))
                return Fail(metadata, out diagnostic, "MT_METADATA_GENERATED_AT_INVALID");

            if (!TryString(root, "modelVersion", out var modelVersion) || string.IsNullOrWhiteSpace(modelVersion))
                return Fail(metadata, out diagnostic, "MT_METADATA_MODEL_VERSION_MISSING");

            metadata = new MtMetadata
            {
                Schema = schema,
                TsvSha256 = sha.ToLowerInvariant(),
                PlayerCount = playerCount,
                P99 = thresholds.P99,
                P95 = thresholds.P95,
                P80 = thresholds.P80,
                P50 = thresholds.P50,
                P20 = thresholds.P20,
                TiePolicy = tiePolicy,
                GeneratedAtUtc = generated,
                ModelVersion = modelVersion,
                IsValid = true,
                Diagnostic = "",
            };
            diagnostic = "";
            return true;
        }
    }

    public static string SerializeMetadata(MtMetadata metadata)
    {
        if (metadata == null) throw new ArgumentNullException(nameof(metadata));
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append('"').Append("schema").Append("\":").Append(JsonSerializer.Serialize(metadata.Schema ?? ""));
        Append(sb, "tsvSha256", metadata.TsvSha256);
        sb.Append(",\"playerCount\":").Append(metadata.PlayerCount.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"p99\":").Append(metadata.P99.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"p95\":").Append(metadata.P95.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"p80\":").Append(metadata.P80.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"p50\":").Append(metadata.P50.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"p20\":").Append(metadata.P20.ToString(CultureInfo.InvariantCulture));
        Append(sb, "tiePolicy", metadata.TiePolicy);
        Append(sb, "generatedAtUtc", metadata.GeneratedAtUtc);
        Append(sb, "modelVersion", metadata.ModelVersion);
        sb.Append('}');
        return sb.ToString();

        static void Append(StringBuilder target, string name, string value)
        {
            target.Append(',').Append('"').Append(name).Append("\":")
                .Append(JsonSerializer.Serialize(value ?? ""));
        }
    }

    // ---------------------------------------------------------------------
    // Percentiles : NEAREST_RANK_ASC (rang = ceil(p/100 * N), index rang-1)
    // ---------------------------------------------------------------------

    public static int[] ComputePercentiles(int[] values)
    {
        if (values == null || values.Length == 0)
            throw new ArgumentException("MT_VALUES_EMPTY");
        var sorted = (int[])values.Clone();
        Array.Sort(sorted);
        int n = sorted.Length;
        return new[] { Rank(sorted, n, 99), Rank(sorted, n, 95), Rank(sorted, n, 80), Rank(sorted, n, 50), Rank(sorted, n, 20) };
    }

    private static int Rank(int[] sorted, int n, int percentile)
    {
        int rank = (int)Math.Ceiling(percentile / 100.0 * n);
        if (rank < 1) rank = 1;
        if (rank > n) rank = n;
        return sorted[rank - 1];
    }

    // ---------------------------------------------------------------------
    // Fiche joueur / tri / recyclage
    // ---------------------------------------------------------------------

    public static string FormatProfileMtLabel(int? mt)
        => mt.HasValue ? "MT " + mt.Value.ToString(CultureInfo.InvariantCulture) : null;

    // Nouveau libelle fiche : MT + segments optionnels MMAX / RG.
    // Couche pure, aucun hook : les segments absents sont omis (jamais "0" invente).
    public static string FormatProfileScoutLabel(int? mt, int? mmax, int? rg)
    {
        if (!mt.HasValue) return null;
        var parts = new System.Collections.Generic.List<string>(3) { "MT " + mt.Value.ToString(CultureInfo.InvariantCulture) };
        if (mmax.HasValue) parts.Add("MMAX " + mmax.Value.ToString(CultureInfo.InvariantCulture));
        if (rg.HasValue && rg.Value >= 0 && rg.Value <= 5)
            parts.Add("RG " + "EDCBAS"[rg.Value]);
        return string.Join(" \u00B7 ", parts);
    }

    // Ligne d'information sous les pastilles : marge MT -> MMAX + niveau RG.
    // Rich text pour colorer seulement la lettre RG (la marge reste blanche).
    public static string FormatProfileExtra(int? mt, int? mmax, int? rg)
    {
        var parts = new System.Collections.Generic.List<string>(2);
        if (mt.HasValue && mmax.HasValue)
        {
            int gap = mmax.Value - mt.Value;
            parts.Add("Marge " + (gap >= 0 ? "+" : "") + gap.ToString(CultureInfo.InvariantCulture));
        }
        if (rg.HasValue && rg.Value >= 0 && rg.Value <= 5)
        {
            var color = RgAttributeTextColor(rg.Value);
            parts.Add("<color=" + color + ">RG " + "EDCBAS"[rg.Value] + "</color>");
        }
        return parts.Count == 0 ? null : string.Join(" \u00B7 ", parts);
    }

    public static bool IsProfileMtLabel(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (!text.StartsWith("MT ", StringComparison.Ordinal)) return false;
        if (text.StartsWith("META", StringComparison.Ordinal)) return false;
        var digits = text.Substring(3);
        if (digits.Length == 0 || digits.Length > 3) return false;
        foreach (var c in digits) if (c < '0' || c > '9') return false;
        return true;
    }

    // Tri numerique MT. Les valeurs absentes restent en fin de liste, quel que soit le sens.
    public static int CompareMt(int? left, int? right, bool ascending)
    {
        if (!left.HasValue && !right.HasValue) return 0;
        if (!left.HasValue) return 1;
        if (!right.HasValue) return -1;
        int cmp = left.Value.CompareTo(right.Value);
        return ascending ? cmp : -cmp;
    }

    // Cellule recyclee : toute absence de valeur doit ecrire une valeur nulle explicite,
    // jamais conserver le contenu de la ligne precedente.
    public static int? CellValueFor(int? mt) => mt;

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static bool Fail(MtMetadata metadata, out string diagnostic, string reason)
    {
        metadata.IsValid = false;
        metadata.Diagnostic = reason;
        diagnostic = reason;
        return false;
    }

    private static bool TryString(JsonElement root, string name, out string value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var element)) return false;
        if (element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString();
        return value != null;
    }

    private static bool TryInt(JsonElement root, string name, out int value)
    {
        value = 0;
        if (!root.TryGetProperty(name, out var element)) return false;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static bool IsSha256Hex(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (var c in value)
            if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
}
