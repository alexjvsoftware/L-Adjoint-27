// Phase 10 — sonde LECTURE SEULE des équipes d'entraînement du club du manager.
// Écrit PHASE10_TEAMS.txt une fois que les 3 lignes sont stabilisées.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using FM.UI;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;

namespace FM27Explorer;

internal static class TeamProbe
{
    private static bool _done, _built;
    private static readonly RetryPace Pace = new(60, 30);
    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> Kept = new();
    private static readonly string[] Props = { "UniqueId", "Name", "TeamType", "Club.UniqueId", "CanViewTraining" };
    private static readonly List<Dictionary<string, Bindings.Key>> Rows = new();
    private static readonly List<long> Drefs = new();

    private static Bindings.Key Bind(Bindings b, string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
        Kept[key] = cb;
        return key;
    }

    private static string Text(Bindings b, Bindings.Key key)
    {
        var k = key;
        var v = b.Get(ref k);
        return v == null || v.IsNull ? "" : (v.AsString() ?? "");
    }

    internal static void Tick()
    {
        if (_done || !Pace.Allow()) return;
        try
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return;
            Bindings b = subsystem;
            if (!_built)
            {
                var listKey = Bind(b, "game.GameCurrentManagerClubTeam.Club.TrainingTeams");
                var raw = b.Get(ref listKey);
                var list = ((Il2CppObjectBase)raw?.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
                if (list == null || list.Count == 0 || list.Count > 16) return;
                foreach (var row in list)
                {
                    var o = ((Il2CppObjectBase)row?.Get())?.TryCast<TeamReference>();
                    if (o == null) continue;
                    long dref = 0;
                    try
                    {
                        var ir = (SI.Interop.InteropReference)(object)o;
                        foreach (var pair in ir.m_id) if (pair.m_id == 1685218662u) { dref = pair.m_value; break; }
                    }
                    catch { }
                    Drefs.Add(dref);
                    var rootName = "ProbeTeam" + Guid.NewGuid().ToString("N");
                    var span = Il2CppSystem.MemoryExtensions.AsSpan(rootName);
                    b.Create(ref span, Bindings.NodeFlags.None);
                    var field = Il2CppSystem.MemoryExtensions.AsSpan(rootName + ".row");
                    var node = b.Create(ref field, Bindings.NodeFlags.None);
                    b.Set(ref node, TypedValue.Create<TeamReference>(o), (Bindings.SetFlags)0);
                    var keys = new Dictionary<string, Bindings.Key>();
                    foreach (var p in Props) keys[p] = Bind(b, rootName + ".row." + p);
                    Rows.Add(keys);
                }
                _built = Rows.Count > 0;
                return;
            }

            var sb = new StringBuilder("TRAINING_TEAMS=" + Rows.Count + "\n");
            for (int index = 0; index < Rows.Count; index++)
            {
                var keys = Rows[index];
                var id = Text(b, keys["UniqueId"]);
                var type = Text(b, keys["TeamType"]);
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(type)) return; // pas encore prêt
                sb.Append(id).Append(" | Dref=").Append(index < Drefs.Count ? Drefs[index] : 0);
                foreach (var p in Props)
                {
                    if (p == "UniqueId") continue;
                    sb.Append(" | ").Append(p).Append('=').Append(Text(b, keys[p]));
                }
                sb.Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_TEAMS.txt"), sb.ToString(), Encoding.UTF8);
            _done = true;
        }
        catch { }
    }
}
