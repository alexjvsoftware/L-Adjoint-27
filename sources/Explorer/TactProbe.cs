// Sonde tactique — LECTURE SEULE. Aucune ecriture UI, aucune valeur modifiee.
// Journalise une fois par table si le hook de liaison de ligne s'y declenche et si ses
// lignes portent un BindingExpect "objectID" (ancre prouvee de l'apercu rapide).
using System;
using System.Collections.Generic;
using HarmonyLib;
using SI.Bindable;
using UnityEngine.UIElements;

namespace FM27Explorer;

internal static class TactProbe
{
    private static readonly HashSet<IntPtr> Seen = new();
    private static int _logs;

    internal static void Report(StreamedTable table, VisualElement row)
    {
        if (table == null || row == null) return;
        var ptr = table.Pointer;
        lock (Seen) { if (!Seen.Add(ptr)) return; }
        if (System.Threading.Interlocked.Increment(ref _logs) > 20) return;

        string name = "?";
        try { name = string.IsNullOrEmpty(table.name) ? "unnamed" : table.name; } catch { }
        int cols = -1;
        try { cols = table.m_columnIDs?.Count ?? -1; } catch { }
        bool objectId = false;
        try
        {
            var expect = row.Q<BindingExpect>();
            var ps = expect?.Parameters;
            if (ps != null)
                for (int i = 0; i < ps.Count; i++)
                    if (string.Equals(ps[i]?.name, "objectID", StringComparison.Ordinal)) { objectId = true; break; }
        }
        catch { }

        Plugin.L.LogInfo("TACT_PROBE bind table='" + name + "' cols=" + cols +
                         " rowObjectID=" + objectId + " (lecture seule)");
    }
}

[HarmonyPatch]
internal static class TactProbePatches
{
    [HarmonyPatch(typeof(StreamedTable), "OnBindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnBind(StreamedTable __instance, VisualElement element, int index)
        => TactProbe.Report(__instance, element);

    [HarmonyPatch(typeof(StreamedTable), "OnRebindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnRebind(StreamedTable __instance, VisualElement element, int index)
        => TactProbe.Report(__instance, element);
}
