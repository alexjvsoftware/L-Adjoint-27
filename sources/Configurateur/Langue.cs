// Langue de la fenêtre : français (d'origine) ou anglais. Chaque texte est écrit dans les deux langues là où il
// sert ; changer de langue reconstruit la fenêtre. Les fichiers du jeu et les valeurs écrites ne changent pas.
using System.Globalization;

namespace FM27Reglages;

internal static class Langue
{
    internal static bool Anglais { get; private set; }

    // Choix retenu ; sans choix : français sur un Windows en français, anglais ailleurs
    internal static string Normaliser(string choix, string windows) =>
        choix == "fr" || choix == "en" ? choix : windows == "fr" ? "fr" : "en";

    internal static void Choisir(string code) => Anglais = code == "en";

    internal static string T(string fr, string en) => Anglais ? en : fr;

    // Pour les dates et les nombres affichés
    internal static CultureInfo Culture => CultureInfo.GetCultureInfo(Anglais ? "en-GB" : "fr-FR");
}
