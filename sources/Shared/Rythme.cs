// Rythme du calcul automatique des notes. Partagé entre le plugin et la fenêtre de réglages : aucune
// dépendance au jeu ni à une version de .NET.
using System;

namespace FM27Explorer;

internal static class Rythme
{
    internal const string Hebdomadaire = "1s";
    internal static readonly string[] Codes = { "1s", "2s", "1m", "3m", "6m", "1a" };
    internal static readonly string[] Libelles =
        { "chaque semaine", "toutes les 2 semaines", "chaque mois", "tous les 3 mois", "tous les 6 mois", "chaque année" };

    // Valeur du réglage « frequence » ; absente ou inconnue : chaque semaine
    internal static string Lire(string valeur)
    {
        var v = (valeur ?? "").Trim().ToLowerInvariant();
        return Array.IndexOf(Codes, v) >= 0 ? v : Hebdomadaire;
    }

    internal static string Libelle(string code) => Libelles[Array.IndexOf(Codes, Lire(code))];

    // Prochaine date du jeu où le calcul revient. Semaines : le jour choisi, 1 ou 2 fois après le dernier calcul.
    // Mois : le jour choisi le plus proche de la date anniversaire (de 3 jours avant à 3 jours après).
    internal static DateTime Prochaine(DateTime dernier, DayOfWeek jour, string code)
    {
        var d = dernier.Date;
        code = Lire(code);
        if (code[1] == 's')
        {
            int ecart = ((int)jour - (int)d.DayOfWeek + 7) % 7;
            return d.AddDays((ecart == 0 ? 7 : ecart) + 7 * (code[0] - '1'));
        }
        int mois = code == "1a" ? 12 : code[0] - '0';
        var depart = d.AddMonths(mois).AddDays(-3);
        return depart.AddDays(((int)jour - (int)depart.DayOfWeek + 7) % 7);
    }
}
