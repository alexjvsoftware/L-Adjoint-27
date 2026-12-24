// Calcul du MT, du MMAX et du RG à partir des valeurs lues dans le jeu (réglage calcul_jeu=1 de fm27explorer_notes.txt).
// F9 balaie la base, lit les valeurs de TOUS les joueurs (avec ou sans minutes), puis leurs équipes, et écrit
// BepInEx/config/fm27_mt_jeu.tsv. Avec calcul_jeu=1 (vérification), n'écrit jamais fm27_notes.tsv.
// L'extraction habituelle (statistiques) n'est lancée dans aucun des deux cas.
// Le MMAX (joueurs de champ) et le RG (tous) se calculent après la lecture, hors du fil du jeu.
// Les valeurs brutes qui servent au RG sont écrites aussi, pour régler le classement des jeunes hors du jeu.
// Avec calcul_jeu=2, le résultat remplace ensuite fm27_notes.tsv (colonnes affichées, voir Note/NotesPublish.cs).
// Les préparateurs ne sont pas lus (v209). La dernière lecture est gardée en mémoire : un changement de moteur ou
// de profil des gardiens, à la même date de jeu, se recalcule en quelques secondes sans rien relire.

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
    private static bool _mtOnly, _mtUltime, _mtMatchLab, _mtOtherEngine, _mtShow;
    // Réglages avec lesquels la lecture en cours a démarré (retenus avec la date : un changement relance le calcul)
    public static string StartSignature { get; private set; } = "";
    // « 2 » : calcul avec NA et POT non arrondis
    // 3 : courbes v1 changées le 19/12/2026 (notes v1 gardées d'avant à recalculer)
    public static string Signature() => $"3;{EngineSetting()};{(MatchLabSetting() ? "matchlab" : "historique")}";
    private static string EngineSetting() => ColonneSettings.Value("mt_engine", "v1").Trim().ToLowerInvariant();
    private static bool MatchLabSetting() => ColonneSettings.Value("gk_profile", "matchlab").Trim().ToLowerInvariant() != "historique";
    // Calcul en cours hors du fil du jeu. Sa date n'est retenue qu'une fois le résultat connu, sur le fil du jeu.
    private sealed class MtRun
    {
        public DateTime? Date;
        public string Stamp, Career, Signature;
        public bool Succeeded;            // écrit par le fil du calcul avant Ended
        public volatile bool Ended;
        public string[] TeamDrefs, TeamTypes;   // équipes du club à la fin de la lecture (état de l'effectif)
        public Dictionary<string, string> TeamNames;   // v252 : référence d'équipe -> nom (suivi) ; null : pas de suivi
    }

    private static MtRun _mtRun;
    private static int _mtFailures;
    // Vrai de la fin de la lecture à l'enregistrement du résultat : aucun nouveau calcul ne peut démarrer
    public static bool MtBusy => _mtRun != null || _squad != null;
    private static readonly List<int> MtPlayers = new();
    private static readonly Dictionary<int, string> MtUids = new();
    private static readonly Dictionary<string, int> MtSkipped = new(), MmaxSkipped = new();
    private static readonly Dictionary<int, string[]> MtTeams = new();   // dref d'équipe -> valeurs de MtTeamProps
    private static string[] _mtTeamProps = Array.Empty<string>();
    private static List<MtRow> _mtRows = new();

    private sealed class MtRow
    {
        public int Index;
        public string Uid, Division, Team, Family;
        public MtChoices Choices;
        public MtResult Mt;
        public MmaxPlayer Mmax;
        public (int Age, int Ca, int Pa)? Keeper;   // v251 : âge, CA et PA d'un gardien (POT des 22 ans et plus) ; null sinon
        // v252 (suivi) : nom, âge, CA, PA, minutes de la saison ; valeurs de champ pour la NA à chaque poste (null : gardien)
        public string Name;
        public int Age, Ca, Pa;
        public int? Minutes;
        public byte[] Positions;

        public MtRow With(bool ultime, bool matchLab) => new()
        {
            Index = Index, Uid = Uid, Division = Division, Team = Team, Family = Family,
            Choices = Choices, Mt = Choices.For(ultime, matchLab), Mmax = Mmax, Keeper = Keeper,
            Name = Name, Age = Age, Ca = Ca, Pa = Pa, Minutes = Minutes, Positions = Positions,
        };
    }

    // Dernière lecture complète, pour recalculer après un changement de réglage
    private sealed record LastRead(List<MtRow> Rows, Dictionary<string, (string Type, string Division)> Teams, int Players,
                                   DateTime Date, string Career, string Stamp, int Hidden, int HiddenMmax,
                                   IReadOnlyDictionary<string, int> MmaxSkipped);

    private static LastRead _lastRead;

    // Notes d'une partie remises à la place : la dernière lecture n'est plus celle des notes en place
    public static void ForgetLastRead() => _lastRead = null;

    private static string MtPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_mt_jeu.tsv");

    private static string[] MtReadProps => MtEngine.Properties.Concat(MmaxEngine.Properties).Concat(RgEngine.Properties)
        .Concat(new[] { "Division", "Team" }).Distinct().ToArray();

    private static bool StartMt(bool auto)
    {
        EndMt();
        if (_mtRun != null || _squad != null)
        {
            Plugin.L.LogWarning("F9 : le calcul précédent n'est pas terminé, réessaie dans un instant.");
            return false;
        }
        _nameToId = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
            if (kv.Value?.Name is string n && !_nameToId.ContainsKey(n)) _nameToId[n] = kv.Key;
        var missing = MtReadProps.Concat(ScanProps).Where(p => !_nameToId.ContainsKey(p)).Distinct().ToList();
        if (missing.Count > 0)
        {
            Plugin.L.LogError("F9 : calcul MT impossible, propriétés inconnues de cette version du jeu : " + string.Join(", ", missing));
            return false;
        }
        ColonneSettings.Invalidate();
        StartSignature = Signature();
        _mtUltime = ReadMtEngine();
        _mtMatchLab = MatchLabSetting();
        // Type et division des équipes : utiles au classement des jeunes, sans empêcher le reste s'ils manquent
        _mtTeamProps = new[] { "TeamType", "Division", "Name" }.Where(_nameToId.ContainsKey).ToArray();   // v252 : nom (suivi), facultatif
        if (!_mtTeamProps.Contains("TeamType"))
            Plugin.L.LogWarning("F9 : type d'équipe introuvable, les équipes de jeunes seront classées avec l'équipe première.");

        Targets.Clear(); StaffTargets.Clear(); Clubs.Clear(); Comps.Clear(); Nations.Clear(); ContractRefs.Clear(); ContractEnds.Clear();
        MtPlayers.Clear(); MtUids.Clear(); MtSkipped.Clear(); MmaxSkipped.Clear(); MtTeams.Clear(); Refused.Clear();
        foreach (var d in SeenRefs.Values) d.Clear();   // les références d'une partie précédente ne sont plus valables
        _mtRows = new List<MtRow>();
        _lastRead = null;   // une nouvelle lecture commence : l'ancienne ne servira plus
        _valid = _players = _missingTotal = 0;
        _contracts = _capturingContracts = false;
        _pausedSince = null;
        _stamp = Plugin.Stamp;
        Pending.Clear();
        _mtShow = NoteAuto.AfficheJeu && !_mtOtherEngine;
        if (NoteAuto.AfficheJeu && _mtOtherEngine) Plugin.L.LogWarning("F9 : le moteur choisi n'existe pas en jeu, les colonnes ne seront pas remplacées.");
        _staffPath = null;
        _staffWritten = _staffEmpty = 0;
        Pending.Enqueue(MakeScanPhase);
        Pending.Enqueue(MakeMtPhase);
        if (_mtTeamProps.Contains("TeamType")) Pending.Enqueue(MakeMtTeamPhase);
        _phase = null;
        _inFlight = false;
        _start = DateTime.Now;
        StartGameDate = GameDate.Date;
        NoteAuto.CaptureStartCareer();
        _mtOnly = true;
        _squadMode = false;
        Effectif.Forget();
        AttenteJeu.Debut();   // v255b : compteurs du relevé remis à zéro à chaque calcul
        Active = true;
        // v247 : essai du nœud permanent dès le départ ; accepté, les lots suivants s'y accrochent, hors du tableau affiché
        if (Anchor.CanTest) Anchor.TryNextCandidate();
        ProgressBegin("complet");
        Plugin.L.LogMessage($"F9 : calcul NA, POT et RG DÉMARRÉ{(auto ? " (automatique)" : "")}, moteur {(_mtUltime ? "ultime" : "v1")}" +
                            $", gardiens {(_mtMatchLab ? "FM Match Lab" : "profil historique")}" +
                            $"{(_mtShow ? ", mise à jour des colonnes" : ", vérification seule")}. " +
                            "Garde un écran avec des joueurs. " +
                            (Quiet ? "Calcul discret : plus lent tant que la souris ou le clavier servent. " : "Calcul discret coupé : vitesse pleine, même pendant que tu joues. ") +
                            $"Environ {EstimatedMinutes()} min : il est conseillé de ne pas jouer (ni avancer les jours) pendant le calcul. {NoteAuto.CalcKeyName} pour arrêter.");
        return true;
    }

    // Moteur choisi dans le configurateur (mt_engine=) ; mt3, expérimental, n'est pas repris ici
    private static bool ReadMtEngine()
    {
        var engine = EngineSetting();
        _mtOtherEngine = engine != "v1" && engine != "ultime";
        if (engine == "ultime") return true;
        if (_mtOtherEngine) Plugin.L.LogWarning($"F9 : moteur « {engine} » non disponible dans le calcul en jeu, moteur v1 utilisé.");
        return false;
    }

    private static Phase MakeMtPhase()
    {
        var props = MtReadProps.Concat(SuiviProps.Where(_nameToId.ContainsKey)).Distinct().ToArray();   // v252 : nom et minutes, facultatifs
        var column = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < props.Length; i++) column[props[i]] = i;
        return new Phase
        {
            Label = $"calcul MT de {MtPlayers.Count} joueurs",
            Props = props,
            Items = MtPlayers.ToList(),
            MakeRef = idx => Probe.MakePersonReference(Probe.PersonDrefBase + idx),
            Parent = () => Anchor.ReadParent,
            OnRow = (idx, row) =>
            {
                Func<string, string> cell = p => column.TryGetValue(p, out var at) ? row[at] : null;
                var choices = MtEngine.ComputeChoices(cell, _mtUltime, _mtMatchLab, out var why);
                if (choices == null) { Count(MtSkipped, why); Sample(props, row); return; }
                var r = choices.Read;
                MmaxPlayer mmax = null;
                (int, int, int)? keeper = null;
                if (!r.Goalkeeper)
                {
                    mmax = MmaxEngine.Read(cell, out var whyMmax);
                    if (mmax == null) { Count(MmaxSkipped, whyMmax); Sample(props, row); }
                }
                else   // v251 : pas de MMAX gardien, POT par la table des gardiens à partir de 22 ans
                    keeper = MmaxEngine.ReadKeeper(cell);
                _mtRows.Add(new MtRow
                {
                    Index = idx, Uid = MtUids[idx], Choices = choices, Mt = r, Mmax = mmax, Keeper = keeper,
                    Division = cell("Division") ?? "", Team = cell("Team") ?? "", Family = RgEngine.Family(cell),
                    Name = cell("Name"), Age = Whole(cell("Age")) ?? 0, Ca = Whole(cell("PlayerCurrentAbility")) ?? 0,
                    Pa = Whole(cell("PlayerPotentialAbility")) ?? 0, Minutes = Whole(cell("Minutes")),
                    Positions = r.Goalkeeper ? null : MtEngine.ReadPositionInputs(cell),
                });
            },
        };
    }

    // Équipes rencontrées pendant la lecture des joueurs : type et, si le jeu la donne, division propre
    private static Phase MakeMtTeamPhase()
    {
        var phase = RefPhase("équipes", "team", _mtTeamProps, MtTeams);
        phase.Summary = () => $" {MtTeams.Count(t => TeamValue(t.Value, "TeamType").Length > 0)} types lus, " +
                              $"{MtTeams.Count(t => RgEngine.Reference(TeamValue(t.Value, "Division")).Length > 0)} avec une division propre, sur {MtTeams.Count}.";
        return phase;
    }

    // v252 : valeurs lues en plus pour le suivi des joueurs (absentes de cette version du jeu : suivi sans elles)
    private static readonly string[] SuiviProps = { "Name", "Minutes" };

    private static int? Whole(string cell) =>
        GameValue.Read(cell, out int v) is GameValue.Kind.Exact or GameValue.Kind.Range ? v : null;

    private static string TeamValue(string[] row, string property)
    {
        int i = Array.IndexOf(_mtTeamProps, property);
        return row == null || i < 0 || i >= row.Length ? "" : row[i] ?? "";
    }

    private static void Count(Dictionary<string, int> counts, string why) =>
        counts[why] = counts.TryGetValue(why, out var c) ? c + 1 : 1;

    // Premières formes de valeurs refusées, pour le journal : sans elles, un format nouveau reste invisible
    private static readonly Dictionary<string, string> Refused = new(StringComparer.Ordinal);
    private const int MaxSamples = 8;

    private static void Sample(string[] props, string[] row)
    {
        if (Refused.Count >= MaxSamples) return;
        for (int i = 0; i < props.Length && i < row.Length; i++)
        {
            if (!props[i].StartsWith("Attribute", StringComparison.Ordinal) && props[i] is not ("Consistency" or "ImportantMatches" or "PlayerCurrentAbility" or "PlayerPotentialAbility")) continue;
            var kind = GameValue.Read(row[i], out _);
            if (kind is GameValue.Kind.Exact or GameValue.Kind.Range) continue;
            var shown = row[i] == null ? "sans réponse" : "« " + (row[i].Length > 80 ? row[i].Substring(0, 80) : row[i]) + " »";
            var key = kind == GameValue.Kind.Unreadable ? shown : kind.ToString();
            if (!Refused.ContainsKey(key)) Refused[key] = props[i] + " = " + shown;
            return;
        }
    }

    private static string Reasons(Dictionary<string, int> counts) =>
        counts.Count == 0 ? "aucun" : string.Join(", ", counts.Select(kv => $"{kv.Value} ({kv.Key})"));

    private static void FinishMt(string reason)
    {
        var rows = _mtRows;
        _mtRows = new List<MtRow>();
        var read = (DateTime.Now - _start).TotalSeconds;
        var summary = $"F9 : lecture {reason.ToUpperInvariant()} en {read:F0}s : {rows.Count} joueurs sur {MtPlayers.Count} ; " +
                      $"{rows.Count(x => x.Mt.Goalkeeper)} gardiens ; {rows.Count(x => x.Mt.Masked)} avec une valeur en fourchette ; " +
                      $"sans MT : {Reasons(MtSkipped)} ; sans MMAX : {Reasons(MmaxSkipped)} ; {_missingTotal} valeurs sans réponse.";
        if (reason != "terminé" || rows.Count == 0)
        {
            Plugin.L.LogMessage(summary + " Aucun fichier écrit.");
            return;
        }
        Plugin.L.LogMessage(summary + " Calcul du MMAX et du RG en cours...");
        if (Refused.Count > 0) Plugin.L.LogMessage("F9 : formes de valeurs non retenues : " + string.Join(" ; ", Refused.Values));
        var ranges = rows.Any(x => x.Mt.Masked);
        var hidden = (Mt: NotesPublish.HiddenPlayers(MtSkipped, ranges), Mmax: NotesPublish.HiddenPlayers(MmaxSkipped, ranges));
        var run = new MtRun
        {
            Date = StartGameDate ?? GameDate.Date, Stamp = _stamp, Career = NoteAuto.StartCareer(), Signature = StartSignature,
            TeamDrefs = TeamFixtures.Teams.Where(t => t.Dref != 0).Select(t => t.Dref.ToString()).ToArray(),
            TeamTypes = TeamFixtures.Teams.Where(t => t.Dref != 0).Select(t => t.Type.ToString()).ToArray(),
            TeamNames = MtTeams.ToDictionary(t => t.Key.ToString(), t => TeamValue(t.Value, "Name")),
        };
        var path = MtPath;
        var ultime = _mtUltime;
        // Copie pour le calcul hors du fil du jeu : (type, division) de chaque équipe
        var teams = MtTeams.ToDictionary(t => t.Key.ToString(), t => (Type: TeamValue(t.Value, "TeamType"), Division: TeamValue(t.Value, "Division")));
        var thresholds = ThresholdsPath;
        var show = _mtShow ? new ShowRequest(BepInEx.Paths.ConfigPath, MtPlayers.Count, hidden.Mt, hidden.Mmax, new Dictionary<string, int>(MmaxSkipped)) : null;
        if (_mtShow && run.Date is DateTime day && rows.All(x => x.Choices.Other != null))
            _lastRead = new LastRead(rows, teams, MtPlayers.Count, day, run.Career, _stamp, hidden.Mt, hidden.Mmax, new Dictionary<string, int>(MmaxSkipped));
        _mtRun = run;
        Task.Run(() => WriteNotes(run, rows, teams, ultime, thresholds, path, show));
    }

    private static string ThresholdsPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes_display.json");

    // Réglages changés à la même date et dans la même carrière : la dernière lecture suffit. Faux : il faut relire.
    public static bool TryRecompute(DateTime date, string career)
    {
        var read = _lastRead;
        if (read == null || _mtRun != null || Active) return false;
        var engine = EngineSetting();
        if (engine != "ultime" && engine != "v1") return false;
        if (!AutoRules.CanReuse(read.Date, read.Career, date, career)) return false;
        bool ultime = engine == "ultime", matchLab = MatchLabSetting();
        StartSignature = Signature();
        var run = new MtRun { Date = read.Date, Stamp = read.Stamp, Career = NoteAuto.StartCareer(), Signature = StartSignature };
        var show = new ShowRequest(BepInEx.Paths.ConfigPath, read.Players, read.Hidden, read.HiddenMmax, read.MmaxSkipped);
        var thresholds = ThresholdsPath;
        var path = MtPath;
        Plugin.L.LogMessage($"Notes : réglages du calcul changés : recalcul sur la dernière lecture, sans relire le jeu (moteur {(ultime ? "ultime" : "v1")}" +
                            $", gardiens {(matchLab ? "FM Match Lab" : "profil historique")}).");
        _mtRun = run;
        Task.Run(() => WriteNotes(run, read.Rows.Select(x => x.With(ultime, matchLab)).ToList(), read.Teams, ultime, thresholds, path, show));
        return true;
    }

    // Sur le fil du jeu : retient la date d'un calcul terminé (voir AutoRules.KeepDate)
    public static void EndMt()
    {
        EndSquad();
        var run = _mtRun;
        if (run == null || !run.Ended) return;
        _mtRun = null;
        bool keep = AutoRules.KeepDate(run.Succeeded, ref _mtFailures);
        if (!run.Succeeded)
            Plugin.L.LogWarning(keep
                ? "Notes : le calcul n'a pas abouti deux fois de suite : sa date est retenue, le calcul automatique attendra l'échéance suivante."
                : "Notes : le calcul n'a pas abouti, sa date n'est pas retenue : le calcul automatique, s'il est activé, réessaiera au prochain jour de jeu.");
        if (keep && run.Date is DateTime date) NoteAuto.MarkComputed(date, run.Stamp, run.Career, run.Signature);
        else if (run.Date is DateTime failed) NoteAuto.MarkFailed(failed);
    }

    // v252 : relevé du mois et rapports du club (voir Note/Suivi.cs). Hors du fil du jeu ; une erreur ici ne change
    // rien aux notes, qui sont déjà publiées.
    private static void WriteSuivi(MtRun run, List<MtRow> rows, List<(string Type, string Division)> team, int?[] pots, bool ultime,
                                   IReadOnlyDictionary<string, string> chosen)
    {
        try
        {
            if (run.TeamNames == null || run.Date is not DateTime date) return;
            var folder = Suivi.CareerFolder(BepInEx.Paths.ConfigPath, run.Career);
            var club = new HashSet<string>(run.TeamDrefs ?? Array.Empty<string>(), StringComparer.Ordinal);
            if (folder == null || club.Count == 0) { Plugin.L.LogMessage("Suivi : carrière ou équipes du club inconnues, rien d'écrit."); return; }
            var start = DateTime.Now;
            var players = new List<SuiviJoueur>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var x = rows[i];
                var na = x.Positions == null ? null : MtEngine.PositionNa10(x.Positions, ultime);
                players.Add(new SuiviJoueur(x.Uid, x.Name ?? "", x.Age, x.Mt.Goalkeeper, x.Ca, x.Pa, x.Mt.Na10, pots[i], x.Team,
                                            RgEngine.Pool(x.Division, team[i].Division, team[i].Type), x.Minutes, x.Mt.Position,
                                            na, x.Positions == null ? null : MtEngine.PositionFamiliarity(x.Positions)));
            }
            var summary = Suivi.Write(folder, date, players, club, run.TeamNames, chosen: chosen);
            Plugin.L.LogMessage($"Suivi : {summary} En {(DateTime.Now - start).TotalSeconds:F1}s.");
        }
        catch (Exception e) { Plugin.L.LogWarning("Suivi : non écrit : " + e.Message); }
    }

    // Hors du fil du jeu : aucun accès à des objets du jeu ici
    private static void WriteNotes(MtRun run, List<MtRow> rows, Dictionary<string, (string Type, string Division)> teams,
                                   bool ultime, string thresholdsPath, string path, ShowRequest show)
    {
        var tmp = path + ".tmp";
        try
        {
            var start = DateTime.Now;
            var ca = CaOracle.Fit(rows.Where(x => x.Mmax != null).Select(x => x.Mmax));
            if (ca == null) Plugin.L.LogWarning("F9 : coût en capacité actuelle impossible à ajuster (trop peu de joueurs ou valeurs constantes), MMAX laissé vide.");
            var engine = ca == null ? null : new MmaxEngine(ca, ultime);
            var team = rows.Select(x => teams.TryGetValue(x.Team, out var t) ? t : (Type: "", Division: "")).ToList();
            // v254d : joueurs du club placés à un autre poste dans la fenêtre : RG au poste choisi (classés à part, ils restent
            // comptés à leur meilleur poste), note, NA et POT aussi si le réglage le demande
            var choix = PostesChoisis.Read(BepInEx.Paths.ConfigPath, run.Career);
            var club = ClubTeams(run);
            var moved = new PosteCalcule[rows.Count];
            if (choix.Joueurs.Count > 0 && club.Count > 0)
                for (int i = 0; i < rows.Count; i++)
                {
                    var x = rows[i];
                    if (x.Mt.Goalkeeper || !club.Contains(x.Team ?? "") || !choix.Joueurs.TryGetValue(x.Uid ?? "", out var poste)) continue;
                    moved[i] = PosteChoisi.Compute(x.Index, x.Uid, x.Team, x.Positions, ultime, poste, x.Mt.Position, engine, x.Mmax);
                }
            var ranks = RgEngine.Compute(rows.Select((x, i) => (RgEngine.Pool(x.Division, team[i].Division, team[i].Type), x.Mt.Position, x.Mt.Note)).ToList(),
                                         RgEngine.ReadThresholds(thresholdsPath),
                                         moved.Select(m => m == null ? ((string, int)?)null : (m.Position, m.Note)).ToList());
            int computed = 0, keepers = 0;
            var lines = new List<NotesPublish.Line>(rows.Count);
            var pots = new int?[rows.Count];   // v252 : POT de chaque ligne, pour le suivi
            using (var output = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                output.WriteLine("index\tuid\tmt_raw\tnote\tgardien\tposte\tfourchette\tmmax\trg\tdivision\tequipe\ttype_equipe\tdivision_equipe\tfamille\tna10\tpot10");
                for (int i = 0; i < rows.Count; i++)
                {
                    var x = rows[i];
                    int? ceiling = null, pot10 = null;
                    if (engine != null && x.Mmax != null)
                    {
                        ceiling = engine.Compute(x.Mmax, x.Mt.MtRaw);
                        pot10 = (int)Math.Round(engine.ComputeFine(x.Mmax, x.Mt.Level) * 2.0, MidpointRounding.AwayFromZero);
                        computed++;
                    }
                    else if (x.Mt.Goalkeeper && x.Keeper is var (kAge, kCa, kPa))
                    {
                        (ceiling, pot10) = NotesPublish.KeeperValues(MmaxEngine.KeeperPot(x.Mt.Level, kAge, kCa, kPa), x.Mt.Note);
                        if (pot10 != null) keepers++;
                    }
                    var mmax = ceiling?.ToString() ?? "";
                    pots[i] = pot10;
                    var m = moved[i];
                    if (m != null && choix.Note)
                        lines.Add(new NotesPublish.Line(x.Index, m.Note, m.Mmax, ranks[i], m.MtRaw, m.Na10, m.Pot10, x.Uid, Gk: false));
                    else
                        lines.Add(new NotesPublish.Line(x.Index, x.Mt.Note, ceiling, ranks[i], x.Mt.MtRaw, x.Mt.Na10, pot10, x.Uid, Gk: x.Mt.Goalkeeper));
                    output.WriteLine($"{x.Index}\t{x.Uid}\t{x.Mt.MtRaw}\t{x.Mt.Note}\t{(x.Mt.Goalkeeper ? 1 : 0)}\t{x.Mt.Position}\t{(x.Mt.Masked ? 1 : 0)}\t{mmax}\t" +
                                     $"{ranks[i]}\t{x.Division}\t{x.Team}\t{team[i].Type}\t{team[i].Division}\t{x.Family}\t{x.Mt.Na10}\t{pot10}");
                }
            }
            File.Move(tmp, path, true);
            int movedCount = WriteChosen(run.Career, moved.Where(m => m != null));
            if (choix.Joueurs.Count > 0)
                Plugin.L.LogMessage($"Notes : postes choisis : {movedCount} joueurs du club classés au poste choisi sur {choix.Joueurs.Count} réglés" +
                                    $"{(choix.Note ? " (note, NA et POT à ce poste)" : " (RG seul)")}{(club.Count == 0 ? ", équipes du club inconnues" : "")}.");
            Plugin.L.LogMessage($"F9 : calcul MT, MMAX et RG TERMINÉ : {rows.Count} MT, {computed} MMAX, {keepers} POT gardien, {ranks.Length} RG en {(DateTime.Now - start).TotalSeconds:F0}s " +
                                $"-> {path}{(show == null ? " (fm27_notes.tsv et colonnes inchangés)" : "")}");
            lock (PublishLock)   // v247 : jamais en même temps qu'une condition relue pendant ce calcul
            {
                run.Succeeded = show == null || Show(show, lines, rows.Count(x => !x.Mt.Goalkeeper), computed, ultime);
                if (show != null && run.Succeeded) SaveSquadState(run, ca, run.Signature);
            }
            if (run.Succeeded) WriteSuivi(run, rows, team, pots, ultime,
                                          choix.Note ? moved.Where(m => m != null).ToDictionary(m => m.Uid, m => m.Position, StringComparer.Ordinal) : null);
        }
        catch (Exception e)
        {
            Plugin.L.LogError("F9 : calcul MT, MMAX et RG : " + e);
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
        finally { run.Ended = true; }
    }

    private sealed record ShowRequest(string Config, int Players, int Hidden, int HiddenMmax, IReadOnlyDictionary<string, int> MmaxSkipped);

    // v254d : équipes du club (A, B, moins de 18 à 23 ans) : celles de la lecture, sinon celles gardées pour cette carrière
    private static HashSet<string> ClubTeams(MtRun run)
    {
        var drefs = run.TeamDrefs;
        if (drefs == null || drefs.Length == 0)
        {
            var state = SquadState.Load(StatePath);
            drefs = state != null && !AutoRules.CareerChanged(state.Career, run.Career) ? state.TeamDrefs : null;
        }
        return new HashSet<string>((drefs ?? Array.Empty<string>()).Where(d => !string.IsNullOrEmpty(d) && d != "0"), StringComparer.Ordinal);
    }

    // v254d : valeurs au poste choisi, gardées pour l'effectif relu chaque jour (fichier remplacé à chaque calcul complet)
    private static string ChosenPath => Path.Combine(BepInEx.Paths.ConfigPath, PostesCalcules.FileName);

    private static int WriteChosen(string career, IEnumerable<PosteCalcule> rows)
    {
        var list = rows.ToList();
        try
        {
            var tmp = ChosenPath + ".tmp";
            File.WriteAllText(tmp, PostesCalcules.Text(career, list), new UTF8Encoding(false));
            File.Move(tmp, ChosenPath, true);
        }
        catch (Exception e) { Plugin.L.LogWarning("Notes : postes choisis non enregistrés : " + e.Message); }
        return list.Count;
    }

    // Remplace les notes affichées, seulement si le résultat est complet
    private static bool Show(ShowRequest show, List<NotesPublish.Line> lines, int outfield, int withMmax, bool ultime)
    {
        var refusal = NotesPublish.Refusal(show.Players, lines.Count, outfield, withMmax, show.Hidden, show.HiddenMmax, show.MmaxSkipped, out var potMissing);
        if (refusal != null)
        {
            Plugin.L.LogWarning($"F9 : colonnes NON mises à jour, résultat incomplet : {refusal}. Les anciennes notes restent affichées.");
            return false;
        }
        if (NotesPublish.Backup(show.Config, ultime))
            Plugin.L.LogMessage($"F9 : notes d'origine sauvegardées dans {Path.Combine(show.Config, NotesPublish.BackupFolder)}");
        NotesPublish.Publish(show.Config, lines, ultime, System.DateTime.UtcNow);
        if (potMissing)
            Plugin.L.LogWarning("F9 : le jeu ne donne pas les capacités des joueurs de champ sur cette installation : le POT reste vide. NA, GEN et RG sont mis à jour (voir « formes de valeurs non retenues » plus haut pour la valeur lue).");
        Plugin.L.LogMessage($"F9 : colonnes MISES À JOUR : {lines.Count} joueurs, {withMmax} MMAX{(potMissing ? " (POT indisponible)" : "")}.");
        return true;
    }
}
