// Rapport de diagnostic (v240) : de quoi comprendre un souci sans rien demander de plus à la personne.
// Tout est rassemblé sur place dans un zip ; rien n'est envoyé, la personne le lit puis l'envoie elle-même.
// Noms d'utilisateur Windows, nom de machine, chemins personnels, adresses e-mail et longues chaînes
// encodées sont masqués avant que le contenu soit montré. Essayé hors jeu par Configurateur/Tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal static class Rapport
{
    internal sealed class Piece
    {
        internal readonly string Nom, Texte;
        internal Piece(string nom, string texte) { Nom = nom; Texte = texte; }
    }

    // Fichiers du dossier config repris tels quels (masqués) ; ceux de PHASE10_*.txt le sont tous
    private static readonly string[] Fichiers = { Dossier.Colonnes, Dossier.Notes, Dossier.Couleurs, "fm27_notes_etat.txt", "fm27_notes.meta.json", "fm27_effectif.json" };
    internal const int TailleMax = 300 * 1024;      // par fichier : la fin seulement
    internal const string Retire = "<donnees retirees>";

    private static readonly Regex Utilisateurs = new Regex(@"(?i)([A-Z]:)?[\\/]+(Users|home)[\\/]+[^\\/\r\n""'<>|:*?\t ]+", RegexOptions.Compiled);
    private static readonly Regex Courriels = new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+", RegexOptions.Compiled);
    private static readonly Regex Longues = new Regex(@"[A-Za-z0-9+/=_\-]{60,}", RegexOptions.Compiled);

    // Sommes de contrôle (hexadécimal pur) gardées ; le reste d'aussi long est une donnée encodée
    private static string Retirer(Match m) => Regex.IsMatch(m.Value, "^[0-9a-fA-F]+$") ? m.Value : Retire;

    internal static string Masquer(string texte, string utilisateur, string machine)
    {
        if (string.IsNullOrEmpty(texte)) return texte ?? "";
        texte = Nom(texte, utilisateur, "<utilisateur>");   // d'abord : un nom avec espace ne doit pas être coupé par le masque des chemins
        texte = Nom(texte, machine, "<machine>");
        texte = Utilisateurs.Replace(texte, m =>
        {
            var s = m.Value.Contains("\\") ? "\\" : "/";
            return (m.Groups[1].Success ? m.Groups[1].Value : "") + s + m.Groups[2].Value + s + "<utilisateur>";
        });
        texte = Courriels.Replace(texte, "<courriel>");
        return Longues.Replace(texte, Retirer);
    }

    private static string Nom(string texte, string nom, string remplace)
    {
        nom = (nom ?? "").Trim();
        if (nom.Length < 3) return texte;
        return Regex.Replace(texte, "(?<![A-Za-z0-9])" + Regex.Escape(nom) + "(?![A-Za-z0-9])", remplace, RegexOptions.IgnoreCase);
    }

    // Retire d'un journal de séances inconnues ce qui n'en est pas : lignes de rencontres, données encodées, lignes démesurées
    internal static string FiltrerSeances(string texte)
    {
        var gardees = new List<string>();
        foreach (var brut in (texte ?? "").Split('\n'))
        {
            var ligne = brut.TrimEnd('\r');
            if (ligne.Trim().Length == 0 || ligne.Length > 200) continue;
            if (Longues.IsMatch(ligne) && Longues.Matches(ligne).Cast<Match>().Any(m => !Regex.IsMatch(m.Value, "^[0-9a-fA-F]+$"))) continue;
            if (Regex.IsMatch(ligne, @"\s(v|vs|contre)\s", RegexOptions.IgnoreCase)) continue;
            gardees.Add(ligne);
        }
        return string.Join("\r\n", gardees);
    }

    // Lecture sans gêner le jeu (fichier ouvert en écriture), la fin seulement si trop long
    internal static string Lire(string chemin)
    {
        using (var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bool coupe = f.Length > TailleMax;
            if (coupe) f.Seek(-TailleMax, SeekOrigin.End);
            var octets = new byte[(int)Math.Min(f.Length, TailleMax)];
            int lus = 0;
            while (lus < octets.Length) { int n = f.Read(octets, lus, octets.Length - lus); if (n <= 0) break; lus += n; }
            var texte = new UTF8Encoding(false).GetString(octets, 0, lus).TrimStart('﻿');
            if (coupe) { int fin = texte.IndexOf('\n'); texte = "[... debut du fichier retire : seule la fin est gardee ...]\r\n" + (fin >= 0 ? texte.Substring(fin + 1) : texte); }
            return texte;
        }
    }

    internal static string Somme(string chemin)
    {
        using (var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sha = SHA256.Create())
            return string.Concat(sha.ComputeHash(f).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    }

    internal static List<Piece> Rassembler(string config, string utilisateur, string machine, string systeme, string fenetre)
    {
        var pieces = new List<Piece>();
        var bepinex = Path.GetDirectoryName(config) ?? "";
        var resume = new StringBuilder();
        resume.AppendLine("L'Adjoint 27 - rapport de diagnostic");
        resume.AppendLine("Fenetre de reglages : " + fenetre);
        resume.AppendLine("Systeme : " + systeme);
        resume.AppendLine("Fait le : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        resume.AppendLine();
        resume.AppendLine("Modules (BepInEx\\plugins) : taille, somme SHA-256");
        var plugins = Path.Combine(bepinex, "plugins");
        try
        {
            foreach (var dll in Directory.Exists(plugins) ? Directory.GetFiles(plugins, "*.dll").OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0])
                resume.AppendLine(Path.GetFileName(dll) + " : " + new FileInfo(dll).Length.ToString(CultureInfo.InvariantCulture) + " octets, " + Somme(dll));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { resume.AppendLine("(modules illisibles : " + e.Message + ")"); }
        resume.AppendLine();
        resume.AppendLine("Contenu : reglages, etat des notes, journaux PHASE10_*.txt, fin du journal du jeu (LogOutput.log).");
        resume.AppendLine("Jamais inclus : les notes des joueurs, les sauvegardes, les captures.");
        pieces.Add(new Piece("00_resume.txt", Masquer(resume.ToString(), utilisateur, machine)));

        var noms = new List<string>(Fichiers);
        try { noms.AddRange(Directory.GetFiles(config, "PHASE10_*.txt").Select(Path.GetFileName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        foreach (var nom in noms.Distinct(StringComparer.OrdinalIgnoreCase))
            Ajouter(pieces, Path.Combine(config, nom), nom, utilisateur, machine);
        Ajouter(pieces, Path.Combine(bepinex, "LogOutput.log"), "LogOutput.log", utilisateur, machine);
        return pieces;
    }

    private static void Ajouter(List<Piece> pieces, string chemin, string nom, string utilisateur, string machine)
    {
        try
        {
            if (!File.Exists(chemin)) return;
            var texte = Lire(chemin);
            if (string.Equals(nom, "PHASE10_SEANCES_INCONNUES.txt", StringComparison.OrdinalIgnoreCase)) texte = FiltrerSeances(texte);
            pieces.Add(new Piece(nom, Masquer(texte, utilisateur, machine)));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            pieces.Add(new Piece(nom, "(illisible : " + Masquer(e.Message, utilisateur, machine) + ")"));
        }
    }

    // Ce que la personne lit avant d'enregistrer : exactement ce que contiendra le zip
    internal static string Apercu(IEnumerable<Piece> pieces)
    {
        var texte = new StringBuilder();
        foreach (var p in pieces)
            texte.Append("===== ").Append(p.Nom).Append(" =====\r\n").Append(p.Texte.TrimEnd()).Append("\r\n\r\n");
        return texte.ToString();
    }

    internal static void Ecrire(string zip, IEnumerable<Piece> pieces)
    {
        var temporaire = zip + ".tmp";
        try
        {
            using (var f = new FileStream(temporaire, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(f, ZipArchiveMode.Create))
                foreach (var p in pieces)
                {
                    var entree = archive.CreateEntry(p.Nom + (p.Nom.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || p.Nom.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || p.Nom.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "" : ".txt"));
                    using (var w = new StreamWriter(entree.Open(), new UTF8Encoding(false)))
                        w.Write(p.Texte);
                }
            if (File.Exists(zip)) File.Delete(zip);
            File.Move(temporaire, zip);
        }
        finally { try { if (File.Exists(temporaire)) File.Delete(temporaire); } catch (IOException) { } }
    }

    // v254 : résumé court pour l'aide, à coller sur Discord (moins de 2 000 caractères, bloc de code) : versions,
    // modules présents, état des notes, réglages clés, semaine d'entraînement, dernières erreurs du journal. Masqué
    // comme le zip ; rien n'est envoyé.
    internal const int ResumeMax = 1900;
    private static readonly string[] ClesResume = { "phase10_apply", "phase10_team1_mode", "phase10_team_b_mode", "phase10_team_u19_mode", "phase10_style", "phase10_style_b",
        "prepa_chaine", "mt_engine", "gk_profile", "note_mode", "libelles", "auto", "frequence", "effectif_quotidien", "ajout_auto" };

    internal static string Resume(string config, string fenetre, string systeme, string utilisateur, string machine, IEnumerable<string> etat)
    {
        var bepinex = Path.GetDirectoryName(config) ?? "";
        var t = new StringBuilder();
        t.AppendLine("L'Adjoint 27 - resume pour l'aide");
        t.AppendLine("Fenetre " + fenetre + " | " + systeme);
        var plugins = Path.Combine(bepinex, "plugins");
        try
        {
            var dlls = Directory.Exists(plugins) ? Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
            foreach (var nom in new[] { "FM27Explorer.dll", "FMAlexjvScoutMetaFM27.dll" })
            {
                var d = dlls.FirstOrDefault(x => string.Equals(Path.GetFileName(x), nom, StringComparison.OrdinalIgnoreCase));
                t.AppendLine(nom + " : " + (d == null ? "ABSENT" : Somme(d).Substring(0, 8).ToUpperInvariant()));
            }
            var autres = dlls.Select(Path.GetFileNameWithoutExtension).Where(n => !n.Equals("FM27Explorer", StringComparison.OrdinalIgnoreCase) && !n.Equals("FMAlexjvScoutMetaFM27", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (autres.Count > 0) t.AppendLine("Autres mods : " + string.Join(", ", autres.Take(12)) + (autres.Count > 12 ? " (+" + (autres.Count - 12) + ")" : ""));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { t.AppendLine("Modules illisibles"); }
        foreach (var l in etat ?? new string[0]) if (!string.IsNullOrWhiteSpace(l)) t.AppendLine(l.Trim());
        try
        {
            var reglages = Path.Combine(config, Dossier.Colonnes);
            if (File.Exists(reglages))
            {
                var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ligne in File.ReadAllLines(reglages))
                {
                    var i = ligne.IndexOf('=');
                    if (i > 0 && !ligne.TrimStart().StartsWith("#", StringComparison.Ordinal)) valeurs[ligne.Substring(0, i).Trim()] = ligne.Substring(i + 1).Trim();
                }
                t.AppendLine("Reglages : " + string.Join(" ", ClesResume.Where(valeurs.ContainsKey).Select(k => k + "=" + valeurs[k])));
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        var carriere = LectureSuivi.CarriereEnCours(config);   // v254 : réglages par carrière
        if (carriere.Length > 0)
            t.AppendLine("Carriere : " + carriere + (File.Exists(Path.Combine(config, FM27Explorer.CareerSettings.Folder, FM27Explorer.CareerSettings.FileName(carriere))) ? " (reglages propres)" : " (reglages communs)"));
        if (carriere.Length > 0)   // v254d : joueurs du club placés à un autre poste
        {
            var postes = FM27Explorer.PostesChoisis.Read(config, carriere);
            if (postes.Joueurs.Count > 0) t.AppendLine("Postes choisis : " + postes.Joueurs.Count + " joueur(s), note au poste choisi " + (postes.Note ? "oui" : "non"));
        }
        var semaine = LectureSemaine.Lire(LectureSemaine.LireFichier(config));
        if (semaine != null && semaine.Lignes.Count > 0)
        {
            t.AppendLine("Semaine (jeu " + (semaine.DateJeu?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "?") + ") :");
            foreach (var l in semaine.Lignes)
                t.AppendLine(" " + l.Cat + "/S+" + l.Semaine + " " + (l.Programme.Length == 0 ? "-" : l.Programme) + " | " + l.Raison + " | " + (l.Etat.Length == 0 ? "-" : l.Etat) + (l.Manquant.Length > 0 ? " | INTROUVABLE " + l.Manquant : ""));
        }
        try
        {
            var journal = Path.Combine(bepinex, "LogOutput.log");
            if (File.Exists(journal))
            {
                var erreurs = Lire(journal).Split('\n').Select(x => x.TrimEnd('\r'))
                    .Where(x => x.StartsWith("[Error", StringComparison.Ordinal) || x.StartsWith("[Fatal", StringComparison.Ordinal) || x.StartsWith("[Warning:L'Adjoint", StringComparison.Ordinal))
                    .Reverse().Take(8).Reverse().Select(x => x.Length > 160 ? x.Substring(0, 160) + "..." : x).ToList();
                t.AppendLine(erreurs.Count == 0 ? "Journal : aucune erreur" : "Dernieres erreurs du journal :");
                foreach (var e in erreurs) t.AppendLine(" " + e);
            }
            else t.AppendLine("Journal : absent (jeu jamais lance avec le module ?)");
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { t.AppendLine("Journal illisible"); }
        var texte = Masquer(t.ToString().TrimEnd(), utilisateur, machine);
        if (texte.Length > ResumeMax) texte = texte.Substring(0, ResumeMax) + "\r\n[...]";
        return "```\r\n" + texte + "\r\n```";
    }

    internal static string NomParDefaut() => "Adjoint27-diagnostic-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip";

    // Fenêtre : contenu montré en entier, puis « Enregistrer le zip » ; rien n'est envoyé
    internal static void Montrer(IWin32Window parent, string config, string fenetre, Action<string, bool> dire)
    {
        List<Piece> pieces;
        try { pieces = Rassembler(config, Environment.UserName, Environment.MachineName, Environment.OSVersion.ToString(), fenetre); }
        catch (Exception e) { dire(T("Rapport impossible : ", "Cannot build the report: ") + e.Message, true); return; }
        using (var f = new Form { Text = T("Rapport de diagnostic", "Diagnostic report"), StartPosition = FormStartPosition.CenterParent, Size = new Size(Echelle.E(760), Echelle.E(620)), MinimumSize = new Size(Echelle.E(520), Echelle.E(360)) })
        {
            var haut = new TexteTheme { Dock = DockStyle.Top, Height = Echelle.E(64), Padding = new Padding(Echelle.E(8)),
                Text = T("Voici tout ce que contiendra le fichier. Vos noms d'utilisateur et de machine, vos chemins personnels, vos adresses e-mail et les longues données encodées sont masqués. Rien n'est envoyé : enregistrez le zip, puis envoyez-le vous-même.",
                         "This is everything the file will contain. Your user and machine names, personal paths, e-mail addresses and long encoded data are masked. Nothing is sent: save the zip, then send it yourself.") };
            var corps = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font(FontFamily.GenericMonospace, 9f), Text = Apercu(pieces) };
            var bas = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Echelle.E(8)) };
            var fermer = new BoutonTheme { Text = T("Fermer", "Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
            var enregistrer = new BoutonTheme { Text = T("Enregistrer le zip…", "Save the zip…"), AutoSize = true };
            enregistrer.Click += (s, e) =>
            {
                using (var choix = new SaveFileDialog { Filter = "Zip (*.zip)|*.zip", FileName = NomParDefaut(), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), OverwritePrompt = true })
                {
                    if (choix.ShowDialog(f) != DialogResult.OK) return;
                    try
                    {
                        Ecrire(choix.FileName, pieces);
                        dire(T("Rapport enregistré : ", "Report saved: ") + Path.GetFileName(choix.FileName) + T(". Rien n'a été envoyé : envoyez ce fichier vous-même.", ". Nothing was sent: send this file yourself."), false);
                        Process.Start("explorer.exe", "/select,\"" + choix.FileName + "\"");
                        f.Close();
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { MessageBox.Show(f, ex.Message, f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            };
            bas.Controls.AddRange(new Control[] { fermer, enregistrer });
            f.Controls.Add(corps); f.Controls.Add(haut); f.Controls.Add(bas);
            f.CancelButton = fermer;
            Theme.Habiller(f);
            f.ShowDialog(parent);
        }
    }
}
