// Fenêtre « L'Adjoint 27 — Réglages » : onglets et un seul bouton Appliquer. Aucune connaissance des
// fichiers ici : tout passe par Reglages.cs. Le module du jeu relit les fichiers sans redémarrer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal sealed class Fenetre : Form
{
    // Listes relues à chaque construction : leurs libellés suivent la langue
    private static string[][] ProgrammesEquipe => new[]
    {
        new[] { "matches", T("Match (suit les matchs)", "Match (follows fixtures)") }, new[] { "physical", T("Physique", "Physical") },
        new[] { "semipro", T("Semi-pro : saison", "Semi-pro: season") }, new[] { "semiprep", T("Semi-pro : préparation", "Semi-pro: pre-season") },
        new[] { "prep1", T("Pré-saison : semaine 1", "Pre-season: week 1") }, new[] { "prep2", T("Pré-saison : semaine 2", "Pre-season: week 2") },
        new[] { "prep36", T("Pré-saison : semaines 3 à 6", "Pre-season: weeks 3 to 6") }, new[] { "off", T("Désactivé", "Off") },
    };
    private static string[][] ProgrammesJeunes => new[]
    {
        new[] { "youth", T("Jeunes", "Youth") }, new[] { "myyouth", T("Jeunes : mon programme", "Youth: my schedule") },
        new[] { "physical", T("Physique", "Physical") },
        new[] { "semipro", T("Semi-pro : saison", "Semi-pro: season") }, new[] { "semiprep", T("Semi-pro : préparation", "Semi-pro: pre-season") },
        new[] { "prep1", T("Pré-saison : semaine 1", "Pre-season: week 1") }, new[] { "prep2", T("Pré-saison : semaine 2", "Pre-season: week 2") },
        new[] { "prep36", T("Pré-saison : semaines 3 à 6", "Pre-season: weeks 3 to 6") }, new[] { "off", T("Désactivé", "Off") },
    };
    private static string[][] Styles => new[]
    {
        new[] { "efficacite", T("Belle fiche (Meta + Efficacité)", "Belle fiche (Meta + Efficiency)") },
        new[] { "fulldev", "Dev Meta (Full Dev v2)" },
    };
    private static string[][] Vues => new[]
    {
        new[] { "na", T("NA — note sur 20", "NA — rating out of 20") }, new[] { "gen", T("GEN — note sur 99", "GEN — rating out of 99") },
        new[] { "off", T("Désactivé (aucune note affichée)", "Off (no rating shown)") },
    };
    private static string[][] Moteurs => new[]
    {
        new[] { "v1", T("HG22 (test du 05/12) + Purity (recommandé)", "HG22 (5 Dec test) + Purity (recommended)") },
        new[] { "ultime", T("HG22 (ancien test) + Purity + CAIOGRACO", "HG22 (old test) + Purity + CAIOGRACO") },
    };
    private static string[][] ProfilsGardien => new[]
    {
        new[] { "matchlab", T("FM Match Lab (recommandé)", "FM Match Lab (recommended)") }, new[] { "historique", T("Historique", "Legacy") },
    };
    private static readonly string[] RythmesAnglais = { "every week", "every 2 weeks", "every month", "every 3 months", "every 6 months", "every year" };
    private static readonly string[] JoursAnglais = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
    private static string[][] Rythmes => Rythme.Codes.Select((c, i) => new[] { c, T(Majuscule(Rythme.Libelles[i]), Majuscule(RythmesAnglais[i])) }).ToArray();
    private static string[][] Semaine => Reglages.Jours.Select((j, i) => new[] { j, T(Majuscule(j), JoursAnglais[i]) }).ToArray();
    private static readonly string[][] Langues = { new[] { "fr", "Français" }, new[] { "en", "English" } };

    private readonly Action<string> _retenir;   // dossier du jeu retenu pour la prochaine fois
    private readonly Action<string> _retenirTheme, _retenirLangue;
    private readonly ComboBox _langue = Liste(Langues);
    private TabPage _pageCouleurs;
    private readonly Calendrier _calendrier;   // v240 : programmes par dates
    internal Fenetre Suivante;   // à ouvrir à la place de celle-ci (changement de langue)
    private readonly ComboBox _theme = Liste(Theme.Choix);   // préférence de la fenêtre : appliquée tout de suite
    private bool _probleme;
    private string _config = "";
    private bool _chargement;
    private string _empreinteReglages = "", _empreintePalette = "";
    private Reglages _lus;

    private readonly ToolTip _bulles = new ToolTip { AutoPopDelay = 20000 };
    private readonly TextBox _chemin = new TextBox { ReadOnly = true, TabStop = false };
    internal readonly TabControl Onglets = new BandeOnglets { Dock = DockStyle.Fill, Masquee = true };
    private readonly Navigation _nav = new Navigation { Dock = DockStyle.Fill };
    private readonly ChampRecherche _recherche = new ChampRecherche { Anchor = AnchorStyles.Right };
    private readonly Puce _changements = new Puce { Anchor = AnchorStyles.Left };
    private readonly List<Control> _trouves = new List<Control>();
    private readonly Timer _horloge = new Timer { Interval = 500 };
    // v248 : avancement du calcul en cours (fichier réécrit par le module toutes les 2 s)
    private readonly TexteTheme _calculLigne = new TexteTheme { Text = "", Tag = "texte", AutoSize = true, Margin = Echelle.Marge(0, 2, 0, 2) };
    private readonly BarreCalcul _calculBarre = new BarreCalcul { Visible = false, Width = Echelle.E(520) };
    private readonly TexteTheme _calculDetail = new TexteTheme { Text = "", Tag = "note", AutoSize = true, Visible = false, Margin = Echelle.Marge(0, 2, 0, 2), Font = Theme.Police(9f) };
    private string _titre = "";
    private int _tics;
    private readonly Button _appliquer = new BoutonTheme { Text = T("Appliquer", "Apply"), AutoSize = true, Principal = true };
    private readonly Button _origine = new BoutonTheme { Text = T("Valeurs recommandées", "Recommended values"), AutoSize = true };
    private readonly Label _message = new TexteTheme { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Margin = Echelle.Marge(12, 0, 12, 0) };

    // Entraînement
    private readonly CheckBox _entrainement = Case(T("Entraînement automatique activé (décochez en fin de saison)", "Automatic training on (untick at the end of the season)"));
    private readonly ComboBox _equipe1 = Liste(ProgrammesEquipe), _equipeB = Liste(ProgrammesEquipe), _jeunes = Liste(ProgrammesJeunes);
    private readonly ComboBox _style = Liste(Styles), _styleB = Liste(Styles);
    // v240 : prépa chaînée
    private readonly CheckBox _prepa = Case(T("Chaîner la prépa de l'équipe 1 (SEM 1, SEM 2, puis SEM 3-6)", "Chain the first team's pre-season (WEEK 1, WEEK 2, then WEEKS 3-6)"));
    private readonly ChampDate _prepaDebut = new ChampDate();
    // v241e : le dossier des programmes du jeu a-t-il ce fichier ? (remplaçable dans les essais)
    internal Func<string, bool> ProgrammeExiste = nom =>
    {
        // v245 : Documents, ou le dossier de repli du jeu quand Windows bloque Documents
        try { return DossierJeu.ProgrammeQuelquePart(nom); }
        catch { return false; }
    };
    private readonly TexteTheme _prepaAbsent = new TexteTheme { AutoSize = true, MaximumSize = Echelle.Taille(620, 0), ForeColor = Color.Firebrick, Margin = Echelle.Marge(3, 2, 3, 6), Visible = false };
    private readonly CheckBox _prepaGarde = Case(T("Garde : garder le programme du style si un match tombe un jour non prévu par la prépa", "Guard: keep the style schedule when a match falls on a day the pre-season does not plan"));
    private readonly CheckBox _reposer = Case(T("Vérifier les semaines posées et reposer le programme s'il a disparu", "Check the weeks sent and send the schedule again if it is gone"));

    // Notes
    private readonly ComboBox _vue = Liste(Vues), _moteur = Liste(Moteurs), _gardiens = Liste(ProfilsGardien);
    private readonly CheckBox _calculAuto = Case(T("Calculer les notes automatiquement", "Calculate ratings automatically"));
    private readonly ComboBox _rythme = Liste(Rythmes);
    private readonly ComboBox _jour = Liste(Semaine);
    private readonly ComboBox _attente = Liste(Reglages.Attentes.Select(a => new[] { a.ToString(), a + T(" secondes", " seconds") }).ToArray());
    private readonly CheckBox _discret = Case(T("Calcul discret : ralentir pendant que vous utilisez la souris ou le clavier", "Quiet calculation: slow down while you use the mouse or keyboard"));

    // v240 : effectif relu chaque jour
    private readonly CheckBox _effectif = Case(T("Relire les notes de mon effectif chaque jour de jeu", "Refresh my squad's ratings every in-game day"));
    private readonly CheckBox _condition = Case(T("Colonne de condition (%) de mon effectif", "Squad condition (%) column"));
    private readonly CheckBox _effectifToutes = Case(T("Relire aussi les autres équipes du club (réserve, jeunes)", "Also refresh the club's other teams (reserve, youth)"));
    private readonly ComboBox _divisionFrequence = Liste(new[] { new[] { "hebdo", T("Chaque semaine", "Every week") }, new[] { "quotidien", T("Chaque jour (plus long)", "Every day (slower)") }, new[] { "complet", T("Seulement avec le calcul complet", "Only with the full calculation") }, new[] { "manuel", T("Manuellement (Maj+F9 dans le jeu)", "Manually (Shift+F9 in the game)") } });
    private readonly ComboBox _ageSemaines = Liste(new[] { "2", "3", "4", "6", "8", "12" }.Select(n => new[] { n, n + T(" semaines", " weeks") }).ToArray());

    // Colonnes et pastilles
    private readonly CheckBox _colonneNote = Case(T("Note (NA ou GEN)", "Rating (NA or GEN)")), _colonnePotentiel = Case(T("Potentiel (MMAX / POT)", "Potential (MMAX / POT)")), _colonneRang = Case(T("Rang (RG)", "Rank (RG)"));
    private readonly ComboBox _libelles = Liste(new[] { new[] { "fr", T("Français : NA, GEN, RG", "French: NA, GEN, RG") }, new[] { "en", T("Anglais : CUR, OVR, RNK", "English: CUR, OVR, RNK") } });
    private readonly CheckBox _ajoutAuto = Case(T("Ajouter les colonnes d'elles-mêmes aux tableaux de joueurs", "Add the columns to player tables automatically"));
    private readonly CheckBox _couleurs = Case(T("Colorer les cellules de ces colonnes", "Colour the cells of these columns"));
    // Vue tactique : chaque endroit a son interrupteur et ses deux valeurs
    private readonly CheckBox _terrain = Case(T("Afficher sur les joueurs du terrain", "Show on the players on the pitch"));
    private readonly CheckBox _terrainNote = Case(T("Note", "Rating")), _terrainRang = Case(T("Rang (RG)", "Rank (RG)"));
    private readonly CheckBox _remplacants = Case(T("Afficher dans l'encadré « Remplaçants »", "Show in the \"Substitutes\" box"));
    private readonly CheckBox _remplacantsNote = Case(T("Note", "Rating")), _remplacantsRang = Case(T("Rang (RG)", "Rank (RG)"));
    private readonly CheckBox _apercu = Case(T("Aperçu rapide au survol d'un joueur", "Quick preview when hovering a player"));
    private readonly CheckBox _apercuNote = Case(T("Note", "Rating")), _apercuPotentiel = Case(T("Potentiel", "Potential")), _apercuRang = Case(T("Rang", "Rank"));
    private readonly CheckBox _fiche = Case(T("Pastilles sur la fiche du joueur", "Badges on the player profile"));
    private readonly CheckBox _ficheNote = Case(T("Note", "Rating")), _fichePotentiel = Case(T("Potentiel", "Potential")), _ficheRang = Case(T("Rang", "Rank"));

    // Couleurs
    private readonly TextBox[,] _bandes = new TextBox[18, 4];
    private readonly Pastille[] _gen = new Pastille[8];
    private readonly TextBox[] _naMin = new TextBox[7];
    private readonly Pastille[] _na = new Pastille[7];
    private readonly TextBox[] _rgSeuil = new TextBox[5];
    private readonly Pastille[] _rg = new Pastille[6];
    private readonly Panel _apercuGen = new Apercu(), _apercuNa = new Apercu(), _apercuRg = new Apercu();

    // État et touches
    private readonly CheckBox _f9 = Case(T("F9 : lancer ou arrêter le calcul des notes (Maj+F9 : championnat ; Ctrl+F9 : condition)", "F9: start or stop the rating calculation (Shift+F9: league; Ctrl+F9: condition)"));
    private readonly CheckBox _f11 = Case(T("F11 : ajouter nos colonnes au tableau affiché", "F11: add our columns to the table on screen"));
    private readonly CheckBox _console = Case(T("Ne pas afficher la fenêtre BepInEx", "Do not show the BepInEx window"));
    private readonly TextBox _etat = Texte(110), _equipes = Texte(150);
    // Vacances par touches : une case pour les activer, puis pour chaque durée les modificateurs et la touche
    private readonly CheckBox _vacActif = Case(T("Partir en vacances avec des touches", "Go on holiday with keyboard keys"));
    private readonly ComboBox[] _vacMod = VacancesTouches.Raccourcis.Select(x => Courte(new[] { new[] { VacancesTouches.Aucune, T("Aucune", "None") } }
        .Concat(VacancesTouches.Modificateurs.Select(m => new[] { m, T(m, m.Replace("Maj", "Shift")) })).ToArray())).ToArray();
    private readonly ComboBox[] _vacTouche = VacancesTouches.Raccourcis.Select(x => Courte(VacancesTouches.Touches.Select(k => new[] { k, k }).ToArray())).ToArray();
    private Control _carteVacances;
    private readonly ComboBox _vacOffres = Liste(new[] {
        new[] { "2", T("Refuser toutes les offres", "Reject all offers") },
        new[] { "1", T("Accepter les offres au prix demandé", "Accept offers matching the asking price") },
        new[] { "0", T("Accepter toute offre", "Accept every offer") } });
    private readonly CheckBox _vacListe = Case(T("Vendre uniquement les joueurs sur la liste des transferts", "Only sell transfer-listed players"));
    private readonly CheckBox _vacTactique = Case(T("Utiliser la tactique de match actuelle", "Use the current match tactics"));
    private readonly CheckBox _vacSelection = Case(T("Utiliser la sélection d'équipe si possible", "Use the team selection if possible"));

    internal Fenetre(string config, Action<string> retenir, string theme = "auto", Action<string> retenirTheme = null,
                     Action<string> retenirLangue = null)
    {
        _retenir = retenir;
        _retenirTheme = retenirTheme;
        _retenirLangue = retenirLangue;
        Choisir(_langue, Anglais ? "en" : "fr");
        Choisir(_theme, Theme.Normaliser(theme));
        Theme.Choisir(Code(_theme));
        SuspendLayout();
        Text = _titre = T("L'Adjoint 27 — Réglages", "L'Adjoint 27 — Settings");
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.None;   // la mise à l'échelle automatique doublait certains éléments : voir Echelle
        ClientSize = Echelle.Taille(980, 700);
        MinimumSize = Echelle.Taille(820, 560);
        StartPosition = FormStartPosition.CenterScreen;

        // En-tête : titre, recherche
        var entete = new TableLayoutPanel { Dock = DockStyle.Top, Height = Echelle.E(74), ColumnCount = 2, RowCount = 1, Padding = Echelle.Marge(24, 12, 24, 6) };
        entete.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        entete.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var titres = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        titres.Controls.Add(new TexteTheme { Text = "L'Adjoint 27", Tag = "titre", AutoSize = true, Font = Theme.Police(18f, true), Margin = new Padding(0) });
        titres.Controls.Add(new TexteTheme { Text = T("Réglages du module pour Football Manager 27", "Module settings for Football Manager 27"), Tag = "note", AutoSize = true, Font = Theme.Police(9f), Margin = Echelle.Marge(1, 0, 0, 0) });
        entete.Controls.Add(titres, 0, 0);
        entete.Controls.Add(_recherche, 1, 0);
        _recherche.Changee += () => Chercher(true);

        // Dossier du jeu
        var dossier = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = Echelle.Marge(24, 0, 24, 10) };
        dossier.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dossier.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dossier.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var changer = new BoutonTheme { Text = T("Changer…", "Change…"), AutoSize = true };
        changer.Click += (s, e) => Choisir();
        dossier.Controls.Add(new TexteTheme { Text = T("Dossier du jeu", "Game folder"), Tag = "note", AutoSize = true, Anchor = AnchorStyles.Left, Margin = Echelle.Marge(0, 0, 10, 0) }, 0, 0);
        _chemin.Tag = "sans-bord";   // dans un cadre arrondi
        var hote = new Encadre { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Echelle.Marge(0, 0, 10, 0) };
        hote.Controls.Add(_chemin);
        dossier.Controls.Add(hote, 1, 0);
        dossier.Controls.Add(changer, 2, 0);

        _calendrier = new Calendrier(CodeProgramme, Dire);
        _calendrier.PrepaDebut = () => _prepa.Checked ? _prepaDebut.Valeur : null;
        Onglets.TabPages.Add(PageEntrainement());
        Onglets.TabPages.Add(_calendrier.Page());
        Onglets.TabPages.Add(PageNotes());
        Onglets.TabPages.Add(PageColonnes());
        Onglets.TabPages.Add(PageTactique());
        Onglets.TabPages.Add(_pageCouleurs = PageCouleurs());
        Onglets.TabPages.Add(PageEtat());
        Onglets.TabPages.Add(PageCredits());
        Onglets.SelectedIndexChanged += (s, e) => { _nav.Choisie = Onglets.SelectedIndex; Rafraichir(); };
        var icones = new[] { "\uE768", "\uE787", "\uE9D9", "\uE8FD", "\uE890", "\uE790", "\uE765", "\uE716" };
        for (int i = 0; i < Onglets.TabPages.Count; i++) _nav.Ajouter(Onglets.TabPages[i].Text, icones[i]);
        _nav.Changee += i => Onglets.SelectedIndex = i;
        var cadre = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0) };
        cadre.Controls.Add(Onglets);

        // Colonne de gauche : pages, puis thème et langue
        var gauche = new Bande { Dock = DockStyle.Left, Width = Echelle.E(224), Role = "nav", TraitDroite = true, Padding = Echelle.Marge(0, 8, 1, 0) };
        var preferences = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = Echelle.Marge(16, 8, 16, 16), Tag = "nav" };
        _theme.Width = Echelle.E(190);
        _langue.Width = Echelle.E(190);
        preferences.Controls.Add(new TexteTheme { Text = T("Thème", "Theme"), Tag = "note", AutoSize = true, Margin = Echelle.Marge(0, 0, 0, 2) });
        preferences.Controls.Add(_theme);
        preferences.Controls.Add(new TexteTheme { Text = T("Langue / Language", "Language / Langue"), Tag = "note", AutoSize = true, Margin = Echelle.Marge(0, 10, 0, 2) });
        preferences.Controls.Add(_langue);
        gauche.Controls.Add(_nav);
        gauche.Controls.Add(preferences);

        // Barre du bas : état des changements, message, actions
        var bas = new Bande { Dock = DockStyle.Bottom, Height = Echelle.E(68), Role = "nav", TraitHaut = true, Padding = Echelle.Marge(20, 10, 20, 10) };
        var rangee = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        rangee.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rangee.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rangee.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var fermer = new BoutonTheme { Text = T("Fermer", "Close"), AutoSize = true };
        fermer.Click += (s, e) => Close();
        var ouvrir = new BoutonTheme { Text = T("Ouvrir le dossier", "Open folder"), AutoSize = true };
        ouvrir.Click += (s, e) => Ouvrir(_config);
        _appliquer.Click += (s, e) => Appliquer();
        _origine.Click += (s, e) => Recommander();
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
        actions.Controls.AddRange(new Control[] { ouvrir, _origine, fermer, _appliquer });
        rangee.Controls.Add(_changements, 0, 0);
        rangee.Controls.Add(_message, 1, 0);
        rangee.Controls.Add(actions, 2, 0);
        bas.Controls.Add(rangee);

        Controls.Add(cadre);
        Controls.Add(gauche);
        Controls.Add(dossier);
        Controls.Add(entete);
        Controls.Add(bas);
        AcceptButton = _appliquer;

        _entrainement.CheckedChanged += (s, e) => Griser();
        _prepa.CheckedChanged += (s, e) => Griser();
        _calculAuto.CheckedChanged += (s, e) => Griser();
        _apercu.CheckedChanged += (s, e) => Griser();
        _terrain.CheckedChanged += (s, e) => Griser();
        _remplacants.CheckedChanged += (s, e) => Griser();
        _fiche.CheckedChanged += (s, e) => Griser();
        _vue.SelectedIndexChanged += (s, e) => Griser();
        ResumeLayout(true);
        Brancher(this);
        SuivreDefilement(this);
        Theme.Habiller(this);
        _theme.SelectedIndexChanged += (s, e) => { Habiller(); retenirTheme?.Invoke(Code(_theme)); };
        _horloge.Tick += (s, e) => { if (Visible) MajChangements(); if (_tics++ % 4 == 0) MajCalcul(); };
        _horloge.Start();
        // La liste doit avoir fini de répondre avant que sa fenêtre soit remplacée
        _langue.SelectedIndexChanged += (s, e) => { if (IsHandleCreated) BeginInvoke(new Action(ChangerLangue)); else ChangerLangue(); };
        FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing && Suivante == null && !Abandonner()) e.Cancel = true; };
        Charger(config);
    }

    // Une fenêtre neuve dans l'autre langue, même place, même onglet, saisies non appliquées reprises
    private void ChangerLangue()
    {
        var code = Code(_langue);
        if (code == (Anglais ? "en" : "fr") || Suivante != null) return;
        bool modifie = Modifie();
        var saisis = modifie ? Saisis() : null;
        var couleurs = modifie ? CouleursSaisies() : null;
        Langue.Choisir(code);
        _retenirLangue?.Invoke(code);
        var neuve = new Fenetre(_config, _retenir, Code(_theme), _retenirTheme, _retenirLangue);
        if (modifie && neuve._lus != null) { neuve.Montrer(saisis); neuve.MontrerPalette(couleurs); neuve.Rafraichir(); }
        neuve.Onglets.SelectedIndex = Onglets.SelectedIndex;
        if (IsHandleCreated)
        {
            neuve.StartPosition = FormStartPosition.Manual;
            neuve.Bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        }
        Suivante = neuve;
        if (IsHandleCreated) Close();
    }

    private void Habiller()
    {
        Theme.Choisir(Code(_theme));
        SuspendLayout();
        Theme.Habiller(this);
        ResumeLayout(true);
        Theme.Barre(this);
        ColorerMessage();
        _trouves.Clear();
        Chercher(false);
        MajChangements();
        Refresh();
    }

    private static void SuivreDefilement(Control racine)
    {
        foreach (Control c in racine.Controls)
        {
            c.HandleCreated += (s, e) => Theme.Defilement((Control)s);
            SuivreDefilement(c);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.Barre(this);
    }

    protected override void Dispose(bool liberer)
    {
        if (liberer) _horloge.Dispose();
        base.Dispose(liberer);
    }

    // « Comme Windows » : le changement de thème de Windows est suivi, fenêtre ouverte
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x001A && m.LParam != IntPtr.Zero && Marshal.PtrToStringAuto(m.LParam) == "ImmersiveColorSet"
            && Code(_theme) == "auto" && Theme.Sombre != Theme.WindowsSombre())
            BeginInvoke(new Action(Habiller));
    }

    // Petit écran ou grande échelle : la fenêtre ne dépasse pas, les onglets défilent
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var zone = Screen.FromControl(this).WorkingArea;
        if (Width <= zone.Width && Height <= zone.Height) return;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, zone.Width), Math.Min(MinimumSize.Height, zone.Height));
        Size = new Size(Math.Min(Width, zone.Width), Math.Min(Height, zone.Height));
        Location = new Point(zone.Left + (zone.Width - Width) / 2, zone.Top + (zone.Height - Height) / 2);
    }

    // ---- Onglets -------------------------------------------------------------------------------

    private TabPage PageEntrainement()
    {
        var p = new Grille();
        p.Large(_entrainement);
        p.Titre(T("Programme de chaque équipe", "Schedule for each team"));
        p.Champ(T("Équipe 1", "First team"), _equipe1);
        p.Champ(T("Équipe 2 (B / réserve)", "Second team (B / reserve)"), _equipeB);
        p.Champ(T("Jeunes (U18 à U23)", "Youth (U18 to U23)"), _jeunes);
        p.Note(T("« Désactivé » : le module ne touche plus à l'entraînement de cette équipe.\r\nDeux équipes de jeunes dans un même club suivent le même choix.", "\"Off\": the module no longer touches this team's training.\r\nTwo youth teams in the same club follow the same choice."));
        p.Note(T("SEMI PRO et SEMI PRO PREPA sont fournis. À créer dans le jeu sous ces noms exacts : PREPA SEM 1, PREPA SEM 2, PREPA SEM 3-6, MON YOUTH.\r\nPré-saison : passez vous-même d'une semaine à la suivante, puis revenez à « Match ».", "SEMI PRO and SEMI PRO PREPA are included. To create in the game under these exact names: PREPA SEM 1, PREPA SEM 2, PREPA SEM 3-6, MON YOUTH.\r\nPre-season: move from one week to the next yourself, then go back to \"Match\"."));
        p.Titre(T("Style des semaines de match", "Style of match weeks"));
        p.Champ(T("Équipe 1", "First team"), _style);
        p.Champ(T("Équipe 2 (B / réserve) et jeunes", "Second team (B / reserve) and youth"), _styleB);
        p.Note(T("Belle fiche : programmes numérotés. Dev Meta : mêmes numéros, noms commençant par DEV.\r\nChoix séparé pour l'équipe 1 et pour l'équipe 2 ; ne concerne que les équipes réglées sur « Match ».", "Belle fiche: numbered schedules. Dev Meta: same numbers, names starting with DEV.\r\nChosen separately for the first team and the second team; only applies to teams set to \"Match\"."));
        p.Titre(T("Prépa chaînée (équipe 1)", "Chained pre-season (first team)"));
        p.Large(_prepa);
        p.Champ(T("Début (JJ/MM/AAAA)", "Start (DD/MM/YYYY)"), _prepaDebut);
        p.Large(_prepaGarde);
        p.Large(_prepaAbsent);
        p.Note(T("Du début choisi : SEM 1, SEM 2, puis SEM 3-6 pour les semaines restantes ; ensuite le style choisi ci-dessus reprend de lui-même. Un début en dimanche ouvre la semaine suivante.\r\nS'applique à l'équipe 1 réglée sur « Match ». Six semaines ; le début est à régler à la main (pas de détection automatique). Si la fatigue est forte, repoussez le début d'une semaine.\r\nGarde : SEM 1 et SEM 2 ne prévoient aucun match ; SEM 3-6 prévoit le mercredi et le dimanche.",
                 "From the chosen start: WEEK 1, WEEK 2, then WEEKS 3-6 for the remaining weeks; then the style chosen above takes over again. A start on a Sunday opens the following week.\r\nApplies to the first team set to \"Match\". Six weeks; the start is set by hand (no automatic detection). If fatigue is high, move the start back by a week.\r\nGuard: WEEK 1 and WEEK 2 plan no match; WEEKS 3-6 plan Wednesday and Sunday."));
        p.Titre(T("Contrôle après envoi", "Check after sending"));
        p.Large(_reposer);
        p.Note(T("Après l'envoi, le module relit la semaine dans le calendrier. Si les séances ne sont pas celles du programme (envoi non pris, ou semaine remplacée par le jeu), il le renvoie, 2 fois au plus. Recommandé : coché.\r\nCe n'est pas un verrou : une retouche faite à la main après ce contrôle peut rester, ou être remplacée quand la semaine est traitée de nouveau. Pour garder la main sur une équipe, mettez-la sur « Désactivé ».", "After sending, the module reads the week back from the calendar. If the sessions are not those of the schedule (not taken, or week replaced by the game), it sends it again, twice at most. Recommended: ticked.\r\nThis is not a lock: a change made by hand after this check may stay, or be replaced when the week is handled again. To keep control of a team, set it to \"Off\"."));
        return p.Page(T("Entraînement", "Training"));
    }

    // v248 : barre d'avancement, temps restant et heure de fin ; aussi dans le titre de la fenêtre (vu de partout)
    internal void MajCalcul()
    {
        var e = SuiviCalcul.Lire(SuiviCalcul.LireFichier(_config), DateTime.Now);
        if (_calculLigne.Text != e.Ligne) _calculLigne.Text = e.Ligne;
        _calculBarre.Visible = e.EnCours;
        if (_calculBarre.Valeur != e.Pourcent) _calculBarre.Valeur = e.Pourcent;
        _calculDetail.Visible = e.EnCours;
        if (_calculDetail.Text != e.Detail) _calculDetail.Text = e.Detail;
        var titre = _titre + e.Titre;
        if (Text != titre) Text = titre;
    }

    private TabPage PageNotes()
    {
        var p = new Grille();
        p.Titre(T("Calcul en cours", "Running calculation"));
        p.Large(_calculLigne);
        p.Large(_calculBarre);
        p.Large(_calculDetail);
        p.Titre(T("Notes affichées", "Ratings shown"));
        p.Champ(T("Vue", "View"), _vue);
        p.Champ(T("Moteur de calcul", "Rating engine"), _moteur);
        p.Champ(T("Gardiens", "Goalkeepers"), _gardiens);
        p.Titre(T("Calcul automatique", "Automatic calculation"));
        p.Large(_calculAuto);
        p.Champ(T("Rythme", "Frequency"), _rythme);
        p.Champ(T("Jour (date du jeu)", "Day (in-game date)"), _jour);
        p.Champ(T("Attendre avant de lancer", "Wait before starting"), _attente);
        p.Note(T("Le calcul part aussi au premier lancement et quand vous chargez une autre carrière ou une date plus ancienne.\r\nAu mois ou à l'année : le jour choisi le plus proche de la date anniversaire.\r\nDécoché : le calcul ne part qu'avec F9.", "The calculation also starts on the first launch and when you load another career or an earlier date.\r\nMonthly or yearly: the chosen day closest to the anniversary date.\r\nUnticked: the calculation only starts with F9."));
        p.Large(_discret);
        p.Note(T("Décoché : le calcul va à pleine vitesse même pendant que vous jouez (l'affichage du jeu peut alors ramer).", "Unticked: the calculation runs at full speed even while you play (the game's display may then lag)."));
        p.Titre(T("Effectif relu chaque jour", "Squad refreshed every day"));
        p.Large(_effectif);
        p.Champ(T("Championnat relu", "League refreshed"), _divisionFrequence);
        p.Note(T("Maj+F9 dans le jeu relit le championnat tout de suite, quel que soit ce choix ; « Manuellement » : seulement avec Maj+F9.", "Shift+F9 in the game refreshes the league at once, whatever this choice; \"Manually\": only with Shift+F9."));
        p.Champ(T("Calcul complet imposé après", "Full calculation forced after"), _ageSemaines);
        p.Large(_effectifToutes);
        p.Large(_condition);
        p.Note(T("Ctrl+F9 dans le jeu relit la condition tout de suite (même pendant le calcul complet), sans relancer F9.", "Ctrl+F9 in the game refreshes condition at once (even during the full calculation), without running F9 again."));
        p.Note(T("Chaque jour de jeu, quand le jeu est au repos, seules les notes de votre équipe 1 sont relues (et, une fois par semaine, celles de son championnat), puis fusionnées dans le dernier calcul complet ; les rangs RG sont recalculés. Les seuils des couleurs S/A/B/C/D (onglet Couleurs) restent ceux du dernier calcul complet : au-delà de la limite choisie, un calcul complet est relancé.\r\n" +
                 "Première fois : un calcul complet est nécessaire d'abord (F9 ou automatique). Changer de carrière ou de réglages du calcul en demande un nouveau.\r\n" +
                 "Condition : ajoutez la colonne COND (catégorie L'Adjoint 27) depuis le menu des colonnes du jeu ; elle ne montre que votre effectif, 0 à 100 %. Idée : RocknRolla.",
                 "Each in-game day, when the game is idle, only your first team's ratings are refreshed (and, once a week, those of its league), then merged into the last full calculation; RG ranks are recomputed. The S/A/B/C/D colour thresholds (Colours tab) stay those of the last full calculation: past the chosen limit, a full calculation is started again.\r\n" +
                 "First time: a full calculation is needed first (F9 or automatic). Changing career or calculation settings requires a new one.\r\n" +
                 "Condition: add the COND column (category L'Adjoint 27) from the game's column menu; it only shows your squad, 0 to 100%. Idea: RocknRolla."));
        return p.Page(T("Notes", "Ratings"));
    }

    private TabPage PageColonnes()
    {
        var p = new Grille();
        p.Titre(T("Colonnes dans les tableaux", "Columns in tables"));
        p.Rangee(_colonneNote, _colonnePotentiel, _colonneRang);
        p.Champ(T("Titres des colonnes", "Column titles"), _libelles);
        p.Note(T("Pour un jeu en anglais : NA devient CUR (niveau actuel), GEN devient OVR, RG devient RNK ; POT ne change pas. Pris en compte au prochain lancement du jeu.", "For a game in English: NA becomes CUR (current level), GEN becomes OVR, RG becomes RNK; POT does not change. Applied at the next game start."));
        p.Large(_ajoutAuto);
        p.Large(_couleurs);
        p.Note(T("Une colonne décochée est retirée des tableaux. Recochée, elle revient à côté des nôtres ; si aucune n'est restée dans un tableau, appuyez sur F11 dans le jeu.", "An unticked column is removed from tables. Ticked again, it comes back next to ours; if none is left in a table, press F11 in the game."));
        p.Titre(T("Aperçu rapide", "Quick preview"));
        p.Large(_apercu);
        p.Rangee(_apercuNote, _apercuPotentiel, _apercuRang);
        p.Titre(T("Fiche du joueur", "Player profile"));
        p.Large(_fiche);
        p.Rangee(_ficheNote, _fichePotentiel, _ficheRang);
        return p.Page(T("Colonnes et pastilles", "Columns and badges"));
    }

    private TabPage PageTactique()
    {
        var p = new Grille();
        p.Titre(T("Joueurs du terrain", "Players on the pitch"));
        p.Large(_terrain);
        p.Rangee(_terrainNote, _terrainRang);
        p.Titre(T("Remplaçants", "Substitutes"));
        p.Large(_remplacants);
        p.Rangee(_remplacantsNote, _remplacantsRang);
        p.Note(T("La note suit la vue choisie dans l'onglet Notes (NA ou GEN). Ces cases ne dépendent pas de celles des colonnes.\r\nUne case « Afficher » décochée au lancement du jeu : la recocher prend effet au lancement suivant. Le reste agit sur un jeu ouvert.",
                 "The rating follows the view chosen in the Ratings tab (NA or GEN). These boxes do not depend on the column ones.\r\nA \"Show\" box unticked when the game starts: ticking it again takes effect at the next start. Everything else applies to a running game."));
        return p.Page(T("Vue tactique", "Tactics"));
    }

    private TabPage PageCouleurs()
    {
        var sous = new BandeOnglets { Dock = DockStyle.Fill };
        sous.TabPages.Add(PageNa());
        sous.TabPages.Add(PageGen());
        sous.TabPages.Add(PageRg());
        sous.TabPages.Add(PageConversion());
        sous.SelectedIndexChanged += (s, e) => Repeindre();
        var page = new TabPage(T("Couleurs", "Colours")) { UseVisualStyleBackColor = true, Padding = Echelle.Marge(6, 6, 6, 6) };
        var origine = new BoutonTheme { Text = T("Remettre les couleurs d'origine", "Restore default colours"), AutoSize = true };
        origine.Click += (s, e) =>
        {
            MontrerPalette(Palette.Origine());
            Dire(T("Couleurs d'origine affichées : « Appliquer » pour les enregistrer.", "Default colours shown: \"Apply\" to save them."), false);
        };
        var pied = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        pied.Controls.Add(origine);
        page.Controls.Add(sous);
        page.Controls.Add(pied);
        return page;
    }

    private TabPage PageNa()
    {
        var p = new Grille();
        p.Note(T("Vue NA : la couleur dépend du rang du joueur (percentile : 99 = parmi les 1 % meilleurs).", "NA view: the colour depends on where the player ranks (percentile: 99 = in the best 1%)."));
        for (int i = 0; i < 7; i++)
        {
            _naMin[i] = Saisie(); _na[i] = Nouvelle();
            p.Rangee(Etiquette(T("À partir de", "From"), 80), _naMin[i], _na[i]);
        }
        p.Large(_apercuNa);
        _apercuNa.Paint += (s, e) => Bandeau(e.Graphics, _apercuNa, _naMin.Select((m, i) => new[] { "≥ " + m.Text, _na[i].Valeur }));
        return p.Page("NA");
    }

    private TabPage PageGen()
    {
        var noms = new[]
        {
            T("90 et plus", "90 and above"), T("85 à 89", "85 to 89"), T("80 à 84", "80 to 84"), T("Dégradé : à 79", "Gradient: at 79"),
            T("Dégradé : à 70", "Gradient: at 70"), T("60 à 69", "60 to 69"), T("50 à 59", "50 to 59"), T("Moins de 50", "Below 50"),
        };
        var p = new Grille();
        p.Note(T("Vue GEN : couleur selon la note sur 99.", "GEN view: colour by the rating out of 99."));
        for (int i = 0; i < 8; i++) { _gen[i] = Nouvelle(); p.Champ(noms[i], _gen[i]); }
        p.Large(_apercuGen);
        _apercuGen.Paint += (s, e) =>
        {
            var couleurs = _gen.Select(g => g.Valeur).ToArray();
            Bandeau(e.Graphics, _apercuGen, new[] { 95, 87, 82, 79, 75, 70, 65, 55, 40 }
                .Select(n => new[] { n.ToString(), Palette.CouleurGen(n, couleurs) }));
        };
        return p.Page("GEN");
    }

    private TabPage PageRg()
    {
        var p = new Grille();
        p.Note(T("Rang (RG) : niveau du joueur par rapport à son championnat, en percentile.", "Rank (RG): the player's level compared with their league, as a percentile."));
        for (int i = 0; i < 6; i++)
        {
            _rg[i] = Nouvelle();
            if (i < 5)
            {
                _rgSeuil[i] = Saisie();
                p.Rangee(Etiquette(Palette.LettresRg[i] + T(" à partir de", " from"), 100), _rgSeuil[i], _rg[i]);
            }
            else p.Rangee(Etiquette(T("E : le reste", "E: the rest"), 100), new TexteTheme { Width = Echelle.E(62), Height = Echelle.E(22) }, _rg[i]);
        }
        p.Large(_apercuRg);
        _apercuRg.Paint += (s, e) => Bandeau(e.Graphics, _apercuRg, Palette.LettresRg.Select((l, i) => new[] { l, _rg[i].Valeur }));
        return p.Page("RG");
    }

    private TabPage PageConversion()
    {
        var p = new Grille();
        p.Note(T("Conversion de la note sur 20 en note GEN sur 99, par bandes.", "Conversion of the rating out of 20 into a GEN rating out of 99, by bands."));
        p.Rangee(Etiquette(T("NA de", "NA from"), 62), Etiquette(T("NA à", "NA to"), 62), Etiquette(T("GEN de", "GEN from"), 62), Etiquette(T("GEN à", "GEN to"), 62));
        for (int i = 0; i < 18; i++)
        {
            var ligne = new Control[4];
            for (int j = 0; j < 4; j++) ligne[j] = _bandes[i, j] = Saisie();
            p.Rangee(ligne);
        }
        return p.Page(T("Conversion NA → GEN", "NA → GEN conversion"));
    }

    private void ActiverVacances()
    {
        for (int i = 0; i < _vacMod.Length; i++)
        {
            _vacMod[i].Enabled = _vacActif.Checked;
            _vacTouche[i].Enabled = _vacActif.Checked && _vacMod[i].SelectedItem != null && Code(_vacMod[i]) != VacancesTouches.Aucune;
        }
        _vacOffres.Enabled = _vacTactique.Enabled = _vacSelection.Enabled = _vacActif.Checked;
        _vacListe.Enabled = _vacActif.Checked && _vacOffres.SelectedItem != null && Code(_vacOffres) != "2";
    }

    private TabPage PageEtat()
    {
        var p = new Grille();
        p.Titre(T("Touches dans le jeu", "In-game keys"));
        p.Large(_f9);
        p.Large(_f11);
        p.Note(T("Décochée, la touche est rendue au jeu.", "Unticked, the key is left to the game."));
        p.Titre(T("Vacances par touches", "Holiday keys"));
        _carteVacances = p.Carte;
        p.Large(_vacActif);
        _vacActif.CheckedChanged += (s, e) => ActiverVacances();
        var durees = new[] { T("Jusqu'au prochain match", "Until the next match"), T("Un mois", "One month"), T("Une semaine", "One week") };
        for (int i = 0; i < durees.Length; i++)
        {
            p.Rangee(Etiquette(durees[i], 220), _vacMod[i], _vacTouche[i]);
            _vacMod[i].SelectedIndexChanged += (s, e) => ActiverVacances();
        }
        p.Champ(T("Offres de transfert", "Transfer offers"), _vacOffres);
        _vacOffres.SelectedIndexChanged += (s, e) => ActiverVacances();
        p.Large(_vacListe);
        p.Large(_vacTactique);
        p.Large(_vacSelection);
        p.Note(T("Appuyez deux fois : le premier appui affiche la date de retour, le second fait partir. Les touches partent avec les choix ci-dessus, sans candidature à un poste. Le jour d'un match, rien ne part. AltGr est la touche Alt de droite. Idée : RocknRolla.",
                 "Press twice: the first press shows the return date, the second one leaves. The keys leave with the choices above and never apply for a job. Nothing happens on a match day. AltGr is the right Alt key. Idea: RocknRolla."));
        p.Titre(T("Fenêtre BepInEx (la console noire)", "BepInEx window (the black console)"));
        p.Large(_console);
        p.Note(T("Cochée : la console ne s'ouvre plus au lancement du jeu ; si le jeu tourne, elle disparaît tout de suite. Le journal reste écrit (bouton ci-dessous). Juste après une mise à jour du jeu, le lancement peut sembler long sans rien afficher.",
                 "Ticked: the console no longer opens when the game starts; if the game is running, it disappears at once. The log is still written (button below). Right after a game update, the launch may seem long with nothing on screen."));
        p.Titre(T("Notes", "Ratings"));
        p.Large(Hote(_etat));
        p.Titre(T("Équipe 2 et jeunes : programmes préparés par le module", "Second team and youth: schedules prepared by the module"));
        p.Large(Hote(_equipes));
        var rangee = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var actualiser = new BoutonTheme { Text = T("Actualiser", "Refresh"), AutoSize = true };
        actualiser.Click += (s, e) => Rafraichir();
        var journal = new BoutonTheme { Text = T("Ouvrir le journal du jeu", "Open the game log"), AutoSize = true };
        journal.Click += (s, e) =>
        {
            var chemin = Path.Combine(Path.GetDirectoryName(_config) ?? "", "LogOutput.log");
            if (File.Exists(chemin)) Ouvrir(chemin); else Dire(T("Journal introuvable : lancez le jeu une fois.", "Log not found: start the game once."), true);
        };
        var rapport = new BoutonTheme { Text = T("Préparer un rapport de diagnostic…", "Prepare a diagnostic report…"), AutoSize = true };
        rapport.Click += (s, e) => Rapport.Montrer(this, _config, System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(), Dire);
        rangee.Controls.AddRange(new Control[] { actualiser, journal, rapport });
        p.Large(rangee);
        return p.Page(T("État et touches", "Status and keys"));
    }

    private TabPage PageCredits()
    {
        var p = new Grille();
        foreach (var rubrique in Anglais ? Credits.RubriquesAnglaises : Credits.Rubriques)
        {
            p.Titre(rubrique[0]);
            p.Texte(rubrique[1]);
        }
        return p.Page(T("Crédits", "Credits"));
    }

    // ---- Chargement et écriture ----------------------------------------------------------------

    internal void Charger(string config)
    {
        _config = config ?? "";
        _chemin.Text = _config.Length == 0 ? T("introuvable — cliquez sur « Changer… »", "not found — click \"Change…\"") : _config;
        bool ok = Dossier.Valide(_config);
        Onglets.Enabled = ok;
        _appliquer.Enabled = _origine.Enabled = ok;
        if (!ok)
        {
            _lus = null;
            _empreinteReglages = _empreintePalette = "";
            MajChangements();
            Dire(T("Choisissez le dossier du jeu (ou fm.exe). Le jeu doit avoir été lancé une fois avec le module.", "Choose the game folder (or fm.exe). The game must have been started once with the module."), true);
            return;
        }
        try
        {
            var colonnes = Fichier.Lire(Path.Combine(_config, Dossier.Colonnes));
            var notes = Fichier.Lire(Path.Combine(_config, Dossier.Notes), true);
            _lus = Reglages.Lire(colonnes, notes);
            Montrer(_lus);
            var palette = Palette.Lire(Path.Combine(_config, Dossier.Couleurs), out var avertissement);
            MontrerPalette(palette);
            _calendrier.Charger(config);
            _empreinteReglages = Saisis().Empreinte();
            _empreintePalette = CouleursSaisies().Empreinte();
            MajChangements();
            Rafraichir();
            if (!notes.Existe) Dire(T("Réglages des notes absents : lancez le jeu une fois avec le module.", "Rating settings missing: start the game once with the module."), true);
            else if (avertissement != null) Dire(avertissement, true);
            else Dire("", false);
        }
        catch (Exception e) { Onglets.Enabled = _appliquer.Enabled = _origine.Enabled = false; Dire(T("Lecture impossible : ", "Cannot read: ") + e.Message, true); }
    }

    private void Montrer(Reglages r)
    {
        _chargement = true;
        _entrainement.Checked = r.Entrainement; _reposer.Checked = r.Reposer;
        Choisir(_equipe1, r.Equipe1); Choisir(_equipeB, r.EquipeB); Choisir(_jeunes, r.Jeunes); Choisir(_style, r.Style); Choisir(_styleB, r.StyleB);
        Choisir(_libelles, r.Libelles);
        _effectif.Checked = r.EffectifQuotidien; _condition.Checked = r.ConditionPct; _effectifToutes.Checked = r.EffectifToutes;
        Choisir(_divisionFrequence, r.DivisionFrequence); Choisir(_ageSemaines, r.AgeSemaines);
        _prepa.Checked = r.PrepaChaine; _prepaDebut.Iso = r.PrepaDebut ?? ""; _prepaGarde.Checked = r.PrepaGarde;
        Choisir(_vue, r.Vue); Choisir(_moteur, r.Moteur); Choisir(_gardiens, r.Gardiens);
        _calculAuto.Checked = r.CalculAuto; Choisir(_rythme, r.Rythme); Choisir(_jour, r.Jour);
        // Un délai réglé à la main reste proposé
        var attente = r.Attente.ToString();
        if (_attente.Items.Cast<Element>().All(x => x.Code != attente)) _attente.Items.Add(new Element(attente, attente + T(" secondes", " seconds")));
        Choisir(_attente, attente);
        _discret.Checked = r.CalculDiscret;
        _colonneNote.Checked = r.ColonneNote; _colonnePotentiel.Checked = r.ColonnePotentiel; _colonneRang.Checked = r.ColonneRang;
        _ajoutAuto.Checked = r.AjoutAuto; _couleurs.Checked = r.Couleurs; _terrain.Checked = r.Terrain;
        _terrainNote.Checked = r.TerrainNote; _terrainRang.Checked = r.TerrainRang; _remplacants.Checked = r.Remplacants;
        _remplacantsNote.Checked = r.RemplacantsNote; _remplacantsRang.Checked = r.RemplacantsRang; _console.Checked = r.Console;
        _apercu.Checked = r.Apercu; _apercuNote.Checked = r.ApercuNote; _apercuPotentiel.Checked = r.ApercuPotentiel; _apercuRang.Checked = r.ApercuRang;
        _fiche.Checked = r.Fiche; _ficheNote.Checked = r.FicheNote; _fichePotentiel.Checked = r.FichePotentiel; _ficheRang.Checked = r.FicheRang;
        _f9.Checked = r.F9; _f11.Checked = r.F11;
        _vacActif.Checked = r.Vacances;
        Choisir(_vacOffres, r.VacancesOffres);
        _vacListe.Checked = r.VacancesListe; _vacTactique.Checked = r.VacancesTactique; _vacSelection.Checked = r.VacancesSelection;
        for (int i = 0; i < _vacMod.Length; i++)
        {
            bool une = VacancesTouches.Separer(r.TouchesVacances[i], out var modificateur, out var touche);
            Choisir(_vacMod[i], une ? modificateur : VacancesTouches.Aucune);
            Choisir(_vacTouche[i], une ? touche : VacancesTouches.Touches[0]);
        }
        ActiverVacances();
        _chargement = false;
        Griser();
    }

    private Reglages Saisis() => new Reglages
    {
        Entrainement = _entrainement.Checked, Reposer = _reposer.Checked,
        Equipe1 = Code(_equipe1), EquipeB = Code(_equipeB), Jeunes = Code(_jeunes), Style = Code(_style), StyleB = Code(_styleB),
        Libelles = Code(_libelles),
        EffectifQuotidien = _effectif.Checked, ConditionPct = _condition.Checked, EffectifToutes = _effectifToutes.Checked,
        DivisionFrequence = Code(_divisionFrequence), AgeSemaines = Code(_ageSemaines),
        PrepaChaine = _prepa.Checked, PrepaDebut = _prepaDebut.Iso,
        PrepaSemaines = "6", PrepaGarde = _prepaGarde.Checked,
        Vue = Code(_vue), Moteur = Code(_moteur), Gardiens = Code(_gardiens),
        CalculAuto = _calculAuto.Checked, Rythme = Code(_rythme), Jour = Code(_jour), Attente = int.Parse(Code(_attente)),
        CalculDiscret = _discret.Checked,
        ColonneNote = _colonneNote.Checked, ColonnePotentiel = _colonnePotentiel.Checked, ColonneRang = _colonneRang.Checked,
        AjoutAuto = _ajoutAuto.Checked, Couleurs = _couleurs.Checked, Terrain = _terrain.Checked,
        TerrainNote = _terrainNote.Checked, TerrainRang = _terrainRang.Checked, Remplacants = _remplacants.Checked,
        RemplacantsNote = _remplacantsNote.Checked, RemplacantsRang = _remplacantsRang.Checked, Console = _console.Checked,
        Apercu = _apercu.Checked, ApercuNote = _apercuNote.Checked, ApercuPotentiel = _apercuPotentiel.Checked, ApercuRang = _apercuRang.Checked,
        Fiche = _fiche.Checked, FicheNote = _ficheNote.Checked, FichePotentiel = _fichePotentiel.Checked, FicheRang = _ficheRang.Checked,
        F9 = _f9.Checked, F11 = _f11.Checked,
        Vacances = _vacActif.Checked,
        VacancesOffres = Code(_vacOffres), VacancesListe = _vacListe.Checked, VacancesTactique = _vacTactique.Checked,
        VacancesSelection = _vacSelection.Checked,
        TouchesVacances = _vacMod.Select((m, i) => Code(m) == VacancesTouches.Aucune ? VacancesTouches.Aucune : Code(m) + "+" + Code(_vacTouche[i])).ToArray(),
    };

    private void MontrerPalette(Palette p)
    {
        for (int i = 0; i < 18; i++) for (int j = 0; j < 4; j++) _bandes[i, j].Text = p.Bandes[i][j];
        for (int i = 0; i < 8; i++) _gen[i].Valeur = p.Gen[i];
        for (int i = 0; i < 7; i++) { _naMin[i].Text = p.Na[i][0]; _na[i].Valeur = p.Na[i][1]; }
        for (int i = 0; i < 5; i++) _rgSeuil[i].Text = p.SeuilsRg[i];
        for (int i = 0; i < 6; i++) _rg[i].Valeur = p.CouleursRg[i];
        Repeindre();
    }

    private Palette CouleursSaisies() => new Palette
    {
        Bandes = Enumerable.Range(0, 18).Select(i => Enumerable.Range(0, 4).Select(j => _bandes[i, j].Text.Trim()).ToArray()).ToArray(),
        Gen = _gen.Select(x => x.Valeur).ToArray(),
        Na = Enumerable.Range(0, 7).Select(i => new[] { _naMin[i].Text.Trim(), _na[i].Valeur }).ToArray(),
        SeuilsRg = _rgSeuil.Select(x => x.Text.Trim()).ToArray(),
        CouleursRg = _rg.Select(x => x.Valeur).ToArray(),
    };

    private bool Modifie() => _lus != null && (Saisis().Empreinte() != _empreinteReglages || CouleursSaisies().Empreinte() != _empreintePalette || _calendrier.Modifie);

    private bool Abandonner() => !Modifie() || MessageBox.Show(this, T("Des changements ne sont pas appliqués. Les abandonner ?", "Some changes are not applied. Discard them?"),
        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    // Écrit seulement ce qui a changé à l'écran. Vrai : rien n'a été refusé
    internal bool Appliquer()
    {
        if (_lus == null) return false;
        var reglages = Saisis();
        var palette = CouleursSaisies();
        bool couleurs = palette.Empreinte() != _empreintePalette;
        if (couleurs && palette.Erreur() is string erreur)
        {
            Dire(erreur, true);
            Onglets.SelectedTab = _pageCouleurs;
            return false;
        }
        if (_prepa.Checked && !_prepaDebut.Valeur.HasValue)
        {
            Dire(T("Prépa chaînée : indiquez une date de début valable (JJ/MM/AAAA, par exemple 15/07/2026).", "Chained pre-season: enter a valid start date (DD/MM/YYYY, for example 15/07/2026)."), true);
            Onglets.SelectedIndex = 0;
            return false;
        }
        var prises = reglages.TouchesVacances.Where(x => x != VacancesTouches.Aucune).ToList();
        if (_vacActif.Checked && prises.Distinct().Count() != prises.Count)
        {
            Dire(T("Vacances : deux durées ont les mêmes touches.", "Holidays: two durations use the same keys."), true);
            Onglets.SelectedTab = Onglets.TabPages.Cast<TabPage>().First(x => x.Contains(_carteVacances));
            return false;
        }
        try
        {
            // Fichiers relus au moment d'écrire : une ligne changée entre-temps par le jeu ou à la main reste
            var colonnes = Fichier.Lire(Path.Combine(_config, Dossier.Colonnes));
            var notes = Fichier.Lire(Path.Combine(_config, Dossier.Notes), true);
            var avant = _lus.PourColonnes().Concat(_lus.PourNotes()).ToDictionary(x => x.Key, x => x.Value);
            var versColonnes = Reglages.Changes(reglages.PourColonnes(), avant, colonnes);
            var versNotes = Reglages.Changes(reglages.PourNotes(), avant, notes);
            var ecrits = new List<string>();
            if (couleurs)
            {
                Disque.Remplacer(Path.Combine(_config, Dossier.Couleurs), new System.Text.UTF8Encoding(false).GetBytes(palette.Json()));
                ecrits.Add(T("couleurs", "colours"));
            }
            if (versColonnes.Count > 0 && colonnes.Ecrire(versColonnes)) ecrits.Add(T("affichage et entraînement", "display and training"));
            if (versColonnes.TryGetValue("console_arriere", out var console) && Chargeur.AfficherConsole(_config, console != "1"))
                ecrits.Add(T("console BepInEx", "BepInEx console"));
            if (versNotes.Count > 0)
            {
                if (!notes.Existe) { Dire(T("Calcul et touches non enregistrés : lancez d'abord le jeu une fois avec le module.", "Calculation and keys not saved: first start the game once with the module."), true); return false; }
                if (notes.Ecrire(versNotes)) ecrits.Add(T("calcul et touches", "calculation and keys"));
            }
            if (_calendrier.Ecrire(_config)) ecrits.Add(T("calendrier", "calendar"));
            Charger(_config);
            Dire(ecrits.Count == 0 ? T("Rien à changer.", "Nothing to change.")
                 : T("Appliqué (", "Applied (") + string.Join(", ", ecrits) + T("). Un jeu ouvert en tient compte en quelques secondes.", "). A running game picks it up within a few seconds."), false);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Dire(T("Écriture impossible : ", "Cannot write: ") + e.Message, true);
            return false;
        }
    }

    private void Recommander()
    {
        var r = Saisis();
        r.Origine();
        Montrer(r);
        Dire(T("Valeurs recommandées affichées (entraînement et couleurs inchangés) : « Appliquer » pour les enregistrer.", "Recommended values shown (training and colours unchanged): \"Apply\" to save them."), false);
    }

    private void Rafraichir()
    {
        if (_lus == null) return;
        try
        {
            var notes = Fichier.Lire(Path.Combine(_config, Dossier.Notes), true);
            _etat.Text = string.Join("\r\n", Etat.Decrire(_config, Saisis(), notes));
            var equipes = Etat.Equipes(_config);
            _equipes.Text = equipes.Length == 0 ? "Rien encore." : equipes;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _etat.Text = e.Message; }
        Repeindre();
    }

    private void Choisir()
    {
        if (!Abandonner()) return;
        using (var d = new OpenFileDialog
        {
            Title = T("Choisissez fm.exe (dossier du jeu) ou ", "Choose fm.exe (game folder) or ") + Dossier.Colonnes,
            Filter = T("Jeu ou réglages", "Game or settings") + "|fm.exe;" + Dossier.Colonnes + "|" + T("Tous les fichiers", "All files") + "|*.*",
        })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var config = Dossier.DepuisChoix(d.FileName);
            if (config.Length == 0) { Dire(T("Pas de réglages du module ici (BepInEx\\config) : lancez le jeu une fois avec le module.", "No module settings here (BepInEx\\config): start the game once with the module."), true); return; }
            _retenir?.Invoke(config);
            Charger(config);
        }
    }

    private void Ouvrir(string chemin)
    {
        try { if (chemin.Length > 0) Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true }); }
        catch (Exception e) { Dire(T("Ouverture impossible : ", "Cannot open: ") + e.Message, true); }
    }

    private void Dire(string texte, bool probleme)
    {
        _probleme = probleme;
        _message.Text = texte;
        ColorerMessage();
        _bulles.SetToolTip(_message, texte);
    }

    private void ColorerMessage() => _message.ForeColor = _probleme ? Theme.Erreur : Theme.Reussite;

    // Prépa chaînée cochée : les trois programmes (pack d'AlexJeuVideal ou créés par la personne) sont-ils dans le dossier des programmes du jeu ?
    private void PrepaFichiers()
    {
        var absents = _prepa.Checked ? CalendarPhases.MissingPrepa(ProgrammeExiste) : new List<string>();
        _prepaAbsent.Text = absents.Count == 0 ? "" :
            T("Introuvable dans le dossier des programmes du jeu (Documents\\Sports Interactive\\Football Manager 27\\schedules, ou le même chemin sous votre dossier utilisateur si Windows bloque Documents) : ", "Not found in the game's schedules folder (Documents\\Sports Interactive\\Football Manager 27\\schedules, or the same path under your user folder if Windows blocks Documents): ")
            + string.Join("  ;  ", absents)
            + T(". Sans ces fichiers la prépa chaînée ne peut pas s'appliquer : copiez ceux du pack, ou créez dans le jeu des programmes de ces noms.", ". Without these files the chained pre-season cannot apply: copy the pack's files, or create schedules with these names in the game.");
        _prepaAbsent.ForeColor = Theme.Erreur;
        _prepaAbsent.Visible = absents.Count > 0;
    }

    private void Griser()
    {
        if (_chargement) return;
        PrepaFichiers();
        bool e = _entrainement.Checked;
        _equipe1.Enabled = _equipeB.Enabled = _jeunes.Enabled = _style.Enabled = _styleB.Enabled = _reposer.Enabled = _prepa.Enabled = e;
        _prepaDebut.Enabled = _prepaGarde.Enabled = e && _prepa.Checked;
        _rythme.Enabled = _jour.Enabled = _attente.Enabled = _calculAuto.Checked;
        _divisionFrequence.Enabled = _ageSemaines.Enabled = _effectifToutes.Enabled = _effectif.Checked;
        _apercuNote.Enabled = _apercuPotentiel.Enabled = _apercuRang.Enabled = _apercu.Checked;
        _terrainNote.Enabled = _terrainRang.Enabled = _terrain.Checked;
        _remplacantsNote.Enabled = _remplacantsRang.Enabled = _remplacants.Checked;
        _ficheNote.Enabled = _fichePotentiel.Enabled = _ficheRang.Enabled = _fiche.Checked;
        bool notes = Code(_vue) != "off";
        _colonneNote.Enabled = _colonnePotentiel.Enabled = _colonneRang.Enabled = _couleurs.Enabled = _apercu.Enabled = _fiche.Enabled = notes;
        _terrain.Enabled = _remplacants.Enabled = notes;
        if (!notes) _terrainNote.Enabled = _terrainRang.Enabled = _remplacantsNote.Enabled = _remplacantsRang.Enabled = false;
        if (!notes) _apercuNote.Enabled = _apercuPotentiel.Enabled = _apercuRang.Enabled = _ficheNote.Enabled = _fichePotentiel.Enabled = _ficheRang.Enabled = false;
    }

    // « Appliquer » reste toujours cliquable ; le message disparaît dès qu'on retouche un réglage
    private void Brancher(Control racine)
    {
        foreach (Control c in racine.Controls)
        {
            if (c is ChampRecherche) continue;
            if (c is CheckBox b) b.CheckedChanged += (s, e) => Touche();
            else if (c is ComboBox l) l.SelectedIndexChanged += (s, e) => Touche();
            else if (c is TextBox t && !t.ReadOnly) t.TextChanged += (s, e) => { Touche(); Repeindre(); };
            Brancher(c);
        }
    }

    private void Touche()
    {
        if (!_chargement && _message.Text.Length > 0) _message.Text = "";
        if (!_chargement) MajChangements();
    }

    // ---- Changements en attente et recherche -----------------------------------------------------

    private int NombreChangements()
    {
        if (_lus == null) return 0;
        var avant = _lus.PourColonnes().Concat(_lus.PourNotes()).ToDictionary(x => x.Key, x => x.Value);
        var apres = Saisis();
        int n = apres.PourColonnes().Concat(apres.PourNotes()).Count(x => !avant.TryGetValue(x.Key, out var v) || v != x.Value);
        if (CouleursSaisies().Empreinte() != _empreintePalette) n++;
        if (_calendrier.Modifie) n++;
        return n == 0 && Modifie() ? 1 : n;
    }

    private void MajChangements()
    {
        if (_lus == null) { _changements.Definir(T("Dossier du jeu à choisir", "Game folder to choose"), Theme.Erreur); return; }
        int n = NombreChangements();
        if (n == 0) _changements.Definir(T("Tout est appliqué", "Everything is applied"), Theme.Reussite);
        else _changements.Definir(n == 1 ? T("1 changement à appliquer", "1 change to apply") : n + T(" changements à appliquer", " changes to apply"), Theme.Avert);
    }

    private static IEnumerable<Control> Descendants(Control c)
    {
        foreach (Control enfant in c.Controls)
        {
            yield return enfant;
            foreach (var x in Descendants(enfant)) yield return x;
        }
    }

    // Réglages dont le texte contient la recherche (sans tenir compte des accents ni de la casse) : surlignés, comptés par page
    private void Chercher(bool aller)
    {
        foreach (var c in _trouves)
        {
            if (c is TexteTheme t) t.Surligne = false; else if (c is CaseTheme k) k.Surligne = false;
            c.Invalidate();
        }
        _trouves.Clear();
        var requete = Cherche.Plier(_recherche.Texte.Trim());
        var parPage = new int[Onglets.TabCount];
        Control premier = null;
        if (requete.Length > 0)
            for (int i = 0; i < Onglets.TabCount; i++)
                foreach (var c in Descendants(Onglets.TabPages[i]))
                {
                    Control trouve = null;
                    if (c is LienPlus lien) { if (Cherche.Plier(lien.Detail.Text).Contains(requete)) { lien.Basculer(true); trouve = lien.Detail; } }
                    else if (c is TexteTheme t && !"detail".Equals(t.Tag)) { if (Cherche.Plier(t.Text).Contains(requete)) { t.Surligne = true; trouve = t; } }
                    else if (c is CaseTheme k && Cherche.Plier(k.Text).Contains(requete)) { k.Surligne = true; trouve = k; }
                    if (trouve == null) continue;
                    if (trouve is TexteTheme d) d.Surligne = true;
                    _trouves.Add(trouve);
                    trouve.Invalidate();
                    parPage[i]++;
                    if (i == Onglets.SelectedIndex && premier == null) premier = trouve;
                }
        _nav.Resultats(requete.Length > 0 ? parPage : null);
        if (!aller || requete.Length == 0) return;
        if (parPage[Onglets.SelectedIndex] == 0)
        {
            int cible = Array.FindIndex(parPage, n => n > 0);
            if (cible < 0) return;
            Onglets.SelectedIndex = cible;
            premier = _trouves.FirstOrDefault(c => Descendants(Onglets.TabPages[cible]).Contains(c));
        }
        if (premier == null) return;
        for (Control p = premier.Parent; p != null; p = p.Parent)
            if (p is ScrollableControl defile && defile.AutoScroll) { defile.ScrollControlIntoView(premier); break; }
    }

    private void Repeindre() { _apercuNa.Invalidate(); _apercuGen.Invalidate(); _apercuRg.Invalidate(); }

    // ---- Petits éléments ------------------------------------------------------------------------

    private Pastille Nouvelle()
    {
        var p = new Pastille(QuickColors);
        p.Changee += () => { Touche(); Repeindre(); };
        return p;
    }

    private static readonly string[] QuickColors =
        { "#00B600", "#00DA00", "#00FF00", "#DADA00", "#FFFF00", "#EF6C00", "#C62828", "#FFFFFF", "#A6A6A6", "#1565C0", "#6A1B9A", "#000000" };

    private static void Bandeau(Graphics g, Control zone, IEnumerable<string[]> cases)
    {
        var liste = cases.ToArray();
        if (liste.Length == 0) return;
        int largeur = zone.Width / liste.Length, ecart = Echelle.E(4);
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            for (int i = 0; i < liste.Length; i++)
            {
                var rectangle = new Rectangle(i * largeur, 0, largeur - ecart, zone.Height - 1);
                var couleur = Palette.Couleur(liste[i][1]);
                var fond = couleur == null ? Color.Gray : ColorTranslator.FromHtml(couleur);
                g.FillRectangle(Brushes.Black, rectangle);   // le jeu est sombre : texte coloré sur fond foncé
                using (var pinceau = new SolidBrush(fond)) g.DrawString(liste[i][0], zone.Font, pinceau, rectangle, format);
            }
    }

    private static string CodeProgramme(string code) => ProgrammesJeunes.Select(x => x).FirstOrDefault(x => x[0] == code)?[1] ?? code;

    private static CheckBox Case(string texte) => new CaseTheme { Text = texte, AutoSize = true, Margin = Echelle.Marge(3, 3, 12, 3) };

    private static ComboBox Liste(string[][] choix)
    {
        var c = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(300) };
        foreach (var x in choix) c.Items.Add(new Element(x[0], x[1]));
        c.SelectedIndex = 0;
        return c;
    }

    private static ComboBox Courte(string[][] choix)
    {
        var c = Liste(choix);
        c.Width = Echelle.E(130);
        return c;
    }

    private static void Choisir(ComboBox c, string code)
    {
        for (int i = 0; i < c.Items.Count; i++)
            if (((Element)c.Items[i]).Code == code) { c.SelectedIndex = i; return; }
        c.SelectedIndex = 0;
    }

    private static string Code(ComboBox c) => ((Element)c.SelectedItem).Code;

    private static TextBox Saisie() => new TextBox { Width = Echelle.E(62), TextAlign = HorizontalAlignment.Center };

    // Zone de texte lisible seule, dans un cadre arrondi
    private static Control Hote(TextBox t)
    {
        t.Tag = "sans-bord";
        var h = new Encadre { Width = Echelle.E(640), Height = t.Height + Echelle.E(16), Padding = Echelle.Marge(12, 8, 12, 8), Margin = Echelle.Marge(0, 2, 0, 6) };
        h.Controls.Add(t);
        return h;
    }

    private static TextBox Texte(int hauteur) => new TextBox
    { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Width = Echelle.E(620), Height = Echelle.E(hauteur), BackColor = SystemColors.Window };

    private static Label Etiquette(string texte, int largeur) => new TexteTheme { Text = texte, Width = Echelle.E(largeur), Height = Echelle.E(22), TextAlign = ContentAlignment.MiddleLeft };

    private static string Majuscule(string t) => char.ToUpper(t[0]) + t.Substring(1);

    private sealed class Element
    {
        internal readonly string Code;
        private readonly string _libelle;
        internal Element(string code, string libelle) { Code = code; _libelle = libelle; }
        public override string ToString() => _libelle;
    }

    private sealed class Apercu : Panel
    {
        internal Apercu() { Width = Echelle.E(600); Height = Echelle.E(34); Margin = Echelle.Marge(3, 10, 3, 3); DoubleBuffered = true; }
    }
}

// Dimensions écrites pour une échelle de 100 % (96 points par pouce), converties pour l'écran. Les polices,
// données en points, suivent d'elles-mêmes
internal static class Echelle
{
    private static readonly float Facteur = Lire();

    private static float Lire()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
    }

    internal static int E(int valeur) => (int)Math.Round(valeur * Facteur);
    internal static Size Taille(int largeur, int hauteur) => new Size(E(largeur), E(hauteur));
    internal static Padding Marge(int gauche, int haut, int droite, int bas) => new Padding(E(gauche), E(haut), E(droite), E(bas));
}

// Une couleur : bouton qui ouvre le sélecteur de Windows, et son code hexadécimal modifiable
internal sealed class Pastille : FlowLayoutPanel
{
    private readonly Button _bouton = new Button { Width = Echelle.E(56), Height = Echelle.E(23), FlatStyle = FlatStyle.Flat };
    private readonly TextBox _code = new TextBox { Width = Echelle.E(76), MaxLength = 7, CharacterCasing = CharacterCasing.Upper };
    internal event Action Changee;

    internal Pastille(string[] rapides)
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = false; Margin = new Padding(0);
        Controls.Add(_bouton);
        Controls.Add(_code);
        _code.TextChanged += (s, e) => { Peindre(); Changee?.Invoke(); };
        _bouton.Click += (s, e) =>
        {
            using (var d = new ColorDialog { FullOpen = true, AnyColor = true })
            {
                if (rapides != null)   // couleurs proposées d'avance dans les cases personnalisées (ordre bleu-vert-rouge)
                    d.CustomColors = rapides.Select(c => ColorTranslator.ToOle(ColorTranslator.FromHtml(c))).ToArray();
                if (Palette.Couleur(_code.Text) is string actuelle) d.Color = ColorTranslator.FromHtml(actuelle);
                if (d.ShowDialog(FindForm()) == DialogResult.OK) Valeur = "#" + d.Color.R.ToString("X2") + d.Color.G.ToString("X2") + d.Color.B.ToString("X2");
            }
        };
    }

    internal string Valeur
    {
        get => _code.Text.Trim();
        set => _code.Text = value;
    }

    internal void Peindre()
    {
        var couleur = Palette.Couleur(_code.Text);
        _bouton.BackColor = couleur == null ? (Theme.Sombre ? Theme.Bouton : SystemColors.Control) : ColorTranslator.FromHtml(couleur);
        _bouton.ForeColor = Theme.Sombre ? Theme.Texte : SystemColors.ControlText;
        _bouton.FlatAppearance.BorderColor = Theme.Sombre ? Theme.Bordure : SystemColors.ControlDarkDark;
        _bouton.Text = couleur == null ? "?" : "";
    }
}
