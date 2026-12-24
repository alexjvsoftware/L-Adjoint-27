// Calendrier des programmes (v240c, refait en v250). Tout est dessiné ici pour suivre le thème clair ou sombre :
//   - FriseSaison : la saison entière (juillet à juin), une ligne par équipe, chaque phase en bloc nommé, la date du jeu ;
//   - VueCalendrier : deux mois côte à côte pour l'équipe choisie ; on clique (ou on glisse) du premier au dernier jour,
//     les phases posées sont des barres nommées (un clic les ouvre), les jours ajoutés pour faire des semaines entières
//     sont hachurés ; au clavier : flèches, Entrée, Page préc./suiv., Origine (date du jeu), Échap ;
//   - ChoixEquipe : les trois équipes en boutons accolés ; ListePhases : la liste des phases, dessinée aussi.
// Une couleur par programme, la même partout. La prépa chaînée de l'équipe 1 (onglet Entraînement) est montrée hachurée,
// sauf sur les semaines où une phase l'emporte (le module fait de même).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

// Ce qui est dessiné : une phase sur ses semaines entières, ou des semaines de la prépa chaînée (Phase null)
internal sealed class BlocCalendrier
{
    internal DateTime Debut, Fin;   // un lundi, un dimanche
    internal string Equipe = "1", Mode = "", Style = "";
    internal CalendarPhase Phase;
    internal bool Auto => Phase == null;
}

internal static class Cal
{
    internal static readonly Color[] CouleursEquipes = { Color.FromArgb(70, 130, 230), Color.FromArgb(80, 180, 100), Color.FromArgb(235, 150, 50) };

    // Libellé long d'un programme (celui des listes de la fenêtre), donné par la fenêtre
    internal static Func<string, string> Libelle = m => m;

    private static Color C(int r, int v, int b) => Color.FromArgb(r, v, b);

    internal static readonly string[] Ordre = { "matches", "physical", "semipro", "semiprep", "prep1", "prep2", "prep36", "youth", "myyouth" };

    internal static Color Programme(string mode)
    {
        bool s = Theme.Sombre;
        switch (mode)
        {
            case "matches": return s ? C(96, 165, 250) : C(37, 99, 235);
            case "physical": return s ? C(251, 146, 60) : C(234, 88, 12);
            case "semipro": return s ? C(167, 139, 250) : C(124, 58, 237);
            case "semiprep": return s ? C(232, 121, 249) : C(192, 38, 211);
            case "prep1": return s ? C(134, 239, 172) : C(74, 222, 128);
            case "prep2": return s ? C(74, 222, 128) : C(22, 163, 74);
            case "prep36": return s ? C(34, 197, 94) : C(21, 128, 61);
            case "youth": return s ? C(45, 212, 191) : C(13, 148, 136);
            case "myyouth": return s ? C(103, 232, 249) : C(8, 145, 178);
            default: return s ? C(160, 160, 160) : C(120, 120, 120);
        }
    }

    internal static Color TexteSur(Color fond) => (0.299 * fond.R + 0.587 * fond.G + 0.114 * fond.B) / 255 > 0.6 ? C(20, 20, 24) : Color.White;

    internal static string Court(string mode)
    {
        switch (mode)
        {
            case "matches": return T("Match", "Match");
            case "physical": return T("Physique", "Physical");
            case "semipro": return T("Semi-pro", "Semi-pro");
            case "semiprep": return T("Semi-pro prépa", "Semi-pro pre-season");
            case "prep1": return T("Prépa S1", "Pre-season W1");
            case "prep2": return T("Prépa S2", "Pre-season W2");
            case "prep36": return T("Prépa S3-6", "Pre-season W3-6");
            case "youth": return T("Jeunes", "Youth");
            case "myyouth": return T("Mes jeunes", "My youth");
            default: return mode;
        }
    }

    internal static string CourtStyle(string style) => style == "fulldev" ? T("Prog. + victoire", "Prog. + winning") : style == "efficacite" ? T("Progression max", "Max progress") : "";   // v253b

    internal static string Etiquette(BlocCalendrier b) =>
        Court(b.Mode) + (b.Auto ? T(" · auto", " · auto") : string.IsNullOrEmpty(b.Style) ? "" : " · " + CourtStyle(b.Style));

    internal static string NomEquipe(string t) => t == "1" ? T("Équipe 1", "First team") : t == "2" ? T("Équipe 2", "Second team") : T("Jeunes", "Youth");

    // Semaines de lundi à dimanche touchées par ces dates (0 si aucune)
    internal static int Semaines(DateTime debut, DateTime fin) =>
        Math.Max(0, (CalendarPhases.LastMonday(fin) - CalendarPhases.FirstMonday(debut)).Days / 7 + 1);

    internal static string NSemaines(int n) => n + (n > 1 ? T(" semaines", " weeks") : T(" semaine", " week"));

    internal static string Majuscule(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], Culture) + s.Substring(1);

    internal static string Long(DateTime d) => Majuscule(d.ToString("dddd d MMMM yyyy", Culture));

    // « Du lundi 6 juillet au dimanche 2 août 2026 » ; en milieu de phrase : « du lundi… » (« from Monday… » en anglais)
    internal static string Plage(DateTime a, DateTime b, bool milieu = false) =>
        (milieu ? T("du ", "from ") : T("Du ", "From ")) + a.ToString(a.Year == b.Year ? "dddd d MMMM" : "dddd d MMMM yyyy", Culture) + T(" au ", " to ") + b.ToString("dddd d MMMM yyyy", Culture);

    // Les blocs : chaque phase sur ses semaines entières, puis la prépa chaînée sur les semaines qu'aucune phase de l'équipe 1 ne prend
    internal static List<BlocCalendrier> Blocs(IEnumerable<CalendarPhase> phases, DateTime? prepa)
    {
        var liste = phases.Select(p => new BlocCalendrier
        {
            Debut = CalendarPhases.FirstMonday(p.Start), Fin = CalendarPhases.LastMonday(p.End).AddDays(6),
            Equipe = p.Team, Mode = p.Mode, Style = p.Style ?? "", Phase = p,
        }).Where(b => b.Fin >= b.Debut).ToList();
        if (prepa.HasValue)
        {
            var lundi = CalendarPhases.FirstMonday(prepa.Value);
            BlocCalendrier courant = null;
            for (int i = 0; i < 6; i++)
            {
                var semaine = lundi.AddDays(7 * i);
                string mode = i == 0 ? "prep1" : i == 1 ? "prep2" : "prep36";
                if (liste.Any(b => !b.Auto && b.Equipe == "1" && b.Debut <= semaine && semaine <= b.Fin)) { courant = null; continue; }
                if (courant != null && courant.Mode == mode && courant.Fin.AddDays(1) == semaine) courant.Fin = semaine.AddDays(6);
                else { courant = new BlocCalendrier { Debut = semaine, Fin = semaine.AddDays(6), Equipe = "1", Mode = mode }; liste.Add(courant); }
            }
        }
        return liste;
    }

    internal static string Infobulle(BlocCalendrier b)
    {
        int n = (b.Fin - b.Debut).Days / 7 + 1;
        var t = Libelle(b.Mode) + (string.IsNullOrEmpty(b.Style) ? "" : " · " + CourtStyle(b.Style)) + "  —  " + NomEquipe(b.Equipe)
              + "\n" + Plage(b.Debut, b.Fin) + " · " + NSemaines(n);
        if (b.Auto) return t + "\n" + T("Prépa chaînée (onglet Entraînement), posée d'office", "Chained pre-season (Training tab), set automatically");
        if (b.Phase.Start.Date != b.Debut || b.Phase.End.Date != b.Fin)
            t += "\n" + T("Dates saisies : ", "Dates entered: ") + Calendrier.Jour(b.Phase.Start) + " → " + Calendrier.Jour(b.Phase.End)
               + T(" (le module prend les semaines entières)", " (the module uses whole weeks)");
        return t + "\n" + T("Cliquez pour la modifier", "Click to edit it");
    }

    // Rectangle aux coins arrondis du côté demandé seulement (une barre coupée par la fin d'une ligne reste droite de ce côté)
    internal static GraphicsPath Forme(Rectangle r, int rayon, bool rondGauche, bool rondDroite)
    {
        int d = Math.Max(1, Math.Min(rayon * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        if (rondGauche) p.AddArc(r.Left, r.Top, d, d, 180, 90); else p.AddLine(r.Left, r.Top, r.Left + 1, r.Top);
        if (rondDroite) { p.AddArc(r.Right - d, r.Top, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); }
        else { p.AddLine(r.Right, r.Top, r.Right, r.Bottom); }
        if (rondGauche) p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90); else p.AddLine(r.Left + 1, r.Bottom, r.Left, r.Bottom);
        p.CloseFigure();
        return p;
    }

    internal static Brush Hachures(Color c) =>
        new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(Theme.Sombre ? 150 : 170, c), Color.FromArgb(Theme.Sombre ? 45 : 55, c));

    // Une barre de phase : pleine (phase posée) ou hachurée (prépa d'office), son nom dedans si la place le permet
    internal static void Barre(Graphics g, Rectangle r, BlocCalendrier b, bool rondGauche, bool rondDroite, bool choisie, bool survol, Font police)
    {
        if (r.Width < 2 || r.Height < 2) return;
        var c = Programme(b.Mode);
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Forme(r, Echelle.E(5), rondGauche, rondDroite))
        {
            using (var fond = b.Auto ? Hachures(c) : new SolidBrush(c)) g.FillPath(fond, chemin);
            if (survol) using (var clair = new SolidBrush(Color.FromArgb(55, Color.White))) g.FillPath(clair, chemin);
            if (choisie) using (var trait = new Pen(Theme.Texte, Echelle.E(2))) g.DrawPath(trait, chemin);
        }
        g.SmoothingMode = mode;
        int marge = Echelle.E(6);
        if (r.Width > Echelle.E(26))
            TextRenderer.DrawText(g, Etiquette(b), police, new Rectangle(r.X + marge, r.Y, r.Width - 2 * marge, r.Height), b.Auto ? Theme.Texte : TexteSur(c),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    internal static void Chevron(Graphics g, Rectangle r, bool gauche, Color couleur)
    {
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, p = Echelle.E(4);
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var trait = new Pen(couleur, Echelle.E(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(trait, gauche
                ? new[] { new Point(cx + p / 2, cy - p), new Point(cx - p / 2, cy), new Point(cx + p / 2, cy + p) }
                : new[] { new Point(cx - p / 2, cy - p), new Point(cx + p / 2, cy), new Point(cx - p / 2, cy + p) });
        g.SmoothingMode = mode;
    }

    internal static void Rond(Graphics g, Rectangle r, Color couleur)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(couleur)) g.FillEllipse(b, r);
        g.SmoothingMode = mode;
    }

    // Prend toute la largeur intérieure de la carte qui le contient
    internal static void Etirer(Control c)
    {
        void Ajuster()
        {
            var p = c.Parent;
            if (p == null) return;
            int largeur = p.ClientSize.Width - p.Padding.Horizontal - c.Margin.Horizontal;
            if (largeur >= Echelle.E(320) && largeur != c.Width) c.Width = largeur;
        }
        c.ParentChanged += (s, e) => { if (c.Parent != null) { c.Parent.SizeChanged += (s2, e2) => Ajuster(); Ajuster(); } };
    }
}

// Infobulle aux couleurs du thème
internal sealed class Bulle : ToolTip
{
    private string _texte = "";
    private const TextFormatFlags Format = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix;

    internal Bulle()
    {
        OwnerDraw = true;
        UseAnimation = false;
        UseFading = false;
        Popup += (s, e) =>
        {
            var t = TextRenderer.MeasureText(_texte, Theme.Police(9f), new Size(int.MaxValue, int.MaxValue), Format);
            e.ToolTipSize = new Size(t.Width + Echelle.E(22), t.Height + Echelle.E(16));
        };
        Draw += (s, e) =>
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Carte)) g.FillRectangle(b, e.Bounds);
            using (var p = new Pen(Theme.Bordure)) g.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(g, e.ToolTipText, Theme.Police(9f),
                new Rectangle(Echelle.E(11), Echelle.E(8), e.Bounds.Width - Echelle.E(22), e.Bounds.Height - Echelle.E(16)), Theme.Texte, Format);
        };
    }

    internal void Montrer(Control c, string texte, Point p)
    {
        _texte = texte;
        Show(texte, c, p.X + Echelle.E(14), p.Y + Echelle.E(22), 30000);
    }

    internal void Cacher(Control c) { _texte = ""; Hide(c); }
}

// ---- Les deux mois ------------------------------------------------------------------------------------------------

internal sealed class VueCalendrier : Control
{
    internal static Color[] CouleursEquipes => Cal.CouleursEquipes;

    private DateTime _mois = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);   // mois de gauche
    private DateTime? _debut, _fin;
    private bool _attente;   // un premier jour est posé, la fin est attendue
    private bool _glisse;    // bouton tenu depuis le premier jour
    private DateTime _depart;
    private DateTime? _survolJour, _curseur;
    private int _survolFleche;
    private BlocCalendrier _survolBloc;
    private string _equipe = "1";
    private DateTime? _dateJeu;
    private CalendarPhase _choisie;
    private Func<IEnumerable<CalendarPhase>> _phases = () => Enumerable.Empty<CalendarPhase>();
    private readonly List<KeyValuePair<Rectangle, BlocCalendrier>> _zones = new List<KeyValuePair<Rectangle, BlocCalendrier>>();
    private readonly Bulle _bulle = new Bulle();

    internal event Action Selection;
    internal event Action MoisChange;
    internal event Action<CalendarPhase> PhaseCliquee;

    // Début de la prépa chaînée de l'équipe 1 (null : pas de prépa)
    internal Func<DateTime?> PrepaDebut = () => null;

    // Date du jeu (lue dans l'état du module) : son jour est cerclé, les jours passés sont estompés ; null : rien
    internal DateTime? DateJeu { get => _dateJeu; set { _dateJeu = value?.Date; Invalidate(); } }

    // Équipe dont les phases sont dessinées
    internal string Equipe { get => _equipe; set { _equipe = value ?? "1"; Invalidate(); } }

    // Phase ouverte dans l'éditeur : sa barre est cerclée
    internal CalendarPhase Choisie { get => _choisie; set { _choisie = value; Invalidate(); } }

    internal VueCalendrier()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Width = Echelle.E(640);
        Height = Echelle.E(330);
        TabStop = true;
        Margin = Echelle.Marge(0, 2, 0, 4);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bulle.Dispose();
        base.Dispose(disposing);
    }

    internal DateTime? Debut => _debut;
    internal DateTime? Fin => _fin;
    internal DateTime Mois => _mois;
    internal bool EnAttente => _attente;

    internal void Phases(Func<IEnumerable<CalendarPhase>> source) { _phases = source ?? (() => Enumerable.Empty<CalendarPhase>()); Invalidate(); }

    // Plage montrée sans rien demander à la personne (champs de dates, phase choisie)
    internal void Definir(DateTime? debut, DateTime? fin)
    {
        _debut = debut?.Date; _fin = fin?.Date; _attente = false; _glisse = false;
        if (_debut.HasValue) _curseur = _debut;
        if (_debut.HasValue && !Affiche(_debut.Value)) AllerA(_debut.Value);
        Invalidate();
    }

    internal void AllerA(DateTime jour)
    {
        var mois = new DateTime(jour.Year, jour.Month, 1);
        if (mois != _mois) { _mois = mois; MoisChange?.Invoke(); }
        Invalidate();
    }

    internal void MoisSuivant(int n) => AllerA(_mois.AddMonths(n));

    // Retour à la date du jeu (à défaut, aujourd'hui)
    internal void AujourdHui()
    {
        var j = (DateJeu ?? DateTime.Today).Date;
        _curseur = j;
        if (!Affiche(j)) AllerA(j);
        Invalidate();
    }

    private bool Affiche(DateTime d) => d >= _mois && d < _mois.AddMonths(2);

    // Un clic sur un jour : le premier pose le début, le second la fin (échangés si la fin vient avant)
    internal void Clic(DateTime jour)
    {
        jour = jour.Date;
        if (_attente && _debut.HasValue)
        {
            _fin = jour;
            if (_fin < _debut) { _fin = _debut; _debut = jour; }
            _attente = false;
        }
        else { _debut = jour; _fin = jour; _attente = true; }
        _curseur = jour;
        Invalidate();
        Selection?.Invoke();
    }

    // ---- Géométrie ------------------------------------------------------------------------------

    private int Pad => Echelle.E(4);
    private int EnTete => Echelle.E(40);
    private int Jours => Echelle.E(24);
    private int Ecart => Echelle.E(32);
    private int LargeurMois => (Width - 2 * Pad - Ecart) / 2;
    private int LargeurCase => LargeurMois / 7;
    private int XMois(int i) => Pad + i * (LargeurMois + Ecart);
    private int YGrille => Pad + EnTete + Jours;
    private int HauteurCase => Math.Max(Echelle.E(34), (Height - YGrille - Pad) / 6);
    private int Diametre => Math.Min(Echelle.E(28), HauteurCase - Echelle.E(16));

    private Rectangle Fleche(bool gauche)
    {
        int cote = Echelle.E(30), y = Pad + (EnTete - cote) / 2;
        return gauche ? new Rectangle(XMois(0), y, cote, cote) : new Rectangle(XMois(1) + 7 * LargeurCase - cote, y, cote, cote);
    }

    private static int Colonne(DateTime d) => ((int)d.DayOfWeek + 6) % 7;

    // Rectangle d'un jour si son mois est affiché
    internal Rectangle? Cellule(DateTime jour)
    {
        jour = jour.Date;
        for (int i = 0; i < 2; i++)
        {
            var mois = _mois.AddMonths(i);
            if (jour.Year != mois.Year || jour.Month != mois.Month) continue;
            int index = Colonne(mois) + jour.Day - 1;
            return new Rectangle(XMois(i) + (index % 7) * LargeurCase, YGrille + (index / 7) * HauteurCase, LargeurCase, HauteurCase);
        }
        return null;
    }

    // Pastille du numéro (le rond des jours de début et de fin)
    private Rectangle Pastille(Rectangle c) => new Rectangle(c.X + (c.Width - Diametre) / 2, c.Y + Echelle.E(3), Diametre, Diametre);

    // Zone des barres de phase, en bas de la case
    internal Rectangle? ZoneBarre(DateTime jour)
    {
        var c = Cellule(jour);
        if (!c.HasValue) return null;
        int h = Echelle.E(13);
        return new Rectangle(c.Value.X, c.Value.Bottom - h - Echelle.E(3), c.Value.Width, h);
    }

    // Jour sous un point ; null hors des jours
    internal DateTime? JourEn(Point p)
    {
        for (int i = 0; i < 2; i++)
        {
            var mois = _mois.AddMonths(i);
            int x = p.X - XMois(i), y = p.Y - YGrille;
            if (x < 0 || y < 0 || x >= LargeurCase * 7 || y >= HauteurCase * 6) continue;
            int index = (y / HauteurCase) * 7 + x / LargeurCase;
            int jour = index - Colonne(mois) + 1;
            if (jour >= 1 && jour <= DateTime.DaysInMonth(mois.Year, mois.Month)) return new DateTime(mois.Year, mois.Month, jour);
        }
        return null;
    }

    private BlocCalendrier BlocEn(Point p)
    {
        foreach (var z in _zones) if (z.Key.Contains(p)) return z.Value;
        return null;
    }

    // Morceaux d'une plage dans le mois i, une ligne (semaine) à la fois : { premier jour, dernier jour }
    private IEnumerable<DateTime[]> Morceaux(int i, DateTime a, DateTime b)
    {
        var mois = _mois.AddMonths(i);
        var finMois = mois.AddMonths(1).AddDays(-1);
        var d = a < mois ? mois : a.Date;
        var fin = b > finMois ? finMois : b.Date;
        while (d <= fin)
        {
            var dimanche = d.AddDays(6 - Colonne(d));
            var e = dimanche < fin ? dimanche : fin;
            yield return new[] { d, e };
            d = e.AddDays(1);
        }
    }

    // ---- Souris et clavier ----------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (Fleche(true).Contains(e.Location)) { MoisSuivant(-1); return; }
        if (Fleche(false).Contains(e.Location)) { MoisSuivant(1); return; }
        var jour = JourEn(e.Location);
        if (!jour.HasValue) return;
        if (!_attente)
        {
            var bloc = BlocEn(e.Location);
            if (bloc != null && !bloc.Auto) { _bulle.Cacher(this); PhaseCliquee?.Invoke(bloc.Phase); return; }
        }
        bool fin = _attente;
        Clic(jour.Value);
        if (!fin) { _glisse = true; _depart = jour.Value; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var jour = JourEn(e.Location);
        int fleche = Fleche(true).Contains(e.Location) ? -1 : Fleche(false).Contains(e.Location) ? 1 : 0;
        var bloc = _attente ? null : BlocEn(e.Location);
        if (jour == _survolJour && fleche == _survolFleche && bloc == _survolBloc) return;
        _survolJour = jour;
        _survolFleche = fleche;
        if (bloc != _survolBloc)
        {
            _survolBloc = bloc;
            if (bloc == null) _bulle.Cacher(this); else _bulle.Montrer(this, Cal.Infobulle(bloc), e.Location);
        }
        Cursor = jour.HasValue || fleche != 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_glisse) return;
        _glisse = false;
        var jour = JourEn(e.Location);
        if (_attente && jour.HasValue && jour.Value != _depart) Clic(jour.Value);   // glissé du premier au dernier jour
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _survolJour = null; _survolFleche = 0; _survolBloc = null;
        _bulle.Cacher(this);
        Invalidate();
    }

    protected override bool IsInputKey(Keys touche)
    {
        switch (touche & Keys.KeyCode)
        {
            case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
            case Keys.Home: case Keys.Enter: case Keys.Space: case Keys.Escape:
                return true;
        }
        return base.IsInputKey(touche);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var c = (_curseur ?? _debut ?? DateJeu ?? DateTime.Today).Date;
        switch (e.KeyCode)
        {
            case Keys.Left: c = c.AddDays(-1); break;
            case Keys.Right: c = c.AddDays(1); break;
            case Keys.Up: c = c.AddDays(-7); break;
            case Keys.Down: c = c.AddDays(7); break;
            case Keys.PageUp: c = c.AddMonths(-1); break;
            case Keys.PageDown: c = c.AddMonths(1); break;
            case Keys.Home: AujourdHui(); e.Handled = true; return;
            case Keys.Enter: case Keys.Space: Clic(c); e.Handled = true; return;
            case Keys.Escape:
                if (_attente) { _attente = false; Invalidate(); Selection?.Invoke(); }
                e.Handled = true; return;
            default: return;
        }
        e.Handled = true;
        _curseur = c;
        if (c < _mois) AllerA(c);
        else if (c >= _mois.AddMonths(2)) AllerA(c.AddMonths(-1));
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    // ---- Dessin ----------------------------------------------------------------------------------

    private static string[] NomsJours() =>
        Enumerable.Range(0, 7).Select(i => Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((i + 1) % 7)).TrimEnd('.').ToUpper(Culture)).ToArray();

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Carte);
        var centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var jours = NomsJours();
        var blocs = Cal.Blocs(_phases(), _equipe == "1" ? PrepaDebut() : null).Where(b => b.Equipe == _equipe).ToList();
        _zones.Clear();

        // Plage montrée : la plage choisie, ou pendant le choix, du premier jour au jour survolé
        DateTime? a = _debut, b = _fin;
        if (_attente && _debut.HasValue && _survolJour.HasValue)
        {
            a = _survolJour < _debut ? _survolJour : _debut;
            b = _survolJour < _debut ? _debut : _survolJour;
        }
        bool complete = !_attente && a.HasValue && b.HasValue && b >= a && Cal.Semaines(a.Value, b.Value) > 0;
        int dia = Diametre, rayon = dia / 2;

        for (int i = 0; i < 2; i++)
        {
            var mois = _mois.AddMonths(i);
            int x0 = XMois(i), largeur = 7 * LargeurCase;
            TextRenderer.DrawText(g, Cal.Majuscule(mois.ToString("MMMM yyyy", Culture)), Theme.Police(11.5f, true),
                new Rectangle(x0, Pad, largeur, EnTete), Theme.Texte, centre);
            for (int c = 0; c < 7; c++)
                TextRenderer.DrawText(g, jours[c], Theme.Police(7.5f, true), new Rectangle(x0 + c * LargeurCase, Pad + EnTete, LargeurCase, Jours), c >= 5 ? Theme.Eteint : Theme.Discret, centre);
            using (var trait = new Pen(Theme.Trait)) g.DrawLine(trait, x0, YGrille - 1, x0 + largeur, YGrille - 1);

            // Jours ajoutés par le module pour faire des semaines entières : hachurés
            if (complete)
            {
                var lundi = CalendarPhases.FirstMonday(a.Value);
                var dimanche = CalendarPhases.LastMonday(b.Value).AddDays(6);
                foreach (var m in Morceaux(i, lundi, dimanche))
                    for (var d = m[0]; d <= m[1]; d = d.AddDays(1))
                    {
                        if (d >= a && d <= b) continue;
                        var p = Pastille(Cellule(d).Value);
                        using (var h = new HatchBrush(HatchStyle.BackwardDiagonal, Color.FromArgb(110, Theme.Accent), Color.Transparent))
                        using (var chemin = Theme.Arrondi(new Rectangle(Cellule(d).Value.X + Echelle.E(2), p.Y, LargeurCase - Echelle.E(4), dia), rayon))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.FillPath(h, chemin);
                            g.SmoothingMode = SmoothingMode.None;
                        }
                    }
            }

            // Bande de la plage, une ligne à la fois, puis les ronds du début et de la fin
            if (a.HasValue && b.HasValue && b >= a)
                foreach (var m in Morceaux(i, a.Value, b.Value))
                {
                    var c0 = Cellule(m[0]).Value; var c1 = Cellule(m[1]).Value;
                    var r = new Rectangle(c0.X + Echelle.E(2), Pastille(c0).Y, c1.Right - c0.X - Echelle.E(4), dia);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var bande = new SolidBrush(Color.FromArgb(Theme.Sombre ? 70 : 42, Theme.Accent)))
                    using (var chemin = Cal.Forme(r, rayon, m[0] == a, m[1] == b))
                        g.FillPath(bande, chemin);
                    g.SmoothingMode = SmoothingMode.None;
                }

            for (int d = 1; d <= DateTime.DaysInMonth(mois.Year, mois.Month); d++)
            {
                var jour = new DateTime(mois.Year, mois.Month, d);
                var cel = Cellule(jour).Value;
                var p = Pastille(cel);
                bool bord = a.HasValue && (jour == a || jour == b);
                bool dedans = a.HasValue && b.HasValue && jour >= a && jour <= b;
                if (bord) Cal.Rond(g, p, Theme.Accent);
                else if (_survolJour == jour && !dedans) Cal.Rond(g, p, Theme.Survol);
                if (DateJeu.HasValue && jour == DateJeu.Value && !bord)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var anneau = new Pen(Theme.Accent, Echelle.E(2))) g.DrawEllipse(anneau, p.X + 1, p.Y + 1, p.Width - 2, p.Height - 2);
                    g.SmoothingMode = SmoothingMode.None;
                }
                Color encre = bord ? Theme.AccentTexte
                    : DateJeu.HasValue && jour < DateJeu.Value ? Theme.Eteint
                    : Colonne(jour) >= 5 ? Theme.Discret : Theme.Texte;
                bool gras = bord || (DateJeu.HasValue && jour == DateJeu.Value);
                TextRenderer.DrawText(g, d.ToString(CultureInfo.InvariantCulture), Theme.Police(9.5f, gras), p, encre, centre);
                if (Focused && ShowFocusCues && _curseur == jour)
                    using (var pointille = new Pen(Theme.Accent, 1.5f) { DashStyle = DashStyle.Dot })
                        g.DrawRectangle(pointille, cel.X + 1, cel.Y + 1, cel.Width - 3, cel.Height - 3);
            }

            // Barres des phases de l'équipe
            foreach (var bloc in blocs)
                foreach (var m in Morceaux(i, bloc.Debut, bloc.Fin))
                {
                    var z0 = ZoneBarre(m[0]).Value; var z1 = ZoneBarre(m[1]).Value;
                    var r = new Rectangle(z0.X + Echelle.E(2), z0.Y, z1.Right - z0.X - Echelle.E(4), z0.Height);
                    Cal.Barre(g, r, bloc, m[0] == bloc.Debut, m[1] == bloc.Fin, !bloc.Auto && ReferenceEquals(bloc.Phase, _choisie),
                        bloc == _survolBloc, Theme.Police(7.5f, true));
                    _zones.Add(new KeyValuePair<Rectangle, BlocCalendrier>(r, bloc));
                }
        }

        // Séparation des deux mois, flèches
        int xs = XMois(1) - Ecart / 2;
        using (var trait = new Pen(Theme.Trait)) g.DrawLine(trait, xs, Pad + EnTete, xs, Height - Pad);
        foreach (var gauche in new[] { true, false })
        {
            var r = Fleche(gauche);
            if (_survolFleche == (gauche ? -1 : 1)) Cal.Rond(g, r, Theme.Survol);
            Cal.Chevron(g, r, gauche, Theme.Texte);
        }
        if (Focused && ShowFocusCues)
            using (var cadre = new Pen(Color.FromArgb(90, Theme.Accent))) g.DrawRectangle(cadre, 0, 0, Width - 1, Height - 1);
    }
}

// ---- La saison --------------------------------------------------------------------------------------------------

internal sealed class FriseSaison : Control
{
    private Func<IEnumerable<CalendarPhase>> _phases = () => Enumerable.Empty<CalendarPhase>();
    private readonly List<KeyValuePair<Rectangle, BlocCalendrier>> _zones = new List<KeyValuePair<Rectangle, BlocCalendrier>>();
    private readonly Bulle _bulle = new Bulle();
    private BlocCalendrier _survol;
    private int _survolFleche, _survolCouloir = -1;
    private DateTime _fenetre = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime? _dateJeu;
    private CalendarPhase _choisie;
    private string _equipe = "1";

    internal Func<DateTime?> PrepaDebut = () => null;
    internal event Action<int> SaisonChange;                 // -1 : saison d'avant, 1 : saison d'après
    internal event Action<CalendarPhase> PhaseCliquee;
    internal event Action<string, DateTime> JourChoisi;      // clic sur une ligne d'équipe, hors des phases

    internal DateTime? DateJeu { get => _dateJeu; set { _dateJeu = value?.Date; Invalidate(); } }
    internal CalendarPhase Choisie { get => _choisie; set { _choisie = value; Invalidate(); } }
    internal string Equipe { get => _equipe; set { _equipe = value ?? "1"; Invalidate(); } }

    // Premier des deux mois montrés par le calendrier : ils sont soulignés, et la saison est celle qui les contient
    internal DateTime Fenetre { get => _fenetre; set { _fenetre = new DateTime(value.Year, value.Month, 1); Invalidate(); } }

    internal FriseSaison()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = Echelle.E(640);
        Height = Echelle.E(222);
        Margin = Echelle.Marge(0, 2, 0, 2);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bulle.Dispose();
        base.Dispose(disposing);
    }

    internal void Phases(Func<IEnumerable<CalendarPhase>> source) { _phases = source ?? (() => Enumerable.Empty<CalendarPhase>()); Invalidate(); }

    // Une saison va de juillet à juin
    internal DateTime DebutSaison => new DateTime(_fenetre.Month >= 7 ? _fenetre.Year : _fenetre.Year - 1, 7, 1);

    private int Pad => Echelle.E(4);
    private int EnTete => Echelle.E(34);
    private int HMois => Echelle.E(22);
    private int Gauche => Echelle.E(108);
    private int HCouloir => Echelle.E(30);
    private int ECouloir => Echelle.E(8);
    private int X0 => Gauche;
    private int X1 => Width - Pad;
    private int Y0 => Pad + EnTete + HMois + Echelle.E(10);
    private int Bas => Y0 + 3 * HCouloir + 2 * ECouloir;

    private int X(DateTime d)
    {
        var a = DebutSaison;
        double jours = (a.AddYears(1) - a).TotalDays;
        return X0 + (int)Math.Round((d - a).TotalDays * (X1 - X0) / jours);
    }

    private DateTime DateEn(int x)
    {
        var a = DebutSaison;
        double jours = (a.AddYears(1) - a).TotalDays;
        double t = Math.Max(0, Math.Min(jours - 1, (x - X0) * jours / Math.Max(1, X1 - X0)));
        return a.AddDays(Math.Floor(t));
    }

    private Rectangle Couloir(int t) => new Rectangle(X0, Y0 + t * (HCouloir + ECouloir), X1 - X0, HCouloir);

    private string TitreSaison()
    {
        int y = DebutSaison.Year;
        return T("Saison ", "Season ") + y + "/" + ((y + 1) % 100).ToString("00", CultureInfo.InvariantCulture);
    }

    private Rectangle Fleche(bool gauche)
    {
        int cote = Echelle.E(28), y = Pad + (EnTete - cote) / 2;
        if (gauche) return new Rectangle(Pad, y, cote, cote);
        int titre = TextRenderer.MeasureText(TitreSaison(), Theme.Police(11.5f, true)).Width;
        return new Rectangle(Pad + cote + Echelle.E(8) + titre + Echelle.E(8), y, cote, cote);
    }

    private BlocCalendrier BlocEn(Point p)
    {
        foreach (var z in _zones) if (z.Key.Contains(p)) return z.Value;
        return null;
    }

    private int CouloirEn(Point p)
    {
        for (int t = 0; t < 3; t++)
        {
            var c = Couloir(t);
            if (p.Y >= c.Y && p.Y < c.Bottom && p.X >= Pad && p.X < X1) return t;
        }
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (Fleche(true).Contains(e.Location)) { SaisonChange?.Invoke(-1); return; }
        if (Fleche(false).Contains(e.Location)) { SaisonChange?.Invoke(1); return; }
        var bloc = BlocEn(e.Location);
        if (bloc != null && !bloc.Auto) { _bulle.Cacher(this); PhaseCliquee?.Invoke(bloc.Phase); return; }
        int t = CouloirEn(e.Location);
        if (t >= 0) JourChoisi?.Invoke(CalendarPhases.Teams[t], bloc?.Debut ?? DateEn(Math.Max(X0, e.X)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var bloc = BlocEn(e.Location);
        int fleche = Fleche(true).Contains(e.Location) ? -1 : Fleche(false).Contains(e.Location) ? 1 : 0;
        int couloir = CouloirEn(e.Location);
        if (bloc == _survol && fleche == _survolFleche && couloir == _survolCouloir) return;
        if (bloc != _survol)
        {
            if (bloc == null) _bulle.Cacher(this); else _bulle.Montrer(this, Cal.Infobulle(bloc), e.Location);
        }
        _survol = bloc; _survolFleche = fleche; _survolCouloir = couloir;
        Cursor = bloc != null || fleche != 0 || couloir >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _survol = null; _survolFleche = 0; _survolCouloir = -1;
        _bulle.Cacher(this);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Carte);
        var debut = DebutSaison;
        var fin = debut.AddYears(1);
        var centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var gauche = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        var blocs = Cal.Blocs(_phases(), PrepaDebut()).Where(b => b.Fin >= debut && b.Debut < fin).ToList();
        _zones.Clear();

        // En-tête : ‹ Saison 2026/27 › · n phases ; à droite, la date du jeu
        foreach (var gch in new[] { true, false })
        {
            var r = Fleche(gch);
            if (_survolFleche == (gch ? -1 : 1)) Cal.Rond(g, r, Theme.Survol);
            Cal.Chevron(g, r, gch, Theme.Texte);
        }
        var fg = Fleche(true);
        TextRenderer.DrawText(g, TitreSaison(), Theme.Police(11.5f, true), new Rectangle(fg.Right + Echelle.E(8), Pad, Width, EnTete), Theme.Texte, gauche);
        int n = blocs.Count(b => !b.Auto);
        var fd = Fleche(false);
        TextRenderer.DrawText(g, n == 0 ? T("aucune phase", "no phase") : n + (n > 1 ? T(" phases", " phases") : T(" phase", " phase")),
            Theme.Police(9f), new Rectangle(fd.Right + Echelle.E(8), Pad, Echelle.E(200), EnTete), Theme.Discret, gauche);
        if (DateJeu.HasValue)
        {
            var texte = T("Date du jeu : ", "Game date: ") + DateJeu.Value.ToString("d MMMM yyyy", Culture);
            var taille = TextRenderer.MeasureText(texte, Theme.Police(9f));
            TextRenderer.DrawText(g, texte, Theme.Police(9f), new Rectangle(X1 - taille.Width, Pad, taille.Width, EnTete), Theme.Discret, gauche);
        }

        // Mois : nom, trait de séparation ; les deux mois du calendrier soulignés
        int yMois = Pad + EnTete;
        for (int m = 0; m < 12; m++)
        {
            var md = debut.AddMonths(m);
            int xa = X(md), xb = X(md.AddMonths(1));
            bool vu = md == _fenetre || md == _fenetre.AddMonths(1);
            TextRenderer.DrawText(g, md.ToString("MMM", Culture).TrimEnd('.'), Theme.Police(8.5f, vu), new Rectangle(xa, yMois, xb - xa, HMois), vu ? Theme.Accent : Theme.Discret, centre);
            if (vu) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, xa + Echelle.E(3), yMois + HMois, xb - xa - Echelle.E(6), Echelle.E(3));
            if (m > 0) using (var trait = new Pen(Theme.Trait)) g.DrawLine(trait, xa, Y0 - Echelle.E(4), xa, Bas + Echelle.E(2));
        }

        // Lignes des équipes
        for (int t = 0; t < 3; t++)
        {
            var c = Couloir(t);
            bool choisie = CalendarPhases.Teams[t] == _equipe;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var chemin = Theme.Arrondi(c, Echelle.E(6)))
            {
                using (var b = new SolidBrush(_survolCouloir == t && _survol == null ? Theme.Survol : Theme.Fond)) g.FillPath(b, chemin);
                if (choisie) using (var p = new Pen(Color.FromArgb(150, Theme.Accent), 1.5f)) g.DrawPath(p, chemin);
            }
            int point = Echelle.E(10);
            Cal.Rond(g, new Rectangle(Pad + Echelle.E(4), c.Y + (c.Height - point) / 2, point, point), Cal.CouleursEquipes[t]);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Cal.NomEquipe(CalendarPhases.Teams[t]), Theme.Police(9.5f, choisie),
                new Rectangle(Pad + Echelle.E(20), c.Y, Gauche - Pad - Echelle.E(24), c.Height), choisie ? Theme.Texte : Theme.Discret, gauche);
        }

        // Phases
        foreach (var bloc in blocs)
        {
            int t = Array.IndexOf(CalendarPhases.Teams, bloc.Equipe);
            if (t < 0) continue;
            var a = bloc.Debut < debut ? debut : bloc.Debut;
            var b = bloc.Fin.AddDays(1) > fin ? fin : bloc.Fin.AddDays(1);
            var c = Couloir(t);
            var r = new Rectangle(X(a) + 1, c.Y + Echelle.E(4), Math.Max(Echelle.E(4), X(b) - X(a) - 2), c.Height - Echelle.E(8));
            Cal.Barre(g, r, bloc, bloc.Debut >= debut, bloc.Fin.AddDays(1) <= fin, !bloc.Auto && ReferenceEquals(bloc.Phase, _choisie), bloc == _survol, Theme.Police(8f, true));
            _zones.Add(new KeyValuePair<Rectangle, BlocCalendrier>(r, bloc));
        }

        if (blocs.Count == 0)
            TextRenderer.DrawText(g, T("Aucune phase cette saison : cliquez une ligne pour aller à cette date.",
                                       "No phase this season: click a row to go to that date."),
                Theme.Police(9f), Couloir(1), Theme.Discret, centre | TextFormatFlags.EndEllipsis);

        // Date du jeu : trait et repère
        if (DateJeu.HasValue && DateJeu.Value >= debut && DateJeu.Value < fin)
        {
            int x = X(DateJeu.Value) + 1;
            using (var trait = new Pen(Theme.Accent, Echelle.E(2))) g.DrawLine(trait, x, Y0 - Echelle.E(3), x, Bas + Echelle.E(2));
            int p = Echelle.E(5);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPolygon(b, new[] { new Point(x - p, Y0 - Echelle.E(10)), new Point(x + p, Y0 - Echelle.E(10)), new Point(x, Y0 - Echelle.E(3)) });
            g.SmoothingMode = SmoothingMode.None;
        }

        // Légende : les programmes présents sur la saison
        int lx = Pad, ly = Bas + Echelle.E(12), hl = Echelle.E(20);
        var modes = Cal.Ordre.Where(m => blocs.Any(bl => !bl.Auto && bl.Mode == m)).ToList();
        foreach (var m in modes)
        {
            using (var b = new SolidBrush(Cal.Programme(m)))
            using (var chemin = Theme.Arrondi(new Rectangle(lx, ly + Echelle.E(5), Echelle.E(14), Echelle.E(10)), Echelle.E(3)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(b, chemin); g.SmoothingMode = SmoothingMode.None;
            }
            var nom = Cal.Court(m);
            TextRenderer.DrawText(g, nom, Theme.Police(8.5f), new Rectangle(lx + Echelle.E(19), ly, Echelle.E(160), hl), Theme.Discret, gauche);
            lx += Echelle.E(19) + TextRenderer.MeasureText(nom, Theme.Police(8.5f)).Width + Echelle.E(14);
        }
        if (blocs.Any(bl => bl.Auto))
        {
            using (var b = Cal.Hachures(Cal.Programme("prep2")))
            using (var chemin = Theme.Arrondi(new Rectangle(lx, ly + Echelle.E(5), Echelle.E(14), Echelle.E(10)), Echelle.E(3)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(b, chemin); g.SmoothingMode = SmoothingMode.None;
            }
            TextRenderer.DrawText(g, T("Prépa chaînée (posée d'office)", "Chained pre-season (automatic)"), Theme.Police(8.5f),
                new Rectangle(lx + Echelle.E(19), ly, Echelle.E(260), hl), Theme.Discret, gauche);
        }
    }
}

// ---- Choix de l'équipe : trois boutons accolés -----------------------------------------------------------------

internal sealed class ChoixEquipe : Control
{
    private int _choix, _survol = -1;
    internal event Action Change;

    internal ChoixEquipe()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Height = Echelle.E(34);
        Width = Enumerable.Range(0, 3).Sum(i => LargeurSegment(i)) + Echelle.E(8);
        Margin = new Padding(0);
        Cursor = Cursors.Hand;
    }

    internal string Code
    {
        get => CalendarPhases.Teams[_choix];
        set
        {
            int i = Array.IndexOf(CalendarPhases.Teams, value);
            if (i < 0 || i == _choix) return;
            _choix = i;
            Invalidate();
            Change?.Invoke();
        }
    }

    private static int LargeurSegment(int i) => TextRenderer.MeasureText(Cal.NomEquipe(CalendarPhases.Teams[i]), Theme.Police(9.5f, true)).Width + Echelle.E(44);

    private Rectangle Segment(int i)
    {
        int x = Echelle.E(4);
        for (int k = 0; k < i; k++) x += LargeurSegment(k);
        return new Rectangle(x, Echelle.E(3), LargeurSegment(i), Height - Echelle.E(7));
    }

    private int SegmentEn(Point p)
    {
        for (int i = 0; i < 3; i++) if (Segment(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int i = SegmentEn(e.Location);
        if (i >= 0) Code = CalendarPhases.Teams[i];
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = SegmentEn(e.Location);
        if (i != _survol) { _survol = i; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _survol = -1; Invalidate(); }

    protected override bool IsInputKey(Keys touche) => (touche & Keys.KeyCode) == Keys.Left || (touche & Keys.KeyCode) == Keys.Right || base.IsInputKey(touche);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left && _choix > 0) Code = CalendarPhases.Teams[_choix - 1];
        else if (e.KeyCode == Keys.Right && _choix < 2) Code = CalendarPhases.Teams[_choix + 1];
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Carte);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Theme.Arrondi(new Rectangle(0, 0, Width - 1, Height - 1), Echelle.E(8)))
        {
            using (var b = new SolidBrush(Theme.Fond)) g.FillPath(b, chemin);
            using (var p = new Pen(Theme.Trait)) g.DrawPath(p, chemin);
        }
        for (int i = 0; i < 3; i++)
        {
            var r = Segment(i);
            bool choisi = i == _choix;
            if (choisi || i == _survol)
                using (var chemin = Theme.Arrondi(r, Echelle.E(6)))
                {
                    using (var b = new SolidBrush(choisi ? Theme.Champ : Theme.Survol)) g.FillPath(b, chemin);
                    if (choisi) using (var p = new Pen(Theme.Bordure)) g.DrawPath(p, chemin);
                    if (choisi && Focused && ShowFocusCues) using (var p = new Pen(Theme.Accent, 1.5f)) g.DrawPath(p, chemin);
                }
            int point = Echelle.E(9);
            using (var b = new SolidBrush(Cal.CouleursEquipes[i])) g.FillEllipse(b, r.X + Echelle.E(14), r.Y + (r.Height - point) / 2, point, point);
            TextRenderer.DrawText(g, Cal.NomEquipe(CalendarPhases.Teams[i]), Theme.Police(9.5f, choisi), new Rectangle(r.X + Echelle.E(30), r.Y, r.Width - Echelle.E(34), r.Height),
                choisi ? Theme.Texte : Theme.Discret, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }
}

// Une ligne d'outils : un contrôle à gauche, un à droite
internal sealed class BarreOutils : Panel
{
    private readonly Control _droite;

    internal BarreOutils(Control gauche, Control droite)
    {
        _droite = droite;
        Height = Math.Max(gauche.Height, Echelle.E(34)) + Echelle.E(6);
        Margin = Echelle.Marge(0, 0, 0, 4);
        Controls.Add(gauche);
        Controls.Add(droite);
        gauche.Location = new Point(0, (Height - gauche.Height) / 2);
        Resize += (s, e) => Placer();
        droite.SizeChanged += (s, e) => Placer();
    }

    private void Placer() => _droite.Location = new Point(Width - _droite.Width - _droite.Margin.Right, (Height - _droite.Height) / 2);
}

// ---- Liste des phases, dessinée -----------------------------------------------------------------------------------

internal sealed class ListePhases : ListView
{
    private const int WM_PAINT = 0x000F;

    internal ListePhases()
    {
        View = View.Details;
        OwnerDraw = true;
        DoubleBuffered = true;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        SmallImageList = new ImageList { ImageSize = new Size(1, Echelle.E(32)) };
        Margin = Echelle.Marge(0, 2, 0, 6);
        Cursor = Cursors.Hand;
    }

    internal static int HauteurLigne => Echelle.E(32);

    // Colonne qui prend la place qui reste ; les autres prennent la largeur de leur plus long texte : rien de coupé, pas de défilement de côté
    internal int Souple = 1;

    private static bool EnPastille(string genre) => genre == "cours" || genre == "venir" || genre == "passee";

    private int Mesure(int colonne)
    {
        int m = TextRenderer.MeasureText(Columns[colonne].Text.ToUpper(Culture), Theme.Police(7.5f, true)).Width;
        foreach (ListViewItem item in Items)
        {
            if (colonne >= item.SubItems.Count) continue;
            var s = item.SubItems[colonne];
            bool pastille = EnPastille(s.Tag as string);
            m = Math.Max(m, TextRenderer.MeasureText(s.Text, pastille ? Theme.Police(8f, true) : Theme.Police(9f)).Width + (pastille ? Echelle.E(16) : 0));
        }
        int marges = Echelle.E(16) + (colonne == 0 ? Echelle.E(17) : 0);
        return Math.Min(Echelle.E(230), m + marges);
    }

    internal void Ajuster()
    {
        if (Columns.Count == 0 || ClientSize.Width < Echelle.E(100)) return;
        int largeur = ClientSize.Width, autres = 0;
        var w = new int[Columns.Count];
        for (int i = 0; i < Columns.Count; i++) if (i != Souple) { w[i] = Mesure(i); autres += w[i]; }
        w[Souple] = Math.Max(Echelle.E(120), largeur - autres);
        for (int i = 0; i < Columns.Count; i++) if (Columns[i].Width != w[i]) Columns[i].Width = w[i];
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Ajuster(); }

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
        bool choisie = e.Item.Selected;
        using (var b = new SolidBrush(choisie ? Color.FromArgb(Theme.Sombre ? 70 : 34, Theme.Accent) : Theme.Champ)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.Trait)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
        if (choisie && e.ColumnIndex == 0) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X, r.Y, Echelle.E(3), r.Height - 1);
        var texte = e.SubItem.Text;
        var genre = e.SubItem.Tag as string;
        bool refusee = e.Item.Tag is string[];
        var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int x = r.X + Echelle.E(10);
        if (e.ColumnIndex == 0 && !refusee && e.Item.Tag is CalendarPhase ph)
        {
            int t = Math.Max(0, Array.IndexOf(CalendarPhases.Teams, ph.Team)), point = Echelle.E(9);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Cal.CouleursEquipes[t])) g.FillEllipse(b, x, r.Y + (r.Height - point) / 2, point, point);
            g.SmoothingMode = SmoothingMode.None;
            x += point + Echelle.E(8);
        }
        if (e.ColumnIndex == 1 && !refusee && e.Item.Tag is CalendarPhase pm)
        {
            var c = Cal.Programme(pm.Mode);
            int l = Echelle.E(4), h = Echelle.E(16);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, r.Y + (r.Height - h) / 2, l, h);
            x += l + Echelle.E(8);
        }
        if (EnPastille(genre))
        {
            // Pastille d'état
            var police = Theme.Police(8f, true);
            var taille = TextRenderer.MeasureText(texte, police);
            var pastille = new Rectangle(x, r.Y + (r.Height - Echelle.E(20)) / 2, taille.Width + Echelle.E(16), Echelle.E(20));
            Color fond = genre == "cours" ? Theme.Accent : Color.FromArgb(Theme.Sombre ? 40 : 18, Theme.Texte);
            Color encre = genre == "cours" ? Theme.AccentTexte : genre == "venir" ? Theme.Texte : Theme.Eteint;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(fond))
            using (var chemin = Theme.Arrondi(pastille, pastille.Height / 2)) g.FillPath(b, chemin);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, texte, police, pastille, encre, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return;
        }
        Color couleur = refusee ? Theme.Erreur : genre == "discret" ? Theme.Discret : Theme.Texte;
        TextRenderer.DrawText(g, texte, Theme.Police(9f), new Rectangle(x, r.Y, r.Right - x - Echelle.E(6), r.Height), couleur, flags);
    }

    // Liste vide : une phrase plutôt qu'un cadre vide
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != WM_PAINT || Items.Count > 0) return;
        using (var g = Graphics.FromHwnd(Handle))
            TextRenderer.DrawText(g, T("Aucune phase posée. Choisissez une équipe, cliquez le premier puis le dernier jour dans le calendrier, puis « Ajouter la phase ».",
                                       "No phase set. Choose a team, click the first then the last day in the calendar, then \"Add the phase\"."),
                Theme.Police(9f), new Rectangle(Echelle.E(10), HauteurLigne, Width - Echelle.E(20), Height - HauteurLigne), Theme.Discret,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}
