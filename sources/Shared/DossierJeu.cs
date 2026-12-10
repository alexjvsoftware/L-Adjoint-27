// v245 : dossier de données que le jeu utilise vraiment. Au lancement, FM essaie d'écrire dans Documents
// (fichier « si_test_windows_defender_access ») ; si Windows le bloque (« Accès contrôlé aux dossiers »),
// il se rabat sur %USERPROFILE%\Sports Interactive\Football Manager 27. Jusqu'à la v244 l'Adjoint visait
// Documents en dur : chez ces joueurs, le jeu ne voyait ni les programmes ni les tactiques déposés là.
// Le module tourne dans fm.exe : le même essai d'écriture donne la même réponse que pour le jeu.
// Partagé avec la fenêtre de réglages (hors du jeu, qui ne peut que regarder les deux dossiers).
using System;
using System.Collections.Generic;
using System.IO;

namespace FM27Explorer;

internal static class DossierJeu
{
    internal const string Sous1 = "Sports Interactive", Sous2 = "Football Manager 27";

    internal static string DocumentsRacine(string documents) => Path.Combine(documents, Sous1, Sous2);
    internal static string RepliRacine(string profil) => Path.Combine(profil, Sous1, Sous2);

    // Règle du jeu : Documents s'il peut y écrire, sinon le repli du profil.
    internal static string Choisir(string documentsRacine, string repliRacine, bool documentsInscriptible) =>
        documentsInscriptible ? documentsRacine : repliRacine;

    private static string _racine;
    internal static bool EnRepli { get; private set; }

    // Remplaçables dans les essais
    internal static Func<string> Documents = () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    internal static Func<string> Profil = () => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static Func<string, bool> Inscriptible = EssaiEcriture;

    internal static string Racine
    {
        get
        {
            if (_racine == null) Detecter();
            return _racine;
        }
    }

    internal static string Programmes => Path.Combine(Racine, "schedules");
    internal static string ProgrammesDocuments => Path.Combine(DocumentsRacine(Documents()), "schedules");

    // Une fois par lancement. Rend une phrase pour le journal.
    internal static string Detecter()
    {
        var docs = Documents();
        bool ok = string.IsNullOrEmpty(docs) || Inscriptible(docs);
        EnRepli = !ok;
        _racine = Choisir(DocumentsRacine(docs ?? ""), RepliRacine(Profil()), ok);
        return ok
            ? "Dossier du jeu : " + _racine
            : "Dossier du jeu : " + _racine + " (Windows bloque l'écriture dans Documents : le jeu utilise ce dossier de repli)";
    }

    internal static void Oublier() { _racine = null; EnRepli = false; }

    // Même essai que le jeu : créer puis effacer un fichier à la racine de Documents.
    internal static bool EssaiEcriture(string documents)
    {
        var essai = Path.Combine(documents, "adjoint27_test_acces_" + Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(essai, FileMode.CreateNew, FileAccess.Write)) { }
            try { File.Delete(essai); } catch { }
            return true;
        }
        catch (DirectoryNotFoundException) { return true; }   // pas de Documents : rien à comparer, on garde le chemin habituel
        catch { return false; }
    }

    // En repli : copie dans le dossier du jeu les programmes .fmf de Documents qu'il n'a pas encore.
    // Jamais d'écrasement, jamais de suppression. Rend le nombre de fichiers copiés.
    internal static int CompleterProgrammes(string source, string cible, List<string> copies = null)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(cible)) return 0;
        if (string.Equals(Path.GetFullPath(source).TrimEnd('\\', '/'), Path.GetFullPath(cible).TrimEnd('\\', '/'),
                StringComparison.OrdinalIgnoreCase)) return 0;
        if (!Directory.Exists(source)) return 0;
        int n = 0;
        foreach (var f in Directory.GetFiles(source, "*.fmf"))
        {
            var dest = Path.Combine(cible, Path.GetFileName(f));
            if (File.Exists(dest)) continue;
            try
            {
                Directory.CreateDirectory(cible);
                File.Copy(f, dest, false);
                n++;
                copies?.Add(Path.GetFileName(f));
            }
            catch { }
        }
        return n;
    }

    // Hors du jeu (fenêtre de réglages) : le fichier est-il dans l'un des deux dossiers possibles ?
    internal static bool ProgrammeQuelquePart(string nom)
    {
        foreach (var racine in new[] { DocumentsRacine(Documents() ?? ""), RepliRacine(Profil() ?? "") })
        {
            try { if (File.Exists(Path.Combine(racine, "schedules", nom))) return true; } catch { }
        }
        return false;
    }
}
