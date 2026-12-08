// Colonnes « Note » ajoutées aux tableaux du jeu (une par profil si on veut).
//
// Les tableaux de FM27 (SI.Bindable.StreamedTable) tirent leurs colonnes d'un catalogue (TableTemplate,
// chargé depuis les bundles) : une entrée RowData par colonne possible (identifiant, titre, modèle de
// cellule, liaison vers une propriété, tri). Une vue = la liste des colonnes affichées.
//
//   1. Inventaire : à chaque catalogue chargé, ses colonnes sont écrites dans exports/FM27_Tableau_<nom>.tsv.
//   2. Ajout : chaque colonne déclarée dans BepInEx/config/fm27explorer_colonne.txt est une copie d'une
//      colonne « modèle » du jeu (nombre entier, tri par l'interface) : même cellule, même largeur.
//      Mode « propriétés » (proprietes=1, par défaut depuis 0.12.0) : la colonne est liée à une propriété à nous
//      (binding.fm27note…), déclarée au jeu au démarrage. Quand une cellule la demande, on demande au moteur la
//      propriété du modèle à la place (il ne connaît pas la nôtre) et seules ces cellules reçoivent nos notes :
//      la vraie colonne modèle n'est plus touchée ailleurs dans le jeu.
//      Ancien mode (proprietes=0) : liaisons du modèle telles quelles ; toutes les valeurs de la propriété modèle
//      sont remplacées (y compris dans la vraie colonne, sur les fiches…).
//   3. Affichage : les valeurs envoyées à nos cellules sont remplacées par la note de la personne (champ choisi
//      dans BepInEx/config/fm27_notes.tsv pour les joueurs, fm27_staff.tsv pour les étoiles d'entraînement des
//      préparateurs ; les deux fichiers sont écrits par le calcul après F9). Titre et infobulle remplacés aussi.
//   4. Tri : sur nos colonnes, chaque valeur de tri est remplacée par la note du joueur de la ligne.
//   5. Filtre : dans les longues listes (base de données), les joueurs sous un seuil de note sont retirés.
//   6. Menu « insérer une colonne » : catégorie avec nos colonnes.
//
// Touches : F10 relit les fichiers ; F11 ajoute toutes nos colonnes au tableau affiché ; Maj/Ctrl+F11 : seuil ±5.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FMAlexjvScoutMt;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Interop;
using TypedValue = SI.Core.TypedValue;

using System.Runtime.CompilerServices;

namespace FM27Explorer;

internal static class Colonne
{
    private static string ConfigPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt");
    private static string NotesPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes.tsv");
    private static string StaffPath => Path.Combine(BepInEx.Paths.ConfigPath, "fm27_staff.tsv");

    // Une colonne à nous
    private sealed class ColDef
    {
        public string Id, Title, Field, Source, Hint;
        public int FieldIndex = -1;          // colonne du fichier de notes
        public string Property;              // propriété du modèle (déduite de sa liaison) : demandée au moteur
        public uint PropertyId;
        public string SortPath;              // chemin de tri local du modèle (minuscules)
        public string OwnName;               // notre propriété : la colonne est liée à binding.<OwnName>
        public uint OwnId;                   // son identifiant (déclaré au jeu par EnsureProperties)
        public bool OwnBound;                // la liaison de la colonne pointe bien sur notre propriété
        public bool SortOnly;                // propriété cachée de tri numerique (RG) : jamais de colonne affichee
    }

    private static readonly List<ColDef> Defs = new();
    private static string _signature;        // ce que nos cellules montrent : vue, colonnes, fichiers de notes
    private static int _generation;          // numéro des noms de nos propriétés (AutoRules.GenerationName)
    private static bool _refresh;            // colonnes affichées à remettre, une fois les nouveaux noms déclarés
    private static readonly List<ColDef> SortDefs = new();   // proprietes de tri cachees
    private static readonly HashSet<string> SuppressedColumnIds = new(StringComparer.Ordinal);
    private static readonly Dictionary<uint, ColDef> ByProperty = new();   // ancien mode : propriété du modèle -> colonne
    private static bool _active, _propertiesResolved;

    // Mode « propriétés » : nos propriétés déclarées au jeu (nom -> identifiant, gardé d'un rechargement à l'autre)
    private static bool _own = true, _ownPending;
    private static readonly Dictionary<string, uint> Registered = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<uint, ColDef> ByOwnId = new();
    private static Dictionary<string, uint> _propertyIds;                   // nom -> identifiant (propriétés du jeu)
    private static int _ownOpened, _ownNodes, _ownBatchFixed, _hintsReplaced;
    public static int AcceptHits;
    public static bool OwnMode => _own;
    private const uint OwnPrefix = 0x4637;                                  // nos identifiants : 'F7xx'
    private static string _category = "L'Adjoint 27";
    private static string _filterField = "note";
    private const string ConditionId = "alexjv-meta-cnd";
    private static int _minNote;                 // filtre : notes inférieures retirées (0 = pas de filtre)
    private static int _minRows = 300;           // filtre seulement les listes plus longues (base de données, pas l'effectif)

    // Notes : dref -> valeurs (NaN = pas de note pour ce champ)
    private static readonly Dictionary<int, float[]> Notes = new();
    private static string[] _fields = { "note" };

    // Affichage : clé de canal de l'interface -> (dref, colonne)
    private static readonly Dictionary<ulong, (int dref, ColDef def)> KeyToCell = new();
    private static int _replaced;

    private static readonly HashSet<string> Dumped = new();

    // ── Réglages ───────────────────────────────────────────────────────────

    // Le dernier rechargement a trouvé un fichier pris par un autre programme : la surveillance recommencera
    public static bool ARelire { get; private set; }

    public static void RetryLater() => ARelire = true;

    private static (long Notes, long Staff) _notesStamps;   // dates des fichiers de notes réellement lus
    private static string _notesSha;                       // empreinte du fichier des notes des joueurs lu (NotesGate)

    // Un fichier de notes plus récent que celui qui a été lu attend la prochaine lecture
    internal static bool NotesChangedOnDisk => Stamp(NotesPath) != _notesStamps.Notes;

    public static void Reload()
    {
        // v220 : lu avant de rien effacer. Illisible : les colonnes en cours restent
        string[] reglages = null;
        ARelire = false;
        try { reglages = Lecture.Lignes(ConfigPath); }
        catch (Exception e) when (Lecture.Absent(e)) { }
        catch (Exception e)
        {
            ARelire = true;
            Plugin.L.LogWarning("Colonne : réglages pris par un autre programme, nouvelle lecture ensuite : " + e.Message);
            return;
        }
        var previousNoteColumns = Defs
            .Where(d => NoteModes.IsDisplayModeColumn(d.Field))
            .Select(d => d.Id)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToArray();
        if (!NoteModes.Load()) ARelire = true;
        _active = false; _minNote = 0; _minRows = 300; _category = "L'Adjoint 27"; _filterField = "note"; _own = true;
        var previousIds = Defs.Select(d => d.Id).ToArray();
        Defs.Clear();
        SuppressedColumnIds.Clear();
        _autoAdd = true;
        if (NoteModes.Mode == "off")
            foreach (var id in previousNoteColumns) SuppressedColumnIds.Add(id);
        string legacySource = null, legacyId = "fm27-note", legacyTitle = "Note";
        var hidden = new HashSet<string>(StringComparer.Ordinal);   // interrupteurs de colonnes à 0
        bool condition = false;   // v240 : colonne de condition (%) de l'effectif, condition_pct=1
        try
        {
            if (reglages != null)
            {
                foreach (var raw in reglages)
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "actif": _active = v == "1"; break;
                        case "colonne":   // id|titre|champ du fichier de notes|colonne modèle[|infobulle]
                            var p = v.Split('|').Select(x => x.Trim()).ToArray();
                            if (p.Length >= 4)
                            {
                                if (NoteModes.ShouldDisplayColumn(p[2]))
                                    Defs.Add(new ColDef { Id = p[0], Title = NoteModes.Title(p[2], p[1]), Field = p[2], Source = p[3], Hint = NoteModes.Hint(p[2], p.Length >= 5 && p[4].Length > 0 ? p[4] : null) });
                                else if (!string.IsNullOrEmpty(p[0]))
                                    SuppressedColumnIds.Add(p[0]);
                            }
                            break;
                        case "colonne_note":
                        case "colonne_potentiel":
                        case "colonne_rang":
                            if (v == "0") hidden.Add(k); else hidden.Remove(k);
                            break;
                        case "condition_pct": condition = v == "1"; break;
                        case "proprietes": _own = v != "0"; break;
                        case "ajout_auto": _autoAdd = v != "0"; break;
                        case "categorie": _category = v; break;
                        case "filtre_min": int.TryParse(v, out _minNote); break;
                        case "filtre_lignes_min": int.TryParse(v, out _minRows); break;
                        case "filtre_champ": _filterField = v; break;
                        // ancien format (une seule colonne)
                        case "source": legacySource = v; break;
                        case "id": legacyId = v; break;
                        case "titre": legacyTitle = v; break;
                    }
                }
            }
            if (Defs.Count == 0 && legacySource != null)
            {
                if (NoteModes.ShouldDisplayColumn("note"))
                    Defs.Add(new ColDef { Id = legacyId, Title = legacyTitle, Field = "note", Source = legacySource });
                else if (!string.IsNullOrEmpty(legacyId))
                    SuppressedColumnIds.Add(legacyId);
            }
            if (condition)
            {
                if (SwitchedOff.Remove(ConditionId)) Returning.Add(ConditionId);   // v241b : COND recochée dans un tableau d'où elle avait été retirée
                Defs.Add(new ColDef { Id = ConditionId, Title = "COND", Field = "cond", Source = "international-youth-goals",
                                      Hint = NoteModes.EnglishLabels ? "Condition of my squad (%)" : "Condition de mon effectif (%)" });
            }
            else if (previousIds.Contains(ConditionId))
            {
                SuppressedColumnIds.Add(ConditionId);
                SwitchedOff.Add(ConditionId);
                Returning.Remove(ConditionId);
                Restored.RemoveWhere(x => x.Id == ConditionId);
            }
            ApplySwitches(hidden);

            var stamps = (Stamp(NotesPath), Stamp(StaffPath));   // relevées avant la lecture
            if (LoadNotes()) _notesStamps = stamps; else ARelire = true;
            foreach (var d in Defs)
                d.FieldIndex = Array.FindIndex(_fields, f => string.Equals(f, d.Field, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) { Plugin.L.LogError("Colonne : lecture des réglages : " + e.Message); }

        RemoveSuppressedColumnsFromVisibleTables();
        // Colonnes réglées différentes (vue rétablie, colonne ajoutée) : les tableaux connus sont réexaminés
        if (!previousIds.SequenceEqual(Defs.Select(d => d.Id)))
            foreach (var t in Tables) QueueAutoAdd(t);

        // Ce que nos cellules montrent a changé : nouveaux noms, sinon le jeu garde les anciennes valeurs
        var signature = AutoRules.ColumnSignature(NoteModes.Mode, Defs.Select(d => d.Id), _notesStamps.Notes, _notesStamps.Staff,
                                                  Stamp(Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes_display.json")));
        if (AutoRules.NewGeneration(_signature, signature)) { _generation++; _refresh = true; }
        _signature = signature;

        Bind();
        Plugin.L.LogMessage($"Colonne : actif={_active}, mode {(_own ? "propriétés à nous" : "ancien (porteuses)")}, {Defs.Count} colonne(s) [{string.Join(", ", Defs.Select(d => $"{d.Title}={d.Field}{(d.FieldIndex < 0 ? "(champ absent !)" : "")}<{d.Source}"))}], " +
                            $"filtre {_filterField} ≥ {_minNote} (listes > {_minRows} lignes), {Notes.Count} personnes notées, champs : {string.Join(",", _fields)}.");
    }

    // v229 : notes admises ou retirées : les cellules à l'écran ont été servies sous l'ancienne admission
    internal static void AskAgain()
    {
        if (_signature == null) return;
        _generation++;
        _refresh = true;
        Bind();
    }

    private static void Bind()
    {
        // Nos propriétés : identifiants déjà déclarés retrouvés tout de suite (pas de trou entre deux rechargements)
        var earlier = ByOwnId.ToList();
        ByOwnId.Clear();
        foreach (var d in Defs)
        {
            d.OwnName = AutoRules.GenerationName(OwnNameFor(d.Id), _generation);
            d.OwnId = AutoRules.DeclaredId(Registered, d.OwnName);   // nom neuf : à déclarer, l'ancien identifiant ne suit pas
            if (d.OwnId != 0) ByOwnId[d.OwnId] = d;
        }
        // Proprietes de tri numerique cachees : RG (visible en texte) ET, en mode NA,
        // MT/POT (visibles en chaine "12,4" pour l'affichage mais tries sur un rang entier).
        SortDefs.Clear();
        foreach (var d in Defs)
            if ((d.Field == "rg" ||
                 (NoteModes.Mode == "na" && (d.Field == "note" || d.Field == "mmax_p90")))
                && !string.IsNullOrEmpty(d.Id))
            {
                var s = new ColDef { Id = d.Id + "-sort", Field = d.Field, Source = d.Source,
                                     Hint = d.Hint, Title = d.Title, FieldIndex = d.FieldIndex,
                                     OwnName = d.OwnName + "sort", SortOnly = true };
                SortDefs.Add(s);
                if (Registered.TryGetValue(s.OwnName, out var sid)) { s.OwnId = sid; ByOwnId[sid] = s; }
            }
        // Anciens noms : jamais oubliés (le moteur ne les connaît pas), rattachés à la colonne actuelle
        foreach (var kv in earlier)
            if (!ByOwnId.ContainsKey(kv.Key)) ByOwnId[kv.Key] = Current(kv.Value) ?? Retired(kv.Value);
        _ownPending = _own && (Defs.Any(d => d.OwnId == 0) || SortDefs.Any(d => d.OwnId == 0));

        // Cellules déjà affichées : rattachées aux nouvelles définitions (sinon elles garderaient les valeurs du moteur)
        foreach (var k in KeyToCell.Keys.ToList())
        {
            var nd = Current(KeyToCell[k].def);
            if (nd == null) KeyToCell.Remove(k); else KeyToCell[k] = (KeyToCell[k].dref, nd);
        }
        FirstCells.Clear();   // diagnostic des premières cellules refait après F10
        _propertiesResolved = false;
        List<TableTemplate> templates;
        lock (Templates) templates = Templates.ToList();
        foreach (var t in templates)
        {
            if (t == null) continue;
            string tname;
            try { tname = t.name; } catch { continue; } // template libéré par le jeu : on l'ignore sans bruit
            try { Inject(t, tname); } catch (Exception e) { Plugin.L.LogWarning("Colonne : réapplication : " + e.Message); }
        }
    }

    // v219 : colonnes masquées une à une. Rallumée, une colonne revient dans les tableaux qui montrent les autres
    private static readonly HashSet<string> SwitchedOff = new(StringComparer.Ordinal), Returning = new(StringComparer.Ordinal);
    private static readonly HashSet<(IntPtr Table, string Id)> Restored = new();

    private static void ApplySwitches(HashSet<string> hidden)
    {
        foreach (var d in Defs.ToArray())
            if (hidden.Contains(AutoRules.ColumnSwitch(d.Field)))
            {
                Defs.Remove(d);
                SuppressedColumnIds.Add(d.Id);
                SwitchedOff.Add(d.Id);
                Returning.Remove(d.Id);
                Restored.RemoveWhere(x => x.Id == d.Id);
            }
            else if (SwitchedOff.Remove(d.Id)) Returning.Add(d.Id);
    }

    // Place du cœur de condition du jeu (« condition » en tactique, « condition-icon » en effectif) ; -1 s'il n'y en a pas
    private static int HeartIndex(List<string> ids)
    {
        var i = ids.IndexOf("condition");
        return i >= 0 ? i : ids.IndexOf("condition-icon");
    }

    private static void RestoreColumns(StreamedTable t, List<string> ids, List<string> ours, List<string> offered)
    {
        if (Returning.Count == 0) return;
        var back = AutoRules.ToRestore(ids, ours, offered.Where(id => Returning.Contains(id) && !Restored.Contains((t.Pointer, id))));
        foreach (var (id, index) in back)
        {
            Restored.Add((t.Pointer, id));
            t.AddColumn(id, id == ConditionId && HeartIndex(ids) >= 0 ? HeartIndex(ids) + 1 : index);
        }
        if (back.Count > 0) AutoLog(t, back.Count + " colonne(s) rallumée(s) remise(s)", ids);
    }

    private static ColDef Current(ColDef old) =>(old.SortOnly ? SortDefs : Defs).FirstOrDefault(d => d.Id == old.Id);

    // Colonne qui n'est plus réglée : ses anciennes cellules restent vides
    private static ColDef Retired(ColDef old) => new()
    {
        Id = old.Id, Title = old.Title, Field = "", Source = old.Source, Property = old.Property,
        PropertyId = old.PropertyId, OwnName = old.OwnName, SortOnly = old.SortOnly,
    };

    internal static long Stamp(string path)
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; }
        catch { return 0; }
    }

    // Colonnes déjà à l'écran : retirées puis remises à la même place, pour qu'elles redemandent leurs valeurs
    public static void TickRefresh()
    {
        if (!_refresh || _ownPending || NotesCheck.Reading) return;   // témoins en lecture : redemandées après
        _refresh = false;
        if (!_own || !_active || Defs.Count == 0) return;
        var ours = Defs.Select(d => d.Id).ToList();
        int tables = 0, columns = 0;
        foreach (var t in Tables.ToArray())
        {
            try
            {
                if (t == null || t.panel == null) continue;
                var places = AutoRules.ToRefresh(ColumnIds(t), ours);
                if (places.Count == 0) continue;
                foreach (var p in places) t.RemoveColumn(p.Id);
                foreach (var p in places) t.AddColumn(p.Id, p.Index);
                CellColors.Recolor(t);
                tables++;
                columns += places.Count;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning("Colonne : rafraîchissement : " + e.GetBaseException().Message);
                QueueAutoAdd(t);
            }
        }
        Plugin.L.LogMessage($"Colonne : valeurs redemandées (noms n° {_generation}) : {columns} colonne(s) remise(s) dans {tables} tableau(x) affiché(s).");
    }

    private static void RemoveSuppressedColumnsFromVisibleTables()
    {
        if (SuppressedColumnIds.Count == 0) return;
        foreach (var table in Tables.ToArray())
            RemoveSuppressedColumns(table);
    }

    private static void RemoveSuppressedColumns(StreamedTable table)
    {
        if (table == null || SuppressedColumnIds.Count == 0) return;
        try { if (table.panel == null) return; }
        catch (Exception e)
        {
            Plugin.L.LogWarning("Colonne : suppression des colonnes désactivées : " + e.Message);
            return;
        }
        foreach (var id in AutoRules.ToRemove(ColumnIds(table), SuppressedColumnIds))
        {
            try { table.RemoveColumn(id); }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"Colonne : suppression de « {id} » : {e.Message}");
            }
        }
    }

    // fm27-note-gk -> fm27notegk (lettres et chiffres seulement : le chemin de liaison est découpé sur les points)
    private static string OwnNameFor(string id)
    {
        var s = new string((id ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return s.StartsWith("fm27") ? s : "fm27" + s;
    }

    private static string FourCC(uint id) =>
        new string(new[] { (char)(id >> 24), (char)((id >> 16) & 0xFF), (char)((id >> 8) & 0xFF), (char)(id & 0xFF) });

    // ── Mode « propriétés » ───────────────────────────────────────────────

    // Appelé à chaque image (fil principal) tant que nos propriétés ne sont pas déclarées au jeu.
    public static void EnsureProperties()
    {
        if (!_ownPending) return;
        PropertyIdentifierSet set;
        Il2CppSystem.Collections.Generic.Dictionary<uint, PropertyIDInfo> map;
        try { set = PropertyIdentifierSet.Instance; map = set?.m_idToInfo; }
        catch { return; }
        if (map == null || map.Count < 1000) return;   // le jeu n'a pas encore déclaré les siennes
        _ownPending = false;
        var log = new List<string>();
        for (int i = 0; i < Defs.Count; i++)
        {
            var d = Defs[i];
            if (d.OwnId != 0) continue;
            if (Registered.TryGetValue(d.OwnName, out var known)) { d.OwnId = known; ByOwnId[known] = d; continue; }
            uint id = ((uint)'F' << 24) | ((uint)'7' << 16) | ((uint)('a' + i / 26) << 8) | (uint)('a' + i % 26);
            while (map.ContainsKey(id)) id++;
            // RG : propriete texte (les 3 colonnes restent Truediv; MT/MMAX gardent null).
            Il2CppSystem.Type propType = d.Field == "rg"
                ? Il2CppSystem.Type.GetType("System.String")
                : null;
            try { set.Register(new PropertyID { id = id }, d.OwnName, "Person", propType, d.Title, d.Hint, null, 0); }
            catch (Exception e) { Plugin.L.LogWarning($"Colonne : déclaration de {d.OwnName} : {e.Message}"); continue; }
            if (!map.ContainsKey(id)) { Plugin.L.LogWarning($"Colonne : {d.OwnName} non déclarée (identifiant {FourCC(id)} absent ensuite)."); continue; }
            Registered[d.OwnName] = id;
            d.OwnId = id;
            ByOwnId[id] = d;
            log.Add($"{d.OwnName}='{FourCC(id)}'");
        }
        foreach (var s in SortDefs)
        {
            if (s.OwnId != 0) continue;
            if (Registered.TryGetValue(s.OwnName, out var known)) { s.OwnId = known; ByOwnId[known] = s; continue; }
            uint id = ((uint)'F' << 24) | ((uint)'7' << 16) | ((uint)'a' << 8) | (uint)'d';
            while (map.ContainsKey(id)) id++;
            try { set.Register(new PropertyID { id = id }, s.OwnName, "Person", null, s.Title + " (tri)", s.Hint, null, 0); }
            catch (Exception e) { Plugin.L.LogWarning($"Colonne : déclaration tri {s.OwnName} : {e.Message}"); continue; }
            if (!map.ContainsKey(id)) continue;
            Registered[s.OwnName] = id;
            s.OwnId = id;
            ByOwnId[id] = s;
            log.Add($"{s.OwnName}='{FourCC(id)}' (tri)");
        }
        Plugin.L.LogMessage($"Colonne : {log.Count} propriété(s) à nous déclarée(s) au jeu ({map.Count} propriétés en tout) : {string.Join(", ", log)}.");

        // v232 : chaque colonne tient-elle l'identifiant de son propre nom ? Sinon ses cellules restent vides
        foreach (var d in Defs.Concat(SortDefs))
        {
            if (d.OwnId == 0) continue;
            string held;
            try { held = set.GetInfo(d.OwnId)?.Name ?? "(aucun)"; } catch { continue; }
            if (!string.Equals(held, d.OwnName, StringComparison.OrdinalIgnoreCase))
                Plugin.L.LogWarning($"COLONNE_NOM : {d.OwnName} tient l'identifiant de « {held} », ses cellules resteront vides.");
        }

        // Diagnostic : ce que le jeu répond pour notre propriété et pour une propriété ordinaire
        try
        {
            var d0 = Defs.FirstOrDefault(d => d.OwnId != 0);
            if (d0 == null) return;
            uint carrier = CarrierId(d0);
            string Kind(uint p)
            {
                try { var k = FM.UI.PersonReference.GetPropertyTypeInternal(p); return $"{k.Kind}/{(k.Type == null ? "-" : k.Type.Name)}{(k.IsList ? "[]" : "")}"; }
                catch (Exception e) { return "erreur " + e.Message; }
            }
            bool accOwn = FM.UI.PersonReference.AcceptsPropertyInternal(d0.OwnId), accCarrier = FM.UI.PersonReference.AcceptsPropertyInternal(carrier);
            string name = "?";
            try { name = set.GetInfo(d0.OwnId)?.Name ?? "(aucune)"; } catch { }
            Plugin.L.LogMessage($"Colonne : diagnostic {d0.OwnName} : nom relu « {name} », accepté par une personne = {accOwn} (vrai grâce à notre crochet), " +
                                $"type = {Kind(d0.OwnId)} ; propriété modèle {Names.Property(carrier)} : acceptée = {accCarrier}, type = {Kind(carrier)}.");
        }
        catch (Exception e) { Plugin.L.LogWarning("Colonne : diagnostic des propriétés : " + e.Message); }
    }

    public static bool IsOwn(uint property) => (property >> 16) == OwnPrefix && ByOwnId.ContainsKey(property);

    // Propriété demandée au moteur à la place de la nôtre : celle du modèle (repli : l'âge)
    private static uint CarrierId(ColDef d)
    {
        if (d.PropertyId != 0) return d.PropertyId;
        try
        {
            if (_propertyIds == null)
            {
                var byName = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
                    if (kv.Value?.Name is string n && !byName.ContainsKey(n)) byName[n] = kv.Key;
                _propertyIds = byName;
            }
            if (d.Property != null && _propertyIds.TryGetValue(d.Property, out var id)) return d.PropertyId = id;
            if (_propertyIds.TryGetValue("Age", out var age)) return age;   // modèle pas encore vu : valeur remplacée de toute façon
        }
        catch (Exception e) { Counters.Note("Colonne.CarrierId", e); }
        return 0x31352020;   // 'Age' (identifiant relevé dans le jeu)
    }

    // Nœud déclaré au moteur avec notre propriété (AddNode) : on lui donne la propriété du modèle
    public static void SubstituteNode(ref uint property)
    {
        if ((property >> 16) != OwnPrefix || !ByOwnId.TryGetValue(property, out var d)) return;
        property = CarrierId(d);
        _ownNodes++;
    }

    // Lot de canaux envoyé directement au moteur (sans passer par OpenChannel) qui contient une de nos propriétés :
    // propriété du modèle à la place, et cellule suivie comme les autres (vu le 3 nov. : Note GB, en lot)
    public static unsafe void SubstituteBatch(InteropReference reference, Il2CppSystem.Collections.Generic.List<FM.GamePlugin.ChannelData> channels)
    {
        if (ByOwnId.Count == 0 || channels == null) return;
        int dref = -1;
        for (int i = 0; i < channels.Count; i++)
        {
            var c = channels[i];
            if ((c.property >> 16) != OwnPrefix || !ByOwnId.TryGetValue(c.property, out var d)) continue;
            *(uint*)&c = CarrierId(d);   // champ « property » (en lecture seule dans l'interop), à l'offset 0
            channels[i] = c;
            if (dref < 0) dref = DrefOfReference(reference);
            if (_active && dref > 0) KeyToCell[c.key] = (dref, d);
            if (_ownBatchFixed++ < 3)
                Plugin.L.LogInfo($"Colonne : {d.OwnName} dans un lot envoyé au moteur (corrigé), personne {(dref > 0 ? dref - Probe.PersonDrefBase : -1)}.");
        }
    }

    private static int DrefOfReference(InteropReference reference)
    {
        if (reference is null) return 0;
        try
        {
            var ids = reference.m_id;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i].m_id == Probe.KeyDref) return ids[i].m_value;
        }
        catch { }
        return 0;
    }

    // Liaisons du modèle avec notre propriété à la place de la sienne.
    // NB : on ne passe ni par le setter RemapInfo.to ni par List<RemapInfo>.Add (Il2CppInterop) : le premier copie
    // le chemin sans prévenir le ramasse-miettes du jeu, le second transmet mal une structure non « blittable »
    // (cause probable de l'échec du 2 nov. : la cellule affichait « FM.UI.PersonReference »). La liste est copiée par
    // le jeu lui-même, puis le texte du chemin est écrit directement dans son tableau, avec la barrière d'écriture.
    private static readonly List<IntPtr> Pinned = new();

    // Chemin de tri local d'une colonne (RowData.m_sortBinding.m_path), écrit avec la barrière d'écriture ; null si réussi
    private static unsafe string SetSortPath(TableTemplate.RowData row, string path)
    {
        IntPtr rowPtr = IL2CPP.Il2CppObjectBaseToPtrNotNull(row);
        IntPtr sortField = IL2CPP.GetIl2CppField(IL2CPP.il2cpp_object_get_class(rowPtr), "m_sortBinding");
        IntPtr pathField = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<BindingPath>.NativeClassPtr, "m_path");
        if (sortField == IntPtr.Zero || pathField == IntPtr.Zero) return "champs internes introuvables";
        // RowData est une classe (décalage compté depuis l'objet) ; BindingPath une structure (décalage compté depuis l'objet emballé)
        int offset = (int)IL2CPP.il2cpp_field_get_offset(sortField) + (int)IL2CPP.il2cpp_field_get_offset(pathField) - 2 * IntPtr.Size;
        IntPtr str = IL2CPP.ManagedStringToIl2Cpp(path);
        lock (Pinned) Pinned.Add(IL2CPP.il2cpp_gchandle_new(str, false));
        IL2CPP.il2cpp_gc_wbarrier_set_field(rowPtr, (IntPtr)((byte*)rowPtr + offset), str);
        string back = Try(() => row.m_sortBinding.Path);
        return string.Equals(back, path, StringComparison.Ordinal) ? null : $"chemin relu « {back} »";
    }

    private static unsafe Il2CppSystem.Collections.Generic.List<RemapInfo> OwnBindings(TableTemplate.RowData src, string target, string mine, out string why)
    {
        why = null;
        var orig = src.m_valueBindings;
        if (orig == null || orig.Count == 0) { why = "modèle sans liaison"; return null; }
        if (string.IsNullOrEmpty(target)) { why = "propriété du modèle inconnue"; return null; }
        int index = -1;
        for (int i = 0; i < orig.Count; i++)
            if (string.Equals(Try(() => orig[i].to.Path), target, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        if (index < 0) { why = $"liaison {target} introuvable"; return null; }

        var list = orig.GetRange(0, orig.Count);   // copie faite par le jeu (structures recopiées proprement)
        if (list == null || list.Count != orig.Count) { why = "copie de la liste incomplète"; return null; }

        IntPtr listPtr = IL2CPP.Il2CppObjectBaseToPtrNotNull(list);
        IntPtr listClass = IL2CPP.il2cpp_object_get_class(listPtr);
        IntPtr itemsField = IL2CPP.GetIl2CppField(listClass, "_items");
        IntPtr remapClass = Il2CppClassPointerStore<RemapInfo>.NativeClassPtr;
        IntPtr toField = IL2CPP.GetIl2CppField(remapClass, "to");
        IntPtr pathField = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<BindingPath>.NativeClassPtr, "m_path");
        if (itemsField == IntPtr.Zero || toField == IntPtr.Zero || pathField == IntPtr.Zero) { why = "champs internes introuvables"; return null; }
        IntPtr arr = *(IntPtr*)((byte*)listPtr + IL2CPP.il2cpp_field_get_offset(itemsField));
        if (arr == IntPtr.Zero) { why = "tableau interne vide"; return null; }
        uint align = 0;
        int elemSize = IL2CPP.il2cpp_class_value_size(remapClass, ref align);
        int arrElemSize = IL2CPP.il2cpp_array_element_size(IL2CPP.il2cpp_object_get_class(arr));
        if (elemSize <= 0 || elemSize != arrElemSize) { why = $"taille d'élément incohérente ({elemSize} / {arrElemSize})"; return null; }
        int header = 2 * IntPtr.Size;   // décalages des champs d'une structure : comptés depuis l'objet « emballé »
        int offset = (int)IL2CPP.il2cpp_field_get_offset(toField) - header + (int)IL2CPP.il2cpp_field_get_offset(pathField) - header;
        if (offset < 0 || offset + IntPtr.Size > elemSize) { why = $"décalage incohérent ({offset})"; return null; }

        byte* slot = (byte*)arr + 4 * IntPtr.Size + index * elemSize + offset;
        IntPtr str = IL2CPP.ManagedStringToIl2Cpp(mine);
        lock (Pinned) { Pinned.Add(IL2CPP.il2cpp_gchandle_new(str, false)); Pinned.Add(IL2CPP.il2cpp_gchandle_new(listPtr, false)); }
        IL2CPP.il2cpp_gc_wbarrier_set_field(arr, (IntPtr)slot, str);

        // Vérification : relu par le jeu
        string back = Try(() => list[index].to.Path);
        if (!string.Equals(back, mine, StringComparison.Ordinal)) { why = $"chemin relu « {back} »"; return null; }
        return list;
    }

    // Notes des joueurs puis étoiles des préparateurs : les champs des deux fichiers sont mis bout à bout.
    // Tout est lu avant de rien effacer : un fichier pris par un autre programme laisse les notes en place (faux).
    private static bool LoadNotes()
    {
        var files = new List<(string[] fields, List<(int idx, string[] cells)> rows)>();
        string sha = null;
        var witnesses = new List<NotesGate.Witness>();
        foreach (var path in new[] { NotesPath, StaffPath })
        {
            if (!File.Exists(path)) continue;
            string[] lines;
            try
            {
                if (path != NotesPath) lines = Lecture.Lignes(path);
                else
                {
                    var content = Lecture.Octets(path);
                    lines = Lecture.Lignes(content);
                    sha = MtRepository.ComputeSha256(content);
                    witnesses = NotesGate.Witnesses(lines);
                }
            }
            catch (Exception e) when (Lecture.Absent(e)) { continue; }
            catch (Exception e)
            {
                Plugin.L.LogWarning("Colonne : notes prises par un autre programme, nouvelle lecture ensuite : " + e.Message);
                return false;
            }
            string[] fields = null;
            var rows = new List<(int, string[])>();
            foreach (var line in lines)
            {
                var c = line.Split('\t');
                if (fields == null)
                {
                    fields = c.Length > 0 && c[0] == "index" ? c.Skip(1).ToArray() : new[] { "note" };   // ancien format : index, note
                    if (c[0] == "index") continue;
                }
                if (c.Length >= 2 && int.TryParse(c[0], out var idx)) rows.Add((idx, c));
            }
            if (fields != null) files.Add((fields, rows));
        }
        Notes.Clear();
        _fields = files.Count > 0 ? files.SelectMany(f => f.fields).ToArray() : new[] { "note" };
        int offset = 0;
        foreach (var (fields, rows) in files)
        {
            // NA et POT non arrondis : ils remplacent la note entière quand le fichier les porte
            int Position(string name) => Array.FindIndex(fields, f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
            var fine = new[] { (From: Position(MtContract.NaTenths), To: Position("note")),
                               (From: Position(MtContract.PotTenths), To: Position("mmax_p90")) };
            foreach (var (idx, c) in rows)
            {
                int dref = Probe.PersonDrefBase + idx;
                if (!Notes.TryGetValue(dref, out var vals))
                {
                    vals = new float[_fields.Length];
                    Array.Fill(vals, float.NaN);
                    Notes[dref] = vals;
                }
                for (int i = 0; i < fields.Length; i++)
                    if (i + 1 < c.Length && float.TryParse(c[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) vals[offset + i] = f;
                foreach (var (from, to) in fine)
                    if (from >= 0 && to >= 0 && !float.IsNaN(vals[offset + from]))
                        vals[offset + to] = (float)MtContract.FromTenths(vals[offset + from]);
            }
            offset += fields.Length;
        }
        _notesSha = sha;
        NotesCheck.Loaded(sha, witnesses);
        return true;
    }

    // RG : code numerique 5..0 (tri) -> lettre S/A/B/C/D/E (affichage).
    private static string RgLetter(float code)
    {
        int c = (int)Math.Round(code);
        switch (c)
        {
            case 5: return "S";
            case 4: return "A";
            case 3: return "B";
            case 2: return "C";
            case 1: return "D";
            case 0: return "E";
            default: return "?";
        }
    }

    private static float NoteOf(int dref, int fieldIndex) =>
        NotesGate.Allows(_notesSha) && fieldIndex >= 0 && Notes.TryGetValue(dref, out var v) && fieldIndex < v.Length
            ? v[fieldIndex] : float.NaN;

    // "Marge" est une colonne virtuelle : MMAX - MT, calculee a partir des champs deja charges.
    // Aucune nouvelle colonne TSV, aucun recalcul dans un hook avec I/O.
    private static float ValueFor(int dref, ColDef def)
    {
        if (def != null && def.Field == "marge")
        {
            int ni = Array.FindIndex(_fields, f => string.Equals(f, "note", StringComparison.OrdinalIgnoreCase));
            int mi = Array.FindIndex(_fields, f => string.Equals(f, "mmax_p90", StringComparison.OrdinalIgnoreCase));
            if (ni < 0 || mi < 0 || !NotesGate.Allows(_notesSha) || !Notes.TryGetValue(dref, out var v)) return float.NaN;
            if (ni >= v.Length || mi >= v.Length || float.IsNaN(v[mi])) return float.NaN;
            return v[mi] - v[ni];
        }
        return NoteOf(dref, def.FieldIndex);
    }

    // Appelé à chaque lot de valeurs reçu (fil principal) : y a-t-il des cellules à nous à remplir ?
    public static bool Displaying => _active && KeyToCell.Count > 0;

    // Etat global des colonnes, sans condition de cellules deja suivies (utile aux hooks de liaison de ligne).
    internal static bool Active => _active;

    // Ancien mode, ou colonne dont la liaison n'a pas pu être changée : propriété du modèle -> colonne
    // (toutes les valeurs de cette propriété sont alors remplacées, y compris hors de nos colonnes)
    private static void ResolveCarriers()
    {
        if (_propertiesResolved) return;
        _propertiesResolved = true;
        ByProperty.Clear();
        try
        {
            foreach (var d in Defs)
            {
                if (_own && d.OwnBound) continue;
                uint id = d.Property != null ? CarrierId(d) : 0;
                if (id != 0 && d.PropertyId == id) ByProperty[id] = d;
            }
            if (ByProperty.Count > 0)
                Plugin.L.LogMessage((_own ? "Colonne : ⚠ colonnes restées sur l'ancien mode (porteuses) : " : "Colonne : porteuses ") +
                                    string.Join(", ", ByProperty.Values.Select(d => $"{d.Title} -> {d.Property} ({d.PropertyId})")));
        }
        catch (Exception e) { Plugin.L.LogWarning("Colonne : propriétés : " + e.Message); }
    }

    // ── 1 + 2 : catalogue chargé ──────────────────────────────────────────

    private static readonly List<TableTemplate> Templates = new();

    public static void OnTemplate(StreamedTable table, TableTemplate tpl, string where)
    {
        if (tpl == null) return;
        lock (Templates)
        {
            bool known = false;
            foreach (var t in Templates) if (t.Pointer == tpl.Pointer) { known = true; break; }
            if (!known) Templates.Add(tpl);
        }
        // Le nom Unity n'est lisible que sur le fil principal : à défaut, on nomme d'après les colonnes
        string name = null;
        try { name = tpl.name; } catch { }
        if (string.IsNullOrEmpty(name))
        {
            try
            {
                var rows = tpl.m_rowData;
                name = rows != null && rows.Length > 0 ? $"{rows.Length}col_{rows[0]?.m_id}" : "vide";
            }
            catch { name = "inconnu"; }
        }
        try { Dump(tpl, name, table); } catch (Exception e) { Counters.Note("Colonne.Dump", e); }
        try { Inject(tpl, name); } catch (Exception e) { Plugin.L.LogError($"Colonne : ajout dans « {name} » ({where}) : {e}"); }
    }

    private static void Dump(TableTemplate tpl, string name, StreamedTable table)
    {
        lock (Dumped) { if (!Dumped.Add(name)) return; }
        var rows = tpl.m_rowData;
        var path = Path.Combine(Plugin.ExportDir, $"FM27_Tableau_{Safe(name)}.tsv");
        using var w = new StreamWriter(path, false, new UTF8Encoding(true));
        string tableName = "";
        try { tableName = table?.name ?? ""; } catch { }
        w.WriteLine($"# catalogue « {name} », tableau « {tableName} », {rows?.Length ?? 0} colonnes possibles");
        try
        {
            var pars = tpl.m_parameters;
            if (pars != null)
                for (int i = 0; i < pars.Count; i++) w.WriteLine($"# paramètre : {pars[i].name}");
        }
        catch { }
        w.WriteLine("id\ttitre_cle\ttitre\tliaison_titre\ttri_local\ttri_moteur\ttri_croissant\tlargeur\tclasse\tliaisons_valeurs\tmodele_cellule");
        if (rows == null) return;
        for (int i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            if (r == null) continue;
            string tKey = Try(() => r.m_translationID.Text), tText = Try(() => r.m_translationID.TranslatedString);
            string label = Try(() => r.m_headerLabelBinding?.Path), sort = Try(() => r.m_sortBinding?.Path);
            uint plugin = 0; try { plugin = r.m_sortBindingPlugin; } catch { }
            string uxml = Try(() => r._Uxml_k__BackingField?.name);
            if (string.IsNullOrEmpty(uxml)) uxml = Try(() => r.m_uxmlRef?.AssetGUID);
            w.WriteLine(string.Join("\t", r.m_id, tKey, tText, label, sort,
                plugin == 0 ? "" : $"{plugin} ({Names.Property(plugin)})", r.m_sortAscending,
                r.m_defaultWidth.ToString(CultureInfo.InvariantCulture), r.m_cellClass, Bindings(r).Replace('\t', ' '), uxml));
        }
        Plugin.L.LogMessage($"Colonne : catalogue « {name} » ({rows.Length} colonnes) -> {path}");
    }

    // Ajoute (ou met à jour) nos colonnes dans un catalogue qui contient leurs colonnes porteuses.
    // NB : les liaisons sont réutilisées telles quelles (écrire un BindingPath dans une RemapInfo neuve perd
    // le chemin : la cellule affiche alors « FM.UI.PersonReference »).
    private static void Inject(TableTemplate tpl, string name)
    {
        if (!_active || Defs.Count == 0) return;
        var old = tpl.m_rowData;
        if (old == null) return;
        var byId = new Dictionary<string, TableTemplate.RowData>();
        for (int i = 0; i < old.Length; i++)
            if (old[i]?.m_id is string id && !byId.ContainsKey(id)) byId[id] = old[i];

        var added = new List<TableTemplate.RowData>();
        var log = new List<string>();
        foreach (var d in Defs)
        {
            // Vue tactique : modèle de remplacement, lié sous « binding.Player. » ; ailleurs : le modèle réglé
            var donor = AutoRules.Donor(d.Source, byId.Keys);
            if (donor == null) continue;
            var src = byId[donor];
            var to = Try(() => src.m_valueBindings[0].to?.Path);
            string tactic = null;
            if (donor != d.Source)
            {
                if (!_own || !AutoRules.PlayerBinding(to, out _)) continue;
                tactic = to;
            }
            else
            {
                d.SortPath = Try(() => src.m_sortBinding?.Path).ToLowerInvariant();
                d.Property = to.StartsWith("binding.", StringComparison.OrdinalIgnoreCase) ? to.Substring(8) : null;
            }

            if (byId.TryGetValue(d.Id, out var mine))
            {
                Copy(src, mine);
                log.Add($"{d.Title} (mise à jour){Bind(src, mine, d, tactic, out _)}");
                continue;
            }
            var row = new TableTemplate.RowData();
            row.m_id = d.Id;
            Copy(src, row);
            var how = Bind(src, row, d, tactic, out bool bound);
            // Vue tactique : sans notre liaison, la colonne montrerait des buts sous notre titre
            if (tactic != null && !bound) { log.Add($"{d.Title} NON ajoutée à la vue tactique{how}"); continue; }
            added.Add(row);
            byId[d.Id] = row;
            log.Add($"{d.Title} <- {donor} ({tactic ?? d.Property}){how}");
        }
        if (log.Count == 0) return;
        _propertiesResolved = false;

        if (added.Count > 0)
        {
            var arr = new Il2CppReferenceArray<TableTemplate.RowData>(old.Length + added.Count);
            for (int i = 0; i < old.Length; i++) arr[i] = old[i];
            for (int i = 0; i < added.Count; i++) arr[old.Length + i] = added[i];
            tpl.m_rowData = arr;
            var lookup = tpl.m_rowDataLookup;      // peut ne pas être encore construit
            if (lookup != null)
                foreach (var r in added) if (!lookup.ContainsKey(r.m_id)) lookup.Add(r.m_id, r);
        }
        Plugin.L.LogMessage($"Colonne : catalogue « {name} » : {string.Join(", ", log)}.");
    }

    // Mode « propriétés » : la colonne est liée à notre propriété au lieu de celle du modèle
    // tactic : liaison du modèle dans la vue tactique (« binding.Player.goals »), null ailleurs
    private static string Bind(TableTemplate.RowData src, TableTemplate.RowData row, ColDef d, string tactic, out bool bound)
    {
        bound = false;
        if (!_own) return "";
        string prefix = "binding.", target = d.Property == null ? null : "binding." + d.Property;
        if (tactic != null && AutoRules.PlayerBinding(tactic, out var player)) { prefix = player; target = tactic; }
        string why;
        Il2CppSystem.Collections.Generic.List<RemapInfo> own;
        try { own = OwnBindings(src, target, prefix + d.OwnName, out why); }
        catch (Exception e) { own = null; why = e.Message; }
        if (own != null)
        {
            row.m_valueBindings = own;
            d.OwnBound = true;
            // Tri : le jeu demande, ligne par ligne, la valeur du chemin de tri de la colonne. Avec le chemin du modèle,
            // il triait sur les vraies valeurs du modèle (« Buts Jnr », presque toutes à 0 : tri sans effet, 3 nov.).
            // Avec notre propriété, ces demandes passent par OpenChannel comme les cellules et reçoivent nos notes.
            string sortWhy;
            string sortName = (d.Field == "rg" ||
                               (NoteModes.Mode == "na" && (d.Field == "note" || d.Field == "mmax_p90")))
                              ? d.OwnName + "sort" : d.OwnName;
            try { sortWhy = SetSortPath(row, prefix + sortName); } catch (Exception e) { sortWhy = e.Message; }
            if (sortWhy == null)
            {
                if (tactic == null) d.SortPath = (prefix + d.OwnName).ToLowerInvariant();
                bound = true;
                return $" -> {prefix}{d.OwnName} (tri compris)";
            }
            bound = tactic == null;   // vue tactique : un tri resté sur « Buts » tromperait
            return $" -> {prefix}{d.OwnName} (⚠ tri resté sur le modèle : {sortWhy})";
        }
        return $" (⚠ liaison du modèle gardée : {why})";
    }

    private static void Copy(TableTemplate.RowData src, TableTemplate.RowData row)
    {
        row.m_headerLabelBinding = src.m_headerLabelBinding;
        row.m_hintLabelBinding = src.m_hintLabelBinding;
        row.m_translationID = src.m_translationID;
        row.m_translationArgs = src.m_translationArgs;
        row.m_hintID = src.m_hintID;
        row.m_hintArgs = src.m_hintArgs;
        row.m_sortBinding = src.m_sortBinding;
        row.m_sortBindingPlugin = 0u;          // tri local (par l'interface), sur nos notes
        row.m_sortAscending = false;           // meilleures notes d'abord
        row.m_defaultWidth = src.m_defaultWidth;
        row.m_minimumWidth = src.m_minimumWidth;
        row.m_allowWidthAutoResizing = src.m_allowWidthAutoResizing;
        row.m_autoSizeCellPadding = src.m_autoSizeCellPadding;
        row.m_cellClass = src.m_cellClass;
        row.m_valueBindings = src.m_valueBindings;
        row.m_headerValueBindings = src.m_headerValueBindings;
        row.m_enableFooter = src.m_enableFooter;
        row.m_footerValueBindings = src.m_footerValueBindings;
        row.m_uxmlRef = src.m_uxmlRef;
        row.m_headerUxmlRef = src.m_headerUxmlRef;
        row.m_footerUxmlRef = src.m_footerUxmlRef;
        row.m_cellShortcuts = src.m_cellShortcuts;
        try { row._Uxml_k__BackingField = src._Uxml_k__BackingField; } catch { }
        try { row._HeaderUxml_k__BackingField = src._HeaderUxml_k__BackingField; } catch { }
        try { row._FooterUxml_k__BackingField = src._FooterUxml_k__BackingField; } catch { }
    }

    // ── 3 : affichage des notes ───────────────────────────────────────────

    // Canal ouvert par une cellule. Notre propriété : on demande au moteur celle du modèle (property est modifié)
    // et la cellule est suivie. Ancien mode : toute cellule de la propriété modèle est suivie.
    public static void OnUiOpenChannel(InteropReference reference, ref uint property, ulong key)
    {
        ColDef def;
        if ((property >> 16) == OwnPrefix && ByOwnId.TryGetValue(property, out def))
        {
            property = CarrierId(def);   // toujours, même colonnes inactives : le moteur ne connaît pas notre propriété
            _ownOpened++;
            if (!_active) return;
        }
        else
        {
            if (!_active || Notes.Count == 0) return;
            ResolveCarriers();
            if (ByProperty.Count == 0 || !ByProperty.TryGetValue(property, out def)) return;
        }
        if (reference is null) return;
        try
        {
            var ids = reference.m_id;
            int dref = 0;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i].m_id == Probe.KeyDref) { dref = ids[i].m_value; break; }
            // Diagnostic : premières cellules de chaque colonne (type de référence, valeur trouvée ou non)
            FirstCells.TryGetValue(def.Id, out var seen);
            if (seen < 3)
            {
                FirstCells[def.Id] = seen + 1;
                string r = "?";
                try { r = Names.Describe(reference); } catch { }
                float n = NoteOf(dref, def.FieldIndex);
                Plugin.L.LogInfo($"Colonne « {def.Title} » : cellule {r}, personne {dref - Probe.PersonDrefBase} -> {(float.IsNaN(n) ? "pas de valeur" : n.ToString("F1", CultureInfo.InvariantCulture))}");
            }
            if (dref != 0) KeyToCell[key] = (dref, def);
        }
        catch (Exception e) { Counters.Note("Colonne.OnUiOpenChannel", e); }
    }

    private static readonly Dictionary<string, int> FirstCells = new();

    public static void OnUiCloseChannel(ulong key) => KeyToCell.Remove(key);

    public static void MaybeReplace(ulong key, Il2CppSystem.Collections.Generic.List<TypedValue> values, int i)
    {
        if (!KeyToCell.TryGetValue(key, out var cell)) return;
        float note = ValueFor(cell.dref, cell.def);
        float shown = NoteModes.Display(cell.def.Field, note, cell.dref);
        bool decimalView = NoteModes.Mode == "na" &&
                           (cell.def.Field == "note" || cell.def.Field == "mmax_p90");
        // Profil non concerné : valeur nulle (comme une stat absente). NB : un texte vide est refusé par une cellule
        // numérique, qui garde alors le contenu de la ligne précédente (cellules recyclées au défilement).
        if (cell.def.SortOnly)
        {
            // Cle numerique PRECISE : le tri suit la valeur affichee (NA x10, GEN, code RG).
            // L'ancien arrondi de l'affichage a l'entier ecrasait la precision NA :
            // "8,8" -> 9, donc 8,8 / 8,9 / 9,0 partageaient le meme rang et l'ordre restait faux.
            int rk = NoteModes.SortKey(cell.def.Field, note, out bool absent, cell.dref);
            values[i] = float.IsNaN(note) || float.IsNaN(shown) || absent
                ? TypedValue.Null : TypedValue.Create(rk);
        }
        else if (cell.def.Field == "rg")
            values[i] = float.IsNaN(note) ? TypedValue.Null : TypedValue.Create(RgLetter(note));
        else if (decimalView)
            // Une cellule numérique FM affiche le float brut (12.399999996...) :
            // on envoie une chaîne formatée « 12,4 », comme pour la lettre RG.
            values[i] = float.IsNaN(note) ? TypedValue.Null : TypedValue.Create(NoteModes.FormatNA(note));
        else
            values[i] = float.IsNaN(note) || float.IsNaN(shown) ? TypedValue.Null : TypedValue.Create((int)Math.Round(shown));
        _replaced++;
    }

    // Plan B — remplacement direct dans la liste de valeurs décodée par GameReceiver.
    // Certaines tables (tactique) ne font pas passer leurs lots par InteropDataHandler.OnChannelDataChanged :
    // on intervient ici, au point où clés et valeurs sont encore alignées.
    private static int _decodedReplaced;
    public static void MaybeReplaceDecoded(Il2CppSystem.Span<ulong> keys,
        Il2CppSystem.Collections.Generic.List<TypedValue> values)
    {
        if (!_active || KeyToCell.Count == 0) return;
        int n = Math.Min(keys.Length, values.Count);
        for (int i = 0; i < n; i++)
        {
            if (!KeyToCell.ContainsKey(keys[i])) continue;
            MaybeReplace(keys[i], values, i);
            _decodedReplaced++;
        }
    }

    public static string Status() =>
        $"{KeyToCell.Count} cellules suivies, {_replaced} valeurs remplacées ({_decodedReplaced} décodées), {_sortReplaced} valeurs de tri remplacées, {Tables.Count} tableaux connus, menu : {_menuAdded}" +
        (_own ? $" ; propriétés à nous : {ByOwnId.Count} déclarées, {Defs.Count(d => d.OwnBound)} colonnes liées, {_ownOpened} canaux et {_ownNodes} nœuds redirigés, " +
                $"{AcceptHits} acceptations forcées, {_ownBatchFixed} lots corrigés, {_hintsReplaced} infobulles" : " ; ancien mode (porteuses)");

    // ── 4 : tri ───────────────────────────────────────────────────────────
    internal static readonly Dictionary<IntPtr, string> SortPaths = new();
    private static int _sortLogged, _sortReplaced;
    internal static int _naSortLogged;
    private static int _rankLogged;

    public static void OnSortPath(StreamedListView view, string path)
    {
        if (view == null) return;
        SortPaths[view.Pointer] = path?.ToLowerInvariant();
        _sortLogged = 0;
        if (path != null && path.Contains("fm27", StringComparison.OrdinalIgnoreCase) && _sortPathLogged++ < 5)
            Plugin.L.LogInfo($"Tri demandé sur « {path} ».");
    }
    private static int _sortPathLogged;

    public static void OnSortCleared(StreamedListView view) { if (view != null) SortPaths.Remove(view.Pointer); }

    // Notre colonne sur laquelle le tableau est trié (demandé au tableau ; repli : chemin de tri mémorisé)
    private static ColDef SortedDef(StreamedListView view)
    {
        if (view == null) return null;
        try
        {
            var t = view.TryCast<StreamedTable>();
            string col = t?.SortedColumn;
            if (!string.IsNullOrEmpty(col)) return Defs.FirstOrDefault(d => d.Id == col);
        }
        catch { }
        if (!SortPaths.TryGetValue(view.Pointer, out var path) || path == null) return null;
        string bare = path.StartsWith("binding.", StringComparison.OrdinalIgnoreCase) ? path.Substring(8) : path;
        return Defs.FirstOrDefault(d =>
            d.SortPath == path ||
            string.Equals(d.OwnName, bare, StringComparison.OrdinalIgnoreCase) ||
            path.IndexOf(d.OwnName, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    private static bool SortAscending(StreamedTable t)
    {
        try
        {
            var l = t.m_sortedColumns;
            if (l != null && l.Count > 0) return l[0].Item2;
        }
        catch { }
        return false;
    }

    // Rang de tri direct, sans passer par SortedDef (qui peut ne pas resoluer une propriete de tri
    // cachee). Le chemin de tri suffit a identifier le champ ; la note vient de Notes.
    internal static TypedValue SortRankFor(StreamedListView view, int index, string path)
    {
        if (path == null || path.IndexOf("fm27alexjv", StringComparison.OrdinalIgnoreCase) < 0)
            return null;
        int dref;
        try { dref = DrefOf(view.GetItemFromSource(index)); } catch { return null; }
        if (dref == 0) return null;
        string field = path.IndexOf("mmax", StringComparison.OrdinalIgnoreCase) >= 0 ? "mmax_p90"
                     : path.IndexOf("rg", StringComparison.OrdinalIgnoreCase) >= 0 ? "rg" : "note";
        int fi = Array.FindIndex(_fields, f => string.Equals(f, field, StringComparison.OrdinalIgnoreCase));
        float note = NoteOf(dref, fi);
        int rank = NoteModes.SortKey(field, note, out bool missing, dref);
        if (_rankLogged++ < 3)
            Plugin.L.LogInfo($"  tri direct : « {field} » -> {rank} (absent={missing})");
        if (missing)
        {
            bool asc = false;
            try { asc = SortAscending(view.TryCast<StreamedTable>()); } catch { }
            return TypedValue.Create(asc ? 1000000000 : -1000000000);
        }
        return TypedValue.Create(rank);
    }

    // Valeur de tri de la ligne « index » si le tableau est trié sur une de nos colonnes, sinon null
    public static TypedValue SortValueFor(StreamedListView view, int index, TypedValue original)
    {
        if (!_active || view == null || index < 0) return null;
        var def = SortedDef(view);
        if (def == null) return null;
        int dref;
        try { dref = DrefOf(view.GetItemFromSource(index)); }
        catch (Exception e) { Counters.Note("Colonne.SortValueFor", e); return null; }
        // Ligne qui n'est pas elle-même la personne (vue tactique) : la valeur reçue par notre canal de tri reste
        if (dref == 0) return null;
        float note = ValueFor(dref, def);
        int rank = NoteModes.SortKey(def.Field, note, out bool missing, dref);
        _sortReplaced++;
        if (_sortLogged++ < 3)
            Plugin.L.LogInfo($"  tri « {def.Title} » : ligne {index}, joueur {dref - Probe.PersonDrefBase} -> {rank}" +
                             (missing ? " (absent)" : ""));
        // Les valeurs absentes (POT vide chez un gardien, TSV illisible) vont TOUJOURS en fin
        // de liste, que le tri soit croissant ou decroissant. Un simple -1 les mettait en tete
        // en tri croissant : c'etait le bug du tri NA POT / GEN POT.
        if (missing)
        {
            bool asc = false;
            try { asc = SortAscending(view.TryCast<StreamedTable>()); } catch { }
            return TypedValue.Create(asc ? 1000000000 : -1000000000);
        }
        return TypedValue.Create(rank);
    }

    private static int DrefOf(Il2CppSystem.Object item)
    {
        if (item == null) return 0;
        InteropReference r = null;
        try
        {
            var tv = item.TryCast<TypedValue>();
            var o = tv != null ? tv.Get() : item;
            r = o?.TryCast<InteropReference>();
        }
        catch { }
        if (r == null) return 0;
        var ids = r.m_id;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i].m_id == Probe.KeyDref) return ids[i].m_value;
        return 0;
    }

    // ── 5 : filtre ────────────────────────────────────────────────────────

    // Dernière liste complète reçue par chaque tableau (pour refiltrer quand le seuil change)
    private static readonly Dictionary<IntPtr, Il2CppSystem.Collections.IList> LastLists = new();

    // Maj+F11 / Ctrl+F11 : seuil du filtre ±5, mémorisé dans le fichier de réglage, liste refiltrée
    public static void AdjustFilter(int delta)
    {
        if (!_active) { Plugin.L.LogWarning("Filtre : colonnes inactives."); return; }
        _minNote = Math.Clamp(_minNote + delta, 0, 100);
        try
        {
            // Fichier illisible : l'exception empêche de le réécrire à partir de rien
            var lines = File.Exists(ConfigPath) ? Lecture.Lignes(ConfigPath).ToList() : new List<string>();
            int i = lines.FindIndex(l => l.TrimStart().StartsWith("filtre_min="));
            if (i >= 0) lines[i] = "filtre_min=" + _minNote; else lines.Add("filtre_min=" + _minNote);
            File.WriteAllLines(ConfigPath + ".tmp", lines);
            File.Move(ConfigPath + ".tmp", ConfigPath, true);
        }
        catch (Exception e) { Plugin.L.LogWarning("Filtre : enregistrement du seuil : " + e.Message); }
        int refreshed = 0;
        foreach (var t in Tables)
        {
            try
            {
                if (t.panel == null || !LastLists.TryGetValue(t.Pointer, out var original)) continue;
                t.SetList(original);   // repasse par le filtre avec le nouveau seuil
                refreshed++;
            }
            catch (Exception e) { Plugin.L.LogWarning("Filtre : rafraîchissement : " + e.Message); }
        }
        Plugin.L.LogMessage($"Filtre : seuil = {_minNote}{(_minNote == 0 ? " (désactivé)" : "")}, {refreshed} liste(s) refiltrée(s).");
    }

    public static Il2CppSystem.Collections.Generic.List<TypedValue> Filter(StreamedTable table, Il2CppSystem.Collections.IList list)
    {
        if (!_active || list == null || table == null || Defs.Count == 0) return null;
        if (!NotesGate.Allows(_notesSha)) return null;   // notes non admises : liste du jeu, ni filtrée ni rangée
        int total;
        try { total = list.Cast<Il2CppSystem.Collections.ICollection>().Count; } catch { return null; }
        if (total <= _minRows) return null;
        // Tableau qui connaît nos colonnes (joueurs ou staff selon le catalogue)
        bool Has(ColDef d) { try { return table.EntryForColumn(d.Id) != null; } catch { return false; } }
        var mine = Defs.Where(Has).ToList();
        if (mine.Count == 0) return null;
        LastLists[table.Pointer] = list;
        // Les longues listes (recherche) viennent du moteur, déjà triées par lui : si le tableau est trié sur
        // une de nos colonnes, c'est nous qui les rangeons par note.
        var sortDef = SortedDef(table);
        int field = Array.FindIndex(_fields, f => string.Equals(f, _filterField, StringComparison.OrdinalIgnoreCase));
        // Le filtre ne s'applique qu'aux tableaux qui ont une colonne de ce champ (la note des joueurs, pas le staff)
        bool filter = _minNote > 0 && field >= 0 && mine.Any(d => d.FieldIndex == field);
        if (!filter && sortDef == null) return null;
        var kept = new List<(TypedValue tv, float key)>();
        int persons = 0;
        for (int i = 0; i < total; i++)
        {
            var item = list[i];
            int dref = DrefOf(item);
            var tv = item?.TryCast<TypedValue>();
            if (tv == null) continue;
            if (dref == 0) { kept.Add((tv, float.NaN)); continue; }
            persons++;
            if (filter)
            {
                float note = NoteOf(dref, field);
                if (float.IsNaN(note) || note < _minNote) continue;
            }
            // Le tri des longues listes doit suivre la VALEUR AFFICHEE (NA / GEN), pas la note brute :
            // sinon les deux chemins de tri pouvaient disagree. ValueFor couvre aussi la colonne « marge ».
            float key = 0f;
            if (sortDef != null)
            {
                int sk = NoteModes.SortKey(sortDef.Field, ValueFor(dref, sortDef), out bool missingKey, dref);
                key = missingKey ? float.NaN : (float)sk;
            }
            kept.Add((tv, key));
        }
        if (persons == 0) return null;
        bool asc = false;
        if (sortDef != null)
        {
            asc = SortAscending(table);
            // sans note (NaN) toujours en fin de liste ; tri stable
            var ordered = asc
                ? kept.Select((k, i) => (k, i)).OrderBy(x => float.IsNaN(x.k.key) ? 1 : 0).ThenBy(x => x.k.key).ThenBy(x => x.i)
                : kept.Select((k, i) => (k, i)).OrderBy(x => float.IsNaN(x.k.key) ? 1 : 0).ThenByDescending(x => x.k.key).ThenBy(x => x.i);
            kept = ordered.Select(x => x.k).ToList();
        }
        var result = new Il2CppSystem.Collections.Generic.List<TypedValue>();
        foreach (var k in kept) result.Add(k.tv);
        string tname = "";
        try { tname = table.name; } catch { }
        Plugin.L.LogMessage($"Liste : tableau « {tname} », {total} lignes -> {result.Count}" +
                            (filter ? $" ({_filterField} ≥ {_minNote})" : "") +
                            (sortDef != null ? $", rangées par « {sortDef.Title} » ({(asc ? "croissant" : "décroissant")})" : "") + ".");
        return result;
    }

    // ── 6 : menu « insérer une colonne » ──────────────────────────────────
    private static int _menuAdded;

    public static void AddToMenu(StreamedTableViewSettingsCollection coll)
    {
        if (!_active || coll == null || Defs.Count == 0) return;
        var data = coll.m_contextMenuData;
        if (data == null) { MenuDiag(coll, "m_contextMenuData vide", null); return; }
        // seulement les menus de tableaux de joueurs, et une seule fois
        var leaves = new List<string>();
        foreach (var e in data) Walk(e, id => leaves.Add(id));
        bool done = Defs.Any(d => leaves.Contains(d.Id));
        bool players = leaves.Any(id => id == "age" || id == "name" || id == "average-rating" || id == "height" || Defs.Any(d => d.Source == id));
        MenuDiag(coll, $"{data.Length} catégories, {leaves.Count} colonnes, joueurs={players}, déjà fait={done}", data);
        if (!players || done) return;

        var cat = new SIDropdownElement<string>();
        cat.DisplayValue = new SI.Translation.TranslationID(0, _category);
        cat.ChildList = new Il2CppSystem.Collections.Generic.List<SIDropdownElement<string>>();
        foreach (var d in Defs)
        {
            var leaf = new SIDropdownElement<string>();
            leaf.DisplayValue = new SI.Translation.TranslationID(0, d.Title);
            leaf.PropertyValue = d.Id;
            cat.ChildList.Add(leaf);
        }
        var arr = new Il2CppReferenceArray<SIDropdownElement<string>>(data.Length + 1);
        for (int i = 0; i < data.Length; i++) arr[i] = data[i];
        arr[data.Length] = cat;
        coll.m_contextMenuData = arr;
        _menuAdded++;
        string label = Try(() => cat.DisplayValue.TranslatedString);
        Plugin.L.LogMessage($"Menu : catégorie « {_category} » ajoutée ({Defs.Count} colonnes) ; libellé affiché = « {label} ».");
    }

    private static readonly HashSet<IntPtr> MenuSeen = new();

    private static void MenuDiag(StreamedTableViewSettingsCollection coll, string what, Il2CppReferenceArray<SIDropdownElement<string>> data)
    {
        if (!MenuSeen.Add(coll.Pointer)) return;
        string name = "?";
        try { name = coll.name; } catch { }
        var sb = new StringBuilder();
        try
        {
            for (int i = 0; data != null && i < data.Length && i < 12; i++)
            {
                var e = data[i];
                string label = Try(() => e.DisplayValue.TranslatedString), v = Try(() => e.PropertyValue);
                int n = 0; try { n = e.ChildList?.Count ?? 0; } catch { }
                sb.Append($" [{label}|{v}|{n} enfants]");
            }
        }
        catch { }
        Plugin.L.LogMessage($"Menu : collection « {name} » : {what}.{sb}");
    }

    public static void OnPopulateMenu(Il2CppSystem.Collections.Generic.List<string> ids)
    {
        if (_populateLogged++ >= 3) return;
        var sb = new StringBuilder();
        try { for (int i = 0; ids != null && i < ids.Count && i < 10; i++) sb.Append(ids[i]).Append(' '); } catch { }
        Plugin.L.LogMessage($"Menu : PopulateContextMenuColumns, {ids?.Count ?? 0} identifiants : {sb}");
    }
    private static int _populateLogged;

    private static void Walk(SIDropdownElement<string> e, Action<string> onLeaf)
    {
        if (e == null) return;
        string v = null;
        try { v = e.PropertyValue; } catch { }
        if (!string.IsNullOrEmpty(v)) onLeaf(v);
        var children = e.ChildList;
        if (children == null) return;
        for (int i = 0; i < children.Count; i++) Walk(children[i], onLeaf);
    }

    // ── Tableaux affichés (F11 : ajouter notre 1re colonne au tableau à l'écran) ──
    private static readonly List<StreamedTable> Tables = new();

    public static void Remember(StreamedTable t)
    {
        if (t == null) return;
        foreach (var x in Tables) if (x.Pointer == t.Pointer) return;
        Tables.Add(t);
        if (Tables.Count > 30) Tables.RemoveAt(0);
    }

    // F11 : ajoute toutes nos colonnes (dans l'ordre du fichier de réglage) au tableau affiché.
    // On peut ensuite retirer celles qu'on ne veut pas et enregistrer l'affichage dans le jeu.
    public static void AddToVisibleTables()
    {
        RemoveSuppressedColumnsFromVisibleTables();
        if (!_active || Defs.Count == 0) { Plugin.L.LogWarning("F11 : colonnes inactives (actif=1 dans " + ConfigPath + ", relu automatiquement)."); return; }
        int tablesDone = 0, visible = 0;
        for (int i = Tables.Count - 1; i >= 0; i--)
        {
            var t = Tables[i];
            try
            {
                if (t.panel == null) continue;
                visible++;
                int n = 0;
                for (int k = 0; k < Defs.Count; k++)
                {
                    var id = Defs[k].Id;
                    TableTemplate.RowData entry = null;
                    try { entry = t.EntryForColumn(id); } catch { }
                    if (entry == null) continue;   // colonne d'un autre catalogue (joueurs / staff)
                    try { t.RemoveColumn(id); } catch { }
                    t.AddColumn(id, 1 + n);
                    n++;
                }
                if (n == 0) continue;
                Garder(SafeTableName(t), null);
                Layouts.Remove(SafeTableName(t));
                tablesDone++;
                CellColors.Recolor(t);
                Plugin.L.LogMessage($"F11 : {n} colonne(s) ajoutée(s) au tableau « {t.name} ».");
            }
            catch (Exception e) { Plugin.L.LogWarning($"F11 : tableau {i} : {e.Message}"); }
        }
        Plugin.L.LogMessage($"F11 : {visible} tableaux affichés, colonnes ajoutées à {tablesDone}.");
    }

    // ── Ajout automatique ───────────────────────────────────────────────
    // À InitialiseColumns, la liste des colonnes du tableau n'est pas encore remplie : on la relit depuis la
    // boucle du jeu et on décide quand son nombre ne bouge plus (règle : AutoRules.Decide).
    private sealed class WaitingTable
    {
        public StreamedTable Table;
        public int Count = -1;
        public System.DateTime Next, Until;
    }

    private static readonly Dictionary<IntPtr, WaitingTable> WaitingTables = new();
    // v241c : dernière vue de chaque tableau où l'on voyait nos colonnes (nom du tableau -> colonnes dans l'ordre)
    private static readonly Dictionary<string, List<string>> Layouts = new(StringComparer.Ordinal);
    private static System.DateTime _nextLayout;

    // v243g : la place choisie à la main est gardée d'un lancement à l'autre. Écrite seulement après un glisser ;
    // F11 (qui remet nos colonnes au début) l'oublie
    private static Dictionary<string, List<string>> _gardees;

    private static Dictionary<string, List<string>> Gardees()
    {
        if (_gardees != null) return _gardees;
        _gardees = ColonnePlaces.Lire();
        foreach (var kv in _gardees) if (!Layouts.ContainsKey(kv.Key)) Layouts[kv.Key] = kv.Value.ToList();
        if (_gardees.Count > 0) Plugin.L.LogMessage("COLONNES places reprises du lancement précédent : " + string.Join(", ", _gardees.Keys));
        return _gardees;
    }

    // vue = null : oublier la place de ce tableau
    private static void Garder(string table, List<string> vue)
    {
        if (table == "?") return;
        var places = Gardees();
        if (vue != null) places[table] = vue.ToList();
        else if (!places.Remove(table)) return;
        ColonnePlaces.Ecrire(places);
    }

    // La vue du tableau, gardée si elle montre nos colonnes. why : ce qui l'a déclenchée (journal)
    internal static void SnapshotLayout(StreamedTable t, string why)
    {
        if (t == null || !_active || Defs.Count == 0) return;
        try
        {
            if (t.panel == null) return;
            var ids = ColumnIds(t);
            if (!AutoRules.WorthRemembering(ids, Defs.Select(d => d.Id).ToList())) return;
            string name = SafeTableName(t);
            if (Layouts.TryGetValue(name, out var old) && old.SequenceEqual(ids)) return;
            Layouts[name] = ids;
            if (why != "periodique") Plugin.L.LogMessage($"COLONNES place retenue ({why}) « {name} » : {string.Join(" ", ids.Take(40))}");
        }
        catch { }
    }

    // v241c : déplacement demandé à la main (id déplacé, id qui précède l'arrivée, vue d'avant) : si le jeu reconstruit le tableau sans nos colonnes
    // pendant le déplacement, c'est cette demande qu'on rejoue, pas la place par défaut
    private static (IntPtr Table, string Moved, string Target, int Rang, List<string> Before, System.DateTime At) _move;
    private static int _journal;
    // v243d : à la fin du glisser (OnEndReorder), le tableau tiré et la place d'arrivée, juste avant le déplacement par noms.
    // Le jeu a plusieurs exemplaires d'un tableau : sans ce repère, le déplacement était lu sur le mauvais
    private static (StreamedTable Table, int Rang, System.DateTime At) _lacher;
    // v243e : la place lue à l'écran (titres et souris) ; la place du jeu ne désigne pas l'endroit du lâcher pour nos colonnes
    private static (string Tiree, string Devant, int Rang, System.DateTime At) _ecran;
    private static (StreamedTable Table, System.DateTime At) _aVoir;

    internal static void DragEnded(StreamedTable t, string tiree, int rang)
    {
        _lacher = (t, rang, System.DateTime.UtcNow);
        _ecran = default;
        if (_journal++ < 200) Plugin.L.LogMessage($"COLONNES glisser de « {tiree} » terminé dans « {SafeTableName(t)} », place d'arrivée donnée par le jeu {rang}");
        try
        {
            var entetes = EnTetes(t);
            var souris = UnityEngine.InputSystem.Mouse.current;
            if (souris == null || t.panel == null || UnityEngine.Screen.width <= 0) return;
            // Souris en pixels de l'écran, titres en unités de l'interface : seule la largeur compte
            float x = souris.position.ReadValue().x * t.panel.visualTree.worldBound.width / UnityEngine.Screen.width;
            var place = AutoRules.Drop(entetes, tiree, x);
            _ecran = (tiree, place.Devant, place.Rang, System.DateTime.UtcNow);
            if (_journal++ < 200) Plugin.L.LogMessage($"COLONNES lâchée à x={x:0} : après « {place.Devant} » (place {place.Rang}) ; titres : {Titres(entetes)}");
        }
        catch (Exception e) { if (_journal++ < 200) Plugin.L.LogMessage("COLONNES place à l'écran illisible : " + e.GetType().Name + " " + e.Message); }
    }

    private static List<(string Id, float X, float Largeur)> EnTetes(StreamedTable t)
    {
        var liste = new List<(string, float, float)>();
        var colonnes = t.m_columns;
        for (int i = 0; colonnes != null && i < colonnes.Count; i++)
        {
            var titre = colonnes[i]?.HeaderElement;
            var r = titre == null ? default : titre.worldBound;
            liste.Add((colonnes[i]?.ColumnID ?? "", r.x, r.width));
        }
        return liste;
    }

    private static string Titres(List<(string Id, float X, float Largeur)> entetes) =>
        string.Join(" | ", entetes.Take(30).Select(e => $"{e.Id}@{e.X:0}+{e.Largeur:0}"));

    internal static void MoveRequested(StreamedTable t, string moved, string target, int rang = -1, string comment = "par noms")
    {
        try
        {
            var ids = ColumnIds(t);
            // Un même geste peut passer par les deux méthodes du jeu : la place visée connue est gardée
            if (rang < 0 && _move.Moved == moved && _move.Target == target && (System.DateTime.UtcNow - _move.At).TotalSeconds < 1) rang = _move.Rang;
            if (rang < 0 && (System.DateTime.UtcNow - _lacher.At).TotalSeconds < 1) rang = _lacher.Rang;
            if (_ecran.Tiree == moved && Defs.Any(d => d.Id == moved) && (System.DateTime.UtcNow - _ecran.At).TotalSeconds < 1)
            {
                target = _ecran.Devant;
                rang = _ecran.Rang;
                comment = "lâcher lu à l'écran";
            }
            _move = (t.Pointer, moved, target, rang, ids, System.DateTime.UtcNow);
            if (_journal++ < 200) Plugin.L.LogMessage($"COLONNES vue d'avant ({ids?.Count ?? -1}) : {string.Join(" | ", (ids ?? new List<string>()).Take(10))} … {string.Join(" | ", (ids ?? new List<string>()).Skip(Math.Max(0, (ids?.Count ?? 0) - 4)))}");
            if (_journal++ < 200) Plugin.L.LogMessage($"COLONNES déplacement demandé « {moved} » après « {target} » dans « {SafeTableName(t)} » ({comment}, place visée {rang}, partie de {ids?.IndexOf(moved) ?? -1} ; nos colonnes : {(ids ?? new List<string>()).Count(i => Defs.Any(d => d.Id == i))})");
        }
        catch { }
    }

    // Déplacement par positions (StreamedTable.MoveColumn(newIndex, oldIndex)) : on retrouve les colonnes dans la vue d'avant
    internal static void MoveRequestedIndex(StreamedTable t, int newIndex, int oldIndex)
    {
        try
        {
            var ids = ColumnIds(t);
            if (ids == null || oldIndex < 0 || oldIndex >= ids.Count || newIndex < 0 || newIndex >= ids.Count) { if (_journal++ < 60) Plugin.L.LogMessage($"COLONNES déplacement par positions {oldIndex} -> {newIndex} hors de la vue ({ids?.Count ?? -1} colonnes)"); return; }
            var rest = ids.ToList();
            rest.RemoveAt(oldIndex);
            MoveRequested(t, ids[oldIndex], newIndex == 0 ? "" : rest[newIndex - 1], newIndex, "par positions");
        }
        catch { }
    }

    // Déplacement par noms (StreamedTableView.MoveColumn(string, string)) : le tableau est celui qui montre ces deux colonnes
    internal static void MoveRequestedView(string moved, string target)
    {
        try
        {
            bool Montre(StreamedTable x) => x != null && x.panel != null && (ColumnIds(x)?.Contains(moved ?? "") ?? false);
            // Le tableau qu'on vient de tirer ; sinon, un tableau nommé avant un tableau sans nom, le plus large d'abord
            var tire = (System.DateTime.UtcNow - _lacher.At).TotalSeconds < 1 && Montre(_lacher.Table) ? _lacher.Table
                : Tables.ToArray().Where(Montre).OrderByDescending(x => SafeTableName(x) != "?").ThenByDescending(x => ColumnIds(x).Count).FirstOrDefault();
            if (tire != null) { MoveRequested(tire, moved, target); return; }
            if (_journal++ < 60) Plugin.L.LogMessage($"COLONNES déplacement demandé « {moved} » vers « {target} » : aucun tableau connu ne montre cette colonne");
        }
        catch { }
    }

    internal static void Rebuilding(StreamedTable t)
    {
        try
        {
            if (_journal++ < 60)
            {
                var ids = ColumnIds(t) ?? new List<string>();
                double since = _move.Table == t.Pointer ? (System.DateTime.UtcNow - _move.At).TotalMilliseconds : -1;
                Plugin.L.LogMessage($"COLONNES reconstruction du tableau « {SafeTableName(t)} » : {ids.Count} colonnes, dont {ids.Count(i => Defs.Any(d => d.Id == i))} des nôtres ; dernier déplacement demandé il y a {(since < 0 ? "jamais" : since.ToString("0") + " ms")}");
            }
        }
        catch { }
    }

    // Vue voulue après un déplacement demandé il y a moins de 8 s : la vue d'avant, la colonne déplacée remise à la place visée
    private static List<string> MovedLayout(StreamedTable t)
    {
        if (_move.Before == null || (System.DateTime.UtcNow - _move.At).TotalSeconds > 8) return null;
        var ours = Defs.Select(d => d.Id).ToList();
        if (!ours.Contains(_move.Moved)) return null;
        // v243 : le jeu signale parfois le déplacement sur un autre exemplaire du tableau que celui qu'il reconstruit
        if (_move.Table != t.Pointer && !AutoRules.SameColumns(ColumnIds(t), _move.Before, ours)) return null;
        return AutoRules.Move(_move.Before, _move.Moved, _move.Target, _move.Rang);
    }

    // Toutes les 1,5 s : la vue en cours de chaque tableau affiché (la personne a pu déplacer une colonne)
    public static void TickLayout()
    {
        var now = System.DateTime.UtcNow;
        if (_aVoir.Table != null && now >= _aVoir.At)
        {
            var vu = _aVoir.Table;
            _aVoir = default;
            try { if (vu.panel != null) Plugin.L.LogMessage("COLONNES à l'écran après déplacement : " + Titres(EnTetes(vu))); } catch { }
        }
        if (now < _nextLayout || !_active || Defs.Count == 0) return;
        _nextLayout = now.AddMilliseconds(1500);
        foreach (var t in Tables.ToArray()) SnapshotLayout(t, "periodique");
    }
    private static readonly Dictionary<IntPtr, (System.DateTime At, int Times)> Additions = new();
    private static bool _autoAdd = true;
    private static int _autoLogged;

    public static void QueueAutoAdd(StreamedTable t)
    {
        if (t == null) return;
        var now = System.DateTime.UtcNow;
        WaitingTables[t.Pointer] = new WaitingTable { Table = t, Next = now.AddMilliseconds(300), Until = now.AddSeconds(60) };
    }

    public static void TickAutoAdd()
    {
        if (WaitingTables.Count == 0) return;
        var now = System.DateTime.UtcNow;
        foreach (var kv in WaitingTables.Where(x => now >= x.Value.Next).ToArray())
        {
            var w = kv.Value;
            w.Next = now.AddMilliseconds(500);
            try { if (TryAutoAdd(w, now >= w.Until)) WaitingTables.Remove(kv.Key); }
            catch (Exception e)
            {
                WaitingTables.Remove(kv.Key);
                Plugin.L.LogWarning("AJOUT_AUTO échec : " + e.GetBaseException().Message);
            }
        }
    }

    // Vrai quand ce tableau n'a plus à être surveillé. last : délai écoulé, on conclut avec ce qu'on voit.
    private static bool TryAutoAdd(WaitingTable w, bool last)
    {
        var t = w.Table;
        var ids = t.panel == null ? null : ColumnIds(t);
        if (ids == null || ids.Count == 0 || ids.Count != w.Count)
        {
            w.Count = ids?.Count ?? -1;
            if (!last) return false;
            AutoLog(t, "abandon, liste de colonnes jamais prête", ids);
            return true;
        }
        RemoveSuppressedColumns(t);
        if (!_autoAdd || !_active || Defs.Count == 0) return true;
        ids = ColumnIds(t) ?? ids;
        var ours = Defs.Select(d => d.Id).ToList();   // v240b : la condition (colonne COND) n'existe que si la personne l'a allumée : elle s'ajoute alors comme les autres
        var offered = ours.Where(id => Offers(t, id)).ToList();
        if (offered.Count == 0 && !last) return false;   // catalogue peut-être pas encore chargé
        var decision = AutoRules.Decide(SafeTableName(t), ids, ours, offered.Count, out var why);
        if (decision != AutoRules.Attach.Add)
        {
            if (decision == AutoRules.Attach.Present)
            {
                RestoreColumns(t, ids, ours, offered);
                CellColors.Recolor(t);
            }
            AutoLog(t, why, ids);
            return true;
        }
        // Garde contre une boucle : au plus un ajout toutes les 5 s et 20 par tableau
        if (Additions.TryGetValue(t.Pointer, out var done))
        {
            if (done.Times >= 20) return true;
            if ((System.DateTime.UtcNow - done.At).TotalSeconds < 5) return false;
        }
        Additions[t.Pointer] = (System.DateTime.UtcNow, done.Times + 1);
        var others = offered.Where(id => id != ConditionId).ToList();
        var moved = MovedLayout(t);
        if (moved == null && _move.Before != null && (System.DateTime.UtcNow - _move.At).TotalSeconds <= 8 && ours.Contains(_move.Moved) && _journal++ < 200)
            Plugin.L.LogMessage($"COLONNES déplacement de « {_move.Moved} » non rejoué dans « {SafeTableName(t)} » (autre tableau ou place introuvable)");
        var deplacee = moved != null ? _move.Moved : null;
        if (moved != null)
        {
            Layouts[SafeTableName(t)] = moved;
            Plugin.L.LogMessage($"COLONNES déplacement rejoué après reconstruction : « {_move.Moved} » après « {_move.Target} »");
            _move = default;
        }
        Gardees();
        Annonce.Repere = t;   // v244 : repli pour afficher un message
        Layouts.TryGetValue(SafeTableName(t), out var layout);
        if (layout != null && offered.Any(layout.Contains))
        {
            // v241c : la personne a placé nos colonnes : elles reviennent où elle les avait mises, dans l'ordre de cette vue
            foreach (var id in offered.OrderBy(x => layout.IndexOf(x) < 0 ? int.MaxValue : layout.IndexOf(x)).ToList())
            {
                var cur = ColumnIds(t) ?? new List<string>();
                int place = AutoRules.PlaceFromLayout(id, cur, layout);
                if (place < 0) place = id == ConditionId ? (HeartIndex(cur) >= 0 ? HeartIndex(cur) + 1 : 1 + others.Count) : 1 + others.IndexOf(id);
                t.AddColumn(id, Math.Min(place, cur.Count));
            }
        }
        else
        {
        for (int i = 0; i < others.Count; i++) t.AddColumn(others[i], 1 + i);
        if (offered.Contains(ConditionId))
        {
            // v240c : COND juste à droite de la colonne « condition » du jeu (le cœur) quand le tableau en a une, sinon avec les nôtres
            var now = ColumnIds(t) ?? new List<string>();
            int heart = HeartIndex(now);
            t.AddColumn(ConditionId, heart >= 0 ? heart + 1 : 1 + others.Count);
        }
        }
        var after = ColumnIds(t) ?? new List<string>();
        if (deplacee != null && after.Contains(deplacee)) Garder(SafeTableName(t), after);
        if (deplacee != null && _journal++ < 200)
        {
            _aVoir = (t, System.DateTime.UtcNow.AddSeconds(1));   // les titres n'ont leur place qu'après la mise en page
            int ou = after.IndexOf(deplacee);
            Plugin.L.LogMessage($"COLONNES place obtenue « {deplacee} » : {ou}, après « {(ou > 0 ? after[ou - 1] : "")} », avant « {(ou >= 0 && ou + 1 < after.Count ? after[ou + 1] : "")} »");
        }
        CellColors.Recolor(t);   // sans cela les cellules restent blanches jusqu'au premier tri
        AutoLog(t, $"{offered.Count} colonne(s) ajoutée(s), {offered.Count(after.Contains)} relue(s) dans le tableau", ids);
        return true;
    }

    private static List<string> ColumnIds(StreamedTable t)
    {
        try
        {
            var list = t.m_columnIDs;
            if (list == null) return null;
            var ids = new List<string>();
            foreach (var id in list) ids.Add(id);
            return ids;
        }
        catch { return null; }
    }

    private static bool Offers(StreamedTable t, string id)
    {
        try { return t.EntryForColumn(id) != null; } catch { return false; }
    }

    private static string SafeTableName(StreamedTable t)
    {
        try
        {
            string n = t.name;
            if (string.IsNullOrEmpty(n)) return "?";
            return n.Length > 80 ? n.Substring(0, 80) : n;
        }
        catch { return "?"; }
    }

    // Une ligne par tableau examiné, avec ses colonnes : de quoi comprendre un refus après un essai
    private static void AutoLog(StreamedTable t, string what, List<string> ids)
    {
        if (_autoLogged++ >= 80) return;
        Plugin.L.LogMessage($"AJOUT_AUTO tableau « {SafeTableName(t)} » : {what} ; {ids?.Count ?? 0} colonnes " +
                            $"[{string.Join(" ", (ids ?? new List<string>()).Take(40))}]");
    }

    // Titre de nos colonnes
    public static void OnHeaderText(string columnId, ref string text)
    {
        if (!_active || columnId == null) return;
        foreach (var d in Defs) if (d.Id == columnId) { text = d.Title; return; }
    }

    // Infobulle de nos colonnes (sinon : celle de la colonne modèle, ex. « Matchs en sélection »)
    public static void OnHintText(string columnId, ref string text)
    {
        if (!_active || columnId == null) return;
        foreach (var d in Defs)
        {
            if (d.Id != columnId) continue;
            string mine = d.Hint ?? $"{d.Title} (calculée par L'Adjoint 27)";
            if (_hintsReplaced++ < 3) Plugin.L.LogInfo($"Colonne « {d.Title} » : infobulle « {text} » -> « {mine} »");
            text = mine;
            return;
        }
    }

    private static string Bindings(TableTemplate.RowData r)
    {
        var sb = new StringBuilder();
        try
        {
            var l = r.m_valueBindings;
            for (int j = 0; l != null && j < l.Count; j++) sb.Append(l[j].from).Append("->").Append(Try(() => l[j].to?.Path)).Append("; ");
        }
        catch (Exception e) { sb.Append("err:" + e.Message); }
        return sb.ToString().Trim();
    }

    private static string Try(Func<string> f) { try { return f() ?? ""; } catch { return "err"; } }
    private static string Safe(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
}

[HarmonyPatch]
internal static class ColonnePatches
{
    // Catalogue de colonnes chargé depuis les bundles (méthode sans paramètre : sûre à accrocher).
    // NB : ne pas accrocher StreamedTable.OnFactoryAssetLoaded : son paramètre ResourceHandle<TableTemplate>
    // (structure générique) est mal transmis par Il2CppInterop et fait planter le jeu (2 nov. 2026).
    [HarmonyPatch(typeof(TableTemplate), nameof(TableTemplate.OnAfterDeserialize))]
    [HarmonyPostfix]
    private static void TemplateDeserializedPostfix(TableTemplate __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnTemplate(null, __instance, "chargement"); }
        catch (Exception e) { Counters.Note("Colonne.TemplateDeserialized", e); }
    }

    // v241c : avant que le jeu reconstruise le tableau, la vue d'avant (nos colonnes y sont à la place voulue par la personne)
    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.InitialiseColumns))]
    [HarmonyPrefix]
    private static void InitialiseColumnsPrefix(StreamedTable __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.Rebuilding(__instance); Colonne.SnapshotLayout(__instance, "avant reconstruction"); } catch { }
    }

    // v241c : colonne déplacée à la main : la vue qui en résulte est retenue (le jeu peut reconstruire le tableau juste après)
    // Les deux déplacements du jeu : par positions (StreamedTable, int/int) et par noms (StreamedTableView, string/string)
    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.MoveColumn), new[] { typeof(int), typeof(int) })]
    [HarmonyPrefix]
    private static void MoveColumnIndexPrefix(StreamedTable __instance, int __0, int __1)   // __0 = arrivée, __1 = départ
    {
        using var perf = Perf.Measure();
        try { Colonne.MoveRequestedIndex(__instance, __0, __1); } catch { }
    }

    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.MoveColumn), new[] { typeof(int), typeof(int) })]
    [HarmonyPostfix]
    private static void MoveColumnIndexPostfix(StreamedTable __instance, int __0, int __1)
    {
        using var perf = Perf.Measure();
        try { Colonne.SnapshotLayout(__instance, "déplacement par positions " + __1 + " -> " + __0); } catch { }
    }

    // v243d : fin du glisser d'une colonne (paramètres : la colonne, objet, et sa place d'arrivée)
    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.OnEndReorder))]
    [HarmonyPrefix]
    private static void EndReorderPrefix(StreamedTable __instance, StreamedTable.Column __0, int __1)
    {
        using var perf = Perf.Measure();
        try { Colonne.DragEnded(__instance, __0?.ColumnID ?? "", __1); } catch { }
    }

    [HarmonyPatch(typeof(StreamedTableView), nameof(StreamedTableView.MoveColumn), new[] { typeof(string), typeof(string) })]
    [HarmonyPrefix]
    private static void MoveColumnNamePrefix(string __0, string __1)
    {
        using var perf = Perf.Measure();
        try { Colonne.MoveRequestedView(__0, __1); } catch { }
    }

    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.InitialiseColumns))]
    [HarmonyPostfix]
    private static void InitialiseColumnsPostfix(StreamedTable __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.Remember(__instance); } catch (Exception e) { Counters.Note("Colonne.Remember", e); }
        try { Colonne.QueueAutoAdd(__instance); } catch (Exception e) { Counters.Note("Colonne.QueueAutoAdd", e); }
    }

    // Menu « insérer une colonne » : on ajoute notre catégorie avant qu'il soit construit
    [HarmonyPatch(typeof(StreamedTableViewSettingsCollection), nameof(StreamedTableViewSettingsCollection.BuildContextMenuData))]
    [HarmonyPrefix]
    private static void BuildContextMenuDataPrefix(StreamedTableViewSettingsCollection __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.AddToMenu(__instance); } catch (Exception e) { Plugin.L.LogWarning("Menu : " + e); }
    }

    [HarmonyPatch(typeof(StreamedTableViewSettingsCollection), nameof(StreamedTableViewSettingsCollection.PopulateContextMenuColumns))]
    [HarmonyPrefix]
    private static void PopulateContextMenuColumnsPrefix(Il2CppSystem.Collections.Generic.List<string> __2)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnPopulateMenu(__2); } catch { }
    }

    // Choix du tri local (chemin) / moteur
    [HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.SetSortingBinding), new[] { typeof(int), typeof(string), typeof(bool) })]
    [HarmonyPrefix]
    private static void SetSortingBindingPathPrefix(StreamedListView __instance, string __1)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnSortPath(__instance, __1); } catch { }
    }

    [HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.SetSortingBinding), new[] { typeof(int), typeof(uint), typeof(bool) })]
    [HarmonyPrefix]
    private static void SetSortingBindingEnginePrefix(StreamedListView __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnSortPath(__instance, null); } catch { }
    }

    [HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.ClearSortingState))]
    [HarmonyPrefix]
    private static void ClearSortingStatePrefix(StreamedListView __instance)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnSortCleared(__instance); } catch { }
    }

    // Valeur de tri d'une ligne : on rappelle la méthode d'origine avec la note (garde contre la récursion)
    [ThreadStatic] private static bool _inSort;

    [HarmonyPatch(typeof(StreamedListView), nameof(StreamedListView.ProcessSortingDataChanged))]
    [HarmonyPrefix]
    private static bool ProcessSortingDataChangedPrefix(StreamedListView __instance, SI.Bindable.Bindings.Key __0, TypedValue __1, int __2, byte __3)
    {
        if (_inSort) return true;
        TypedValue note = null;
        // Chemin de tri mémorisé : le secours NA ci-dessous ne s'applique QU'à nos colonnes,
        // sinon toute chaîne du modèle contenant une virgule serait convertie en rang.
        string triPath = null;
        try { Colonne.SortPaths.TryGetValue(__instance.Pointer, out triPath); } catch { }
        bool ourSort = triPath != null && triPath.IndexOf("fm27alexjv", StringComparison.OrdinalIgnoreCase) >= 0;
        // SECURS NA : la cellule affichee est une CHAINE "12,4" (un float brut montrerait
        // 12.399999996). Si le tri natif recoit cette chaine, il la compare en lexicographique :
        // "9,8" passe avant "10,0". On convertit TOUJOURS notre texte en rang numerique (124),
        // meme quand SortedDef ne resolut pas la colonne (chemins de tri differents).
        string sval = null;
        try { if (__1 != null) __1.TryGet<string>(out sval); } catch { }
        if (ourSort && !string.IsNullOrEmpty(sval) && sval.IndexOf(',') > 0 && sval.Length <= 5 &&
            double.TryParse(sval.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var dv))
        {
            note = TypedValue.Create((int)Math.Round(dv * 10.0));
            if (Colonne._naSortLogged++ < 3)
                Plugin.L.LogInfo($"  tri NA secours : « {sval} » -> {dv * 10.0}");
        }
        if (note is null)
        {
            // Chemin principal : rang calcule depuis Notes et le chemin de tri, sans SortedDef.
            try { using (Perf.Measure()) note = Colonne.SortRankFor(__instance, __2, triPath); } catch { }
        }
        if (note is null)
            try { using (Perf.Measure()) note = Colonne.SortValueFor(__instance, __2, __1); } catch { return true; }
        if (note is null) return true;
        _inSort = true;
        try { __instance.ProcessSortingDataChanged(__0, note, __2, __3); }
        catch (Exception e) { Counters.Note("Colonne.ProcessSortingDataChanged", e); }
        finally { _inSort = false; }
        return false;
    }

    // Liste de joueurs reçue par un tableau : filtrée sur la note si demandé
    [ThreadStatic] private static bool _inSetList;

    [HarmonyPatch(typeof(StreamedTable), nameof(StreamedTable.SetList), new[] { typeof(Il2CppSystem.Collections.IList) })]
    [HarmonyPrefix]
    private static bool SetListPrefix(StreamedTable __instance, Il2CppSystem.Collections.IList __0)
    {
        if (_inSetList) return true;
        Il2CppSystem.Collections.Generic.List<TypedValue> filtered;
        try { using (Perf.Measure()) filtered = Colonne.Filter(__instance, __0); } catch (Exception e) { Counters.Note("Colonne.Filter", e); return true; }
        if (filtered == null) return true;
        _inSetList = true;
        try { __instance.SetList(filtered.Cast<Il2CppSystem.Collections.IList>()); }
        catch (Exception e) { Counters.Note("Colonne.SetList", e); }
        finally { _inSetList = false; }
        return false;
    }

    [HarmonyPatch(typeof(StreamedTable.Header), nameof(StreamedTable.Header.SetText))]
    [HarmonyPrefix]
    private static void HeaderSetTextPrefix(StreamedTable.Header __instance, ref string __0)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnHeaderText(__instance.ColumnID, ref __0); } catch { }
    }

    [HarmonyPatch(typeof(StreamedTable.Header), nameof(StreamedTable.Header.SetHint))]
    [HarmonyPrefix]
    private static void HeaderSetHintPrefix(StreamedTable.Header __instance, ref string __0)
    {
        using var perf = Perf.Measure();
        try { Colonne.OnHintText(__instance.ColumnID, ref __0); } catch { }
    }
}

// Mode « propriétés » : une personne « accepte » nos propriétés (sinon l'interface pourrait refuser la liaison).
// Installé seulement avec proprietes=1.
[HarmonyPatch]
internal static class ProprietePatches
{
    [HarmonyPatch(typeof(FM.UI.PersonReference), nameof(FM.UI.PersonReference.AcceptsPropertyInternal))]
    [HarmonyPostfix]
    private static void AcceptsPropertyInternalPostfix(uint __0, ref bool __result)
    {
        using var perf = Perf.Measure();
        if (!__result && Colonne.IsOwn(__0)) { __result = true; Colonne.AcceptHits++; }
    }

    [HarmonyPatch(typeof(FM.UI.PersonReference), nameof(FM.UI.PersonReference.AcceptsProperty))]
    [HarmonyPostfix]
    private static void AcceptsPropertyPostfix(uint __0, ref bool __result)
    {
        using var perf = Perf.Measure();
        if (!__result && Colonne.IsOwn(__0)) { __result = true; Colonne.AcceptHits++; }
    }
}