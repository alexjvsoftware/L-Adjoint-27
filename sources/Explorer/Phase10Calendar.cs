// Calendrier des programmes (v240), côté jeu : lit fm27_calendrier.txt (phases par dates, voir Shared/CalendrierPhases.cs)
// et dit quel programme une équipe doit suivre une semaine donnée. Le module n'envoie rien lui-même ici : les chemins
// d'envoi existants (équipe 1 : Phase10Apply ; équipe 2 et jeunes : Phase10Teams) reçoivent simplement un programme
// différent pour les semaines couvertes. Sans phase, rien ne change. Écrit aussi fm27_carriere.txt (carrière vue) pour la fenêtre.
using System;
using System.Collections.Generic;
using System.IO;
using FMAlexjvScoutMt;

namespace FM27Explorer;

internal static class Phase10Calendar
{
    private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, CalendarPhases.FileName);
    private static CalendarFile _file = new CalendarFile();
    private static long _stamp = -1, _length = -1, _checkedAt;
    private static readonly HashSet<string> Logged = new(StringComparer.Ordinal);
    private static string _careerWritten = "";

    // Appelé à chaque image : garde la carrière vue dans fm27_carriere.txt (lue par la fenêtre pour proposer les phases de cette carrière)
    internal static void Tick()
    {
        try
        {
            var career = NoteAuto.CareerNow();
            ColonneSettings.UseCareer(career, Environment.TickCount64);   // v254 : réglages d'entraînement de cette carrière
            if (career.Length == 0 || career == _careerWritten) return;
            File.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, CalendarPhases.CareerFileName), "carriere=" + career + "\n");
            _careerWritten = career;
        }
        catch { }
    }

    // Phases en place, relues quand le fichier change (au plus toutes les 2 s)
    internal static CalendarFile Current()
    {
        long now = Environment.TickCount64;
        if (now - _checkedAt < 2000 && _stamp != -1) return _file;
        _checkedAt = now;
        try
        {
            var info = new FileInfo(FilePath);
            long stamp = info.Exists ? info.LastWriteTimeUtc.Ticks : 0, length = info.Exists ? info.Length : 0;
            if (stamp == _stamp && length == _length) return _file;
            var next = info.Exists ? CalendarPhases.Parse(Lecture.Lignes(FilePath)) : new CalendarFile();
            _stamp = stamp; _length = length; _file = next;
            Logged.Clear();
            foreach (var refused in next.Refused) Plugin.L?.LogWarning("CALENDRIER refusé : " + refused);
            if (next.Phases.Count > 0) Plugin.L?.LogMessage("CALENDRIER : " + next.Phases.Count + " phase(s) lue(s), " + next.Refused.Count + " refusée(s).");
        }
        catch (Exception e) when (Lecture.Absent(e)) { _stamp = 0; _length = 0; _file = new CalendarFile(); }
        catch (Exception e) { Plugin.L?.LogWarning("CALENDRIER : fichier illisible pour l'instant : " + e.Message); }
        return _file;
    }

    // v241c : fichier d'une semaine de match remis dans le style de la phase du calendrier (Dev Meta ou Belle fiche), s'il y en a un
    // et si le fichier de l'autre style existe. Sans phase, sans style ou sans fichier de l'autre style : le fichier d'origine.
    internal static string Restyle(string team, DateTime monday, string file)
    {
        try
        {
            if (string.IsNullOrEmpty(file)) return file;
            var current = Current();
            if (current.Phases.Count == 0) return file;
            var phase = CalendarPhases.Find(current.Phases, NoteAuto.CareerNow(), team, monday);
            if (phase == null || phase.Mode != "matches" || string.IsNullOrEmpty(phase.Style)) return file;
            var other = Phase10Rules.RestyleFile(file, phase.Style, name => File.Exists(Path.Combine(Phase10PackPath.DirectoryPath, name)));
            string key = team + "|" + monday.ToString("yyyy-MM-dd") + "|style|" + phase.Style + "|" + file;
            if (Logged.Add(key))
                Plugin.L?.LogMessage("CALENDRIER équipe " + team + " semaine du " + monday.ToString("yyyy-MM-dd") + " : style " + phase.Style + " : " +
                                     (other == file ? file + " (pas de fichier de l'autre style, ou déjà dans ce style)" : file + " -> " + other) + ".");
            return other;
        }
        catch { return file; }
    }

    // Programme du calendrier pour cette équipe (« 1 », « 2 » ou « jeunes ») la semaine du lundi donné ; "" : aucune phase,
    // ou programme refusé par le module (alors le comportement habituel continue, et la raison est journalisée)
    internal static string ModeFor(string team, DateTime monday)
    {
        var file = Current();
        if (file.Phases.Count == 0) return "";
        var phase = CalendarPhases.Find(file.Phases, NoteAuto.CareerNow(), team, monday);
        if (phase == null) return "";
        var fixedFile = Phase10Rules.FixedFile(phase.Mode);
        string key = team + "|" + monday.ToString("yyyy-MM-dd") + "|" + phase.Mode;
        if (fixedFile.Length > 0 && Phase10Rules.IsRefused(fixedFile))
        {
            if (Logged.Add(key + "|refus")) Plugin.L?.LogWarning("CALENDRIER équipe " + team + " semaine du " + monday.ToString("yyyy-MM-dd") + " : programme refusé (" + fixedFile + "), comportement habituel gardé.");
            return "";
        }
        if (Logged.Add(key))
            Plugin.L?.LogMessage("CALENDRIER équipe " + team + " semaine du " + monday.ToString("yyyy-MM-dd") + " : " + phase.Mode +
                                 " (phase du " + CalendarPhases.DateText(phase.Start) + " au " + CalendarPhases.DateText(phase.End) + ", ligne " + phase.Line + ").");
        return phase.Mode;
    }
}
