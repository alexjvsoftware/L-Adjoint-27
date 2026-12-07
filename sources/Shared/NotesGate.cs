// Notes affichées seulement quand elles sont celles de la partie chargée (v229).
// Elles sont rattachées au rang du joueur dans la base : d'une partie à une autre, le même rang désigne un autre
// joueur. Le fichier des notes porte donc l'UniqueId de chaque rang, et un échantillon de ces joueurs témoins est
// relu dans le jeu avant tout affichage. L'admission est commune aux deux modules (même processus).
// Aucune dépendance au jeu.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace FMAlexjvScoutMt;

internal static class NotesGate
{
    // [0] : empreinte du fichier de notes admis (null : tout est admis ; vide : rien). [1] : numéro d'état
    private static readonly object[] State = Shared();

    private static object[] Shared()
    {
        const string key = "FM27TrainingAuto.NotesGate";
        var domain = AppDomain.CurrentDomain;
        lock (domain)
        {
            if (domain.GetData(key) is object[] known) return known;
            var created = new object[] { null, 0 };
            domain.SetData(key, created);
            return created;
        }
    }

    public static int Version => (int)State[1];
    public static void Open() => Set(null);
    public static void Close() => Set("");
    public static void OpenFor(string sha) => Set(sha ?? "");

    private static void Set(string admitted)
    {
        if (string.Equals((string)State[0], admitted, StringComparison.Ordinal)) return;
        State[0] = admitted;
        State[1] = (int)State[1] + 1;
    }

    // sha : empreinte du fichier d'où viennent les notes à montrer
    public static bool Allows(string sha)
    {
        var admitted = (string)State[0];
        return admitted == null || (admitted.Length > 0 && string.Equals(admitted, sha, StringComparison.OrdinalIgnoreCase));
    }

    // ── Joueurs témoins ────────────────────────────────────────────────────

    public const int WitnessCount = 40;

    public readonly record struct Witness(int Index, string Uid);

    // Répartis sur tout le fichier des notes. Aucun : fichier sans colonne « uid » (calcul antérieur à la v229)
    public static List<Witness> Witnesses(IReadOnlyList<string> lines, int count = WitnessCount)
    {
        var found = new List<Witness>();
        if (lines == null || lines.Count == 0) return found;
        var header = lines[0].Split('\t');
        int column = Array.IndexOf(header, "uid");
        if (header[0] != "index" || column < 1) return found;
        var rows = new List<Witness>();
        for (int i = 1; i < lines.Count; i++)
        {
            var c = lines[i].Split('\t');
            if (column < c.Length && int.TryParse(c[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0
                && ulong.TryParse(c[column], NumberStyles.None, CultureInfo.InvariantCulture, out var uid) && uid != 0)
                rows.Add(new Witness(index, c[column]));
        }
        if (rows.Count <= count) return rows;
        for (int k = 0; k < count; k++) found.Add(rows[(int)((k + 0.5) * rows.Count / count)]);
        return found;
    }

    public enum Verdict { Same, Other, Silent }

    // Même partie : au moins neuf témoins sur dix reconnus (une même carrière les garde tous sur plusieurs mois).
    // Moins de la moitié de réponses sans ce compte : le jeu n'a pas répondu, à redemander
    public static Verdict Judge(int asked, int answered, int matched)
    {
        if (asked > 0 && matched * 10 >= asked * 9) return Verdict.Same;
        return answered * 2 < asked ? Verdict.Silent : Verdict.Other;
    }
}

// Suivi du contrôle : quand relire les témoins, et ce qui est admis entre-temps
internal sealed class NotesWatch
{
    public enum Phase { Off, Waiting, Reading, Same, Other }

    public const int NewGameWaitMs = 1000, SilenceWaitMs = 3000, MaxSilences = 3;

    public Phase State { get; private set; } = Phase.Off;
    public int Round { get; private set; }   // un contrôle par partie et par fichier : numéro du contrôle en cours
    private int _session, _silences;
    private string _sha;
    private long _next;

    // applies : les notes viennent du calcul en jeu. session : identifiant de la partie chargée (0 : pas encore connu).
    // sha : fichier de notes lu (null : aucun). Vrai : lire les témoins maintenant
    public bool Tick(bool applies, int session, string sha, int witnesses, bool canRead, long now)
    {
        if (!applies)
        {
            State = Phase.Off;
            NotesGate.Open();
            return false;
        }
        if (State == Phase.Off || session != _session || sha != _sha)
        {
            _next = session != _session ? now + NewGameWaitMs : now;
            _session = session;
            _sha = sha;
            _silences = 0;
            Round++;
            State = Phase.Waiting;
            NotesGate.Close();
        }
        if (State != Phase.Waiting || session == 0 || sha == null) return false;
        if (witnesses == 0) { State = Phase.Other; return false; }   // notes sans identité : à recalculer
        if (!canRead || now < _next) return false;
        State = Phase.Reading;
        return true;
    }

    public void Result(int asked, int answered, int matched, long now)
    {
        if (State != Phase.Reading) return;
        var verdict = NotesGate.Judge(asked, answered, matched);
        if (verdict == NotesGate.Verdict.Same)
        {
            State = Phase.Same;
            NotesGate.OpenFor(_sha);
        }
        else if (verdict == NotesGate.Verdict.Silent && ++_silences < MaxSilences)
        {
            State = Phase.Waiting;
            _next = now + SilenceWaitMs;
        }
        else State = Phase.Other;
    }

    // Autre partie vue entre deux suivis : tout est fermé et le contrôle repart de zéro, même si la précédente
    // revient avant le suivi suivant
    public void Forget()
    {
        _session = 0;
        State = Phase.Off;
        NotesGate.Close();
    }

    // La lecture n'a pas pu partir
    public void Postpone(long now)
    {
        if (State != Phase.Reading) return;
        State = Phase.Waiting;
        _next = now + SilenceWaitMs;
    }
}
