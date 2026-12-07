// Notes gardées par partie (v233) : copie des notes vérifiées, et remise au retour sur la partie à la place d'un
// nouveau calcul. Tout le travail sur les fichiers se fait hors du fil du jeu. Voir Note/NotesStore.cs.
using System;
using System.Threading.Tasks;
using FM27Note;

namespace FM27Explorer;

internal static partial class NoteAuto
{
    private const double CareerMarginSeconds = 5, CareerWaitMoreSeconds = 30;

    private static bool _keepNotes = true;       // réglage notes_gardees
    public static bool KeepsNotes { get { if (!_loaded) LoadConfig(); return _keepNotes && _afficheJeu; } }

    private static string _lastStamp = "";       // extraction des notes en place
    private static DateTime _careerReadAt;       // dernière lecture de la carrière
    private static string _savedKey;             // notes déjà copiées (carrière, empreinte, date)
    private static long _keepNext;               // prochain examen des notes à copier
    private static Task _saving;
    private static Task<NotesStore.Entry> _restore;
    private static string _restoreKey, _noneKey; // recherche en cours, recherche restée sans copie utilisable
    private static string _episode;              // notes d'une autre partie vues : partie et fichier
    private static DateTime _episodeSince;

    // Notes reconnues pour la partie chargée et calculées pour la carrière affichée : une copie en est gardée
    private static void KeepVerified(string career)
    {
        if (Environment.TickCount64 < _keepNext) return;   // toutes les 2 s : rien ne presse
        _keepNext = Environment.TickCount64 + 2000;
        if (!KeepsNotes || !NotesCheck.Verified || _saving is { IsCompleted: false }) return;
        if (string.IsNullOrEmpty(career) || career != _lastCareer || _lastDone is not DateTime done) return;
        var sha = NotesCheck.Sha;
        var key = $"{career}|{sha}|{done:yyyyMMdd}|{_lastSignature}";
        if (key == _savedKey) return;
        _savedKey = key;
        var config = BepInEx.Paths.ConfigPath;
        string stamp = _lastStamp, signature = _lastSignature;
        _saving = Task.Run(() =>
        {
            try
            {
                if (NotesStore.Save(config, done, stamp, career, signature, sha, DateTime.UtcNow))
                    Plugin.L.LogMessage($"NOTES_PARTIE : notes du {done:dd/MM/yyyy} gardées pour la carrière {career}.");
            }
            catch (Exception e) { Plugin.L.LogWarning("NOTES_PARTIE : notes de la partie non gardées : " + e.Message); }
        });
    }

    // Les notes en place sont celles d'une autre partie ou d'une autre carrière : des notes gardées les remplacent-elles ?
    // Vrai : ne rien calculer pour l'instant (carrière attendue, ou recherche en cours)
    private static bool TryKept(string why, DateTime date, string career, string signature)
    {
        if (!KeepsNotes || (why != AutoRules.OtherGame && why != AutoRules.OtherCareer)) return false;
        var now = DateTime.Now;
        if (why == AutoRules.OtherGame)
        {
            // La carrière affichée peut encore être celle de la partie quittée : relue après le changement
            var episode = $"{NotesCheck.Session}|{NotesCheck.Sha}";
            if (episode != _episode)
            {
                _episode = episode;
                _episodeSince = now;
                _careerNextRead = DateTime.MinValue;
            }
            bool pending = _careerReadAt < _episodeSince.AddSeconds(CareerMarginSeconds) || (career.Length == 0 && _seenCareer.Length > 0);
            if (pending && (now - _episodeSince).TotalSeconds < _waitSeconds + CareerWaitMoreSeconds) return true;
        }
        if (string.IsNullOrEmpty(career)) return false;
        var key = $"{NotesCheck.Session}|{career}|{NotesCheck.Sha}|{date:yyyyMMdd}|{signature}";
        if (key == _noneKey) return false;
        _restoreKey = key;
        var config = BepInEx.Paths.ConfigPath;
        var current = NotesCheck.Sha;
        bool auto = _auto;
        var day = _day;
        var period = _period;
        _restore = Task.Run(() =>
        {
            var kept = NotesStore.Load(config, career);
            // La même que les notes en place : elle vient d'être jugée d'une autre partie
            if (kept == null || string.Equals(kept.Sha, current, StringComparison.OrdinalIgnoreCase)
                || !AutoRules.CanRestore(kept.Date, kept.Signature, date, career, signature, auto, day, period))
                return null;
            NotesStore.Restore(config, kept, DateTime.UtcNow);
            return kept;
        });
        return true;
    }

    // Sur le fil du jeu. Vrai : une recherche est encore en cours
    private static bool Restoring()
    {
        var task = _restore;
        if (task == null) return false;
        if (!task.IsCompleted) return true;
        _restore = null;
        if (task.IsFaulted)
        {
            _noneKey = _restoreKey;
            Plugin.L.LogWarning("NOTES_PARTIE : notes gardées non remises : " + task.Exception?.GetBaseException().Message);
            return false;
        }
        var kept = task.Result;
        if (kept == null)
        {
            _noneKey = _restoreKey;
            return false;
        }
        SaveState(kept.Date, kept.Stamp, kept.Career, kept.Signature);
        _savedKey = $"{kept.Career}|{kept.Sha}|{kept.Date:yyyyMMdd}|{kept.Signature}";
        _lastAttempt = null;
        _waiting = null;
        Extract.ForgetLastRead();
        Plugin.L.LogMessage($"NOTES_PARTIE : notes gardées du {kept.Date:dd/MM/yyyy} remises pour la carrière {kept.Career}, sans nouveau calcul. " +
                            "Elles ne seront montrées qu'après vérification.");
        return false;
    }
}
