// Réglages d'entraînement par carrière (v254). Partagé entre le module (qui les lit au chargement d'une partie) et
// la fenêtre de réglages (qui les écrit à « Appliquer »). Aucune dépendance au jeu ni à une version de .NET.
// Fichier : BepInEx/config/fm27_carrieres/<carrière>.txt, lignes « clé=valeur » des seules clés de Keys ; la
// carrière est l'identité lue par le module (entraîneur/équipe, « 1234567890/123 »), « / » devenant « _ » comme
// pour les rapports du suivi. Une carrière sans fichier suit fm27explorer_colonne.txt, comme avant.
using System;
using System.Collections.Generic;
using System.Text;

namespace FM27Explorer;

internal static class CareerSettings
{
    internal const string Folder = "fm27_carrieres";

    // Ce qui change d'un club à l'autre : l'entraînement. L'affichage, les notes et les couleurs restent communs.
    internal static readonly string[] Keys =
    {
        "phase10_apply", "phase10_advisory", "phase10_teamauto", "phase10_keep", "phase10_style", "phase10_style_b", "phase10_team1_mode", "phase10_team_b_mode",
        "phase10_team_b_default", "phase10_team_u19_mode", "prepa_chaine", "prepa_debut", "prepa_garde",
    };

    internal static bool IsKey(string key) => Array.IndexOf(Keys, key) >= 0;

    // Nom du dossier ou du fichier d'une carrière ; "" pour une carrière inconnue
    internal static string Name(string career)
    {
        var c = (career ?? "").Trim();
        if (c.Length == 0 || c.Length > 80) return "";
        var s = new StringBuilder(c.Length);
        foreach (var ch in c) s.Append((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || ch == '-' || ch == '_' ? ch : '_');
        return s.ToString();
    }

    internal static string FileName(string career) { var n = Name(career); return n.Length == 0 ? "" : n + ".txt"; }

    // Clés connues seulement ; commentaires, lignes abîmées et clés étrangères ignorés ; la dernière l'emporte
    internal static Dictionary<string, string> Parse(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in lines ?? new string[0])
        {
            var l = (raw ?? "").Trim().TrimStart('﻿');
            if (l.Length == 0 || l[0] == '#') continue;
            int eq = l.IndexOf('=');
            if (eq <= 0) continue;
            var key = l.Substring(0, eq).Trim();
            var value = l.Substring(eq + 1).Trim();
            if (IsKey(key) && value.Length <= 40 && value.IndexOf('\t') < 0) values[key] = value;
        }
        return values;
    }

    internal static string Text(string career, IDictionary<string, string> values)
    {
        var s = new StringBuilder();
        s.Append("# Réglages d'entraînement de cette carrière (L'Adjoint 27). Écrit par la fenêtre de réglages.\n");
        s.Append("# carriere=").Append((career ?? "").Trim()).Append('\n');
        foreach (var k in Keys)
            if (values != null && values.TryGetValue(k, out var v) && v != null) s.Append(k).Append('=').Append(v.Trim()).Append('\n');
        return s.ToString();
    }
}
