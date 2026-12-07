// Phase 10 — journal append-only des événements d'entraînement réellement envoyés.
// But (VII.22) : déduplication forte par (session, lundi, fichier, équipe), au-delà du
// cooldown de 15 s qui ne bloque que les programmes DIFFÉRENTS. Aucune écriture dans FM.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;

namespace FM27Explorer;

internal static class Phase10Journal
{
    private const string FileName = "PHASE10_APPLIED_JOURNAL.txt";
    private const int MaxLines = 400;
    private static readonly object Lock = new object();
    private static bool _loaded;
    private static DateTime _stamp;
    private static readonly List<Entry> Entries = new();

    private struct Entry
    {
        internal DateTime Utc;
        internal string Session, GameDate, Team, Monday, File, Kind;
    }

    // Identifiant de la partie chargée, lu dans le jeu (aucun écran à ouvrir)
    internal static string Session()
    {
        var id = CalendarRefs.SessionId();
        return id == 0 ? "" : id.ToString(CultureInfo.InvariantCulture);
    }

    private static string GameDay()
        => GameDate.Date.HasValue
            ? GameDate.Date.Value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "";

    private static string Path()
        => System.IO.Path.Combine(BepInEx.Paths.ConfigPath, FileName);

    private static void Load()
    {
        var path = Path();
        if (_loaded)
        {
            // Le configurateur peut réinitialiser l'état pendant que FM tourne : on recharge.
            if (!File.Exists(path)) { Entries.Clear(); _loaded = false; }
            else
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(path) != _stamp) { Entries.Clear(); _loaded = false; }
                }
                catch { }
            }
            if (_loaded) return;
        }
        _loaded = true;
        Entries.Clear();
        try
        {
            foreach (var raw in File.ReadLines(path))
            {
                var p = raw.Split('|');
                if (p.Length < 7) continue;
                if (!DateTime.TryParse(p[0], CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)) continue;
                Entries.Add(new Entry
                {
                    Utc = utc, Session = p[1], GameDate = p[2], Team = p[3],
                    Monday = p[4], File = p[5], Kind = p[6]
                });
            }
            _stamp = File.GetLastWriteTimeUtc(path);
        }
        catch { }
    }

    // Un couple (équipe, lundi, fichier, type) déjà envoyé pour le jour de jeu courant ou
    // un jour antérieur n'est jamais renvoyé : c'est la déduplication forte demandée.
    // Un retour en arrière de la date du jeu (reprise d'une sauvegarde antérieure) autorise
    // au contraire une nouvelle application — comportement voulu depuis la v150.
    internal static bool AlreadySent(string team, string monday, string file, string kind)
    {
        lock (Lock)
        {
            Load();
            var today = GameDay();
            var session = Session();
            foreach (var e in Entries)
            {
                // Une autre session (nouvelle partie/rechargement) doit pouvoir réappliquer :
                // c'est le comportement de la v116, perdu quand le journal a été ajouté.
                if (e.Session != session) continue;
                if (e.Team != team || e.Monday != monday || e.File != file || e.Kind != kind) continue;
                if (string.IsNullOrEmpty(today) || string.CompareOrdinal(e.GameDate, today) <= 0) return true;
            }
            return false;
        }
    }

    internal static void Record(string team, string monday, string file, string kind, string session = null)
    {
        lock (Lock)
        {
            Load();
            var now = DateTime.UtcNow;
            var sess = session ?? Session();
            var day = GameDay();
            var e = new Entry
            {
                Utc = now, Session = sess, GameDate = day,
                Team = team ?? "", Monday = monday ?? "", File = file ?? "", Kind = kind ?? ""
            };
            try
            {
                File.AppendAllText(Path(),
                    now.ToString("o", CultureInfo.InvariantCulture) + "|" + sess + "|" + day + "|" +
                    e.Team + "|" + e.Monday + "|" + e.File + "|" + e.Kind + "\n", Encoding.UTF8);
                _stamp = File.GetLastWriteTimeUtc(Path());
            }
            catch { return; }
            Entries.Add(e);
            if (Entries.Count > MaxLines)
            {
                var keep = Entries.GetRange(Entries.Count - MaxLines, MaxLines);
                var sb = new StringBuilder();
                foreach (var k in keep)
                    sb.Append(k.Utc.ToString("o", CultureInfo.InvariantCulture)).Append('|').Append(k.Session)
                      .Append('|').Append(k.GameDate).Append('|').Append(k.Team).Append('|')
                      .Append(k.Monday).Append('|').Append(k.File).Append('|').Append(k.Kind).Append('\n');
                try
                {
                    File.WriteAllText(Path(), sb.ToString(), Encoding.UTF8);
                    _stamp = File.GetLastWriteTimeUtc(Path());
                }
                catch { }
                Entries.Clear();
                Entries.AddRange(keep);
            }
        }
    }

    // État TERMINAL de preuve pour un couple (équipe, lundi, fichier) dans la session
    // courante : APPLIQUEE ou NON_OBSERVABLE_SIM. Une fois terminal, on ne relit plus
    // jamais cette semaine — c'est ce qui évite les boucles de vérification et les faux
    // « ARRET » quand la simulation a dépassé la semaine. Un MISMATCH n'est PAS terminal :
    // après réapplication (garde Keep), la preuve doit pouvoir être retentée.
    internal static bool Terminal(string team, string monday, string file)
    {
        lock (Lock)
        {
            Load();
            var session = Session();
            foreach (var e in Entries)
            {
                if (e.Session != session) continue;
                if (e.Team != team || e.Monday != monday || e.File != file) continue;
                if (e.Kind == "VERIF_APPLIED" || e.Kind == "VERIF_SIM") return true;
            }
            return false;
        }
    }

    // Nombre de vérifications déjà journalisées pour un couple DANS LA SESSION COURANTE
    // (borné, jamais de boucle). Les sessions précédentes ne doivent pas empêcher une
    // nouvelle partie de tenter à son tour la preuve de pose.
    internal static int VerifTries(string team, string monday, string file)
    {
        lock (Lock)
        {
            Load();
            var session = Session();
            int n = 0;
            foreach (var e in Entries)
            {
                if (e.Session != session) continue;
                if (e.Team == team && e.Monday == monday && e.File == file && e.Kind == "VERIF") n++;
            }
            return n;
        }
    }

    internal static DateTime? LastVerifUtc(string team, string monday, string file)
    {
        lock (Lock)
        {
            Load();
            var session = Session();
            DateTime? last = null;
            foreach (var e in Entries)
            {
                if (e.Session != session) continue;
                if (e.Team != team || e.Monday != monday || e.File != file || e.Kind != "VERIF") continue;
                if (!last.HasValue || e.Utc > last.Value) last = e.Utc;
            }
            return last;
        }
    }

    // Garde anti-remplacement : oublier UN couple déjà envoyé pour autoriser un
    // renvoi quand la relecture montre que le programme a été écrasé (assistant FM).
    internal static void Forget(string team, string monday, string file, string kind)
    {
        lock (Lock)
        {
            Load();
            var session = Session();
            var keep = new List<Entry>();
            foreach (var e in Entries)
            {
                if (e.Session == session && e.Team == team && e.Monday == monday &&
                    e.File == file && e.Kind == kind) continue;
                keep.Add(e);
            }
            if (keep.Count == Entries.Count) return;
            Entries.Clear();
            Entries.AddRange(keep);
            try
            {
                var sb = new StringBuilder();
                foreach (var e in Entries)
                    sb.Append(e.Utc.ToString("o", CultureInfo.InvariantCulture)).Append('|').Append(e.Session)
                      .Append('|').Append(e.GameDate).Append('|').Append(e.Team).Append('|')
                      .Append(e.Monday).Append('|').Append(e.File).Append('|').Append(e.Kind).Append('\n');
                File.WriteAllText(Path(), sb.ToString(), Encoding.UTF8);
                _stamp = File.GetLastWriteTimeUtc(Path());
            }
            catch { }
        }
    }

    // Appelé par le bouton « Réinitialiser l'état » : force une vraie réapplication.
    internal static void Clear()
    {
        lock (Lock)
        {
            Entries.Clear();
            _loaded = false;
            try { File.Delete(Path()); } catch { }
        }
    }
}
