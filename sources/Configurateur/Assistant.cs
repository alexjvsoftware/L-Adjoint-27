// Assistant du premier lancement (v254) : trois questions, puis les réglages de départ sont posés dans la fenêtre.
// Rien n'est enregistré avant « Appliquer ». Montré une seule fois (mémoire de la fenêtre), et seulement sur une
// installation neuve : un fichier de réglages qui porte déjà un choix d'entraînement ou de libellés n'est pas neuf.
// v255 : liste « Langue / Language » en haut : changer de langue refait la fenêtre dans cette langue et rouvre l'assistant,
// réponses déjà choisies reprises.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal static class Assistant
{
    internal sealed class Reponses
    {
        internal bool SemiPro, EquipeB = true, JeuAnglais, Entrainement = true;
        internal bool JeuChoisi;   // v255 : langue du jeu choisie à la main (sinon elle suit la langue de la fenêtre)
    }

    // Ce que les réponses posent : programme de l'équipe 1, de l'équipe 2, titres des colonnes, entraînement automatique
    internal static (string Equipe1, string EquipeB, string Libelles, bool Entrainement) Choix(Reponses r)
    {
        var equipe = r.SemiPro ? "semipro" : "matches";
        return (equipe, r.EquipeB ? equipe : "off", r.JeuAnglais ? "en" : "fr", r.Entrainement);
    }

    // Installation neuve : aucun réglage d'entraînement ni de libellés n'a encore été écrit
    internal static bool Neuve(string texteColonnes)
    {
        foreach (var brut in (texteColonnes ?? "").Split('\n'))
        {
            var l = brut.Trim();
            if (l.StartsWith("phase10_", StringComparison.OrdinalIgnoreCase) || l.StartsWith("libelles=", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    internal static bool Neuve(string config, Func<string, string> lire)
    {
        try { return Neuve(lire(Path.Combine(config ?? "", Dossier.Colonnes))); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
    }

    private sealed class Option
    {
        internal readonly bool Valeur; private readonly string _texte;
        internal Option(bool valeur, string texte) { Valeur = valeur; _texte = texte; }
        public override string ToString() => _texte;
    }

    private static ListeTheme Liste(params Option[] options)
    {
        var c = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(300), Margin = Echelle.Marge(0, 2, 0, 10) };
        c.Items.AddRange(options);
        c.SelectedIndex = 0;
        return c;
    }

    private static TexteTheme Question(string texte) =>
        new TexteTheme { Text = texte, AutoSize = true, Font = Theme.Police(10.5f, true), Margin = Echelle.Marge(0, 6, 0, 2) };

    // null : « Passer ». langue non nulle (v255) : la fenêtre est voulue dans cette langue ; les réponses rendues servent
    // de départ à l'assistant rouvert
    internal static Reponses Demander(IWin32Window parent, Reponses depart, out string langue)
    {
        using (var f = Construire(out var lire, depart, out var voulue))
        {
            var resultat = f.ShowDialog(parent);
            langue = resultat == DialogResult.Retry ? voulue() : null;
            return resultat == DialogResult.OK || langue != null ? lire() : null;
        }
    }

    // Construite à part pour être essayée et capturée hors jeu
    internal static Form Construire(out Func<Reponses> lire) => Construire(out lire, null, out _);

    internal static Form Construire(out Func<Reponses> lire, Reponses depart, out Func<string> langue)
    {
        var f = new Form { Text = T("Bienvenue dans L'Adjoint 27", "Welcome to L'Adjoint 27"), StartPosition = FormStartPosition.CenterParent,
                              FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                              AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Font = SystemFonts.MessageBoxFont, Icon = Marque.Icone() };
        var corps = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = Echelle.Marge(24, 18, 24, 12) };
        int large = Echelle.E(460);
        // v255 : la langue de la fenêtre se choisit avant de lire les questions
        var langues = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(140), Margin = Echelle.Marge(0, 0, 0, 0) };
        langues.Items.AddRange(new object[] { "Français", "English" });
        langues.SelectedIndex = Anglais ? 1 : 0;
        string voulue = null;
        langues.SelectedIndexChanged += (s, e) =>
        {
            var code = langues.SelectedIndex == 1 ? "en" : "fr";
            if (code == (Anglais ? "en" : "fr")) return;
            voulue = code;
            f.DialogResult = DialogResult.Retry;   // ferme la boîte ouverte par ShowDialog
        };
        langue = () => voulue;
        var ligneLangue = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = Echelle.Marge(0, 0, 0, 8) };
        ligneLangue.Controls.Add(new TexteTheme { Text = "Langue / Language", Tag = "discret", AutoSize = true, Margin = Echelle.Marge(0, 4, 8, 0) });
        ligneLangue.Controls.Add(langues);
        corps.Controls.Add(ligneLangue);
        corps.Controls.Add(new TexteTheme { Text = T("Trois questions pour bien démarrer", "Three questions to get started"), Tag = "titre", AutoSize = true, Font = Theme.Police(14f, true), Margin = Echelle.Marge(0, 0, 0, 4) });
        corps.Controls.Add(new TexteTheme { Text = T("Les réglages seront préparés d'après vos réponses. Vous pourrez tout changer ensuite, et rien n'est enregistré avant « Appliquer ».",
                                                     "Your settings will be prepared from your answers. You can change everything afterwards, and nothing is saved before \"Apply\"."),
                                            Tag = "discret", AutoSize = true, MaximumSize = new Size(large, 0), Margin = Echelle.Marge(0, 0, 0, 10) });
        var club = Liste(new Option(false, T("Professionnel", "Professional")),
                         new Option(true, T("Semi-professionnel", "Semi-professional")));
        var equipeB = Liste(new Option(true, T("Oui, une équipe B ou réserve", "Yes, a B or reserve team")),
                            new Option(false, T("Non", "No")));
        var jeu = Liste(new Option(false, T("Français (colonnes NA, GEN, RG)", "French (columns NA, GEN, RG)")),
                        new Option(true, T("Anglais (colonnes CUR, OVR, RNK)", "English (columns CUR, OVR, RNK)")));
        jeu.SelectedIndex = Anglais ? 1 : 0;
        var entrainement = new CaseTheme { Text = T("Activer l'entraînement automatique", "Turn on automatic training"), Checked = true, AutoSize = true, Margin = Echelle.Marge(0, 8, 0, 0) };
        bool jeuChoisi = false;
        if (depart != null)   // v255 : assistant rouvert dans l'autre langue
        {
            club.SelectedIndex = depart.SemiPro ? 1 : 0; equipeB.SelectedIndex = depart.EquipeB ? 0 : 1; entrainement.Checked = depart.Entrainement;
            if (depart.JeuChoisi) { jeu.SelectedIndex = depart.JeuAnglais ? 1 : 0; jeuChoisi = true; }
        }
        jeu.SelectedIndexChanged += (s, e) => jeuChoisi = true;
        corps.Controls.Add(Question(T("1. Votre club est…", "1. Your club is…")));
        corps.Controls.Add(club);
        corps.Controls.Add(Question(T("2. A-t-il une deuxième équipe ?", "2. Does it have a second team?")));
        corps.Controls.Add(equipeB);
        corps.Controls.Add(Question(T("3. Dans quelle langue jouez-vous à FM ?", "3. Which language do you play FM in?")));
        corps.Controls.Add(jeu);
        corps.Controls.Add(entrainement);
        corps.Controls.Add(new TexteTheme { Text = T("Le module préparera chaque semaine d'entraînement de vos équipes à votre place.", "The module will set up each training week of your teams for you."),
                                            Tag = "discret", AutoSize = true, MaximumSize = new Size(large, 0), Margin = Echelle.Marge(22, 0, 0, 6) });
        // v254c : deux personnes ne savaient pas quoi faire après les réglages (Discord, 24/12)
        corps.Controls.Add(Question(T("Et ensuite ?", "What next?")));
        corps.Controls.Add(new TexteTheme { Text = T("1. Cliquez sur « Appliquer » dans la fenêtre de réglages.\r\n2. Lancez Football Manager et chargez votre partie.\r\n3. C'est tout : le premier calcul des notes démarre seul (le plus long, sa progression s'affiche ici, page « Notes »). Ouvrez ensuite une liste de joueurs : les colonnes de notes y sont.",
                                                     "1. Click \"Apply\" in the settings window.\r\n2. Start Football Manager and load your save.\r\n3. That's all: the first rating calculation starts on its own (the longest one; its progress shows here, \"Ratings\" page). Then open a player list: the rating columns are there."),
                                            AutoSize = true, MaximumSize = new Size(large, 0), Margin = Echelle.Marge(0, 0, 0, 6) });
        var bas = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, MinimumSize = new Size(large, 0), Margin = Echelle.Marge(0, 10, 0, 0) };
        var ok = new BoutonTheme { Text = T("Préparer mes réglages", "Prepare my settings"), AutoSize = true, Principal = true, DialogResult = DialogResult.OK };
        var passer = new BoutonTheme { Text = T("Passer", "Skip"), AutoSize = true, DialogResult = DialogResult.Cancel };
        bas.Controls.AddRange(new Control[] { ok, passer });
        corps.Controls.Add(bas);
        f.Controls.Add(corps);
        f.AcceptButton = ok; f.CancelButton = passer;
        Theme.Habiller(f);
        lire = () => new Reponses
        {
            SemiPro = ((Option)club.SelectedItem).Valeur, EquipeB = ((Option)equipeB.SelectedItem).Valeur,
            JeuAnglais = ((Option)jeu.SelectedItem).Valeur, Entrainement = entrainement.Checked, JeuChoisi = jeuChoisi,
        };
        f.Tag = new ComboBox[] { club, equipeB, jeu };
        return f;
    }
}
