// Phase 10 — application automatique pour toutes les équipes d'entraînement du club hors première
// (équipe 2 = B / réserve ; jeunes = U18 à U23 et toute autre équipe).
// Mêmes événements natifs prouvés que pour la première équipe, mais avec :
//   - la TeamReference de l'équipe concernée dans l'import ;
//   - une CalendarReference reconstruite avec le dref de l'équipe ;
//   - le mode choisi par le joueur dans la configuration (matches / youth / physical / semipro / off).
// Aucun clic, aucune écriture dans la sauvegarde.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using FM.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class Phase10Teams
{
    private const uint PFileName = 1818715758u, PFolder = 1718052462u, PTitle = 1851878758u;
    private const uint EType = 825241632u, ETeam = 1415930221u, EShortlist = 809794151u,
                      EIndex = 1883858041u, ETacticInfo = 1835095914u, ETacticsSlot = 1517171530u,
                      ESlot = 1634560109u, EPlayer = 1886157170u, ESelected = 1936487524u;
    private const uint WName = 1851878757u, WFlag = 1682912877u, WEventData = 1702257780u;
    private const uint WDate = 1131498817u, WControl = 1832409396u;
    private const uint CChild = 1383036740u, CId = 1903577654u, CType = 1886680684u, CNext = 876950356u;

    private sealed class State
    {
        internal int Stage, Attempts, Frame, Stall, WatchdogResets;
        internal string Root = "", AssignRoot = "", File = "", Matches = "", Mode = "";
        internal bool Urgent;
        internal DateTime Monday;
        internal Bindings B;
        internal Bindings.Key App, Method, Addons, Category, Schedules, Control;
        internal TypedValue AppValue;
        internal TeamFixtures.TeamInfo Team;
        internal TeamFixtures Reader;
        // Saison voisine : ajoutée à la liste courante quand celle-ci s'arrête avant la semaine visée
        internal TeamFixtures Next;
        internal int NextFrame;
        internal bool NextDone, Settled;
        internal readonly Phase10Rules.ListWatch Watch = new();
        internal int WeekIndex;
        internal DateTime BaseMonday = DateTime.MinValue;
        // Programme voulu pour la semaine en cours (0) et la suivante (1), relu régulièrement
        internal readonly Phase10Rules.Week[] Plan = new Phase10Rules.Week[2];
        internal readonly string[] Logged = { "", "" };
        internal readonly Phase10Rules.CalendarMemory Calendar = new();
        internal string Missing = "";   // programme déjà signalé introuvable
        internal long NextLook, NextVerify;
        internal readonly string[] LastImport = { "", "" }, LastAssign = { "", "" };
        internal DateTime LastSendUtc;
        internal string LastSendKey = "";
        // Preuve et garde anti-remplacement : état TERMINAL persistant dans
        // Phase10WeekRecords. Aucun compteur de ticks dans cette classe.
        internal readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> Kept = new();
        // v245 : racines à refermer (voir Phase10Apply)
        internal Bindings.Key RootKey, AssignRootKey;
        internal bool HasRoot, HasAssignRoot;
    }

    private static void Close(State s, string why)
    {
        bool hadAssign = s.HasAssignRoot;
        int n = Portees.Fermer(s.B, s.Kept, ref s.RootKey, ref s.HasRoot);
        var noAssign = new Dictionary<Bindings.Key, Bindings.ValueChangedCallback>();
        int m = Portees.Fermer(s.B, noAssign, ref s.AssignRootKey, ref s.HasAssignRoot);
        if (n >= 0 || m >= 0) Portees.Noter((hadAssign ? "assignation " : "import ") + (s.Team?.Id ?? "?"), why, Math.Max(n, 0));
        s.Root = ""; s.AssignRoot = "";
        s.App = default; s.Method = default; s.Addons = default;
        s.Category = default; s.Schedules = default; s.Control = default;
    }

    private static readonly Dictionary<string, State> States = new();
    private static readonly Dictionary<string, string> Index = new();
    private static string _indexStyle;   // préfixe du style indexé ; null : pas encore indexé
    private static int _indexRefused = -1;   // version de la liste des programmes refusés à l'indexation
    private static DateTime _seenDate;

    private static void LoadIndex()
    {
        // v238 : le style est relu à chaque appel, un changement dans la fenêtre refait l'index
        Phase10Refusals.EnsureLoaded();
        var prefix = Phase10Rules.StylePrefix(Config("phase10_style_b", ""));   // v238e : réglé à part de l'équipe 1
        if (prefix == _indexStyle && _indexRefused == Phase10Rules.RefusedVersion) return;
        _indexStyle = prefix;
        _indexRefused = Phase10Rules.RefusedVersion;
        Index.Clear();
        if (!Directory.Exists(Phase10PackPath.DirectoryPath))
        {
            Plugin.L.LogWarning("TEAM_TRAINING_PACK_DIR_NOT_FOUND " + Phase10PackPath.DirectoryPath);
            return;
        }
        try
        {
            foreach (var path in Directory.GetFiles(Phase10PackPath.DirectoryPath, "*.fmf"))
                Phase10Rules.AddToIndex(Index, path, prefix);
        }
        catch (IOException e) { Plugin.L.LogWarning("TEAM_TRAINING_PACK_READ_FAILED " + e.Message); }
        catch (UnauthorizedAccessException e) { Plugin.L.LogWarning("TEAM_TRAINING_PACK_READ_FAILED " + e.Message); }
    }

    private static long _statusAt;

    private static string Config(string key, string fallback) => ColonneSettings.Value(key, fallback);

    private static bool ApplyEnabled() => Config("phase10_apply", "0") == "1" && !ColonneSettings.CareerPending(Environment.TickCount64);   // v254

    // Programme voulu pour une semaine. Les matchs viennent du calendrier d'entraînement de CETTE
    // équipe et de sa liste de matchs réunis (amicaux et reports compris), jamais de l'équipe 1.
    private static Phase10Rules.Week Look(State s, string mode, DateTime monday)
    {
        if (mode != "matches")
        {
            var file = Phase10Rules.FixedFile(mode);
            if (file.Length > 0 && Phase10Rules.IsRefused(file))
                return new Phase10Rules.Week { Known = true, Why = "mode " + mode + " : programme refusé (nom interne différent du nom du fichier) : " + file };
            return new Phase10Rules.Week { Known = true, File = file.Length > 0 ? file : Phase10Rules.V1Youth, Why = "mode " + mode };
        }
        List<DateTime> previous = new(), current = new();
        bool seenPrevious = false, observed = false;
        // La liste d'abord : elle dit si une lecture gardée du calendrier vaut encore
        var listed = Listed(s, out bool listRead);
        try
        {
            var cal = CalendarRefs.For(s.Team);
            if (cal != null)
            {
                var before = monday.AddDays(-7);
                previous = Phase10Verify.MatchDaysKept(cal, before, Phase10Rules.WeekDays(listed, before), out seenPrevious);
                current = Phase10Verify.MatchDaysKept(cal, monday, Phase10Rules.WeekDays(listed, monday), out observed);
            }
        }
        catch { }
        if (listRead && !observed) ExtendSeason(s, monday, listed);
        // Lecteur tout juste créé : sa liste n'est pas encore arrivée
        if (s.Frame < 6 && listed.Count == 0) return new Phase10Rules.Week { Why = "lecture en cours" };
        previous = s.Calendar.Week(monday.AddDays(-7), previous, ref seenPrevious,
                                   Phase10Rules.WeekDays(listed, monday.AddDays(-7)));
        current = s.Calendar.Week(monday, current, ref observed, Phase10Rules.WeekDays(listed, monday));
        // Les deux sources sont journalisées : c'est ce qui dira laquelle a vu un report
        var sources = " | calendrier=" + Phase10Rules.WeekDays(current, monday) +
                      " lu=" + (observed ? "oui" : "non") +
                      " liste=" + Phase10Rules.WeekDays(listed, monday);
        var dates = new List<DateTime>(listed);
        Phase10Rules.ApplyCalendar(dates, previous, monday.AddDays(-7), seenPrevious);
        Phase10Rules.ApplyCalendar(dates, current, monday, observed);
        var week = Phase10Rules.Decide(Index, dates, listed, monday, observed, s.Settled, _indexStyle ?? "");
        week.Why += sources;
        return week;
    }

    private static List<DateTime> Listed(State s, out bool read)
    {
        var listed = new List<DateTime>();
        read = false;
        s.Settled = false;
        try
        {
            if (s.Reader == null)
            {
                s.Reader = new TeamFixtures(s.Team.Ref, s.Team.Id, 0);
                s.Frame = 0;
            }
            var rows = s.Reader.TryRead(++s.Frame);
            if (rows == null) return listed;
            foreach (var r in rows) listed.Add(r.Date);
            s.Settled = s.Watch.Observe(listed, Environment.TickCount64);
            read = true;
            AddNeighbour(s, listed);
        }
        catch { }
        return listed;
    }

    // La liste de la saison peut s'arrêter avant la semaine visée : la saison voisine la
    // complète, sans jamais la remplacer
    private static void ExtendSeason(State s, DateTime monday, List<DateTime> listed)
    {
        try
        {
            if (s.Next != null || s.NextDone || !Phase10Rules.Ended(listed, monday)) return;
            s.Next = new TeamFixtures(s.Team.Ref, s.Team.Id, 1);
            s.NextFrame = 0;
            LogMessage("SAISON_VOISINE equipe=" + s.Team.Id + " liste arretee avant " + monday.ToString("yyyy-MM-dd"));
            AddNeighbour(s, listed);
        }
        catch { }
    }

    private static void AddNeighbour(State s, List<DateTime> listed)
    {
        if (s.Next == null) return;
        var more = s.Next.TryRead(++s.NextFrame);
        if (more != null) foreach (var r in more) listed.Add(r.Date);
        else if (s.NextFrame > 60) { DisposeNext(s); s.NextDone = true; }
    }

    private static void DisposeReader(State s)
    {
        if (s.Reader != null) { try { s.Reader.Dispose(); } catch { } }
        s.Reader = null; s.Frame = 0;
        DisposeNext(s); s.NextDone = false;
    }

    private static void DisposeNext(State s)
    {
        if (s.Next != null) { try { s.Next.Dispose(); } catch { } }
        s.Next = null; s.NextFrame = 0;
    }

    private static Bindings.Key Bind(State s, string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = s.B.Bind(ref span, (Il2CppSystem.Object)(object)s.B, cb);
        s.Kept[key] = cb;
        return key;
    }

    private static void Create(State s, string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = s.B.Create(ref span, Bindings.NodeFlags.None);
        if (path == s.Root && !s.HasRoot) { s.RootKey = key; s.HasRoot = true; Portees.Ouverture(); }
        else if (path == s.AssignRoot && !s.HasAssignRoot) { s.AssignRootKey = key; s.HasAssignRoot = true; Portees.Ouverture(); }
        s.B.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
    }

    private static TypedValue Num(int value) => TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(value));

    private static void Send(State s, InteropReference target, uint id, TypedValue data)
    {
        EventSubsystem events = default;
        if (!GameSubsystems.TryGet<EventSubsystem>(out events) || events == null)
            throw new InvalidOperationException("EventSubsystem indisponible");
        events.SendEvent(new EventToPlugin { Target = target, ID = (InteropEventIDs)id, DataToSend = data });
    }

    private static void Log(State s, string status)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | equipe=" + s.Team.Id + " | " +
                s.Monday.ToString("yyyy-MM-dd") + " | " + s.File + " | " + status + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static void LogVerify(State s, DateTime monday, string file, string status)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | equipe=" + s.Team.Id + " | " +
                monday.ToString("yyyy-MM-dd") + " | " + file + " | " + status + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static TypedValue Clone(TypedValue value, int depth)
    {
        if (depth > 10) throw new InvalidOperationException("Clone trop profond");
        if (!value.IsNull)
        {
            var o = ((Il2CppObjectBase)value.Get())?.TryCast<Record>();
            if (o != null)
            {
                var src = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)o;
                var isDyn = ((Il2CppObjectBase)value.Get()).TryCast<DynamicReference>() != null;
                var dst = isDyn ? (Record)(object)new DynamicReference() : new Record();
                var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)dst;
                foreach (var kv in src) d[kv.Key] = Clone(kv.Value, depth + 1);
                return TypedValue.Create<Record>(dst);
            }
            var list = ((Il2CppObjectBase)value.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
            if (list != null)
            {
                var copy = new Il2CppSystem.Collections.Generic.List<TypedValue>();
                foreach (var item in list) copy.Add(Clone(item, depth + 1));
                return TypedValue.Create<Il2CppSystem.Collections.Generic.List<TypedValue>>(copy);
            }
        }
        return TypedValue.CreateCopyFrom(value);
    }

    private static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    internal static void ResetForNewSession()
    {
        // La preuve vit dans Phase10WeekRecords : on ne désarme jamais un SENT ici.
        // v248f : racines d'import / d'assignation refermées AVANT d'oublier les équipes. Avant, une partie rechargée
        // (retour en arrière de date) laissait dans le jeu les racines « ScoutTeamApply » / « ScoutTeamWeek » avec
        // app.AddOnType = SCHEDULE_TYPE_HANDLER et la liste des programmes liée : le chargement d'une tactique
        // échouait ensuite (« ce fichier ne peut pas être chargé ») ; journal : « encore ouvertes » montait à 10.
        foreach (var s in States.Values)
        {
            try { Close(s, "nouvelle session"); } catch { }
            DisposeReader(s);
        }
        States.Clear();
        _seenDate = default;
        LogMessage("NOUVELLE_SESSION - réapplications lancées");
    }

    // Relecture forcée des matchs. Les signatures LastImport/LastAssign sont conservées : aucun renvoi inutile.
    internal static void RefreshReaders()
    {
        foreach (var s in States.Values)
        {
            DisposeReader(s);
            Idle(s);
            s.WatchdogResets = 0;
            s.NextLook = 0; s.Plan[0] = s.Plan[1] = null;
        }
        Phase10Verify.ForgetReads();
        LogMessage("LECTEURS_B_U19_RELUS");
    }

    // Abandonne l'envoi en cours (les signatures déjà envoyées restent)
    private static void Idle(State s)
    {
        Close(s, "fin ou abandon");
        s.File = ""; s.Matches = ""; s.Stage = 0; s.Stall = 0; s.Urgent = false;
        s.Root = ""; s.AssignRoot = ""; s.B = null; s.AppValue = null;
        s.App = default; s.Method = default; s.Addons = default;
        s.Category = default; s.Schedules = default; s.Control = default;
        s.Kept.Clear();
    }

    private static void LogMessage(string text)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | " + text + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static void WriteStatus()
    {
        try
        {
            var sb = new StringBuilder("TEAMS=" + TeamFixtures.Teams.Count +
                                       " calendar=" + (Phase10Capture.CalendarTarget != null) + "\n");
            foreach (var s in States.Values)
            {
                sb.Append("team=").Append(s.Team == null ? "?" : s.Team.Id)
                  .Append(" type=").Append(s.Team == null ? -1 : s.Team.Type)
                  .Append(" mode=").Append(s.Mode).Append(" stage=").Append(s.Stage)
                  .Append(" file=").Append(s.File).Append(" attempts=").Append(s.Attempts).Append('\n');
                for (int w = 0; w < 2; w++)
                {
                    var p = s.Plan[w];
                    if (p != null) sb.Append("  S+").Append(w).Append(" M=").Append(p.Matches).Append(" -> ")
                                     .Append(p.File.Length == 0 ? "rien" : p.File).Append(" (").Append(p.Why).Append(")\n");
                }
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_TEAMS_STATUS.txt"),
                sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static string ModeFor(Phase10Rules.Category category)
    {
        if (category == Phase10Rules.Category.Youth) return Config("phase10_team_u19_mode", "youth");
        // « off » dans l'ancien réglage du repli coupait toute l'équipe 2 : respecté
        if (Config("phase10_team_b_default", "sam") == "off") return "off";
        return Config("phase10_team_b_mode", "matches");
    }

    internal static void Tick()
    {
        if (!ApplyEnabled() || !GameDate.Date.HasValue) return;
        LoadIndex();
        var today = GameDate.Date.Value.Date;
        // Nouveau jour de jeu : relire tout de suite (reports, simulation rapide)
        if (today != _seenDate)
        {
            _seenDate = today;
            foreach (var s in States.Values) s.NextLook = 0;
        }
        bool looked = false;   // lecture des matchs : une équipe par image au plus (coût)
        foreach (var team in TeamFixtures.Teams)
        {
            var category = Phase10Rules.CategoryOf(team.Type);
            if (category == Phase10Rules.Category.First) continue;
            var mode = ModeFor(category);
            if (!States.TryGetValue(team.Id, out var s))
            {
                States[team.Id] = s = new State();
                LogMessage("EQUIPE " + team.Id + " type=" + team.Type + " -> " +
                           (category == Phase10Rules.Category.Second ? "équipe 2" : "jeunes") + " mode=" + mode);
            }
            s.Team = team;
            if (mode == "off")
            {
                if (s.File.Length > 0) Idle(s);
                s.Mode = mode;
                var cat = category == Phase10Rules.Category.Youth ? "jeunes" : "2";   // v254 : « Cette semaine »
                Semaine.Poser(cat, team.Id, 0, DateTime.MinValue, "", "", "off");
                Semaine.Poser(cat, team.Id, 1, DateTime.MinValue, "", "", "off");
                continue;
            }
            try { VerifyTick(s); }
            catch (Exception e) { Log(s, "ERREUR_VERIFY " + e.GetType().Name + " " + e.Message); }
            try { Step(s, mode, ref looked); }
            catch (Exception e) { Log(s, "ERREUR " + e.GetType().Name + " " + e.Message); }
        }
        // Au plus une écriture toutes les cinq secondes
        if (Environment.TickCount64 >= _statusAt)
        {
            _statusAt = Environment.TickCount64 + 5000;
            WriteStatus();
        }
    }

    private static void VerifyTick(State s)
    {
        if (!GameDate.Date.HasValue || Environment.TickCount64 < s.NextVerify) return;
        s.NextVerify = Environment.TickCount64 + 1100;
        var team = s.Team.Id;
        Phase10WeekRecords.VerifyTeam(team, () => Phase10Verify.Pick(CalendarFor(s), team));
        foreach (var rec in Phase10WeekRecords.TakeMismatch(team)) Restamp(s, rec);
    }

    private static void Restamp(State s, Phase10WeekRecords.Record rec)
    {
        try
        {
            var mon = rec.Monday.ToString("yyyy-MM-dd");
            var file = rec.File;
            LogVerify(s, rec.Monday, file, "KEEP_REAPPLY tentative=" + rec.Attempts);
            Phase10Journal.Forget(s.Team.Id, mon, file, "IMPORT");
            Phase10Journal.Forget(s.Team.Id, mon, file, "ASSIGN");
            Phase10Journal.Forget(s.Team.Id, mon, file, "VERIF_APPLIED");
            Phase10Journal.Forget(s.Team.Id, mon, file, "VERIF_SIM");
            for (int w = 0; w < 2; w++)
                if (s.BaseMonday.AddDays(7 * w).Date == rec.Monday.Date)
                { s.LastImport[w] = ""; s.LastAssign[w] = ""; }
            Idle(s);
        }
        catch { }
    }

    // v240 : programme d'une semaine = celui de la phase du calendrier s'il y en a une, sinon le programme réglé
    private static string Resolve(State s, string mode, DateTime monday)
    {
        var over = Phase10Calendar.ModeFor(Phase10Rules.CategoryOf(s.Team.Type) == Phase10Rules.Category.Youth ? "jeunes" : "2", monday);
        return over.Length > 0 ? over : mode;
    }

    private static string Signature(DateTime monday, string file, string mode) =>
        monday.ToString("yyyy-MM-dd") + "|" + file + "|" + mode;

    private static void Step(State s, string mode, ref bool looked)
    {
        s.Attempts++;
        var gameDate = GameDate.Date.Value;
        var mon = Monday(gameDate);
        // Nouveau mode (configurateur) ou nouvelle semaine : tout reprendre
        if (mode != s.Mode || s.BaseMonday != mon)
        {
            s.Mode = mode; s.BaseMonday = mon;
            Idle(s);
            DisposeReader(s);   // liste neuve à chaque semaine : amicaux arrangés entre-temps
            s.LastImport[0] = s.LastImport[1] = ""; s.LastAssign[0] = s.LastAssign[1] = "";
            s.Plan[0] = s.Plan[1] = null; s.Missing = "";
            s.NextLook = 0; s.WatchdogResets = 0;
        }
        long now = Environment.TickCount64;
        // Relecture régulière des deux semaines, y compris une fois posées (match ajouté ou reporté)
        if (!looked && now >= s.NextLook)
        {
            looked = true;
            for (int w = 0; w < 2; w++)
            {
                var weekMode = Resolve(s, mode, mon.AddDays(7 * w));   // v240 : la phase du calendrier d'abord
                var plan = Look(s, weekMode, mon.AddDays(7 * w));
                if (weekMode == "matches" && plan.File.Length > 0)   // v241c : style (Dev Meta ou Belle fiche) de la phase
                    plan.File = Phase10Calendar.Restyle(Phase10Rules.CategoryOf(s.Team.Type) == Phase10Rules.Category.Youth ? "jeunes" : "2", mon.AddDays(7 * w), plan.File);
                s.Plan[w] = plan;
                Semaine.Poser(Phase10Rules.CategoryOf(s.Team.Type) == Phase10Rules.Category.Youth ? "jeunes" : "2", s.Team.Id, w,   // v254
                    mon.AddDays(7 * w), plan.File, plan.Matches, weekMode == "matches" ? (plan.File.Length > 0 ? "matchs" : "aucun") : "mode:" + weekMode);
                var text = "M=" + plan.Matches + " -> " + (plan.File.Length == 0 ? "rien" : plan.File) + " | " + plan.Why;
                if (plan.Known && text != s.Logged[w])
                {
                    s.Logged[w] = text;
                    LogVerify(s, mon.AddDays(7 * w), plan.File, "PLAN " + text + " | jeu " + gameDate.ToString("yyyy-MM-dd"));
                }
            }
            s.NextLook = now + (s.Plan[0].Known && s.Plan[1].Known && s.Frame >= 8 ? 3000 : 500);
        }
        // Les matchs ont changé pendant un envoi : l'abandonner pour le bon programme
        if (s.File.Length > 0)
        {
            var plan = s.Plan[s.WeekIndex];
            if (plan != null && plan.Known && plan.File != s.File)
            {
                Log(s, "PROGRAMME_CHANGE -> " + (plan.File.Length == 0 ? "rien" : plan.File));
                Idle(s);
            }
        }
        if (s.File.Length == 0) Select(s, mon);
        if (s.File.Length == 0) return;
        var sig = Signature(s.Monday, s.File, s.Mode);
        // VII.51 : changement de M= confirmé -> prioritaire, anti-rebond neutralisé.
        s.Urgent = Phase10WeekRecords.IsUrgentFixture(s.Team.Id, s.Monday, s.Matches);
        // Anti-rebond : jamais deux programmes différents à moins de 15 s d'intervalle pour la même semaine.
        if (s.LastSendUtc != DateTime.MinValue && sig != s.LastSendKey &&
            s.LastSendKey.StartsWith(s.Monday.ToString("yyyy-MM-dd"), StringComparison.Ordinal) &&
            (DateTime.UtcNow - s.LastSendUtc).TotalSeconds < 15 && !s.Urgent) return;
        // Watchdog : un envoi inachevé depuis trop longtemps repart de zéro, au plus deux fois par semaine.
        if (++s.Stall > 5000 && s.WatchdogResets < 2)
        {
            s.WatchdogResets++;
            s.LastImport[s.WeekIndex] = ""; s.LastAssign[s.WeekIndex] = "";
            Log(s, "WATCHDOG_RESET");
            Idle(s);
            return;
        }
        // Import déjà envoyé pour cette semaine (signature conservée après RefreshReaders) :
        // ne jamais le renvoyer, passer directement à l'assignation.
        if (sig == s.LastImport[s.WeekIndex] && s.Stage <= 2) s.Stage = 3;
        if (s.Stage <= 2) ImportStage(s, sig);
        else AssignStage(s, sig);
    }

    // Première semaine (en cours, puis suivante) dont le programme voulu n'a pas été envoyé
    private static void Select(State s, DateTime mon)
    {
        for (int w = 0; w < 2; w++)
        {
            var plan = s.Plan[w];
            // Matchs illisibles ou aucun programme adapté : rien, comme pour la première équipe
            if (plan == null || !plan.Known || plan.File.Length == 0) continue;
            var monday = mon.AddDays(7 * w);
            if (Signature(monday, plan.File, s.Mode) == s.LastAssign[w]) continue;
            s.WeekIndex = w; s.Monday = monday; s.File = plan.File; s.Matches = plan.Matches; s.Stage = 0; s.Stall = 0;
            Log(s, "DECISION S+" + w + " M=" + plan.Matches + " " + plan.Why);
            return;
        }
    }

    private static void ImportStage(State s, string sig)
    {
        if (s.Stage == 0)
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return;
            Close(s, "nouvelle racine");
            s.B = subsystem;
            s.App = Bind(s, "app");
            s.AppValue = s.B.Get(ref s.App);
            if (s.AppValue == null || s.AppValue.IsNull || s.AppValue.DataType?.FullName != "FM.UI.ApplicationReference") return;
            s.Root = "ScoutTeamApply" + Guid.NewGuid().ToString("N");
            Create(s, s.Root, TypedValue.Create(""));
            Create(s, s.Root + ".app", s.AppValue);
            s.Method = Bind(s, s.Root + ".app.DefaultAddOnSaveMethod");
            s.Stage = 1;
            return;
        }
        if (s.Stage == 1)
        {
            var m = s.B.Get(ref s.Method);
            if (m == null || m.IsNull || m.DataType?.FullName != "SI.Core.DynamicNumber") return;
            Create(s, s.Root + ".app.SelectedSaveMethod", m);
            Create(s, s.Root + ".app.AddOnType", TypedValue.Create("SCHEDULE_TYPE_HANDLER"));
            s.Addons = Bind(s, s.Root + ".app.AddOnsList");
            s.Stage = 2;
            return;
        }
        // Contrôle AVANT import : le programme est-il déjà dans « Programmes personnalisés » ?
        // Si oui, aucun événement d'import n'est envoyé (pas de doublon, un cycle gagné).
        string libReason = "";
        bool libPending;
        if (Phase10Apply.LibraryHas(s.File, out libReason, out libPending))
        {
            Log(s, "IMPORT_IGNORE_DEJA_PRESENT (" + libReason + ")");
            Close(s, "programme déjà présent");
            s.LastImport[s.WeekIndex] = sig;
            s.Stage = 3;
            return;
        }
        if (libPending) return;   // sonde en cours : aucun import tant que la réponse n'est pas connue
        var listVal = s.B.Get(ref s.Addons);
        if (listVal == null || listVal.IsNull) return;
        var list = ((Il2CppObjectBase)listVal.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0 || list.Count > 512) return;
        Record found = null;
        string wanted = Path.GetFileNameWithoutExtension(s.File);
        foreach (var item in list)
        {
            var d = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
            if (d == null) continue;
            var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)d;
            if (!r.ContainsKey(PFileName) || !r.ContainsKey(PFolder)) continue;
            var fn = Path.GetFileNameWithoutExtension(r[PFileName].AsString() ?? "");
            if (!string.Equals(fn, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            found = d; break;
        }
        if (found == null)
        {
            if (s.Missing != s.File)
            {
                s.Missing = s.File;
                Log(s, "PROGRAMME_ABSENT : ni dans les programmes personnalisés ni dans le dossier schedules");
                Semaine.Manquant(s.Team.Id, s.File);   // v254
            }
            return;
        }
        var envelope = new DynamicReference();
        var e = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)envelope;
        e[EType] = Num(0);
        e[ETeam] = TypedValue.Create<TeamReference>(s.Team.Ref);
        e[EShortlist] = TypedValue.Create("");
        e[EIndex] = Num(0); e[ETacticInfo] = Num(0); e[ETacticsSlot] = Num(-1); e[ESlot] = Num(-1);
        e[EPlayer] = TypedValue.Null;
        var selected = Clone(TypedValue.Create<Record>(found), 0);
        e[ESelected] = TypedValue.Create<Record>(((Il2CppObjectBase)selected.Get()).TryCast<Record>());
        var appRef = ((Il2CppObjectBase)s.AppValue.Get())?.TryCast<InteropReference>();
        if (appRef == null) return;
        var mondayText = s.Monday.ToString("yyyy-MM-dd");
        if (Phase10Journal.AlreadySent(s.Team.Id, mondayText, s.File, "IMPORT"))
        {
            Log(s, "DEDUPLICATION IMPORT (déjà envoyé : aucun nouvel événement)");
        }
        else
        {
            Send(s, appRef, 1330932841u, TypedValue.Create<Record>(envelope));
            Phase10Journal.Record(s.Team.Id, mondayText, s.File, "IMPORT");
            Phase10Refusals.Watch.Sent(s.File, Environment.TickCount64);
            Log(s, "IMPORT_ENVOYE");
        }
        Close(s, "import envoyé");
        s.LastImport[s.WeekIndex] = sig;
        s.Stage = 3;
    }

    private static CalendarReference CalendarFor(State s) => CalendarRefs.For(s.Team);

    private static TypedValue FindCustomCategory(TypedValue raw)
    {
        var found = new List<TypedValue>();
        FindCategory(raw, found, 0);
        return found.Count == 1 ? found[0] : null;
    }

    private static void FindCategory(TypedValue raw, List<TypedValue> found, int depth)
    {
        if (raw == null || raw.IsNull || depth > 8 || found.Count > 4) return;
        var list = ((Il2CppObjectBase)raw.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list != null) { foreach (var item in list) FindCategory(item, found, depth + 1); return; }
        var rec = ((Il2CppObjectBase)raw.Get())?.TryCast<Record>();
        if (rec == null) return;
        var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
        var inner = rec;
        if (d.ContainsKey(CChild)) inner = ((Il2CppObjectBase)d[CChild].Get())?.TryCast<Record>() ?? rec;
        var di = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)inner;
        if (di.ContainsKey(CType) && di.ContainsKey(CId) && di[CType].AsString() == "7")
            found.Add(Clone(TypedValue.Create<Record>(inner), 0));
        if (d.ContainsKey(CNext)) FindCategory(d[CNext], found, depth + 1);
    }

    private static void AssignStage(State s, string sig)
    {
        if (s.Stage == 3)
        {
            if (s.B == null)
            {
                BindingSubsystem subsystem = default;
                if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null) return;
                s.B = subsystem;
            }
            var cal = CalendarFor(s);
            if (cal == null) return;
            Close(s, "nouvelle racine");
            s.AssignRoot = "ScoutTeamWeek" + Guid.NewGuid().ToString("N");
            Create(s, s.AssignRoot, TypedValue.Create(""));
            Create(s, s.AssignRoot + ".calendar", TypedValue.Create<CalendarReference>(cal));
            Create(s, s.AssignRoot + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(
                new FM.GamePlugin.GameDate(new Il2CppSystem.DateTime(s.Monday.Year, s.Monday.Month, s.Monday.Day))));
            Bind(s, "game.GameCurrentManager.UniqueId");
            Bind(s, "game.GameCurrentManager");
            s.Category = Bind(s, s.AssignRoot + ".calendar.TrainingScheduleCategoryDropdown");
            s.Stage = 4;
            return;
        }
        if (s.Stage == 4)
        {
            var category = FindCustomCategory(s.B.Get(ref s.Category));
            if (category == null) return;
            Create(s, s.AssignRoot + ".TrainingScheduleCategory", category);
            s.Schedules = Bind(s, s.AssignRoot + ".calendar.TrainingSchedules");
            s.Control = Bind(s, s.AssignRoot + ".calendar.GeneralTrainingHumanControlled");
            s.Stage = 5;
            return;
        }
        var listVal = s.B.Get(ref s.Schedules);
        var controlVal = s.B.Get(ref s.Control);
        if (listVal == null || listVal.IsNull || controlVal == null || controlVal.IsNull) return;
        var list = ((Il2CppObjectBase)listVal.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0 || list.Count > 4096)
        {
            // Meme correction que l'equipe 1 : la librairie du calendrier reconstruit peut
            // etre vide apres un retour en arriere. On jette la projection et on la
            // reconstruit au lieu de rester bloque sur la meme etape.
            if (s.Attempts % 300 == 0)
            {
                Log(s, "ATTENTE stage5 TrainingSchedules=" +
                       (list == null ? "null" : list.Count.ToString()) + " : reconstruction calendrier");
                try
                {
                    Close(s, "calendrier reconstruit");
                }
                catch { }
                s.Stage = 3;
            }
            return;
        }
        string wanted = Path.GetFileNameWithoutExtension(s.File).Trim().TrimStart('0').Trim();
        Record eventData = null;
        foreach (var item in list)
        {
            var row = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
            if (row == null) continue;
            var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)row;
            if (!r.ContainsKey(WName)) continue;
            var name = (r[WName].AsString() ?? "").Trim().TrimStart('0').Trim();
            if (!string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.ContainsKey(WFlag) && r[WFlag].DataType?.FullName == "System.Boolean" && !r[WFlag].Get<bool>()) continue;
            if (!r.ContainsKey(WEventData)) continue;
            eventData = ((Il2CppObjectBase)r[WEventData].Get())?.TryCast<Record>();
            if (eventData != null) break;
        }
        if (eventData == null)
        {
            // Liste lisible, import envoyé il y a plus de 8 s et nom toujours absent : le nom écrit dans
            // le fichier n'est pas son nom de fichier. On l'écarte au lieu de le réimporter sans fin.
            if (Phase10Refusals.Watch.Absent(s.File, Environment.TickCount64))
            {
                var refused = s.File;
                Phase10Refusals.Refuse(refused);
                Log(s, "PROGRAMME_REFUSE " + refused + " : nom interne différent, plus aucun import");
                Idle(s);
                s.NextLook = 0; s.Plan[0] = s.Plan[1] = null;
            }
            return;
        }
        Phase10Refusals.Watch.Seen(s.File);
        var control = ((Il2CppObjectBase)controlVal.Get())?.TryCast<Record>();
        if (control == null) return;
        var wrapper = new DynamicReference();
        var w = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)wrapper;
        w[WDate] = TypedValue.Create<FM.GamePlugin.GameDate>(new FM.GamePlugin.GameDate(
            new Il2CppSystem.DateTime(s.Monday.Year, s.Monday.Month, s.Monday.Day)));
        var ed = Clone(TypedValue.Create<Record>(eventData), 0);
        w[WEventData] = TypedValue.Create<Record>(((Il2CppObjectBase)ed.Get()).TryCast<Record>());
        var ct = Clone(TypedValue.Create<Record>(control), 0);
        var ctl = ((Il2CppObjectBase)ct.Get()).TryCast<Record>();
        var controlState = TrainingControlOverride.Apply(ctl);   // évite la modale de responsabilité
        w[WControl] = TypedValue.Create<Record>(ctl);
        var calRef = CalendarFor(s);
        if (calRef == null) return;
        var mondayText = s.Monday.ToString("yyyy-MM-dd");
        // Retour à un programme déjà envoyé cette semaine (match reporté puis rétabli) : le dédoublonnage ne vaut plus
        var previous = Phase10WeekRecords.SentFile(s.Team.Id, s.Monday);
        if (previous.Length > 0 && previous != s.File) Phase10Journal.Forget(s.Team.Id, mondayText, s.File, "ASSIGN");
        var dedup = Phase10Journal.AlreadySent(s.Team.Id, mondayText, s.File, "ASSIGN");
        if (!dedup)
        {
            var target = Phase10Verify.Pick(calRef, s.Team.Id);
            Send(s, target, 1632595570u, TypedValue.Create<Record>(wrapper));
            Phase10Journal.Record(s.Team.Id, mondayText, s.File, "ASSIGN");
            Log(s, "SOURCE " + Phase10Verify.LastSource + " | " + controlState);
        }
        else Log(s, "DEDUPLICATION ASSIGN (déjà envoyé : aucun nouvel événement)");
        s.LastSendUtc = DateTime.UtcNow; s.LastSendKey = sig;
        s.LastAssign[s.WeekIndex] = sig;
        if (s.Urgent)
        {
            Phase10WeekRecords.ConsumeUrgentFixture(s.Team.Id, s.Monday, s.Matches);
            s.Urgent = false;
        }
        if (!dedup)
        {
            Log(s, "ASSIGNATION_ENVOYEE");
            Log(s, "RAPPEL_SAUVEGARDE");
        }
        // Enregistrement TERMINAL de l'envoi : la preuve est une sonde indépendante.
        Phase10WeekRecords.MarkSent(s.Team.Id, s.Monday, s.File, s.Matches);
        Idle(s);
    }
}
