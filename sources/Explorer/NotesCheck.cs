// Contrôle d'identité des notes (v229) : à chaque partie chargée et à chaque nouveau fichier de notes, les joueurs
// témoins sont relus dans le jeu (UniqueId seul, comme l'essai d'un nœud permanent). Tant qu'ils ne sont pas
// reconnus, aucune note n'est montrée ; s'ils ne le sont pas, le calcul est relancé (NoteAuto). Voir NotesGate.
using System;
using System.Collections.Generic;
using FM.GamePlugin;
using FMAlexjvScoutMt;
using SI.Bindable.Reference.Core;
using SI.Core;
using SI.Interop;
using TypedValue = SI.Core.TypedValue;

namespace FM27Explorer;

internal static class NotesCheck
{
    private const ulong KeyBase = 0x7E30_0000_0000_0000UL;
    public static bool Owns(ulong key) => key >= KeyBase && key < KeyBase + 0x0010_0000_0000_0000UL; // [0x7E30.., 0x7E40..)
    private const int TimeoutMs = 5000, MaxLines = 20;

    private static readonly NotesWatch Watch = new();
    private static string _sha;                                          // fichier des notes lu, null : aucun
    private static List<NotesGate.Witness> _witnesses = new();
    private static readonly Dictionary<ulong, string> Pending = new();   // canal ouvert sans réponse -> UniqueId attendu
    private static readonly List<ulong> Opened = new();
    private static ulong _nextKey = KeyBase;
    private static int _asked, _matched, _lines, _version, _said;
    private static long _started;

    public static bool Reading => Watch.State == NotesWatch.Phase.Reading;

    // Empreinte du fichier des notes lu, null : aucun
    public static string Sha => _sha;

    // Les notes lues sont reconnues comme celles de la partie
    public static bool Verified => Watch.State == NotesWatch.Phase.Same && !Colonne.NotesChangedOnDisk;

    // Les notes lues ne sont pas celles de la partie. Faux tant qu'un fichier plus récent attend d'être lu
    public static bool Mismatch => Watch.State == NotesWatch.Phase.Other && !Colonne.NotesChangedOnDisk;

    // Identifiant de la partie dans les références de joueurs ; 0 : aucun joueur encore vu
    public static int Session
    {
        get
        {
            var template = Probe.PersonTemplate;
            if (template == null) return 0;
            foreach (var (id, value) in template)
                if (id == Probe.KeyGuid && value != 0) return value;
            return -1;
        }
    }

    // Avant la première lecture des notes : rien n'est montré avant le contrôle
    public static void Init()
    {
        if (NoteAuto.AfficheJeu) NotesGate.Close();
        _version = NotesGate.Version;
    }

    public static void Loaded(string sha, List<NotesGate.Witness> witnesses)
    {
        _sha = sha;
        _witnesses = witnesses ?? new List<NotesGate.Witness>();
    }

    // Autre partie vue dans les références : fermé tout de suite, des réponses sont déjà en route
    public static void SessionChanged()
    {
        if (NoteAuto.AfficheJeu) Watch.Forget();
    }

    public static void OnValue(ulong key, TypedValue v)
    {
        if (!Pending.TryGetValue(key, out var expected)) return;
        string got;
        try { got = Extract.Cell(v); } catch { return; }
        if (string.IsNullOrEmpty(got)) return;   // pas de joueur à ce rang : compté sans réponse
        Pending.Remove(key);
        if (got == expected) _matched++;
    }

    public static void Tick()
    {
        long now = Environment.TickCount64;
        int session = Session;
        bool canRead = Probe.Subsystem != null && Anchor.PersonParent != 0 && !Anchor.Testing;
        bool read = Watch.Tick(NoteAuto.AfficheJeu, session, _sha, _witnesses.Count, canRead, now);
        if (!Reading) Close();   // lecture abandonnée (autre partie, autre fichier)
        if (read)
        {
            try { Open(now); }
            catch (Exception e)
            {
                Close();
                Watch.Postpone(now);
                Say("NOTES_PARTIE : lecture des joueurs témoins impossible pour l'instant : " + e.Message, true);
            }
        }
        else if (Reading && (Pending.Count == 0 || now - _started > TimeoutMs))
        {
            int answered = _asked - Pending.Count, matched = _matched;
            Close();
            Watch.Result(_asked, answered, matched, now);
            Report(answered, matched);
        }
        if (_witnesses.Count == 0) Report(0, 0);
        if (NotesGate.Version == _version) return;
        _version = NotesGate.Version;
        // Admises de nouveau : les cellules à l'écran ont été servies vides, elles sont redemandées. Retirées : le
        // nouveau fichier ou la nouvelle partie les redemande déjà ; les couleurs, elles, sont refaites dans les deux cas
        if (Watch.State is NotesWatch.Phase.Same or NotesWatch.Phase.Off) Colonne.AskAgain();
        CellColors.RecolorAll();
    }

    private static void Open(long now)
    {
        uint property = 0;
        foreach (var kv in PropertyIdentifierSet.Instance.m_idToInfo)
            if (kv.Value?.Name == "UniqueId") { property = kv.Key; break; }
        if (property == 0) throw new Exception("propriété UniqueId inconnue");
        _asked = _witnesses.Count;
        _matched = 0;
        _started = now;
        var parent = new SI.Bindable.Bindings.Key(Anchor.PersonParent);
        foreach (var witness in _witnesses)
        {
            var key = _nextKey++;
            Pending[key] = witness.Uid;
            Opened.Add(key);
            var p = new PropertyID { id = property };
            Probe.Subsystem.AddNode(new SI.Bindable.Bindings.Key(key), parent, p);
            Probe.Subsystem.OpenChannel(Probe.MakePersonReference(Probe.PersonDrefBase + witness.Index), p, new SI.Bindable.Bindings.Key(key));
        }
    }

    private static void Close()
    {
        if (Opened.Count == 0) return;
        foreach (var key in Opened)
        {
            try { Probe.Subsystem.CloseChannel(new SI.Bindable.Bindings.Key(key)); } catch { }
            try { Probe.Subsystem.RemoveNode(new SI.Bindable.Bindings.Key(key)); } catch { }
        }
        Opened.Clear();
        Pending.Clear();
    }

    private static void Report(int answered, int matched)
    {
        var state = Watch.State;
        if (state is not (NotesWatch.Phase.Same or NotesWatch.Phase.Other) || _said == Watch.Round) return;
        _said = Watch.Round;   // une ligne par contrôle
        if (state == NotesWatch.Phase.Same)
            Say($"NOTES_PARTIE : notes vérifiées pour cette partie ({matched} joueurs témoins reconnus sur {_asked}).", false);
        else if (state == NotesWatch.Phase.Other)
            Say((_witnesses.Count == 0
                    ? "NOTES_PARTIE : notes masquées, leur fichier ne porte pas l'identité des joueurs (calcul antérieur à cette version)."
                    : $"NOTES_PARTIE : notes masquées, elles ne sont pas celles de cette partie ({matched} joueurs témoins reconnus sur {_asked}, {answered} réponses).") +
                (NoteAuto.KeepsNotes ? " Notes gardées de cette partie recherchées" + (NoteAuto.AutoEnabled ? ", sinon nouveau calcul automatique." : " ; " + NoteAuto.CalcKeyName + " pour les recalculer.")
                    : NoteAuto.AutoEnabled ? " Nouveau calcul automatique." : " " + NoteAuto.CalcKeyName + " pour les recalculer."), true);
    }

    private static void Say(string line, bool warning)
    {
        if (_lines++ >= MaxLines) return;
        if (warning) Plugin.L.LogWarning(line); else Plugin.L.LogMessage(line);
    }
}
