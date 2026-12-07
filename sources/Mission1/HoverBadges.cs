// Apercu rapide joueur : deux pastilles MT / MMAX ancrees sur le champ natif "objectID"
// du bandeau joueur (le meme point que la fiche et le popup, d'apres Ability Numbers).
//
// SECURITE : aucun EventCallbackRegistry, aucun TooltipEvent, aucun PointerEnter/Leave,
// aucun parcours global de l'arbre UI. Les hooks ne font que mettre en file ; le travail
// est fait dans MetaWindow.Update (aucune modification d'arbre pendant la traversee du jeu).
// Aucune I/O dans les hooks : MtRepository est charge une fois au demarrage.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Core;
using SI.Interop;
using UnityEngine;
using UnityEngine.UIElements;
using FMAlexjvScoutMt;

namespace FMAlexjvScoutMetaFM27;

internal static class HoverBadges
{
    private const uint PersonUid = 1145176065u;   // PersonReference.UID
    private const uint DrefKey = 0x64726566u;    // "dref"
    private const string HeaderPath = "objectID";

    private sealed class Tracker
    {
        internal VisualElement Source;
        internal VisualElement Anchor;
        internal Bindings.Key ScopeKey;
        internal bool HasScope;
        internal int Person;
        internal VisualElement Container;
        internal Label MtLabel;
        internal Label MmaxLabel;
        internal Label RgLabel;
        internal float BaseRight;
        internal PreviewSettle Settle;
        internal bool Described;
    }

    // défaut : trois pastilles MT / MMAX / RG (comme la fiche)
    private static bool _shown, _showNote = true, _showPotential = true, _showRg = true;

    // v219 : relus à chaque changement du fichier de réglage. Les crochets ne sont posés qu'à la première
    // activation (au chargement ou en cours de partie) ; coupé ensuite, aucune pastille n'est dessinée.
    // Fichier illisible à cet instant : les réglages en cours restent, et false
    internal static bool ReadSettings()
    {
        string[] lines;
        try { lines = Lecture.Lignes(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt")); }
        catch (Exception e) { return Lecture.Absent(e); }
        _shown = Interrupteurs.Actif(lines, "apercu_mt", false);
        _showNote = Interrupteurs.Actif(lines, "apercu_note", true);
        _showPotential = Interrupteurs.Actif(lines, "apercu_potentiel", true);
        _showRg = Interrupteurs.Actif(lines, "apercu_rg", true);
        if (_shown && !_installed) Apply();
        if (!_installed) return true;
        foreach (var t in new List<Tracker>(Trackers.Values))
        {
            Hide(t);   // reconstruites avec les nouveaux choix
            try { Refresh(t); }
            catch (Exception ex) { Error("SETTINGS", ex); }
        }
        return true;
    }

    private static readonly Dictionary<IntPtr, Tracker> Trackers = new();
    private static readonly Dictionary<ulong, IntPtr> Owners = new();
    private static readonly Queue<VisualElement> Pending = new();
    private static readonly Queue<VisualElement> Releasing = new();
    private static Bindings.ValueChangedCallback _scopeCallback;
    private static float _left = 142f;   // reglable via apercu_left dans la config
    private static bool _installed;
    private static int _errors;
    private static int _drawn;

    internal static bool Installed => _installed;

    internal static void Apply()
    {
        if (_installed) return;
        NoteModes.Load();
        NoteModes.Bind(Plugin.Mt);
        try
        {
            var h = new Harmony("com.alexjv.scout.meta.fm27.hover");
            Patch(h, typeof(BindingExpect), "BindToData", nameof(OnBind));
            Patch(h, typeof(BindingExpect), "UnbindFromData", nameof(OnUnbind));
            _scopeCallback = DelegateSupport.ConvertDelegate<Bindings.ValueChangedCallback>(
                new Action<Bindings.Key, TypedValue>(OnScopeChanged));
            try
            {
                foreach (var raw in Lecture.Lignes(
                    System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt")))
                    if (raw.Trim().StartsWith("apercu_left=", StringComparison.Ordinal))
                    { float.TryParse(raw.Trim().Substring("apercu_left=".Length), out _left); break; }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("MT apercu : apercu_left non lu : " + ex.Message); }
            _installed = true;
            Plugin.Log.LogInfo("MT apercu : 2 hooks cibles (objectID), aucun callback UI interdit.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("MT apercu : installation impossible : " + ex.Message);
        }
    }

    private static void Patch(Harmony h, Type type, string method, string postfix)
    {
        try
        {
            var m = AccessTools.Method(type, method);
            if (m == null) { Plugin.Log.LogWarning("MT apercu : " + method + " introuvable."); return; }
            h.Patch(m, postfix: new HarmonyMethod(typeof(HoverBadges), postfix));
        }
        catch (Exception ex) { Plugin.Log.LogWarning("MT apercu : patch " + method + " : " + ex.Message); }
    }

    private static void OnBind(BindingExpect __instance) { lock (Pending) Pending.Enqueue(__instance); }
    private static void OnUnbind(BindingExpect __instance) { lock (Releasing) Releasing.Enqueue(__instance); }

    private static Bindings BindingsRoot
    {
        get
        {
            try { return GameSubsystems.GetOptional<Bindings>(); }
            catch { return null; }
        }
    }

    // Appele depuis MetaWindow.Update : hors de la traversee du jeu.
    private static int _frames;

    internal static void Tick()
    {
        if (!_installed) return;
        try
        {
            // Le binding objectID ne change pas toujours quand on survole un autre joueur :
            // on re-resout le joueur periodiquement (18 frames ~= 0,3 s), sans I/O.
            _frames++;
            if ((_frames & 15) == 0)
                foreach (var t in Trackers.Values) Refresh(t);
            // Chaque image tant que la position se stabilise ; toutes les 4 images sinon
            foreach (var t in Trackers.Values)
                if (t.Container != null && ((_frames & 3) == 0 || (t.Settle.Seen && !t.Settle.Shown))) PlaceBadges(t);
            while (true)
            {
                VisualElement e;
                lock (Pending) { if (Pending.Count == 0) break; e = Pending.Dequeue(); }
                Add(e);
            }
            while (true)
            {
                VisualElement e;
                lock (Releasing) { if (Releasing.Count == 0) break; e = Releasing.Dequeue(); }
                Remove(e);
            }
        }
        catch (Exception ex) { Error("TICK", ex); }
    }

    private static bool IsHeader(VisualElement e)
    {
        try
        {
            var ps = e.TryCast<BindingExpect>()?.Parameters;
            if (ps == null || ps.Count != 1) return false;
            return string.Equals(ps[0]?.name, HeaderPath, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    // L'en-tête de la FICHE porte deja nos grandes pastilles (NativeMetaUi) : l'ancre objectID
    // y existe aussi. On ne doit donc poser nos petites pastilles que sur le popup d'aperçu.
    private static bool IsProfileHeader(VisualElement e)
    {
        var p = e?.parent;
        for (int i = 0; i < 32 && p != null; i++, p = p.parent)
        {
            try
            {
                if (p.Q<VisualElement>("alexjv-scout-badges") != null) return true;
                // La fiche a un bouton "Actions", le popup d'aperçu n'en a pas.
                var actions = p.Q<Button>();
                if (actions != null && actions.text != null &&
                    actions.text.IndexOf("Actions", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch { }
        }
        return false;
    }

    // Remonte jusqu'au conteneur du popup (UXML "Tooltip/Preview/Popup"), sans atteindre
    // la racine de l'ecran. Repli : le parent immediat si aucun nom exploitable.
    private static VisualElement FindPopupRoot(VisualElement e)
    {
        var p = e?.parent;
        VisualElement best = null;
        float bestWidth = 0f;
        for (int i = 0; i < 32 && p != null; i++, p = p.parent)
        {
            try
            {
                var low = (p.name ?? "").ToLowerInvariant();
                // Les noms UXML des popups joueur contiennent PreviewTooltip / Popup.
                if (low.Contains("tooltip") || low.Contains("preview") || low.Contains("popup"))
                    return p;
                // Sinon : plus large ancetre qui n'est pas la racine de l'ecran.
                var w = p.worldBound.width;
                if (w > bestWidth && w <= 1400f) { bestWidth = w; best = p; }
            }
            catch { }
        }
        return best;
    }

    private static int _rootTrace;

    private static void TraceRoot(VisualElement e)
    {
        if (System.Threading.Interlocked.Increment(ref _rootTrace) > 3) return;
        var sb = new System.Text.StringBuilder("MT apercu ancres: ");
        var p = e?.parent;
        for (int i = 0; i < 12 && p != null; i++, p = p.parent)
        { sb.Append('[').Append(p.name ?? "?").Append(']'); }
        Plugin.Log.LogInfo(sb.ToString());
    }

    private static void Add(VisualElement e)
    {
        if (e == null || !IsHeader(e) || IsProfileHeader(e)) return;
        var ptr = e.Pointer;
        if (Trackers.ContainsKey(ptr)) return;
        // Ancrage au POPUP (pas au parent variable de objectID, pas a la racine de l'ecran).
        var popup = FindPopupRoot(e);
        if (popup == null) TraceRoot(e);
        var t = new Tracker { Source = e, Anchor = popup ?? e.parent ?? e };
        try
        {
            var path = new BindingPath(HeaderPath);
            var key = BindingUtils.BindWithinScopeIfValid(e, ref path, e, _scopeCallback);
            if (!key.IsValid()) return;
            t.ScopeKey = key;
            t.HasScope = true;
            Owners[key.m_key] = ptr;
        }
        catch (Exception ex) { Error("BIND_SCOPE", ex); return; }
        Trackers[ptr] = t;
        Refresh(t);
    }

    private static void Remove(VisualElement e)
    {
        if (e == null) return;
        var ptr = e.Pointer;
        if (!Trackers.TryGetValue(ptr, out var t)) return;
        if (t.HasScope)
        {
            Owners.Remove(t.ScopeKey.m_key);
            try { BindingUtils.UnbindIfValid(ref t.ScopeKey, _scopeCallback); } catch { }
            t.HasScope = false;
        }
        Trackers.Remove(ptr);
        try { t.Container?.RemoveFromHierarchy(); } catch { }
    }

    private static void OnScopeChanged(Bindings.Key key, TypedValue value)
    {
        if (!_installed) return;
        try
        {
            if (!Owners.TryGetValue(key.m_key, out var ptr)) return;
            if (!Trackers.TryGetValue(ptr, out var t)) return;
            Refresh(t);
        }
        catch (Exception ex) { Error("SCOPE", ex); }
    }

    private static void Refresh(Tracker t)
    {
        if (!_shown || !NoteModes.IsScoutDataEnabled) { Hide(t); return; }
        var b = BindingsRoot;
        if (b == null) return;
        int person = ResolvePerson(b, t.ScopeKey);
        if (person <= 0) { Hide(t); return; }
        // Autre joueur dans le même popup : sa mise en page est à attendre de nouveau
        if (t.Person != person && t.Container != null) Unsettle(t);
        t.Person = person;
        if (t.Container == null || t.Container.parent == null)
        {
            t.Container = new VisualElement { name = "alexjv-scout-hover-badges" };
            t.Container.pickingMode = PickingMode.Ignore;
            // Sous la ligne "ALG 26 sels / 11 buts", comme demande.
            t.Container.style.position = Position.Absolute;
            // Cache jusqu'au calcul de la position finale : evite le saut visible au survol.
            t.Container.style.display = DisplayStyle.None;
            // Mesures capture : dx = +47 px pour un disque de 29 px -> 47 * 26 / 29 = 42 unites de code.
            t.BaseRight = 19f;
            t.Container.style.right = t.BaseRight;   // calibration Gouiri
            t.Container.style.top = 54f;
            t.Container.style.flexDirection = FlexDirection.Row;
            t.MtLabel = MakeRound("alexjv-scout-hover-mt");
            t.MmaxLabel = MakeRound("alexjv-scout-hover-mmax");
            t.Container.Add(t.MtLabel);
            t.Container.Add(t.MmaxLabel);
            if (_showRg)
            {
                t.RgLabel = MakeRound("alexjv-scout-hover-rg");
                t.Container.Add(t.RgLabel);
            }
            t.Anchor.Add(t.Container);
            t.Settle.Reset();
        }
        double? mt = Plugin.Mt.TryGetMt(person, out var m) ? m : (double?)null;
        double? mm = Plugin.Mt.TryGetMmax(person, out var x) ? x : (double?)null;
        if (!mt.HasValue && !mm.HasValue) { Hide(t); return; }
        ApplyRound(t.MtLabel, _showNote ? mt : null, "note", person);
        ApplyRound(t.MmaxLabel, _showPotential ? mm : null, "mmax_p90", person);   // vide chez un gardien -> pastille masquee
        if (t.RgLabel != null)
        {
            if (Plugin.Mt.TryGetRg(person, out var g) && g >= 0 && g <= 5)
            {
                t.RgLabel.style.display = DisplayStyle.Flex;
                t.RgLabel.text = "EDCBAS"[g].ToString();
                t.RgLabel.style.backgroundColor = Parse("#252627", Color.clear);
                t.RgLabel.style.color = Parse(MtContract.RgAttributeTextColor(g), Color.white);
            }
            else t.RgLabel.style.display = DisplayStyle.None;
        }
        // Positionnement immediate (le tick periodique peut rater un survol court).
        PlaceBadges(t);
        if (System.Threading.Interlocked.Increment(ref _drawn) <= 3)
            Plugin.Log.LogInfo("MT apercu : pastilles appliquees personne " + person);
    }

    // Le drapeau (petite Image a gauche de la nationalite) est le repere stable :
    // contrairement a objectID, il ne suit pas la longueur du nom / le numero de maillot.
    private static VisualElement FindFlag(VisualElement root)
    {
        if (root == null) return null;
        // Noms UXML natifs prouves dans les bundles FM27 (NationIcon / NationFlagAndText).
        VisualElement named = null;
        try { named = root.Q<VisualElement>("NationFlag"); } catch { }
        if (named == null) { try { named = root.Q<VisualElement>("NationImage"); } catch { } }
        if (named == null) { try { named = root.Q<VisualElement>("NationBindingExpect"); } catch { } }
        if (named != null)
        {
            if (System.Threading.Interlocked.Increment(ref _flagTrace) <= 4)
                Plugin.Log.LogInfo("MT apercu ancre NATIVE name='" + (named.name ?? "?") + "'");
            return named;
        }
        var all = new List<VisualElement>(200);
        var queue = new Queue<KeyValuePair<VisualElement, int>>();
        queue.Enqueue(new KeyValuePair<VisualElement, int>(root, 0));
        int budget = 220;
        while (queue.Count > 0 && budget-- > 0)
        {
            var cur = queue.Dequeue();
            var e = cur.Key;
            if (e == null) continue;
            all.Add(e);
            if (cur.Value < 4)
                for (int i = 0; i < e.childCount; i++)
                {
                    var child = e[i];
                    if (child != null) queue.Enqueue(new KeyValuePair<VisualElement, int>(child, cur.Value + 1));
                }
        }
        // 1) le label de nationalite : "8 sels / 0 buts" (orthographe variable).
        TextElement label = null;
        foreach (var e in all)
        {
            var te = e as TextElement;
            if (te == null) continue;
            var t = te.text ?? "";
            var low = t.ToLowerInvariant();
            if ((low.Contains("sel") || low.Contains("but")) && low.Length < 90) { label = te; break; }
        }
        if (label == null) return null;
        var lb = label.worldBound;
        if (lb.width <= 0) return null;
        // 2) le petit element juste a gauche du label = le drapeau.
        VisualElement best = null;
        float bestDist = 1e9f;
        foreach (var e in all)
        {
            if (e == label) continue;
            var b = e.worldBound;
            if (b.width <= 0 || b.width > 18f || b.height <= 0 || b.height > 18f) continue;
            if (b.xMax > lb.x + 2f || b.xMax < lb.x - 40f) continue;
            float dist = lb.x - b.xMax;
            if (dist < bestDist) { bestDist = dist; best = e; }
        }
        if (best != null && System.Threading.Interlocked.Increment(ref _flagTrace) <= 4)
            Plugin.Log.LogInfo("MT apercu drapeau trouve name='" + (best.name ?? "?") + "' x=" + best.worldBound.x.ToString("0"));
        return best;
    }

    private static int _flagTrace;

    private static void PlaceBadges(Tracker t)
    {
        if (t.Container == null || t.Anchor == null || t.Source == null) return;
        try
        {
            var root = t.Anchor;
            var rb = root.worldBound;
            if (!(rb.width > 0))
            {
                Unsettle(t);
                if (System.Threading.Interlocked.Increment(ref _flagTrace) <= 4)
                    Plugin.Log.LogInfo("MT apercu geo SANS_TAILLE hostW=" + rb.width.ToString("0"));
                return;
            }

            // L'en-tete de la fiche passe le filtre IsProfileHeader quand ses grandes pastilles ne sont pas
            // encore creees : sa largeur le distingue du popup d'apercu
            if (!PreviewSettle.IsPreviewHost(rb.width))
            {
                Unsettle(t);
                Describe(t, "MT apercu hote trop large, pas de petites pastilles");
                return;
            }

            // Jugé à la pose et non à la liaison : la hiérarchie est alors complète
            if (PreviewSettle.InProfileHeader(ParentNames(t.Source)))
            {
                Unsettle(t);
                Describe(t, "MT apercu en-tête de fiche, pas de petites pastilles");
                return;
            }

            // objectID est un ancre a largeur 0 : il ne sert que a l'identite du joueur.
            // La geometrie vient exclusivement du popup et du drapeau natif NationFlag.
            var flag = FindFlag(root);
            if (flag == null) { Unsettle(t); return; }   // repli volontairement cache : il provoquerait un saut
            var fb = flag.worldBound;
            if (!(fb.width > 0)) { Unsettle(t); return; }  // pas encore mis en page
            float left = fb.x - rb.x;
            float top = fb.yMax - rb.y + 5f;
            bool seen = t.Settle.Seen, shown = t.Settle.Shown;
            float before = t.Settle.Y;
            double now = Clock.Elapsed.TotalSeconds;
            bool visible = t.Settle.Update(left, top, now);
            t.Container.style.left = left;
            t.Container.style.top = top;
            t.Container.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible) Describe(t, "MT apercu hote retenu");
            if (seen && System.Math.Abs(before - t.Settle.Y) > 1f)
                Trace("MT apercu mise en page : top " + before.ToString("0") + " -> " + top.ToString("0") +
                      (shown ? " APRES affichage" : ", pastilles encore cachees"));
            else if (visible && !shown)
                Trace("MT apercu geo hostX=" + rb.x.ToString("0") + " hostW=" + rb.width.ToString("0") +
                      " left=" + left.ToString("0") + " top=" + top.ToString("0") +
                      " affiche apres " + (t.Settle.StillFor(now) * 1000).ToString("0") + " ms immobile");
        }
        catch { }
    }

    private static IEnumerable<string> ParentNames(VisualElement e)
    {
        var p = e?.parent;
        for (int i = 0; i < 32 && p != null; i++, p = p.parent) yield return p.name;
    }

    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static int _geoTrace;

    private static void Trace(string message)
    {
        if (System.Threading.Interlocked.Increment(ref _geoTrace) <= 30) Plugin.Log.LogInfo(message);
    }

    private static int _described;

    // Noms et largeurs des conteneurs au-dessus de l'hote : de quoi trancher sur les noms si la largeur ne suffit pas
    private static void Describe(Tracker t, string what)
    {
        if (t.Described || _described >= 8) return;
        t.Described = true;
        _described++;
        try
        {
            var sb = new System.Text.StringBuilder(what).Append(" :");
            var p = t.Anchor;
            for (int i = 0; i < 10 && p != null; i++, p = p.parent)
                sb.Append(" [").Append(p.name ?? "?").Append(' ').Append(p.worldBound.width.ToString("0")).Append(']');
            Plugin.Log.LogInfo(sb.ToString());
        }
        catch { }
    }

    private static void Unsettle(Tracker t)
    {
        t.Settle.Reset();
        if (t.Container != null) t.Container.style.display = DisplayStyle.None;
    }

    private static Label MakeRound(string name)
    {
        var label = new Label { name = name };
        label.pickingMode = PickingMode.Ignore;
        label.style.width = 26f;
        label.style.height = 26f;
        label.style.borderTopLeftRadius = 13f;
        label.style.borderTopRightRadius = 13f;
        label.style.borderBottomLeftRadius = 13f;
        label.style.borderBottomRightRadius = 13f;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.fontSize = 11;
        label.style.marginRight = 7f;   // ~8 px d'ecart entre les deux pastilles
        return label;
    }

    private static void ApplyRound(Label label, double? value, string field, int personIndex)
    {
        if (!value.HasValue) { label.style.display = DisplayStyle.None; return; }
        label.style.display = DisplayStyle.Flex;
        var text = NoteModes.FormatValue(field, value.Value, personIndex);   // MT / NA xx,x / GEN entier
        if (label.text != text) label.text = text;
        var p = NoteModes.PercentileFor(Plugin.Mt, personIndex, value.Value);
        var fg = NoteModes.Mode == "gen" ? NoteModes.Color(field, value.Value, personIndex)
                                         : MtContract.ScoutAttributeTextColor(p);
        label.style.backgroundColor = Parse("#252627", Color.clear);
        label.style.color = Parse(fg, Color.white);
    }

    private static Color Parse(string html, Color fallback)
        => html != null && ColorUtility.TryParseHtmlString(html, out var c) ? c : fallback;

    private static void Hide(Tracker t)
    {
        try { t.Container?.RemoveFromHierarchy(); } catch { }
        t.Container = null;
        t.MtLabel = null;
        t.MmaxLabel = null;
        t.RgLabel = null;
    }

    private static int ResolvePerson(Bindings b, Bindings.Key key)
    {
        try
        {
            if (!b.TryGetNode(ref key, out var node)) return 0;
            for (int i = 0; i < 64 && node != null; i++)
            {
                var value = node.Value;
                if (value != null && !value.IsNull)
                {
                    var r = value.Get()?.TryCast<InteropReference>();
                    if (r != null && r.ID.ID == PersonUid && r.TryGetProperty(DrefKey, out var id))
                        return id & 0xFFFFFF;
                }
                var alias = node.Alias;
                if (!alias.IsValid()) node = node.Parent;
                else if (!b.TryGetNode(ref alias, out node)) return 0;
            }
        }
        catch (Exception ex) { Error("RESOLVE", ex); }
        return 0;
    }

    private static void Error(string code, Exception ex)
    {
        if (System.Threading.Interlocked.Increment(ref _errors) > 3) return;
        Plugin.Log.LogWarning("MT apercu fail-closed " + code + " : " + ex.GetType().Name);
    }
}
