// v254c : niveau de l'équipe 1 par poste (onglet Notes), demandé le 24/12 : « dans RG le S A B C D E moyenne,
// comme ça le user saura quel joueur promouvoir ou acheter ». Lit le dernier calcul (fm27_mt_jeu.tsv, mis à jour aussi par
// l'effectif relu chaque jour) et les équipes du club (fm27_effectif.json, écrit par le module). Lecture seule.
// RG : 5 (S) à 0 (E) dans le fichier ; chaque joueur est classé dans SON championnat : la moyenne compare les joueurs d'un même
// championnat (l'équipe 1 et ses adversaires) ; pour un jeune ou un joueur d'un autre championnat, c'est la NA qui compare.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FM27Reglages;

internal static class LectureNiveau
{
    internal const string Table = "fm27_mt_jeu.tsv", Effectif = "fm27_effectif.json";
    internal const string EnteteTable = "index\tuid\tmt_raw\tnote\tgardien\tposte\tfourchette\tmmax\trg\tdivision\tequipe\ttype_equipe\tdivision_equipe\tfamille\tna10\tpot10";
    internal static readonly string[] Lettres = { "E", "D", "C", "B", "A", "S" };   // code RG du fichier -> lettre
    internal static readonly string[] Ordre = { "GK", "CB", "FB", "WB", "DM", "CM", "WM", "AM", "WG", "ST" };

    internal sealed class Poste
    {
        internal string Code = "";
        internal int Joueurs, Meilleur;
        internal double Rg, Na;   // moyennes (Rg : 0 à 5 ; Na : sur 20)
    }

    internal sealed class Releve
    {
        internal string Carriere = "", DateCalcul = "", Probleme = "";
        internal readonly List<Poste> Postes = new List<Poste>();
    }

    internal static string Nom(string code)
    {
        switch (code)
        {
            case "GK": return Langue.T("GB (gardiens)", "GK (goalkeepers)");
            case "CB": return Langue.T("D (C)", "D (C)");
            case "FB": return Langue.T("D (D/G)", "D (R/L)");
            case "WB": return Langue.T("AL (D/G)", "WB (R/L)");
            case "DM": return Langue.T("MD", "DM");
            case "CM": return Langue.T("M (C)", "M (C)");
            case "WM": return Langue.T("M (D/G)", "M (R/L)");
            case "AM": return Langue.T("MO (C)", "AM (C)");
            case "WG": return Langue.T("MO (D/G)", "AM (R/L)");
            case "ST": return Langue.T("BT", "ST");
            default: return code;
        }
    }

    // Lettre d'une moyenne : arrondie au plus proche (3,4 -> B ; 3,5 -> A)
    internal static string Lettre(double moyenne) => Lettres[Math.Max(0, Math.Min(5, (int)Math.Floor(moyenne + 0.5)))];

    internal static string Champ(string json, string cle)
    {
        var m = Regex.Match(json ?? "", "\"" + cle + "\"\\s*:\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : "";
    }

    private static string[] Liste(string json, string cle)
    {
        var m = Regex.Match(json ?? "", "\"" + cle + "\"\\s*:\\s*\\[([^\\]]*)\\]");
        return m.Success ? Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\"").Cast<Match>().Select(x => x.Groups[1].Value).ToArray() : new string[0];
    }

    // Équipe 1 du club (type 0) d'après l'état de l'effectif ; "" si inconnue
    internal static string PremiereEquipe(string effectifJson)
    {
        var drefs = Liste(effectifJson, "TeamDrefs");
        var types = Liste(effectifJson, "TeamTypes");
        for (int i = 0; i < drefs.Length && i < types.Length; i++) if (types[i] == "0") return drefs[i];
        return "";
    }

    // carriereEnCours : celle chargée dans le jeu ("" si inconnue : pas de contrôle).
    // v254d : deplaces : joueurs placés à un autre poste (identifiant -> poste choisi, et NA à ce poste si la note le suit)
    internal static Releve Calculer(string effectifJson, IEnumerable<string> table, string carriereEnCours,
                                    IReadOnlyDictionary<string, (string Poste, int? Na10)> deplaces = null)
    {
        var r = new Releve { Carriere = Champ(effectifJson, "Career") };
        string complet = Champ(effectifJson, "FullGameDate"), relu = Champ(effectifJson, "LastSquadDate");
        r.DateCalcul = string.CompareOrdinal(relu, complet) > 0 ? relu : complet;
        string premiere = PremiereEquipe(effectifJson);
        if (premiere.Length == 0) { r.Probleme = Langue.T("Pas encore de calcul complet des notes : il donne le niveau de chaque poste.", "No full rating calculation yet: it gives the level of each position."); return r; }
        if (carriereEnCours.Length > 0 && r.Carriere.Length > 0 && carriereEnCours != r.Carriere)
        { r.Probleme = Langue.T("Le dernier calcul des notes vient d'une autre carrière : lancez-en un dans celle-ci.", "The last rating calculation comes from another career: run one in this career."); return r; }
        var postes = new Dictionary<string, (int n, int rg, int na, int naN, int best)>(StringComparer.Ordinal);
        bool entete = false;
        foreach (var brut in table ?? Enumerable.Empty<string>())
        {
            var l = (brut ?? "").TrimEnd('\r');
            if (!entete) { if (l != EnteteTable) { r.Probleme = Langue.T("Fichier des notes d'un autre format.", "Ratings file in another format."); return r; } entete = true; continue; }
            if (l.IndexOf(premiere, StringComparison.Ordinal) < 0) continue;   // tri rapide avant découpe
            var c = l.Split('\t');
            if (c.Length < 16 || c[10] != premiere) continue;
            if (!int.TryParse(c[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rg) || rg < 0 || rg > 5) continue;
            var poste = c[5];
            bool na = int.TryParse(c[14], NumberStyles.Integer, CultureInfo.InvariantCulture, out var na10) && na10 > 0;
            if (deplaces != null && deplaces.TryGetValue(c[1], out var d))   // RG du fichier : déjà celui du poste choisi
            {
                poste = d.Poste;
                if (d.Na10 is int dn) { na10 = dn; na = dn > 0; }
            }
            postes.TryGetValue(poste, out var p);
            postes[poste] = (p.n + 1, p.rg + rg, p.na + (na ? na10 : 0), p.naN + (na ? 1 : 0), p.n == 0 ? rg : Math.Max(p.best, rg));
        }
        foreach (var code in Ordre.Concat(postes.Keys.Where(k => Array.IndexOf(Ordre, k) < 0).OrderBy(k => k, StringComparer.Ordinal)))
        {
            // Poste sans joueur (meilleur poste de personne) : gardé, c'est un manque à combler ; les codes inconnus vides, non
            if (!postes.TryGetValue(code, out var p) || p.n == 0)
            {
                if (Array.IndexOf(Ordre, code) >= 0) r.Postes.Add(new Poste { Code = code, Rg = double.NaN, Na = double.NaN });
                continue;
            }
            r.Postes.Add(new Poste { Code = code, Joueurs = p.n, Rg = (double)p.rg / p.n, Meilleur = p.best, Na = p.naN == 0 ? double.NaN : p.na / 10.0 / p.naN });
        }
        if (r.Postes.All(x => x.Joueurs == 0)) r.Probleme = Langue.T("Aucun joueur de l'équipe 1 dans le dernier calcul.", "No first-team player in the last calculation.");
        return r;
    }

    private static DateTime _table, _effectif, _calcules, _choisis;
    private static string _carriere;
    private static Releve _dernier;

    private static DateTime Quand(string chemin) => chemin.Length > 0 && File.Exists(chemin) ? File.GetLastWriteTimeUtc(chemin) : DateTime.MinValue;

    // v254d : joueurs déplacés pris en compte : ceux que le module a calculés au poste que le réglage demande encore
    internal static Dictionary<string, (string Poste, int? Na10)> Deplaces(string config, string carriere)
    {
        var d = new Dictionary<string, (string Poste, int? Na10)>(StringComparer.Ordinal);
        var chemin = Path.Combine(config ?? "", FM27Explorer.PostesCalcules.FileName);
        if (string.IsNullOrEmpty(carriere) || !File.Exists(chemin)) return d;
        var choix = FM27Explorer.PostesChoisis.Read(config, carriere);
        foreach (var c in FM27Explorer.PostesCalcules.Parse(File.ReadAllText(chemin, System.Text.Encoding.UTF8), carriere).Values)
            if (choix.Joueurs.TryGetValue(c.Uid, out var poste) && poste == c.Position) d[c.Uid] = (c.Position, choix.Note ? c.Na10 : (int?)null);
        return d;
    }

    // Relu seulement si un des fichiers ou la carrière change (le fichier des notes pèse plusieurs Mo)
    internal static Releve Lire(string config, string carriereEnCours)
    {
        try
        {
            string t = Path.Combine(config ?? "", Table), e = Path.Combine(config ?? "", Effectif);
            if (!File.Exists(t) || !File.Exists(e)) return new Releve { Probleme = Langue.T("Pas encore de calcul complet des notes : il donne le niveau de chaque poste.", "No full rating calculation yet: it gives the level of each position.") };
            DateTime qt = File.GetLastWriteTimeUtc(t), qe = File.GetLastWriteTimeUtc(e);
            DateTime qc = Quand(Path.Combine(config ?? "", FM27Explorer.PostesCalcules.FileName)), qp = Quand(FM27Explorer.PostesChoisis.PathFor(config, carriereEnCours));
            if (_dernier != null && qt == _table && qe == _effectif && qc == _calcules && qp == _choisis && _carriere == carriereEnCours) return _dernier;
            _table = qt; _effectif = qe; _calcules = qc; _choisis = qp; _carriere = carriereEnCours;
            return _dernier = Calculer(File.ReadAllText(e), File.ReadLines(t), carriereEnCours ?? "", Deplaces(config, carriereEnCours));
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return _dernier ?? new Releve { Probleme = Langue.T("Fichier des notes occupé : nouvel essai dans un instant.", "Ratings file busy: trying again shortly.") };
        }
    }

    internal static string Date(Releve r)
    {
        if (r == null || !DateTime.TryParseExact(r.DateCalcul, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return "";
        return Langue.T("Notes au ", "Ratings as of ") + d.ToString(Langue.T("d MMMM yyyy", "d MMMM yyyy"), Langue.Culture) + ".";
    }
}

internal sealed class TableauNiveau : Control
{
    private LectureNiveau.Releve _releve;
    private string _signature = "";

    internal TableauNiveau()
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

    internal int Lignes => _releve?.Postes.Count ?? 0;

    internal void Montrer(LectureNiveau.Releve r)
    {
        var sig = r == null ? "" : string.Join("\n", r.Postes.Select(p => p.Code + p.Joueurs + p.Rg + p.Meilleur + p.Na)) + Langue.Anglais;
        if (sig == _signature) return;
        _signature = sig;
        _releve = r;
        int n = Lignes;
        Height = n == 0 ? 0 : Echelle.E(28) + n * Echelle.E(28);
        Visible = n > 0;
        Invalidate();
    }

    // Texte d'une ligne, aussi pour les essais
    internal string[] Cellules(int n)
    {
        var p = _releve.Postes[n];
        return new[]
        {
            LectureNiveau.Nom(p.Code),
            p.Joueurs.ToString(CultureInfo.InvariantCulture),
            p.Joueurs == 0 ? Langue.T("aucun", "none") : LectureNiveau.Lettre(p.Rg),
            p.Joueurs == 0 ? "—" : LectureNiveau.Lettres[p.Meilleur],
            double.IsNaN(p.Na) ? "—" : p.Na.ToString("0.0", Langue.Culture),
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Carte);
        if (_releve == null || _releve.Postes.Count == 0) return;
        int h = Echelle.E(28), w = Width;
        // colonnes : poste 30 %, joueurs 14 %, RG moyen 20 %, meilleur RG 18 %, NA moyenne 18 %
        int[] x = { 0, (int)(w * .30), (int)(w * .44), (int)(w * .64), (int)(w * .82), w };
        var entetes = new[] { Langue.T("POSTE", "POSITION"), Langue.T("JOUEURS", "PLAYERS"), Langue.T("RG MOYEN", "AVERAGE RNK"), Langue.T("MEILLEUR RG", "BEST RNK"), Langue.T("NA MOYENNE", "AVERAGE CUR") };
        using (var petite = Theme.Police(8f, true))
            for (int i = 0; i < 5; i++)
                TextRenderer.DrawText(g, entetes[i], petite, new Rectangle(x[i] + Echelle.E(4), 0, x[i + 1] - x[i] - Echelle.E(8), h), Theme.Discret,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using (var trait = new Pen(Theme.Trait))
        using (var gras = Theme.Police(9f, true))
            for (int n = 0; n < _releve.Postes.Count; n++)
            {
                int y = h + n * h;
                g.DrawLine(trait, 0, y, w, y);
                var c = Cellules(n);
                for (int i = 0; i < 5; i++)
                    TextRenderer.DrawText(g, c[i], i == 0 || i == 2 ? gras : Font, new Rectangle(x[i] + Echelle.E(4), y, x[i + 1] - x[i] - Echelle.E(8), h),
                        _releve.Postes[n].Joueurs == 0 ? (i == 2 ? Theme.Avert : Theme.Discret) : i == 3 || i == 1 ? Theme.Discret : Theme.Texte,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
    }
}
