// v255 : pendant le calcul complet (F9), l'interface d'abord.
//
// Signalé : pendant un calcul complet, le panneau des messages du jeu peut rester vide. Le jeu 27.2.0 garde la liste des
// demandes de données encore sans réponse (GameInteropSubsystem.m_unansweredOpens : clé -> génération). Le calcul y verse
// des milliers de demandes à la fois, l'une après l'autre ; une demande de l'interface arrivée entre deux lots attend
// derrière tout le lot suivant.
//
//   1. Avant d'ouvrir un lot : si l'interface a des demandes en attente, on attend qu'elle soit servie (1 s au plus ;
//      une demande de l'interface restée sans réponse au-delà n'est plus attendue). Réglage calcul_cede_interface=0 : coupé.
//   2. Relevé au journal (lecture seule) : demandes en attente du calcul et de l'interface, demandes du calcul restées en
//      attente après la fermeture d'un lot, et où le lot est accroché (chaîne des propriétés de l'interface).
//
// Rien n'est écrit dans le jeu : la liste est lue, jamais modifiée. Membre absent (autre version du jeu) : tout est coupé.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FM.GamePlugin;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class AttenteJeu
{
    public const double MaxAttente = 1.0, Intervalle = 0.1, RelevePeriode = 30;
    public const int MaxLecture = 20_000, MaxAccroches = 40;

    private static PropertyInfo _membre;
    private static bool _cherche, _coupe;

    // Attente en cours, demandes de l'interface qui ne sont plus attendues
    private static DateTime? _attenteDepuis;
    private static DateTime _derniereLecture = DateTime.MinValue, _dernierReleve = DateTime.MinValue;
    private static bool _derniereDecision;
    private static readonly HashSet<ulong> Ignorees = new();
    private static readonly HashSet<ulong> Lues = new();

    // Compteurs d'un calcul
    private static int _cessions, _expirees, _restesMax, _restesLots, _calculMax, _interfaceMax;
    private static double _attenteTotale;
    private static readonly HashSet<ulong> AccrochesVues = new();

    public static bool Active => ColonneSettings.Value("calcul_cede_interface", "1").Trim() != "0";

    public static void Debut()
    {
        _attenteDepuis = null; _derniereDecision = false; Ignorees.Clear();
        _cessions = _expirees = _restesMax = _restesLots = _calculMax = _interfaceMax = 0;
        _attenteTotale = 0;
        AccrochesVues.Clear();
        _dernierReleve = DateTime.Now;
    }

    // Lecture seule de la liste des demandes sans réponse : (du calcul, de l'interface) ; null si indisponible
    private static (int calcul, int extract, int interfaceCount)? Lire(HashSet<ulong> interfaceKeys)
    {
        if (_coupe || Probe.Subsystem == null) return null;
        try
        {
            if (!_cherche)
            {
                _cherche = true;
                _membre = typeof(GameInteropSubsystem).GetProperty("m_unansweredOpens", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (_membre == null) { _coupe = true; Plugin.L.LogMessage("F9 : liste des demandes du jeu introuvable (autre version) : l'interface n'est pas servie d'abord."); return null; }
            }
            interfaceKeys?.Clear();
            var d = _membre.GetValue(Probe.Subsystem) as Il2CppSystem.Collections.Generic.Dictionary<ulong, uint>;
            if (d == null) return null;
            if (d.Count > MaxLecture) return (d.Count, 0, 0);   // trop long à parcourir à chaque image
            int calcul = 0, extract = 0, ui = 0;
            foreach (var kv in d)
            {
                var k = kv.Key;
                if (Probe.IsOurs(k)) { calcul++; if (Extract.Owns(k)) extract++; }
                else { ui++; interfaceKeys?.Add(k); }
            }
            return (calcul, extract, ui);
        }
        catch (Exception e)
        {
            Counters.Note("AttenteJeu.Lire", e);
            return null;
        }
    }

    // Avant d'ouvrir un lot : true = attendre (l'interface a des demandes en attente)
    public static bool Ceder()
    {
        if (!Active) { _attenteDepuis = null; return false; }
        var now = DateTime.Now;
        if ((now - _derniereLecture).TotalSeconds < Intervalle) return _derniereDecision;
        _derniereLecture = now;
        var r = Lire(Lues);
        if (r == null) { _attenteDepuis = null; return _derniereDecision = false; }
        _interfaceMax = Math.Max(_interfaceMax, r.Value.interfaceCount);
        Ignorees.IntersectWith(Lues);   // une demande ignorée qui a reçu sa réponse sort de la liste
        int nouvelles = Lues.Count(k => !Ignorees.Contains(k));
        if (nouvelles == 0)
        {
            if (_attenteDepuis != null) _attenteTotale += (now - _attenteDepuis.Value).TotalSeconds;
            _attenteDepuis = null;
            return _derniereDecision = false;
        }
        if (_attenteDepuis == null) { _attenteDepuis = now; _cessions++; return _derniereDecision = true; }
        if ((now - _attenteDepuis.Value).TotalSeconds < MaxAttente) return _derniereDecision = true;
        // Toujours sans réponse après 1 s : ces demandes ne sont plus attendues, le calcul reprend
        foreach (var k in Lues) Ignorees.Add(k);
        _attenteTotale += (now - _attenteDepuis.Value).TotalSeconds;
        _attenteDepuis = null;
        _expirees++;
        return _derniereDecision = false;
    }

    // Après la fermeture d'un lot : ses demandes sans réponse sont-elles restées dans la liste du jeu ?
    public static void ApresLot()
    {
        var r = Lire(null);
        if (r == null) return;
        _calculMax = Math.Max(_calculMax, r.Value.calcul);
        if (r.Value.extract > 0) { _restesLots++; _restesMax = Math.Max(_restesMax, r.Value.extract); }
        Releve(false);
    }

    // Où le lot est accroché : une ligne par nouvelle accroche (40 au plus par calcul)
    public static void NoterAccroche(ulong parent, bool permanent)
    {
        if (parent == 0 || AccrochesVues.Count >= MaxAccroches || !AccrochesVues.Add(parent)) return;
        Plugin.L.LogMessage($"F9 diag : lot accroché à 0x{parent:X16}{(permanent ? " (nœud permanent)" : "")} : {Anchor.Chaine(parent)}");
    }

    // Toutes les 30 s pendant le calcul, et à la fin
    public static void Releve(bool fin)
    {
        var now = DateTime.Now;
        if (!fin && (now - _dernierReleve).TotalSeconds < RelevePeriode) return;
        _dernierReleve = now;
        var r = Lire(null);
        string attente = r == null ? "liste du jeu non lue" : $"en attente maintenant : {r.Value.calcul} du calcul, {r.Value.interfaceCount} de l'interface";
        Plugin.L.LogMessage($"F9 diag{(fin ? " (fin)" : "")} : {attente} ; interface servie d'abord {_cessions} fois ({_attenteTotale:F1} s), " +
                            $"{_expirees} attente(s) abandonnée(s) après {MaxAttente:F0} s ; au plus {_interfaceMax} demandes de l'interface en attente ; " +
                            $"après fermeture d'un lot, demandes du calcul restées en attente : {_restesLots} lot(s), au plus {_restesMax} ; " +
                            $"au plus {_calculMax} demandes du calcul en attente hors lot{(Active ? "" : " ; réglage calcul_cede_interface=0 (coupé)")}.");
    }
}
