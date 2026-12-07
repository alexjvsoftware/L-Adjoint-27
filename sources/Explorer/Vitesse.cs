// Outils de vitesse (v207). Aucune dépendance au jeu : testés par ReglesHarness.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FM27Explorer;

// Part de chaque suivi de la boucle dans le temps du plugin, ajoutée au bilan « Vitesse » de chaque minute.
// « dont … » détaille le suivi d'entraînement (déjà compris dans son total). Les mesures comptées
// (parcours de l'arbre de l'interface) donnent aussi leur nombre et leur durée moyenne.
internal static class Sections
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, (long Ticks, int Calls, bool Counted)> Totals = new();
    private static readonly Dictionary<string, long> Current = new();   // image en cours
    private static int _frames;

    public readonly struct Timer : IDisposable
    {
        private readonly string _name;
        private readonly bool _counted;
        private readonly long _t0;
        public Timer(string name, bool counted)
        {
            _name = name; _counted = counted; _t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        public void Dispose() => Add(_name, System.Diagnostics.Stopwatch.GetTimestamp() - _t0, _counted);
    }

    public static Timer Measure(string name, bool counted = false) => new(name, counted);

    private static void Add(string name, long ticks, bool counted)
    {
        lock (Gate)
        {
            Totals.TryGetValue(name, out var t);
            Totals[name] = (t.Ticks + ticks, t.Calls + 1, counted);
            Current.TryGetValue(name, out var sum);
            Current[name] = sum + ticks;
        }
    }

    // Suivis d'au moins « minimumMs » dans l'image en cours, le plus long d'abord (à demander avant Frame)
    public static string Slowest(double minimumMs = 50)
    {
        lock (Gate)
        {
            double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return string.Join(", ", Current.Where(t => t.Value * ms >= minimumMs).OrderByDescending(t => t.Value)
                                            .Select(t => $"{t.Key} {t.Value * ms:F0}"));
        }
    }

    // Une image de plus ; au bilan, les moyennes par image puis tout repart à zéro
    public static string Frame(bool report)
    {
        lock (Gate)
        {
            _frames++;
            Current.Clear();
            if (!report) return "";
            double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            var text = string.Join(", ", Totals.OrderByDescending(t => t.Value.Ticks).Select(t =>
                $"{t.Key} {t.Value.Ticks * ms / _frames:F2}" +
                (t.Value.Counted ? $" ({t.Value.Calls} fois, {t.Value.Ticks * ms / t.Value.Calls:F1} ms chacune)" : "")));
            Totals.Clear();
            _frames = 0;
            return " ; suivis (ms par image) : " + text;
        }
    }
}

// Fichier de réglages gardé en mémoire. La date et la taille du fichier sont consultées au plus
// une fois par « everyMs » ; le contenu n'est relu que si elles ont changé.
// Avant la v207, plusieurs réglages rouvraient le fichier à chaque image ou à chaque ligne de tableau.
internal sealed class CachedFile
{
    private readonly Func<string> _path;
    private readonly Func<long> _clock;
    private readonly int _everyMs;
    private readonly object _gate = new();
    private string[] _lines = Array.Empty<string>();
    private Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private long _next = long.MinValue;
    private DateTime _stamp;
    private long _length = -2;     // -2 : à relire ; -1 : absent
    private int _version;
    private bool _failureReported, _missing;

    internal int Reads { get; private set; }   // lectures réelles du contenu
    internal Action<string> OnFailure;

    internal CachedFile(Func<string> path, Func<long> clock, int everyMs = 500)
    {
        _path = path;
        _clock = clock;
        _everyMs = everyMs;
    }

    // Change à chaque nouveau contenu.
    internal int Version { get { lock (_gate) { Refresh(); return _version; } } }

    internal string[] Lines { get { lock (_gate) { Refresh(); return _lines; } } }

    // Première ligne « clé=valeur » (espaces autour de la ligne et de la valeur ignorés).
    internal string Value(string key, string fallback)
    {
        lock (_gate)
        {
            Refresh();
            return _values.TryGetValue(key, out var v) ? v : fallback;
        }
    }

    // À appeler quand le changement est déjà connu : la prochaine lecture reprend le fichier.
    internal void Invalidate()
    {
        lock (_gate) { _next = long.MinValue; _length = -2; }
    }

    private void Refresh()
    {
        long now = _clock();
        if (now < _next) return;
        _next = now + _everyMs;
        try
        {
            var info = new FileInfo(_path());
            if (!info.Exists)
            {
                // Pendant son remplacement, un fichier peut manquer un instant : absent au second regard seulement
                if (_lines.Length > 0 && !_missing) { _missing = true; return; }
                if (_length != -1) { Take(Array.Empty<string>()); _length = -1; }
                return;
            }
            _missing = false;
            var stamp = info.LastWriteTimeUtc;
            long length = info.Length;
            if (length == _length && stamp == _stamp) return;
            var lines = File.ReadAllLines(info.FullName);
            Reads++;
            Take(lines);
            _stamp = stamp;
            _length = length;
        }
        // Fichier en cours de remplacement : on garde la lecture précédente et on réessaiera.
        catch (IOException e) { Report(e); }
        catch (UnauthorizedAccessException e) { Report(e); }
    }

    private void Report(Exception e)
    {
        if (_failureReported) return;
        _failureReported = true;
        OnFailure?.Invoke(e.GetType().Name + " " + e.Message);
    }

    private void Take(string[] lines)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line.Substring(0, eq);
            if (!values.ContainsKey(key)) values[key] = line.Substring(eq + 1).Trim();
        }
        _lines = lines;
        _values = values;
        _version++;
    }
}

// Éléments à repeindre à chaque image. Seuls ceux qui sont à l'écran sont repeints ; ceux qui en
// sont retirés sont mis de côté, revus quelques-uns par image (retour sur un écran sans nouvelle
// liaison des lignes), et les plus anciens sont oubliés. Avant la v207, tous restaient repeints :
// le coût grandissait à chaque tableau ouvert.
internal sealed class ShownRegistry<T>
{
    private readonly Dictionary<IntPtr, T> _shown = new();
    private readonly Dictionary<IntPtr, T> _aside = new();
    private readonly Queue<IntPtr> _order = new();
    private readonly HashSet<IntPtr> _queued = new();
    private readonly List<IntPtr> _leaving = new();
    private readonly int _capacity, _perPass;

    internal ShownRegistry(int capacity, int perPass)
    {
        _capacity = capacity;
        _perPass = perPass;
    }

    internal int Shown => _shown.Count;
    internal int Aside => _aside.Count;
    internal int Queued => _order.Count;

    internal void Set(IntPtr id, T value)
    {
        _aside.Remove(id);
        _shown[id] = value;
    }

    internal void Remove(IntPtr id)
    {
        _shown.Remove(id);
        _aside.Remove(id);
    }

    // « onScreen » et « paint » ne doivent ni lever d'exception ni modifier le registre.
    internal void Pass(Func<T, bool> onScreen, Action<T> paint)
    {
        for (int i = Math.Min(_perPass, _order.Count); i > 0; i--)
        {
            var id = _order.Dequeue();
            _queued.Remove(id);
            if (!_aside.TryGetValue(id, out var value)) continue;
            if (onScreen(value)) { _aside.Remove(id); _shown[id] = value; }
            else Enqueue(id);
        }
        _leaving.Clear();
        foreach (var pair in _shown)
        {
            if (onScreen(pair.Value)) paint(pair.Value);
            else _leaving.Add(pair.Key);
        }
        foreach (var id in _leaving)
        {
            _aside[id] = _shown[id];
            _shown.Remove(id);
            Enqueue(id);
        }
        while (_aside.Count > _capacity && _order.Count > 0)
        {
            var id = _order.Dequeue();
            _queued.Remove(id);
            _aside.Remove(id);
        }
    }

    // Vide le registre et rend tout ce qu'il contenait.
    internal List<T> Drain()
    {
        var all = new List<T>(_shown.Count + _aside.Count);
        all.AddRange(_shown.Values);
        all.AddRange(_aside.Values);
        _shown.Clear();
        _aside.Clear();
        _order.Clear();
        _queued.Clear();
        return all;
    }

    private void Enqueue(IntPtr id)
    {
        if (_queued.Add(id)) _order.Enqueue(id);
    }
}

// Lecture répétée qui peut échouer longtemps (menus, aucune carrière chargée) : à chaque appel
// pendant les premiers essais, puis un appel sur « every ».
internal sealed class RetryPace
{
    private readonly int _quick, _every;
    private long _tries;

    internal RetryPace(int quick, int every) { _quick = quick; _every = every; }

    internal bool Allow()
    {
        _tries++;
        return _tries <= _quick || _tries % _every == 0;
    }

    internal void Reset() => _tries = 0;
}

// Résumé de vitesse : cumule les images et rend un bilan à chaque période écoulée.
internal sealed class FrameStats
{
    private readonly double _periodMs;
    private double _frameMs, _pluginMs, _worstPluginMs;
    private long _calls;
    private int _frames;

    internal FrameStats(double periodMs) => _periodMs = periodMs;

    internal string Add(double frameMs, double pluginMs, int calls)
    {
        _frames++;
        _frameMs += frameMs;
        _pluginMs += pluginMs;
        _calls += calls;
        if (pluginMs > _worstPluginMs) _worstPluginMs = pluginMs;
        if (_frameMs < _periodMs) return null;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        var line = "Vitesse : " + _frames + " images en " + (_frameMs / 1000).ToString("F0", c) + " s (" +
                   (_frameMs / _frames).ToString("F1", c) + " ms par image) ; plugin " +
                   (_pluginMs / _frames).ToString("F2", c) + " ms par image en moyenne, " +
                   _worstPluginMs.ToString("F0", c) + " ms au pire ; " +
                   ((double)_calls / _frames).ToString("F0", c) + " appels de crochets par image";
        _frames = 0;
        _frameMs = _pluginMs = _worstPluginMs = 0;
        _calls = 0;
        return line;
    }
}
