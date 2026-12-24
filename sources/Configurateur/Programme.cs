// Lancement de la fenêtre de réglages : retrouve le dossier du jeu sans chemin personnel.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("L'Adjoint 27 — Réglages")]
[assembly: AssemblyProduct("L'Adjoint 27")]
[assembly: AssemblyVersion("2.27.8.0")]
[assembly: AssemblyFileVersion("2.27.8.0")]

namespace FM27Reglages;

internal static class Programme
{
    // Préférences de la fenêtre seule (rien dans le dossier du jeu)
    private static string Memoire(string nom) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adjoint27", nom);

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var config = Dossier.Trouver(Environment.GetEnvironmentVariable("FM27_CONFIG_DIR"),
            Path.GetDirectoryName(Application.ExecutablePath), Retenu("dossier.txt"), Steam());
        Langue.Choisir(Langue.Normaliser(Retenu("langue.txt"), CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
        Langue.Touche = Reglages.ToucheDu(config);   // v254c : les textes nomment la touche du calcul choisie
        var fenetre = new Fenetre(config, c => Retenir("dossier.txt", c), Retenu("theme.txt"), t => Retenir("theme.txt", t),
                                  l => Retenir("langue.txt", l));
        fenetre.AssistantVu = () => Retenu("assistant.txt").Length > 0;   // v254 : assistant du premier lancement, une fois
        fenetre.AssistantFini = () => Retenir("assistant.txt", "1");
        fenetre.MajActive = () => Retenu("maj.txt") != "0";   // v254 : mise à jour disponible, coupable
        fenetre.RetenirMaj = v => Retenir("maj.txt", v ? "1" : "0");
        fenetre.ChercherMaj = MiseAJour.Chercher;
        // Changer de langue ferme la fenêtre et ouvre la suivante, déjà construite
        for (; fenetre != null; fenetre = fenetre.Suivante) Application.Run(fenetre);
    }

    private static string Retenu(string nom)
    {
        try { return File.Exists(Memoire(nom)) ? File.ReadAllText(Memoire(nom)).Trim() : ""; }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    private static void Retenir(string nom, string valeur)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Memoire(nom)));
            File.WriteAllText(Memoire(nom), valeur);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static IEnumerable<string> Steam()
    {
        foreach (var essai in new[]
        {
            new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath" },
            new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath" },
        })
        {
            string chemin = null;
            try { chemin = Registry.GetValue(essai[0], essai[1], null) as string; }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
            if (!string.IsNullOrEmpty(chemin)) yield return chemin.Replace('/', '\\');
        }
    }
}
