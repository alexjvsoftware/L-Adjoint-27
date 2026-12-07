using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using FM.UI;
using FMAlexjvScoutMt;
using HarmonyLib;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace FMAlexjvScoutMetaFM27;

// Integration MT native FM27 - REDUITE A LA FICHE JOUEUR.
//
// Points d'accroche conserves (deux seulement, prouves en jeu) :
//   - GameWorldTabsAndBookmarksModule.CaptureViewedPlayerContextTeam (creation de la fiche) ;
//   - GameWorldTabsAndBookmarksModule.ApplyViewedEntity (cycle de vie de la fiche).
//
// SUPPRIMES : les badges de liste (StreamedTable) qui peignaient
// META dans les prets, la recherche et les effectifs. Aucun polling, aucun Update(), aucun
// scan d'UI global, aucune lecture disque pendant le rendu : dictionary lookups uniquement.
internal static class NativeMetaUi
{
    private const string ProfileLabelName = "alexjv-mt-profile";
    private const string LegacyMetaLabelName = "alexjv-meta-profile";
    private const int Data1IndexBase = 0x01000000;

    private static readonly Color EliteBackground = new(0.10f, 0.35f, 0.10f, 0.75f);
    private static readonly Color ChipBackground = new(0f, 0f, 0f, 0.6f);

    private static long _errors;
    private static readonly HashSet<string> _diagnostics = new(StringComparer.Ordinal);

    public static void Apply()
    {
        NoteModes.Load();
        NoteModes.Bind(Plugin.Mt);
        ReadSettings();
        try
        {
            var harmony = new Harmony("com.alexjv.scout.meta.fm27.native-ui");
            int bound = 0;
            bound += Patch(harmony, typeof(GameWorldTabsAndBookmarksModule), "CaptureViewedPlayerContextTeam",
                new[] { typeof(IBindingRoot), typeof(Bindings.Key), typeof(TypedValue) },
                nameof(OnCaptureViewedPlayerContextTeam));
            bound += Patch(harmony, typeof(GameWorldTabsAndBookmarksModule), "ApplyViewedEntity",
                new[] { typeof(ReferenceID), typeof(TypedValue), typeof(Bindings.Key) },
                nameof(OnApplyViewedEntity));

            if (bound == 2)
                Plugin.Log.LogInfo("MT fiche joueur: 2 points cibles, aucun badge de liste META.");
            else
                Plugin.Log.LogWarning($"MT fiche joueur partielle: {bound}/2 points installes.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"MT: installation impossible: {ex}");
        }
    }

    private static int Patch(Harmony harmony, Type declaringType, string methodName, Type[] signature, string postfixName)
    {
        var target = AccessTools.Method(declaringType, methodName, signature);
        if (target == null)
        {
            Plugin.Log.LogWarning($"MT: {declaringType.Name}.{methodName} introuvable.");
            return 0;
        }
        try
        {
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(NativeMetaUi), postfixName));
            return 1;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"MT: patch {methodName} impossible: {ex.Message}");
            return 0;
        }
    }

    private static void LogFailure(Exception ex)
    {
        if (Interlocked.Increment(ref _errors) <= 3)
            Plugin.Log.LogError($"MT: {ex.GetType().Name}: {ex.Message}");
    }

    private static void LogDiagnostic(string code)
    {
        if (string.IsNullOrEmpty(code)) return;
        lock (_diagnostics)
        {
            if (!_diagnostics.Add(code)) return;
        }
        Plugin.Log.LogWarning($"MT_COLOR_FAIL_CLOSED diagnostic={code} surface=PROFILE_BADGE");
    }

    // ---------- Fiche joueur : deux pastilles rondes MT / MMAX ----------
    // Memes 2 hooks, aucun nouveau callback. Fond sombre, chiffre colore : en vue NA selon le
    // percentile (un gardien parmi les gardiens), en vue GEN selon le nombre.

    private const string BadgeContainerName = "alexjv-scout-badges";
    private const string MtBadgeName = "alexjv-scout-mt";
    private const string MmaxBadgeName = "alexjv-scout-mmax";
    private const string RgBadgeName = "alexjv-scout-rg";

    // Defaut 1 : ce sont les GRANDES pastilles de la fiche, a conserver.
    // `fiche_badges=0` les coupe.
    private static bool _enabled = true, _showNote = true, _showPotential = true, _showRg = true;

    // v219 : relus à chaque changement du fichier de réglage (fiche_note, fiche_potentiel, fiche_rang : une par une).
    // Fichier illisible à cet instant : les réglages en cours restent, et false
    internal static bool ReadSettings()
    {
        try
        {
            var lines = Lecture.Lignes(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt"));
            _enabled = Interrupteurs.Actif(lines, "fiche_badges", true);
            _showNote = Interrupteurs.Actif(lines, "fiche_note", true);
            _showPotential = Interrupteurs.Actif(lines, "fiche_potentiel", true);
            _showRg = Interrupteurs.Actif(lines, "fiche_rang", true);
            return true;
        }
        catch (Exception e) { return Lecture.Absent(e); }
    }

    private static VisualElement _profileRoot;
    private static VisualElement _badgeContainer;
    private static Label _mtBadge;
    private static Label _mmaxBadge;
    private static Label _rgBadge;
    private static int _currentPersonIndex = -1;

    private static void OnCaptureViewedPlayerContextTeam(IBindingRoot panelRoot, TypedValue personValue)
    {
        try
        {
            var rootElement = panelRoot != null ? panelRoot.TryCast<VisualElement>() : null;
            if (rootElement == null) return;

            if (!SameElement(_profileRoot, rootElement))
            {
                HideBadges();
                _profileRoot = rootElement;
                _currentPersonIndex = -1;
            }
            UpdateProfileLabel(rootElement, personValue);
        }
        catch (Exception ex) { LogFailure(ex); }
    }

    private static void OnApplyViewedEntity(TypedValue entityValue)
    {
        try
        {
            var root = _profileRoot;
            if (root == null) return;
            UpdateProfileLabel(root, entityValue);
        }
        catch (Exception ex) { LogFailure(ex); }
    }

    private static void UpdateProfileLabel(VisualElement rootElement, TypedValue personValue)
    {
        PersonReference person = null;
        if (personValue != null) personValue.TryGet<PersonReference>(out person);

        if (!TryGetPersonIndex(person, out var index))
        {
            _currentPersonIndex = -1;
            HideBadges();
            return;
        }
        _currentPersonIndex = index;
        if (!_enabled || !NoteModes.IsScoutDataEnabled) { HideBadges(); return; }
        UpdateProfileBadges(rootElement, index);
    }

    internal static void OnNoteModeChanged()
    {
        if (!_enabled || !NoteModes.IsScoutDataEnabled)
        {
            HideBadges();
            return;
        }

        var root = _profileRoot;
        if (root != null && _currentPersonIndex >= 0)
            UpdateProfileBadges(root, _currentPersonIndex);
    }

    private static void UpdateProfileBadges(VisualElement rootElement, int index)
    {
        if (!NoteModes.IsScoutDataEnabled || !Plugin.Mt.TryGetMt(index, out var mt))
        {
            HideBadges();
            return;
        }

        if (_badgeContainer == null || !IsAttached(_badgeContainer) || !IsUnder(_badgeContainer, rootElement))
            CreateBadges(rootElement);

        _mtBadge.style.display = _showNote ? DisplayStyle.Flex : DisplayStyle.None;
        ApplyBadge(_mtBadge, mt, NoteModes.PercentileFor(Plugin.Mt, index, mt), "note", index);

        if (_showPotential && Plugin.Mt.TryGetMmax(index, out var m))
        {
            // MMAX utilise LA MEME distribution MT de reference : un 80 veut dire la meme chose.
            _mmaxBadge.style.display = DisplayStyle.Flex;
            ApplyBadge(_mmaxBadge, m, NoteModes.PercentileFor(Plugin.Mt, index, m), "mmax_p90", index);
        }
        else
        {
            // Gardien : MMAX absent -> fail-closed, ni cercle gris ni 0.
            _mmaxBadge.style.display = DisplayStyle.None;
        }

        // Troisieme pastille : RG, lettre S/A/B/C/D/E seulement, a droite de MMAX.
        if (_showRg && Plugin.Mt.TryGetRg(index, out var rg) && rg >= 0 && rg <= 5)
        {
            _rgBadge.style.display = DisplayStyle.Flex;
            var letter = "EDCBAS"[rg].ToString();
            if (_rgBadge.text != letter) _rgBadge.text = letter;
            var color = MtContract.RgAttributeTextColor(rg);
            if (color != null && TryParseHtmlColor(color, out var c)) _rgBadge.style.color = c;
            if (TryParseHtmlColor("#252627", out var bg)) _rgBadge.style.backgroundColor = bg;
        }
        else _rgBadge.style.display = DisplayStyle.None;
    }

    private static void ApplyBadge(Label label, double value, double percentile, string field, int personIndex)
    {
        var text = NoteModes.FormatValue(field, value, personIndex);   // MT / NA xx,x / GEN entier
        if (label.text != text) label.text = text;
        // v214 : même rendu que l'aperçu rapide et les tableaux, chiffre à la couleur de la palette réglée.
        var fg = NoteModes.Mode == "gen" ? NoteModes.Color(field, value, personIndex)
                                         : MtContract.ScoutAttributeTextColor(percentile);
        if (TryParseHtmlColor("#252627", out var b)) label.style.backgroundColor = b;
        label.style.color = TryParseHtmlColor(fg, out var f) ? f : Color.white;
        if (fg == null) LogDiagnostic("SCOUT_COLOR_FAIL_CLOSED");
    }

    private static void CreateBadges(VisualElement rootElement)
    {
        // Suppression explicite de l'ancien badge texte/META : aucun doublon apres mise a jour.
        RemoveAllLabels(rootElement, ProfileLabelName);
        RemoveAllLabels(rootElement, LegacyMetaLabelName);
        RemoveAll(rootElement, BadgeContainerName);
        _badgeContainer = new VisualElement { name = BadgeContainerName };
        _badgeContainer.pickingMode = PickingMode.Ignore;
        _badgeContainer.style.position = Position.Absolute;
        // Sur la ligne de la nationalité, après la place d'une deuxième nationalité et avant la
        // colonne de droite (rôle, salaire). À 420, elles recouvraient la deuxième nationalité.
        _badgeContainer.style.left = 760f;
        _badgeContainer.style.top = 128f;
        _badgeContainer.style.flexDirection = FlexDirection.Row;

        _mtBadge = MakeRoundBadge(MtBadgeName);
        _mmaxBadge = MakeRoundBadge(MmaxBadgeName);
        _rgBadge = MakeRoundBadge(RgBadgeName);
        _badgeContainer.Add(_mtBadge);
        _badgeContainer.Add(_mmaxBadge);
        _badgeContainer.Add(_rgBadge);
        rootElement.Add(_badgeContainer);
    }

    private static Label MakeRoundBadge(string name)
    {
        var label = new Label { name = name };
        label.pickingMode = PickingMode.Ignore;
        label.style.width = 36f;
        label.style.height = 36f;
        label.style.borderTopLeftRadius = 18f;
        label.style.borderTopRightRadius = 18f;
        label.style.borderBottomLeftRadius = 18f;
        label.style.borderBottomRightRadius = 18f;
        label.style.alignItems = Align.Center;
        label.style.justifyContent = Justify.Center;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.fontSize = 14;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.marginRight = 6f;
        return label;
    }

    private static bool TryGetPersonIndex(PersonReference person, out int index)
    {
        index = -1;
        if (person == null) return false;
        try
        {
            int data1 = (int)person.Data1;
            index = data1 >= Data1IndexBase ? data1 - Data1IndexBase : data1;
            return index >= 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseHtmlColor(string html, out Color color)
    {
        color = default;
        if (string.IsNullOrEmpty(html)) return false;
        return ColorUtility.TryParseHtmlString(html, out color);
    }

    private static bool SameElement(VisualElement left, VisualElement right)
    {
        if (left == null || right == null) return false;
        try { return left.Pointer == right.Pointer; }
        catch { return false; }
    }

    private static bool IsAttached(VisualElement element)
    {
        try { return element.parent != null; }
        catch { return false; }
    }

    private static bool IsUnder(VisualElement element, VisualElement root)
    {
        try
        {
            var parent = element.parent;
            while (parent != null)
            {
                if (SameElement(parent, root)) return true;
                parent = parent.parent;
            }
            return false;
        }
        catch { return false; }
    }

    // Un seul jeu de badges par fiche : aucun doublon, aucun orphelin apres changement de joueur.
    private static void RemoveAllLabels(VisualElement root, string name) => RemoveAll(root, name);

    private static void RemoveAll(VisualElement root, string name)
    {
        try
        {
            for (int guard = 0; guard < 8; guard++)
            {
                var existing = root.Q<VisualElement>(name);
                if (existing == null) return;
                existing.RemoveFromHierarchy();
            }
        }
        catch { }
    }

    private static void HideBadges()
    {
        var container = _badgeContainer;
        _badgeContainer = null;
        _mtBadge = null;
        _mmaxBadge = null;
        _rgBadge = null;
        if (container == null) return;
        try { container.RemoveFromHierarchy(); } catch { }
    }
}
