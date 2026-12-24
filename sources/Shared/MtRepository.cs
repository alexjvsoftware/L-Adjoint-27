// Source unique des valeurs MT operationnelles pour FMDataDisplay et Mission 1.
//
// Deux plans de validite INDEPENDANTS :
//   - ValuesValid : le TSV a ete lu et contient au moins une valeur. La colonne MT
//     reste visible meme si les metadata sont absentes ou perimees.
//   - ColorValid  : les metadata respectent le contrat ET leur tsvSha256 correspond
//     exactement au TSV charge. Sinon : MT visible, aucune couleur, diagnostic explicite.
//
// Aucun percentile n'est recalcule ici : les seuils viennent uniquement des metadata.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace FMAlexjvScoutMt;

internal sealed class MtRepository
{
    // Valeurs sur 100 ; décimales quand le fichier porte na10 / pot10 (calcul en jeu)
    private readonly Dictionary<int, double> _byIndex;
    private readonly Dictionary<int, double> _mmaxByIndex;
    private readonly Dictionary<int, int> _rgByIndex;
    private readonly HashSet<int> _goalkeepers;   // v251 : colonne « gardien » du fichier ; null si absente
    private readonly double[] _sortedMt;   // reference percentile MONDE = joueurs de champ uniquement
    private readonly double[] _sortedGkMt; // reference percentile SPECIFIQUE aux gardiens (MMAX vide)

    public bool ValuesValid { get; }
    public bool ColorValid { get; }
    public string Diagnostic { get; }
    public int PlayerCount { get; }
    public MtMetadata Metadata { get; }
    public string LoadedTsvSha256 { get; }
    // Pris par un autre programme ou illisible : l'appelant garde le dépôt qu'il avait et relit ensuite
    public bool Unreadable => Diagnostic == "MT_TSV_UNREADABLE";

    private MtRepository(bool valuesValid, bool colorValid, string diagnostic, int playerCount,
        MtMetadata metadata, string tsvSha256, Dictionary<int, double> byIndex,
        Dictionary<int, double> mmaxByIndex = null, Dictionary<int, int> rgByIndex = null, HashSet<int> goalkeepers = null)
    {
        ValuesValid = valuesValid;
        ColorValid = colorValid;
        Diagnostic = diagnostic;
        PlayerCount = playerCount;
        Metadata = metadata;
        LoadedTsvSha256 = tsvSha256;
        _byIndex = byIndex ?? new Dictionary<int, double>();
        _mmaxByIndex = mmaxByIndex ?? new Dictionary<int, double>();
        _rgByIndex = rgByIndex ?? new Dictionary<int, int>();
        _goalkeepers = goalkeepers;
        // Une seule distribution de reference : celle des MT du monde.
        // Un gardien est identifie sans ambiguite par l'absence de MMAX (fail-closed historique).
        // CORRECTION : les deux distributions sont DISJOINTES. Le percentile "monde" des joueurs
        // de champ ne doit PAS inclure les gardiens (leur echelle est recalibree et plafonnee) :
        // sinon toute hausse GK modifiait le GEN de tous les joueurs de champ.
        var field = new List<double>();
        var gk = new List<double>();
        foreach (var kv in _byIndex)
        {
            if (IsGoalkeeper(kv.Key)) gk.Add(kv.Value);
            else field.Add(kv.Value);
        }
        _sortedMt = field.ToArray();
        if (_sortedMt.Length > 0) Array.Sort(_sortedMt);
        _sortedGkMt = gk.ToArray();
        if (_sortedGkMt.Length > 0) Array.Sort(_sortedGkMt);
    }

    public static MtRepository Empty { get; } =
        new MtRepository(false, false, "MT_TSV_MISSING", 0, null, "", null);

    public static MtRepository Load(string tsvPath, string metaPath)
    {
        Dictionary<int, double> byIndex = null;
        var mmaxByIndex = new Dictionary<int, double>();
        var rgByIndex = new Dictionary<int, int>();
        HashSet<int> goalkeepers = null;
        int count = 0;
        string tsvSha = "";

        if (string.IsNullOrEmpty(tsvPath) || !File.Exists(tsvPath))
            return new MtRepository(false, false, "MT_TSV_MISSING", 0, null, "", null);

        try
        {
            byIndex = new Dictionary<int, double>();
            // Une seule lecture : les valeurs et l'empreinte viennent du même contenu, même si le fichier est remplacé
            var content = Lecture.Octets(tsvPath);
            using var reader = new StreamReader(new MemoryStream(content), System.Text.Encoding.UTF8, true);
            bool headerSeen = false;
            int noteCol = 1, mmaxCol = -1, rgCol = -1, naCol = -1, potCol = -1, gkCol = -1;
            for (var raw = reader.ReadLine(); raw != null; raw = reader.ReadLine())
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var parts = raw.Split('\t');
                if (parts.Length < 2) continue;
                if (!headerSeen && !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    headerSeen = true;
                    // En-tete : on repere les colonnes par nom (ancien format 2 colonnes -> repli).
                    for (int c = 0; c < parts.Length; c++)
                    {
                        var name = parts[c].Trim();
                        if (string.Equals(name, "note", StringComparison.OrdinalIgnoreCase)) noteCol = c;
                        else if (string.Equals(name, "mmax_p90", StringComparison.OrdinalIgnoreCase)) mmaxCol = c;
                        else if (string.Equals(name, "rg", StringComparison.OrdinalIgnoreCase)) rgCol = c;
                        else if (string.Equals(name, MtContract.NaTenths, StringComparison.OrdinalIgnoreCase)) naCol = c;
                        else if (string.Equals(name, MtContract.PotTenths, StringComparison.OrdinalIgnoreCase)) potCol = c;
                        else if (string.Equals(name, MtContract.Goalkeeper, StringComparison.OrdinalIgnoreCase)) gkCol = c;
                    }
                    continue;
                }
                headerSeen = true;
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) continue;
                if (index < 0) continue;
                if (noteCol >= parts.Length || !int.TryParse(parts[noteCol], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mt)) continue;
                byIndex[index] = Fine(parts, naCol, mt);
                // Cellule vide = valeur absente (gardiens pour MMAX) : fail-closed, jamais 0.
                if (mmaxCol >= 0 && mmaxCol < parts.Length &&
                    int.TryParse(parts[mmaxCol], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mmax))
                    mmaxByIndex[index] = Fine(parts, potCol, mmax);
                if (rgCol >= 0 && rgCol < parts.Length &&
                    int.TryParse(parts[rgCol], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rg))
                    rgByIndex[index] = rg;
                if (gkCol >= 0)
                {
                    goalkeepers ??= new HashSet<int>();
                    if (gkCol < parts.Length && parts[gkCol].Trim() == "1") goalkeepers.Add(index);
                }
                count++;
            }
            tsvSha = Sha256(content);
        }
        catch (Exception e) when (Lecture.Absent(e))
        {
            return new MtRepository(false, false, "MT_TSV_MISSING", 0, null, "", null);
        }
        catch
        {
            return new MtRepository(false, false, "MT_TSV_UNREADABLE", 0, null, "", null);
        }

        if (count == 0)
            return new MtRepository(false, false, "MT_TSV_EMPTY", 0, null, tsvSha, byIndex, mmaxByIndex, rgByIndex, goalkeepers);

        MtMetadata metadata = null;
        string metaDiagnostic = "MT_METADATA_MISSING";
        bool metaParsed = false;
        if (!string.IsNullOrEmpty(metaPath) && File.Exists(metaPath))
        {
            try
            {
                metaParsed = MtContract.TryParseMetadata(string.Join("\n", Lecture.Lignes(metaPath)), out metadata, out metaDiagnostic);
            }
            catch
            {
                metadata = null;
                metaParsed = false;
                metaDiagnostic = "MT_METADATA_UNREADABLE";
            }
        }

        if (!metaParsed || metadata == null || !metadata.IsValid)
            return new MtRepository(true, false, string.IsNullOrEmpty(metaDiagnostic) ? "MT_METADATA_INVALID" : metaDiagnostic,
                count, metadata, tsvSha, byIndex, mmaxByIndex, rgByIndex, goalkeepers);

        if (!string.Equals(metadata.TsvSha256, tsvSha, StringComparison.OrdinalIgnoreCase))
            return new MtRepository(true, false, "MT_METADATA_TSV_SHA_MISMATCH", count, metadata, tsvSha, byIndex, mmaxByIndex, rgByIndex, goalkeepers);

        if (metadata.PlayerCount != count)
            return new MtRepository(true, false, "MT_METADATA_PLAYER_COUNT_MISMATCH", count, metadata, tsvSha, byIndex, mmaxByIndex, rgByIndex, goalkeepers);

        return new MtRepository(true, true, "", count, metadata, tsvSha, byIndex, mmaxByIndex, rgByIndex, goalkeepers);
    }

    // Valeur non arrondie (dixièmes de NA) si la colonne existe et porte un nombre, sinon la note entière
    private static double Fine(string[] parts, int column, int whole) =>
        column >= 0 && column < parts.Length
        && int.TryParse(parts[column], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tenths)
            ? MtContract.FromTenths(tenths) : whole;

    // Une valeur n'est rendue que si ce fichier de notes est admis pour la partie chargée (NotesGate)
    public bool TryGetMt(int personIndex, out double mt)
    {
        if (ValuesValid && NotesGate.Allows(LoadedTsvSha256) && _byIndex.TryGetValue(personIndex, out mt)) return true;
        mt = 0;
        return false;
    }

    public double? GetMt(int personIndex)
        => TryGetMt(personIndex, out var mt) ? mt : (double?)null;

    // Valeurs optionnelles : absente = cellule vide du TSV (MMAX gardien), jamais 0.
    public bool TryGetMmax(int personIndex, out double mmax)
    {
        if (ValuesValid && NotesGate.Allows(LoadedTsvSha256) && _mmaxByIndex.TryGetValue(personIndex, out mmax)) return true;
        mmax = 0;
        return false;
    }

    public bool TryGetRg(int personIndex, out int rg)
    {
        if (ValuesValid && NotesGate.Allows(LoadedTsvSha256) && _rgByIndex.TryGetValue(personIndex, out rg)) return true;
        rg = 0;
        return false;
    }

    // Percentile d'une valeur dans la distribution MT MONDE = joueurs de champ (hors gardiens).
    // Lecture O(log n) sur un tableau trie une seule fois au chargement ; aucun hook, aucun I/O.
    public double PercentileInWorld(double value)
    {
        if (_sortedMt.Length == 0) return double.NaN;
        int lo = 0, hi = _sortedMt.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (_sortedMt[mid] < value) lo = mid + 1; else hi = mid;
        }
        return 100d * lo / _sortedMt.Length;
    }

    // v251 : la colonne « gardien » quand le fichier la porte (les gardiens de 22 ans et plus ont un POT) ; sinon MMAX vide
    public bool IsGoalkeeper(int personIndex)
        => _byIndex.ContainsKey(personIndex)
           && (_goalkeepers != null ? _goalkeepers.Contains(personIndex) : !_mmaxByIndex.ContainsKey(personIndex));

    // Percentile DANS LA POPULATION DES GARDIENS (pas dans le monde).
    public double PercentileInGoalkeepers(double value)
    {
        if (_sortedGkMt.Length == 0) return double.NaN;
        int lo = 0, hi = _sortedGkMt.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (_sortedGkMt[mid] < value) lo = mid + 1; else hi = mid;
        }
        return 100d * lo / _sortedGkMt.Length;
    }

    // Percentile adapte a la surface : gardien -> gardiens, champ -> monde.
    public double PercentileFor(int personIndex, double value)
        => IsGoalkeeper(personIndex) ? PercentileInGoalkeepers(value) : PercentileInWorld(value);

    public bool TryGetColor(int personIndex, MtSurface surface, out string color, out string diagnostic)
    {
        color = null;
        if (!ValuesValid)
        {
            diagnostic = Diagnostic;
            return false;
        }
        if (!TryGetMt(personIndex, out var mt))
        {
            diagnostic = "MT_VALUE_MISSING";
            return false;
        }
        if (!ColorValid)
        {
            diagnostic = Diagnostic;
            return false;
        }
        return MtContract.TryResolveColor((int)Math.Round(mt), Metadata, surface, out color, out diagnostic);
    }

    public static string ComputeSha256(string path) => Sha256(Lecture.Octets(path));
    public static string ComputeSha256(byte[] content) => Sha256(content);

    private static string Sha256(byte[] content)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(content);
        var sb = new System.Text.StringBuilder(hash.Length * 2);
        foreach (var b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        return sb.ToString();
    }
}
