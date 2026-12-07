// Phase 10 — sonde LECTURE SEULE du calendrier d'entraînement.
// Aucun nouveau Harmony patch : se branche sur AddNodePrefix, OnChannelDataChangedPrefix
// et SendDataResponseInternalPostfix déjà installés. Aucune écriture.
using System;
using System.Collections.Generic;
using System.IO;
using FM.GamePlugin;
using Il2CppInterop.Runtime;
using SI.Bindable;
using SI.Core;

namespace FM27Explorer;

internal sealed class DateObs
{
    internal string Name;
    internal long Code;
    internal ulong ParentKey;
}

internal static class TrainingProbe
{
    private const int MaxEntries = 200;
    private static readonly List<string> Buffer = new();
    private static readonly HashSet<ulong> TrackedKeys = new();
    private static readonly HashSet<string> LoggedNodeNames = new();
    // Valeurs de date lues directement : clé -> observation. Consommées par TrainingAdvisor.
    internal static readonly Dictionary<ulong, DateObs> ObservedDates = new();
    private static readonly Dictionary<ulong, ulong> ParentByNode = new();
    internal static long TeamUniqueId = -1;
    private static int _logs;

    // v207 : la sonde ne travaille que si ses données servent (ancien conseil hebdomadaire) ou tant
    // que ses lignes de diagnostic ne sont pas toutes écrites. Avant, elle rouvrait le fichier de
    // réglages à chaque nœud quand elle était coupée, et ne s'arrêtait jamais quand elle était allumée.
    private static bool Enabled =>
        ColonneSettings.Flag("phase10_probe") && (_logs < MaxEntries || LegacyAdvice);

    private static bool LegacyAdvice =>
        ColonneSettings.Flag("phase10_advisory") && !ColonneSettings.Flag("phase10_teamauto") &&
        !ColonneSettings.Flag("phase10_manual");

    private static void Add(string line)
    {
        if (!Enabled) return;
        lock (Buffer)
        {
            if (Buffer.Count >= MaxEntries) return;
            Buffer.Add(line);
        }
    }

    internal static void ObserveNode(Bindings.Key key, Bindings.Key parentKey, uint propertyId)
    {
        if (!Enabled) return;
        try
        {
            string name = null;
            try { name = Names.Property(propertyId); } catch { }
            if (string.IsNullOrEmpty(name)) return;
            var low = name.ToLowerInvariant();
            if (!(low.Contains("training") || low.Contains("week") || low.Contains("fixture") ||
                  low.Contains("date") || low.Contains("game"))) return;
            TrackedKeys.Add(key.m_key);
            ParentByNode[key.m_key] = parentKey.m_key;
            if (LoggedNodeNames.Add(name))
                Add("NODE " + name + " key=" + key.m_key.ToString("X"));
        }
        catch { }
    }

    internal static void ObserveValues(Il2CppSystem.ReadOnlySpan<ulong> keys,
        Il2CppSystem.Collections.Generic.List<TypedValue> values)
    {
        if (!Enabled || TrackedKeys.Count == 0) return;
        try
        {
            int n = Math.Min(keys.Length, values?.Count ?? 0);
            for (int i = 0; i < n; i++)
            {
                var k = keys[i];
                if (!TrackedKeys.Contains(k)) continue;
                var v = values?[i];
                if (v == null) continue;
                string type = "?";
                try { type = v.DataType?.FullName ?? "?"; } catch { }
                string text = "";
                try { text = v.AsString() ?? ""; } catch { }
                if (text.Length > 60) text = text.Substring(0, 60);
                Add("VALUE key=" + k.ToString("X") + " type=" + type + " text=" + text.Replace("\n", " "));
            }
        }
        catch { }
    }

    internal static void ObserveValues(Il2CppSystem.Span<ulong> keys,
        Il2CppSystem.Collections.Generic.List<TypedValue> values)
    {
        if (!Enabled || TrackedKeys.Count == 0) return;
        try
        {
            int n = Math.Min(keys.Length, values?.Count ?? 0);
            for (int i = 0; i < n; i++)
            {
                var k = keys[i];
                var v = values?[i];
                if (v == null) continue;
                string type = "?";
                try { type = v.DataType?.FullName ?? "?"; } catch { }
                bool tracked = TrackedKeys.Contains(k);
                bool interesting = type.ToLowerInvariant().Contains("training") ||
                                   type.ToLowerInvariant().Contains("week") ||
                                   type.ToLowerInvariant().Contains("date");
                if (!tracked && !interesting) continue;
                string text = "";
                try { text = v.AsString() ?? ""; } catch { }
                if (text.Length > 60) text = text.Substring(0, 60);
                Add("VALUE2 key=" + k.ToString("X") + " type=" + type + " text=" + text.Replace("\n", " "));
            }
        }
        catch { }
    }

    private static int _readFrames, _cursor;

    internal static void ReadTracked()
    {
        if (!Enabled || TrackedKeys.Count == 0 || (_readFrames++ & 15) != 0) return;
        try
        {
            var bindings = GameSubsystems.GetOptional<BindingSubsystem>();
            if (bindings == null) return;
            var keys = new List<ulong>(TrackedKeys);
            int budget = Math.Min(32, keys.Count);
            for (int j = 0; j < budget; j++)
            {
                var raw = keys[(_cursor + j) % keys.Count];
                _cursor = (_cursor + 1) % keys.Count;
                var key = new Bindings.Key(raw);
                if (!bindings.TryGetNode(ref key, out var node) || node == null) continue;
                var v = node.Value;
                if (v == null) continue;
                string type = "?";
                try { type = v.DataType?.FullName ?? "?"; } catch { }
                string text = "";
                try { text = v.AsString() ?? ""; } catch { }
                var name = node.Name ?? "";
                var lowName = name.ToLowerInvariant();
                if (lowName.Contains("date") || type.ToLowerInvariant().Contains("date"))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(text, @"Data1\s*=\s*(\d+)");
                    if (m.Success && long.TryParse(m.Groups[1].Value, out var code))
                    {
                        ulong parent = 0;
                        ParentByNode.TryGetValue(raw, out parent);
                        ObservedDates[raw] = new DateObs { Name = name, Code = code, ParentKey = parent };
                    }
                }
                if (lowName.Contains("teamuniqueid"))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(text, @"=\s*(\d+)");
                    if (m.Success && long.TryParse(m.Groups[1].Value, out var id)) TeamUniqueId = id;
                }
                if (text.Length > 60) text = text.Substring(0, 60);
                Add("DIRECT key=" + raw.ToString("X") + " name=" + name +
                    " type=" + type + " text=" + text.Replace("\n", " "));
            }
        }
        catch { }
    }

    internal static void Flush()
    {
        if (!Enabled) return;
        lock (Buffer)
        {
            if (Buffer.Count == 0) return;
            foreach (var line in Buffer)
                if (_logs++ < MaxEntries) Plugin.L.LogInfo("TRAIN_PROBE " + line);
            Buffer.Clear();
        }
        if (Enabled) return;
        TrackedKeys.Clear();
        ParentByNode.Clear();
        LoggedNodeNames.Clear();
        Plugin.L.LogInfo("TRAIN_PROBE terminée (" + MaxEntries + " lignes) : sonde à l'arrêt.");
    }
}
