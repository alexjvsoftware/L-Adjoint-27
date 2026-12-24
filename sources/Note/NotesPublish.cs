// Mise à jour des colonnes à partir des notes calculées en jeu (réglage calcul_jeu=2).
// Même format que le fichier produit hors jeu : fm27_notes.tsv + fm27_notes.meta.json.
// Sauvegarde les fichiers d'origine avant le tout premier remplacement, garde ensuite la version précédente.
// Aucune dépendance au jeu.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FMAlexjvScoutMt;

namespace FM27Note;

internal static class NotesPublish
{
    public const string BackupFolder = "notes_avant_calcul_jeu";
    private const string Notes = "fm27_notes.tsv", Meta = "fm27_notes.meta.json", Staff = "fm27_staff.tsv";
    private const string Columns = "fm27explorer_colonne.txt";
    private const int MinimumPlayers = 1000;

    // Na10 et Pot10 : NA et POT en dixièmes (141 = 14,1), tirés des valeurs non arrondies.
    // Uid : UniqueId du joueur à ce rang, relu dans le jeu avant tout affichage (NotesGate)
    // Cond (v240) : condition en % du joueur de l'effectif ; colonne « cond » écrite seulement si au moins une ligne en porte une
    // Gk (v251) : gardien ; colonne « gardien » écrite seulement si au moins une ligne le dit. Depuis que les gardiens de
    // 22 ans et plus ont un POT, un MMAX vide ne suffit plus à reconnaître un gardien (voir MtRepository).
    public readonly record struct Line(int Index, int Note, int? Mmax, int Rg, int MtRaw, int? Na10 = null, int? Pot10 = null, string Uid = null, int? Cond = null,
                                       bool? Gk = null);

    // Ceiling et POT (dixièmes) d'un gardien, ou (null, null) sous 22 ans ou si l'âge, la CA ou la PA manque
    public static (int? Mmax, int? Pot10) KeeperValues(double? pot, int note)
    {
        if (pot == null) return (null, null);
        return (Math.Max(note, (int)Math.Round(pot.Value, MidpointRounding.AwayFromZero)),
                (int)Math.Round(pot.Value * 2.0, MidpointRounding.AwayFromZero));
    }

    private static string Variant(bool ultime) => ultime ? "fm27_notes.ultime.tsv" : "fm27_notes.v1.tsv";

    // Raison de garder les anciennes notes, ou null si le résultat est complet. hidden, hiddenMmax : joueurs sans note
    // (ou sans MMAX) parce que le jeu masque leurs attributs ; ils ne rendent pas le résultat incomplet
    public static string Refusal(int players, int rated, int outfield, int withMmax, int hidden = 0, int hiddenMmax = 0)
    {
        if (rated < MinimumPlayers) return $"trop peu de joueurs notés ({rated})";
        int expected = players - hidden;
        if (rated < expected * 0.99) return $"plus de 1 % des joueurs sans MT ({expected - rated} sur {expected})";
        int field = outfield - hiddenMmax;
        if (withMmax < field * 0.99) return $"plus de 1 % des joueurs de champ sans MMAX ({field - withMmax} sur {field})";
        return null;
    }

    // v239a : le jeu ne donne les capacités d'aucun (ou presque aucun) joueur de champ : le POT est alors impossible
    // pour tout le monde, pas seulement pour quelques joueurs. NA, GEN et RG, eux, ne dépendent pas des capacités.
    // Vrai seulement si presque aucun joueur de champ n'a de MMAX ET si la cause quasi unique est la lecture des
    // capacités ; des lectures manquées au hasard gardent le refus (les anciennes notes restent affichées).
    public static bool PotUnavailable(int outfield, int withMmax, int hiddenMmax, IReadOnlyDictionary<string, int> mmaxSkipped)
    {
        int field = outfield - hiddenMmax;
        if (field < MinimumPlayers || withMmax > field * 0.01) return false;
        int Count(string why) => mmaxSkipped != null && mmaxSkipped.TryGetValue(why, out var n) ? n : 0;
        return Count(GameValue.CaUnreadable) + Count(GameValue.PaUnreadable) >= (field - withMmax) * 0.95;
    }

    // Refus de publication, ou null. potMissing : publication permise sans POT (voir PotUnavailable).
    public static string Refusal(int players, int rated, int outfield, int withMmax, int hidden, int hiddenMmax,
                                 IReadOnlyDictionary<string, int> mmaxSkipped, out bool potMissing)
    {
        potMissing = false;
        // La règle du MT s'applique toujours ; celle du MMAX est mise de côté pour juger du reste
        var withoutPot = Refusal(players, rated, outfield, outfield, hidden, hiddenMmax);
        if (withoutPot != null) return withoutPot;
        var full = Refusal(players, rated, outfield, withMmax, hidden, hiddenMmax);
        if (full == null) return null;
        if (!PotUnavailable(outfield, withMmax, hiddenMmax, mmaxSkipped)) return full;
        potMissing = true;
        return null;
    }

    // Joueurs écartés à cause du masquage : attribut inconnu ; attribut vide seulement si la lecture montre par
    // ailleurs des fourchettes (sans masquage, un vide reste une lecture manquée)
    public static int HiddenPlayers(IReadOnlyDictionary<string, int> skipped, bool ranges)
    {
        int Count(string why) => skipped.TryGetValue(why, out var n) ? n : 0;
        int hidden = Count(GameValue.HiddenAttribute);
        return ranges || hidden > 0 ? hidden + Count(GameValue.EmptyAttribute) : 0;
    }

    public static byte[] BuildTsv(IEnumerable<Line> lines)
    {
        var all = lines as IReadOnlyCollection<Line> ?? lines.ToList();
        bool cond = all.Any(l => l.Cond.HasValue), gk = all.Any(l => l.Gk.HasValue);
        var text = new StringBuilder("index\tnote\tmmax_p90\trg\tmt_raw\tna10\tpot10\tuid" + (cond ? "\tcond" : "") + (gk ? "\t" + MtContract.Goalkeeper : "") + "\n");
        foreach (var l in all.OrderBy(l => l.Index))
            text.Append(l.Index.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Note.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Mmax?.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Rg.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.MtRaw.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Na10?.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Pot10?.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(l.Uid).Append(cond ? "\t" + l.Cond?.ToString(CultureInfo.InvariantCulture) : "")
                .Append(gk ? (l.Gk == true ? "\t1" : "\t0") : "").Append('\n');
        return new UTF8Encoding(false).GetBytes(text.ToString());
    }

    // Seuils des couleurs : centiles de toutes les notes, au rang le plus proche, comme le fichier d'origine
    // keep : seuils d'un calcul précédent à garder tels quels (lecture partielle de l'effectif, v240)
    public static string BuildMeta(byte[] tsv, IReadOnlyList<Line> lines, bool ultime, DateTime utc, MtMetadata keep = null)
    {
        var p = keep != null && keep.IsValid ? new[] { keep.P99, keep.P95, keep.P80, keep.P50, keep.P20 }
                                             : MtContract.ComputePercentiles(lines.Select(l => l.Note).ToArray());
        return MtContract.SerializeMetadata(new MtMetadata
        {
            Schema = MtMetadata.CurrentSchema,
            TsvSha256 = Convert.ToHexString(SHA256.HashData(tsv)).ToLowerInvariant(),
            PlayerCount = lines.Count,
            P99 = p[0], P95 = p[1], P80 = p[2], P50 = p[3], P20 = p[4],
            TiePolicy = MtMetadata.CurrentTiePolicy,
            GeneratedAtUtc = utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            ModelVersion = ultime ? "MT_ULTIME_HG22_PURITY_CAIOGRACO" : "MT_V1_HG22V12_PURITY",
        });
    }

    // Remplacement d'un fichier qu'un autre programme tient peut-être un court instant : quelques essais.
    // Appelé hors du fil du jeu.
    private const int Attempts = 20, PauseMs = 50;

    private static void Replace(string from, string to)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { File.Move(from, to, true); return; }
            catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && attempt < Attempts)
            {
                System.Threading.Thread.Sleep(PauseMs);
            }
        }
    }

    // Copie unique des fichiers d'origine, faite avant tout remplacement. Vrai si elle vient d'être créée.
    public static bool Backup(string config, bool ultime)
    {
        var folder = Path.Combine(config, BackupFolder);
        if (Directory.Exists(folder)) return false;
        var partial = folder + ".tmp";
        if (Directory.Exists(partial)) Directory.Delete(partial, true);
        Directory.CreateDirectory(partial);
        foreach (var name in new[] { Notes, Meta, Variant(ultime), Staff })
        {
            var source = Path.Combine(config, name);
            if (File.Exists(source)) File.Copy(source, Path.Combine(partial, name));
        }
        Directory.Move(partial, folder);
        return true;
    }

    public static void Publish(string config, IReadOnlyList<Line> lines, bool ultime, DateTime utc, MtMetadata keep = null)
    {
        var tsv = BuildTsv(lines);
        Install(config, tsv, new UTF8Encoding(false).GetBytes(BuildMeta(tsv, lines, ultime, utc, keep)), ultime, utc);
    }

    // Somme du fichier de notes en place et ses seuils : de quoi savoir si c'est bien celui de la dernière lecture complète
    public static MtMetadata ReadMeta(string config)
    {
        try
        {
            var path = Path.Combine(config, Meta);
            if (!File.Exists(path)) return null;
            return MtContract.TryParseMetadata(File.ReadAllText(path).TrimStart('\uFEFF'), out var m, out _) ? m : null;
        }
        catch { return null; }
    }

    // Met en place un fichier de notes et ses métadonnées (calcul neuf, ou notes gardées d'une partie)
    public static void Install(string config, byte[] tsv, byte[] metadata, bool ultime, DateTime utc)
    {
        Backup(config, ultime);
        string notes = Path.Combine(config, Notes), meta = Path.Combine(config, Meta);
        File.WriteAllBytes(notes + ".tmp", tsv);
        File.WriteAllBytes(meta + ".tmp", metadata);
        bool hadMeta = File.Exists(meta);
        if (File.Exists(notes)) File.Copy(notes, notes + ".precedent", true);
        if (hadMeta) File.Copy(meta, meta + ".precedent", true);
        // Les métadonnées d'abord : le jeu recharge les colonnes quand le fichier des notes change
        Replace(meta + ".tmp", meta);
        try { Replace(notes + ".tmp", notes); }
        catch
        {
            if (hadMeta) File.Copy(meta + ".precedent", meta, true);
            throw;
        }
        // Copie du moteur choisi : le configurateur la recopie quand on revient sur ce moteur
        var variant = Path.Combine(config, Variant(ultime));
        File.WriteAllBytes(variant + ".tmp", tsv);
        Replace(variant + ".tmp", variant);
        // La fiche joueur ne se recharge que lorsque les réglages des colonnes changent de date (contenu inchangé)
        var columns = Path.Combine(config, Columns);
        if (File.Exists(columns)) File.SetLastWriteTimeUtc(columns, utc);
    }
}
