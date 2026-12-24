// Calcul des notes dans le jeu, et automatiquement chaque semaine de jeu.
//
//   GameDate : date du jeu, lue en écoutant les canaux de l'interface (CurrentGameDate…).
//   Anchor   : nœuds de l'interface auxquels accrocher nos lectures. Tout nœud « Person » affiché convient
//              (liste, effectif, fiche joueur) ; sinon on essaie un nœud qui ne disparaît pas (« Human »…).
//   NoteAuto : après chaque extraction complète (F9 ou automatique), calcul des notes (NoteEngine, sur un fil
//              à part) et des étoiles d'entraînement des préparateurs (StaffEngine), puis rechargement des colonnes. Chaque semaine de jeu (jour réglable), quand la partie est
//              arrêtée depuis quelques secondes, l'extraction est lancée toute seule.
//
// Réglages : BepInEx/config/fm27explorer_notes.txt (créé au premier lancement).
// État      : BepInEx/config/fm27_notes_etat.txt (date du jeu de la dernière extraction réussie).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FM.GamePlugin;
using FM27Note;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Core;
using SI.Interop;
using DateTime = System.DateTime;
using TypedValue = SI.Core.TypedValue;

namespace FM27Explorer;

// ─────────────────────────────────────────────────────────────────────────────
// Date du jeu
// ─────────────────────────────────────────────────────────────────────────────
internal static class GameDate
{
    // Sources utilisées pour décider (par ordre de préférence) ; les autres sont seulement notées dans le log
    private static readonly string[] Sources = { "CurrentGameDate", "CurrentGameDateString" };
    private static readonly string[] Discovery = { "HumanCalendarDate", "FixturesCurrentDate", "TransferListCurrentDate" };

    private static Dictionary<uint, string> _ids;
    private static readonly Dictionary<ulong, string> UiKeys = new();     // canal de l'interface -> propriété
    private static readonly Dictionary<string, string> Latest = new();    // propriété -> dernière valeur
    private static readonly HashSet<string> Logged = new();

    public static DateTime? Date { get; private set; }
    public static string Text { get; private set; } = "";
    public static string Source { get; private set; } = "";
    public static DateTime LastChange { get; private set; } = DateTime.MinValue;
    public static bool Watching => UiKeys.Count > 0;

    public static void OnUiOpenChannel(InteropReference reference, uint prop, ulong key)
    {
        if (_ids == null)
        {
            _ids = new Dictionary<uint, string>();
            try
            {
                foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
                    if (kv.Value?.Name is string n && (Sources.Contains(n) || Discovery.Contains(n))) _ids[kv.Key] = n;
            }
            catch (Exception e) { Plugin.L.LogWarning("Date du jeu : identifiants : " + e.Message); }
        }
        if (!_ids.TryGetValue(prop, out var name)) return;
        UiKeys[key] = name;
        if (Logged.Add("canal " + name))
        {
            string r = "?";
            try { r = Names.Describe(reference); } catch { }
            Plugin.L.LogMessage($"Date du jeu : l'interface lit « {name} » ({r}).");
        }
    }

    public static void OnUiCloseChannel(ulong key) => UiKeys.Remove(key);

    public static void OnValue(ulong key, TypedValue v)
    {
        if (!UiKeys.TryGetValue(key, out var name)) return;
        string s;
        try { s = Extract.Cell(v); } catch { return; }
        if (string.IsNullOrEmpty(s)) return;
        if (Logged.Add("valeur " + name)) Plugin.L.LogMessage($"Date du jeu : « {name} » = « {s} »" + (Parse(s) is DateTime d ? $" -> {d:yyyy-MM-dd}" : " (format non reconnu)"));
        if (!Sources.Contains(name)) return;
        Latest[name] = s;

        // Meilleure source lisible ; à défaut, le texte brut sert au moins à voir que la date change
        DateTime? best = null;
        string src = null, text = null;
        foreach (var n in Sources)
            if (Latest.TryGetValue(n, out var t) && Parse(t) is DateTime pd) { best = pd; src = n; text = t; break; }
        if (src == null)
        {
            src = Sources.First(Latest.ContainsKey);
            text = Latest[src];
        }
        if (text == Text) return;
        Text = text; Source = src; Date = best; LastChange = DateTime.Now;
        if (best == null && Logged.Add("illisible"))
            Plugin.L.LogWarning($"Date du jeu illisible (« {text} ») : le calcul automatique ne peut pas choisir le jour. F9 marche toujours.");
    }

    private static readonly (string prefix, int month)[] Months =
    {
        ("janv", 1), ("jan", 1), ("févr", 2), ("fevr", 2), ("fév", 2), ("feb", 2), ("mars", 3), ("mar", 3),
        ("avr", 4), ("apr", 4), ("mai", 5), ("may", 5), ("juin", 6), ("jun", 6), ("juil", 7), ("jul", 7),
        ("août", 8), ("aout", 8), ("aug", 8), ("sept", 9), ("sep", 9), ("oct", 10), ("nov", 11), ("déc", 12), ("dec", 12),
    };

    // Jour de l'année compté à partir de 1 (1 = 1er janvier) : vérifié le 3 nov. 2026 (code 265694976 = mardi 16 févr. 2027)
    internal static int DayOffset = 1;

    // Formats acceptés : date FM « GameDate { Data1 = N, Type = FmdateSiDate } » (N = année << 17 | jour de l'année << 8),
    // 2026-11-03, 03/11/2026 (jour/mois), « lun. 3 nov. 2026 », « 3 November 2026 », « November 3, 2026 »
    internal static DateTime? Parse(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var low = s.Trim().ToLowerInvariant();
        var fm = Regex.Match(low, @"data1\s*=\s*(\d+)");
        if (fm.Success && long.TryParse(fm.Groups[1].Value, out var code))
        {
            int year = (int)(code >> 17), dayOfYear = (int)((code >> 8) & 0x1FF);
            if (year < 1900 || year > 2200 || dayOfYear > 366) return null;
            try { return new DateTime(year, 1, 1).AddDays(dayOfYear - DayOffset); } catch { return null; }
        }
        var m = Regex.Match(low, @"(\d{4})-(\d{1,2})-(\d{1,2})");
        if (m.Success) return Make(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
        m = Regex.Match(low, @"(\d{1,2})[/.](\d{1,2})[/.](\d{4})");
        if (m.Success) return Make(m.Groups[3].Value, m.Groups[2].Value, m.Groups[1].Value);
        m = Regex.Match(low, @"(\d{1,2})(?:er|st|nd|rd|th)?\s+([^\s\d.,]+)\.?,?\s+(\d{4})");
        if (m.Success && Month(m.Groups[2].Value) is int mo1) return Make(m.Groups[3].Value, mo1.ToString(), m.Groups[1].Value);
        m = Regex.Match(low, @"([^\s\d.,]+)\.?\s+(\d{1,2})(?:st|nd|rd|th)?,?\s+(\d{4})");
        if (m.Success && Month(m.Groups[1].Value) is int mo2) return Make(m.Groups[3].Value, mo2.ToString(), m.Groups[2].Value);
        return null;
    }

    private static int? Month(string word)
    {
        foreach (var (prefix, month) in Months)
            if (word.StartsWith(prefix, StringComparison.Ordinal)) return month;
        return null;
    }

    private static DateTime? Make(string y, string mo, string d)
    {
        try { return new DateTime(int.Parse(y), int.Parse(mo), int.Parse(d)); }
        catch { return null; }
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// Points d'accroche de nos lectures dans l'arbre des nœuds de l'interface
// ─────────────────────────────────────────────────────────────────────────────
internal static class Anchor
{
    private const ulong KeyBase = 0x7E20_0000_0000_0000UL;
    public static bool Owns(ulong key) => key >= KeyBase && key < KeyBase + 0x0010_0000_0000_0000UL; // [0x7E20.., 0x7E30..)
    private static ulong _nextKey = KeyBase;

    private static readonly List<ulong> Persons = new();                  // nœuds « Person » vivants (ordre de création)
    private static readonly Dictionary<ulong, ulong> PersonParent_ = new(); // nœud « Person » -> son parent
    private static readonly HashSet<ulong> Alive = new();                  // nœuds suivis encore vivants
    private static readonly List<ulong> Candidates = new();                // nœuds peut-être permanents (« Human » et parents)
    private static readonly HashSet<ulong> Rejected = new();

    public static ulong Permanent { get; private set; }                    // nœud permanent validé pour lire des joueurs
    // v255 : tous les nœuds de l'interface (parent, propriété), pour dire au journal où le calcul accroche ses lots
    private static readonly Dictionary<ulong, (ulong parent, string prop)> Nodes = new();
    private const int MaxNodes = 400_000;
    private const int MaxTests = 6;                                        // essais au plus par session

    public static void OnUiAddNode(ulong key, ulong parent, string prop)
    {
        if (Nodes.Count >= MaxNodes) Nodes.Clear();
        Nodes[key] = (parent, prop);
        if (prop == "Person")
        {
            Persons.Add(key);
            PersonParent_[key] = parent;
            Alive.Add(key); Alive.Add(parent);
            if (Persons.Count > 5000) { PersonParent_.Remove(Persons[0]); Persons.RemoveAt(0); }
        }
        else if (prop == "Human")
        {
            Alive.Add(key); Alive.Add(parent);
            if (!Candidates.Contains(key)) Candidates.Add(key);
            if (!Candidates.Contains(parent)) Candidates.Add(parent);
        }
    }

    public static void OnUiRemoveNode(ulong key)
    {
        Nodes.Remove(key);
        if (!Alive.Remove(key)) return;
        if (PersonParent_.Remove(key)) Persons.Remove(key);
        Candidates.Remove(key);
        if (key == Permanent)
        {
            Permanent = 0;
            Plugin.L.LogMessage("Notes : le nœud permanent a disparu, on en cherchera un autre.");
        }
    }

    public static bool IsAlive(ulong key) => key != 0 && Alive.Contains(key);

    // v255 : « Person ← Message ← … » : propriétés du nœud et de ses parents connus (8 au plus)
    public static string Chaine(ulong key)
    {
        var parts = new List<string>();
        for (int i = 0; i < 8 && key != 0; i++)
        {
            if (!Nodes.TryGetValue(key, out var n)) { parts.Add("?"); break; }
            int freres = 0;
            if (i == 0) foreach (var v in Nodes.Values) if (v.parent == n.parent) freres++;
            parts.Add(i == 0 ? $"{n.prop} ({freres} nœud(s) sous le même parent)" : n.prop);
            key = n.parent;
        }
        return string.Join(" ← ", parts);
    }

    // v247 : parent des lectures de joueurs. Le nœud permanent validé d'abord : nos milliers de lectures ne sont plus
    // accrochées à une ligne du tableau affiché (le grand calcul y brouillait l'affichage, 14/12) ; sinon comme avant.
    public static ulong ReadParent => Permanent != 0 ? Permanent : PersonParent;

    // v255b : clubs, compétitions, pays, équipes et contrats aussi sur le nœud permanent accepté, hors des listes affichées
    // (le 24/12, la phase des équipes s'est accrochée sous une liste « Items » de l'interface). S'il ne répond pas pour eux,
    // retour à l'accroche de l'interface tant que ce nœud reste le même.
    private static ulong _genericRefused;
    public static ulong GenericReadParent => AutoRules.ReferenceParent(Permanent, _genericRefused, GenericParent);
    public static void RefuseGeneric(ulong node) => _genericRefused = node;
    public static bool MuetPourReferences(ulong parent, int opened, int answered) =>
        AutoRules.SilentForReferences(parent, Permanent, opened, answered);

    // Lot accroché à un nœud du tableau affiché (pas au nœud permanent)
    public static bool OnUi(ulong key) => key != 0 && key != Permanent;

    // Un nœud permanent reste à essayer
    public static bool CanTest => !Testing && Permanent == 0 && Rejected.Count < MaxTests
                                  && Candidates.Any(k => Alive.Contains(k) && !Rejected.Contains(k));

    // Parent pour lire des joueurs : un nœud « Person » de l'interface, sinon le nœud permanent validé
    public static ulong PersonParent
    {
        get
        {
            if (Probe.UiPersonNodeKey != 0) return Probe.UiPersonNodeKey;
            for (int i = Persons.Count - 1; i >= 0; i--)
                if (Alive.Contains(Persons[i])) return Persons[i];
            return Permanent;
        }
    }

    // Parent pour lire clubs, compétitions, pays : un conteneur de l'interface (parent d'un nœud « Person »)
    public static ulong GenericParent
    {
        get
        {
            if (Probe.UiParentKey != 0) return Probe.UiParentKey;
            for (int i = Persons.Count - 1; i >= 0; i--)
                if (Alive.Contains(Persons[i]) && PersonParent_.TryGetValue(Persons[i], out var p) && Alive.Contains(p)) return p;
            return Permanent;
        }
    }

    public static string Status() =>
        $"accroche joueurs {(PersonParent != 0 ? "OK" : "aucune")}, {Persons.Count(Alive.Contains)} nœud(s) joueur affiché(s), " +
        $"nœud permanent {(Permanent != 0 ? $"0x{Permanent:X16}" : "aucun")} ({Candidates.Count(c => Alive.Contains(c) && !Rejected.Contains(c))} candidat(s) à essayer, {Rejected.Count} refusé(s))";

    // ── Essai d'un nœud permanent : 10 joueurs × UniqueId ──
    public static bool Testing { get; private set; }
    private static ulong _testNode;
    private static readonly HashSet<ulong> TestKeys = new();
    private static int _answers, _opened;
    private static DateTime _testStart;

    // Lance l'essai du prochain candidat ; false s'il n'y a plus de candidat
    public static bool TryNextCandidate()
    {
        if (Testing) return true;
        if (Probe.Subsystem == null || Probe.PersonTemplate == null || Rejected.Count >= MaxTests) return false;
        var c = Candidates.FirstOrDefault(k => Alive.Contains(k) && !Rejected.Contains(k));
        if (c == 0) return false;
        uint pid = 0;
        foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
            if (kv.Value?.Name == "UniqueId") { pid = kv.Key; break; }
        if (pid == 0) return false;

        _testNode = c;
        _answers = _opened = 0;
        TestKeys.Clear();
        var parent = new SI.Bindable.Bindings.Key(c);
        for (int i = 0; i < 10; i++)
        {
            var key = _nextKey++;
            TestKeys.Add(key);
            var p = new PropertyID { id = pid };
            Probe.Subsystem.AddNode(new SI.Bindable.Bindings.Key(key), parent, p);
            Probe.Subsystem.OpenChannel(Probe.MakePersonReference(Probe.PersonDrefBase + i), p, new SI.Bindable.Bindings.Key(key));
            _opened++;
        }
        _testStart = DateTime.Now;
        Testing = true;
        Plugin.L.LogMessage($"Notes : essai d'un nœud permanent (0x{c:X16}) pour lire les joueurs sans écran de joueurs…");
        return true;
    }

    public static void OnValue(ulong key, TypedValue v)
    {
        if (TestKeys.Remove(key)) _answers++;
    }

    public static void Tick()
    {
        if (!Testing) return;
        bool done = _answers >= _opened || (DateTime.Now - _testStart).TotalSeconds > 5;
        if (!done) return;
        for (ulong k = _nextKey - (ulong)_opened; k < _nextKey; k++)
        {
            try { Probe.Subsystem.CloseChannel(new SI.Bindable.Bindings.Key(k)); } catch { }
            try { Probe.Subsystem.RemoveNode(new SI.Bindable.Bindings.Key(k)); } catch { }
        }
        TestKeys.Clear();
        Testing = false;
        if (_answers >= _opened * 8 / 10)
        {
            Permanent = _testNode;
            Plugin.L.LogMessage($"Notes : nœud permanent ACCEPTÉ ({_answers}/{_opened} réponses) : plus besoin d'écran de joueurs.");
        }
        else
        {
            Rejected.Add(_testNode);
            Plugin.L.LogMessage($"Notes : nœud permanent refusé ({_answers}/{_opened} réponses).");
        }
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// Calcul des notes et déclenchement hebdomadaire
// ─────────────────────────────────────────────────────────────────────────────
internal static partial class NoteAuto
{
    private static string ConfigPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_notes.txt");
    private static string StatePath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes_etat.txt");
    // ── Correctif B2 : le TSV MT v1 appartient à Scout, FMDataDisplay est consommateur lecture seule ──
    private static string NotesPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes.tsv");
    private static string ScoutMetaPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes.meta.json");
    private static string _generatedName = "fm27_notes_generated.tsv";
    private static string GeneratedNotesPath => Path.Combine(BepInEx.Paths.ConfigPath, _generatedName);
    private static bool _notesReadOnly;
    private static bool _readOnlyLogged;

    private static bool ScoutTsvReadOnly
    {
        get
        {
            if (_notesReadOnly) return true;
            try { return File.Exists(ScoutMetaPath) && AutoRules.IsMtMeta(File.ReadAllText(ScoutMetaPath)); }
            catch { return true; }   // fail closed
        }
    }

    private static string Sha(string path)
    {
        try
        {
            if (!File.Exists(path)) return "MISSING";
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        }
        catch { return "UNREADABLE"; }
    }
    private static string StaffNotesPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_staff.tsv");

    private static bool _loaded, _auto = true;
    private static DayOfWeek _day = DayOfWeek.Monday;
    private static string _period = Rythme.Hebdomadaire;
    private static double _waitSeconds = 15;
    internal static double WaitSeconds => _waitSeconds;   // v247 : aussi pour la condition relue pendant un calcul complet
    private static int _keep = 12;
    private static long _settingsStamp, _settingsNext;
    // Ancienne extraction seulement (calcul_jeu=0 ou 1) : le calcul en jeu ne lit jamais les préparateurs
    public static bool StaffEnabled { get; private set; }
    private static bool _devKeys, _diagnostics;
    private static bool _calculJeu, _afficheJeu; // calcul_jeu=1 : F9 calcule MT, MMAX et RG (fm27_mt_jeu.tsv) ; 2 : et les affiche
    public static bool CalculJeu { get { if (!_loaded) LoadConfig(); return _calculJeu; } }
    public static bool AfficheJeu { get { if (!_loaded) LoadConfig(); return _afficheJeu; } }
    public static bool AutoEnabled { get { if (!_loaded) LoadConfig(); return _auto; } }
    // Touches de développement (F2, F3, F5–F8, F10, filtre Maj/Ctrl+F11) : désactivées par défaut pour laisser les raccourcis au jeu
    public static bool DevKeys { get { if (!_loaded) LoadConfig(); return _devKeys; } }
    // Relevés de mise au point de l'entraînement : réglage à part des touches, désactivé par défaut (ils coûtent des images)
    public static bool Diagnostics { get { if (!_loaded) LoadConfig(); return _diagnostics; } }
    // F11 (ajouter nos colonnes au tableau affiché) : activée par défaut, touche_f11=0 pour la rendre au jeu
    private static bool _f11 = true;
    public static bool F11Enabled { get { if (!_loaded) LoadConfig(); return _f11; } }
    // F9 (lancer ou arrêter le calcul à la main) : activée par défaut, touche_f9=0 pour la rendre au jeu
    private static bool _f9 = true;
    public static bool F9Enabled { get { if (!_loaded) LoadConfig(); return _f9; } }
    // v254c : touche du calcul au choix (F9 par défaut) : un autre mod peut déjà se servir de F9 (Discord, 24/12)
    internal static readonly string[] CalcKeys = { "F5", "F6", "F7", "F8", "F9" };   // F10, F11 : déjà au module ; F12 : vacances (Ctrl+F12)
    private static string _calcKey = "F9";
    public static string CalcKeyName { get { if (!_loaded) LoadConfig(); return _calcKey; } }

    // Carrière reconnue (entraîneur / équipe) : celle des dernières notes, celle de la lecture en cours,
    // et celle affichée par le jeu (retenue seulement après être restée stable)
    private static string _lastCareer = "", _startCareer = "", _seenCareer = "";
    private static string _lastSignature = "";   // réglages du dernier calcul ; vide avant la v208 : un calcul est relancé
    private static DateTime _careerNextRead, _careerSince;
    private static string _careerLogged;
    private static int _careerEmpty;
    private static DateTime? _lastDone;          // date du jeu de la dernière extraction réussie
    private static string _lastAttempt;          // dernier essai automatique (date du jeu, et carrière si elle a changé)
    private static string _waiting;              // dernier message d'attente écrit (évite de le répéter)
    private static Task<string> _task;
    private static DateTime _computeStart;

    private static readonly string[] DayNames = { "dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };

    private const string DefaultConfig =
@"# Calcul automatique des notes (L'Adjoint 27)
# auto=1 : au premier lancement, puis chaque semaine de jeu (le jour choisi) et quand on charge une autre carrière
#          ou une date plus ancienne, le plugin relit tous les joueurs (≈ 4 min, sans rien bloquer), recalcule
#          les notes et recharge les colonnes. Il attend que la partie soit arrêtée depuis quelques secondes.
# auto=0 : seulement quand on appuie sur F9.
auto=1
# jour de la semaine (date du jeu) : lundi, mardi, mercredi, jeudi, vendredi, samedi, dimanche
jour=lundi
# rythme : 1s (chaque semaine), 2s (toutes les 2 semaines), 1m, 3m, 6m (mois) ou 1a (chaque année)
frequence=1s
# secondes sans changement de date avant de lancer (le temps que le jeu finisse de jouer les journées)
attente=15
# nombre d'extractions gardées dans Documents/Sports Interactive/Football Manager 27/exports (0 = toutes)
garder=12
# touche_f9=1 : F9 lance ou arrête le calcul. 0 : laisse F9 au jeu.
touche_f9=1
# touche_calcul : la touche du calcul (F5, F6, F7, F8 ou F9), si un autre mod se sert déjà de F9.
touche_calcul=F9
# touche_f11=1 : F11 ajoute nos colonnes au tableau affiché. 0 : laisse F11 au jeu.
touche_f11=1
# touches_dev=1 : réactive les touches de développement (F2, F3, F5–F8, F10, Maj+F11 et Ctrl+F11).
#                 Pris en compte au lancement du jeu.
touches_dev=0
# diagnostics=1 : écrit les relevés de mise au point de l'entraînement (parcours de l'écran, une trentaine de
#                 fichiers). Coûte des images : à n'activer que sur demande.
diagnostics=0
# calcul_jeu=2 : MT, MMAX et RG calculés dans le jeu puis affichés dans les colonnes (copie des fichiers
#                d'origine dans BepInEx/config/notes_avant_calcul_jeu).
# calcul_jeu=1 : même calcul pour vérification seulement (BepInEx/config/fm27_mt_jeu.tsv), colonnes inchangées.
# calcul_jeu=0 : pas de calcul MT dans le jeu.
calcul_jeu=2
# notes_gardees=1 : les notes de chaque partie sont gardées (BepInEx/config/fm27_notes_parties) et remises au
#                  retour sur cette partie, sans nouveau calcul tant que l'échéance n'est pas passée. 0 : recalcul.
notes_gardees=1
# 1 : l'ancien calcul (extraction habituelle) n'écrit jamais fm27_notes.tsv
notes_read_only=1
# Fichier utilisé par l'ancien calcul quand fm27_notes.tsv est protégé
generated_notes=fm27_notes_generated.tsv
";

    // Réglage des colonnes d'une installation neuve : sans lui, aucune colonne n'existerait
    private const string DefaultColumns =
@"# Colonnes ajoutées au jeu (L'Adjoint 27). Relu automatiquement quand ce fichier change.
actif=1
proprietes=1
categorie=L'Adjoint 27
colonne=alexjv-meta-mt|MT|note|international-youth-goals|Meta
colonne=alexjv-meta-mmax|MMAX|mmax_p90|international-youth-goals|Potentiel
colonne=alexjv-meta-rg|RG|rg|job|Rang (Niveau du joueur par rapport au championnat)
filtre_champ=note
filtre_min=0
filtre_lignes_min=999999
# ajout_auto=1 : les colonnes s'ajoutent d'elles-mêmes aux tableaux de joueurs qui n'en montrent aucune
ajout_auto=1
couleurs_cellules=1
apercu_mt=1
# terrain_notes=1 : note et rang sur les joueurs du terrain (vue tactique)
terrain_notes=1
# remplacants_notes=1 : niveau et rang dans l'encadré « Remplaçants » de la vue tactique
remplacants_notes=1
# note ou rang, à chacun des deux endroits (1 : affiché, 0 : masqué)
terrain_note=1
terrain_rang=1
remplacants_note=1
remplacants_rang=1
# console_arriere=1 : la fenêtre de BepInEx (console noire) se masque et ne s'ouvre plus ; le journal reste écrit.
# Au tout premier lancement elle reste visible pendant la préparation du jeu par BepInEx. 0 : toujours affichée
console_arriere=1
# vue : na (niveau actuel sur 20), gen (sur 99) ou off
note_mode=na
# moteur : v1 (HG22 test du 05/12 + Purity, recommandé) ou ultime (ancien test HG22 + Purity + CAIOGRACO)
mt_engine=v1
# gardiens : matchlab (poids FM Match Lab) ou historique
gk_profile=matchlab
";

    // Appelé avant la première lecture des réglages des colonnes ; n'écrase jamais un fichier existant
    public static void EnsureColumnConfig()
    {
        var path = Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt");
        try
        {
            if (File.Exists(path)) return;
            File.WriteAllText(path, DefaultColumns, new UTF8Encoding(false));
            Plugin.L.LogMessage("Colonne : réglage par défaut créé (" + path + ").");
        }
        catch (Exception e) { Plugin.L.LogWarning("Colonne : réglage par défaut : " + e.Message); }
    }

    public static void LoadConfig()
    {
        _loaded = true;
        try
        {
            if (!File.Exists(ConfigPath)) File.WriteAllText(ConfigPath, DefaultConfig, new UTF8Encoding(false));
            _settingsStamp = File.GetLastWriteTimeUtc(ConfigPath).Ticks;
            ReadSettings(File.ReadAllLines(ConfigPath));
            if (File.Exists(StatePath))
                foreach (var line in File.ReadAllLines(StatePath))
                {
                    if (line.StartsWith("date_jeu=") && DateTime.TryParseExact(line.Substring(9).Trim(), "yyyy-MM-dd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var ld))
                        _lastDone = ld;
                    if (line.StartsWith("extraction=")) _lastStamp = line.Substring(11).Trim();
                    if (line.StartsWith("carriere=")) _lastCareer = line.Substring(9).Trim();
                    if (line.StartsWith("calcul=")) _lastSignature = line.Substring(7).Trim();
                }
        }
        catch (Exception e) { Plugin.L.LogWarning("Notes : réglages : " + e.Message); }
        Plugin.L.LogMessage($"Notes : calcul automatique {Summary()}" +
                            (_lastDone is DateTime l ? $", dernière extraction le {l:dd/MM/yyyy}." : ", aucune extraction encore."));
    }

    private static string Summary() => _auto
        ? $"ACTIF, {Rythme.Libelle(_period)}, le {DayNames[(int)_day]} (date du jeu)"
        : "désactivé (" + _calcKey + " seulement)";

    // Un réglage absent reprend sa valeur par défaut
    private static void ReadSettings(string[] lines)
    {
        _auto = true; _day = DayOfWeek.Monday; _period = Rythme.Hebdomadaire; _waitSeconds = 15; _keep = 12;
        StaffEnabled = false; _devKeys = false; _diagnostics = false; _f9 = true; _f11 = true; _calculJeu = false; _afficheJeu = false;
        _notesReadOnly = false; _generatedName = "fm27_notes_generated.tsv"; _keepNotes = true;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            var k = line.Substring(0, eq).Trim().ToLowerInvariant();
            var v = line.Substring(eq + 1).Trim().ToLowerInvariant();
            switch (k)
            {
                case "auto": _auto = v is "1" or "oui" or "true"; break;
                case "jour": int d = Array.IndexOf(DayNames, v); if (d >= 0) _day = (DayOfWeek)d; break;
                case "frequence": _period = Rythme.Lire(v); break;
                case "attente": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) _waitSeconds = w; break;
                case "garder": if (int.TryParse(v, out var g)) _keep = g; break;
                case "preparateurs": StaffEnabled = v is "1" or "oui" or "true"; break;
                case "touches_dev": _devKeys = v is "1" or "oui" or "true"; break;
                case "diagnostics": _diagnostics = v is "1" or "oui" or "true"; break;
                case "touche_f9": _f9 = v is "1" or "oui" or "true"; break;
                case "touche_calcul": _calcKey = Array.IndexOf(CalcKeys, v.ToUpperInvariant()) >= 0 ? v.ToUpperInvariant() : "F9"; break;
                case "touche_f11": _f11 = v is "1" or "oui" or "true"; break;
                case "calcul_jeu": _calculJeu = v is "1" or "2" or "oui" or "true"; _afficheJeu = v == "2"; break;
                case "notes_read_only": _notesReadOnly = v is "1" or "oui" or "true"; break;
                case "notes_gardees": _keepNotes = v is "1" or "oui" or "true"; break;
                case "generated_notes": if (!string.IsNullOrWhiteSpace(v)) _generatedName = Path.GetFileName(v); break;
            }
        }
    }

    // v219 : la fenêtre de réglages est prise en compte sans redémarrer le jeu. Une fois par seconde ; fichier
    // absent ou illisible à cet instant : les réglages en cours restent
    private static void ReloadIfChanged()
    {
        var now = Environment.TickCount64;
        if (now < _settingsNext) return;
        _settingsNext = now + 1000;
        try
        {
            if (!File.Exists(ConfigPath)) return;
            long stamp = File.GetLastWriteTimeUtc(ConfigPath).Ticks;
            if (stamp == _settingsStamp) return;
            ReadSettings(File.ReadAllLines(ConfigPath));
            _settingsStamp = stamp;
            Plugin.L.LogMessage($"Notes : réglages relus sans redémarrer : calcul automatique {Summary()}.");
        }
        catch (Exception e) { Plugin.L.LogWarning("Notes : réglages relus plus tard : " + e.Message); }
    }

    public static string Status()
    {
        string date = GameDate.Date is DateTime d ? $"{DayNames[(int)d.DayOfWeek]} {d:dd/MM/yyyy}" : (GameDate.Text != "" ? $"« {GameDate.Text} » (illisible)" : "inconnue");
        return $"notes : date du jeu {date}, auto {(_auto ? DayNames[(int)_day] + " " + _period : "non")}, dernière extraction " +
               (_lastDone is DateTime l ? l.ToString("dd/MM/yyyy") : "aucune") + (_task != null ? ", calcul en cours" : "") + " ; " + Anchor.Status();
    }

    public static void Tick()
    {
        if (!_loaded) LoadConfig();
        ReloadIfChanged();
        Anchor.Tick();
        if (_task != null && _task.IsCompleted) EndCompute();
        Extract.EndMt();
        if (Restoring()) return;   // notes gardées en cours de remise : ni calcul ni autre remise

        // calcul_jeu=2 : les notes viennent du calcul en jeu, qui est alors le seul à écrire le fichier
        bool blocked = ScoutTsvReadOnly && !_afficheJeu;
        if (blocked && _auto && !_readOnlyLogged)
        {
            _readOnlyLogged = true;
            Plugin.L.LogMessage("MT_TSV_WRITE_BLOCKED=auto (Scout TSV lecture seule)");
        }
        if (blocked) return;   // correctif B2 : aucun démarrage automatique si le TSV appartient à Scout
        // MtBusy : un essai lancé pendant la fin du calcul serait refusé et compté pour ce jour de jeu
        if (!(_auto || KeepsNotes || Effectif.Wanted) || _task != null || Extract.Active || Extract.MtBusy || Sweep.Active || Probe.Active || RefProbe.Active || Anchor.Testing) return;
        if (GameDate.Date is not DateTime date) return;
        var career = StableCareer();
        KeepVerified(career);
        if ((DateTime.Now - GameDate.LastChange).TotalSeconds < _waitSeconds) return;
        var signature = _afficheJeu ? Extract.Signature() : null;
        // v229 : notes qui ne sont pas celles de la partie chargée : à refaire, quelle que soit l'échéance
        var why = _afficheJeu && NotesCheck.Mismatch ? AutoRules.OtherGame
                : AutoRules.Due(_lastDone, _lastCareer, date, career, _day, _lastSignature, signature, _period);
        if (why == null) { Effectif.Tick(date, career, _auto); return; }   // v240 : rien d'échu : l'effectif peut être relu
        if (!_auto)   // F9 seulement : les notes gardées d'une partie peuvent tout de même être remises
        {
            if (!TryKept(why, date, career, signature)) Effectif.Tick(date, career, false);
            return;
        }
        // Un essai par jour de jeu (et par carrière, partie ou réglages quand ce sont eux qui ont changé) : F9 arrêté ne relance pas
        var attempt = $"{date:yyyy-MM-dd}" + (why == AutoRules.OtherCareer ? " " + career
                                            : why == AutoRules.OtherSettings ? " " + signature
                                            : why == AutoRules.OtherGame ? " partie " + NotesCheck.Session : "");
        if (_lastAttempt == attempt) return;
        if (TryKept(why, date, career, signature)) return;

        // Réglages changés, même partie et même date : rien à relire dans le jeu
        if (why == AutoRules.OtherSettings && Extract.TryRecompute(date, career))
        {
            _lastAttempt = attempt;
            _waiting = null;
            return;
        }

        if (Probe.Subsystem == null || Probe.PersonTemplate == null) { Waiting(date, "le jeu n'a encore affiché aucun joueur"); return; }
        if (Anchor.PersonParent == 0)
        {
            if (Anchor.TryNextCandidate()) return;   // essai d'un nœud permanent (résultat dans quelques secondes)
            Waiting(date, "affiche un écran avec des joueurs (effectif, liste, fiche) pour la lancer");
            return;
        }
        _lastAttempt = attempt;
        _waiting = null;
        Plugin.L.LogMessage($"Notes : {why} ({DayNames[(int)date.DayOfWeek]} {date:dd/MM/yyyy}), calcul automatique lancé (≈ 4 min).");
        Extract.Start(auto: true);
    }

    // Carrière affichée par le jeu, relue toutes les 5 s ; rendue seulement si elle n'a pas bougé depuis le délai d'attente
    private static string StableCareer()
    {
        var now = DateTime.Now;
        if (now >= _careerNextRead)
        {
            _careerNextRead = now.AddSeconds(5);
            _careerReadAt = now;
            var read = ReadCareer();
            if (read != _seenCareer) { _seenCareer = read; _careerSince = now; }
            if (read == "" && GameDate.Date != null && ++_careerEmpty == 36)
                Plugin.L.LogWarning("Notes : carrière non reconnue : un changement de carrière ne sera vu que par la date du jeu.");
        }
        if (_seenCareer == "" || (now - _careerSince).TotalSeconds < _waitSeconds) return "";
        if (_careerLogged != _seenCareer)
        {
            _careerLogged = _seenCareer;
            Plugin.L.LogMessage($"Notes : carrière reconnue (entraîneur/équipe {_seenCareer}" +
                                (_lastCareer == "" ? ", aucune retenue avec les notes actuelles)." : $", notes calculées pour {_lastCareer})."));
        }
        return _seenCareer;
    }

    // v240 : carrière vue, pour le calendrier des programmes (relue toutes les 5 s, "" tant qu'elle n'est pas stable)
    internal static string CareerNow() => StableCareer();

    // Liaisons de lecture seule ouvertes à l'appel précédent : elles ont eu le temps de se remplir. Chaque appel
    // les lit, les referme et en ouvre de neuves, pour ne pas garder la valeur d'une partie précédente.
    private sealed class CareerBinding
    {
        public Bindings Source;
        public Bindings.Key Manager, Team;
        public Bindings.ValueChangedCallback None;
    }

    private static CareerBinding _careerBinding;

    private static string ReadCareer()
    {
        try
        {
            if (!GameSubsystems.TryGet<BindingSubsystem>(out var subsystem) || subsystem == null) return "";
            Bindings b = subsystem;
            var previous = _careerBinding;
            var next = new CareerBinding { Source = b, None = (Action<Bindings.Key, TypedValue>)((k, v) => { }) };
            next.Manager = Open(next, "game.GameCurrentManager.UniqueId");
            next.Team = Open(next, "game.GameCurrentManagerClubTeam.UniqueId");
            _careerBinding = next;
            var from = previous != null && previous.Source.Pointer == b.Pointer ? previous : next;
            var career = AutoRules.Career(GameId(from, from.Manager), GameId(from, from.Team));
            if (previous != null) Close(previous);
            return career;
        }
        catch { return ""; }
    }

    private static Bindings.Key Open(CareerBinding c, string path)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(path);
        return c.Source.Bind(ref span, (Il2CppSystem.Object)(object)c.Source, c.None);
    }

    private static string GameId(CareerBinding c, Bindings.Key key)
    {
        try
        {
            var value = c.Source.Get(ref key);
            if (value == null || value.IsNull) return "";
            var s = value.AsString() ?? "";
            return ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n != 0 ? s : "";
        }
        catch { return ""; }
    }

    private static void Close(CareerBinding c)
    {
        foreach (var key in new[] { c.Manager, c.Team })
            try { var k = key; c.Source.Unbind(ref k, c.None); } catch { }
    }

    // Appelé au début de chaque lecture (F9 ou automatique) : les notes appartiennent à cette carrière
    public static void CaptureStartCareer() => _startCareer = ReadCareer();

    // Carrière de la lecture en cours. Rien lu au départ (première ouverture des liaisons) : elles sont remplies depuis
    public static string StartCareer()
    {
        if (_startCareer == "") _startCareer = ReadCareer();
        return _startCareer;
    }

    private static void SaveState(DateTime date, string stamp, string career, string signature)
    {
        _lastDone = date;
        _lastStamp = stamp;
        _lastCareer = career;
        _lastSignature = signature;
        try { File.WriteAllText(StatePath, $"date_jeu={date:yyyy-MM-dd}\nextraction={stamp}\ncarriere={_lastCareer}\ncalcul={_lastSignature}\n"); } catch { }
    }

    // Calcul MT en jeu terminé (lecture neuve ou recalcul) : on retient sa date, sans lancer l'ancien calcul
    public static void MarkComputed(DateTime date, string stamp, string career, string signature) =>
        SaveState(date, stamp, career, signature);

    // Calcul sans résultat : ce jour de jeu compte comme essayé, pour ne pas relire la base dans la foulée
    public static void MarkFailed(DateTime date) => _lastAttempt = $"{date:yyyy-MM-dd}";

    private static void Waiting(DateTime date, string why)
    {
        var msg = $"{date:yyyy-MM-dd} {why}";
        if (_waiting == msg) return;
        _waiting = msg;
        Plugin.L.LogMessage($"Notes : extraction de la semaine en attente : {why}.");
    }

    // Appelé par Extract à la fin d'une extraction (manuelle ou automatique)
    public static void OnExtractDone(string stamp, bool complete)
    {
        if (!complete) return;
        // Date du jeu au début de la lecture (on peut continuer à jouer pendant l'extraction)
        if ((Extract.StartGameDate ?? GameDate.Date) is DateTime d) SaveState(d, stamp, StartCareer(), Extract.StartSignature);
        if (_task != null) { Plugin.L.LogWarning("Notes : un calcul est déjà en cours."); return; }
        var dir = Plugin.ExportDir;
        bool scoutOwned = ScoutTsvReadOnly;
        if (scoutOwned)
        {
            Plugin.L.LogMessage($"MT_TSV_OWNER=FM_ALEXJV_SCOUT MT_TSV_WRITE_POLICY=DENY MT_TSV_HASH_BEFORE={Sha(NotesPath)}");
            Plugin.L.LogMessage($"MT_TSV_WRITE_BLOCKED={Path.GetFileName(NotesPath)} -> {Path.GetFileName(GeneratedNotesPath)}");
        }
        var notesPath = scoutOwned ? GeneratedNotesPath : NotesPath;
        var staffNotesPath = StaffNotesPath;
        int keep = _keep;
        string gameDate = (Extract.StartGameDate ?? GameDate.Date) is DateTime gd ? gd.ToString("yyyy-MM-dd") : "";
        _computeStart = DateTime.Now;
        Plugin.L.LogMessage("Notes : calcul en cours (quelques secondes, le jeu reste utilisable)…");
        _task = Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var warnings = new List<string>();
            var data = NoteData.Load(dir, stamp, warnings.Add);
            if (data.Players.Count == 0) throw new InvalidOperationException("aucun joueur lu dans l'extraction " + stamp);
            NoteEngine.ComputeAll(data.Players, new NoteSettings());
            int n = NoteData.WriteGameNotes(notesPath, data.Players);
            if (scoutOwned) Plugin.L.LogMessage($"MT_TSV_HASH_AFTER={Sha(NotesPath)}");
            // Fichier lisible pour l'assistant de recrutement (exports/FM27_Recrutement.tsv, nom fixe)
            try { NoteData.WriteRecruitment(dir, data, gameDate); }
            catch (Exception e) { warnings.Add("fichier de recrutement : " + e.Message); }
            string staff = "";
            try
            {
                var list = NoteData.LoadStaff(dir, stamp, warnings.Add);
                if (list.Count > 0)
                {
                    StaffEngine.Compute(list);
                    int ns = NoteData.WriteGameStaff(staffNotesPath, list);
                    staff = $", {ns} préparateurs ({list.Count(x => x.Masked)} avec des attributs en fourchette)";
                    try { NoteData.WriteRecruitmentStaff(dir, data, list); }
                    catch (Exception e) { warnings.Add("fichier de recrutement du staff : " + e.Message); }
                }
            }
            catch (Exception e) { warnings.Add("préparateurs : " + e.Message); }
            string cleaned = Cleanup(dir, keep);
            return $"{n} joueurs notés sur {data.Players.Count}{staff} en {sw.Elapsed.TotalSeconds:F0} s" +
                   (warnings.Count > 0 ? " (" + string.Join("; ", warnings) + ")" : "") + cleaned;
        });
    }

    private static void EndCompute()
    {
        var t = _task;
        _task = null;
        if (t.IsFaulted)
        {
            Plugin.L.LogError("Notes : échec du calcul : " + t.Exception?.GetBaseException());
            return;
        }
        string next = "";
        if (_auto && _lastDone is DateTime last)
            next = $" Prochaine mise à jour : {DayNames[(int)_day]} {Rythme.Prochaine(last, _day, _period):dd/MM/yyyy}.";
        Plugin.L.LogMessage("Notes : " + t.Result + ". Colonnes rechargées." + next);
        Colonne.Reload();
    }

    // Garde les « keep » dernières extractions (fichiers FM27_Joueurs/Staff/Clubs/Competitions_<date>.tsv)
    private static string Cleanup(string dir, int keep)
    {
        if (keep <= 0) return "";
        var stamps = Directory.GetFiles(dir, "FM27_Joueurs_*.tsv")
                              .Select(f => Path.GetFileNameWithoutExtension(f).Substring("FM27_Joueurs_".Length))
                              .OrderByDescending(s => s, StringComparer.Ordinal).Skip(keep).ToList();
        int removed = 0;
        foreach (var s in stamps)
            foreach (var prefix in new[] { "FM27_Joueurs_", "FM27_Staff_", "FM27_Clubs_", "FM27_Competitions_", "FM27_Contrats_" })
            {
                var f = Path.Combine(dir, prefix + s + ".tsv");
                try { if (File.Exists(f)) { File.Delete(f); removed++; } } catch { }
            }
        return removed > 0 ? $", {stamps.Count} ancienne(s) extraction(s) supprimée(s)" : "";
    }
}
