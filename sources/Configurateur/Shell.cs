// Éléments de la coque de la fenêtre (v242) : colonne de navigation, sections en cartes, pastilles d'état.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using static FM27Reglages.Langue;

namespace FM27Reglages;

// Une section : fond de carte à coins arrondis, titre puis réglages
internal sealed class CarteSection : FlowLayoutPanel
{
    internal CarteSection()
    {
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = Echelle.Marge(20, 14, 20, 12);
        Margin = Echelle.Marge(0, 0, 0, 12);
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Theme.Arrondi(new Rectangle(0, 0, Width - 1, Height - 1), Echelle.E(8)))
        {
            using (var b = new SolidBrush(Theme.Carte)) g.FillPath(b, chemin);
            using (var p = new Pen(Theme.Trait)) g.DrawPath(p, chemin);
        }
    }
}

// Colonne de réglages : cartes (un titre par carte), champs « libellé : liste », cases sur toute la largeur
internal sealed class Grille
{
    private readonly FlowLayoutPanel _p = new FlowLayoutPanel
    { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = Echelle.Marge(20, 16, 20, 16) };
    private readonly List<CarteSection> _cartes = new List<CarteSection>();
    private CarteSection _carte;

    internal Grille()
    {
        _p.SizeChanged += (s, e) => Ajuster();
        _p.ClientSizeChanged += (s, e) => Ajuster();
    }

    private static Label Etiquette(string texte, int largeur) =>
        new TexteTheme { Text = texte, Width = Echelle.E(largeur), Height = Echelle.E(23), TextAlign = ContentAlignment.MiddleLeft, Margin = Echelle.Marge(0, 3, 3, 3) };

    private CarteSection Courante()
    {
        if (_carte == null) _carte = Nouvelle(null);
        return _carte;
    }

    private CarteSection Nouvelle(string titre)
    {
        var carte = new CarteSection();
        if (!string.IsNullOrEmpty(titre))
            carte.Controls.Add(new TexteTheme
            { Text = titre, Tag = "titre", AutoSize = true, Font = Theme.Police(11f, true), Margin = Echelle.Marge(0, 0, 0, 8) });
        _cartes.Add(carte);
        _p.Controls.Add(carte);
        Ajuster();
        return carte;
    }

    // Les cartes prennent la largeur disponible ; les notes passent à la ligne à cette largeur
    private void Ajuster()
    {
        int largeur = _p.ClientSize.Width - _p.Padding.Horizontal;
        if (largeur < Echelle.E(320)) largeur = Echelle.E(320);
        foreach (var carte in _cartes)
        {
            carte.MinimumSize = new Size(largeur, 0);
            carte.MaximumSize = new Size(largeur, 0);
            int interieur = largeur - carte.Padding.Horizontal;
            foreach (Control c in carte.Controls)
            {
                if (c is TexteTheme t && ("note".Equals(t.Tag) || "detail".Equals(t.Tag) || "texte".Equals(t.Tag)) && t.AutoSize)
                    t.MaximumSize = new Size(interieur, 0);
                else if (c is CaseTheme k) k.MaximumSize = new Size(interieur, 0);
            }
        }
    }

    internal void Large(Control c) { Courante().Controls.Add(c); Ajuster(); }

    internal void Titre(string texte) => _carte = Nouvelle(texte);

    // La carte en cours, pour la montrer ou la cacher en entier
    internal Control Carte => Courante();

    // Note : le premier paragraphe se lit tout de suite, la suite s'ouvre à la demande
    internal void Note(string texte)
    {
        var carte = Courante();
        var parties = (texte ?? "").Split(new[] { "\r\n" }, 2, StringSplitOptions.None);
        var premier = new TexteTheme { Text = parties[0], Tag = "note", AutoSize = true, Margin = Echelle.Marge(0, 2, 0, 2), Font = Theme.Police(9f) };
        carte.Controls.Add(premier);
        if (parties.Length < 2 || parties[1].Trim().Length == 0) { Ajuster(); return; }
        var detail = new TexteTheme { Text = parties[1], Tag = "detail", AutoSize = true, Visible = false, Margin = Echelle.Marge(0, 2, 0, 2), Font = Theme.Police(9f) };
        var plus = new LienPlus(detail);
        carte.Controls.Add(detail);
        carte.Controls.Add(plus);
        Ajuster();
    }

    // Texte courant, à la ligne si nécessaire
    internal void Texte(string texte)
    {
        Courante().Controls.Add(new TexteTheme { Text = texte, Tag = "texte", AutoSize = true, Margin = Echelle.Marge(0, 2, 0, 6) });
        Ajuster();
    }

    internal void Champ(string libelle, Control c) => Rangee(Etiquette(libelle, 220), c);

    internal void Rangee(params Control[] controles)
    {
        var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        r.Controls.AddRange(controles);
        Courante().Controls.Add(r);
    }

    internal TabPage Page(string titre)
    {
        var page = new TabPage(titre) { UseVisualStyleBackColor = false };
        page.Controls.Add(_p);
        return page;
    }
}

// Colonne de gauche : une entrée par page, l'entrée choisie est mise en avant, un compteur de résultats à droite
internal sealed class Navigation : Control
{
    internal sealed class Entree
    {
        internal string Texte, Icone;
        internal int Resultats;
    }

    private readonly List<Entree> _entrees = new List<Entree>();
    private int _choisie, _survol = -1;
    internal event Action<int> Changee;

    internal Navigation()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Font = Theme.Police(10f);
    }

    private int Hauteur => Echelle.E(40);

    internal void Ajouter(string texte, string icone) { _entrees.Add(new Entree { Texte = texte, Icone = icone }); Invalidate(); }

    internal int Choisie
    {
        get => _choisie;
        set { if (value >= 0 && value < _entrees.Count && value != _choisie) { _choisie = value; Invalidate(); } }
    }

    internal int Nombre => _entrees.Count;
    internal int ResultatsDe(int i) => _entrees[i].Resultats;
    internal string TexteDe(int i) => _entrees[i].Texte;
    internal int Hauteurs => _entrees.Count * Hauteur;

    // Résultats d'une recherche par page (0 : rien à montrer)
    internal void Resultats(int[] parPage)
    {
        for (int i = 0; i < _entrees.Count; i++) _entrees[i].Resultats = parPage != null && i < parPage.Length ? parPage[i] : 0;
        Invalidate();
    }

    private Rectangle Zone(int i) => new Rectangle(Echelle.E(8), Echelle.E(4) + i * Hauteur, Width - Echelle.E(16), Hauteur - Echelle.E(4));

    private int En(Point p)
    {
        for (int i = 0; i < _entrees.Count; i++) if (Zone(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = En(e.Location);
        if (i != _survol) { _survol = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { _survol = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int i = En(e.Location);
        if (i >= 0 && i != _choisie) { _choisie = i; Invalidate(); Changee?.Invoke(i); }
    }

    protected override bool IsInputKey(Keys touche) => touche == Keys.Up || touche == Keys.Down || base.IsInputKey(touche);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int suivant = e.KeyCode == Keys.Down ? _choisie + 1 : e.KeyCode == Keys.Up ? _choisie - 1 : _choisie;
        if (suivant != _choisie && suivant >= 0 && suivant < _entrees.Count) { _choisie = suivant; Invalidate(); Changee?.Invoke(suivant); e.Handled = true; }
    }

    private static Font _icones;
    private static Font Icones()
    {
        if (_icones == null)
        {
            try { _icones = new Font("Segoe MDL2 Assets", 11f, FontStyle.Regular, GraphicsUnit.Point); }
            catch (ArgumentException) { _icones = Theme.Police(11f); }
        }
        return _icones;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Nav);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < _entrees.Count; i++)
        {
            var r = Zone(i);
            bool choisie = i == _choisie;
            if (choisie || i == _survol)
                using (var chemin = Theme.Arrondi(r, Echelle.E(6)))
                using (var b = new SolidBrush(choisie ? Theme.Carte : Theme.Survol)) g.FillPath(b, chemin);
            if (choisie)
                using (var chemin = Theme.Arrondi(new Rectangle(r.Left + Echelle.E(1), r.Top + Echelle.E(8), Echelle.E(3), r.Height - Echelle.E(16)), Echelle.E(1)))
                using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, chemin);
            var couleur = choisie ? Theme.Texte : Theme.Discret;
            TextRenderer.DrawText(g, _entrees[i].Icone, Icones(), new Rectangle(r.Left + Echelle.E(12), r.Top, Echelle.E(26), r.Height),
                choisie ? Theme.Accent : couleur, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int droite = _entrees[i].Resultats > 0 ? Echelle.E(34) : Echelle.E(6);
            TextRenderer.DrawText(g, _entrees[i].Texte, choisie ? Theme.Police(10f, true) : Font,
                new Rectangle(r.Left + Echelle.E(46), r.Top, r.Width - Echelle.E(46) - droite, r.Height), couleur,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (_entrees[i].Resultats > 0)
            {
                var pastille = new Rectangle(r.Right - Echelle.E(30), r.Top + (r.Height - Echelle.E(20)) / 2, Echelle.E(24), Echelle.E(20));
                using (var chemin = Theme.Arrondi(pastille, Echelle.E(10)))
                using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, chemin);
                TextRenderer.DrawText(g, _entrees[i].Resultats.ToString(), Theme.Police(8.5f, true), pastille, Theme.AccentTexte,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        if (Focused && ShowFocusCues && _entrees.Count > 0)
            using (var p = new Pen(Theme.Accent, 1.5f) { DashStyle = DashStyle.Dot }) g.DrawPath(p, Theme.Arrondi(Zone(_choisie), Echelle.E(6)));
    }
}

// Pastille d'état : un point de couleur et un court texte, sur fond de carte arrondi
internal sealed class Puce : Control
{
    private Color _point = Color.Gray;

    internal Puce()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Theme.Police(9f);
        Margin = Echelle.Marge(6, 2, 0, 2);
        Height = Echelle.E(26);
    }

    internal void Definir(string texte, Color point)
    {
        Text = texte;
        _point = point;
        Width = TextRenderer.MeasureText(texte, Font).Width + Echelle.E(34);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Theme.Arrondi(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
        {
            using (var b = new SolidBrush(Theme.Carte)) g.FillPath(b, chemin);
            using (var p = new Pen(Theme.Trait)) g.DrawPath(p, chemin);
        }
        int d = Echelle.E(8);
        using (var b = new SolidBrush(_point)) g.FillEllipse(b, Echelle.E(11), (Height - d) / 2, d, d);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Echelle.E(24), 0, Width - Echelle.E(28), Height), Theme.Texte,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

// « Plus de détails » : ouvre ou referme le complément d'une note
internal sealed class LienPlus : Label
{
    internal readonly TexteTheme Detail;

    internal LienPlus(TexteTheme detail)
    {
        Detail = detail;
        AutoSize = true;
        Cursor = Cursors.Hand;
        Margin = Echelle.Marge(0, 2, 0, 4);
        Font = Theme.Police(9f, true);
        Basculer(false);
    }

    internal void Basculer(bool ouvert)
    {
        Detail.Visible = ouvert;
        Text = ouvert ? Langue.T("Moins ▴", "Less ▴") : Langue.T("Plus de détails ▾", "More details ▾");
    }

    protected override void OnClick(EventArgs e) { Basculer(!Detail.Visible); base.OnClick(e); }
}

// Zone de recherche : loupe, texte indicatif, coins arrondis
internal sealed class ChampRecherche : Control
{
    internal readonly TextBox Saisie = new TextBox { BorderStyle = BorderStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    internal event Action Changee;

    internal ChampRecherche()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = Echelle.E(36);
        Width = Echelle.E(280);
        Font = Theme.Police(10f);
        Saisie.Font = Font;
        Saisie.Tag = "recherche";
        Saisie.TextChanged += (s, e) => Changee?.Invoke();
        Saisie.GotFocus += (s, e) => Invalidate();
        Saisie.LostFocus += (s, e) => Invalidate();
        Saisie.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { Saisie.Text = ""; e.SuppressKeyPress = true; } };
        Controls.Add(Saisie);
        Placer();
    }

    internal string Texte => Saisie.Text;

    private void Placer()
    {
        int h = Saisie.PreferredHeight;
        Saisie.SetBounds(Echelle.E(36), (Height - h) / 2, Math.Max(10, Width - Echelle.E(36) - Echelle.E(12)), h);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Placer(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Saisie.HandleCreated += (s, a) => Indication();
        if (Saisie.IsHandleCreated) Indication();
    }

    // Texte grisé tant que la zone est vide
    private void Indication()
    {
        SendMessage(Saisie.Handle, 0x1501, (IntPtr)1, Langue.T("Rechercher un réglage…", "Search a setting…"));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr fenetre, int message, IntPtr w, string l);

    internal void Habiller()
    {
        Saisie.BackColor = Theme.Champ;
        Saisie.ForeColor = Theme.Texte;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Theme.Arrondi(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
        {
            using (var b = new SolidBrush(Theme.Champ)) g.FillPath(b, chemin);
            using (var p = new Pen(Saisie.Focused ? Theme.Accent : Theme.Bordure, Saisie.Focused ? 1.6f : 1f)) g.DrawPath(p, chemin);
        }
        TextRenderer.DrawText(g, "\uE721", Icone(), new Rectangle(Echelle.E(8), 0, Echelle.E(26), Height), Theme.Discret,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private static Font _icone;
    private static Font Icone()
    {
        if (_icone == null)
        {
            try { _icone = new Font("Segoe MDL2 Assets", 10f, FontStyle.Regular, GraphicsUnit.Point); }
            catch (ArgumentException) { _icone = Theme.Police(10f); }
        }
        return _icone;
    }
}

// Recherche : comparaison sans accents ni majuscules
internal static class Cherche
{
    internal static string Plier(string texte)
    {
        var decompose = (texte ?? "").Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decompose.Length);
        foreach (char c in decompose)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }
}

// Panneau de la colonne de gauche ou de la barre du bas : fond « navigation » et filet de séparation
internal sealed class Bande : Panel
{
    internal string Role = "";
    internal bool TraitHaut, TraitDroite;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Trait))
        {
            if (TraitHaut) e.Graphics.DrawLine(p, 0, 0, Width, 0);
            if (TraitDroite) e.Graphics.DrawLine(p, Width - 1, 0, Width - 1, Height);
        }
    }
}

// Zone de texte lisible seule, à coins arrondis (le texte est centré dans la hauteur)
internal sealed class Encadre : Panel
{
    internal Encadre()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = Echelle.E(36);
        Padding = Echelle.Marge(14, 0, 14, 0);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        foreach (Control c in Controls)
        {
            int h = c.Height;
            c.SetBounds(Padding.Left, (Height - h) / 2, Math.Max(10, Width - Padding.Horizontal), h);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var chemin = Theme.Arrondi(new Rectangle(0, 0, Width - 1, Height - 1), Echelle.E(6)))
        {
            using (var b = new SolidBrush(Theme.Champ)) g.FillPath(b, chemin);
            using (var p = new Pen(Theme.Bordure)) g.DrawPath(p, chemin);
        }
    }
}

// v253, v254h : marque de L'Adjoint 27. En-tête : le logo D sans fond (MarqueDessin), bleu en thème clair, blanc en sombre.
// Icône de la fenêtre et de la barre des tâches : Logo/Adjoint27.ico, intégrée au .exe (le même logo, avec son carré bleu,
// une image par taille : Windows prend celle de 16 px pour la barre de titre).
internal sealed class Marque : Control
{
    private static Icon _icone;

    internal Marque()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = Echelle.Taille(48, 48);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Fond);
        MarqueDessin.SansFond(e.Graphics, new RectangleF(0, 0, Width, Height), Theme.Sombre ? Color.White : MarqueDessin.Bleu);
    }

    internal static Icon Icone()
    {
        if (_icone != null) return _icone;
        try
        {
            using (var flux = typeof(Marque).Assembly.GetManifestResourceStream("Adjoint27.ico"))
                if (flux != null) return _icone = new Icon(flux);
        }
        catch (ArgumentException) { }
        // Repli (icône absente du .exe) : le logo dessiné une fois, une seule taille
        using (var image = new Bitmap(64, 64))
        {
            using (var g = Graphics.FromImage(image)) { g.Clear(Color.Transparent); MarqueDessin.AvecFond(g, new RectangleF(0, 0, 64, 64)); }
            _icone = Icon.FromHandle(image.GetHicon());
        }
        return _icone;
    }
}

// v253 : petite action en forme de lien (couleur d'accent, soulignée au survol)
internal sealed class LienAction : Label
{
    private bool _survol;

    internal LienAction()
    {
        AutoSize = true;
        Cursor = Cursors.Hand;
        Font = Theme.Police(9f, true);
        TabStop = true;
    }

    protected override void OnMouseEnter(EventArgs e) { _survol = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _survol = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (var police = _survol ? new Font(Font, Font.Style | FontStyle.Underline) : null)
            TextRenderer.DrawText(e.Graphics, Text, police ?? Font, ClientRectangle, Theme.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
