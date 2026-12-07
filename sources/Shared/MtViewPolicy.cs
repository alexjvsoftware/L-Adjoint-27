// Politique d'affichage MT par ecran - couche pure, sans dependance BepInEx / Unity.
//
// Regle : fail-closed. Un ecran non reconnu n'affiche NI colonne MT NI badge MT.
// Ecrans autorises :
//   - Effectif : Vue d'ensemble, Equipe premiere, OM2, U19  -> colonne MT (position 1)
//   - Tactiques : tableau de droite uniquement               -> colonne MT, terrain jamais touche
//   - Recherche joueurs / BDD                                -> colonne MT, tri numerique
//   - Fiche joueur                                           -> badge MT (remplace META)
// Interdits : Prets, Apercu rapide, terrain tactique, tout ecran inconnu.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FMAlexjvScoutMt;

internal static class MtViewPolicy
{
    public static string Normalize(string viewKey)
    {
        if (string.IsNullOrWhiteSpace(viewKey)) return "";
        var decomposed = viewKey.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        bool lastDash = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            char n = c;
            if (n >= 'A' && n <= 'Z') n = (char)(n + 32);
            bool keep = (n >= 'a' && n <= 'z') || (n >= '0' && n <= '9');
            if (keep)
            {
                sb.Append(n);
                lastDash = false;
            }
            else if (!lastDash && sb.Length > 0)
            {
                sb.Append('-');
                lastDash = true;
            }
        }
        var result = sb.ToString();
        return result.Trim('-');
    }

    public static MtSurface Resolve(string viewKey)
    {
        var key = Normalize(viewKey);
        if (key.Length == 0) return MtSurface.None;

        // Les exclusions sont evaluees avant toute inclusion.
        if (Contains(key, "quick-preview") || Contains(key, "quickpreview") ||
            Contains(key, "apercu-rapide") || key == "apercu")
            return MtSurface.None;
        if (Contains(key, "loan") || Contains(key, "pret") || Contains(key, "prêt"))
            return MtSurface.None;
        if (Contains(key, "pitch") || Contains(key, "terrain"))
            return MtSurface.None;

        if (Contains(key, "tactic") || Contains(key, "tactique"))
            return MtSurface.TacticsRightTable;
        if (Contains(key, "search") || Contains(key, "recherche") ||
            Contains(key, "recrutement") || Contains(key, "base-de-donnees"))
            return MtSurface.SearchColumn;
        if (Contains(key, "profile") || Contains(key, "fiche"))
            return MtSurface.ProfileBadge;

        if (Contains(key, "overview") || Contains(key, "ensemble")) return MtSurface.TableColumn;
        if (Contains(key, "first-team") || Contains(key, "equipe-premiere") ||
            Contains(key, "premiere")) return MtSurface.TableColumn;
        if (Contains(key, "om2") || Contains(key, "om-2") || Contains(key, "equipe-2") ||
            Contains(key, "reserve")) return MtSurface.TableColumn;
        if (Contains(key, "u19") || Contains(key, "u-19") || Contains(key, "moins-de-19"))
            return MtSurface.TableColumn;

        return MtSurface.None;
    }

    public static bool AllowsColumn(string viewKey)
    {
        var surface = Resolve(viewKey);
        return surface == MtSurface.TableColumn
            || surface == MtSurface.TacticsRightTable
            || surface == MtSurface.SearchColumn;
    }

    public static bool AllowsProfileBadge(string viewKey)
        => Resolve(viewKey) == MtSurface.ProfileBadge;

    public static int ColumnPosition(string viewKey)
        => AllowsColumn(viewKey) ? 1 : 0;

    // Classification structurelle : le nom d'ecran quand il est fiable, sinon les
    // signatures de colonnes observees. Un tableau d'effectif principal (>= 8 colonnes,
    // >= 4 signaux) est accepte ; tout le reste est fail-closed.
    public static MtSurface Classify(IReadOnlyList<string> columnIds, string tableName)
    {
        var byName = Resolve(tableName);
        if (byName != MtSurface.None) return byName;

        if (columnIds == null) return MtSurface.None;
        if (IsLoansSignature(columnIds)) return MtSurface.None;
        if (IsPitchSignature(columnIds)) return MtSurface.None;
        if (IsQuickPreviewSignature(columnIds)) return MtSurface.None;
        if (IsSearchSignature(columnIds)) return MtSurface.SearchColumn;
        if (IsTacticsSignature(columnIds)) return MtSurface.TacticsRightTable;
        if (IsProfileSignature(columnIds)) return MtSurface.ProfileBadge;

        // Effectif principal : meme signature que FMDD (>= 8 colonnes, >= 4 signaux).
        if (IsMainSquadSignature(columnIds)) return MtSurface.TableColumn;
        return MtSurface.None;
    }

    public static bool IsLoansSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null) return false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n == "loan" || n.StartsWith("loan-", StringComparison.Ordinal)) return true;
            if (n == "pret" || n == "prets" || n == "prest" || n.StartsWith("pret-", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    public static bool IsSearchSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null) return false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n == "inf-recruitment" || n == "club-player-search" || n == "personsearch" ||
                n == "player-search" || n == "recruitment") return true;
        }
        return false;
    }

    public static bool IsTacticsSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null) return false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n == "ip-role" || n == "oop-role" || n == "tactic-ability" ||
                n == "tactical-effectiveness-gauge") return true;
        }
        return false;
    }

    public static bool IsPitchSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null) return false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n.Contains("pitch") || n.Contains("terrain") || n.Contains("formation-slot"))
                return true;
        }
        return false;
    }

    public static bool IsQuickPreviewSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null || columnIds.Count == 0 || columnIds.Count > 4) return false;
        bool portrait = false, rating = false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n == "portrait-name") portrait = true;
            if (n == "average-rating") rating = true;
        }
        return portrait && rating;
    }

    public static bool IsProfileSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null) return false;
        foreach (var id in columnIds)
        {
            var n = Normalize(id);
            if (n == "profile" || n == "player-profile" || n == "fiche-joueur") return true;
        }
        return false;
    }

    public static bool IsMainSquadSignature(IReadOnlyList<string> columnIds)
    {
        if (columnIds == null || columnIds.Count < 8) return false;
        string[] known = { "position", "portrait-name", "average-rating", "form", "minutes", "training-load" };
        int score = 0;
        foreach (var k in known)
            foreach (var id in columnIds)
                if (string.Equals(id, k, StringComparison.OrdinalIgnoreCase)) { score++; break; }
        return score >= 4;
    }

    private static bool Contains(string value, string needle)
        => value.IndexOf(needle, StringComparison.Ordinal) >= 0;
}
