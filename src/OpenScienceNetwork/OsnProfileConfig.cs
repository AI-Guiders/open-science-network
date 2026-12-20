using System.Text;
using System.Text.Json;

namespace OpenScienceNetwork;

public sealed record PrefixMapping(string Prefix, bool StripPrefix, string BaseUrl, string Label);
public sealed record OutputTarget(string Dir, string Lang);
public sealed record SortPurityGuard(string SourceSort, IReadOnlySet<string> ForbiddenDependencySorts);

public sealed record OsnProfileConfig(
    string ResearchDir,
    string WikidataCache,
    string DefaultFileBase,
    string DefaultLabel,
    string PassportTitle,
    IReadOnlyList<OutputTarget> Outputs,
    IReadOnlyList<SortPurityGuard> SortPurityGuards,
    IReadOnlyList<PrefixMapping> FilePrefixMappings,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Labels = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Abbr = null)
{
    public static OsnProfileConfig Load(string profilePath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(profilePath, Encoding.UTF8));
        var root = doc.RootElement;

        var resDir = root.TryGetProperty("research_dir", out var rd) ? (rd.GetString() ?? ".") : ".";
        var wdCache = root.TryGetProperty("wikidata_cache", out var wc) ? (wc.GetString() ?? "") : "";
        var defBase = root.TryGetProperty("default_file_base", out var db) ? (db.GetString() ?? "") : "";
        var defLabel = root.TryGetProperty("default_label", out var dl) ? (dl.GetString() ?? "Источник") : "Источник";
        var passportTitle = root.TryGetProperty("passport_title", out var pt) ? (pt.GetString() ?? "Паспорт OKF / OSN") : "Паспорт OKF / OSN";

        var outputs = new List<OutputTarget>();
        if (root.TryGetProperty("outputs", out var outArr) && outArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in outArr.EnumerateArray())
            {
                var dir = item.TryGetProperty("dir", out var dv) ? (dv.GetString() ?? "") : "";
                var lang = item.TryGetProperty("lang", out var lv) ? (lv.GetString() ?? "en") : "en";
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    outputs.Add(new OutputTarget(dir, lang));
                }
            }
        }

        var guards = new List<SortPurityGuard>();
        if (root.TryGetProperty("sort_purity_guards", out var guardArr) && guardArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in guardArr.EnumerateArray())
            {
                var src = item.TryGetProperty("source_sort", out var sv) ? (sv.GetString() ?? "") : "";
                var forbidden = new HashSet<string>(StringComparer.Ordinal);
                if (item.TryGetProperty("forbidden_dependency_sorts", out var fv) && fv.ValueKind == JsonValueKind.Array)
                {
                    foreach (var f in fv.EnumerateArray())
                    {
                        var fs = f.GetString();
                        if (!string.IsNullOrWhiteSpace(fs))
                        {
                            forbidden.Add(fs);
                        }
                    }
                }
                if (!string.IsNullOrWhiteSpace(src) && forbidden.Count > 0)
                {
                    guards.Add(new SortPurityGuard(src, forbidden));
                }
            }
        }

        var mappings = new List<PrefixMapping>();
        if (root.TryGetProperty("file_prefix_mappings", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var p = item.TryGetProperty("prefix", out var pv) ? (pv.GetString() ?? "") : "";
                var sp = item.TryGetProperty("strip_prefix", out var sv) && sv.GetBoolean();
                var bu = item.TryGetProperty("base_url", out var bv) ? (bv.GetString() ?? "") : "";
                var lb = item.TryGetProperty("label", out var lv) ? (lv.GetString() ?? "") : "";
                if (!string.IsNullOrWhiteSpace(p) && !string.IsNullOrWhiteSpace(bu))
                {
                    mappings.Add(new PrefixMapping(p, sp, bu, lb));
                }
            }
        }

        var labels = ReadLangDictionaryMap(root, "labels", StringComparer.OrdinalIgnoreCase);
        var abbr = ReadLangDictionaryMap(root, "abbr", StringComparer.Ordinal);

        return new OsnProfileConfig(resDir, wdCache, defBase, defLabel, passportTitle, outputs, guards, mappings, labels, abbr);
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ReadLangDictionaryMap(
        JsonElement root, string propertyName, StringComparer valueKeyComparer)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty(propertyName, out var obj) && obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var langProp in obj.EnumerateObject())
            {
                if (langProp.Value.ValueKind != JsonValueKind.Object) continue;
                var map = new Dictionary<string, string>(valueKeyComparer);
                foreach (var kv in langProp.Value.EnumerateObject())
                {
                    var val = kv.Value.GetString();
                    if (val is not null) map[kv.Name] = val;
                }
                result[langProp.Name] = map;
            }
        }
        return result;
    }

    public string ResolveSourceUrl(string fileRef)
    {
        foreach (var m in FilePrefixMappings)
        {
            if (fileRef.StartsWith(m.Prefix, StringComparison.Ordinal))
            {
                var rel = m.StripPrefix ? fileRef[m.Prefix.Length..] : fileRef;
                return $"{m.BaseUrl}{rel}";
            }
        }
        return string.IsNullOrWhiteSpace(DefaultFileBase) ? fileRef : $"{DefaultFileBase}{fileRef}";
    }

    public string ResolveSourceLabel(string fileRef, string? fallbackLabel = null)
    {
        foreach (var m in FilePrefixMappings)
        {
            if (fileRef.StartsWith(m.Prefix, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(m.Label))
            {
                return m.Label;
            }
        }
        return !string.IsNullOrWhiteSpace(fallbackLabel) ? fallbackLabel : DefaultLabel;
    }
}
