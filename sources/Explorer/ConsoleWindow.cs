// Fenêtre de BepInEx, la console noire (v235). console_arriere=1 (fm27explorer_colonne.txt) : elle ne s'affiche pas.
// Le réglage Enabled de [Logging.Console] (BepInEx.cfg) passe à false, écrit par BepInEx lui-même : aux lancements
// suivants la console n'est plus créée. Celle déjà ouverte est masquée, pas fermée (la fermer arrêterait le jeu).
// Le journal BepInEx/LogOutput.log reste écrit. Voir AutoRules.ConsoleStep pour les moments où le module agit.

using System;
using System.Runtime.InteropServices;
using BepInEx;

namespace FM27Explorer;

internal static class ConsoleWindow
{
    private const int Hide = 0, ShowInactive = 4;

    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);

    private static bool? _applied;
    private static long _next;

    internal static void Tick()
    {
        long now = Environment.TickCount64;
        if (now < _next) return;
        _next = now + 1000;
        try { Apply(); }
        catch (Exception e)
        {
            _next = long.MaxValue;
            Plugin.L.LogWarning("CONSOLE : fenêtre de BepInEx laissée telle quelle : " + e.Message);
        }
    }

    private static void Apply()
    {
        bool wanted = ColonneSettings.Value("console_arriere", "0") == "1";
        var step = AutoRules.ConsoleStep(_applied, wanted);
        _applied = wanted;
        if (step == AutoRules.ConsoleMove.None) return;
        bool hide = step == AutoRules.ConsoleMove.Hide;
        ConsoleManager.ConfigConsoleEnabled.Value = !hide;   // lancements suivants
        // Seulement la console ouverte par BepInEx
        var window = ConsoleManager.ConsoleActive ? GetConsoleWindow() : IntPtr.Zero;
        if (window != IntPtr.Zero) ShowWindowAsync(window, hide ? Hide : ShowInactive);
        if (hide)
            Plugin.L.LogMessage(window != IntPtr.Zero
                ? "CONSOLE : fenêtre de BepInEx masquée ; elle ne sera plus ouverte aux prochains lancements."
                : "CONSOLE : fenêtre de BepInEx non ouverte (réglage suivi).");
        else
            Plugin.L.LogMessage(window != IntPtr.Zero
                ? "CONSOLE : fenêtre de BepInEx réaffichée."
                : "CONSOLE : la fenêtre de BepInEx reviendra au prochain lancement du jeu.");
    }
}
