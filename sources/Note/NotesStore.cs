// Notes gardées par partie (v233). Les notes vérifiées pour la partie chargée sont copiées sous le nom de sa
// carrière ; au retour sur cette partie, la copie est remise à la place d'un nouveau calcul. Une copie remise n'est
// montrée qu'après le contrôle des joueurs témoins (NotesGate), comme un fichier neuf.
// Seuls le fichier des notes et ses métadonnées sont copiés. Aucune dépendance au jeu.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FMAlexjvScoutMt;

namespace FM27Note;

internal static class NotesStore
{
    public const string Folder = "fm27_notes_parties";
    public const int Keep = 12;
    private const string Notes = "fm27_notes.tsv", Meta = "fm27_notes.meta.json", Info = "partie.txt";
    private const string Partial = ".tmp", Old = ".old";

    public sealed record Entry(DateTime Date, string Stamp, string Career, string Signature, string Sha, byte[] Tsv, byte[] Metadata);

    // « 2002068371/630 » -> « 2002068371-630 » ; sans club : « 2002068371-sans » ; null : carrière non reconnue
    public static string Name(string career)
    {
        var parts = (career ?? "").Split('/');
        if (parts.Length != 2 || !Digits(parts[0]) || (parts[1].Length > 0 && !Digits(parts[1]))) return null;
        return parts[0] + "-" + (parts[1].Length > 0 ? parts[1] : "sans");
    }

    private static bool Digits(string text) => text.Length is > 0 and <= 20 && text.All(c => c is >= '0' and <= '9');

    private static string Sha(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    // Notes et métadonnées qui vont ensemble, avec l'identité des joueurs : sans elle, rien ne pourrait être vérifié
    private static bool Complete(byte[] tsv, byte[] meta)
    {
        if (!MtContract.TryParseMetadata(Encoding.UTF8.GetString(meta), out var read, out _)) return false;
        return string.Equals(read.TsvSha256, Sha(tsv), StringComparison.OrdinalIgnoreCase)
               && NotesGate.Witnesses(Lecture.Lignes(tsv)).Count > 0;
    }

    // Copie les notes en place sous le nom de la carrière. sha : empreinte des notes vérifiées ; si le fichier a changé
    // depuis, rien n'est copié. Vrai : une copie vient d'être écrite
    public static bool Save(string config, DateTime date, string stamp, string career, string signature, string sha, DateTime utc)
    {
        var name = Name(career);
        if (name == null || string.IsNullOrEmpty(signature) || string.IsNullOrEmpty(sha)) return false;
        var tsv = Lecture.Octets(Path.Combine(config, Notes));
        var meta = Lecture.Octets(Path.Combine(config, Meta));
        if (!string.Equals(Sha(tsv), sha, StringComparison.OrdinalIgnoreCase) || !Complete(tsv, meta)) return false;
        var root = Path.Combine(config, Folder);
        var target = Path.Combine(root, name);
        var known = Load(config, career);
        if (known != null && known.Sha == Sha(tsv) && known.Date == date.Date && known.Signature == signature)
        {
            File.SetLastWriteTimeUtc(Path.Combine(target, Info), utc);   // partie rejouée : gardée plus longtemps
            return false;
        }
        var partial = target + Partial;
        if (Directory.Exists(partial)) Directory.Delete(partial, true);
        Directory.CreateDirectory(partial);
        File.WriteAllBytes(Path.Combine(partial, Notes), tsv);
        File.WriteAllBytes(Path.Combine(partial, Meta), meta);
        var info = Path.Combine(partial, Info);
        File.WriteAllText(info, $"date_jeu={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}\nextraction={stamp}\n" +
                                $"carriere={career}\ncalcul={signature}\n", new UTF8Encoding(false));
        File.SetLastWriteTimeUtc(info, utc);
        var old = target + Old;
        if (Directory.Exists(old)) Directory.Delete(old, true);
        if (Directory.Exists(target)) Directory.Move(target, old);
        Directory.Move(partial, target);
        if (Directory.Exists(old)) Directory.Delete(old, true);
        Prune(root, target);
        return true;
    }

    // Copie gardée pour cette carrière, ou null : absente, incomplète ou abîmée
    public static Entry Load(string config, string career)
    {
        var name = Name(career);
        if (name == null) return null;
        var folder = Path.Combine(config, Folder, name);
        if (!File.Exists(Path.Combine(folder, Info))) return null;
        var tsv = Lecture.Octets(Path.Combine(folder, Notes));
        var meta = Lecture.Octets(Path.Combine(folder, Meta));
        if (!Complete(tsv, meta)) return null;
        DateTime? date = null;
        string stamp = "", stored = "", signature = "";
        foreach (var line in Lecture.Lignes(Path.Combine(folder, Info)))
        {
            if (line.StartsWith("date_jeu=", StringComparison.Ordinal) && DateTime.TryParseExact(line.Substring(9).Trim(), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var read)) date = read;
            else if (line.StartsWith("extraction=", StringComparison.Ordinal)) stamp = line.Substring(11).Trim();
            else if (line.StartsWith("carriere=", StringComparison.Ordinal)) stored = line.Substring(9).Trim();
            else if (line.StartsWith("calcul=", StringComparison.Ordinal)) signature = line.Substring(7).Trim();
        }
        if (date is not DateTime day || stored != career || signature.Length == 0) return null;
        return new Entry(day, stamp, stored, signature, Sha(tsv), tsv, meta);
    }

    // Remet la copie à la place des notes en cours (les remplacées restent dans « .precedent »)
    public static void Restore(string config, Entry entry, DateTime utc)
    {
        var parts = entry.Signature.Split(';');
        NotesPublish.Install(config, entry.Tsv, entry.Metadata, parts.Length > 1 && parts[1] == "ultime", utc);
    }

    // Au-delà de Keep parties, les plus anciennement gardées sont supprimées ; jamais celle qui vient d'être écrite
    private static void Prune(string root, string written)
    {
        var parties = new DirectoryInfo(root).GetDirectories()
            .Where(d => IsParty(d.Name) && File.Exists(Path.Combine(d.FullName, Info)))
            .Where(d => !string.Equals(d.FullName, Path.GetFullPath(written), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d.FullName, Info)))
            .Skip(Keep - 1).ToList();
        foreach (var d in parties) d.Delete(true);
    }

    private static bool IsParty(string folder)
    {
        var parts = folder.Split('-');
        return parts.Length == 2 && Digits(parts[0]) && (parts[1] == "sans" || Digits(parts[1]));
    }
}
