// v245 : racines de liaisons que le module crée dans le jeu pour importer et assigner un programme
// (« ScoutApplyProof… », « ScoutAssignProof… », « ScoutTeamApply… », « ScoutTeamWeek… », « ScoutLibCheck… »).
// Jusqu'à la v244 elles n'étaient jamais refermées : chaque semaine et chaque équipe laissaient ouvertes
// dans le jeu une liste de fichiers « programmes d'entraînement » (app.AddOnsList), le calendrier et le
// manager. Ici : tout ce qui a été lié est délié et la racine est retirée, comme Phase10Verify et
// TeamFixtures le faisaient déjà. Le journal PHASE10_APPLY_LOG.txt dit combien restent ouvertes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SI.Bindable;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class Portees
{
    private static int _ouvertes, _fermees;

    internal static int Ouvertes => _ouvertes;

    internal static void Ouverture() => _ouvertes++;

    internal static void Fermeture() { if (_ouvertes > 0) _ouvertes--; _fermees++; }

    // Délie tout ce qui est retenu et retire la racine. -1 : il n'y avait rien d'ouvert.
    internal static int Fermer(Bindings b, Dictionary<Bindings.Key, Bindings.ValueChangedCallback> kept,
                               ref Bindings.Key root, ref bool hasRoot)
    {
        int n = kept.Count;
        if (n == 0 && !hasRoot) return -1;
        if (b != null)
            foreach (var kv in kept)
            {
                try { var k = kv.Key; b.Unbind(ref k, kv.Value); } catch { }
            }
        kept.Clear();
        if (hasRoot)
        {
            if (b != null) { try { b.Remove(ref root); } catch { } }
            hasRoot = false;
            root = default;
            Fermeture();
        }
        return n;
    }

    internal static void Noter(string quoi, string pourquoi, int liaisons)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | PORTEE fermée " + quoi + " (" + pourquoi + ") : " + liaisons +
                " liaison(s) | encore ouvertes " + _ouvertes + ", fermées depuis le lancement " + _fermees + "\n",
                Encoding.UTF8);
        }
        catch { }
    }
}
