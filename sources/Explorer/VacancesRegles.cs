// Vacances par touches (v244) : décisions pures, sans appel au jeu, vérifiées par ReglesHarness.
// Les durées sont lues dans la liste du jeu, vues sous la forme
// {DisplayValue=System.String:Next match (11/21/26),PropertyValue=SI.Core.DynamicNumber:2}
// La preuve que le jeu a pris la durée : son texte de retour devient celui de l'élément choisi (toute langue).
using System;
using System.Collections.Generic;

namespace FM27Explorer;

internal static class VacancesRegles
{
    internal const int Semaine = 0, Mois = 1, ProchainMatch = 2;
    private const string Prefixe = "System.String:";
    private const string DebutTexte = "DisplayValue=" + Prefixe;
    private const string FinTexte = ",PropertyValue=SI.Core.DynamicNumber:";

    internal static string Nom(int option) =>
        option == Semaine ? "une semaine" : option == Mois ? "un mois" : "prochain match";

    // Rang de l'élément qui porte cette valeur dans la liste du jeu, -1 s'il n'y est pas
    internal static int Rang(IReadOnlyList<string> elements, int option)
    {
        if (elements == null) return -1;
        for (int i = 0; i < elements.Count; i++)
            if (elements[i] != null && elements[i].EndsWith(FinTexte + option + "}", StringComparison.Ordinal)) return i;
        return -1;
    }

    internal static string TexteElement(string element)
    {
        if (element == null) return null;
        int debut = element.IndexOf(DebutTexte, StringComparison.Ordinal);
        int fin = element.LastIndexOf(FinTexte, StringComparison.Ordinal);
        if (debut < 0 || fin < debut + DebutTexte.Length) return null;
        var texte = element.Substring(debut + DebutTexte.Length, fin - debut - DebutTexte.Length);
        return texte.Length == 0 ? null : texte;
    }

    internal static string TexteRetour(string valeur) =>
        valeur != null && valeur.StartsWith(Prefixe, StringComparison.Ordinal) ? valeur.Substring(Prefixe.Length) : null;

    // Sans les deux textes, ou s'ils diffèrent : le départ n'est pas envoyé
    internal static bool DureePrise(string retour, string element)
    {
        var voulu = TexteElement(element);
        return voulu != null && string.Equals(TexteRetour(retour), voulu, StringComparison.Ordinal);
    }

    // null = rien ne s'oppose au départ ; sinon { français, anglais }. peut / enVacances : null quand le jeu ne répond pas.
    internal static string[] Refus(bool? peut, bool? enVacances, long depuisDernierMs, bool enCours)
    {
        if (enCours) return new[] { "un départ est déjà en cours", "a departure is already under way" };
        if (depuisDernierMs < 30000) return new[] { "attendez 30 secondes entre deux départs", "wait 30 seconds between two departures" };
        if (enVacances == null) return new[] { "le jeu ne dit pas si le manager est en vacances (partie chargée ?)", "the game does not say whether the manager is on holiday (save loaded?)" };
        if (enVacances == true) return new[] { "le manager est déjà en vacances", "the manager is already on holiday" };
        if (peut == false) return new[] { "le jeu refuse les vacances en ce moment", "the game does not allow a holiday right now" };
        return null;
    }

    // Le jour d'un match, aucune durée : « prochain match » ne ramène pas le manager et « un mois » ne part pas.
    // « prochain match » exige en plus que la date se lise (aujourdhui == false).
    internal static bool MatchRefuse(int option, bool? aujourdhui) =>
        option == ProchainMatch ? aujourdhui != false : aujourdhui == true;

    // Le départ demande deux appuis sur la même touche
    internal const long ConfirmationMs = 8000;

    internal static bool Confirme(int option, int attendue, long depuisMs) =>
        option == attendue && depuisMs >= 0 && depuisMs <= ConfirmationMs;

    // v245d : l'écran des vacances du jeu n'est lié que pendant un appui. Le 11/12, avec ses liaisons gardées
    // ouvertes toute la partie, le jeu n'a plus chargé aucun écran après un retour de vacances le jour d'un match ;
    // le même retour par l'écran du jeu, sans ces liaisons, n'a rien bloqué.
    // Attente des valeurs après la liaison, au plus :
    internal const long AttenteLiaisonMs = 3000;

    // Vrai : plus rien n'est en cours (ni demande, ni départ, ni second appui attendu) : refermer les liaisons
    internal static bool Refermer(int etape, bool demandeEnCours, int attendue, long depuisAttenteMs) =>
        etape == 0 && !demandeEnCours && (attendue < 0 || depuisAttenteMs < 0 || depuisAttenteMs > ConfirmationMs);

    // Les choix voulus, tels que le jeu les relit. Les touches ne postulent jamais à un poste.
    internal static string Nombre(int n) => "SI.Core.DynamicNumber:" + n;

    internal static string Oui(bool v) => v ? "System.Boolean:True" : "System.Boolean:False";

    // Ce qui peut coûter un joueur ou le poste doit être relu tel quel, sinon rien ne part. « Joueurs listés
    // seulement » ne compte que si des offres peuvent être acceptées (le jeu l'ignore quand tout est refusé).
    internal static bool ReglagesSurs(int offresVoulues, bool listeVoulue, string offres, string liste, string candidatures) =>
        offres == Nombre(offresVoulues) && candidatures == Oui(false) && (offresVoulues == 2 || liste == Oui(listeVoulue));

    // Résumé affiché au premier appui
    internal static string Resume(int offres, bool liste, bool tactique, bool selection, bool anglais)
    {
        var t = offres == 0 ? (anglais ? "all offers accepted" : "toutes les offres acceptées")
              : offres == 1 ? (anglais ? "offers at asking price accepted" : "offres au prix demandé acceptées")
              : (anglais ? "offers refused" : "offres refusées");
        if (offres != 2 && liste) t += anglais ? ", listed players only" : ", joueurs listés seulement";
        if (tactique) t += anglais ? ", current tactic" : ", tactique actuelle";
        if (selection) t += anglais ? ", team selection" : ", sélection d'équipe";
        return t;
    }

    // Les trois nombres de la date entre parenthèses : « Pour le prochain match (18/7/26) » ; null sinon
    private static int[] Nombres(string texte)
    {
        if (texte == null) return null;
        int debut = texte.LastIndexOf('('), fin = texte.LastIndexOf(')');
        if (debut < 0 || fin <= debut) return null;
        var parties = texte.Substring(debut + 1, fin - debut - 1).Split(new[] { '/', '.', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var n = new int[3];
        if (parties.Length != 3) return null;
        for (int i = 0; i < 3; i++) if (!int.TryParse(parties[i], out n[i])) return null;
        return n;
    }

    // L'ordre jour / mois / année change avec la langue du jeu : on le déduit de « une semaine », qui est aujourd'hui + 7
    private static bool Meme(int[] n, DateTime date, int[] ordre)
    {
        for (int i = 0; i < 3; i++)
            if (ordre[i] == 2 ? n[i] % 100 != date.Year % 100 : n[i] != (ordre[i] == 0 ? date.Day : date.Month)) return false;
        return true;
    }

    private static readonly int[][] Ordres =
        { new[] { 0, 1, 2 }, new[] { 1, 0, 2 }, new[] { 2, 1, 0 }, new[] { 2, 0, 1 } };

    // Vrai : le « prochain match » annoncé est aujourd'hui (le manager partirait sans revenir). null : dates illisibles
    internal static bool? MatchAujourdhui(string match, string semaine, DateTime? jour)
    {
        var m = Nombres(match);
        var s = Nombres(semaine);
        if (m == null || s == null || jour == null) return null;
        bool lu = false;
        foreach (var ordre in Ordres)
        {
            if (!Meme(s, jour.Value.AddDays(7), ordre)) continue;
            if (Meme(m, jour.Value, ordre)) return true;
            lu = true;
        }
        return lu ? false : null;
    }

    internal static bool? Booleen(string valeur) =>
        valeur == "System.Boolean:True" ? true : valeur == "System.Boolean:False" ? false : null;
}
