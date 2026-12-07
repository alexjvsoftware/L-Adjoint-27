// Interrupteurs « clé=0/1 » de fm27explorer_colonne.txt, relus quand le fichier change.
using System;
using System.Collections.Generic;

namespace FMAlexjvScoutMt;

internal static class Interrupteurs
{
    // Première ligne « clé=valeur » ; clé absente : valeur par défaut ; sinon actif seulement avec « 1 »
    internal static bool Actif(IReadOnlyList<string> lignes, string cle, bool defaut)
    {
        var prefixe = cle + "=";
        foreach (var brute in lignes)
        {
            var t = (brute ?? "").Trim();
            if (t.StartsWith(prefixe, StringComparison.Ordinal)) return t.Substring(prefixe.Length).Trim() == "1";
        }
        return defaut;
    }
}
