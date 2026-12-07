// Coloration des cellules MT / MMAX / RG dans les tableaux (Effectif, Recherche).
// Couche UI orthogonale : aucun hook canal, aucun tri modifie, aucun callback UI interdit.
// Nouveau hook de LIAISON DE LIGNE uniquement (OnBindItem / OnRebindItem), postfix,
// ciblage borne a la ligne recue ; jamais de parcours global de l'arbre UI.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using UnityEngine;
using UnityEngine.UIElements;
using FMAlexjvScoutMt;

namespace FM27Explorer;

internal static class CellColors
{
    private static readonly string[] Ids = { "alexjv-meta-mt", "alexjv-meta-mmax", "alexjv-meta-rg" };
    private static MethodInfo _columnIds;
    private static MethodInfo _findCell;
    private static MethodInfo _tryItem;
    private static bool _resolved, _failed;
    private static int _errors;
    private static int _hits;
    private static int _trace;

    // Registre cellule -> couleur. Le moteur ecrit la valeur (et sa couleur blanche)
    // a un moment non deterministe apres le bind : on repose la couleur a CHAQUE frame.
    // Une seule entree par cellule : le recyclage ecrase l'ancienne couleur, jamais de couleur perimee.
    // v207 : seules les cellules a l'ecran sont repeintes (voir ShownRegistry).
    private static readonly ShownRegistry<KeyValuePair<VisualElement, Color>> Cells = new(1024, 32);

    private static readonly Func<KeyValuePair<VisualElement, Color>, bool> OnScreen = cell =>
    {
        try { return cell.Key != null && cell.Key.panel != null; }
        catch { return true; }   // en cas de doute on repeint, comme avant la v207
    };

    private static readonly Action<KeyValuePair<VisualElement, Color>> Repaint = cell =>
    {
        try
        {
            var el = cell.Key.Q<TextElement>();
            if (el != null) el.style.color = cell.Value;
        }
        catch { }
    };

    // v241b : cellules de la colonne COND (texte « 98% », couleur du cœur de condition du jeu), avec la cellule du cœur de la même ligne
    private static readonly ShownRegistry<KeyValuePair<VisualElement, VisualElement>> CondCells = new(1024, 32);

    private static readonly Func<KeyValuePair<VisualElement, VisualElement>, bool> CondOnScreen = cell =>
    {
        try { return cell.Key != null && cell.Key.panel != null; }
        catch { return true; }
    };

    private static readonly Action<KeyValuePair<VisualElement, VisualElement>> CondRepaint = cell =>
    {
        try { PaintCondition(cell.Key, cell.Value); }
        catch { }
    };

    internal static string Counts => Cells.Shown + " cellules colorées à l'écran, " + Cells.Aside + " de côté";

    // v214 : dernières lignes liées, pour les recolorer quand le jeu ne les relie pas (colonnes ajoutées,
    // notes ou vue changées).
    private static readonly BoundRows<(StreamedTable Table, VisualElement Row, int Index)> Rows = new(512);
    private static readonly RecolorPlan Pending = new(250, 3000);
    private static int _recolorLogged;

    // Appelé à chaque liaison de ligne.
    internal static void Bound(StreamedTable table, VisualElement row, int index)
    {
        try { if (table != null && row != null && index >= 0) lock (Rows) Rows.Set(table.Pointer, row.Pointer, (table, row, index)); }
        catch { }
        Apply(table, row, index);
    }

    internal static void Recolor(StreamedTable table)
    {
        if (table == null) return;
        try { lock (Rows) Pending.Ask(table.Pointer, Environment.TickCount64); }
        catch { }
    }

    internal static void RecolorAll()
    {
        lock (Rows)
            foreach (var table in Rows.Tables()) Pending.Ask(table, Environment.TickCount64);
    }

    private static void RecolorDue()
    {
        List<(IntPtr Table, bool Last)> due;
        lock (Rows) due = Pending.Due(Environment.TickCount64);
        if (due == null) return;
        foreach (var (key, last) in due)
        {
            List<(StreamedTable Table, VisualElement Row, int Index)> rows;
            lock (Rows) rows = Rows.Of(key);
            int shown = 0, painted = 0;
            foreach (var r in rows)
            {
                try { if (r.Row.panel == null) continue; }
                catch { continue; }
                shown++;
                painted += Apply(r.Table, r.Row, r.Index);
            }
            if (last && shown > 0 && _recolorLogged++ < 40)
                Plugin.L.LogMessage("Couleurs cellules : recoloration, " + painted + " cellule(s) sur " + shown + " ligne(s) affichée(s).");
        }
    }

    internal static void Tick()
    {
        if (!NoteModes.IsScoutDataEnabled || !Enabled)   // v219 : couleurs coupées en cours de partie
        {
            ClearColoredCells();
            return;
        }
        try { RecolorDue(); }
        catch (Exception e) { Warn("CELL_RECOLOR_ERROR:" + e.GetType().Name); }
        try { lock (Cells) Cells.Pass(OnScreen, Repaint); }
        catch { }
        try { lock (CondCells) CondCells.Pass(CondOnScreen, CondRepaint); }
        catch { }
    }

    private static void ClearColoredCells()
    {
        lock (CondCells) { if (CondCells.Shown + CondCells.Aside > 0) CondCells.Drain(); }
        List<KeyValuePair<VisualElement, Color>> all;
        lock (Cells)
        {
            if (Cells.Shown + Cells.Aside == 0) return;
            all = Cells.Drain();
        }
        foreach (var cell in all)
        {
            try
            {
                var el = cell.Key?.Q<TextElement>();
                if (el != null) el.style.color = Color.white;
            }
            catch { }
        }
    }

    // Douze lignes de diagnostic par session ; « Tracing » evite de composer les suivantes.
    private static bool Tracing => System.Threading.Volatile.Read(ref _trace) < 12;

    private static void Trace(string code)
    {
        if (System.Threading.Interlocked.Increment(ref _trace) <= 12)
            Plugin.L.LogInfo("Couleurs cellules TRACE " + code);
    }
    private static MtRepository _repo;

    // Appele une fois au chargement du plugin, jamais dans un hook chaud.
    internal static void Init()
    {
        NoteModes.Load();
        try
        {
            var dir = BepInEx.Paths.ConfigPath;
            _repo = MtRepository.Load(System.IO.Path.Combine(dir, "fm27_notes.tsv"),
                                      System.IO.Path.Combine(dir, "fm27_notes.meta.json"));
        }
        catch { _repo = MtRepository.Empty; }
        NoteModes.Bind(_repo);
        Resolve();
        Plugin.L.LogInfo("Couleurs cellules : API cell=" + (_findCell != null ? _findCell.ToString() : "MISSING") +
                         " item=" + (_tryItem != null ? _tryItem.ToString() : "MISSING"));
    }

    // Recharge le depositoire apres un changement de TSV ou de mode de note ecrit
    // par le configurateur. Appele sur le fil principal, jamais dans un hook chaud.
    internal static void Reload()
    {
        MtRepository read;
        try
        {
            var dir = BepInEx.Paths.ConfigPath;
            read = MtRepository.Load(System.IO.Path.Combine(dir, "fm27_notes.tsv"),
                                     System.IO.Path.Combine(dir, "fm27_notes.meta.json"));
        }
        catch { read = MtRepository.Empty; }
        if (read.Unreadable && _repo != null) { Colonne.RetryLater(); return; }   // les couleurs en cours restent
        _repo = read;
        NoteModes.Bind(_repo);
        RecolorAll();   // les couleurs gardées viennent des anciennes notes ou de l'ancienne vue
    }

    private static void Resolve()
    {
        if (_resolved) return;
        _resolved = true;
        var t = typeof(StreamedTable);
        // m_columnIDs est une PROPRIETE, pas un champ ; TryGetItemFromView est sur StreamedListView.
        _columnIds = AccessTools.Property(t, "m_columnIDs")?.GetGetMethod();
        // Deux surcharges existent : on exige exactement (VisualElement, int), sinon l'invocation
        // echoue silencieusement sur certains onglets seulement.
        foreach (var m in AccessTools.GetDeclaredMethods(t))
        {
            if (m.Name != "FindCellAtColumn") continue;
            var ps = m.GetParameters();
            if (ps.Length == 2 && ps[0].ParameterType == typeof(VisualElement) && ps[1].ParameterType == typeof(int))
            { _findCell = m; break; }
            if (_findCell == null && ps.Length == 2) _findCell = m;
        }
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(StreamedListView)))
        {
            if (m.Name != "TryGetItemFromView") continue;
            var ps = m.GetParameters();
            if (ps.Length == 2 && ps[0].ParameterType == typeof(int) && ps[1].IsOut)
            { _tryItem = m; break; }
            if (_tryItem == null && ps.Length == 2) _tryItem = m;
        }
        _failed = _findCell == null || _tryItem == null;
        if (_failed) Warn("CELL_COLOR_API_MISSING cell=" + (_findCell != null) + " item=" + (_tryItem != null));
    }

    private static void Warn(string code)
    {
        if (System.Threading.Interlocked.Increment(ref _errors) > 3) return;
        Plugin.L.LogWarning("Couleurs cellules : " + code + " (fail-closed)");
    }

    // Active uniquement si couleurs_cellules=1 dans la config.
    private static bool Enabled => ColonneSettings.Flag("couleurs_cellules");

    // Rend le nombre de cellules colorées.
    private static int Apply(StreamedTable table, VisualElement row, int index)
    {
        int painted = 0;
        bool enabled = Enabled;
        if (Tracing)
            Trace("ENTER enabled=" + enabled + " active=" + Colonne.Active + " repo=" + (_repo != null && _repo.ValuesValid) +
                  " table=" + (table != null) + " row=" + (row != null) + " index=" + index + " failed=" + _failed);
        if (!NoteModes.IsScoutDataEnabled || !enabled || !Colonne.Active || _repo == null || !_repo.ValuesValid || table == null || row == null || index < 0 || _failed) return painted;
        try
        {
            Resolve();
            // Colonnes reellement attachees : verite = m_columnIDs.
            Il2CppSystem.Collections.Generic.List<string> cols = null;
            try { cols = table.m_columnIDs; } catch { }
            if (cols == null) { if (Tracing) Trace("NO_COLS"); return painted; }
            int heart = -1;   // v241b : colonne du cœur de condition du jeu (« condition » en tactique, « condition-icon » en effectif)
            for (int c = 0; c < cols.Count; c++)
            {
                string hid = null;
                try { hid = cols[c]; } catch { }
                if (hid == "condition" || hid == "condition-icon") { heart = c; break; }
            }
            for (int c = 0; c < cols.Count; c++)
            {
                string id = null;
                try { id = cols[c]; } catch { }
                if (id == ConditionColumnId)
                {
                    var condCell = _findCell?.Invoke(table, new object[] { row, c }) as VisualElement;
                    if (condCell == null) continue;
                    var heartCell = heart >= 0 ? _findCell?.Invoke(table, new object[] { row, heart }) as VisualElement : null;
                    lock (CondCells) CondCells.Set(condCell.Pointer, new KeyValuePair<VisualElement, VisualElement>(condCell, heartCell));
                    painted++;
                    continue;
                }
                if (id == null || Array.IndexOf(Ids, id) < 0) continue;
                if (Tracing) Trace("MATCH_COL=" + id);

                var cell = _findCell?.Invoke(table, new object[] { row, c }) as VisualElement;
                if (cell == null) { if (Tracing) Trace("NO_CELL=" + id); continue; }

                var args = new object[] { index, null };
                bool ok = false;
                try { ok = (bool)_tryItem.Invoke(table, args); } catch { }
                if (!ok || args[1] == null) { if (Tracing) Trace("NO_ITEM=" + id); Clear(cell, id); continue; }

                var dref = DrefOf(args[1] as Il2CppSystem.Object, out bool fromRecord);
                if (dref <= 0) { if (Tracing) Trace("NO_DREF=" + id); Clear(cell, id); continue; }
                int person = dref - Probe.PersonDrefBase;
                if (person < 0) { Clear(cell, id); continue; }

                if (!Look(id, person, out var fg, out var text)) { Clear(cell, id); continue; }
                Paint(cell, id, text, null, fg);
                painted++;
                if (fromRecord && !_recordLogged)
                {
                    _recordLogged = true;
                    Plugin.L.LogInfo("Couleurs cellules : premiere application sur une ligne en fiche (vue tactique) " + id + " personne " + person);
                }
                if (System.Threading.Interlocked.Increment(ref _hits) <= 3)
                    Plugin.L.LogInfo("Couleurs cellules : premiere application " + id + " personne " + person);
            }
        }
        catch (Exception e) { Warn("CELL_COLOR_ERROR:" + e.GetType().Name); }
        return painted;
    }

    private static bool _recordLogged;

    internal const string ConditionColumnId = "alexjv-meta-cnd";

    private static int _condLooked;

    // v241b : « 98% » (le moteur écrit le nombre, on y ajoute le signe) dans la couleur du cœur de condition du jeu, ligne par ligne.
    // La couleur du cœur est relue chaque image ; si elle n'est pas lisible, on retombe sur des paliers (voir HeartFallback).
    private static void PaintCondition(VisualElement cell, VisualElement heart)
    {
        var native = cell.Q<TextElement>();
        if (native == null) return;
        var raw = native.text;
        if (string.IsNullOrWhiteSpace(raw)) return;
        raw = raw.Trim();
        bool already = raw.EndsWith("%");
        var number = already ? raw.Substring(0, raw.Length - 1).Trim() : raw;
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && !double.TryParse(number, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) return;
        if (!already) native.text = Math.Round(value).ToString("0", CultureInfo.InvariantCulture) + "%";
        bool read = TryHeartColor(heart, out var color);
        if (!read) color = HeartFallback(value);
        native.style.color = color;
        if (_condLooked < 4 && heart != null)
        {
            try
            {
                var w = heart.worldBound.width;
                if (w > 0 && w < 5000)
                {
                    _condLooked++;
                    var text = new System.Text.StringBuilder("Condition coeur SONDE (lecture seule) valeur " + value + ", couleur " + (read ? "lue sur le coeur" : "par paliers") + " " + color + " :");
                    DescribeCell(heart, 0, text);
                    Plugin.L.LogInfo(text.ToString());
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("Condition coeur SONDE : " + e.GetType().Name + " " + e.Message); }
        }
    }

    // Couleur du cœur : on cherche, de l'élément le plus profond de sa cellule vers la cellule, la première teinte ou couleur de fond
    // visible qui n'est pas le blanc neutre.
    private static bool TryHeartColor(VisualElement heart, out Color color)
    {
        color = default;
        if (heart == null) return false;
        try
        {
            var leaf = heart;
            for (int i = 0; i < 6 && leaf.childCount > 0; i++) leaf = leaf[0];
            for (var e = leaf; e != null; e = e.parent)
            {
                var tint = e.resolvedStyle.unityBackgroundImageTintColor;
                if (Coloured(tint)) { color = tint; return true; }
                var back = e.resolvedStyle.backgroundColor;
                if (Coloured(back)) { color = back; return true; }
                if (e.Pointer == heart.Pointer) break;
            }
        }
        catch { }
        return false;
    }

    private static bool Coloured(Color c) => c.a > 0.05f && !(c.r > 0.97f && c.g > 0.97f && c.b > 0.97f) && !(c.r < 0.03f && c.g < 0.03f && c.b < 0.03f);

    // Paliers de repli, quand la couleur du cœur n'est pas lisible (à régler d'après le journal et ce que la personne voit)
    private static Color HeartFallback(double value) =>
        value >= 90 ? new Color(0.35f, 0.85f, 0.35f)
        : value >= 75 ? new Color(0.75f, 0.85f, 0.25f)
        : value >= 60 ? new Color(0.95f, 0.65f, 0.20f)
        : new Color(0.90f, 0.30f, 0.30f);

    private static void DescribeCell(VisualElement e, int depth, System.Text.StringBuilder text)
    {
        if (e == null || depth > 5) return;
        string value = "";
        try { var t = e.TryCast<TextElement>(); if (t != null) value = " texte='" + t.text + "'"; } catch { }
        try { var rs = e.resolvedStyle; value += " teinte=" + rs.unityBackgroundImageTintColor + " fond=" + rs.backgroundColor; } catch { }
        var box = e.worldBound;
        text.Append('\n').Append(' ', depth * 2).Append(e.GetType().Name).Append(" nom='").Append(e.name).Append("' ").Append((int)box.width).Append('x').Append((int)box.height).Append(" enfants=").Append(e.childCount).Append(value);
        for (int i = 0; i < e.childCount && i < 12; i++) DescribeCell(e[i], depth + 1, text);
    }

    internal static bool ColoursOn => Enabled;

    // Texte et couleur d'une de nos valeurs pour un joueur ; faux : rien à montrer. Couleur du TEXTE seulement,
    // comme un attribut FM. GEN : couleur selon le nombre. NA : centile, un gardien parmi les gardiens.
    internal static bool Look(string id, int person, out string fg, out string text)
    {
        fg = null; text = null;
        if (_repo == null || !_repo.ValuesValid) return false;
        if (id == "alexjv-meta-rg")
        {
            if (_repo.TryGetRg(person, out var g) && g >= 0 && g <= 5)
            { fg = FMAlexjvScoutMt.MtContract.RgAttributeTextColor(g); text = "EDCBAS"[g].ToString(); }
        }
        else
        {
            double? value = null;
            if (id == "alexjv-meta-mt" && _repo.TryGetMt(person, out var mt)) value = mt;
            else if (id == "alexjv-meta-mmax" && _repo.TryGetMmax(person, out var mm)) value = mm;
            if (value.HasValue)
            {
                fg = NoteModes.Mode == "gen"
                    ? NoteModes.Color(id, value.Value, person)
                    : FMAlexjvScoutMt.MtContract.ScoutAttributeTextColor(NoteModes.PercentileFor(_repo, person, value.Value));
                text = NoteModes.FormatValue(id == "alexjv-meta-mt" ? "note" : "mmax_p90", value.Value, person);
            }
        }
        return !string.IsNullOrEmpty(fg);
    }

    private static int DrefOf(Il2CppSystem.Object item, out bool fromRecord)
    {
        fromRecord = false;
        if (item == null) return 0;
        try
        {
            var tv = item.TryCast<TypedValue>();
            var o = tv != null ? tv.Get() : item;
            var r = o?.TryCast<InteropReference>();
            if (r == null) { r = RowPlayer(o); fromRecord = r != null; }
            if (r == null) return 0;
            var ids = r.m_id;
            for (int i = 0; i < ids.Count; i++)
                if (ids[i].m_id == Probe.KeyDref) return ids[i].m_value;
        }
        catch { }
        return 0;
    }

    // v223 : vue tactique, la ligne est une fiche et le joueur en est un champ
    private static InteropReference RowPlayer(Il2CppSystem.Object o)
    {
        var record = o?.TryCast<Record>();
        if (record == null) return null;
        var fields = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)record;
        var found = new Dictionary<string, InteropReference>(StringComparer.Ordinal);
        foreach (var kv in fields)
        {
            var name = Names.Property(kv.Key);
            if (kv.Value == null || kv.Value.IsNull) continue;
            var reference = kv.Value.Get()?.TryCast<InteropReference>();
            if (reference != null) found[name] = reference;
        }
        var chosen = AutoRules.RowPlayer(found.Keys);
        return chosen == null ? null : found[chosen];
    }

    // Coloration SANS doublon : on modifie le texte natif de la cellule au lieu d'ajouter
    // une copie superposee (qui donnait des chiffres illisibles du type "61&#8321;").
    private static void Paint(VisualElement cell, string id, string text, string bg, string fg)
    {
        var old = cell.Q<Label>("alexjv-color-" + id);
        if (old != null) old.RemoveFromHierarchy();   // backout de l'ancienne methode a recopie

        if (fg == null || !ColorUtility.TryParseHtmlString(fg, out var color)) return;
        // La valeur est deja ecrite par le moteur : on ne touche que sa couleur.
        var native = cell.Q<TextElement>();
        if (native != null) native.style.color = color;
        // et on maintient la couleur chaque frame (le moteur la remet a blanc plus tard).
        lock (Cells) Cells.Set(cell.Pointer, new KeyValuePair<VisualElement, Color>(cell, color));
    }

    private static readonly Dictionary<IntPtr, MethodInfo> ItemGetters = new();

    // Version generique pour les listes qui ne sont pas des StreamedTable (autres onglets).
    internal static void ApplyGeneric(Il2CppSystem.Object list, VisualElement row, int index)
    {
        if (!NoteModes.IsScoutDataEnabled || !Enabled || !Colonne.Active || _repo == null || !_repo.ValuesValid ||
            list == null || row == null || index < 0 || _failed) return;
        try
        {
            var type = list.GetType();
            var h = type.AssemblyQualifiedName.GetHashCode();
            if (!ItemGetters.TryGetValue((IntPtr)h, out var getter))
            {
                foreach (var m in AccessTools.GetDeclaredMethods(type))
                {
                    if (m.Name != "TryGetItemFromView") continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 2 && ps[0].ParameterType == typeof(int) && ps[1].IsOut) { getter = m; break; }
                }
                if (getter == null)
                {
                    foreach (var m in AccessTools.GetDeclaredMethods(typeof(StreamedListView)))
                        if (m.Name == "TryGetItemFromView" && m.GetParameters().Length == 2) { getter = m; break; }
                }
                ItemGetters[(IntPtr)h] = getter;
            }
            if (getter == null) return;

            var args = new object[] { index, null };
            bool ok = false;
            try { ok = (bool)getter.Invoke(list, args); } catch { }
            if (!ok || args[1] == null) return;
            var dref = DrefOf(args[1] as Il2CppSystem.Object, out _);
            if (dref <= 0) return;
            int person = dref - Probe.PersonDrefBase;
            if (person < 0) return;

            foreach (var id in Ids)
            {
                var cell = row.Q<VisualElement>(id);
                if (cell == null) continue;
                if (!Look(id, person, out var fg, out var text)) { Clear(cell, id); continue; }
                Paint(cell, id, text, null, fg);
            }
        }
        catch { }
    }

    private static void Clear(VisualElement cell, string id)
    {
        try
        {
            var old = cell.Q<Label>("alexjv-color-" + id);
            if (old != null) old.RemoveFromHierarchy();
            lock (Cells) Cells.Remove(cell.Pointer);
            var native = cell.Q<TextElement>();
            if (native != null) native.style.color = Color.white;
        }
        catch { }
    }
}

[HarmonyPatch]
internal static class CellColorPatches
{
    [HarmonyPatch(typeof(StreamedTable), "OnBindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnBind(StreamedTable __instance, VisualElement element, int index)
        => CellColors.Bound(__instance, element, index);

    [HarmonyPatch(typeof(StreamedTable), "OnRebindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnRebind(StreamedTable __instance, VisualElement element, int index)
        => CellColors.Bound(__instance, element, index);

    // Autres onglets : listes virtuelles qui ne sont pas des StreamedTable.
    [HarmonyPatch(typeof(StreamedListView), "OnBindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnListBind(StreamedListView __instance, VisualElement element, int index)
        => CellColors.ApplyGeneric(__instance, element, index);

    [HarmonyPatch(typeof(StreamedListView), "OnRebindItem", new[] { typeof(VisualElement), typeof(int) })]
    [HarmonyPostfix]
    private static void OnListRebind(StreamedListView __instance, VisualElement element, int index)
        => CellColors.ApplyGeneric(__instance, element, index);
}
