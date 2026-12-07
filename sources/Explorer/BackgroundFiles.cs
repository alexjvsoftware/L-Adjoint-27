// Fichiers écrits hors du fil du jeu (v226). Relevé le 04/12 : le jeu attendait jusqu'à 12,9 s dans l'écriture
// d'un petit fichier du conseil (temps de processeur nul). Le fil du jeu confie le contenu et repart ; un fil à
// part l'écrit. Le dernier contenu confié reste en mémoire : qui doit l'appliquer le lit là, sans toucher au
// disque. Aucune dépendance au jeu : essayé par ReglesHarness. Rien n'est journalisé depuis le fil à part : les
// messages sont rendus au fil du jeu (TakeMessage).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal sealed class BackgroundFiles
{
    // Contenu confié : At est l'instant où il l'a été
    internal sealed class Posted
    {
        internal Posted(string text, string key) { Text = text; Key = key; At = DateTime.UtcNow; }

        internal string Text { get; }
        internal string Key { get; }
        internal DateTime At { get; }

        private string[] _lines;

        // Mêmes lignes que File.ReadAllLines sur le fichier écrit
        internal string[] Lines
        {
            get
            {
                if (_lines != null) return _lines;
                var lines = new List<string>();
                using (var reader = new StringReader(Text))
                    for (var line = reader.ReadLine(); line != null; line = reader.ReadLine()) lines.Add(line);
                return _lines = lines.ToArray();
            }
        }
    }

    internal const int SlowMs = 500, MaxMessages = 20;

    private readonly object _gate = new();
    private readonly Dictionary<string, Posted> _latest = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Posted> _waiting = new(StringComparer.OrdinalIgnoreCase);   // pas encore écrits
    private readonly Queue<string> _messages = new();
    private readonly Action<string, string, string> _write;
    private int _said;
    private bool _writing;
    private Thread _worker;

    // write (chemin, texte, clé) : remplaçable par les essais ; par défaut, réécrit seulement quand la clé change
    internal BackgroundFiles(Action<string, string, string> write = null)
    {
        var files = new AutoRules.FileOnChange();   // touché par le seul fil d'écriture
        _write = write ?? ((path, text, key) => files.Write(path, text, key));
    }

    // Ne touche pas au disque. Plusieurs contenus confiés pendant une écriture longue : seul le dernier sera écrit.
    // Une écriture qui échoue n'est pas retentée d'elle-même : le conseil est confié à nouveau peu après
    internal void Post(string path, string text, string key)
    {
        var posted = new Posted(text, key);
        lock (_gate)
        {
            _latest[path] = posted;
            _waiting[path] = posted;
            if (_worker == null)
            {
                _worker = new Thread(Run) { IsBackground = true, Name = "alexjv-ecritures" };
                _worker.Start();
            }
            Monitor.PulseAll(_gate);
        }
    }

    // Dernier contenu confié depuis le lancement, écrit ou non ; null : aucun
    internal Posted Latest(string path)
    {
        lock (_gate) return _latest.TryGetValue(path, out var posted) ? posted : null;
    }

    internal string TakeMessage()
    {
        lock (_gate) return _messages.Count > 0 ? _messages.Dequeue() : null;
    }

    // Vrai quand tout ce qui a été confié est passé par le fil d'écriture (pour les essais)
    internal bool Wait(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        lock (_gate)
        {
            while (_writing || _waiting.Count > 0)
            {
                long left = milliseconds - clock.ElapsedMilliseconds;
                if (left <= 0) return false;
                Monitor.Wait(_gate, (int)left);
            }
            return true;
        }
    }

    private void Run()
    {
        while (true)
        {
            string path = null;
            Posted next = null;
            lock (_gate)
            {
                while (_waiting.Count == 0) Monitor.Wait(_gate);
                foreach (var pair in _waiting) { path = pair.Key; next = pair.Value; break; }
                _waiting.Remove(path);
                _writing = true;
            }
            var clock = Stopwatch.StartNew();
            string failure = null;
            try { _write(path, next.Text, next.Key); }
            catch (Exception e) { failure = e.GetType().Name + " " + e.Message; }
            long took = clock.ElapsedMilliseconds;
            lock (_gate)
            {
                if (failure != null) Say("écriture impossible (" + Path.GetFileName(path) + ") : " + failure);
                if (took >= SlowMs) Say("écriture lente, hors du jeu : " + took + " ms (" + Path.GetFileName(path) + ")");
                _writing = false;
                Monitor.PulseAll(_gate);
            }
        }
    }

    // Sous le verrou
    private void Say(string message)
    {
        if (_said >= MaxMessages) return;
        _said++;
        _messages.Enqueue(message);
    }
}
