// v248 : avancement du calcul complet (F9) et de la relecture du championnat (Maj+F9), écrit toutes les 2 s dans
// BepInEx/config/fm27_calcul_etat.txt pour la fenêtre de réglages : pourcentage, temps écoulé, temps restant,
// heure de fin. Les durées des étapes du dernier calcul complet terminé (fm27_calcul_durees.txt) servent
// d'estimation au départ ; ensuite, le temps restant suit la vitesse réellement mesurée.
// Lecture seule pour le jeu : seuls ces deux petits fichiers sont écrits.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static partial class Extract
{
    private static readonly string[] MtSteps = { "scan", "mt", "teams" };
    private static readonly Dictionary<string, double> DefaultSeconds = new() { ["scan"] = 180, ["mt"] = 200, ["teams"] = 2, ["squad"] = 30 };
    private static readonly Dictionary<string, double> StepSeconds = new();   // durées mesurées pendant ce calcul
    private static string _progressKind;          // "complet", "championnat" ou null (rien à montrer)
    private static double _lastScanEnd;           // index où le balayage s'est arrêté la dernière fois
    private static long _progressAt;

    private static string StatePath2 => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_calcul_etat.txt");
    private static string DurationsPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_calcul_durees.txt");

    private static string StepOf(Phase p)
    {
        if (p == null) return null;
        if (p.Scan) return "scan";
        if (p.Label.StartsWith("calcul MT", StringComparison.Ordinal)) return "mt";
        if (p.Label.EndsWith("équipes", StringComparison.Ordinal)) return "teams";
        return "squad";
    }

    private static Dictionary<string, double> SavedSeconds()
    {
        var d = new Dictionary<string, double>(DefaultSeconds);
        _lastScanEnd = 0;
        try
        {
            if (!File.Exists(DurationsPath)) return d;
            foreach (var line in File.ReadAllLines(DurationsPath))
            {
                var kv = line.Split('=');
                if (kv.Length != 2 || !double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) continue;
                if (kv[0] == "scanfin") _lastScanEnd = v; else d[kv[0]] = v;
            }
        }
        catch { }
        return d;
    }

    // Estimation de la durée totale d'un calcul complet, pour le message de départ (minutes, arrondi)
    internal static int EstimatedMinutes()
    {
        var d = SavedSeconds();
        return Math.Max(1, (int)Math.Round(MtSteps.Sum(s => d[s]) / 60.0));
    }

    private static Dictionary<string, double> _weights;

    private static void ProgressBegin(string kind)
    {
        _progressKind = kind;
        StepSeconds.Clear();
        _weights = SavedSeconds();
        _progressAt = 0;
        ProgressTick(force: true);
    }

    private static void ProgressStepEnded(Phase p, double seconds)
    {
        if (_progressKind == null || _detour != null) return;
        var step = StepOf(p);
        if (step == null) return;
        StepSeconds[step] = seconds;
        if (step == "scan") _scanEndSeen = p.Pos;
    }

    private static double _scanEndSeen;

    // Part faite (0..1), étape en cours, rang de l'étape
    private static (double done, string label, int index, int count) Fraction()
    {
        var phase = _detour?.Phase ?? _phase;
        string step = StepOf(phase);
        if (_progressKind == "championnat")
        {
            double f = phase == null || phase.Items.Count == 0 ? 0 : (double)phase.Pos / phase.Items.Count;
            return (Math.Min(1, f), phase?.Label ?? "", 1, 1);
        }
        double total = MtSteps.Sum(s => _weights[s]), doneW = 0;
        int index = 0;
        for (int i = 0; i < MtSteps.Length; i++)
        {
            var s = MtSteps[i];
            if (StepSeconds.ContainsKey(s)) { doneW += _weights[s]; continue; }
            if (s == step && phase != null)
            {
                index = i + 1;
                double end = s == "scan" && _lastScanEnd > 1000 ? _lastScanEnd : phase.Items.Count;
                double f = end <= 0 ? 0 : Math.Min(0.99, phase.Pos / end);
                doneW += _weights[s] * f;
            }
        }
        if (index == 0) index = Math.Min(MtSteps.Length, StepSeconds.Count + 1);
        return (total <= 0 ? 0 : Math.Min(1, doneW / total), phase?.Label ?? "", index, MtSteps.Length);
    }

    // Appelé à chaque image pendant un calcul ; écrit au plus toutes les 2 s
    private static void ProgressTick(bool force = false)
    {
        if (_progressKind == null) return;
        long now = Environment.TickCount64;
        if (!force && now - _progressAt < 2000) return;
        _progressAt = now;
        try
        {
            var (done, label, index, count) = Fraction();
            double elapsed = (DateTime.Now - _start).TotalSeconds;
            double remaining;
            if (done >= 0.05) remaining = elapsed * (1 - done) / done;   // vitesse mesurée
            else
            {
                double planned = _progressKind == "championnat" ? _weights["squad"] : MtSteps.Sum(s => _weights[s]);
                remaining = Math.Max(0, planned - elapsed);
            }
            Write("en_cours", label, index, count, done, elapsed, remaining, DateTime.Now.AddSeconds(remaining));
        }
        catch { }
    }

    private static void ProgressEnd(string reason)
    {
        if (_progressKind == null) return;
        bool ok = reason == "terminé";
        try
        {
            if (ok && _progressKind == "complet" && MtSteps.All(StepSeconds.ContainsKey))
            {
                var lines = MtSteps.Select(s => s + "=" + StepSeconds[s].ToString("F0", CultureInfo.InvariantCulture)).ToList();
                if (_scanEndSeen > 1000) lines.Add("scanfin=" + _scanEndSeen.ToString("F0", CultureInfo.InvariantCulture));
                File.WriteAllLines(DurationsPath, lines);
            }
            double elapsed = (DateTime.Now - _start).TotalSeconds;
            Write(ok ? "termine" : "arrete", reason, 0, 0, ok ? 1 : Fraction().done, elapsed, 0, DateTime.Now);
        }
        catch { }
        _progressKind = null;
    }

    private static void Write(string state, string label, int index, int count, double done, double elapsed, double remaining, DateTime end)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("etat=").Append(state).Append('\n');
        sb.Append("type=").Append(_progressKind).Append('\n');
        sb.Append("etape=").Append(label.Replace('\n', ' ')).Append('\n');
        sb.Append("rang=").Append(index).Append('/').Append(count).Append('\n');
        sb.Append("pourcent=").Append(Math.Round(done * 100).ToString("F0", inv)).Append('\n');
        sb.Append("ecoule_s=").Append(elapsed.ToString("F0", inv)).Append('\n');
        sb.Append("restant_s=").Append(remaining.ToString("F0", inv)).Append('\n');
        sb.Append("fin=").Append(end.ToString("yyyy-MM-ddTHH:mm:ss", inv)).Append('\n');
        sb.Append("pause=").Append(_pausedSince != null ? "1" : "0").Append('\n');
        sb.Append("discret=").Append(Quiet ? "1" : "0").Append('\n');
        sb.Append("maj=").Append(DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", inv)).Append('\n');
        var tmp = StatePath2 + ".tmp";
        File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
        File.Move(tmp, StatePath2, true);
    }

    // v248 : calcul discret coupé = aucun ralentissement, même après une image longue
    internal static bool Quiet => ColonneSettings.Value("calcul_discret", "1").Trim() != "0";
}
