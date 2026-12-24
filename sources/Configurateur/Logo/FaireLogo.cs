// v254h : fabrique, à partir de MarqueDessin.cs, l'icône du .exe (Logo/Adjoint27.ico) et les images de la publication.
// À relancer seulement si le logo change ; l'icône produite est rangée dans les sources pour garder la construction
// reproductible. Usage : FaireLogo.exe <chemin de l'icône .ico> <dossier des images PNG>
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace FM27Reglages;

internal static class FaireLogo
{
    private static readonly int[] Tailles = { 16, 20, 24, 32, 40, 48, 64, 256 };

    private static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("Usage : FaireLogo.exe <icone.ico> <dossier des images>"); return 2; }
        File.WriteAllBytes(args[0], Icone());
        Directory.CreateDirectory(args[1]);
        Png(Path.Combine(args[1], "logo_icone_512.png"), 512, 512, (g, r) => MarqueDessin.AvecFond(g, r));
        Png(Path.Combine(args[1], "logo_bleu_512.png"), 512, 512, (g, r) => MarqueDessin.SansFond(g, r, MarqueDessin.Bleu));
        Png(Path.Combine(args[1], "logo_blanc_512.png"), 512, 512, (g, r) => MarqueDessin.SansFond(g, r, Color.White));
        Nom(Path.Combine(args[1], "logo_nom_fond_clair.png"), MarqueDessin.Bleu, Color.FromArgb(28, 28, 30));
        Nom(Path.Combine(args[1], "logo_nom_fond_fonce.png"), Color.White, Color.White);
        Console.WriteLine("OK " + args[0]);
        return 0;
    }

    // Une image par taille : BMP 32 bits (avec masque) jusqu'à 64 px, PNG pour 256 px, comme les icônes de Windows
    private static byte[] Icone()
    {
        var images = new byte[Tailles.Length][];
        for (int i = 0; i < Tailles.Length; i++)
            using (var bmp = Dessin(Tailles[i], Tailles[i], (g, r) => MarqueDessin.AvecFond(g, r)))
                images[i] = Tailles[i] >= 256 ? EnPng(bmp) : EnDib(bmp);
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write((short)0); w.Write((short)1); w.Write((short)Tailles.Length);
        int position = 6 + 16 * Tailles.Length;
        for (int i = 0; i < Tailles.Length; i++)
        {
            int t = Tailles[i];
            w.Write((byte)(t >= 256 ? 0 : t)); w.Write((byte)(t >= 256 ? 0 : t)); w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32); w.Write(images[i].Length); w.Write(position);
            position += images[i].Length;
        }
        foreach (var image in images) w.Write(image);
        return m.ToArray();
    }

    private static byte[] EnDib(Bitmap bmp)
    {
        int t = bmp.Width, ligneMasque = ((t + 31) / 32) * 4;
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write(40); w.Write(t); w.Write(t * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(t * t * 4 + ligneMasque * t); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = t - 1; y >= 0; y--)
            for (int x = 0; x < t; x++)
            {
                var c = bmp.GetPixel(x, y);
                w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
            }
        for (int y = t - 1; y >= 0; y--)
        {
            var ligne = new byte[ligneMasque];
            for (int x = 0; x < t; x++) if (bmp.GetPixel(x, y).A == 0) ligne[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(ligne);
        }
        return m.ToArray();
    }

    private static byte[] EnPng(Bitmap bmp)
    {
        using var m = new MemoryStream();
        bmp.Save(m, ImageFormat.Png);
        return m.ToArray();
    }

    private static Bitmap Dessin(int l, int h, Action<Graphics, RectangleF> dessiner)
    {
        var bmp = new Bitmap(l, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); dessiner(g, new RectangleF(0, 0, l, h)); }
        return bmp;
    }

    private static void Png(string chemin, int l, int h, Action<Graphics, RectangleF> dessiner)
    {
        using var bmp = Dessin(l, h, dessiner);
        bmp.Save(chemin, ImageFormat.Png);
    }

    // Le logo et « L'Adjoint 27 » côte à côte, fond transparent
    private static void Nom(string chemin, Color encre, Color texte)
    {
        const int haut = 240, marque = 200, ecart = 36, bord = 20;
        using var police = new Font("Segoe UI Semibold", 110f, FontStyle.Regular, GraphicsUnit.Pixel);
        SizeF taille;
        using (var mesure = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(mesure))
            taille = g.MeasureString("L'Adjoint 27", police, PointF.Empty, StringFormat.GenericTypographic);
        int largeur = bord + marque + ecart + (int)Math.Ceiling(taille.Width) + bord;
        Png(chemin, largeur, haut, (g, r) =>
        {
            MarqueDessin.SansFond(g, new RectangleF(bord, (haut - marque) / 2f, marque, marque), encre);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var b = new SolidBrush(texte);
            g.DrawString("L'Adjoint 27", police, b, new PointF(bord + marque + ecart, (haut - taille.Height) / 2f), StringFormat.GenericTypographic);
        });
    }
}
