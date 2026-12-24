// Phase 10 — conseiller hebdomadaire LECTURE SEULE.
// Lit les dates des matchs via les nœuds déjà suivis par TrainingProbe, calcule les
// semaines S+0 / S+1 et choisit le programme du pack « Toutes séances ».
// Aucune écriture dans FM, aucun clic, aucun callback interdit, aucune I/O dans un hook.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using FM.GamePlugin;
using FM.UI;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Core;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class Phase10PackPath
{
    // v245 : le dossier que le jeu utilise vraiment (Documents, ou son repli si Windows bloque Documents)
    internal static string DirectoryPath => DossierJeu.Programmes;
}

internal static class TrainingAdvisor
{
    private const int MaxWeeks = 160;
    private static string Pack => Phase10PackPath.DirectoryPath;
    private static readonly Dictionary<string, string> Index = new();
    private static readonly SortedSet<string> FixtureDates = new();
    private static DateTime _gameDate = DateTime.MinValue;
    private static DateTime _loggedAnchor = DateTime.MinValue;
    private static bool _anchorLogged;
    private static string _lastFixtureDump = "";
    private static bool _enabled, _enabledLoaded;
    private static string _indexStyle;   // préfixe du style indexé ; null : pas encore indexé
    private static int _indexRefused = -1;   // version de la liste des programmes refusés à l'indexation
    private static int _frames;
    private static int _enabledVersion = int.MinValue;

    private static bool Enabled
    {
        get
        {
            if (!_enabledLoaded || _enabledVersion != ColonneSettings.Version) ReloadConfig();   // v254 : aussi au changement de carrière
            return _enabled;
        }
    }

    internal static void ReloadConfig()
    {
        _enabledLoaded = true;
        _enabledVersion = ColonneSettings.Version;
        _enabled = ColonneSettings.Flag("phase10_advisory");
    }

    private static void LoadIndex()
    {
        // v238 : le style est relu à chaque appel, un changement dans la fenêtre refait l'index
        Phase10Refusals.EnsureLoaded();
        var prefix = Phase10Rules.StylePrefix(ColonneSettings.Value("phase10_style", ""));
        // v238d : un programme refusé depuis le dernier index oblige à le refaire
        if (prefix == _indexStyle && _indexRefused == Phase10Rules.RefusedVersion) return;
        _indexStyle = prefix;
        _indexRefused = Phase10Rules.RefusedVersion;
        Index.Clear();
        if (!Directory.Exists(Pack))
        {
            Plugin.L.LogWarning("TRAINING_PACK_DIR_NOT_FOUND " + Pack);
            return;
        }
        try
        {
            foreach (var path in Directory.GetFiles(Pack, "*.fmf"))
                Phase10Rules.AddToIndex(Index, path, prefix);
        }
        catch (IOException e) { Plugin.L.LogWarning("TRAINING_PACK_READ_FAILED " + e.Message); }
        catch (UnauthorizedAccessException e) { Plugin.L.LogWarning("TRAINING_PACK_READ_FAILED " + e.Message); }
    }

    // Programme exact pour des jours de match, y compris quand il y en a 3 ou plus.
    // FULL REST reste le repli quand aucune clé ne correspond dans le pack.
    private static string ExactFile(string last, List<string> matches)
    {
        var days = new List<string>(matches);
        days.Sort(StringComparer.Ordinal);
        var key = last + "|" + string.Join(",", days);
        return Index.TryGetValue(key, out var file) ? file : "";
    }

    // Décode un GameDate Data1 (année << 17 | jour de l'année << 8), sans dépendre de la langue.
    private static DateTime? Decode(long code)
    {
        int year = (int)(code >> 17);
        int doy = (int)((code >> 8) & 0x1FF);
        if (year < 1900 || year > 2200 || doy < 1 || doy > 366) return null;
        try { return new DateTime(year, 1, 1).AddDays(doy - 1); }
        catch { return null; }
    }

    private static string DayFr(DayOfWeek d)
    {
        switch (d)
        {
            case DayOfWeek.Monday: return "Lun";
            case DayOfWeek.Tuesday: return "Mar";
            case DayOfWeek.Wednesday: return "Mer";
            case DayOfWeek.Thursday: return "Jeu";
            case DayOfWeek.Friday: return "Ven";
            case DayOfWeek.Saturday: return "Sam";
            default: return "Dim";
        }
    }

    // Lundi de la semaine ISO (dimanche = -6, pas +1).
    private static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    // Vérifie qu'un match appartient bien à l'équipe du manager (HomeTeam / AwayTeam).
    private static bool IsOurFixture(BindingSubsystem bindings, DateObs obs)
    {
        if (obs.ParentKey == 0) return true;   // pas de parent : on ne peut pas exclure
        var key = new Bindings.Key(obs.ParentKey);
        if (!bindings.TryGetNode(ref key, out var fixture) || fixture == null) return true;
        var child = fixture.FirstChild;
        for (int guard = 0; guard < 40 && child != null; guard++, child = child.NextSibling)
        {
            var n = (child.Name ?? "").ToLowerInvariant();
            if (!n.Contains("team")) continue;
            var v = child.Value;
            if (v == null) continue;
            string text = "";
            try { text = v.AsString() ?? ""; } catch { }
            var needle = TrainingProbe.TeamUniqueId.ToString(CultureInfo.InvariantCulture);
            var m = System.Text.RegularExpressions.Regex.Match(text, @"\b" + needle + @"\b");
            if (m.Success) return true;
            // La valeur peut être une référence : chercher l'identifiant dans ses enfants.
            var sub = child.FirstChild;
            for (int g = 0; g < 12 && sub != null; g++, sub = sub.NextSibling)
            {
                var subName = (sub.Name ?? "").ToLowerInvariant();
                if (!subName.Contains("id") && !subName.Contains("team")) continue;
                var sv = sub.Value;
                if (sv == null) continue;
                string st = "";
                try { st = sv.AsString() ?? ""; } catch { }
                if (System.Text.RegularExpressions.Regex.IsMatch(st, @"\b" + needle + @"\b")) return true;
            }
        }
        return false;
    }

    // Mode manuel : on saisit les jours dans PHASE10_MATCHES.txt (ligne = S+0|L|M1,M2).
    // Aucune lecture du calendrier, aucune écriture dans FM. Le programme est choisi automatiquement.
    private static bool ManualMode() => ColonneSettings.Flag("phase10_manual");

    private static void TickManual()
    {
        var path = Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_MATCHES.txt");
        if (!File.Exists(path)) return;
        LoadIndex();
        var sb = new StringBuilder();
        sb.Append("PHASE10_WEEKLY_ADVICE MANUAL ").Append(DateTime.UtcNow.ToString("o")).Append('\n');
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var p = line.Split('|');
            if (p.Length < 3) continue;
            string last = p[1].Trim();
            var matches = new List<string>();
            foreach (var m in p[2].Split(',')) { var x = m.Trim(); if (x.Length > 0) matches.Add(x); }
            matches.Sort(StringComparer.Ordinal);
            if (matches.Count >= 3)
            {
                var exact3 = ExactFile(last, matches);
                sb.Append(p[0]).Append(" | L=").Append(last).Append(" | M=").Append(string.Join(",", matches))
                  .Append(string.IsNullOrEmpty(exact3)
                      ? " | FULL REST.fmf | repos complet\n"
                      : " | " + exact3 + " | correspondance directe (3 matchs)\n");
                continue;
            }
            var key = last + "|" + string.Join(",", matches);
            if (Index.TryGetValue(key, out var file))
                sb.Append(p[0]).Append(" | L=").Append(last).Append(" | M=").Append(string.Join(",", matches))
                  .Append(" | ").Append(file).Append(" | correspondance directe\n");
            else
                sb.Append(p[0]).Append(" | L=").Append(last).Append(" | M=").Append(string.Join(",", matches))
                  .Append(" | STOP | aucun fichier pour la cle\n");
        }
        try { WriteAdvice(sb.ToString()); }
        catch { }
    }

    private static TeamFixtures _teamReader;
    private static int _readerVersion;
    private static DateTime _adviceDate = DateTime.MinValue;
    private static int _adviceSessionVersion;
    private static DateTime _staleDate = DateTime.MinValue;
    // v254b : premier match officiel de la saison de l'équipe 1 (le plus ancien match non amical de la liste ; MinValue :
    // pas encore lu). Il cale la prépa automatique (Phase10Rules.PrepaWeek). FirstOfficialState : « lu », « aucun » (que des
    // amicaux), « illisible » (un match sans compétition lisible), « » (liste pas encore lue).
    internal static DateTime FirstOfficial = DateTime.MinValue;
    internal static string FirstOfficialState = "";

    internal static void ReadFirstOfficial(System.Collections.Generic.IReadOnlyList<TeamFixtures.FixtureRow> rows)
    {
        var first = DateTime.MinValue;
        string state = "lu";
        foreach (var r in rows)
        {
            if (!r.Friendly.HasValue) { state = "illisible"; first = DateTime.MinValue; break; }
            if (!r.Friendly.Value && (first == DateTime.MinValue || r.Date < first)) first = r.Date.Date;
        }
        if (state == "lu" && first == DateTime.MinValue) state = "aucun";
        if (first != FirstOfficial || state != FirstOfficialState)
            Plugin.L.LogMessage("PREPA premier match officiel : " + (first == DateTime.MinValue ? state : first.ToString("yyyy-MM-dd")));
        FirstOfficial = first; FirstOfficialState = state;
    }
    private static int _staleCount;
    private static int _staleFrame = -1;
    private static DateTime _lastDay = DateTime.MinValue;

    private static bool TeamAutoMode() => ColonneSettings.Flag("phase10_teamauto");

    // Mode auto réel : projection TeamReference + team.FixtureList (mécanisme SMT, lecture seule).
    private static bool _probeAfterDateTick;
    private static string _lastReadError = "";

    // P2 : lecture des jours de match via TrainingCalendar / TrainingScheduleWeek,
    // indépendamment du lecteur d'équipe P1. Aucune écriture dans le jeu.
    private static string P2Probe(DateTime monday)
    {
        try
        {
            var r = Phase10Capture.UiCalendarTarget ?? Phase10Capture.CalendarTarget;
            if (r == null) return "no-ref";
            var cal = r.TryCast<CalendarReference>();
            if (cal == null) return "no-calendar";
            var acc = Phase10Verify.ReadQuick(cal, monday);
            return "src=" + Phase10Verify.LastSource +
                   " days=" + acc.DaysRead + " datesOk=" + acc.DatesOk +
                   " matchIdx=" + string.Join(",", acc.MatchIdx) +
                   " codes=" + string.Join(",", acc.Codes);
        }
        catch (System.Exception ex) { return "err=" + ex.GetType().Name + ":" + ex.Message; }
    }

    // P2_FRESH : chaîne LITTÉRALE du conseil (TickTeamAuto), en observation seule.
    // CalendarRefs.For(mainTeam) -> MatchDays(cal, lundi, out observable), aucun SendEvent.
    // Attention : MatchDays peut créer un sous-arbre ScoutMatchDays* en repli si la
    // lecture en place n'expose pas les 7 jours ; c'est documenté, pas une écriture de save.
    private static string P2FreshProbe(DateTime monday)
    {
        try
        {
            var mainTeam = TeamFixtures.Teams.Find(t => t.Type == 0);
            if (mainTeam == null) return "no-team";
            var cal = CalendarRefs.For(mainTeam);
            if (cal == null) return "no-calendar For";
            long ptr = 0;
            try { ptr = ((Il2CppObjectBase)cal).Pointer.ToInt64(); } catch { }
            var d0 = Phase10Verify.MatchDays(cal, monday, out bool obs0);
            var src0 = Phase10Verify.LastSource;
            var d1 = Phase10Verify.MatchDays(cal, monday.AddDays(7), out bool obs1);
            var w24 = new StringBuilder();
            foreach (var d in d0) { if (w24.Length > 0) w24.Append(','); w24.Append(d.ToString("yyyy-MM-dd")); }
            var w31 = new StringBuilder();
            foreach (var d in d1) { if (w31.Length > 0) w31.Append(','); w31.Append(d.ToString("yyyy-MM-dd")); }
            return "src=" + src0 + " ptr=0x" + ptr.ToString("X") +
                   " obs0=" + obs0 + " obs1=" + obs1 +
                   " w24=" + w24 + " w31=" + w31;
        }
        catch (System.Exception ex) { return "err=" + ex.GetType().Name + ":" + ex.Message; }
    }

    private static void LogCalendarProbe(string label)
    {
        try
        {
            if (!GameDate.Date.HasValue) return;
            var monday0 = Monday(GameDate.Date.Value.Date);
            var sb = new StringBuilder(DateTime.UtcNow.ToString("o"))
                .Append(" | ").Append(label)
                .Append(" purge=").Append(Phase10Capture.DatePurgeEnabled ? "on" : "off")
                .Append(" ms=").Append(Environment.TickCount64)
                .Append(" thread=").Append(Thread.CurrentThread.ManagedThreadId)
                .Append(" cached_w24=").Append(P2Probe(monday0))
                .Append(" cached_w31=").Append(P2Probe(monday0.AddDays(7)))
                .Append(" fresh_w24=").Append(P2FreshProbe(monday0))
                .Append(" fresh_w31=").Append(P2FreshProbe(monday0.AddDays(7)))
                .Append('\n');
            Phase10Capture.EnqueueApply(sb.ToString());
        }
        catch { }
    }

    // Sonde de lecture réutilisable : même format pour l'avant-purge et l'après-purge.
    private static void LogFixtureProbe(string label, System.Collections.Generic.IReadOnlyList<TeamFixtures.FixtureRow> rows)
    {
        try
        {
            var sb = new StringBuilder(DateTime.UtcNow.ToString("o"))
                .Append(" | ").Append(label)
                .Append(" thread=").Append(Thread.CurrentThread.ManagedThreadId)
                .Append(" source=").Append(Phase10Verify.LastSource)
                .Append(" gameDate=").Append(GameDate.Date.HasValue
                    ? GameDate.Date.Value.ToString("yyyy-MM-dd") : "?")
                .Append(" rows=").Append(rows == null ? 0 : rows.Count)
                .Append(" error=").Append(rows == null && !string.IsNullOrEmpty(TeamFixtures.LastFail)
                    ? TeamFixtures.LastFail
                    : (string.IsNullOrEmpty(_lastReadError) ? "-" : _lastReadError))
                .Append(" matches=");
            if (rows != null && GameDate.Date.HasValue)
            {
                var today = GameDate.Date.Value.Date;
                var seen = new SortedSet<string>();
                foreach (var r in rows)
                    if (r.Date >= today && r.Date <= today.AddDays(14))
                        seen.Add(r.Date.ToString("yyyy-MM-dd"));
                sb.Append(string.Join(",", seen));
            }
            Phase10Capture.EnqueueApply(sb.Append('\n').ToString());
        }
        catch { }
    }

    private static string _lastSources = "";
    private static readonly Phase10Rules.CalendarMemory _calendarMemory = new();
    private static readonly Phase10Rules.CalendarPass _calendarPass = new();
    private static readonly Phase10Rules.LoadWatch _loads = new();
    private static long _nextLoadCheck;

    // Matchs vus par chaque source, journalisés à chaque changement : c'est ce qui dira, après une
    // simulation rapide, laquelle a vu un report et à quelle date de jeu
    private static void LogSources(DateTime today, DateTime monday, List<DateTime> calendar, List<DateTime> listed,
                                   bool read0, bool read1)
    {
        try
        {
            var sb = new StringBuilder();
            for (int w = 0; w < 2; w++)
            {
                var start = monday.AddDays(7 * w);
                sb.Append(" | ").Append(start.ToString("yyyy-MM-dd"))
                  .Append(" calendrier=").Append(Phase10Rules.WeekDays(calendar, start))
                  .Append(" lu=").Append((w == 0 ? read0 : read1) ? "oui" : "non")
                  .Append(" liste=").Append(Phase10Rules.WeekDays(listed, start));
            }
            if (sb.ToString() == _lastSources) return;
            _lastSources = sb.ToString();
            Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o") + " | SOURCES equipe=1 jeu " + today.ToString("yyyy-MM-dd") +
                _lastSources + "\n", Encoding.UTF8);
        }
        catch { }
    }

    // v224 : blocages relevés le 04/12 au soir dans « dont conseil » (jusqu'à 12,9 s) : au-delà d'une
    // demi-seconde, le journal dit où le temps est passé et si le fil calculait ou attendait
    private static readonly SlowTrace _trace = new();
    private static int _slow;
    private const int SlowAdviceMs = 250;

    // v226 : conseil et décision écrits hors du fil du jeu (il attendait jusqu'à 12,9 s dans ces écritures), et
    // toujours seulement quand ils changent
    private static readonly BackgroundFiles _files = new();

    private static string AdvicePath => Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_WEEKLY_ADVICE.txt");

    private static void WriteAdvice(string text) => _files.Post(AdvicePath, text, AutoRules.AdviceKey(text));

    // Le conseil de cette session, même pas encore sur le disque ; null : aucun
    internal static BackgroundFiles.Posted LatestAdvice => _files.Latest(AdvicePath);

    private static bool TickTeamAuto(int frame)
    {
        _trace.Start();
        try { return RunTeamAuto(frame); }
        finally
        {
            if (_trace.Stop() >= SlowAdviceMs && _slow++ < 20)
                Plugin.L.LogWarning("CONSEIL lent : " + _trace.Report());
        }
    }

    private static bool RunTeamAuto(int frame)
    {
        try
        {
            // Signal natif de report de match (inbox, 13/08 pour la semaine du 24/08) :
            // on jette les références calendrier et les lecteurs AVANT la décision,
            // pour que la semaine cible soit évaluée sur une FixtureList à jour.
            // Aucune correction rétroactive : les semaines déjà VERIFIEE ne sont pas touchées.
            if (Phase10Capture.ConsumeFixtureSignal())
            {
                Plugin.L.LogInfo("SCOUT_FX signal de report reçu : invalidation calendrier + fixtures");
                try
                {
                    Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        DateTime.UtcNow.ToString("o") + " | FIXTURE_SIGNAL invalidation lecteurs\n", Encoding.UTF8);
                }
                catch { }
                Phase10Capture.ResetCalendarRefs();
                TeamFixtures.ResetAll();
                Phase10Teams.RefreshReaders();
                _teamReader?.Dispose(); _teamReader = null;
                return false;
            }
            // Un jour de jeu vient de s'écouler : EventFmxDateChange est émis par le
            // cœur du jeu sur EventFromPlugin (mesuré : 1 par jour simulé, même en
            // simulation rapide). Le callback lève un drapeau daté ; la purge est faite
            // ici, sur le fil principal, avant toute lecture. Même jeu de reset que
            // celui qui avait réussi le 13/08 : refs calendrier + FixtureList + B/U19.
            bool dateTick = Phase10Capture.ConsumeDateTick();
            bool purged = dateTick && Phase10Capture.DatePurgeEnabled;
            if (purged)
            {
                // Lecture AVANT purge : sépare « lecteur jamais peuplé » de « trop tôt
                // après la purge ». Même format que la lecture post-purge.
                System.Collections.Generic.IReadOnlyList<TeamFixtures.FixtureRow> beforePurge = null;
                if (_teamReader != null)
                {
                    try { beforePurge = _teamReader.TryRead(frame); }
                    catch (System.Exception ex) { _lastReadError = ex.GetType().Name + ": " + ex.Message; }
                }
                LogFixtureProbe("PRE_PURGE_READ", beforePurge);
                LogCalendarProbe("P2_PRE_PURGE");
                Phase10Capture.ResetCalendarRefs();
                TeamFixtures.ResetAll();
                Phase10Teams.RefreshReaders();
                if (_teamReader != null)
                {
                    try { _teamReader.Dispose(); } catch { }
                    _teamReader = null;
                }
            }
            // N2b : la sonde P1/P2 doit tourner CHAQUE jour de jeu, purge ou non.
            // Sans purge, c'est le seul moyen d'observer la chaîne de décision.
            if (dateTick) _probeAfterDateTick = true;
            if (dateTick)
            {
                try
                {
                    var at = Phase10Capture.DateTickAt;
                    var tickSb = new StringBuilder(DateTime.UtcNow.ToString("o"))
                        .Append(" | DATE_TICK_REFRESH")
                        .Append(" purge=").Append(purged ? "on" : "off")
                        .Append(" ms=").Append(Environment.TickCount64)
                        .Append(" thread=").Append(Thread.CurrentThread.ManagedThreadId)
                        .Append(" received=").Append(at.ToString("o"))
                        .Append(" gameDate=").Append(GameDate.Date.HasValue
                            ? GameDate.Date.Value.ToString("yyyy-MM-dd") : "?")
                        .Append('\n');
                    Phase10Capture.EnqueueApply(tickSb.ToString());
                }
                catch { }
                _trace.Step("jour");
            }
            if (_teamReader != null && _readerVersion != TeamFixtures.SessionVersion)
            {
                _teamReader.Dispose(); _teamReader = null;
            }
            if (_teamReader == null)
            {
                _readerVersion = TeamFixtures.SessionVersion;
                var team = TeamFixtures.CaptureManagerTeam(out var id);
                _trace.Step("équipe");
                if (team == null || string.IsNullOrEmpty(id))
                {
                    WriteAdvice("PHASE10_WEEKLY_ADVICE STOP | equipe du manager introuvable\n");
                    _trace.Step("arrêt");
                    return false;
                }
                _teamReader = new TeamFixtures(team, id);
                _trace.Step("lecteur");
                return false;
            }
            System.Collections.Generic.IReadOnlyList<TeamFixtures.FixtureRow> rows = null;
            try { rows = _teamReader.TryRead(frame); }
            catch (System.Exception ex)
            {
                _lastReadError = ex.GetType().Name + ": " + ex.Message;
                Plugin.L.LogWarning("SCOUT_FX EXCEPTION " + ex.GetType().Name + " " + ex.Message);
                _teamReader.Dispose(); _teamReader = null;
                return false;
            }
            // Résultat de la lecture post-purge : quels jours de match sont visibles
            // dans les 14 jours qui suivent la date de jeu. C'est cette colonne qui
            // donne le premier jour où « Dim 30/08 » apparaît.
            if (_probeAfterDateTick)
            {
                _probeAfterDateTick = false;
                LogFixtureProbe(purged ? "DATE_TICK_READ" : "DAILY_READ", rows);
                // Sonde de mise au point : six parcours de l'arbre par jour de jeu, sans effet sur les
                // décisions. Seulement avec le mode de diagnostic (phase10_date_purge=1)
                if (Phase10Capture.DatePurgeEnabled) LogCalendarProbe(purged ? "P2_POST_PURGE" : "P2_DAILY");
            }
            _trace.Step("matchs");
            if (rows == null || rows.Count == 0) return false;
            // Changement de partie dans la même session : le lecteur peut garder la
            // liste de l'ancienne saison (1er match à des mois de distance). On force
            // une re-capture native (jusqu'à 3 fois par date), sans clic ni écriture.
            if (GameDate.Date.HasValue)
            {
                var gameDay = GameDate.Date.Value.Date;
                if (gameDay != _staleDate) { _staleDate = gameDay; _staleCount = 0; _staleFrame = -1; }
                var first = rows[0].Date;
                foreach (var r in rows) if (r.Date < first) first = r.Date;
                // Jusqu'à 3 tentatives espacées : si les bindings ne sont pas encore
                // à jour au premier reset, on réessaie au lieu de rester périmé.
                if (_staleCount < 3 && (_staleFrame < 0 || _frames - _staleFrame > 300) &&
                    (first - gameDay).TotalDays > 30)
                {
                    _staleCount++;
                    _staleFrame = _frames;
                    Plugin.L.LogWarning("SCOUT_FX lecteur périmé (1er match=" +
                        first.ToString("yyyy-MM-dd") + ", jeu=" + GameDate.Date.Value.ToString("yyyy-MM-dd") +
                        ") : reset");
                    try { Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_STALE_RESET.txt"),
                        "gameDate=" + GameDate.Date.Value.ToString("yyyy-MM-dd") +
                        " firstFixture=" + first.ToString("yyyy-MM-dd") +
                        " oldCount=" + rows.Count + "\n", Encoding.UTF8); } catch { }
                    TeamFixtures.ResetAll();
                    Phase10Teams.RefreshReaders();
                    _teamReader.Dispose(); _teamReader = null;
                    return false;
                }
            }
            ReadFirstOfficial(rows);   // v254b : prépa automatique
            LoadIndex();
            if (Index.Count == 0)
            {
                Plugin.L.LogWarning("SCOUT_FX pack introuvable : " + Pack);
                return false;
            }
            var sb = new StringBuilder();
            // Semaine courante = celle de la date du jeu. GameDate (Auto.cs) lit déjà
            // « CurrentGameDate » via les canaux interop du jeu — aucune nouvelle sonde.
            DateTime? today = GameDate.Date;
            var anchor = today ?? _teamReader.GameDate ?? rows[0].Date;
            if (!_anchorLogged || _loggedAnchor != anchor)
            {
                _anchorLogged = true; _loggedAnchor = anchor;
                Plugin.L.LogInfo("SCOUT_FX today=" + anchor.ToString("yyyy-MM-dd") +
                                 " source=" + (today.HasValue ? "GameDate" : "repli"));
            }
            var monday = Monday(anchor);
            var maxDate = rows[0].Date;
            foreach (var r in rows)
                if (r.Date > maxDate) maxDate = r.Date;
            // L'en-tete porte la date du jeu : l'applicateur refuse un conseil d'une autre date.
            // Il porte aussi la couverture du lecteur, pour tracer les listes tronquees.
            sb.Append("PHASE10_WEEKLY_ADVICE TEAM ")
              .Append(DateTime.UtcNow.ToString("o"))
              .Append(" gameDate=").Append(anchor.ToString("yyyy-MM-dd"))
              .Append(" fixtures=").Append(rows.Count)
              .Append(" maxFixture=").Append(maxDate.ToString("yyyy-MM-dd"))
              .Append('\n');
            // Journal de contrôle : dates des matchs de NOTRE équipe (lecture seule).
            try
            {
                var dump = new StringBuilder();
                foreach (var r in rows)
                    dump.Append(r.Date.ToString("yyyy-MM-dd")).Append(' ').Append(DayFr(r.Date.DayOfWeek)).Append('\n');
                var text = dump.ToString();
                if (text != _lastFixtureDump)
                {
                    _lastFixtureDump = text;
                    Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_FIXTURES.txt"),
                        text, Encoding.UTF8);
                }
            }
            catch { }
            // Source alternative SMT : matchs affichés dans le calendrier d'entraînement
            // (amicaux, reports) absents de team.FixtureList — ex. mercredi 16 et dimanche 13.
            var allDates = new List<DateTime>();
            foreach (var r in rows) allDates.Add(r.Date.Date);
            var listed = new List<DateTime>(allDates);
            bool cal0 = false, cal1 = false;
            var calDates = new List<DateTime>();
            try
            {
                var mainTeam = TeamFixtures.Teams.Find(t => t.Type == 0);
                var cal = mainTeam == null ? null : CalendarRefs.For(mainTeam);
                _trace.Step("référence");
                if (cal != null)
                {
                    // v233 : les semaines sont d'abord lues, sur plusieurs images au besoin, puis appliquées d'un coup
                    _calendarPass.Open(anchor.ToString("yyyyMMdd") + "|" + CalendarRefs.SessionId() + "|" + TeamFixtures.SessionVersion +
                                       "|" + string.Join(",", listed.ConvertAll(d => d.ToString("MMdd"))), Environment.TickCount64);
                    for (int w = -1; w < 2; w++)
                    {
                        var start = monday.AddDays(7 * w);
                        if (_calendarPass.TryGet(start, out _, out _)) continue;
                        if (!_calendarPass.MayRead(UnityEngine.Time.frameCount)) return false;
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        var read = Phase10Verify.MatchDaysKept(cal, start, Phase10Rules.WeekDays(listed, start), out bool seen);
                        _calendarPass.Read(start, read, seen, UnityEngine.Time.frameCount, clock.ElapsedMilliseconds);
                        _trace.Step("semaine" + (w < 0 ? "-1" : "+" + w));
                    }
                    for (int w = -1; w < 2; w++)
                    {
                        var start = monday.AddDays(7 * w);
                        if (!_calendarPass.TryGet(start, out var read, out var seen)) continue;
                        read = _calendarMemory.Week(start, read, ref seen, Phase10Rules.WeekDays(listed, start));
                        calDates.AddRange(read);
                        // Semaine relue en entier : le calendrier fait foi (match reporté)
                        Phase10Rules.ApplyCalendar(allDates, read, start, seen);
                        if (w == 0) cal0 = seen;
                        if (w == 1) cal1 = seen;
                    }
                }
                _calendarPass.Close();
            }
            catch { _calendarPass.Close(); }

            _trace.Step("calendrier");
            LogSources(anchor, monday, calDates, listed, cal0, cal1);
            _trace.Step("sources");

            for (int w = 0; w < 2; w++)
            {
                var start = monday.AddDays(7 * w);
                var days = new SortedSet<int>();
                foreach (var date in allDates)
                    if (date >= start && date < start.AddDays(7))
                        days.Add(((int)date.DayOfWeek + 6) % 7);
                var matches = new List<string>();
                foreach (var d in days) matches.Add(DayFr((DayOfWeek)((d + 1) % 7)));
                // Règle retenue : pas de match = Sam-Sam.
                // Dernier match de la semaine précédente, sinon Sam par défaut.
                string last = "";
                var lastDate = DateTime.MinValue;
                foreach (var date in allDates)
                    if (date >= start.AddDays(-7) && date < start && date > lastDate)
                    { lastDate = date; last = DayFr(date.DayOfWeek); }
                // Règle retenue : pas de match la semaine précédente (début de partie,
                // trêve) => L=Sam. Ce repli porte sur L UNIQUEMENT, jamais sur M :
                // l'ancienne injection de "Sam" dans M masquait les listes tronquées.
                if (string.IsNullOrEmpty(last)) last = "Sam";
                // La liste native peut etre tronquee juste apres un chargement ou une
                // simulation. Sans calendrier lu, elle seule décide : si elle ne va pas jusqu'à
                // la semaine visée, l'absence de match n'est pas une information fiable.
                bool observable = w == 0 ? cal0 : cal1;
                if (!observable && !Phase10Rules.Covers(listed, start))
                {
                    sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                      .Append(string.Join(",", matches)).Append(" | STOP | couverture insuffisante max=")
                      .Append(maxDate.ToString("yyyy-MM-dd")).Append(" | ")
                      .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                    continue;
                }
                // Le calendrier n'est lisible que par moments : la pose n'attend plus l'écran
                // Entraînement. Le conseil est recalculé en continu et corrigé dès qu'il est lu.
                var source = observable ? "" : " (liste des matchs seule, calendrier non lu)";
                // Règle retenue (06/12) : semaine sans match = comme un match le samedi, après le
                // dernier match joué. Appliquée UNIQUEMENT après la garde de couverture : l'ancienne
                // injection de "Sam" AVANT cette garde transformait une liste tronquée en semaine vide.
                if (matches.Count == 0)
                {
                    if (string.IsNullOrEmpty(last))
                    {
                        sb.Append("S+").Append(w).Append(" | L= | M= | STOP | donnees insuffisantes | ")
                          .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                        continue;
                    }
                    var rest = Phase10Rules.Resolve(Index, last, matches, out var restWhy, _indexStyle ?? "");
                    sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=Sam")
                      .Append(" | ").Append(rest)
                      .Append(" | ").Append(restWhy).Append(source).Append(" | ")
                      .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                    continue;
                }
                if (string.IsNullOrEmpty(last))
                {
                    sb.Append("S+").Append(w).Append(" | L= | M=").Append(string.Join(",", matches))
                      .Append(" | STOP | donnees insuffisantes | ")
                      .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                    continue;
                }
                var qual = w == 0 ? "ferme" : "provisoire";
                if (matches.Count == 0 || string.IsNullOrEmpty(last))
                { sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                        .Append(string.Join(",", matches)).Append(" | STOP | donnees insuffisantes | ")
                        .Append(qual).Append('\n'); continue; }
                // Le pack indexe les matchs par ordre alphabétique (ex. "Dim,Jeu"),
                // tandis que l'affichage reste chronologique ("Jeu,Dim") — normaliser pour la clé.
                var file = Phase10Rules.Resolve(Index, last, matches, out var why, _indexStyle ?? "");
                if (file.Length > 0)
                    sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                      .Append(string.Join(",", matches)).Append(" | ").Append(file)
                      .Append(" | ").Append(why).Append(source).Append(" | ").Append(qual).Append('\n');
                else
                {
                    if (_frames <= 6) Plugin.L.LogWarning("SCOUT_FX " + why);
                    sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                      .Append(string.Join(",", matches)).Append(" | STOP | aucun fichier pour la cle | ")
                      .Append(qual).Append('\n');
                }
            }
            _trace.Step("calcul");
            WriteAdvice(sb.ToString());
            _trace.Step("conseil");
            try
            {
                var decision = "gameDate=" + anchor.ToString("yyyy-MM-dd") + "\n" +
                    "S+0 " + sb.ToString().Split('\n')[1] + "\n" +
                    "S+1 " + sb.ToString().Split('\n')[2] + "\n";
                _files.Post(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_DECISION.txt"), decision, decision);
            }
            catch { }
            _trace.Step("décision");
            return true;
        }
        catch { return false; }
    }

    // Appelé depuis ExplorerBehaviour.Update (hors hook). TrainProbe expose les nœuds lus.
    internal static void Tick()
    {
        for (var said = _files.TakeMessage(); said != null; said = _files.TakeMessage()) Plugin.L.LogWarning("CONSEIL : " + said);
        for (var said = Journal.TakeMessage(); said != null; said = Journal.TakeMessage()) Plugin.L.LogWarning("JOURNAL : " + said);
        TeamFixtures.CaptureAllTeams(); // 3 équipes : principale, B, U19
        if (NoteAuto.Diagnostics) TeamProbe.Tick();   // relevé de mise au point des équipes (une fois)
        Phase10Capture.Flush();   // hors hook : écrit la capture éventuelle
        // Partie chargée (premier chargement depuis le lancement, ou autre chargement ensuite) :
        // tout repart à zéro sans bouton « Réinitialiser l'état ».
        if (GameDate.Date.HasValue && Environment.TickCount64 >= _nextLoadCheck)
        {
            _nextLoadCheck = Environment.TickCount64 + 1000;
            long previous = _loads.Current;
            if (_loads.Observe(CalendarRefs.SessionId(), Environment.TickCount64))
            {
                try
                {
                    Journal.AppendAllText(Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                        DateTime.UtcNow.ToString("o") + " | NOUVELLE_PARTIE session=" + _loads.Current +
                        " ancienne=" + previous + " : etat d'entrainement reinitialise automatiquement\n",
                        Encoding.UTF8);
                }
                catch { }
                TeamFixtures.ResetAll();
                FirstOfficial = DateTime.MinValue; FirstOfficialState = "";   // v254b : relu pour la partie chargée
                ColonneSettings.FreezeCareer(Environment.TickCount64);   // v254 : réglages par carrière, carrière à revoir
                Phase10Apply.ResetForNewLoad();
                Phase10Teams.ResetForNewSession();
                Phase10Verify.ResetLive();
                _calendarMemory.Clear();
                _calendarPass.Close();
                _lastDay = DateTime.MinValue;
                TeamFixtures.CaptureAllTeams();
            }
        }
        // Retour en arriere de la date du jeu : chargement d'une sauvegarde anterieure de la meme
        // carrière. On repart d'une chronologie neuve : matchs relus pour toutes les equipes,
        // etats d'application effaces.
        if (GameDate.Date.HasValue)
        {
            var day = GameDate.Date.Value.Date;
            if (_lastDay != DateTime.MinValue && day < _lastDay)
            {
                Plugin.L.LogWarning("SCOUT_FX retour de date " + _lastDay.ToString("yyyy-MM-dd") +
                                    " -> " + day.ToString("yyyy-MM-dd") + " : reset");
                TeamFixtures.ResetAll();
                Phase10Apply.ResetTimeline();
                Phase10Teams.ResetForNewSession();
                Phase10Verify.ResetLive();
                _calendarMemory.Clear();
                _calendarPass.Close();
            }
            _lastDay = day;
        }

        // Nouvelle partie dans la même session FM : le conseil doit être recalculé aussi.
        if (_adviceSessionVersion != TeamFixtures.SessionVersion)
        {
            _adviceSessionVersion = TeamFixtures.SessionVersion;
            _adviceDate = DateTime.MinValue;
        }
        // Le conseil doit être recalculé AVANT l'application : sinon celle-ci lit la semaine précédente.
        bool advised = false;
        if (Enabled && TeamAutoMode() && GameDate.Date.HasValue &&
            (_adviceDate != GameDate.Date.Value.Date || _calendarPass.Waiting(Environment.TickCount64)))   // v233 : passe à finir
        {
            advised = true;
            using (Sections.Measure("dont conseil"))
                if (TickTeamAuto(_frames)) _adviceDate = GameDate.Date.Value.Date;
        }
        using (Sections.Measure("dont équipe 1"))
        {
            Phase10Apply.Tick();      // preuve de construction de l'import (jamais de SendEvent)
            Phase10Apply.TickAssign(); // preuve de construction de l'assignation (jamais de SendEvent)
        }
        using (Sections.Measure("dont équipe B et jeunes"))
        {
            Phase10Calendar.Tick();   // v240 : carrière vue, pour la fenêtre (calendrier des programmes)
            Phase10Teams.Tick();      // application automatique équipe B / U19
        }
        if (!Enabled || (_frames++ % 60) != 0) return;
        if (TeamAutoMode()) { if (!advised) using (Sections.Measure("dont conseil")) TickTeamAuto(_frames); return; }
        if (ManualMode()) { TickManual(); return; }
        LoadIndex();
        if (Index.Count == 0) return;
        var bindings = GameSubsystems.GetOptional<BindingSubsystem>();

        var observed = TrainingProbe.ObservedDates;
        lock (observed)
        {
            foreach (var kv in observed)
            {
                var obs = kv.Value;
                var dt = Decode(obs.Code);
                if (dt == null) continue;
                var name = obs.Name ?? "";
                if (name.ToLowerInvariant().Contains("currentgame") ||
                    name.Equals("CurrentGameDate", StringComparison.OrdinalIgnoreCase))
                { _gameDate = dt.Value; continue; }
                // Filtre équipe : sinon on lit les matchs de TOUTES les équipes.
                if (bindings != null && TrainingProbe.TeamUniqueId > 0 && !IsOurFixture(bindings, obs)) continue;
                FixtureDates.Add(dt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
        }
        if (FixtureDates.Count == 0) return;
        if (_gameDate == DateTime.MinValue)
        {
            // Repli : date de jeu déduite du plus ancien match connu (jamais une valeur inventée).
            var first = DateTime.Parse(System.Linq.Enumerable.First(FixtureDates), CultureInfo.InvariantCulture);
            _gameDate = first;
        }

        var sb = new StringBuilder();
        var maxFixture = DateTime.MinValue;
        foreach (var s in FixtureDates)
        {
            var d = DateTime.Parse(s, CultureInfo.InvariantCulture);
            if (d > maxFixture) maxFixture = d;
        }
        sb.Append("PHASE10_WEEKLY_ADVICE ").Append(DateTime.UtcNow.ToString("o"))
          .Append(" gameDate=").Append(_gameDate.ToString("yyyy-MM-dd"))
          .Append(" fixtures=").Append(FixtureDates.Count)
          .Append(" maxFixture=").Append(maxFixture.ToString("yyyy-MM-dd")).Append('\n');

        var currentMonday = Monday(_gameDate);
        for (int w = 0; w < 2; w++)
        {
            var monday = currentMonday.AddDays(7 * w);
            // Tri CHRONOLOGIQUE des jours (lundi=0), pas tri alphabétique des abréviations.
            var days = new SortedSet<int>();
            foreach (var s in FixtureDates)
            {
                var d = DateTime.Parse(s, CultureInfo.InvariantCulture);
                if (d >= monday && d < monday.AddDays(7))
                    days.Add(((int)d.DayOfWeek + 6) % 7);   // Lun=0 … Dim=6
            }
            var matches = new List<string>();
            foreach (var day in days) matches.Add(DayFr((DayOfWeek)((day + 1) % 7)));
            var prevMonday = monday.AddDays(-7);
            int lastDay = -1;
            foreach (var s in FixtureDates)
            {
                var d = DateTime.Parse(s, CultureInfo.InvariantCulture);
                if (d >= prevMonday && d < monday) lastDay = ((int)d.DayOfWeek + 6) % 7;
            }
            string last = lastDay < 0 ? "" : DayFr((DayOfWeek)((lastDay + 1) % 7));
            // Même garde de couverture que le mode TEAM : jamais appliquer une semaine
            // dont la fenêtre n'est pas entièrement couverte par la liste de matchs.
            if (!(maxFixture >= monday.AddDays(6) ||
                  (FixtureDates.Count >= 12 && maxFixture >= _gameDate.Date.AddDays(-3))))
            {
                sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                  .Append(string.Join(",", matches)).Append(" | STOP | couverture insuffisante max=")
                  .Append(maxFixture.ToString("yyyy-MM-dd")).Append(" | ")
                  .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                continue;
            }
            if (matches.Count >= 3)
            {
                var exact3 = ExactFile(last, matches);
                sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                  .Append(string.Join(",", matches))
                  .Append(string.IsNullOrEmpty(exact3)
                      ? " | FULL REST.fmf | repos complet | "
                      : " | " + exact3 + " | correspondance directe (3 matchs) | ")
                  .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                continue;
            }
            if (matches.Count == 0 || string.IsNullOrEmpty(last))
            {
                sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                  .Append(string.Join(",", matches)).Append(" | STOP | donnees insuffisantes | ")
                  .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
                continue;
            }
            var key = last + "|" + string.Join(",", matches);
            if (Index.TryGetValue(key, out var file))
                sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                  .Append(string.Join(",", matches)).Append(" | ").Append(file)
                  .Append(" | correspondance directe | ").Append(w == 0 ? "ferme" : "provisoire").Append('\n');
            else
                sb.Append("S+").Append(w).Append(" | L=").Append(last).Append(" | M=")
                  .Append(string.Join(",", matches)).Append(" | STOP | aucun fichier pour la cle | ")
                  .Append(w == 0 ? "ferme" : "provisoire").Append('\n');
        }
        try { WriteAdvice(sb.ToString()); }
        catch { }
    }
}
