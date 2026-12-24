// Mise à jour disponible (v254) : à l'ouverture, une seule demande anonyme à GitHub (la liste publique des versions
// du dépôt). Rien d'autre n'est envoyé ; la personne peut la couper. Les versions publiées sont des préversions
// (« v249-essai ») : l'adresse « latest » de GitHub les ignore, d'où la liste. La page ouverte est construite ici
// à partir du numéro, jamais reprise telle quelle de la réponse.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FM27Reglages;

internal static class MiseAJour
{
    // Numéro de la publication que porte cette fenêtre (à monter à chaque paquet publié)
    internal const int Publication = 255;
    internal const string Lettre = "";

    internal const string Depot = "https://github.com/alexjvsoftware/L-Adjoint-27";
    private const string Api = "https://api.github.com/repos/alexjvsoftware/L-Adjoint-27/releases?per_page=20";

    internal sealed class Sortie
    {
        internal readonly string Tag;
        internal readonly int Numero;
        internal readonly string Lettre;
        internal Sortie(string tag, int numero, string lettre) { Tag = tag; Numero = numero; Lettre = lettre; }
        internal string Page => Depot + "/releases/tag/" + Uri.EscapeDataString(Tag);
        internal string Nom => "v" + Numero + Lettre;
    }

    private static readonly Regex Etiquette = new Regex(@"^v(\d{1,5})([a-z]?)(?:-[A-Za-z0-9.]+)?$", RegexOptions.Compiled);
    private static readonly Regex Tags = new Regex("\"tag_name\"\\s*:\\s*\"([^\"\\\\]{1,60})\"", RegexOptions.Compiled);

    internal static Sortie Lire(string tag)
    {
        var m = Etiquette.Match(tag ?? "");
        return m.Success ? new Sortie(tag, int.Parse(m.Groups[1].Value), m.Groups[2].Value) : null;
    }

    // La plus haute des versions publiées (étiquettes illisibles ignorées)
    internal static Sortie PlusRecente(string json) =>
        Tags.Matches(json ?? "").Cast<Match>().Select(m => Lire(m.Groups[1].Value)).Where(s => s != null)
            .OrderByDescending(s => s.Numero).ThenByDescending(s => s.Lettre, StringComparer.Ordinal).FirstOrDefault();

    internal static bool PlusNeuve(Sortie s, int publication = Publication, string lettre = Lettre) =>
        s != null && (s.Numero > publication || (s.Numero == publication && string.CompareOrdinal(s.Lettre, lettre ?? "") > 0));

    // null : rien de plus neuf, ou pas de réponse (hors ligne, GitHub indisponible) ; jamais d'erreur montrée
    internal static Task<Sortie> Chercher() => Task.Run(() =>
    {
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var demande = (HttpWebRequest)WebRequest.Create(Api);
            demande.UserAgent = "Adjoint27-Reglages";
            demande.Accept = "application/vnd.github+json";
            demande.Timeout = demande.ReadWriteTimeout = 6000;
            using (var reponse = (HttpWebResponse)demande.GetResponse())
            using (var flux = new StreamReader(reponse.GetResponseStream(), Encoding.UTF8))
            {
                var s = PlusRecente(flux.ReadToEnd());
                return PlusNeuve(s) ? s : null;
            }
        }
        catch (Exception e) when (e is WebException || e is IOException || e is NotSupportedException || e is System.Security.SecurityException) { return null; }
    });
}
