// Les pastilles de l'aperçu ne sont montrées qu'une fois leur position immobile. Le popup peut finir sa mise
// en page après la première pose (drapeau 12 px plus bas, journal du 04/12), ce qui se voyait comme un saut.
// Aucune dépendance au jeu : essayé hors jeu par le banc ReglesHarness.
using System;
using System.Collections.Generic;

namespace FMAlexjvScoutMetaFM27;

internal struct PreviewSettle
{
    internal const double HoldSeconds = 0.3;   // durée sans mouvement avant d'afficher
    internal const int HoldFrames = 3;         // et autant d'images au moins (une image longue ne suffit pas)
    private const float Tolerance = 1f;

    // Largeurs relevées au journal : popup d'aperçu 805 unités, en-tête de la fiche joueur 1200. La fiche
    // porte déjà les grandes pastilles : les petites n'ont rien à y faire (doublon vu à l'écran le 04/12).
    internal const float MaxPreviewWidth = 1000f;
    internal static bool IsPreviewHost(float width) => width > 0 && width <= MaxPreviewWidth;

    // v238 : des skins découpent l'en-tête de la fiche en blocs étroits (relevé le 05/12 : 24 et 767 unités),
    // la largeur ne suffit alors plus et les noms tranchent. « names » : des parents proches vers la racine.
    // Un popup rencontré d'abord reste un aperçu.
    internal static bool InProfileHeader(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var n = name ?? "";
            if (n.IndexOf("tooltip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("popup", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (n.StartsWith("report-player-full-header", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("PlayerReportHeaderSetter", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // v248b : écrans d'offre de transfert et de négociation de contrat (15/12) : objectID y existe aussi, sans popup ;
    // le repli « plus large parent » y posait les pastilles au milieu de l'écran. Seul un parent nommé comme un popup
    // (relevé : PlayerReportHeaderTooltip, le seul hôte jamais retenu dans les journaux) reçoit les pastilles.
    internal static bool IsPopupName(string name)
    {
        var n = name ?? "";
        return n.IndexOf("tooltip", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("preview", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("popup", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private double _since;
    private int _frames;

    internal bool Seen { get; private set; }
    internal bool Shown { get; private set; }
    internal float X { get; private set; }
    internal float Y { get; private set; }
    internal double StillFor(double now) => Seen ? now - _since : 0;

    // Position illisible (popup fermé ou pas encore mis en page) : tout est à refaire
    internal void Reset() => this = default;

    // Position calculée à cette image ; vrai quand les pastilles doivent y être visibles
    internal bool Update(float x, float y, double now)
    {
        if (float.IsNaN(x) || float.IsNaN(y)) { Reset(); return false; }
        if (!Seen || Math.Abs(x - X) > Tolerance || Math.Abs(y - Y) > Tolerance)
        {
            Seen = true; Shown = false;
            X = x; Y = y; _since = now; _frames = 0;
            return false;
        }
        _frames++;
        if (!Shown && _frames >= HoldFrames && now - _since >= HoldSeconds) Shown = true;
        return Shown;
    }
}
