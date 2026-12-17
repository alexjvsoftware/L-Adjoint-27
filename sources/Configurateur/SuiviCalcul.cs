// v248 : avancement du calcul complet (F9) et du championnat (Maj+F9), lu dans fm27_calcul_etat.txt que le module
// du jeu réécrit toutes les 2 s : barre, pourcentage, temps écoulé et restant, heure de fin, conseil de ne pas jouer.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace FM27Reglages;

internal sealed class BarreCalcul : Control
{
    private int _valeur;
    internal int Valeur { get => _valeur; set { _valeur = Math.Max(0, Math.Min(100, value)); Invalidate(); } }

    internal BarreCalcul()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = Echelle.E(10);
        Margin = Echelle.Marge(0, 4, 0, 6);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Carte);
        var tout = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var fond = new SolidBrush(Theme.Trait)) g.FillRectangle(fond, tout);
        int plein = (int)Math.Round((Width - 1) * _valeur / 100.0);
        if (plein > 0) using (var accent = new SolidBrush(Theme.Accent)) g.FillRectangle(accent, new Rectangle(0, 0, plein, Height - 1));
        using (var bord = new Pen(Theme.Bordure)) g.DrawRectangle(bord, tout);
    }
}

internal static class SuiviCalcul
{
    internal const string Fichier = "fm27_calcul_etat.txt";
    internal const int Perime = 20;   // secondes sans mise à jour : le jeu ne calcule plus (fermé ou arrêté net)

    private static string T(string fr, string en) => Langue.T(fr, en);

    internal sealed class Etat
    {
        internal bool EnCours;          // une barre à montrer
        internal int Pourcent;
        internal string Ligne = "";     // texte principal
        internal string Detail = "";    // temps et conseil
        internal string Titre = "";     // ajout au titre de la fenêtre (vide : rien)
    }

    // Texte du fichier -> état affiché ; pur, essayé sans fenêtre
    internal static Etat Lire(string texte, DateTime maintenant)
    {
        var e = new Etat();
        if (string.IsNullOrWhiteSpace(texte)) { e.Ligne = T("Aucun calcul en cours.", "No calculation running."); return e; }
        var v = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var ligne in texte.Split('\n'))
        {
            int i = ligne.IndexOf('=');
            if (i > 0) v[ligne.Substring(0, i).Trim()] = ligne.Substring(i + 1).Trim();
        }
        string Val(string k) => v.TryGetValue(k, out var s) ? s : "";
        double Nombre(string k) => double.TryParse(Val(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        DateTime? Date(string k) => DateTime.TryParseExact(Val(k), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

        string quoi = Val("type") == "championnat" ? T("Relecture du championnat", "League refresh") : T("Calcul complet (F9)", "Full calculation (F9)");
        int pourcent = (int)Math.Max(0, Math.Min(100, Nombre("pourcent")));
        var maj = Date("maj");
        var fin = Date("fin");
        switch (Val("etat"))
        {
            case "en_cours":
                if (maj == null || (maintenant - maj.Value).TotalSeconds > Perime)
                {
                    e.Ligne = quoi + T($" interrompu à {pourcent} % (jeu fermé ou arrêté).", $" interrupted at {pourcent}% (game closed or stopped).");
                    return e;
                }
                e.EnCours = true;
                e.Pourcent = pourcent;
                string rang = Val("rang");
                e.Ligne = quoi + " : " + pourcent + " %" + (rang.Length > 0 && rang != "1/1" && rang != "0/0" ? T(" — étape ", " — step ") + rang : "") +
                          (Val("etape").Length > 0 ? " (" + Val("etape") + ")" : "");
                double restant = Nombre("restant_s");
                e.Detail = T("Écoulé ", "Elapsed ") + Duree(Nombre("ecoule_s")) + T(" · reste environ ", " · about ") + Duree(restant) + T("", " left") +
                           (fin != null ? T(" · fin vers ", " · ends around ") + fin.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "") + "\r\n" +
                           (Val("pause") == "1" ? T("En pause : affichez dans le jeu un écran avec des joueurs.\r\n", "Paused: show a screen with players in the game.\r\n") : "") +
                           T("Conseil : ne jouez pas (n'avancez pas les jours) pendant le calcul.", "Tip: don't play (don't advance days) during the calculation.");
                e.Titre = T($" — calcul {pourcent} %", $" — calculating {pourcent}%") + (fin != null ? T(", fin vers ", ", ends ") + fin.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "");
                return e;
            case "termine":
                e.Ligne = quoi + T(" terminé", " finished") + (fin != null ? T(" à ", " at ") + fin.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "") +
                          T(" (durée ", " (took ") + Duree(Nombre("ecoule_s")) + ").";
                return e;
            case "arrete":
                e.Ligne = quoi + T(" arrêté", " stopped") + (fin != null ? T(" à ", " at ") + fin.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "") +
                          (Val("etape").Length > 0 ? " : " + Val("etape") : "") + ".";
                return e;
            default:
                e.Ligne = T("Aucun calcul en cours.", "No calculation running.");
                return e;
        }
    }

    // 45 s, 12 min, 1 h 05
    internal static string Duree(double secondes)
    {
        if (secondes < 0) secondes = 0;
        if (secondes < 60) return ((int)Math.Round(secondes)) + " s";
        int minutes = (int)Math.Round(secondes / 60, MidpointRounding.AwayFromZero);
        if (minutes < 60) return minutes + " min";
        return (minutes / 60) + " h " + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
    }

    internal static string LireFichier(string config)
    {
        try
        {
            var chemin = Path.Combine(config ?? "", Fichier);
            return File.Exists(chemin) ? File.ReadAllText(chemin) : "";
        }
        catch { return ""; }
    }
}
