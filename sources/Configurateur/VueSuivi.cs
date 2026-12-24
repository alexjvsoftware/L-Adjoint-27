// v252 : onglet « Suivi » : montre les rapports que le module écrit à chaque calcul complet
// (BepInEx\config\fm27_suivi\<carrière>\ : arrivees.tsv, postes.tsv, force.tsv, progression.tsv ; voir Note/Suivi.cs).
// v253 : la fenêtre ne montre plus que FORCE (onglet « Force des équipes ») ; les autres rapports restent lisibles ici
// Lecture seule : rien n'est écrit ici. Essayé hors jeu par Tests/Essais.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal static class LectureSuivi
{
    internal const string Dossier = "fm27_suivi", Schema = "# suivi-v1";
    internal static readonly string[] Rapports = { "arrivees.tsv", "postes.tsv", "force.tsv", "progression.tsv" };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Même nom de dossier que le module (« 1234567890/123 » -> « 1234567890_123 »)
    internal static string Cle(string carriere) =>
        new string((carriere ?? "").Trim().Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());

    // Carrières suivies, la plus récemment mise à jour d'abord ; celle que le module voit en ce moment en tête si elle est suivie
    internal static List<string> Carrieres(string config, string enCours = null)
    {
        var racine = Path.Combine(config ?? "", Dossier);
        if (!Directory.Exists(racine)) return new List<string>();
        var liste = Directory.GetDirectories(racine).Where(d => Rapports.Any(r => File.Exists(Path.Combine(d, r))))
            .OrderByDescending(d => Rapports.Select(r => Path.Combine(d, r)).Where(File.Exists).Max(File.GetLastWriteTimeUtc))
            .Select(Path.GetFileName).ToList();
        var cle = Cle(enCours);
        if (cle.Length > 0 && liste.Remove(cle)) liste.Insert(0, cle);
        return liste;
    }

    // Carrière vue par le module (fm27_carriere.txt), "" sinon
    internal static string CarriereEnCours(string config)
    {
        try
        {
            var f = Path.Combine(config ?? "", "fm27_carriere.txt");
            if (File.Exists(f))
                foreach (var l in File.ReadAllLines(f, Encoding.UTF8))
                    if (l.StartsWith("carriere=", StringComparison.Ordinal)) return l.Substring(9).Trim();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return "";
    }

    // v253 : nom lisible d'une carrière : son club (équipe première, tirée de force.tsv) et la saison du dernier calcul
    // (« Newport County — 2026/27 ») ; « Carrière <dossier> » si le rapport manque
    internal static string NomCarriere(string config, string cle)
    {
        var r = Lire(Path.Combine(config ?? "", Dossier, cle ?? "", "force.tsv"));
        var club = r?.Lignes.Where(l => r.Val(l, "club") == "1").Select(l => r.Val(l, "equipe")).Where(e => e.Length > 0)
            .OrderBy(e => e.Length).ThenBy(e => e, StringComparer.Ordinal).FirstOrDefault();
        if (string.IsNullOrEmpty(club)) return T("Carrière ", "Career ") + cle;
        if (r.Date is DateTime d)
        {
            int debut = d.Month >= 7 ? d.Year : d.Year - 1;
            club += " — " + debut + "/" + ((debut + 1) % 100).ToString("00", Inv);
        }
        return club;
    }

    internal sealed class Rapport
    {
        internal DateTime? Date;
        internal Dictionary<string, int> Colonnes = new Dictionary<string, int>(StringComparer.Ordinal);
        internal List<string[]> Lignes = new List<string[]>();
        internal string Val(string[] l, string colonne) => Colonnes.TryGetValue(colonne, out var i) && i < l.Length ? l[i] : "";
    }

    // null : absent ou d'un autre format
    internal static Rapport Lire(string chemin)
    {
        if (!File.Exists(chemin)) return null;
        string[] lignes;
        try { lignes = File.ReadAllLines(chemin, Encoding.UTF8); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        if (lignes.Length < 2 || !lignes[0].StartsWith(Schema + "\t", StringComparison.Ordinal)) return null;
        var r = new Rapport();
        var d = lignes[0].Split('\t').FirstOrDefault(x => x.StartsWith("date=", StringComparison.Ordinal));
        if (d != null && DateTime.TryParseExact(d.Substring(5), "yyyy-MM-dd", Inv, DateTimeStyles.None, out var date)) r.Date = date;
        var entete = lignes[1].Split('\t');
        for (int i = 0; i < entete.Length; i++) r.Colonnes[entete[i]] = i;
        r.Lignes = lignes.Skip(2).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
        return r;
    }

    // Dixièmes sur 20 -> « 12,3 » ; vide si illisible
    internal static string Na(string dixiemes) =>
        int.TryParse(dixiemes, NumberStyles.Integer, Inv, out var v) ? (v / 10.0).ToString("0.0", Culture) : "";

    // Gain en dixièmes -> « +1,2 », « −0,4 », « 0,0 »
    internal static string Gain(string dixiemes)
    {
        if (!int.TryParse(dixiemes, NumberStyles.Integer, Inv, out var v)) return "";
        var t = (Math.Abs(v) / 10.0).ToString("0.0", Culture);
        return v > 0 ? "+" + t : v < 0 ? "−" + t : t;
    }

    internal static string Poste(string code)
    {
        switch (code)
        {
            case "GK": return T("Gardien", "Goalkeeper");
            case "CB": return T("Défenseur central", "Centre-back");
            case "FB": return T("Latéral", "Full-back");
            case "WB": return T("Piston", "Wing-back");
            case "DM": return T("Milieu défensif", "Defensive midfielder");
            case "CM": return T("Milieu central", "Central midfielder");
            case "AM": return T("Milieu offensif", "Attacking midfielder");
            case "WM": return T("Milieu de côté", "Wide midfielder");
            case "WG": return T("Ailier", "Winger");
            case "ST": return T("Attaquant", "Striker");
            default: return code ?? "";
        }
    }

    internal static string Date(string iso) =>
        DateTime.TryParseExact(iso, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy", Inv) : "";

    // Tableau prêt à montrer. Genre d'une ligne : "club" (son équipe) ; genre d'une cellule : "avance", "retard", "fort"
    internal sealed class Table
    {
        internal string[] Colonnes;
        internal List<string[]> Lignes = new List<string[]>();
        internal List<string[]> Genres = new List<string[]>();
        internal List<string> GenreLigne = new List<string>();
        internal void Ajouter(string[] cellules, string[] genres = null, string ligne = null)
        {
            Lignes.Add(cellules);
            Genres.Add(genres ?? new string[cellules.Length]);
            GenreLigne.Add(ligne);
        }
    }

    internal static Table Arrivees(Rapport r)
    {
        var t = new Table { Colonnes = new[] { T("Arrivé le", "Arrived"), T("Joueur", "Player"), T("Équipe", "Team"), T("Âge", "Age"), "NA", "POT", T("Poste", "Position"), "" } };
        if (r == null) return t;
        foreach (var l in r.Lignes)
        {
            bool promo = r.Val(l, "promotion") == "1";
            t.Ajouter(new[] { Date(r.Val(l, "date")), r.Val(l, "nom"), r.Val(l, "equipe"), r.Val(l, "age"), Na(r.Val(l, "na10")), Na(r.Val(l, "pot10")),
                              Poste(r.Val(l, "poste")), promo ? T("promotion de jeunes", "youth intake") : "" },
                      new[] { null, null, null, null, null, "fort", null, promo ? "avance" : null });
        }
        return t;
    }

    internal static Table Postes(Rapport r)
    {
        var t = new Table { Colonnes = new[] { T("Joueur", "Player"), T("Équipe", "Team"), T("Âge", "Age"), T("Poste actuel", "Current position"), "NA",
                                               T("Meilleur poste", "Best position"), T("NA là", "NA there"), T("Gain", "Gain"), T("Maîtrise", "Familiarity") } };
        if (r == null) return t;
        foreach (var l in r.Lignes)
            t.Ajouter(new[] { r.Val(l, "nom"), r.Val(l, "equipe"), r.Val(l, "age"), Poste(r.Val(l, "poste")), Na(r.Val(l, "na10")), Poste(r.Val(l, "meilleur")),
                              Na(r.Val(l, "na10_meilleur")), Gain(r.Val(l, "gain10")), r.Val(l, "maitrise") + "/20" },
                      new[] { null, null, null, null, null, "fort", "fort", "avance", null });
        return t;
    }

    internal static List<string> Championnats(Rapport r) =>
        r == null ? new List<string>() : r.Lignes.Select(l => r.Val(l, "championnat")).Where(c => c.Length > 0).Distinct().ToList();

    // Un championnat porte le nom d'une équipe du club qui y joue
    internal static string Championnat(string equipe) => T("Championnat de ", "League of ") + equipe;

    internal static Table Force(Rapport r, string championnat)
    {
        var t = new Table { Colonnes = new[] { T("Rang", "Rank"), T("Équipe", "Team"), T("Meilleur onze", "Best XI"), T("Remplaçants", "Second XI"),
                                               T("Âge du onze", "XI age"), T("Places tenues", "Places filled") } };
        if (r == null) return t;
        foreach (var l in r.Lignes.Where(l => r.Val(l, "championnat") == championnat))
        {
            bool club = r.Val(l, "club") == "1";
            t.Ajouter(new[] { r.Val(l, "rang") + " / " + r.Val(l, "equipes"), r.Val(l, "equipe"), Decimal(r.Val(l, "onze"), "0.00"), Decimal(r.Val(l, "profondeur"), "0.00"),
                              Decimal(r.Val(l, "age"), "0.0"), r.Val(l, "places") + "/11" },
                      new[] { club ? "fort" : null, club ? "fort" : null, "fort", null, null, r.Val(l, "places") == "11" ? null : "retard" }, club ? "club" : null);
        }
        return t;
    }

    private static string Decimal(string s, string format) =>
        double.TryParse(s, NumberStyles.Float, Inv, out var v) ? v.ToString(format, Culture) : "";

    internal static readonly string[] Periodes = { "mois", "trimestre", "saison", "arrivee" };

    internal static string Periode(string p)
    {
        switch (p)
        {
            case "mois": return T("Sur un mois", "Over one month");
            case "trimestre": return T("Sur trois mois", "Over three months");
            case "saison": return T("Depuis le début de la saison", "Since the start of the season");
            default: return T("Depuis son arrivée (ou le début du suivi)", "Since arriving (or since tracking began)");
        }
    }

    // Plus gros gain d'abord ; sans comparaison possible : en bas
    internal static Table Progression(Rapport r, string periode)
    {
        var t = new Table { Colonnes = new[] { T("Joueur", "Player"), T("Équipe", "Team"), T("Âge", "Age"), "NA", "POT", "Minutes",
                                               T("Depuis le", "Since"), T("Gain", "Gain"), T("Comparé", "Compared") } };
        if (r == null) return t;
        int Cle(string[] l) => int.TryParse(r.Val(l, "gain10"), NumberStyles.Integer, Inv, out var g) ? g : int.MinValue;
        foreach (var l in r.Lignes.Where(l => r.Val(l, "periode") == periode).OrderByDescending(Cle))
        {
            var tendance = r.Val(l, "tendance");
            string texte = tendance == "+" ? T("en avance", "ahead") : tendance == "-" ? T("en retard", "behind") : tendance == "=" ? T("normale", "normal") : "";
            string genre = tendance == "+" ? "avance" : tendance == "-" ? "retard" : null;
            t.Ajouter(new[] { r.Val(l, "nom"), r.Val(l, "equipe"), r.Val(l, "age"), Na(r.Val(l, "na10")), Na(r.Val(l, "pot10")), r.Val(l, "minutes"),
                              Date(r.Val(l, "depuis")), Gain(r.Val(l, "gain10")), texte },
                      new[] { null, null, null, null, null, null, null, genre, genre });
        }
        return t;
    }
}

// ---- Liste dessinée --------------------------------------------------------------------------------------------

internal sealed class ListeSuivi : ListView
{
    private LectureSuivi.Table _table;

    internal ListeSuivi()
    {
        View = View.Details;
        OwnerDraw = true;
        DoubleBuffered = true;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        SmallImageList = new ImageList { ImageSize = new Size(1, Echelle.E(28)) };
        Dock = DockStyle.Fill;
    }

    internal void Montrer(LectureSuivi.Table table, string vide)
    {
        _table = table;
        BeginUpdate();
        Items.Clear();
        Columns.Clear();
        foreach (var c in table.Colonnes) Columns.Add(c);
        if (table.Lignes.Count == 0)
        {
            var item = new ListViewItem(vide) { Tag = "vide" };
            for (int i = 1; i < table.Colonnes.Length; i++) item.SubItems.Add("");
            Items.Add(item);
        }
        for (int i = 0; i < table.Lignes.Count; i++)
        {
            var item = new ListViewItem(table.Lignes[i][0]) { Tag = i };
            for (int c = 1; c < table.Lignes[i].Length; c++) item.SubItems.Add(table.Lignes[i][c]);
            Items.Add(item);
        }
        Ajuster();
        EndUpdate();
    }

    private bool _ajuste;

    internal void Ajuster()
    {
        if (Columns.Count == 0 || _ajuste) return;
        _ajuste = true;
        try { Largeurs(); }
        finally { _ajuste = false; }
    }

    private void Largeurs()
    {
        bool vide = Items.Count == 1 && "vide".Equals(Items[0].Tag);
        var w = new int[Columns.Count];
        for (int c = 0; c < Columns.Count; c++)
        {
            int m = TextRenderer.MeasureText(Columns[c].Text.ToUpper(Culture), Theme.Police(7.5f, true)).Width;
            if (!vide)
                foreach (ListViewItem item in Items)
                    if (c < item.SubItems.Count) m = Math.Max(m, TextRenderer.MeasureText(item.SubItems[c].Text, Theme.Police(9f, true)).Width);
            w[c] = Math.Min(Echelle.E(240), m + Echelle.E(20));
        }
        // La dernière colonne prend la place qui reste : pas de bande vide à droite des titres. La place est comptée
        // comme si la barre de défilement verticale était là : les largeurs ne dépendent pas d'elle, sinon la barre
        // horizontale apparaît puis disparaît et les largeurs se recalculent sans fin.
        int reste = Width - SystemInformation.VerticalScrollBarWidth - Echelle.E(4) - w.Take(w.Length - 1).Sum();
        if (reste > w[w.Length - 1]) w[w.Length - 1] = reste;
        for (int c = 0; c < Columns.Count; c++) if (Columns[c].Width != w[c]) Columns[c].Width = w[c];
    }

    private int _largeur = -1;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width == _largeur) return;   // seule la largeur de la liste compte, pas l'apparition d'une barre
        _largeur = Width;
        Ajuster();
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        var g = e.Graphics;
        using (var b = new SolidBrush(Theme.Fond)) g.FillRectangle(b, e.Bounds);
        using (var p = new Pen(Theme.Trait)) g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        TextRenderer.DrawText(g, e.Header.Text.ToUpper(Culture), Theme.Police(7.5f, true), new Rectangle(e.Bounds.X + Echelle.E(10), e.Bounds.Y, e.Bounds.Width - Echelle.E(12), e.Bounds.Height),
            Theme.Discret, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        var g = e.Graphics;
        var r = e.Bounds;
        int i = e.Item.Tag is int n ? n : -1;
        bool club = i >= 0 && _table != null && _table.GenreLigne[i] == "club";
        var fond = e.Item.Selected ? Color.FromArgb(Theme.Sombre ? 70 : 34, Theme.Accent) : club ? Color.FromArgb(Theme.Sombre ? 45 : 22, Theme.Accent) : Theme.Champ;
        using (var b = new SolidBrush(fond)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.Trait)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
        if (club && e.ColumnIndex == 0) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X, r.Y, Echelle.E(3), r.Height - 1);
        var genre = i >= 0 && _table != null && e.ColumnIndex < _table.Genres[i].Length ? _table.Genres[i][e.ColumnIndex] : null;
        var couleur = i < 0 ? Theme.Discret : genre == "avance" ? Theme.Reussite : genre == "retard" ? Theme.Erreur : Theme.Texte;
        var police = genre == "fort" || genre == "avance" || genre == "retard" || (club && e.ColumnIndex == 1) ? Theme.Police(9f, true) : Theme.Police(9f);
        TextRenderer.DrawText(g, e.SubItem.Text, police, new Rectangle(r.X + Echelle.E(10), r.Y, r.Width - Echelle.E(12), r.Height), couleur,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

// ---- Onglet ----------------------------------------------------------------------------------------------------

internal sealed class VueSuivi
{
    // Une carrière dans la liste : son dossier, et un nom lisible (« Newport County — 2026/27 »)
    private sealed class Choix
    {
        internal readonly string Cle, Libelle;
        internal Choix(string cle, string libelle) { Cle = cle; Libelle = libelle; }
        public override string ToString() => Libelle;
    }

    private string _config = "";
    private readonly TexteTheme _entete = new TexteTheme { AutoSize = true, Tag = "note", Margin = Echelle.Marge(0, 0, 0, 6) };
    private readonly ComboBox _carriere = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(300) };
    private readonly ComboBox _championnat = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(320) };
    private readonly ListeSuivi _force = new ListeSuivi();
    private LectureSuivi.Rapport _rForce;
    private List<string> _championnats = new List<string>();
    private bool _remplit;

    // v253 : seule FORCE est montrée. Arrivées, POSTE+ et PROG restent écrits par le module (fichiers .tsv du
    // dossier fm27_suivi) pour l'analyse ; leurs fonctions de lecture (LectureSuivi) sont gardées et essayées.
    internal TabPage Page()
    {
        _championnat.SelectedIndexChanged += (s, e) => { if (!_remplit) MontrerForce(); };
        _carriere.SelectedIndexChanged += (s, e) => { if (!_remplit) Lire(); };

        var haut = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = Echelle.Marge(14, 12, 14, 4) };
        var ligne = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        ligne.Controls.Add(new TexteTheme { Text = T("Carrière", "Career"), AutoSize = true, Tag = "note", Anchor = AnchorStyles.Left, Margin = Echelle.Marge(0, 6, 8, 0) });
        ligne.Controls.Add(_carriere);
        var actualiser = new BoutonTheme { Text = T("Actualiser", "Refresh"), AutoSize = true, Margin = Echelle.Marge(10, 0, 0, 0) };
        actualiser.Click += (s, e) => Charger(_config);
        ligne.Controls.Add(actualiser);
        haut.Controls.Add(ligne);
        haut.Controls.Add(_entete);
        haut.Controls.Add(new TexteTheme
        {
            Text = T("Les équipes de votre championnat classées par la note moyenne de leur meilleur onze (4-3-3, chaque joueur à la place où il vaut le plus). Remplaçants : le onze fait avec les joueurs restants. Votre club est surligné.",
                     "The teams of your league ranked by the average rating of their best XI (4-3-3, each player where he is worth most). Second XI: the XI made from the remaining players. Your club is highlighted."),
            AutoSize = true, Tag = "note", MaximumSize = new Size(Echelle.E(900), 0), Margin = Echelle.Marge(0, 0, 0, 6)
        });
        haut.Controls.Add(_championnat);
        var corps = new Panel { Dock = DockStyle.Fill, Padding = Echelle.Marge(14, 4, 14, 8) };
        corps.Controls.Add(_force);
        var page = new TabPage(T("Force des équipes", "Team strength")) { UseVisualStyleBackColor = true, Padding = Echelle.Marge(6, 0, 6, 6) };
        page.Controls.Add(corps);
        page.Controls.Add(haut);
        return page;
    }

    internal void Charger(string config)
    {
        _config = config ?? "";
        var garde = (_carriere.SelectedItem as Choix)?.Cle;
        var liste = LectureSuivi.Carrieres(_config, LectureSuivi.CarriereEnCours(_config));
        _remplit = true;
        _carriere.Items.Clear();
        foreach (var c in liste) _carriere.Items.Add(new Choix(c, LectureSuivi.NomCarriere(_config, c)));
        _carriere.SelectedIndex = liste.Count == 0 ? -1 : Math.Max(0, garde == null ? 0 : liste.IndexOf(garde));
        _carriere.Enabled = liste.Count > 1;
        _remplit = false;
        Lire();
    }

    private void Lire()
    {
        var cle = (_carriere.SelectedItem as Choix)?.Cle;
        var dossier = cle == null ? null : Path.Combine(_config, LectureSuivi.Dossier, cle);
        _rForce = dossier == null ? null : LectureSuivi.Lire(Path.Combine(dossier, "force.tsv"));
        var date = _rForce?.Date;
        _entete.Text = cle == null
            ? T("Rien encore. Le classement apparaît après le prochain calcul complet des notes (F9 ou automatique), puis se met à jour à chacun.",
                "Nothing yet. The ranking appears after the next full rating calculation (F9 or automatic), then updates at each one.")
            : T("Situation au ", "As of ") + (date == null ? "?" : date.Value.ToString(Anglais ? "d MMMM yyyy" : "d MMMM yyyy", Culture)) +
              T(" (date du jeu au dernier calcul complet).", " (game date at the last full calculation).");
        _remplit = true;
        var garde = _championnat.SelectedItem as string;
        _championnat.Items.Clear();
        _championnats = LectureSuivi.Championnats(_rForce);
        foreach (var c in _championnats) _championnat.Items.Add(LectureSuivi.Championnat(c));
        _championnat.SelectedIndex = _championnats.Count == 0 ? -1 : Math.Max(0, garde == null ? 0 : _championnat.Items.IndexOf(garde));
        _championnat.Visible = _championnats.Count > 1;
        _remplit = false;
        MontrerForce();
    }

    private void MontrerForce() =>
        _force.Montrer(LectureSuivi.Force(_rForce, _championnat.SelectedIndex < 0 ? "" : _championnats[_championnat.SelectedIndex]), T("Pas encore de classement.", "No ranking yet."));
}
