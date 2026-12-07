// Phase 10 — reproduit l'etat "contrôle general accepté pour toutes les séances"
// que le jeu produit quand on clique "Oui, et toutes séances d'entraînement général".
// Sans cela, FM27 affiche une modale par équipe (U19 écrase Équipe 2) et l'assignation
// envoyée par le plugin reste sans effet réel.
using System;
using SI.Core;

namespace FM27Explorer;

internal static class TrainingControlOverride
{
    // Les deux identifiants connus du « contrôle humain » : celui présent n'est pas déduit de la
    // version du jeu, il est lu dans le paquet. 1986096245 est celui lu en 27.1.1 le 04/12.
    private const uint HumanControlled = 1986096245u;
    private const uint HumanControlledAlt = 1215644527u;
    private const uint StaffReference = 1313885274u;
    private const int NoStaff = -8388609;   // valeur observée après acceptation manuelle

    // Retourne ce qui a été trouvé et changé, pour le journal
    internal static string Apply(Record control)
    {
        if (control == null) return "controle absent";
        try
        {
            var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)control;
            // Ne jamais injecter une clé inconnue : si le jeu change la forme de ce Record,
            // on laisse le paquet d'origine intact plutôt que d'écrire du faux.
            var found = "controle humain : cle inconnue";
            foreach (var key in new[] { HumanControlled, HumanControlledAlt })
            {
                if (!d.ContainsKey(key)) continue;
                var before = d[key]?.AsString() ?? "?";
                d[key] = TypedValue.Create<bool>(true);
                found = "controle humain " + key + " : " + before + " -> True";
            }
            if (d.ContainsKey(StaffReference)) d[StaffReference] = TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(NoStaff));
            return found;
        }
        catch (Exception e) { return "controle illisible " + e.GetType().Name; }
    }
}
