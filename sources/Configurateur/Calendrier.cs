// Onglet « Calendrier » (v240, refait en v250) : des phases « de telle date à telle date, cette équipe suit tel programme », par carrière.
// Le fichier (fm27_calendrier.txt) est partagé avec le module (Shared/CalendrierPhases.cs) qui l'applique ; ici on
// l'édite. Les lignes que le module refuserait sont montrées avec leur raison et gardées telles quelles tant qu'on ne les supprime pas.
// Page : la saison en frise, le calendrier de l'équipe choisie, l'éditeur de la phase (vérifiée pendant la saisie), la liste.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using FM27Explorer;
using static FM27Reglages.Langue;

namespace FM27Reglages;

internal sealed class Calendrier
{
    private sealed class Choix
    {
        internal readonly string Code, Libelle;
        internal Choix(string code, string libelle) { Code = code; Libelle = libelle; }
        public override string ToString() => Libelle;
    }

    private readonly Func<string, string> _libelleProgramme;
    private readonly Action<string, bool> _dire;
    private readonly List<CalendarPhase> _phases = new List<CalendarPhase>();
    private readonly List<string[]> _refusees = new List<string[]>();   // { ligne brute, raison }
    private string _charge = "";           // texte du fichier tel que normalisé au chargement
    private string _carriere = "";         // carrière vue par le module (fm27_carriere.txt)

    private readonly ListePhases _liste = new ListePhases { Width = Echelle.E(640), Height = Echelle.E(140) };
    private readonly ComboBox _carriereChoix = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(300) };
    private readonly ChoixEquipe _equipes = new ChoixEquipe();
    private readonly ComboBox _programme = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(250) };
    private readonly ComboBox _style = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(220) };
    private readonly ChampDate _debut = new ChampDate();
    private readonly ChampDate _fin = new ChampDate();
    private readonly TexteTheme _collision = new TexteTheme { AutoSize = true, MaximumSize = Echelle.Taille(640, 0), Tag = "avert", Margin = Echelle.Marge(0, 6, 3, 2) };
    private readonly TexteTheme _resume = new TexteTheme { AutoSize = true, Font = Theme.Police(12.5f, true), Tag = "titre", Margin = Echelle.Marge(0, 0, 0, 0) };
    private readonly TexteTheme _detail = new TexteTheme { AutoSize = true, Font = Theme.Police(9f), Tag = "note", Margin = Echelle.Marge(0, 2, 0, 10) };
    private readonly TexteTheme _verdict = new TexteTheme { AutoSize = true, Font = Theme.Police(9f, true), Tag = "discret", MaximumSize = Echelle.Taille(640, 0), Margin = Echelle.Marge(0, 8, 0, 2) };
    private readonly BoutonTheme _ajouter = new BoutonTheme { Text = T("Ajouter la phase", "Add the phase"), AutoSize = true, Principal = true };
    private readonly BoutonTheme _enregistrer = new BoutonTheme { Text = T("Enregistrer les changements", "Save the changes"), AutoSize = true, Principal = true };
    private readonly BoutonTheme _supprimer = new BoutonTheme { Text = T("Supprimer la phase", "Remove the phase"), AutoSize = true };
    private readonly BoutonTheme _nouvelle = new BoutonTheme { Text = T("Nouvelle phase", "New phase"), AutoSize = true };
    private readonly BoutonTheme _dateJeuBouton = new BoutonTheme { Text = T("Aller à la date du jeu", "Go to the game date"), AutoSize = true, Margin = new Padding(0) };
    private TexteTheme _titreEdition;
    private TexteTheme _titreListe;
    private DateTime? _dateJeu;   // date du jeu au dernier calcul (fm27_notes_etat.txt), comme l'onglet État

    // Début de la prépa chaînée de l'équipe 1 si elle est activée (donné par la fenêtre) ; null sinon
    internal Func<DateTime?> PrepaDebut = () => null;
    private readonly VueCalendrier _vue = new VueCalendrier();
    private readonly FriseSaison _frise = new FriseSaison();
    private bool _maj;   // champs remplis par le calendrier ou la liste : ne pas le redessiner en retour
    private object _selection;   // phase (ou ligne refusée) ouverte dans l'éditeur ; null : nouvelle phase
    private bool _liste_maj;     // sélection de la liste posée ici : pas de retour
    private bool _peutAjouter, _peutEnregistrer;

    internal Calendrier(Func<string, string> libelleProgramme, Action<string, bool> dire)
    {
        _libelleProgramme = libelleProgramme;
        _dire = dire;
        Cal.Libelle = libelleProgramme;
        _liste.Columns.Add(T("Équipe", "Team"), Echelle.E(120));
        _liste.Columns.Add(T("Programme", "Schedule"), Echelle.E(220));
        _liste.Columns.Add(T("Du", "From"), Echelle.E(92));
        _liste.Columns.Add(T("Au", "To"), Echelle.E(92));
        _liste.Columns.Add(T("Durée", "Length"), Echelle.E(92));
        _liste.Columns.Add(T("Carrière", "Career"), Echelle.E(140));
        _liste.Columns.Add(T("État", "Status"), Echelle.E(120));
        _equipes.Change += () => { ProgrammesDeLEquipe(); _vue.Equipe = _frise.Equipe = _equipes.Code; Collision(); Juger(); };
        _style.Items.Add(new Choix("", T("Celui de l'onglet Entraînement", "The Training tab's one")));
        _style.Items.Add(new Choix("efficacite", T("Progression maximale", "Maximum progress")));
        _style.Items.Add(new Choix("fulldev", T("Progression + victoire", "Progress + winning")));
        _style.SelectedIndex = 0;
        _programme.SelectedIndexChanged += (s, e) => { StyleUtile(); Juger(); };
        _style.SelectedIndexChanged += (s, e) => Juger();
        ProgrammesDeLEquipe();
        _liste.SelectedIndexChanged += (s, e) =>
        {
            if (_liste_maj) return;
            var tag = _liste.SelectedItems.Count == 0 ? null : _liste.SelectedItems[0].Tag;
            if (tag == null && _selection != null && !_liste.Focused) return;   // liste reconstruite : la sélection reste
            _selection = tag;
            Montrer(); ModeAffiche(); Juger();
        };
        Func<IEnumerable<CalendarPhase>> visibles = () =>
        {
            var choisie = (_carriereChoix.SelectedItem as Choix)?.Code ?? CalendarPhases.AllCareers;
            return _phases.Where(p => choisie == CalendarPhases.AllCareers || p.Career == CalendarPhases.AllCareers || p.Career == choisie).ToList();
        };
        _vue.Phases(visibles);
        _frise.Phases(visibles);
        _vue.PrepaDebut = _frise.PrepaDebut = () => PrepaDebut();
        _frise.Fenetre = _vue.Mois;
        _vue.Selection += () =>
        {
            _maj = true;
            _debut.Valeur = _vue.Debut; _fin.Valeur = _vue.Fin;
            _maj = false;
            Collision();
            Juger();
        };
        _vue.MoisChange += () => _frise.Fenetre = _vue.Mois;
        _vue.PhaseCliquee += Choisir;
        _frise.PhaseCliquee += Choisir;
        _frise.SaisonChange += n => _vue.MoisSuivant(12 * n);
        _frise.JourChoisi += (equipe, jour) => { _equipes.Code = equipe; _vue.AllerA(jour); };
        _dateJeuBouton.Click += (s, e) => { _vue.AujourdHui(); _vue.Focus(); };
        EventHandler dates = (s, e) =>
        {
            if (!_maj && _debut.Valeur is DateTime d && _fin.Valeur is DateTime f) _vue.Definir(d, f);
            Collision();
            Juger();
        };
        _debut.TextChanged += dates; _fin.TextChanged += dates;
        _carriereChoix.SelectedIndexChanged += (s, e) => { _vue.Invalidate(); _frise.Invalidate(); Juger(); };
        _ajouter.Click += (s, e) => Ajouter();
        _enregistrer.Click += (s, e) => Remplacer();
        _supprimer.Click += (s, e) => Supprimer();
        _nouvelle.Click += (s, e) => Nouvelle();
        Cal.Etirer(_frise); Cal.Etirer(_vue); Cal.Etirer(_liste);
        ModeAffiche();
        Juger();
    }

    private static string LibelleEquipe(string t) =>
        t == "1" ? T("Équipe 1", "First team") : t == "2" ? T("Équipe 2 (B / réserve)", "Second team (B / reserve)") : T("Jeunes", "Youth");

    private string LibelleCarriere(string c) =>
        c == CalendarPhases.AllCareers ? T("Toutes les carrières", "All careers") : c == _carriere ? T("Carrière en cours (", "Current career (") + c + ")" : T("Autre carrière (", "Other career (") + c + ")";

    private string CarriereCourte(string c) =>
        c == CalendarPhases.AllCareers ? T("Toutes", "All") : c == _carriere ? T("Actuelle", "Current") : T("Autre (", "Other (") + c + ")";

    private void ProgrammesDeLEquipe()
    {
        var avant = (_programme.SelectedItem as Choix)?.Code;
        _programme.Items.Clear();
        foreach (var m in CalendarPhases.ModesFor(_equipes.Code)) _programme.Items.Add(new Choix(m, _libelleProgramme(m)));
        _programme.SelectedIndex = Math.Max(0, Enumerable.Range(0, _programme.Items.Count).FirstOrDefault(i => ((Choix)_programme.Items[i]).Code == avant));
    }

    // Le style (Dev Meta / Belle fiche) ne vaut que pour les semaines de match
    private void StyleUtile()
    {
        bool matches = (_programme.SelectedItem as Choix)?.Code == "matches";
        _style.Enabled = matches;
        if (!matches) _style.SelectedIndex = 0;
    }

    private static string LibelleStyle(string s) => s == "fulldev" ? T("Progression + victoire", "Progress + winning") : s == "efficacite" ? T("Progression maximale", "Maximum progress") : "";   // v253b : efficacite = Belle fiche, fulldev = DEV

    // Phases de l'équipe 1 (celles du fichier et celle des champs) qui recouvrent la prépa chaînée : la phase l'emporte sur ces semaines
    private void Collision()
    {
        var debut = PrepaDebut();
        var texte = new List<string>();
        if (debut.HasValue)
        {
            var fin = CalendarPhases.FirstMonday(debut.Value).AddDays(7 * 6 - 1);
            foreach (var p in _phases.Where(x => CalendarPhases.OverlapsPrep(x, debut.Value)))
                texte.Add(T("la phase du ", "the phase of ") + Jour(p.Start) + T(" au ", " to ") + Jour(p.End));
            if (_debut.Valeur is DateTime d && _fin.Valeur is DateTime f && _equipes.Code == "1"
                && CalendarPhases.OverlapsPrep(new CalendarPhase { Team = "1", Start = d, End = f }, debut.Value))
                texte.Add(T("les dates saisies", "the dates entered"));
            _collision.Text = texte.Count == 0 ? "" :
                "⚠  " + T("Attention : ", "Warning: ") + string.Join(", ", texte) + T(" (équipe 1) touche la prépa chaînée du ", " (first team) touches the chained pre-season of ") + Jour(CalendarPhases.FirstMonday(debut.Value)) + T(" au ", " to ") + Jour(fin)
                + T(". Sur ces semaines, c'est la phase qui s'applique, pas la prépa.", ". On those weeks the phase applies, not the pre-season.");
        }
        else _collision.Text = "";
        _collision.Visible = _collision.Text.Length > 0;
    }

    // La prépa chaînée a changé dans l'onglet Entraînement
    internal void Rafraichir()
    {
        Collision();
        _vue.Invalidate();
        _frise.Invalidate();
    }

    internal static string Jour(DateTime d) => d.ToString(ChampDate.Format, System.Globalization.CultureInfo.InvariantCulture);

    private void CarrieresProposees(string aGarder = null)
    {
        _carriereChoix.Items.Clear();
        var codes = new List<string> { CalendarPhases.AllCareers };
        if (_carriere.Length > 0) codes.Add(_carriere);
        codes.AddRange(_phases.Select(p => p.Career).Concat(aGarder == null ? new string[0] : new[] { aGarder }));
        foreach (var c in codes.Distinct()) _carriereChoix.Items.Add(new Choix(c, LibelleCarriere(c)));
        Selectionner(_carriereChoix, aGarder ?? (_carriere.Length > 0 ? _carriere : CalendarPhases.AllCareers));
    }

    private static void Selectionner(ComboBox c, string code)
    {
        for (int i = 0; i < c.Items.Count; i++) if (((Choix)c.Items[i]).Code == code) { c.SelectedIndex = i; return; }
        if (c.Items.Count > 0) c.SelectedIndex = 0;
    }

    private static string Code(ComboBox c, string defaut = "") => (c.SelectedItem as Choix)?.Code ?? defaut;

    // ---- Fichier ---------------------------------------------------------------------------------

    internal void Charger(string config)
    {
        _phases.Clear(); _refusees.Clear(); _carriere = "";
        var carriere = Path.Combine(config, CalendarPhases.CareerFileName);
        try
        {
            if (File.Exists(carriere))
                foreach (var l in File.ReadAllLines(carriere, Encoding.UTF8))
                    if (l.StartsWith("carriere=", StringComparison.Ordinal)) _carriere = l.Substring(9).Trim();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        var chemin = Path.Combine(config, CalendarPhases.FileName);
        try
        {
            if (File.Exists(chemin))
            {
                var fichier = CalendarPhases.Parse(File.ReadAllLines(chemin, Encoding.UTF8));
                _phases.AddRange(fichier.Phases);
                _refusees.AddRange(fichier.RefusedLines);
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _dire(T("Calendrier illisible : ", "Calendar unreadable: ") + e.Message, true); }
        _charge = Texte();
        _dateJeu = null;
        try
        {
            var etat = Path.Combine(config, "fm27_notes_etat.txt");
            if (File.Exists(etat))
                foreach (var l in File.ReadAllLines(etat, Encoding.UTF8))
                    if (l.StartsWith("date_jeu=", StringComparison.Ordinal) && CalendarPhases.TryDate(l.Substring(9), out var d)) _dateJeu = d;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        _vue.DateJeu = _frise.DateJeu = _dateJeu;
        CarrieresProposees();
        Afficher();
        // Champs vides : la semaine du jeu est proposée (début = date du jeu, fin = le dimanche de cette semaine), à modifier si besoin
        if (_dateJeu.HasValue && _debut.Valeur == null && _fin.Valeur == null)
        {
            var d0 = _dateJeu.Value.Date;
            if (d0.DayOfWeek == DayOfWeek.Sunday) d0 = d0.AddDays(1);   // v241e : un dimanche ouvre la semaine suivante (une phase d'un seul dimanche serait refusée)
            _maj = true; _debut.Valeur = d0; _fin.Valeur = d0.AddDays((7 - (int)d0.DayOfWeek) % 7); _maj = false;
            _vue.Definir(_debut.Valeur, _fin.Valeur);
        }
        else if (_dateJeu.HasValue) _vue.AllerA(_dateJeu.Value);
        Collision();
        Juger();
    }

    // Contenu du fichier tel que la fenêtre l'écrirait ; "" si rien (pas de fichier à écrire)
    internal string Texte()
    {
        if (_phases.Count == 0 && _refusees.Count == 0) return "";
        var t = new StringBuilder();
        t.Append("# Calendrier des programmes (L'Adjoint 27). Une phase par ligne :\r\n");
        t.Append("# phase=carrière|équipe|début|fin|programme[|style]   (dates AAAA-MM-JJ, fin comprise ; carrière * = toutes ; style efficacite ou fulldev, programme matches seulement)\r\n");
        foreach (var p in _phases.OrderBy(x => x.Team).ThenBy(x => x.Start).ThenBy(x => x.Career, StringComparer.Ordinal))
            t.Append(CalendarPhases.Format(p)).Append("\r\n");
        foreach (var r in _refusees) t.Append("# refusée : ").Append(r[1]).Append("\r\n").Append(r[0]).Append("\r\n");
        return t.ToString();
    }

    internal bool Modifie => Texte() != _charge;

    // Pour les essais de la fenêtre : remplit les champs comme le ferait la personne, puis « Ajouter »
    internal int Lignes => _liste.Items.Count;
    internal void Essai(string carriere, string equipe, string programme, string debut, string fin, string style = "")
    {
        CarrieresProposees(carriere);
        _equipes.Code = equipe; ProgrammesDeLEquipe(); Selectionner(_programme, programme);
        Selectionner(_style, style);
        _debut.Iso = debut; _fin.Iso = fin;
        Ajouter();
    }
    internal void EffacerCarriere() => Effacer(false);
    internal void EffacerTout() => Effacer(true);
    internal string TexteCollision => _collision.Text;
    internal ComboBox ChoixStyle => _style;
    internal void SupprimerLigne(int i) => Retirer(_liste.Items[i].Tag);
    internal void ChoisirLigne(int i) => Ouvrir(_liste.Items[i].Tag);
    internal string TexteLigne(int i, int colonne) => _liste.Items[i].SubItems[colonne].Text;
    internal void Enregistrer() => Remplacer();
    internal VueCalendrier Vue => _vue;
    internal FriseSaison Frise => _frise;
    internal ChampDate ChampDebut => _debut;
    internal ChampDate ChampFin => _fin;
    internal string Verdict => _verdict.Text;
    internal bool PeutAjouter => _peutAjouter;
    internal bool PeutEnregistrer => _peutEnregistrer;
    internal string Equipe => _equipes.Code;
    internal string Resume => _resume.Text + "\n" + _detail.Text;

    // Écrit le fichier ; vrai si quelque chose a été écrit
    internal bool Ecrire(string config)
    {
        if (!Modifie) return false;
        var chemin = Path.Combine(config, CalendarPhases.FileName);
        var texte = Texte();
        if (texte.Length == 0) { if (File.Exists(chemin)) File.Delete(chemin); }
        else Disque.Remplacer(chemin, new UTF8Encoding(false).GetBytes(texte));
        return true;
    }

    // ---- Affichage et édition --------------------------------------------------------------------

    private string Etat(CalendarPhase p, out string genre)
    {
        genre = "discret";
        if (!_dateJeu.HasValue) return "";
        var lundi = CalendarPhases.FirstMonday(p.Start);
        var dimanche = CalendarPhases.LastMonday(p.End).AddDays(6);
        if (_dateJeu.Value < lundi) { genre = "venir"; return T("À venir", "Upcoming"); }
        if (_dateJeu.Value > dimanche) { genre = "passee"; return T("Passée", "Past"); }
        genre = "cours"; return T("En cours", "Running");
    }

    private void Afficher(object garder = null)
    {
        _liste.BeginUpdate();
        _liste.Items.Clear();
        foreach (var p in _phases.OrderBy(x => x.Team).ThenBy(x => x.Start))
        {
            int n = Cal.Semaines(p.Start, p.End);
            var item = new ListViewItem(new[] { LibelleEquipe(p.Team), _libelleProgramme(p.Mode) + (string.IsNullOrEmpty(p.Style) ? "" : " · " + LibelleStyle(p.Style)),
                                                Jour(p.Start), Jour(p.End), n + T(" sem.", " wk"), CarriereCourte(p.Career), Etat(p, out var genre) }) { Tag = p };
            item.SubItems[6].Tag = genre;
            item.SubItems[5].Tag = "discret";
            _liste.Items.Add(item);
        }
        foreach (var r in _refusees)
        {
            var item = new ListViewItem(new[] { T("Refusée", "Refused"), r[0].Length > 48 ? r[0].Substring(0, 48) + "…" : r[0], "", "", "", "", r[1] }) { Tag = r };
            _liste.Items.Add(item);
        }
        _liste.EndUpdate();
        _selection = garder != null && (_phases.Contains(garder as CalendarPhase) || _refusees.Contains(garder as string[])) ? garder : null;
        Surligner();
        int lignes = Math.Max(3, Math.Min(10, _liste.Items.Count));
        _liste.Height = ListePhases.HauteurLigne * (lignes + 1) + Echelle.E(6);
        _liste.Ajuster();
        if (_titreListe != null)
            _titreListe.Text = T("Phases posées", "Phases set") + (_liste.Items.Count == 0 ? "" : "  ·  " + _liste.Items.Count);
        _vue.Invalidate();
        _frise.Invalidate();
        Collision();
        ModeAffiche();
        Juger();
    }

    private object Selection => _selection;

    // La ligne de la liste suit ce qui est ouvert dans l'éditeur
    private void Surligner()
    {
        _liste_maj = true;
        foreach (ListViewItem item in _liste.Items)
        {
            bool oui = _selection != null && ReferenceEquals(item.Tag, _selection);
            if (item.Selected != oui) item.Selected = oui;
            if (oui && _liste.IsHandleCreated) item.EnsureVisible();
        }
        _liste_maj = false;
        _liste.Invalidate();
    }

    // Ouvre une phase (ou une ligne refusée) dans l'éditeur
    private void Ouvrir(object tag)
    {
        _selection = tag;
        Surligner();
        Montrer();
        ModeAffiche();
        Juger();
    }

    // Une phase cliquée dans la frise ou le calendrier
    private void Choisir(CalendarPhase p) => Ouvrir(p);

    private void Montrer()
    {
        if (!(Selection is CalendarPhase p)) return;
        CarrieresProposees(p.Career);
        _equipes.Code = p.Team;
        ProgrammesDeLEquipe();
        Selectionner(_programme, p.Mode);
        Selectionner(_style, p.Style ?? "");
        _maj = true;
        _debut.Valeur = p.Start;
        _fin.Valeur = p.End;
        _maj = false;
        _vue.Definir(p.Start, p.End);
    }

    // Nouvelle phase : rien de choisi, éditeur vide
    internal void Nouvelle()
    {
        _selection = null;
        Surligner();
        _maj = true; _debut.Valeur = null; _fin.Valeur = null; _maj = false;
        _vue.Definir(null, null);
        ModeAffiche();
        Juger();
        _vue.Focus();
    }

    // Boutons et titre selon ce qui est choisi : rien (nouvelle phase), une phase, une ligne refusée
    private void ModeAffiche()
    {
        var s = Selection;
        bool phase = s is CalendarPhase, refusee = s is string[];
        if (_titreEdition != null)
            _titreEdition.Text = phase ? T("Modifier la phase", "Edit the phase") : refusee ? T("Ligne refusée", "Refused line") : T("Nouvelle phase", "New phase");
        _ajouter.Visible = !phase && !refusee;
        _enregistrer.Visible = phase;
        _supprimer.Visible = phase || refusee;
        _supprimer.Text = refusee ? T("Supprimer la ligne", "Remove the line") : T("Supprimer la phase", "Remove the phase");
        _nouvelle.Visible = phase || refusee;
        _vue.Choisie = _frise.Choisie = s as CalendarPhase;
    }

    // La phase décrite par les champs, sans message ; null si les dates manquent
    private CalendarPhase Lue()
    {
        if (!(_debut.Valeur is DateTime debut) || !(_fin.Valeur is DateTime fin)) return null;
        var mode = Code(_programme, "matches");
        return new CalendarPhase
        {
            Career = Code(_carriereChoix, CalendarPhases.AllCareers), Team = _equipes.Code,
            Mode = mode, Start = debut, End = fin, Style = mode == "matches" ? Code(_style) : "",
        };
    }

    private static bool Pareilles(CalendarPhase a, CalendarPhase b) =>
        a.Career == b.Career && a.Team == b.Team && a.Mode == b.Mode && (a.Style ?? "") == (b.Style ?? "") && a.Start.Date == b.Start.Date && a.End.Date == b.End.Date;

    private void Dit(string texte, string genre)
    {
        _verdict.Text = texte;
        _verdict.Tag = genre;
        _verdict.ForeColor = genre == "erreur" ? Theme.Erreur : genre == "reussite" ? Theme.Reussite : Theme.Discret;
        _verdict.Visible = texte.Length > 0;
    }

    // Résumé des dates et verdict, à chaque changement : on sait avant de cliquer si la phase sera admise
    private void Juger()
    {
        if (_maj) return;
        DateTime? d = _debut.Valeur, f = _fin.Valeur;
        if (_vue.EnAttente && d.HasValue)
        {
            _resume.Text = Cal.Long(d.Value) + "  →  …";
            _detail.Text = T("Cliquez maintenant le dernier jour de la phase (ou Échap pour annuler).", "Now click the phase's last day (or Esc to cancel).");
        }
        else if (d.HasValue && f.HasValue && f >= d)
        {
            int n = Cal.Semaines(d.Value, f.Value);
            _resume.Text = Cal.Long(d.Value) + "  →  " + Cal.Long(f.Value);
            var lundi = CalendarPhases.FirstMonday(d.Value);
            var dimanche = CalendarPhases.LastMonday(f.Value).AddDays(6);
            _detail.Text = n == 0 ? T("Aucune semaine entière de lundi à dimanche entre ces dates.", "No whole Monday-to-Sunday week between these dates.")
                : Cal.NSemaines(n) + (lundi == d.Value && dimanche == f.Value ? ""
                    : T(" · le module applique des semaines entières : ", " · the module applies whole weeks: ") + Cal.Plage(lundi, dimanche, true)
                      + T(" (hachuré dans le calendrier)", " (hatched in the calendar)"));
        }
        else
        {
            _resume.Text = T("Aucune date choisie", "No dates chosen");
            _detail.Text = T("Cliquez le premier puis le dernier jour dans le calendrier (ou glissez de l'un à l'autre), ou tapez les dates ci-dessous.",
                             "Click the first then the last day in the calendar (or drag from one to the other), or type the dates below.");
        }

        var s = Selection;
        bool ok = false, change = false;
        if (s is string[] r)
            Dit(T("Le module refuse cette ligne du fichier : ", "The module refuses this line of the file: ") + r[1] + T(". Supprimez-la, ou corrigez-la dans le fichier.", ". Remove it, or fix it in the file."), "erreur");
        else if (_vue.EnAttente) Dit("", "discret");
        else
        {
            var p = Lue();
            var edition = s as CalendarPhase;
            if (p == null)
                Dit(_debut.Incomplet || _fin.Incomplet ? T("Date incomplète ou impossible : JJ/MM/AAAA, par exemple 06/07/2026.", "Incomplete or impossible date: DD/MM/YYYY, for example 06/07/2026.") : "",
                    _debut.Incomplet || _fin.Incomplet ? "erreur" : "discret");
            else
            {
                var raison = CalendarPhases.Invalid(p, _phases.Where(x => !ReferenceEquals(x, edition)));
                if (raison != null) Dit("✕  " + T("Pas possible : ", "Not possible: ") + raison + ".", "erreur");
                else if (edition == null) { ok = true; Dit("✓  " + T("Prête : « Ajouter la phase », puis « Appliquer » en bas pour l'enregistrer.", "Ready: \"Add the phase\", then \"Apply\" below to save it."), "reussite"); }
                else if (Pareilles(p, edition)) Dit(T("Phase posée. Changez ses dates (dans le calendrier ou ci-dessous) ou son programme, ou supprimez-la.", "Phase set. Change its dates (in the calendar or below) or its schedule, or remove it."), "discret");
                else { ok = change = true; Dit("✓  " + T("Changements prêts : « Enregistrer les changements ».", "Changes ready: \"Save the changes\"."), "reussite"); }
            }
        }
        _peutAjouter = ok && s == null;
        _peutEnregistrer = change;
        _ajouter.Enabled = _peutAjouter;
        _enregistrer.Enabled = _peutEnregistrer;
    }

    // La phase décrite par les champs ; null avec un message si illisible ou refusée
    private CalendarPhase Saisie(CalendarPhase remplace)
    {
        var p = Lue();
        if (p == null)
        {
            _dire(T("Calendrier : dates complètes au format JJ/MM/AAAA (par exemple 01/07/2026).", "Calendar: complete dates as DD/MM/YYYY (for example 01/07/2026)."), true);
            return null;
        }
        var raison = CalendarPhases.Invalid(p, _phases.Where(x => !ReferenceEquals(x, remplace)));
        if (raison != null) { _dire(T("Calendrier : phase refusée : ", "Calendar: phase refused: ") + raison + ".", true); return null; }
        return p;
    }

    private void Ajouter()
    {
        var p = Saisie(null);
        if (p == null) return;
        _phases.Add(p);
        CarrieresProposees(p.Career);
        // L'éditeur se vide pour la phase suivante ; celle-ci est dans la frise, le calendrier et la liste
        _maj = true; _debut.Valeur = null; _fin.Valeur = null; _maj = false;
        _vue.Definir(null, null);
        Afficher();
        _dire(T("Phase ajoutée : « Appliquer » pour l'enregistrer.", "Phase added: \"Apply\" to save it."), false);
    }

    private void Remplacer()
    {
        if (!(Selection is CalendarPhase ancienne)) { _dire(T("Calendrier : choisissez d'abord une phase admise dans la liste.", "Calendar: first choose an accepted phase in the list."), true); return; }
        var p = Saisie(ancienne);
        if (p == null) return;
        _phases[_phases.IndexOf(ancienne)] = p;
        CarrieresProposees(p.Career);
        Afficher(p);
        _dire(T("Phase modifiée : « Appliquer » pour l'enregistrer.", "Phase changed: \"Apply\" to save it."), false);
    }

    private void Supprimer()
    {
        var s = Selection;
        if (s == null) { _dire(T("Calendrier : choisissez d'abord une ligne dans la liste.", "Calendar: first choose a line in the list."), true); return; }
        Retirer(s);
    }

    private void Retirer(object s)
    {
        if (s is CalendarPhase p) _phases.Remove(p); else _refusees.Remove((string[])s);
        Afficher();
        _dire(T("Ligne supprimée : « Appliquer » pour l'enregistrer.", "Line removed: \"Apply\" to save."), false);
    }

    // v241c : tout effacer d'un clic (rien n'est écrit avant « Appliquer »). tout : toutes les lignes, refusées comprises ;
    // sinon les phases de la carrière choisie (toutes les carrières : les phases « toutes carrières »)
    private void Effacer(bool tout)
    {
        var code = Code(_carriereChoix, CalendarPhases.AllCareers);
        int n = tout ? _phases.Count + _refusees.Count : _phases.Count(p => p.Career == code);
        if (n == 0) { _dire(T("Calendrier : rien à effacer.", "Calendar: nothing to clear."), false); return; }
        if (tout) { _phases.Clear(); _refusees.Clear(); }
        else _phases.RemoveAll(p => p.Career == code);
        CarrieresProposees(code);
        Afficher();
        _dire(n + T(" ligne(s) effacée(s) : « Appliquer » pour l'enregistrer.", " line(s) cleared: \"Apply\" to save."), false);
    }

    internal TabPage Page()
    {
        var g = new Grille();
        Control Rangee(params Control[] c)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
            r.Controls.AddRange(c);
            return r;
        }
        TexteTheme Etiquette(string t, int largeur) => new TexteTheme { Text = t, Width = Echelle.E(largeur), Height = Echelle.E(24), TextAlign = ContentAlignment.MiddleLeft, Margin = Echelle.Marge(0, 4, 3, 4) };
        var effacerCarriere = new BoutonTheme { Text = T("Effacer les phases de la carrière choisie", "Clear the chosen career's phases"), AutoSize = true };
        var effacerTout = new BoutonTheme { Text = T("Tout effacer", "Clear everything"), AutoSize = true };
        effacerCarriere.Click += (s, e) => EffacerCarriere();
        effacerTout.Click += (s, e) => EffacerTout();

        g.Titre(T("Programmes par dates", "Schedules by dates"));
        g.Note(T("De telle date à telle date, une équipe suit tel programme, quel que soit le style choisi dans l'onglet Entraînement. Une phase de l'équipe 1 l'emporte sur la prépa chaînée sur ses semaines (un avertissement le signale) ; sans phase, rien ne change. L'entraînement automatique doit être activé, et l'équipe ne doit pas être sur « Désactivé ».\r\n" +
                 "Les dates sont celles du jeu, fin comprise ; une phase s'applique aux semaines de lundi à dimanche qu'elle touche (un début en dimanche ouvre la semaine suivante). Deux phases de la même équipe ne peuvent pas se chevaucher. Chaque phase est liée à une carrière (la vôtre est proposée une fois le jeu lancé avec le module), ou à toutes.",
                 "From one date to another, a team follows a given schedule, whatever style is chosen in the Training tab. A first-team phase takes precedence over the chained pre-season on its weeks (a warning says so); with no phase, nothing changes. Automatic training must be on, and the team must not be set to \"Off\".\r\n" +
                 "Dates are in-game dates, end included; a phase applies to the Monday-to-Sunday weeks it touches (a start on a Sunday opens the following week). Two phases of the same team cannot overlap. Each phase belongs to one career (yours is offered once the game has been started with the module), or to all of them."));

        g.Titre(T("La saison", "The season"));
        g.Large(_frise);

        g.Titre(T("Calendrier", "Calendar"));
        var outils = new BarreOutils(_equipes, _dateJeuBouton);
        Cal.Etirer(outils);
        g.Large(outils);
        g.Large(_vue);
        g.Note(T("Cliquez le premier jour puis le dernier, ou glissez de l'un à l'autre. Les barres sont les phases de l'équipe choisie : cliquez-en une pour la modifier. Hachuré : jours ajoutés pour faire des semaines entières, et prépa chaînée posée d'office.\r\n" +
                 "Au clavier : flèches pour se déplacer, Entrée pour choisir un jour, Page préc. / Page suiv. pour changer de mois, Origine pour revenir à la date du jeu, Échap pour annuler un choix commencé.",
                 "Click the first day then the last, or drag from one to the other. The bars are the chosen team's phases: click one to edit it. Hatched: days added to make whole weeks, and the chained pre-season set automatically.\r\n" +
                 "Keyboard: arrows to move, Enter to pick a day, Page Up / Page Down to change month, Home to go back to the game date, Esc to cancel a started choice."));

        g.Titre(T("Nouvelle phase", "New phase"));
        _titreEdition = g.Carte.Controls.OfType<TexteTheme>().First(t => "titre".Equals(t.Tag));
        g.Large(_resume);
        g.Large(_detail);
        g.Large(Rangee(Etiquette(T("Programme", "Schedule"), 90), _programme, Etiquette(T("   Style", "   Style"), 70), _style));
        g.Large(Rangee(Etiquette(T("Début", "Start"), 90), _debut, Etiquette(T("   Fin (comprise)", "   End (included)"), 120), _fin, Etiquette(T("  JJ/MM/AAAA", "  DD/MM/YYYY"), 110)));
        g.Large(Rangee(Etiquette(T("Carrière", "Career"), 90), _carriereChoix));
        g.Large(_collision);
        g.Large(_verdict);
        g.Large(Rangee(_ajouter, _enregistrer, _supprimer, _nouvelle));
        g.Note(T("L'équipe se choisit au-dessus du calendrier. Le style (Progression maximale ou Progression + victoire) ne vaut que pour « Match » : choisissez-le phase par phase, ou laissez celui de l'onglet Entraînement. Dans les dates, tapez seulement les chiffres : les barres sont déjà là.",
                 "The team is chosen above the calendar. The style (Maximum progress or Progress + winning) only applies to \"Match\": choose it phase by phase, or leave the Training tab's style. In the dates, type digits only: the slashes are already there."));

        g.Titre(T("Phases posées", "Phases set"));
        _titreListe = g.Carte.Controls.OfType<TexteTheme>().First(t => "titre".Equals(t.Tag));
        g.Large(_liste);
        g.Large(Rangee(effacerCarriere, effacerTout));
        Afficher();
        return g.Page(T("Calendrier", "Calendar"));
    }
}
