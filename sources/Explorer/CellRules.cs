// Règles des colonnes sans dépendance au jeu, essayées hors jeu par le banc ReglesHarness.
using System;
using System.Collections.Generic;

namespace FM27Explorer;

// Dernières lignes liées par le jeu, rangées par tableau. Une ligne réutilisée remplace son ancienne
// fiche ; au-delà de la capacité, les lignes liées depuis le plus longtemps sont oubliées.
internal sealed class BoundRows<T>
{
    private readonly int _capacity;
    private readonly Dictionary<IntPtr, LinkedListNode<(IntPtr Row, IntPtr Table, T Value)>> _rows = new();
    private readonly LinkedList<(IntPtr Row, IntPtr Table, T Value)> _order = new();

    internal BoundRows(int capacity) => _capacity = capacity;

    internal int Count => _rows.Count;

    internal void Set(IntPtr table, IntPtr row, T value)
    {
        if (_rows.TryGetValue(row, out var node)) _order.Remove(node);
        _rows[row] = _order.AddLast((row, table, value));
        while (_rows.Count > _capacity)
        {
            var oldest = _order.First;
            _order.RemoveFirst();
            _rows.Remove(oldest.Value.Row);
        }
    }

    internal HashSet<IntPtr> Tables()
    {
        var tables = new HashSet<IntPtr>();
        foreach (var entry in _order) tables.Add(entry.Table);
        return tables;
    }

    // Copie : l'appelant peut relier des lignes pendant qu'il la parcourt.
    internal List<T> Of(IntPtr table)
    {
        var found = new List<T>();
        foreach (var entry in _order)
            if (entry.Table == table) found.Add(entry.Value);
        return found;
    }
}

// Après un ajout de colonnes, le jeu ne colore rien avant la liaison suivante des lignes (un tri).
// Les tableaux concernés sont donc recolorés pendant quelques secondes, le temps que les cellules existent.
internal sealed class RecolorPlan
{
    private readonly int _everyMs, _forMs;
    private readonly Dictionary<IntPtr, (long Next, long Until)> _tables = new();

    internal RecolorPlan(int everyMs, int forMs)
    {
        _everyMs = everyMs;
        _forMs = forMs;
    }

    internal int Count => _tables.Count;

    // Une nouvelle demande repart pour toute la durée.
    internal void Ask(IntPtr table, long now) => _tables[table] = (now + _everyMs, now + _forMs);

    // Tableaux à recolorer maintenant (null : aucun). Last : dernier passage pour ce tableau.
    internal List<(IntPtr Table, bool Last)> Due(long now)
    {
        if (_tables.Count == 0) return null;
        List<(IntPtr, bool)> due = null;
        foreach (var pair in _tables)
            if (now >= pair.Value.Next) (due ??= new()).Add((pair.Key, now >= pair.Value.Until));
        if (due == null) return null;
        foreach (var (table, last) in due)
        {
            if (last) _tables.Remove(table);
            else _tables[table] = (now + _everyMs, _tables[table].Until);
        }
        return due;
    }
}
