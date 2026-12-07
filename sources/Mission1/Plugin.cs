using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using FMAlexjvScoutMt;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace FMAlexjvScoutMetaFM27;

// Mission 1 reduite : un seul affichage natif, le badge MT de la fiche joueur.
// Les badges de liste META (StreamedTable) sont SUPPRIMES :
// ils peignaient les prets, la recherche et les effectifs. La colonne MT des tableaux
// appartient a FMDataDisplay ; Mission 1 ne peint plus aucune ligne.
[BepInPlugin(Id, Name, Version)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.alexjv.scout.meta.fm27";
    public const string Name = "L'Adjoint 27 Fiche";
    public const string Version = "0.2.1";

    internal static new ManualLogSource Log;

    // Source MT operationnelle partagee (TSV index -> MT + metadata de couleurs).
    internal static MtRepository Mt = MtRepository.Empty;
    private static DateTime _displayConfigLastWriteUtc, _displayColorsLastWriteUtc;
    private static bool _displayConfigExisted;
    private static int _displayConfigPollFrames;
    private static int _notesGateVersion;

    public override void Load()
    {
        Log = base.Log;

        try
        {
            var config = BepInEx.Paths.ConfigPath;
            Mt = MtRepository.Load(
                Path.Combine(config, "fm27_notes.tsv"),
                Path.Combine(config, "fm27_notes.meta.json"));
            Log.LogMessage(
                $"MT_RUNTIME MT_VALUES_VALID={Mt.ValuesValid} MT_COLOR_VALID={Mt.ColorValid} " +
                $"MT_TSV_PLAYER_COUNT={Mt.PlayerCount} " +
                $"MT_DIAGNOSTIC={(string.IsNullOrEmpty(Mt.Diagnostic) ? "NONE" : Mt.Diagnostic)}");
        }
        catch (Exception ex)
        {
            Mt = MtRepository.Empty;
            Log.LogError($"MT: chargement impossible: {ex.Message}");
        }

        ClassInjector.RegisterTypeInIl2Cpp<MetaWindow>();
        var gameObject = new GameObject("FMAlexjvScoutMetaFM27");
        UnityEngine.Object.DontDestroyOnLoad(gameObject);
        gameObject.hideFlags = HideFlags.HideAndDontSave;
        gameObject.AddComponent<MetaWindow>();

        NativeMetaUi.Apply();
        InitializeDisplayConfigWatch();

        // Apercu rapide : uniquement si active dans la config (defaut 0 = desactive).
        HoverBadges.ReadSettings();
    }

    private static DateTime ColorsStamp()
    {
        var path = Path.Combine(BepInEx.Paths.ConfigPath, "fm27_notes_display.json");
        return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
    }

    private static void InitializeDisplayConfigWatch()
    {
        try
        {
            _displayColorsLastWriteUtc = ColorsStamp();
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt");
            _displayConfigExisted = File.Exists(path);
            if (_displayConfigExisted)
                _displayConfigLastWriteUtc = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex)
        {
            Log.LogWarning("MT: surveillance de la configuration impossible: " + ex.Message);
        }
    }

    internal static void PollDisplayConfig()
    {
        if (++_displayConfigPollFrames < 30) return;
        _displayConfigPollFrames = 0;
        try
        {
            // v229 : notes admises ou retirées entre-temps (autre partie) : la fiche ouverte suit
            if (NotesGate.Version != _notesGateVersion)
            {
                _notesGateVersion = NotesGate.Version;
                NativeMetaUi.OnNoteModeChanged();
            }
            var path = Path.Combine(BepInEx.Paths.ConfigPath, "fm27explorer_colonne.txt");
            var exists = File.Exists(path);
            var lastWriteUtc = exists ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            var colorsUtc = ColorsStamp();   // v219 : les palettes seules suffisent à relire
            if (exists == _displayConfigExisted && colorsUtc == _displayColorsLastWriteUtc &&
                (!exists || lastWriteUtc == _displayConfigLastWriteUtc)) return;

            _displayConfigExisted = exists;
            _displayConfigLastWriteUtc = lastWriteUtc;
            _displayColorsLastWriteUtc = colorsUtc;
            var previousMode = NoteModes.Mode;
            var lu = NoteModes.Load();
            // Le configurateur remplace aussi fm27_notes.tsv au changement de moteur :
            // sans rechargement, la fiche et l'aperçu gardent l'ancien depot MT.
            try
            {
                var config = BepInEx.Paths.ConfigPath;
                var read = MtRepository.Load(Path.Combine(config, "fm27_notes.tsv"),
                                             Path.Combine(config, "fm27_notes.meta.json"));
                if (read.Unreadable) lu = false;   // la fiche garde ses notes, relecture au contrôle suivant
                else { Mt = read; NoteModes.Bind(Mt); }
            }
            catch (Exception ex)
            {
                Log.LogWarning("MT_RELOAD=FAIL " + ex.Message);
            }
            if (!NativeMetaUi.ReadSettings()) lu = false;
            NativeMetaUi.OnNoteModeChanged();
            if (!HoverBadges.ReadSettings()) lu = false;
            // v220 : fichier pris par un autre programme : même relecture au contrôle suivant
            if (!lu) _displayColorsLastWriteUtc = DateTime.MaxValue;
            Log.LogInfo("NOTE_MODE_AUTO_RELOAD=TRUE MODE=" + NoteModes.Mode +
                        (previousMode == NoteModes.Mode ? "" : " PREVIOUS=" + previousMode));
        }
        catch (Exception ex)
        {
            Log.LogWarning("NOTE_MODE_AUTO_RELOAD=FAIL " + ex.Message);
        }
    }
}
