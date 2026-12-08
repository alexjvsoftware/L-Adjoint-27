// Attributions affichées par la fenêtre de réglages et rappelées au journal du jeu. Texte factuel :
// il dit ce qui est repris et de qui, sans rien affirmer sur les accords. Détail dans NOTICE.txt.
namespace FM27Explorer;

internal static class Credits
{
    // { rubrique, texte }
    internal static readonly string[][] Rubriques =
    {
        new[] { "Module principal", "Le module principal (FM27Explorer.dll) est parti de FMDataDisplay, créé par fredGob : lecture des données du jeu et colonnes dans les tableaux, entre autres." },
        new[] { "Entraînement automatique", "Mécanisme inspiré de Save My Time (LaurMods), réimplémenté." },
        new[] { "Notes", "Essais d'attributs et d'entraînement de HarvestGreen22 ; poids par poste « Purity v3 » ; recherches de CAIOGRACO, dont l'étude FM Match Lab pour les gardiens." },
        new[] { "Vacances et condition", "Vacances par touches et condition en pourcentage : idée de RocknRolla." },
        new[] { "Programmes", "Programmes d'entraînement : AlexJeuVideal." },
        new[] { "Codes des séances", "Documentation de fm27-trainer, de Sem Hiel (licence MIT)." },
        new[] { "Chargeur", "BepInEx (LGPL-2.1 ou ultérieure) et Il2CppInterop (LGPL-3.0)." },
        new[] { "Code ouvert", "Les sources de L'Adjoint 27 sont ouvertes (licence MIT) : chacun peut les modifier et republier sa version en gardant les noms des auteurs. Idées et améliorations : GitHub ou Discord." },
        new[] { "Jeu", "Mod non officiel, sans lien avec Sports Interactive ni SEGA et non approuvé par eux. Football Manager est une marque de ses propriétaires." },
    };

    // Les mêmes, pour la fenêtre en anglais
    internal static readonly string[][] RubriquesAnglaises =
    {
        new[] { "Main module", "The main module (FM27Explorer.dll) started from FMDataDisplay, created by fredGob: reading game data and columns in tables, among other things." },
        new[] { "Automatic training", "Mechanism inspired by Save My Time (LaurMods), reimplemented." },
        new[] { "Ratings", "Attribute and training tests by HarvestGreen22; \"Purity v3\" position weights; research by CAIOGRACO, including the FM Match Lab study for goalkeepers." },
        new[] { "Holidays and condition", "Holiday keys and condition percentage: idea by RocknRolla." },
        new[] { "Schedules", "Training schedules: AlexJeuVideal." },
        new[] { "Session codes", "Documentation of fm27-trainer, by Sem Hiel (MIT licence)." },
        new[] { "Loader", "BepInEx (LGPL-2.1 or later) and Il2CppInterop (LGPL-3.0)." },
        new[] { "Open source", "The sources of L'Adjoint 27 are open (MIT licence): anyone may modify them and republish their own version, keeping the authors' names. Ideas and improvements: GitHub or Discord." },
        new[] { "Game", "Unofficial mod, not affiliated with or endorsed by Sports Interactive or SEGA. Football Manager is a trademark of its owners." },
    };

    internal const string Journal = "Crédits : base FMDataDisplay (fredGob) ; entraînement inspiré de Save My Time (LaurMods) ; "
        + "notes d'après HarvestGreen22, Purity et CAIOGRACO. Mod non officiel, sans lien avec Sports Interactive ni SEGA. "
        + "Détail : fenêtre de réglages, onglet Crédits.";
}
