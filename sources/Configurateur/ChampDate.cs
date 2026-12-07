// Champ de date à saisir chiffre par chiffre (v241c) : « __/__/____ », les barres sont déjà là, seuls les chiffres se tapent.
// Affichage JJ/MM/AAAA comme l'onglet État ; les fichiers gardent AAAA-MM-JJ (Iso).
using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace FM27Reglages;

internal sealed class ChampDate : MaskedTextBox
{
    internal const string Format = "dd/MM/yyyy";

    internal ChampDate()
    {
        Mask = "00/00/0000";
        PromptChar = '_';
        Culture = CultureInfo.InvariantCulture;
        TextAlign = HorizontalAlignment.Center;
        Width = Echelle.E(100);
        HidePromptOnLeave = false;
        InsertKeyMode = InsertKeyMode.Overwrite;
    }

    // Texte tel qu'affiché (« 03/08/2026 », ou avec des « _ » tant qu'il n'est pas complet)
    private string Affiche => Text;

    // La date saisie ; null si le champ est vide, incomplet ou impossible (31/02/2026)
    internal DateTime? Valeur
    {
        get => DateTime.TryParseExact(Affiche, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
        set => Text = value.HasValue ? value.Value.ToString(Format, CultureInfo.InvariantCulture) : "";
    }

    // Même date au format des fichiers (AAAA-MM-JJ) ; "" si la saisie n'est pas une date
    internal string Iso
    {
        get => Valeur.HasValue ? Valeur.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        set => Valeur = DateTime.TryParseExact((value ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
    }

    // Champ commencé mais qui n'est pas une date : à signaler
    internal bool Incomplet => Valeur == null && MaskedTextProvider != null && MaskedTextProvider.AssignedEditPositionCount > 0;

    // v241f : « 30/7/2026 » tapé comme on l'écrit : un chiffre seul suivi d'une barre (ou d'un point, d'un tiret, d'une espace) devient « 07 ».
    // Texte quelconque -> les 8 chiffres JJMMAAAA ; "" si ce n'est pas une date écrite en jour, mois, année (ou année-mois-jour).
    internal static string Chiffres(string brut)
    {
        var morceaux = new List<string>();
        var courant = new System.Text.StringBuilder();
        foreach (char c in (brut ?? "").Trim())
        {
            if (char.IsDigit(c)) courant.Append(c);
            else if (c == '/' || c == '.' || c == '-' || c == ' ') { if (courant.Length > 0) { morceaux.Add(courant.ToString()); courant.Clear(); } }
            else return "";
        }
        if (courant.Length > 0) morceaux.Add(courant.ToString());
        if (morceaux.Count != 3) return "";
        string j = morceaux[0], m = morceaux[1], a = morceaux[2];
        if (j.Length == 4) { var t = j; j = a; a = t; }   // année-mois-jour
        if (j.Length < 1 || j.Length > 2 || m.Length < 1 || m.Length > 2) return "";
        if (a.Length == 2) a = "20" + a;
        if (a.Length != 4) return "";
        return j.PadLeft(2, '0') + m.PadLeft(2, '0') + a;
    }

    // Séparateur tapé : complète le segment en cours (7 -> 07) et passe au suivant
    internal void Separateur()
    {
        var parties = Text.Split('/').Select(s => s.Replace("_", "").Trim()).ToArray();
        int p = SelectionStart;
        int segment = p <= 2 ? 0 : p <= 5 ? 1 : 2;
        if (segment > 1 || parties.Length < 3 || parties[segment].Length == 0) return;
        if (parties[segment].Length == 1) parties[segment] = "0" + parties[segment];
        var chiffres = string.Concat(parties.Take(segment + 1));
        Text = chiffres;
        Select(segment == 0 ? 3 : 6, 0);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (e.KeyChar == '/' || e.KeyChar == '.' || e.KeyChar == '-' || e.KeyChar == ' ') { e.Handled = true; Separateur(); return; }
        base.OnKeyPress(e);
    }

    // Collage « 30/7/2026 », « 30.07.26 » ou « 2026-07-30 » : remis en JJ/MM/AAAA
    protected override bool ProcessCmdKey(ref Message msg, Keys touches)
    {
        if (touches == (Keys.Control | Keys.V) || touches == (Keys.Shift | Keys.Insert))
        {
            string c = Clipboard.ContainsText() ? Chiffres(Clipboard.GetText()) : "";
            if (c.Length == 8) { Text = c; return true; }
        }
        return base.ProcessCmdKey(ref msg, touches);
    }

    // Au clic dans un champ vide, la saisie commence au début
    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        BeginInvoke(new Action(() => { if (!IsDisposed && Valeur == null && MaskedTextProvider.AssignedEditPositionCount == 0) Select(0, 0); }));
    }
}
