// Phase 10 — construction de la référence calendrier SANS ouvrir l'écran Entraînement.
// Les paires natives viennent des bindings globaux du jeu, pas de l'UI.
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
using SI.Interop;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class CalendarRefs
{
    private const uint TypeCalendar = 825241632u, Context = 825307168u;
    private const uint Session = 1198877028u, ManagerDref = 1214805357u, TeamDref = 1415930221u;
    private const uint PersonDref = 1685218662u;

    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> Kept = new();
    private static bool _logged;

    private static Bindings.Key Bind(Bindings b, string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
        Kept[key] = cb;
        return key;
    }

    private static InteropReference Pairs(Bindings b, string path, out long guid, out long dref)
    {
        guid = dref = 0;
        try
        {
            var key = Bind(b, path);
            var v = b.Get(ref key);
            var r = ((Il2CppObjectBase)v?.Get())?.TryCast<InteropReference>();
            if (r == null) return null;
            foreach (var p in r.m_id)
            {
                if (p.m_id == Session) guid = p.m_value;
                if (p.m_id == PersonDref) dref = p.m_value;
            }
            return r;
        }
        catch { return null; }
    }

    private static Bindings.Key _managerKey;
    private static bool _managerBound;
    private static long _managerRetry;

    // Identifiant de la partie chargée (il change à chaque chargement). 0 : illisible pour l'instant.
    // La liaison est gardée : cette lecture est répétée toute la durée du jeu.
    internal static long SessionId()
    {
        try
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return 0;
            Bindings b = subsystem;
            if (!_managerBound)
            {
                _managerKey = Bind(b, "game.GameCurrentManager");
                _managerBound = true;
                _managerRetry = Environment.TickCount64 + 10000;
            }
            var v = b.Get(ref _managerKey);
            var r = ((Il2CppObjectBase)v?.Get())?.TryCast<InteropReference>();
            if (r != null)
                foreach (var p in r.m_id)
                    if (p.m_id == Session)
                    {
                        _managerRetry = Environment.TickCount64 + 10000;
                        return p.m_value;
                    }
            // Longtemps illisible (menu, autre partie) : relier à neuf
            if (Environment.TickCount64 >= _managerRetry) _managerBound = false;
        }
        catch { _managerBound = false; }
        return 0;
    }

    private static void Log(string text)
    {
        if (_logged) return;
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_CALENDAR_REF.txt"),
                DateTime.UtcNow.ToString("o") + " | " + text + "\n", Encoding.UTF8);
        }
        catch { }
    }

    // Construit CalendarReference(dref équipe) à partir des bindings globaux.
    internal static CalendarReference For(TeamFixtures.TeamInfo team)
    {
        if (team == null) return null;
        try
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return null;
            var b = subsystem;
            var manager = Pairs(b, "game.GameCurrentManager", out long guid, out long managerDref);
            if (guid == 0 || managerDref == 0)
            {
                Log("paires manager incomplètes guid=" + guid + " dref=" + managerDref);
                return null;
            }
            var list = new Il2CppSystem.Collections.Generic.List<InteropReference.Pair>();
            list.Add(new InteropReference.Pair(TypeCalendar, 1));
            list.Add(new InteropReference.Pair(Context, 9));
            // Présente aussi en 27.1.1 : la référence TrainingCalendar du jeu la porte (lu le 04/12)
            list.Add(new InteropReference.Pair(Session, (int)guid));
            list.Add(new InteropReference.Pair(ManagerDref, (int)managerDref));
            list.Add(new InteropReference.Pair(TeamDref, (int)team.Dref));
            var result = new CalendarReference(list);
            Log("OK team=" + team.Id + " dref=" + team.Dref + " session=" + guid + " manager=" + managerDref);
            _logged = true;
            return result;
        }
        catch (Exception e) { Log("ERREUR " + e.GetType().Name + " " + e.Message); return null; }
    }
}
