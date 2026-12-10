// « Installer Adjoint 27 » : une fenêtre, deux boutons. Avec des arguments, sans fenêtre (pour les essais) :
//   --installer | --retirer [--tout]  --jeu <dossier>  [--documents <dossier>]
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Installer L'Adjoint 27")]
[assembly: AssemblyProduct("L'Adjoint 27")]
[assembly: AssemblyDescription("Mod non officiel pour Football Manager 27 / unofficial mod")]
[assembly: AssemblyVersion("2.45.0.0")]
[assembly: AssemblyFileVersion("2.45.0.0")]

namespace Adjoint27Installateur
{
    internal static class Programme
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Fenetre());
                return 0;
            }
            try { Console.OutputEncoding = Encoding.UTF8; } catch (IOException) { }   // lancé sans console
            try
            {
                Func<string, string> valeur = nom =>
                {
                    int i = Array.IndexOf(args, nom);
                    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
                };
                var jeu = valeur("--jeu");
                if (args.Contains("--retirer")) Moteur.Retirer(jeu, args.Contains("--tout"), Console.WriteLine);
                else if (args.Contains("--installer")) Moteur.Installer(jeu, valeur("--documents"), Console.WriteLine);
                else return 2;
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
                return 1;
            }
        }
    }

    internal sealed class Fenetre : Form
    {
        private readonly TextBox _jeu = new TextBox { Dock = DockStyle.Fill };
        private readonly TextBox _journal = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        private readonly Button _installer = Bouton(Langue.T("Installer", "Install"));
        private readonly Button _retirer = Bouton(Langue.T("Retirer le mod", "Remove the mod"));
        private readonly Button _parcourir = Bouton(Langue.T("Parcourir…", "Browse…"));
        private readonly CheckBox _tout = new CheckBox { AutoSize = true, Text = Langue.T("En retirant, effacer aussi mes réglages et mes notes", "When removing, also delete my settings and ratings") };

        private readonly Button _fermer = Bouton(Langue.T("Fermer", "Close"));
        private readonly Label _etat = Texte("");
        private readonly ProgressBar _barre = new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, Visible = false };

        // Taille réglée à la main selon l'échelle de Windows : la mise à l'échelle automatique n'agrandissait
        // pas la fenêtre (à 200 %, la zone des messages était écrasée et la fin ne se voyait pas)
        private static readonly float Facteur = LireFacteur();
        private static float LireFacteur() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
        private static int E(int valeur) { return (int)Math.Round(valeur * Facteur); }

        private static Button Bouton(string texte) { return new Button { Text = texte, AutoSize = true, Padding = new Padding(E(10), E(3), E(10), E(3)) }; }

        private static Label Texte(string texte) { return new Label { Text = texte, AutoSize = true, MaximumSize = new Size(E(520), 0), Margin = new Padding(E(3), E(3), E(3), E(8)) }; }

        internal Fenetre()
        {
            Text = Langue.T("L'Adjoint 27 — Installation", "L'Adjoint 27 — Setup");
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(E(640), E(540));
            MinimumSize = new Size(E(580), E(520));
            StartPosition = FormStartPosition.CenterScreen;

            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(E(14)) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // Chaque contrôle a sa ligne fixe : sinon un contrôle caché fait remonter les suivants
            var rang = 0;
            Action<Control> ligne = c => { page.RowStyles.Add(new RowStyle(SizeType.AutoSize)); page.Controls.Add(c, 0, rang++); page.SetColumnSpan(c, 2); };

            ligne(Texte(Langue.T("Mod non officiel, sans lien avec Sports Interactive ni SEGA. Le contrat de licence du jeu limite la modification : vous l'installez à vos risques. Copiez vos sauvegardes avant.",
                                 "Unofficial mod, not affiliated with Sports Interactive or SEGA. The game's licence agreement restricts modification: you install it at your own risk. Back up your saves first.")));
            ligne(Texte(Langue.T("Dossier du jeu (celui qui contient fm.exe), jeu fermé :", "Game folder (the one with fm.exe), game closed:")));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(_jeu, 0, rang);
            page.Controls.Add(_parcourir, 1, rang++);

            var boutons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, E(8), 0, 0) };
            boutons.Controls.Add(_installer);
            boutons.Controls.Add(_retirer);
            boutons.Controls.Add(_fermer);
            _fermer.Visible = false;
            _fermer.Click += (s, e) => Close();
            ligne(boutons);
            ligne(_tout);
            _etat.Font = new Font(Font, FontStyle.Bold);
            _etat.Margin = new Padding(E(3), E(12), E(3), E(4));
            _etat.Visible = false;
            ligne(_etat);
            _barre.Height = E(14);
            ligne(_barre);
            _journal.MinimumSize = new Size(0, E(110));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(_journal, 0, rang);
            page.SetColumnSpan(_journal, 2);
            Controls.Add(page);
            AcceptButton = _installer;

            _parcourir.Click += (s, e) => Choisir();
            _installer.Click += (s, e) => { var jeu = _jeu.Text; Faire(false, dire => Moteur.Installer(jeu, null, dire)); };
            _retirer.Click += (s, e) =>
            {
                var jeu = _jeu.Text;
                var tout = _tout.Checked;
                if (MessageBox.Show(this, Langue.T("Retirer L'Adjoint 27 de ce dossier ?\n", "Remove L'Adjoint 27 from this folder?\n") + jeu, Text,
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Faire(true, dire => Moteur.Retirer(jeu, tout, dire));
            };

            var trouves = Moteur.TrouverJeux();
            if (trouves.Count > 0) _jeu.Text = trouves[0];
            Dire(trouves.Count == 1 ? Langue.T("Jeu trouvé. Cliquez sur « Installer ».", "Game found. Click \"Install\".")
               : trouves.Count > 1 ? Langue.T("Plusieurs jeux trouvés, vérifiez le dossier : ", "Several games found, check the folder: ") + string.Join(" ; ", trouves)
               : Langue.T("Jeu non trouvé : cliquez sur « Parcourir… » et choisissez fm.exe.", "Game not found: click \"Browse…\" and pick fm.exe."));
        }

        private void Choisir()
        {
            using (var d = new OpenFileDialog { Filter = "fm.exe|fm.exe", Title = Langue.T("Choisissez fm.exe dans le dossier du jeu", "Pick fm.exe in the game folder") })
                if (d.ShowDialog(this) == DialogResult.OK) _jeu.Text = Path.GetDirectoryName(d.FileName);
        }

        private void Dire(string ligne) { _journal.AppendText(ligne + Environment.NewLine); }

        private bool _occupe;

        private async void Faire(bool retrait, Action<Action<string>> travail)
        {
            Occuper(true);
            _journal.Clear();
            Avancement(retrait);
            var reussi = false;
            Action<string> dire = l => BeginInvoke((Action)(() => Dire(l)));
            try { await Task.Run(() => travail(dire)); reussi = true; }
            catch (Refus r) { Dire(r.Message); }
            catch (UnauthorizedAccessException e)
            {
                Dire(Langue.T("Windows refuse d'écrire ici : clic droit sur l'installateur, « Exécuter en tant qu'administrateur ». ",
                              "Windows denies writing here: right-click the installer, \"Run as administrator\". ") + e.Message);
            }
            catch (Exception e) { Dire(e.Message); }
            finally { Occuper(false); }
            // après les derniers messages envoyés par le travail
            BeginInvoke((Action)(() => Fin(retrait, reussi)));
        }

        private void Avancement(bool retrait)
        {
            _etat.Text = retrait ? Langue.T("Retrait en cours, patientez…", "Removing, please wait…")
                                 : Langue.T("Installation en cours, patientez : cela peut prendre quelques minutes.", "Installing, please wait: this can take a few minutes.");
            _etat.ForeColor = SystemColors.ControlText;
            _etat.Visible = _barre.Visible = true;
            _fermer.Visible = false;
        }

        private void Fin(bool retrait, bool reussi)
        {
            _barre.Visible = false;
            _etat.ForeColor = reussi ? Color.DarkGreen : Color.Firebrick;
            _etat.Text = !reussi ? Langue.T("Ça n'a pas abouti : lisez le message ci-dessous.", "It did not complete: read the message below.")
                       : retrait ? Langue.T("✔ Retrait terminé. Vous pouvez fermer cette fenêtre.", "✔ Removed. You can close this window.")
                       : Langue.T("✔ Installation terminée. Vous pouvez fermer cette fenêtre.", "✔ Installation complete. You can close this window.");
            _fermer.Visible = reussi;
            if (reussi) { AcceptButton = _fermer; _fermer.Focus(); }
            else AcceptButton = _installer;
        }

        private void Occuper(bool occupe)
        {
            _occupe = occupe;
            _installer.Enabled = _retirer.Enabled = _parcourir.Enabled = _jeu.Enabled = !occupe;
            UseWaitCursor = occupe;
        }

        // Petit écran : la fenêtre ne dépasse pas la zone visible
        protected override void OnLoad(EventArgs e)
        {
            var zone = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, zone.Width), Math.Min(MinimumSize.Height, zone.Height));
            Size = new Size(Math.Min(Width, zone.Width), Math.Min(Height, zone.Height));
            base.OnLoad(e);
            CenterToScreen();
        }

        // Fermer au milieu d'une copie laisserait une installation à moitié faite
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_occupe && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
