// Le seul fichier qu'écrit le chantier des colonnes : la place choisie à la main, gardée d'un lancement à l'autre
// (BepInEx/config/fm27_colonnes_places.txt). Ni les notes ni le catalogue du jeu ne sont touchés.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FM27Explorer;

internal static class ColonnePlaces
{
    private static string Chemin => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_colonnes_places.txt");

    internal static Dictionary<string, List<string>> Lire()
    {
        try { return AutoRules.ReadLayouts(File.Exists(Chemin) ? File.ReadAllText(Chemin, Encoding.UTF8) : ""); }
        catch (Exception e)
        {
            Plugin.L.LogWarning("COLONNES places gardées illisibles : " + e.Message);
            return AutoRules.ReadLayouts("");
        }
    }

    // Écrit à côté puis remplace d'un coup : jamais de fichier à moitié écrit
    internal static void Ecrire(IReadOnlyDictionary<string, List<string>> places)
    {
        try
        {
            File.WriteAllText(Chemin + ".tmp", AutoRules.LayoutsText(places), Encoding.UTF8);
            File.Move(Chemin + ".tmp", Chemin, true);
        }
        catch (Exception e) { Plugin.L.LogWarning("COLONNES place non enregistrée : " + e.Message); }
    }
}
