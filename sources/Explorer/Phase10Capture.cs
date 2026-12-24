// Phase 10 — capture LECTURE SEULE des événements natifs d'import/assignation
// d'un programme d'entraînement. Aucune écriture, aucun SendEvent, aucun clic.
// La capture est désactivée par défaut (phase10_capture=1 dans la config).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using FM.UI;
using HarmonyLib;
using SI.Interop;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Core;
using DateTime = System.DateTime;

namespace FM27Explorer;

[HarmonyPatch]
internal static class Phase10Capture
{
    // 1330932841 = import d'un .fmf, 1632595570 = assignation au calendrier (confirmé par décompilation SMT).
    private const uint ImportEvent = 1330932841u;
    private const uint AssignEvent = 1632595570u;
    // v238f : identifiants lus dans InteropEventIDs (FM.GamePlugin.dll) : exporter un programme, confirmer l'écrasement, supprimer
    private const uint SaveAddOnEvent = 1749304659u;         // EventSaveAddOn
    private const uint ConfirmSaveAddOnEvent = 911571250u;   // EventConfirmSaveAddOn
    private const uint DeleteAddOnEvent = 1733911366u;       // EventDeleteAddOn
    // 891316592 / 2032162915 = événements natifs « arrangement ou annulation de match confirmé ».
    // Identifiés par désassemblage IL de SaveMyTime.dll : TrainingPreparationInvalidationPolicy.Classify
    // associe ces deux IDs à « A native fixture arrangement or cancellation was confirmed. », et
    // NativeTrainingPreparationObserver.OnEvent les lit via EventToPlugin.ID (get_ID).
    private const uint FixtureArrangedEvent = 891316592u;
    private const uint FixtureCancelledEvent = 2032162915u;
    // Trois événements inbox observés le 13/08/2026 à 21:59 (gameDate=2026-08-13),
    // 11 jours avant la semaine du 24/08. Cible `person` : messages de l'assistant
    // (« Modifications du programme d'entraînement ») et de la compétition
    // (« Match AS Monaco - OM décalé »). On réagit aux trois tant que le payload
    // n'a pas permis de distinguer lequel porte réellement le report.
    private const uint MsgTrainingChange = 1382896754u;
    private const uint MsgCompetition = 99u;
    private const uint MsgOther = 1382892367u;
    // Événements cible `game` observés dans le scan : 809919594 au 14/08 (10 jours
    // avant la semaine du 24/08) et 812666451 au 30/08. Candidats au vrai signal
    // natif de changement de calendrier, plus précoce que les messages inbox.
    private const uint GameFixtureEarly = 809919594u;
    private const uint GameFixtureMatchday = 812666451u;

    // Vrais IDs natifs décodés de InteropEventIDs dans FM.GamePlugin.dll.
    // Les IDs ci-dessus étaient des événements de navigation UI / amicaux, pas des reports.
    private const uint EvDateChange = 1480081747u;          // EventFmxDateChange
    private const uint EvSpeedChange = 1899246898u;         // EventFmxSpeedChange
    private const uint EvContinueGame = 13u;                // EventFmxContinueGame
    private const uint EvContinueForced = 1128752754u;      // EventFmxContinueGameForced
    private const uint EvContinueOnIdle = 1128753508u;      // EventFmxContinueGameOnIdle
    private const uint EvContinueFromTimer = 1128753509u;   // EventFmxContinueGameFromTimer
    private const uint EvForceContinueAll = 1431204717u;    // EventFmxForceContinueAll
    private const uint EvDebugRunToDate = 1364604759u;      // EventFmxDebugRunToDate

    private static volatile bool _fixtureSignal;
    private static volatile bool _dateTick;
    private static DateTime _dateTickAt = DateTime.MinValue;
    internal static DateTime DateTickAt { get { return _dateTickAt; } }

    // Un DateChange natif est émis une fois par jour de jeu (mesuré : 40 pour
    // 40 jours simulés). Consommé hors du hook par TrainingAdvisor.TickTeamAuto.
    internal static bool ConsumeDateTick()
    {
        if (!_dateTick) return false;
        _dateTick = false;
        return true;
    }

    internal static bool IsSimulationEvent(uint id)
    {
        return id == EvDateChange || id == EvSpeedChange || id == EvContinueGame ||
               id == EvContinueForced || id == EvContinueOnIdle || id == EvContinueFromTimer ||
               id == EvForceContinueAll || id == EvDebugRunToDate;
    }

    // Consommé hors du hook par TrainingAdvisor.TickTeamAuto() : aucune I/O ici.
    internal static bool ConsumeFixtureSignal()
    {
        if (!_fixtureSignal) return false;
        _fixtureSignal = false;
        return true;
    }

    internal static bool Enabled;
    internal static bool CaptureAll;   // v238f : détail de tous les événements (avec phase10_capture=1)
    // Interrupteurs de protocole : b = purge quotidienne, c = positionnement CalendarWeek.
    // Préparés pour enchaîner les runs sans rebuild ; c reste inerte tant que la
    // variante n'est pas retenue par le tableau de lecture.
    internal static bool DatePurgeEnabled = false;   // production : interrupteur d'expérience uniquement
    internal static bool CalendarWeekEnabled = false;
    // Référence calendrier réelle vue lors d'une assignation (lecture seule, mémoire du session).
    internal static InteropReference CalendarTarget;
    // Référence UI apprise via OpenChannel, dédiée à la RELECTURE. Elle n'est jamais
    // écrasée par nos SendEvent (contrairement à CalendarTarget) : c'est la seule qui
    // expose les enfants TrainingScheduleWeek (voir CalendarDayProbe et le suivi VI.28).
    internal static InteropReference UiCalendarTarget;
    internal static InteropReference ScheduleTarget;
    internal static TypedValue AssignmentData;

    // Appelé depuis le crochet OpenChannel déjà installé : aucun I/O, juste mémorisation.
    private const uint TeamDrefKey = 1415930221u;
    private static readonly Dictionary<long, InteropReference> UiCalendars = new();

    // Une référence UI par équipe : la première vue (équipe 1) ne doit pas écraser
    // celle de l'équipe 2 ou des U19.
    internal static InteropReference UiCalendarFor(long teamDref)
    {
        lock (UiCalendars)
            return UiCalendars.TryGetValue(teamDref, out var r) ? r : null;
    }

    internal static void Learn(InteropReference r)
    {
        if (r == null) return;
        try
        {
            var t = Names.TypeOf(r);
            if (t == "calendar")
            {
                if (CalendarTarget == null) CalendarTarget = r;
                if (UiCalendarTarget == null) UiCalendarTarget = r;
                long dref = 0;
                foreach (var pair in r.m_id)
                    if (pair.m_id == TeamDrefKey) { dref = pair.m_value; break; }
                if (dref != 0)
                    lock (UiCalendars) UiCalendars[dref] = r;
            }
            else if (t == "customtrainingschedule" && ScheduleTarget == null) ScheduleTarget = r;
        }
        catch { }
    }

    // Nouvelle partie ou retour en arrière : les références apprises appartenaient à
    // l'ancienne chronologie. Les jeter oblige Pick() à retrouver le TrainingCalendar
    // courant au lieu de conserver un dref périmé (faux Sam-Sam après rewind).
    internal static void ResetCalendarRefs()
    {
        CalendarTarget = null;
        UiCalendarTarget = null;
        ScheduleTarget = null;
        AssignmentData = null;
        lock (UiCalendars) UiCalendars.Clear();
        Phase10Verify.ForgetReads();
        PrepaTreve.Reset();   // v254f
    }

    private static readonly ConcurrentQueue<string> Pending = new();
    private static readonly ConcurrentQueue<string> ApplyPending = new();
    private static DateTime _lastApplyWrite = DateTime.MinValue;
    private const int ApplyFlushMax = 400;

    // Lignes de diagnostic (DATE_TICK_*) : mises en file dans le hook/tick, écrites
    // hors du chemin chaud à ~1 Hz. Un log synchrone modifierait le timing mesuré.
    internal static void EnqueueApply(string line)
    {
        if (ApplyPending.Count < ApplyFlushMax) ApplyPending.Enqueue(line);
        else _lostQueue++;
    }
    // Plafonds N2 : 20 lignes par ID et par fenêtre de 10 s, 20 000 lignes au total.
    // L'ancien plafond global de 5 000 épuisé au chargement effaçait la chronologie des clics.
    private const int DetailWindowSeconds = 10;
    private const int DetailPerIdWindow = 20;
    private const int DetailMaxGlobal = 20000;
    private sealed class DetailWindow { internal DateTime Start; internal int Count; }
    private static readonly Dictionary<uint, DetailWindow> DetailWindows = new();
    private static int _detailCount;
    private static bool _detailHeader;
    private static int _lostDetail, _lostQueue, _lostScan, _lastLostLogged;

    private static bool DetailAllowed(uint id)
    {
        lock (DetailWindows)
        {
            if (_detailCount >= DetailMaxGlobal) { _lostDetail++; return false; }
            var now = DateTime.UtcNow;
            if (!DetailWindows.TryGetValue(id, out var w) || (now - w.Start).TotalSeconds >= DetailWindowSeconds)
            {
                w = new DetailWindow { Start = now };
                DetailWindows[id] = w;
            }
            if (w.Count >= DetailPerIdWindow) { _lostDetail++; return false; }
            w.Count++;
            _detailCount++;
            return true;
        }
    }

    // Scan large : recense TOUS les IDs EventToPlugin vus (lecture seule). Sert à
    // identifier l'ID réellement émis lors d'un report, si les IDs de SMT ne sont pas les bons.
    private sealed class IdStat
    {
        internal int Count;
        internal string FirstAt = "";
        internal string FirstDate = "";
        internal string LastAt = "";
        internal string LastDate = "";
        internal string Target = "";
    }
    private const int ScanMaxIds = 120;
    private static readonly Dictionary<uint, IdStat> ScanStats = new();
    private static readonly Dictionary<uint, IdStat> FromStats = new();
    private static DateTime _lastScanWrite = DateTime.MinValue;
    private static int _settingsVersion = -1;

    private static string GameDateStamp()
    {
        return GameDate.Date.HasValue
            ? GameDate.Date.Value.ToString("yyyy-MM-dd")
            : (string.IsNullOrEmpty(GameDate.Text) ? "?" : "?" + GameDate.Text);
    }

    private static void RecordStat(Dictionary<uint, IdStat> dict, uint id, string at, string date, string target)
    {
        lock (dict)
        {
            if (!dict.TryGetValue(id, out var st))
            {
                if (dict.Count >= ScanMaxIds) { _lostScan++; return; }
                st = new IdStat { FirstAt = at, FirstDate = date, Target = target };
                dict[id] = st;
            }
            st.Count++;
            st.LastAt = at;
            st.LastDate = date;
        }
    }

    private static void RecordScan(uint id, EventToPlugin p)
    {
        string at = DateTime.UtcNow.ToString("o");
        string date = GameDateStamp();
        string target = "";
        try { target = Names.TypeOf(p.Target) ?? ""; } catch { }
        RecordStat(ScanStats, id, at, date, target);
    }

    [HarmonyPatch(typeof(EventSubsystem), "SendEvent")]
    [HarmonyPrefix]
    private static void OnSendEvent(EventBase evt)
    {
        try
        {
            // EventFromPlugin (jeu -> plugin) : les événements DateChange / SpeedChange
            // peuvent voyager dans ce sens et n'étaient donc pas vus par notre cast.
            var fp = ((Il2CppObjectBase)evt)?.TryCast<EventFromPlugin>();
            if (fp != null)
            {
                uint fid = (uint)fp.ID;
                if (Enabled) RecordStat(FromStats, fid, DateTime.UtcNow.ToString("o"), GameDateStamp(), "from");
                if (fid == EvDateChange) { _dateTickAt = DateTime.UtcNow; _dateTick = true; }
            }

            var p = ((Il2CppObjectBase)evt)?.TryCast<EventToPlugin>();
            if (p == null) return;
            uint id = (uint)p.ID;
            // Signal fonctionnel : actif même si la journalisation diagnostic est coupée.
            // Anciens IDs retirés du déclencheur : ce sont des événements UI/amicaux
            // (RemoveTrainingForcedScreen, MarkAllHumanMessagesAsRead, ConfirmQuitGame…),
            // pas des reports. Ils restent journalisés mais ne purgent plus rien, pour
            // qu'un éventuel succès soit attribuable à la seule purge DateChange.
            // Le signal n'est plus armé que par les événements amicaux natifs SMT,
            // eux-mêmes sans rapport avec un report de compétition : il est désactivé.
            _fixtureSignal = false;
            if (!Enabled) return;
            // Scan sans filtre : tous les EventToPlugin sont agrégés quand la capture est allumée.
            // (v207 : plus de relevé ni de fichiers réécrits chaque seconde quand elle est coupée.)
            RecordScan(id, p);
            bool fixtureEvent = id == FixtureArrangedEvent || id == FixtureCancelledEvent ||
                                id == MsgTrainingChange || id == MsgCompetition || id == MsgOther ||
                                id == GameFixtureEarly || id == GameFixtureMatchday;
            bool simEvent = IsSimulationEvent(id);
            // v238f : phase10_capture_all=1 détaille aussi les autres événements (recherche de l'événement
            // « Exporter » de l'éditeur de programme). Les plafonds par identifiant et global restent.
            bool addOnEvent = id == SaveAddOnEvent || id == ConfirmSaveAddOnEvent || id == DeleteAddOnEvent;
            if (id != ImportEvent && id != AssignEvent && !fixtureEvent && !simEvent && !addOnEvent && !CaptureAll) return;
            if (id == AssignEvent && p.Target != null)
            {
                var t = Names.TypeOf(p.Target);
                if (t == "calendar" || t.EndsWith("Calendar", StringComparison.OrdinalIgnoreCase))
                {
                    CalendarTarget = p.Target;
                    AssignmentData = TypedValue.CreateCopyFrom(p.DataToSend);
                }
                else
                {
                    ScheduleTarget = p.Target;
                    if (DetailAllowed(id)) Pending.Enqueue("assignType=" + t);
                }
            }
            // Plafond par ID et par fenêtre de 10 s + plafond global 20 000 :
            // la chronologie des clics ne doit pas être effacée par le chargement.
            if (!DetailAllowed(id)) return;
            if (!_detailHeader)
            {
                _detailHeader = true;
                Pending.Enqueue("=== EVENT DETAIL | global cap 5000 | all IDs ===");
            }

            var sb = new StringBuilder();
            sb.Append("event=").Append(id).Append(" at=").Append(DateTime.UtcNow.ToString("o"))
              .Append(" ms=").Append(Environment.TickCount64)
              .Append(" thread=").Append(System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (fixtureEvent || simEvent)
                sb.Append(" gameDate=").Append(GameDate.Date.HasValue
                    ? GameDate.Date.Value.ToString("yyyy-MM-dd")
                    : ("?" + (string.IsNullOrEmpty(GameDate.Text) ? "" : GameDate.Text)));
            sb.Append(" target=").Append(Names.Describe(p.Target));
            sb.Append(" data=").Append(Dump(p.DataToSend, 0, 0));
            Pending.Enqueue(sb.ToString());
        }
        catch (Exception e)
        {
            Pending.Enqueue("error=" + e.GetType().Name + " " + e.Message);
        }
    }

    internal static string Dump(TypedValue v, int depth, int n)
    {
        if (v == null || v.IsNull) return "null";
        if (depth > 4 || n > 200) return "<limite>";
        try
        {
            var o = v.Get();
            if (o == null) return "<vide>";
            var rec = ((Il2CppObjectBase)o).TryCast<Record>();
            if (rec != null)
            {
                var sb = new StringBuilder("{");
                int i = 0;
                foreach (var kv in rec)
                {
                    if (i++ >= 120) { sb.Append(",.."); break; }
                    if (i > 1) sb.Append(',');
                    sb.Append(Names.Property(kv.Key)).Append('=').Append(Dump(kv.Value, depth + 1, i));
                }
                return sb.Append('}').ToString();
            }
            // v238g : le contenu d'un SmallMessage (programme à exporter) en hexadécimal, 2 000 octets au plus
            var small = ((Il2CppObjectBase)o).TryCast<SmallMessage>();
            if (small != null)
            {
                var hex = new StringBuilder("SmallMessage[");
                try
                {
                    var buf = small.GetBuffer();
                    int count = 0;
                    foreach (var one in buf)
                    {
                        if (count++ >= 2000) { hex.Append("..."); break; }
                        hex.Append(((byte)one).ToString("x2"));
                    }
                    hex.Append(" n=").Append(count);
                }
                catch (Exception e) { hex.Append("illisible:").Append(e.GetType().Name); }
                return hex.Append(']').ToString();
            }
            var text = v.AsString();
            return (v.DataType?.FullName ?? "?") + ":" + (text ?? "");
        }
        catch (Exception e) { return "<err:" + e.GetType().Name + ">"; }
    }

    // Appelé depuis TrainingAdvisor.Tick(), hors hook : aucune I/O dans le crochet.
    internal static void Flush()
    {
        if (_settingsVersion != ColonneSettings.Version)
        {
            _settingsVersion = ColonneSettings.Version;
            foreach (var raw in ColonneSettings.Lines)
            {
                var t = raw.Trim();
                if (t.StartsWith("phase10_capture=", StringComparison.Ordinal))
                    Enabled = t.Substring("phase10_capture=".Length).Trim() == "1";
                else if (t.StartsWith("phase10_capture_all=", StringComparison.Ordinal))
                    CaptureAll = t.Substring("phase10_capture_all=".Length).Trim() == "1";
                else if (t.StartsWith("phase10_date_purge=", StringComparison.Ordinal))
                    DatePurgeEnabled = t.Substring("phase10_date_purge=".Length).Trim() == "1";
                else if (t.StartsWith("phase10_calendar_week=", StringComparison.Ordinal))
                    CalendarWeekEnabled = t.Substring("phase10_calendar_week=".Length).Trim() == "1";
            }
        }
        if (!Pending.IsEmpty)
        {
            var sb = new StringBuilder();
            while (Pending.TryDequeue(out var line)) sb.Append(line).Append('\n');
            try
            {
                Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_EVENT_CAPTURE.txt"),
                    sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        // Lignes DATE_TICK_* : file mémoire, écrite hors du chemin chaud à ~1 Hz.
        if ((DateTime.UtcNow - _lastApplyWrite).TotalSeconds >= 1)
        {
            _lastApplyWrite = DateTime.UtcNow;
            if (!ApplyPending.IsEmpty)
            {
                var apply = new StringBuilder();
                while (ApplyPending.TryDequeue(out var line)) apply.Append(line).Append('\n');
                try
                {
                    Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        apply.ToString(), Encoding.UTF8);
                }
                catch { }
            }
            // Compteur de lignes perdues par les plafonds, écrit à chaque flush utile.
            int lostNow = _lostDetail + _lostQueue + _lostScan;
            if (lostNow != _lastLostLogged)
            {
                var drop = new StringBuilder(DateTime.UtcNow.ToString("o"))
                    .Append(" | LOG_DROP detail=").Append(_lostDetail)
                    .Append(" queue=").Append(_lostQueue)
                    .Append(" scan=").Append(_lostScan)
                    .Append(" total=").Append(lostNow).Append('\n');
                try
                {
                    Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        drop.ToString(), Encoding.UTF8);
                }
                catch { }
                _lastLostLogged = lostNow;
            }
        }

        // Snapshot borné des IDs vus dans les deux sens (1 Hz), capture allumée seulement.
        if (!Enabled || (DateTime.UtcNow - _lastScanWrite).TotalSeconds < 1) return;
        _lastScanWrite = DateTime.UtcNow;
        try
        {
            var scan = new StringBuilder();
            scan.Append("=== EventToPlugin ID scan | gameDate=").Append(GameDateStamp()).Append(" ===\n");
            lock (ScanStats)
            {
                foreach (var kv in ScanStats.OrderByDescending(x => x.Value.Count))
                    scan.Append("event=").Append(kv.Key)
                        .Append(" count=").Append(kv.Value.Count)
                        .Append(" first=").Append(kv.Value.FirstAt).Append(" gameDate=").Append(kv.Value.FirstDate)
                        .Append(" last=").Append(kv.Value.LastAt).Append(" gameDate=").Append(kv.Value.LastDate)
                        .Append(" target=").Append(kv.Value.Target).Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_EVENT_SCAN_ALL.txt"),
                scan.ToString(), Encoding.UTF8);

            var from = new StringBuilder();
            from.Append("=== EventFromPlugin ID scan | gameDate=").Append(GameDateStamp()).Append(" ===\n");
            lock (FromStats)
            {
                foreach (var kv in FromStats.OrderByDescending(x => x.Value.Count))
                    from.Append("event=").Append(kv.Key)
                        .Append(" count=").Append(kv.Value.Count)
                        .Append(" first=").Append(kv.Value.FirstAt).Append(" gameDate=").Append(kv.Value.FirstDate)
                        .Append(" last=").Append(kv.Value.LastAt).Append(" gameDate=").Append(kv.Value.LastDate)
                        .Append('\n');
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_EVENT_SCAN_FROM.txt"),
                from.ToString(), Encoding.UTF8);
        }
        catch { }
    }
}
