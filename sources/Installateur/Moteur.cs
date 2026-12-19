// Installation et retrait de L'Adjoint 27 : mêmes règles et même journal que Installer.ps1 / Retirer.ps1,
// pour que l'un puisse retirer ce que l'autre a installé. Le paquet est embarqué dans l'exécutable.
// Tout est vérifié avant la première écriture ; une erreur en cours de route remet les dossiers comme avant.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Adjoint27Installateur
{
    internal static class Langue
    {
        internal static readonly bool Francais = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
        internal static string T(string fr, string en) { return Francais ? fr : en; }
    }

    // Arrêt voulu, avec un message pour le joueur
    internal sealed class Refus : Exception
    {
        internal Refus(string message) : base(message) { }
    }

    internal sealed class Entree
    {
        internal string Etat;
        internal string Empreinte;
        internal Entree(string etat, string empreinte) { Etat = etat; Empreinte = empreinte; }
    }

    internal sealed class Journal
    {
        internal readonly Dictionary<string, Entree> Fichiers = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, Entree> Programmes = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<string> Dossiers = new List<string>();

        internal Entree Fichier(string rel) { Entree e; return Fichiers.TryGetValue(rel, out e) ? e : null; }

        internal static Journal Lire(string dossier)
        {
            var j = new Journal();
            var chemin = Path.Combine(dossier, "journal.json");
            if (!File.Exists(chemin)) return j;
            var racine = (IDictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(chemin, Encoding.UTF8));
            Remplir(racine, "fichiers", j.Fichiers);
            Remplir(racine, "programmes", j.Programmes);
            object d;
            if (racine.TryGetValue("dossiers", out d) && d is IEnumerable && !(d is string))
                j.Dossiers.AddRange(((IEnumerable)d).OfType<string>().Where(x => x.Length > 0));
            return j;
        }

        private static void Remplir(IDictionary<string, object> racine, string nom, Dictionary<string, Entree> cible)
        {
            object liste;
            if (!racine.TryGetValue(nom, out liste) || !(liste is IEnumerable)) return;
            foreach (var o in (IEnumerable)liste)
            {
                var f = o as IDictionary<string, object>;
                if (f == null || !f.ContainsKey("chemin")) continue;
                var chemin = f["chemin"] as string;
                if (!string.IsNullOrEmpty(chemin)) cible[chemin] = new Entree(f["etat"] as string, f["empreinte"] as string);
            }
        }

        internal static void Ecrire(string dossier, Dictionary<string, Entree> fichiers, Dictionary<string, Entree> programmes, IEnumerable<string> dossiers)
        {
            Directory.CreateDirectory(dossier);
            Func<Dictionary<string, Entree>, object[]> liste = d =>
                d.Select(kv => (object)new Dictionary<string, object> { { "chemin", kv.Key }, { "etat", kv.Value.Etat }, { "empreinte", kv.Value.Empreinte } }).ToArray();
            var texte = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object>
                { { "fichiers", liste(fichiers) }, { "programmes", liste(programmes) }, { "dossiers", dossiers.ToArray() } });
            var chemin = Path.Combine(dossier, "journal.json");
            File.WriteAllText(chemin + ".nouveau", texte, new UTF8Encoding(false));
            Moteur.Deplacer(chemin + ".nouveau", chemin);
        }
    }

    // Le zip du paquet : « contenu » (dossier du jeu), « programmes », listes d'empreintes, textes
    internal sealed class Paquet : IDisposable
    {
        private readonly ZipArchive _zip;
        private readonly Dictionary<string, ZipArchiveEntry> _entrees = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        internal Dictionary<string, string> Contenu;
        internal Dictionary<string, string> Programmes;

        private Paquet(Stream flux)
        {
            _zip = new ZipArchive(flux, ZipArchiveMode.Read);
            foreach (var e in _zip.Entries)
            {
                var nom = e.FullName.Replace('/', '\\');
                int coupe = nom.IndexOf('\\');
                if (coupe >= 0 && !nom.EndsWith("\\")) _entrees[nom.Substring(coupe + 1)] = e;
            }
        }

        internal static Paquet Embarque()
        {
            var flux = typeof(Paquet).Assembly.GetManifestResourceStream("paquet.zip");
            if (flux == null) throw new Refus(Abime("paquet.zip"));
            var p = new Paquet(flux);
            p.Verifier();
            return p;
        }

        internal IEnumerable<string> Textes
        {
            get { return _entrees.Keys.Where(k => k.StartsWith("licences\\", StringComparison.OrdinalIgnoreCase) || k == "NOTICE.txt" || k == "LIMITES.txt"); }
        }

        internal byte[] Lire(string rel)
        {
            ZipArchiveEntry e;
            if (!_entrees.TryGetValue(rel, out e)) throw new Refus(Abime(rel));
            using (var s = e.Open())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        private static string Abime(string quoi)
        {
            return Langue.T("Installateur incomplet ou abîmé : " + quoi + ". Téléchargez-le à nouveau. Rien n'a été modifié.",
                            "The installer is incomplete or damaged: " + quoi + ". Download it again. Nothing was changed.");
        }

        private void Verifier()
        {
            Contenu = Manifeste("MANIFEST.sha256");
            Programmes = Manifeste("PROGRAMMES.sha256");
            foreach (var kv in Contenu) if (Moteur.Empreinte(Lire("contenu\\" + kv.Key)) != kv.Value) throw new Refus(Abime(kv.Key));
            foreach (var kv in Programmes) if (Moteur.Empreinte(Lire("programmes\\" + kv.Key)) != kv.Value) throw new Refus(Abime(kv.Key));
        }

        private Dictionary<string, string> Manifeste(string nom)
        {
            var liste = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ligne in Encoding.UTF8.GetString(Lire(nom)).Split('\n'))
            {
                var m = Regex.Match(ligne.TrimEnd('\r').TrimStart('\uFEFF'), @"^([0-9A-Fa-f]{64}) \*(.+)$");
                if (!m.Success) continue;
                var rel = m.Groups[2].Value.Replace('/', '\\');
                if (Regex.IsMatch(rel, @"(^|\\)\.\.(\\|$)") || Path.IsPathRooted(rel)) throw new Refus(Abime(rel));
                liste[rel] = m.Groups[1].Value.ToUpperInvariant();
            }
            if (liste.Count == 0) throw new Refus(Abime(nom));
            return liste;
        }

        public void Dispose() { _zip.Dispose(); }
    }

    internal static class Moteur
    {
        internal const string NomDossier = "Adjoint27_installation";

        internal static string Empreinte(byte[] octets)
        {
            using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(octets)).Replace("-", "");
        }

        private static string EmpreinteFichier(string chemin)
        {
            using (var s = SHA256.Create())
            using (var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.Read))
                return BitConverter.ToString(s.ComputeHash(f)).Replace("-", "");
        }

        internal static void Deplacer(string source, string cible)
        {
            if (File.Exists(cible)) { File.SetAttributes(cible, FileAttributes.Normal); File.Delete(cible); }
            File.Move(source, cible);
        }

        private static void Ecrire(string cible, byte[] octets, string empreinte)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cible));
            if (File.Exists(cible)) File.SetAttributes(cible, FileAttributes.Normal);
            File.WriteAllBytes(cible, octets);
            if (EmpreinteFichier(cible) != empreinte) throw new IOException(Langue.T("Copie non conforme : ", "Bad copy: ") + cible);
        }

        private static void Copier(string source, string cible)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cible));
            if (File.Exists(cible)) File.SetAttributes(cible, FileAttributes.Normal);
            File.Copy(source, cible, true);
        }

        private static void SupprimerDossier(string d) { if (Directory.Exists(d)) Directory.Delete(d, true); }

        private static bool DuChargeur(string rel)
        {
            var r = rel.ToLowerInvariant();
            return r == "winhttp.dll" || r == "doorstop_config.ini" || r == ".doorstop_version" || r.StartsWith("dotnet\\") || r.StartsWith("bepinex\\core\\");
        }

        // Vrai si le chargeur en place n'est pas celui de ce paquet. S'il vient de nous, seuls ses programmes
        // comptent : un réglage retouché ne le rend pas « autre ».
        private static bool ChargeurDejaLa(string jeu, Dictionary<string, string> liste, Journal journal)
        {
            var pose = journal.Fichier("winhttp.dll");
            bool aNous = pose != null && (pose.Etat == "ajoute" || pose.Etat == "remplace");
            IEnumerable<string> aVoir = aNous
                ? new[] { "winhttp.dll", @"BepInEx\core\BepInEx.Core.dll", @"BepInEx\core\BepInEx.Unity.IL2CPP.dll", @"dotnet\coreclr.dll" }
                : liste.Keys.Where(DuChargeur);
            foreach (var rel in aVoir)
            {
                var cible = Path.Combine(jeu, rel);
                if (!File.Exists(cible)) continue;
                var e = EmpreinteFichier(cible);
                string neuf;
                if (liste.TryGetValue(rel, out neuf) && e == neuf) continue;
                var avant = journal.Fichier(rel);
                if (aNous && avant != null && e == avant.Empreinte) continue;
                return true;
            }
            return false;
        }

        private static string Version(string chemin)
        {
            var v = FileVersionInfo.GetVersionInfo(chemin).ProductVersion;
            return string.IsNullOrEmpty(v) ? Langue.T("version inconnue", "unknown version") : v.Split('+')[0];
        }

        internal static string VerifierJeu(string jeu)
        {
            jeu = (jeu ?? "").Trim().Trim('"');
            if (jeu.Length == 0 || !File.Exists(Path.Combine(jeu, "fm.exe")))
                throw new Refus(Langue.T("Ce dossier ne contient pas fm.exe : « " + jeu + " ». Choisissez le dossier du jeu. Rien n'a été modifié.",
                                         "This folder has no fm.exe: \"" + jeu + "\". Pick the game folder. Nothing was changed."));
            return Path.GetFullPath(jeu).TrimEnd('\\');
        }

        private static void VerifierJeuFerme(string jeu)
        {
            foreach (var nom in new[] { "fm", "Adjoint 27 - Reglages" })
                foreach (var p in Process.GetProcessesByName(nom))
                {
                    string chemin = null;
                    try { chemin = p.MainModule.FileName; } catch { }
                    if (chemin == null || chemin.StartsWith(jeu + "\\", StringComparison.OrdinalIgnoreCase))
                        throw new Refus(Langue.T("Fermez le jeu et la fenêtre de réglages, puis recommencez (" + nom + " est ouvert). Rien n'a été modifié.",
                                                 "Close the game and the settings window, then try again (" + nom + " is running). Nothing was changed."));
                }
        }

        private static void EnleverDossiersVides(string jeu, string rel)
        {
            for (var d = Path.GetDirectoryName(rel); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
            {
                var p = Path.Combine(jeu, d);
                if (!Directory.Exists(p)) continue;
                if (Directory.EnumerateFileSystemEntries(p).Any()) return;
                Directory.Delete(p);
            }
        }

        private static void EnleverDossiersCrees(IEnumerable<string> dossiers)
        {
            foreach (var d in dossiers.OrderByDescending(x => x.Length).ToList())
                if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        }

        private static List<string> AutresModules(string jeu, ICollection<string> liste)
        {
            var plugins = Path.Combine(jeu, @"BepInEx\plugins");
            if (!Directory.Exists(plugins)) return new List<string>();
            var connus = new HashSet<string>(liste, StringComparer.OrdinalIgnoreCase);
            return Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories).Select(f => f.Substring(jeu.Length + 1))
                            .Where(r => !connus.Contains(r)).ToList();
        }

        internal static List<string> TrouverJeux()
        {
            var trouves = new List<string>();
            try
            {
                using (var cle = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var steam = cle == null ? null : cle.GetValue("SteamPath") as string;
                    if (steam != null)
                    {
                        var bibliotheques = new List<string> { steam };
                        var vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdf))
                            foreach (var ligne in File.ReadAllLines(vdf))
                            {
                                var m = Regex.Match(ligne, "\"path\"\\s+\"(.+)\"");
                                if (m.Success) bibliotheques.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                            }
                        trouves.AddRange(bibliotheques.Select(b => Path.Combine(b, @"steamapps\common\Football Manager 27")));
                    }
                }
            }
            catch { }
            try
            {
                var epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(epic))
                    foreach (var f in Directory.GetFiles(epic, "*.item"))
                    {
                        try
                        {
                            var j = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f, Encoding.UTF8));
                            if (Regex.IsMatch(j["DisplayName"] as string ?? "", "^Football Manager.*27", RegexOptions.IgnoreCase))
                                trouves.Add(j["InstallLocation"] as string);
                        }
                        catch { }
                    }
            }
            catch { }
            return trouves.Where(t => !string.IsNullOrEmpty(t) && File.Exists(Path.Combine(t, "fm.exe")))
                          .Select(t => Path.GetFullPath(t).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static void Installer(string jeu, string documents, Action<string> dire)
        {
            using (var paquet = Paquet.Embarque())
            {
                jeu = VerifierJeu(jeu);
                VerifierJeuFerme(jeu);
                if (string.IsNullOrEmpty(documents)) documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(documents) || !Directory.Exists(documents))
                    throw new Refus(Langue.T("Dossier Documents introuvable. Rien n'a été modifié.", "Documents folder not found. Nothing was changed."));
                Installer(paquet, jeu, Path.Combine(documents, @"Sports Interactive\Football Manager 27\schedules"), dire);
            }
        }

        private static void Installer(Paquet paquet, string jeu, string schedules, Action<string> dire)
        {
            var liste = paquet.Contenu;
            var dossier = Path.Combine(jeu, NomDossier);
            var journal = Journal.Lire(dossier);

            // Vos autres mods ont déjà posé un chargeur : on le garde tel quel et on n'ajoute que l'Adjoint
            bool garde = ChargeurDejaLa(jeu, liste, journal);
            var coeur = Path.Combine(jeu, @"BepInEx\core\BepInEx.Unity.IL2CPP.dll");
            if (garde && !(File.Exists(Path.Combine(jeu, "winhttp.dll")) && File.Exists(coeur)))
                throw new Refus(Langue.T("Un autre chargeur de mods est déjà là et ce n'est pas BepInEx 6 (IL2CPP) : le mod ne peut pas l'utiliser. Rien n'a été modifié.",
                                         "A different mod loader is installed; this mod needs BepInEx 6 IL2CPP. Nothing was changed."));

            var entrees = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in liste)
            {
                var cible = Path.Combine(jeu, kv.Key);
                var avant = journal.Fichier(kv.Key);
                string etat;
                if (garde && DuChargeur(kv.Key)) etat = "present";
                else if (avant != null && avant.Etat != "present") etat = avant.Etat;
                else if (!File.Exists(cible)) etat = "ajoute";
                else if (EmpreinteFichier(cible) == kv.Value) etat = "present";
                else etat = "remplace";
                entrees[kv.Key] = new Entree(etat, kv.Value);
            }
            var remplaces = new HashSet<string>(entrees.Where(e => e.Value.Etat == "remplace" &&
                (journal.Fichier(e.Key) == null || journal.Fichier(e.Key).Etat != "remplace")).Select(e => e.Key), StringComparer.OrdinalIgnoreCase);
            // Fichiers d'une version précédente que ce paquet n'a plus : gardés au journal pour le retrait
            foreach (var kv in journal.Fichiers)
                if (!entrees.ContainsKey(kv.Key))
                    entrees[kv.Key] = garde && DuChargeur(kv.Key) ? new Entree("present", kv.Value.Empreinte) : kv.Value;

            if (garde)
            {
                dire(Langue.T("BepInEx est déjà installé : il est gardé tel quel, avec vos autres mods.",
                              "BepInEx is already installed: it is kept as it is, with your other mods."));
                var temporaire = Path.GetTempFileName();
                string notre;
                try { File.WriteAllBytes(temporaire, paquet.Lire(@"contenu\BepInEx\core\BepInEx.Unity.IL2CPP.dll")); notre = Version(temporaire); }
                finally { File.Delete(temporaire); }
                var sienne = Version(coeur);
                if (sienne != notre)
                    dire(Langue.T("  Le vôtre : " + sienne + " ; le mod a été essayé avec " + notre + ". S'il n'apparaît pas en jeu, mettez BepInEx à jour.",
                                  "  Yours: " + sienne + ", tested with " + notre + ". If the mod does not show up in game, update BepInEx."));
                var reglage = Path.Combine(jeu, "doorstop_config.ini");
                if (File.Exists(reglage) && File.ReadAllLines(reglage).Any(l => Regex.IsMatch(l, @"^\s*enabled\s*=\s*false", RegexOptions.IgnoreCase)))
                    dire(Langue.T("  Attention : BepInEx est désactivé (enabled = false dans doorstop_config.ini) : aucun mod ne se chargera.",
                                  "  Warning: BepInEx is disabled (enabled = false in doorstop_config.ini): no mod will load."));
            }
            if (remplaces.Count > 0) dire(Langue.T("Fichiers déjà présents, sauvegardés avant remplacement : ", "Existing files, backed up before being replaced: ") + string.Join(", ", remplaces));

            // Programmes : un fichier du même nom que vous auriez déjà, différent, est gardé tel quel
            var programmes = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
            var aCopier = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var gardes = new List<string>();
            foreach (var kv in paquet.Programmes)
            {
                var cible = Path.Combine(schedules, kv.Key);
                Entree avant;
                journal.Programmes.TryGetValue(cible, out avant);
                string etat;
                if (!File.Exists(cible)) { etat = "ajoute"; aCopier[cible] = kv.Key; }
                else
                {
                    var e = EmpreinteFichier(cible);
                    if (e == kv.Value) etat = avant != null && avant.Etat == "ajoute" ? "ajoute" : "present";
                    else if (avant != null && avant.Etat == "ajoute" && e == avant.Empreinte) { etat = "ajoute"; aCopier[cible] = kv.Key; }
                    else { etat = "garde"; gardes.Add(kv.Key); }
                }
                programmes[cible] = new Entree(etat, kv.Value);
            }
            foreach (var kv in journal.Programmes) if (!programmes.ContainsKey(kv.Key)) programmes[kv.Key] = kv.Value;
            var manquants = new List<string>();
            if (aCopier.Count > 0)
                for (var d = schedules; !string.IsNullOrEmpty(d) && !Directory.Exists(d); d = Path.GetDirectoryName(d)) manquants.Add(d);
            var dossiersCrees = journal.Dossiers.Concat(manquants).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (gardes.Count > 0) dire(Langue.T("Programmes déjà présents et différents, laissés tels quels : ", "Existing different schedules, left untouched: ") + string.Join(", ", gardes));
            var autres = AutresModules(jeu, liste.Keys);
            if (autres.Count > 0) dire(Langue.T("Autres modules présents, laissés en place (non essayés avec ce mod) : ", "Other plugins found, left in place (not tested with this mod): ") + string.Join(", ", autres));

            var attente = Path.Combine(dossier, "attente");
            var retour = Path.Combine(dossier, "avant");
            var originaux = Path.Combine(dossier, "originaux");
            bool neuf = !Directory.Exists(dossier);
            SupprimerDossier(attente);
            SupprimerDossier(retour);
            var faits = new List<string>();
            var faitsProgrammes = new List<string>();
            try
            {
                // 1. copies à côté, vérifiées ; 2. sauvegardes ; 3. seulement alors les remplacements
                foreach (var kv in liste)
                {
                    if (entrees[kv.Key].Etat == "present") continue;
                    Ecrire(Path.Combine(attente, kv.Key), paquet.Lire("contenu\\" + kv.Key), kv.Value);
                    var cible = Path.Combine(jeu, kv.Key);
                    if (!File.Exists(cible)) continue;
                    Copier(cible, Path.Combine(retour, kv.Key));
                    if (remplaces.Contains(kv.Key)) Copier(cible, Path.Combine(originaux, kv.Key));
                }
                // Le journal avant les remplacements : si la machine s'arrête au milieu, le retrait sait quoi enlever
                var ancien = Path.Combine(dossier, "journal.json");
                if (File.Exists(ancien)) Copier(ancien, Path.Combine(retour, "journal.json"));
                Journal.Ecrire(dossier, entrees, programmes, dossiersCrees);
                foreach (var kv in liste)
                {
                    if (entrees[kv.Key].Etat == "present") continue;
                    var cible = Path.Combine(jeu, kv.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(cible));
                    faits.Add(kv.Key);
                    Deplacer(Path.Combine(attente, kv.Key), cible);
                    if (EmpreinteFichier(cible) != kv.Value) throw new IOException(Langue.T("Fichier installé non conforme : ", "Bad installed file: ") + kv.Key);
                }
                foreach (var kv in aCopier)
                {
                    if (File.Exists(kv.Key)) Copier(kv.Key, Path.Combine(retour, "programmes", kv.Value));
                    faitsProgrammes.Add(kv.Key);
                    Ecrire(kv.Key, paquet.Lire("programmes\\" + kv.Value), paquet.Programmes[kv.Value]);
                }
                // Licences et limites : elles doivent accompagner les fichiers installés
                foreach (var rel in paquet.Textes)
                {
                    var octets = paquet.Lire(rel);
                    Ecrire(Path.Combine(dossier, "documents", rel), octets, Empreinte(octets));
                }
            }
            catch (Exception cause)
            {
                var restes = new List<string>();
                foreach (var rel in faits)
                    Remettre(Path.Combine(jeu, rel), Path.Combine(retour, rel), rel, restes, () => EnleverDossiersVides(jeu, rel));
                foreach (var cible in faitsProgrammes)
                    Remettre(cible, Path.Combine(retour, "programmes", aCopier[cible]), aCopier[cible], restes, null);
                if (restes.Count == 0) EnleverDossiersCrees(manquants);
                var copieJournal = Path.Combine(retour, "journal.json");
                if (restes.Count == 0 && File.Exists(copieJournal)) Copier(copieJournal, Path.Combine(dossier, "journal.json"));
                if (restes.Count > 0)
                    throw new Refus(Langue.T("Installation interrompue (" + cause.Message + ") et retour incomplet : " + string.Join(", ", restes) + ". Les copies sont dans « " + retour + " ».",
                                             "Installation stopped (" + cause.Message + ") and not fully undone: " + string.Join(", ", restes) + ". Copies are in \"" + retour + "\"."));
                SupprimerDossier(attente);
                SupprimerDossier(retour);
                if (neuf) SupprimerDossier(dossier);
                throw new Refus(Langue.T("Installation interrompue, les dossiers sont comme avant. Cause : ", "Installation stopped, your folders are as before. Cause: ") + cause.Message);
            }
            SupprimerDossier(attente);
            SupprimerDossier(retour);
            PasserMoteurV1(jeu, dire);
            dire(Langue.T("Installation terminée dans « " + jeu + " ».", "Installed in \"" + jeu + "\"."));
            dire(Langue.T("Programmes d'entraînement : " + aCopier.Count + " copiés dans « " + schedules + " ».",
                          "Training schedules: " + aCopier.Count + " copied to \"" + schedules + "\"."));
            dire(Langue.T("Vous pouvez lancer le jeu. La première fois, le chargeur prépare ses fichiers : Internet est nécessaire et c'est plus long.",
                          "You can start the game. The first start needs Internet and takes longer while the loader prepares its files."));
        }

        private static void Remettre(string cible, string copie, string nom, List<string> restes, Action ensuite)
        {
            try
            {
                // Fichier que l'échec n'a pas touché (tenu par un autre programme, par exemple) : rien à remettre
                if (File.Exists(copie) && File.Exists(cible) && EmpreinteFichier(cible) == EmpreinteFichier(copie)) return;
                if (File.Exists(copie)) Copier(copie, cible);
                else if (File.Exists(cible)) { File.Delete(cible); if (ensuite != null) ensuite(); }
            }
            catch { restes.Add(nom); }
        }

        // v249 : le moteur v1 prend les courbes du test HG22 du 05/12/2026 et devient le moteur conseillé. L'ancien défaut
        // « ultime » était écrit dans le réglage de chaque joueur : il passe une seule fois sur v1 (marque en commentaire).
        // Un échec ici ne défait pas l'installation : le réglage reste tel quel.
        internal const string MarqueMoteur = "# v249 : moteur passe sur v1 par l'installateur (mt_engine=ultime pour revenir a l'ancien)";
        internal static void PasserMoteurV1(string jeu, Action<string> dire)
        {
            var reglage = Path.Combine(jeu, @"BepInEx\config\fm27explorer_colonne.txt");
            try
            {
                if (!File.Exists(reglage)) return;
                var octets = File.ReadAllBytes(reglage);
                bool bom = octets.Length >= 3 && octets[0] == 0xEF && octets[1] == 0xBB && octets[2] == 0xBF;
                var texte = new UTF8Encoding(false).GetString(octets, bom ? 3 : 0, octets.Length - (bom ? 3 : 0));
                if (texte.Contains(MarqueMoteur)) return;
                var ligne = new Regex(@"^[ \t]*mt_engine[ \t]*=[ \t]*ultime[ \t]*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (!ligne.IsMatch(texte.Replace("\r", ""))) return;
                string fin = texte.Contains("\r\n") ? "\r\n" : "\n";
                var neuf = Regex.Replace(texte, @"^[ \t]*mt_engine[ \t]*=[ \t]*ultime[ \t]*(?=\r?$)", MarqueMoteur + fin + "mt_engine=v1",
                                         RegexOptions.Multiline | RegexOptions.IgnoreCase);
                var sortie = new UTF8Encoding(false).GetBytes(neuf);
                if (bom) sortie = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(sortie).ToArray();
                var copie = reglage + ".avant_v249";
                if (!File.Exists(copie)) File.Copy(reglage, copie);
                var temporaire = reglage + ".nouveau";
                File.WriteAllBytes(temporaire, sortie);
                File.Copy(temporaire, reglage, true);
                File.Delete(temporaire);
                dire(Langue.T("Moteur des notes passé sur le nouveau « HG22 (test du 05/12) + Purity ». L'ancien reste au choix dans la fenêtre de réglages.",
                              "Rating engine switched to the new \"HG22 (5 Dec test) + Purity\". The old one can still be chosen in the settings window."));
            }
            catch (Exception e)
            {
                dire(Langue.T("Réglage du moteur laissé tel quel (" + e.Message + ").", "Rating engine setting left as it was (" + e.Message + ")."));
            }
        }

        internal static void Retirer(string jeu, bool tout, Action<string> dire)
        {
            jeu = VerifierJeu(jeu);
            VerifierJeuFerme(jeu);
            var dossier = Path.Combine(jeu, NomDossier);
            var journal = Journal.Lire(dossier);
            if (journal.Fichiers.Count == 0)
                throw new Refus(Langue.T("L'Adjoint 27 n'a pas été installé par cet installateur dans « " + jeu + " ». Rien n'a été modifié.",
                                         "L'Adjoint 27 was not installed by this installer in \"" + jeu + "\". Nothing was changed."));
            var originaux = Path.Combine(dossier, "originaux");
            var laisses = new List<string>();
            var pose = journal.Fichier("winhttp.dll");
            bool chargeurAjoute = pose != null && pose.Etat == "ajoute";
            foreach (var kv in journal.Fichiers)
            {
                var cible = Path.Combine(jeu, kv.Key);
                if (kv.Value.Etat == "present") continue;
                if (File.Exists(cible) && EmpreinteFichier(cible) != kv.Value.Empreinte) { laisses.Add(kv.Key); continue; }
                if (kv.Value.Etat == "remplace")
                {
                    var copie = Path.Combine(originaux, kv.Key);
                    if (!File.Exists(copie)) { laisses.Add(kv.Key); continue; }
                    Copier(copie, cible);
                }
                else if (File.Exists(cible)) { File.Delete(cible); EnleverDossiersVides(jeu, kv.Key); }
            }

            var modifies = new List<string>();
            foreach (var kv in journal.Programmes)
            {
                if (kv.Value.Etat != "ajoute" || !kv.Key.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase) || !File.Exists(kv.Key)) continue;
                if (EmpreinteFichier(kv.Key) != kv.Value.Empreinte) { modifies.Add(Path.GetFileName(kv.Key)); continue; }
                File.Delete(kv.Key);
            }
            EnleverDossiersCrees(journal.Dossiers);
            if (modifies.Count > 0) dire(Langue.T("Programmes modifiés depuis l'installation, laissés en place : ", "Schedules you changed, left in place: ") + string.Join(", ", modifies));

            if (tout)
            {
                if (!chargeurAjoute || AutresModules(jeu, journal.Fichiers.Keys).Count > 0)
                    dire(Langue.T("Réglages et fichiers du chargeur gardés : le chargeur ou d'autres modules ne viennent pas de cet installateur.",
                                  "Settings and loader files kept: the loader or other plugins do not come from this installer."));
                else
                {
                    foreach (var n in new[] { @"BepInEx\config", @"BepInEx\cache", @"BepInEx\interop", @"BepInEx\unity-libs", @"BepInEx\patchers", @"BepInEx\LogOutput.log", @"BepInEx\ErrorLog.log" })
                    {
                        var p = Path.Combine(jeu, n);
                        if (Directory.Exists(p)) Directory.Delete(p, true);
                        else if (File.Exists(p)) File.Delete(p);
                    }
                    EnleverDossiersVides(jeu, @"BepInEx\plugins\x");
                }
            }

            if (laisses.Count > 0)
            {
                dire(Langue.T("Laissés en place car modifiés depuis l'installation : ", "Left in place because changed since the installation: ") + string.Join(", ", laisses));
                dire(Langue.T("Les fichiers d'origine remplacés restent dans « " + originaux + " ».", "The original files are kept in \"" + originaux + "\"."));
            }
            else
            {
                SupprimerDossier(dossier);
                dire(Langue.T("Retrait terminé.", "Removed."));
            }
        }
    }
}
