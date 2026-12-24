// Phase 10 — PREUVE de construction du paquet d'import d'un programme.
// Séquence calquée sur Save My Time (NativeTrainingImportContext) :
//   app global -> Create(app) -> Bind(DefaultAddOnSaveMethod) -> Create(SelectedSaveMethod)
//   -> Create(AddOnType) -> Bind(AddOnsList) -> enveloppe d'import.
// LECTURE SEULE : aucun SendEvent, aucune écriture dans FM.
using System;
using System.Collections.Generic;
using System.Globalization;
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

internal static class Phase10Apply
{
    private const string FileName = "17 - Sam - Jeu - Dim.fmf";   // proof : fichier appliqué à la main
    private const string PhysicalYouth = "PHYSICAL YOUTH - AlexJeuVideal.fmf";
    private const string V1Youth = "V1 YOUTH - AlexJeuVideal.fmf";
    private const uint PFileName = 1818715758u, PFolder = 1718052462u, PTitle = 1851878758u;
    private const uint EType = 825241632u, ETeam = 1415930221u, EShortlist = 809794151u,
                      EIndex = 1883858041u, ETacticInfo = 1835095914u, ETacticsSlot = 1517171530u,
                      ESlot = 1634560109u, EPlayer = 1886157170u, ESelected = 1936487524u;

    private static bool _done, _dispatch;
    private static int _attempts, _stage;
    private static int _watchdogTicks, _watchdogResets;
    private static string _lastError = "", _rootName = "";
    private static string _targetFile = FileName, _targetMatches = "", _mode = "";
    private static readonly string[] Files = { "", "" };
    private static readonly string[] Matches = { "", "" };
    private static readonly DateTime[] Mondays = { DateTime.MinValue, DateTime.MinValue };
    private static readonly string[] LastImport = { "", "" };
    private static readonly string[] LastAssign = { "", "" };
    private static int[] _weeks = { 1 };
    private static int _weekIndex;
    private static DateTime _baseMonday = DateTime.MinValue;
    private static bool _frozen;
    private static bool _stateLoaded;
    private static string _adviceKey = "";
    private static long _stateSession;
    private static DateTime _stateStamp;
    private static DateTime _stateGameDate = DateTime.MinValue;
    private static DateTime _targetMonday = new DateTime(2026, 11, 23);
    private static Bindings _b;
    private static Bindings.Key _globalApp, _methodKey, _addonsKey;
    private static TypedValue _appValue;
    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> Kept = new();
    // v245 : jusqu'à la v244, ni la racine d'import ni celle d'assignation n'étaient refermées : chaque semaine
    // laissait ouverts dans le jeu une liste de fichiers « programmes » (app.AddOnsList), le calendrier et le manager.
    private static Bindings.Key _rootKey, _aRootKey;
    private static bool _hasRoot, _hasARoot;

    private static void CloseImport(string why)
    {
        int n = Portees.Fermer(_b, Kept, ref _rootKey, ref _hasRoot);
        if (n >= 0) Portees.Noter("import équipe 1", why, n);
        _rootName = ""; _stage = 0;
        _globalApp = default; _methodKey = default; _addonsKey = default;
    }

    private static void CloseAssign(string why)
    {
        int n = Portees.Fermer(_b, KeptA, ref _aRootKey, ref _hasARoot);
        if (n >= 0) Portees.Noter("assignation équipe 1", why, n);
        _aRoot = ""; _aStage = 0;
        _aCategory = default; _aSchedules = default; _aControl = default;
    }

    // Clé d'idempotence : seuls le lundi et le fichier comptent. Les jours de match
    // (M=) servent à CHOISIR le fichier, pas à décider d'un nouvel envoi : sinon chaque
    // oscillation du calendrier renvoie le même programme (doublons constatés en v153).
    private static string Signature() =>
        _targetMonday.ToString("yyyy-MM-dd") + "|" + _targetFile;

    private static void LoadState()
    {
        if (_stateLoaded) return;
        _stateLoaded = true;
        try
        {
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_STATE.txt");
            _stateStamp = File.GetLastWriteTimeUtc(path);
            foreach (var line in File.ReadLines(path))
            {
                var p = line.Trim().Split(';');
                if (p.Length < 2) continue;
                if (p[0] == "session") { long.TryParse(p[1], out _stateSession); continue; }
                if (p[0] == "date")
                {
                    DateTime.TryParseExact(p[1], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _stateGameDate);
                    continue;
                }
                if (p.Length < 3 || !int.TryParse(p[0], out int w) || w < 0 || w > 1) continue;
                LastImport[w] = p[1]; LastAssign[w] = p[2];
            }
        }
        catch { }
    }

    private static void SaveState()
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append("session;").Append(_stateSession).Append(";\n");
            sb.Append("date;").Append(_stateGameDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(";\n");
            for (int i = 0; i < 2; i++)
                sb.Append(i).Append(';').Append(LastImport[i]).Append(';').Append(LastAssign[i]).Append('\n');
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_STATE.txt");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            _stateStamp = File.GetLastWriteTimeUtc(path);
        }
        catch { }
    }

    private static long CurrentSession() => CalendarRefs.SessionId();

    // Partie (re)chargée : même effet que le bouton « Réinitialiser l'état », sans rien demander
    internal static void ResetForNewLoad()
    {
        LoadState();
        ResetTimeline();
        Phase10WeekRecords.ForgetEvidence("NOUVELLE_PARTIE");
        Semaine.Oublier();   // v254
    }

    // Nouvelle session (ou partie non sauvegardée puis relancée) : on réapplique au lieu
    // de faire confiance à un état périmé.
    private static void SyncSession()
    {
        try
        {
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_STATE.txt");
            if (File.Exists(path) && File.GetLastWriteTimeUtc(path) != _stateStamp)
            {
                _stateLoaded = false;   // fichier modifié depuis le configurateur
                LoadState();
            }
        }
        catch { }
        var current = CurrentSession();
        var today = GameDate.Date.HasValue ? GameDate.Date.Value.Date : DateTime.MinValue;
        // Trois mouvements de date, trois comportements (correctif VII.46) :
        //  - retour en arrière ou saut énorme = autre sauvegarde : reset complet ;
        //  - date qui AVANCE = simulation : aucun reset, on conserve journal, signatures,
        //    lecteurs et vérifications en cours ;
        //  - même date : rien.
        // Avant, tout changement de date déclenchait le reset complet : en simulation
        // rapide cela désarmait les vérifications avant qu'elles n'aboutissent et
        // produisait une tempête de NOUVELLE_SESSION.
        bool haveDate = today != DateTime.MinValue;
        bool haveState = _stateGameDate != DateTime.MinValue;
        bool newCareer = Phase10Rules.NewTimeline(today, _stateGameDate);
        bool dateMoved = haveDate && haveState && !newCareer && today != _stateGameDate;
        bool sessionChanged = current != 0 && current != _stateSession;
        if (newCareer)
        {
            if (current != 0) _stateSession = current;
            _stateGameDate = today;
            LastImport[0] = LastImport[1] = "";
            LastAssign[0] = LastAssign[1] = "";
            // L'import et l'assignation doivent repartir de zéro dans la nouvelle partie.
            _done = false; _attempts = 0; _weekIndex = 0; _frozen = false;
            _assignDone = false; _aStage = 0; _stage = 0; _calendarRef = null;
            _watchdogTicks = 0; _watchdogResets = 0; _adviceKey = ""; _staleWeek = "";
            // Phase10WeekRecords n'est PAS vidé ici : un vrai changement de carrière
            // marque seulement les anciennes semaines stale (voir ResetTimeline).
            // Anciens bindings/root périmés après changement de partie dans la même session.
            CloseImport("nouvelle partie"); CloseAssign("nouvelle partie");
            _rootName = ""; _aRoot = ""; _b = null; _appValue = null;
            _globalApp = default; _methodKey = default; _addonsKey = default;
            _aCategory = default; _aSchedules = default; _aControl = default;
            Kept.Clear();
            // Vrai changement de partie : le journal de déduplication doit repartir, sinon
            // les semaines déjà envoyées dans l'ancienne sauvegarde empêchent tout renvoi.
            Phase10Journal.Clear();
            CloseLibProbes();
            Phase10Capture.ResetCalendarRefs();
            TeamFixtures.ResetAll();
            Phase10Teams.ResetForNewSession();
            SaveState();
        }
        else if (dateMoved)
        {
            // Simulation : la date avance, ce n'est PAS une nouvelle session. On garde
            // tout l'état et on laisse les échéances de vérification se résoudre seules
            // (preuve appliquée ou « non observable »).
            if (current != 0) _stateSession = current;
            _stateGameDate = today;
            SaveState();
            Log("DATE_AVANCE " + today.ToString("yyyy-MM-dd") + " (etat et preuves conserves)");
        }
        else if (sessionChanged)
        {
            // Session technique : même date de jeu, on ne touche ni aux lecteurs ni
            // aux signatures. Sinon la B ne dépasse jamais frame=2.
            _stateSession = current;
            SaveState();
            try
            {
                Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                    DateTime.UtcNow.ToString("o") + " | SESSION_TECHNIQUE ignoree session=" +
                    current + "\n", Encoding.UTF8);
            }
            catch { }
        }
    }

    // Chronologie neuve (retour de date du jeu) : meme nettoyage que SyncSession, sans toucher
    // a l'identifiant de session. L'import et l'assignation repartent de zero.
    internal static void ResetTimeline()
    {
        LastImport[0] = LastImport[1] = "";
        LastAssign[0] = LastAssign[1] = "";
        _done = false; _attempts = 0; _weekIndex = 0; _frozen = false;
        _assignDone = false; _aStage = 0; _stage = 0; _calendarRef = null;
        _watchdogTicks = 0; _watchdogResets = 0; _adviceKey = "";
        // Retour en arrière : les enregistrements de preuve deviennent stale, ils ne
        // sont pas effacés — la traçabilité des semaines envoyées est conservée.
        Phase10WeekRecords.MarkAllStale("DATE_REGRESSION");
        CloseImport("retour en arrière"); CloseAssign("retour en arrière");
        _rootName = ""; _aRoot = ""; _b = null; _appValue = null;
        _globalApp = default; _methodKey = default; _addonsKey = default;
        _aCategory = default; _aSchedules = default; _aControl = default;
        Kept.Clear(); KeptA.Clear();
        _staleWeek = "";
        // Retour en arrière de date : même logique que la nouvelle session, sans reset manuel.
        Phase10Journal.Clear();
        CloseLibProbes();
        Phase10Capture.ResetCalendarRefs();
        SaveState();
    }

    private static bool Configured()
    {
        LoadState();
        SyncSession();
        _dispatch = false;
        if (ColonneSettings.CareerPending(Environment.TickCount64)) return false;   // v254 : carrière de la partie pas encore sûre
        bool proof = false;
        string mode = "matches";
        try
        {
            foreach (var raw in ColonneSettings.Lines)
            {
                var t = raw.Trim();
                if (t.StartsWith("phase10_apply_proof=", StringComparison.Ordinal))
                    proof = t.Substring("phase10_apply_proof=".Length).Trim() == "1";
                else if (t.StartsWith("phase10_apply=", StringComparison.Ordinal))
                    _dispatch = t.Substring("phase10_apply=".Length).Trim() == "1";
                else if (t.StartsWith("phase10_team1_mode=", StringComparison.Ordinal))
                    mode = t.Substring("phase10_team1_mode=".Length).Trim();
            }
        }
        catch { }
        if (mode != _mode)
        {
            if (Phase10Rules.TeamEnabled(mode) != (_mode.Length == 0 || Phase10Rules.TeamEnabled(_mode)))
                try
                {
                    Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        DateTime.UtcNow.ToString("o") + " | EQUIPE 1 " +
                        (Phase10Rules.TeamEnabled(mode) ? "réactivée, mode=" + mode : "désactivée") + "\n", Encoding.UTF8);
                }
                catch { }
            _mode = mode;
            _done = false; _attempts = 0; _assignDone = false; _aStage = 0; _frozen = false;
            _weekIndex = 0; LastImport[0] = LastImport[1] = ""; LastAssign[0] = LastAssign[1] = "";
        }
        // v219 : équipe 1 désactivée seule ; rien n'est préparé ni envoyé pour elle
        if (!Phase10Rules.TeamEnabled(mode)) { _dispatch = false; return false; }
        if (_dispatch) ReadDispatchTargets();
        return proof || _dispatch;
    }

    // Deux semaines du conseil (S+0 et S+1). Un conseil d'une autre date de jeu, ou une
    // semaine dont la liste de matchs n'est pas couverte, n'est JAMAIS appliqué.
    private static void ReadDispatchTargets()
    {
        try
        {
            if (!GameDate.Date.HasValue) return;
            var gameDate = GameDate.Date.Value;
            var monday0 = gameDate.Date.AddDays(-(((int)gameDate.DayOfWeek + 6) % 7));
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_WEEKLY_ADVICE.txt");
            // v226 : le conseil de cette session se lit en mémoire (son écriture se fait à part, le jeu n'attend
            // plus le disque) ; sans lui, le fichier laissé par la session précédente
            var posted = TrainingAdvisor.LatestAdvice;
            if (posted == null && !File.Exists(path)) { MarkStale("conseil absent"); return; }
            var lines = posted != null ? posted.Lines : AdviceLines(path);
            // Fraîcheur : le conseil doit avoir été calculé pour la date de jeu courante.
            var adviceDate = AdviceGameDate(lines);
            bool fresh = adviceDate.HasValue
                ? adviceDate.Value == gameDate.Date
                : (DateTime.UtcNow - (posted != null ? posted.At : File.GetLastWriteTimeUtc(path))).TotalSeconds < 180;
            if (!fresh)
            {
                MarkStale(adviceDate.HasValue
                    ? "conseil date " + adviceDate.Value.ToString("yyyy-MM-dd") +
                      " != jeu " + gameDate.ToString("yyyy-MM-dd")
                    : "conseil sans date et périmé");
                return;
            }
            _staleReason = "";
            Files[0] = Files[1] = ""; Matches[0] = Matches[1] = "";
            for (int w = 0; w < 2; w++)
            {
                var prefix = "S+" + w + " |";
                Mondays[w] = monday0.AddDays(7 * w);
                foreach (var raw in lines)
                {
                    if (!raw.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var p = raw.Split('|');
                    if (p.Length < 4) break;
                    var f = p[3].Trim();
                    // v238d : le conseil écrit avant un refus peut encore nommer le fichier écarté
                    if (f.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase) && !Phase10Rules.IsRefused(f)) Files[w] = f;
                    var m = p[2].Trim();
                    if (m.StartsWith("M=", StringComparison.Ordinal)) Matches[w] = m.Substring(2).Trim();
                    break;
                }
            }
            Prepa[0] = Prepa[1] = Absent[0] = Absent[1] = "";
            ApplyCalendar();   // v240 : calendrier des programmes (sans phase, rien ne change)
            ApplyPrepa();   // v240 : prépa chaînée de l'équipe 1 (coupée par défaut)
            for (int w = 0; w < 2; w++)   // v254 : « Cette semaine » (fenêtre de réglages)
                Semaine.Poser("1", TeamId(), w, Mondays[w], Files[w], Matches[w],
                    WeekMode[w].Length > 0 ? "calendrier:" + WeekMode[w] : Prepa[w].Length > 0 ? "prepa:" + Prepa[w] : Files[w].Length > 0 ? "matchs" : "aucun",
                    Absent[w]);
            // Le conseil peut changer en cours de semaine (matchs ajoutés/reportés, lecteur
            // périmé corrigé). On compare son CONTENU, pas son horodatage : le conseiller
            // réécrit le fichier toutes les 60 frames avec la même date.
            // v243h : les programmes retenus APRÈS calendrier et prépa comptent aussi. Un réglage changé en cours
            // de partie ne modifie pas le conseil : sans eux, rien n'était renvoyé (SEM 1 jamais posée).
            var key = Phase10Rules.DispatchKey(lines, Files[0], Files[1]);
            if (!string.IsNullOrEmpty(key) && key != _adviceKey)
            {
                _adviceKey = key;
                _frozen = false; _weekIndex = 0;
                _done = false; _assignDone = false;
                _lastError = ""; _lastAssignError = "";
                // Ne PAS remettre _stage/_aStage à zéro ici : un simple changement de jours
                // de match relançait tout le pipeline et provoquait des ré-imports.
            }
            // VII.50 : si le conseil change avant la fin de la semaine (match reporté),
            // rouvrir l'état terminal une fois et repartir avec le nouveau programme.
            for (int w = 0; w < 2; w++)
            {
                var rec = Phase10WeekRecords.RearmIfAdviceChanged(TeamId(), Mondays[w], Files[w]);
                if (rec != null) Restamp(rec);
            }
            // Nouvelle semaine de jeu : repartir de S+0 en gardant la progression S+0 -> S+1.
            if (_baseMonday != monday0)
            {
                _baseMonday = monday0;
                _weekIndex = 0; _done = false; _assignDone = false; _aStage = 0; _frozen = false;
                _watchdogTicks = 0; _watchdogResets = 0;
            }
            // Deux semaines pour tout le monde, quel que soit le jour.
            // Conserver l'index courant : Configured() est appelée à chaque tick et ne doit
            // pas annuler l'avancement vers S+1 après l'assignation de S+0.
            _weeks = new[] { 0, 1 };
            if (_weekIndex < 0 || _weekIndex >= _weeks.Length) _weekIndex = 0;
            if (!_frozen)
            {
                var wi = _weeks[_weekIndex];
                var f = TargetFile(wi);
                // Le conseil peut etre encore perime juste apres le chargement : repli sur
                // l'autre semaine si elle a un programme, sinon on ne fige pas et on reessaie.
                if (string.IsNullOrEmpty(f))
                {
                    var other = _weeks[1 - _weekIndex];
                    var f2 = TargetFile(other);
                    if (!string.IsNullOrEmpty(f2)) { wi = other; _weekIndex = other; f = f2; }
                }
                if (_targetMonday != Mondays[wi]) _aStage = 0;
                _targetFile = f; _targetMatches = Matches[wi]; _targetMonday = Mondays[wi];
                _frozen = !string.IsNullOrEmpty(f);   // jamais figer une cible vide
            }
        }
        catch { }
    }

    // v240 : prépa chaînée. Le programme de prépa remplace celui du conseil pour les semaines de la prépa, seulement
    // quand l'équipe 1 suit les matchs. Fait ici, avant le contrôle de re-armement, pour que tout le reste (envoi,
    // vérification, reprise) voie le même fichier. Les raisons sont journalisées une fois par semaine.
    private static readonly HashSet<string> PrepaLogged = new();

    // v254b : sans date réglée à la main, la prépa se cale sur le premier match officiel (TrainingAdvisor.FirstOfficial) ;
    // la date à la main prime toujours. Semi-pro : SEMI PRO PREPA pendant la prépa, puis SEMI PRO.
    // v254f : semaine dont la trêve n'est pas encore lue : rien n'est envoyé pour elle (20 s au plus, voir PrepaTreve)
    private static readonly bool[] TrevePending = new bool[2];

    private static void ApplyPrepa()
    {
        TrevePending[0] = TrevePending[1] = false;
        bool semiPro = _mode == "semipro";
        if ((_mode != "matches" && !semiPro) || !ColonneSettings.Flag("prepa_chaine")) return;
        if (!DateTime.TryParseExact(ColonneSettings.Value("prepa_debut", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start)) start = DateTime.MinValue;
        bool guard = ColonneSettings.Value("prepa_garde", "0") == "1";   // v241e : éteinte par défaut (journal du 07/12 : elle refusait toutes les semaines de prépa, des matchs tombant le samedi ou le mardi)
        var official = TrainingAdvisor.FirstOfficial;
        bool auto = start == DateTime.MinValue && official != DateTime.MinValue;   // v254f : la trêve ne compte que pour l'automatique
        var officialMonday = auto ? official.Date.AddDays(-(((int)official.DayOfWeek + 6) % 7)) : DateTime.MinValue;
        if (auto) PrepaTreve.Begin(official);
        for (int w = 0; w < 2; w++)
        {
            if (Files[w].Length == 0 || Mondays[w] == DateTime.MinValue) continue;   // conseil non lu : rien à remplacer
            if (WeekMode[w].Length > 0) continue;   // une phase du calendrier l'emporte sur la prépa
            var afterTreve = DateTime.MinValue;
            if (auto && Mondays[w] < officialMonday)
            {
                afterTreve = Phase10Rules.AfterTreve(official, Mondays[w], PrepaTreve.Text, out bool unknown);
                if (unknown)
                {
                    if (!PrepaTreve.GraceOver) { TrevePending[w] = true; continue; }
                    if (PrepaLogged.Add(Mondays[w].ToString("yyyy-MM-dd") + "|trêve non lue"))
                        Plugin.L.LogMessage("PREPA trêve : semaines pas encore lues après 20 s pour la semaine du " + Mondays[w].ToString("dd/MM/yyyy")
                                            + " : la prépa est comptée sans elles (six semaines avant le premier officiel au plus).");
                }
            }
            var mode = Phase10Rules.PrepaWeek(start, official, Mondays[w], Matches[w], guard, semiPro, out var why, afterTreve);
            var file = mode.Length > 0 ? Phase10Rules.FixedFile(mode) : "";
            if (file.Length > 0 && Phase10Rules.IsRefused(file)) { why += " ; programme refusé : " + file; file = ""; }
            // v241e : programme de prépa absent du dossier des programmes (journal du 07/12 : « PREPA SEM 3-6.fmf » demandé, jamais trouvé) : on le dit, le programme du style reste
            if (file.Length > 0 && !Phase10Rules.Exists(file)) { why += " ; programme ABSENT du dossier des programmes : " + file + " (programme du style conservé)"; Absent[w] = file; file = ""; }
            if (file.Length > 0) { Files[w] = file; Prepa[w] = mode; }
            if (why.Length > 0 && why != "avant la prépa" && why != "prépa terminée" && !why.StartsWith("saison", StringComparison.Ordinal)
                && PrepaLogged.Add(Mondays[w].ToString("yyyy-MM-dd") + "|" + why))
                Plugin.L.LogMessage("PREPA CHAINEE " + Mondays[w].ToString("yyyy-MM-dd") + " : " + why + (file.Length > 0 ? " -> " + file : ""));
        }
    }

    // v240 : calendrier des programmes. Programme du calendrier pour chacune des deux semaines ("" : aucune phase). Il l'emporte
    // sur le programme réglé et sur la prépa chaînée ; sans phase, rien ne change.
    private static readonly string[] WeekMode = { "", "" };
    // v254 : pour « Cette semaine » : mode de prépa retenu et programme absent du dossier, par semaine
    private static readonly string[] Prepa = { "", "" }, Absent = { "", "" };

    private static void ApplyCalendar()
    {
        WeekMode[0] = WeekMode[1] = "";
        for (int w = 0; w < 2; w++)
        {
            if (Mondays[w] == DateTime.MinValue) continue;
            var mode = Phase10Calendar.ModeFor("1", Mondays[w]);
            if (mode.Length == 0) continue;
            WeekMode[w] = mode;
            var file = Phase10Rules.FixedFile(mode);
            if (file.Length > 0 && !Phase10Rules.Exists(file))   // v241e : programme absent du dossier : on le dit, le fichier du conseil reste
            {
                Absent[w] = file;
                if (PrepaLogged.Add(Mondays[w].ToString("yyyy-MM-dd") + "|cal|" + file))
                    Plugin.L.LogMessage("CALENDRIER semaine du " + Mondays[w].ToString("yyyy-MM-dd") + " : programme ABSENT du dossier des programmes : " + file + " (fichier du conseil conservé)");
                continue;
            }
            if (file.Length > 0) Files[w] = file;   // « matches » : le fichier du conseil reste
            else Files[w] = Phase10Calendar.Restyle("1", Mondays[w], Files[w]);   // v241c : ... dans le style de la phase s'il y en a un
        }
    }

    private static string[] _adviceLines;
    private static long _adviceStamp, _adviceLength;

    private static string[] AdviceLines(string path)
    {
        var info = new FileInfo(path);
        long stamp = info.LastWriteTimeUtc.Ticks, length = info.Length;
        if (_adviceLines == null || stamp != _adviceStamp || length != _adviceLength)
        {
            _adviceLines = File.ReadAllLines(path);
            _adviceStamp = stamp; _adviceLength = length;
        }
        return _adviceLines;
    }

    private static string TargetFile(int wi)
    {
        // v240 : la phase du calendrier d'abord ; v254b : puis la prépa (en semi-pro, le programme fixe SEMI PRO l'aurait masquée)
        if (WeekMode[wi].Length == 0 && TrevePending[wi]) return "";   // v254f : trêve pas encore lue : on attend plutôt que de corriger ensuite
        var file = Phase10Rules.FixedFile(WeekMode[wi].Length > 0 ? WeekMode[wi] : Prepa[wi].Length > 0 ? Prepa[wi] : _mode);
        if (file.Length > 0 && Phase10Rules.IsRefused(file)) return "";   // v238d : programme refusé, rien à appliquer
        return file.Length > 0 ? file : Files[wi];
    }

    private static void SelectWeek(int index)
    {
        if (index < 0 || index >= _weeks.Length) return;
        _weekIndex = index;
        var wi = _weeks[index];
        if (_targetMonday != Mondays[wi]) _aStage = 0;   // nouvelle semaine -> nouvelle projection
        _targetFile = TargetFile(wi); _targetMatches = Matches[wi]; _targetMonday = Mondays[wi];
    }

    private static string _staleReason = "";
    private static string _staleWeek = "";

    // Conseiller périmé : on refuse la cible au lieu d'appliquer un ancien programme.
    // Journalisé UNE fois par (semaine, raison) : en simulation rapide la raison change
    // à chaque jour, et répéter la ligne à chaque tick noyait le journal.
    private static void MarkStale(string reason)
    {
        Files[0] = Files[1] = ""; Matches[0] = Matches[1] = ""; WeekMode[0] = WeekMode[1] = "";
        Prepa[0] = Prepa[1] = "";   // v254b : TargetFile la lit
        _targetFile = ""; _targetMatches = "";
        _frozen = false;
        if (reason == _staleReason) return;
        _staleReason = reason;
        try
        {
            var monday = GameDate.Date.HasValue
                ? GameDate.Date.Value.Date.AddDays(-(((int)GameDate.Date.Value.DayOfWeek + 6) % 7))
                : DateTime.MinValue;
            var week = monday == DateTime.MinValue ? "" : monday.ToString("yyyy-MM-dd");
            var key = week + "|" + reason;
            if (key == _staleWeek) return;
            _staleWeek = key;
            if (monday != DateTime.MinValue)
                Phase10WeekRecords.MarkSkipped(TeamId(), monday, "", "CONSEIL_PERIME: " + reason);
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | CONSEIL_PERIME (CONSEIL_NON_APPLIQUE) | " + reason + "\n", Encoding.UTF8);
            Phase10Journal.Record(TeamId(), week, "", "SKIPPED_STALE");
        }
        catch { }
    }

    // Date de jeu inscrite dans l'en-tête du conseil (format gameDate=yyyy-MM-dd).
    private static DateTime? AdviceGameDate(string[] lines)
    {
        if (lines == null || lines.Length == 0) return null;
        var head = lines[0] ?? "";
        var at = head.IndexOf("gameDate=", StringComparison.Ordinal);
        if (at < 0) return null;
        var text = head.Substring(at + "gameDate=".Length).Trim();
        var end = text.IndexOf(' ');
        if (end > 0) text = text.Substring(0, end);
        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d : (DateTime?)null;
    }

    private static void Log(string status)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | " + _targetMonday.ToString("yyyy-MM-dd") +
                " | " + _targetFile + " | equipe=" + TeamId() +
                " | gameDate=" + (GameDate.Date.HasValue ? GameDate.Date.Value.ToString("yyyy-MM-dd") : "?") +
                " | " + status + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static string TeamId()
        => string.IsNullOrEmpty(TeamFixtures.LastTeamId) ? "1" : TeamFixtures.LastTeamId;

    private static string MondayText() => _targetMonday.ToString("yyyy-MM-dd");

    // Déduplication forte : le couple (équipe, lundi, fichier, type) a déjà été envoyé.
    private static void LogDedup(string kind)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | " + MondayText() + " | " + _targetFile +
                " | DEDUPLICATION " + kind + " (déjà envoyé : aucun nouvel événement)\n", Encoding.UTF8);
        }
        catch { }
    }

    private static void Send(InteropReference target, uint id, TypedValue data)
    {
        EventSubsystem events = default;
        if (!GameSubsystems.TryGet<EventSubsystem>(out events) || events == null)
            throw new InvalidOperationException("EventSubsystem indisponible");
        events.SendEvent(new EventToPlugin
        {
            Target = target,
            ID = (InteropEventIDs)id,
            DataToSend = data
        });
    }

    internal static void Tick()
    {
        if (!Configured() || !GameDate.Date.HasValue) return;
        if (_dispatch)
        {
            var sig = Signature();
            if (string.IsNullOrEmpty(_targetFile))
            {
                // Cible vide : le conseil va peut-être être réécrit juste après.
                // Ne jamais poser un état terminal : on relit les cibles au tick suivant.
                _frozen = false;
                _done = false;
                _assignDone = false;
                _aStage = 0;
                return;
            }
            if (sig != LastImport[_weeks[_weekIndex]])
            {
                // Ne marquer l'import comme fait QU'APRÈS l'envoi réussi (dans Step).
                // Sinon un échec de binding fait sauter la semaine silencieusement.
                _done = false; _attempts = 0;
                _assignDone = false; _aStage = 0;   // nouvel import -> nouvelle assignation obligatoire
            }
            else
            {
                _done = true;   // import déjà fait pour cette semaine : éviter le doublon
            }
            // Watchdog : si une semaine reste inachevée trop longtemps, on repart
            // de zéro pour cette semaine seulement (les autres semaines sont intactes).
            var wi = _weeks[_weekIndex];
            if (sig != LastAssign[wi])
            {
                if (++_watchdogTicks > 3000 && _watchdogResets < 2)
                {
                    _watchdogResets++; _watchdogTicks = 0;
                    LastImport[wi] = ""; LastAssign[wi] = "";
                    _stage = 0; _aStage = 0; _done = false; _assignDone = false;
                    _frozen = false; _attempts = 0; _lastError = ""; _lastAssignError = "";
                    CloseImport("watchdog"); CloseAssign("watchdog");
                    _b = null; _rootName = ""; _aRoot = ""; Kept.Clear(); KeptA.Clear();
                    SaveState();
                    try { Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        DateTime.UtcNow.ToString("o") + " | WATCHDOG_RESET semaine=" + wi +
                        " fichier=" + _targetFile + "\n", Encoding.UTF8); } catch { }
                }
            }
            else _watchdogTicks = 0;
        }
        if (_done || _attempts >= 6000) return;
        _attempts++;
        try { Step(); }
        catch (Exception e)
        {
            var msg = "ERREUR " + e.GetType().Name + " " + e.Message;
            if (msg != _lastError) { _lastError = msg; Write(msg); }
        }
    }

    private static void Write(string text)
    {
        try
        {
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_PROOF.txt"),
                text + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static Bindings.Key Bind(string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = _b.Bind(ref span, (Il2CppSystem.Object)(object)_b, cb);
        Kept[key] = cb;
        return key;
    }

    private static void Create(string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = _b.Create(ref span, Bindings.NodeFlags.None);
        if (path == _rootName && !_hasRoot) { _rootKey = key; _hasRoot = true; Portees.Ouverture(); }
        _b.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
    }

    private static readonly HashSet<string> LibMissLogged = new();

    internal static void LibLog(string text)
    {
        try
        {
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | LIB_CHECK " + text + "\n", Encoding.UTF8);
        }
        catch { }
    }

    private static void LogLibMiss(string file, string reason)
    {
        lock (LibMissLogged)
        {
            if (!LibMissLogged.Add(file + "|" + reason)) return;
        }
        LibLog("absent file=" + file + " reason=" + reason);
    }

    // Sonde « Programmes personnalisés » en plusieurs ticks, comme AssignStep :
    // un binding posé et lu dans le même tick n'est pas encore matérialisé.
    private sealed class LibProbe
    {
        internal int Stage;
        internal int Attempts;
        internal string Root;
        internal Bindings.Key Category, Schedules;
        internal Bindings.Key RootKey;   // v245 : racine refermée en fin de sonde
        internal bool HasRoot;
        internal Bindings B;
        internal readonly List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> Kept = new();
    }

    private static readonly Dictionary<string, LibProbe> LibProbes = new();
    private static readonly Phase10Rules.LibraryDoubt LibDoubt = new();

    // Liste illisible : tant qu'il reste des essais, aucune conclusion (donc aucun import)
    private static bool Unreadable(string file, LibProbe p, Bindings b, string reason, out bool pending)
    {
        pending = LibDoubt.Again(file, Environment.TickCount64);
        FinishLibProbe(file, p, b, pending, reason);
        if (pending) LibLog("illisible file=" + file + " reason=" + reason + " : nouvelle lecture dans 10 s");
        return false;
    }

    // Lecture seule, jamais de SendEvent. `pending` = rejouer au tick suivant.
    internal static bool LibraryHas(string file, out string reason, out bool pending)
    {
        reason = ""; pending = false;
        if (string.IsNullOrEmpty(file)) { reason = "fichier vide"; return false; }
        string wanted = Path.GetFileNameWithoutExtension(file).Trim().TrimStart('0').Trim();
        BindingSubsystem subsystem = default;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null)
        { reason = "bindings indisponibles"; return false; }
        Bindings b = subsystem;
        var mainTeam = TeamFixtures.Teams.Find(t => t.Type == 0) ??
                       (TeamFixtures.Teams.Count > 0 ? TeamFixtures.Teams[0] : null);
        if (mainTeam == null) { reason = "equipe principale introuvable"; return false; }
        var cal = CalendarRefs.For(mainTeam);
        if (cal == null) { reason = "calendrier indisponible"; return false; }

        if (!LibProbes.TryGetValue(file, out var p))
        {
            if (LibDoubt.Resting(file, Environment.TickCount64)) { pending = true; return false; }
            p = new LibProbe();
            p.Root = "ScoutLibCheck" + Guid.NewGuid().ToString("N");
            p.RootKey = CreateIn(b, p.Root, TypedValue.Create(""));
            p.HasRoot = true; p.B = b;
            Portees.Ouverture();
            CreateIn(b, p.Root + ".calendar", TypedValue.Create<CalendarReference>(cal));
            var d = GameDate.Date.HasValue ? GameDate.Date.Value : DateTime.UtcNow.Date;
            CreateIn(b, p.Root + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(
                new FM.GamePlugin.GameDate(new Il2CppSystem.DateTime(d.Year, d.Month, d.Day))));
            BindIn(b, "game.GameCurrentManager.UniqueId", p.Kept);
            BindIn(b, "game.GameCurrentManager", p.Kept);
            p.Category = BindIn(b, p.Root + ".calendar.TrainingScheduleCategoryDropdown", p.Kept);
            p.Stage = 1;
            LibProbes[file] = p;
            pending = true;
            return false;
        }

        if (++p.Attempts > 400)
        {
            reason = "timeout";
            return Unreadable(file, p, b, reason, out pending);
        }

        if (p.Stage == 1)
        {
            var cat = FindCustomCategory(b.Get(ref p.Category));
            if (cat == null) { pending = true; return false; }
            CreateIn(b, p.Root + ".TrainingScheduleCategory", cat);
            p.Schedules = BindIn(b, p.Root + ".calendar.TrainingSchedules", p.Kept);
            p.Stage = 2;
            pending = true;
            return false;
        }

        var listVal = b.Get(ref p.Schedules);
        var list = (listVal == null || listVal.IsNull) ? null
            : ((Il2CppObjectBase)listVal.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0)
        {
            if (p.Attempts < 40) { pending = true; return false; }
            reason = "bibliotheque vide";
            return Unreadable(file, p, b, reason, out pending);
        }
        LibDoubt.Known(file);
        ProbeLibrary(list);
        foreach (var item in list)
        {
            var row = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
            if (row == null) continue;
            var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)row;
            if (!r.ContainsKey(WName)) continue;
            var name = (r[WName].AsString() ?? "").Trim().TrimStart('0').Trim();
            if (!string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            reason = "deja present";
            FinishLibProbe(file, p, b, true, reason);
            return true;
        }
        reason = "absent";
        FinishLibProbe(file, p, b, false, reason);
        return false;
    }

    // v238e : SONDE EN LECTURE SEULE, une fois par lancement. Les programmes de même nom (DEV et Belle fiche)
    // ont-ils un identifiant propre, et lequel ? Écrit PHASE10_BIBLIOTHEQUE_SONDE.txt ; ne change aucun comportement.
    private static bool _libraryProbed;
    private static void ProbeLibrary(Il2CppSystem.Collections.Generic.List<TypedValue> list)
    {
        if (_libraryProbed || list == null) return;
        _libraryProbed = true;
        try
        {
            var count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var rows = new List<(string Name, string Id, TypedValue Item)>();
            foreach (var item in list)
            {
                var row = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
                if (row == null) continue;
                var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)row;
                if (!r.ContainsKey(WName)) continue;
                var name = (r[WName].AsString() ?? "").Trim();
                var id = r.ContainsKey(WScheduleId) ? (r[WScheduleId].DataType?.FullName + ":" + r[WScheduleId].AsString()) : "(sans id)";
                count[name] = count.TryGetValue(name, out var n) ? n + 1 : 1;
                rows.Add((name, id, item));
            }
            var sb = new StringBuilder("BIBLIOTHEQUE lignes=" + rows.Count + " noms_distincts=" + count.Count + " au=" + DateTime.UtcNow.ToString("o") + "\n");
            sb.Append("-- toutes les lignes, dans l'ordre de la liste : position | nom | id" + "\n");
            for (int i = 0; i < rows.Count; i++)
                sb.Append(i).Append(" | ").Append(rows[i].Name).Append(" | ").Append(rows[i].Id)
                  .Append(count[rows[i].Name] > 1 ? " | DOUBLON x" + count[rows[i].Name] : "").Append('\n');
            int dumped = 0;
            foreach (var row in rows)
            {
                if (count[row.Name] < 2 || dumped >= 4) continue;
                var dump = Phase10Capture.Dump(row.Item, 0, 0);
                sb.Append("-- structure d'une ligne en double : ").Append(row.Name).Append('\n')
                  .Append(dump.Length > 1500 ? dump.Substring(0, 1500) + "..." : dump).Append('\n');
                dumped++;
            }
            Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_BIBLIOTHEQUE_SONDE.txt"), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    private static void FinishLibProbe(string file, LibProbe p, Bindings b, bool present, string reason)
    {
        LibProbes.Remove(file);
        foreach (var kv in p.Kept)
        {
            try { var k = kv.Key; b.Unbind(ref k, kv.Value); } catch { }
        }
        p.Kept.Clear();
        if (p.HasRoot) { try { b.Remove(ref p.RootKey); } catch { } p.HasRoot = false; Portees.Fermeture(); }
        if (!present) LogLibMiss(file, reason);
    }

    private static Bindings.Key BindIn(Bindings b, string path,
        List<KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>> kept)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = b.Bind(ref span, (Il2CppSystem.Object)(object)b, cb);
        kept.Add(new KeyValuePair<Bindings.Key, Bindings.ValueChangedCallback>(key, cb));
        return key;
    }

    private static Bindings.Key CreateIn(Bindings b, string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = b.Create(ref span, Bindings.NodeFlags.None);
        b.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
        return key;
    }

    // v245 : sondes encore ouvertes (partie rechargée, retour en arrière) : refermées avant d'être oubliées
    private static void CloseLibProbes()
    {
        foreach (var p in LibProbes.Values)
        {
            foreach (var kv in p.Kept) { try { var k = kv.Key; p.B?.Unbind(ref k, kv.Value); } catch { } }
            p.Kept.Clear();
            if (p.HasRoot) { try { p.B?.Remove(ref p.RootKey); } catch { } p.HasRoot = false; Portees.Fermeture(); }
        }
        LibProbes.Clear();
    }

    private static void Step()
    {
        if (_stage == 0)
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null)
                throw new InvalidOperationException("BindingSubsystem indisponible");
            CloseImport("nouvelle racine");
            _b = subsystem;
            _globalApp = Bind("app");
            _appValue = _b.Get(ref _globalApp);
            if (_appValue == null || _appValue.IsNull || _appValue.DataType?.FullName != "FM.UI.ApplicationReference")
                throw new InvalidOperationException("ApplicationReference native introuvable");
            _rootName = "ScoutApplyProof" + Guid.NewGuid().ToString("N");
            Create(_rootName, TypedValue.Create(""));
            Create(_rootName + ".app", _appValue);
            _methodKey = Bind(_rootName + ".app.DefaultAddOnSaveMethod");
            _stage = 1;
            return;
        }

        if (_stage == 1)
        {
            var m = _b.Get(ref _methodKey);
            if (m == null || m.IsNull || m.DataType?.FullName != "SI.Core.DynamicNumber") return;
            Create(_rootName + ".app.SelectedSaveMethod", m);
            Create(_rootName + ".app.AddOnType", TypedValue.Create("SCHEDULE_TYPE_HANDLER"));
            _addonsKey = Bind(_rootName + ".app.AddOnsList");
            _stage = 2;
            return;
        }

        // Vérification AVANT import : si le programme figure déjà dans les
        // « Programmes personnalisés », on ne renvoie pas l'événement d'import.
        if (_dispatch)
        {
            string libReason = "";
            bool pending;
            bool already = LibraryHas(_targetFile, out libReason, out pending);
            if (pending) return;   // bindings en cours de matérialisation : on rejoue au tick suivant
            if (already)
            {
                Log("IMPORT_IGNORE_DEJA_PRESENT (" + libReason + ")");
                CloseImport("programme déjà présent");
                _frozen = true;
                LastImport[_weeks[_weekIndex]] = Signature();
                SaveState();
                _done = true;
                return;
            }
        }

        var listVal = _b.Get(ref _addonsKey);
        if (listVal == null || listVal.IsNull) return;   // l'écran d'import doit être ouvert
        var list = ((Il2CppObjectBase)listVal.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0 || list.Count > 512)
            throw new InvalidOperationException("AddOnsList vide ou hors limites");

        Record found = null;
        foreach (var item in list)
        {
            var o = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
            if (o == null) continue;
            var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)o;
            if (!d.ContainsKey(PFileName) || !d.ContainsKey(PFolder) || !d.ContainsKey(PTitle)) continue;
            var fn = d[PFileName].AsString() ?? "";
            var folder = (d[PFolder].AsString() ?? "").Replace('/', Path.DirectorySeparatorChar);
            var wanted = Path.GetFileNameWithoutExtension(_targetFile);
            if (!string.Equals(Path.GetFileNameWithoutExtension(fn), wanted, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetFileName(fn), _targetFile, StringComparison.OrdinalIgnoreCase)) continue;
            if (folder.IndexOf("schedules", StringComparison.OrdinalIgnoreCase) < 0) continue;
            found = o;
            break;
        }
        if (found == null)
        {
            var sb = new StringBuilder("CATALOGUE count=" + list.Count + "\n");
            foreach (var item in list)
            {
                var o = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
                if (o == null) { sb.Append("(null)\n"); continue; }
                var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)o;
                string Val(uint id) => d.ContainsKey(id) ? (d[id].AsString() ?? "?") : "?";
                sb.Append("fn=").Append(Val(PFileName)).Append(" folder=").Append(Val(PFolder))
                  .Append(" title=").Append(Val(PTitle)).Append('\n');
            }
            Write(sb.ToString());
            throw new InvalidOperationException("Fichier exact absent du catalogue natif");
        }

        var envelope = new DynamicReference();
        var e = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)envelope;
        e[EType] = Num(0);
        var id = TeamFixtures.LastTeamId;
        var team = TeamFixtures.LastTeam ?? TeamFixtures.CaptureManagerTeam(out id);
        if (team == null || string.IsNullOrEmpty(id))
            throw new InvalidOperationException("TeamReference du manager indisponible pour l'import");
        e[ETeam] = TypedValue.Create<TeamReference>(team);
        e[EShortlist] = TypedValue.Create("");
        e[EIndex] = Num(0);
        e[ETacticInfo] = Num(0);
        e[ETacticsSlot] = Num(-1);
        e[ESlot] = Num(-1);
        e[EPlayer] = TypedValue.Null;
        var selectedClone = Clone(TypedValue.Create<Record>(found), 0);
        e[ESelected] = TypedValue.Create<Record>(((Il2CppObjectBase)selectedClone.Get()).TryCast<Record>());

        if (_dispatch)
        {
            var appRef = ((Il2CppObjectBase)_appValue.Get())?.TryCast<InteropReference>();
            if (appRef == null) throw new InvalidOperationException("Référence app introuvable pour l'import");
            if (Phase10Journal.AlreadySent(TeamId(), MondayText(), _targetFile, "IMPORT"))
            {
                LogDedup("IMPORT");
            }
            else
            {
                Send(appRef, 1330932841u, TypedValue.Create<Record>(envelope));
                Phase10Journal.Record(TeamId(), MondayText(), _targetFile, "IMPORT");
                Phase10Refusals.Watch.Sent(_targetFile, Environment.TickCount64);
                Log("IMPORT_ENVOYE");
            }
            _frozen = true;   // programme figé jusqu'à l'assignation de cette semaine
            LastImport[_weeks[_weekIndex]] = Signature();
            SaveState();
        }
        else
        {
            Write("team=" + id + "\nimport=" + Phase10Capture.Dump(TypedValue.Create<Record>(envelope), 0, 0));
        }
        CloseImport("import envoyé");
        _done = true;
    }

    // ── Preuve de l'assignation (même mécanisme que NativeTrainingPrototypeProvider) ──
    private const string WantedSchedule = "17 - Sam - Jeu - Dim";
    private const uint WName = 1851878757u, WFlag = 1682912877u, WEventData = 1702257780u, WScheduleId = 1970170212u;
    private const uint WDate = 1131498817u, WControl = 1832409396u;
    private static bool _assignDone;
    private static string _lastAssignError = "";
    private static int _aAttempts, _aStage;
    private static string _aRoot = "";
    private static CalendarReference _calendarRef;
    private static Bindings.Key _aCategory, _aSchedules, _aControl;
    private static readonly Dictionary<Bindings.Key, Bindings.ValueChangedCallback> KeptA = new();
    private static DateTime _lastSendUtc = DateTime.MinValue;
    private static string _lastSendKey = "";

    // ── Preuve (VII.46) ────────────────────────────────────────────────────────────
    // L'application est un événement ; la preuve est une observation opportuniste.
    // Les deux états sont découplés dans Phase10WeekRecords : un reset de pipeline
    // ne désarme jamais une vérification en cours, et aucun délai en ticks n'est utilisé.

    // Gardé une fois pour toutes : la vérification est demandée à chaque image
    private static readonly Func<CalendarReference> FindCalendar = () => Phase10Verify.Pick(_calendarRef, TeamId());

    private static void VerifyTick()
    {
        if (!GameDate.Date.HasValue) return;
        // v219 : équipe 1 désactivée : ses semaines posées ne sont ni vérifiées ni reposées
        if (!Phase10Rules.TeamEnabled(ColonneSettings.Value("phase10_team1_mode", "matches"))) return;
        Phase10WeekRecords.VerifyTeam(TeamId(), FindCalendar);
        foreach (var rec in Phase10WeekRecords.TakeMismatch(TeamId())) Restamp(rec);
    }

    private static void Restamp(Phase10WeekRecords.Record rec)
    {
        try
        {
            var mon = rec.Monday.ToString("yyyy-MM-dd");
            var file = rec.File;
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | " + mon + " | " + file +
                " | KEEP_REAPPLY tentative=" + rec.Attempts + "\n", Encoding.UTF8);
            Phase10Journal.Forget(TeamId(), mon, file, "IMPORT");
            Phase10Journal.Forget(TeamId(), mon, file, "ASSIGN");
            Phase10Journal.Forget(TeamId(), mon, file, "VERIF_APPLIED");
            Phase10Journal.Forget(TeamId(), mon, file, "VERIF_SIM");
            int w = _weekIndex;
            for (int i = 0; i < 2; i++) if (Mondays[i].Date == rec.Monday.Date) { w = i; break; }
            LastImport[w] = ""; LastAssign[w] = "";
            _done = false; _assignDone = false; _aStage = 0; _stage = 0; _frozen = false;
            if (_weekIndex != w) SelectWeek(w);
            SaveState();
        }
        catch { }
    }

    internal static void TickAssign()
    {
        VerifyTick();
        if (_assignDone || !Configured() || !GameDate.Date.HasValue) return;
        if (string.IsNullOrEmpty(_targetFile)) return;   // conseil périmé : ne rien assigner
        var signature = Signature();
        // VII.51 : un changement confirmé des JOURS DE MATCH (M=) est prioritaire et ne
        // subit pas l'anti-rebond de 15 s. Simple changement de nom -> rien de spécial.
        bool urgent = Phase10WeekRecords.IsUrgentFixture(TeamId(), _targetMonday, _targetMatches);
        // Anti-rebond : jamais deux programmes différents à moins de 15 s d'intervalle
        // (le calendrier oscille pendant une simulation rapide).
        if (_lastSendUtc != DateTime.MinValue && signature != _lastSendKey &&
            (DateTime.UtcNow - _lastSendUtc).TotalSeconds < 15 && !urgent) return;
        if (_dispatch && signature == LastAssign[_weeks[_weekIndex]])
        {
            // Semaine déjà appliquée : passer à la suivante au lieu de rester bloqué.
            if (_dispatch && _weekIndex + 1 < _weeks.Length)
            {
                SelectWeek(_weekIndex + 1);
                _done = false; _assignDone = false; _aStage = 0; _attempts = 0;
            }
            return;
        }
        if (_dispatch && signature != LastImport[_weeks[_weekIndex]])
        {
            // Import pas encore fait pour cette semaine : on attend.
            return;
        }
        // La référence calendrier est construite depuis les bindings globaux :
        // plus besoin d'ouvrir l'écran Entraînement ni de faire une application manuelle.
        if (urgent) Phase10WeekRecords.ConsumeUrgentFixture(TeamId(), _targetMonday, _targetMatches);
        _aAttempts++;
        try { AssignStep(); }
        catch (Exception e)
        {
            var msg = "ERREUR " + e.GetType().Name + " " + e.Message;
            if (msg != _lastAssignError)
            {
                _lastAssignError = msg;
                try { Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_ASSIGN_PROOF.txt"), msg + "\n", Encoding.UTF8); }
                catch { }
            }
        }
    }

    private static Bindings.Key BindA(string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        Bindings.ValueChangedCallback cb = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = _b.Bind(ref span, (Il2CppSystem.Object)(object)_b, cb);
        KeptA[key] = cb;
        return key;
    }

    private static void CreateA(string path, TypedValue value)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        var key = _b.Create(ref span, Bindings.NodeFlags.None);
        if (path == _aRoot && !_hasARoot) { _aRootKey = key; _hasARoot = true; Portees.Ouverture(); }
        _b.Set(ref key, TypedValue.CreateCopyFrom(value), (Bindings.SetFlags)0);
    }

    private static void WriteAssign(string text)
    {
        try { Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_ASSIGN_PROOF.txt"), text + "\n", Encoding.UTF8); }
        catch { }
    }

    private static void AssignStep()
    {
        if (_aStage == 0)
        {
            BindingSubsystem subsystem = default;
            if (!GameSubsystems.TryGet<BindingSubsystem>(out subsystem) || subsystem == null)
                throw new InvalidOperationException("BindingSubsystem indisponible");
            _b = subsystem;
            var mainTeam = TeamFixtures.Teams.Find(t => t.Type == 0) ??
                           (TeamFixtures.Teams.Count > 0 ? TeamFixtures.Teams[0] : null);
            var calendarRef = CalendarRefs.For(mainTeam);
            if (calendarRef == null) return;   // bindings pas encore prêts : on réessaie
            _calendarRef = calendarRef;
            CloseAssign("nouvelle racine");
            _aRoot = "ScoutAssignProof" + Guid.NewGuid().ToString("N");
            CreateA(_aRoot, TypedValue.Create(""));
            CreateA(_aRoot + ".calendar", TypedValue.Create<CalendarReference>(calendarRef));
            CreateA(_aRoot + ".Date", TypedValue.Create<FM.GamePlugin.GameDate>(
                new FM.GamePlugin.GameDate(new Il2CppSystem.DateTime(_targetMonday.Year, _targetMonday.Month, _targetMonday.Day))));
            BindA("game.GameCurrentManager.UniqueId");
            BindA("game.GameCurrentManager");
            _aCategory = BindA(_aRoot + ".calendar.TrainingScheduleCategoryDropdown");
            _aStage = 1;
            WriteAssign("STAGE1 calendar construit sans UI");
            return;
        }
        if (_aStage == 1)
        {
            var rawCategory = _b.Get(ref _aCategory);
            var category = FindCustomCategory(rawCategory);
            if (category == null)
            {
                if (_aAttempts % 300 == 0)
                    WriteAssign("ATTENTE stage1 categorie personnalisee raw=" +
                                (rawCategory == null ? "null" : rawCategory.DataType?.FullName));
                return;
            }
            CreateA(_aRoot + ".TrainingScheduleCategory", category);
            _aSchedules = BindA(_aRoot + ".calendar.TrainingSchedules");
            _aControl = BindA(_aRoot + ".calendar.GeneralTrainingHumanControlled");
            _aStage = 2;
            WriteAssign("STAGE2 category=" + category.AsString());
            return;
        }
        var listVal = _b.Get(ref _aSchedules);
        var controlVal = _b.Get(ref _aControl);
        if (listVal == null || listVal.IsNull || controlVal == null || controlVal.IsNull)
        {
            if (_aAttempts % 300 == 0) WriteAssign("ATTENTE stage2 list=" + (listVal != null && !listVal.IsNull) +
                                                    " control=" + (controlVal != null && !controlVal.IsNull));
            return;
        }
        var list = ((Il2CppObjectBase)listVal.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        if (list == null || list.Count == 0 || list.Count > 4096)
        {
            // La librairie du calendrier reconstruit peut etre vide juste apres un retour
            // en arriere ou une simulation rapide. Au lieu de rester bloque sur la meme
            // etape, on jette la projection et on la reconstruit depuis les bindings globaux.
            if (_aAttempts % 300 == 0)
            {
                WriteAssign("ATTENTE stage2 TrainingSchedules=" +
                            (list == null ? "null" : list.Count.ToString()) + " : reconstruction calendrier");
                try
                {
                    CloseAssign("calendrier reconstruit");
                }
                catch { }
                _calendarRef = null;
            }
            return;
        }

        Record eventData = null;
        string foundName = "";
        foreach (var item in list)
        {
            var row = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
            if (row == null) continue;
            var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)row;
            if (!r.ContainsKey(WName)) continue;
            var name = r[WName].AsString() ?? "";
            var normal = name.Trim().TrimStart('0').Trim();
            // Le jeu supprime les zéros initiaux du nom affiché (04 -> 4).
            var wanted = Path.GetFileNameWithoutExtension(_targetFile).Trim().TrimStart('0').Trim();
            if (!string.Equals(normal, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.ContainsKey(WFlag) && r[WFlag].DataType?.FullName == "System.Boolean" && !r[WFlag].Get<bool>()) continue;
            if (!r.ContainsKey(WEventData)) continue;
            eventData = ((Il2CppObjectBase)r[WEventData].Get())?.TryCast<Record>();
            if (eventData != null) { foundName = name; break; }
        }
        if (eventData != null) Phase10Refusals.Watch.Seen(_targetFile);
        if (eventData == null && Phase10Refusals.Watch.Absent(_targetFile, Environment.TickCount64))
        {
            // Voir Phase10Teams.AssignStage : nom interne différent, on écarte le fichier
            var refused = _targetFile;
            Phase10Refusals.Refuse(refused);
            Log("PROGRAMME_REFUSE " + refused + " : nom interne différent, plus aucun import");
            _targetFile = ""; _assignDone = true; _done = true; _frozen = false;
            CloseAssign("programme refusé");
            return;
        }
        if (eventData == null)
        {
            var dump = new StringBuilder("SCHEDULES count=" + list.Count + "\n");
            foreach (var item in list)
            {
                var row = ((Il2CppObjectBase)item?.Get())?.TryCast<Record>();
                if (row == null) { dump.Append("(null)\n"); continue; }
                var r = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)row;
                string V(uint id) => r.ContainsKey(id) ? (r[id].AsString() ?? "?") : "?";
                dump.Append("name=").Append(V(WName)).Append(" flag=").Append(V(WFlag))
                    .Append(" eventData=").Append(r.ContainsKey(WEventData)).Append('\n');
            }
            WriteAssign(dump.ToString());
            throw new InvalidOperationException("Descripteur de programme introuvable dans TrainingSchedules");
        }

        var control = ((Il2CppObjectBase)controlVal.Get())?.TryCast<Record>();
        if (control == null) throw new InvalidOperationException("GeneralTrainingHumanControlled illisible");

        var wrapper = new DynamicReference();
        var w = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)wrapper;
        w[WDate] = TypedValue.Create<FM.GamePlugin.GameDate>(new FM.GamePlugin.GameDate(
            new Il2CppSystem.DateTime(_targetMonday.Year, _targetMonday.Month, _targetMonday.Day)));
        w[WEventData] = TypedValue.Create<Record>(((Il2CppObjectBase)Clone(TypedValue.Create<Record>(eventData), 0).Get()).TryCast<Record>());
        var ctl = ((Il2CppObjectBase)Clone(TypedValue.Create<Record>(control), 0).Get()).TryCast<Record>();
        var controlState = TrainingControlOverride.Apply(ctl);   // évite la modale de responsabilité
        w[WControl] = TypedValue.Create<Record>(ctl);

        if (_dispatch)
        {
            if (_calendarRef == null) throw new InvalidOperationException("Référence calendrier indisponible");
            // Retour à un programme déjà envoyé cette semaine (match reporté puis rétabli) : le dédoublonnage ne vaut plus
            var previous = Phase10WeekRecords.SentFile(TeamId(), _targetMonday);
            if (previous.Length > 0 && previous != _targetFile)
                Phase10Journal.Forget(TeamId(), MondayText(), _targetFile, "ASSIGN");
            var dedup = Phase10Journal.AlreadySent(TeamId(), MondayText(), _targetFile, "ASSIGN");
            if (!dedup)
            {
                // Si une référence UI réelle a été apprise, l'assignation doit partir vers
                // elle : la référence reconstruite n'est peut-être pas matérialisée pour
                // le jeu, ce qui expliquerait des événements envoyés sans effet visible.
                var target = Phase10Verify.Pick(_calendarRef, TeamId());
                Send(target, 1632595570u, TypedValue.Create<Record>(wrapper));
                Phase10Journal.Record(TeamId(), MondayText(), _targetFile, "ASSIGN");
                Log("SOURCE " + Phase10Verify.LastSource + " | " + controlState);
            }
            else LogDedup("ASSIGN");
            _lastSendUtc = DateTime.UtcNow; _lastSendKey = Signature();
            LastAssign[_weeks[_weekIndex]] = Signature();
            SaveState();
            if (!dedup)
            {
                Log("ASSIGNATION_ENVOYEE");
                Log("RAPPEL_SAUVEGARDE (le programme ne persiste que si tu sauves dans FM)");
            }
            // Enregistrement TERMINAL de l'envoi : la preuve est désormais une sonde
            // indépendante (Phase10WeekRecords), pas une étape du pipeline.
            Phase10WeekRecords.MarkSent(TeamId(), _targetMonday, _targetFile, _targetMatches);
            CloseAssign("assignation envoyée");
            // Semaine suivante : reprendre la chaîne import -> assignation.
            if (_dispatch && _weekIndex + 1 < _weeks.Length)
            {
                _frozen = false;
                SelectWeek(_weekIndex + 1);
                _frozen = true;   // figer la semaine suivante avant tout rafraîchissement du conseil
                _done = false; _assignDone = false; _aStage = 0;
                _attempts = 0; _lastError = ""; _lastAssignError = "";
                return;
            }
            _frozen = false;
        }
        else
        {
            WriteAssign("name=" + foundName + "\nassign=" + Phase10Capture.Dump(TypedValue.Create<Record>(wrapper), 0, 0));
        }
        _assignDone = true;
    }

    // Catégorie « Programmes personnalisés » : type 7 dans l'arbre du dropdown natif.
    private const uint CChild = 1383036740u, CId = 1903577654u, CType = 1886680684u, CNext = 876950356u;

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
        if (list != null)
        {
            foreach (var item in list) FindCategory(item, found, depth + 1);
            return;
        }
        var rec = ((Il2CppObjectBase)raw.Get())?.TryCast<Record>();
        if (rec == null) return;
        var d = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)rec;
        var inner = rec;
        if (d.ContainsKey(CChild))
            inner = ((Il2CppObjectBase)d[CChild].Get())?.TryCast<Record>() ?? rec;
        var di = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)inner;
        if (di.ContainsKey(CType) && di.ContainsKey(CId) && di[CType].AsString() == "7")
            found.Add(Clone(TypedValue.Create<Record>(inner), 0));
        if (d.ContainsKey(CNext)) FindCategory(d[CNext], found, depth + 1);
    }

    private static TypedValue Num(int value) => TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(value));

    private static TypedValue Clone(TypedValue value, int depth)
    {
        if (depth > 10) throw new InvalidOperationException("Profondeur de clone dépassée");
        if (!value.IsNull)
        {
            var o = ((Il2CppObjectBase)value.Get())?.TryCast<Record>();
            if (o != null)
            {
                var src = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)o;
                var isDynamic = ((Il2CppObjectBase)value.Get()).TryCast<DynamicReference>() != null;
                var dst = isDynamic ? (Record)(object)new DynamicReference() : new Record();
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
}
