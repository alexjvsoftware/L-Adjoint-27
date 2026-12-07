// Notes dans l'encadré « Remplaçants » de la vue tactique (v233) : niveau actuel et rang entre le nom et le poste.
// Une ligne de cet encadré est un élément déplaçable qui porte trois textes « sub », « name » et « position »
// (relevé en jeu le 05/12). Le joueur n'est pris que d'une référence de personne que la ligne désigne elle-même ;
// sans elle, rien n'est écrit. Le texte ajouté est transparent à la souris. Aucun écouteur d'interface, aucun
// parcours de l'écran : seuls les éléments que le jeu lie sont suivis.
// remplacants_notes=0 (fm27explorer_colonne.txt) : textes cachés ; posé avant le lancement : aucun crochet.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FMAlexjvScoutMt;
using HarmonyLib;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using UnityEngine;
using UnityEngine.UIElements;

namespace FM27Explorer;

internal static class SubNotes
{
    private const string LabelName = "alexjv-sub-note";
    private const int MaxSeen = 256, MaxRows = 64, ExaminedPerFrame = 8, RefreshedPerFrame = 2, EveryMs = 300, MissMs = 2000, Looks = 4, MaxLogs = 6;

    private sealed class Row
    {
        public FM.UI.FMDraggableObject Element;
        public long Due;
        public int Looks;
        public string Text = "";
    }

    // Liaison des éléments et boucle du plugin : toutes deux sur le fil de l'interface
    private static readonly Dictionary<IntPtr, Row> Seen = new();     // pas encore examinés
    private static readonly Dictionary<IntPtr, Row> Rows = new();     // lignes de remplaçants
    private static readonly Queue<IntPtr> SeenOrder = new();
    private static readonly List<IntPtr> RowOrder = new();
    private static Bindings.ValueChangedCallback _none;
    private static int _next, _found, _missed, _failures, _placed;

    internal static bool Wanted => ColonneSettings.Value("remplacants_notes", "1") != "0";

    internal static void Bound(FM.UI.FMDraggableObject element)
    {
        if (element == null) return;
        var pointer = element.Pointer;
        if (Rows.TryGetValue(pointer, out var row)) { row.Element = element; row.Due = 0; return; }
        if (Seen.TryGetValue(pointer, out var seen)) { seen.Element = element; seen.Looks = 0; return; }
        if (element.name == "DragObject") return;   // lignes des tableaux : nos colonnes y sont déjà
        while (Seen.Count >= MaxSeen && SeenOrder.Count > 0) Seen.Remove(SeenOrder.Dequeue());
        Seen[pointer] = new Row { Element = element };
        SeenOrder.Enqueue(pointer);
    }

    internal static void Tick()
    {
        long now = Environment.TickCount64;
        Examine(now);
        int done = 0;
        for (int n = RowOrder.Count; n > 0 && done < RefreshedPerFrame && RowOrder.Count > 0; n--)
        {
            if (_next >= RowOrder.Count) _next = 0;
            var pointer = RowOrder[_next++];
            var row = Rows[pointer];
            if (now < row.Due) continue;
            try
            {
                if (row.Element.panel == null) continue;   // pas à l'écran
                row.Due = now + EveryMs;
                done++;
                Refresh(row);
            }
            catch (Exception e)
            {
                row.Due = now + 5000;
                try { Hide(row); } catch { }
                if (_failures++ < 3) Plugin.L.LogWarning("REMPLACANTS : " + e.GetType().Name + " " + e.Message);
            }
        }
    }

    // Les éléments liés sont examinés quelques-uns par image : leurs textes ne sont pas toujours déjà là
    private static void Examine(long now)
    {
        for (int n = Math.Min(ExaminedPerFrame, SeenOrder.Count); n > 0; n--)
        {
            var pointer = SeenOrder.Dequeue();
            if (!Seen.TryGetValue(pointer, out var row)) continue;
            if (now < row.Due) { SeenOrder.Enqueue(pointer); continue; }
            try
            {
                bool shown = row.Element.panel != null;
                if (shown && Parts(row.Element, out _, out _, out _))
                {
                    Seen.Remove(pointer);
                    Keep(pointer, row);
                    continue;
                }
                if (++row.Looks >= Looks) { Seen.Remove(pointer); continue; }
                row.Due = now + EveryMs;
                SeenOrder.Enqueue(pointer);
            }
            catch { Seen.Remove(pointer); }
        }
    }

    private static void Keep(IntPtr pointer, Row row)
    {
        if (RowOrder.Count >= MaxRows)
        {
            var oldest = RowOrder[0];
            RowOrder.RemoveAt(0);
            try { Hide(Rows[oldest]); } catch { }
            Rows.Remove(oldest);
        }
        row.Due = 0;
        Rows[pointer] = row;
        RowOrder.Add(pointer);
    }

    private static bool Parts(VisualElement element, out SIText sub, out SIText name, out SIText position)
    {
        sub = name = position = null;
        for (int i = 0; i < element.childCount; i++)
        {
            var child = element[i];
            switch (child.name)
            {
                case "sub": sub = child.TryCast<SIText>(); break;
                case "name": name = child.TryCast<SIText>(); break;
                case "position": position = child.TryCast<SIText>(); break;
            }
        }
        return sub != null && name != null && position != null;
    }

    private static void Refresh(Row row)
    {
        // L'élément peut avoir été réemployé ailleurs : revérifié à chaque passage
        if (!Parts(row.Element, out var sub, out var name, out var position)) { Hide(row); return; }
        if (!Wanted || !NoteModes.IsScoutDataEnabled || !Colonne.Active) { Hide(row); return; }
        // Pas encore mise en page : la disposition de la ligne n'est pas connue, au passage suivant
        if (!(name.layout.width > 0) && !(position.layout.width > 0)) return;
        int person = Person(row.Element, name, out var source, out var tried);
        if (person < 0)
        {
            Hide(row);
            row.Due = Environment.TickCount64 + MissMs;
            if (_missed++ < MaxLogs) Plugin.L.LogInfo($"REMPLACANTS : ligne « {Plain(sub.text)} {Plain(name.text)} » sans joueur lisible ({tried})");
            return;
        }
        if (_found++ < MaxLogs)
            Plugin.L.LogInfo($"REMPLACANTS : ligne « {Plain(sub.text)} {Plain(name.text)} » = joueur {person} (source : {source} ; {tried})");
        var (level, rank) = PitchNotes.Compose(person, true);
        var text = level == "" ? rank : rank == "" ? level : level + " " + rank;
        if (text == "") { Hide(row); return; }
        var label = row.Element.Q<Label>(LabelName) ?? Add(row.Element, position);
        if (row.Text == text && label.style.display.value == DisplayStyle.Flex) { Report(row.Element, name, label, position); return; }
        label.text = text;
        label.style.display = DisplayStyle.Flex;
        row.Text = text;
    }

    private static string Plain(string text) => Regex.Replace(text ?? "", "<[^>]*>", "");

    private static void Hide(Row row)
    {
        row.Text = "";
        var label = row.Element.Q<Label>(LabelName);
        if (label != null) label.style.display = DisplayStyle.None;
    }

    // Dans le fil de la ligne, juste avant le poste ; ligne disposée autrement : posé contre son bord droit
    private static Label Add(VisualElement row, VisualElement position)
    {
        var label = new Label { name = LabelName };
        label.pickingMode = PickingMode.Ignore;   // clics, glisser-déposer et infobulles restent à la ligne
        label.style.paddingLeft = 0f;
        label.style.paddingRight = 0f;
        label.style.paddingTop = 0f;
        label.style.paddingBottom = 0f;
        label.style.marginTop = 0f;
        label.style.marginBottom = 0f;
        label.style.marginLeft = 4f;
        label.style.marginRight = 4f;
        label.style.color = Color.white;
        label.style.fontSize = AutoRules.SubFont;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.unityTextAlign = TextAnchor.MiddleRight;
        label.style.whiteSpace = WhiteSpace.NoWrap;
        label.style.flexShrink = 0f;
        var direction = row.resolvedStyle.flexDirection;
        if (direction == FlexDirection.Row)
        {
            label.style.alignSelf = Align.Center;
            row.Insert(row.IndexOf(position), label);
        }
        else
        {
            label.style.position = Position.Absolute;
            label.style.right = 0f;
            label.style.top = 0f;
            row.Add(label);
        }
        return label;
    }

    // Où le texte est tombé, pour les premiers : la place n'est connue qu'après la mise en page
    private static void Report(VisualElement row, VisualElement name, VisualElement label, VisualElement position)
    {
        if (_placed >= 3 || label.layout.width <= 0) return;
        _placed++;
        static string Box(VisualElement e)
        {
            var r = e.worldBound;
            return $"{r.x:0},{r.y:0} {r.width:0}x{r.height:0}";
        }
        Plugin.L.LogInfo($"REMPLACANTS : ligne {Box(row)} ({row.resolvedStyle.flexDirection}) ; nom {Box(name)} ; note {Box(label)} ; poste {Box(position)}");
    }

    // Joueur de la ligne. Sources essayées dans l'ordre : le lien du nom écrit, les données que la ligne fait
    // glisser, sa liaison, puis l'élément de la liste qui la contient. La première qui désigne une personne et une
    // seule l'emporte ; tried dit ce que chacune a donné, pour le journal.
    private static int Person(FM.UI.FMDraggableObject row, SIText name, out string source, out string tried)
    {
        var said = new List<string>();
        int chosen = -1;
        string from = null;
        bool compare = _found < MaxLogs;   // premiers cas : toutes les sources, pour le journal ; ensuite, la première suffit
        void Try(string label, Func<int> read)
        {
            if (chosen >= 0 && !compare) return;
            int person;
            try { person = read(); }
            catch (Exception e) { said.Add(label + " : " + e.GetType().Name); return; }
            said.Add(label + " : " + (person < 0 ? "rien" : person.ToString()));
            if (person >= 0 && chosen < 0) { chosen = person; from = label; }
        }
        Try("nom", () => Linked(name));
        Try("charge", () => Value(row.BindablePayload));
        Try("glisser", () => Value(row.DragData));
        Try("liaison", () => Followed(row, row.PayloadBinding));
        Try("liste", () => Listed(row));
        source = from;
        tried = string.Join(", ", said);
        return chosen;
    }

    // Données attachées au texte du nom : ce vers quoi mène le lien affiché
    private static int Linked(SIText name)
    {
        var data = name.EmbeddedData;
        if (data == null || data.Count == 0) return -1;
        return PersonOf(data[0].Cast<Il2CppSystem.Object>());
    }

    private static int Value(TypedValue value) => value == null || value.IsNull ? -1 : PersonOf(value.Get());

    private static int PersonOf(Il2CppSystem.Object o)
    {
        if (o == null) return -1;
        var reference = o.TryCast<InteropReference>();
        if (reference != null) return Index(reference);
        var record = o.TryCast<Record>();
        if (record == null) return -1;
        var fields = (Il2CppSystem.Collections.Generic.Dictionary<uint, TypedValue>)(object)record;
        int found = -1;
        foreach (var kv in fields)
        {
            if (kv.Value == null || kv.Value.IsNull) continue;
            var field = kv.Value.Get()?.TryCast<InteropReference>();
            if (field == null) continue;
            int person = Index(field);
            if (person < 0) continue;
            if (found >= 0 && found != person) return -1;   // deux joueurs dans la même fiche : on ne choisit pas
            found = person;
        }
        return found;
    }

    private static int Index(InteropReference reference)
    {
        if (!string.Equals(Names.Reference(reference.ID.id), "person", StringComparison.OrdinalIgnoreCase)) return -1;
        var ids = reference.m_id;
        for (int k = 0; ids != null && k < ids.Count; k++)
            if (ids[k].m_id == Probe.KeyDref) return Math.Max(-1, ids[k].m_value - Probe.PersonDrefBase);
        return -1;
    }

    private static int Listed(VisualElement row)
    {
        var p = row.parent;
        for (int i = 0; i < 12 && p != null; i++, p = p.parent)
        {
            var list = p.TryCast<WrappedObjectList>();
            if (list == null) continue;
            var item = list.ItemParamName;
            return string.IsNullOrEmpty(item) ? -1 : Followed(row, new BindingPath(item));
        }
        return -1;
    }

    // Valeur de la liaison demandée depuis la ligne (alias suivis, jamais celle d'un parent) ; refermée aussitôt
    private static int Followed(VisualElement owner, BindingPath path)
    {
        var bindings = GameSubsystems.GetOptional<Bindings>();
        if (bindings == null) return -1;
        _none ??= (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var key = BindingUtils.BindWithinScopeIfValid(owner, ref path, owner, _none);
        if (!key.IsValid()) return -1;
        try
        {
            if (!bindings.TryGetNode(ref key, out var node)) return -1;
            for (int i = 0; i < 4 && node != null; i++)
            {
                var value = node.Value;
                if (value != null && !value.IsNull) return Value(value);
                var alias = node.Alias;
                if (!alias.IsValid() || !bindings.TryGetNode(ref alias, out node)) return -1;
            }
            return -1;
        }
        finally
        {
            try { BindingUtils.UnbindIfValid(ref key, _none); } catch { }
        }
    }
}

[HarmonyPatch]
internal static class SubNotePatches
{
    [HarmonyPatch(typeof(FM.UI.FMDraggableObject), "BindToData")]
    [HarmonyPostfix]
    private static void Bound(FM.UI.FMDraggableObject __instance) => SubNotes.Bound(__instance);
}
