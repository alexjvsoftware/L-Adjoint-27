// Message court affiché par-dessus le jeu (v244) : sans lui, une touche refusée semble cassée.
// Une seule étiquette ajoutée à la racine de l'écran, sans clic ni rappel d'interface, retirée au bout de quelques secondes.
using System;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UIElements;

namespace FM27Explorer;

internal static class Annonce
{
    private const string Nom = "adjoint27-annonce";
    private static VisualElement _boite;
    private static long _finA;

    // Un élément du jeu déjà vu (un tableau) : repli si aucun écran n'est trouvé autrement
    internal static VisualElement Repere;

    internal static void Dire(string texte, long dureeMs = 7000)
    {
        try
        {
            Retirer();
            var racine = Racine(out var par);
            if (racine == null) { Plugin.L.LogWarning("ANNONCE sans écran où s'afficher : " + texte); return; }

            var boite = new VisualElement { name = Nom };
            boite.pickingMode = PickingMode.Ignore;
            boite.style.position = Position.Absolute;
            boite.style.left = 0f;
            boite.style.right = 0f;
            boite.style.top = 90f;
            boite.style.flexDirection = FlexDirection.Row;
            boite.style.justifyContent = Justify.Center;

            var label = new Label { text = texte };
            label.pickingMode = PickingMode.Ignore;
            label.style.backgroundColor = new Color(0.08f, 0.08f, 0.10f, 0.95f);
            label.style.color = Color.white;
            label.style.fontSize = 18f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.paddingLeft = 22f;
            label.style.paddingRight = 22f;
            label.style.paddingTop = 12f;
            label.style.paddingBottom = 12f;

            boite.Add(label);
            racine.Add(boite);
            boite.BringToFront();
            _boite = boite;
            _finA = Environment.TickCount64 + dureeMs;
            Plugin.L.LogMessage("ANNONCE (" + par + ") : " + texte);
        }
        catch (Exception e) { Plugin.L.LogWarning("ANNONCE impossible (" + e.GetType().Name + " " + e.Message + ") : " + texte); }
    }

    internal static void Tick()
    {
        if (_finA != 0 && Environment.TickCount64 >= _finA) Retirer();
    }

    private static void Retirer()
    {
        try { _boite?.RemoveFromHierarchy(); }
        catch { }
        _boite = null;
        _finA = 0;
    }

    // Le plus grand document affiché ; à surface égale, celui dessiné au-dessus
    private static VisualElement Racine(out string par)
    {
        par = "document";
        VisualElement meilleur = null;
        float surface = 0f, ordre = float.MinValue;
        try
        {
            var documents = Resources.FindObjectsOfTypeAll(Il2CppType.Of<UIDocument>());
            for (int i = 0; i < documents.Length; i++)
            {
                var d = documents[i].TryCast<UIDocument>();
                var racine = d?.rootVisualElement;
                if (racine?.panel == null) continue;
                var r = racine.worldBound;
                float s = r.width * r.height;
                if (!(s > 0f) || s < surface || s == surface && d.sortingOrder < ordre) continue;
                meilleur = racine;
                surface = s;
                ordre = d.sortingOrder;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("ANNONCE : documents illisibles (" + e.GetType().Name + ")"); }
        if (meilleur != null) return meilleur;
        par = "tableau";
        try { return Repere?.panel?.visualTree; }
        catch { return null; }
    }
}
