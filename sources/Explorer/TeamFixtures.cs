// Phase 10 — lecture des matchs de l'ÉQUIPE DU MANAGER, calquée sur Save My Time
// (NativeTrainingFixtureObserver). Racine de binding = TeamReference + YearIndex +
// PreviousAmount / FutureAmount / FixturePadding -> binding natif "team.FixtureList".
// Aucune écriture dans la sauvegarde, aucun clic, aucun hook supplémentaire.
// Attribution : mécanisme inspiré de Save My Time (LaurMods), réimplémenté localement.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FM.GamePlugin;
using FM.UI;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal sealed class TeamFixtures : IDisposable
{
    internal readonly struct FixtureRow
    {
        internal readonly DateTime Date;
        internal readonly string HomeId, AwayId;
        internal readonly bool? Friendly;   // v254b : Competition.IsFriendly (null : illisible)
        internal FixtureRow(DateTime d, string h, string a, bool? friendly = null) { Date = d; HomeId = h; AwayId = a; Friendly = friendly; }
    }

    private sealed class Projection : IDisposable
    {
        internal readonly Bindings B;
        internal readonly string Name;
        internal Bindings.Key Root;
        internal IntPtr Pointer;
        internal readonly Dictionary<string, Bindings.Key> Fields = new();
        internal readonly Dictionary<string, Bindings.ValueChangedCallback> Callbacks = new();

        internal Projection(Bindings b, string prefix)
        {
            B = b;
            Name = prefix + Guid.NewGuid().ToString("N");
            var span = Il2CppSystem.MemoryExtensions.AsSpan(Name);
            Root = B.Create(ref span, Bindings.NodeFlags.None);
            if (!B.TryGetNode(ref Root, out var node) || node == null)
                throw new InvalidOperationException("projection root unavailable");
            Pointer = ((Il2CppObjectBase)node).Pointer;
        }

        internal void Create(string field, TypedValue value)
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan(Name + "." + field);
            var k = B.Create(ref span, Bindings.NodeFlags.None);
            B.Set(ref k, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
            Fields[Name + "." + field] = k;   // permet de relire la valeur via Read()
        }

        internal void Bind(string path)
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
            Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
            var k = B.Bind(ref span, (Il2CppSystem.Object)(object)B, cb);
            Fields[path] = k;
            Callbacks[path] = cb;
        }

        internal TypedValue Read(string path)
            => Fields.TryGetValue(path, out var k) ? B.Get(ref k) : null;

        public void Dispose()
        {
            foreach (var kv in Callbacks)
                try { var fk = Fields[kv.Key]; B.Unbind(ref fk, kv.Value); } catch { }
            Callbacks.Clear(); Fields.Clear();
            var node = B.GetNode(ref Root);
            if (node != null && ((Il2CppObjectBase)node).Pointer == Pointer)
                try { B.Remove(ref Root); } catch { }
        }
    }

    private readonly Bindings _b;
    private readonly int? _yearOverride;
    private Projection _owner;
    private readonly TeamReference _teamRef;
    private readonly List<Projection> _fixtures = new();
    private readonly string _teamId;
    private Bindings.Key GameDateKey;
    internal DateTime? GameDate
    {
        get
        {
            try { return Date(_b.Get(ref GameDateKey)); }
            catch { return null; }
        }
    }
    internal string CurrentSeasonIndexText
    {
        get
        {
            try { return _owner.Read(_owner.Name + ".team.SeasonFixturesDropdownCurrentSeasonIndex")?.AsString() ?? "?"; }
            catch { return "?"; }
        }
    }

    internal int FixtureCount
    {
        get
        {
            try
            {
                var v = _owner.Read(_owner.Name + ".team.FixtureList");
                var l = ((Il2CppObjectBase)v?.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
                return l == null ? -1 : l.Count;
            }
            catch { return -2; }
        }
    }

    private bool _yearBound, _viewsBuilt;
    private int _listRebuilds;
    private string _viewSignature = "";

    // v191 : quand FixtureList renvoie null, reconstruire la projection de l'équipe
    // (au plus 2 fois par lecteur) sans toucher aux états d'application du plugin.
    private bool RebuildOwner()
    {
        if (_listRebuilds >= 2) return false;
        _listRebuilds++;
        try
        {
            foreach (var v in _fixtures) { try { v.Dispose(); } catch { } }
            _fixtures.Clear();
            _owner.Dispose();
        }
        catch { }
        _owner = new Projection(_b, "ScoutFixturesTeamR" + _listRebuilds);
        _owner.Create("PreviousAmount", TypedValue.Create(12));
        _owner.Create("FutureAmount", TypedValue.Create(160));
        _owner.Create("FixturePadding", TypedValue.Create(0));
        _owner.Create("team", TypedValue.Create<TeamReference>(_teamRef));
        _owner.Bind(_owner.Name + ".team.UniqueId");
        _owner.Bind(_owner.Name + ".team.SeasonFixturesDropdownCurrentSeasonIndex");
        _yearBound = false; _viewsBuilt = false; _viewSignature = "";
        Plugin.L.LogWarning("SCOUT_FX REBUILD_LIST equipe=" + _teamId + " n=" + _listRebuilds);
        return true;
    }

    private static string ListSignature(Il2CppSystem.Collections.Generic.List<TypedValue> list)
    {
        var sb = new StringBuilder();
        foreach (var item in list)
        {
            var o = (Il2CppObjectBase)item?.Get();
            sb.Append(o == null ? "-" : o.Pointer.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(',');
        }
        return sb.ToString();
    }
    private string _stable = "";

    // v254b : un match amical se reconnaît par sa compétition (sonde v254 du 24/12 : « Match Amical » True pour les 8 amicaux
    // de juillet, False pour la Ligue 1 et la Super Coupe). Heffem Amicaux en ajoute en pleine saison : les dates ne suffisent pas.
    private const string FriendlyPath = ".fixture.Competition.IsFriendly";

    private static bool? Friendly(TypedValue t)
    {
        try
        {
            if (t == null || t.IsNull) return null;
            var s = t.AsString();
            if (string.Equals(s, "True", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "False", StringComparison.OrdinalIgnoreCase)) return false;
            return null;
        }
        catch { return null; }
    }
    private int _stableFrame = -1;
    private int _frames;

    internal TeamFixtures(TeamReference team, string teamId, int? yearOverride = null)
    {
        _yearOverride = yearOverride;
        BindingSubsystem subsystem = default;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null)
            throw new InvalidOperationException("BindingSubsystem unavailable");
        _b = subsystem;
        _teamId = teamId;
        _teamRef = team;
        _owner = new Projection(_b, "ScoutFixturesTeam");
        // SMT met 0 (il ne veut que les matchs à venir) ; nous avons besoin du
        // dernier match AVANT la semaine courante pour choisir le programme.
        _owner.Create("PreviousAmount", TypedValue.Create(12));
        // VI.29 : préflight borné à 160 semaines (~3 saisons), jamais affiché comme plan.
        _owner.Create("FutureAmount", TypedValue.Create(160));
        _owner.Create("FixturePadding", TypedValue.Create(0));
        _owner.Create("team", TypedValue.Create<TeamReference>(team));
        _owner.Bind(_owner.Name + ".team.UniqueId");
        _owner.Bind(_owner.Name + ".team.SeasonFixturesDropdownCurrentSeasonIndex");
        try
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan("game.CurrentGameDate");
            var key = _b.Bind(ref span, (Il2CppSystem.Object)(object)_b,
                (Bindings.ValueChangedCallback)(Action<Bindings.Key, TypedValue>)((k, v) => { }));
            GameDateKey = key;
        }
        catch { }
    }

    internal sealed class TeamInfo
    {
        internal readonly TeamReference Ref;
        internal readonly string Id;
        internal readonly int Type;
        internal readonly long Dref;
        internal TeamInfo(TeamReference r, string id, int type, long dref)
        { Ref = r; Id = id; Type = type; Dref = dref; }
    }

    internal static int SessionVersion;
    internal static readonly List<TeamInfo> Teams = new();
    private static readonly List<Projection> TeamViews = new();
    private static readonly List<long> TeamDrefs = new();
    private static readonly List<TeamReference> TeamRefs = new();
    private static bool _teamsBuilt;
    private static readonly RetryPace TeamsPace = new(60, 30);   // menus : un essai sur 30 au-delà de 60
    private static int _noTeamWarn;
    internal static TeamReference LastTeam;
    internal static string LastTeamId = "";

    // À appeler quand la partie change : les TeamReference de l'ancienne save deviennent invalides.
    internal static void ResetAll()
    {
        foreach (var p in TeamViews) { try { p.Dispose(); } catch { } }
        TeamViews.Clear(); TeamDrefs.Clear(); TeamRefs.Clear(); Teams.Clear();
        _teamsBuilt = false; LastTeam = null; LastTeamId = "";
        TeamsPace.Reset();
        SessionVersion++;
    }

    // Capture des 3 équipes d'entraînement (première, B, U19) avec leur identité native.
    internal static void CaptureAllTeams()
    {
        if (Teams.Count > 0 || !TeamsPace.Allow()) return;
        try
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return;
            Bindings b = subsystem;
            var span = Il2CppSystem.MemoryExtensions.AsSpan("game.GameCurrentManagerClubTeam.Club.TrainingTeams");
            Bindings.ValueChangedCallback noop = (Action<Bindings.Key, TypedValue>)((k, v) => { });
            var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, noop);
            var raw = b.Get(ref key);
            var rows = ((Il2CppObjectBase)raw?.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
            if (rows == null || rows.Count == 0 || rows.Count > 16) return;
            if (!_teamsBuilt)
            {
                foreach (var row in rows)
                {
                    var refObj = ((Il2CppObjectBase)row?.Get())?.TryCast<TeamReference>();
                    if (refObj == null) continue;
                    var p = new Projection(b, "ScoutTeamInfo");
                    p.Create("row", row);
                    p.Bind(p.Name + ".row.UniqueId");
                    p.Bind(p.Name + ".row.TeamType");
                    long dref = 0;
                    try
                    {
                        var ir = (SI.Interop.InteropReference)(object)refObj;
                        foreach (var pair in ir.m_id) if (pair.m_id == 1685218662u) { dref = pair.m_value; break; }
                    }
                    catch { }
                    TeamViews.Add(p); TeamDrefs.Add(dref); TeamRefs.Add(refObj);
                }
                _teamsBuilt = TeamViews.Count > 0;
                return;
            }
            var pending = new List<TeamInfo>();
            for (int i = 0; i < TeamViews.Count; i++)
            {
                var p = TeamViews[i];
                var id = Id(p.Read(p.Name + ".row.UniqueId")) ?? "";
                var typeText = p.Read(p.Name + ".row.TeamType")?.AsString() ?? "";
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(typeText)) return; // pas encore prêt
                int.TryParse(typeText, NumberStyles.None, CultureInfo.InvariantCulture, out int type);
                pending.Add(new TeamInfo(TeamRefs[i], id, type, TeamDrefs[i]));
            }
            Teams.AddRange(pending);
            var main = Teams.Find(t => t.Type == 0) ?? (Teams.Count > 0 ? Teams[0] : null);
            if (main != null) { LastTeam = main.Ref; LastTeamId = main.Id; }
        }
        catch { }
    }

    internal static TeamReference CaptureManagerTeam(out string teamId)
    {
        teamId = "";
        BindingSubsystem subsystem = default;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return null;
        Bindings b = subsystem;

        Bindings.ValueChangedCallback noop = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var idSpan = Il2CppSystem.MemoryExtensions.AsSpan("game.GameCurrentManagerClubTeam.UniqueId");
        var idKey = b.Bind(ref idSpan, (Il2CppSystem.Object)(object)b, noop);
        teamId = Id(b.Get(ref idKey));
        if (string.IsNullOrEmpty(teamId))
        {
            if (++_noTeamWarn % 300 == 1)   // bindings pas encore prêts au chargement : ne pas noyer la console
                Plugin.L.LogWarning("SCOUT_TEAM teamId introuvable (binding GameCurrentManagerClubTeam.UniqueId)");
            return null;
        }
        var listSpan = Il2CppSystem.MemoryExtensions.AsSpan("game.GameCurrentManagerClubTeam.Club.TrainingTeams");
        var listKey = b.Bind(ref listSpan, (Il2CppSystem.Object)(object)b, noop);
        var raw = b.Get(ref listKey);
        var obj = raw?.Get() as Il2CppObjectBase;
        var rows = obj?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (rows == null || rows.Count == 0 || rows.Count > 64)
        {
            Plugin.L.LogWarning("SCOUT_TEAM TrainingTeams illisible");
            return null;
        }
        foreach (var row in rows)
        {
            if (row == null || row.IsNull || row.DataType?.FullName != "FM.UI.TeamReference") continue;
            var p = new Projection(b, "ScoutTeamRow");
            p.Create("row", row);
            p.Bind(p.Name + ".row.UniqueId");
            var rid = Id(p.Read(p.Name + ".row.UniqueId"));
            var value = p.Read(p.Name + ".row");
            p.Dispose();
            if (rid != teamId) continue;
            var o = value?.Get() as Il2CppObjectBase;
            var result = o?.TryCast<TeamReference>();
            if (result != null)
            {
                LastTeam = result;
                LastTeamId = teamId;
                Plugin.L.LogInfo("SCOUT_TEAM equipe=" + teamId + " capturee");
            }
            return result;
        }
        return null;
    }

    // L'index de saison est un DynamicNumber qui vaut 0 pour la saison courante :
    // 0 est VALIDE ici (contrairement aux identifiants d'équipe).
    private static bool SeasonIndex(TypedValue v, out string text)
    {
        text = "";
        if (v == null || v.IsNull) return false;
        var t = v.DataType?.FullName;
        if (t != "SI.Core.DynamicNumber" && t != "System.UInt32" &&
            t != "System.Int32" && t != "System.Int64") return false;
        text = v.AsString() ?? "";
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }

    private static string Id(TypedValue v)
    {
        if (v == null || v.IsNull) return null;
        var t = v.DataType?.FullName;
        if (t != "SI.Core.DynamicNumber" && t != "System.UInt32" &&
            t != "System.Int32" && t != "System.Int64") return null;
        string s = v.AsString();
        return ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out ulong n) && n != 0
            ? s : null;
    }

    private static int _codeCount;
    private static bool _fieldsDumped, _pathsProbed;
    private static readonly HashSet<string> ItemsDumpedTeams = new();
    internal static string LastFail = "";

    // Diagnostic lecture seule : clés natives et valeurs des FixtureReference d'une
    // équipe, pour comprendre pourquoi FixtureDate/UniqueId sont illisibles.
    private static void DumpFixtureItems(string teamId, Il2CppSystem.Collections.Generic.List<TypedValue> list)
    {
        if (!NoteAuto.Diagnostics || !ItemsDumpedTeams.Add(teamId)) return;
        try
        {
            var sb = new StringBuilder("FIXTURE ITEMS equipe=" + teamId + " | " +
                                       DateTime.UtcNow.ToString("o") + "\n");
            int n = 0;
            foreach (var item in list)
            {
                if (n++ >= 12) { sb.Append("…\n"); break; }
                sb.Append("ITEM ").Append(n).Append(" type=").Append(item?.DataType?.FullName ?? "null").Append('\n');
                Record rec = null;
                try { rec = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>(); } catch { }
                if (rec == null) continue;
                var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
                int k = 0;
                foreach (var kv in d)
                {
                    if (k++ >= 30) { sb.Append("  …\n"); break; }
                    string val = "null";
                    try
                    {
                        if (kv.Value != null && !kv.Value.IsNull)
                            val = kv.Value.AsString() ?? kv.Value.DataType?.FullName ?? "?";
                    }
                    catch { val = "?"; }
                    sb.Append("  ").Append(Names.Property(kv.Key)).Append('(').Append(kv.Key)
                      .Append(")=").Append(val).Append('\n');
                }
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath,
                "PHASE10_FIXTURE_ITEMS_" + teamId + ".txt"), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static readonly Dictionary<string, string> FailSaid = new(StringComparer.Ordinal);

    private void Fail(string reason)
    {
        LastFail = reason;
        // Une lecture manquée se répète à chaque essai : écrit seulement quand la raison change
        if (FailSaid.TryGetValue(_teamId, out var said) && said == reason) return;
        FailSaid[_teamId] = reason;
        try
        {
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath,
                "PHASE10_FIXTURE_DIAG_" + _teamId + ".txt"),
                "equipe=" + _teamId + " | " + reason + "\n", Encoding.UTF8);
        }
        catch { }
    }
    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> ProbeKeys = new();

    private static void ProbeFixturePaths(Projection p)
    {
        if (_pathsProbed || !NoteAuto.Diagnostics) return;
        _pathsProbed = true;
        var names = new[]
        {
            "FixtureDate", "Date", "MatchDate", "KickOff", "OriginalDate", "DisplayDate",
            "RescheduledDate", "ScheduledDate", "ActualDate", "FixtureDateTime", "Day", "Week",
            "Season", "Competition", "Status", "HomeTeam.UniqueId", "AwayTeam.UniqueId"
        };
        var sb = new StringBuilder("FIXTURE PATH PROBE\n");
        foreach (var name in names)
        {
            try
            {
                var path = p.Name + ".fixture." + name;
                var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
                Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
                var key = p.B.Bind(ref span, (Il2CppSystem.Object)(object)p.B, cb);
                ProbeKeys[key] = cb;
                var v = p.B.Get(ref key);
                var text = v == null || v.IsNull ? "null" : (v.AsString() ?? "");
                var type = v == null || v.IsNull ? "?" : (v.DataType?.FullName ?? "?");
                sb.Append(name).Append(" | ").Append(type).Append(" | ").Append(text).Append('\n');
            }
            catch (Exception e) { sb.Append(name).Append(" | ERREUR ").Append(e.GetType().Name).Append('\n'); }
        }
        try
        {
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_FIXTURE_PATHS.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static void DumpFixtureFields(Projection p)
    {
        if (_fieldsDumped || !NoteAuto.Diagnostics) return;
        _fieldsDumped = true;
        try
        {
            var span = Il2CppSystem.MemoryExtensions.AsSpan(p.Name + ".fixture");
            var k = p.Fields[span.ToString()];
            if (!p.B.TryGetNode(ref k, out var node) || node == null) return;
            var sb = new StringBuilder("FIXTURE FIELDS\n");
            var child = node.FirstChild;
            for (int i = 0; i < 60 && child != null; i++, child = child.NextSibling)
            {
                var val = child.Value;
                var text = "";
                try { text = val == null ? "" : (val.AsString() ?? ""); } catch { }
                sb.Append(child.Name).Append(" = ").Append(text).Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_FIXTURE_FIELDS.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static void LogCode(long code, int year, int doy)
    {
        if (_codeCount >= 400 || !NoteAuto.Diagnostics) return;
        var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_FIXTURE_CODES.txt");
        if (_codeCount == 0)
        {
            try { Journal.WriteAllText(path, "SESSION " + DateTime.UtcNow.ToString("o") + "\n", Encoding.UTF8); }
            catch { }
        }
        _codeCount++;
        try
        {
            var d = new DateTime(year, 1, 1).AddDays(doy - 1);
            Journal.AppendAllText(path,
                code + " | year=" + year + " doy=" + doy + " -> " + d.ToString("yyyy-MM-dd") + "\n",
                Encoding.UTF8);
        }
        catch { }
    }

    private static DateTime? Date(TypedValue v)
    {
        if (v == null || v.IsNull || v.DataType?.FullName != "FM.GamePlugin.GameDate") return null;
        // Conversion native identique à Save My Time (GameDate.ToDateTime) : le parse manuel
        // de Data1 peut décaler d'un jour selon le type FmdateSiDate / SicoreDate.
        try
        {
            var gd = v.Get<FM.GamePlugin.GameDate>();
            var native = FM.GamePlugin.GameDate.ToDateTime(gd);
            var result = new DateTime(native.Year, native.Month, native.Day);
            LogCode(gd.Data1, result.Year, result.DayOfYear);
            return result;
        }
        catch { }
        try
        {
            var m = System.Text.RegularExpressions.Regex.Match(v.AsString() ?? "", @"Data1\s*=\s*(\d+)");
            if (!m.Success || !long.TryParse(m.Groups[1].Value, out long code)) return null;
            int year = (int)(code >> 17), doy = (int)((code >> 8) & 0x1FF);
            if (year < 1900 || year > 2200 || doy < 1 || doy > 366) return null;
            LogCode(code, year, doy);
            return new DateTime(year, 1, 1).AddDays(doy - 1);
        }
        catch { return null; }
    }

    // Appelé sur le thread Unity, hors hook. Retourne null tant que la lecture n'est pas stable.
    internal IReadOnlyList<FixtureRow> TryRead(int frame)
    {
        _frames++;
        if (_frames < 2) return null;
        // L'identité de l'équipe a déjà été validée lors de la capture (rid=866).
        // Ne pas bloquer ici : la valeur bicyclique peut être temporairement vide.
        var check = Id(_owner.Read(_owner.Name + ".team.UniqueId"));
        if (check != null && check != _teamId)
        {
            if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX identite changee " + check + " != " + _teamId);
            Fail("identite " + check + " != " + _teamId);
            return null;
        }

        var season = _owner.Read(_owner.Name + ".team.SeasonFixturesDropdownCurrentSeasonIndex");
        // Équipes B/U19 : le dropdown de saison n'est pas exposé. Un YearIndex explicite
        // (0 = saison courante) remplace cette lecture ; sans cela FixtureList n'est jamais
        // bindé et la liste reste vide (PHASE10_B_MATCHES rows=0 / rawCount=-1).
        if (!_yearOverride.HasValue && !SeasonIndex(season, out _))
        {
            if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX saison illisible");
            Fail("saison illisible");
            return null;
        }

        if (!_yearBound)
        {
            // Le binding natif attend un DynamicNumber (comme la valeur lue pour
            // l'équipe 1), pas un int brut : sinon FixtureList ne renvoie qu'un extrait.
            _owner.Create("YearIndex", _yearOverride.HasValue
                ? TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(_yearOverride.Value))
                : TypedValue.CreateCopyFrom(season));
            _owner.Bind(_owner.Name + ".team.FixtureList");
            _yearBound = true;
            return null;
        }

        var raw = _owner.Read(_owner.Name + ".team.FixtureList");
        var obj = raw?.Get() as Il2CppObjectBase;
        var list = obj?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0 || list.Count >= 100)
        {
            var why = "liste count=" + (list == null ? "null" : list.Count.ToString());
            if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX " + why);
            var rebuilt = RebuildOwner();
            Fail(why + " rebuild=" + (rebuilt ? _listRebuilds.ToString() : "max"));
            return null;
        }
        foreach (var item in list)
            if (item == null || item.IsNull || item.DataType?.FullName != "FM.UI.FixtureReference")
            {
                if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX item type=" + (item?.DataType?.FullName ?? "null"));
                Fail("item type=" + (item?.DataType?.FullName ?? "null"));
                return null;
            }
        DumpFixtureItems(_teamId, list);
        var sig = ListSignature(list);
        if (_viewsBuilt && sig != _viewSignature)
        {
            // Le jeu a remplacé/reporté des matchs : les anciennes projections portent
            // des dates périmées. Les recréer sur la liste courante.
            foreach (var v in _fixtures) { try { v.Dispose(); } catch { } }
            _fixtures.Clear();
            _viewsBuilt = false;
        }
        if (!_viewsBuilt)
        {
            _viewSignature = sig;
            foreach (var item in list)
            {
                var v = new Projection(_b, "ScoutFixture");
                v.Create("fixture", item);
                v.Bind(v.Name + ".fixture.FixtureDate");
                v.Bind(v.Name + ".fixture.HomeTeam.UniqueId");
                v.Bind(v.Name + ".fixture.AwayTeam.UniqueId");
                v.Bind(v.Name + FriendlyPath);   // v254b : amical ou officiel
                _fixtures.Add(v);
                DumpFixtureFields(v);
                ProbeFixturePaths(v);
            }
            _viewsBuilt = true;
            return null;
        }

        var rows = new List<FixtureRow>(_fixtures.Count);
        foreach (var v in _fixtures)
        {
            var d = Date(v.Read(v.Name + ".fixture.FixtureDate"));
            string h = Id(v.Read(v.Name + ".fixture.HomeTeam.UniqueId"));
            string a = Id(v.Read(v.Name + ".fixture.AwayTeam.UniqueId"));
            if (!d.HasValue || (h == null && a == null))
            {
                if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX champ illisible date=" + (d.HasValue) + " h=" + (h ?? "null") + " a=" + (a ?? "null"));
                Fail("champ illisible date=" + d.HasValue + " h=" + (h ?? "null") + " a=" + (a ?? "null"));
                return null;
            }
            // Le jeu expose souvent un seul côté (HomeTeam null, AwayTeam = notre id).
            // Un seul identifiant lisible suffit dès qu'il est le nôtre.
            if ((h != null && a != null && h == a) || (h != _teamId && a != _teamId))
            {
                if (_frames % 120 == 0) Plugin.L.LogWarning("SCOUT_FX hors equipe h=" + h + " a=" + a + " attendu=" + _teamId);
                Fail("hors equipe h=" + (h ?? "null") + " a=" + (a ?? "null"));
                return null;
            }
            rows.Add(new FixtureRow(d.Value, h ?? "", a ?? "", Friendly(v.Read(v.Name + FriendlyPath))));
        }
        string fp = string.Join("|", rows.ConvertAll(r =>
            r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ":" + r.HomeId + ":" + r.AwayId +
            ":" + (r.Friendly.HasValue ? (r.Friendly.Value ? "A" : "O") : "?")));
        if (fp != _stable) { _stable = fp; _stableFrame = frame; return null; }
        if (_stableFrame == frame) return null;
        return rows.AsReadOnly();
    }

    public void Dispose()
    {
        foreach (var v in _fixtures) v.Dispose();
        _fixtures.Clear();
        _owner.Dispose();
    }
}
