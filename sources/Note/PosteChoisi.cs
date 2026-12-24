// v254d : valeurs d'un joueur du club au poste choisi dans la fenêtre de réglages (décision du 24/12/2026).
// Même formule que la note (MtEngine.AtPosition) ; MMAX et POT tirés de cette note, comme pour le meilleur poste.
// Aucune dépendance au jeu : partagé par le calcul complet et l'effectif relu chaque jour, vérifié par ReglesHarness.

using System;
using System.Collections.Generic;
using FM27Explorer;

namespace FM27Note;

internal static class PosteChoisi
{
    // null : gardien, valeurs manquantes, poste inconnu, ou poste choisi égal au meilleur poste (rien à changer)
    public static PosteCalcule Compute(int index, string uid, string team, byte[] inputs, bool ultime, string position, string natural,
                                       MmaxEngine engine, MmaxPlayer mmax)
    {
        if (inputs == null || !PostesChoisis.IsField(position) || position == natural) return null;
        var at = MtEngine.AtPosition(inputs, ultime, position);
        if (at == null) return null;
        int? ceiling = null, pot10 = null;
        if (engine != null && mmax != null)
        {
            ceiling = engine.Compute(mmax, at.Value.MtRaw);
            pot10 = (int)Math.Round(engine.ComputeFine(mmax, at.Value.Level) * 2.0, MidpointRounding.AwayFromZero);
        }
        return new PosteCalcule { Index = index, Uid = uid ?? "", Team = team ?? "", Position = position, MtRaw = at.Value.MtRaw, Note = at.Value.Note,
                                  Na10 = at.Value.Na10, Mmax = ceiling, Pot10 = pot10 };
    }

    // Valeurs à appliquer : le réglage demande toujours ce poste, et le joueur est encore dans une équipe du club
    // (un joueur parti garde son réglage, sans effet ; il revient avec lui). currentTeam : équipe du joueur aujourd'hui.
    public static Dictionary<string, PosteCalcule> Active(IEnumerable<PosteCalcule> computed, PostesChoisis choix, ISet<string> clubTeams,
                                                          Func<string, string> currentTeam)
    {
        var result = new Dictionary<string, PosteCalcule>(StringComparer.Ordinal);
        if (computed == null || choix == null || clubTeams == null || clubTeams.Count == 0) return result;
        foreach (var c in computed)
        {
            if (c == null || !choix.Joueurs.TryGetValue(c.Uid, out var position) || position != c.Position) continue;
            var team = currentTeam?.Invoke(c.Uid) ?? c.Team;
            if (!clubTeams.Contains(team ?? "")) continue;
            result[c.Uid] = c;
        }
        return result;
    }
}
