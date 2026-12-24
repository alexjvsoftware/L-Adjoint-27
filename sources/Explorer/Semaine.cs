// v254 : « Cette semaine » pour la fenêtre de réglages. Le module tient, pour chaque équipe et pour la semaine en
// cours et la suivante, le programme retenu, les jours de match, la raison du choix et un programme introuvable s'il
// y en a un, et l'écrit dans BepInEx/config/fm27_semaine.txt (au plus toutes les 2 s, seulement s'il a changé).
// Rien n'est envoyé au jeu : ce n'est qu'un relevé de ce que le module décide déjà. L'écriture passe par la file
// du journal (pas de disque dans la boucle du jeu). Format lu par Configurateur/VueSemaine.cs (LectureSemaine) :
//   # semaine-v1<TAB>date=AAAA-MM-JJ<TAB>maj=<horodatage UTC>
//   cat<TAB>equipe<TAB>s<TAB>lundi<TAB>programme<TAB>matchs<TAB>raison<TAB>etat<TAB>manquant
// cat : 1 (équipe 1), 2 (équipe 2), jeunes ; s : 0 = semaine en cours, 1 = la suivante ;
// raison : matchs | prepa:<mode> | calendrier:<mode> | mode:<mode> | aucun | off ; etat : état de la pose
// (Phase10WeekRecords : SENT, VERIFIED, MISMATCH…) quand le programme posé est celui retenu, sinon vide.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FM27Explorer;

internal static class Semaine
{
    private sealed class Ligne
    {
        internal string Cat = "", Equipe = "", Programme = "", Matchs = "", Raison = "", Manquant = "";
        internal DateTime Lundi = DateTime.MinValue;
    }

    private static readonly object Verrou = new();
    private static readonly SortedDictionary<string, Ligne[]> Equipes = new(StringComparer.Ordinal);
    private static string _ecrit = "";
    private static long _prochain;

    private static string Propre(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    // Programme retenu pour une équipe et une semaine (w = 0 : en cours, 1 : suivante)
    internal static void Poser(string cat, string equipe, int w, DateTime lundi, string programme, string matchs, string raison, string manquant = "")
    {
        if (w < 0 || w > 1 || string.IsNullOrEmpty(equipe)) return;
        try
        {
            lock (Verrou)
            {
                var cle = cat + "|" + equipe;
                if (!Equipes.TryGetValue(cle, out var l)) Equipes[cle] = l = new Ligne[2];
                l[w] = new Ligne
                {
                    Cat = Propre(cat), Equipe = Propre(equipe), Lundi = lundi, Programme = Propre(programme),
                    Matchs = Propre(matchs), Raison = Propre(raison), Manquant = Propre(manquant),
                };
            }
        }
        catch { }
    }

    // Programme introuvable (ni dans le jeu ni dans le dossier des programmes) pour une équipe
    internal static void Manquant(string equipe, string programme)
    {
        try
        {
            lock (Verrou)
                foreach (var kv in Equipes)
                    foreach (var l in kv.Value)
                        if (l != null && l.Equipe == equipe && string.Equals(l.Programme, Propre(programme), StringComparison.OrdinalIgnoreCase))
                            l.Manquant = Propre(programme);
        }
        catch { }
    }

    // Partie (re)chargée : l'état d'avant ne vaut plus
    internal static void Oublier()
    {
        lock (Verrou) Equipes.Clear();
        _prochain = 0;
    }

    // Appelé depuis la boucle du module, hors crochet
    internal static void Tick()
    {
        long maintenant = Environment.TickCount64;
        if (maintenant < _prochain) return;
        _prochain = maintenant + 2000;
        try
        {
            var corps = new StringBuilder();
            lock (Verrou)
                foreach (var kv in Equipes)
                    for (int w = 0; w < 2; w++)
                    {
                        var l = kv.Value[w];
                        if (l == null) continue;
                        string etat = "";
                        if (l.Lundi != DateTime.MinValue && l.Programme.Length > 0)
                        {
                            var r = Phase10WeekRecords.Etat(l.Equipe, l.Lundi);
                            if (r.fichier.Length > 0 && string.Equals(r.fichier, l.Programme, StringComparison.OrdinalIgnoreCase)) etat = r.etat;
                        }
                        corps.Append(l.Cat).Append('\t').Append(l.Equipe).Append('\t').Append(w).Append('\t')
                             .Append(l.Lundi == DateTime.MinValue ? "" : l.Lundi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\t')
                             .Append(l.Programme).Append('\t').Append(l.Matchs).Append('\t').Append(l.Raison).Append('\t')
                             .Append(etat).Append('\t').Append(l.Manquant).Append('\n');
                    }
            var date = GameDate.Date.HasValue ? GameDate.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            var texte = date + "\n" + corps;
            if (texte == _ecrit) return;
            _ecrit = texte;
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "fm27_semaine.txt"),
                "# semaine-v1\tdate=" + date + "\tmaj=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\n" + corps,
                new UTF8Encoding(false));
        }
        catch { }
    }
}
