// Phase 10 — état TERMINAL des semaines, découplé du pipeline d'application.
// VII.46 : l'application est un événement (on envoie, on enregistre, c'est fini) ;
// la preuve est une observation opportuniste. Les deux ne doivent pas partager
// le même état : un reset de pipeline ne doit jamais désarmer une vérification.
// Aucune écriture dans FM, aucun clic, aucun hook. Journal local uniquement.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using FM.GamePlugin;
using FM.UI;

namespace FM27Explorer;

internal static class Phase10WeekRecords
{
    private const string FileName = "PHASE10_WEEK_RECORDS.txt";
    private const int MaxLines = 400;
    internal const int MaxAttempts = 2;

    internal enum RecState { SENT, VERIFIED, UNVERIFIABLE_SIM, MISMATCH, SKIPPED_STALE, UNPROVEN }

    internal sealed class Record
    {
        internal DateTime Utc, SentUtc;
        internal string Team = "", File = "", Categories = "", Reason = "", Matches = "";
        internal DateTime Monday;
        internal RecState State;
        internal int Attempts;
        internal int Rearms;   // VII.50 : au plus un réarmement par (équipe, semaine)
        internal int Urgents;  // VII.51 : au plus un envoi prioritaire par (équipe, semaine)
    }

    private static readonly object Lock = new();
    private static readonly List<Record> Items = new();
    private static bool _loaded;
    private static DateTime _stamp;
    private static DateTime _lastGameDate = DateTime.MinValue;
    private static readonly Dictionary<string, DateTime> NextRead = new();
    private static bool _simLogged;

    // Une simulation rapide rend la semaine non observable par construction.
    internal static bool SimRapide;

    // interrupteur historique : phase10_keep=0 désactive la sonde et la garde.
    internal static bool KeepEnabled() => ColonneSettings.Value("phase10_keep", "1") == "1";

    private static string Path()
        => System.IO.Path.Combine(BepInEx.Paths.ConfigPath, FileName);

    private static void AppendLog(string text)
    {
        try
        {
            Journal.AppendAllText(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "PHASE10_APPLY_LOG.txt"),
                DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + " | " + text + "\n",
                Encoding.UTF8);
        }
        catch { }
    }

    private static void Load()
    {
        if (_loaded)
        {
            try { if (File.GetLastWriteTimeUtc(Path()) != _stamp) { _loaded = false; } }
            catch { }
            if (_loaded) return;
        }
        _loaded = true;
        Items.Clear();
        try
        {
            var path = Path();
            if (!File.Exists(path)) return;
            foreach (var raw in File.ReadLines(path))
            {
                var p = raw.Split('|');
                if (p.Length < 8) continue;
                DateTime utc, monday;
                if (!DateTime.TryParse(p[0], CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc)) continue;
                if (!DateTime.TryParseExact(p[2], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out monday)) continue;
                RecState st;
                if (!Enum.TryParse(p[4], out st)) continue;
                int attempts;
                int.TryParse(p[5], out attempts);
                int rearms = 0;
                if (p.Length >= 9) int.TryParse(p[8], out rearms);
                string matches = p.Length >= 10 ? p[9] : "";
                int urgents = 0;
                if (p.Length >= 11) int.TryParse(p[10], out urgents);
                Items.Add(new Record
                {
                    Utc = utc, Team = p[1], Monday = monday, File = p[3], State = st,
                    Attempts = attempts, Categories = p[6], Reason = p[7], Rearms = rearms,
                    Matches = matches, Urgents = urgents
                });
            }
            _stamp = File.GetLastWriteTimeUtc(path);
            // Migration VII.48 : les MISMATCH « tentatives epuisees » produits par un
            // rewind avec un lecteur de matchs perime ne sont pas des désaccords réels.
            bool migrated = false;
            foreach (var r in Items)
                if (r.State == RecState.MISMATCH && r.Reason == "tentatives epuisees")
                {
                    r.State = RecState.SKIPPED_STALE;
                    r.Reason = "MIGRE_REWIND";
                    r.Categories = ""; r.Attempts = 0;
                    migrated = true;
                }
            if (migrated) Save();
        }
        catch { }
    }

    private static void Save()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var r in Items)
                sb.Append(r.Utc.ToString("o", CultureInfo.InvariantCulture)).Append('|').Append(r.Team)
                  .Append('|').Append(r.Monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                  .Append('|').Append(r.File).Append('|').Append(r.State).Append('|').Append(r.Attempts)
                  .Append('|').Append(r.Categories).Append('|').Append(r.Reason)
                  .Append('|').Append(r.Rearms).Append('|').Append(r.Matches)
                  .Append('|').Append(r.Urgents).Append('\n');
            File.WriteAllText(Path(), sb.ToString(), Encoding.UTF8);
            _stamp = File.GetLastWriteTimeUtc(Path());
        }
        catch { }
    }

    private static Record Find(string team, DateTime monday)
    {
        foreach (var r in Items)
            if (r.Team == team && r.Monday.Date == monday.Date) return r;
        return null;
    }

    internal static void UpdateClock(DateTime today)
    {
        if (_lastGameDate != DateTime.MinValue)
        {
            var jump = (today - _lastGameDate).TotalDays;
            if (jump < 0)
            {
                // Vrai retour en arrière (reprise d'une sauvegarde antérieure) : les
                // enregistrements encore SENT deviennent stale, mais ne sont pas effacés.
                MarkAllStale("DATE_REGRESSION");
                SimRapide = false;
                _simLogged = false;
            }
            else if (jump >= 7)
            {
                SimRapide = true;
                if (!_simLogged)
                {
                    _simLogged = true;
                    AppendLog("SIM_RAPIDE: verification suspendue (semaine non observable par construction)");
                }
            }
            else if (jump > 0)
            {
                SimRapide = false;
                _simLogged = false;
            }
        }
        _lastGameDate = today;
    }

    // Écrit IMMÉDIATEMENT après l'envoi, avant toute vérification. Un changement de
    // date ne supprime jamais ce SENT : il ne peut que le faire transitionner.
    internal static void MarkSent(string team, DateTime monday, string file, string matches = "")
    {
        lock (Lock)
        {
            Load();
            var r = Find(team, monday);
            if (r == null)
            {
                r = new Record { Team = team ?? "", Monday = monday.Date };
                Items.Add(r);
            }
            // Autre programme pour la même semaine (match ajouté ou reporté), ou trace d'une
            // chronologie abandonnée : les séances apprises ne servent plus de référence
            if (r.File != (file ?? "") || r.State == RecState.SKIPPED_STALE) { r.Categories = ""; r.Attempts = 0; }
            r.File = file ?? "";
            if (!string.IsNullOrEmpty(matches)) r.Matches = matches;
            r.State = RecState.SENT;
            r.SentUtc = DateTime.UtcNow;
            r.Utc = r.SentUtc;
            r.Reason = "";
            Save();
        }
    }

    // Dernier programme enregistré pour cette équipe et cette semaine ("" : aucun)
    // v254 : fichier et état de la pose d'une semaine, pour « Cette semaine » (Semaine.cs)
    internal static (string fichier, string etat) Etat(string team, DateTime monday)
    {
        lock (Lock)
        {
            Load();
            var r = Find(team, monday);
            return r == null ? ("", "") : (r.File ?? "", r.State.ToString());
        }
    }

    internal static string SentFile(string team, DateTime monday)
    {
        lock (Lock)
        {
            Load();
            return Find(team, monday)?.File ?? "";
        }
    }

    internal static void MarkSkipped(string team, DateTime monday, string file, string reason)
    {
        lock (Lock)
        {
            Load();
            var r = Find(team, monday);
            if (r != null && r.State == RecState.SKIPPED_STALE && r.Reason == reason) return;
            if (r == null) { r = new Record { Team = team ?? "", Monday = monday.Date }; Items.Add(r); }
            r.File = file ?? "";
            r.State = RecState.SKIPPED_STALE;
            r.Reason = reason ?? "";
            r.Utc = DateTime.UtcNow;
            Save();
        }
    }

    // Vrai retour en arrière : on marque les enregistrements stale, on ne les efface pas.
    internal static void MarkAllStale(string reason)
    {
        lock (Lock)
        {
            Load();
            foreach (var r in Items)
                if (r.State == RecState.SENT)
                {
                    r.State = RecState.SKIPPED_STALE;
                    r.Reason = reason ?? "DATE_REGRESSION";
                    r.Utc = DateTime.UtcNow;
                }
            Save();
        }
    }

    // Partie (re)chargée : les traces restent lisibles, mais plus aucune référence apprise,
    // aucun essai compté ni aucun match retenu ne vient d'une autre partie.
    internal static void ForgetEvidence(string reason)
    {
        lock (Lock)
        {
            Load();
            foreach (var r in Items)
            {
                r.State = RecState.SKIPPED_STALE;
                r.Reason = reason ?? "";
                r.Categories = ""; r.Matches = "";
                r.Attempts = 0; r.Rearms = 0; r.Urgents = 0;
                r.Utc = DateTime.UtcNow;
            }
            _lastGameDate = DateTime.MinValue;
            SimRapide = false;
            _simLogged = false;
            if (Items.Count > 0) Save();
        }
    }

    internal static void ClearAll()
    {
        lock (Lock)
        {
            Items.Clear();
            _loaded = false;
            _lastGameDate = DateTime.MinValue;
            SimRapide = false;
            _simLogged = false;
            try { File.Delete(Path()); } catch { }
        }
    }

    // VII.51 : la preuve doit venir de CETTE semaine, jamais d'une autre semaine
    // ayant utilisé le même fichier (héritage inter-semaines = faux VERIFIED).
    private static string KnownCategories(string team, string file, DateTime monday)
    {
        string found = "";
        foreach (var r in Items)
            if (r.Team == team && r.File == file && r.Monday.Date == monday.Date &&
                r.State == RecState.VERIFIED && !string.IsNullOrEmpty(r.Categories)) found = r.Categories;
        return found;
    }

    private static void Finish(Record r, RecState state, string categories, string reason)
    {
        r.State = state;
        r.Categories = categories ?? r.Categories;
        r.Reason = reason ?? "";
        r.Utc = DateTime.UtcNow;
    }

    // Sonde indépendante du pipeline. Rate-limitée à 1 lecture/seconde/équipe.
    // Le calendrier n'est cherché (parcours de l'interface, coûteux) qu'au moment de relire une semaine.
    internal static void VerifyTeam(string team, Func<CalendarReference> findCalendar)
    {
        if (!KeepEnabled() || string.IsNullOrEmpty(team)) return;
        lock (Lock)
        {
            Load();
            if (!GameDate.Date.HasValue) return;
            var today = GameDate.Date.Value.Date;
            UpdateClock(today);
            var pending = new List<Record>();
            foreach (var r in Items)
                if (r.Team == team && r.State == RecState.SENT) pending.Add(r);
            foreach (var r in pending)
            {
                // Au-delà du dimanche : appliqué mais non observable. État NORMAL.
                if (today > r.Monday.AddDays(6))
                {
                    if (r.State != RecState.UNVERIFIABLE_SIM)
                    {
                        Finish(r, RecState.UNVERIFIABLE_SIM, null, "semaine depassee");
                        AppendLog("UNVERIFIABLE_SIM equipe=" + team + " semaine=" +
                                  r.Monday.ToString("yyyy-MM-dd") + " fichier=" + r.File);
                        Save();
                    }
                    continue;
                }
            }
            if (SimRapide) return;   // simulation rapide : on ne prétend pas vérifier
            // Une limite par équipe : commune à toutes, la première servie privait les suivantes
            if (NextRead.TryGetValue(team, out var next) && DateTime.UtcNow < next) return;
            if (!pending.Exists(r => r.State == RecState.SENT &&
                                     Phase10Rules.ReadyToRead((DateTime.UtcNow - r.SentUtc).TotalSeconds))) return;
            var calendar = findCalendar();
            if (calendar == null) return;
            NextRead[team] = DateTime.UtcNow.AddSeconds(1);
            foreach (var r in pending)
            {
                if (r.State != RecState.SENT) continue;
                // Laisser au jeu le temps d'appliquer : sinon on lirait encore l'ancienne semaine
                if (!Phase10Rules.ReadyToRead((DateTime.UtcNow - r.SentUtc).TotalSeconds)) continue;
                var acc = Phase10Verify.ReadQuick(calendar, r.Monday);
                // Les 7 jours lus doivent APPARTENIR au lundi de l'enregistrement.
                // Après un rewind, une référence périmée peut exposer une autre semaine :
                // sans ce contrôle, on compare les catégories de la mauvaise semaine.
                if (acc.DaysRead < 7 || acc.DatesOk < 7 || acc.Events == 0) continue;
                // Une vue qui ne montre que les matchs ne dit rien du programme : on attend
                if (!Phase10Rules.HasTraining(acc.Categories)) continue;
                var cat = Phase10Verify.CategoriesOf(acc);
                if (cat == "-") continue;
                if (string.IsNullOrEmpty(r.Categories))
                {
                    var known = KnownCategories(team, r.File, r.Monday);
                    if (!string.IsNullOrEmpty(known)) r.Categories = known;
                    else
                    {
                        // Aucune référence : seule une semaine qui ressemble à la famille du programme
                        // compte comme preuve ; sinon elle n'est ni confirmée ni réutilisée.
                        var verdict = Phase10Verify.Verdict(r.File, acc);
                        bool proven = verdict.StartsWith("CONFORME", StringComparison.Ordinal);
                        // Semaine qui ne permet pas de juger : ni confirmée ni signalée comme à vérifier
                        bool blind = verdict.StartsWith("NON_VERIFIABLE", StringComparison.Ordinal);
                        // v254g : programme personnel (contenu inconnu du module) : le nom du programme posé sur la semaine,
                        // lu dans le calendrier, fait la preuve s'il est celui du fichier envoyé. Pas encore lu, ou encore
                        // l'ancien programme : on relit pendant 20 s après l'envoi ; ensuite un autre nom, ou rien de lu,
                        // laisse le verdict d'avant.
                        if (blind)
                        {
                            var name = Phase10Verify.ScheduleName(calendar, r.Monday);
                            bool same = Phase10Rules.SameSchedule(r.File, name);
                            if (!same && Phase10Rules.WaitScheduleName((DateTime.UtcNow - r.SentUtc).TotalSeconds)) continue;
                            if (same)
                            {
                                proven = true; blind = false;
                                verdict = "CONFORME (nom du programme lu dans le calendrier : « " + name.Trim() + " »)";
                            }
                            else if (!string.IsNullOrWhiteSpace(name)) verdict += " ; programme lu dans le calendrier : « " + name.Trim() + " »";
                        }
                        Finish(r, proven ? RecState.VERIFIED : RecState.UNPROVEN, proven ? cat : "", proven ? "" : verdict);
                        AppendLog((proven ? "ASSIGNATION_APPLIQUEE" : blind ? "ASSIGNATION_NON_VERIFIABLE" : "ASSIGNATION_NON_PROUVEE") +
                                  " equipe=" + team + " semaine=" + r.Monday.ToString("yyyy-MM-dd") + " fichier=" + r.File +
                                  " categories=" + cat + " " + verdict + (proven || blind ? "" : " : vérifier l'écran Entraînement"));
                        Save();
                        continue;
                    }
                }
                if (r.Categories == cat)
                {
                    Finish(r, RecState.VERIFIED, cat, "");
                    AppendLog("KEEP_OK equipe=" + team + " semaine=" +
                              r.Monday.ToString("yyyy-MM-dd") + " categories=" + cat);
                }
                else
                {
                    bool last = r.Attempts + 1 >= MaxAttempts;
                    Finish(r, RecState.MISMATCH, r.Categories,
                           last ? "tentatives epuisees"
                                : "attendu=" + r.Categories + " observe=" + cat);
                    // Journalisé UNE SEULE fois, au passage à l'état terminal. L'ancienne
                    // version le réécrivait à chaque TakeMismatch (2,6 M lignes en 12 min).
                    AppendLog((last ? "KEEP_ABANDON" : "KEEP_MISMATCH") + " equipe=" + team +
                              " semaine=" + r.Monday.ToString("yyyy-MM-dd") + " fichier=" + r.File +
                              " attendu=" + r.Categories + " observe=" + cat +
                              " tentative=" + (r.Attempts + 1));
                }
                Save();
            }
        }
    }

    // Dépile les désaccords à réappliquer. Au-delà de MaxAttempts, l'état reste
    // terminal MISMATCH : aucune boucle de réapplication.
    internal static List<Record> TakeMismatch(string team)
    {
        var result = new List<Record>();
        if (!KeepEnabled()) return result;
        lock (Lock)
        {
            Load();
            foreach (var r in Items)
            {
                if (r.Team != team || r.State != RecState.MISMATCH) continue;
                if (r.Attempts >= MaxAttempts)
                {
                    // Déjà journalisé lors de la transition terminale dans VerifyTeam.
                    continue;
                }
                r.Attempts++;
                r.State = RecState.SENT;
                r.SentUtc = DateTime.UtcNow;
                r.Utc = r.SentUtc;
                result.Add(r);
            }
            // Appelé à chaque image pour l'équipe 1 : n'écrire que s'il y a un changement
            if (result.Count > 0) Save();
        }
        return result;
    }

    // VII.50 : le programme conseillé change avant la fin de la semaine (match ajouté
    // ou reporté). L'état terminal MISMATCH / tentatives epuisees est rouvert UNE fois
    // avec le nouveau fichier, uniquement avant le dimanche inclus.
    internal static Record RearmIfAdviceChanged(string team, DateTime monday, string advisedFile)
    {
        if (!KeepEnabled() || string.IsNullOrEmpty(team) || string.IsNullOrEmpty(advisedFile)) return null;
        lock (Lock)
        {
            Load();
            if (!GameDate.Date.HasValue) return null;
            var today = GameDate.Date.Value.Date;
            if (today > monday.AddDays(6)) return null;
            var r = Find(team, monday);
            if (r == null || r.State != RecState.MISMATCH ||
                !string.Equals(r.Reason, "tentatives epuisees", StringComparison.Ordinal)) return null;
            if (r.Rearms >= 1 || string.Equals(r.File, advisedFile, StringComparison.Ordinal)) return null;
            var old = r.File;
            r.Rearms++;
            r.File = advisedFile;
            r.Categories = "";
            r.Attempts = 0;
            r.State = RecState.SENT;
            r.SentUtc = DateTime.UtcNow;
            r.Utc = r.SentUtc;
            r.Reason = "FIXTURE_REARM";
            var mon = monday.ToString("yyyy-MM-dd");
            Phase10Journal.Forget(team, mon, old, "IMPORT");
            Phase10Journal.Forget(team, mon, old, "ASSIGN");
            Phase10Journal.Forget(team, mon, advisedFile, "IMPORT");
            Phase10Journal.Forget(team, mon, advisedFile, "ASSIGN");
            AppendLog("FIXTURE_REARM equipe=" + team + " semaine=" + mon +
                      " ancien=" + old + " nouveau=" + advisedFile);
            Save();
            return r;
        }
    }

    // VII.51 : changement de JOURS DE MATCH confirmé (M=), pas un simple changement de nom.
    // On ne consomme rien ici : le pipeline décide ensuite s'il doit réellement envoyer.
    internal static bool IsUrgentFixture(string team, DateTime monday, string matches)
    {
        if (!KeepEnabled() || string.IsNullOrEmpty(team) || string.IsNullOrEmpty(matches)) return false;
        lock (Lock)
        {
            Load();
            if (!GameDate.Date.HasValue) return false;
            if (GameDate.Date.Value.Date > monday.AddDays(6)) return false;
            var r = Find(team, monday);
            // VII.52 : le PREMIER envoi de la semaine n'est pas un changement de match.
            return r != null && !string.IsNullOrEmpty(r.Matches) && r.Urgents < 1 &&
                   !string.Equals(r.Matches, matches, StringComparison.Ordinal);
        }
    }

    internal static void ConsumeUrgentFixture(string team, DateTime monday, string matches)
    {
        lock (Lock)
        {
            Load();
            var r = Find(team, monday);
            if (r == null) return;
            r.Matches = matches;
            r.Urgents++;
            r.Utc = DateTime.UtcNow;
            AppendLog("URGENT_FIXTURE equipe=" + team + " semaine=" +
                      monday.ToString("yyyy-MM-dd") + " matchs=" + matches);
            Save();
        }
    }
}
