// Notes sur les cartes du terrain (vue tactique) : niveau actuel à gauche des étoiles, rang à droite.
// Les deux textes sont ajoutés à la carte, hors de sa mise en page, et transparents à la souris. Aucun écouteur
// d'interface, aucun parcours de l'écran : seules les cartes que le jeu lie sont suivies. Le joueur est celui
// que désigne la liaison du nom écrit sur la carte (relevé en jeu le 04/12 sur les 11 cartes).
// terrain_notes=0 (fm27explorer_colonne.txt) : textes cachés ; posé avant le lancement : aucun crochet.
using System;
using System.Collections.Generic;
using FMAlexjvScoutMt;
using HarmonyLib;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using UnityEngine;
using UnityEngine.UIElements;

namespace FM27Explorer;

internal static class PitchNotes
{
    private const string LevelName = "alexjv-pitch-note", RankName = "alexjv-pitch-rank";
    private const int MaxCards = 96, PerFrame = 2, EveryMs = 300;

    private sealed class Card
    {
        public VisualElement Element, Name;
        public Label Level, Rank;
        public string Text = "";
        public long Due;
    }

    // Liaison des cartes et boucle du plugin : toutes deux sur le fil de l'interface
    private static readonly Dictionary<IntPtr, Card> Cards = new();
    private static readonly List<IntPtr> Order = new();
    private static Bindings.ValueChangedCallback _none;
    private static int _next, _logged, _failures, _misses;

    internal static bool Wanted => ColonneSettings.Value("terrain_notes", "1") != "0";

    internal static void Bound(VisualElement element)
    {
        if (element == null) return;
        if (Cards.TryGetValue(element.Pointer, out var known)) { known.Element = element; known.Name = null; known.Due = 0; return; }
        if (Order.Count >= MaxCards)
        {
            var oldest = Order[0];
            Order.RemoveAt(0);
            try { Hide(Cards[oldest]); } catch { }
            Cards.Remove(oldest);
        }
        Cards[element.Pointer] = new Card { Element = element };
        Order.Add(element.Pointer);
    }

    // Deux cartes au plus par image, chacune relue trois fois par seconde au plus : un échange de joueurs,
    // de nouvelles notes ou un réglage changé sont ainsi repris sans écouter l'interface
    internal static void Tick()
    {
        if (Order.Count == 0) return;
        long now = Environment.TickCount64;
        int done = 0;
        for (int n = Order.Count; n > 0 && done < PerFrame; n--)
        {
            if (_next >= Order.Count) _next = 0;
            var card = Cards[Order[_next++]];
            if (now < card.Due) continue;
            try
            {
                if (card.Element.panel == null) continue;   // pas à l'écran
                card.Due = now + EveryMs;
                done++;
                Refresh(card);
            }
            catch (Exception e)
            {
                card.Due = now + 5000;
                try { Hide(card); } catch { }
                if (_failures++ < 3) Plugin.L.LogWarning("TERRAIN : " + e.GetType().Name + " " + e.Message);
            }
        }
    }

    private static void Refresh(Card card)
    {
        if (!Wanted || !NoteModes.IsScoutDataEnabled || !Colonne.Active) { Hide(card); return; }
        if (card.Name == null || card.Name.panel == null)
            card.Name = Waiting(card.Element.Q<VisualElement>("PlayerName"), 0);
        int person = card.Name == null ? -1 : Person(card.Name);
        // Emplacement vide, ou carte faite autrement que prévu : les premiers cas sont dits au journal
        if (person < 0 && _misses < 3)
        {
            _misses++;
            Plugin.L.LogInfo("TERRAIN : carte sans joueur lisible (" + (card.Name == null ? "liaison du nom introuvable" : "pas de personne") + ")");
        }
        if (person < 0) Hide(card);
        else Show(card, person);
    }

    // Sous le nom, l'élément qui attend la liaison « binding » (celui que la sonde a relevé)
    private static VisualElement Waiting(VisualElement element, int depth)
    {
        if (element == null || depth > 4) return null;
        var parameters = element.TryCast<BindingExpect>()?.Parameters;
        for (int i = 0; parameters != null && i < parameters.Count; i++)
            if (parameters[i]?.name == "binding") return element;
        for (int i = 0; i < element.childCount; i++)
        {
            var found = Waiting(element[i], depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    // substitutes : encadré « Remplaçants », qui a ses propres interrupteurs
    internal static (string Level, string Rank) Compose(int person, bool substitutes)
    {
        string level = "", rank = "";
        if (Shown(substitutes, "note") && CellColors.Look("alexjv-meta-mt", person, out var colour, out var text))
            level = AutoRules.PitchText(text, CellColors.ColoursOn ? colour : null);
        if (Shown(substitutes, "rg") && CellColors.Look("alexjv-meta-rg", person, out colour, out text))
            rank = AutoRules.PitchText(text, CellColors.ColoursOn ? colour : null);
        return (level, rank);
    }

    private static bool Shown(bool substitutes, string field) =>
        ColonneSettings.Value(AutoRules.TacticSwitch(substitutes, field), "1") != "0";

    // Personne désignée par la liaison « binding » : celle du nœud lié (alias suivis), jamais celle d'un parent
    private static int Person(VisualElement owner)
    {
        var bindings = GameSubsystems.GetOptional<Bindings>();
        if (bindings == null) return -1;
        _none ??= (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var path = new BindingPath("binding");
        var key = BindingUtils.BindWithinScopeIfValid(owner, ref path, owner, _none);
        if (!key.IsValid()) return -1;
        try
        {
            if (!bindings.TryGetNode(ref key, out var node)) return -1;
            for (int i = 0; i < 4 && node != null; i++)
            {
                var value = node.Value;
                if (value != null && !value.IsNull)
                {
                    var reference = value.Get()?.TryCast<InteropReference>();
                    if (reference == null || !string.Equals(Names.Reference(reference.ID.id), "person", StringComparison.OrdinalIgnoreCase))
                        return -1;
                    var ids = reference.m_id;
                    for (int k = 0; ids != null && k < ids.Count; k++)
                        if (ids[k].m_id == Probe.KeyDref) return ids[k].m_value - Probe.PersonDrefBase;
                    return -1;
                }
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

    private static void Hide(Card card)
    {
        if (card.Level != null) card.Level.style.display = DisplayStyle.None;
        if (card.Rank != null) card.Rank.style.display = DisplayStyle.None;
        card.Text = "";
    }

    private static void Show(Card card, int person)
    {
        var (level, rank) = Compose(person, false);
        if (level == "" && rank == "") { Hide(card); return; }
        var stars = card.Element.Q<VisualElement>("Stars");
        var (top, height) = stars == null ? AutoRules.PitchRow(0, 0) : AutoRules.PitchRow(stars.layout.y, stars.layout.height);
        string wanted = level + "|" + rank + "|" + (int)top + "|" + (int)height;
        bool placed = card.Level != null && card.Level.parent != null && card.Rank != null && card.Rank.parent != null;
        if (wanted == card.Text && placed) { Report(card, stars); return; }
        if (!placed)
        {
            card.Level = Find(card.Element, LevelName, false);
            card.Rank = Find(card.Element, RankName, true);
        }
        Write(card.Level, level, top, height);
        Write(card.Rank, rank, top, height);
        card.Text = wanted;
    }

    // Où les textes sont tombés, pour les premiers : la place n'est connue qu'après la mise en page
    private static void Report(Card card, VisualElement stars)
    {
        if (_logged >= 3 || card.Level.layout.width <= 0) return;
        _logged++;
        static string Box(VisualElement e)
        {
            if (e == null) return "absente";
            var r = e.worldBound;
            return $"{r.x:0},{r.y:0} {r.width:0}x{r.height:0}";
        }
        Plugin.L.LogInfo($"TERRAIN : carte {Box(card.Element)} ; étoiles {Box(stars)} ; niveau {Box(card.Level)} ; rang {Box(card.Rank)}" +
                         $" ; dessins des étoiles de {Span(stars)}");
    }

    // Où commencent et finissent les étoiles elles-mêmes (leur ligne prend toute la carte) : l'écart avec nos
    // textes se lit alors au journal
    private static string Span(VisualElement stars)
    {
        if (stars == null) return "?";
        var line = stars.worldBound;
        float from = float.MaxValue, to = float.MinValue;
        void Visit(VisualElement e, int depth)
        {
            for (int i = 0; i < e.childCount; i++)
            {
                var child = e[i];
                var r = child.worldBound;
                if (r.width > 0 && r.width < line.width / 3) { from = Math.Min(from, r.x); to = Math.Max(to, r.x + r.width); }
                else if (depth < 3) Visit(child, depth + 1);
            }
        }
        Visit(stars, 0);
        return from > to ? "?" : $"{from:0.0} à {to:0.0}";
    }

    private static void Write(Label label, string text, float top, float height)
    {
        label.style.display = text == "" ? DisplayStyle.None : DisplayStyle.Flex;
        label.style.top = top;
        label.style.height = height;
        label.text = text;
    }

    private static Label Find(VisualElement card, string name, bool right)
    {
        var label = card.Q<Label>(name);
        if (label != null) return label;
        label = new Label { name = name };
        label.pickingMode = PickingMode.Ignore;   // clics, glisser-déposer et infobulles restent à la carte
        label.style.position = Position.Absolute;
        if (right) label.style.right = AutoRules.PitchRight; else label.style.left = AutoRules.PitchLeft;
        label.style.paddingLeft = 0f;
        label.style.paddingRight = 0f;
        label.style.paddingTop = 0f;
        label.style.paddingBottom = 0f;
        label.style.marginLeft = 0f;
        label.style.marginRight = 0f;
        label.style.marginTop = 0f;
        label.style.marginBottom = 0f;
        label.style.color = Color.white;
        label.style.fontSize = AutoRules.PitchFont;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.unityTextAlign = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        card.Add(label);
        return label;
    }
}

[HarmonyPatch]
internal static class PitchNotePatches
{
    [HarmonyPatch(typeof(FM.UI.FMPitchPosition), "BindToData")]
    [HarmonyPostfix]
    private static void Bound(FM.UI.FMPitchPosition __instance) => PitchNotes.Bound(__instance);
}
