// v254 : « Cette semaine » (onglet Entraînement). Lit BepInEx/config/fm27_semaine.txt, que le module réécrit dès que ce
// qu'il décide change (Explorer/Semaine.cs), et le montre en direct : pour chaque équipe, la semaine en cours et la
// suivante, le programme retenu, la raison, l'état de la pose, et un programme introuvable s'il y en a un.
// Lecture seule : la fenêtre ne touche ni au fichier ni au jeu.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FM27Reglages;

internal static class LectureSemaine
{
    internal const string Fichier = "fm27_semaine.txt";

    internal sealed class Ligne
    {
        internal string Cat = "", Equipe = "", Programme = "", Matchs = "", Raison = "", Etat = "", Manquant = "";
        internal int Semaine;
        internal DateTime? Lundi;
    }

    internal sealed class Releve
    {
        internal DateTime? DateJeu, Maj;
        internal readonly List<Ligne> Lignes = new List<Ligne>();
    }

    private static string T(string fr, string en) => Langue.T(fr, en);

    // null : pas de fichier (le module n'a encore rien écrit) ou format inconnu
    internal static Releve Lire(string texte)
    {
        if (string.IsNullOrEmpty(texte)) return null;
        var lignes = texte.Replace("\r", "").Split('\n');
        if (!lignes[0].StartsWith("# semaine-v1", StringComparison.Ordinal)) return null;
        var r = new Releve();
        foreach (var champ in lignes[0].Split('\t'))
        {
            if (champ.StartsWith("date=", StringComparison.Ordinal) && DateTime.TryParseExact(champ.Substring(5), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) r.DateJeu = d;
            if (champ.StartsWith("maj=", StringComparison.Ordinal) && DateTime.TryParse(champ.Substring(4), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var m)) r.Maj = m;
        }
        foreach (var brut in lignes.Skip(1))
        {
            var c = brut.Split('\t');
            if (c.Length < 9 || !int.TryParse(c[2], out int s)) continue;
            var l = new Ligne { Cat = c[0], Equipe = c[1], Semaine = s, Programme = c[4], Matchs = c[5], Raison = c[6], Etat = c[7], Manquant = c[8] };
            if (DateTime.TryParseExact(c[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lundi)) l.Lundi = lundi;
            r.Lignes.Add(l);
        }
        // Équipe 1, puis équipe 2, puis jeunes ; semaine en cours avant la suivante
        var ordre = r.Lignes.OrderBy(l => l.Cat == "1" ? 0 : l.Cat == "2" ? 1 : 2).ThenBy(l => l.Equipe, StringComparer.Ordinal).ThenBy(l => l.Semaine).ToList();
        r.Lignes.Clear();
        r.Lignes.AddRange(ordre);
        return r;
    }

    internal static string LireFichier(string config)
    {
        try { var p = Path.Combine(config ?? "", Fichier); return File.Exists(p) ? File.ReadAllText(p) : null; }
        catch { return null; }
    }

    // Nom de l'équipe : « Équipe 1 », « Équipe 2 », « Jeunes » (numérotés s'il y en a plusieurs)
    internal static string NomEquipe(Releve r, Ligne l)
    {
        if (l.Cat == "1") return T("Équipe 1", "First team");
        var memes = r.Lignes.Where(x => x.Cat == l.Cat).Select(x => x.Equipe).Distinct().ToList();
        var nom = l.Cat == "2" ? T("Équipe 2", "Second team") : T("Jeunes", "Youth");
        return memes.Count > 1 ? nom + " " + (memes.IndexOf(l.Equipe) + 1) : nom;
    }

    private static readonly string[] JoursCode = { "Lun", "Mar", "Mer", "Jeu", "Ven", "Sam", "Dim" };

    internal static string Jours(string matchs)
    {
        var fr = new[] { "lun.", "mar.", "mer.", "jeu.", "ven.", "sam.", "dim." };
        var en = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        var noms = (matchs ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(j => Array.IndexOf(JoursCode, j.Trim())).Where(i => i >= 0).Select(i => T(fr[i], en[i])).ToList();
        if (noms.Count == 0) return "";
        if (noms.Count == 1) return noms[0];
        return string.Join(", ", noms.Take(noms.Count - 1)) + T(" et ", " and ") + noms[noms.Count - 1];
    }

    internal static string Mode(string code)
    {
        switch (code)
        {
            case "matches": return T("Match", "Match");
            case "physical": return T("Physique", "Physical");
            case "youth": return T("Jeunes", "Youth");
            case "myyouth": return T("Jeunes : mon programme", "Youth: my schedule");
            case "semipro": return T("Semi-pro : saison", "Semi-pro: season");
            case "semiprep": return T("Semi-pro : préparation", "Semi-pro: pre-season");
            case "prep1": return T("Pré-saison : semaine 1", "Pre-season: week 1");
            case "prep2": return T("Pré-saison : semaine 2", "Pre-season: week 2");
            case "prep36": return T("Pré-saison : semaines 3 à 6", "Pre-season: weeks 3 to 6");
            case "off": return T("Désactivé", "Off");
            default: return code ?? "";
        }
    }

    // Pourquoi ce programme, en une phrase courte
    internal static string Raison(Ligne l)
    {
        var r = l.Raison ?? "";
        var jours = Jours(l.Matchs);
        if (r == "off") return T("Désactivé dans les réglages", "Off in the settings");
        if (r == "aucun") return jours.Length > 0 ? T("Aucun programme pour des matchs ", "No schedule for matches on ") + jours : T("Aucun programme trouvé", "No schedule found");
        if (r == "matchs") return jours.Length > 0 ? T("Matchs ", "Matches on ") + jours : T("Aucun match", "No match");
        if (r.StartsWith("prepa:", StringComparison.Ordinal)) return T("Pré-saison enchaînée", "Chained pre-season") + " · " + Mode(r.Substring(6));
        if (r.StartsWith("calendrier:", StringComparison.Ordinal)) return T("Calendrier", "Calendar") + " · " + Mode(r.Substring(11));
        if (r.StartsWith("mode:", StringComparison.Ordinal)) return T("Réglage", "Setting") + " · " + Mode(r.Substring(5));
        return r;
    }

    internal enum Niveau { Neutre, Bon, Attente, Alerte }

    // État de la pose, en clair
    internal static string Etat(Ligne l, out Niveau niveau)
    {
        niveau = Niveau.Neutre;
        if (l.Manquant.Length > 0) { niveau = Niveau.Alerte; return T("Introuvable", "Not found"); }
        if (l.Raison == "off") return "—";
        if (l.Programme.Length == 0) { niveau = Niveau.Alerte; return T("Rien à poser", "Nothing to set"); }
        switch (l.Etat)
        {
            case "VERIFIED": niveau = Niveau.Bon; return T("Vérifié", "Checked");
            case "SENT": niveau = Niveau.Bon; return T("Posé", "Set");
            case "UNVERIFIABLE_SIM":
            case "UNPROVEN": niveau = Niveau.Bon; return T("Posé, sans preuve", "Set, unchecked");
            case "MISMATCH": niveau = Niveau.Alerte; return T("Différent dans le jeu", "Different in the game");
            default: niveau = Niveau.Attente; return l.Semaine == 0 ? T("En cours de pose", "Being set") : T("Prévu", "Planned");
        }
    }

    internal static string Programme(Ligne l)
    {
        var p = l.Manquant.Length > 0 ? l.Manquant : l.Programme;
        return p.EndsWith(".fmf", StringComparison.OrdinalIgnoreCase) ? p.Substring(0, p.Length - 4) : p;
    }

    // Ligne d'en-tête : date du jeu et fraîcheur ; null si rien à dire de plus que les lignes
    internal static string Entete(Releve r, DateTime maintenantUtc, bool jeuOuvert, bool entrainement)
    {
        if (!entrainement) return T("Entraînement automatique coupé : le module ne pose rien.", "Automatic training is off: the module sets nothing.");
        if (r == null || r.Lignes.Count == 0)
            return T("Lancez le jeu avec le module et chargez une partie : la semaine s'affichera ici.", "Start the game with the module and load a save: the week will show here.");
        var date = r.DateJeu.HasValue ? r.DateJeu.Value.ToString(T("d MMMM yyyy", "d MMMM yyyy"), Langue.Culture) : "?";
        if (!jeuOuvert) return T("Jeu fermé : dernier état connu, au ", "Game closed: last known state, on ") + date + ".";
        var age = r.Maj.HasValue ? (maintenantUtc - r.Maj.Value).TotalSeconds : double.MaxValue;
        string fraicheur = age < 5 ? T("à l'instant", "just now")
            : age < 120 ? T("il y a ", "") + (int)age + T(" s", " s ago")
            : age < 7200 ? T("il y a ", "") + (int)(age / 60) + T(" min", " min ago")
            : T("il y a longtemps", "a while ago");
        return T("Date du jeu : ", "Game date: ") + date + " · " + T("mis à jour ", "updated ") + fraicheur;
    }
}

// Tableau dessiné : une ligne par équipe et par semaine
internal sealed class TableauSemaine : Control
{
    private LectureSemaine.Releve _releve;
    private string _signature = "";

    internal TableauSemaine()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Theme.Police(9f);
        Margin = Echelle.Marge(0, 4, 0, 4);
        Height = 0;
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (Parent == null) return;
        Parent.SizeChanged += (s, a) => Largeur();
        Largeur();
    }

    private void Largeur()
    {
        if (Parent == null) return;
        int w = (Parent.MaximumSize.Width > 0 ? Parent.MaximumSize.Width : Parent.ClientSize.Width) - Parent.Padding.Horizontal;
        if (w > 0 && w != Width) Width = w;
    }

    internal int Lignes => _releve?.Lignes.Count ?? 0;

    // « Cette semaine » ou « Dès le 17 juil. »
    private static string Semaine(LectureSemaine.Ligne l) =>
        l.Semaine == 0 ? Langue.T("Cette semaine", "This week")
        : l.Lundi.HasValue ? Langue.T("Dès le ", "From ") + l.Lundi.Value.ToString(Langue.T("d MMM", "d MMM"), Langue.Culture) : Langue.T("La suivante", "Next week");

    // Survol : la ligne en entier, au cas où une case est coupée
    private readonly ToolTip _bulle = new ToolTip();
    private int _survol = -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = Echelle.E(30), n = e.Y < h ? -1 : (e.Y - h) / h;
        if (_releve == null || n >= _releve.Lignes.Count) n = -1;
        if (n == _survol) return;
        _survol = n;
        if (n < 0) { _bulle.SetToolTip(this, null); return; }
        var l = _releve.Lignes[n];
        _bulle.SetToolTip(this, LectureSemaine.NomEquipe(_releve, l) + " · " + Semaine(l) + "\n" + LectureSemaine.Programme(l) + "\n" +
            LectureSemaine.Raison(l) + "\n" + LectureSemaine.Etat(l, out _));
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _survol = -1; _bulle.SetToolTip(this, null); }

    // Ne redessine que si le contenu change
    internal void Montrer(LectureSemaine.Releve r)
    {
        var sig = r == null ? "" : string.Join("\n", r.Lignes.Select(l => l.Cat + l.Equipe + l.Semaine + l.Programme + l.Matchs + l.Raison + l.Etat + l.Manquant + l.Lundi)) + Langue.Anglais;
        if (sig == _signature) return;
        _signature = sig;
        _releve = r;
        int n = Lignes;
        Height = n == 0 ? 0 : Echelle.E(30) + n * Echelle.E(30);
        Visible = n > 0;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Carte);
        if (_releve == null || _releve.Lignes.Count == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int h = Echelle.E(30), w = Width;
        // colonnes : équipe 14 %, semaine 15 %, programme 30 %, pourquoi 25 %, état 16 %
        int[] x = { 0, (int)(w * .14), (int)(w * .29), (int)(w * .59), (int)(w * .84), w };
        var entetes = new[] { Langue.T("ÉQUIPE", "TEAM"), Langue.T("SEMAINE", "WEEK"), Langue.T("PROGRAMME", "SCHEDULE"), Langue.T("POURQUOI", "WHY"), Langue.T("ÉTAT", "STATUS") };
        using (var petite = Theme.Police(8f, true))
            for (int i = 0; i < 5; i++)
                TextRenderer.DrawText(g, entetes[i], petite, new Rectangle(x[i] + Echelle.E(4), 0, x[i + 1] - x[i] - Echelle.E(8), h), Theme.Discret,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using (var trait = new Pen(Theme.Trait))
        using (var gras = Theme.Police(9f, true))
        {
            string precedente = null;
            for (int n = 0; n < _releve.Lignes.Count; n++)
            {
                var l = _releve.Lignes[n];
                int y = h + n * h;
                g.DrawLine(trait, 0, y, w, y);
                var nom = LectureSemaine.NomEquipe(_releve, l);
                var etat = LectureSemaine.Etat(l, out var niveau);
                var cellules = new[]
                {
                    nom == precedente ? "" : nom,
                    Semaine(l),
                    LectureSemaine.Programme(l),
                    LectureSemaine.Raison(l),
                    etat,
                };
                precedente = nom;
                for (int i = 0; i < 5; i++)
                {
                    var couleur = i == 4 ? (niveau == LectureSemaine.Niveau.Bon ? Theme.Reussite : niveau == LectureSemaine.Niveau.Alerte ? Theme.Erreur : niveau == LectureSemaine.Niveau.Attente ? Theme.Avert : Theme.Discret)
                                : i == 2 && l.Manquant.Length > 0 ? Theme.Erreur : i == 3 ? Theme.Discret : Theme.Texte;
                    int dx = Echelle.E(4);
                    if (i == 4 && niveau != LectureSemaine.Niveau.Neutre)
                    {
                        int r = Echelle.E(8);
                        using (var b = new SolidBrush(couleur)) g.FillEllipse(b, x[i] + dx, y + (h - r) / 2, r, r);
                        dx += r + Echelle.E(6);
                    }
                    TextRenderer.DrawText(g, cellules[i], i == 0 || i == 2 ? gras : Font, new Rectangle(x[i] + dx, y, x[i + 1] - x[i] - dx - Echelle.E(4), h), couleur,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
