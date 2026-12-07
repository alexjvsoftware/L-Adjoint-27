// Réglages de fm27explorer_colonne.txt, lus à travers un cache (voir CachedFile).
using System;
using System.IO;

namespace FM27Explorer;

internal static class ColonneSettings
{
    private static readonly CachedFile Cache = Create();

    private static CachedFile Create()
    {
        var file = new CachedFile(() => Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt"),
                                  () => Environment.TickCount64);
        file.OnFailure = message => Plugin.L?.LogWarning("Réglages des colonnes illisibles pour l'instant : " + message);
        return file;
    }

    internal static string[] Lines => Cache.Lines;
    internal static int Version => Cache.Version;
    internal static string Value(string key, string fallback) => Cache.Value(key, fallback);
    internal static bool Flag(string key) => Cache.Value(key, "") == "1";
    internal static void Invalidate() => Cache.Invalidate();
}
