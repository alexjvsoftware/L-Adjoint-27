// Vacances par touches (v244, éteintes par défaut : vacances_touches=1 dans fm27explorer_colonne.txt).
// Principe : écrire la durée comme le fait l'interface (élément de la liste + type de retour) EN PRÉVENANT le jeu
// (SetFlags.UpdateHandler), vérifier que le texte de retour du jeu est devenu celui de la durée choisie, puis envoyer
// l'événement de départ (22). Texte différent : rien n'est envoyé. Deux appuis pour partir, un message à l'écran à
// chaque réponse. Départ avec les choix de la fenêtre de réglages (offres refusées par défaut), jamais de
// candidature à un poste. Aucun crochet.
// v245d : l'écran des vacances du jeu n'est lié qu'à l'appui d'un raccourci, et délié dès que plus rien n'est en
// cours (refus, départ constaté, abandon, second appui non venu). Jusqu'à la v245c il restait lié toute la partie.
// Ne jamais crocheter OpenChannel, UpdateChannelData, SetData ni CloseChannel : plantage au lancement (v239g).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FM.GamePlugin;
using Il2CppInterop.Runtime.InteropTypes;
using SI.Bindable;
using SI.Bindable.Reference.Core;
using SI.Core;
using SI.Interop;
using UnityEngine;

namespace FM27Explorer;

internal static class Vacances
{
    private const string Racine = "game.GameCurrentManager.";
    private const string Ecran = Racine + "GoOnHoliday";
    private const uint Depart = 22u;

    private static Bindings _b;
    private static Bindings.Key _ecran, _type, _choix, _liste, _retour, _offres, _candidatures, _enVacances, _peut,
                                _listeSeule, _tactique, _selection;
    private static readonly List<(Bindings.Key Cle, Bindings.ValueChangedCallback Rappel)> Lies = new();
    private static readonly List<string> Releve = new();

    private static bool _pret, _panne, _ouvert;
    private static long _pretA, _dernierMs = -1_000_000, _echeance, _attendueA, _demandeA;
    private static int _etape;                 // 0 libre, 1 écrit (prévenir), 2 écrit (forcer), 3 départ envoyé
    private static int _option, _attendue = -1, _demande = -1;   // _demande : raccourci tapé, en attente des valeurs
    private static string _element;
    private static int _offresVoulues = 2;                        // lus dans les réglages au moment du départ
    private static bool _listeVoulue, _tactiqueVoulue, _selectionVoulue;
    private static TypedValue _choisi;

    internal static bool Voulu => ColonneSettings.Value("vacances_touches", ColonneSettings.Value("vacances_essai", "0")) == "1";

    internal static void Tick()
    {
        Annonce.Tick();
        if (!Voulu || _panne) return;
        long now = Environment.TickCount64;
        try
        {
            if (!_pret) { Preparer(now); return; }
            if (_etape != 0 && now >= _echeance) Avancer(now);
            LireRaccourcis();
            int option = RaccourciTape();
            if (option >= 0 && _demande < 0)
            {
                if (!_ouvert) Ouvrir();
                _demande = option;
                _demandeA = now;
            }
            if (_demande >= 0 && (Pretes() || now - _demandeA >= VacancesRegles.AttenteLiaisonMs))
            {
                option = _demande;
                _demande = -1;
                Demander(now, option);
            }
            if (_ouvert && VacancesRegles.Refermer(_etape, _demande >= 0, _attendue, now - _attendueA))
            {
                if (_attendue >= 0) { _attendue = -1; Noter("second appui non venu."); }
                Fermer();
            }
        }
        catch (Exception e)
        {
            if (!_pret) _panne = true;   // sous-système introuvable : inutile de recommencer à chaque image
            _etape = 0;
            _attendue = -1;
            _demande = -1;
            Noter("erreur : " + e.GetType().Name + " " + e.Message);
            if (_pret) Dire("Vacances : erreur, rien n'a été envoyé.", "Holidays: error, nothing was sent.");
            if (_ouvert) Fermer();
            Ecrire();
        }
    }

    private static string T(string fr, string en) => FMAlexjvScoutMt.NoteModes.EnglishLabels ? en : fr;

    private static void Dire(string fr, string en) => Annonce.Dire(T(fr, en));

    private static void Refuser(string fr, string en)
    {
        _attendue = -1;
        Noter("refusé : " + fr + ".");
        Dire("Vacances : " + fr + ".", "Holidays: " + en + ".");
        Ecrire();
    }

    // Raccourcis choisis (fenêtre de réglages ou fichier) ; relus quand une des lignes change, et notés au relevé
    private static readonly string[] _brut = new string[3], _choisis = new string[3];

    private static void LireRaccourcis()
    {
        bool change = false;
        for (int i = 0; i < VacancesTouches.Raccourcis.Length; i++)
        {
            var r = VacancesTouches.Raccourcis[i];
            var brut = ColonneSettings.Value(r.Cle, "");
            if (_choisis[i] != null && brut == _brut[i]) continue;
            _brut[i] = brut;
            _choisis[i] = VacancesTouches.Normaliser(brut, r.Defaut);
            change = true;
        }
        if (!change) return;
        Noter("touches : prochain match = " + _choisis[0] + " ; un mois = " + _choisis[1] + " ; une semaine = " + _choisis[2] + ".");
        Ecrire();
    }

    // La durée demandée à cette image, -1 sans raccourci tapé
    private static int RaccourciTape()
    {
        for (int i = 0; i < _choisis.Length; i++)
        {
            if (!VacancesTouches.Separer(_choisis[i], out var modificateur, out var touche) || !Appuyee(touche)) continue;
            if (VacancesTouches.Memes(modificateur,
                    FM27Explorer.Keys.Held(KeyCode.LeftControl, KeyCode.LeftControl, k => k.leftCtrlKey),
                    FM27Explorer.Keys.Held(KeyCode.RightControl, KeyCode.RightControl, k => k.rightCtrlKey),
                    FM27Explorer.Keys.Held(KeyCode.LeftShift, KeyCode.RightShift, k => k.shiftKey),
                    FM27Explorer.Keys.Held(KeyCode.LeftAlt, KeyCode.LeftAlt, k => k.leftAltKey),
                    FM27Explorer.Keys.Held(KeyCode.RightAlt, KeyCode.AltGr, k => k.rightAltKey)))
                return VacancesTouches.Raccourcis[i].Option;
        }
        return -1;
    }

    private static bool Appuyee(string touche)
    {
        switch (touche)
        {
            case "F12": return FM27Explorer.Keys.Pressed(KeyCode.F12, k => k.f12Key);
            case "F1": return FM27Explorer.Keys.Pressed(KeyCode.F1, k => k.f1Key);
            case "F2": return FM27Explorer.Keys.Pressed(KeyCode.F2, k => k.f2Key);
            case "F3": return FM27Explorer.Keys.Pressed(KeyCode.F3, k => k.f3Key);
            case "F5": return FM27Explorer.Keys.Pressed(KeyCode.F5, k => k.f5Key);
            case "F6": return FM27Explorer.Keys.Pressed(KeyCode.F6, k => k.f6Key);
            case "F7": return FM27Explorer.Keys.Pressed(KeyCode.F7, k => k.f7Key);
            case "F8": return FM27Explorer.Keys.Pressed(KeyCode.F8, k => k.f8Key);
            case "B": return FM27Explorer.Keys.Pressed(KeyCode.B, k => k.bKey);
            case "C": return FM27Explorer.Keys.Pressed(KeyCode.C, k => k.cKey);
            case "D": return FM27Explorer.Keys.Pressed(KeyCode.D, k => k.dKey);
            case "E": return FM27Explorer.Keys.Pressed(KeyCode.E, k => k.eKey);
            case "F": return FM27Explorer.Keys.Pressed(KeyCode.F, k => k.fKey);
            case "G": return FM27Explorer.Keys.Pressed(KeyCode.G, k => k.gKey);
            case "H": return FM27Explorer.Keys.Pressed(KeyCode.H, k => k.hKey);
            case "I": return FM27Explorer.Keys.Pressed(KeyCode.I, k => k.iKey);
            case "J": return FM27Explorer.Keys.Pressed(KeyCode.J, k => k.jKey);
            case "K": return FM27Explorer.Keys.Pressed(KeyCode.K, k => k.kKey);
            case "L": return FM27Explorer.Keys.Pressed(KeyCode.L, k => k.lKey);
            case "N": return FM27Explorer.Keys.Pressed(KeyCode.N, k => k.nKey);
            case "O": return FM27Explorer.Keys.Pressed(KeyCode.O, k => k.oKey);
            case "P": return FM27Explorer.Keys.Pressed(KeyCode.P, k => k.pKey);
            case "R": return FM27Explorer.Keys.Pressed(KeyCode.R, k => k.rKey);
            case "S": return FM27Explorer.Keys.Pressed(KeyCode.S, k => k.sKey);
            case "T": return FM27Explorer.Keys.Pressed(KeyCode.T, k => k.tKey);
            case "U": return FM27Explorer.Keys.Pressed(KeyCode.U, k => k.uKey);
            case "V": return FM27Explorer.Keys.Pressed(KeyCode.V, k => k.vKey);
            case "X": return FM27Explorer.Keys.Pressed(KeyCode.X, k => k.xKey);
            default: return false;
        }
    }

    private static void Preparer(long now)
    {
        if (!GameDate.Date.HasValue) { _pretA = 0; return; }
        if (_pretA == 0) { _pretA = now + 15000; return; }
        if (now < _pretA) return;
        if (!GameSubsystems.TryGet<BindingSubsystem>(out var subsystem) || subsystem == null) return;
        _b = subsystem;
        _pret = true;
        Noter("prêt (écran des vacances lié seulement à l'appui d'un raccourci).");
        Ecrire();
    }

    // Lie ce que l'écran des vacances du jeu expose ; délié par Fermer
    private static void Ouvrir()
    {
        _ouvert = true;
        _ecran = Lier(Ecran);
        _type = Lier(Ecran + ".ReturnDateType");
        _choix = Lier(Ecran + ".ReturnDateDropdownSelectedOption");
        _liste = Lier(Ecran + ".ReturnDateDropdown");
        _retour = Lier(Ecran + ".ReturnDateString");
        _offres = Lier(Ecran + ".TransferOffersType");
        _candidatures = Lier(Ecran + ".ApplyForJobs");
        _listeSeule = Lier(Ecran + ".OnlySellTransferListedPlayers");
        _tactique = Lier(Ecran + ".UseCurrentTactics");
        _selection = Lier(Ecran + ".UseTeamSelection");
        _enVacances = Lier(Racine + "IsOnHoliday");
        _peut = Lier(Racine + "CanGoOnHoliday");
        Noter("écran des vacances lié (" + Lies.Count + " liaisons).");
    }

    private static Bindings.Key Lier(string chemin)
    {
        var span = Il2CppSystem.MemoryExtensions.AsSpan(chemin);
        Bindings.ValueChangedCallback rien = (Action<Bindings.Key, TypedValue>)((k, v) => { });
        var cle = _b.Bind(ref span, (Il2CppSystem.Object)(object)_b, rien);
        Lies.Add((cle, rien));
        return cle;
    }

    // Délie tout ce qu'Ouvrir a lié (comme Portees pour les programmes d'entraînement)
    private static void Fermer()
    {
        int n = Lies.Count, ratees = 0;
        foreach (var (cle, rappel) in Lies)
        {
            try { var k = cle; _b.Unbind(ref k, rappel); }
            catch { ratees++; }
        }
        Lies.Clear();
        _ouvert = false;
        _ecran = _type = _choix = _liste = _retour = _offres = _candidatures = _enVacances = _peut =
            _listeSeule = _tactique = _selection = default;
        Noter("écran des vacances délié (" + n + " liaisons" + (ratees > 0 ? ", " + ratees + " en échec" : "") + ").");
        Ecrire();
    }

    // Les valeurs de l'écran sont arrivées : le jeu dit si le manager est en vacances et donne un texte de retour
    private static bool Pretes() =>
        VacancesRegles.Booleen(Lire(_enVacances)) != null && VacancesRegles.TexteRetour(Lire(_retour)) != null;

    private static string Lire(Bindings.Key cle)
    {
        try { var k = cle; return Phase10Capture.Dump(_b.Get(ref k), 0, 0) ?? "null"; }
        catch (Exception e) { return "<erreur " + e.GetType().Name + ">"; }
    }

    private static void Demander(long now, int option)
    {
        var refus = VacancesRegles.Refus(VacancesRegles.Booleen(Lire(_peut)), VacancesRegles.Booleen(Lire(_enVacances)),
                                         now - _dernierMs, _etape != 0);
        if (refus != null) { Refuser(refus[0], refus[1]); return; }

        var k = _liste;
        var valeur = _b.Get(ref k);
        var liste = valeur == null || valeur.IsNull ? null
            : ((Il2CppObjectBase)valeur.Get())?.TryCast<Il2CppSystem.Collections.Generic.List<TypedValue>>();
        var textes = new List<string>();
        if (liste != null)
            for (int i = 0; i < liste.Count; i++) textes.Add(Phase10Capture.Dump(liste[i], 0, 0));
        int rang = VacancesRegles.Rang(textes, option);
        if (rang < 0 || VacancesRegles.TexteElement(textes[rang]) == null)
        {
            Refuser("le jeu ne propose pas cette durée en ce moment", "the game does not offer this duration right now");
            return;
        }

        int match = VacancesRegles.Rang(textes, VacancesRegles.ProchainMatch);
        int semaine = VacancesRegles.Rang(textes, VacancesRegles.Semaine);
        var texteMatch = match < 0 ? null : VacancesRegles.TexteElement(textes[match]);
        var dansUneSemaine = semaine < 0 ? null : VacancesRegles.TexteElement(textes[semaine]);
        var aujourdhui = VacancesRegles.MatchAujourdhui(texteMatch, dansUneSemaine, GameDate.Date);
        if (VacancesRegles.MatchRefuse(option, aujourdhui))
        {
            Noter("dates lues : « " + texteMatch + " », « " + dansUneSemaine + " ».");
            if (aujourdhui == true) Refuser("le match est aujourd'hui, jouez-le puis réessayez", "the match is today, play it then try again");
            else Refuser("date du prochain match illisible, partez depuis l'écran des vacances", "next match date unreadable, use the game's holiday screen");
            return;
        }

        var retour = VacancesRegles.TexteElement(textes[rang]);
        _offresVoulues = VacancesTouches.Offres(ColonneSettings.Value(VacancesTouches.CleOffres, ""));
        _listeVoulue = ColonneSettings.Flag(VacancesTouches.CleListe);
        _tactiqueVoulue = ColonneSettings.Flag(VacancesTouches.CleTactique);
        _selectionVoulue = ColonneSettings.Flag(VacancesTouches.CleSelection);
        if (!VacancesRegles.Confirme(option, _attendue, now - _attendueA))
        {
            _attendue = option;
            _attendueA = now;
            Noter("premier appui : " + VacancesRegles.Nom(option) + " (« " + retour + " »), en attente du second.");
            var resume = VacancesRegles.Resume(_offresVoulues, _listeVoulue, _tactiqueVoulue, _selectionVoulue,
                                               FMAlexjvScoutMt.NoteModes.EnglishLabels);
            Annonce.Dire(T("Vacances : " + retour + ". Appuyez encore pour partir (" + resume + ").",
                           "Holidays: " + retour + ". Press again to leave (" + resume + ")."),
                         VacancesRegles.ConfirmationMs);
            Ecrire();
            return;
        }

        _attendue = -1;
        _dernierMs = now;
        _option = option;
        _element = textes[rang];
        _choisi = TypedValue.CreateCopyFrom(liste[rang]);
        Noter("demande : " + VacancesRegles.Nom(option) + " ; avant : retour " + Lire(_retour) +
              ", " + Etat());
        Regler((Bindings.SetFlags)1);   // UpdateHandler : prévenir le jeu
        _etape = 1;
        _echeance = now + 1500;
        Ecrire();
    }

    private static void Regler(Bindings.SetFlags drapeaux)
    {
        var choix = _choix;
        var type = _type;
        _b.Set(ref choix, TypedValue.CreateCopyFrom(_choisi), drapeaux);
        _b.Set(ref type, TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(_option)), drapeaux);
        // Les autres choix : écrits seulement si l'écran du jeu dit autre chose
        if (Lire(_offres) != VacancesRegles.Nombre(_offresVoulues))
        {
            var offres = _offres;
            _b.Set(ref offres, TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>(_offresVoulues)), drapeaux);
        }
        Cocher(_candidatures, false, drapeaux);
        if (_offresVoulues != 2) Cocher(_listeSeule, _listeVoulue, drapeaux);
        Cocher(_tactique, _tactiqueVoulue, drapeaux);
        Cocher(_selection, _selectionVoulue, drapeaux);
    }

    private static void Cocher(Bindings.Key cle, bool voulu, Bindings.SetFlags drapeaux)
    {
        var lu = VacancesRegles.Booleen(Lire(cle));
        if (lu == null || lu == voulu) return;
        var k = cle;
        _b.Set(ref k, TypedValue.Create<bool>(voulu), drapeaux);
    }

    private static string Etat() =>
        "offres " + Lire(_offres) + ", listés seuls " + Lire(_listeSeule) + ", candidatures " + Lire(_candidatures) +
        ", tactique actuelle " + Lire(_tactique) + ", sélection " + Lire(_selection);

    private static void Avancer(long now)
    {
        if (_etape == 3) { Constater(); _etape = 0; Ecrire(); return; }
        var retour = Lire(_retour);
        bool duree = VacancesRegles.DureePrise(retour, _element);
        bool surs = VacancesRegles.ReglagesSurs(_offresVoulues, _listeVoulue, Lire(_offres), Lire(_listeSeule), Lire(_candidatures));
        if (!duree || !surs)
        {
            if (_etape == 1)
            {
                Noter("pas encore pris (retour " + retour + ", " + Etat() + ") : second réglage, en forçant.");
                Regler((Bindings.SetFlags)3);   // UpdateHandler + ForceUpdateValue
                _etape = 2;
                _echeance = now + 1500;
            }
            else
            {
                _etape = 0;
                Noter("ABANDON : réglage non pris (retour " + retour + ", " + Etat() + "). Aucun départ envoyé.");
                Dire("Vacances : le jeu n'a pas pris les réglages, rien n'a été envoyé.",
                     "Holidays: the game did not take the settings, nothing was sent.");
            }
            Ecrire();
            return;
        }
        // Tactique et sélection ne coûtent aucun joueur : non prises, on part quand même et le relevé le dit
        Noter("durée prise par le jeu (retour " + retour + ", réglage " + (_etape == 1 ? "simple" : "forcé") + ") ; " + Etat() + ".");
        Envoyer(now);
        Ecrire();
    }

    private static void Envoyer(long now)
    {
        _etape = 0;
        InteropReference reference = null;
        if (GameSubsystems.TryGet<GameInteropSubsystem>(out var interop) && interop != null)
        {
            var k = _ecran;
            var valeur = _b.Get(ref k);
            reference = valeur == null || valeur.IsNull ? null : ((Il2CppObjectBase)valeur.Get())?.TryCast<InteropReference>();
        }
        if (reference == null)
        {
            Noter("ABANDON : canal ou référence des vacances introuvable. Aucun départ envoyé.");
            Dire("Vacances : impossible pour l'instant, partez depuis l'écran des vacances du jeu.",
                 "Holidays: not possible right now, use the game's holiday screen.");
            return;
        }
        Noter("envoi du départ.");
        ((InteropSubsystem)interop).Tick();   // envoie les valeurs en attente avant l'événement, comme le fait le jeu
        interop.SendEvent(Depart, reference, null);
        _etape = 3;
        _echeance = now + 4000;
    }

    private static void Constater()
    {
        bool parti = VacancesRegles.Booleen(Lire(_enVacances)) == true;
        var retour = VacancesRegles.TexteRetour(Lire(_retour));
        Noter((parti ? "RÉUSSI : le manager est en vacances." : "ÉCHEC : le manager n'est pas parti.") +
              " Durée demandée : " + VacancesRegles.Nom(_option) + " ; retour annoncé : " + retour);
        if (parti) Dire("Vacances : départ fait. " + retour, "Holidays: gone. " + retour);
        else
        {
            _dernierMs = -1_000_000;   // réessayer tout de suite est permis
            Dire("Vacances : le manager n'est pas parti. Réessayez.", "Holidays: the manager did not leave. Try again.");
        }
    }

    private static void Noter(string texte)
    {
        var ligne = (GameDate.Date.HasValue ? GameDate.Date.Value.ToString("yyyy-MM-dd") : "?") + " " + texte;
        if (Releve.Count >= 500) Releve.RemoveAt(0);
        Releve.Add(ligne);
        Plugin.L.LogMessage("VACANCES : " + texte);
    }

    private static void Ecrire() =>
        Journal.WriteAllText(Path.Combine(BepInEx.Paths.ConfigPath, "VACANCES.txt"),
                             string.Join("\n", Releve) + "\n", Encoding.UTF8);
}
