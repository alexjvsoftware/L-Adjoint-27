// Vrai calendrier (v240c) pour remplir les phases : deux mois côte à côte, semaines du lundi au dimanche. On clique le premier
// jour, puis le dernier : la plage se colore. Les phases déjà posées apparaissent en bandes de couleur sous chaque jour
// (équipe 1 en bleu, équipe 2 en vert, jeunes en orange) sur les semaines qu'elles touchent. Dessiné à la main pour suivre le
// thème clair ou sombre de la fenêtre ; flèches pour changer de mois (la molette fait défiler l'onglet).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal sealed class VueCalendrier : Control
{
    internal static readonly Color[] CouleursEquipes = { Color.FromArgb(70, 130, 230), Color.FromArgb(80, 180, 100), Color.FromArgb(235, 150, 50) };

    private DateTime _mois = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);   // mois de gauche
    private DateTime? _debut, _fin;
    private bool _attente;   // un premier jour est posé, la fin est attendue
    private Func<IEnumerable<CalendarPhase>> _phases = () => Enumerable.Empty<CalendarPhase>();

    internal event Action Selection;

    // Date du jeu (lue dans l'état du module) : son jour est cerclé ; null : rien
    internal DateTime? DateJeu { get; set; }

    internal VueCalendrier()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Width = Echelle.E(640);
        Height = Echelle.E(262);
        TabStop = true;
    }

    internal DateTime? Debut => _debut;
    internal DateTime? Fin => _fin;
    internal DateTime Mois => _mois;

    internal void Phases(Func<IEnumerable<CalendarPhase>> source) { _phases = source ?? (() => Enumerable.Empty<CalendarPhase>()); Invalidate(); }

    // Plage montrée sans rien demander à la personne (champs de dates, ligne choisie dans la liste)
    internal void Definir(DateTime? debut, DateTime? fin)
    {
        _debut = debut?.Date; _fin = fin?.Date; _attente = false;
        if (_debut.HasValue && !Affiche(_debut.Value)) AllerA(_debut.Value);
        Invalidate();
    }

    internal void AllerA(DateTime jour) { _mois = new DateTime(jour.Year, jour.Month, 1); Invalidate(); }

    internal void MoisSuivant(int n) { _mois = _mois.AddMonths(n); Invalidate(); }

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
        Invalidate();
        Selection?.Invoke();
    }

    // ---- Géométrie ------------------------------------------------------------------------------

    private int Pad => Echelle.E(6);
    private int Titre => Echelle.E(28);
    private int Jours => Echelle.E(20);
    private int Legende => Echelle.E(24);
    private int LargeurMois => (Width - 3 * Pad) / 2;
    private int XMois(int i) => Pad + i * (LargeurMois + Pad);
    private int YGrille => Pad + Titre + Jours;
    private int HauteurCase => Math.Max(Echelle.E(16), (Height - YGrille - Legende - Pad) / 6);
    private int LargeurCase => LargeurMois / 7;

    private Rectangle? Fleche(bool gauche) =>
        gauche ? new Rectangle(XMois(0), Pad, Echelle.E(30), Titre) : new Rectangle(XMois(1) + LargeurMois - Echelle.E(30), Pad, Echelle.E(30), Titre);

    // Rectangle d'un jour si son mois est affiché
    internal Rectangle? Cellule(DateTime jour)
    {
        jour = jour.Date;
        for (int i = 0; i < 2; i++)
        {
            var mois = _mois.AddMonths(i);
            if (jour.Year != mois.Year || jour.Month != mois.Month) continue;
            int index = ((int)new DateTime(mois.Year, mois.Month, 1).DayOfWeek + 6) % 7 + jour.Day - 1;
            return new Rectangle(XMois(i) + (index % 7) * LargeurCase, YGrille + (index / 7) * HauteurCase, LargeurCase, HauteurCase);
        }
        return null;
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
            int jour = index - ((int)new DateTime(mois.Year, mois.Month, 1).DayOfWeek + 6) % 7 + 1;
            if (jour >= 1 && jour <= DateTime.DaysInMonth(mois.Year, mois.Month)) return new DateTime(mois.Year, mois.Month, jour);
        }
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (Fleche(true).Value.Contains(e.Location)) { MoisSuivant(-1); return; }
        if (Fleche(false).Value.Contains(e.Location)) { MoisSuivant(1); return; }
        var jour = JourEn(e.Location);
        if (jour.HasValue) Clic(jour.Value);
    }

    // v241e : plus de changement de mois à la molette (elle fait défiler l'onglet) ; les flèches et les boutons restent

    // ---- Dessin ----------------------------------------------------------------------------------

    private static Color Fond => Theme.Sombre ? Theme.Champ : Color.White;
    private static Color Encre => Theme.Sombre ? Theme.Texte : Color.Black;
    private static Color Pale => Theme.Sombre ? Theme.Discret : Color.FromArgb(110, 110, 110);
    private static Color Plage => Theme.Sombre ? Color.FromArgb(38, 82, 120) : Color.FromArgb(200, 224, 250);
    private static Color Cadre => Theme.Sombre ? Theme.Bordure : Color.FromArgb(180, 180, 180);

    private static string[] NomsJours() =>
        Enumerable.Range(0, 7).Select(i => Culture.DateTimeFormat.GetShortestDayName((DayOfWeek)((i + 1) % 7))).ToArray();

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Fond);
        var phases = _phases().ToList();
        var jours = NomsJours();
        var droite = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        using (var cadre = new Pen(Cadre)) g.DrawRectangle(cadre, 0, 0, Width - 1, Height - 1);
        for (int i = 0; i < 2; i++)
        {
            var mois = _mois.AddMonths(i);
            var titre = Culture.TextInfo.ToTitleCase(mois.ToString("MMMM yyyy", Culture));
            using (var gras = new Font(Font, FontStyle.Bold))
                TextRenderer.DrawText(g, titre, gras, new Rectangle(XMois(i), Pad, LargeurMois, Titre), Encre, droite);
            for (int c = 0; c < 7; c++)
                TextRenderer.DrawText(g, jours[c], Font, new Rectangle(XMois(i) + c * LargeurCase, Pad + Titre, LargeurCase, Jours), Pale, droite);
            for (int d = 1; d <= DateTime.DaysInMonth(mois.Year, mois.Month); d++)
            {
                var jour = new DateTime(mois.Year, mois.Month, d);
                var r = Cellule(jour).Value;
                bool dedans = _debut.HasValue && _fin.HasValue && jour >= _debut && jour <= _fin;
                if (dedans) using (var b = new SolidBrush(Plage)) g.FillRectangle(b, r);
                using (var ligne = new Pen(Theme.Sombre ? Color.FromArgb(52, 52, 52) : Color.FromArgb(232, 232, 232)))
                    g.DrawLine(ligne, r.X, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
                var lundi = CalendarPhases.LastMonday(jour);
                for (int t = 0; t < 3; t++)
                {
                    var equipe = CalendarPhases.Teams[t];
                    if (!phases.Any(p => p.Team == equipe && CalendarPhases.FirstMonday(p.Start) <= lundi && lundi <= CalendarPhases.LastMonday(p.End))) continue;
                    using (var b = new SolidBrush(CouleursEquipes[t]))
                        g.FillRectangle(b, r.X + 1, r.Bottom - Echelle.E(4) * (3 - t) - 1, r.Width - 1, Echelle.E(3));
                }
                if (DateJeu.HasValue && jour == DateJeu.Value.Date)
                    using (var auj = new Pen(Pale)) g.DrawRectangle(auj, r.X + 2, r.Y + 2, r.Width - 5, r.Height - 5);
                if (jour == _debut || jour == _fin)
                    using (var accent = new Pen(Theme.Sombre ? Theme.Accent : Color.FromArgb(0, 102, 204), 2)) g.DrawRectangle(accent, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                TextRenderer.DrawText(g, d.ToString(CultureInfo.InvariantCulture), Font, new Rectangle(r.X, r.Y, r.Width, r.Height - Echelle.E(13)), jour.DayOfWeek == DayOfWeek.Sunday ? Pale : Encre, droite);
            }
        }
        using (var grand = new Font(Font.FontFamily, 14f, FontStyle.Bold))
        {
            TextRenderer.DrawText(g, "‹", grand, Fleche(true).Value, Encre, droite);
            TextRenderer.DrawText(g, "›", grand, Fleche(false).Value, Encre, droite);
        }
        // Légende
        int x = Pad, y = Height - Legende - Pad + Echelle.E(4);
        string[] noms = { T("Équipe 1", "First team"), T("Équipe 2", "Second team"), T("Jeunes", "Youth") };
        for (int t = 0; t < 3; t++)
        {
            using (var b = new SolidBrush(CouleursEquipes[t])) g.FillRectangle(b, x, y + Echelle.E(4), Echelle.E(14), Echelle.E(8));
            var taille = TextRenderer.MeasureText(noms[t], Font);
            TextRenderer.DrawText(g, noms[t], Font, new Point(x + Echelle.E(18), y), Encre);
            x += Echelle.E(18) + taille.Width + Echelle.E(16);
        }
        using (var b = new SolidBrush(Plage)) g.FillRectangle(b, x, y + Echelle.E(2), Echelle.E(14), Echelle.E(12));
        TextRenderer.DrawText(g, T("Plage choisie (cliquez le premier puis le dernier jour)", "Chosen range (click the first then the last day)"), Font, new Point(x + Echelle.E(18), y), Pale);
    }
}
