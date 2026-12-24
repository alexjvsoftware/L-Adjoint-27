// Règles de décision sans dépendance au jeu, essayées hors jeu par le banc ReglesHarness :
// ajout automatique des colonnes, déclenchement du calcul des notes, protection d'un fichier de notes MT.

using System;
using System.Collections.Generic;
using System.Linq;
using DateTime = System.DateTime;

namespace FM27Explorer;

internal static class AutoRules
{
    // ── Ajout automatique des colonnes ─────────────────────────────────────
    public enum Attach { Add, Present, Refuse }

    // En dessous, c'est un petit encart (accueil, résumé) : nos colonnes n'y ont pas leur place
    public const int MinimumColumns = 8;

    // columns : colonnes réellement affichées par le tableau ; ours : nos colonnes réglées ;
    // available : combien des nôtres le catalogue du tableau propose (0 : ce n'est pas un tableau de joueurs)
    public static Attach Decide(string table, IReadOnlyList<string> columns, IReadOnlyCollection<string> ours, int available, out string why)
    {
        var name = (table ?? "").ToLowerInvariant();
        if (name.Contains("prest") || name.Contains("loan") || name.Contains("prêt") || name.Contains("pret"))
        { why = "tableau des prêts"; return Attach.Refuse; }
        if (available == 0) { why = "pas un tableau de joueurs"; return Attach.Refuse; }
        // Une seule des nôtres suffit : la vue enregistrée par le joueur est respectée telle quelle
        if (columns.Any(ours.Contains)) { why = "colonnes déjà présentes"; return Attach.Present; }
        if (columns.Count < MinimumColumns) { why = $"petit tableau ({columns.Count} colonnes)"; return Attach.Refuse; }
        if (!columns.Any(c => c != null && (c.Contains("name") || c.Contains("position"))))
        { why = "ni nom ni poste"; return Attach.Refuse; }
        why = "tableau de joueurs";
        return Attach.Add;
    }

    // v241c : place voulue par la personne. Le jeu reconstruit parfois le tableau (déplacement d'une colonne) sans nos colonnes ;
    // on les remet là où la dernière vue les montrait : juste après la colonne qui les précédait (et qui existe encore),
    // sinon juste avant celle qui les suivait. -1 : pas de souvenir utilisable, place par défaut.
    public static int PlaceFromLayout(string id, IReadOnlyList<string> current, IReadOnlyList<string> layout)
    {
        if (id == null || current == null || layout == null) return -1;
        int at = IndexOf(layout, id);
        if (at < 0) return -1;
        var vue = Reperes(layout);
        var cur = Reperes(current);
        for (int i = at - 1; i >= 0; i--)
        {
            int c = cur.IndexOf(vue[i]);
            if (c >= 0) return c + 1;
        }
        for (int i = at + 1; i < vue.Count; i++)
        {
            int c = cur.IndexOf(vue[i]);
            if (c >= 0) return c;
        }
        return -1;
    }

    // v243 : le tableau du jeu a des colonnes sans nom et plusieurs « Séparateur épais » : chacune est repérée par son
    // rang parmi celles de même nom, sinon la colonne déplacée près de l'une d'elles retombait près de la première
    private static List<string> Reperes(IReadOnlyList<string> ids)
    {
        var vus = new Dictionary<string, int>(System.StringComparer.Ordinal);
        var liste = new List<string>(ids.Count);
        foreach (var id in ids)
        {
            var nom = id ?? "";
            vus.TryGetValue(nom, out var n);
            vus[nom] = n + 1;
            liste.Add(nom + "\u0001" + n);
        }
        return liste;
    }

    // La vue après un déplacement. precede : la colonne qui précède la place d'arrivée, comme le jeu la donne
    // (StreamedTableView.MoveColumn(moveValue, precedingColumn)) ; « » : le jeu ne la nomme pas.
    // rang : place d'arrivée quand le jeu la donne, sinon -1. Sans nom devant, c'est lui qui décide (sinon : tout à
    // gauche) ; avec un nom porté par plusieurs colonnes, il les départage.
    // null : colonne absente, ou « precede » introuvable (la colonne reste alors où elle était : on ne devine pas).
    public static List<string> Move(IReadOnlyList<string> before, string moved, string precede, int rang = -1)
    {
        if (before == null || IndexOf(before, moved) < 0) return null;
        var liste = before.ToList();
        liste.Remove(moved);
        var devant = precede ?? "";
        if (devant.Length == 0)
        {
            liste.Insert(Math.Max(0, Math.Min(rang, liste.Count)), moved);
            return liste;
        }
        var places = new List<int>();
        for (int i = 0; i < liste.Count; i++) if (liste[i] == devant) places.Add(i + 1);
        if (places.Count == 0) return null;
        liste.Insert(rang < 0 ? places[0] : places.OrderBy(p => Math.Abs(p - rang)).First(), moved);
        return liste;
    }

    // La place d'arrivée d'après le titre sous la souris au lâcher (titres dans l'ordre du tableau), comme le jeu : la
    // colonne tirée vers la droite passe après ce titre, vers la gauche devant lui. Vu en jeu : il suffit d'entrer sur le
    // titre voisin, pas d'en dépasser le milieu. Lâchée sur elle-même : rien ne bouge. Jamais avant la case de sélection.
    public static (string Devant, int Rang) Drop(IReadOnlyList<(string Id, float X, float Largeur)> entetes, string tiree, float souris)
    {
        var liste = entetes.ToList();
        int depart = liste.FindIndex(e => e.Id == tiree);
        // Le titre qui contient la souris, sinon le plus proche (avant le premier, après le dernier)
        int vise = depart;
        float ecart = float.MaxValue;
        for (int i = 0; i < liste.Count; i++)
        {
            if (!(liste[i].Largeur > 0)) continue;
            float d = souris < liste[i].X ? liste[i].X - souris : souris >= liste[i].X + liste[i].Largeur ? souris - (liste[i].X + liste[i].Largeur) + 0.01f : 0;
            if (d < ecart) { ecart = d; vise = i; }
        }
        if (depart >= 0) liste.RemoveAt(depart);
        // Vers la droite, le titre visé a glissé d'un rang après le retrait : insérer à son ancien rang met après lui
        int rang = Math.Max(0, Math.Min(vise, liste.Count));
        if (rang == 0 && liste.Count > 0 && liste[0].Id == "default-selection-column") rang = 1;
        return (rang == 0 ? "" : liste[rang - 1].Id, rang);
    }

    // Places gardées d'un lancement à l'autre : une ligne par tableau, « nom<TAB>colonne|colonne|… » (des colonnes du jeu
    // n'ont pas de nom : leur case reste vide). Une ligne illisible est ignorée.
    public static string LayoutsText(IReadOnlyDictionary<string, List<string>> layouts) =>
        string.Concat(layouts.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "\t" + string.Join("|", x.Value) + "\n"));

    public static Dictionary<string, List<string>> ReadLayouts(string text)
    {
        var places = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var ligne in (text ?? "").Split('\n'))
        {
            var l = ligne.TrimEnd('\r').TrimStart('﻿');
            int tab = l.IndexOf('\t');
            if (tab > 0 && tab + 1 < l.Length) places[l.Substring(0, tab)] = l.Substring(tab + 1).Split('|').ToList();
        }
        return places;
    }

    // Le tableau reconstruit est-il celui du déplacement ? Mêmes colonnes du jeu, les nôtres mises à part
    public static bool SameColumns(IReadOnlyList<string> rebuilt, IReadOnlyList<string> before, IReadOnlyCollection<string> ours)
    {
        if (rebuilt == null || before == null) return false;
        var a = rebuilt.Where(c => !ours.Contains(c)).ToList();
        var b = before.Where(c => !ours.Contains(c)).ToList();
        return a.Count >= MinimumColumns && a.Count == b.Count && a.OrderBy(x => x, System.StringComparer.Ordinal)
            .SequenceEqual(b.OrderBy(x => x, System.StringComparer.Ordinal));
    }

    private static int IndexOf(IReadOnlyList<string> list, string id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == id) return i;
        return -1;
    }

    // Une vue ne vaut d'être gardée que si elle montre au moins une des nôtres dans un vrai tableau de joueurs
    public static bool WorthRemembering(IReadOnlyList<string> columns, IReadOnlyCollection<string> ours) =>
        columns != null && columns.Count >= MinimumColumns && columns.Any(ours.Contains);

    // Colonnes à retirer d'un tableau : seulement celles qu'il affiche. Demander au jeu le retrait d'une
    // colonne absente lève une exception dans son code.
    public static List<string> ToRemove(IReadOnlyList<string> columns, IReadOnlyCollection<string> unwanted) =>
        columns == null ? new List<string>() : columns.Where(unwanted.Contains).Distinct().ToList();

    // ── Tableau de la vue tactique ─────────────────────────────────────────
    // Son catalogue n'a pas nos colonnes modèles, et le joueur y est un membre de la ligne (binding.Player.…).
    // Là, et seulement là, nos colonnes sont des copies de « Buts » (même cellule que « Buts Jnr »).
    public const string TacticDonor = "goals";
    public const string TacticMark = "tactic-ability";

    // Colonne modèle à copier dans ce catalogue, ou null : la nôtre n'y a pas sa place
    public static string Donor(string source, ICollection<string> catalog) =>
        catalog.Contains(source) ? source
        : catalog.Contains(TacticMark) && catalog.Contains(TacticDonor) ? TacticDonor : null;

    // « binding.Player.goals » -> préfixe « binding.Player. » ; toute autre forme est refusée
    public static bool PlayerBinding(string path, out string prefix)
    {
        prefix = null;
        const string start = "binding.Player.";
        if (path == null || !path.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return false;
        if (path.Length == start.Length || path.IndexOf('.', start.Length) >= 0) return false;
        prefix = path.Substring(0, start.Length);
        return true;
    }

    // Ligne qui est une fiche (vue tactique, 04/12 : Person, Player, MatchPlayer, Index, …) : champ qui désigne
    // le joueur de la ligne, ou null
    public static string RowPlayer(ICollection<string> fields) =>
        fields.Contains("Player") ? "Player" : fields.Contains("Person") ? "Person" : null;

    // Valeur écrite sur une carte du terrain, dans sa couleur (blanc sans couleur) ; "" : rien à montrer
    public static string PitchText(string text, string colour) =>
        string.IsNullOrEmpty(text) ? "" : $"<color={colour ?? "#FFFFFF"}>{text}</color>";

    // Taille des valeurs et retrait de la note au bord gauche de la carte. À 9 et 1, la note touchait la
    // première étoile (essai de la v224) : environ 19 de large sont libres de chaque côté des étoiles
    public const float PitchFont = 8.5f, PitchLeft = 0f, PitchRight = 2f;

    // Taille des valeurs dans l'encadré des remplaçants (v233)
    public const float SubFont = 10f;

    // Ligne des étoiles d'une carte (hauteur 44) : là où écrire. La carte coupe tout ce qui en dépasse (essai du
    // 04/12), les valeurs restent donc dedans. Mise en page pas encore connue : place relevée sur les captures
    public static (float Top, float Height) PitchRow(float y, float height) =>
        height >= 6 && height <= 24 && y >= 0 && y <= 40 ? (y, height) : (15f, 11f);

    // ── Rafraîchissement des colonnes ──────────────────────────────────────
    // Le jeu garde les valeurs d'une propriété déjà demandée : changer ce que nos cellules montrent
    // (vue NA / GEN, retour de « Désactivé », nouvelles notes) demande des propriétés à un nouveau nom.

    // couleurs : date du fichier des palettes (0 : pas de fichier)
    public static string ColumnSignature(string mode, IEnumerable<string> ids, long notes, long staff, long colors = 0) =>
        mode == "off" ? "off" : $"{mode}|{string.Join(",", ids)}|{notes}|{staff}|{colors}";

    // ── Colonnes masquées une à une ────────────────────────────────────────
    // Interrupteur d'une colonne dans fm27explorer_colonne.txt (0 : masquée). "" : colonne sans interrupteur
    public static string ColumnSwitch(string field) =>
        field == "note" ? "colonne_note" : field == "mmax_p90" ? "colonne_potentiel" : field == "rg" ? "colonne_rang" : "";

    // ── Vue tactique (v234) ────────────────────────────────────────────────
    // Interrupteur d'une valeur sur le terrain ou chez les remplaçants, indépendant des colonnes des tableaux
    public static string TacticSwitch(bool substitutes, string field)
    {
        var place = substitutes ? "remplacants" : "terrain";
        return field == "note" ? place + "_note" : field == "rg" ? place + "_rang" : "";
    }

    // ── Fenêtre de BepInEx (v235) ──────────────────────────────────────────
    public enum ConsoleMove { None, Hide, Show }

    // applied : réglage déjà suivi (null au lancement). Le module n'agit qu'au lancement, si c'est demandé, puis
    // quand le réglage change : sans demande, BepInEx.cfg reste comme l'utilisateur l'a laissé
    public static ConsoleMove ConsoleStep(bool? applied, bool wanted) =>
        applied == wanted ? ConsoleMove.None : wanted ? ConsoleMove.Hide : applied == null ? ConsoleMove.None : ConsoleMove.Show;

    // Colonnes rallumées à remettre dans un tableau qui montre déjà d'autres des nôtres (l'ajout automatique le
    // respecterait tel quel) : juste après la dernière des nôtres
    public static List<(string Id, int Index)> ToRestore(IReadOnlyList<string> columns, IReadOnlyCollection<string> ours,
                                                          IEnumerable<string> returning)
    {
        var places = new List<(string Id, int Index)>();
        int last = -1;
        for (int i = 0; columns != null && i < columns.Count; i++)
            if (ours.Contains(columns[i])) last = i;
        if (last < 0) return places;
        foreach (var id in returning)
            if (!columns.Contains(id) && !places.Any(p => p.Id == id)) places.Add((id, last + 1 + places.Count));
        return places;
    }

    // Au premier chargement et en passant à « Désactivé », rien à renommer
    public static bool NewGeneration(string previous, string current) =>
        previous != null && current != "off" && current != previous;

    public static string GenerationName(string name, int generation) =>
        generation == 0 ? name : name + "v" + generation;

    // v232 : un identifiant appartient à un nom. Nom pas encore déclaré au jeu : 0, il sera déclaré
    public static uint DeclaredId(IReadOnlyDictionary<string, uint> declared, string name) =>
        declared.TryGetValue(name, out var id) ? id : 0u;

    // Nos colonnes affichées et leur place, dans l'ordre où les remettre
    public static List<(string Id, int Index)> ToRefresh(IReadOnlyList<string> columns, IReadOnlyCollection<string> ours)
    {
        var places = new List<(string Id, int Index)>();
        for (int i = 0; columns != null && i < columns.Count; i++)
            if (ours.Contains(columns[i]) && !places.Any(p => p.Id == columns[i])) places.Add((columns[i], i));
        return places;
    }

    // ── Lecture par lots ───────────────────────────────────────────────────
    // Tant que la souris ou le clavier servent : petits lots et une courte pause, pour laisser des images
    // à l'interface. Sinon : pleine vitesse. Les valeurs lues sont les mêmes.
    // v233 : de même tant que la date du jeu vient de changer (simulation en cours), et quelque temps après une
    // image longue : les gros lots d'un jeu occupé ont figé l'écran jusqu'à 2,2 s (05/12).
    public const int GentleChannels = 2_000;
    public const double ActiveSeconds = 4, GentlePause = 0.1;
    public const double RecentDateSeconds = 20, LongFrameSeconds = 0.3, CalmSeconds = 20;

    public static bool Gentle(bool enabled, double secondsSinceInput, double secondsSinceDate = double.MaxValue, bool afterLongFrame = false) =>
        enabled && (secondsSinceInput < ActiveSeconds || secondsSinceDate < RecentDateSeconds || afterLongFrame);

    // Taille des lots après celui-ci : divisée si une image longue ou un lot incomplet, doublée si le lot est
    // revenu vite et que rien n'a figé récemment
    // v248 : quiet = calcul discret ; coupé, une image longue ne réduit plus les lots et n'empêche plus de les doubler
    public static int NextChannels(int channels, int min, int max, bool complete, double seconds, bool longFrame, bool calm, bool quiet = true)
    {
        if (longFrame && quiet) return Math.Max(min, Math.Min(channels, GentleChannels));
        if (!complete) return Math.Max(min, channels / 2);
        return !(calm && quiet) && seconds < 2 ? Math.Min(max, channels * 2) : channels;
    }

    // v247 : lot accroché au tableau affiché pendant l'utilisation : bien plus petit (l'affichage se brouillait)
    public const int UiGentleChannels = 500;
    public static int BatchChannels(int full, bool gentle, bool onUi = false) =>
        gentle ? Math.Min(full, onUi ? UiGentleChannels : GentleChannels) : full;

    public const int BatchRetries = 2;

    // v255b : accroche des lectures de références (clubs, compétitions, pays, équipes, contrats) : le nœud permanent accepté
    // d'abord, hors des listes affichées, sauf s'il s'est déjà tu pour elles ; sinon l'accroche de l'interface
    public static ulong ReferenceParent(ulong permanent, ulong refused, ulong uiParent) =>
        permanent != 0 && permanent != refused ? permanent : uiParent;

    // Un lot de références accroché au nœud permanent, sans aucune réponse : ce nœud ne sert pas pour elles
    public static bool SilentForReferences(ulong parent, ulong permanent, int opened, int answered) =>
        parent != 0 && parent == permanent && opened > 0 && answered == 0;

    // Un lot dont des valeurs manquent est relu : sinon ses joueurs sortent des notes. Le balayage de la base
    // aussi : les index vides répondent, un lot incomplet y est une anomalie (04/12, pendant une simulation :
    // 9915 valeurs jamais relues, 1572 joueurs absents du calcul). Mais après plusieurs lots du balayage
    // restés incomplets malgré les relectures, ces index ne répondront pas : on n'insiste plus.
    public const int StubbornLots = 3;
    public static bool RetryBatch(int missing, int tries, int stubborn = 0) =>
        missing > 0 && tries < BatchRetries && stubborn < StubbornLots;

    // Silence du jeu (secondes) après lequel un lot est clos : plus long à chaque relecture
    public static double BatchSilence(int tries) => 2 + 4 * tries;

    // ── Conseil d'entraînement réécrit seulement quand il change ───────────
    // Jusqu'à la v224, il était réécrit toutes les 60 images. Clé : le texte sans son horodatage ; null : à
    // réécrire à chaque fois (sans « gameDate= », l'applicateur juge la fraîcheur d'un fichier à sa date)
    public static string AdviceKey(string text)
    {
        if (text == null) return null;
        int end = text.IndexOf('\n');
        string head = end < 0 ? text : text.Substring(0, end);
        // Message d'arrêt : aucune semaine à appliquer, sa date ne sert à rien. Jusqu'à la v225, il était réécrit
        // à chaque passage pendant le chargement
        if (head.StartsWith("PHASE10_WEEKLY_ADVICE STOP", StringComparison.Ordinal)) return text;
        if (!head.Contains("gameDate=")) return null;
        return System.Text.RegularExpressions.Regex.Replace(head, @" \d{4}-\d\d-\d\dT[0-9:.]+Z", "")
               + (end < 0 ? "" : text.Substring(end));
    }

    public sealed class FileOnChange
    {
        private readonly Dictionary<string, (string Key, DateTime Stamp)> _written = new();

        // Vrai : le fichier vient d'être écrit. Faux : même clé, et le fichier est resté celui que nous avions
        // écrit (présent, même date). Une écriture qui échoue sera retentée au passage suivant
        public bool Write(string path, string text, string key)
        {
            if (key != null && _written.TryGetValue(path, out var last) && last.Key == key
                && System.IO.File.Exists(path) && System.IO.File.GetLastWriteTimeUtc(path) == last.Stamp) return false;
            _written.Remove(path);
            System.IO.File.WriteAllText(path, text, System.Text.Encoding.UTF8);
            if (key != null) _written[path] = (key, System.IO.File.GetLastWriteTimeUtc(path));
            return true;
        }
    }

    // ── Calcul des notes ───────────────────────────────────────────────────

    // Identité d'une carrière : entraîneur et équipe dirigée (vide sans entraîneur lisible)
    public static string Career(string manager, string team) =>
        string.IsNullOrEmpty(manager) ? "" : manager + "/" + (team ?? "");

    public static bool CareerChanged(string stored, string current)
    {
        if (string.IsNullOrEmpty(stored) || string.IsNullOrEmpty(current)) return false;
        string[] a = stored.Split('/'), b = current.Split('/');
        if (a[0] != b[0]) return true;
        string x = a.Length > 1 ? a[1] : "", y = b.Length > 1 ? b[1] : "";
        return x != "" && y != "" && x != y;   // sans club, on ne conclut rien
    }

    public const string OtherCareer = "autre carrière ou autre club";
    public const string OtherSettings = "réglages du calcul changés";
    public const string OtherGame = "notes d'une autre partie";

    // Notes gardées d'une partie qui la remettent à jour sans calcul : mêmes réglages de calcul, pas d'une date que
    // la partie n'a pas encore atteinte, et, avec le calcul automatique, échéance non passée
    public static bool CanRestore(DateTime keptDate, string keptSignature, DateTime date, string career, string signature,
                                  bool auto, DayOfWeek day, string period) =>
        !string.IsNullOrEmpty(career) && keptSignature == signature && keptDate.Date <= date.Date
        && (!auto || Due(keptDate, career, date, career, day, keptSignature, signature, period) == null);

    // Raison de recalculer maintenant, ou null
    // signature : réglages du calcul (moteur, profil des gardiens, version) ; null quand les notes ne viennent pas du jeu
    // period : réglage « frequence » (voir Rythme) ; une échéance sautée pendant une simulation reste due
    public static string Due(DateTime? last, string lastCareer, DateTime date, string career, DayOfWeek day,
                             string lastSignature = null, string signature = null, string period = Rythme.Hebdomadaire)
    {
        if (last is not DateTime l) return "premier calcul";
        if (CareerChanged(lastCareer, career)) return OtherCareer;
        if (signature != null && signature != lastSignature) return OtherSettings;
        if (date < l) return "date du jeu revenue en arrière";
        if (date.Date < Rythme.Prochaine(l, day, period)) return null;
        return Rythme.Lire(period) == Rythme.Hebdomadaire ? "nouvelle semaine" : "échéance atteinte (" + Rythme.Libelle(period) + ")";
    }

    // La date d'un calcul n'est retenue que s'il a abouti : sinon il est refait au jour de jeu suivant. Au
    // deuxième échec de suite elle est retenue quand même, pour ne pas relire toute la base chaque jour.
    public const int MaxFailures = 2;

    public static bool KeepDate(bool succeeded, ref int failures)
    {
        failures = succeeded ? 0 : failures + 1;
        if (!succeeded && failures < MaxFailures) return false;
        failures = 0;
        return true;
    }

    // ── Rechargement des fichiers ──────────────────────────────────────────
    // Une publication remplace plusieurs fichiers à la suite : on attend qu'ils se calment pour tout relire
    // une seule fois (au plus tard après LongestMs s'ils ne cessent de changer).
    public sealed class Settle
    {
        public const int QuietMs = 250, LongestMs = 2000;
        private long _first = -1, _last;

        public void Changed(long nowMs)
        {
            if (_first < 0) _first = nowMs;
            _last = nowMs;
        }

        // Vrai une seule fois par série de changements
        public bool Due(long nowMs)
        {
            if (_first < 0 || (nowMs - _last < QuietMs && nowMs - _first < LongestMs)) return false;
            _first = -1;
            return true;
        }
    }

    // La dernière lecture sert encore si le jeu est à la même date et dans la même carrière (carrière non reconnue : non)
    public static bool CanReuse(DateTime readDate, string readCareer, DateTime date, string career) =>
        readDate.Date == date.Date && !CareerChanged(readCareer, career)
        && (string.IsNullOrEmpty(readCareer) || !string.IsNullOrEmpty(career));

    // Un fichier de notes accompagné de métadonnées MT (toute version) n'est jamais réécrit par l'ancien calcul
    public static bool IsMtMeta(string meta) =>
        meta != null && meta.Contains("\"schema\"", StringComparison.OrdinalIgnoreCase)
        && meta.Contains("mt-v", StringComparison.OrdinalIgnoreCase);
}
