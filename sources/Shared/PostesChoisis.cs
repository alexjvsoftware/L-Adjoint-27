// v254d : joueurs du club placés à un autre poste que leur meilleur poste (décision du 24/12/2026 : « tel ailier
// en BU »). Partagé entre la fenêtre de réglages (qui écrit le choix) et le module (qui calcule la note à ce poste).
// Aucune dépendance au jeu ni à une version de .NET.
//
// Choix, par carrière : BepInEx/config/fm27_carrieres/<carrière>.postes.txt
//   note_poste_choisi=1      1 : note, NA et POT affichés au poste choisi (par défaut) ; 0 : au meilleur poste
//   85137101=ST              identifiant du joueur = poste choisi (poste de champ seulement)
// Le RG suit toujours le poste choisi. Seuls comptent les joueurs des équipes du club (A, B, moins de 18 à 23 ans).
//
// Valeurs calculées par le module : BepInEx/config/fm27_postes_choisis.tsv (calcul complet, effectif relu chaque jour)
//   # postes-choisis-v1<TAB>carriere=…
//   index uid poste mt_raw note na10 mmax pot10 equipe
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FM27Explorer;

internal sealed class PostesChoisis
{
    internal const string Suffix = ".postes.txt";
    internal const string NoteKey = "note_poste_choisi";
    internal const int MaxPlayers = 200;

    internal readonly Dictionary<string, string> Joueurs = new Dictionary<string, string>(StringComparer.Ordinal);
    internal bool Note = true;

    internal static string FileName(string career) { var n = CareerSettings.Name(career); return n.Length == 0 ? "" : n + Suffix; }

    internal static bool IsUid(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 12) return false;
        foreach (var c in s) if (c < '0' || c > '9') return false;
        return true;
    }

    internal static bool IsField(string position) => Array.IndexOf(RgPostes.FieldPositions, position) >= 0;

    internal static string PathFor(string config, string career)
    {
        var f = FileName(career);
        return f.Length == 0 || string.IsNullOrEmpty(config) ? "" : Path.Combine(config, CareerSettings.Folder, f);
    }

    // Réglage de la carrière ; aucun fichier (ou illisible) : aucun joueur déplacé, note au poste choisi
    internal static PostesChoisis Read(string config, string career)
    {
        var path = PathFor(config, career);
        try { return path.Length > 0 && File.Exists(path) ? Parse(File.ReadAllLines(path, Encoding.UTF8)) : new PostesChoisis(); }
        catch { return new PostesChoisis(); }
    }

    // Lignes inconnues, abîmées ou en trop ignorées ; la dernière l'emporte
    internal static PostesChoisis Parse(IEnumerable<string> lines)
    {
        var p = new PostesChoisis();
        foreach (var raw in lines ?? new string[0])
        {
            var l = (raw ?? "").Trim().TrimStart('﻿');
            if (l.Length == 0 || l[0] == '#') continue;
            int eq = l.IndexOf('=');
            if (eq <= 0) continue;
            var key = l.Substring(0, eq).Trim();
            var value = l.Substring(eq + 1).Trim().ToUpperInvariant();
            if (key == NoteKey) { p.Note = value != "0"; continue; }
            if (!IsUid(key) || !IsField(value)) continue;
            if (p.Joueurs.Count >= MaxPlayers && !p.Joueurs.ContainsKey(key)) continue;
            p.Joueurs[key] = value;
        }
        return p;
    }

    internal string Text(string career)
    {
        var s = new StringBuilder();
        s.Append("# Postes choisis pour des joueurs du club (L'Adjoint 27). Écrit par la fenêtre de réglages.\n");
        s.Append("# carriere=").Append((career ?? "").Trim()).Append('\n');
        s.Append(NoteKey).Append('=').Append(Note ? "1" : "0").Append('\n');
        var keys = new List<string>(Joueurs.Keys);
        keys.Sort(StringComparer.Ordinal);
        foreach (var k in keys) s.Append(k).Append('=').Append(Joueurs[k]).Append('\n');
        return s.ToString();
    }

    internal string Empreinte()
    {
        var keys = new List<string>(Joueurs.Keys);
        keys.Sort(StringComparer.Ordinal);
        var s = new StringBuilder(Note ? "1" : "0");
        foreach (var k in keys) s.Append(';').Append(k).Append('=').Append(Joueurs[k]);
        return s.ToString();
    }
}

// Valeurs d'un joueur à son poste choisi (note, NA et POT comme dans fm27_mt_jeu.tsv)
internal sealed class PosteCalcule
{
    internal int Index, MtRaw, Note, Na10;
    internal int? Mmax, Pot10;
    internal string Uid = "", Position = "", Team = "";
}

internal static class PostesCalcules
{
    internal const string FileName = "fm27_postes_choisis.tsv";
    internal const string Schema = "# postes-choisis-v1";
    internal const string Header = "index\tuid\tposte\tmt_raw\tnote\tna10\tmmax\tpot10\tequipe";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static int? Int(string s) => int.TryParse(s, NumberStyles.Integer, Inv, out var v) ? v : (int?)null;

    // Carrière d'une autre partie, en-tête inconnu : rien
    internal static Dictionary<string, PosteCalcule> Parse(string text, string career)
    {
        var result = new Dictionary<string, PosteCalcule>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return result;
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length < 2 || lines[0] != Schema + "\tcarriere=" + (career ?? "").Trim() || lines[1] != Header) return result;
        for (int i = 2; i < lines.Length; i++)
        {
            var c = lines[i].Split('\t');
            if (c.Length != 9) continue;
            var index = Int(c[0]); var raw = Int(c[3]); var note = Int(c[4]); var na = Int(c[5]);
            if (index == null || raw == null || note == null || na == null || !PostesChoisis.IsUid(c[1]) || !PostesChoisis.IsField(c[2])) continue;
            result[c[1]] = new PosteCalcule { Index = index.Value, Uid = c[1], Position = c[2], MtRaw = raw.Value, Note = note.Value, Na10 = na.Value,
                                              Mmax = Int(c[6]), Pot10 = Int(c[7]), Team = c[8] };
        }
        return result;
    }

    internal static string Text(string career, IEnumerable<PosteCalcule> rows)
    {
        var s = new StringBuilder(Schema).Append("\tcarriere=").Append((career ?? "").Trim()).Append('\n').Append(Header).Append('\n');
        foreach (var r in rows)
            s.Append(r.Index.ToString(Inv)).Append('\t').Append(r.Uid).Append('\t').Append(r.Position).Append('\t')
             .Append(r.MtRaw.ToString(Inv)).Append('\t').Append(r.Note.ToString(Inv)).Append('\t').Append(r.Na10.ToString(Inv)).Append('\t')
             .Append(r.Mmax.HasValue ? r.Mmax.Value.ToString(Inv) : "").Append('\t').Append(r.Pot10.HasValue ? r.Pot10.Value.ToString(Inv) : "").Append('\t')
             .Append(r.Team ?? "").Append('\n');
        return s.ToString();
    }
}
