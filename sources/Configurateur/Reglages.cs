// Réglages de la fenêtre L'Adjoint 27 : fichiers du jeu lus et écrits, sans interface.
// Essayés hors jeu par Configurateur/Tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

// Fichier « clé=valeur » du plugin : lignes, commentaires, encodage et fins de ligne conservés
internal sealed class Fichier
{
    internal readonly string Chemin;
    private readonly List<string> _lignes = new List<string>();
    private bool _bom;
    private Encoding _encodage = new UTF8Encoding(false, true);
    private string _fin = "\r\n";
    private bool _notes;   // fichier des notes : le plugin retient la dernière ligne, majuscules ou non
    internal bool Existe { get; private set; }

    private Fichier(string chemin) { Chemin = chemin; }

    // commeNotes : lire comme le plugin lit fm27explorer_notes.txt (sinon comme fm27explorer_colonne.txt)
    internal static Fichier Lire(string chemin, bool commeNotes = false)
    {
        var f = new Fichier(chemin) { _notes = commeNotes };
        if (!File.Exists(chemin)) return f;
        var octets = File.ReadAllBytes(chemin);
        f.Existe = true;
        f._bom = octets.Length >= 3 && octets[0] == 0xEF && octets[1] == 0xBB && octets[2] == 0xBF;
        int debut = f._bom ? 3 : 0;
        string texte;
        try { texte = new UTF8Encoding(false, true).GetString(octets, debut, octets.Length - debut); }
        catch (DecoderFallbackException)
        {
            f._encodage = Encoding.GetEncoding(1252);
            texte = f._encodage.GetString(octets, debut, octets.Length - debut);
        }
        f._fin = texte.Contains("\r\n") ? "\r\n" : texte.Contains("\n") ? "\n" : "\r\n";
        f._lignes.AddRange(texte.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
        return f;
    }

    private string Cle(string ligne)
    {
        int egal = ligne.IndexOf('=');
        if (egal < 0 || ligne.TrimStart().StartsWith("#", StringComparison.Ordinal)) return null;
        var cle = ligne.Substring(0, egal).Trim();
        return _notes ? cle.ToLowerInvariant() : cle;
    }

    // v254 : valeurs qui passent devant celles du fichier (réglages d'entraînement de la carrière chargée)
    internal IDictionary<string, string> Dessus;

    // Ligne « clé=valeur » non commentée que le plugin retient
    internal string Valeur(string cle, string defaut)
    {
        if (Dessus != null && Dessus.TryGetValue(cle, out var dessus)) return dessus;
        var trouve = defaut;
        foreach (var ligne in _lignes)
        {
            if (Cle(ligne) != cle) continue;
            trouve = ligne.Substring(ligne.IndexOf('=') + 1).Trim();
            if (!_notes) break;
        }
        return trouve;
    }

    // Remplace chaque ligne des clés données, ajoute les absentes à la fin. Copie .bak puis remplacement d'un coup.
    // Faux : rien à changer (fichier non touché)
    internal bool Ecrire(IDictionary<string, string> valeurs)
    {
        if (!Existe) throw new FileNotFoundException(T("Fichier absent : ", "Missing file: ") + Chemin);
        var vues = new HashSet<string>(StringComparer.Ordinal);
        var sortie = new List<string>();
        foreach (var ligne in _lignes)
        {
            var cle = Cle(ligne);
            if (cle != null && valeurs.TryGetValue(cle, out var v))
            {
                // Déjà écrite ainsi : la ligne reste telle quelle
                sortie.Add(ligne.Trim() == cle + "=" + v ? ligne : cle + "=" + v);
                vues.Add(cle);
            }
            else sortie.Add(ligne);
        }
        var absentes = valeurs.Where(p => !vues.Contains(p.Key)).ToList();
        if (absentes.Count > 0)
        {
            while (sortie.Count > 0 && sortie[sortie.Count - 1].Length == 0) sortie.RemoveAt(sortie.Count - 1);
            sortie.AddRange(absentes.Select(p => p.Key + "=" + p.Value));
            sortie.Add("");
        }
        if (sortie.SequenceEqual(_lignes)) return false;
        var corps = _encodage.GetBytes(string.Join(_fin, sortie));
        var octets = _bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(corps).ToArray() : corps;
        Disque.Remplacer(Chemin, octets);
        _lignes.Clear();
        _lignes.AddRange(sortie);
        return true;
    }
}

internal static class Disque
{
    // Écriture à côté, copie .bak de l'ancien, puis remplacement : le jeu ne voit jamais un fichier à moitié écrit
    internal static void Remplacer(string chemin, byte[] octets)
    {
        var temporaire = chemin + ".tmp";
        try
        {
            File.WriteAllBytes(temporaire, octets);
            if (File.Exists(chemin))
            {
                File.Copy(chemin, chemin + ".bak", true);
                for (int essai = 0; ; essai++)
                {
                    try { File.Replace(temporaire, chemin, null); break; }
                    catch (IOException) when (essai < 5) { System.Threading.Thread.Sleep(150); }   // le jeu lisait le fichier
                }
                // La date du nouveau fichier suffit au jeu. Ne plus le rouvrir ici : le jeu le lit à cet instant
            }
            else File.Move(temporaire, chemin);
        }
        finally { if (File.Exists(temporaire)) File.Delete(temporaire); }
    }
}

// BepInEx.cfg (réglages du chargeur) : la fenêtre ne change que la ligne Enabled de [Logging.Console], pour que la
// console ne s'ouvre pas dès le lancement suivant. Le module tient la même ligne pendant que le jeu tourne
internal static class Chargeur
{
    // Faux : rien à changer (fichier ou ligne absents, ou déjà ainsi) ; le fichier n'est jamais créé
    internal static bool AfficherConsole(string config, bool afficher)
    {
        var chemin = Path.Combine(config, Dossier.Chargeur);
        if (!File.Exists(chemin)) return false;
        var octetPour = Encoding.GetEncoding(28591);   // un octet, un caractère : le reste du fichier ne bouge pas
        var lignes = octetPour.GetString(File.ReadAllBytes(chemin)).Split('\n');
        var voulu = afficher ? "true" : "false";
        string section = "";
        bool change = false;
        for (int i = 0; i < lignes.Length; i++)
        {
            var l = lignes[i].Trim();
            if (l.StartsWith("[", StringComparison.Ordinal) && l.EndsWith("]", StringComparison.Ordinal)) { section = l; continue; }
            int egal = l.IndexOf('=');
            if (section != "[Logging.Console]" || egal < 0 || l.Substring(0, egal).Trim() != "Enabled") continue;
            if (string.Equals(l.Substring(egal + 1).Trim(), voulu, StringComparison.OrdinalIgnoreCase)) continue;
            lignes[i] = "Enabled = " + voulu + (lignes[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "");
            change = true;
        }
        if (change) Disque.Remplacer(chemin, octetPour.GetBytes(string.Join("\n", lignes)));
        return change;
    }
}

// Tout ce que la fenêtre règle, hors couleurs
internal sealed class Reglages
{
    // Entraînement
    internal bool Entrainement, Reposer;
    // v240 : prépa chaînée de l'équipe 1 (PrepaDebut : AAAA-MM-JJ, vide si pas de date valable)
    internal bool PrepaChaine, PrepaGarde;
    internal string Libelles;   // v240 : titres de colonnes, "fr" (NA, GEN, RG) ou "en" (CUR, OVR, RNK)
    internal string PrepaDebut, PrepaSemaines;
    // v240 : effectif relu chaque jour (effectif_quotidien), colonne de condition, championnat relu (hebdo / quotidien / complet), âge limite des seuils en semaines
    internal bool EffectifQuotidien, ConditionPct, EffectifToutes;
    internal string DivisionFrequence, AgeSemaines;
    internal string Equipe1, EquipeB, Jeunes, Style, StyleB;   // Style : équipe 1 ; StyleB : équipe 2 et jeunes en mode « Match »
    // Notes
    internal string Vue, Moteur, Gardiens, Rythme, Jour;
    internal bool CalculAuto, CalculDiscret;
    internal int Attente;
    // Colonnes et pastilles
    internal bool ColonneNote, ColonnePotentiel, ColonneRang, AjoutAuto, Couleurs;
    // Vue tactique
    internal bool Terrain, TerrainNote, TerrainRang, Remplacants, RemplacantsNote, RemplacantsRang;
    internal bool Apercu, ApercuNote, ApercuPotentiel, ApercuRang;
    internal bool Fiche, FicheNote, FichePotentiel, FicheRang;
    // Touches
    internal bool F9, F11, Console;   // Console : fenêtre de BepInEx non affichée
    // v254c : touche du calcul (même liste que le module, NoteAuto.CalcKeys) ; F10 et F11 sont au module, F12 aux vacances
    internal string Touche = "F9";
    internal static readonly string[] Touches = { "F5", "F6", "F7", "F8", "F9" };
    internal static string ToucheValide(string t) => Array.IndexOf(Touches, (t ?? "").Trim().ToUpperInvariant()) >= 0 ? t.Trim().ToUpperInvariant() : "F9";

    // Touche lue avant de construire la fenêtre (ses textes la nomment) ; F9 si rien de lisible
    internal static string ToucheDu(string config)
    {
        try { return Dossier.Valide(config) ? ToucheValide(Fichier.Lire(System.IO.Path.Combine(config, Dossier.Notes), true).Valeur("touche_calcul", "F9")) : "F9"; }
        catch (Exception) { return "F9"; }
    }
    // Vacances par touches : éteintes par défaut (vacances_touches ; vacances_essai, l'ancienne ligne, reste lue)
    internal bool Vacances, VacancesListe, VacancesTactique, VacancesSelection;
    internal string VacancesOffres;      // "0", "1" ou "2" (valeurs du jeu)
    internal string[] TouchesVacances;   // dans l'ordre de VacancesTouches.Raccourcis

    internal static readonly string[] Jours = { "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi", "dimanche" };
    internal static readonly int[] Attentes = { 5, 10, 15, 30, 60 };

    // Programmes proposés à une équipe ; le premier est la valeur sans réglage
    private static readonly string[] ModesEquipe = { "matches", "physical", "semipro", "semiprep", "prep1", "prep2", "prep36", "off" };
    private static readonly string[] ModesJeunes = { "youth", "myyouth", "physical", "semipro", "semiprep", "prep1", "prep2", "prep36", "off" };

    private static string Choix(string valeur, string defaut, params string[] permis)
    {
        var v = (valeur ?? "").Trim().ToLowerInvariant();
        return permis.Contains(v) ? v : defaut;
    }

    // Anciennes valeurs écrites par les premiers configurateurs
    private static string Programme(string valeur, string defaut)
    {
        var v = (valeur ?? "").Trim().ToLowerInvariant();
        if (v == "match") v = "matches";
        else if (v == "physique") v = "physical";
        else if (v == "désactivé") v = "off";
        else if (v == "semi-pro") v = "semipro";
        return v.Length == 0 ? defaut : v;
    }

    internal static bool DateValide(string v) =>
        DateTime.TryParseExact((v ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool Oui(string v) { v = (v ?? "").Trim().ToLowerInvariant(); return v == "1" || v == "oui" || v == "true"; }

    // Un réglage absent vaut ce que le plugin fait sans lui
    internal static Reglages Lire(Fichier colonne, Fichier notes)
    {
        string C(string cle, string defaut) => colonne.Valeur(cle, defaut);
        string N(string cle, string defaut) => notes.Valeur(cle, defaut);
        var r = new Reglages
        {
            Entrainement = C("phase10_apply", "0") == "1",
            Reposer = C("phase10_keep", "1") == "1",
            Libelles = Choix(C("libelles", ""), "fr", "fr", "en"),
            PrepaChaine = C("prepa_chaine", "0") == "1",
            PrepaDebut = DateValide(C("prepa_debut", "")) ? C("prepa_debut", "").Trim() : "",
            PrepaSemaines = "6",   // v240c : toujours 6 semaines (les prépas de 4 et 5 semaines ne se choisissent plus)
            PrepaGarde = C("prepa_garde", "0") == "1",   // v241e : la garde est une option, éteinte par défaut
            EffectifQuotidien = C("effectif_quotidien", "0") == "1",
            ConditionPct = C("condition_pct", "0") == "1",
            EffectifToutes = C("effectif_toutes_equipes", "0") == "1",
            DivisionFrequence = Choix(C("division_frequence", ""), "hebdo", "hebdo", "quotidien", "complet", "manuel"),
            AgeSemaines = Choix(C("couleurs_age_semaines", ""), "4", "2", "3", "4", "6", "8", "12"),
            Style = Choix(C("phase10_style", ""), "efficacite", "efficacite", "fulldev"),
            StyleB = Choix(C("phase10_style_b", ""), "efficacite", "efficacite", "fulldev"),
            Equipe1 = Choix(Programme(C("phase10_team1_mode", ""), "matches"), "matches", ModesEquipe),
            // L'ancien repli « off » coupait toute l'équipe 2 : respecté
            EquipeB = C("phase10_team_b_default", "sam") == "off" ? "off"
                : Choix(Programme(C("phase10_team_b_mode", ""), "matches"), "matches", ModesEquipe),
            Jeunes = Choix(Programme(C("phase10_team_u19_mode", ""), "youth"), "youth", ModesJeunes),
            Vue = Vues(C("note_mode", "off")),
            Moteur = Choix(C("mt_engine", ""), "v1", "v1", "ultime"),
            Gardiens = Choix(C("gk_profile", ""), "matchlab", "matchlab", "historique"),
            CalculAuto = Oui(N("auto", "1")),
            Rythme = FM27Explorer.Rythme.Lire(N("frequence", "")),
            Jour = Choix(N("jour", ""), "lundi", Jours),
            CalculDiscret = C("calcul_discret", "1") != "0",
            ColonneNote = C("colonne_note", "1") != "0",
            ColonnePotentiel = C("colonne_potentiel", "1") != "0",
            ColonneRang = C("colonne_rang", "1") != "0",
            AjoutAuto = C("ajout_auto", "1") != "0",
            Couleurs = C("couleurs_cellules", "0") == "1",
            Terrain = C("terrain_notes", "1") != "0",
            TerrainNote = C("terrain_note", "1") != "0",
            TerrainRang = C("terrain_rang", "1") != "0",
            Remplacants = C("remplacants_notes", "1") != "0",
            RemplacantsNote = C("remplacants_note", "1") != "0",
            RemplacantsRang = C("remplacants_rang", "1") != "0",
            Console = C("console_arriere", "0") == "1",
            Apercu = C("apercu_mt", "0") == "1",
            ApercuNote = C("apercu_note", "1") == "1",
            ApercuPotentiel = C("apercu_potentiel", "1") == "1",
            ApercuRang = C("apercu_rg", "1") == "1",
            Fiche = C("fiche_badges", "1") == "1",
            FicheNote = C("fiche_note", "1") == "1",
            FichePotentiel = C("fiche_potentiel", "1") == "1",
            FicheRang = C("fiche_rang", "1") == "1",
            F9 = Oui(N("touche_f9", "1")),
            F11 = Oui(N("touche_f11", "1")),
            Touche = ToucheValide(N("touche_calcul", "F9")),
            Vacances = C("vacances_touches", C("vacances_essai", "0")) == "1",
            TouchesVacances = VacancesTouches.Raccourcis.Select(x => VacancesTouches.Normaliser(C(x.Cle, ""), x.Defaut)).ToArray(),
            VacancesOffres = VacancesTouches.Offres(C(VacancesTouches.CleOffres, "")).ToString(),
            VacancesListe = C(VacancesTouches.CleListe, "0") == "1", VacancesTactique = C(VacancesTouches.CleTactique, "0") == "1",
            VacancesSelection = C(VacancesTouches.CleSelection, "0") == "1",
        };
        r.Attente = double.TryParse(N("attente", "15"), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && a >= 1 && a <= 600
            ? (int)Math.Round(a) : 15;
        return r;
    }

    private static string Vues(string v)
    {
        v = (v ?? "").Trim().ToLowerInvariant();
        if (v == "na" || v == "mt" || v == "na /20") return "na";
        return v == "gen" || v == "gen /99" ? "gen" : "off";
    }

    private static string B(bool v) => v ? "1" : "0";

    internal Dictionary<string, string> PourColonnes() => new Dictionary<string, string>
    {
        { VacancesTouches.Raccourcis[0].Cle, TouchesVacances[0] }, { VacancesTouches.Raccourcis[1].Cle, TouchesVacances[1] },
        { VacancesTouches.Raccourcis[2].Cle, TouchesVacances[2] }, { "vacances_touches", B(Vacances) },
        { VacancesTouches.CleOffres, VacancesOffres ?? "2" }, { VacancesTouches.CleListe, B(VacancesListe) },
        { VacancesTouches.CleTactique, B(VacancesTactique) }, { VacancesTouches.CleSelection, B(VacancesSelection) },
        { "phase10_apply", B(Entrainement) }, { "phase10_advisory", B(Entrainement) }, { "phase10_teamauto", B(Entrainement) },
        { "phase10_manual", "0" }, { "phase10_apply_proof", "0" },
        { "phase10_team_b_default", "sam" }, { "phase10_keep", B(Reposer) },
        { "phase10_team1_mode", Equipe1 }, { "phase10_team_b_mode", EquipeB }, { "phase10_team_u19_mode", Jeunes },
        { "phase10_style", Style }, { "phase10_style_b", StyleB },
        { "libelles", Libelles }, { "prepa_chaine", B(PrepaChaine) }, { "prepa_debut", PrepaDebut ?? "" }, { "prepa_garde", B(PrepaGarde) },
        { "effectif_quotidien", B(EffectifQuotidien) }, { "condition_pct", B(ConditionPct) }, { "effectif_toutes_equipes", B(EffectifToutes) },
        { "division_frequence", DivisionFrequence }, { "couleurs_age_semaines", AgeSemaines },
        { "note_mode", Vue }, { "mt_engine", Moteur }, { "gk_profile", Gardiens }, { "calcul_discret", B(CalculDiscret) },
        { "colonne_note", B(ColonneNote) }, { "colonne_potentiel", B(ColonnePotentiel) }, { "colonne_rang", B(ColonneRang) },
        { "ajout_auto", B(AjoutAuto) }, { "couleurs_cellules", B(Couleurs) }, { "terrain_notes", B(Terrain) },
        { "terrain_note", B(TerrainNote) }, { "terrain_rang", B(TerrainRang) }, { "remplacants_notes", B(Remplacants) },
        { "remplacants_note", B(RemplacantsNote) }, { "remplacants_rang", B(RemplacantsRang) }, { "console_arriere", B(Console) },
        { "apercu_mt", B(Apercu) }, { "apercu_note", B(ApercuNote) }, { "apercu_potentiel", B(ApercuPotentiel) }, { "apercu_rg", B(ApercuRang) },
        { "fiche_badges", B(Fiche) }, { "fiche_note", B(FicheNote) }, { "fiche_potentiel", B(FichePotentiel) }, { "fiche_rang", B(FicheRang) },
    };

    internal Dictionary<string, string> PourNotes() => new Dictionary<string, string>
    {
        { "auto", B(CalculAuto) }, { "frequence", Rythme }, { "jour", Jour },
        { "attente", Attente.ToString(CultureInfo.InvariantCulture) }, { "touche_f9", B(F9) }, { "touche_f11", B(F11) }, { "touche_calcul", Touche ?? "F9" },
    };

    // Lignes à écrire : les réglages changés à l'écran, plus les lignes d'entraînement présentes ou nécessaires
    // qui contrediraient l'écran (anciens réglages). « valeur absente » vaut ce que le module fait sans elle
    internal static Dictionary<string, string> Changes(Dictionary<string, string> voulu, Dictionary<string, string> avant, Fichier fichier)
    {
        var sansLigne = new Dictionary<string, string>
        {
            { "phase10_advisory", "0" }, { "phase10_teamauto", "0" }, { "phase10_manual", "0" }, { "phase10_apply_proof", "0" },
            { "phase10_team_b_default", "sam" }, { "phase10_team1_mode", "matches" }, { "phase10_team_b_mode", "matches" },
            { "phase10_team_u19_mode", "youth" }, { "phase10_style", "efficacite" }, { "phase10_style_b", "efficacite" },
        };
        return voulu.Where(p => avant[p.Key] != p.Value
                                || sansLigne.TryGetValue(p.Key, out var d) && fichier.Valeur(p.Key, d) != p.Value)
                    .ToDictionary(p => p.Key, p => p.Value);
    }

    // Affichage, calcul et touches d'une installation neuve ; l'entraînement et le choix NA ou GEN restent
    internal void Origine()
    {
        if (Vue == "off") Vue = "na";
        Moteur = "v1"; Gardiens = "matchlab";
        CalculAuto = true; Rythme = FM27Explorer.Rythme.Hebdomadaire; Jour = "lundi"; Attente = 15; CalculDiscret = true;
        ColonneNote = ColonnePotentiel = ColonneRang = AjoutAuto = Couleurs = true;
        Terrain = TerrainNote = TerrainRang = Remplacants = RemplacantsNote = RemplacantsRang = true;
        Console = true;
        Apercu = ApercuNote = ApercuPotentiel = ApercuRang = true;
        Fiche = FicheNote = FichePotentiel = FicheRang = true;
        F9 = F11 = true;
        Vacances = VacancesListe = VacancesTactique = VacancesSelection = false;
        VacancesOffres = "2";
        TouchesVacances = VacancesTouches.Raccourcis.Select(x => x.Defaut).ToArray();
    }

    internal string Empreinte() =>
        string.Join(";", PourColonnes().Concat(PourNotes()).Select(p => p.Key + "=" + p.Value));
}

// Couleurs des notes : fm27_notes_display.json
internal sealed class Palette
{
    internal const string Schema = "fm27-note-display-v1";
    internal static readonly string[] ClesGen = { "g90", "g85", "g80", "ygFrom", "ygTo", "g60", "g50", "g0" };
    internal static readonly string[] LettresRg = { "S", "A", "B", "C", "D", "E" };

    internal string[][] Bandes;      // 18 × (NA de, NA à, GEN de, GEN à), telles que saisies
    internal string[] Gen;           // 8 couleurs
    internal string[][] Na;          // 7 × (percentile, couleur)
    internal string[] SeuilsRg;      // S, A, B, C, D
    internal string[] CouleursRg;    // S à E

    internal static Palette Origine()
    {
        var bandes = new[]
        {
            "18.0 20.0 95 99", "16.0 17.9 90 94", "15.0 15.9 85 89", "14.0 14.9 80 85", "13.0 13.9 75 79", "12.0 12.9 70 74",
            "11.0 11.9 65 69", "10.0 10.9 60 65", "9.0 9.9 55 59", "8.0 8.9 50 54", "7.0 7.9 45 49", "6.0 6.9 40 45",
            "5.0 5.9 35 39", "4.0 4.9 30 34", "3.0 3.9 25 29", "2.0 2.9 20 25", "1.0 1.9 15 19", "0.0 0.9 10 14",
        };
        return new Palette
        {
            Bandes = bandes.Select(b => b.Split(' ')).ToArray(),
            Gen = new[] { "#00B600", "#00DA00", "#00FF00", "#00FF00", "#DADA00", "#FFFF00", "#EF6C00", "#C62828" },
            Na = new[]
            {
                new[] { "99", "#00B600" }, new[] { "95", "#00DA00" }, new[] { "85", "#00FF00" }, new[] { "70", "#DADA00" },
                new[] { "50", "#FFFF00" }, new[] { "30", "#FFFFFF" }, new[] { "0", "#A6A6A6" },
            },
            SeuilsRg = new[] { "95", "85", "60", "35", "15" },
            CouleursRg = new[] { "#00B600", "#00DA00", "#00FF00", "#DADA00", "#EF6C00", "#C62828" },
        };
    }

    // Fichier absent : couleurs d'origine. Illisible ou incomplet : couleurs d'origine, avec un avertissement
    internal static Palette Lire(string chemin, out string avertissement)
    {
        avertissement = null;
        var p = Origine();
        if (!File.Exists(chemin)) return p;
        try
        {
            var doc = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(chemin, Encoding.UTF8).TrimStart('﻿'));
            if (Texte(doc["schema"]) != Schema) throw new FormatException(T("format inconnu", "unknown format"));
            var bandes = ((object[])doc["genBands"]).Cast<Dictionary<string, object>>().ToArray();
            if (bandes.Length != 18) throw new FormatException(T("18 bandes attendues", "18 bands expected"));
            p.Bandes = bandes.Select(b => new[] { Decimal(b["naLo"]), Decimal(b["naHi"]), Texte(b["genLo"]), Texte(b["genHi"]) }).ToArray();
            var couleurs = (Dictionary<string, object>)doc["colors"];
            p.Gen = ClesGen.Select(k => Texte(couleurs[k]).ToUpperInvariant()).ToArray();
            if (doc.TryGetValue("naPalette", out var na))
            {
                var paliers = ((object[])na).Cast<Dictionary<string, object>>().ToArray();
                if (paliers.Length != 7) throw new FormatException(T("7 paliers NA attendus", "7 NA steps expected"));
                p.Na = paliers.Select(x => new[] { Court(x["min"]), Texte(x["color"]).ToUpperInvariant() }).ToArray();
            }
            if (doc.TryGetValue("rg", out var rg))
            {
                var d = (Dictionary<string, object>)rg;
                if (d.TryGetValue("thresholds", out var t))
                    p.SeuilsRg = LettresRg.Take(5).Select(l => Texte(((Dictionary<string, object>)t)[l])).ToArray();
                if (d.TryGetValue("colors", out var c))
                    p.CouleursRg = LettresRg.Select(l => Texte(((Dictionary<string, object>)c)[l]).ToUpperInvariant()).ToArray();
            }
            return p;
        }
        catch (Exception e)
        {
            avertissement = T("Le fichier des couleurs est illisible (", "The colour file cannot be read (") + e.Message + T(") : couleurs d'origine affichées.", "): default colours shown.");
            return Origine();
        }
    }

    private static string Texte(object o) => Convert.ToString(o, CultureInfo.InvariantCulture);
    private static string Court(object o) => Convert.ToDouble(o, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
    private static string Decimal(object o) => Convert.ToDouble(o, CultureInfo.InvariantCulture).ToString("0.0##", CultureInfo.InvariantCulture);

    // « #00ff00 », « 00FF00 » ou « #0f0 » → « #00FF00 » ; null si ce n'est pas une couleur
    internal static string Couleur(string texte)
    {
        var t = (texte ?? "").Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => new string(c, 2)));
        return t.Length == 6 && t.All(Uri.IsHexDigit) ? "#" + t.ToUpperInvariant() : null;
    }

    internal static bool Nombre(string texte, out double v) =>
        double.TryParse((texte ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);

    // Message clair de la première saisie refusée, ou null
    internal string Erreur()
    {
        for (int i = 0; i < Bandes.Length; i++)
        {
            var v = new double[4];
            for (int j = 0; j < 4; j++)
                if (!Nombre(Bandes[i][j], out v[j])) return T("Conversion, ligne ", "Conversion, row ") + (i + 1) + T(" : « ", ": \"") + Bandes[i][j] + T(" » n'est pas un nombre.", "\" is not a number.");
            if (!(0 <= v[0] && v[0] <= v[1] && v[1] <= 20 && 1 <= v[2] && v[2] <= v[3] && v[3] <= 99) || v[2] % 1 != 0 || v[3] % 1 != 0)
                return T("Conversion, ligne ", "Conversion, row ") + (i + 1) + T(" : NA entre 0 et 20, GEN entier entre 1 et 99, et « de » ≤ « à ».", ": NA between 0 and 20, GEN a whole number between 1 and 99, and \"from\" ≤ \"to\".");
        }
        for (int i = 0; i < Gen.Length; i++)
            if (Couleur(Gen[i]) == null) return T("GEN : couleur invalide (« ", "GEN: invalid colour (\"") + Gen[i] + T(" »). Exemple : #00FF00", "\"). Example: #00FF00");
        double precedent = double.MaxValue;
        for (int i = 0; i < Na.Length; i++)
        {
            if (!Nombre(Na[i][0], out var m) || m < 0 || m > 100) return T("NA, palier ", "NA, step ") + (i + 1) + T(" : percentile entre 0 et 100.", ": percentile between 0 and 100.");
            if (m >= precedent) return T("NA : les percentiles doivent décroître de haut en bas.", "NA: percentiles must decrease from top to bottom.");
            precedent = m;
            if (Couleur(Na[i][1]) == null) return T("NA, palier ", "NA, step ") + (i + 1) + T(" : couleur invalide.", ": invalid colour.");
        }
        precedent = 101;
        for (int i = 0; i < SeuilsRg.Length; i++)
        {
            if (!Nombre(SeuilsRg[i], out var s) || s < 0 || s > 100 || s % 1 != 0 || s >= precedent)
                return T("RG : seuils entiers entre 0 et 100, S > A > B > C > D.", "RG: whole-number thresholds between 0 and 100, S > A > B > C > D.");
            precedent = s;
        }
        for (int i = 0; i < CouleursRg.Length; i++)
            if (Couleur(CouleursRg[i]) == null) return "RG " + LettresRg[i] + T(" : couleur invalide.", ": invalid colour.");
        return null;
    }

    // Seulement après Erreur() == null
    internal string Json()
    {
        string N(string t) { Nombre(t, out var v); return v.ToString("0.0##", CultureInfo.InvariantCulture); }
        string E(string t) { Nombre(t, out var v); return ((int)v).ToString(CultureInfo.InvariantCulture); }
        string G(string t) { Nombre(t, out var v); return v.ToString("0.###", CultureInfo.InvariantCulture); }
        string Q(string t) => "\"" + Couleur(t) + "\"";
        var s = new StringBuilder();
        s.Append("{\n  \"schema\": \"").Append(Schema).Append("\",\n  \"enabled\": true,\n  \"genBands\": [\n");
        s.Append(string.Join(",\n", Bandes.Select(b =>
            "    { \"naLo\": " + N(b[0]) + ", \"naHi\": " + N(b[1]) + ", \"genLo\": " + E(b[2]) + ", \"genHi\": " + E(b[3]) + " }")));
        s.Append("\n  ],\n  \"colors\": { ");
        s.Append(string.Join(", ", ClesGen.Select((k, i) => "\"" + k + "\": " + Q(Gen[i]))));
        s.Append(" },\n  \"naPalette\": [\n");
        s.Append(string.Join(",\n", Na.Select(x => "    { \"min\": " + G(x[0]) + ", \"color\": " + Q(x[1]) + " }")));
        s.Append("\n  ],\n  \"rg\": {\n    \"thresholds\": { ");
        s.Append(string.Join(", ", SeuilsRg.Select((v, i) => "\"" + LettresRg[i] + "\": " + E(v))));
        s.Append(" },\n    \"colors\": { ");
        s.Append(string.Join(", ", CouleursRg.Select((c, i) => "\"" + LettresRg[i] + "\": " + Q(c))));
        s.Append(" }\n  }\n}\n");
        return s.ToString();
    }

    internal string Empreinte() => string.Join("|", Bandes.SelectMany(b => b).Concat(Gen).Concat(Na.SelectMany(n => n))
        .Concat(SeuilsRg).Concat(CouleursRg));

    // Couleur d'une note GEN : dégradé entre 79 et 70
    internal static string CouleurGen(int gen, string[] c)
    {
        if (gen >= 90) return c[0];
        if (gen >= 85) return c[1];
        if (gen >= 80) return c[2];
        if (gen >= 70)
        {
            double t = Math.Max(0, Math.Min(9, 79 - gen)) / 9.0;
            string a = Couleur(c[3]) ?? "#00FF00", b = Couleur(c[4]) ?? "#DADA00";
            int Mix(int at)
            {
                int de = Convert.ToInt32(a.Substring(at, 2), 16), vers = Convert.ToInt32(b.Substring(at, 2), 16);
                return (int)Math.Round(de + (vers - de) * t, MidpointRounding.AwayFromZero);
            }
            return "#" + Mix(1).ToString("X2") + Mix(3).ToString("X2") + "00";
        }
        return gen >= 60 ? c[5] : gen >= 50 ? c[6] : c[7];
    }
}

// Dossier BepInEx\config du jeu
internal static class Dossier
{
    internal const string Colonnes = "fm27explorer_colonne.txt";
    internal const string Notes = "fm27explorer_notes.txt";
    internal const string Couleurs = "fm27_notes_display.json";
    internal const string Chargeur = "BepInEx.cfg";
    internal const string Jeu = "Football Manager 27";

    internal static bool Valide(string config) =>
        !string.IsNullOrEmpty(config) && File.Exists(Path.Combine(config, Colonnes));

    // Accepte le dossier du jeu, BepInEx, config, fm.exe ou un fichier du dossier config ; "" sinon
    internal static string DepuisChoix(string choix)
    {
        if (string.IsNullOrWhiteSpace(choix)) return "";
        var base_ = File.Exists(choix) ? Path.GetDirectoryName(choix) : choix;
        foreach (var essai in new[] { base_, Path.Combine(base_, "config"), Path.Combine(base_, "BepInEx", "config") })
            if (Valide(essai)) return Path.GetFullPath(essai);
        return "";
    }

    // À côté de la fenêtre et au-dessus d'elle, puis le dossier retenu, puis les bibliothèques Steam. Aucun
    // chemin personnel, aucune recherche dans le disque
    internal static string Trouver(string impose, string dossierFenetre, string retenu, IEnumerable<string> steam)
    {
        if (!string.IsNullOrEmpty(impose)) return DepuisChoix(impose);
        var d = dossierFenetre;
        for (int i = 0; i < 4 && !string.IsNullOrEmpty(d); i++, d = Path.GetDirectoryName(d))
        {
            var trouve = DepuisChoix(d);
            if (trouve.Length > 0) return trouve;
        }
        var garde = DepuisChoix(retenu);
        if (garde.Length > 0) return garde;
        foreach (var racine in steam.SelectMany(Bibliotheques))
        {
            var trouve = DepuisChoix(Path.Combine(racine, "steamapps", "common", Jeu));
            if (trouve.Length > 0) return trouve;
        }
        return "";
    }

    internal static IEnumerable<string> Bibliotheques(string steam)
    {
        var liste = new List<string> { steam };
        try
        {
            var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (System.Text.RegularExpressions.Match m in
                         System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    liste.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return liste;
    }
}

// Ce que le plugin dit de son dernier calcul
internal static class Etat
{
    internal static string[] Decrire(string config, Reglages r, Fichier notes)
    {
        var lignes = new List<string>();
        var parent = Path.GetDirectoryName(config) ?? "";
        lignes.Add(File.Exists(Path.Combine(parent, "plugins", "FM27Explorer.dll"))
            ? T("Module du jeu : présent.", "Game module: present.") : T("Module du jeu : FM27Explorer.dll introuvable dans BepInEx\\plugins.", "Game module: FM27Explorer.dll not found in BepInEx\\plugins."));
        DateTime? dernier = null;
        var etat = Path.Combine(config, "fm27_notes_etat.txt");
        if (File.Exists(etat))
        {
            var f = Fichier.Lire(etat, true);
            if (DateTime.TryParseExact(f.Valeur("date_jeu", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                dernier = d;
                var reel = DateTime.TryParseExact(f.Valeur("extraction", ""), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture,
                                                  DateTimeStyles.None, out var x) ? T(", fait le ", ", made on ") + Moment(x) : "";
                lignes.Add(T("Dernier calcul : date du jeu ", "Last calculation: in-game date ") + Date(d) + reel + ".");
            }
        }
        if (dernier == null) lignes.Add(T("Dernier calcul : aucun pour l'instant.", "Last calculation: none yet."));
        var joueurs = Joueurs(Path.Combine(config, "fm27_notes.meta.json"));
        if (joueurs > 0) lignes.Add(T("Joueurs notés : ", "Players rated: ") + joueurs.ToString("N0", Culture) + ".");
        if (!r.CalculAuto) lignes.Add(T("Prochain calcul automatique : désactivé (F9 seulement).", "Next automatic calculation: off (F9 only)."));
        else if (dernier is DateTime l)
        {
            var jour = (DayOfWeek)((Array.IndexOf(Reglages.Jours, r.Jour) + 1) % 7);
            lignes.Add(T("Prochain calcul automatique : ", "Next automatic calculation: ") + Date(FM27Explorer.Rythme.Prochaine(l, jour, r.Rythme)) + T(" (date du jeu).", " (in-game date)."));
        }
        else lignes.Add(T("Prochain calcul automatique : au prochain lancement d'une partie.", "Next automatic calculation: the next time a game is loaded."));
        if (notes.Existe && notes.Valeur("calcul_jeu", "0") != "2")
            lignes.Add(T("Attention : calcul_jeu n'est pas à 2 dans ", "Warning: calcul_jeu is not 2 in ") + Dossier.Notes + T(" : les notes ne sont pas calculées dans le jeu.", ": ratings are not calculated in the game."));
        var refuses = Refuses(config);
        if (refuses.Length > 0)
            lignes.Add(T("Attention : programmes écartés par le module (le jeu les enregistre sous un autre nom que celui du fichier) : ",
                         "Warning: schedules set aside by the module (the game stores them under a different name than the file): ") + string.Join(", ", refuses) +
                       T(". Dans le jeu, chargez-les dans l'éditeur de programme et exportez-les sous le nom exact du fichier, puis supprimez PHASE10_FICHIERS_REFUSES.txt.",
                         ". In the game, load them in the schedule editor and export them under the exact file name, then delete PHASE10_FICHIERS_REFUSES.txt."));
        lignes.AddRange(Effectif(config, r));
        return lignes.ToArray();
    }

    // v240 : état de la relecture de l'effectif (fm27_effectif.json, écrit après chaque calcul complet)
    internal static string[] Effectif(string config, Reglages r)
    {
        var lignes = new List<string>();
        if (!r.EffectifQuotidien && !r.ConditionPct) return lignes.ToArray();
        var chemin = Path.Combine(config, "fm27_effectif.json");
        Dictionary<string, object> doc = null;
        try
        {
            if (File.Exists(chemin))
                doc = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(chemin, Encoding.UTF8).TrimStart('\uFEFF'));
        }
        catch (Exception) { doc = null; }
        string Texte(string cle) => doc != null && doc.TryGetValue(cle, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        DateTime? Jour(string cle) => DateTime.TryParseExact(Texte(cle), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
        var complet = Jour("FullGameDate");
        if (doc == null || complet == null)
        {
            lignes.Add(T("Effectif relu : pas encore de calcul complet enregistré. Le prochain calcul complet (F9 ou automatique) le prépare.", "Squad refresh: no full calculation recorded yet. The next full calculation (F9 or automatic) prepares it."));
            return lignes.ToArray();
        }
        var dernier = Jour("LastSquadDate") ?? complet.Value;
        int semaines = int.Parse(r.AgeSemaines, CultureInfo.InvariantCulture);
        int jours = Math.Max(0, (int)(dernier - complet.Value).TotalDays);
        lignes.Add(T("Effectif relu : dernier calcul complet le ", "Squad refresh: last full calculation on ") + Date(complet.Value) + T(" (date du jeu).", " (in-game date)."));
        lignes.Add(T("Couleurs : seuils vieux de ", "Colours: thresholds are ") + jours + T(" jour(s) de jeu à la dernière relecture ; limite ", " in-game day(s) old at the last refresh; limit ") + semaines + T(" semaine(s).", " week(s)."));
        if (jours >= 7 * semaines)
            lignes.Add(r.CalculAuto
                ? T("Attention : limite atteinte, un calcul complet sera lancé au prochain jour de jeu.", "Warning: limit reached, a full calculation will start on the next in-game day.")
                : T("Attention : limite atteinte ; le calcul automatique est désactivé, lancez F9 pour rafraîchir les seuils des couleurs.", "Warning: limit reached; automatic calculation is off, press F9 to refresh the colour thresholds."));
        var relu = Jour("LastSquadDate");
        if (relu != null) lignes.Add(T("Dernière relecture de l'effectif : ", "Last squad refresh: ") + Date(relu.Value) + ".");
        return lignes.ToArray();
    }

    // Programmes que le module a écartés (PHASE10_FICHIERS_REFUSES.txt : nom|taille|date), sans l'extension
    internal static string[] Refuses(string config)
    {
        var noms = new List<string>();
        try
        {
            var chemin = Path.Combine(config, "PHASE10_FICHIERS_REFUSES.txt");
            if (!File.Exists(chemin)) return noms.ToArray();
            foreach (var ligne in File.ReadAllLines(chemin, Encoding.UTF8))
            {
                var parties = ligne.Split('|');
                if (parties.Length == 3 && parties[0].Trim().Length > 0) noms.Add(Path.GetFileNameWithoutExtension(parties[0].Trim()));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return noms.ToArray();
    }

    private static string Date(DateTime d) => d.ToString("dddd dd/MM/yyyy", Culture);
    private static string Moment(DateTime d) => d.ToString(T("dd/MM/yyyy 'à' HH:mm", "dd/MM/yyyy 'at' HH:mm"), CultureInfo.InvariantCulture);

    // 0 : fichier absent ou illisible
    private static int Joueurs(string meta)
    {
        try
        {
            if (!File.Exists(meta)) return 0;
            var doc = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(meta, Encoding.UTF8).TrimStart('﻿'));
            return doc.TryGetValue("playerCount", out var n) ? Convert.ToInt32(n, CultureInfo.InvariantCulture) : 0;
        }
        catch (Exception) { return 0; }
    }

    // Programmes préparés par le module pour l'équipe 2 et les jeunes (PHASE10_TEAMS_STATUS.txt) ; "" : rien encore
    internal static string Equipes(string config)
    {
        try
        {
            var chemin = Path.Combine(config, "PHASE10_TEAMS_STATUS.txt");
            if (!File.Exists(chemin)) return "";
            var lignes = new List<string>();
            foreach (var ligne in File.ReadAllLines(chemin, Encoding.UTF8))
            {
                var equipe = Regex.Match(ligne, @"^team=\S+ type=(-?\d+)");
                var semaine = Regex.Match(ligne, @"^\s+S\+([01]) .*?-> (?:(.+?)\.fmf|(.+?)) \(");   // un nom peut contenir « ( »
                if (equipe.Success) lignes.Add(equipe.Groups[1].Value == "16" ? T("Équipe 2 (B / réserve)", "Second team (B / reserve)") : T("Jeunes", "Youth"));
                else if (semaine.Success)
                {
                    var programme = semaine.Groups[2].Success ? semaine.Groups[2].Value : semaine.Groups[3].Value;
                    lignes.Add("      " + (semaine.Groups[1].Value == "0" ? T("cette semaine : ", "this week: ") : T("semaine suivante : ", "next week: "))
                               + (programme == "rien" ? T("rien à poser", "nothing to set") : programme));
                }
            }
            if (lignes.Count == 0) return "";
            lignes.Add(T("Écrit le ", "Written on ") + Moment(File.GetLastWriteTime(chemin)) + ".");
            return string.Join("\r\n", lignes);
        }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }
}
