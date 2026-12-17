// v247b : relevé en LECTURE SEULE de la condition, pour savoir pourquoi COND reste figée entre deux matchs.
// (1) Quand l'écran du jeu ouvre un canal de condition (Condition, condition, Fatigue, fatigue, Sharpness,
//     sharpness) pour une personne, on retient la clé ; chaque valeur que le jeu envoie à l'ÉCRAN pour cette clé
//     est notée dans le journal (« COND_ECRAN ») quand elle change.
// (2) Après chaque relecture de l'effectif, la condition lue par L'Adjoint est notée (« COND_LU »).
// Rien n'est écrit dans le jeu ; aucune réponse n'est retenue ni modifiée. Plafond de lignes par lancement.
using System;
using System.Collections.Generic;
using System.Linq;
using FM.GamePlugin;
using SI.Core;
using SI.Interop;
using SI.Bindable.Reference.Core;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class CondWatch
{
    private static readonly string[] Watched = { "Condition", "condition", "Fatigue", "fatigue", "Sharpness", "sharpness" };
    private const int MaxKeys = 4000, MaxLines = 1500;

    private static Dictionary<uint, string> _ids;   // identifiant de propriété -> nom surveillé
    private static readonly Dictionary<ulong, (int person, string prop)> Keys = new();
    private static readonly Dictionary<(int person, string prop), string> Last = new();
    private static int _lines;

    internal static bool Watching => Keys.Count > 0 && _lines < MaxLines;

    private static bool Off => !ColonneSettings.Flag("condition_pct") || _lines >= MaxLines;

    private static Dictionary<uint, string> Ids()
    {
        if (_ids != null) return _ids;
        var d = new Dictionary<uint, string>();
        foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
            if (kv.Value?.Name is string n && Watched.Contains(n, StringComparer.Ordinal) && !d.ContainsKey(kv.Key)) d[kv.Key] = n;
        Plugin.L.LogMessage("COND_RELEVE propriétés connues du jeu : " +
                            string.Join(", ", Watched.Select(w => d.ContainsValue(w) ? w : w + " (absente)")));
        return _ids = d;
    }

    // Appelé pour chaque canal ouvert par l'écran (pas les nôtres)
    internal static void OnUiOpenChannel(InteropReference reference, uint propertyId, ulong key)
    {
        if (Off || reference == null || Keys.Count >= MaxKeys) return;
        if (!Ids().TryGetValue(propertyId, out var prop)) return;
        if (Names.TypeOf(reference) != "person") return;   // v248 : joueurs en match (« matchplayer ») ignorés : ils remplissaient le relevé
        int dref = 0;
        var ids = reference.m_id;
        for (int i = 0; i < ids.Count; i++) if (ids[i].m_id == Probe.KeyDref) { dref = ids[i].m_value; break; }
        if (dref == 0) return;
        Keys[key] = (dref - Probe.PersonDrefBase, prop);
    }

    // Appelé pour chaque valeur envoyée par le jeu (lecture seule)
    internal static void OnValue(ulong key, TypedValue v)
    {
        if (!Keys.TryGetValue(key, out var slot)) return;
        string s;
        try { s = ValueText.Format(v, -3); } catch (Exception e) { s = "err:" + e.GetType().Name; }
        s = (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        if (s.Length > 160) s = s.Substring(0, 160) + "…";
        if (Last.TryGetValue(slot, out var old) && old == s) return;
        Last[slot] = s;
        Note($"COND_ECRAN {GameDate.Date:yyyy-MM-dd} personne {slot.person} {slot.prop} = {s}");
    }

    // Après une relecture de l'effectif : ce que L'Adjoint a lu
    internal static void OnSquadRead(DateTime date, IReadOnlyDictionary<int, int> conditions)
    {
        if (Off || conditions == null || conditions.Count == 0) return;
        Note($"COND_LU {date:yyyy-MM-dd} : " + string.Join(" ", conditions.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}")));
    }

    private static void Note(string line)
    {
        if (_lines >= MaxLines) return;
        _lines++;
        Plugin.L.LogInfo(_lines == MaxLines ? line + " (plafond du relevé atteint)" : line);
    }
}
