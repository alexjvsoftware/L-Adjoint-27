// Lecture des fichiers de réglages pendant que la fenêtre peut les écrire ou les remplacer : le lecteur
// n'interdit rien à l'écrivain et recommence quelques fois avant d'abandonner.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace FMAlexjvScoutMt;

internal static class Lecture
{
    private const int Essais = 6, PauseMs = 30, EssaisAbsent = 4, PauseAbsentMs = 10;

    internal static bool Absent(Exception e) => e is FileNotFoundException || e is DirectoryNotFoundException;

    // FileNotFoundException : fichier absent. Autre exception : pris trop longtemps
    internal static byte[] Octets(string chemin)
    {
        for (int essai = 1; ; essai++)
        {
            try
            {
                using var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var m = new MemoryStream();
                f.CopyTo(m);
                return m.ToArray();
            }
            // pendant un remplacement, le fichier peut manquer un instant : revu aussi, mais brièvement
            // (les fichiers facultatifs ne doivent presque rien coûter)
            catch (IOException e) when (essai < (Absent(e) ? EssaisAbsent : Essais)) { Thread.Sleep(Absent(e) ? PauseAbsentMs : PauseMs); }
            catch (UnauthorizedAccessException) when (essai < Essais) { Thread.Sleep(PauseMs); }
        }
    }

    internal static string[] Lignes(string chemin) => Lignes(Octets(chemin));

    // Lignes d'un contenu déjà lu (les valeurs et leur empreinte viennent alors du même contenu)
    internal static string[] Lignes(byte[] contenu)
    {
        var lignes = new List<string>();
        using var r = new StreamReader(new MemoryStream(contenu), Encoding.UTF8, true);
        for (var l = r.ReadLine(); l != null; l = r.ReadLine()) lignes.Add(l);
        return lignes.ToArray();
    }
}
