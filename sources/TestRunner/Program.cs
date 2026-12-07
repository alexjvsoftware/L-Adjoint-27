// Banc de tests MT - STEP 2 reprise autoritaire.
//
// Aucune reference compile-time au produit : le banc charge le DLL construit et
// exerce les types par reflexion. C'est ce qui rend les tests VERITABLEMENT ROUGES
// sur la base 17d58a56 (types absents => echec comportemental, pas erreur de compilation).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MtTestRunner;

internal static class Program
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic |
                                     BindingFlags.Static | BindingFlags.Instance;

    private static Assembly _asm;
    private static readonly List<Assembly> Assemblies = new();
    private static string _repoRoot;
    private static readonly List<(string Area, string Name, Func<string> Body)> Tests = new();
    private static readonly StringBuilder Report = new();

    private static int Main(string[] args)
    {
        var dll = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("MT_PLUGIN_DLL");
        var outPath = args.Length > 1 ? args[1] : Environment.GetEnvironmentVariable("MT_TEST_OUTPUT");
        _repoRoot = args.Length > 2 ? args[2] : Environment.GetEnvironmentVariable("MT_REPO_ROOT");
        var missionDll = Environment.GetEnvironmentVariable("MT_MISSION_DLL");

        if (string.IsNullOrEmpty(dll) || !File.Exists(dll))
        {
            Console.Error.WriteLine("MT_TEST_FATAL plugin DLL not found: " + dll);
            return 2;
        }

        try
        {
            _asm = Assembly.LoadFrom(dll);
            Assemblies.Add(_asm);
            if (!string.IsNullOrWhiteSpace(missionDll))
            {
                if (!File.Exists(missionDll))
                {
                    Console.Error.WriteLine("MT_TEST_FATAL Mission1 DLL not found: " + missionDll);
                    return 2;
                }
                Assemblies.Add(Assembly.LoadFrom(missionDll));
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MT_TEST_FATAL load failed: " + ex.Message);
            return 2;
        }

        RegisterAll();

        int pass = 0, fail = 0;
        Line("MT_TEST_HARNESS plugin=" + Path.GetFileName(dll));
        Line("MT_TEST_HARNESS plugin_sha256=" + Sha256Of(dll));
        if (!string.IsNullOrWhiteSpace(missionDll))
        {
            Line("MT_TEST_HARNESS mission1=" + Path.GetFileName(missionDll));
            Line("MT_TEST_HARNESS mission1_sha256=" + Sha256Of(missionDll));
        }
        Line("MT_TEST_HARNESS test_count=" + Tests.Count.ToString(CultureInfo.InvariantCulture));
        Line("MT_TEST_HARNESS repo_root=" + (_repoRoot ?? "ABSENT"));
        Line("");

        foreach (var (area, name, body) in Tests)
        {
            string detail;
            try
            {
                detail = body();
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException tie && tie.InnerException != null
                    ? tie.InnerException : ex;
                detail = "EXCEPTION " + inner.GetType().Name + ": " + OneLine(inner.Message);
            }

            if (detail == null)
            {
                pass++;
                Line($"TEST {area}//{name} PASS");
            }
            else
            {
                fail++;
                Line($"TEST {area}//{name} FAIL {detail}");
            }
        }

        Line("");
        Line($"MT_TEST_SUMMARY total={Tests.Count} pass={pass} fail={fail}");
        Line(fail == 0 ? "MT_TEST_RESULT=PASS" : "MT_TEST_RESULT=FAIL");

        if (!string.IsNullOrEmpty(outPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, Report.ToString(), new UTF8Encoding(false));
        }

        return fail == 0 ? 0 : 1;
    }

    private static void Line(string s)
    {
        Console.WriteLine(s);
        Report.AppendLine(s);
    }

    private static string OneLine(string s)
        => (s ?? "").Replace("\r", " ").Replace("\n", " ");

    // ------------------------------------------------------------------
    // Reflection helpers
    // ------------------------------------------------------------------

    private static Type Ty(string name)
    {
        var t = FindType(name);
        if (t == null) throw new Exception("MISSING_TYPE:" + name);
        return t;
    }

    private static Type FindType(string name)
        => Assemblies.Select(assembly => assembly.GetType(name, false)).FirstOrDefault(type => type != null);

    private static MethodInfo M(string type, string name, params Type[] sig)
    {
        var t = Ty(type);
        foreach (var m in t.GetMethods(Any))
        {
            if (m.Name != name) continue;
            var ps = m.GetParameters();
            if (ps.Length != sig.Length) continue;
            bool ok = true;
            for (int i = 0; i < ps.Length; i++)
                if (!Compatible(ps[i].ParameterType, sig[i])) { ok = false; break; }
            if (ok) return m;
        }
        throw new Exception($"MISSING_METHOD:{type}.{name}/{sig.Length}");
    }

    private static bool Compatible(Type param, Type wanted)
    {
        if (param == wanted) return true;
        if (wanted == typeof(object)) return true;
        if (param.IsAssignableFrom(wanted)) return true;
        return false;
    }

    private static object Call(string type, string name, Type[] sig, params object[] args)
        => M(type, name, sig).Invoke(null, args);

    private static object CallOn(object instance, string name, Type[] sig, params object[] args)
        => M(instance.GetType().FullName, name, sig).Invoke(instance, args);

    private static object Prop(object target, string name)
    {
        var t = target.GetType();
        var p = t.GetProperty(name, Any);
        if (p == null) throw new Exception("MISSING_PROPERTY:" + t.Name + "." + name);
        return p.GetValue(target);
    }

    private static void SetProp(object target, string name, object value)
    {
        var p = target.GetType().GetProperty(name, Any);
        if (p == null) throw new Exception("MISSING_PROPERTY:" + target.GetType().Name + "." + name);
        p.SetValue(target, value);
    }

    private static object New(string type, params object[] args)
        => Activator.CreateInstance(Ty(type), args);

    private static object Band(string name) => Enum.Parse(Ty("FMAlexjvScoutMt.MtBand"), name);
    private static object Surface(string name) => Enum.Parse(Ty("FMAlexjvScoutMt.MtSurface"), name);

    private static object Thresholds(int p99, int p95, int p80, int p50, int p20)
        => New("FMAlexjvScoutMt.MtThresholds", p99, p95, p80, p50, p20);

    private static object ValidMetadata(int p99 = 67, int p95 = 61, int p80 = 55,
        int p50 = 48, int p20 = 41, string sha = null, int count = 5)
    {
        var m = New("FMAlexjvScoutMt.MtMetadata");
        SetProp(m, "Schema", "mt-v2-thresholds");
        SetProp(m, "TsvSha256", sha ?? new string('a', 64));
        SetProp(m, "PlayerCount", count);
        SetProp(m, "P99", p99);
        SetProp(m, "P95", p95);
        SetProp(m, "P80", p80);
        SetProp(m, "P50", p50);
        SetProp(m, "P20", p20);
        SetProp(m, "TiePolicy", "NEAREST_RANK_ASC");
        SetProp(m, "GeneratedAtUtc", "2026-11-20T00:00:00Z");
        SetProp(m, "ModelVersion", "MT_V1");
        SetProp(m, "IsValid", true);
        SetProp(m, "Diagnostic", "");
        return m;
    }

    private static string MetaJson(string schema = "mt-v2-thresholds", string sha = null,
        int count = 5, int p99 = 67, int p95 = 61, int p80 = 55, int p50 = 48, int p20 = 41,
        string tie = "NEAREST_RANK_ASC", string generated = "2026-11-20T00:00:00Z",
        string model = "MT_V1", bool omitSchema = false, bool omitP99 = false, bool omitModel = false)
    {
        sha ??= new string('a', 64);
        var parts = new List<string>();
        if (!omitSchema) parts.Add($"\"schema\":\"{schema}\"");
        parts.Add($"\"tsvSha256\":\"{sha}\"");
        parts.Add($"\"playerCount\":{count}");
        if (!omitP99) parts.Add($"\"p99\":{p99}");
        parts.Add($"\"p95\":{p95}");
        parts.Add($"\"p80\":{p80}");
        parts.Add($"\"p50\":{p50}");
        parts.Add($"\"p20\":{p20}");
        parts.Add($"\"tiePolicy\":\"{tie}\"");
        parts.Add($"\"generatedAtUtc\":\"{generated}\"");
        if (!omitModel) parts.Add($"\"modelVersion\":\"{model}\"");
        return "{" + string.Join(",", parts) + "}";
    }

    private static (bool ok, object meta, string diag) Parse(string json)
    {
        var m = M("FMAlexjvScoutMt.MtContract", "TryParseMetadata",
            typeof(string), typeof(object), typeof(object));
        var ps = m.GetParameters();
        var args = new object[] { json, null, null };
        bool ok = (bool)m.Invoke(null, args);
        return (ok, args[1], args[2] as string);
    }

    private static (bool ok, string color, string diag) ResolveColor(int? mt, object meta, string surface)
    {
        var m = M("FMAlexjvScoutMt.MtContract", "TryResolveColor",
            typeof(int?), typeof(object), typeof(object), typeof(object), typeof(object));
        var args = new object[] { mt, meta, Surface(surface), null, null };
        bool ok = (bool)m.Invoke(null, args);
        return (ok, args[3] as string, args[4] as string);
    }

    private static int[] Percentiles(int[] values)
        => (int[])Call("FMAlexjvScoutMt.MtContract", "ComputePercentiles", new[] { typeof(int[]) }, values);

    private static object Repo(string tsv, string meta)
        => Call("FMAlexjvScoutMt.MtRepository", "Load", new[] { typeof(string), typeof(string) }, tsv, meta);

    private static string Sha256Of(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var fs = File.OpenRead(path);
        return string.Concat(sha.ComputeHash(fs).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    }

    private static void Expect(bool cond, string message)
    {
        if (!cond) throw new Exception(message);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mt-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static (string tsv, string meta, string dir) Fixture(string metaJson, bool writeMeta = true)
    {
        var dir = TempDir();
        var tsv = Path.Combine(dir, "fm27_notes.tsv");
        File.WriteAllText(tsv, "index\tnote\n100\t55\n101\t70\n102\t30\n103\t88\n104\t40\n");
        var meta = Path.Combine(dir, "fm27_notes.meta.json");
        if (writeMeta) File.WriteAllText(meta, metaJson);
        return (tsv, meta, dir);
    }

    private static string Source(string relative)
    {
        if (string.IsNullOrEmpty(_repoRoot))
            throw new Exception("MT_REPO_ROOT absent");
        var p = Path.Combine(_repoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(p) && relative.StartsWith("src/", StringComparison.Ordinal))
            p = Path.Combine(_repoRoot, relative.Substring(4).Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(p)) throw new Exception("MISSING_SOURCE:" + relative);
        return File.ReadAllText(p);
    }

    private static string ActiveTsvPath
        => Environment.GetEnvironmentVariable("MT_ACTIVE_TSV");

    private static string ActiveMetaPath
        => Environment.GetEnvironmentVariable("MT_ACTIVE_META");

    // ------------------------------------------------------------------
    // Tests
    // ------------------------------------------------------------------

    private static void RegisterAll()
    {
        void T(string area, string name, Func<string> body) => Tests.Add((area, name, body));

        // ---------- Percentiles ----------
        T("PCT", "nearest_rank_small_1_to_10", () =>
        {
            var got = Percentiles(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
            Expect(got.SequenceEqual(new[] { 10, 10, 8, 5, 2 }),
                "attendu [10,10,8,5,2] obtenu [" + string.Join(",", got) + "]");
            return null;
        });

        if (!string.IsNullOrWhiteSpace(ActiveTsvPath) || !string.IsNullOrWhiteSpace(ActiveMetaPath))
        {
            T("REPO", "configured_active_tsv_metadata_contract", () =>
            {
                Expect(!string.IsNullOrWhiteSpace(ActiveTsvPath), "MT_ACTIVE_TSV requis");
                Expect(!string.IsNullOrWhiteSpace(ActiveMetaPath), "MT_ACTIVE_META requis");
                Expect(File.Exists(ActiveTsvPath), "TSV actif absent: " + ActiveTsvPath);
                Expect(File.Exists(ActiveMetaPath), "métadonnées actives absentes: " + ActiveMetaPath);
                var repo = Repo(ActiveTsvPath, ActiveMetaPath);
                Expect((bool)Prop(repo, "ValuesValid"), "notes invalides: " + Prop(repo, "Diagnostic"));
                Expect((bool)Prop(repo, "ColorValid"), "métadonnées invalides: " + Prop(repo, "Diagnostic"));
                var count = (int)Prop(repo, "PlayerCount");
                Expect(count > 0, "aucune note active");
                Expect((int)Prop(Prop(repo, "Metadata"), "PlayerCount") == count,
                    "compte metadata différent du TSV");
                return null;
            });
        }

        T("PCT", "ties_nearest_rank_ascending", () =>
        {
            var got = Percentiles(new[] { 5, 5, 5, 5 });
            Expect(got.All(v => v == 5), "obtenu [" + string.Join(",", got) + "]");
            return null;
        });

        T("PCT", "single_value", () =>
        {
            var got = Percentiles(new[] { 42 });
            Expect(got.All(v => v == 42), "obtenu [" + string.Join(",", got) + "]");
            return null;
        });

        T("PCT", "empty_rejected", () =>
        {
            Ty("FMAlexjvScoutMt.MtContract");
            try
            {
                Percentiles(Array.Empty<int>());
            }
            catch (Exception)
            {
                return null;
            }
            return "un tableau vide doit être refusé";
        });

        // ---------- Bandes ----------
        T("BAND", "at_p99_is_top1", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 67, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Top1")), "obtenu " + b);
            return null;
        });

        T("BAND", "below_p99_is_top5", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 66, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Top5")), "obtenu " + b);
            return null;
        });

        T("BAND", "at_p95_is_top5", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 61, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Top5")), "obtenu " + b);
            return null;
        });

        T("BAND", "just_below_p95_is_not_top5", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 60, Thresholds(67, 61, 55, 48, 41));
            Expect(!Equals(b, Band("Top5")), "60 ne doit pas être Top5 (mutation p95-1)");
            return null;
        });

        T("BAND", "at_p80_is_top20", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 55, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Top20")), "obtenu " + b);
            return null;
        });

        T("BAND", "just_below_p80_is_not_top20", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 54, Thresholds(67, 61, 55, 48, 41));
            Expect(!Equals(b, Band("Top20")), "54 ne doit pas être Top20 (mutation p80-1)");
            return null;
        });

        T("BAND", "at_p50_is_middle", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 48, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Middle")), "obtenu " + b);
            return null;
        });

        T("BAND", "just_below_p50_is_not_middle", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 47, Thresholds(67, 61, 55, 48, 41));
            Expect(!Equals(b, Band("Middle")), "47 ne doit pas être Middle (mutation p50-1)");
            return null;
        });

        T("BAND", "at_p20_is_lower", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 41, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Lower")), "obtenu " + b);
            return null;
        });

        T("BAND", "below_p20_is_bottom20", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 40, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Bottom20")), "obtenu " + b);
            return null;
        });

        T("BAND", "null_value_is_missing", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int?), typeof(object) }, null, Thresholds(67, 61, 55, 48, 41));
            Expect(Equals(b, Band("Missing")), "obtenu " + b);
            return null;
        });

        T("BAND", "null_thresholds_fail_closed", () =>
        {
            var b = Call("FMAlexjvScoutMt.MtContract", "GetMtVisualBand",
                new[] { typeof(int), typeof(object) }, 80, null);
            Expect(Equals(b, Band("Missing")), "obtenu " + b);
            return null;
        });

        // ---------- Couleurs ----------
        T("COLOR", "missing_band_has_no_color", () =>
        {
            var c = Call("FMAlexjvScoutMt.MtContract", "MtStyleColor",
                new[] { typeof(object), typeof(object) }, Band("Missing"), Surface("TableColumn"));
            Expect(c == null, "obtenu " + c);
            return null;
        });

        T("COLOR", "bands_are_distinct", () =>
        {
            var names = new[] { "Top1", "Top5", "Top20", "Middle", "Lower", "Bottom20" };
            var colors = names.Select(n => (string)Call("FMAlexjvScoutMt.MtContract", "MtStyleColor",
                new[] { typeof(object), typeof(object) }, Band(n), Surface("TableColumn"))).ToList();
            Expect(colors.All(c => !string.IsNullOrEmpty(c)), "couleur nulle");
            Expect(colors.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 6,
                "couleurs non distinctes: " + string.Join(",", colors));
            return null;
        });

        T("COLOR", "badge_alpha_differs_from_table", () =>
        {
            var table = (string)Call("FMAlexjvScoutMt.MtContract", "MtStyleColor",
                new[] { typeof(object), typeof(object) }, Band("Top1"), Surface("TableColumn"));
            var badge = (string)Call("FMAlexjvScoutMt.MtContract", "MtStyleColor",
                new[] { typeof(object), typeof(object) }, Band("Top1"), Surface("ProfileBadge"));
            Expect(!string.Equals(table, badge, StringComparison.OrdinalIgnoreCase),
                "les surfaces doivent différer: " + table);
            return null;
        });

        T("COLOR", "resolve_without_value", () =>
        {
            var r = ResolveColor(null, ValidMetadata(), "TableColumn");
            Expect(!r.ok && r.color == null && r.diag == "MT_VALUE_MISSING", $"ok={r.ok} diag={r.diag}");
            return null;
        });

        T("COLOR", "resolve_without_metadata", () =>
        {
            var r = ResolveColor(70, null, "TableColumn");
            Expect(!r.ok && r.diag == "MT_METADATA_MISSING", $"ok={r.ok} diag={r.diag}");
            return null;
        });

        T("COLOR", "resolve_invalid_metadata_forwards_diagnostic", () =>
        {
            var m = New("FMAlexjvScoutMt.MtMetadata");
            SetProp(m, "IsValid", false);
            SetProp(m, "Diagnostic", "MT_METADATA_SCHEMA_UNSUPPORTED:mt-v2");
            var r = ResolveColor(70, m, "TableColumn");
            Expect(!r.ok && r.diag == "MT_METADATA_SCHEMA_UNSUPPORTED:mt-v2", $"ok={r.ok} diag={r.diag}");
            return null;
        });

        T("COLOR", "resolve_valid_returns_color", () =>
        {
            var r = ResolveColor(70, ValidMetadata(), "TableColumn");
            Expect(r.ok && !string.IsNullOrEmpty(r.color) && r.diag == "", $"ok={r.ok} diag={r.diag}");
            return null;
        });

        // ---------- Metadata ----------
        T("META", "parse_valid", () =>
        {
            var r = Parse(MetaJson());
            Expect(r.ok, "diag=" + r.diag);
            Expect((string)Prop(r.meta, "Schema") == "mt-v2-thresholds", "schema");
            Expect((int)Prop(r.meta, "P99") == 67 && (int)Prop(r.meta, "P20") == 41, "seuils");
            Expect((bool)Prop(r.meta, "IsValid"), "IsValid");
            return null;
        });

        T("META", "parse_rejects_missing_schema", () =>
        {
            var r = Parse(MetaJson(omitSchema: true));
            Expect(!r.ok && r.diag != null && r.diag.Contains("schema"), "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_legacy_mt_v2", () =>
        {
            var r = Parse(MetaJson(schema: "mt-v2"));
            Expect(!r.ok && r.diag == "MT_METADATA_SCHEMA_UNSUPPORTED:mt-v2", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_bad_sha", () =>
        {
            var r = Parse(MetaJson(sha: "zz"));
            Expect(!r.ok && r.diag == "MT_METADATA_TSV_SHA_INVALID", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_zero_count", () =>
        {
            var r = Parse(MetaJson(count: 0));
            Expect(!r.ok && r.diag == "MT_METADATA_PLAYER_COUNT_INVALID", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_missing_p99", () =>
        {
            var r = Parse(MetaJson(omitP99: true));
            Expect(!r.ok && r.diag != null && r.diag.Contains("p99"), "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_non_monotonic", () =>
        {
            var r = Parse(MetaJson(p80: 30, p50: 48));
            Expect(!r.ok && r.diag == "MT_THRESHOLDS_NOT_MONOTONIC", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_unknown_tie_policy", () =>
        {
            var r = Parse(MetaJson(tie: "LINEAR"));
            Expect(!r.ok && r.diag == "MT_METADATA_TIE_POLICY_UNSUPPORTED:LINEAR", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_bad_generated_at", () =>
        {
            var r = Parse(MetaJson(generated: "hier"));
            Expect(!r.ok && r.diag == "MT_METADATA_GENERATED_AT_INVALID", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_missing_model", () =>
        {
            var r = Parse(MetaJson(omitModel: true));
            Expect(!r.ok && r.diag == "MT_METADATA_MODEL_VERSION_MISSING", "diag=" + r.diag);
            return null;
        });

        T("META", "parse_rejects_garbage", () =>
        {
            var r = Parse("pas du json");
            Expect(!r.ok, "un JSON invalide doit être refusé");
            return null;
        });

        T("META", "serialize_then_parse_roundtrip", () =>
        {
            var src = ValidMetadata();
            var json = (string)Call("FMAlexjvScoutMt.MtContract", "SerializeMetadata",
                new[] { typeof(object) }, src);
            var r = Parse(json);
            Expect(r.ok, "diag=" + r.diag);
            Expect((int)Prop(r.meta, "P99") == 67, "p99");
            Expect((string)Prop(r.meta, "TiePolicy") == "NEAREST_RANK_ASC", "tiePolicy");
            return null;
        });

        // ---------- Repository ----------
        T("REPO", "valid_fixture_enables_color", () =>
        {
            var dir = TempDir();
            var tsv = Path.Combine(dir, "fm27_notes.tsv");
            File.WriteAllText(tsv, "index\tnote\n100\t55\n101\t70\n102\t30\n103\t88\n104\t40\n");
            var sha = Sha256Of(tsv);
            var meta = Path.Combine(dir, "fm27_notes.meta.json");
            File.WriteAllText(meta, MetaJson(sha: sha, count: 5));
            var repo = Repo(tsv, meta);
            Expect((bool)Prop(repo, "ValuesValid"), "values");
            Expect((bool)Prop(repo, "ColorValid"), "color");
            Expect((int)Prop(repo, "PlayerCount") == 5, "count");
            var c = (bool)CallOn(repo, "TryGetColor", new[] { typeof(int), typeof(object), typeof(object), typeof(object) }, 100, Surface("TableColumn"), null, null);
            Expect(c, "couleur attendue pour 100");
            return null;
        });

        T("REPO", "missing_meta_keeps_values_no_color", () =>
        {
            var (tsv, meta, _) = Fixture(MetaJson(), writeMeta: false);
            var repo = Repo(tsv, meta);
            Expect((bool)Prop(repo, "ValuesValid"), "values doivent rester valides");
            Expect(!(bool)Prop(repo, "ColorValid"), "couleur doit être invalide");
            Expect((string)Prop(repo, "Diagnostic") == "MT_METADATA_MISSING",
                "diag=" + Prop(repo, "Diagnostic"));
            return null;
        });

        T("REPO", "sha_mismatch_blocks_color", () =>
        {
            var (tsv, meta, _) = Fixture(MetaJson(sha: new string('b', 64), count: 5));
            var repo = Repo(tsv, meta);
            Expect((bool)Prop(repo, "ValuesValid"), "values");
            Expect(!(bool)Prop(repo, "ColorValid"), "color");
            Expect((string)Prop(repo, "Diagnostic") == "MT_METADATA_TSV_SHA_MISMATCH",
                "diag=" + Prop(repo, "Diagnostic"));
            return null;
        });

        T("REPO", "count_mismatch_blocks_color", () =>
        {
            var dir = TempDir();
            var tsv = Path.Combine(dir, "fm27_notes.tsv");
            File.WriteAllText(tsv, "index\tnote\n100\t55\n101\t70\n");
            var sha = Sha256Of(tsv);
            var meta = Path.Combine(dir, "fm27_notes.meta.json");
            File.WriteAllText(meta, MetaJson(sha: sha, count: 99));
            var repo = Repo(tsv, meta);
            Expect(!(bool)Prop(repo, "ColorValid"), "color");
            Expect((string)Prop(repo, "Diagnostic") == "MT_METADATA_PLAYER_COUNT_MISMATCH",
                "diag=" + Prop(repo, "Diagnostic"));
            return null;
        });

        T("REPO", "missing_tsv_is_empty", () =>
        {
            var repo = Repo(Path.Combine(TempDir(), "absent.tsv"), Path.Combine(TempDir(), "absent.json"));
            Expect(!(bool)Prop(repo, "ValuesValid"), "values");
            Expect((string)Prop(repo, "Diagnostic") == "MT_TSV_MISSING", "diag=" + Prop(repo, "Diagnostic"));
            return null;
        });

        T("REPO", "absent_index_returns_null_not_zero", () =>
        {
            var (tsv, meta, _) = Fixture(MetaJson(count: 5));
            var repo = Repo(tsv, meta);
            var got = CallOn(repo, "GetMt", new[] { typeof(int) }, 999);
            Expect(got == null, "un index absent doit valoir null, obtenu " + got);
            var present = CallOn(repo, "GetMt", new[] { typeof(int) }, 101);
            Expect(present is double i && i == 70, "index 101 doit valoir 70, obtenu " + present);
            return null;
        });

        T("REPO", "color_fail_closed_when_meta_invalid", () =>
        {
            var (tsv, meta, _) = Fixture(MetaJson(schema: "mt-v2", count: 5));
            var repo = Repo(tsv, meta);
            var args = new object[] { 101, Surface("TableColumn"), null, null };
            var ok = (bool)M(repo.GetType().FullName, "TryGetColor",
                typeof(int), typeof(object), typeof(object), typeof(object)).Invoke(repo, args);
            Expect(!ok && args[2] == null, "aucune couleur ne doit être produite");
            Expect((string)args[3] == "MT_METADATA_SCHEMA_UNSUPPORTED:mt-v2", "diag=" + args[3]);
            return null;
        });

        // ---------- Policy ----------
        T("POLICY", "squad_views_allow_column", () =>
        {
            var squadKey = System.Text.Encoding.UTF8.GetString(new byte[]{0xC3,0x89,0x71,0x75,0x69,0x70,0x65,0x20,0x70,0x72,0x65,0x6D,0x69,0xC3,0xA8,0x72,0x65});
            var policyType = FindType("FMAlexjvScoutMt.MtViewPolicy");
            var resolveMethod = policyType.GetMethod("Resolve", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var nm = policyType.GetMethod("Normalize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            foreach (var key in new[] { "Effectif - Vue d'ensemble", squadKey, "OM2", "U19" })
            {
                var s = resolveMethod.Invoke(null, new object[]{ key });
                Expect(string.Equals(s?.ToString(), "TableColumn", StringComparison.Ordinal), key + " => " + s);
                Expect((bool)Call("FMAlexjvScoutMt.MtViewPolicy", "AllowsColumn", new[] { typeof(string) }, key),
                    key + " doit autoriser la colonne");
            }
            return null;
        });

        T("POLICY", "loans_excluded", () =>
        {
            foreach (var key in new[] { "Prêts", "Prets", "Loan", "Loans", "prêt - vue", "Vue d'ensemble des prêts" })
            {
                Expect(!(bool)Call("FMAlexjvScoutMt.MtViewPolicy", "AllowsColumn", new[] { typeof(string) }, key),
                    key + " doit être exclu");
            }
            return null;
        });

        T("POLICY", "quick_preview_excluded", () =>
        {
            foreach (var key in new[] { "Aperçu rapide", "Quick Preview", "quick-preview" })
            {
                var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, key);
                Expect(string.Equals(s?.ToString(), "None", StringComparison.Ordinal), key + " => " + s);
            }
            return null;
        });

        T("POLICY", "tactics_right_table_allowed", () =>
        {
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, "Tactiques");
            Expect(string.Equals(s?.ToString(), "TacticsRightTable", StringComparison.Ordinal), "obtenu " + s);
            return null;
        });

        T("POLICY", "pitch_excluded", () =>
        {
            foreach (var key in new[] { "terrain tactique", "pitch view" })
            {
                var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, key);
                Expect(string.Equals(s?.ToString(), "None", StringComparison.Ordinal), key + " => " + s);
            }
            return null;
        });

        T("POLICY", "search_column_allowed", () =>
        {
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, "Recherche de joueurs");
            Expect(string.Equals(s?.ToString(), "SearchColumn", StringComparison.Ordinal), "obtenu " + s);
            return null;
        });

        T("POLICY", "profile_badge_only", () =>
        {
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, "Fiche joueur");
            Expect(string.Equals(s?.ToString(), "ProfileBadge", StringComparison.Ordinal), "obtenu " + s);
            Expect(!(bool)Call("FMAlexjvScoutMt.MtViewPolicy", "AllowsColumn", new[] { typeof(string) }, "Fiche joueur"),
                "la fiche ne doit pas recevoir de colonne");
            Expect((bool)Call("FMAlexjvScoutMt.MtViewPolicy", "AllowsProfileBadge", new[] { typeof(string) }, "Fiche joueur"),
                "la fiche doit recevoir le badge");
            return null;
        });

        T("POLICY", "unknown_surface_none", () =>
        {
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Resolve", new[] { typeof(string) }, "Écran inconnu XYZ");
            Expect(string.Equals(s?.ToString(), "None", StringComparison.Ordinal), "obtenu " + s);
            return null;
        });

        T("POLICY", "normalize_accents_case", () =>
        {
            var policyType2 = FindType("FMAlexjvScoutMt.MtViewPolicy");
            var normalizeMethod = policyType2.GetMethod("Normalize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var accented = System.Text.Encoding.UTF8.GetString(new byte[]{0xC3,0x89,0x51,0x55,0x49,0x50,0x45,0x20,0x50,0x52,0x45,0x4D,0x49,0xC3,0x88,0x52,0x45});
            var a = (string)normalizeMethod.Invoke(null, new object[]{ accented });
            Expect(a == "equipe-premiere", "obtenu " + a);
            var accented2 = System.Text.Encoding.UTF8.GetString(new byte[]{0x41,0x70,0x65,0x72,0xC3,0xA7,0x75,0x20,0x20,0x52,0x61,0x70,0x69,0x64,0x65});
            var b = (string)normalizeMethod.Invoke(null, new object[]{ accented2 });
            Expect(b == "apercu-rapide", "obtenu " + b);
            return null;
        });

        T("POLICY", "column_position_is_1_or_0", () =>
        {
            Expect((int)Call("FMAlexjvScoutMt.MtViewPolicy", "ColumnPosition", new[] { typeof(string) }, "Effectif - Vue d'ensemble") == 1, "position attendue 1");
            Expect((int)Call("FMAlexjvScoutMt.MtViewPolicy", "ColumnPosition", new[] { typeof(string) }, "Prêts") == 0, "position attendue 0");
            return null;
        });

        T("POLICY", "classify_main_squad_by_signature", () =>
        {
            var cols = new[] { "position", "portrait-name", "average-rating", "form", "minutes", "training-load", "condition", "morale" };
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Classify",
                new[] { typeof(IReadOnlyList<string>), typeof(string) }, cols, "table-xyz");
            Expect(string.Equals(s?.ToString(), "TableColumn", StringComparison.Ordinal), "obtenu " + s);
            return null;
        });

        T("POLICY", "classify_loans_signature_none", () =>
        {
            var cols = new[] { "position", "portrait-name", "loan-end", "loan-club", "average-rating", "form", "minutes", "training-load" };
            var s = Call("FMAlexjvScoutMt.MtViewPolicy", "Classify",
                new[] { typeof(IReadOnlyList<string>), typeof(string) }, cols, "table-xyz");
            Expect(string.Equals(s?.ToString(), "None", StringComparison.Ordinal), "obtenu " + s);
            return null;
        });

        // ---------- Tri / libellés / recyclage ----------
        T("SORT", "numeric_ascending", () =>
        {
            var cmp = (int)Call("FMAlexjvScoutMt.MtContract", "CompareMt",
                new[] { typeof(int?), typeof(int?), typeof(bool) }, 100, 20, true);
            Expect(cmp > 0, "100 doit suivre 20 en tri croissant (ordre numérique, pas lexicographique)");
            return null;
        });

        T("SORT", "nulls_last_both_directions", () =>
        {
            var asc = (int)Call("FMAlexjvScoutMt.MtContract", "CompareMt",
                new[] { typeof(int?), typeof(int?), typeof(bool) }, null, 70, true);
            var desc = (int)Call("FMAlexjvScoutMt.MtContract", "CompareMt",
                new[] { typeof(int?), typeof(int?), typeof(bool) }, null, 70, false);
            Expect(asc > 0 && desc > 0, $"asc={asc} desc={desc}");
            return null;
        });

        T("LABEL", "profile_format", () =>
        {
            var s = (string)Call("FMAlexjvScoutMt.MtContract", "FormatProfileMtLabel", new[] { typeof(int?) }, 76);
            Expect(s == "MT 76", "obtenu " + s);
            Expect((bool)Call("FMAlexjvScoutMt.MtContract", "IsProfileMtLabel", new[] { typeof(string) }, "MT 76"), "MT 76 doit être reconnu");
            return null;
        });

        T("LABEL", "profile_scout_format", () =>
        {
            var call = new Func<int?, int?, int?, string>((a, b, c) =>
                (string)Call("FMAlexjvScoutMt.MtContract", "FormatProfileScoutLabel",
                    new[] { typeof(int?), typeof(int?), typeof(int?) }, a, b, c));
            Expect(call(76, 84, 4) == "MT 76 \u00B7 MMAX 84 \u00B7 RG A", "complet");
            Expect(call(76, null, null) == "MT 76", "sans optionnels");
            Expect(call(50, null, 5) == "MT 50 \u00B7 RG S", "gardien sans MMAX");
            Expect(call(50, 60, 0) == "MT 50 \u00B7 MMAX 60 \u00B7 RG E", "rg 0 = E");
            Expect(call(null, 60, 2) == null, "MT absente");
            return null;
        });

        T("LABEL", "profile_extra_format", () =>
        {
            var extra = new Func<int?, int?, int?, string>((a, b, c) =>
                (string)Call("FMAlexjvScoutMt.MtContract", "FormatProfileExtra",
                    new[] { typeof(int?), typeof(int?), typeof(int?) }, a, b, c));
            Expect(extra(70, 82, 4) == "Marge +12 \u00B7 <color=#00DA00>RG A</color>", "marge + RG");
            Expect(extra(70, null, 5) == "<color=#00B600>RG S</color>", "gardien sans MMAX");
            Expect(extra(70, 70, null) == "Marge +0", "marge nulle");
            Expect(extra(70, null, null) == null, "rien a afficher");
            return null;
        });

        T("COLOR", "scout_percentile_scale", () =>
        {
            var color = new Func<double, string>(v =>
                (string)Call("FMAlexjvScoutMt.MtContract", "ScoutPercentileColor", new[] { typeof(double) }, v));
            Expect(color(99) == "#1B5E20", "99 vert profond");
            Expect(color(95) == "#2E7D32", "95 vert");
            Expect(color(85) == "#388E3C", "85 vert clair");
            Expect(color(70) == "#F9A825", "70 jaune");
            Expect(color(50) == "#FDE68A", "50 jaune clair");
            Expect(color(30) == "#FFFFFF", "30 blanc");
            Expect(color(15) == "#9E9E9E", "15 gris");
            Expect(color(14) == "#424242", "14 gris fonce");
            Expect(color(double.NaN) == null, "NaN fail-closed");
            var fg = new Func<double, string>(v =>
                (string)Call("FMAlexjvScoutMt.MtContract", "ScoutPercentileTextColor", new[] { typeof(double) }, v));
            Expect(fg(70) == "#212121", "fond clair -> texte sombre");
            Expect(fg(95) == "#FFFFFF", "fond sombre -> texte blanc");
            Expect(fg(14) == "#FFFFFF", "gris fonce -> texte blanc");
            return null;
        });

        T("COLOR", "fm_attribute_text_scale", () =>
        {
            var color = new Func<double, string>(v =>
                (string)Call("FMAlexjvScoutMt.MtContract", "ScoutAttributeTextColor", new[] { typeof(double) }, v));
            Expect(color(99) == "#00B600", "elite");
            Expect(color(95) == "#00DA00", "exceptionnel");
            Expect(color(85) == "#00FF00", "tres bon");
            Expect(color(70) == "#DADA00", "bon");
            Expect(color(50) == "#FFFF00", "moyen");
            Expect(color(30) == "#FFFFFF", "correct");
            Expect(color(20) == "#A6A6A6", "raisonnable");
            Expect(color(double.NaN) == null, "NaN fail-closed");
            return null;
        });

        T("COLOR", "rg_scout_scale", () =>
        {
            var rg = new Func<int, string>(v =>
                (string)Call("FMAlexjvScoutMt.MtContract", "RgScoutColor", new[] { typeof(int) }, v));
            Expect(rg(5) == "#1B5E20", "S vert profond");
            Expect(rg(4) == "#2E7D32", "A vert");
            Expect(rg(3) == "#81C784", "B vert clair");
            Expect(rg(2) == "#F9A825", "C jaune");
            Expect(rg(1) == "#EF6C00", "D orange");
            Expect(rg(0) == "#C62828", "E rouge");
            Expect(rg(9) == null, "code invalide fail-closed");
            return null;
        });

        T("LABEL", "rejects_meta_label", () =>
        {
            Expect(!(bool)Call("FMAlexjvScoutMt.MtContract", "IsProfileMtLabel", new[] { typeof(string) }, "META 12,7"), "META ne doit pas être accepté");
            Expect(!(bool)Call("FMAlexjvScoutMt.MtContract", "IsProfileMtLabel", new[] { typeof(string) }, "MT abc"), "MT abc ne doit pas être accepté");
            return null;
        });

        T("RECYCLE", "cell_value_identity", () =>
        {
            var t = FindType("FMAlexjvScoutMt.MtContract");
            var m = t.GetMethod("CellValueFor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var a = m.Invoke(null, new object[] { (int?)55 });
            var b = m.Invoke(null, new object[] { null });
            Expect(a is int x && x == 55, "valeur 55 attendue");
            Expect(b == null, "absence doit produire null explicite");
            return null;
        });

        // ---------- Intégration source (contrat structurel execute) ----------
        

        T("INTEGRATION", "no_runtime_percentile_recompute", () =>
        {
            var src = Source("src/Shared/MtRepository.cs");
            Expect(!src.Contains("ComputePercentiles"), "aucun percentile ne doit être recalculé au runtime");
            return null;
        });

        

        T("INTEGRATION", "no_tsv_or_mapping_write", () =>
        {
            foreach (var rel in new[] { "src/Explorer/Colonne.cs", "src/Explorer/Plugin.cs", "src/Explorer/CellColors.cs", "src/Mission1/Plugin.cs", "src/Mission1/NativeMetaUi.cs", "src/Mission1/HoverBadges.cs", "src/Shared/MtRepository.cs" })
            {
                var src = Source(rel);
                Expect(!src.Contains("fm27_notes.tsv\", FileMode"), rel + " ne doit pas écrire le TSV");
                Expect(!src.Contains("WriteAllText"), rel + " ne doit écrire aucun fichier");
                Expect(!src.Contains("meta-index"), rel + " ne doit toucher au mapping");
            }
            return null;
        });

        T("INTEGRATION", "no_generic_ui_hooks", () =>
        {
            foreach (var rel in new[] { "src/Explorer/Colonne.cs", "src/Mission1/NativeMetaUi.cs" })
            {
                var src = Source(rel);
                Expect(!src.Contains("EventCallbackRegistry"), rel + " : registre de callbacks interdit");
                Expect(!src.Contains("TooltipEvent"), rel + " : hook tooltip interdit");
                Expect(!src.Contains("Process.Start"), rel + " : Process.Start interdit");
            }
            return null;
        });

        T("INTEGRATION", "mission1_removes_row_badges", () =>
        {
            var src = Source("src/Mission1/NativeMetaUi.cs");
            Expect(!src.Contains("OnBindItem"), "Mission 1 ne doit plus patcher les lignes");
            Expect(!src.Contains("OnRebindItem"), "Mission 1 ne doit plus patcher les lignes");
            Expect(src.Contains("LegacyMetaLabelName"), "l'ancien label META doit être explicitement retiré");
            Expect(src.Contains("RemoveAllLabels(rootElement, LegacyMetaLabelName)"),
                "tout doublon META doit être retiré avant création");
            Expect(!src.Contains("// RemoveAllLabels(rootElement, LegacyMetaLabelName);"),
                "la suppression du doublon ne doit pas être neutralisée");
            return null;
        });

        T("INTEGRATION", "mission1_profile_hooks_only", () =>
        {
            var src = Source("src/Mission1/NativeMetaUi.cs");
            Expect(src.Contains("CaptureViewedPlayerContextTeam"), "hook fiche requis");
            Expect(src.Contains("ApplyViewedEntity"), "hook cycle de vie requis");
            return null;
        });

        T("INTEGRATION", "search_meta_absent", () =>
        {
            var search = Source("src/Explorer/Colonne.cs");
            Expect(!search.Contains("alexjv-meta-search"), "aucune colonne META de recherche");
            var mission = Source("src/Mission1/NativeMetaUi.cs");
            Expect(!mission.Contains("alexjv-meta-value"), "aucun badge META de ligne");
            return null;
        });
    }
}
