// Essais hors jeu de la fenêtre de réglages, sur des copies de fichiers dans un dossier temporaire.
// Usage : Essais.exe <dossier de travail neuf> [<dossier config du jeu à copier, lu seulement>]
//         Essais.exe <dossier de travail> <dossier config> captures   (images de chaque onglet)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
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
        Couleurs(Neuf(travail, "couleurs"));
        Dossiers(Neuf(travail, "dossiers"));
        Langues(Neuf(travail, "langues"));
        Calcul();
        if (jeu != null) Reel(Copie(travail, jeu));
        Console.WriteLine("SUMMARY pass=" + _ok + " fail=" + _ko);
        return _ko == 0 ? 0 : 1;
    }

    private static string Neuf(string travail, string nom) => Directory.CreateDirectory(Path.Combine(travail, nom)).FullName;

    // Copie des fichiers du jeu (lus seulement) dans <travail>\jeu\BepInEx\config
    private static string Copie(string travail, string jeu)
    {
        var config = Directory.CreateDirectory(Path.Combine(travail, "jeu", "BepInEx", "config")).FullName;
        foreach (var nom in new[] { Dossier.Colonnes, Dossier.Notes, Dossier.Couleurs, "fm27_notes_etat.txt", "fm27_notes.meta.json", "PHASE10_TEAMS_STATUS.txt", CalendarPhases.FileName, SuiviCalcul.Fichier })
            if (File.Exists(Path.Combine(jeu, nom))) File.Copy(Path.Combine(jeu, nom), Path.Combine(config, nom));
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
            && r.Moteur == "ultime" && r.Gardiens == "matchlab" && r.CalculAuto && r.Rythme == "1s" && r.Jour == "lundi" && r.Attente == 15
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
        "# colonnes\r\nactif=1\r\ncouleurs_cellules=1\r\napercu_mt=1\r\nnote_mode=na\r\nmt_engine=ultime\r\ngk_profile=matchlab\r\n" +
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

            // v240 : prépa chaînée
            Cocher(f, "_prepa", true);
            Champ<ChampDate>(f, "_prepaDebut").Text = "31/02/2026";
            Verifier("prépa chaînée : date invalide refusée, rien d'écrit",
                !f.Appliquer() && Message(f).StartsWith("Prépa chaînée") && Fichier.Lire(colonnes).Valeur("prepa_chaine", "absente") == "absente", Message(f));
            Champ<ChampDate>(f, "_prepaDebut").Iso = "2026-07-15";
            Cocher(f, "_prepaGarde", false);
            Verifier("prépa chaînée : appliquée", f.Appliquer(), Message(f));
            c = Fichier.Lire(colonnes);
            Verifier("prépa chaînée : valeurs écrites", c.Valeur("prepa_chaine", "") == "1" && c.Valeur("prepa_debut", "") == "2026-07-15"
                && c.Valeur("prepa_semaines", "absent") == "absent" && c.Valeur("prepa_garde", "0") == "0");
            f.ProgrammeExiste = n => n == "PREP - Dim - SEM 1 - AJV.fmf" || n == "PREPA SEM 2.fmf";
            Cocher(f, "_prepa", false); Cocher(f, "_prepa", true);
            Verifier("prépa chaînée : les fichiers de prépa absents du dossier des programmes sont nommés (SEM 3-6 seul manque)",
                Champ<TexteTheme>(f, "_prepaAbsent").Text.Contains("SEM 3-6") && !Champ<TexteTheme>(f, "_prepaAbsent").Text.Contains("SEM 2"), Champ<TexteTheme>(f, "_prepaAbsent").Text);
            f.ProgrammeExiste = n => true;
            Cocher(f, "_prepa", false); Cocher(f, "_prepa", true);
            Verifier("prépa chaînée : tous les fichiers présents, aucun avertissement", Champ<TexteTheme>(f, "_prepaAbsent").Text == "");
            Cocher(f, "_prepa", false);
            Verifier("prépa chaînée coupée", f.Appliquer() && Fichier.Lire(colonnes).Valeur("prepa_chaine", "") == "0", Message(f));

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
                var cellule = vue.Cellule(new DateTime(2026, 7, 8)).Value;   // semaine du 6 : couverte, équipe 1 = première bande (en haut des trois)
                var bande = image.GetPixel(cellule.X + cellule.Width / 2, cellule.Bottom - 3 * Echelle.E(4) - 1 + Echelle.E(1));
                var horsPhase = vue.Cellule(new DateTime(2026, 8, 12)).Value;     // semaine du 10 août : hors phase
                var vide = image.GetPixel(horsPhase.X + horsPhase.Width / 2, horsPhase.Bottom - 3 * Echelle.E(4) - 1 + Echelle.E(1));
                Verifier("calendrier : la phase posée dessine sa bande d'équipe sur ses semaines seulement",
                    bande.ToArgb() == VueCalendrier.CouleursEquipes[0].ToArgb() && vide.ToArgb() != VueCalendrier.CouleursEquipes[0].ToArgb(),
                    bande + " / " + vide);
            }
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
                f.Onglets.SelectedIndex = 4;
                Cocher(f, "_remplacantsNote", false);
                Choisir(f, "_langue", "en");
                var g = f.Suivante;
                Verifier("anglais : fenêtre neuve, même onglet, choix retenu",
                    g != null && g.Onglets.SelectedIndex == 4 && g.Onglets.TabPages[4].Text == "Tactics" && retenues.SequenceEqual(new[] { "en" }));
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
                    Verifier("retour au français", g.Suivante != null && g.Suivante.Onglets.TabPages[4].Text == "Vue tactique"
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

    private static void Captures(string config, string travail, string theme)
    {
        using (var f = new Fenetre(config, null, theme) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 100) })
        {
            f.Show();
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
            f.Hide();
        }
        Console.WriteLine("Captures dans " + travail);
    }
}
