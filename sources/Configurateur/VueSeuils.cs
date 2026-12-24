// v254d : onglet « Seuils RG » (décisions du 24/12/2026) :
//  - seuils du championnat de l'équipe 1 : la NA qu'il faut, poste par poste, pour chaque lettre S à D. Même règle que le
//    module (Shared/RgPostes.cs), sur le même fichier (fm27_mt_jeu.tsv) et avec les mêmes centiles (fm27_notes_display.json) ;
//  - niveau de l'équipe 1 par poste (venu de l'onglet Notes, VueNiveau.cs) ;
//  - joueurs du club placés à un autre poste (fm27_carrieres/<carrière>.postes.txt, Shared/PostesChoisis.cs), choisis dans
//    la liste que le module écrit à chaque calcul complet (fm27_suivi/<carrière>/joueurs_club.tsv, Note/Suivi.cs).
// Seul le fichier des postes choisis est écrit, à « Appliquer ». Essayé hors jeu par Tests/Essais.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal static class LectureSeuils
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal sealed class Ligne
    {
        internal string Code = "";
        internal int Joueurs, Niveau;              // joueurs comparés ; RgPostes.AtPosition à AtDivision
        internal int?[] Notes = new int?[5];       // note minimale pour S, A, B, C, D (null : personne à comparer)
    }

    internal sealed class Releve
    {
        internal string Probleme = "", DateCalcul = "";
        internal readonly List<Ligne> Lignes = new List<Ligne>();
    }

    // Centiles des lettres (fichier des couleurs) : invalides, ceux d'origine, comme dans le module
    internal static int[] Centiles(Palette p)
    {
        var v = new int[5];
        for (int i = 0; i < 5; i++)
        {
            if (p?.SeuilsRg == null || p.SeuilsRg.Length < 5 || !int.TryParse(p.SeuilsRg[i], NumberStyles.Integer, Inv, out v[i])
                || v[i] < 0 || v[i] > 100 || (i > 0 && v[i] > v[i - 1])) return (int[])RgPostes.DefaultThresholds.Clone();
        }
        return v;
    }

    // NA (sur 20) d'une note : la note vaut NA × 5 (à 0,1 près, la NA gardant ses décimales)
    internal static string Na(int? note) => note is int n ? (n / 5.0).ToString("0.0", Culture) : "—";

    internal static string Compare(Ligne l)
    {
        switch (l.Niveau)
        {
            case RgPostes.AtPosition: return T("ce poste", "this position");
            case RgPostes.AtNeighbour:
                switch (RgPostes.Neighbour(l.Code))
                {
                    case "COTE_AVANT": return T("MO (D/G) + M (D/G)", "AM (R/L) + M (R/L)");
                    case "COTE_ARRIERE": return T("AL + D (D/G)", "WB + D (R/L)");
                    default: return T("MO (C) + M (C) + MD", "AM (C) + M (C) + DM");
                }
            case RgPostes.AtCorridor: return T("tous les côtés", "all wide positions");
            default: return T("tout le championnat", "whole league");
        }
    }

    internal static Releve Calculer(string effectifJson, IEnumerable<string> table, string carriereEnCours, int[] centiles)
    {
        var r = new Releve();
        var carriere = LectureNiveau.Champ(effectifJson, "Career");
        string complet = LectureNiveau.Champ(effectifJson, "FullGameDate"), relu = LectureNiveau.Champ(effectifJson, "LastSquadDate");
        r.DateCalcul = string.CompareOrdinal(relu, complet) > 0 ? relu : complet;
        var premiere = LectureNiveau.PremiereEquipe(effectifJson);
        if (premiere.Length == 0) { r.Probleme = T("Pas encore de calcul complet des notes : il donne les seuils de votre championnat.", "No full rating calculation yet: it gives your league's thresholds."); return r; }
        if (carriereEnCours.Length > 0 && carriere.Length > 0 && carriereEnCours != carriere)
        { r.Probleme = T("Le dernier calcul des notes vient d'une autre carrière : lancez-en un dans celle-ci.", "The last rating calculation comes from another career: run one in this career."); return r; }
        var pools = new RgPostes.Pools();
        var championnats = new Dictionary<string, int>(StringComparer.Ordinal);
        bool entete = false;
        foreach (var brut in table ?? Enumerable.Empty<string>())
        {
            var l = (brut ?? "").TrimEnd('\r');
            if (!entete) { if (l != LectureNiveau.EnteteTable) { r.Probleme = T("Fichier des notes d'un autre format.", "Ratings file in another format."); return r; } entete = true; continue; }
            var c = l.Split('\t');
            if (c.Length < 16 || !int.TryParse(c[3], NumberStyles.Integer, Inv, out var note)) continue;
            var pool = RgPostes.Pool(c[9], c[12], c[11]);
            pools.Add(pool, c[5], note);
            if (c[10] == premiere) { championnats.TryGetValue(pool, out var n); championnats[pool] = n + 1; }
        }
        if (championnats.Count == 0) { r.Probleme = T("Aucun joueur de l'équipe 1 dans le dernier calcul.", "No first-team player in the last calculation."); return r; }
        // Championnat de l'équipe 1 : celui de la plupart de ses joueurs
        var ligue = championnats.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
        foreach (var code in LectureNiveau.Ordre)
        {
            var effectif = pools.For(ligue, code, out var niveau);
            r.Lignes.Add(new Ligne { Code = code, Joueurs = effectif[101], Niveau = niveau, Notes = RgPostes.MinimumNotes(effectif, centiles) });
        }
        return r;
    }

    private static DateTime _table, _effectif, _couleurs;
    private static string _carriere;
    private static Releve _dernier;

    internal static Releve Lire(string config, string carriereEnCours)
    {
        try
        {
            string t = Path.Combine(config ?? "", LectureNiveau.Table), e = Path.Combine(config ?? "", LectureNiveau.Effectif), p = Path.Combine(config ?? "", Dossier.Couleurs);
            if (!File.Exists(t) || !File.Exists(e)) return new Releve { Probleme = T("Pas encore de calcul complet des notes : il donne les seuils de votre championnat.", "No full rating calculation yet: it gives your league's thresholds.") };
            DateTime qt = File.GetLastWriteTimeUtc(t), qe = File.GetLastWriteTimeUtc(e), qp = File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue;
            if (_dernier != null && qt == _table && qe == _effectif && qp == _couleurs && _carriere == carriereEnCours) return _dernier;
            _table = qt; _effectif = qe; _couleurs = qp; _carriere = carriereEnCours;
            return _dernier = Calculer(File.ReadAllText(e), File.ReadLines(t), carriereEnCours ?? "", Centiles(Palette.Lire(p, out _)));
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return _dernier ?? new Releve { Probleme = T("Fichier des notes occupé : nouvel essai dans un instant.", "Ratings file busy: trying again shortly.") };
        }
    }
}

// Seuils du championnat : une ligne par poste
internal sealed class TableauSeuils : Control
{
    private LectureSeuils.Releve _releve;
    private string _signature = "";

    internal TableauSeuils()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Theme.Police(9f);
        Margin = Echelle.Marge(0, 4, 0, 4);
        Height = 0;
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (Parent == null) return;
        Parent.SizeChanged += (s, a) => Largeur();
        Largeur();
    }

    private void Largeur()
    {
        if (Parent == null) return;
        int w = (Parent.MaximumSize.Width > 0 ? Parent.MaximumSize.Width : Parent.ClientSize.Width) - Parent.Padding.Horizontal;
        if (w > 0 && w != Width) Width = w;
    }

    internal int Lignes => _releve?.Lignes.Count ?? 0;

    internal void Montrer(LectureSeuils.Releve r)
    {
        var sig = r == null ? "" : string.Join("\n", r.Lignes.Select(l => l.Code + l.Joueurs + l.Niveau + string.Join(",", l.Notes))) + Langue.Anglais;
        if (sig == _signature) return;
        _signature = sig;
        _releve = r;
        int n = Lignes;
        Height = n == 0 ? 0 : Echelle.E(28) + n * Echelle.E(28);
        Visible = n > 0;
        Invalidate();
    }

    internal string[] Cellules(int n)
    {
        var l = _releve.Lignes[n];
        var c = new List<string> { LectureNiveau.Nom(l.Code), LectureSeuils.Compare(l), l.Joueurs.ToString(CultureInfo.InvariantCulture) };
        c.AddRange(l.Notes.Select(LectureSeuils.Na));
        return c.ToArray();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Carte);
        if (_releve == null || _releve.Lignes.Count == 0) return;
        int h = Echelle.E(28), w = Width;
        // poste 18 %, comparé à 28 %, joueurs 10 %, puis S, A, B, C, D (8,8 % chacune)
        var x = new List<int> { 0, (int)(w * .18), (int)(w * .46), (int)(w * .56) };
        for (int i = 1; i <= 5; i++) x.Add((int)(w * (.56 + .088 * i)));
        x[x.Count - 1] = w;
        var entetes = new[] { T("POSTE", "POSITION"), T("COMPARÉ À", "COMPARED WITH"), T("JOUEURS", "PLAYERS"), "S", "A", "B", "C", "D" };
        const TextFormatFlags Drapeaux = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using (var petite = Theme.Police(8f, true))
            for (int i = 0; i < entetes.Length; i++)
                TextRenderer.DrawText(g, entetes[i], petite, new Rectangle(x[i] + Echelle.E(4), 0, x[i + 1] - x[i] - Echelle.E(8), h), Theme.Discret, Drapeaux);
        using (var trait = new Pen(Theme.Trait))
        using (var gras = Theme.Police(9f, true))
            for (int n = 0; n < _releve.Lignes.Count; n++)
            {
                int y = h + n * h;
                g.DrawLine(trait, 0, y, w, y);
                var c = Cellules(n);
                for (int i = 0; i < c.Length; i++)
                    TextRenderer.DrawText(g, c[i], i == 0 || i == 3 ? gras : Font, new Rectangle(x[i] + Echelle.E(4), y, x[i + 1] - x[i] - Echelle.E(8), h),
                        i == 1 || i == 2 ? Theme.Discret : Theme.Texte, Drapeaux);
            }
    }
}

// Joueurs du club placés à un autre poste que leur meilleur poste
internal sealed class ChoixPostes
{
    internal const string Fichier = "joueurs_club.tsv";
    private static readonly string[] Colonnes = { "uid", "nom", "equipe", "age", "gardien", "poste", "na10", "na10_postes", "maitrise_postes" };
    internal const int Naturel = 18;   // maîtrise d'un poste naturel, comme le RG (RgEngine.Family)

    internal sealed class Joueur
    {
        internal string Uid = "", Nom = "", Equipe = "", Poste = "";
        internal int Age, Na10;
        internal bool Gardien;
        internal int[] Na10Postes, Maitrise;   // une case par poste de RgPostes.FieldPositions
        public override string ToString() => Nom + " — " + Equipe + " — " + LectureNiveau.Nom(Poste) + T(", NA ", ", CUR ") + LectureSuivi.Na(Na10.ToString(CultureInfo.InvariantCulture));
        internal int Na(string poste) { int i = Array.IndexOf(RgPostes.FieldPositions, poste); return Na10Postes != null && i >= 0 && i < Na10Postes.Length ? Na10Postes[i] : 0; }
        internal bool HorsPoste(string poste) { int i = Array.IndexOf(RgPostes.FieldPositions, poste); return Maitrise == null || i < 0 || i >= Maitrise.Length || Maitrise[i] < Naturel; }
    }

    private sealed class Element
    {
        internal readonly string Code;
        private readonly string _libelle;
        internal Element(string code, string libelle) { Code = code; _libelle = libelle; }
        public override string ToString() => _libelle;
    }

    internal readonly CheckBox Note = new CaseTheme { Text = T("Recalculer aussi la note, la NA et le POT au poste choisi", "Also recalculate the rating, CUR and POT at the chosen position"), AutoSize = true, Checked = true, Margin = Echelle.Marge(3, 3, 12, 3) };
    internal readonly ComboBox Liste = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(420) };
    internal readonly ComboBox Poste = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(250) };
    internal readonly Button Placer = new BoutonTheme { Text = T("Placer à ce poste", "Place at this position"), AutoSize = true };
    internal readonly TexteTheme Etat = new TexteTheme { Text = "", Tag = "discret", AutoSize = true, Margin = Echelle.Marge(0, 2, 0, 4) };
    internal readonly FlowLayoutPanel Choisis = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Echelle.Marge(0, 4, 0, 4) };

    private PostesChoisis _choix = new PostesChoisis();
    private string _charge = "", _carriere = "", _config = "";
    private List<Joueur> _joueurs = new List<Joueur>();
    private DateTime _lu = DateTime.MinValue;

    internal ChoixPostes()
    {
        Liste.SelectedIndexChanged += (s, e) => Postes();
        Placer.Click += (s, e) => PlacerChoisi();
    }

    internal IReadOnlyList<Joueur> Joueurs => _joueurs;
    internal string Carriere => _carriere;

    // Joueurs de champ du club, dans l'ordre du fichier (par équipe, puis NA) ; null : absent ou d'un autre format
    internal static List<Joueur> LireJoueurs(string chemin)
    {
        var r = LectureSuivi.Lire(chemin);
        if (r == null || Colonnes.Any(c => !r.Colonnes.ContainsKey(c))) return null;
        int[] Valeurs(string t)
        {
            if (string.IsNullOrEmpty(t)) return null;
            var p = t.Split(',');
            if (p.Length != RgPostes.FieldPositions.Length) return null;
            var v = new int[p.Length];
            for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return null;
            return v;
        }
        var liste = new List<Joueur>();
        foreach (var l in r.Lignes)
        {
            var j = new Joueur { Uid = r.Val(l, "uid"), Nom = r.Val(l, "nom"), Equipe = r.Val(l, "equipe"), Poste = r.Val(l, "poste"), Gardien = r.Val(l, "gardien") == "1",
                                 Na10Postes = Valeurs(r.Val(l, "na10_postes")), Maitrise = Valeurs(r.Val(l, "maitrise_postes")) };
            int.TryParse(r.Val(l, "age"), NumberStyles.Integer, CultureInfo.InvariantCulture, out j.Age);
            int.TryParse(r.Val(l, "na10"), NumberStyles.Integer, CultureInfo.InvariantCulture, out j.Na10);
            if (!PostesChoisis.IsUid(j.Uid)) continue;
            liste.Add(j);
        }
        return liste;
    }

    private string CheminJoueurs => _carriere.Length == 0 ? "" : Path.Combine(_config, LectureSuivi.Dossier, LectureSuivi.Cle(_carriere), Fichier);

    internal void Charger(string config, string carriere)
    {
        _config = config ?? "";
        _carriere = (carriere ?? "").Trim();
        _choix = _carriere.Length == 0 ? new PostesChoisis() : PostesChoisis.Read(_config, _carriere);
        _charge = _choix.Empreinte();
        Note.Checked = _choix.Note;
        LireListe();
        Montrer();
    }

    // Changements non appliqués, repris par une fenêtre neuve (autre langue)
    internal void Reprendre(PostesChoisis p)
    {
        if (p == null || _carriere.Length == 0) return;
        _choix = p;
        Note.Checked = p.Note;
        Montrer();
    }

    internal bool Modifie => _carriere.Length > 0 && Saisi().Empreinte() != _charge;

    internal PostesChoisis Saisi() { _choix.Note = Note.Checked; return _choix; }

    // Vrai : le fichier a changé
    internal bool Ecrire(string config)
    {
        if (!Modifie) return false;
        var chemin = PostesChoisis.PathFor(config, _carriere);
        if (chemin.Length == 0) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(chemin));
        Disque.Remplacer(chemin, new UTF8Encoding(false).GetBytes(Saisi().Text(_carriere)));
        _charge = _choix.Empreinte();
        return true;
    }

    // Toutes les 2 s : nouvelle liste du club (calcul complet fini pendant que la fenêtre est ouverte)
    internal void Maj()
    {
        var chemin = CheminJoueurs;
        var quand = chemin.Length > 0 && File.Exists(chemin) ? File.GetLastWriteTimeUtc(chemin) : DateTime.MinValue;
        if (quand == _lu) return;
        LireListe();
        Montrer();
    }

    private void LireListe()
    {
        var chemin = CheminJoueurs;
        _lu = chemin.Length > 0 && File.Exists(chemin) ? File.GetLastWriteTimeUtc(chemin) : DateTime.MinValue;
        _joueurs = (chemin.Length == 0 ? null : LireJoueurs(chemin)) ?? new List<Joueur>();
        var garde = (Liste.SelectedItem as Joueur)?.Uid;
        Liste.Items.Clear();
        foreach (var j in _joueurs.Where(x => !x.Gardien && x.Na10Postes != null)) Liste.Items.Add(j);   // pas d'échange gardien / joueur de champ
        int i = Liste.Items.Cast<Joueur>().ToList().FindIndex(x => x.Uid == garde);
        if (Liste.Items.Count > 0) Liste.SelectedIndex = Math.Max(0, i);
        Postes();
    }

    // Postes de champ du joueur choisi, avec sa NA à chacun ; marque « hors poste » quand il n'y est pas naturel
    private void Postes()
    {
        Poste.Items.Clear();
        if (!(Liste.SelectedItem is Joueur j)) { Poste.Enabled = Placer.Enabled = false; return; }
        foreach (var code in LectureNiveau.Ordre.Where(PostesChoisis.IsField))
            Poste.Items.Add(new Element(code, LectureNiveau.Nom(code) + T(" — NA ", " — CUR ") + LectureSuivi.Na(j.Na(code).ToString(CultureInfo.InvariantCulture))
                                              + (code == j.Poste ? T(" (meilleur poste)", " (best position)") : j.HorsPoste(code) ? T(" (hors poste)", " (out of position)") : "")));
        var voulu = _choix.Joueurs.TryGetValue(j.Uid, out var p) ? p : j.Poste;
        int k = Poste.Items.Cast<Element>().ToList().FindIndex(x => x.Code == voulu);
        Poste.SelectedIndex = Math.Max(0, k);
        Poste.Enabled = Placer.Enabled = _carriere.Length > 0;
    }

    internal void PlacerChoisi()
    {
        if (!(Liste.SelectedItem is Joueur j) || !(Poste.SelectedItem is Element e)) return;
        if (e.Code == j.Poste) _choix.Joueurs.Remove(j.Uid);   // son meilleur poste : plus rien à changer
        else if (_choix.Joueurs.ContainsKey(j.Uid) || _choix.Joueurs.Count < PostesChoisis.MaxPlayers) _choix.Joueurs[j.Uid] = e.Code;
        Montrer();
    }

    internal void Retirer(string uid)
    {
        _choix.Joueurs.Remove(uid);
        Montrer();
    }

    // Une ligne par joueur placé (texte aussi pour les essais)
    internal List<(string Uid, string Texte)> Lignes()
    {
        var parUid = _joueurs.ToDictionary(x => x.Uid, StringComparer.Ordinal);
        var lignes = new List<(string, string)>();
        foreach (var c in _choix.Joueurs)
        {
            if (parUid.TryGetValue(c.Key, out var j) && j.Poste == c.Value)   // devenu son meilleur poste depuis le choix
                lignes.Add((c.Key, j.Nom + " (" + j.Equipe + ") : " + LectureNiveau.Nom(c.Value)
                                   + T(" : c'est maintenant son meilleur poste, le réglage est sans effet.", ": it is now his best position, the setting has no effect.")));
            else if (j != null)
                lignes.Add((c.Key, j.Nom + " (" + j.Equipe + ") : " + LectureNiveau.Nom(j.Poste) + T(" NA ", " CUR ") + LectureSuivi.Na(j.Na10.ToString(CultureInfo.InvariantCulture))
                                   + " → " + LectureNiveau.Nom(c.Value) + T(" NA ", " CUR ") + LectureSuivi.Na(j.Na(c.Value).ToString(CultureInfo.InvariantCulture))
                                   + (j.HorsPoste(c.Value) ? T(" · hors poste", " · out of position") : "")));
            else
                lignes.Add((c.Key, T("Joueur n° ", "Player no. ") + c.Key + " → " + LectureNiveau.Nom(c.Value)
                                   + T(" : plus dans la liste du club, réglage gardé sans effet (il reprend s'il revient).", ": no longer in the club list, setting kept without effect (it resumes if he returns).")));
        }
        return lignes.OrderBy(l => l.Item2, StringComparer.CurrentCulture).ToList();
    }

    private void Montrer()
    {
        if (_carriere.Length == 0)
            Etat.Text = T("Chargez une partie dans le jeu : les postes choisis sont propres à chaque carrière.", "Load a save in the game: chosen positions belong to each career.");
        else if (_joueurs.Count == 0)
            Etat.Text = T("La liste des joueurs du club arrive avec le premier calcul complet des notes de cette version (F9 ou automatique).", "The club player list comes with this version's first full rating calculation (F9 or automatic).");
        else
            Etat.Text = T("Joueurs de champ du club (équipe 1, équipe B, moins de 18 à 23 ans), au dernier calcul complet.", "Club outfield players (first team, B team, under-18 to under-23), at the last full calculation.");
        Liste.Enabled = _joueurs.Count > 0 && _carriere.Length > 0;
        Note.Enabled = _carriere.Length > 0;
        Choisis.SuspendLayout();
        foreach (Control c in Choisis.Controls.Cast<Control>().ToList()) { Choisis.Controls.Remove(c); c.Dispose(); }
        var lignes = Lignes();
        if (lignes.Count == 0)
            Choisis.Controls.Add(new TexteTheme { Text = T("Aucun joueur placé à un autre poste : chacun est classé à son meilleur poste.", "No player placed at another position: each one is ranked at his best position."), Tag = "note", AutoSize = true, Margin = Echelle.Marge(0, 2, 0, 2) });
        foreach (var (uid, texte) in lignes)
        {
            var rangee = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            rangee.Controls.Add(new TexteTheme { Text = texte, Tag = "texte", AutoSize = true, Margin = Echelle.Marge(0, 3, 8, 3) });
            var retirer = new LienAction { Text = T("Retirer", "Remove"), Margin = Echelle.Marge(0, 3, 0, 3) };
            var u = uid;
            retirer.Click += (s, e) => Retirer(u);
            rangee.Controls.Add(retirer);
            Choisis.Controls.Add(rangee);
        }
        Choisis.ResumeLayout(true);
        Theme.Habiller(Choisis);
    }
}
