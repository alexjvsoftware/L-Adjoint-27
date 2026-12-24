// Phase 10 — relecture LECTURE SEULE de la semaine cible après assignation.
// Même mécanisme que CalendarDayProbe : TrainingScheduleWeek.<jour> expose la date du
// jour et la liste des événements. Aucune écriture dans FM, aucun clic, aucun hook.
// But : transformer « ASSIGNATION_ENVOYEE » (preuve d'envoi) en « ASSIGNATION_APPLIQUEE »
// (preuve de pose), ou avouer honnêtement « VERIF_INDISPONIBLE ».
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using FM.UI;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Core;
using SI.Interop;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class Phase10Verify
{
    private const uint DateKey = 1131498817u, EventsKey = 1764833643u;
    // Type d'événement « 1001 » (mécanisme SMT) : jamais rencontré dans les lectures du 30/11 au 04/12,
    // où les matchs se reconnaissent à la séance nommée « Match ». Les deux sont acceptés.
    private const uint MatchType = 1332900694u;
    private const uint TeamDref = 1415930221u, SessionKey = 1198877028u;
    private static readonly string[] Days =
        { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
    // Le jeu peut être en français : les noms d'enfants natifs suivent parfois la langue.
    private static readonly string[] DaysFr =
        { "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche" };

    internal sealed class Acc
    {
        internal int DaysRead, DatesOk, Events, DaysWithEventsKey;
        internal bool EditableSeen, Editable = true;
        internal DateTime Monday;
        internal readonly List<int> MatchIdx = new();
        internal readonly List<string> Found = new();
        internal readonly List<string> Codes = new();
        internal readonly Dictionary<string, int> Categories = new();
    }

    // Lecture d'un jour, sans dépendre du nom de l'enfant (anglais, français ou ordre).
    private static void Accumulate(TypedValue v, int i, DateTime monday, Acc acc)
    {
        if (v == null || v.IsNull) return;
        var rec = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
        if (rec == null) return;
        acc.Monday = monday;
        acc.DaysRead++;
        var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
        foreach (var kv in d)
        {
            if (!string.Equals(Names.Property(kv.Key), "CanEditTrainingSchedule", StringComparison.Ordinal)) continue;
            acc.EditableSeen = true;
            if (kv.Value != null && kv.Value.DataType?.FullName == "System.Boolean" && !kv.Value.Get<bool>())
                acc.Editable = false;
        }
        if (d.ContainsKey(DateKey))
        {
            try
            {
                var gd = d[DateKey].Get<FM.GamePlugin.GameDate>();
                var native = FM.GamePlugin.GameDate.ToDateTime(gd);
                if (new DateTime(native.Year, native.Month, native.Day) == monday.AddDays(i).Date) acc.DatesOk++;
            }
            catch { }
        }
        if (!d.ContainsKey(EventsKey)) return;
        acc.DaysWithEventsKey++;
        var ev = ((Il2CppObjectBase)d[EventsKey].Get())
            ?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (ev == null) return;
        acc.Events += ev.Count;
        foreach (var item in ev)
        {
            // Un événement = une séance. On collecte ses textes une seule fois, puis on
            // les mappe vers un code de séance (preuve sémantique) et on les ajoute au
            // dump texte (diagnostic historique).
            var texts = new List<string>();
            CollectStrings(item, texts, 0);
            bool known = AddSessionCode(texts, acc);
            acc.Found.AddRange(texts);
            bool match = IsMatch(item, texts);
            if (match && !acc.MatchIdx.Contains(i)) acc.MatchIdx.Add(i);
            if (!known && !match) NoteUnknown(texts);
        }
    }

    // Un texte d'événement peut contenir plusieurs chaînes (ex. "En déplacement",
    // "Extérieur", "E"). On ne retient que le premier libellé de séance connu, afin
    // qu'un événement ne compte qu'une fois dans la signature.
    // Un événement du calendrier est-il un match ?
    private static bool IsMatch(TypedValue item, List<string> texts)
    {
        foreach (var t in texts)
            if (Phase10Rules.IsMatchLabel(t)) return true;
        var er = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
        if (er == null) return false;
        var ed = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)er;
        return ed.ContainsKey(MatchType) &&
               string.Equals(ed[MatchType].AsString(), "1001", StringComparison.Ordinal);
    }

    // Séances dont aucun texte n'est connu : notées une fois chacune (40 au plus par lancement du jeu),
    // pour compléter la liste à partir de ce que ce jeu affiche vraiment
    private static readonly HashSet<string> Unknown = new(StringComparer.Ordinal);

    private static void NoteUnknown(List<string> texts)
    {
        if (texts == null || texts.Count == 0 || Unknown.Count >= 40) return;
        var line = Phase10Rules.UnknownSessionLine(texts);   // v240 : ni rencontres ni données encodées
        if (line == null || !Unknown.Add(line)) return;
        try { Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_SEANCES_INCONNUES.txt"), line + "\n", Encoding.UTF8); }
        catch { }
    }

    private static bool AddSessionCode(List<string> texts, Acc acc)
        => acc != null && Phase10Sessions.Add(texts, acc.Codes, acc.Categories);

    internal static string SignatureOf(Acc acc)
        => acc == null || acc.Codes.Count == 0 ? "-" : string.Join(",", acc.Codes);

    internal static string CategoriesOf(Acc acc) => Phase10Sessions.Describe(acc?.Categories);

    // Le verdict est explicitement marqué « heuristique » dans le journal.
    internal static string Verdict(string file, Acc acc)
        => Phase10Sessions.Verdict(file, acc?.Categories, acc?.Codes.Count ?? 0, acc?.Codes);

    // Relecture légère pour le garde anti-remplacement : aucune écriture de fichier,
    // contrairement à ReadWeek() qui écrit PHASE10_VERIFY.txt à chaque appel.
    internal static Acc ReadQuick(CalendarReference calendar, DateTime monday)
    {
        var acc = new Acc { Monday = monday };
        if (calendar == null) return acc;
        try
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return acc;
            var picked = Pick(calendar);
            if (picked == null) return acc;
            // Le calendrier de cette équipe et lui seul : jamais jugée sur celui d'une autre
            acc = ReadInPlace(subsystem, Val(picked, TeamDref), Val(picked, SessionKey), monday, false);
            if (Complete(acc)) return acc;
            var live = ReadLive(subsystem, calendar, monday);
            if (Complete(live)) return live;
        }
        catch { }
        return acc;
    }

    internal struct Result
    {
        public Result() { }
        internal bool Readable;     // 7 jours lus ET datés correctement
        internal bool NameFound;    // le nom du programme apparaît dans la semaine
        internal bool EventsKnown;  // la clé Events existe au moins un jour
        internal int Events;        // nombre total d'événements de la semaine
        internal bool EditableKnown;// clé CanEditTrainingSchedule réellement lue
        internal bool Editable;     // toutes les valeurs lues sont True
        internal string Signature = "-";   // codes de séances dans l'ordre des jours
        internal string Categories = "-";  // comptage TU/DEV/PHYS/EXTRA/MATCH
        internal string Verdict = "INDETERMINE";
    }

    // Trace de la source utilisée pour la dernière relecture (diagnostic uniquement).
    internal static string LastSource = "?";

    private static long Val(InteropReference r, uint id)
    {
        try { foreach (var pair in r.m_id) if (pair.m_id == id) return pair.m_value; }
        catch { }
        return 0;
    }

    private static bool _refsDumped;
    private static readonly Dictionary<string, DateTime> PickDiagLast = new(StringComparer.Ordinal);
    private const int PickDiagMax = 40;
    private static int PickDiagLines;

    // Diagnostic PAR APPEL de Pick() (borné), pour savoir quel dref est demandé et
    // lequel est réellement retenu. Fichier séparé pour ne pas noyer PHASE10_APPLY_LOG.
    private static void LogPickDiag(string team, long wantDref, long wantSession,
                                    CalendarReference chosen, string source)
    {
        if (!NoteAuto.Diagnostics || PickDiagLines >= PickDiagMax) return;
        var key = string.IsNullOrEmpty(team) ? "?" : team;
        var now = DateTime.UtcNow;
        if (PickDiagLast.TryGetValue(key, out var last) && (now - last).TotalSeconds < 5) return;
        PickDiagLast[key] = now;
        PickDiagLines++;
        try
        {
            long uiDref = Phase10Capture.CalendarTarget == null
                ? 0 : Val(Phase10Capture.CalendarTarget, TeamDref);
            var sb = new StringBuilder("PICK | ").Append(now.ToString("o"))
              .Append(" | team=").Append(key)
              .Append(" | wantDref=").Append(wantDref)
              .Append(" | wantSession=").Append(wantSession)
              .Append(" | uiDref=").Append(uiDref)
              .Append(" | source=").Append(source)
              .Append(" | chosenDref=").Append(chosen == null ? 0 : Val(chosen, TeamDref))
              .Append('\n');
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_PICK_TRACE.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static CalendarReference FinishPick(CalendarReference cal, string team,
                                                 long wantDref, long wantSession)
    {
        LogPickDiag(team, wantDref, wantSession, cal, LastSource);
        return cal;
    }

    private static void AppendRef(StringBuilder sb, string label, InteropReference r)
    {
        sb.Append(label).Append(" | type=").Append(Names.TypeOf(r)).Append('\n');
        try
        {
            foreach (var p in r.m_id)
                sb.Append("  ").Append(Names.Reference(p.m_id)).Append('(').Append(p.m_id)
                  .Append(")=").Append(p.m_value).Append('\n');
        }
        catch (Exception e) { sb.Append("  ERREUR ").Append(e.GetType().Name).Append('\n'); }
    }

    // Comparaison unique des paires pour comprendre pourquoi la référence UI était rejetée.
    private static void DumpRefs(InteropReference ui, InteropReference assigned)
    {
        if (_refsDumped || !NoteAuto.Diagnostics) return;
        _refsDumped = true;
        try
        {
            var sb = new StringBuilder("CALENDAR COMPARE\n");
            AppendRef(sb, "UI", ui);
            AppendRef(sb, "RECONSTRUITE", assigned);
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_CALENDAR_COMPARE.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    // Parcours SMT : depuis Bindings.RootNode, chercher un nœud « TrainingCalendar »
    // dont la valeur est un CalendarReference de la même équipe.
    private static CalendarReference FindTrainingCalendar(Bindings b, long teamDref, long session)
    {
        using var mesure = Sections.Measure("parcours du calendrier", true);
        try
        {
            var root = b.RootNode;
            if (root == null) return null;
            var stack = new Stack<IReadOnlyNode>();
            stack.Push(root);
            int visited = 0;
            while (stack.Count > 0 && visited < 12000)
            {
                var node = stack.Pop();
                visited++;
                if (node == null) continue;
                if (string.Equals(node.Name, "TrainingCalendar", StringComparison.Ordinal))
                {
                    var v = node.Value;
                    if (v != null && !v.IsNull && v.DataType?.FullName == "FM.UI.CalendarReference")
                    {
                        var cal = ((Il2CppObjectBase)v.Get())?.TryCast<CalendarReference>();
                        if (cal != null)
                        {
                            long dref = Val(cal, TeamDref), sess = Val(cal, SessionKey);
                            if ((teamDref == 0 || dref == 0 || dref == teamDref) &&
                                (session == 0 || sess == 0 || sess == session)) return cal;
                        }
                    }
                }
                var child = node.FirstChild;
                while (child != null)
                {
                    stack.Push(child);
                    child = child.NextSibling;
                }
            }
        }
        catch { }
        return null;
    }

    // Lecture EN PLACE depuis Bindings.RootNode (mécanisme SMT) : on ne copie pas la
    // CalendarReference dans une racine synthétique, on descend dans les enfants réels
    // du nœud TrainingCalendar. C'est la seule voie observée qui expose les jours.
    private static bool Matches(CalendarReference cal, long teamDref, long session)
    {
        long dref = Val(cal, TeamDref), sess = Val(cal, SessionKey);
        return (teamDref == 0 || dref == 0 || dref == teamDref) &&
               (session == 0 || sess == 0 || sess == session);
    }

    private static void CollectDayNode(IReadOnlyNode node, DateTime monday, Acc acc, HashSet<int> seen)
    {
        CollectDayValue(node.Value, monday, acc, seen, 0);
    }

    // Les jours ne sont pas des enfants directs du CalendarReference : ils sont dans
    // WeeksOverview / DaysOverview, des List<TypedValue>. On descend donc dans les
    // listes et les sous-records, avec des bornes strictes (aucune écriture).
    private static void CollectDayValue(TypedValue v, DateTime monday, Acc acc, HashSet<int> seen, int depth)
    {
        if (v == null || v.IsNull || depth > 3) return;
        Il2CppSystem.Object obj;
        try { obj = v.Get(); } catch { return; }
        if (obj == null) return;
        var baseObj = (Il2CppObjectBase)obj;
        var rec = baseObj.TryCast<Record>();
        if (rec != null)
        {
            var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
            if (d.ContainsKey(DateKey))
            {
                int idx = -1;
                try
                {
                    var gd = d[DateKey].Get<FM.GamePlugin.GameDate>();
                    var native = FM.GamePlugin.GameDate.ToDateTime(gd);
                    idx = (int)(new DateTime(native.Year, native.Month, native.Day).Date - monday.Date).TotalDays;
                }
                catch { }
                if (idx >= 0 && idx <= 6 && seen.Add(idx))
                    Accumulate(v, idx, monday, acc);
            }
            if (depth < 3)
            {
                int n = 0;
                foreach (var kv in d)
                {
                    if (n++ >= 200) break;
                    CollectDayValue(kv.Value, monday, acc, seen, depth + 1);
                }
            }
            return;
        }
        var list = baseObj.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list != null)
        {
            int n = 0;
            foreach (var item in list)
            {
                if (n++ >= 300) break;
                CollectDayValue(item, monday, acc, seen, depth + 1);
            }
        }
    }

    private static void HarvestCalendar(IReadOnlyNode start, DateTime monday, Acc acc, HashSet<int> seen)
    {
        var stack = new Stack<KeyValuePair<IReadOnlyNode, int>>();
        stack.Push(new KeyValuePair<IReadOnlyNode, int>(start, 0));
        int visited = 0;
        while (stack.Count > 0 && visited < 6000 && acc.DaysRead < 7)
        {
            var cur = stack.Pop();
            visited++;
            var node = cur.Key;
            if (node == null) continue;
            CollectDayNode(node, monday, acc, seen);
            if (cur.Value >= 12) continue;
            var child = node.FirstChild;
            while (child != null)
            {
                stack.Push(new KeyValuePair<IReadOnlyNode, int>(child, cur.Value + 1));
                child = child.NextSibling;
            }
        }
    }

    internal static Acc ReadInPlace(Bindings b, long teamDref, long session, DateTime monday, bool allowFallback = true)
    {
        using var mesure = Sections.Measure("parcours des matchs", true);
        var acc = new Acc { Monday = monday };
        if (b == null) return acc;
        try
        {
            var root = b.RootNode;
            if (root == null) return acc;
            // Passe 1 : référence strictement ciblée. Passe 2 (secours, lecture seule) :
            // accepter tout CalendarReference, car Pick() peut fournir la référence de
            // contrôle alors que les jours sont sur une autre référence du même arbre.
            for (int pass = 0; pass < (allowFallback ? 2 : 1) && acc.DaysRead == 0; pass++)
            {
                long wantDref = pass == 0 ? teamDref : 0;
                long wantSession = pass == 0 ? session : 0;
                var stack = new Stack<KeyValuePair<IReadOnlyNode, int>>();
                stack.Push(new KeyValuePair<IReadOnlyNode, int>(root, 0));
                int visited = 0;
                while (stack.Count > 0 && visited < 12000 && acc.DaysRead < 7)
                {
                    var cur = stack.Pop();
                    visited++;
                    var node = cur.Key;
                    if (node == null) continue;
                    var v = node.Value;
                    if (v != null && !v.IsNull &&
                        (string.Equals(node.Name, "TrainingCalendar", StringComparison.Ordinal) ||
                         (v.DataType?.FullName ?? "").IndexOf("CalendarReference", StringComparison.Ordinal) >= 0))
                    {
                        var cal = ((Il2CppObjectBase)v.Get())?.TryCast<CalendarReference>();
                        if (cal != null && Matches(cal, wantDref, wantSession))
                        {
                            long dref = Val(cal, TeamDref);
                            if (NoteAuto.Diagnostics && InplaceDumpedTeams.Add(dref)) DumpInPlaceNode(node, cal);
                            // Un candidat par calendrier : on ne mélange jamais les jours
                            // de deux équipes différentes dans le même acc.
                            var local = new Acc { Monday = monday };
                            HarvestCalendar(node, monday, local, new HashSet<int>());
                            if (local.DaysRead > acc.DaysRead) acc = local;
                            if (acc.DaysRead >= 7) break;
                        }
                    }
                    if (cur.Value >= 10) continue;
                    var child = node.FirstChild;
                    while (child != null)
                    {
                        stack.Push(new KeyValuePair<IReadOnlyNode, int>(child, cur.Value + 1));
                        child = child.NextSibling;
                    }
                }
            }
        }
        catch { }
        if (acc.DaysRead > 0) LastSource = "inplace";
        // Aucun candidat n'a « matché » (souvent parce que Pick() a remplacé le dref) : relevés de mise au point,
        // sans effet sur la décision ni la vérification. Avec touches_dev=1 seulement (v230) : ils reparcouraient
        // l'arbre de l'interface sur le fil du jeu à chaque lecture vide, écran Entraînement fermé
        if (acc.DaysRead == 0 && NoteAuto.Diagnostics)
        {
            if (!_inplaceDiagDumped) DumpFirstCalendar(b);
            if (!_extendedDumped) DumpAllCalendarNodes(b);
            DumpAllCalendarRefs(b);
        }
        return acc;
    }

    // Dump direct de TOUS lesCalendarReference de l'arbre (lecture seule), pour
    // identifier celui qui expose TrainingScheduleWeek(s) / CalendarWeekAsList.
    private static void DumpAllCalendarRefs(Bindings b)
    {
        if (b == null) return;
        // Écriture répétée (throttlée) dès que des références sont visibles : cela
        // permet de capturer l'état précis de la vue hebdomadaire quand elle s'ouvre.
        if (DateTime.UtcNow < _nextRefsDiagUtc) return;
        _nextRefsDiagUtc = DateTime.UtcNow.AddSeconds(30);
        using var mesure = Sections.Measure("parcours de diagnostic", true);
        try
        {
            var root = b.RootNode;
            if (root == null) return;
            var sb = new StringBuilder("CALENDAR REFS | " + DateTime.UtcNow.ToString("o") + "\n");
            var stack = new Stack<IReadOnlyNode>();
            stack.Push(root);
            int visited = 0, found = 0;
            while (stack.Count > 0 && visited < 30000 && found < 12 && sb.Length < 200000)
            {
                var node = stack.Pop();
                visited++;
                if (node == null) continue;
                var v = node.Value;
                if (v != null && !v.IsNull &&
                    (v.DataType?.FullName ?? "").IndexOf("CalendarReference", StringComparison.Ordinal) >= 0)
                {
                    var cal = ((Il2CppObjectBase)v.Get())?.TryCast<CalendarReference>();
                    if (cal != null)
                    {
                        found++;
                        sb.Append("=== REF ").Append(found).Append(" node=").Append(node.Name ?? "?")
                          .Append(" type=").Append(v.DataType.FullName).Append('\n');
                        try
                        {
                            foreach (var p in cal.m_id)
                                sb.Append("  PAIRE ").Append(Names.Reference(p.m_id)).Append('(').Append(p.m_id)
                                  .Append(")=").Append(p.m_value).Append('\n');
                        }
                        catch { }
                        int i = 0;
                        var ch = node.FirstChild;
                        while (ch != null && i < 40)
                        {
                            sb.Append("  ENFANT ").Append(i).Append(' ').Append(ch.Name ?? "?")
                              .Append(" | ").Append(ch.Value?.DataType?.FullName ?? "null")
                              .Append(" | ").Append(ShortValue(ch.Value, 0)).Append('\n');
                            try
                            {
                                var lv = ch.Value;
                                if (lv != null && !lv.IsNull)
                                {
                                    var lst = ((Il2CppObjectBase)lv.Get())
                                        ?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
                                    if (lst != null)
                                    {
                                        sb.Append("    LIST count=").Append(lst.Count).Append('\n');
                                        int j = 0;
                                        foreach (var item in lst)
                                        {
                                            if (j++ >= 20) { sb.Append("    …\n"); break; }
                                            sb.Append("    ITEM ").Append(j).Append(' ')
                                              .Append(ShortValue(item, 1)).Append('\n');
                                        }
                                    }
                                }
                            }
                            catch { }
                            i++;
                            ch = ch.NextSibling;
                        }
                    }
                }
                var child = node.FirstChild;
                while (child != null)
                {
                    stack.Push(child);
                    child = child.NextSibling;
                }
            }
            sb.Append("VISITES=").Append(visited).Append(" REFS=").Append(found).Append('\n');
            if (found > 0)
            {
                Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_CALENDAR_REFS.txt"),
                    sb.ToString(), Encoding.UTF8);
            }
        }
        catch { }
    }

    private static void DumpFirstCalendar(Bindings b)
    {
        if (_inplaceDiagDumped || b == null) return;
        try
        {
            var root = b.RootNode;
            if (root == null) return;
            var stack = new Stack<KeyValuePair<IReadOnlyNode, int>>();
            stack.Push(new KeyValuePair<IReadOnlyNode, int>(root, 0));
            int visited = 0;
            while (stack.Count > 0 && visited < 12000)
            {
                var cur = stack.Pop();
                visited++;
                var node = cur.Key;
                if (node == null) continue;
                var v = node.Value;
                if (v != null && !v.IsNull &&
                    (v.DataType?.FullName ?? "").IndexOf("CalendarReference", StringComparison.Ordinal) >= 0)
                {
                    var cal = ((Il2CppObjectBase)v.Get())?.TryCast<CalendarReference>();
                    if (cal != null)
                    {
                        _inplaceDiagDumped = true;
                        DumpInPlaceNode(node, cal);
                        return;
                    }
                }
                if (cur.Value >= 10) continue;
                var child = node.FirstChild;
                while (child != null)
                {
                    stack.Push(new KeyValuePair<IReadOnlyNode, int>(child, cur.Value + 1));
                    child = child.NextSibling;
                }
            }
        }
        catch { }
    }

    private sealed class PathNode
    {
        internal IReadOnlyNode Node;
        internal int Depth;
        internal string Path;
    }

    // Lecture d'un chemin par Bindings.Get (lecture seule), avec les clés natives utiles.
    private static string ReadPath(Bindings b, string path,
        List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> kept)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 240) return "(chemin invalide)";
        try
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
            Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
            var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
            kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(key, cb));
            var v = b.Get(ref key);
            if (v == null || v.IsNull) return "null";
            var sb = new StringBuilder(v.DataType?.FullName ?? "?");
            var rec = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
            if (rec != null)
            {
                var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                uint[] keys = {
                    2053982005u, 1631798581u, 1999860074u, 1665751128u,
                    1783775819u, 1415080048u, 1128612967u, 1131498817u, 1764833643u,
                    1265135697u, 2019977333u
                };
                foreach (var k in keys)
                    if (d.ContainsKey(k))
                        sb.Append(" | ").Append(Names.Property(k)).Append('=').Append(ShortValue(d[k], 0));
                int n = 0;
                sb.Append(" {");
                foreach (var kv in d)
                {
                    if (n++ >= 8) { sb.Append(", …"); break; }
                    if (n > 1) sb.Append(", ");
                    sb.Append(Names.Property(kv.Key)).Append('=').Append(ShortValue(kv.Value, 0));
                }
                sb.Append('}');
            }
            else sb.Append(" value=").Append(ShortValue(v, 0));
            return sb.ToString();
        }
        catch (Exception e) { return "?" + e.GetType().Name; }
    }

    // Diagnostic étendu (lecture seule, une fois par exécution) : reconstruit les chemins
    // des nœuds Training/Calendar/Week, les lit via Bindings.Get, puis teste les
    // combinaisons de suffixes susceptibles d'exposer les semaines.
    private static void DumpAllCalendarNodes(Bindings b)
    {
        if (_extendedDumped || b == null) return;
        _extendedDumped = true;
        var kept = new List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>>();
        try
        {
            var root = b.RootNode;
            if (root == null) return;
            var sb = new StringBuilder("INPLACE PATHS | " + DateTime.UtcNow.ToString("o") + "\n");
            var stack = new Stack<PathNode>();
            stack.Push(new PathNode { Node = root, Depth = 0, Path = "" });
            var paths = new List<string>();
            int visited = 0;
            while (stack.Count > 0 && visited < 30000 && sb.Length < 240000)
            {
                var cur = stack.Pop();
                visited++;
                var node = cur.Node;
                if (node == null) continue;
                var name = node.Name ?? "";
                string path = string.IsNullOrEmpty(cur.Path)
                    ? name
                    : (name.Length > 0 ? cur.Path + "." + name : cur.Path);
                var vtype = node.Value?.DataType?.FullName ?? "";
                bool interesting =
                    name.IndexOf("Training", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Calendar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Week", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    vtype.IndexOf("CalendarReference", StringComparison.OrdinalIgnoreCase) >= 0;
                if (interesting && paths.Count < 60 && path.Length < 200) paths.Add(path);
                if (cur.Depth >= 14) continue;
                var ch = node.FirstChild;
                while (ch != null)
                {
                    var cn = ch.Name ?? "";
                    string cp = string.IsNullOrEmpty(path) || cn.Length == 0 ? path : path + "." + cn;
                    stack.Push(new PathNode { Node = ch, Depth = cur.Depth + 1, Path = cp });
                    ch = ch.NextSibling;
                }
            }
            sb.Append("VISITES=").Append(visited).Append(" CHEMINS=").Append(paths.Count).Append('\n');
            foreach (var p in paths)
                sb.Append("PATH ").Append(p).Append(" -> ").Append(ReadPath(b, p, kept)).Append('\n');

            string[] prefixes = { "TrainingCalendar", "calendar", "WeeksOverview", "Week2", "week" };
            string[] suffixes = {
                ".TrainingScheduleWeeks", ".TrainingScheduleWeek", ".CalendarWeekAsList",
                ".CalendarWeek", ".WeekStartDate", ".DaysOverview", ".WeeksOverview",
                ".NextTrainingScheduleWeek", ".CurrentTrainingSchedule", ".TrainingCalendar"
            };
            foreach (var pre in prefixes)
                foreach (var suf in suffixes)
                {
                    var p = pre + suf;
                    sb.Append("TEST ").Append(p).Append(" -> ").Append(ReadPath(b, p, kept)).Append('\n');
                }
            for (int i = 0; i < paths.Count && i < 16; i++)
                foreach (var suf in suffixes)
                {
                    var p = paths[i] + suf;
                    sb.Append("TEST+ ").Append(p).Append(" -> ").Append(ReadPath(b, p, kept)).Append('\n');
                }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_INPLACE_ALL.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
        finally
        {
            foreach (var kv in kept)
            {
                try { var k = kv.Key; b.Unbind(ref k, kv.Value); } catch { }
            }
        }
    }

    // On préfère la référence UI du jeu, mais on ne la rejette que sur une CONTRADICTION
    // formelle d'équipe ou de session. Une paire absente (0) n'est pas une contradiction.
    internal static CalendarReference Pick(CalendarReference assigned, string teamId = "")
    {
        LastSource = "reconstruite";
        if (assigned == null) return null;
        long wantDref = Val(assigned, TeamDref), wantSession = Val(assigned, SessionKey);
        // Source SMT en priorité : nœud TrainingCalendar de l'arbre UI.
        var bindings = GameSubsystems.GetOptional<BindingSubsystem>();
        var fromTree = bindings == null ? null
            : FindTrainingCalendar(bindings, wantDref, wantSession);
        if (fromTree != null)
        {
            DumpRefs(fromTree, assigned);
            LastSource = "TrainingCalendar";
            return FinishPick(fromTree, teamId, wantDref, wantSession);
        }
        var ui = Phase10Capture.UiCalendarFor(wantDref);
        if (ui == null) ui = Phase10Capture.UiCalendarTarget;
        if (ui == null) return FinishPick(assigned, teamId, wantDref, wantSession);
        var uiCal = ui.TryCast<CalendarReference>();
        if (uiCal == null) return FinishPick(assigned, teamId, wantDref, wantSession);
        DumpRefs(ui, assigned);
        long uiTeam = Val(ui, TeamDref);
        if (uiTeam != 0 && wantDref != 0 && uiTeam != wantDref)
            return FinishPick(assigned, teamId, wantDref, wantSession);
        long uiSession = Val(ui, SessionKey);
        if (uiSession != 0 && wantSession != 0 && uiSession != wantSession)
            return FinishPick(assigned, teamId, wantDref, wantSession);
        LastSource = "ui";
        return FinishPick(uiCal, teamId, wantDref, wantSession);
    }

    private static void Set(Bindings b, string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = b.Create(ref span, Bindings.NodeFlags.None);
        b.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
    }

    private static TypedValue Get(Bindings b, string path,
        List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> kept)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
        kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(key, cb));
        return b.Get(ref key);
    }

    private static void CollectStrings(TypedValue value, List<string> found, int depth)
    {
        if (value == null || value.IsNull || depth > 6 || found.Count > 400) return;
        Il2CppSystem.Object obj;
        try { obj = value.Get(); } catch { return; }
        if (obj == null) return;
        var rec = ((Il2CppObjectBase)obj).TryCast<Record>();
        if (rec != null)
        {
            foreach (var kv in rec) CollectStrings(kv.Value, found, depth + 1);
            return;
        }
        var list = ((Il2CppObjectBase)obj).TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list != null)
        {
            foreach (var item in list) CollectStrings(item, found, depth + 1);
            return;
        }
        if (value.DataType?.FullName == "System.String")
        {
            var s = value.AsString();
            if (!string.IsNullOrEmpty(s)) found.Add(s);
        }
    }

    private static bool _propsDumped, _treeDumped;
    private static bool _inplaceDiagDumped, _extendedDumped;
    private static DateTime _nextRefsDiagUtc = DateTime.MinValue;
    private static readonly HashSet<long> InplaceDumpedTeams = new();

    // Diagnostic lecture seule : une fois par équipe et par exécution, on décrit le
    // nœud TrainingCalendar réellement trouvé (enfants, clés natives, valeurs courtes)
    // afin d'identifier où sont exposés les jours. Aucune écriture dans FM.
    private static string ShortValue(TypedValue v, int depth)
    {
        if (v == null || v.IsNull) return "null";
        try
        {
            var type = v.DataType?.FullName ?? "?";
            if (type == "System.String") return "\"" + (v.AsString() ?? "") + "\"";
            if (type == "System.Boolean") return v.Get<bool>().ToString();
            if (depth < 2)
            {
                var obj = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
                if (obj != null)
                {
                    var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)obj;
                    var sb = new StringBuilder("{");
                    int n = 0;
                    foreach (var kv in d)
                    {
                        if (n++ >= 10) { sb.Append(",…"); break; }
                        if (n > 1) sb.Append(", ");
                        sb.Append(Names.Property(kv.Key)).Append('=').Append(ShortValue(kv.Value, depth + 1));
                    }
                    return sb.Append('}').ToString();
                }
            }
            return type;
        }
        catch { return "?"; }
    }

    private static void DumpInPlaceNode(IReadOnlyNode node, CalendarReference cal)
    {
        try
        {
            var sb = new StringBuilder("INPLACE TREE | " + DateTime.UtcNow.ToString("o") + "\n");
            sb.Append("NOEUD=").Append(node.Name ?? "?")
              .Append(" valueType=").Append(node.Value?.DataType?.FullName ?? "null").Append('\n');
            sb.Append("CALENDAR REFERENCE\n");
            try
            {
                foreach (var p in cal.m_id)
                    sb.Append("  ").Append(Names.Reference(p.m_id)).Append('(').Append(p.m_id)
                      .Append(")=").Append(p.m_value).Append('\n');
            }
            catch (Exception e) { sb.Append("  ERREUR ref ").Append(e.GetType().Name).Append('\n'); }

            int index = 0;
            var child = node.FirstChild;
            while (child != null && index < 40)
            {
                sb.Append("  ENFANT ").Append(index).Append(" name=").Append(child.Name ?? "?")
                  .Append(" type=").Append(child.Value?.DataType?.FullName ?? "null")
                  .Append(" value=").Append(ShortValue(child.Value, 0)).Append('\n');
                int gi = 0;
                var grand = child.FirstChild;
                while (grand != null && gi < 20)
                {
                    sb.Append("    PETIT ").Append(gi).Append(" name=").Append(grand.Name ?? "?")
                      .Append(" type=").Append(grand.Value?.DataType?.FullName ?? "null")
                      .Append(" value=").Append(ShortValue(grand.Value, 0)).Append('\n');
                    gi++;
                    grand = grand.NextSibling;
                }
                index++;
                child = child.NextSibling;
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_INPLACE_TREE.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    // Découverte runtime : quels noms natifs contiennent Training / Schedule / Week ?
    private static void DumpPropertyNames()
    {
        if (_propsDumped) return;
        _propsDumped = true;
        try
        {
            var map = PropertyIdentifierSet.Instance?.m_idToInfo;
            if (map == null) return;
            var sb = new StringBuilder("PROPRIETES NATIVES Training/Schedule/Week\n");
            foreach (var kv in map)
            {
                var name = kv.Value?.Name ?? "";
                if (name.IndexOf("Training", StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf("Schedule", StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf("Week", StringComparison.OrdinalIgnoreCase) < 0) continue;
                sb.Append(kv.Key).Append('\t').Append(name).Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_VERIFY_PROPS.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    // Lecture plate des enfants d'un nœud : aucun nom de jour requis, la date identifie le jour.
    private static void ProbeNode(Bindings b, string path,
        List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> kept,
        StringBuilder sb, DateTime monday, Acc acc)
    {
        sb.Append(path).Append(" :\n");
        try
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
            Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
            var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
            kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(key, cb));
            // Certaines sources sont des LISTES de semaines, pas des enfants de nœud.
            var listVal = b.Get(ref key);
            if (listVal != null && !listVal.IsNull)
            {
                var lst = ((Il2CppObjectBase)listVal.Get())
                    ?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
                if (lst != null)
                {
                    sb.Append("  LIST count=").Append(lst.Count).Append('\n');
                    foreach (var item in lst)
                    {
                        var rec = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
                        if (rec == null) continue;
                        var fields = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                        foreach (var kv in fields)
                        {
                            var sub = ((Il2CppObjectBase)kv.Value?.Get())?.TryCast<Record>();
                            if (sub == null) continue;
                            var dd = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)sub;
                            if (!dd.ContainsKey(DateKey)) continue;
                            try
                            {
                                var gd = dd[DateKey].Get<FM.GamePlugin.GameDate>();
                                var native = FM.GamePlugin.GameDate.ToDateTime(gd);
                                int idx = (int)(new DateTime(native.Year, native.Month, native.Day) - monday.Date).TotalDays;
                                if (idx >= 0 && idx <= 6) Accumulate(kv.Value, idx, monday, acc);
                            }
                            catch { }
                        }
                    }
                }
            }
            if (!b.TryGetNode(ref key, out var node) || node == null)
            {
                sb.Append("  (node=null)\n");
                return;
            }
            var child = node.FirstChild;
            for (int i = 0; child != null && i < 40; i++, child = child.NextSibling)
            {
                var v = child.Value;
                sb.Append("  ").Append(child.Name ?? "?").Append(" | ")
                  .Append(v == null || v.IsNull ? "null" : (v.DataType?.FullName ?? "?")).Append('\n');
                if (v == null || v.IsNull) continue;
                var rec = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
                if (rec == null) continue;
                var dd = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                if (!dd.ContainsKey(DateKey)) continue;
                try
                {
                    var gd = dd[DateKey].Get<FM.GamePlugin.GameDate>();
                    var native = FM.GamePlugin.GameDate.ToDateTime(gd);
                    int idx = (int)(new DateTime(native.Year, native.Month, native.Day) - monday.Date).TotalDays;
                    if (idx >= 0 && idx <= 6) Accumulate(v, idx, monday, acc);
                }
                catch { }
            }
        }
        catch (Exception e) { sb.Append("  ERREUR ").Append(e.GetType().Name).Append('\n'); }
    }

    private static string Normalize(string text)
        => (text ?? "").Trim().TrimStart('0').Trim();

    // Source alternative SMT : les matchs AFFICHÉS dans le calendrier d'entraînement.
    // Un jour est un match si son événement (1764833643) porte MatchType=1332900694
    // avec la valeur "1001". Cela inclut amicaux/reports absents de team.FixtureList.
    internal static List<DateTime> MatchDays(CalendarReference calendar, DateTime monday)
        => MatchDays(calendar, monday, out _);

    // Variante avec preuve d'observabilité : true seulement si les 7 jours de la
    // semaine ont effectivement été relus. Après un retour en arrière, une référence
    // UI périmée peut rendre le calendrier silencieux ; l'absence de match n'est alors
    // pas une information fiable et le conseiller doit refuser la semaine (VII.49).
    internal static List<DateTime> MatchDays(CalendarReference calendar, DateTime monday, out bool observable)
    {
        observable = false;
        var result = new List<DateTime>();
        if (calendar == null) return result;
        BindingSubsystem subsystem = default;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return result;
        Bindings b = subsystem;
        // Source prioritaire : lecture EN PLACE de l'arbre natif (SMT). Le chemin
        // synthétique ci-dessous reste comme repli pour les builds qui l'exposent.
        // Décision PAR ÉQUIPE : pas de repli « tout calendrier », sinon la B pourrait
        // recevoir les matchs de l'équipe 1. Strictement le dref demandé.
        var inPlace = ReadInPlace(b, Val(calendar, TeamDref), Val(calendar, SessionKey), monday, false);
        if (inPlace.DaysRead > 0)
        {
            inPlace.MatchIdx.Sort();
            foreach (var idx in inPlace.MatchIdx) result.Add(monday.AddDays(idx).Date);
            observable = inPlace.DaysRead == 7 && inPlace.DatesOk == 7;
            if (observable) return result;
        }
        // Écran jamais ouvert (équipe 2 surtout) : projection gardée d'une image à l'autre, le temps
        // que le jeu la remplisse. Retenue seulement si la semaine complète y est.
        var live = ReadLive(b, calendar, monday);
        if (Complete(live))
        {
            result.Clear();
            live.MatchIdx.Sort();
            foreach (var idx in live.MatchIdx) result.Add(monday.AddDays(idx).Date);
            observable = true;
        }
        return result;
    }

    private static readonly Phase10Rules.CalendarReads KeptReads = new();

    // Partie rechargée, lecteurs relus, signal de report : tout est relu
    internal static void ForgetReads() => KeptReads.Clear(Environment.TickCount64);

    // Matchs d'une semaine pour décider d'un programme : la lecture complète précédente sert tant
    // qu'elle reste valable (même date de jeu, même liste de matchs cette semaine, 10 s au plus)
    internal static List<DateTime> MatchDaysKept(CalendarReference calendar, DateTime monday, string listed, out bool observable)
    {
        long dref = calendar == null ? 0 : Val(calendar, TeamDref);
        long session = calendar == null ? 0 : Val(calendar, SessionKey);
        var today = GameDate.Date;
        bool usable = dref != 0 && today.HasValue;   // sans identifiant d'équipe, rien n'est partagé
        if (usable && KeptReads.TryGet(dref, session, monday, today.Value, listed, Environment.TickCount64, out var kept))
        {
            using (Sections.Measure("lectures évitées", true)) { observable = true; return kept; }
        }
        var read = MatchDays(calendar, monday, out observable);
        if (usable && observable) KeptReads.Keep(dref, session, monday, today.Value, listed, Environment.TickCount64, read);
        return read;
    }

    // Sept jours bien datés, avec des séances d'entraînement
    private static bool Complete(Acc acc) =>
        acc != null && acc.DaysRead == 7 && acc.DatesOk == 7 && Phase10Rules.HasTraining(acc.Categories);

    private sealed class LiveWeek
    {
        internal Bindings B;
        internal Bindings.Key Root;
        internal readonly Bindings.Key[] Days = new Bindings.Key[7];
        internal readonly List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> Kept = new();
        internal long Used;
        internal string Seen = "";
        internal string Name = "";   // v254f : nœud de la projection, pour lire aussi l'enregistrement de la semaine
        internal Bindings.Key Week;
        internal bool WeekBound;
    }

    private const int LiveMax = 18;
    private static readonly Dictionary<string, LiveWeek> LiveWeeks = new(StringComparer.Ordinal);
    private static long _liveStatusAt;

    private static Acc ReadLive(Bindings b, CalendarReference calendar, DateTime monday)
    {
        using var mesure = Sections.Measure("lecture projetée", true);
        var acc = new Acc { Monday = monday };
        if (b == null || calendar == null) return acc;
        try
        {
            var week = LiveWeekFor(b, calendar, monday);
            week.Used = Environment.TickCount64;
            for (int i = 0; i < 7; i++)
            {
                var key = week.Days[i];
                Accumulate(week.B.Get(ref key), i, monday, acc);
            }
            week.Seen = "jours=" + acc.DaysRead + " dates=" + acc.DatesOk + " seances=" + acc.Events +
                        " categories=" + CategoriesOf(acc) + " complet=" + (Complete(acc) ? "oui" : "non");
            WriteLiveStatus();
        }
        catch { }
        return acc;
    }

    // Projection du module pour ce lundi (équipe et session du calendrier) : créée une fois, gardée d'une image à l'autre
    // le temps que le jeu la remplisse ; 18 au plus, la plus ancienne est retirée
    private static LiveWeek LiveWeekFor(Bindings b, CalendarReference calendar, DateTime monday)
    {
        var id = Val(calendar, TeamDref) + "|" + Val(calendar, SessionKey) + "|" + monday.ToString("yyyy-MM-dd");
        if (LiveWeeks.TryGetValue(id, out var week)) return week;
        while (LiveWeeks.Count >= LiveMax) DropOldest();
        week = new LiveWeek { B = b };
        var name = "ScoutLiveWeek" + Guid.NewGuid().ToString("N");
        week.Name = name;
        var span = Il2CppSystem.MemoryExtensions.AsSpan(name);
        week.Root = b.Create(ref span, Bindings.NodeFlags.None);
        LiveWeeks[id] = week;
        b.Set(ref week.Root, TypedValue.Create(""), (Bindings.SetFlags)0);
        Set(b, name + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(
            new FM.GamePlugin.GameDate(new Il2CppSystem.DateTime(monday.Year, monday.Month, monday.Day))));
        Set(b, name + ".calendar", TypedValue.Create<CalendarReference>(calendar));
        for (int i = 0; i < 7; i++)
        {
            var path = Il2CppSystem.MemoryExtensions.AsSpan(name + ".calendar.TrainingScheduleWeek." + Days[i]);
            Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
            week.Days[i] = b.Bind(ref path, (Il2CppSystem.Object)(object)b, cb);
            week.Kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(week.Days[i], cb));
        }
        return week;
    }

    // v254f : texte affiché par le calendrier à la place des séances pour la semaine de ce lundi (WeekOverrideText), lu sur
    // l'enregistrement de la semaine de la projection du module. Prouvé en jeu le 24/12/2026 (sonde v254e) : « Trêve de fin
    // saison de l'effectif » sur la semaine du 22/06/2026, "" sur celle du 29/06. "" : séances normales ; null : pas encore
    // rempli par le jeu, ou enregistrement d'une autre semaine (WeekStartDate différent) : on relira.
    private const uint WeekStartKey = 1415080048u, WeekOverrideKey = 1682338146u, ScheduleNameKey = 1265135697u;

    internal static string WeekOverride(CalendarReference calendar, DateTime monday)
    {
        var d = WeekRecord(calendar, monday);
        if (d == null) return null;
        try
        {
            if (!d.ContainsKey(WeekOverrideKey)) return "";
            var text = d[WeekOverrideKey];
            return text == null || text.IsNull ? "" : text.AsString() ?? "";
        }
        catch { return null; }
    }

    // v254g : nom du programme posé sur la semaine de ce lundi (TrainingScheduleName), lu de la même façon. Prouvé en jeu le
    // 24/12/2026 : « PREP - Dim - SEM 2 - AJV » sur la semaine du 29/06, juste après l'envoi de « PREP - Dim - SEM 2 - AJV.fmf ».
    // null : pas encore lu.
    internal static string ScheduleName(CalendarReference calendar, DateTime monday)
    {
        var d = WeekRecord(calendar, monday);
        if (d == null) return null;
        try
        {
            if (!d.ContainsKey(ScheduleNameKey)) return null;
            var name = d[ScheduleNameKey];
            return name == null || name.IsNull ? null : name.AsString();
        }
        catch { return null; }
    }

    // Enregistrement de la semaine de ce lundi sur la projection du module ; null : pas encore rempli, ou autre semaine
    private static Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue> WeekRecord(CalendarReference calendar, DateTime monday)
    {
        if (calendar == null) return null;
        try
        {
            if (!GameSubsystems.TryGet<BindingSubsystem>(out var subsystem) || subsystem == null) return null;
            Bindings b = subsystem;
            var week = LiveWeekFor(b, calendar, monday.Date);
            week.Used = Environment.TickCount64;
            if (!week.WeekBound)
            {
                var path = Il2CppSystem.MemoryExtensions.AsSpan(week.Name + ".calendar.TrainingScheduleWeek");
                Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
                week.Week = b.Bind(ref path, (Il2CppSystem.Object)(object)b, cb);
                week.Kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(week.Week, cb));
                week.WeekBound = true;
            }
            var key = week.Week;
            var v = week.B.Get(ref key);
            if (v == null || v.IsNull) return null;
            var rec = ((Il2CppObjectBase)v.Get())?.TryCast<Record>();
            if (rec == null) return null;
            var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
            if (!d.ContainsKey(WeekStartKey)) return null;
            var native = FM.GamePlugin.GameDate.ToDateTime(d[WeekStartKey].Get<FM.GamePlugin.GameDate>());
            if (new DateTime(native.Year, native.Month, native.Day) != monday.Date) return null;
            return d;
        }
        catch { return null; }
    }

    // Journal de l'essai : dit si la lecture sans écran ouvert donne quelque chose
    private static void WriteLiveStatus()
    {
        if (Environment.TickCount64 < _liveStatusAt) return;
        _liveStatusAt = Environment.TickCount64 + 5000;
        try
        {
            var sb = new StringBuilder("LECTURE DIRECTE | " + DateTime.UtcNow.ToString("o") + "\n");
            foreach (var kv in LiveWeeks) sb.Append(kv.Key).Append(" | ").Append(kv.Value.Seen).Append('\n');
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_LIVE_WEEKS.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static void Drop(LiveWeek week)
    {
        foreach (var kv in week.Kept)
            try { var k = kv.Key; week.B.Unbind(ref k, kv.Value); } catch { }
        week.Kept.Clear();
        try { week.B.Remove(ref week.Root); } catch { }
    }

    private static void DropOldest()
    {
        string oldest = null;
        long when = long.MaxValue;
        foreach (var kv in LiveWeeks)
            if (kv.Value.Used < when) { when = kv.Value.Used; oldest = kv.Key; }
        if (oldest == null) return;
        Drop(LiveWeeks[oldest]);
        LiveWeeks.Remove(oldest);
    }

    internal static void ResetLive()
    {
        ForgetReads();
        foreach (var week in LiveWeeks.Values) Drop(week);
        LiveWeeks.Clear();
    }

    internal static Result ReadWeek(CalendarReference calendar, DateTime monday, string file)
    {
        var result = new Result();
        if (calendar == null) return result;
        BindingSubsystem subsystem = default;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return result;
        Bindings b = subsystem;

        var root = "ScoutVerifyWeek" + Guid.NewGuid().ToString("N");
        var kept = new List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>>();
        Bindings.Key rootKey = default;
        try
        {
            var rootSpan = Il2CppSystem.MemoryExtensions.AsSpan(root);
            rootKey = b.Create(ref rootSpan, Bindings.NodeFlags.None);
            b.Set(ref rootKey, TypedValue.Create(""), (Bindings.SetFlags)0);
            Set(b, root + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(
                new FM.GamePlugin.GameDate(new Il2CppSystem.DateTime(monday.Year, monday.Month, monday.Day))));
            Set(b, root + ".calendar", TypedValue.Create<CalendarReference>(calendar));

            // Source prioritaire : lecture EN PLACE de l'arbre natif (mécanisme SMT).
            // Les chemins synthétiques ci-dessous ne servent que de repli.
            var acc = ReadInPlace(b, Val(calendar, TeamDref), Val(calendar, SessionKey), monday);
            var needle = Normalize(Path.GetFileNameWithoutExtension(file ?? ""));

            if (acc.DaysRead == 0)
            {
                for (int i = 0; i < 7; i++)
                    Accumulate(Get(b, root + ".calendar.TrainingScheduleWeek." + Days[i], kept), i, monday, acc);

                // Repli langue française : les noms d'enfants peuvent suivre la langue du jeu.
                // Aucune écriture, aucune dépendance à l'écran Entraînement ouvert.
                if (acc.DaysRead == 0)
                    for (int i = 0; i < 7; i++)
                        Accumulate(Get(b, root + ".calendar.TrainingScheduleWeek." + DaysFr[i], kept), i, monday, acc);

                // Dernier repli : parcours borné des enfants, le jour est identifié par sa date,
                // donc aucun nom n'est requis. Marche sans UI.
                if (acc.DaysRead == 0)
                {
                    try
                    {
                        var weekSpan = Il2CppSystem.MemoryExtensions.AsSpan(root + ".calendar.TrainingScheduleWeek");
                        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
                        var weekKey = b.Bind(ref weekSpan, (Il2CppSystem.Object)(object)b, cb);
                        kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(weekKey, cb));
                        if (b.TryGetNode(ref weekKey, out var weekNode) && weekNode != null)
                        {
                            var child = weekNode.FirstChild;
                            for (int guard = 0; child != null && guard < 14; guard++, child = child.NextSibling)
                            {
                                var cv = child.Value;
                                int idx = -1;
                                if (cv != null && !cv.IsNull)
                                {
                                    var rec = ((Il2CppObjectBase)cv.Get())?.TryCast<Record>();
                                    if (rec != null)
                                    {
                                        var dd = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                                        if (dd.ContainsKey(DateKey))
                                        {
                                            try
                                            {
                                                var gd = dd[DateKey].Get<FM.GamePlugin.GameDate>();
                                                var native = FM.GamePlugin.GameDate.ToDateTime(gd);
                                                idx = (int)(new DateTime(native.Year, native.Month, native.Day) - monday.Date).TotalDays;
                                            }
                                            catch { }
                                        }
                                    }
                                }
                                if (idx >= 0 && idx <= 6) Accumulate(cv, idx, monday, acc);
                            }
                        }
                    }
                    catch { }
                }

                // Le registre natif montre que la source peut être TrainingScheduleWeeks
                // (pluriel), TrainingCalendar, CalendarWeekAsList… et non TrainingScheduleWeek.
                if (acc.DaysRead == 0)
                {
                    var sbCand = new StringBuilder("VERIFY CANDIDATS | semaine=" +
                        monday.ToString("yyyy-MM-dd") + "\n");
                    foreach (var suffix in new[] { ".TrainingScheduleWeeks", ".TrainingCalendar",
                                                   ".CalendarWeekAsList", ".CalendarWeek",
                                                   ".NextTrainingScheduleWeek", ".WeeksOverview" })
                        ProbeNode(b, root + ".calendar" + suffix, kept, sbCand, monday, acc);
                    try
                    {
                        Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_VERIFY_CANDIDATES.txt"),
                            sbCand.ToString(), Encoding.UTF8);
                    }
                    catch { }
                }

                // Découverte runtime : si aucun jour n'est lisible, on journalise les noms
                // natifs et l'arbre exposé sous .calendar pour cibler la vraie source.
                if (acc.DaysRead == 0)
                {
                    if (NoteAuto.Diagnostics) DumpPropertyNames();
                    if (!_treeDumped)
                    {
                        _treeDumped = true;
                        var sbTree = new StringBuilder("VERIFY TREE | semaine=" +
                            monday.ToString("yyyy-MM-dd") + "\n");
                        ProbeNode(b, root + ".calendar", kept, sbTree, monday, acc);
                        ProbeNode(b, root + ".calendar.TrainingScheduleWeek", kept, sbTree, monday, acc);
                        try
                        {
                            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_VERIFY_TREE.txt"),
                                sbTree.ToString(), Encoding.UTF8);
                        }
                        catch { }
                    }
                }
            }

            result.Readable = acc.DaysRead == 7 && acc.DatesOk == 7;
            result.EventsKnown = acc.DaysWithEventsKey > 0;
            result.Events = acc.Events;
            result.EditableKnown = acc.EditableSeen;
            result.Editable = acc.Editable;
            result.Signature = SignatureOf(acc);
            result.Categories = CategoriesOf(acc);
            result.Verdict = Verdict(file, acc);
            if (needle.Length > 0)
            {
                foreach (var s in acc.Found)
                {
                    if (string.Equals(Normalize(s), needle, StringComparison.OrdinalIgnoreCase))
                    { result.NameFound = true; break; }
                }
            }
            Dump(monday, file, acc.DaysRead, acc.DatesOk, acc.DaysWithEventsKey, acc.Events,
                 result.NameFound, acc.EditableSeen, acc.Editable, acc.Found,
                 result.Signature, result.Categories, result.Verdict);
        }
        catch (Exception e)
        {
            try
            {
                Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_VERIFY.txt"),
                    "ERREUR " + e.GetType().Name + " " + e.Message + "\n", Encoding.UTF8);
            }
            catch { }
        }
        finally
        {
            foreach (var kv in kept)
            {
                try { var k = kv.Key; b.Unbind(ref k, kv.Value); } catch { }
            }
            try { var k = rootKey; b.Remove(ref k); } catch { }
        }
        return result;
    }

    private static void Dump(DateTime monday, string file, int daysRead, int datesOk,
                             int daysWithEventsKey, int events, bool nameFound,
                             bool editableKnown, bool editable, List<string> found,
                             string signature, string categories, string verdict)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append("VERIF ").Append(DateTime.UtcNow.ToString("o"))
              .Append(" | source=").Append(LastSource)
              .Append(" | semaine=").Append(monday.ToString("yyyy-MM-dd"))
              .Append(" | fichier=").Append(file)
              .Append(" | joursLus=").Append(daysRead)
              .Append(" | datesOk=").Append(datesOk)
              .Append(" | joursAvecEvents=").Append(daysWithEventsKey)
              .Append(" | events=").Append(events)
              .Append(" | nom=").Append(nameFound ? "trouve" : "absent")
              .Append(" | signature=").Append(signature ?? "-")
              .Append(" | categories=").Append(categories ?? "-")
              .Append(" | verdict=").Append(verdict ?? "INDETERMINE")
              .Append(" | editable=").Append(editableKnown ? (editable ? "oui" : "non") : "inconnu")
              .Append('\n');
            int n = 0;
            foreach (var s in found)
            {
                if (n++ >= 40) break;
                sb.Append("  texte=").Append(s).Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_VERIFY.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }
}
