// Réglages de fm27explorer_colonne.txt, lus à travers un cache (voir CachedFile).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FMAlexjvScoutMt;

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

    // v254 : les clés d'entraînement de la carrière chargée (fm27_carrieres/<carrière>.txt) passent devant celles du
    // fichier commun ; une carrière sans fichier suit le fichier commun, comme avant
    internal static string[] Lines
    {
        get
        {
            var lines = Cache.Lines;
            if (_overlay.Count == 0) return lines;
            if (_merged == null || _mergedFrom != lines || _mergedVersion != _overlayVersion)
            {
                _merged = lines.Concat(_overlay.Select(p => p.Key + "=" + p.Value)).ToArray();   // à la fin : la dernière l'emporte
                _mergedFrom = lines; _mergedVersion = _overlayVersion;
            }
            return _merged;
        }
    }
    internal static int Version => unchecked(Cache.Version + _overlayVersion * 100003);
    internal static string Value(string key, string fallback) => _overlay.TryGetValue(key, out var v) ? v : Cache.Value(key, fallback);
    internal static bool Flag(string key) => Value(key, "") == "1";
    internal static void Invalidate() => Cache.Invalidate();

    private static Dictionary<string, string> _overlay = new(StringComparer.Ordinal);
    private static int _overlayVersion;
    private static string[] _merged, _mergedFrom;
    private static int _mergedVersion = -1;
    private static string _career = "", _careerLogged = "";
    private static long _stamp = -1, _checkedAt, _freezeUntil, _giveUpAt, _anyCheckedAt = -100000;
    private static bool _any, _gaveUpSaid;

    internal static string Career => _career;
    internal static int CareerValues => _overlay.Count;

    // Appelé à chaque image avec la carrière vue (stable) ; relit son fichier quand il change (au plus toutes les 2 s)
    internal static void UseCareer(string career, long now)
    {
        career ??= "";
        if (career != _career) { _career = career; _checkedAt = -100000; }
        if (now - _checkedAt < 2000) return;
        _checkedAt = now;
        Dictionary<string, string> next;
        long stamp;
        try
        {
            var name = CareerSettings.FileName(career);
            var path = name.Length == 0 ? "" : Path.Combine(BepInEx.Paths.ConfigPath, CareerSettings.Folder, name);
            var info = path.Length == 0 ? null : new FileInfo(path);
            stamp = info != null && info.Exists ? info.LastWriteTimeUtc.Ticks ^ info.Length : 0;
            if (stamp == _stamp) return;
            next = stamp == 0 ? new Dictionary<string, string>(StringComparer.Ordinal) : CareerSettings.Parse(Lecture.Lignes(path));
        }
        catch (Exception e) when (Lecture.Absent(e)) { stamp = 0; next = new Dictionary<string, string>(StringComparer.Ordinal); }
        catch (Exception e) { Plugin.L?.LogWarning("Réglages de la carrière illisibles pour l'instant : " + e.Message); return; }
        _stamp = stamp; _overlay = next; _overlayVersion++;
        var said = career + "|" + next.Count;
        if (career.Length > 0 && said != _careerLogged)
        {
            _careerLogged = said;
            Plugin.L?.LogMessage(next.Count > 0 ? "Entraînement : réglages propres à la carrière " + career + " (" + next.Count + " valeur(s))."
                                                : "Entraînement : carrière " + career + " sans réglages propres : réglages communs.");
        }
    }

    // Partie (re)chargée : la carrière vue peut encore être celle d'avant pendant quelques secondes
    internal static void FreezeCareer(long now) { _freezeUntil = now + 12000; _giveUpAt = now + 90000; _gaveUpSaid = false; _anyCheckedAt = -100000; }

    // Vrai : des réglages par carrière existent, mais la carrière de la partie chargée n'est pas encore sûre ;
    // l'entraînement attend plutôt que d'envoyer un programme avec les réglages d'une autre carrière
    internal static bool CareerPending(long now)
    {
        if (now - _anyCheckedAt >= 5000)
        {
            _anyCheckedAt = now;
            try
            {
                var dir = Path.Combine(BepInEx.Paths.ConfigPath, CareerSettings.Folder);
                // v254d : les postes choisis (<carrière>.postes.txt) ne sont pas des réglages d'entraînement
                _any = Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.txt").Any(f => !f.EndsWith(PostesChoisis.Suffix, StringComparison.OrdinalIgnoreCase));
            }
            catch { _any = false; }
        }
        if (!_any || _giveUpAt == 0 || (_career.Length > 0 && now >= _freezeUntil)) return false;   // _giveUpAt 0 : aucune partie chargée encore
        if (now < _giveUpAt) return true;
        // carrière jamais reconnue dans cette partie : pas d'attente sans fin, réglages communs comme avant
        if (!_gaveUpSaid) { _gaveUpSaid = true; Plugin.L?.LogWarning("Entraînement : carrière non reconnue après 90 s : réglages communs utilisés."); }
        return false;
    }
}
