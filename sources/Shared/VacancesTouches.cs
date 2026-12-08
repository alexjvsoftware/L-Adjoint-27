// Vacances par touches (essai) : raccourcis au choix, partagés entre le module du jeu et la fenêtre de réglages.
// Écrits dans fm27explorer_colonne.txt, par exemple « vacances_touche_match=AltGr+F12 » ; « aucune » : pas de touche.
using System;
using System.Collections.Generic;
using System.Linq;

namespace FM27Explorer;

internal static class VacancesTouches
{
    internal const string Aucune = "aucune";

    // Jamais une touche seule : les vacances font avancer la partie. AltGr = la touche Alt de droite.
    internal static readonly string[] Modificateurs = { "Ctrl", "Ctrl+Maj", "Ctrl+Alt", "AltGr", "AltGr+Maj", "Alt", "Alt+Maj" };

    // Écartées : F4 (Alt+F4 ferme le jeu), F9, F10 et F11 (déjà au module), et les lettres qui ne sont pas à la même
    // place sur un clavier français et anglais (le jeu donne la place de la touche, pas la lettre)
    internal static readonly string[] Touches =
    {
        "F12", "F1", "F2", "F3", "F5", "F6", "F7", "F8",
        "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "N", "O", "P", "R", "S", "T", "U", "V", "X",
    };

    // Choix de l'écran des vacances avec lesquels les touches partent. Offres, valeurs du jeu : 0 toutes acceptées,
    // 1 au prix demandé, 2 toutes refusées (par défaut : aussi pour une ligne absente ou illisible).
    internal const string CleOffres = "vacances_offres", CleListe = "vacances_liste",
                          CleTactique = "vacances_tactique", CleSelection = "vacances_selection";

    internal static int Offres(string texte) => (texte ?? "").Trim() == "0" ? 0 : (texte ?? "").Trim() == "1" ? 1 : 2;

    // Valeur de la durée dans la liste du jeu : 0 une semaine, 1 un mois, 2 prochain match
    internal static readonly (string Cle, int Option, string Defaut)[] Raccourcis =
    {
        ("vacances_touche_match", 2, "Ctrl+F12"),
        ("vacances_touche_mois", 1, "Ctrl+Maj+F12"),
        ("vacances_touche_semaine", 0, "Ctrl+Alt+F12"),
    };

    // Écriture normalisée du raccourci ; ligne absente ou vide : celui par défaut ; illisible ou interdit : aucune
    internal static string Normaliser(string texte, string defaut)
    {
        var v = (texte ?? "").Replace(" ", "");
        if (v.Length == 0) return defaut;
        int plus = v.LastIndexOf('+');
        if (plus <= 0) return Aucune;
        var modificateur = Modificateurs.FirstOrDefault(m => string.Equals(m, v.Substring(0, plus), StringComparison.OrdinalIgnoreCase));
        var touche = Touches.FirstOrDefault(t => string.Equals(t, v.Substring(plus + 1), StringComparison.OrdinalIgnoreCase));
        return modificateur == null || touche == null ? Aucune : modificateur + "+" + touche;
    }

    // « AltGr+Maj+F12 » → (« AltGr+Maj », « F12 ») ; faux pour « aucune »
    internal static bool Separer(string raccourci, out string modificateur, out string touche)
    {
        modificateur = touche = null;
        int plus = (raccourci ?? "").LastIndexOf('+');
        if (plus <= 0) return false;
        modificateur = raccourci.Substring(0, plus);
        touche = raccourci.Substring(plus + 1);
        return true;
    }

    // Exactement ces modificateurs. Sous Windows, AltGr ajoute de lui-même un Ctrl gauche : il n'est pas compté.
    internal static bool Memes(string modificateur, bool ctrlGauche, bool ctrlDroit, bool maj, bool altGauche, bool altDroit)
    {
        var tenus = new List<string>();
        if (ctrlDroit || ctrlGauche && !altDroit) tenus.Add("Ctrl");
        if (altDroit) tenus.Add("AltGr");
        if (altGauche) tenus.Add("Alt");
        if (maj) tenus.Add("Maj");
        return string.Join("+", tenus) == modificateur;
    }
}
