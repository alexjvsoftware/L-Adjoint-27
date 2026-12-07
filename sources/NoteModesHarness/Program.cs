using System;
using System.IO;

namespace BepInEx
{
    internal static class Paths
    {
        public static string ConfigPath = AppContext.BaseDirectory;
    }
}

namespace FMAlexjvScoutMt
{
    internal static class Program
    {
        private static int _pass, _fail;

        private static void Check(string id, bool ok, string detail)
        {
            Console.WriteLine($"TEST_{id}\t{(ok ? "PASS" : "FAIL")}\t{detail}");
            if (ok) _pass++; else _fail++;
        }

        // La palette écrite par la fenêtre de réglages, relue par le code du module
        private static void PaletteDeLaFenetre(string dossier)
        {
            BepInEx.Paths.ConfigPath = dossier;
            NoteModes.Load();
            var faux = new System.Collections.Generic.List<string>();
            var lignes = File.ReadAllLines(Path.Combine(dossier, "attendu.tsv"));
            foreach (var ligne in lignes)
            {
                var c = ligne.Split('	');
                string lu = c[0] switch
                {
                    "bande" => NoteModes.Gen(int.Parse(c[1])).ToString(),
                    "gen" => NoteModes.ColorGen(int.Parse(c[1])),
                    "na" => NoteModes.NaColor(double.Parse(c[1])),
                    "seuil" => NoteModes.RgThreshold(c[1]).ToString(),
                    "rg" => NoteModes.RgColor(int.Parse(c[1])),
                    _ => "?",
                };
                if (lu != c[2]) faux.Add(ligne + " (lu " + lu + ")");
            }
            Check("PALETTE_DE_LA_FENETRE", lignes.Length == 65 && faux.Count == 0, lignes.Length + " valeurs ; " + string.Join(" ; ", faux));
        }

        private static int Main(string[] args)
        {
            // Table littérale v137 : NA 14,0 (Gouiri, MT 70) -> bande 85-80 ; NA 17,0 (Haaland) -> 92.
            Check("GEN_GOUIRI", NoteModes.Gen(70) == 80, "Gen(70)=" + NoteModes.Gen(70));
            Check("GEN_SANS_TSV", NoteModes.Gen(85) == 92, "Gen(85)=" + NoteModes.Gen(85));
            Check("GEN_PLAFOND", NoteModes.Gen(100) == 99, "Gen(100)=" + NoteModes.Gen(100));
            Check("GEN_COULEUR", NoteModes.ColorGen(75) == "#61EF00", NoteModes.ColorGen(75));

            NoteModes.Mode = "off";
            Check("OFF_HIDES_NOTE_POT_AND_RG",
                  !NoteModes.ShouldDisplayColumn("note") &&
                  !NoteModes.ShouldDisplayColumn("mmax_p90") &&
                  !NoteModes.ShouldDisplayColumn("rg"),
                  "note=" + NoteModes.ShouldDisplayColumn("note") +
                  " POT=" + NoteModes.ShouldDisplayColumn("mmax_p90") +
                  " RG=" + NoteModes.ShouldDisplayColumn("rg"));
            Check("OFF_HIDES_SCOUT_VALUES",
                  !NoteModes.IsScoutDataEnabled &&
                  float.IsNaN(NoteModes.Display("note", 70)) &&
                  float.IsNaN(NoteModes.Display("mmax_p90", 70)) &&
                  float.IsNaN(NoteModes.Display("rg", 3)) &&
                  NoteModes.FormatValue("note", 70) == string.Empty &&
                  NoteModes.FormatValue("mmax_p90", 70) == string.Empty &&
                  NoteModes.FormatValue("rg", 3) == string.Empty,
                  "formatted values are empty");
            Check("OFF_SORT_KEYS_MISSING",
                  NoteModes.SortKey("rg", 3, out bool offMissing) == 0 && offMissing,
                  "RG sort key missing");
            NoteModes.Mode = "na";
            Check("NA_COLUMNS_AVAILABLE",
                  NoteModes.ShouldDisplayColumn("note") &&
                  NoteModes.ShouldDisplayColumn("mmax_p90") &&
                  NoteModes.ShouldDisplayColumn("rg"),
                  "explicit NA mode");
            Check("NA_TITLES", NoteModes.Title("note", "MT") == "NA" && NoteModes.Title("mmax_p90", "MMAX") == "POT"
                  && NoteModes.Hint("note", "Meta") == "Niveau actuel", NoteModes.Title("note", "MT"));
            NoteModes.EnglishLabels = true;
            bool enNa = NoteModes.Title("note", "MT") == "CUR" && NoteModes.Title("mmax_p90", "MMAX") == "POT" && NoteModes.Title("rg", "RG") == "RNK"
                        && NoteModes.Hint("note", "Meta") == "Current level" && NoteModes.Hint("rg", null).StartsWith("Rank");
            NoteModes.Mode = "gen";
            bool enGen = NoteModes.Title("note", "MT") == "OVR" && NoteModes.Hint("note", "Meta") == "Overall";
            NoteModes.EnglishLabels = false;
            bool frGen = NoteModes.Title("note", "MT") == "GEN" && NoteModes.Title("rg", "RG") == "RG";
            NoteModes.Mode = "na";
            Check("V240_TITRES_ANGLAIS", enNa && enGen && frGen, $"na={enNa} gen={enGen} fr={frGen}");
            // Valeur non arrondie : 70,5 sur 100 = NA 14,1
            Check("NA_FIN_FORMAT", NoteModes.FormatValue("note", 70.5) == "14,1" && NoteModes.FormatNA(71.5) == "14,3",
                  NoteModes.FormatValue("note", 70.5) + " / " + NoteModes.FormatNA(71.5));
            Check("NA_FIN_TRI", NoteModes.SortKey("note", 70.5f, out _) == 141 && NoteModes.SortKey("mmax_p90", 71.5f, out _) == 143,
                  "SortKey(70.5)=" + NoteModes.SortKey("note", 70.5f, out _));
            Check("GEN_SUR_NA_FIN", NoteModes.Gen(70.5) == 81 && NoteModes.Gen(69.5) == 79 && NoteModes.Gen(70) == 80,
                  "Gen(70,5)=" + NoteModes.Gen(70.5) + " Gen(69,5)=" + NoteModes.Gen(69.5));
            bool gaps = true;
            for (int tenths = 10; tenths <= 200; tenths++) gaps &= NoteModes.Gen(tenths / 2.0) >= 10 && NoteModes.Gen(tenths / 2.0) <= 99
                  && (tenths == 10 || NoteModes.Gen(tenths / 2.0) >= NoteModes.Gen((tenths - 1) / 2.0));
            Check("GEN_TOUS_LES_NA", gaps, "NA 1,0 à 20,0 : GEN croissant, sans trou");

            Check("NA_RANG_PRECIS", NoteModes.SortKey("note", 44f, out _) == 88,
                  "SortKey(note,44)=" + NoteModes.SortKey("note", 44f, out _));
            Check("NA_RANG_PRECIS_2", NoteModes.SortKey("note", 62f, out _) == 124,
                  "SortKey(note,62)=" + NoteModes.SortKey("note", 62f, out _));
            Check("NA_ABSENT", NoteModes.SortKey("mmax_p90", float.NaN, out bool missing) == 0 && missing,
                  "absent=" + missing);
            Check("NA_FORMAT_FR", NoteModes.FormatValue("note", 44) == "8,8",
                  "FormatValue(44)=" + NoteModes.FormatValue("note", 44));

            NoteModes.Mode = "gen";
            Check("GEN_RANG", NoteModes.SortKey("note", 70f, out _) == 80,
                  "SortKey(note,70)=" + NoteModes.SortKey("note", 70f, out _));

            // Surcharge optionnelle (v141) : couleurs seules, puis bandes + couleurs, puis repli.
            string overridePath = Path.Combine(AppContext.BaseDirectory, "fm27_notes_display.json");
            string colorsOnly = "{\"schema\":\"fm27-note-display-v1\",\"colors\":{"
                + "\"g90\":\"#123456\",\"g85\":\"#00DA00\",\"g80\":\"#00FF00\","
                + "\"ygFrom\":\"#00FF00\",\"ygTo\":\"#DADA00\",\"g60\":\"#FFFF00\","
                + "\"g50\":\"#EF6C00\",\"g0\":\"#C62828\"}}";
            File.WriteAllText(overridePath, colorsOnly);
            NoteModes.Load();
            Check("OVERRIDE_COLOR", NoteModes.ColorGen(95) == "#123456", NoteModes.ColorGen(95));
            Check("OVERRIDE_GEN_INCHANGE", NoteModes.Gen(70) == 80, "Gen(70)=" + NoteModes.Gen(70));

            // Surcharge NA et RG (pas de POT : POT suit le mode actif).
            string full = colorsOnly.Substring(0, colorsOnly.Length - 1)
                + ",\"naPalette\":[{\"min\":99,\"color\":\"#ABCDEF\"},"
                + "{\"min\":95,\"color\":\"#00DA00\"},{\"min\":85,\"color\":\"#00FF00\"},"
                + "{\"min\":70,\"color\":\"#DADA00\"},{\"min\":50,\"color\":\"#FFFF00\"},"
                + "{\"min\":30,\"color\":\"#FFFFFF\"},{\"min\":0,\"color\":\"#A6A6A6\"}],"
                + "\"rg\":{\"thresholds\":{\"S\":90,\"A\":80,\"B\":60,\"C\":35,\"D\":15},"
                + "\"colors\":{\"S\":\"#112233\",\"A\":\"#00DA00\",\"B\":\"#00FF00\","
                + "\"C\":\"#DADA00\",\"D\":\"#EF6C00\",\"E\":\"#C62828\"}}}";
            File.WriteAllText(overridePath, full);
            NoteModes.Load();
            Check("NA_OVERRIDE", MtContract.ScoutAttributeTextColor(99) == "#ABCDEF",
                  MtContract.ScoutAttributeTextColor(99));
            Check("RG_OVERRIDE", MtContract.RgAttributeTextColor(5) == "#112233",
                  MtContract.RgAttributeTextColor(5));
            Check("RG_SEUIL", NoteModes.RgThreshold("S") == 90,
                  "S=" + NoteModes.RgThreshold("S"));

            string bands = string.Join(";", new[] {
                "(18,20,95,99)","(16,17.9,90,94)","(15,15.9,85,89)","(14,14.9,60,64)",
                "(13,13.9,75,79)","(12,12.9,70,74)","(11,11.9,65,69)","(10,10.9,60,65)",
                "(9,9.9,55,59)","(8,8.9,50,54)","(7,7.9,45,49)","(6,6.9,40,45)",
                "(5,5.9,35,39)","(4,4.9,30,34)","(3,3.9,25,29)","(2,2.9,20,25)",
                "(1,1.9,15,19)","(0,0.9,10,14)" });
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"schema\":\"fm27-note-display-v1\",\"genBands\":[");
            bool first = true;
            foreach (var b in bands.Split(';'))
            {
                var p = b.Trim('(', ')').Split(',');
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"naLo\":").Append(p[0]).Append(",\"naHi\":").Append(p[1])
                  .Append(",\"genLo\":").Append(p[2]).Append(",\"genHi\":").Append(p[3]).Append('}');
            }
            sb.Append("],");
            string colPart = colorsOnly.Substring(colorsOnly.IndexOf("\"colors\""));
            sb.Append(colPart.Substring(0, colPart.Length - 1));
            sb.Append('}');
            File.WriteAllText(overridePath, sb.ToString());
            NoteModes.Load();
            Check("OVERRIDE_BANDE", NoteModes.Gen(70) == 60, "Gen(70)=" + NoteModes.Gen(70));

            File.Delete(overridePath);
            NoteModes.Load();
            Check("REPLI_BANDE", NoteModes.Gen(70) == 80, "Gen(70)=" + NoteModes.Gen(70));
            Check("REPLI_COULEUR", NoteModes.ColorGen(75) == "#61EF00", NoteModes.ColorGen(75));

            string originalConfigPath = BepInEx.Paths.ConfigPath;
            string mt3TestDir = Path.Combine(Path.GetTempPath(), "notemodes-mt3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(mt3TestDir);
            try
            {
                BepInEx.Paths.ConfigPath = mt3TestDir;
                string tsvPath = Path.Combine(mt3TestDir, "fm27_notes.tsv");
                File.WriteAllText(tsvPath,
                    "index\tnote\tmmax_p90\trg\tmt_raw\n1\t74\t80\t2\t74\n2\t85\t\t2\t85\n");
                NoteModes.Bind(MtRepository.Load(tsvPath, ""));
                NoteModes.Load();
                Check("MISSING_MODE_DEFAULTS_OFF", NoteModes.Mode == "off", "mode=" + NoteModes.Mode);

                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=mt\nmt_engine=ultime\n");
                NoteModes.Load();
                Check("OLD_MT_MODE_GIVES_NA", NoteModes.Mode == "na", "mode=" + NoteModes.Mode);

                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=NA /20\nmt_engine=ultime\n");
                NoteModes.Load();
                Check("LEGACY_NA_MODE_NORMALIZED", NoteModes.Mode == "na", "mode=" + NoteModes.Mode);

                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=unknown\nmt_engine=ultime\n");
                NoteModes.Load();
                Check("INVALID_MODE_DEFAULTS_OFF", NoteModes.Mode == "off", "mode=" + NoteModes.Mode);

                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=gen\nmt_engine=mt3\n");
                NoteModes.Load();
                Check("MT3_GEN_CHAMP_HAUSSE", NoteModes.FormatValue("note", 74, 1) == "92",
                      "field top=" + NoteModes.FormatValue("note", 74, 1));
                Check("MT3_GEN_TRI_COHERENT", NoteModes.SortKey("note", 74f, out _, 1) == 92,
                      "sort=" + NoteModes.SortKey("note", 74f, out _, 1));
                Check("MT3_GEN_COULEUR_COHERENTE",
                      NoteModes.Color("note", 74, 1) == NoteModes.ColorGen(92),
                      NoteModes.Color("note", 74, 1));
                Check("MT3_GEN_GK_INCHANGE", NoteModes.FormatValue("note", 85, 2) == "92",
                      "goalkeeper=" + NoteModes.FormatValue("note", 85, 2));
                Check("MT3_GEN_POT_INCHANGE", NoteModes.FormatValue("mmax_p90", 74, 1) == "84",
                      "POT=" + NoteModes.FormatValue("mmax_p90", 74, 1));
                NoteModes.Mode = "na";
                Check("MT3_NA_INCHANGE", Math.Abs(NoteModes.Display("note", 74f, 1) - 14.8f) < 0.001f,
                      "NA=" + NoteModes.Display("note", 74f, 1));

                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=gen\nmt_engine=v1\n");
                NoteModes.Load();
                Check("V1_GEN_INCHANGE", NoteModes.FormatValue("note", 74, 1) == "84",
                      "v1=" + NoteModes.FormatValue("note", 74, 1));
                File.WriteAllText(Path.Combine(mt3TestDir, "fm27explorer_colonne.txt"),
                    "note_mode=gen\nmt_engine=ultime\n");
                NoteModes.Load();
                Check("ULTIME_GEN_INCHANGE", NoteModes.FormatValue("note", 74, 1) == "84",
                      "ultime=" + NoteModes.FormatValue("note", 74, 1));

                // v220 : un fichier pris par un autre programme ne remet plus rien à zéro
                string colonnes = Path.Combine(mt3TestDir, "fm27explorer_colonne.txt");
                string palette = Path.Combine(mt3TestDir, "fm27_notes_display.json");
                File.WriteAllText(palette, sb.ToString());
                Check("LECTURE_COMPLETE", NoteModes.Load() && NoteModes.Mode == "gen" && NoteModes.Gen(70) == 60, "Gen(70)=" + NoteModes.Gen(70));
                File.Delete(palette);
                File.WriteAllText(palette, sb.ToString());
                using (new FileStream(colonnes, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Check("REGLAGES_PRIS_MODE_GARDE", !NoteModes.Load() && NoteModes.Mode == "gen" && NoteModes.Gen(70) == 60, "mode=" + NoteModes.Mode);
                using (new FileStream(palette, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Check("COULEURS_PRISES_GARDEES", !NoteModes.Load() && NoteModes.Mode == "gen" && NoteModes.Gen(70) == 60, "Gen(70)=" + NoteModes.Gen(70));
                using (new FileStream(colonnes, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    Check("REGLAGES_EN_ECRITURE_LUS", NoteModes.Load() && NoteModes.Mode == "gen", "mode=" + NoteModes.Mode);
                File.Delete(palette);
                Check("COULEURS_ABSENTES_ORIGINE", NoteModes.Load() && NoteModes.Gen(70) == 80, "Gen(70)=" + NoteModes.Gen(70));
            }
            finally
            {
                NoteModes.Bind(MtRepository.Empty);
                BepInEx.Paths.ConfigPath = originalConfigPath;
                Directory.Delete(mt3TestDir, true);
            }

            if (args.Length > 0) PaletteDeLaFenetre(args[0]);

            Console.WriteLine($"HARNESS pass={_pass} fail={_fail}");
            return _fail == 0 ? 0 : 1;
        }
    }
}
