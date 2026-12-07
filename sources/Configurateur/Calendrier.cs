// Onglet « Calendrier » (v240) : des phases « de telle date à telle date, cette équipe suit tel programme », par carrière.
// Le fichier (fm27_calendrier.txt) est partagé avec le module (Shared/CalendrierPhases.cs) qui l'applique ; ici on
// l'édite. Les lignes que le module refuserait sont montrées avec leur raison et gardées telles quelles tant qu'on ne les supprime pas.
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

    private readonly ListView _liste = new ListView
    { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Width = Echelle.E(640), Height = Echelle.E(190) };
    private readonly ComboBox _carriereChoix = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(300) };
    private readonly ComboBox _equipe = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(200) };
    private readonly ComboBox _programme = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(250) };
    private readonly ComboBox _style = new ListeTheme { DropDownStyle = ComboBoxStyle.DropDownList, Width = Echelle.E(250) };
    private readonly ChampDate _debut = new ChampDate();
    private readonly ChampDate _fin = new ChampDate();
    private readonly TexteTheme _collision = new TexteTheme { AutoSize = true, MaximumSize = Echelle.Taille(640, 0), ForeColor = Color.Firebrick, Margin = Echelle.Marge(3, 2, 3, 6) };
    private DateTime? _dateJeu;   // date du jeu au dernier calcul (fm27_notes_etat.txt), comme l'onglet État

    // Début de la prépa chaînée de l'équipe 1 si elle est activée (donné par la fenêtre) ; null sinon
    internal Func<DateTime?> PrepaDebut = () => null;
    private readonly VueCalendrier _vue = new VueCalendrier();
    private bool _maj;   // champs de dates remplis par le calendrier : ne pas le redessiner en retour

    internal Calendrier(Func<string, string> libelleProgramme, Action<string, bool> dire)
    {
        _libelleProgramme = libelleProgramme;
        _dire = dire;
        _liste.Columns.Add(T("Carrière", "Career"), Echelle.E(110));
        _liste.Columns.Add(T("Équipe", "Team"), Echelle.E(80));
        _liste.Columns.Add(T("Début", "Start"), Echelle.E(80));
        _liste.Columns.Add(T("Fin", "End"), Echelle.E(80));
        _liste.Columns.Add(T("Programme", "Schedule"), Echelle.E(130));
        _liste.Columns.Add(T("État", "Status"), Echelle.E(150));
        foreach (var t in CalendarPhases.Teams) _equipe.Items.Add(new Choix(t, LibelleEquipe(t)));
        _equipe.SelectedIndex = 0;
        _equipe.SelectedIndexChanged += (s, e) => { ProgrammesDeLEquipe(); Collision(); };
        _style.Items.Add(new Choix("", T("Style de l'onglet Entraînement", "Style of the Training tab")));
        _style.Items.Add(new Choix("efficacite", "Belle fiche"));
        _style.Items.Add(new Choix("fulldev", "Dev Meta"));
        _style.SelectedIndex = 0;
        _programme.SelectedIndexChanged += (s, e) => StyleUtile();
        ProgrammesDeLEquipe();
        _liste.SelectedIndexChanged += (s, e) => Montrer();
        _vue.Phases(() =>
        {
            var choisie = (_carriereChoix.SelectedItem as Choix)?.Code ?? CalendarPhases.AllCareers;
            return _phases.Where(p => choisie == CalendarPhases.AllCareers || p.Career == CalendarPhases.AllCareers || p.Career == choisie).ToList();
        });
        _vue.Selection += () =>
        {
            _maj = true;
            _debut.Valeur = _vue.Debut; _fin.Valeur = _vue.Fin;
            _maj = false;
            Collision();
        };
        EventHandler dates = (s, e) =>
        {
            if (!_maj && _debut.Valeur is DateTime d && _fin.Valeur is DateTime f) _vue.Definir(d, f);
            Collision();
        };
        _debut.TextChanged += dates; _fin.TextChanged += dates;
        _carriereChoix.SelectedIndexChanged += (s, e) => _vue.Invalidate();
    }

    private static string LibelleEquipe(string t) =>
        t == "1" ? T("Équipe 1", "First team") : t == "2" ? T("Équipe 2 (B / réserve)", "Second team (B / reserve)") : T("Jeunes", "Youth");

    private string LibelleCarriere(string c) =>
        c == CalendarPhases.AllCareers ? T("Toutes les carrières", "All careers") : c == _carriere ? T("Carrière en cours (", "Current career (") + c + ")" : c;

    private void ProgrammesDeLEquipe()
    {
        var avant = (_programme.SelectedItem as Choix)?.Code;
        _programme.Items.Clear();
        foreach (var m in CalendarPhases.ModesFor(((Choix)_equipe.SelectedItem).Code)) _programme.Items.Add(new Choix(m, _libelleProgramme(m)));
        _programme.SelectedIndex = Math.Max(0, Enumerable.Range(0, _programme.Items.Count).FirstOrDefault(i => ((Choix)_programme.Items[i]).Code == avant));
    }

    // Le style (Dev Meta / Belle fiche) ne vaut que pour les semaines de match
    private void StyleUtile()
    {
        bool matches = (_programme.SelectedItem as Choix)?.Code == "matches";
        _style.Enabled = matches;
        if (!matches) _style.SelectedIndex = 0;
    }

    private static string LibelleStyle(string s) => s == "fulldev" ? "Dev Meta" : s == "efficacite" ? "Belle fiche" : "";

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
            if (_debut.Valeur is DateTime d && _fin.Valeur is DateTime f && ((Choix)_equipe.SelectedItem).Code == "1"
                && CalendarPhases.OverlapsPrep(new CalendarPhase { Team = "1", Start = d, End = f }, debut.Value))
                texte.Add(T("les dates saisies ci-dessous", "the dates entered below"));
            _collision.Text = texte.Count == 0 ? "" :
                T("Attention : ", "Warning: ") + string.Join(", ", texte) + T(" (équipe 1) touche la prépa chaînée du ", " (first team) touches the chained pre-season of ") + Jour(CalendarPhases.FirstMonday(debut.Value)) + T(" au ", " to ") + Jour(fin)
                + T(". Sur ces semaines, c'est la phase qui s'applique, pas la prépa.", ". On those weeks the phase applies, not the pre-season.");
        }
        else _collision.Text = "";
        _collision.Visible = _collision.Text.Length > 0;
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
        _vue.DateJeu = _dateJeu;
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
        Selectionner(_equipe, equipe); ProgrammesDeLEquipe(); Selectionner(_programme, programme);
        Selectionner(_style, style);
        _debut.Iso = debut; _fin.Iso = fin;
        Ajouter();
    }
    internal void EffacerCarriere() => Effacer(false);
    internal void EffacerTout() => Effacer(true);
    internal string TexteCollision => _collision.Text;
    internal ComboBox ChoixStyle => _style;
    internal void SupprimerLigne(int i) => Retirer(_liste.Items[i].Tag);
    internal VueCalendrier Vue => _vue;
    internal ChampDate ChampDebut => _debut;
    internal ChampDate ChampFin => _fin;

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

    private void Afficher(object garder = null)
    {
        _liste.BeginUpdate();
        _liste.Items.Clear();
        foreach (var p in _phases.OrderBy(x => x.Team).ThenBy(x => x.Start))
        {
            var item = new ListViewItem(new[] { LibelleCarriere(p.Career), LibelleEquipe(p.Team), Jour(p.Start), Jour(p.End),
                                                _libelleProgramme(p.Mode) + (string.IsNullOrEmpty(p.Style) ? "" : " · " + LibelleStyle(p.Style)), T("admise", "accepted") }) { Tag = p };
            _liste.Items.Add(item);
            if (ReferenceEquals(garder, p)) item.Selected = true;
        }
        foreach (var r in _refusees)
        {
            var item = new ListViewItem(new[] { "", "", "", "", r[0].Length > 40 ? r[0].Substring(0, 40) + "…" : r[0], T("REFUSÉE : ", "REFUSED: ") + r[1] }) { Tag = r, ForeColor = Color.Firebrick };
            _liste.Items.Add(item);
            if (ReferenceEquals(garder, r)) item.Selected = true;
        }
        _liste.EndUpdate();
        _vue.Invalidate();
        Collision();
    }

    private object Selection => _liste.SelectedItems.Count == 0 ? null : _liste.SelectedItems[0].Tag;

    private void Montrer()
    {
        if (!(Selection is CalendarPhase p)) return;
        CarrieresProposees(p.Career);
        Selectionner(_equipe, p.Team);
        ProgrammesDeLEquipe();
        Selectionner(_programme, p.Mode);
        Selectionner(_style, p.Style ?? "");
        _maj = true;
        _debut.Valeur = p.Start;
        _fin.Valeur = p.End;
        _maj = false;
        _vue.Definir(p.Start, p.End);
    }

    // La phase décrite par les champs ; null avec un message si illisible ou refusée
    private CalendarPhase Saisie(CalendarPhase remplace)
    {
        if (!(_debut.Valeur is DateTime debut) || !(_fin.Valeur is DateTime fin))
        {
            _dire(T("Calendrier : dates complètes au format JJ/MM/AAAA (par exemple 01/07/2026).", "Calendar: complete dates as DD/MM/YYYY (for example 01/07/2026)."), true);
            return null;
        }
        var p = new CalendarPhase
        {
            Career = ((Choix)_carriereChoix.SelectedItem).Code, Team = ((Choix)_equipe.SelectedItem).Code,
            Mode = ((Choix)_programme.SelectedItem).Code, Start = debut, End = fin,
            Style = ((Choix)_programme.SelectedItem).Code == "matches" ? ((Choix)_style.SelectedItem).Code : "",
        };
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
        Afficher(p);
        _dire(T("Phase ajoutée : « Appliquer » pour l'enregistrer.", "Phase added: \"Apply\" to save it."), false);
    }

    private void Remplacer()
    {
        if (!(Selection is CalendarPhase ancienne)) { _dire(T("Calendrier : choisissez d'abord une phase admise dans la liste.", "Calendar: first choose an accepted phase in the list."), true); return; }
        var p = Saisie(ancienne);
        if (p == null) return;
        _phases[_phases.IndexOf(ancienne)] = p;
        Afficher(p);
        _dire(T("Phase remplacée : « Appliquer » pour l'enregistrer.", "Phase replaced: \"Apply\" to save it."), false);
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
        var code = (_carriereChoix.SelectedItem as Choix)?.Code ?? CalendarPhases.AllCareers;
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
        var ajouter = new BoutonTheme { Text = T("Ajouter", "Add"), AutoSize = true };
        var remplacer = new BoutonTheme { Text = T("Remplacer la ligne choisie", "Replace the chosen line"), AutoSize = true };
        var supprimer = new BoutonTheme { Text = T("Supprimer la ligne choisie", "Remove the chosen line"), AutoSize = true };
        var effacerCarriere = new BoutonTheme { Text = T("Effacer les phases de la carrière choisie", "Clear the chosen career's phases"), AutoSize = true };
        var effacerTout = new BoutonTheme { Text = T("Tout effacer", "Clear everything"), AutoSize = true };
        effacerCarriere.Click += (s, e) => EffacerCarriere();
        effacerTout.Click += (s, e) => EffacerTout();
        ajouter.Click += (s, e) => Ajouter();
        remplacer.Click += (s, e) => Remplacer();
        supprimer.Click += (s, e) => Supprimer();
        g.Titre((T("Programmes par dates", "Schedules by dates")));
        g.Note((T("De telle date à telle date, une équipe suit tel programme, quel que soit le style choisi dans l'onglet Entraînement. Une phase de l'équipe 1 l'emporte sur la prépa chaînée sur ses semaines (un avertissement le signale) ; sans phase, rien ne change. L'entraînement automatique doit être activé, et l'équipe ne doit pas être sur « Désactivé ».\r\n" +
                              "Les dates sont celles du jeu, fin comprise ; une phase s'applique aux semaines de lundi à dimanche qu'elle touche (un début en dimanche ouvre la semaine suivante). Deux phases de la même équipe ne peuvent pas se chevaucher. Chaque phase est liée à une carrière (la vôtre est proposée une fois le jeu lancé avec le module), ou à toutes.",
                              "From one date to another, a team follows a given schedule, whatever style is chosen in the Training tab. A first-team phase takes precedence over the chained pre-season on its weeks (a warning says so); with no phase, nothing changes. Automatic training must be on, and the team must not be set to \"Off\".\r\n" +
                              "Dates are in-game dates, end included; a phase applies to the Monday-to-Sunday weeks it touches (a start on a Sunday opens the following week). Two phases of the same team cannot overlap. Each phase belongs to one career (yours is offered once the game has been started with the module), or to all of them.")));
        g.Titre((T("Calendrier", "Calendar")));
        g.Large(_vue);
        g.Note((T("Cliquez le premier jour de la phase, puis le dernier : les dates se remplissent. Les bandes de couleur montrent les phases déjà posées (une couleur par équipe). Utilisez les flèches ‹ › pour changer de mois.", "Click the phase's first day, then its last: the dates fill in. The coloured bands show the phases already set (one colour per team). Use the ‹ › arrows to change month.")));
        g.Titre((T("Phases posées", "Phases set")));
        g.Large(_liste);
        g.Titre((T("Une phase", "One phase")));
        g.Large(Rangee(Etiquette(T("Carrière", "Career"), 90), _carriereChoix));
        g.Large(Rangee(Etiquette(T("Équipe", "Team"), 90), _equipe, Etiquette(T("  Programme", "  Schedule"), 90), _programme));
        g.Large(Rangee(Etiquette(T("Style", "Style"), 90), _style));
        g.Large(Rangee(Etiquette(T("Début", "Start"), 90), _debut, Etiquette(T("  Fin (comprise)", "  End (included)"), 120), _fin, Etiquette(T(" JJ/MM/AAAA", " DD/MM/YYYY"), 110)));
        g.Note((T("Tapez seulement les chiffres : les barres sont déjà là. Au premier affichage, la semaine du jeu est proposée ; modifiez ce qui doit l'être. Le style (Dev Meta ou Belle fiche) ne vaut que pour « semaines de match » : choisissez-le phase par phase, ou laissez celui de l'onglet Entraînement.", "Type digits only: the slashes are already there. On first display the game's current week is proposed; change what needs changing. The style (Dev Meta or Belle fiche) only applies to \"match weeks\": choose it phase by phase, or leave the Training tab's style.")));
        g.Large(_collision);
        g.Large(Rangee(ajouter, remplacer, supprimer));
        g.Large(Rangee(effacerCarriere, effacerTout));
        return g.Page(T("Calendrier", "Calendar"));
    }
}
