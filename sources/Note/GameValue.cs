// Valeur d'attribut telle que le jeu la donne : « valeur » ou « valeur;min;max ». Avec le masquage des attributs, un
// joueur mal connu arrive en fourchette (« 5-11;5;11 », ou « 5/11 » sans valeur) : le milieu est retenu, comme dans
// le calcul d'origine (NoteData). Un attribut inconnu (« -;-1;-1 ») n'est jamais remplacé par une valeur inventée.
// Aucune dépendance au jeu.
using System;
using System.Globalization;

namespace FM27Note;

internal static class GameValue
{
    public enum Kind { Exact, Range, Hidden, Empty, Unreadable }

    // Raisons de ne pas noter un joueur (reprises au journal et dans la règle de publication)
    public const string HiddenAttribute = "attribut inconnu (masqué)", EmptyAttribute = "attribut vide";

    // Raisons de ne pas calculer le MMAX quand le jeu ne donne pas les capacités d'un joueur de champ
    // (règle de publication : NotesPublish.PotUnavailable)
    public const string CaUnreadable = "capacité actuelle non lue", PaUnreadable = "capacité potentielle non lue";

    public static Kind Read(string cell, out int value)
    {
        value = 0;
        if (cell == null) return Kind.Unreadable;   // sans réponse
        if (cell.Length == 0) return Kind.Empty;    // répondu, sans valeur
        var parts = cell.Split(';');
        bool bounds = parts.Length == 3;
        if (Number(parts[0], out var single))
        {
            value = (int)single;
            return bounds && parts[1].Length > 0 && parts[2].Length > 0 && parts[1] != parts[2] ? Kind.Range : Kind.Exact;
        }
        var text = parts[0].Trim();
        double low = 0, high = 0;
        if (bounds && Number(parts[1], out low) && Number(parts[2], out high))
        {
            if (low < 0 || high < 0) return Kind.Hidden;
        }
        else if (text == "-") return Kind.Hidden;
        else if (!Pair(text, out low, out high)) return Kind.Unreadable;
        if (low < 0 || high < low) return Kind.Unreadable;
        value = (int)Math.Round((low + high) / 2, MidpointRounding.AwayFromZero);
        return Kind.Range;
    }

    // Raison à donner pour une valeur refusée ; « other » quand ce n'est ni un masquage ni un vide
    public static string Why(string cell, string other) => Read(cell, out _) switch
    {
        Kind.Hidden => HiddenAttribute,
        Kind.Empty => EmptyAttribute,
        _ => other,
    };

    // « 5-11 » ou « 5/11 »
    private static bool Pair(string text, out double low, out double high)
    {
        low = high = 0;
        int cut = text.Length > 2 ? text.IndexOfAny(new[] { '-', '/' }, 1) : -1;
        return cut > 0 && Number(text.Substring(0, cut), out low) && Number(text.Substring(cut + 1), out high);
    }

    private static bool Number(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
