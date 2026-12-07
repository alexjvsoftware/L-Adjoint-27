// v238d : programmes importés par le jeu sous un autre nom que celui de leur fichier.
// Le jeu garde le nom écrit DANS le fichier .fmf (prouvé le 06/12) : renommer le fichier ne change rien.
// Si le module importe un tel programme, il ne le retrouve jamais dans « Programmes personnalisés »
// et le réimporterait à chaque semaine (doublons). On l'écarte donc, une fois, et on s'en souvient.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FM27Explorer;

internal static class Phase10Refusals
{
    internal const string FileName = "PHASE10_FICHIERS_REFUSES.txt";

    // Un seul observateur pour les deux circuits (équipe 1 et autres équipes)
    internal static readonly Phase10Rules.ImportWatch Watch = new();

    private static bool _loaded;
    private static readonly object Gate = new();

    private static string ListPath => Path.Combine(BepInEx.Paths.ConfigPath, FileName);

    // Lit la mémoire sur disque (une fois). Une entrée dont le fichier a changé est oubliée : le joueur
    // a pu ré-exporter le programme sous le bon nom.
    internal static void EnsureLoaded()
    {
        lock (Gate)
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(ListPath)) return;
                var kept = new List<string>();
                foreach (var line in File.ReadAllLines(ListPath, Encoding.UTF8))
                {
                    if (!Parse(line, out var name, out var length, out var ticks)) continue;
                    var path = Path.Combine(Phase10PackPath.DirectoryPath, name);
                    if (!File.Exists(path)) continue;
                    var info = new FileInfo(path);
                    if (info.Length != length || info.LastWriteTimeUtc.Ticks != ticks) continue;
                    Phase10Rules.AddRefused(name);
                    kept.Add(line);
                }
                Save(kept);
            }
            catch (Exception e) { Plugin.L.LogWarning("REFUSES_LECTURE_ECHEC " + e.Message); }
        }
    }

    internal static bool Parse(string line, out string name, out long length, out long ticks)
    {
        name = ""; length = 0; ticks = 0;
        var parts = (line ?? "").Split('|');
        if (parts.Length != 3 || parts[0].Trim().Length == 0) return false;
        if (!long.TryParse(parts[1], out length) || !long.TryParse(parts[2], out ticks)) return false;
        name = parts[0].Trim();
        return true;
    }

    private static void Save(List<string> lines)
    {
        try
        {
            if (lines.Count == 0) { if (File.Exists(ListPath)) File.Delete(ListPath); return; }
            File.WriteAllLines(ListPath, lines, Encoding.UTF8);
        }
        catch { }
    }

    // Écarte le fichier jusqu'à ce qu'il change sur le disque (ou que le joueur supprime la liste)
    internal static void Refuse(string file)
    {
        if (!Phase10Rules.AddRefused(file)) return;
        lock (Gate)
        {
            try
            {
                var path = Path.Combine(Phase10PackPath.DirectoryPath, file);
                var info = new FileInfo(path);
                var line = file + "|" + (info.Exists ? info.Length : 0) + "|" + (info.Exists ? info.LastWriteTimeUtc.Ticks : 0);
                var lines = new List<string>();
                if (File.Exists(ListPath)) lines.AddRange(File.ReadAllLines(ListPath, Encoding.UTF8));
                lines.Add(line);
                Save(lines);
            }
            catch { }
        }
        Plugin.L.LogWarning("PROGRAMME_REFUSE " + file +
            " : importé mais absent des programmes personnalisés sous ce nom (le nom écrit dans le fichier est différent). " +
            "Il ne sera plus importé. Liste : " + FileName);
    }
}
