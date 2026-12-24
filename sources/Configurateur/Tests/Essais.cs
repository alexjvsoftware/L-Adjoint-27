// Essais hors jeu de la fenêtre de réglages, sur des copies de fichiers dans un dossier temporaire.
// Usage : Essais.exe <dossier de travail neuf> [<dossier config du jeu à copier, lu seulement>]
//         Essais.exe <dossier de travail> <dossier config> captures   (images de chaque onglet)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using FM27Explorer;

namespace FM27Reglages;

internal static class Essais
{
    private static int _ok, _ko;

    // v248 : avancement du calcul lu dans fm27_calcul_etat.txt
    private static void Calcul()
    {
        Langue.Choisir("fr");
        var maintenant = new DateTime(2026, 12, 15, 12, 30, 0);
        string Fichier(string etat, string maj) => "etat=" + etat + "\ntype=complet\netape=calcul MT de 75340 joueurs\nrang=2/3\npourcent=42\necoule_s=150\nrestant_s=207\nfin=2026-12-15T12:33:27\npause=0\ndiscret=0\nmaj=" + maj + "\n";
        var e = SuiviCalcul.Lire(Fichier("en_cours", "2026-12-15T12:29:58"), maintenant);
        Verifier("calcul : en cours, barre à 42 %, étape, temps restant et heure de fin", e.EnCours && e.Pourcent == 42 && e.Ligne.Contains("42 %") && e.Ligne.Contains("étape 2/3")
                 && e.Detail.Contains("reste environ 3 min") && e.Detail.Contains("fin vers 12:33") && e.Detail.Contains("ne jouez pas") && e.Titre.Contains("42 %"), e.Ligne + " | " + e.Detail + " | " + e.Titre);
        e = SuiviCalcul.Lire(Fichier("en_cours", "2026-12-15T12:28:00"), maintenant);
        Verifier("calcul : plus de mise à jour depuis 2 min = interrompu, pas de barre", !e.EnCours && e.Ligne.Contains("interrompu") && e.Titre == "", e.Ligne);
        e = SuiviCalcul.Lire(Fichier("termine", "2026-12-15T12:29:58").Replace("ecoule_s=150", "ecoule_s=390"), maintenant);
        Verifier("calcul : terminé, heure et durée", !e.EnCours && e.Ligne.Contains("terminé à 12:33") && e.Ligne.Contains("7 min"), e.Ligne);
        e = SuiviCalcul.Lire("", maintenant);
        Verifier("calcul : sans fichier, aucun calcul", !e.EnCours && e.Ligne == "Aucun calcul en cours.", e.Ligne);
        e = SuiviCalcul.Lire(Fichier("en_cours", "2026-12-15T12:29:58").Replace("pause=0", "pause=1"), maintenant);
        Verifier("calcul : en pause, la consigne est dite", e.Detail.Contains("En pause"), e.Detail);
        Verifier("calcul : durées lisibles", SuiviCalcul.Duree(45) == "45 s" && SuiviCalcul.Duree(720) == "12 min" && SuiviCalcul.Duree(3900) == "1 h 05",
                 SuiviCalcul.Duree(45) + " " + SuiviCalcul.Duree(720) + " " + SuiviCalcul.Duree(3900));
    }

    // v252 : onglet « Suivi des joueurs » : lecture des rapports écrits par le module
    private static void SuiviJoueurs(string travail)
    {
        Langue.Choisir("fr");
        var config = Path.Combine(travail, "suivi_config");
        var dossier = Path.Combine(config, "fm27_suivi", "1234567890_123");
        Directory.CreateDirectory(dossier);
        Directory.CreateDirectory(Path.Combine(config, "fm27_suivi", "vide"));
        var tete = "# suivi-v1\tdate=2028-03-08\n";
        File.WriteAllText(Path.Combine(dossier, "arrivees.tsv"), tete + "date\tpromotion\tuid\tnom\tequipe\tage\tna10\tpot10\tposte\n2028-03-01\t1\t7\tJean Jeune\tOM U19\t15\t84\t151\tST\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dossier, "postes.tsv"), tete + "uid\tnom\tequipe\tage\tposte\tna10\tmeilleur\tna10_meilleur\tgain10\tmaitrise\n1\tPaul\tOM\t20\tST\t118\tDM\t134\t16\t11\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dossier, "force.tsv"), tete + "championnat\trang\tequipes\tequipe\tonze\tprofondeur\tage\tplaces\tclub\n" +
            "OM\t1\t2\tPSG\t15.20\t13.10\t26.4\t11\t0\nOM\t2\t2\tOM\t14.85\t12.40\t25.1\t11\t1\nOM U19\t1\t1\tOM U19\t9.50\t7.00\t17.2\t10\t1\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dossier, "progression.tsv"), tete + "uid\tnom\tequipe\tage\tna10\tpot10\tminutes\tperiode\tdepuis\tgain10\ttendance\n" +
            "1\tPaul\tOM\t20\t118\t140\t900\tmois\t2028-02-05\t-4\t-\n2\tLuc\tOM\t19\t120\t150\t1200\tmois\t2028-02-05\t12\t+\n3\tNoé\tOM\t16\t80\t\t\tmois\t\t\t?\n2\tLuc\tOM\t19\t120\t150\t1200\tsaison\t2027-07-03\t20\t=\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(config, "fm27_carriere.txt"), "carriere=1234567890/123\n");

        Verifier("suivi : dossier de carrière comme le module", LectureSuivi.Cle("1234567890/123") == "1234567890_123");
        var carrieres = LectureSuivi.Carrieres(config, LectureSuivi.CarriereEnCours(config));
        Verifier("suivi : carrières suivies (dossier sans rapport ignoré), carrière en cours en tête", carrieres.SequenceEqual(new[] { "1234567890_123" }), string.Join(",", carrieres));
        Verifier("suivi : sans dossier : aucune carrière", LectureSuivi.Carrieres(Path.Combine(travail, "absent")).Count == 0);
        Verifier("suivi (v253) : carrière nommée par son club et sa saison", LectureSuivi.NomCarriere(config, "1234567890_123") == "OM — 2027/28"
                 && LectureSuivi.NomCarriere(config, "vide") == "Carrière vide", LectureSuivi.NomCarriere(config, "1234567890_123"));
        var a = LectureSuivi.Arrivees(LectureSuivi.Lire(Path.Combine(dossier, "arrivees.tsv")));
        Verifier("suivi : arrivées lues : date, NA et POT sur 20, poste en clair, promotion", a.Lignes.Count == 1 && a.Lignes[0][0] == "01/03/2028" && a.Lignes[0][4] == "8,4"
                 && a.Lignes[0][5] == "15,1" && a.Lignes[0][6] == "Attaquant" && a.Lignes[0][7] == "promotion de jeunes" && a.Genres[0][7] == "avance", string.Join("|", a.Lignes[0]));
        var p = LectureSuivi.Postes(LectureSuivi.Lire(Path.Combine(dossier, "postes.tsv")));
        Verifier("suivi : POSTE+ : gain signé, maîtrise sur 20", p.Lignes[0][5] == "Milieu défensif" && p.Lignes[0][7] == "+1,6" && p.Lignes[0][8] == "11/20", string.Join("|", p.Lignes[0]));
        var rf = LectureSuivi.Lire(Path.Combine(dossier, "force.tsv"));
        var ch = LectureSuivi.Championnats(rf);
        var f = LectureSuivi.Force(rf, ch[0]);
        Verifier("suivi : FORCE : un tableau par championnat, son équipe marquée, places incomplètes en rouge",
            ch.Count == 2 && ch[0] == "OM" && LectureSuivi.Championnat(ch[0]) == "Championnat de OM" && f.Lignes.Count == 2 && f.Lignes[1][0] == "2 / 2" && f.GenreLigne[1] == "club" && f.GenreLigne[0] == null && f.Lignes[0][2] == "15,20"
            && LectureSuivi.Force(rf, ch[1]).Genres[0][5] == "retard", string.Join(" | ", f.Lignes.Select(l => string.Join(",", l))));
        var rp = LectureSuivi.Lire(Path.Combine(dossier, "progression.tsv"));
        var m = LectureSuivi.Progression(rp, "mois");
        Verifier("suivi : PROG : période choisie, plus gros gain d'abord, sans comparaison en bas, couleurs",
            m.Lignes.Count == 3 && m.Lignes[0][0] == "Luc" && m.Lignes[0][7] == "+1,2" && m.Lignes[0][8] == "en avance" && m.Genres[0][7] == "avance"
            && m.Lignes[1][7] == "−0,4" && m.Lignes[1][8] == "en retard" && m.Lignes[2][0] == "Noé" && m.Lignes[2][7] == "" && m.Lignes[2][8] == ""
            && LectureSuivi.Progression(rp, "saison").Lignes.Single()[8] == "normale", string.Join(" | ", m.Lignes.Select(l => string.Join(",", l))));
        File.WriteAllText(Path.Combine(dossier, "autre.tsv"), "# autre-v9\tdate=2028-03-08\nx\n1\n");
        Verifier("suivi : autre format ou absent : rien lu", LectureSuivi.Lire(Path.Combine(dossier, "autre.tsv")) == null && LectureSuivi.Lire(Path.Combine(dossier, "absent.tsv")) == null);
        Langue.Choisir("en");
        Verifier("suivi : en anglais", LectureSuivi.Na("84") == "8.4" && LectureSuivi.Poste("ST") == "Striker" && LectureSuivi.Championnat("OM") == "League of OM");
        Langue.Choisir("fr");
    }

    private static void Verifier(string nom, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "OK    " : "ÉCHEC ") + nom + (ok || detail.Length == 0 ? "" : " : " + detail));
        if (ok) _ok++; else _ko++;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var travail = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(travail);
        if (Directory.EnumerateFileSystemEntries(travail).Any()) { Console.WriteLine("Dossier de travail non vide : " + travail); return 2; }
        var jeu = args.Length > 1 ? args[1] : null;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // Essais.exe <travail> <config> calendrier [AAAA-MM-JJ] : page Calendrier entière, de haut en bas, clair et sombre
        if (args.Length > 2 && args[2] == "calendrier")
        {
            var copie = Copie(travail, jeu);
            var mois = args.Length > 3 ? DateTime.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : (DateTime?)null;
            foreach (var theme in new[] { "clair", "sombre" }) CapturesCalendrier(copie, Neuf(travail, theme), theme, mois, false);
            foreach (var theme in new[] { "clair", "sombre" }) CapturesCalendrier(copie, Neuf(travail, theme + "_edition"), theme, mois, true);
            Langue.Choisir("en");
            CapturesCalendrier(copie, Neuf(travail, "anglais"), "clair", mois, true);
            Langue.Choisir("fr");
            return 0;
        }
        if (args.Length > 2 && args[2] == "captures")
        {
            var copie = Copie(travail, jeu);
            foreach (var theme in new[] { "clair", "sombre" }) Captures(copie, Neuf(travail, theme), theme);
            Langue.Choisir("en");
            Captures(copie, Neuf(travail, "anglais"), "clair");
            Langue.Choisir("fr");
            Bascule(copie, Neuf(travail, "bascule"));
            // fenêtre sans dossier : tout grisé
            foreach (var theme in new[] { "clair", "sombre" }) Captures("", Neuf(travail, theme + "_grise"), theme);
            return 0;
        }

        Fichiers(Neuf(travail, "fichiers"));
        Lecture(Neuf(travail, "lecture"));
        Fenetres(Neuf(travail, "fenetre"));
        Themes(Neuf(travail, "themes"));
        Coque(Neuf(travail, "coque"));
        Presentation(Neuf(travail, "presentation"));
        SemaineEnDirect(Neuf(travail, "semaine"));
        ToucheEtNiveau(Neuf(travail, "touche"));   // v254c
        SeuilsEtPostes(Neuf(travail, "seuils"));   // v254d
        RapportAide(Neuf(travail, "aide"));
        AssistantPremier(Neuf(travail, "assistant"));
        MiseAJourDispo(Neuf(travail, "maj"));
        ReglagesParCarriere(Neuf(travail, "carriere"));
        Couleurs(Neuf(travail, "couleurs"));
        Dossiers(Neuf(travail, "dossiers"));
        Langues(Neuf(travail, "langues"));
        Calcul();
        SuiviJoueurs(travail);
        if (jeu != null) Reel(Copie(travail, jeu));
        Console.WriteLine("SUMMARY pass=" + _ok + " fail=" + _ko);
        return _ko == 0 ? 0 : 1;
    }

    private static string Neuf(string travail, string nom) => Directory.CreateDirectory(Path.Combine(travail, nom)).FullName;

    // Copie des fichiers du jeu (lus seulement) dans <travail>\jeu\BepInEx\config
    private static string Copie(string travail, string jeu)
    {
        var config = Directory.CreateDirectory(Path.Combine(travail, "jeu", "BepInEx", "config")).FullName;
        foreach (var nom in new[] { Dossier.Colonnes, Dossier.Notes, Dossier.Couleurs, "fm27_notes_etat.txt", "fm27_notes.meta.json", "PHASE10_TEAMS_STATUS.txt", LectureSemaine.Fichier, CalendarPhases.FileName, CalendarPhases.CareerFileName, SuiviCalcul.Fichier,
                                   LectureNiveau.Table, LectureNiveau.Effectif, PostesCalcules.FileName })
            if (File.Exists(Path.Combine(jeu, nom))) File.Copy(Path.Combine(jeu, nom), Path.Combine(config, nom));
        var carrieres = Path.Combine(jeu, CareerSettings.Folder);   // v254d : réglages par carrière, postes choisis compris
        if (Directory.Exists(carrieres))
            foreach (var f in Directory.GetFiles(carrieres, "*.txt"))
            {
                Directory.CreateDirectory(Path.Combine(config, CareerSettings.Folder));
                File.Copy(f, Path.Combine(config, CareerSettings.Folder, Path.GetFileName(f)));
            }
        var suivi = Path.Combine(jeu, LectureSuivi.Dossier);   // v252 : rapports du suivi, copiés tels quels
        if (Directory.Exists(suivi))
            foreach (var f in Directory.GetFiles(suivi, "*", SearchOption.AllDirectories))
            {
                var cible = Path.Combine(config, LectureSuivi.Dossier, f.Substring(suivi.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(cible));
                File.Copy(f, cible);
            }
        var plugins = Directory.CreateDirectory(Path.Combine(travail, "jeu", "BepInEx", "plugins")).FullName;
        File.WriteAllText(Path.Combine(plugins, "FM27Explorer.dll"), "");
        return config;
    }

    private static string Ecrire(string dossier, string nom, string texte, Encoding encodage = null)
    {
        var chemin = Path.Combine(dossier, nom);
        File.WriteAllText(chemin, texte, encodage ?? new UTF8Encoding(false));
        return chemin;
    }

    private static bool Memes(byte[] a, byte[] b) => a.SequenceEqual(b);

    private static void Fichiers(string d)
    {
        var chemin = Ecrire(d, "a.txt", "# commentaire é\r\n# note_mode=gen\r\nnote_mode=na\r\nautre = 3\r\nnote_mode=off\r\n");
        var avant = File.ReadAllBytes(chemin);
        var f = Fichier.Lire(chemin);
        Verifier("colonnes : première ligne retenue, commentaire ignoré", f.Valeur("note_mode", "x") == "na");
        Verifier("colonnes : clé absente → défaut", f.Valeur("absent", "x") == "x");
        Verifier("même valeur déjà écrite : rien", !f.Ecrire(new Dictionary<string, string>()) && Memes(avant, File.ReadAllBytes(chemin)));
        Verifier("écriture : change", f.Ecrire(new Dictionary<string, string> { { "note_mode", "gen" }, { "neuve", "1" } }));
        var apres = File.ReadAllText(chemin);
        Verifier("toutes les lignes de la clé remplacées, clé absente ajoutée, CRLF et commentaires gardés",
            apres == "# commentaire é\r\n# note_mode=gen\r\nnote_mode=gen\r\nautre = 3\r\nnote_mode=gen\r\nneuve=1\r\n", apres.Replace("\r\n", "⏎"));
        Verifier("copie .bak de l'ancien", Memes(avant, File.ReadAllBytes(chemin + ".bak")));
        Verifier("aucun fichier temporaire laissé", !File.Exists(chemin + ".tmp"));
        var date = Ecrire(d, "date.txt", "jour=lundi\r\n");
        File.SetLastWriteTimeUtc(date, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Fichier.Lire(date).Ecrire(new Dictionary<string, string> { { "jour", "mardi" } });
        Verifier("fichier remplacé : date du jour (le module compare la date)",
            (DateTime.UtcNow - File.GetLastWriteTimeUtc(date)).Duration() < TimeSpan.FromMinutes(1), File.GetLastWriteTimeUtc(date).ToString("u"));
        Verifier("ligne « clé = valeur » réécrite sans espaces (le module l'exige)",
            Fichier.Lire(chemin).Ecrire(new Dictionary<string, string> { { "autre", "3" } }) && File.ReadAllText(chemin).Contains("\r\nautre=3\r\n"));

        var bom = Ecrire(d, "b.txt", "jour=lundi\n", new UTF8Encoding(true));
        Fichier.Lire(bom).Ecrire(new Dictionary<string, string> { { "jour", "mardi" } });
        var o = File.ReadAllBytes(bom);
        Verifier("BOM et LF gardés", o[0] == 0xEF && o[1] == 0xBB && o[2] == 0xBF && File.ReadAllText(bom) == "jour=mardi\n");

        var ansi = Ecrire(d, "c.txt", "# réglé\r\njour=lundi\r\n", Encoding.GetEncoding(1252));
        Fichier.Lire(ansi).Ecrire(new Dictionary<string, string> { { "jour", "jeudi" } });
        Verifier("fichier Windows-1252 gardé en 1252", File.ReadAllText(ansi, Encoding.GetEncoding(1252)) == "# réglé\r\njour=jeudi\r\n");

        var notes = Ecrire(d, "n.txt", "Jour=lundi\r\njour=Mardi\r\n");
        Verifier("notes : dernière ligne retenue, majuscules ou non", Fichier.Lire(notes, true).Valeur("jour", "") == "Mardi");

        var refuse = false;
        try { Fichier.Lire(Path.Combine(d, "absent.txt")).Ecrire(new Dictionary<string, string> { { "a", "1" } }); }
        catch (FileNotFoundException) { refuse = true; }
        Verifier("fichier absent : jamais créé", refuse && !File.Exists(Path.Combine(d, "absent.txt")));
    }

    private static Reglages Lus(string d, string colonnes, string notes) =>
        Reglages.Lire(Fichier.Lire(Ecrire(d, Dossier.Colonnes, colonnes)), Fichier.Lire(Ecrire(d, Dossier.Notes, notes), true));

    private static void Lecture(string d)
    {
        var r = Lus(d, "", "");
        Verifier("fichiers vides : ce que le module fait sans réglage",
            !r.Entrainement && r.Reposer && r.Equipe1 == "matches" && r.EquipeB == "matches" && r.Jeunes == "youth" && r.Vue == "off"
            && r.Moteur == "v1" && r.Gardiens == "matchlab" && r.CalculAuto && r.Rythme == "1s" && r.Jour == "lundi" && r.Attente == 15
            && r.CalculDiscret && r.ColonneNote && r.ColonnePotentiel && r.ColonneRang && r.AjoutAuto && !r.Couleurs && !r.Apercu
            && r.ApercuNote && r.Fiche && r.FicheRang && r.F9 && r.F11 && r.Terrain && r.TerrainNote && r.TerrainRang
            && r.Remplacants && r.RemplacantsNote && r.RemplacantsRang && !r.Console);
        r = Lus(d, "phase10_team1_mode=Match\r\nphase10_team_b_mode=physique\r\nphase10_team_u19_mode=semi-pro\r\nnote_mode=mt\r\n",
                   "auto=oui\r\nfrequence=6M\r\njour=SAMEDI\r\nattente=22\r\ntouche_f9=0\r\n");
        Verifier("anciennes valeurs comprises", r.Equipe1 == "matches" && r.EquipeB == "physical" && r.Jeunes == "semipro" && r.Vue == "na"
            && r.CalculAuto && r.Rythme == "6m" && r.Jour == "samedi" && r.Attente == 22 && !r.F9);

        var texte = "phase10_apply=1\r\nphase10_advisory=1\r\nphase10_teamauto=1\r\nphase10_team_b_default=off\r\nphase10_team_b_mode=matches\r\n";
        r = Lus(d, texte, "");
        var f = Fichier.Lire(Path.Combine(d, Dossier.Colonnes));
        var c = Reglages.Changes(r.PourColonnes(), r.PourColonnes(), f);
        Verifier("ancien repli « off » : équipe 2 reste désactivée, écrit au bon endroit",
            r.EquipeB == "off" && c.Count == 2 && c["phase10_team_b_mode"] == "off" && c["phase10_team_b_default"] == "sam",
            string.Join(" ", c.Select(p => p.Key + "=" + p.Value)));
        r = Lus(d, "phase10_apply=1\r\nphase10_team_b_default=sam\r\n", "");
        c = Reglages.Changes(r.PourColonnes(), r.PourColonnes(), Fichier.Lire(Path.Combine(d, Dossier.Colonnes)));
        Verifier("entraînement coché mais lignes liées absentes : ajoutées",
            c.Count == 2 && c["phase10_advisory"] == "1" && c["phase10_teamauto"] == "1", string.Join(" ", c.Keys));

        var o = Lus(d, "note_mode=gen\r\nphase10_apply=1\r\nphase10_team1_mode=physical\r\n", "auto=0\r\nfrequence=1a\r\n");
        o.Origine();
        Verifier("valeurs recommandées : vue GEN et entraînement gardés", o.Vue == "gen" && o.Entrainement && o.Equipe1 == "physical"
            && o.CalculAuto && o.Rythme == "1s" && o.Couleurs && o.Apercu && o.Terrain && o.Remplacants && o.RemplacantsRang && o.Console);
        Verifier("notes du terrain décochées dans le fichier : lues décochées",
            !Lus(d, "terrain_notes=0\r\n", "").Terrain);
        var v = Lus(d, "", "");
        Verifier("vacances : éteintes sans ligne dans le fichier, touches par défaut",
            !v.Vacances && string.Join(" ", v.TouchesVacances) == "Ctrl+F12 Ctrl+Maj+F12 Ctrl+Alt+F12", string.Join(" ", v.TouchesVacances));
        v = Lus(d, "vacances_essai=1\r\nvacances_touche_match=altgr+f12\r\nvacances_touche_mois=F12\r\n", "");
        Verifier("vacances : raccourci choisi lu, touche seule refusée",
            v.Vacances && string.Join(" ", v.TouchesVacances) == "AltGr+F12 aucune Ctrl+Alt+F12", string.Join(" ", v.TouchesVacances));
        var o2 = Lus(d, "", "");
        var o1 = Lus(d, "vacances_offres=1\r\nvacances_liste=1\r\nvacances_tactique=1\r\n", "");
        Verifier("vacances : offres refusées par défaut ; choix du fichier relus",
            o2.VacancesOffres == "2" && !o2.VacancesListe && !o2.VacancesTactique && !o2.VacancesSelection
            && o1.VacancesOffres == "1" && o1.VacancesListe && o1.VacancesTactique && !o1.VacancesSelection
            && Lus(d, "vacances_offres=9\r\n", "").VacancesOffres == "2");
        Verifier("vacances : la nouvelle ligne l'emporte sur l'ancienne",
            Lus(d, "vacances_touches=1\r\n", "").Vacances && !Lus(d, "vacances_essai=1\r\nvacances_touches=0\r\n", "").Vacances);
        var sans = Path.Combine(d, "sans_chargeur");
        Directory.CreateDirectory(sans);
        Verifier("console : BepInEx.cfg absent, jamais créé",
            !Chargeur.AfficherConsole(sans, false) && !Directory.EnumerateFileSystemEntries(sans).Any());
        var t = Lus(d, "colonne_rang=0\r\nterrain_note=0\r\nremplacants_notes=0\r\nconsole_arriere=1\r\n", "");
        Verifier("vue tactique et console lues ; le rang du terrain ne dépend pas de la colonne",
            !t.TerrainNote && t.TerrainRang && !t.Remplacants && t.RemplacantsNote && t.Console && !t.ColonneRang);
    }

    private static T Champ<T>(Fenetre f, string nom) => (T)typeof(Fenetre).GetField(nom, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
    private static string Message(Fenetre f) => Champ<Label>(f, "_message").Text;
    private static void Cocher(Fenetre f, string nom, bool v) => Champ<CheckBox>(f, nom).Checked = v;
    private static void Choisir(Fenetre f, string nom, string code)
    {
        var l = Champ<ComboBox>(f, nom);
        l.SelectedIndex = Enumerable.Range(0, l.Items.Count).First(i => (string)l.Items[i].GetType()
            .GetField("Code", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(l.Items[i]) == code);
    }

    private const string ColonnesNeuves =
        "# colonnes\r\nactif=1\r\ncouleurs_cellules=1\r\napercu_mt=1\r\nnote_mode=na\r\nmt_engine=v1\r\ngk_profile=matchlab\r\n" +
        "phase10_apply=1\r\nphase10_advisory=1\r\nphase10_teamauto=1\r\nphase10_team1_mode=matches\r\n";
    private const string NotesNeuves = "# notes\r\nauto=1\r\njour=lundi\r\nattente=15\r\ncalcul_jeu=2\r\n";
    private const string ChargeurNeuf =
        "[Logging]\r\n\r\nUnityLogListening = true\r\n\r\n[Logging.Console]\r\n\r\n## Enables showing a console for log output.\r\n" +
        "# Default value: true\r\nEnabled = true\r\n\r\nPreventClose = false\r\n\r\n[Logging.Disk]\r\n\r\nEnabled = true\r\n";

    private static void Fenetres(string d)
    {
        var colonnes = Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        var notes = Ecrire(d, Dossier.Notes, NotesNeuves);
        var chargeur = Ecrire(d, Dossier.Chargeur, ChargeurNeuf);
        var g0 = File.ReadAllBytes(chargeur);
        var c0 = File.ReadAllBytes(colonnes); var n0 = File.ReadAllBytes(notes);
        using (var f = new Fenetre(d, null))
        {
            Verifier("fenêtre : Appliquer sans rien changer ne touche aucun fichier",
                f.Appliquer() && Message(f) == "Rien à changer." && Memes(c0, File.ReadAllBytes(colonnes))
                && Memes(n0, File.ReadAllBytes(notes)) && Memes(g0, File.ReadAllBytes(chargeur))
                && !File.Exists(Path.Combine(d, Dossier.Couleurs)), Message(f));

            // Un réglage par onglet
            Choisir(f, "_equipe1", "off");
            Choisir(f, "_rythme", "2s");
            Cocher(f, "_colonneRang", false);
            Cocher(f, "_terrain", false);
            Cocher(f, "_remplacantsRang", false);
            Cocher(f, "_console", true);
            var pastilles = Champ<Pastille[]>(f, "_gen");
            pastilles[0].Valeur = "#123456";
            Cocher(f, "_f9", false);
            Verifier("fenêtre : un réglage par onglet appliqué", f.Appliquer(), Message(f));
            var c = Fichier.Lire(colonnes); var n = Fichier.Lire(notes, true);
            Verifier("onglet Entraînement écrit", c.Valeur("phase10_team1_mode", "") == "off");
            Verifier("onglet Notes écrit", n.Valeur("frequence", "") == "2s");
            Verifier("onglet Colonnes écrit", c.Valeur("colonne_rang", "") == "0" && c.Valeur("colonne_note", "absente") == "absente");
            Verifier("case du terrain écrite", c.Valeur("terrain_notes", "") == "0", c.Valeur("terrain_notes", "absente"));
            Verifier("onglet Vue tactique : seul ce qui a changé est écrit", c.Valeur("remplacants_rang", "") == "0"
                && c.Valeur("remplacants_note", "absente") == "absente" && c.Valeur("remplacants_notes", "absente") == "absente");
            Verifier("fenêtre BepInEx non affichée : réglage écrit", c.Valeur("console_arriere", "") == "1");
            Verifier("BepInEx.cfg : seule la console est coupée, copie de l'ancien gardée",
                File.ReadAllText(chargeur) == ChargeurNeuf.Replace("# Default value: true\r\nEnabled = true", "# Default value: true\r\nEnabled = false")
                && Memes(g0, File.ReadAllBytes(chargeur + ".bak")), File.ReadAllText(chargeur));
            Verifier("vue tactique : sous-cases grisées avec leur case « Afficher »",
                !Champ<CheckBox>(f, "_terrainNote").Enabled && Champ<CheckBox>(f, "_remplacantsNote").Enabled);
            Verifier("onglet Couleurs écrit", Palette.Lire(Path.Combine(d, Dossier.Couleurs), out var a).Gen[0] == "#123456" && a == null);
            Verifier("onglet État et touches écrit", n.Valeur("touche_f9", "") == "0" && n.Valeur("touche_f11", "absente") == "absente");
            Verifier("commentaires et lignes non touchées gardés", File.ReadAllText(colonnes).StartsWith("# colonnes\r\nactif=1\r\n")
                && File.ReadAllText(notes).Contains("calcul_jeu=2\r\n"));
            var c1 = File.ReadAllBytes(colonnes);
            Verifier("fenêtre relue : rien à changer ensuite", f.Appliquer() && Message(f) == "Rien à changer." && Memes(c1, File.ReadAllBytes(colonnes)), Message(f));

            // Ligne changée par ailleurs pendant que la fenêtre est ouverte : conservée
            File.AppendAllText(colonnes, "phase10_keep=0\r\n");
            Cocher(f, "_couleurs", false);
            f.Appliquer();
            c = Fichier.Lire(colonnes);
            Verifier("changement fait ailleurs conservé", c.Valeur("phase10_keep", "") == "0" && c.Valeur("couleurs_cellules", "") == "0");
            Cocher(f, "_console", false);
            Verifier("console redemandée : BepInEx.cfg revenu à l'identique",
                f.Appliquer() && Fichier.Lire(colonnes).Valeur("console_arriere", "") == "0" && Memes(g0, File.ReadAllBytes(chargeur)), Message(f));

            // Vacances : éteintes tant que la case n'est pas cochée
            Verifier("vacances : éteintes par défaut",
                Champ<Control>(f, "_carteVacances") != null && Fichier.Lire(colonnes).Valeur("vacances_touches", "0") == "0");
            Cocher(f, "_vacActif", true);
            var mods = Champ<ComboBox[]>(f, "_vacMod");
            var touches = Champ<ComboBox[]>(f, "_vacTouche");
            Action<ComboBox, string> prendre = (l, code) => l.SelectedIndex = Enumerable.Range(0, l.Items.Count).First(i => (string)l.Items[i].GetType()
                .GetField("Code", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(l.Items[i]) == code);
            prendre(Champ<ComboBox>(f, "_vacOffres"), "1");
            Cocher(f, "_vacListe", true);
            Cocher(f, "_vacTactique", true);
            Verifier("vacances : offres au prix demandé, joueurs listés et tactique actuelle sont écrits",
                f.Appliquer() && Fichier.Lire(colonnes).Valeur("vacances_offres", "") == "1" && Fichier.Lire(colonnes).Valeur("vacances_liste", "") == "1"
                && Fichier.Lire(colonnes).Valeur("vacances_tactique", "") == "1", Message(f));
            prendre(mods[0], "AltGr");
            Verifier("vacances : AltGr+F12 choisi est écrit, les autres lignes ne bougent pas",
                f.Appliquer() && Fichier.Lire(colonnes).Valeur("vacances_touche_match", "") == "AltGr+F12"
                && Fichier.Lire(colonnes).Valeur("vacances_touche_mois", "absente") == "absente", Message(f));
            prendre(mods[1], "AltGr");
            var avantDoublon = File.ReadAllBytes(colonnes);
            Verifier("vacances : deux durées sur les mêmes touches : refusé, rien d'écrit",
                !f.Appliquer() && Message(f).StartsWith("Vacances") && Memes(avantDoublon, File.ReadAllBytes(colonnes)), Message(f));
            prendre(mods[1], "aucune");
            Verifier("vacances : « Aucune » grise la touche et s'écrit",
                !touches[1].Enabled && f.Appliquer() && Fichier.Lire(colonnes).Valeur("vacances_touche_mois", "") == "aucune", Message(f));
            // v254c : touche du calcul et vacances sur la même touche : refusé (Ctrl+F7 partirait avec le calcul)
            Cocher(f, "_f9", true); prendre(touches[0], "F7"); Choisir(f, "_touche", "F7");
            var avantConflit = File.ReadAllBytes(colonnes);
            Verifier("touches : la touche du calcul prise par les vacances est refusée, rien d'écrit",
                !f.Appliquer() && Message(f).StartsWith("Touches : la touche du calcul (F7)") && Memes(avantConflit, File.ReadAllBytes(colonnes)), Message(f));
            Choisir(f, "_touche", "F9"); prendre(touches[0], "F12"); Cocher(f, "_f9", false);
            Verifier("touches : remis en place, la fenêtre n'a pas été refaite", f.Appliquer() && Message(f) == "Rien à changer." && f.Suivante == null && Langue.Touche == "F9", Message(f));

            // v240 : prépa chaînée
            Cocher(f, "_prepa", true);
            Champ<ChampDate>(f, "_prepaDebut").Text = "31/02/2026";
            Verifier("prépa chaînée : date invalide refusée, rien d'écrit",
                !f.Appliquer() && Message(f).StartsWith("Pré-saison") && Fichier.Lire(colonnes).Valeur("prepa_chaine", "absente") == "absente", Message(f));
            // v254b : date facultative : champ vide = pré-saison automatique, calée sur le premier match officiel
            Champ<ChampDate>(f, "_prepaDebut").Text = "";
            Verifier("pré-saison automatique : champ vide accepté, rien de daté écrit, la fenêtre le dit",
                f.Appliquer() && Fichier.Lire(colonnes).Valeur("prepa_chaine", "") == "1" && Fichier.Lire(colonnes).Valeur("prepa_debut", "") == ""
                && Champ<TexteTheme>(f, "_prepaQuand").Text.StartsWith("Champ vide") && "discret".Equals(Champ<TexteTheme>(f, "_prepaQuand").Tag),
                Message(f) + " | " + Champ<TexteTheme>(f, "_prepaQuand").Text);
            Champ<ChampDate>(f, "_prepaDebut").Iso = "2026-07-15";
            Verifier("pré-saison : une date tapée est signalée comme bloquant l'automatique",
                Champ<TexteTheme>(f, "_prepaQuand").Text.StartsWith("Date réglée à la main (15/07/2026)") && "erreur".Equals(Champ<TexteTheme>(f, "_prepaQuand").Tag),
                Champ<TexteTheme>(f, "_prepaQuand").Text);
            Cocher(f, "_prepaGarde", false);
            Verifier("prépa chaînée : appliquée", f.Appliquer(), Message(f));
            c = Fichier.Lire(colonnes);
            Verifier("prépa chaînée : valeurs écrites", c.Valeur("prepa_chaine", "") == "1" && c.Valeur("prepa_debut", "") == "2026-07-15"
                && c.Valeur("prepa_semaines", "absent") == "absent" && c.Valeur("prepa_garde", "0") == "0");
            Champ<ChampDate>(f, "_prepaDebut").Text = "";
            Verifier("pré-saison : une date effacée est bien retirée du fichier (retour à l'automatique)",
                f.Appliquer() && Fichier.Lire(colonnes).Valeur("prepa_debut", "") == "" && Fichier.Lire(colonnes).Valeur("prepa_chaine", "") == "1", Message(f));
            Champ<ChampDate>(f, "_prepaDebut").Iso = "2026-07-15";
            Verifier("pré-saison : date remise", f.Appliquer() && Fichier.Lire(colonnes).Valeur("prepa_debut", "") == "2026-07-15", Message(f));
            f.ProgrammeExiste = n => n == "PREP - Dim - SEM 1 - AJV.fmf" || n == "PREPA SEM 2.fmf";
            Cocher(f, "_prepa", false); Cocher(f, "_prepa", true);
            Verifier("prépa chaînée : les fichiers de prépa absents du dossier des programmes sont nommés (SEM 3-6 seul manque)",
                Champ<TexteTheme>(f, "_prepaAbsent").Text.Contains("SEM 3-6") && !Champ<TexteTheme>(f, "_prepaAbsent").Text.Contains("SEM 2"), Champ<TexteTheme>(f, "_prepaAbsent").Text);
            f.ProgrammeExiste = n => true;
            Cocher(f, "_prepa", false); Cocher(f, "_prepa", true);
            Verifier("prépa chaînée : tous les fichiers présents, aucun avertissement", Champ<TexteTheme>(f, "_prepaAbsent").Text == "");
            Cocher(f, "_prepa", false);
            Verifier("prépa chaînée coupée", f.Appliquer() && Fichier.Lire(colonnes).Valeur("prepa_chaine", "") == "0", Message(f));
            Verifier("pré-saison coupée : la phrase sur la date se cache", !Champ<TexteTheme>(f, "_prepaQuand").Visible);

            // v240 : effectif relu chaque jour, condition, championnat, limite d'âge des seuils
            Verifier("effectif relu : éteint au départ, rien d'écrit",
                Fichier.Lire(colonnes).Valeur("effectif_quotidien", "absent") == "absent" && Fichier.Lire(colonnes).Valeur("condition_pct", "absent") == "absent");
            Cocher(f, "_effectif", true); Cocher(f, "_condition", true); Cocher(f, "_effectifToutes", true);
            Choisir(f, "_divisionFrequence", "quotidien"); Choisir(f, "_ageSemaines", "6");
            Verifier("effectif relu : appliqué", f.Appliquer(), Message(f));
            c = Fichier.Lire(colonnes);
            Verifier("effectif relu : valeurs écrites", c.Valeur("effectif_quotidien", "") == "1" && c.Valeur("condition_pct", "") == "1"
                && c.Valeur("effectif_toutes_equipes", "") == "1" && c.Valeur("division_frequence", "") == "quotidien" && c.Valeur("couleurs_age_semaines", "") == "6");
            Verifier("effectif relu : réglages relus à l'identique",
                Reglages.Lire(c, Fichier.Lire(Path.Combine(Path.GetDirectoryName(colonnes), Dossier.Notes), true)) is Reglages rl
                && rl.EffectifQuotidien && rl.ConditionPct && rl.EffectifToutes && rl.DivisionFrequence == "quotidien" && rl.AgeSemaines == "6");
            Cocher(f, "_effectif", false); Cocher(f, "_condition", false); Cocher(f, "_effectifToutes", false);
            Verifier("effectif relu : coupé", f.Appliquer() && Fichier.Lire(colonnes).Valeur("effectif_quotidien", "") == "0"
                && Fichier.Lire(colonnes).Valeur("condition_pct", "") == "0", Message(f));

            // v240 : calendrier des programmes
            var calendrier = Champ<Calendrier>(f, "_calendrier");
            var fichierCalendrier = Path.Combine(d, CalendarPhases.FileName);
            Verifier("calendrier : pas de fichier, rien à écrire", !File.Exists(fichierCalendrier) && !calendrier.Modifie && calendrier.Texte() == "");
            Ecrire(d, CalendarPhases.CareerFileName, "carriere=12/34\n");
            f.Charger(d);
            calendrier.Essai("*", "1", "prep36", "2026-07-01", "2026-08-09");
            Verifier("calendrier : phase ajoutée, pas encore écrite", calendrier.Modifie && calendrier.Lignes == 1 && !File.Exists(fichierCalendrier), Message(f));
            Verifier("calendrier : appliquée, fichier écrit puis relu à l'identique", f.Appliquer() && File.ReadAllText(fichierCalendrier).Contains("phase=*|1|2026-07-01|2026-08-09|prep36")
                && !calendrier.Modifie && calendrier.Lignes == 1 && Message(f).Contains("calendrier"), Message(f));
            calendrier.Essai("*", "1", "physical", "2026-08-03", "2026-08-16");
            Verifier("calendrier : phase qui en chevauche une autre refusée, avec la raison", calendrier.Lignes == 1 && Message(f).StartsWith("Calendrier : phase refusée") && Message(f).Contains("chevauche"), Message(f));
            calendrier.Essai("*", "2", "semipro", "", "2026-08-16");
            Verifier("calendrier : date illisible refusée", calendrier.Lignes == 1 && Message(f).Contains("JJ/MM/AAAA"), Message(f));
            calendrier.Essai("12/34", "jeunes", "myyouth", "2026-07-01", "2026-07-31");
            Verifier("calendrier : la carrière vue par le module est proposée et retenue",
                calendrier.Lignes == 2 && calendrier.Texte().Contains("phase=12/34|jeunes|2026-07-01|2026-07-31|myyouth"), calendrier.Texte());
            Verifier("calendrier : deux phases appliquées", f.Appliquer() && File.ReadAllLines(fichierCalendrier).Count(x => x.StartsWith("phase=")) == 2, Message(f));
            File.AppendAllText(fichierCalendrier, "phase=*|1|bidon|2026-09-09|physical\r\nphase=*|1|2026-08-03|2026-08-16|physical\r\n");
            f.Charger(d);
            Verifier("calendrier : lignes refusées montrées avec leur raison et gardées à l'identique",
                calendrier.Lignes == 4 && !calendrier.Modifie && calendrier.Texte().Contains("# refusée : date de début illisible") && calendrier.Texte().Contains("phase=*|1|bidon|2026-09-09|physical")
                && calendrier.Texte().Contains("# refusée : chevauche"), calendrier.Texte());
            calendrier.SupprimerLigne(3);
            calendrier.SupprimerLigne(2);
            Verifier("calendrier : supprimer les lignes refusées, appliquer : elles disparaissent du fichier",
                calendrier.Modifie && f.Appliquer() && !File.ReadAllText(fichierCalendrier).Contains("bidon") && File.ReadAllLines(fichierCalendrier).Count(x => x.StartsWith("phase=")) == 2, Message(f));
            calendrier.SupprimerLigne(1);
            calendrier.SupprimerLigne(0);
            Verifier("calendrier : plus aucune phase : le fichier est retiré", f.Appliquer() && !File.Exists(fichierCalendrier) && calendrier.Lignes == 0, Message(f));
            // v240c : vrai calendrier pour remplir les phases
            var vue = calendrier.Vue;
            vue.AllerA(new DateTime(2026, 7, 15));
            var juillet = vue.Cellule(new DateTime(2026, 7, 6));   // lundi 6 juillet 2026
            var aout = vue.Cellule(new DateTime(2026, 8, 31));
            Verifier("calendrier : deux mois côte à côte (juillet, août), lundi en colonne 1, dimanche en colonne 7, semaine suivante une ligne plus bas",
                juillet.HasValue && aout.HasValue && vue.Cellule(new DateTime(2026, 9, 1)) == null
                && vue.Cellule(new DateTime(2026, 6, 30)) == null
                && vue.Cellule(new DateTime(2026, 7, 12)).Value.X - vue.Cellule(new DateTime(2026, 7, 6)).Value.X == 6 * juillet.Value.Width
                && vue.Cellule(new DateTime(2026, 7, 13)).Value.Y - juillet.Value.Y == juillet.Value.Height);
            var centre = new Point(juillet.Value.X + juillet.Value.Width / 2, juillet.Value.Y + juillet.Value.Height / 2);
            Verifier("calendrier : un point rend le jour dessous, rien hors des jours", vue.JourEn(centre) == new DateTime(2026, 7, 6) && vue.JourEn(new Point(1, 1)) == null);
            vue.Clic(new DateTime(2026, 7, 20)); vue.Clic(new DateTime(2026, 7, 8));
            Verifier("calendrier : deux clics donnent la plage (échangée si la fin vient avant) et remplissent les dates",
                vue.Debut == new DateTime(2026, 7, 8) && vue.Fin == new DateTime(2026, 7, 20)
                && calendrier.ChampDebut.Iso == "2026-07-08" && calendrier.ChampFin.Iso == "2026-07-20");
            vue.Clic(new DateTime(2026, 8, 3));
            Verifier("calendrier : un troisième clic recommence une plage", vue.Debut == new DateTime(2026, 8, 3) && vue.Fin == new DateTime(2026, 8, 3));
            calendrier.ChampDebut.Iso = "2026-09-07"; calendrier.ChampFin.Iso = "2026-09-13";
            Verifier("calendrier : des dates saisies à la main déplacent le calendrier et la plage", vue.Debut == new DateTime(2026, 9, 7) && vue.Fin == new DateTime(2026, 9, 13) && vue.Cellule(new DateTime(2026, 9, 7)).HasValue);
            vue.AllerA(new DateTime(2026, 7, 1));
            calendrier.Essai("*", "1", "prep36", "2026-07-01", "2026-08-09");
            using (var image = new Bitmap(vue.Width, vue.Height))
            {
                vue.DrawToBitmap(image, new Rectangle(0, 0, vue.Width, vue.Height));
                // v250 : barre à la couleur du programme ; dimanche 12 juillet : milieu de la phase, loin de son nom écrit au début de la ligne
                var zone = vue.ZoneBarre(new DateTime(2026, 7, 12)).Value;
                var bande = image.GetPixel(zone.X + zone.Width / 2, zone.Y + zone.Height / 2);
                var horsPhase = vue.ZoneBarre(new DateTime(2026, 8, 12)).Value;     // semaine du 10 août : hors phase
                var vide = image.GetPixel(horsPhase.X + horsPhase.Width / 2, horsPhase.Y + horsPhase.Height / 2);
                var couleur = Cal.Programme("prep36");
                Verifier("calendrier : la phase posée dessine sa barre, à la couleur de son programme, sur ses semaines seulement",
                    bande.ToArgb() == couleur.ToArgb() && vide.ToArgb() != couleur.ToArgb(), bande + " / " + vide);
            }
            // v250 : libellés, verdict en direct, modification d'une phase choisie, semaines entières, frise, prépa d'office
            Verifier("calendrier : le programme s'affiche en clair dans la liste (plus de code brut)", calendrier.TexteLigne(0, 1).StartsWith("Pré-saison"), calendrier.TexteLigne(0, 1));
            calendrier.ChoisirLigne(0);
            Verifier("calendrier : une phase choisie remplit l'éditeur (équipe, dates) ; rien à enregistrer tant que rien ne change",
                calendrier.Equipe == "1" && calendrier.ChampDebut.Iso == "2026-07-01" && calendrier.ChampFin.Iso == "2026-08-09" && !calendrier.PeutEnregistrer && !calendrier.PeutAjouter,
                calendrier.Verdict);
            calendrier.ChampFin.Iso = "2026-08-16";
            Verifier("calendrier : dates changées : « Enregistrer les changements » possible, verdict vert", calendrier.PeutEnregistrer && calendrier.Verdict.StartsWith("✓"), calendrier.Verdict);
            calendrier.Enregistrer();
            Verifier("calendrier : enregistrée, la phase est modifiée sur place (pas de doublon)",
                calendrier.Lignes == 1 && calendrier.Texte().Contains("phase=*|1|2026-07-01|2026-08-16|prep36") && !calendrier.Texte().Contains("2026-08-09"), calendrier.Texte());
            calendrier.Nouvelle();
            calendrier.ChampDebut.Iso = "2026-08-10"; calendrier.ChampFin.Iso = "2026-08-23";
            Verifier("calendrier : nouvelle phase qui en chevauche une autre : refusée avant même de cliquer, avec la raison",
                !calendrier.PeutAjouter && calendrier.Verdict.Contains("chevauche"), calendrier.Verdict);
            calendrier.ChampDebut.Iso = "2026-08-19"; calendrier.ChampFin.Iso = "2026-08-30";
            Verifier("calendrier : nouvelle phase valable : « Ajouter » possible ; le résumé dit que le module prend les semaines entières (lundi 17 au dimanche 30)",
                calendrier.PeutAjouter && calendrier.Verdict.StartsWith("✓") && calendrier.Resume.Contains("semaines entières") && calendrier.Resume.Contains("17 août"), calendrier.Resume);
            calendrier.ChampFin.Text = "30/08";
            Verifier("calendrier : date commencée mais incomplète : signalée en rouge, rien à ajouter", !calendrier.PeutAjouter && calendrier.Verdict.Contains("JJ/MM/AAAA"), calendrier.Verdict);
            calendrier.Nouvelle();
            var saisons = new List<DateTime> { calendrier.Frise.DebutSaison };
            vue.MoisSuivant(8); saisons.Add(calendrier.Frise.DebutSaison);    // mars 2027 : même saison
            vue.MoisSuivant(4); saisons.Add(calendrier.Frise.DebutSaison);    // juillet 2027 : saison suivante
            Verifier("calendrier : la frise montre la saison (juillet à juin) qui contient les mois du calendrier",
                saisons[0] == new DateTime(2026, 7, 1) && saisons[1] == new DateTime(2026, 7, 1) && saisons[2] == new DateTime(2027, 7, 1),
                string.Join(" ", saisons.Select(x => x.ToString("yyyy-MM-dd"))));
            vue.AllerA(new DateTime(2026, 7, 1));
            var prepa = Cal.Blocs(new[] { new CalendarPhase { Team = "1", Mode = "physical", Start = new DateTime(2026, 7, 13), End = new DateTime(2026, 7, 19) } }, new DateTime(2026, 7, 6));
            Verifier("calendrier : prépa chaînée posée d'office sur ses six semaines, sauf celles qu'une phase de l'équipe 1 prend (S1 seule, puis S3-6 sur quatre semaines)",
                prepa.Count(x => x.Auto) == 2 && prepa.Any(x => x.Auto && x.Mode == "prep1" && x.Debut == new DateTime(2026, 7, 6) && x.Fin == new DateTime(2026, 7, 12))
                && prepa.Any(x => x.Auto && x.Mode == "prep36" && x.Debut == new DateTime(2026, 7, 20) && x.Fin == new DateTime(2026, 8, 16)) && !prepa.Any(x => x.Auto && x.Mode == "prep2"),
                string.Join(" ; ", prepa.Select(x => x.Mode + " " + x.Debut.ToString("MM-dd") + "→" + x.Fin.ToString("MM-dd"))));
            bool sombreAvant = Theme.Sombre;
            Theme.Choisir("sombre");
            Theme.Habiller(calendrier.ChampDebut);
            Verifier("calendrier : en thème sombre, les champs de date suivent le thème (plus de blanc)", calendrier.ChampDebut.BackColor.ToArgb() == Theme.Champ.ToArgb(), calendrier.ChampDebut.BackColor.ToString());
            Theme.Choisir(sombreAvant ? "sombre" : "clair");
            Theme.Habiller(calendrier.ChampDebut);
            calendrier.SupprimerLigne(0);
            Verifier("calendrier : phase retirée, plus de bande, fichier retiré", f.Appliquer() && calendrier.Lignes == 0 && !File.Exists(fichierCalendrier), Message(f));
            // v241c : style par phase, champs de date à barres, collision avec la prépa, effacement, date du jeu
            calendrier.Essai("*", "1", "matches", "2026-08-03", "2026-08-09", "fulldev");
            calendrier.Essai("*", "1", "matches", "2026-08-10", "2026-08-16", "efficacite");
            calendrier.Essai("*", "1", "physical", "2026-08-17", "2026-08-23", "fulldev");   // le style est ignoré hors semaines de match
            var texteStyle = f.Appliquer() ? File.ReadAllText(fichierCalendrier) : "";
            Verifier("calendrier : style de la phase (Dev Meta, Belle fiche) écrit ; rien hors semaines de match",
                texteStyle.Contains("phase=*|1|2026-08-03|2026-08-09|matches|fulldev\r\n") && texteStyle.Contains("phase=*|1|2026-08-10|2026-08-16|matches|efficacite\r\n")
                && texteStyle.Contains("phase=*|1|2026-08-17|2026-08-23|physical\r\n"), Message(f));
            calendrier.ChampDebut.Text = "03/08/2026";
            calendrier.ChampFin.Text = "31/02/2026";
            Verifier("calendrier : champ de date à barres : 03/08/2026 = 2026-08-03 pour le fichier ; une date impossible n'en est pas une",
                calendrier.ChampDebut.Iso == "2026-08-03" && calendrier.ChampFin.Valeur == null && calendrier.ChampFin.Iso == "");
            calendrier.ChampFin.Text = "03/08";
            Verifier("calendrier : une saisie commencée mais incomplète est signalée", calendrier.ChampFin.Valeur == null && calendrier.ChampFin.Incomplet);
            Cocher(f, "_prepa", true);
            Champ<ChampDate>(f, "_prepaDebut").Iso = "2026-08-10";
            calendrier.ChampDebut.Iso = "2026-08-17";
            Verifier("calendrier : une phase de l'équipe 1 qui recouvre la prépa chaînée est signalée, la phase l'emporte",
                calendrier.TexteCollision.Contains("prépa") && calendrier.TexteCollision.Contains("10/08/2026"), calendrier.TexteCollision);
            Cocher(f, "_prepa", false);
            calendrier.ChampDebut.Iso = "2026-08-18";
            Verifier("calendrier : sans prépa chaînée, aucun avertissement", calendrier.TexteCollision == "", calendrier.TexteCollision);
            calendrier.Essai("12/34", "1", "matches", "2026-10-05", "2026-10-11");
            calendrier.Essai("99/88", "1", "matches", "2026-10-05", "2026-10-11");
            int avant = calendrier.Lignes;
            calendrier.EffacerCarriere();
            Verifier("calendrier : « effacer les phases de la carrière choisie » n'enlève que celles-là",
                avant == 5 && calendrier.Lignes == 4 && !calendrier.Texte().Contains("99/88") && calendrier.Texte().Contains("12/34"), calendrier.Texte());
            calendrier.EffacerTout();
            Verifier("calendrier : « tout effacer » vide la liste ; appliqué, le fichier est retiré", calendrier.Lignes == 0 && f.Appliquer() && !File.Exists(fichierCalendrier), Message(f));
            Ecrire(d, "fm27_notes_etat.txt", "date_jeu=2026-11-16\r\nextraction=2026-12-04_10-30-00\r\n");
            calendrier.ChampDebut.Valeur = null; calendrier.ChampFin.Valeur = null;
            calendrier.Charger(d);
            Verifier("calendrier : la date du jeu (comme l'onglet État) remplit les champs vides : la semaine du jeu, début lundi et fin dimanche ; son jour est cerclé",
                calendrier.ChampDebut.Iso == "2026-11-16" && calendrier.ChampFin.Iso == "2026-11-22" && calendrier.Vue.DateJeu == new DateTime(2026, 11, 16) && calendrier.Vue.Debut == new DateTime(2026, 11, 16),
                calendrier.ChampDebut.Iso + " " + calendrier.ChampFin.Iso);
            calendrier.ChampDebut.Valeur = null; calendrier.ChampFin.Valeur = null;
            Ecrire(d, "fm27_notes_etat.txt", "extraction=2026-12-04_10-30-00\r\n");
            calendrier.Charger(d);
            Verifier("champ de date : « 30/7/2026 », « 1.8.26 », « 2026-08-03 » tapés ou collés deviennent 8 chiffres JJMMAAAA ; le reste est refusé",
                ChampDate.Chiffres("30/7/2026") == "30072026" && ChampDate.Chiffres("1.8.26") == "01082026" && ChampDate.Chiffres("2026-08-03") == "03082026"
                && ChampDate.Chiffres("30/07/2026") == "30072026" && ChampDate.Chiffres("abc") == "" && ChampDate.Chiffres("30/07") == "" && ChampDate.Chiffres("300/7/2026") == "");
            calendrier.ChampDebut.Text = "307";
            calendrier.ChampDebut.Select(4, 0);
            calendrier.ChampDebut.Separateur();
            Verifier("champ de date : « 30/7 » puis une barre : le mois devient 07, la saisie passe à l'année", calendrier.ChampDebut.Text.StartsWith("30/07/"), calendrier.ChampDebut.Text);
            Verifier("calendrier : sans date du jeu, les champs restent vides", calendrier.ChampDebut.Valeur == null && calendrier.Vue.DateJeu == null);
            calendrier.ChampDebut.Valeur = null; calendrier.ChampFin.Valeur = null;
            Ecrire(d, "fm27_notes_etat.txt", "date_jeu=2026-11-15\r\nextraction=2026-12-04_10-30-00\r\n");   // un dimanche
            calendrier.Charger(d);
            Verifier("calendrier : un dimanche du jeu propose la semaine suivante (lundi 16 au dimanche 22), pas un dimanche seul",
                calendrier.ChampDebut.Iso == "2026-11-16" && calendrier.ChampFin.Iso == "2026-11-22" && calendrier.Vue.DateJeu == new DateTime(2026, 11, 15), calendrier.ChampDebut.Iso + " " + calendrier.ChampFin.Iso);

            File.Delete(Path.Combine(d, CalendarPhases.CareerFileName));
            f.Charger(d);

            var json = File.ReadAllBytes(Path.Combine(d, Dossier.Couleurs));
            Champ<TextBox[]>(f, "_rgSeuil")[0].Text = "10";
            var c2 = File.ReadAllBytes(colonnes);
            Cocher(f, "_couleurs", true);
            Verifier("couleurs invalides : refus clair, rien d'écrit", !f.Appliquer() && Message(f).StartsWith("RG :")
                && Memes(json, File.ReadAllBytes(Path.Combine(d, Dossier.Couleurs))) && Memes(c2, File.ReadAllBytes(colonnes)), Message(f));
        }
        File.Delete(notes);
        using (var f = new Fenetre(d, null))
        {
            Verifier("réglages des notes absents : signalé", Message(f).Contains("lancez le jeu"), Message(f));
            Choisir(f, "_jour", "mardi");
            Verifier("réglages des notes absents : fichier non inventé", !f.Appliquer() && !File.Exists(notes), Message(f));
        }
        using (var f = new Fenetre("", null))
        {
            Verifier("sans dossier : onglets grisés", !f.Onglets.Enabled && !f.Appliquer());
            var onglet = f.Onglets.TabPages.Cast<TabPage>().SingleOrDefault(t => t.Text == "Crédits");
            var texte = onglet == null ? "" : string.Join("\n", Tous(onglet).Select(x => x.Text));
            Verifier("onglet Crédits : auteurs nommés, mod dit non officiel",
                new[] { "fredGob", "LaurMods", "HarvestGreen22", "Purity", "CAIOGRACO", "Sem Hiel", "Mod non officiel" }.All(a => texte.Contains(a)), texte);
        }
    }

    // Textes qu'une fenêtre montre : contrôles et choix des listes, hors chemins et noms propres
    private static IEnumerable<string> Textes(Fenetre f) => Tous(f).Where(c => !(c is TextBox))
        .SelectMany(c => c is ComboBox l ? l.Items.Cast<object>().Select(x => x.ToString()) : new[] { c.Text })
        .Concat(new[] { f.Text, Message(f), Champ<TextBox>(f, "_etat").Text, Champ<TextBox>(f, "_equipes").Text });

    private static void Langues(string d)
    {
        var colonnes = Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        var notes = Ecrire(d, Dossier.Notes, NotesNeuves);
        Ecrire(d, "fm27_notes_etat.txt", "date_jeu=2026-11-16\r\nextraction=2026-12-04_10-30-00\r\n");
        Ecrire(d, "fm27_notes.meta.json", "{\"playerCount\":12345}");
        Ecrire(d, "PHASE10_TEAMS_STATUS.txt", "team=1 type=16 mode=matches\r\n  S+0 M= -> rien (programme absent)\r\nteam=2 type=11 mode=youth\r\n");
        var c0 = File.ReadAllBytes(colonnes); var n0 = File.ReadAllBytes(notes);
        Verifier("langue : choix retenu ; sans choix, celle de Windows (français ou anglais)",
            Langue.Normaliser("en", "fr") == "en" && Langue.Normaliser("fr", "en") == "fr" && Langue.Normaliser("", "fr") == "fr"
            && Langue.Normaliser("", "de") == "en" && Langue.Normaliser("xx", "fr") == "fr");
        var retenues = new List<string>();
        try
        {
            Langue.Choisir("fr");
            using (var f = new Fenetre(d, null, "clair", null, retenues.Add))
            {
                f.Onglets.SelectedIndex = 4;   // v253 : la vue tactique est dans « Affichage dans le jeu » ; v254d : après « Seuils RG »
                Cocher(f, "_remplacantsNote", false);
                Choisir(f, "_langue", "en");
                var g = f.Suivante;
                Verifier("anglais : fenêtre neuve, même onglet, choix retenu",
                    g != null && g.Onglets.SelectedIndex == 4 && g.Onglets.TabPages[4].Text == "In-game display" && retenues.SequenceEqual(new[] { "en" }));
                using (g)
                {
                    Verifier("anglais : saisie non appliquée reprise, rien d'écrit en changeant de langue",
                        !Champ<CheckBox>(g, "_remplacantsNote").Checked && Memes(c0, File.ReadAllBytes(colonnes)) && Memes(n0, File.ReadAllBytes(notes)));
                    var restes = Textes(g).Where(x => x != "Français" && x != "Language / Langue:")
                        .Where(x => x.IndexOfAny("éèàêçîôûù«»".ToCharArray()) >= 0
                                    || System.Text.RegularExpressions.Regex.IsMatch(x, @"\b(Fermer|Appliquer|Couleurs|Rang|Jeunes|Aucun)\b"))
                        .Distinct().ToArray();
                    Verifier("anglais : aucun texte resté en français", restes.Length == 0, string.Join(" | ", restes));
                    var etat = Champ<TextBox>(g, "_etat").Text;
                    Verifier("anglais : état et équipes dans la langue", etat.Contains("Monday 16/11/2026") && etat.Contains("12,345")
                        && Champ<TextBox>(g, "_equipes").Text.Contains("this week: nothing to set"), etat + " / " + Champ<TextBox>(g, "_equipes").Text);
                    Verifier("anglais : Appliquer écrit les mêmes valeurs qu'en français", g.Appliquer() && Message(g).StartsWith("Applied (")
                        && Fichier.Lire(colonnes).Valeur("remplacants_note", "") == "0" && Fichier.Lire(colonnes).Valeur("note_mode", "") == "na", Message(g));
                    Choisir(g, "_langue", "fr");
                    Verifier("retour au français", g.Suivante != null && g.Suivante.Onglets.TabPages[4].Text == "Affichage dans le jeu"
                        && retenues.SequenceEqual(new[] { "en", "fr" }) && !Champ<CheckBox>(g.Suivante, "_remplacantsNote").Checked);
                    g.Suivante?.Dispose();
                }
            }
        }
        finally { Langue.Choisir("fr"); }
    }

    private static IEnumerable<Control> Tous(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Tous(x)));

    private static void Themes(string d)
    {
        var colonnes = Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        var notes = Ecrire(d, Dossier.Notes, NotesNeuves);
        var c0 = File.ReadAllBytes(colonnes); var n0 = File.ReadAllBytes(notes);
        Verifier("thème : valeur inconnue ou absente = comme Windows", Theme.Normaliser("") == "auto" && Theme.Normaliser("rose") == "auto"
            && Theme.Normaliser("sombre") == "sombre");
        var retenus = new List<string>();
        using (var f = new Fenetre(d, null, "clair", retenus.Add))
        {
            var gen = Champ<Pastille[]>(f, "_gen")[0];
            var bouton = gen.Controls.OfType<Button>().Single();
            var couleur = bouton.BackColor;
            Verifier("thème clair : couleurs de Windows", !Theme.Sombre && f.BackColor == Theme.Fond && f.BackColor == Color.FromArgb(243, 243, 243) && retenus.Count == 0);
            Choisir(f, "_theme", "sombre");
            var champs = Tous(f).OfType<TextBox>().ToArray();
            Verifier("thème sombre : appliqué tout de suite et retenu", Theme.Sombre && f.BackColor == Theme.Fond && retenus.SequenceEqual(new[] { "sombre" })
                && champs.Length > 90 && champs.All(t => t.BackColor == Theme.Champ && t.ForeColor == Theme.Texte)
                && Tous(f).OfType<TabPage>().All(p => p.BackColor == Theme.Fond));
            Verifier("thème sombre : les pastilles gardent leur couleur", bouton.BackColor == couleur, bouton.BackColor.ToString());
            Verifier("thème : ne compte pas comme un réglage à appliquer", f.Appliquer() && Message(f) == "Rien à changer."
                && Memes(c0, File.ReadAllBytes(colonnes)) && Memes(n0, File.ReadAllBytes(notes)), Message(f));
            Choisir(f, "_theme", "clair");
            Verifier("retour au clair", !Theme.Sombre && f.BackColor == Color.FromArgb(243, 243, 243) && retenus.Last() == "clair"
                && Tous(f).OfType<TextBox>().All(t => t.ForeColor == Theme.Texte && t.BackColor == Theme.Champ) && bouton.BackColor == couleur);
        }
        using (var f = new Fenetre(d, null))
            Verifier("sans choix retenu : comme Windows", Theme.Sombre == Theme.WindowsSombre() && Champ<ComboBox>(f, "_theme").SelectedIndex == 0);
        Verifier("texte du contrôle après envoi", Champ<CheckBox>(new Fenetre("", null), "_reposer").Text.StartsWith("Vérifier les semaines posées"));
    }

    // v253 : présentation : pas de jargon interne à l'écran, pages regroupées, barre du bas allégée, marque
    // v254 : réglages d'entraînement par carrière : nom de fichier, lecture stricte, montrés puis écrits pour la carrière chargée
    private static void ReglagesParCarriere(string d)
    {
        Langue.Choisir("fr");
        var lus = CareerSettings.Parse(new[] { "﻿# commentaire", "phase10_team1_mode=semipro", "note_mode=gen", "phase10_style = fulldev", "ligne abîmée", "phase10_apply=0", "phase10_apply=1" });
        Verifier("carrière : nom de fichier sûr, comme les rapports du suivi",
            CareerSettings.FileName("1234567890/123") == "1234567890_123.txt" && CareerSettings.FileName("") == "" && CareerSettings.Name("..\\x") == "___x");
        Verifier("carrière : seules les clés d'entraînement sont lues, la dernière l'emporte",
            lus.Count == 3 && lus["phase10_team1_mode"] == "semipro" && lus["phase10_style"] == "fulldev" && lus["phase10_apply"] == "1" && !lus.ContainsKey("note_mode"));
        var texte = CareerSettings.Text("1/2", new Dictionary<string, string> { { "phase10_style", "fulldev" }, { "note_mode", "gen" }, { "phase10_apply", "1" } });
        var relu = CareerSettings.Parse(texte.Split('\n'));
        Verifier("carrière : écrit puis relu à l'identique, clés étrangères écartées",
            relu.Count == 2 && relu["phase10_style"] == "fulldev" && relu["phase10_apply"] == "1" && !texte.Contains("note_mode"), texte);

        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        Ecrire(d, CalendarPhases.CareerFileName, "carriere=111/22\n");
        Directory.CreateDirectory(Path.Combine(d, CareerSettings.Folder));
        Ecrire(d, Path.Combine(CareerSettings.Folder, "111_22.txt"), CareerSettings.Text("111/22", new Dictionary<string, string> { { "phase10_team1_mode", "semipro" }, { "phase10_style", "fulldev" } }));
                var saisis = typeof(Fenetre).GetMethod("Saisis", BindingFlags.NonPublic | BindingFlags.Instance);
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            Application.DoEvents();
            var r = (Reglages)saisis.Invoke(f, null);
            var note = Champ<TexteTheme>(f, "_carriereNote").Text;
            Verifier("carrière : ses réglages passent devant les communs, à l'écran", r.Equipe1 == "semipro" && r.Style == "fulldev" && r.Entrainement && note.Contains("Chaque carrière garde les siens"), r.Equipe1 + " " + r.Style + " / " + note);
            Choisir(f, "_equipeB", "physical");
            Verifier("carrière : appliqué", f.Appliquer(), Message(f));
            var fichier = CareerSettings.Parse(File.ReadAllLines(Path.Combine(d, CareerSettings.Folder, "111_22.txt")));
            Verifier("carrière : son fichier reçoit tout l'entraînement ; le commun suit les derniers réglages appliqués",
                fichier["phase10_team_b_mode"] == "physical" && fichier["phase10_team1_mode"] == "semipro" && fichier["phase10_apply"] == "1" && fichier["phase10_advisory"] == "1"
                && fichier.Count == CareerSettings.Keys.Length && Fichier.Lire(Path.Combine(d, Dossier.Colonnes)).Valeur("phase10_team1_mode", "") == "semipro"
                && Message(f).Contains("entraînement de cette carrière"), string.Join(";", fichier.Select(p => p.Key + "=" + p.Value)) + " / " + Message(f));
            // une autre partie est chargée dans le jeu, fenêtre ouverte et rien en cours : ses réglages (communs ici) sont montrés
            Ecrire(d, CalendarPhases.CareerFileName, "carriere=333/44\n");
            f.MajSemaine();
            r = (Reglages)saisis.Invoke(f, null);
            note = Champ<TexteTheme>(f, "_carriereNote").Text;
            Verifier("carrière : autre partie chargée, réglages communs (les derniers appliqués) montrés et annoncés",
                r.Equipe1 == "semipro" && r.EquipeB == "physical" && Message(f).StartsWith("Autre carrière chargée") && note.Contains("retenus pour elle"), r.Equipe1 + " " + r.EquipeB + " / " + Message(f) + " / " + note);
            // changement non appliqué : rien n'est rechargé, on prévient
            Choisir(f, "_equipe1", "physical");
            Ecrire(d, CalendarPhases.CareerFileName, "carriere=111/22\n");
            f.MajSemaine();
            r = (Reglages)saisis.Invoke(f, null);
            Verifier("carrière : changements en cours gardés, simple avertissement", r.Equipe1 == "physical" && Message(f).Contains("appliquez ou abandonnez"), Message(f));
            f.Hide();
        }
    }

    // v254 : mise à jour disponible : numéros lus, la plus haute retenue, lien montré seulement si plus neuf
    private static void MiseAJourDispo(string d)
    {
        Langue.Choisir("fr");
        var json = "[{\"url\":\"x\",\"html_url\":\"https://exemple.invalid/piege\",\"tag_name\":\"v249-essai\",\"draft\":false},"
                 + "{\"tag_name\":\"v255b-essai\"},{\"tag_name\":\"v255-essai\"},{\"tag_name\":\"brouillon\"},{\"tag_name\":\"v1000000\"},{\"tag_name\" : \"v237-essai\"}]";
        var plus = MiseAJour.PlusRecente(json);
        Verifier("maj : étiquettes lues, la plus haute retenue, illisibles ignorées",
            MiseAJour.Lire("v249-essai").Numero == 249 && MiseAJour.Lire("v253b").Lettre == "b" && MiseAJour.Lire("brouillon") == null && MiseAJour.Lire("") == null
            && plus != null && plus.Nom == "v255b", plus?.Nom);
        Verifier("maj : page construite sur le dépôt, jamais reprise de la réponse",
            plus.Page == "https://github.com/alexjvsoftware/L-Adjoint-27/releases/tag/v255b-essai", plus.Page);
        Verifier("maj : comparaison au numéro de cette fenêtre",
            MiseAJour.PlusNeuve(MiseAJour.Lire("v255-essai"), 254, "") && MiseAJour.PlusNeuve(MiseAJour.Lire("v254b"), 254, "")
            && !MiseAJour.PlusNeuve(MiseAJour.Lire("v254-essai"), 254, "") && !MiseAJour.PlusNeuve(MiseAJour.Lire("v253b"), 254, "")
            && !MiseAJour.PlusNeuve(MiseAJour.Lire("v254"), 254, "b") && !MiseAJour.PlusNeuve(null, 254, "") && MiseAJour.PlusRecente("pas du json") == null);
        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        bool? retenu = null;
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.MajActive = () => true; f.RetenirMaj = v => retenu = v; f.ChercherMaj = null;   // jamais de demande réelle ici
            f.Show();
            Application.DoEvents();
            var lien = Champ<LienAction>(f, "_maj");
            var caseMaj = Champ<CaseTheme>(f, "_majCase");
            bool cacheAuDebut = !lien.Visible && retenu == null && caseMaj.Checked;
            f.MontrerMaj(MiseAJour.Lire("v" + MiseAJour.Publication + "-essai"));
            bool memeCache = !lien.Visible;
            f.MontrerMaj(MiseAJour.Lire("v" + (MiseAJour.Publication + 1) + "-essai"));
            Verifier("maj : lien caché tant que rien de plus neuf, puis montré", cacheAuDebut && memeCache && lien.Visible
                && lien.Text == "Nouvelle version v" + (MiseAJour.Publication + 1) + " : télécharger", lien.Text);
            caseMaj.Checked = false;
            Verifier("maj : la case se retient tout de suite, sans « Appliquer »", retenu == false);
            f.Hide();
        }
    }

    // v254 : assistant du premier lancement : installation neuve seulement, réponses traduites en réglages, rien d'enregistré
    private static void AssistantPremier(string d)
    {
        Langue.Choisir("fr");
        const string defautModule = "# Colonnes ajoutées au jeu\nactif=1\ncolonne=alexjv-meta-mt|MT|note|x|Meta\najout_auto=1\nnote_mode=na\nmt_engine=v1\n";
        Verifier("assistant : installation neuve reconnue, réglages déjà choisis non",
            Assistant.Neuve(defautModule) && Assistant.Neuve("") && !Assistant.Neuve(defautModule + "phase10_apply=0\n") && !Assistant.Neuve(defautModule + "libelles=fr\n")
            && !Assistant.Neuve(ColonnesNeuves));
        var c1 = Assistant.Choix(new Assistant.Reponses { SemiPro = false, EquipeB = true, JeuAnglais = false, Entrainement = true });
        var c2 = Assistant.Choix(new Assistant.Reponses { SemiPro = true, EquipeB = false, JeuAnglais = true, Entrainement = false });
        Verifier("assistant : réponses traduites (pro, B, français / semi-pro, sans B, anglais)",
            c1.Equipe1 == "matches" && c1.EquipeB == "matches" && c1.Libelles == "fr" && c1.Entrainement
            && c2.Equipe1 == "semipro" && c2.EquipeB == "off" && c2.Libelles == "en" && !c2.Entrainement, c1 + " / " + c2);
        using (var dialogue = Assistant.Construire(out var lire))
        {
            var listes = (ComboBox[])dialogue.Tag;
            listes[0].SelectedIndex = 1; listes[1].SelectedIndex = 1; listes[2].SelectedIndex = 1;
            var r = lire();
            Verifier("assistant : la fenêtre rend les réponses choisies", r.SemiPro && !r.EquipeB && r.JeuAnglais && r.Entrainement);
        }
        // v255 : liste « Langue / Language » en haut de l'assistant, réponses reprises dans l'autre langue
        using (var dialogue = Assistant.Construire(out var lire, null, out var voulue))
        {
            var langues = Tous(dialogue).OfType<ComboBox>().FirstOrDefault(c => c.Items.Count == 2 && (string)c.Items[0] == "Français" && (string)c.Items[1] == "English");
            Verifier("assistant (v255) : choix Français / English en haut, sur la langue de la fenêtre, rien de voulu au départ",
                langues != null && langues.SelectedIndex == 0 && voulue() == null && Tous(dialogue).Any(c => c.Text == "Langue / Language"));
            var listes = (ComboBox[])dialogue.Tag;
            listes[0].SelectedIndex = 1; listes[1].SelectedIndex = 1; ((CheckBox)Tous(dialogue).First(c => c is CheckBox)).Checked = false;
            langues.SelectedIndex = 1;
            var r = lire();
            Verifier("assistant (v255) : English choisi : langue voulue « en », boîte fermée pour se refaire, réponses rendues",
                voulue() == "en" && dialogue.DialogResult == DialogResult.Retry && r.SemiPro && !r.EquipeB && !r.Entrainement && !r.JeuChoisi && !r.JeuAnglais, voulue() + " " + dialogue.DialogResult);
            Langue.Choisir("en");
            using (var refaite = Assistant.Construire(out var lire2, r, out var voulue2))
            {
                var r2 = lire2();
                Verifier("assistant (v255) : rouvert en anglais avec les réponses reprises ; langue du jeu non choisie : suit l'anglais",
                    r2.SemiPro && !r2.EquipeB && !r2.Entrainement && r2.JeuAnglais && !r2.JeuChoisi && voulue2() == null
                    && Tous(refaite).Any(c => c.Text == "Three questions to get started"), r2.SemiPro + " " + r2.EquipeB + " " + r2.JeuAnglais);
            }
            using (var refaite = Assistant.Construire(out var lire3, new Assistant.Reponses { JeuChoisi = true, JeuAnglais = false }, out _))
                Verifier("assistant (v255) : langue du jeu choisie à la main : gardée dans l'autre langue", !lire3().JeuAnglais && lire3().JeuChoisi);
            Langue.Choisir("fr");
        }
        Ecrire(d, Dossier.Colonnes, defautModule);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        var avant = File.ReadAllText(Path.Combine(d, Dossier.Colonnes));
        int fini = 0;
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.AssistantVu = () => true; f.AssistantFini = () => fini++;
            f.Show();
            Application.DoEvents();
            Verifier("assistant : déjà vu, rien ne s'ouvre", fini == 0 && Application.OpenForms.Count == 1, Application.OpenForms.Count.ToString());
            f.PoserAssistant(new Assistant.Reponses { SemiPro = true, EquipeB = false, JeuAnglais = true, Entrainement = true });
            var saisis = (Reglages)typeof(Fenetre).GetMethod("Saisis", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(f, null);
            var modifie = (bool)typeof(Fenetre).GetMethod("Modifie", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(f, null);
            Verifier("assistant : réglages posés dans la fenêtre, à appliquer, fichier intact",
                saisis.Equipe1 == "semipro" && saisis.EquipeB == "off" && saisis.Libelles == "en" && saisis.Entrainement && saisis.PrepaChaine && modifie
                && Message(f).Contains("Appliquer") && File.ReadAllText(Path.Combine(d, Dossier.Colonnes)) == avant,
                saisis.Equipe1 + " " + saisis.EquipeB + " " + saisis.Libelles + " " + modifie + " " + Message(f));
            f.Hide();
        }
        // v255 : la fenêtre refaite dans l'autre langue (choix fait dans l'assistant) garde les réponses de départ
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.AssistantVu = () => true; f.AssistantFini = () => fini++;
            f.Show();
            Application.DoEvents();
            var depart = new Assistant.Reponses { SemiPro = true };
            f.AssistantDepart = depart;
            Choisir(f, "_langue", "en");
            Application.DoEvents();   // fenêtre montrée : le changement de langue passe par BeginInvoke
            Verifier("assistant (v255) : la fenêtre refaite dans l'autre langue garde les réponses de départ et la mémoire de l'assistant",
                f.Suivante != null && ReferenceEquals(f.Suivante.AssistantDepart, depart) && f.Suivante.AssistantFini != null && fini == 0
                && File.ReadAllText(Path.Combine(d, Dossier.Colonnes)) == avant);
            f.Suivante?.Dispose();
            Langue.Choisir("fr");
        }
    }

    // v254 : rapport pour l'aide : court, complet sur l'essentiel, sans nom ni chemin personnel
    private static void RapportAide(string d)
    {
        Langue.Choisir("fr");
        var config = Directory.CreateDirectory(Path.Combine(d, "BepInEx", "config")).FullName;
        var plugins = Directory.CreateDirectory(Path.Combine(d, "BepInEx", "plugins")).FullName;
        File.WriteAllText(Path.Combine(plugins, "FM27Explorer.dll"), "x");
        File.WriteAllText(Path.Combine(plugins, "HeffemFriendlies.dll"), "y");
        Ecrire(config, Dossier.Colonnes, "phase10_apply=1\nphase10_style=fulldev\nmt_engine=v1\nsecret_inutile=42\n");
        Ecrire(config, LectureSemaine.Fichier, "# semaine-v1\tdate=2028-07-12\tmaj=2026-12-24T10:00:00Z\n1\t866\t0\t2028-07-10\tDEV 02.fmf\tMer,Dim\tmatchs\tVERIFIED\t\n", new UTF8Encoding(false));
        var journal = new StringBuilder();
        for (int i = 0; i < 30; i++) journal.Append("[Info   :L'Adjoint 27] ligne ").Append(i).Append('\n');
        journal.Append("[Error  :L'Adjoint 27] plantage dans C:\\Users\\jeanpaul\\Documents\\x.fm pour jean.paul@exemple.fr\n");
        journal.Append("[Warning:L'Adjoint 27] attention PC-JEANPAUL\n");
        File.WriteAllText(Path.Combine(d, "BepInEx", "LogOutput.log"), journal.ToString());
        var r = Rapport.Resume(config, "2.27.0.0", "10.0.26300", "jeanpaul", "PC-JEANPAUL", new[] { "Dernier calcul : aucun pour l'instant." });
        var x = Rapport.Somme(Path.Combine(plugins, "FM27Explorer.dll")).Substring(0, 8).ToUpperInvariant();
        Verifier("aide : rapport en bloc de code, sous 2 000 caractères", r.StartsWith("```") && r.EndsWith("```") && r.Length < 2000, r.Length.ToString());
        Verifier("aide : versions, modules (absent signalé), autres mods, état, réglages clés seulement",
            r.Contains("Fenetre 2.27.0.0") && r.Contains("FM27Explorer.dll : " + x) && r.Contains("FMAlexjvScoutMetaFM27.dll : ABSENT")
            && r.Contains("Autres mods : HeffemFriendlies") && r.Contains("Dernier calcul : aucun") && r.Contains("phase10_style=fulldev") && !r.Contains("secret_inutile"), r);
        Verifier("aide : semaine et dernières erreurs du journal (pas les lignes d'info)",
            r.Contains("1/S+0 DEV 02.fmf | matchs | VERIFIED") && r.Contains("[Error  :L'Adjoint 27] plantage") && r.Contains("[Warning:L'Adjoint 27]") && !r.Contains("ligne 29"), r);
        Verifier("aide : nom d'utilisateur, machine, chemin et adresse masqués",
            !r.Contains("jeanpaul") && !r.Contains("JEANPAUL") && !r.Contains("@exemple.fr") && r.Contains("<utilisateur>") && r.Contains("<courriel>"), r);
        File.WriteAllText(Path.Combine(d, "BepInEx", "LogOutput.log"), string.Concat(Enumerable.Range(0, 40).Select(i => "[Error  :L'Adjoint 27] " + new string('e', 200) + "\n")));
        var long_ = Rapport.Resume(config, "2.27.0.0", "10.0", "jeanpaul", "PC-JEANPAUL", Enumerable.Repeat("ligne d'état assez longue pour remplir le rapport", 60));
        Verifier("aide : rapport trop long coupé proprement", long_.Length <= Rapport.ResumeMax + 20 && long_.Contains("[...]") && long_.EndsWith("```"), long_.Length.ToString());
    }

    // v254c : touche du calcul au choix, « Et ensuite ? » de l'assistant, niveau de l'équipe 1 par poste
    private static void ToucheEtNiveau(string d)
    {
        Langue.Choisir("fr");
        Verifier("touche : seules F5 à F9 sont admises, F9 sinon",
            Reglages.ToucheValide("f6") == "F6" && Reglages.ToucheValide("F12") == "F9" && Reglages.ToucheValide("F11") == "F9" && Reglages.ToucheValide(null) == "F9"
            && Reglages.ToucheValide(" F7 ") == "F7");
        Langue.Touche = "F7";
        var t = Langue.T("F9 : lancer (Maj+F9)", "F9: start (Shift+F9)");
        Langue.Touche = "F9";
        Verifier("touche : les textes qui nomment F9 prennent la touche choisie", t == "F7 : lancer (Maj+F7)" && Langue.T("F9", "F9") == "F9", t);

        // Niveau par poste : équipe 1 seule, RG 5 (S) à 0 (E), poste sans joueur gardé
        var json = "{ \"Career\": \"1/2\", \"FullGameDate\": \"2028-05-31\", \"TeamDrefs\": [ \"77\", \"88\" ], \"TeamTypes\": [ \"0\", \"16\" ], \"LastSquadDate\": \"2028-07-12\" }";
        string Ligne(string poste, int rg, string equipe, int na10) => string.Join("\t", "0", "u", "1", "50", "0", poste, "", "", rg.ToString(), "d", equipe, "0", "d", "OTHER", na10.ToString(), "0");
        var entete = "index\tuid\tmt_raw\tnote\tgardien\tposte\tfourchette\tmmax\trg\tdivision\tequipe\ttype_equipe\tdivision_equipe\tfamille\tna10\tpot10";
        var table = new[] { entete, Ligne("GK", 5, "77", 140), Ligne("GK", 3, "77", 120), Ligne("ST", 0, "77", 0), Ligne("ST", 5, "88", 150), Ligne("CB", 4, "770", 130), Ligne("CM", 4, "77", 125), Ligne("CM", 3, "77", 115) };
        var r = LectureNiveau.Calculer(json, table, "1/2");
        var gk = r.Postes.FirstOrDefault(p => p.Code == "GK"); var st = r.Postes.FirstOrDefault(p => p.Code == "ST"); var dm = r.Postes.FirstOrDefault(p => p.Code == "DM");
        var cb = r.Postes.FirstOrDefault(p => p.Code == "CB"); var cm = r.Postes.FirstOrDefault(p => p.Code == "CM");
        Verifier("niveau : équipe 1 seule (équipe B et référence voisine écartées), moyenne et meilleur",
            r.Probleme == "" && r.Postes.Count == 10 && gk.Joueurs == 2 && gk.Rg == 4 && gk.Meilleur == 5 && Math.Abs(gk.Na - 13.0) < 1e-9
            && st.Joueurs == 1 && st.Rg == 0 && double.IsNaN(st.Na) && dm.Joueurs == 0 && cb.Joueurs == 0 && cm.Rg == 3.5,
            r.Probleme + " | " + string.Join(",", r.Postes.Select(p => p.Code + p.Joueurs + ":" + p.Rg)));
        Verifier("niveau : lettres de la moyenne (3,5 -> A ; 3,4 -> B ; 0 -> E ; 5 -> S)",
            LectureNiveau.Lettre(3.5) == "A" && LectureNiveau.Lettre(3.4) == "B" && LectureNiveau.Lettre(0) == "E" && LectureNiveau.Lettre(5) == "S" && LectureNiveau.Lettre(4.49) == "A");
        Verifier("niveau : dernier calcul d'une autre carrière refusé", LectureNiveau.Calculer(json, table, "9/9").Probleme.Contains("autre carrière"));
        Verifier("niveau : fichier d'un autre format refusé", LectureNiveau.Calculer(json, new[] { "index\tuid" }, "1/2").Probleme.Contains("autre format"));
        Verifier("niveau : sans équipe 1 connue, rien d'inventé", LectureNiveau.Calculer("{}", table, "").Probleme.StartsWith("Pas encore"));
        Verifier("niveau : date la plus récente (effectif relu)", LectureNiveau.Date(r) == "Notes au 12 juillet 2028.", LectureNiveau.Date(r));

        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        Ecrire(d, LectureNiveau.Effectif, json, new UTF8Encoding(false));
        Ecrire(d, LectureNiveau.Table, string.Join("\n", table) + "\n", new UTF8Encoding(false));
        Ecrire(d, "fm27_carriere.txt", "carriere=1/2\n", new UTF8Encoding(false));
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            Application.DoEvents();
            f.MajNiveau();
            var tableau = Champ<TableauNiveau>(f, "_niveau");
            var lignes = Enumerable.Range(0, tableau.Lignes).Select(i => string.Join("|", tableau.Cellules(i))).ToArray();
            Verifier("niveau : tableau de l'onglet Notes (10 postes, GB à A, MD sans joueur)",
                tableau.Height > 0 && tableau.Lignes == 10 && lignes[0] == "GB (gardiens)|2|A|S|13,0" && lignes.Contains("MD|0|aucun|—|—") && lignes.Contains("BT|1|E|E|—")
                && Champ<TexteTheme>(f, "_niveauEntete").Text == "Notes au 12 juillet 2028.", "[" + Champ<TexteTheme>(f, "_niveauEntete").Text + "] " + string.Join(" / ", lignes));
            Ecrire(d, "fm27_carriere.txt", "carriere=5/5\n", new UTF8Encoding(false));
            f.MajNiveau();
            Verifier("niveau : autre carrière chargée : tableau caché, raison dite",
                tableau.Height == 0 && Champ<TexteTheme>(f, "_niveauEntete").Text.Contains("autre carrière"), Champ<TexteTheme>(f, "_niveauEntete").Text);

            Choisir(f, "_touche", "F7");
            Verifier("touche : F7 écrite, fenêtre refaite avec les textes en F7",
                f.Appliquer() && Fichier.Lire(Path.Combine(d, Dossier.Notes), true).Valeur("touche_calcul", "") == "F7" && Langue.Touche == "F7"
                && f.Suivante != null && Champ<CheckBox>(f.Suivante, "_f9").Text.StartsWith("F7 : lancer") && Champ<CheckBox>(f.Suivante, "_f9").Text.Contains("Maj+F7"),
                Message(f) + " | " + (f.Suivante == null ? "pas de fenêtre neuve" : Champ<CheckBox>(f.Suivante, "_f9").Text));
            Verifier("touche : relue au lancement", Reglages.ToucheDu(d) == "F7" && Reglages.ToucheDu("") == "F9");
            f.Suivante?.Dispose();
        }
        Langue.Touche = "F9";
        using (var dialogue = Assistant.Construire(out _))
            Verifier("assistant : « Et ensuite ? » explique Appliquer, lancer le jeu, puis le calcul seul",
                Tous(dialogue).Any(c => c.Text == "Et ensuite ?") && Tous(dialogue).Any(c => c.Text.StartsWith("1. Cliquez sur « Appliquer »") && c.Text.Contains("démarre seul")));
    }

    // v254d : onglet « Seuils RG » : seuils du championnat (même règle que le module), liste du club, postes choisis
    private static void SeuilsEtPostes(string d)
    {
        Langue.Choisir("fr");
        Langue.Touche = "F9";
        var json = "{ \"Career\": \"1/2\", \"FullGameDate\": \"2028-07-12\", \"TeamDrefs\": [ \"77\", \"88\" ], \"TeamTypes\": [ \"0\", \"16\" ], \"LastSquadDate\": \"\" }";
        var table = new List<string> { LectureNiveau.EnteteTable };
        int idx = 0;
        void Ajout(string poste, int n, int de, string division, string equipe, string uid = null, int rg = 0)
        {
            for (int i = 0; i < n; i++, idx++)
                table.Add(string.Join("\t", idx, uid ?? (5000 + idx).ToString(), de + i, de + i, poste == "GK" ? "1" : "0", poste, "0", "", rg, division, equipe, "0", division, poste, 2 * (de + i), ""));
        }
        Ajout("ST", 40, 30, "L1", "99"); Ajout("WG", 39, 30, "L1", "99"); Ajout("WG", 1, 69, "L1", "77", "85137101", 5);
        Ajout("WM", 5, 60, "L1", "77"); Ajout("CB", 12, 40, "L1", "77"); Ajout("ST", 50, 10, "L2", "66");
        var pools = new RgPostes.Pools();
        foreach (var c in table.Skip(1).Select(l => l.Split('\t'))) pools.Add(RgPostes.Pool(c[9], c[12], c[11]), c[5], int.Parse(c[3]));
        var r = LectureSeuils.Calculer(json, table, "1/2", RgPostes.DefaultThresholds);
        var st = r.Lignes.FirstOrDefault(l => l.Code == "ST"); var wm = r.Lignes.FirstOrDefault(l => l.Code == "WM"); var cb = r.Lignes.FirstOrDefault(l => l.Code == "CB");
        Verifier("seuils : championnat de l'équipe 1 (pas celui d'à côté), même règle et mêmes effectifs que le module",
            r.Probleme == "" && r.Lignes.Count == 10 && st.Joueurs == 40 && st.Niveau == RgPostes.AtPosition
            && st.Notes.SequenceEqual(RgPostes.MinimumNotes(pools.For("L1", "ST", out _), RgPostes.DefaultThresholds))
            && wm.Joueurs == 45 && wm.Niveau == RgPostes.AtNeighbour && cb.Niveau == RgPostes.AtDivision && cb.Joueurs == 97,
            r.Probleme + " | " + string.Join(",", r.Lignes.Select(l => l.Code + l.Joueurs + ":" + l.Niveau)));
        Verifier("seuils : centiles du fichier des couleurs ; invalides : ceux d'origine",
            LectureSeuils.Centiles(new Palette { SeuilsRg = new[] { "99", "90", "50", "20", "10" } }).SequenceEqual(new[] { 99, 90, 50, 20, 10 })
            && LectureSeuils.Centiles(new Palette { SeuilsRg = new[] { "95", "96", "60", "35", "15" } }).SequenceEqual(RgPostes.DefaultThresholds)
            && LectureSeuils.Centiles(null).SequenceEqual(RgPostes.DefaultThresholds));
        Verifier("seuils : autre carrière, pas d'équipe 1, autre format : rien d'inventé",
            LectureSeuils.Calculer(json, table, "9/9", null).Probleme.Contains("autre carrière") && LectureSeuils.Calculer("{}", table, "", null).Probleme.StartsWith("Pas encore")
            && LectureSeuils.Calculer(json, new[] { "index\tuid" }, "1/2", null).Probleme.Contains("autre format"));

        // Liste du club écrite par le module, réglage de la carrière, valeurs calculées
        var dossier = Path.Combine(d, LectureSuivi.Dossier, LectureSuivi.Cle("1/2"));
        Directory.CreateDirectory(dossier);
        Ecrire(d, Path.Combine(LectureSuivi.Dossier, LectureSuivi.Cle("1/2"), ChoixPostes.Fichier),
            "# suivi-v1\tdate=2028-07-12\nuid\tnom\tequipe\tage\tgardien\tposte\tna10\tna10_postes\tmaitrise_postes\n" +
            "85137101\tAmine Harit\tMarseille\t31\t0\tWG\t141\t80,90,100,110,120,135,138,141,132\t1,1,1,1,10,20,20,20,5\n" +
            "19158043\tEmerson\tMarseille\t29\t0\tFB\t120\t110,120,118,100,100,90,105,95,80\t10,20,20,5,5,1,12,1,1\n" +
            "777\tLe Gardien\tMarseille\t30\t1\tGK\t130\t\t\n", new UTF8Encoding(false));
        var joueurs = ChoixPostes.LireJoueurs(Path.Combine(dossier, ChoixPostes.Fichier));
        Verifier("liste du club : relue (gardien compris), NA et maîtrise par poste ; autre format : rien",
            joueurs.Count == 3 && joueurs[0].Na("ST") == 132 && joueurs[0].HorsPoste("ST") && !joueurs[0].HorsPoste("AM") && joueurs[2].Gardien
            && ChoixPostes.LireJoueurs(Path.Combine(d, "absent.tsv")) == null);
        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        Ecrire(d, LectureNiveau.Effectif, json, new UTF8Encoding(false));
        Ecrire(d, LectureNiveau.Table, string.Join("\n", table) + "\n", new UTF8Encoding(false));
        Ecrire(d, "fm27_carriere.txt", "carriere=1/2\n", new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(d, CareerSettings.Folder));
        Ecrire(d, Path.Combine(CareerSettings.Folder, PostesChoisis.FileName("1/2")), "note_poste_choisi=1\n4242=CM\n", new UTF8Encoding(false));
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            Application.DoEvents();
            int onglet = Enumerable.Range(0, f.Onglets.TabCount).First(i => f.Onglets.TabPages[i].Text == "Seuils RG");
            f.Onglets.SelectedIndex = onglet;
            f.MajNiveau();
            f.MajSeuils();
            Application.DoEvents();
            var page = f.Onglets.TabPages[onglet];
            var seuils = Champ<TableauSeuils>(f, "_seuils");
            var lignes = Enumerable.Range(0, seuils.Lignes).Select(i => string.Join("|", seuils.Cellules(i))).ToArray();
            Verifier("onglet Seuils RG : seuils en NA par poste (BT : S dès 13,6), comparé à, niveau de l'équipe 1 déplacé ici",
                seuils.Height > 0 && lignes.Contains("BT|ce poste|40|13,6|12,8|10,8|8,8|7,2") && lignes.Contains("M (D/G)|MO (D/G) + M (D/G)|45|" + string.Join("|", wm.Notes.Select(LectureSeuils.Na)))
                && lignes.Any(l => l.StartsWith("D (C)|tout le championnat|97|")) && Tous(page).Contains(Champ<TableauNiveau>(f, "_niveau"))
                && !Tous(f.Onglets.TabPages[2]).Contains(Champ<TableauNiveau>(f, "_niveau")) && Champ<TexteTheme>(f, "_seuilsEntete").Text == "Notes au 12 juillet 2028.",
                string.Join(" / ", lignes));
            var postes = Champ<ChoixPostes>(f, "_postes");
            Verifier("postes choisis : joueurs de champ du club seulement (pas d'échange avec un gardien), case de la note cochée par défaut",
                postes.Liste.Items.Count == 2 && postes.Liste.Items.Cast<ChoixPostes.Joueur>().All(j => !j.Gardien) && postes.Note.Checked && Tous(page).Contains(postes.Note));
            Verifier("postes choisis : joueur parti gardé, sans effet, et dit", postes.Lignes().Any(l => l.Uid == "4242" && l.Texte.Contains("plus dans la liste du club")));
            postes.Liste.SelectedIndex = 0;   // Harit
            var bu = postes.Poste.Items.Cast<object>().Select(x => x.ToString()).ToList();
            Verifier("postes choisis : chaque poste de champ avec la NA du joueur à ce poste ; hors poste et meilleur poste marqués",
                bu.Count == 9 && bu.Contains("BT — NA 13,2 (hors poste)") && bu.Contains("MO (D/G) — NA 14,1 (meilleur poste)") && bu.Contains("MO (C) — NA 13,5") && !bu.Any(x => x.StartsWith("GB")),
                string.Join(" ; ", bu));
            postes.Poste.SelectedIndex = bu.IndexOf("BT — NA 13,2 (hors poste)");
            postes.PlacerChoisi();
            postes.Retirer("4242");
            Verifier("postes choisis : Harit placé en BT, marqué hors poste ; changement à appliquer",
                postes.Modifie && postes.Lignes().Count == 1 && postes.Lignes()[0].Texte == "Amine Harit (Marseille) : MO (D/G) NA 14,1 → BT NA 13,2 · hors poste",
                string.Join(" / ", postes.Lignes().Select(l => l.Texte)));
            postes.Liste.SelectedIndex = 1;   // Emerson, au milieu gauche : naturel ? non (12)
            postes.Poste.SelectedIndex = postes.Poste.Items.Cast<object>().Select(x => x.ToString()).ToList().FindIndex(x => x.StartsWith("M (D/G)"));
            postes.PlacerChoisi();
            var chemin = Path.Combine(d, CareerSettings.Folder, PostesChoisis.FileName("1/2"));
            Verifier("postes choisis : « Appliquer » écrit le fichier de la carrière (note au poste choisi)",
                f.Appliquer() && PostesChoisis.Parse(File.ReadAllLines(chemin)).Empreinte() == "1;19158043=WM;85137101=ST" && Message(f).Contains("postes choisis") && !postes.Modifie,
                Message(f) + " | " + File.ReadAllText(chemin));
            Champ<ChoixPostes>(f, "_postes").Note.Checked = false;
            Verifier("postes choisis : case décochée écrite (RG seul)", f.Appliquer() && PostesChoisis.Parse(File.ReadAllLines(chemin)).Note == false, Message(f));
            postes = Champ<ChoixPostes>(f, "_postes");
            postes.Liste.SelectedIndex = 1;
            postes.Poste.SelectedIndex = postes.Poste.Items.Cast<object>().Select(x => x.ToString()).ToList().FindIndex(x => x.Contains("(meilleur poste)"));
            postes.PlacerChoisi();
            Verifier("postes choisis : remis à son meilleur poste, le joueur sort de la liste", postes.Lignes().Count == 1 && postes.Modifie && f.Appliquer()
                && PostesChoisis.Parse(File.ReadAllLines(chemin)).Empreinte() == "0;85137101=ST");
            var avant = File.ReadAllText(chemin);   // poste choisi devenu depuis son meilleur poste (le joueur a progressé)
            File.WriteAllText(chemin, "note_poste_choisi=1\n85137101=WG\n", new UTF8Encoding(false));
            var devenu = new ChoixPostes();
            devenu.Charger(d, "1/2");
            Verifier("postes choisis : poste choisi devenu son meilleur poste : dit sans effet",
                devenu.Lignes().Count == 1 && devenu.Lignes()[0].Texte == "Amine Harit (Marseille) : MO (D/G) : c'est maintenant son meilleur poste, le réglage est sans effet.",
                string.Join(" / ", devenu.Lignes().Select(l => l.Texte)));
            File.WriteAllText(chemin, avant, new UTF8Encoding(false));

            // Niveau de l'équipe 1 : le joueur déplacé compte au poste choisi, une fois le module passé
            Ecrire(d, PostesCalcules.FileName, PostesCalcules.Text("1/2", new[] { new PosteCalcule { Index = 79, Uid = "85137101", Position = "ST", MtRaw = 66, Note = 66, Na10 = 132, Team = "77" } }), new UTF8Encoding(false));
            var dep = LectureNiveau.Deplaces(d, "1/2");
            var niv = LectureNiveau.Calculer(json, table, "1/2", dep);
            Verifier("niveau : joueur placé ailleurs compté au poste choisi (NA du meilleur poste, la case étant décochée)",
                dep.Count == 1 && dep["85137101"].Poste == "ST" && dep["85137101"].Na10 == null
                && niv.Postes.First(p => p.Code == "ST").Joueurs == 1 && niv.Postes.First(p => p.Code == "WG").Joueurs == 0
                && Math.Abs(niv.Postes.First(p => p.Code == "ST").Na - 13.8) < 1e-9 && niv.Postes.First(p => p.Code == "ST").Meilleur == 5);
            Ecrire(d, Path.Combine(CareerSettings.Folder, PostesChoisis.FileName("1/2")), "note_poste_choisi=1\n85137101=ST\n", new UTF8Encoding(false));
            bool coche = LectureNiveau.Deplaces(d, "1/2")["85137101"].Na10 == 132;
            Ecrire(d, Path.Combine(CareerSettings.Folder, PostesChoisis.FileName("1/2")), "85137101=CM\n", new UTF8Encoding(false));
            Verifier("niveau : case cochée : NA au poste choisi ; poste changé depuis : ignoré", coche && LectureNiveau.Deplaces(d, "1/2").Count == 0);
        }
    }

    // v254 : « Cette semaine » : lecture du relevé du module, textes en clair, carte en direct
    private static void SemaineEnDirect(string d)
    {
        Langue.Choisir("fr");
        var maj = DateTime.UtcNow.AddSeconds(-30).ToString("o", CultureInfo.InvariantCulture);
        var texte = "# semaine-v1\tdate=2028-07-12\tmaj=" + maj + "\n" +
            "jeunes\t2000784175\t1\t2028-07-17\tV1 YOUTH - AlexJeuVideal.fmf\t\tmode:youth\t\t\n" +
            "1\t866\t1\t2028-07-17\tPREP - Mer Dim - SEM 3-6 - AJV.fmf\tMer,Dim\tcalendrier:prep36\t\t\n" +
            "2\t10000002\t0\t2028-07-10\tPHYSICAL YOUTH - AlexJeuVideal.fmf\t\tmode:physical\tVERIFIED\t\n" +
            "1\t866\t0\t2028-07-10\tDEV 02 - Dim - Mer - Dim.fmf\tMer,Dim\tmatchs\tSENT\t\n" +
            "jeunes\t2000784175\t0\t2028-07-10\tMON YOUTH.fmf\t\tmode:myyouth\t\tMON YOUTH.fmf\n" +
            "2\t10000002\t1\t\t\t\toff\t\t\n";
        var r = LectureSemaine.Lire(texte);
        Verifier("semaine : relevé lu, équipe 1 puis équipe 2 puis jeunes, semaine en cours d'abord",
            r != null && r.Lignes.Count == 6 && r.DateJeu == new DateTime(2028, 7, 12)
            && string.Join(",", r.Lignes.Select(l => l.Cat + l.Semaine)) == "10,11,20,21,jeunes0,jeunes1",
            r == null ? "null" : string.Join(",", r.Lignes.Select(l => l.Cat + l.Semaine)));
        Verifier("semaine : format inconnu ou fichier vide refusés", LectureSemaine.Lire("autre chose") == null && LectureSemaine.Lire("") == null);
        var l0 = r.Lignes[0];
        Verifier("semaine : raison et état en clair (matchs, calendrier, réglage, désactivé)",
            LectureSemaine.Raison(l0) == "Matchs mer. et dim." && LectureSemaine.Etat(l0, out var n0) == "Posé" && n0 == LectureSemaine.Niveau.Bon
            && LectureSemaine.Raison(r.Lignes[1]) == "Calendrier · Pré-saison : semaines 3 à 6"
            && LectureSemaine.Etat(r.Lignes[2], out _) == "Vérifié" && LectureSemaine.Raison(r.Lignes[2]) == "Réglage · Physique"
            && LectureSemaine.Raison(r.Lignes[3]) == "Désactivé dans les réglages" && LectureSemaine.Programme(l0) == "DEV 02 - Dim - Mer - Dim",
            LectureSemaine.Raison(l0) + " | " + LectureSemaine.Raison(r.Lignes[1]) + " | " + LectureSemaine.Raison(r.Lignes[2]));
        Verifier("semaine : programme introuvable signalé en alerte",
            LectureSemaine.Etat(r.Lignes[4], out var n4) == "Introuvable" && n4 == LectureSemaine.Niveau.Alerte);
        Verifier("semaine : en-tête selon l'état (jeu ouvert, fermé, rien encore, entraînement coupé)",
            LectureSemaine.Entete(r, DateTime.UtcNow, true, true).StartsWith("Date du jeu : 12 juillet 2028 · mis à jour il y a ")
            && LectureSemaine.Entete(r, DateTime.UtcNow, false, true).StartsWith("Jeu fermé")
            && LectureSemaine.Entete(null, DateTime.UtcNow, true, true).StartsWith("Lancez le jeu")
            && LectureSemaine.Entete(r, DateTime.UtcNow, true, false).StartsWith("Entraînement automatique coupé"),
            LectureSemaine.Entete(r, DateTime.UtcNow, true, true));
        Verifier("semaine : jours en anglais",
            ((Func<bool>)(() => { Langue.Choisir("en"); var j = LectureSemaine.Jours("Mer,Sam,Dim"); Langue.Choisir("fr"); return j == "Wed, Sat and Sun"; }))());
        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        Ecrire(d, LectureSemaine.Fichier, texte, new UTF8Encoding(false));
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            Application.DoEvents();
            f.MajSemaine();
            var tableau = Champ<TableauSemaine>(f, "_semaine");
            var manque = Champ<TexteTheme>(f, "_semaineManque");
            Verifier("semaine : carte de l'onglet Entraînement remplie (6 lignes) et programme manquant expliqué",
                tableau.Lignes == 6 && tableau.Visible && manque.Visible && manque.Text.StartsWith("Introuvable : MON YOUTH."),
                tableau.Lignes + " | " + manque.Text);
            File.WriteAllText(Path.Combine(d, LectureSemaine.Fichier), texte.Replace("\tSENT\t", "\tVERIFIED\t").Replace("MON YOUTH.fmf\n", "\n"), new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(Path.Combine(d, LectureSemaine.Fichier), DateTime.UtcNow.AddSeconds(5));
            f.MajSemaine();
            Verifier("semaine : en direct, le fichier réécrit est relu (alerte levée)", !manque.Visible && tableau.Lignes == 6, manque.Text);
        }
    }

    private static void Presentation(string d)
    {
        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        foreach (var langue in new[] { "fr", "en" })
        {
            Langue.Choisir(langue);
            using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
            {
                f.Show();
                Application.DoEvents();
                var credits = f.Onglets.TabPages[f.Onglets.TabCount - 1];
                var visibles = Textes(f).Where(t => t != null).Except(Tous(credits).Select(c => c.Text)).ToArray();
                var jargon = visibles.Where(t => new[] { "HG22", "Dev Meta", "Full Dev", "MMAX", "POSTE+", "PROG", "Meta +" }.Any(t.Contains)).Distinct().ToArray();
                Verifier("présentation (" + langue + ") : aucun nom de test ni jargon interne hors Crédits", jargon.Length == 0, string.Join(" | ", jargon));
                var styles = (string[][])typeof(Fenetre).GetProperty("Styles", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                string Nom(string code) => styles.First(x => x[0] == code)[1];
                Verifier("présentation (" + langue + ") : Belle fiche (efficacite) = Progression maximale, fichiers DEV (fulldev) = Progression + victoire",
                    Nom("efficacite") == Langue.T("Progression maximale", "Maximum progress") && Nom("fulldev") == Langue.T("Progression + victoire", "Progress + winning")
                    && Cal.CourtStyle("efficacite") == Langue.T("Progression max", "Max progress") && Cal.CourtStyle("fulldev") == Langue.T("Prog. + victoire", "Prog. + winning"),
                    Nom("efficacite") + " / " + Nom("fulldev"));
                var pages = f.Onglets.TabPages.Cast<TabPage>().Select(t => t.Text).ToArray();
                Verifier("présentation (" + langue + ") : 9 pages (v254d : Seuils RG), la vue tactique réunie à l'affichage, le suivi réduit à la force des équipes",
                    pages.Length == 9 && pages[3] == Langue.T("Seuils RG", "RNK thresholds") && pages[4] == Langue.T("Affichage dans le jeu", "In-game display") && pages[6] == Langue.T("Force des équipes", "Team strength")
                    && !pages.Contains("Vue tactique") && !pages.Contains("Tactics"), string.Join(", ", pages));
                var bas = Tous(f).OfType<BoutonTheme>().Where(x => x.FindForm() == f && !f.Onglets.Contains(x) && x.Parent?.Parent?.Parent is Bande).Select(x => x.Text).ToArray();
                Verifier("présentation (" + langue + ") : barre du bas réduite à Fermer et Appliquer", bas.SequenceEqual(new[] { Langue.T("Fermer", "Close"), Langue.T("Appliquer", "Apply") }), string.Join(", ", bas));
                var etat = f.Onglets.TabPages[7];
                Verifier("présentation (" + langue + ") : « Valeurs recommandées » et le dossier des réglages dans État et touches",
                    Tous(etat).Contains(Champ<Button>(f, "_origine")) && Tous(etat).OfType<BoutonTheme>().Any(x => x.Text == Langue.T("Ouvrir le dossier des réglages", "Open the settings folder")));
                var jeu = Champ<Puce>(f, "_jeu");
                Verifier("présentation (" + langue + ") : le jeu trouvé dit en clair, sans chemin à l'écran", jeu.Text == Langue.T("Football Manager 27 trouvé", "Football Manager 27 found")
                    && !visibles.Any(t => t.Contains(d)), jeu.Text);
                Verifier("présentation (" + langue + ") : marque et icône de fenêtre", f.Icon != null && Tous(f).OfType<Marque>().Count() == 1);
            }
        }
        Langue.Choisir("fr");
        using (var f = new Fenetre("", null, "clair"))
            Verifier("présentation : sans dossier, le jeu introuvable est dit", Champ<Puce>(f, "_jeu").Text.StartsWith("Jeu introuvable"), Champ<Puce>(f, "_jeu").Text);
        // v254h : logo D. Icône intégrée au .exe, une image par taille ; en-tête bleu en thème clair, blanc en sombre
        using (var flux = typeof(Marque).Assembly.GetManifestResourceStream("Adjoint27.ico"))
        {
            var octets = new byte[flux?.Length ?? 0];
            if (flux != null) flux.Read(octets, 0, octets.Length);
            int nombre = octets.Length >= 6 ? BitConverter.ToInt16(octets, 4) : 0;
            var tailles = Enumerable.Range(0, nombre).Select(i => octets[6 + 16 * i] == 0 ? 256 : (int)octets[6 + 16 * i]).ToArray();
            Verifier("logo : icône intégrée au .exe, de 16 à 256 px", flux != null && new[] { 16, 20, 24, 32, 40, 48, 64, 256 }.All(tailles.Contains), string.Join(",", tailles));
            using (var petite = new Icon(Marque.Icone(), 16, 16))
                Verifier("logo : l'image de 16 px sert à la barre de titre", petite.Width == 16 && petite.Height == 16, petite.Width + "x" + petite.Height);
        }
        foreach (var theme in new[] { "clair", "sombre" })
            using (var f = new Fenetre("", null, theme))
            {
                var marque = Tous(f).OfType<Marque>().Single();
                using (var image = new Bitmap(marque.Width, marque.Height))
                {
                    marque.DrawToBitmap(image, new Rectangle(0, 0, marque.Width, marque.Height));
                    float k = marque.Width / 64f;
                    var jambe = image.GetPixel((int)(21 * k), (int)(32 * k));     // milieu de la jambe gauche du A
                    var ballon = image.GetPixel((int)(32 * k), (int)(39 * k));
                    bool encre = theme == "clair" ? jambe.B > 150 && jambe.R < 60 : jambe.R > 220 && jambe.G > 220 && jambe.B > 220;
                    Verifier("logo : en-tête " + (theme == "clair" ? "bleu en thème clair" : "blanc en thème sombre") + ", ballon ambre",
                        encre && ballon.R > 230 && ballon.G > 150 && ballon.B < 80, jambe + " / " + ballon);
                }
            }
        Theme.Choisir("clair");
    }

    // v242 : colonne de navigation, compteur de changements, recherche
    private static void Coque(string d)
    {
        Ecrire(d, Dossier.Colonnes, ColonnesNeuves);
        Ecrire(d, Dossier.Notes, NotesNeuves);
        using (var f = new Fenetre(d, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            Application.DoEvents();
            var nav = Champ<Navigation>(f, "_nav");
            var pastille = Champ<Puce>(f, "_changements");
            var recherche = Champ<ChampRecherche>(f, "_recherche");
            Verifier("coque : une entrée de navigation par page, dans l'ordre", nav.Nombre == f.Onglets.TabCount
                && Enumerable.Range(0, nav.Nombre).All(i => nav.TexteDe(i) == f.Onglets.TabPages[i].Text), nav.Nombre + " " + f.Onglets.TabCount);
            f.Onglets.SelectedIndex = 3;
            Verifier("coque : changer de page met la navigation à jour", nav.Choisie == 3);
            Verifier("coque : sans modification, « tout est appliqué »", pastille.Text == "Tout est appliqué", pastille.Text);
            Cocher(f, "_calculAuto", !Champ<CheckBox>(f, "_calculAuto").Checked);
            Verifier("coque : un réglage changé est compté", pastille.Text == "1 changement à appliquer", pastille.Text);
            Cocher(f, "_discret", !Champ<CheckBox>(f, "_discret").Checked);
            Verifier("coque : deux réglages changés sont comptés", pastille.Text == "2 changements à appliquer", pastille.Text);
            Cocher(f, "_discret", !Champ<CheckBox>(f, "_discret").Checked);
            Verifier("coque : un réglage remis comme avant n'est plus compté", pastille.Text == "1 changement à appliquer", pastille.Text);
            Verifier("coque : Appliquer remet le compteur à zéro", f.Appliquer() && pastille.Text == "Tout est appliqué", pastille.Text + " " + Message(f));
            recherche.Saisie.Text = "gardiens";
            Verifier("coque : la recherche ouvre la page qui contient le réglage et la compte", f.Onglets.SelectedIndex == 2 && nav.ResultatsDe(2) >= 1 && nav.ResultatsDe(0) == 0, f.Onglets.SelectedIndex + " " + nav.ResultatsDe(2));
            recherche.Saisie.Text = "ENTRAINEMENT AUTOMATIQUE";
            Verifier("coque : la recherche ignore accents et majuscules", f.Onglets.SelectedIndex == 0 && nav.ResultatsDe(0) >= 1, f.Onglets.SelectedIndex + " " + nav.ResultatsDe(0));
            var cases = Tous(f).OfType<CaseTheme>().Where(c => c.Surligne).ToArray();
            Verifier("coque : le réglage trouvé est surligné", cases.Length == 1 && cases[0].Text.StartsWith("Entraînement automatique"), cases.Length.ToString());
            recherche.Saisie.Text = "Deux équipes de jeunes";
            var plus = Tous(f).OfType<LienPlus>().Where(l => l.Detail.Text.StartsWith("Deux équipes de jeunes")).ToArray();
            Verifier("coque : une phrase cachée derrière « plus de détails » est trouvée et ouverte", plus.Length == 1 && plus[0].Text.StartsWith("Moins") && nav.ResultatsDe(0) == 1, plus.Length + " " + nav.ResultatsDe(0));
            recherche.Saisie.Text = "zzzzzz";
            Verifier("coque : rien de trouvé : aucun surlignage, aucun compteur, page inchangée", Tous(f).OfType<CaseTheme>().All(c => !c.Surligne)
                && Tous(f).OfType<TexteTheme>().All(t => !t.Surligne) && Enumerable.Range(0, nav.Nombre).All(i => nav.ResultatsDe(i) == 0) && f.Onglets.SelectedIndex == 0);
            recherche.Saisie.Text = "";
            Verifier("coque : recherche effacée : plus aucun surlignage", Tous(f).OfType<CaseTheme>().All(c => !c.Surligne) && Tous(f).OfType<TexteTheme>().All(t => !t.Surligne));
            f.Hide();
        }
    }

    private static void Couleurs(string d)
    {
        var chemin = Path.Combine(d, Dossier.Couleurs);
        var p = Palette.Origine();
        Verifier("couleurs d'origine valides", p.Erreur() == null, p.Erreur() ?? "");
        File.WriteAllText(chemin, p.Json(), new UTF8Encoding(false));
        var relu = Palette.Lire(chemin, out var a);
        Verifier("couleurs écrites puis relues à l'identique", a == null && relu.Json() == p.Json(), a ?? "");
        Verifier("percentiles et conversion affichés simplement", relu.Na[0][0] == "99" && relu.Bandes[0][0] == "18.0" && relu.Bandes[0][2] == "95");
        File.WriteAllText(chemin, "{ \"schema\": \"autre\" }");
        Verifier("fichier de couleurs étranger : origine et avertissement",
            Palette.Lire(chemin, out a).Empreinte() == Palette.Origine().Empreinte() && a != null);
        Verifier("codes couleur", Palette.Couleur(" 0f0 ") == "#00FF00" && Palette.Couleur("#00ff00") == "#00FF00"
            && Palette.Couleur("#00FF0") == null && Palette.Couleur("vert") == null);
        var refus = new List<Action<Palette>>
        {
            x => x.Bandes[0][0] = "21", x => x.Bandes[3][2] = "80,5", x => x.Bandes[5][1] = "", x => x.Gen[4] = "#12",
            x => x.Na[1][0] = "99", x => x.Na[6][0] = "-1", x => x.SeuilsRg[1] = "95", x => x.CouleursRg[5] = "",
        };
        Verifier("saisies invalides toutes refusées", refus.All(change => { var x = Palette.Origine(); change(x); return x.Erreur() != null; }));

        // Palette modifiée, avec ce que le module doit en tirer (relue par NoteModesHarness)
        p = Palette.Origine();
        p.Bandes[3] = new[] { "14,0", "14,9", "60", "65" };
        p.Gen = new[] { "#123456", "#234567", "#345678", "#102000", "#F0E000", "#456789", "#56789A", "#6789AB" };
        p.Na[0] = new[] { "98,5", "#ABCDEF" };
        p.SeuilsRg[0] = "97"; p.CouleursRg[1] = "#010203";
        Verifier("palette modifiée valide (virgule acceptée)", p.Erreur() == null, p.Erreur() ?? "");
        File.WriteAllText(chemin, p.Json(), new UTF8Encoding(false));
        var attendu = new StringBuilder("bande\t70\t60\nna\t99\t#ABCDEF\nna\t96\t#00DA00\nseuil\tS\t97\nrg\t4\t#010203\n");
        for (int n = 40; n <= 99; n++) attendu.Append("gen\t").Append(n).Append('\t').Append(Palette.CouleurGen(n, p.Gen)).Append('\n');
        File.WriteAllText(Path.Combine(d, "attendu.tsv"), attendu.ToString());
    }

    private static void Dossiers(string d)
    {
        var jeu = Directory.CreateDirectory(Path.Combine(d, "Football Manager 27")).FullName;
        var config = Directory.CreateDirectory(Path.Combine(jeu, "BepInEx", "config")).FullName;
        Ecrire(config, Dossier.Colonnes, "actif=1\r\n");
        Ecrire(jeu, "fm.exe", "");
        Verifier("choix : jeu, BepInEx, config, fm.exe, fichier des colonnes", new[]
        {
            jeu, Path.Combine(jeu, "BepInEx"), config, Path.Combine(jeu, "fm.exe"), Path.Combine(config, Dossier.Colonnes),
        }.All(x => Dossier.DepuisChoix(x) == config));
        var ailleurs = Directory.CreateDirectory(Path.Combine(d, "ailleurs")).FullName;
        Verifier("choix sans réglages : refusé", Dossier.DepuisChoix(ailleurs) == "" && Dossier.DepuisChoix("") == "");
        var outil = Directory.CreateDirectory(Path.Combine(jeu, "Reglages")).FullName;
        Verifier("fenêtre posée dans le dossier du jeu : trouvé", Dossier.Trouver(null, outil, "", new string[0]) == config);
        Verifier("dossier retenu", Dossier.Trouver(null, ailleurs, config, new string[0]) == config);
        var steam = Directory.CreateDirectory(Path.Combine(d, "Steam")).FullName;
        var biblio = Directory.CreateDirectory(Path.Combine(d, "Biblio")).FullName;
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        Ecrire(Path.Combine(steam, "steamapps"), "libraryfolders.vdf", "\"libraryfolders\"\n{\n \"1\"\n {\n  \"path\"  \"" + biblio.Replace(@"\", @"\\") + "\"\n }\n}\n");
        var config2 = Directory.CreateDirectory(Path.Combine(biblio, "steamapps", "common", Dossier.Jeu, "BepInEx", "config")).FullName;
        Ecrire(config2, Dossier.Colonnes, "actif=1\r\n");
        Verifier("bibliothèque Steam secondaire : trouvé", Dossier.Trouver(null, ailleurs, "", new[] { steam }) == config2);
        Verifier("dossier imposé : seul essayé", Dossier.Trouver(ailleurs, outil, config, new[] { steam }) == "");

        Ecrire(config, "fm27_notes_etat.txt", "date_jeu=2026-11-16\nextraction=2026-12-04_10-30-00\ncarriere=x\ncalcul=y\n");
        Ecrire(config, "fm27_notes.meta.json", "{\"playerCount\":12345}");
        var r = Lus(Neuf(d, "etat"), "", "frequence=2s\r\ncalcul_jeu=2\r\n");
        var texte = string.Join("\n", Etat.Decrire(config, r, Fichier.Lire(Path.Combine(d, "etat", Dossier.Notes), true)));
        Verifier("état : dernier et prochain calcul, nombre de joueurs",
            texte.Contains("lundi 16/11/2026") && texte.Contains("04/12/2026 à 10:30") && texte.Contains("lundi 30/11/2026")
            && texte.Contains("345") && !texte.Contains("Attention"), texte);

        Verifier("équipes : rien écrit encore", Etat.Equipes(config) == "");
        Ecrire(config, "PHASE10_TEAMS_STATUS.txt", "TEAMS=3 calendar=True\r\nteam=1 type=16 mode=matches stage=0 file= attempts=9\r\n" +
            "  S+0 M= -> 19 - Sam - Sam.fmf (L=Sam aucun match (regle Sam-Sam) | lu=oui)\r\n  S+1 M=2 -> rien (programme absent)\r\n" +
            "team=2 type=11 mode=youth stage=0 file= attempts=9\r\n  S+0 M= -> V1 (essai).fmf (mode youth)\r\n");
        var equipes = Etat.Equipes(config);
        Verifier("équipes : lisible", equipes.StartsWith("Équipe 2 (B / réserve)\r\n      cette semaine : 19 - Sam - Sam\r\n" +
            "      semaine suivante : rien à poser\r\nJeunes\r\n      cette semaine : V1 (essai)\r\nÉcrit le "), equipes);

        // v238d : programmes écartés par le module (nom interne différent du nom du fichier)
        Verifier("refusés : rien d'écarté, aucun avertissement", Etat.Refuses(config).Length == 0 && !texte.Contains("écartés"));
        Ecrire(config, "PHASE10_FICHIERS_REFUSES.txt", "DEV 18 - Sam - Ven.fmf|1234|639000000000000000\r\nSEMI PRO.fmf|99|1\r\nligne abîmée\r\n");
        var refuses = Etat.Refuses(config);
        var avertissement = string.Join("\n", Etat.Decrire(config, r, Fichier.Lire(Path.Combine(d, "etat", Dossier.Notes), true)));
        Verifier("refusés : noms lus sans extension, ligne abîmée ignorée",
            refuses.Length == 2 && refuses[0] == "DEV 18 - Sam - Ven" && refuses[1] == "SEMI PRO", string.Join(";", refuses));
        Verifier("refusés : l'état prévient et dit quoi faire",
            avertissement.Contains("écartés par le module") && avertissement.Contains("DEV 18 - Sam - Ven, SEMI PRO") &&
            avertissement.Contains("PHASE10_FICHIERS_REFUSES.txt"), avertissement);

        // v240 : état de la relecture de l'effectif
        Verifier("effectif : éteint, rien dans l'état", Etat.Effectif(config, r).Length == 0);
        var re = Lus(Neuf(d, "etat2"), "effectif_quotidien=1\r\ncouleurs_age_semaines=4\r\n", "frequence=2s\r\n");
        Verifier("effectif : rien d'enregistré, l'état dit de lancer un calcul complet",
            string.Join("\n", Etat.Effectif(config, re)).Contains("pas encore de calcul complet"));
        Ecrire(config, "fm27_effectif.json", "{\"FullGameDate\":\"2026-07-01\",\"LastSquadDate\":\"2026-07-10\"}");
        var jeune = string.Join("\n", Etat.Effectif(config, re));
        Verifier("effectif : seuils jeunes, pas d'avertissement",
            jeune.Contains("mercredi 01/07/2026") && jeune.Contains("9 jour(s)") && jeune.Contains("4 semaine") && !jeune.Contains("Attention"), jeune);
        Ecrire(config, "fm27_effectif.json", "{\"FullGameDate\":\"2026-07-01\",\"LastSquadDate\":\"2026-08-05\"}");
        var vieux = string.Join("\n", Etat.Effectif(config, re));
        Verifier("effectif : limite atteinte, un calcul complet sera lancé", vieux.Contains("35 jour(s)") && vieux.Contains("Attention") && vieux.Contains("sera lancé"), vieux);
        var sansAuto = string.Join("\n", Etat.Effectif(config, Lus(Neuf(d, "etat3"), "effectif_quotidien=1\r\n", "auto=0\r\n")));
        Verifier("effectif : limite atteinte sans calcul automatique, l'état renvoie à F9", sansAuto.Contains("F9"), sansAuto);
        Ecrire(config, "fm27_effectif.json", "pas du json");
        Verifier("effectif : fichier abîmé : comme s'il n'y avait rien",
            string.Join("\n", Etat.Effectif(config, re)).Contains("pas encore de calcul complet"));
        File.Delete(Path.Combine(config, "fm27_effectif.json"));

        // v240 : rapport de diagnostic (masquage, filtre, contenu, zip)
        var m = Rapport.Masquer("C:\\Users\\Jean Dupont\\Games\\x lancé par Jean Dupont sur PC-DE-JEAN, écrire à jean.d@exemple.fr ; D:\\Users\\bob\\a ; /home/alice/b ; /Users/zoe/c", "Jean Dupont", "PC-DE-JEAN");
        Verifier("rapport : noms, machine, chemins personnels et courriels masqués",
            !m.Contains("Jean") && !m.Contains("Dupont") && !m.Contains("PC-DE-JEAN") && !m.Contains("@") && !m.Contains("bob") && !m.Contains("alice") && !m.Contains("zoe")
            && m.Contains("C:\\Users\\<utilisateur>\\Games") && m.Contains("D:\\Users\\<utilisateur>\\a") && m.Contains("/home/<utilisateur>/b") && m.Contains("/Users/<utilisateur>/c"), m);
        var sha = new string('a', 32) + new string('7', 32);
        var mixte = "xyz" + string.Concat(Enumerable.Repeat("AbC9+/", 20)) + "end";
        var s = Rapport.Masquer("somme " + sha + " donnees " + mixte, "", "");
        Verifier("rapport : somme de contrôle gardée, longue donnée encodée retirée", s.Contains(sha) && !s.Contains("AbC9+/AbC9") && s.Contains(Rapport.Retire), s);
        Verifier("rapport : nom d'utilisateur trop court ou vide : rien de masqué à tort", Rapport.Masquer("go to ab and Ab", "ab", "") == "go to ab and Ab" && Rapport.Masquer("x", null, null) == "x");
        var seances = Rapport.FiltrerSeances("Tir / Gym\r\nPSG v Lyon\r\n" + mixte + mixte + "\r\nRécupération\r\n\r\n" + new string('x', 250) + "\r\nParis contre Lens\r\n");
        Verifier("rapport : séances inconnues : rencontres, données encodées et lignes démesurées retirées", seances == "Tir / Gym\r\nRécupération", seances);

        var bep = Path.GetDirectoryName(config);
        Ecrire(bep, "LogOutput.log", "[Info] C:\\Users\\" + Environment.UserName + "\\jeu ouvert\r\nfin\r\n");
        Ecrire(config, "PHASE10_SEANCES_INCONNUES.txt", "Tir / Gym\r\nPSG v Lyon\r\n");
        Ecrire(config, "PHASE10_TEAMS_STATUS.txt", "team=1 type=16\r\n");
        Ecrire(config, "fm27_notes.tsv", "index\tnote\n1\t55\n");
        Ecrire(config, "gros.txt", "x");
        Directory.CreateDirectory(Path.Combine(bep, "plugins"));
        Ecrire(Path.Combine(bep, "plugins"), "FM27Explorer.dll", "faux module");
        var pieces = Rapport.Rassembler(config, Environment.UserName, Environment.MachineName, "Windows essai", "2.24.0.0");
        var noms = pieces.Select(x => x.Nom).ToList();
        Verifier("rapport : résumé, réglages, journaux et fin du journal du jeu ; jamais les notes des joueurs",
            noms[0] == "00_resume.txt" && noms.Contains(Dossier.Colonnes) && noms.Contains("PHASE10_TEAMS_STATUS.txt") && noms.Contains("LogOutput.log")
            && !noms.Contains("fm27_notes.tsv") && !noms.Contains("gros.txt"), string.Join(",", noms));
        var texteRapport = Rapport.Apercu(pieces);
        Verifier("rapport : module listé avec sa somme, aucun nom d'utilisateur Windows dans le contenu montré",
            texteRapport.Contains("FM27Explorer.dll : 11 octets, " + Rapport.Somme(Path.Combine(bep, "plugins", "FM27Explorer.dll"))) && !texteRapport.Contains("Users\\" + Environment.UserName),
            texteRapport.Substring(0, Math.Min(400, texteRapport.Length)));
        Verifier("rapport : séances inconnues filtrées dans le rapport", pieces.First(x => x.Nom == "PHASE10_SEANCES_INCONNUES.txt").Texte == "Tir / Gym");
        Ecrire(bep, "LogOutput.log", string.Concat(Enumerable.Range(0, 20000).Select(i => "ligne numero " + i + " du journal du jeu\r\n")));
        var gros = Rapport.Rassembler(config, "", "", "", "").First(x => x.Nom == "LogOutput.log").Texte;
        Verifier("rapport : journal trop long : seule la fin est gardée, et le dit",
            gros.StartsWith("[... debut") && gros.Contains("ligne numero 19999") && !gros.Contains("ligne numero 0 ") && gros.Length < Rapport.TailleMax + 200);
        var zip = Path.Combine(d, "rapport.zip");
        Rapport.Ecrire(zip, pieces);
        using (var a = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read))
        {
            var entrees = a.Entries.Select(x => x.FullName).ToList();
            string Contenu(string nom) { using (var rd = new StreamReader(a.GetEntry(nom).Open(), Encoding.UTF8)) return rd.ReadToEnd(); }
            Verifier("rapport : zip écrit, même contenu que l'aperçu", entrees.Contains("00_resume.txt") && entrees.Contains("LogOutput.log")
                && Contenu("PHASE10_TEAMS_STATUS.txt") == pieces.First(x => x.Nom == "PHASE10_TEAMS_STATUS.txt").Texte && !File.Exists(zip + ".tmp"), string.Join(",", entrees));
        }
    }

    // Copie des réglages réels : lecture, puis Appliquer sans changement ne doit rien toucher
    private static void Reel(string config)
    {
        var fichiers = Directory.GetFiles(config).ToDictionary(x => x, File.ReadAllBytes);
        var r = Reglages.Lire(Fichier.Lire(Path.Combine(config, Dossier.Colonnes)), Fichier.Lire(Path.Combine(config, Dossier.Notes), true));
        Console.WriteLine("Réglages lus : " + r.Empreinte());
        using (var f = new Fenetre(config, null))
        {
            Verifier("copie réelle : Appliquer sans changement", f.Appliquer(), Message(f));
            Console.WriteLine("Message : " + Message(f));
            Console.WriteLine(Champ<TextBox>(f, "_etat").Text);
        }
        var changes = fichiers.Where(p => !Memes(p.Value, File.ReadAllBytes(p.Key))).Select(p => Path.GetFileName(p.Key)).ToArray();
        Verifier("copie réelle : aucun fichier modifié", changes.Length == 0, string.Join(", ", changes));
    }

    // Changement de thème fenêtre ouverte, image prise par Windows lui-même (barre de titre comprise)
    private static void Bascule(string config, string travail)
    {
        using (var f = new Fenetre(config, null, "clair") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            int n = 0;
            foreach (var pas in new[] { "0:clair", "0:sombre", "4:sombre", "5:sombre", "3:clair", "0:clair", "3:sombre" })
            {
                var parties = pas.Split(':');
                Choisir(f, "_theme", parties[1]);
                f.Onglets.SelectedIndex = int.Parse(parties[0]);
                for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(25); }
                using (var image = new Bitmap(f.Width, f.Height))
                {
                    using (var g = Graphics.FromImage(image))
                    {
                        var hdc = g.GetHdc();
                        PrintWindow(f.Handle, hdc, 2);
                        g.ReleaseHdc(hdc);
                    }
                    image.Save(Path.Combine(travail, n++ + "_" + pas.Replace(':', '_') + ".png"), ImageFormat.Png);
                }
            }
            f.Hide();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr fenetre, IntPtr hdc, uint options);

    // edition : la deuxième phase ouverte dans l'éditeur, sa fin repoussée à un mercredi (semaines entières hachurées)
    private static void CapturesCalendrier(string config, string travail, string theme, DateTime? mois, bool edition)
    {
        using (var f = new Fenetre(config, null, theme) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            int onglet = Enumerable.Range(0, f.Onglets.TabCount).First(i => f.Onglets.TabPages[i].Text == Langue.T("Calendrier", "Calendar"));
            f.Onglets.SelectedIndex = onglet;
            var calendrier = Champ<Calendrier>(f, "_calendrier");
            if (mois.HasValue) calendrier.Vue.AllerA(mois.Value);
            if (edition && calendrier.Lignes > 1)
            {
                calendrier.ChoisirLigne(1);
                var fin = calendrier.ChampFin.Valeur;
                if (fin.HasValue) calendrier.ChampFin.Valeur = fin.Value.AddDays(3);
            }
            Application.DoEvents();
            var defile = f.Onglets.TabPages[onglet].Controls.OfType<ScrollableControl>().First();
            int vu = defile.ClientSize.Height, total = defile.DisplayRectangle.Height;
            for (int k = 0, y = 0; ; k++, y += vu * 3 / 4)
            {
                defile.AutoScrollPosition = new Point(0, y);
                Application.DoEvents();
                using (var image = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(image, new Rectangle(0, 0, f.Width, f.Height));
                    image.Save(Path.Combine(travail, "calendrier_" + k + ".png"), ImageFormat.Png);
                }
                if (y + vu >= total) break;
            }
            f.Hide();
        }
        Console.WriteLine("Captures dans " + travail);
    }

    // v254d : une page qui défile, capturée en entier
    private static void CapturesDefilees(Fenetre f, string titre, string travail, string nom)
    {
        int onglet = Enumerable.Range(0, f.Onglets.TabCount).FirstOrDefault(i => f.Onglets.TabPages[i].Text == titre);
        f.Onglets.SelectedIndex = onglet;
        f.MajNiveau();
        f.MajSeuils();
        Application.DoEvents();
        var defile = f.Onglets.TabPages[onglet].Controls.OfType<ScrollableControl>().First();
        int vu = defile.ClientSize.Height, total = defile.DisplayRectangle.Height;
        for (int k = 0, y = 0; k < 10; k++, y += vu * 3 / 4)
        {
            defile.AutoScrollPosition = new Point(0, y);
            Application.DoEvents();
            using (var image = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(image, new Rectangle(0, 0, f.Width, f.Height));
                image.Save(Path.Combine(travail, nom + "_" + k + ".png"), ImageFormat.Png);
            }
            if (y + vu >= total) break;
        }
        defile.AutoScrollPosition = new Point(0, 0);
    }

    private static void Captures(string config, string travail, string theme)
    {
        using (var f = new Fenetre(config, null, theme) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
            f.MajSemaine();   // v254 : la carte « Cette semaine » sans attendre l'horloge
            f.MontrerMaj(MiseAJour.Lire("v" + (MiseAJour.Publication + 1) + "-essai"));   // v254 : le lien de mise à jour, pour le voir
            for (int i = 0; i < f.Onglets.TabCount; i++)
            {
                f.Onglets.SelectedIndex = i;
                var sous = f.Onglets.TabPages[i].Controls.OfType<TabControl>().FirstOrDefault();
                for (int j = 0; j < (sous == null ? 1 : sous.TabCount); j++)
                {
                    if (sous != null) sous.SelectedIndex = j;
                    Application.DoEvents();
                    using (var image = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(image, new Rectangle(0, 0, f.Width, f.Height));
                        image.Save(Path.Combine(travail, "onglet" + i + (sous == null ? "" : "_" + j) + ".png"), ImageFormat.Png);
                    }
                }
            }
            CapturesDefilees(f, Langue.T("Seuils RG", "RNK thresholds"), travail, "seuils");   // v254d : la page défile
            f.Hide();
        }
        using (var dialogue = Assistant.Construire(out _))   // v254 : l'assistant du premier lancement
        {
            dialogue.StartPosition = FormStartPosition.Manual; dialogue.Location = new Point(-4000, 100);
            dialogue.Show();
            Application.DoEvents();
            using (var image = new Bitmap(dialogue.Width, dialogue.Height))
            {
                dialogue.DrawToBitmap(image, new Rectangle(0, 0, dialogue.Width, dialogue.Height));
                image.Save(Path.Combine(travail, "assistant.png"), ImageFormat.Png);
            }
            dialogue.Hide();
        }
        Console.WriteLine("Captures dans " + travail);
    }
}
