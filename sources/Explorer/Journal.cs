// Journaux écrits hors du fil du jeu (v230). Chaque ligne était ouverte, écrite et refermée sur le fil du jeu, qui
// attendait le disque. Ici le fil du jeu dépose la demande et repart ; un fil à part les exécute dans l'ordre.
// Réservé aux journaux et relevés que le module ne relit pas : les fichiers d'état (envois faits, semaines posées)
// restent écrits sur place. Aucune dépendance au jeu : essayé par ReglesHarness. Rien n'est journalisé depuis le fil
// à part : les messages sont rendus au fil du jeu (TakeMessage).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace FM27Explorer;

internal sealed class JournalQueue
{
    private readonly struct Order
    {
        internal Order(string path, string text, Encoding encoding, bool append)
        { Path = path; Text = text; Encoding = encoding; Append = append; }

        internal readonly string Path, Text;
        internal readonly Encoding Encoding;
        internal readonly bool Append;
    }

    internal const int SlowMs = 500, MaxMessages = 20, RetryMs = 200;

    private readonly object _gate = new();
    private readonly Queue<Order> _waiting = new();
    private readonly Queue<string> _messages = new();
    private readonly Action<string, string, Encoding, bool> _write;
    private readonly int _capacity;
    private int _said, _lost;
    private bool _writing;
    private Thread _worker;

    // write (chemin, texte, encodage, ajout) : remplaçable par les essais. capacity : au-delà (disque bloqué), les
    // nouvelles demandes sont abandonnées et comptées plutôt que d'occuper la mémoire sans limite
    internal JournalQueue(Action<string, string, Encoding, bool> write = null, int capacity = 4000)
    {
        _write = write ?? ((path, text, encoding, append) =>
        {
            if (append) File.AppendAllText(path, text, encoding);
            else File.WriteAllText(path, text, encoding);
        });
        _capacity = capacity;
    }

    // Mêmes arguments que File.AppendAllText et File.WriteAllText ; ne touchent pas au disque
    internal void AppendAllText(string path, string text, Encoding encoding) => Add(new Order(path, text, encoding, true));

    internal void WriteAllText(string path, string text, Encoding encoding) => Add(new Order(path, text, encoding, false));

    private void Add(Order order)
    {
        lock (_gate)
        {
            if (_waiting.Count >= _capacity)
            {
                if (_lost++ == 0) Say("journaux : trop d'écritures en attente, les suivantes sont abandonnées");
                return;
            }
            _waiting.Enqueue(order);
            if (_worker == null)
            {
                _worker = new Thread(Run) { IsBackground = true, Name = "alexjv-journaux" };
                _worker.Start();
            }
            Monitor.PulseAll(_gate);
        }
    }

    internal int Lost { get { lock (_gate) return _lost; } }

    internal string TakeMessage()
    {
        lock (_gate) return _messages.Count > 0 ? _messages.Dequeue() : null;
    }

    // Vrai quand toutes les demandes sont passées (essais, et fermeture du jeu)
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
            Order order;
            lock (_gate)
            {
                while (_waiting.Count == 0) Monitor.Wait(_gate);
                order = _waiting.Dequeue();
                _writing = true;
            }
            var clock = Stopwatch.StartNew();
            var failure = Try(order);
            // Fichier tenu un instant par un autre programme : un second essai, un peu plus tard
            if (failure != null) { Thread.Sleep(RetryMs); failure = Try(order); }
            long took = clock.ElapsedMilliseconds;
            lock (_gate)
            {
                if (failure != null) Say("écriture impossible (" + Path.GetFileName(order.Path) + ") : " + failure);
                else if (took >= SlowMs) Say("écriture lente, hors du jeu : " + took + " ms (" + Path.GetFileName(order.Path) + ")");
                _writing = false;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private string Try(Order order)
    {
        try { _write(order.Path, order.Text, order.Encoding, order.Append); return null; }
        catch (Exception e) { return e.GetType().Name + " " + e.Message; }
    }

    // Sous le verrou
    private void Say(string message)
    {
        if (_said >= MaxMessages) return;
        _said++;
        _messages.Enqueue(message);
    }
}

// La file commune du module
internal static class Journal
{
    private static readonly JournalQueue Queue = Create();

    private static JournalQueue Create()
    {
        var queue = new JournalQueue();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => queue.Wait(2000);
        return queue;
    }

    internal static void AppendAllText(string path, string text, Encoding encoding) => Queue.AppendAllText(path, text, encoding);

    internal static void WriteAllText(string path, string text, Encoding encoding) => Queue.WriteAllText(path, text, encoding);

    internal static string TakeMessage() => Queue.TakeMessage();
}
