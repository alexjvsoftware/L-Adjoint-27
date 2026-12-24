// v240 : relecture de l'effectif chaque jour de jeu (et, une fois par semaine, de son championnat), sans balayer la base.
// Les joueurs à relire viennent de la dernière lecture complète (fm27_mt_jeu.tsv) ; leurs valeurs fraîches sont fusionnées
// dans cette table, le RG de tout le monde est recalculé, puis les notes publiées sont remplacées (voir Note/SquadRefresh.cs).
// Les seuils des couleurs restent ceux de la dernière lecture complète. Éteint par défaut : effectif_quotidien=1 pour les
// notes de l'effectif, condition_pct=1 pour la colonne de condition.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FM27Note;
using SI.Bindable.Reference.Core;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static partial class Extract
{
    internal sealed class SquadJob
    {
        public CaOracle Oracle;             // coût en capacité actuelle de la dernière lecture complète (null : POT inchangé)
        public GameTable Table;
        public SquadState State;
        public List<int> Subset = new();
        public Dictionary<int, string> Uids = new();
        public bool UpdateNotes, Condition, Division, UpdatePot;
        public DateTime Date;
        public readonly List<SquadUpdate> Updates = new();
        public readonly Dictionary<int, int> Conditions = new();
        public readonly Dictionary<string, int> Skipped = new();
        public MmaxEngine Engine;           // null : POT inchangé
        public bool Ultime, MatchLab;
        public DateTime Started;
        public string[] TeamDrefs = Array.Empty<string>(), TeamTypes = Array.Empty<string>();
        public PostesChoisis Choix = new();  // v254d : joueurs du club placés à un autre poste dans la fenêtre
        public readonly Dictionary<string, PosteCalcule> Moved = new(StringComparer.Ordinal);   // leurs valeurs relues ce jour
        public readonly HashSet<string> AtBest = new(StringComparer.Ordinal);   // poste choisi devenu leur meilleur poste
        public bool Succeeded;              // écrit par le fil de publication avant Ended
        public volatile bool Ended;
        public string Summary = "";
    }

    private static SquadJob _squad;
    private static bool _squadMode;

    internal static SquadJob NewSquadJob(GameTable table, SquadState state, List<int> subset, DateTime date, bool notes, bool condition,
                                         bool division, CaOracle oracle, string[] teamDrefs, string[] teamTypes)
    {
        var job = new SquadJob
        {
            Table = table, State = state, Subset = subset, Date = date, UpdateNotes = notes, Condition = condition, Division = division,
            Oracle = oracle, TeamDrefs = teamDrefs, TeamTypes = teamTypes,
            Choix = PostesChoisis.Read(BepInEx.Paths.ConfigPath, state?.Career),
        };
        foreach (var idx in subset)
        {
            int at = table.Find(idx);
            if (at >= 0) job.Uids[idx] = table.Rows[at][GameTable.Uid];
        }
        return job;
    }

    // Lecture ou publication de l'effectif en cours : aucun autre calcul ne peut démarrer
    internal static bool SquadBusy => _squad != null;

    private static string TablePath => MtPath;

    // v254d : valeurs au poste choisi du dernier calcul complet ou de la dernière relecture (autre carrière : rien)
    private static Dictionary<string, PosteCalcule> ReadChosen(string career)
    {
        try { return File.Exists(ChosenPath) ? PostesCalcules.Parse(File.ReadAllText(ChosenPath, Encoding.UTF8), career) : new Dictionary<string, PosteCalcule>(StringComparer.Ordinal); }
        catch { return new Dictionary<string, PosteCalcule>(StringComparer.Ordinal); }
    }
    internal static string StatePath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_effectif.json");

    private static string[] SquadProps(bool condition)
    {
        var props = MtReadProps.Concat(new[] { "UniqueId" });
        if (condition) props = props.Concat(new[] { "Condition" });
        return props.Distinct().ToArray();
    }

    // Lance la lecture des joueurs du job. Faux : une autre lecture est en cours ou l'écran ne s'y prête pas.
    internal static bool StartSquad(SquadJob job)
    {
        if (Active || _mtRun != null || _squad != null) return false;
        if (Sweep.Active || Probe.Active || RefProbe.Active || Anchor.Testing) return false;
        if (Probe.Subsystem == null || Probe.PersonTemplate == null || Anchor.PersonParent == 0 || Anchor.GenericParent == 0) return false;
        _nameToId = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
            if (kv.Value?.Name is string n && !_nameToId.ContainsKey(n)) _nameToId[n] = kv.Key;
        var props = SquadProps(job.Condition);
        var missing = props.Where(p => !_nameToId.ContainsKey(p)).ToList();
        if (missing.Count > 0)
        {
            Plugin.L.LogWarning("Effectif : relecture impossible, propriétés inconnues de cette version du jeu : " + string.Join(", ", missing));
            return false;
        }
        ColonneSettings.Invalidate();
        _mtUltime = ReadMtEngine();
        _mtMatchLab = MatchLabSetting();
        job.Ultime = _mtUltime; job.MatchLab = _mtMatchLab;
        job.Engine = job.Oracle == null ? null : new MmaxEngine(job.Oracle, job.Ultime);
        job.UpdatePot = job.Engine != null;
        Pending.Clear();
        Pending.Enqueue(() => MakeSquadPhase(job, props));
        _phase = null;
        _inFlight = false;
        _valid = _players = _missingTotal = 0;
        _pausedSince = null;
        _stamp = Plugin.Stamp;
        _start = job.Started = DateTime.Now;
        StartGameDate = GameDate.Date;
        _mtOnly = false;
        _squadMode = true;
        _squad = job;
        AttenteJeu.Debut();   // v255b : compteurs du relevé remis à zéro à chaque calcul
        Active = true;
        if (job.Division) ProgressBegin("championnat");   // v248 : avancement montré dans la fenêtre
        Plugin.L.LogMessage($"Effectif : relecture de {job.Subset.Count} joueurs ({(job.Division ? "effectif et championnat" : "effectif")}" +
                            $"{(job.UpdateNotes ? "" : ", condition seule")}), moteur {(_mtUltime ? "ultime" : "v1")}.");
        return true;
    }

    private static Phase MakeSquadPhase(SquadJob job, string[] props)
    {
        var column = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < props.Length; i++) column[props[i]] = i;
        return new Phase
        {
            Label = $"effectif de {job.Subset.Count} joueurs",
            Props = props,
            Items = job.Subset.ToList(),
            MakeRef = idx => Probe.MakePersonReference(Probe.PersonDrefBase + idx),
            Parent = () => Anchor.ReadParent,
            OnRow = (idx, row) =>
            {
                Func<string, string> cell = p => row[column[p]];
                // Un autre joueur à ce rang (nouvelle partie, base changée) : la ligne n'est pas touchée
                if (!job.Uids.TryGetValue(idx, out var uid) || cell("UniqueId") != uid) { Count(job.Skipped, "autre joueur à ce rang"); return; }
                if (job.Condition && int.TryParse(cell("Condition"), out var cond) && cond >= 0 && cond <= 100) job.Conditions[idx] = cond;
                if (!job.UpdateNotes) return;
                var choices = MtEngine.ComputeChoices(cell, job.Ultime, job.MatchLab, out var why);
                if (choices == null) { Count(job.Skipped, why); return; }
                var r = choices.Read;
                MmaxPlayer mmax = null;
                int? ceiling = null, pot10 = null;
                if (!r.Goalkeeper)
                {
                    mmax = MmaxEngine.Read(cell, out var whyMmax);
                    if (mmax == null && job.UpdatePot) { Count(job.Skipped, "MMAX : " + whyMmax); return; }   // l'ancienne valeur reste
                    if (mmax != null && job.Engine != null)
                    {
                        ceiling = job.Engine.Compute(mmax, r.MtRaw);
                        pot10 = (int)Math.Round(job.Engine.ComputeFine(mmax, r.Level) * 2.0, MidpointRounding.AwayFromZero);
                    }
                }
                else (ceiling, pot10) = NotesPublish.KeeperValues(MmaxEngine.KeeperPot(cell, r.Level), r.Note);   // v251
                // v254d : joueur placé à un autre poste dans la fenêtre : ses valeurs à ce poste, relues aussi
                if (!r.Goalkeeper && job.Choix.Joueurs.TryGetValue(uid, out var poste))
                {
                    var moved = PosteChoisi.Compute(idx, uid, cell("Team") ?? "", MtEngine.ReadPositionInputs(cell), job.Ultime, poste, r.Position, job.Engine, mmax);
                    if (moved != null) job.Moved[uid] = moved;
                    else if (poste == r.Position) job.AtBest.Add(uid);   // valeurs d'avant périmées : retirées à la publication
                }
                job.Updates.Add(new SquadUpdate(idx, uid, r.MtRaw, r.Note, r.Goalkeeper, r.Position, r.Masked, ceiling,
                                                cell("Division") ?? "", cell("Team") ?? "", RgEngine.Family(cell), r.Na10, pot10));
            },
        };
    }

    // Appelé par Finish() quand la lecture de l'effectif s'arrête (sur le fil du jeu)
    private static void FinishSquad(string reason)
    {
        _squadMode = false;
        var job = _squad;
        if (job == null) return;
        var seconds = (DateTime.Now - job.Started).TotalSeconds;
        int got = job.UpdateNotes ? job.Updates.Count : job.Conditions.Count;
        job.Summary = $"{got} joueurs sur {job.Subset.Count} en {seconds:F1}s" + (job.Skipped.Count > 0 ? " ; écartés : " + Reasons(job.Skipped) : "");
        if (reason != "terminé")
        {
            Plugin.L.LogMessage("Effectif : lecture " + reason.ToUpperInvariant() + " (" + job.Summary + "). Rien n'est publié.");
            _squad = null;
            Effectif.Done(job, false);
            return;
        }
        if (got < job.Subset.Count * 0.9)
        {
            Plugin.L.LogWarning("Effectif : trop de lectures manquées (" + job.Summary + "). Les notes en place restent affichées ; nouvel essai au prochain jour de jeu.");
            _squad = null;
            Effectif.Done(job, false);
            return;
        }
        Plugin.L.LogMessage("Effectif : lecture terminée (" + job.Summary + "). Fusion et publication en cours...");
        Task.Run(() => PublishSquad(job));
    }

    // Hors du fil du jeu : aucun accès à des objets du jeu ici
    private static void PublishSquad(SquadJob job)
    {
        lock (PublishLock) PublishSquadLocked(job);
    }

    // v247 : une seule publication à la fois (relecture et fin d'un calcul complet)
    private static readonly object PublishLock = new();

    private static void PublishSquadLocked(SquadJob job)
    {
        try
        {
            var config = BepInEx.Paths.ConfigPath;
            // v247 : notes remplacées entre-temps (fin d'un calcul complet) : la table de la relecture n'est plus la bonne
            var now = NotesPublish.ReadMeta(config)?.TsvSha256 ?? "";
            if (!string.Equals(now, job.State.PublishedSha, StringComparison.OrdinalIgnoreCase))
            {
                Plugin.L.LogMessage("Effectif : les notes ont été remplacées pendant la relecture (calcul complet terminé) : rien n'est publié.");
                return;
            }
            var start = DateTime.Now;
            // v254d : postes choisis : valeurs relues ce jour, sinon celles du dernier calcul (équipes B et jeunes : décision
            // retenue, elles attendent le prochain calcul complet). Sans POT relu, le POT d'avant au même poste reste.
            var stored = ReadChosen(job.State.Career);
            foreach (var m in job.Moved)
            {
                if (job.Engine == null && stored.TryGetValue(m.Key, out var old) && old.Position == m.Value.Position) { m.Value.Mmax = old.Mmax; m.Value.Pot10 = old.Pot10; }
                stored[m.Key] = m.Value;
            }
            foreach (var uid in job.AtBest) stored.Remove(uid);
            var teamOf = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in job.Table.Rows) teamOf[row[GameTable.Uid]] = row[GameTable.Team];
            if (job.UpdateNotes) foreach (var u in job.Updates) teamOf[u.Uid] = u.Team;
            var club = new HashSet<string>((job.State.TeamDrefs ?? Array.Empty<string>()).Concat(job.TeamDrefs ?? Array.Empty<string>())
                                               .Where(d => !string.IsNullOrEmpty(d) && d != "0"), StringComparer.Ordinal);
            var chosen = PosteChoisi.Active(stored.Values, job.Choix, club, uid => teamOf.TryGetValue(uid, out var t) ? t : null);
            var result = SquadMerge.Apply(job.Table, job.UpdateNotes ? job.Updates : new List<SquadUpdate>(), job.UpdateNotes, job.UpdatePot,
                                          job.Condition ? job.Conditions : null, RgEngine.ReadThresholds(ThresholdsPath), chosen, job.Choix.Note);
            var keep = NotesPublish.ReadMeta(config);   // seuils de la dernière lecture complète, gardés tels quels
            NotesPublish.Publish(config, result.Lines, job.Ultime, DateTime.UtcNow, keep);
            if (job.UpdateNotes)
            {
                var tmp = TablePath + ".tmp";
                File.WriteAllText(tmp, job.Table.ToText(), new UTF8Encoding(false));
                File.Move(tmp, TablePath, true);
                WriteChosen(job.State.Career, chosen.Values.OrderBy(c => c.Index));
            }
            var state = job.State;
            state.PublishedSha = NotesPublish.ReadMeta(config)?.TsvSha256 ?? "";
            state.LastSquadDate = SquadState.DateText(job.Date);
            if (job.Division) state.LastDivisionDate = SquadState.DateText(job.Date);
            if (job.TeamDrefs.Length > 0) { state.TeamDrefs = job.TeamDrefs; state.TeamTypes = job.TeamTypes; }
            state.Save(StatePath);
            Plugin.L.LogMessage($"Effectif : notes publiées : {result.Updated} joueurs mis à jour" +
                                (result.Skipped > 0 ? $", {result.Skipped} ignorés (autre joueur à ce rang)" : "") +
                                (job.Condition ? $", {job.Conditions.Count} conditions" : "") +
                                $", RG recalculé pour {result.Ranks.Length} joueurs" + (chosen.Count > 0 ? $" ({chosen.Count} au poste choisi)" : "") +
                                $", fusion en {(DateTime.Now - start).TotalSeconds:F1}s.");
            job.Succeeded = true;
            if (job.Condition) try { CondWatch.OnSquadRead(job.Date, job.Conditions); } catch { }
        }
        catch (Exception e) { Plugin.L.LogError("Effectif : fusion ou publication : " + e); }
        finally { job.Ended = true; }
    }

    // ── v247 : condition de l'effectif relue PENDANT un calcul complet ──────────────────────────────────────
    // Le calcul complet dure plusieurs minutes (13 min avec une grosse base) ; la relecture quotidienne attendait
    // sa fin et la condition restait figée pendant que le joueur avançait de plusieurs jours. Désormais, entre deux
    // lots, à chaque nouveau jour de jeu : la phase en cours est mise de côté, la condition des joueurs de l'effectif
    // est relue (une propriété par joueur, quelques secondes), publiée, puis le calcul reprend exactement où il était.
    private sealed class Detour
    {
        public Phase Phase;
        public int EmptyRun, BatchNo, Tries, Stubborn, GentleBatches, LongFrames, Channels;
        public DateTime PhaseStart, CalmUntil;
        public SquadJob Job;
    }

    private static Detour _detour;
    private static readonly string[] DetourProps = { "UniqueId", "Condition" };

    // v248b : relecture glissée en cours (Ctrl+F9 attend sa fin)
    internal static bool DetourBusy => _detour != null;

    private static bool TryDetour()
    {
        if (_detour != null || !_mtOnly || _squadMode || _squad != null || _phase == null || _nameToId == null) return false;
        if (!DetourProps.All(_nameToId.ContainsKey)) return false;
        var job = Effectif.DetourJob();
        if (job == null) return false;
        _detour = new Detour
        {
            Phase = _phase, EmptyRun = _emptyRun, BatchNo = _batchNo, Tries = _tries, Stubborn = _stubborn,
            GentleBatches = _gentleBatches, LongFrames = _longFrames, Channels = _channels, PhaseStart = _phaseStart,
            CalmUntil = _calmUntil, Job = job,
        };
        job.Ultime = _mtUltime; job.MatchLab = _mtMatchLab; job.UpdatePot = false; job.Engine = null;
        job.Started = DateTime.Now;
        _squad = job;
        var phase = MakeSquadPhase(job, DetourProps);
        phase.Label = $"condition de {job.Subset.Count} joueurs (pendant le calcul)";
        phase.PropIds = phase.Props.Select(p => _nameToId[p]).ToArray();
        phase.Pos = 0;
        _phase = phase;
        _emptyRun = _batchNo = _tries = _stubborn = _gentleBatches = _longFrames = 0;
        _channels = Math.Max(MinChannels, 3_000);
        _phaseStart = DateTime.Now;
        Plugin.L.LogMessage($"Effectif : nouveau jour de jeu ({SquadState.DateText(job.Date)}) pendant le calcul complet : " +
                            $"condition de {job.Subset.Count} joueurs relue entre deux lots.");
        return true;
    }

    // Reprise du calcul complet (sur le fil du jeu, appelé par EndPhase)
    private static void RestoreDetour(Detour d)
    {
        _phase = d.Phase;
        _emptyRun = d.EmptyRun; _batchNo = d.BatchNo; _tries = d.Tries; _stubborn = d.Stubborn;
        _gentleBatches = d.GentleBatches; _longFrames = d.LongFrames; _channels = d.Channels;
        _phaseStart = d.PhaseStart; _calmUntil = d.CalmUntil;
    }

    private static void EndDetour()
    {
        var d = _detour;
        _detour = null;
        RestoreDetour(d);
        var job = d.Job;
        int got = job.Conditions.Count;
        job.Summary = $"{got} conditions sur {job.Subset.Count} en {(DateTime.Now - job.Started).TotalSeconds:F1}s" +
                      (job.Skipped.Count > 0 ? " ; écartés : " + Reasons(job.Skipped) : "");
        if (got < job.Subset.Count * 0.9)
        {
            Plugin.L.LogWarning("Effectif : condition relue pendant le calcul : trop de lectures manquées (" + job.Summary + "). Rien n'est publié ; reprise du calcul.");
            _squad = null;
            Effectif.Done(job, false);
            return;
        }
        Plugin.L.LogMessage("Effectif : condition relue pendant le calcul (" + job.Summary + "). Publication, et reprise du calcul complet.");
        Task.Run(() => PublishSquad(job));
    }

    // Calcul complet arrêté pendant la relecture glissée : rien n'est publié
    private static void AbandonDetour(string reason)
    {
        var d = _detour;
        _detour = null;
        if (d == null) return;
        Plugin.L.LogMessage("Effectif : condition relue pendant le calcul : interrompue (" + reason + "), rien n'est publié.");
        if (_squad == d.Job) { _squad = null; Effectif.Done(d.Job, false); }
    }

    // Sur le fil du jeu : fin de la publication d'une relecture (appelé avec EndMt)
    public static void EndSquad()
    {
        var job = _squad;
        if (job == null || !job.Ended) return;
        _squad = null;
        Effectif.Done(job, job.Succeeded);
    }

    // Écrit l'état qui permet les relectures partielles, à la fin d'un calcul complet réussi
    private static void SaveSquadState(MtRun run, CaOracle ca, string signature)
    {
        try
        {
            var meta = NotesPublish.ReadMeta(BepInEx.Paths.ConfigPath);
            if (meta == null || run.Date is not DateTime date) return;
            var old = SquadState.Load(StatePath);
            // v243 : les équipes d'une autre carrière ne sont jamais reprises (elles donnaient un « effectif » d'un joueur)
            if (old != null && AutoRules.CareerChanged(old.Career, run.Career)) old = null;
            new SquadState
            {
                Career = run.Career ?? "",
                FullUtc = DateTime.UtcNow.ToString("o"),
                FullGameDate = SquadState.DateText(date),
                Signature = signature ?? "",
                PublishedSha = meta.TsvSha256,
                Coefficients = ca?.Coefficients ?? Array.Empty<double>(),
                CaPlayers = ca?.Players ?? 0,
                TeamDrefs = run.TeamDrefs?.Length > 0 ? run.TeamDrefs : old?.TeamDrefs ?? Array.Empty<string>(),
                TeamTypes = run.TeamDrefs?.Length > 0 ? run.TeamTypes : old?.TeamTypes ?? Array.Empty<string>(),
                LastSquadDate = "",                      // la condition de l'effectif est à relire tout de suite
                LastDivisionDate = SquadState.DateText(date),
            }.Save(StatePath);
        }
        catch (Exception e) { Plugin.L.LogWarning("Effectif : état non enregistré : " + e.Message); }
    }
}

// Quand relire l'effectif : décisions prises une fois par jour de jeu, sur le fil du jeu (appelé par NoteAuto.Tick)
internal static class Effectif
{
    internal static bool NotesWanted => ColonneSettings.Flag("effectif_quotidien");
    internal static bool ConditionWanted => ColonneSettings.Flag("condition_pct");
    internal static bool Wanted => NotesWanted || ConditionWanted;

    private static string _decided = "";           // « date|carrière » déjà traités
    private static Task<GameTable> _load;
    private static SquadState _state;
    private static long _stateRead;
    private static readonly HashSet<string> Said = new();

    private static void Once(string key, string message)
    {
        if (Said.Add(key)) Plugin.L.LogMessage("Effectif : " + message);
    }

    private static SquadState State()
    {
        long now = Environment.TickCount64;
        if (_state != null && now - _stateRead < 5000) return _state;
        _stateRead = now;
        _state = SquadState.Load(Extract.StatePath);
        return _state;
    }

    // Les calculs complets et le changement de partie remettent tout à zéro
    // v248 : Maj+F9 : relire le championnat maintenant, quel que soit le réglage (mode manuel compris)
    private static bool _forceDivision;
    private static DateTime _forceUntil, _forceNext;

    internal static void RequestDivision()
    {
        if (Extract.Active || Extract.MtBusy || Extract.SquadBusy) { Plugin.L.LogMessage("Maj+F9 : un calcul est déjà en cours : réessaie quand il sera fini."); return; }
        if (!NotesWanted) { Plugin.L.LogMessage("Maj+F9 : la relecture quotidienne des notes de l'effectif est coupée dans les réglages : le championnat ne peut pas être relu."); return; }
        _forceDivision = true;
        _forceUntil = DateTime.Now.AddSeconds(30);
        _forceNext = DateTime.MinValue;
        _decided = "";
        Plugin.L.LogMessage("Maj+F9 : relecture du championnat demandée…");
    }

    // v248b : Ctrl+F9 : relire la condition de l'effectif maintenant. Hors calcul : relecture habituelle de l'effectif
    // (condition + notes de l'effectif si elles sont relues chaque jour). Pendant F9 : condition seule, entre deux lots.
    private static bool _forceCond;
    private static DateTime _condUntil;

    internal static void RequestCondition()
    {
        if (!ConditionWanted) { Plugin.L.LogMessage("Ctrl+F9 : la colonne de condition (COND) est coupée dans les réglages : rien à relire."); return; }
        if (SquadBusy()) { Plugin.L.LogMessage("Ctrl+F9 : une relecture de l'effectif est déjà en cours : la condition sera à jour à sa fin."); return; }
        _forceCond = true;
        _condUntil = DateTime.Now.AddSeconds(Extract.Active ? 900 : 30);   // pendant le balayage du début de F9 : attend la phase MT
        _forceNext = DateTime.MinValue;
        _decided = "";
        _detourDecided = "";
        Plugin.L.LogMessage("Ctrl+F9 : relecture de la condition demandée" + (Extract.Active ? " (entre deux lots du calcul complet ; pendant le balayage du début, à la phase suivante)…" : "…"));
    }

    private static bool SquadBusy() => Extract.SquadBusy || Extract.DetourBusy;

    private static void CondTimeout()
    {
        if (!_forceCond || DateTime.Now <= _condUntil) return;
        _forceCond = false;
        Plugin.L.LogMessage("Ctrl+F9 : condition PAS relue : voir le message « Effectif » ci-dessus (calcul complet F9 nécessaire, ou aucun écran avec des joueurs).");
    }

    internal static void Forget() { _state = null; _stateRead = 0; _decided = ""; _load = null; _detourDecided = ""; _detourLoad = null; Said.Clear(); }

    // Fin d'une relecture (sur le fil du jeu)
    internal static void Done(object job, bool ok)
    {
        _state = null; _stateRead = 0;   // l'état a été réécrit
        if (!ok) Said.Remove("echec");
    }

    private static bool ScreenReady()
    {
        if (Probe.Subsystem == null || Probe.PersonTemplate == null) return false;
        if (Anchor.PersonParent == 0) { Anchor.TryNextCandidate(); return false; }
        return Anchor.GenericParent != 0;
    }

    // v247 : condition à relire pendant un calcul complet (appelé entre deux lots, sur le fil du jeu). Null : rien à
    // relire maintenant. Notes, RG et championnat attendent la fin du calcul ; seule la condition est relue.
    private static string _detourDecided = "";
    private static Task<GameTable> _detourLoad;

    internal static Extract.SquadJob DetourJob()
    {
        CondTimeout();
        if (!ConditionWanted || GameDate.Date is not DateTime date) return null;
        bool force = _forceCond;
        if (!force && (DateTime.Now - GameDate.LastChange).TotalSeconds < NoteAuto.WaitSeconds) return null;   // le jeu avance encore
        var career = NoteAuto.StartCareer();
        if (career.Length == 0) return null;
        var key = SquadState.DateText(date) + "|" + career;
        if (_detourDecided == key) return null;
        var state = State();
        if (state == null || AutoRules.CareerChanged(state.Career, career)) { _detourDecided = key; return null; }
        if (!force && !SquadRules.SquadDue(SquadState.ParseDate(state.LastSquadDate), date)) { _detourDecided = key; return null; }
        var meta = FM27Note.NotesPublish.ReadMeta(BepInEx.Paths.ConfigPath);
        if (meta == null || !string.Equals(meta.TsvSha256, state.PublishedSha, StringComparison.OrdinalIgnoreCase)) { _detourDecided = key; return null; }
        var drefs = state.TeamDrefs.Where((d, i) => i < state.TeamTypes.Length && state.TeamTypes[i] == "0").ToArray();
        if (drefs.Length == 0) { _detourDecided = key; return null; }

        if (_detourLoad == null) { _detourLoad = Task.Run(() => GameTable.Load(Path.Combine(BepInEx.Paths.ConfigPath, "fm27_mt_jeu.tsv"))); return null; }
        if (!_detourLoad.IsCompleted) return null;
        var table = _detourLoad.Result;
        _detourLoad = null;
        _detourDecided = key;
        if (table == null) return null;
        var squad = SquadMerge.Subset(table, new HashSet<string>(drefs, StringComparer.Ordinal), false);
        if (squad.Count == 0) return null;
        if (force) { _forceCond = false; Plugin.L.LogMessage($"Ctrl+F9 : condition relue à la demande ({squad.Count} joueurs, entre deux lots)."); }
        return Extract.NewSquadJob(table, state, squad, date, notes: false, condition: true, division: false, oracle: null,
                                   state.TeamDrefs, state.TeamTypes);
    }

    // auto : le calcul automatique est activé (un calcul complet peut être lancé tout seul)
    internal static void Tick(DateTime date, string career, bool auto)
    {
        if (_forceDivision && DateTime.Now > _forceUntil)
        {
            _forceDivision = false;
            Plugin.L.LogMessage("Maj+F9 : relecture du championnat PAS lancée : voir le message « Effectif » ci-dessus (calcul complet F9 nécessaire, ou aucun écran avec des joueurs).");
        }
        CondTimeout();
        bool force = _forceDivision || _forceCond;
        if (!Wanted || career.Length == 0) return;
        if (Extract.Active || Extract.MtBusy || Extract.SquadBusy) return;
        var key = SquadState.DateText(date) + "|" + career;
        if (_decided == key && !force) return;
        if (force) { if (DateTime.Now < _forceNext) return; _forceNext = DateTime.Now.AddSeconds(1); }
        var state = State();
        if (state == null)
        {
            if (!auto) { Once("sans-etat", "aucune lecture complète de référence : lancez " + NoteAuto.CalcKeyName + " une fois (ou activez le calcul automatique)."); _decided = key; return; }
            if (!ScreenReady()) return;
            _decided = key;
            Plugin.L.LogMessage("Effectif : aucune lecture complète de référence (premier usage) : calcul complet lancé.");
            Extract.Start(auto: true);
            return;
        }
        // v243 : notes calculées avant que le jeu donne l'équipe (« entraîneur/ ») : c'est la même carrière. La comparaison
        // stricte bloquait la relecture de l'effectif : COND vide, NA et RG figés
        if (AutoRules.CareerChanged(state.Career, career)) { Once("autre-carriere", "les notes de référence sont celles d'une autre carrière : un calcul complet est nécessaire."); _decided = key; return; }
        if (state.Signature != Extract.Signature()) { Once("reglages", "réglages du calcul changés depuis la lecture complète : un calcul complet est nécessaire."); _decided = key; return; }
        var meta = FM27Note.NotesPublish.ReadMeta(BepInEx.Paths.ConfigPath);
        if (meta == null || !string.Equals(meta.TsvSha256, state.PublishedSha, StringComparison.OrdinalIgnoreCase))
        {
            Once("sha", "les notes en place ne sont pas celles de la dernière lecture complète : un calcul complet est nécessaire.");
            _decided = key;
            return;
        }
        int weeks = SquadRules.AgeWeeks(ColonneSettings.Value("couleurs_age_semaines", ""));
        if (SquadRules.ThresholdsTooOld(SquadState.ParseDate(state.FullGameDate), date, weeks))
        {
            if (auto)
            {
                if (!ScreenReady()) return;
                _decided = key;
                Plugin.L.LogMessage($"Effectif : le dernier calcul complet date de plus de {weeks} semaines de jeu (seuils des couleurs) : calcul complet lancé.");
                Extract.Start(auto: true);
                return;
            }
            Once("vieux", $"le dernier calcul complet date de plus de {weeks} semaines de jeu : relancez {NoteAuto.CalcKeyName} pour rafraîchir les seuils des couleurs.");
        }
        if (!force && !SquadRules.SquadDue(SquadState.ParseDate(state.LastSquadDate), date)) { _decided = key; return; }

        // Équipes du club : lues par le module d'entraînement, avec leur référence
        var teams = TeamFixtures.Teams
            .Where(t => (ColonneSettings.Flag("effectif_toutes_equipes") || t.Type == 0) && t.Dref != 0).ToList();
        var drefs = teams.Select(t => t.Dref.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        // Sans équipe connue au calcul, les références gardées peuvent venir d'ailleurs : on attend celles du jeu
        if (drefs.Length == 0 && !state.Career.EndsWith("/", StringComparison.Ordinal)) drefs = state.TeamDrefs.Where((d, i) => ColonneSettings.Flag("effectif_toutes_equipes")
                                                                        || (i < state.TeamTypes.Length && state.TeamTypes[i] == "0")).ToArray();
        if (drefs.Length == 0) return;   // équipes pas encore lues : on réessaie

        if (_load == null) { _load = Task.Run(() => GameTable.Load(Path.Combine(BepInEx.Paths.ConfigPath, "fm27_mt_jeu.tsv"))); return; }
        if (!_load.IsCompleted) return;
        var table = _load.Result;
        _load = null;
        if (table == null) { Once("table", "la dernière lecture complète (fm27_mt_jeu.tsv) est absente ou illisible : un calcul complet est nécessaire."); _decided = key; return; }
        if (!ScreenReady()) return;

        bool notes = NotesWanted;
        bool division = notes && (_forceDivision || SquadRules.DivisionDue(SquadRules.DivisionMode(ColonneSettings.Value("division_frequence", "")),
                                                        SquadState.ParseDate(state.LastDivisionDate), date));
        var subset = SquadMerge.Subset(table, new HashSet<string>(drefs, StringComparer.Ordinal), division);
        var squadOnly = SquadMerge.Subset(table, new HashSet<string>(drefs, StringComparer.Ordinal), false);
        if (squadOnly.Count == 0)
        {
            Once("vide", "aucun joueur trouvé pour l'équipe (références " + string.Join(", ", drefs) + ") dans la dernière lecture complète.");
            _decided = key;
            return;
        }
        var engine = state.Coefficients.Length == MmaxTables.Attributes.Length && state.CaPlayers > 0
            ? new CaOracle { Coefficients = state.Coefficients, Players = state.CaPlayers } : null;
        var job = Extract.NewSquadJob(table, state, subset, date, notes, ConditionWanted, division, engine,
                                      teams.Select(t => t.Dref.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
                                      teams.Select(t => t.Type.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        if (Extract.StartSquad(job))
        {
            _decided = key;
            if (_forceDivision) Plugin.L.LogMessage($"Maj+F9 : championnat relu à la demande ({subset.Count} joueurs).");
            else if (_forceCond) Plugin.L.LogMessage($"Ctrl+F9 : condition relue à la demande ({squadOnly.Count} joueurs).");
            _forceDivision = false;
            _forceCond = false;
        }
    }
}
