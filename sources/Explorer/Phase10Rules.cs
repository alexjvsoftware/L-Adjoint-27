// Entraînement automatique : règles pures (aucune dépendance au jeu), vérifiées par ReglesHarness.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace FM27Explorer;

internal static class Phase10Rules
{
    internal const string SamSam = "19 - Sam - Sam.fmf";
    internal const string DimDim = "07 - Dim - Dim.fmf";
    internal const string FullRest = "FULL REST.fmf";
    internal const string V1Youth = "V1 YOUTH - AlexJeuVideal.fmf";
    internal const string PhysicalYouth = "PHYSICAL YOUTH - AlexJeuVideal.fmf";
    // Programme des équipes semi-pro, à créer par le joueur sous ce nom exact
    internal const string SemiPro = "SEMI PRO.fmf";
    // v238 : autres programmes que le joueur crée lui-même, sous ces noms exacts. Moins de trois parties
    // entre tirets : l'index des semaines de match les ignore.
    internal const string SemiProPrep = "SEMI PRO PREPA.fmf";
    internal const string PreSeason1 = "PREPA SEM 1.fmf";
    internal const string PreSeason2 = "PREPA SEM 2.fmf";
    internal const string PreSeason36 = "PREPA SEM 3-6.fmf";
    internal const string MyYouth = "MON YOUTH.fmf";

    // v239a : programmes de prépa du pack « PREP - 4-6 Semaine » d'AlexJeuVideal (semaine 1, semaine 2, semaines 3 à 6).
    // Le fichier du pack est pris s'il est dans le dossier des programmes, sinon le programme du même rôle que le joueur
    // a créé lui-même (PREPA SEM 1, 2 et 3-6). Ces fichiers ne sont jamais rangés dans l'index des semaines de match.
    internal const string PackPrefix = "PREP - ";
    internal const string PackPreSeason1 = "PREP - Dim - SEM 1 - AJV.fmf";
    internal const string PackPreSeason2 = "PREP - Dim - SEM 2 - AJV.fmf";
    internal const string PackPreSeason36 = "PREP - Mer Dim - SEM 3-6 - AJV.fmf";

    // Teste la présence d'un fichier du dossier des programmes ; posé au démarrage du module (aucune dépendance au jeu ici)
    internal static Func<string, bool> PackExists;
    private static readonly Dictionary<string, (bool Exists, long At)> PackCache = new(StringComparer.OrdinalIgnoreCase);
    private const long PackCacheMs = 10000;

    internal static void ResetPackCache() { lock (PackCache) PackCache.Clear(); }

    private static string PackOr(string pack, string own)
    {
        if (PackExists == null) return own;
        return Exists(pack) ? pack : own;
    }

    // v241e : le fichier est-il dans le dossier des programmes ? (même mémoire de 10 s ; vrai quand rien ne permet de le savoir)
    internal static bool Exists(string file)
    {
        var probe = PackExists;
        if (probe == null || string.IsNullOrEmpty(file)) return true;
        long now = Environment.TickCount64;
        lock (PackCache)
        {
            if (!PackCache.TryGetValue(file, out var seen) || now - seen.At > PackCacheMs)
            {
                bool exists;
                try { exists = probe(file); } catch { exists = false; }
                PackCache[file] = seen = (exists, now);
            }
            return seen.Exists;
        }
    }

    // Modes à programme fixe. "" : le mode suit les matchs, est coupé ou n'est pas connu.
    internal static string FixedFile(string mode)
    {
        switch (mode)
        {
            case "physical": return PhysicalYouth;
            case "youth": return V1Youth;
            case "semipro": return SemiPro;
            case "semiprep": return SemiProPrep;
            case "prep1": return PackOr(PackPreSeason1, PreSeason1);
            case "prep2": return PackOr(PackPreSeason2, PreSeason2);
            case "prep36": return PackOr(PackPreSeason36, PreSeason36);
            case "myyouth": return MyYouth;
            default: return "";
        }
    }

    // v240 : prépa chaînée de l'équipe 1. Début et longueur (4, 5 ou 6 semaines) sont réglés à la main.
    // 6 semaines : SEM 1, SEM 2, puis SEM 3-6 quatre fois ; 5 semaines : la semaine 2 est sautée ; 4 semaines : les
    // semaines 1 et 2 sont sautées. Hors de la fenêtre de prépa, le style choisi reprend de lui-même.
    internal static readonly string[] PrepaLengths = { "4", "5", "6" };

    internal static DateTime PrepaFirstMonday(DateTime start)
    {
        var d = start.Date;
        int dow = ((int)d.DayOfWeek + 6) % 7;   // lundi = 0
        return dow == 6 ? d.AddDays(1) : d.AddDays(-dow);   // un dimanche ouvre la semaine suivante (« Dim - SEM 1 »)
    }

    // v254f : trêve de l'effectif. Le calendrier du jeu affiche un texte à la place des séances pendant la trêve (WeekOverrideText,
    // prouvé en jeu le 24/12/2026 : « Trêve de fin saison de l'effectif » sur la semaine du 22/06/2026, vide dès le 29/06). C'est la
    // présence d'un texte qui compte, pas le mot : la langue du jeu change. Semaines lues : celles des six semaines avant la semaine du
    // premier officiel, jusqu'à la semaine décidée comprise. overrideText : texte de la semaine ("" : séances normales ; null : pas
    // encore lu, unknown vaut alors vrai). Retour : lundi qui suit la dernière semaine en trêve ; MinValue : aucune trêve lue.
    internal static List<DateTime> TreveWeeks(DateTime firstOfficial, DateTime monday)
    {
        var weeks = new List<DateTime>();
        if (firstOfficial == DateTime.MinValue) return weeks;
        var official = firstOfficial.Date.AddDays(-(((int)firstOfficial.DayOfWeek + 6) % 7));
        for (var m = official.AddDays(-42); m <= monday.Date && m < official; m = m.AddDays(7)) weeks.Add(m);
        return weeks;
    }

    internal static DateTime AfterTreve(DateTime firstOfficial, DateTime monday, Func<DateTime, string> overrideText, out bool unknown)
    {
        unknown = false;
        var last = DateTime.MinValue;
        foreach (var m in TreveWeeks(firstOfficial, monday))
        {
            var text = overrideText?.Invoke(m);
            if (text == null) { unknown = true; continue; }
            if (text.Trim().Length > 0) last = m;
        }
        return last == DateTime.MinValue ? DateTime.MinValue : last.AddDays(7);
    }

    // Jours de match que le programme de chaque étape prévoit : aucun pour SEM 1 et SEM 2, mercredi et dimanche pour SEM 3-6
    private static bool PrepaDayAllowed(string mode, string day) =>
        mode == "prep36" && (day == "Mer" || day == "Dim");

    // Mode de prépa (prep1, prep2, prep36) de la semaine qui commence ce lundi ; "" : hors prépa ou semaine écartée.
    // matches : jours de match de la semaine (« Mer,Sam »). guard : une semaine avec un match hors des jours prévus
    // garde le programme du style (journal : why).
    internal static string PrepaMode(DateTime start, string weeks, DateTime monday, string matches, bool guard, out string why)
    {
        why = "";
        if (start == DateTime.MinValue) { why = "pas de date de début"; return ""; }
        if (Array.IndexOf(PrepaLengths, (weeks ?? "").Trim()) < 0) { why = "durée inconnue"; return ""; }
        int length = int.Parse(weeks.Trim());
        int n = (int)Math.Floor((monday.Date - PrepaFirstMonday(start)).TotalDays / 7.0);
        if (n < 0 || n >= length) { why = n < 0 ? "avant la prépa" : "prépa terminée"; return ""; }
        string mode;
        if (length == 6) mode = n == 0 ? "prep1" : n == 1 ? "prep2" : "prep36";
        else if (length == 5) mode = n == 0 ? "prep1" : "prep36";
        else mode = "prep36";
        why = "semaine " + (n + 1) + "/" + length + " de la prépa : " + mode;
        if (guard && !string.IsNullOrWhiteSpace(matches))
            foreach (var day in matches.Split(','))
                if (!PrepaDayAllowed(mode, day.Trim()))
                { why = "match le " + day.Trim() + " : jour non prévu par " + mode + " (garde), programme du style conservé"; return ""; }
        return mode;
    }

    // v254b : prépa calée sur le premier match officiel de la saison (Competition.IsFriendly lu dans la liste des matchs).
    // start : date réglée à la main (DateTime.MinValue : aucune) ; elle prime toujours sur l'automatique. firstOfficial : premier
    // match officiel de la saison (MinValue : pas encore lu). Sans date : les 6 semaines qui précèdent la semaine de ce match
    // (SEM 1, SEM 2, SEM 3-6 quatre fois). Avec une date : de cette date jusqu'à ce match, six semaines au plus (une date d'une
    // saison passée ne fait donc rien) ; 5 semaines : SEM 2 sautée, 4 ou moins : SEM 3-6 seulement. Dès la semaine du premier match officiel, la saison
    // (le style choisi) reprend. semiPro : SEMI PRO PREPA pour toutes les semaines de la prépa.
    // v254f : afterTreve : lundi de la première semaine sans trêve de l'effectif avant le premier officiel (Phase10Rules.AfterTreve ;
    // MinValue : aucune trêve lue, règle d'avant). Sans date à la main, la prépa part de cette semaine quand elle tombe après le début
    // des six semaines : 5 semaines, SEM 2 sautée ; 4 ou moins, SEM 3-6, comme une date à la main. La date à la main prime toujours.
    internal static string PrepaWeek(DateTime start, DateTime firstOfficial, DateTime monday, string matches, bool guard, bool semiPro, out string why,
                                     DateTime afterTreve = default)
    {
        why = "";
        bool manual = start != DateTime.MinValue;
        if (firstOfficial == DateTime.MinValue)
        {
            if (!manual) { why = "premier match officiel pas encore lu"; return ""; }
            var m = PrepaMode(start, "6", monday, matches, guard, out why);   // date à la main, match officiel inconnu : six semaines
            return semiPro && m.Length > 0 ? "semiprep" : m;
        }
        var official = firstOfficial.Date.AddDays(-(((int)firstOfficial.DayOfWeek + 6) % 7));   // lundi de la semaine du match
        monday = monday.Date;
        if (monday >= official) { why = "saison : premier match officiel le " + firstOfficial.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture); return ""; }
        var first = manual ? PrepaFirstMonday(start) : official.AddDays(-42);
        bool treve = false;
        if (!manual && afterTreve != DateTime.MinValue)
        {
            var after = afterTreve.Date.AddDays(-(((int)afterTreve.DayOfWeek + 6) % 7));
            if (after > first) { first = after; treve = true; }
        }
        if (manual && first >= official) { why = "date de début réglée à la main après le premier match officiel"; return ""; }
        if (treve && first >= official) { why = "trêve de l'effectif jusqu'à la semaine du premier match officiel : pas de prépa"; return ""; }
        int n = (int)Math.Floor((monday - first).TotalDays / 7.0);
        if (n < 0) { why = "avant la prépa"; return ""; }
        if (n >= 6) { why = "prépa terminée"; return ""; }
        int length = Math.Min(6, (int)Math.Round((official - first).TotalDays / 7.0));
        string mode;
        if (semiPro) mode = "semiprep";
        else if (length >= 6) mode = n == 0 ? "prep1" : n == 1 ? "prep2" : "prep36";
        else if (length == 5) mode = n == 0 ? "prep1" : "prep36";
        else mode = "prep36";
        why = "semaine " + (n + 1) + "/" + length + " de la prépa " + (manual ? "(date réglée à la main)" : treve ? "(automatique, après la trêve)" : "(automatique)") + " : " + mode;
        if (guard && !semiPro && !string.IsNullOrWhiteSpace(matches))
            foreach (var day in matches.Split(','))
                if (!PrepaDayAllowed(mode, day.Trim()))
                { why = "match le " + day.Trim() + " : jour non prévu par " + mode + " (garde), programme du style conservé"; return ""; }
        return mode;
    }

    // v243h : ce qui fait repartir l'envoi quand il change : les deux lignes du conseil et les deux programmes retenus.
    // "" : conseil trop court pour être lu.
    internal static string DispatchKey(string[] advice, string file0, string file1) =>
        advice == null || advice.Length < 3 ? "" : advice[1] + "|" + advice[2] + "|" + file0 + "|" + file1;

    // Programme dont le module ne sait rien du contenu : ajouté en v238 et écrit par le joueur, ou fourni par le pack de prépa
    internal static bool Personal(string file)
    {
        foreach (var own in new[] { SemiProPrep, PreSeason1, PreSeason2, PreSeason36, MyYouth, PackPreSeason1, PackPreSeason2, PackPreSeason36 })
            if (string.Equals(file, own, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // v238 : style des programmes qui suivent les matchs. « fulldev » prend les fichiers dont le nom
    // commence par « DEV », tout autre réglage prend les autres.
    internal const string FullDevPrefix = "DEV ";

    internal static string StylePrefix(string style) =>
        string.Equals((style ?? "").Trim(), "fulldev", StringComparison.OrdinalIgnoreCase) ? FullDevPrefix : "";

    // v241c : style d'une semaine du calendrier. « fulldev » : le fichier « DEV … » de même numéro ; « efficacite » : le même sans « DEV ».
    // Le fichier de l'autre style doit exister et ne pas être refusé, sinon le fichier d'origine reste.
    internal static string RestyleFile(string file, string style, Func<string, bool> exists)
    {
        if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(style) || exists == null) return file;
        bool dev = file.StartsWith(FullDevPrefix, StringComparison.OrdinalIgnoreCase);
        string wanted = string.Equals(style, "fulldev", StringComparison.OrdinalIgnoreCase) ? (dev ? file : FullDevPrefix + file)
                      : string.Equals(style, "efficacite", StringComparison.OrdinalIgnoreCase) ? (dev ? file.Substring(FullDevPrefix.Length) : file)
                      : file;
        if (wanted == file) return file;
        return !IsRefused(wanted) && exists(wanted) ? wanted : file;
    }

    // Range un fichier du dossier schedules sous sa clé s'il appartient au style choisi ; le premier gagne
    internal static void AddToIndex(IDictionary<string, string> index, string path, string prefix)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (IsRefused(Path.GetFileName(path))) return;
        if (name.StartsWith(PackPrefix, StringComparison.OrdinalIgnoreCase)) return;   // v239a : prépa du pack, pas une semaine de match
        if (name.StartsWith(FullDevPrefix, StringComparison.OrdinalIgnoreCase) != (prefix == FullDevPrefix)) return;
        var parts = name.Split('-');
        if (parts.Length < 3) return;
        var matches = new List<string>();
        for (int i = 2; i < parts.Length; i++) matches.Add(parts[i].Trim());
        var key = Key(parts[1].Trim(), matches);
        if (!index.ContainsKey(key)) index[key] = Path.GetFileName(path);
    }

    // Entraînement automatique d'une équipe : « off » le coupe pour cette équipe seulement
    internal static bool TeamEnabled(string mode) => (mode ?? "").Trim() != "off";

    // Texte d'une séance du calendrier d'entraînement qui désigne un match (« Match Practice » est une séance)
    internal static bool IsMatchLabel(string text) =>
        string.Equals((text ?? "").Trim(), "Match", StringComparison.OrdinalIgnoreCase);

    // v240 : texte d'événement à noter dans PHASE10_SEANCES_INCONNUES.txt, ou null s'il n'en est pas un : rencontres (« A v B »),
    // données encodées (longue suite sans espace mêlant majuscules, minuscules et chiffres ou signes), lignes démesurées
    internal static string UnknownSessionLine(IList<string> texts)
    {
        if (texts == null || texts.Count == 0) return null;
        foreach (var t in texts)
        {
            if (string.IsNullOrWhiteSpace(t) || t.Length > 80) return null;
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"\s(v|vs|contre)\s", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return null;
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"[A-Za-z0-9+/=_\-]{40,}")) return null;
        }
        var line = string.Join(" / ", texts);
        return line.Length > 200 ? null : line;
    }

    // 1re équipe, équipe 2 (B / réserve), jeunes (U18 à U23 et toute autre équipe du club)
    internal enum Category { First, Second, Youth }

    internal static Category CategoryOf(int teamType) =>
        teamType == 0 ? Category.First : teamType == 16 ? Category.Second : Category.Youth;

    internal static string DayFr(DayOfWeek d)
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

    // Clé du pack : « dernier match de la semaine précédente | matchs de la semaine (ordre alphabétique) »
    internal static string Key(string last, IEnumerable<string> matches)
    {
        var days = new List<string>(matches);
        days.Sort(StringComparer.Ordinal);
        return last + "|" + string.Join(",", days);
    }

    // Programme du pack pour une semaine. Quand le dernier match tombe en semaine (lundi à vendredi)
    // et qu'aucun programme n'existe pour ce jour, on prend celui qui part du samedi, avec les mêmes
    // matchs. "" : aucun programme ne convient.
    internal static string Resolve(IReadOnlyDictionary<string, string> index, string last,
                                   IReadOnlyCollection<string> matches, out string why, string prefix = "")
    {
        var file = ResolveCore(index, last, matches, out why, prefix);
        if (file.Length > 0 && IsRefused(file))
        {
            why = "programme refusé (nom interne différent du nom du fichier) : " + file;
            return "";
        }
        return file;
    }

    // v238d : programmes que le jeu a importés sous un autre nom que celui du fichier. Le module ne
    // peut pas les retrouver dans « Programmes personnalisés » ; les importer encore les mettrait en
    // double à chaque semaine. Ils sont écartés (voir Phase10Refusals pour la mémoire sur disque).
    private static readonly HashSet<string> Refused = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object RefusedGate = new();
    // Change à chaque refus : les index construits avant doivent être refaits
    internal static int RefusedVersion;

    internal static bool IsRefused(string file)
    {
        if (string.IsNullOrEmpty(file)) return false;
        lock (RefusedGate) return Refused.Contains(file);
    }

    internal static bool AddRefused(string file)
    {
        if (string.IsNullOrEmpty(file)) return false;
        lock (RefusedGate)
        {
            if (!Refused.Add(file)) return false;
            RefusedVersion++;
            return true;
        }
    }

    internal static void ClearRefused()
    {
        lock (RefusedGate) { if (Refused.Count == 0) return; Refused.Clear(); RefusedVersion++; }
    }

    // Surveille un import que le module vient d'envoyer : si, après un délai raisonnable, la liste
    // des programmes personnalisés (lisible) ne contient toujours pas le nom du fichier, le nom écrit
    // dans le fichier n'est pas celui du fichier.
    internal sealed class ImportWatch
    {
        internal const long WaitMs = 8_000;
        internal const int Misses = 3;
        private readonly Dictionary<string, (long At, int Missed)> _sent = new(StringComparer.OrdinalIgnoreCase);

        // À l'envoi réel de l'import (le premier compte)
        internal void Sent(string file, long nowMs)
        {
            if (!string.IsNullOrEmpty(file) && !_sent.ContainsKey(file)) _sent[file] = (nowMs, 0);
        }

        // Le programme est dans la liste : tout va bien
        internal void Seen(string file) { if (file != null) _sent.Remove(file); }

        // À chaque lecture lisible de la liste où le nom manque. true : refuser le fichier.
        // Sans envoi connu de ce module (import d'une autre session, effacement par le joueur), jamais.
        internal bool Absent(string file, long nowMs)
        {
            if (string.IsNullOrEmpty(file) || !_sent.TryGetValue(file, out var s)) return false;
            s.Missed++;
            _sent[file] = s;
            return s.Missed >= Misses && nowMs - s.At >= WaitMs;
        }
    }

    private static string ResolveCore(IReadOnlyDictionary<string, string> index, string last,
                                      IReadOnlyCollection<string> matches, out string why, string prefix)
    {
        // Semaine sans match : comme avec un match le samedi, en partant du dernier match joué
        // (après un dimanche : « Dim - Sam »). Sans programme pour ce jour : le Sam-Sam du style choisi.
        if (matches.Count == 0)
        {
            var saturday = Resolve(index, last, new[] { "Sam" }, out _, prefix);
            why = "aucun match (compte comme un match le samedi)";
            return saturday.Length > 0 ? saturday : prefix + SamSam;
        }
        // FULL REST est commun aux deux styles
        if (index.TryGetValue(Key(last, matches), out var file)) { why = "correspondance directe"; return file; }
        if (last != "Sam" && last != "Dim" && index.TryGetValue(Key("Sam", matches), out file))
        { why = "dernier match " + last + " : programme partant du samedi"; return file; }
        if (matches.Count >= 3) { why = "repos complet"; return FullRest; }
        why = "CLE_ABSENTE " + Key(last, matches);
        return "";
    }

    internal sealed class Week
    {
        internal string File = "", Matches = "", Why = "";
        internal bool Known;   // false : les matchs de la semaine n'ont pas pu être lus
    }

    // Jours de match d'une semaine, dans l'ordre : "Mer,Sam"
    internal static string WeekDays(IReadOnlyCollection<DateTime> dates, DateTime monday)
    {
        var days = new SortedSet<DateTime>();
        foreach (var d in dates)
            if (d.Date >= monday && d.Date < monday.AddDays(7)) days.Add(d.Date);
        var names = new List<string>();
        foreach (var d in days) names.Add(DayFr(d.DayOfWeek));
        return string.Join(",", names);
    }

    // Matchs d'une semaine après lecture du calendrier d'entraînement. Relue en entier, la semaine est
    // celle du calendrier : un match déplacé que la liste montre encore à son ancienne date disparaît.
    // Sinon la liste et ce qui a pu être lu sont réunis.
    internal static void ApplyCalendar(List<DateTime> dates, IReadOnlyCollection<DateTime> read,
                                       DateTime monday, bool observed)
    {
        var end = monday.AddDays(7);
        if (observed) dates.RemoveAll(d => d.Date >= monday && d.Date < end);
        foreach (var d in read) if (!dates.Contains(d.Date)) dates.Add(d.Date);
    }

    // Chronologie à reprendre de zéro : première date lue, retour en arrière ou saut de plus de 120 jours.
    // Sans date de jeu (menu principal, chargement) on ne conclut rien : à la première installation,
    // sans état enregistré, la remise à zéro repartait à chaque image (7 160 lignes au journal).
    internal static bool NewTimeline(DateTime today, DateTime saved) =>
        today != DateTime.MinValue && (saved == DateTime.MinValue || today < saved || (today - saved).TotalDays > 120);

    // Délai laissé au jeu après un envoi avant de relire la semaine : sinon on lirait encore l'ancienne
    internal static bool ReadyToRead(double secondsSinceSent) => secondsSinceSent >= 5;

    // v254g : le programme posé porte-t-il le nom du fichier envoyé ? (« PREP - Dim - SEM 1 - AJV.fmf » et le nom lu dans le
    // calendrier « PREP - Dim - SEM 1 - AJV »). Casse et espaces autour ignorés ; un nom vide ou différent ne prouve rien.
    internal static bool SameSchedule(string file, string scheduleName)
    {
        if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(scheduleName)) return false;
        var f = file.Trim();
        if (f.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase)) f = f.Substring(0, f.Length - 4);
        return string.Equals(f.Trim(), scheduleName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    // v254g : un programme personnel dont le nom n'est pas encore lu : on relit pendant 20 s après l'envoi avant de conclure
    internal static bool WaitScheduleName(double secondsSinceSent) => secondsSinceSent < 20;

    // Une relecture de semaine ne dit quelque chose du programme posé que si elle contient des séances
    // d'entraînement : certaines vues du jeu ne montrent que les matchs.
    internal static bool HasTraining(IReadOnlyDictionary<string, int> categories)
    {
        if (categories == null) return false;
        foreach (var name in new[] { "TU", "PREP", "DEV", "PHYS" })
            if (categories.TryGetValue(name, out var n) && n > 0) return true;
        return false;
    }

    // Tous les matchs de la liste sont antérieurs à la semaine
    internal static bool Ended(IReadOnlyCollection<DateTime> listed, DateTime monday)
    {
        if (listed == null || listed.Count == 0) return false;
        foreach (var d in listed) if (d.Date >= monday) return false;
        return true;
    }

    // Liste de matchs restée identique assez longtemps pour ne plus être en cours de chargement
    internal sealed class ListWatch
    {
        internal const int StableMs = 10000;
        private string _signature = "";
        private long _since;

        internal bool Observe(IReadOnlyCollection<DateTime> listed, long nowMs)
        {
            if (listed == null || listed.Count == 0) return false;
            var days = new List<long>();
            foreach (var d in listed) days.Add(d.Date.Ticks);
            days.Sort();
            var signature = string.Join(",", days);
            if (signature != _signature) { _signature = signature; _since = nowMs; return false; }
            return nowMs - _since >= StableMs;
        }
    }

    // Semaine d'une équipe suivant les matchs, avec les mêmes règles que la première équipe.
    // dates : matchs retenus (liste de l'équipe, corrigée par le calendrier d'entraînement) ;
    // listed : matchs de la liste de l'équipe seule ; observed : les 7 jours de la semaine ont été
    // relus dans le calendrier d'entraînement ; settled : la liste est stable. Réservé aux équipes
    // autres que la première, dont les amicaux s'arrangent au fil de la saison : une liste stable
    // arrêtée avant la semaine veut alors dire qu'aucun match n'est prévu.
    internal static Week Decide(IReadOnlyDictionary<string, string> index, IReadOnlyCollection<DateTime> dates,
                                IReadOnlyCollection<DateTime> listed, DateTime monday, bool observed,
                                bool settled = false, string prefix = "")
    {
        var week = new Week();
        bool ended = !observed && settled && Ended(listed, monday);
        if (!observed && !ended && !Covers(listed, monday)) { week.Why = "matchs non lus"; return week; }
        week.Known = true;
        week.Matches = WeekDays(dates, monday);
        var lastDate = DateTime.MinValue;
        foreach (var d in dates)
            if (d.Date >= monday.AddDays(-7) && d.Date < monday && d.Date > lastDate) lastDate = d.Date;
        var matches = week.Matches.Length == 0 ? new string[0] : week.Matches.Split(',');
        string last = lastDate == DateTime.MinValue ? "Sam" : DayFr(lastDate.DayOfWeek);
        week.File = Resolve(index, last, matches, out var why, prefix);
        week.Why = "L=" + last + " " + why + (ended ? " (aucun match prevu apres la liste)" : "");
        return week;
    }

    // La liste de matchs de l'équipe permet-elle de juger la semaine ? Elle doit aller au moins
    // jusqu'à elle (sinon « pas de match » ne prouve rien). Qu'elle ne commence qu'après est normal
    // en début de saison (aucun match avant) ; au-delà d'un mois, c'est une liste d'une autre saison.
    internal static bool Covers(IReadOnlyCollection<DateTime> listed, DateTime monday)
    {
        if (listed == null || listed.Count < 3) return false;
        DateTime low = DateTime.MaxValue, high = DateTime.MinValue;
        foreach (var d in listed)
        {
            if (d < low) low = d;
            if (d > high) high = d;
        }
        return low.Date <= monday.AddDays(30) && high.Date >= monday;
    }

    // Liste des programmes personnalisés illisible (vide juste après un chargement, ou catégorie introuvable) :
    // ce n'est pas la preuve que le programme manque, et l'importer alors peut le mettre en double.
    // Trois lectures, à 10 s d'intervalle, avant de le traiter comme absent.
    internal sealed class LibraryDoubt
    {
        internal const int Reads = 3;
        internal const long PauseMs = 10_000;
        // Au-delà, l'ancien compte ne vaut plus (autre partie, autre moment)
        internal const long ForgetMs = 120_000;
        private readonly Dictionary<string, (int Count, long Next)> _seen = new(StringComparer.OrdinalIgnoreCase);

        // true : pause en cours, ne pas relire encore
        internal bool Resting(string file, long nowMs) => _seen.TryGetValue(file, out var s) && nowMs < s.Next;

        // À chaque lecture illisible. true : relire plus tard ; false : assez d'essais, le traiter comme absent
        internal bool Again(string file, long nowMs)
        {
            int count = _seen.TryGetValue(file, out var s) && nowMs - s.Next < ForgetMs ? s.Count + 1 : 1;
            if (count >= Reads) { _seen.Remove(file); return false; }
            _seen[file] = (count, nowMs + PauseMs);
            return true;
        }

        internal void Known(string file) => _seen.Remove(file);
    }

    // Relire les matchs d'une semaine parcourt l'arbre de l'interface (9 à 16 ms, mesure du 04/12) :
    // une lecture complète est réutilisée quelques secondes, tant que ni la date du jeu ni la liste des
    // matchs de cette semaine ne changent. La vérification des semaines posées ne s'en sert pas.
    internal sealed class CalendarReads
    {
        internal const int KeepMs = 10000;
        // Juste après un nouveau jour, le calendrier peut suivre avec retard : rien n'est retenu
        internal const int SettleMs = 5000;
        private readonly Dictionary<(long Team, long Session, DateTime Monday), (string Listed, long At, List<DateTime> Days)> _weeks = new();
        private readonly object _gate = new();
        private DateTime _day;
        private long _since;

        private void Follow(DateTime day, long nowMs)
        {
            if (day.Date == _day) return;
            _day = day.Date; _since = nowMs; _weeks.Clear();
        }

        internal bool TryGet(long team, long session, DateTime monday, DateTime day, string listed, long nowMs, out List<DateTime> days)
        {
            lock (_gate)
            {
                Follow(day, nowMs);
                days = null;
                if (!_weeks.TryGetValue((team, session, monday.Date), out var kept)) return false;
                if (kept.Listed != (listed ?? "") || nowMs - kept.At >= KeepMs) return false;
                days = new List<DateTime>(kept.Days);
                return true;
            }
        }

        // À n'appeler qu'avec une semaine relue en entier
        internal void Keep(long team, long session, DateTime monday, DateTime day, string listed, long nowMs, List<DateTime> read)
        {
            lock (_gate)
            {
                Follow(day, nowMs);
                if (nowMs - _since < SettleMs) return;
                _weeks[(team, session, monday.Date)] = (listed ?? "", nowMs, new List<DateTime>(read));
            }
        }

        internal void Clear(long nowMs)
        {
            lock (_gate) { _weeks.Clear(); _since = nowMs; }
        }
    }

    // Dernière lecture complète du calendrier d'entraînement, semaine par semaine. Le calendrier
    // n'est lisible que par moments (écran ouvert) : sans mémoire, le programme irait et viendrait.
    // Une lecture retenue ne vaut plus dès que la liste des matchs de cette semaine change.
    internal sealed class CalendarMemory
    {
        private readonly Dictionary<DateTime, KeyValuePair<string, List<DateTime>>> _weeks = new();

        internal List<DateTime> Week(DateTime monday, List<DateTime> read, ref bool observed, string listedDays)
        {
            if (observed)
            {
                _weeks[monday.Date] = new KeyValuePair<string, List<DateTime>>(listedDays ?? "", new List<DateTime>(read));
                return read;
            }
            if (!_weeks.TryGetValue(monday.Date, out var known)) return read;
            if (known.Key != (listedDays ?? "")) { _weeks.Remove(monday.Date); return read; }
            observed = true;
            return known.Value;
        }

        internal void Clear() => _weeks.Clear();
    }

    // Lecture des semaines du calendrier étalée sur plusieurs images (v233) : une semaine que l'écran ne montre
    // pas coûte des centaines de millisecondes, et les trois étaient lues dans la même image. Après BudgetMs de
    // lecture dans une image, les semaines restantes attendent la suivante ; celles déjà lues sont conservées
    // jusqu'à la fin de la passe, qui repart de zéro si la demande change ou si elle traîne.
    internal sealed class CalendarPass
    {
        internal const int BudgetMs = 40, MaxAgeMs = 5000;
        private readonly Dictionary<DateTime, (List<DateTime> Days, bool Observed)> _read = new();
        private string _key;
        private long _started, _spent;
        private int _frame = int.MinValue;

        private bool _open;

        // Des semaines restent à lire, et la passe n'a pas traîné : à reprendre à l'image suivante
        internal bool Waiting(long nowMs) => _open && nowMs - _started < MaxAgeMs;

        internal void Open(string key, long nowMs)
        {
            if (Waiting(nowMs) && key == _key) return;
            _read.Clear();
            _key = key;
            _started = nowMs;
            _open = true;
        }

        internal bool TryGet(DateTime monday, out List<DateTime> days, out bool observed)
        {
            if (_read.TryGetValue(monday.Date, out var known)) { days = new List<DateTime>(known.Days); observed = known.Observed; return true; }
            days = null;
            observed = false;
            return false;
        }

        // Encore du temps pour lire dans cette image
        internal bool MayRead(int frame) => frame != _frame || _spent < BudgetMs;

        internal void Read(DateTime monday, List<DateTime> days, bool observed, int frame, long spentMs)
        {
            if (frame != _frame) { _frame = frame; _spent = 0; }
            _spent += spentMs;
            _read[monday.Date] = (new List<DateTime>(days), observed);
        }

        // Passe terminée ou abandonnée ; le temps déjà pris dans l'image reste compté
        internal void Close()
        {
            _read.Clear();
            _open = false;
        }
    }

    // Chargement de partie : première lecture depuis le lancement du jeu, puis tout changement
    // d'identifiant de partie resté stable quelques secondes.
    internal sealed class LoadWatch
    {
        internal const int StableMs = 3000;
        private bool _seen;
        private long _candidate, _since;
        internal long Current { get; private set; }

        internal bool Observe(long session, long nowMs)
        {
            if (!_seen) { _seen = true; Current = session; return true; }
            if (session == 0 || session == Current) { _candidate = 0; return false; }
            // Identifiant lisible un peu après la première lecture : même partie
            if (Current == 0) { Current = session; return false; }
            if (session != _candidate) { _candidate = session; _since = nowMs; return false; }
            if (nowMs - _since < StableMs) return false;
            Current = session; _candidate = 0;
            return true;
        }
    }
}
