// v254h : logo de L'Adjoint 27 (piste D, choisie le 24/12/2026) : un A dont la barre est un ballon.
// Dessiné dans un carré de 64 × 64 mis à l'échelle de la zone demandée. Seule source du dessin : la fenêtre (en-tête,
// repli de l'icône) et l'outil Logo/FaireLogo.cs (icône du .exe Logo/Adjoint27.ico, images de la publication).
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FM27Reglages;

internal static class MarqueDessin
{
    internal static readonly Color Bleu = Color.FromArgb(0, 103, 192), BleuFonce = Color.FromArgb(0, 62, 128), Ambre = Color.FromArgb(255, 178, 26);

    // Icône de l'appli : carré arrondi bleu (dégradé), A blanc, ballon ambre
    internal static void AvecFond(Graphics g, RectangleF zone)
    {
        var etat = Preparer(g, zone);
        using (var carre = Arrondi(0.5f, 0.5f, 63f, 63f, 15.75f))
        using (var fond = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 64), Bleu, BleuFonce))
            g.FillPath(fond, carre);
        Lettre(g, Color.White, 8f, new PointF(17, 50), new PointF(32, 13), new PointF(47, 50), new PointF(32, 38), 5.5f);
        g.Restore(etat);
    }

    // Sans fond : A de la couleur donnée (bleu sur fond clair, blanc sur fond foncé), ballon ambre
    internal static void SansFond(Graphics g, RectangleF zone, Color encre)
    {
        var etat = Preparer(g, zone);
        Lettre(g, encre, 9f, new PointF(10, 56), new PointF(32, 8), new PointF(54, 56), new PointF(32, 39), 7.5f);
        g.Restore(etat);
    }

    private static GraphicsState Preparer(Graphics g, RectangleF zone)
    {
        var etat = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(zone.X, zone.Y);
        g.ScaleTransform(zone.Width / 64f, zone.Height / 64f);
        return etat;
    }

    private static void Lettre(Graphics g, Color encre, float epaisseur, PointF gauche, PointF sommet, PointF droite, PointF ballon, float rayon)
    {
        using (var trait = new Pen(encre, epaisseur) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(trait, new[] { gauche, sommet, droite });
        using (var b = new SolidBrush(Ambre))
            g.FillEllipse(b, ballon.X - rayon, ballon.Y - rayon, rayon * 2, rayon * 2);
    }

    private static GraphicsPath Arrondi(float x, float y, float l, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + l - d, y, d, d, 270, 90);
        p.AddArc(x + l - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
