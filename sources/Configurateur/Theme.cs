// Thème clair ou sombre de la fenêtre (v242). Les contrôles de Windows (.NET Framework) n'ont pas de mode sombre et un
// rendu daté : cases, boutons, listes et onglets sont dessinés ici, avec la même palette dans les deux thèmes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FM27Reglages;

internal static class Theme
{
    internal static string[][] Choix => new[]
    {
        new[] { "auto", Langue.T("Comme Windows", "Same as Windows") }, new[] { "clair", Langue.T("Clair", "Light") },
        new[] { "sombre", Langue.T("Sombre", "Dark") },
    };

    internal static bool Sombre { get; private set; }

    private static Color P(Color clair, Color sombre) => Sombre ? sombre : clair;
    private static Color C(int r, int v, int b) => Color.FromArgb(r, v, b);

    // Palette : un nom, deux valeurs
    internal static Color Fond => P(C(243, 243, 243), C(32, 32, 32));          // fond de la fenêtre
    internal static Color Nav => P(C(235, 235, 237), C(39, 39, 39));           // colonne de gauche et barre du bas
    internal static Color Carte => P(C(255, 255, 255), C(45, 45, 45));         // sections
    internal static Color Champ => P(C(255, 255, 255), C(55, 55, 55));         // zones de saisie
    internal static Color Bouton => P(C(252, 252, 252), C(62, 62, 62));
    internal static Color Survol => P(C(238, 238, 240), C(74, 74, 74));
    internal static Color Bordure => P(C(205, 205, 210), C(88, 88, 88));
    internal static Color Trait => P(C(226, 226, 230), C(64, 64, 64));
    internal static Color Texte => P(C(28, 28, 30), C(244, 244, 244));
    internal static Color Discret => P(C(98, 98, 104), C(176, 176, 176));
    internal static Color Eteint => P(C(165, 165, 170), C(116, 116, 116));
    internal static Color Accent => P(C(0, 103, 192), C(76, 194, 255));
    internal static Color AccentSurvol => P(C(0, 84, 160), C(116, 208, 255));
    internal static Color AccentTexte => P(C(255, 255, 255), C(18, 18, 18));
    internal static Color Erreur => P(C(196, 43, 28), C(255, 138, 128));
    internal static Color Reussite => P(C(16, 124, 16), C(129, 199, 132));
    internal static Color Avert => P(C(157, 93, 0), C(252, 200, 110));

    private static readonly Dictionary<string, Font> Polices = new Dictionary<string, Font>();

    // Polices du thème, gardées (une par taille et graisse)
    internal static Font Police(float points, bool gras = false)
    {
        string cle = points.ToString(System.Globalization.CultureInfo.InvariantCulture) + (gras ? "g" : "n");
        lock (Polices)
        {
            if (!Polices.TryGetValue(cle, out var f))
            {
                try { f = new Font(gras ? "Segoe UI Semibold" : "Segoe UI", points, FontStyle.Regular, GraphicsUnit.Point); }
                catch (ArgumentException) { f = new Font(SystemFonts.MessageBoxFont.FontFamily, points, gras ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point); }
                Polices[cle] = f;
            }
            return f;
        }
    }

    // Rectangle aux coins arrondis
    internal static GraphicsPath Arrondi(Rectangle r, int rayon)
    {
        int d = Math.Max(1, rayon * 2);
        var chemin = new GraphicsPath();
        chemin.AddArc(r.Left, r.Top, d, d, 180, 90);
        chemin.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        chemin.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        chemin.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        chemin.CloseFigure();
        return chemin;
    }

    internal static string Normaliser(string choix) => choix == "clair" || choix == "sombre" ? choix : "auto";

    internal static void Choisir(string choix) => Sombre = Normaliser(choix) == "sombre" || (Normaliser(choix) == "auto" && WindowsSombre());

    internal static bool WindowsSombre()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
        catch (System.Security.SecurityException) { return false; }
        catch (System.IO.IOException) { return false; }
    }

    // Les panneaux qui défilent se redessinent sans passer par l'écran : plus de saccades au défilement
    private static readonly System.Reflection.PropertyInfo Tampon =
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    // Couleurs de chaque contrôle, selon le thème choisi
    internal static void Habiller(Control c)
    {
        if (Tampon != null && (c is ScrollableControl || c is TabPage || c is Form))
        {
            try { Tampon.SetValue(c, true, null); } catch { }
        }
        switch (c)
        {
            case Form f:
                f.BackColor = Fond;
                f.ForeColor = Texte;
                break;
            case TabPage page:
                page.UseVisualStyleBackColor = false;
                page.BackColor = Fond;
                page.ForeColor = Texte;
                break;
            case CarteSection carte:
                carte.BackColor = Carte;
                carte.ForeColor = Texte;
                break;
            case Encadre _:
                break;
            case Bande bande:
                bande.BackColor = Nav;
                bande.ForeColor = Texte;
                bande.Invalidate();
                break;
            case FlowLayoutPanel nav when "nav".Equals(nav.Tag):
                nav.BackColor = Nav;
                break;
            case Pastille pastille:
                // le bouton montre la couleur choisie : seul le code à côté suit le thème
                foreach (Control enfant in pastille.Controls)
                    if (enfant is TextBox code) Habiller(code);
                pastille.Peindre();
                return;
            case BoutonTheme _:
                break;
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = Bordure;
                b.BackColor = Bouton;
                b.ForeColor = Texte;
                break;
            case TextBox t when "sans-bord".Equals(t.Tag):
                t.BorderStyle = BorderStyle.None;
                t.BackColor = Champ;
                t.ForeColor = Texte;
                break;
            case TextBox t:
                t.BorderStyle = BorderStyle.FixedSingle;
                t.BackColor = Champ;
                t.ForeColor = Texte;
                break;
            case MaskedTextBox date:   // v250 : champs de date (calendrier, prépa) : plus de blanc en thème sombre
                date.BorderStyle = BorderStyle.FixedSingle;
                date.BackColor = Champ;
                date.ForeColor = Texte;
                break;
            case ComboBox liste:
                liste.FlatStyle = FlatStyle.Flat;
                liste.BackColor = Champ;
                liste.ForeColor = Texte;
                break;
            case ListView vue:
                vue.BackColor = Champ;
                vue.ForeColor = Texte;
                vue.BorderStyle = BorderStyle.FixedSingle;
                break;
            case CaseTheme _:
                c.ForeColor = Texte;
                break;
            case Label etat when "erreur".Equals(etat.Tag) || "reussite".Equals(etat.Tag) || "avert".Equals(etat.Tag) || "discret".Equals(etat.Tag):
                etat.ForeColor = "erreur".Equals(etat.Tag) ? Erreur : "reussite".Equals(etat.Tag) ? Reussite : "avert".Equals(etat.Tag) ? Avert : Discret;
                break;
            case Label note when "note".Equals(note.Tag) || "detail".Equals(note.Tag):
                note.ForeColor = Discret;
                break;
            case LienPlus lien:
                lien.ForeColor = Accent;
                break;
            case Label titre when "titre".Equals(titre.Tag):
                titre.ForeColor = Texte;
                break;
            case ChampRecherche recherche:
                recherche.Habiller();
                return;
            case BandeOnglets bande:
                bande.Habiller();
                break;
        }
        Defilement(c);
        foreach (Control enfant in c.Controls) Habiller(enfant);
        c.Invalidate();
    }

    // Barres de défilement, quand la fenêtre Windows du contrôle existe déjà (sinon à sa création)
    internal static void Defilement(Control c)
    {
        if (!c.IsHandleCreated || !(c is ComboBox || (c is TextBox t && t.Multiline) || (c is ScrollableControl d && d.AutoScroll) || c is ListView)) return;
        SetWindowTheme(c.Handle, Sombre ? (c is ComboBox ? "DarkMode_CFD" : "DarkMode_Explorer") : "Explorer", null);
    }

    // Barre de titre (Windows 10 récent et Windows 11 ; sans effet ailleurs)
    internal static void Barre(Form f)
    {
        if (!f.IsHandleCreated) return;
        int valeur = Sombre ? 1 : 0;
        try
        {
            DwmSetWindowAttribute(f.Handle, 20, ref valeur, sizeof(int));
            SetWindowPos(f.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37);   // cadre redessiné, sans bouger ni activer
        }
        catch (DllNotFoundException) { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr fenetre, int attribut, ref int valeur, int taille);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr fenetre, string application, string classes);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr fenetre, IntPtr apres, int x, int y, int largeur, int hauteur, uint options);
}

// Grisés, les textes de Windows deviennent illisibles sur fond sombre
internal sealed class TexteTheme : Label
{
    // Trouvé par la recherche : fond teinté, texte à la couleur d'accent
    internal bool Surligne;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Surligne && Enabled)
        {
            using (var teinte = new SolidBrush(Color.FromArgb(46, Theme.Accent))) e.Graphics.FillRectangle(teinte, ClientRectangle);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Accent,
                TextFormatFlags.WordBreak | TextFormatFlags.Left | (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.VerticalCenter : TextFormatFlags.Top));
            return;
        }
        if (Enabled) { base.OnPaint(e); return; }
        var drapeaux = TextFormatFlags.WordBreak | (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.VerticalCenter : TextFormatFlags.Top);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Eteint, drapeaux);
    }
}

// Bouton à coins arrondis ; « Principal » : le bouton d'action, plein, à la couleur d'accent
internal sealed class BoutonTheme : Button
{
    private bool _survol, _appui;
    internal bool Principal;

    internal BoutonTheme()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Padding = Echelle.Marge(12, 4, 12, 4);
        MinimumSize = new Size(0, Echelle.E(32));
        Margin = Echelle.Marge(4, 4, 4, 4);
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _survol = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _survol = _appui = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _appui = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _appui = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fond, texte, bord;
        if (!Enabled) { fond = Theme.Trait; texte = Theme.Eteint; bord = Theme.Trait; }
        else if (Principal) { fond = _appui || _survol ? Theme.AccentSurvol : Theme.Accent; texte = Theme.AccentTexte; bord = fond; }
        else { fond = _appui ? Theme.Trait : _survol ? Theme.Survol : Theme.Bouton; texte = Theme.Texte; bord = Theme.Bordure; }
        using (var chemin = Theme.Arrondi(r, Echelle.E(6)))
        {
            using (var b = new SolidBrush(fond)) g.FillPath(b, chemin);
            using (var p = new Pen(bord)) g.DrawPath(p, chemin);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Theme.Accent, 2f)) g.DrawPath(p, Theme.Arrondi(new Rectangle(2, 2, Width - 5, Height - 5), Echelle.E(5)));
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, texte,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

// Case à cocher à coins arrondis, à la couleur d'accent
internal sealed class CaseTheme : CheckBox
{
    private bool _survol;
    private bool _surligne;

    internal bool Surligne { get => _surligne; set { _surligne = value; Invalidate(); } }

    internal CaseTheme()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _survol = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _survol = false; Invalidate(); base.OnMouseLeave(e); }

    // La case dessinée ici est plus large que celle de Windows : la taille tient compte du texte, à la ligne si la place manque
    public override Size GetPreferredSize(Size proposee)
    {
        int debut = Echelle.E(18) + Echelle.E(8);
        int dispo = MaximumSize.Width > 0 ? Math.Max(Echelle.E(60), MaximumSize.Width - debut) : 10000;
        var texte = TextRenderer.MeasureText(Text, Font, new Size(dispo, 0), TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.NoPadding);
        return new Size(debut + texte.Width + Echelle.E(6), Math.Max(texte.Height + Echelle.E(8), Echelle.E(26)));
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cote = Echelle.E(18);
        var boite = new Rectangle(Echelle.E(1), (Height - cote) / 2, cote - 1, cote - 1);
        Color fond = Checked ? (Enabled ? Theme.Accent : Theme.Eteint) : (Enabled ? Theme.Champ : Theme.Trait);
        Color bord = Checked ? fond : (!Enabled ? Theme.Trait : _survol ? Theme.Accent : Theme.Discret);
        using (var chemin = Theme.Arrondi(boite, Echelle.E(4)))
        {
            using (var b = new SolidBrush(fond)) g.FillPath(b, chemin);
            using (var p = new Pen(bord, 1.4f)) g.DrawPath(p, chemin);
        }
        if (Checked)
        {
            using (var trait = new Pen(Theme.AccentTexte, Echelle.E(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(trait, new[]
                {
                    new PointF(boite.Left + cote * 0.22f, boite.Top + cote * 0.52f), new PointF(boite.Left + cote * 0.42f, boite.Top + cote * 0.72f),
                    new PointF(boite.Left + cote * 0.78f, boite.Top + cote * 0.30f),
                });
        }
        int debut = cote + Echelle.E(8);
        var zone = new Rectangle(debut, 0, Math.Max(1, Width - debut), Height);
        if (_surligne)
            using (var teinte = new SolidBrush(Color.FromArgb(46, Theme.Accent))) g.FillRectangle(teinte, zone);
        TextRenderer.DrawText(g, Text, Font, zone, !Enabled ? Theme.Eteint : _surligne ? Theme.Accent : ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
        if (Focused && ShowFocusCues)
            using (var p = new Pen(Theme.Accent, 1.5f) { DashStyle = DashStyle.Dot }) g.DrawPath(p, Theme.Arrondi(new Rectangle(0, 1, Width - 2, Height - 3), Echelle.E(4)));
    }
}

internal sealed class ListeTheme : ComboBox
{
    private const int WM_PAINT = 0x000F, WM_PRINTCLIENT = 0x0318;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_PAINT)
            using (var g = Graphics.FromHwnd(Handle)) Dessiner(g);
        else if (m.Msg == WM_PRINTCLIENT && m.WParam != IntPtr.Zero)
            using (var g = Graphics.FromHdc(m.WParam)) Dessiner(g);
    }

    private void Dessiner(Graphics g)
    {
        var tout = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var fond = new SolidBrush(Enabled ? Theme.Champ : Theme.Trait)) g.FillRectangle(fond, 0, 0, Width, Height);
        using (var bord = new Pen(Focused ? Theme.Accent : Theme.Bordure)) g.DrawRectangle(bord, tout);
        int fleche = Echelle.E(24);
        var couleur = Enabled ? Theme.Texte : Theme.Eteint;
        TextRenderer.DrawText(g, SelectedItem?.ToString() ?? "", Font, new Rectangle(Echelle.E(6), 0, Width - fleche - Echelle.E(6), Height), couleur,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        int x = Width - fleche / 2 - Echelle.E(2), y = Height / 2, p = Echelle.E(4);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var trait = new Pen(couleur, Echelle.E(1) + 0.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLines(trait, new[] { new Point(x - p, y - p / 2), new Point(x, y + p / 2), new Point(x + p, y - p / 2) });
    }
}

// Onglets dessinés ici. « Masquee » : pas de bandeau, la colonne de navigation en tient lieu
internal sealed class BandeOnglets : TabControl
{
    private IntPtr _police;
    internal bool Masquee;

    internal BandeOnglets()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    internal void Habiller()
    {
        UpdateStyles();
        Police();
        Invalidate();
    }

    // Dessiné ici, le contrôle ne reçoit plus la police de .NET : sans elle, Windows calcule des onglets trop étroits
    private void Police()
    {
        if (!IsHandleCreated) return;
        if (_police == IntPtr.Zero) _police = Font.ToHfont();
        SendMessage(Handle, 0x0030, _police, (IntPtr)1);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Police();
    }

    protected override void Dispose(bool tout)
    {
        base.Dispose(tout);
        if (_police != IntPtr.Zero) { DeleteObject(_police); _police = IntPtr.Zero; }
    }

    // TCM_ADJUSTRECT : sans bandeau, les pages prennent toute la place
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x1328 && Masquee && !DesignMode) { m.Result = (IntPtr)1; return; }
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr fenetre, int message, IntPtr w, IntPtr l);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr objet);

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Fond);
        if (Masquee || TabCount == 0) return;
        for (int i = 0; i < TabCount; i++)
        {
            var r = GetTabRect(i);
            bool choisi = i == SelectedIndex;
            TextRenderer.DrawText(g, TabPages[i].Text, Font, r, !Enabled ? Theme.Eteint : choisi ? Theme.Texte : Theme.Discret,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (choisi)
                using (var trait = new SolidBrush(Theme.Accent)) g.FillRectangle(trait, r.Left + Echelle.E(8), r.Bottom - Echelle.E(3), r.Width - Echelle.E(16), Echelle.E(3));
        }
        using (var ligne = new Pen(Theme.Trait))
            g.DrawLine(ligne, 0, ItemSize.Height + Echelle.E(3), Width, ItemSize.Height + Echelle.E(3));
    }
}
