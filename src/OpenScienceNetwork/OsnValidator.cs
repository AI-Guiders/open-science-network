using System.Text;
using OpenKnowledgeFormat;

namespace OpenScienceNetwork;

public sealed record OsnValidationResult(
    BundleValidationResult OkfResult,
    IReadOnlyList<string> SortPurityErrors,
    IReadOnlyDictionary<string, ConceptDocument> Documents,
    IReadOnlyDictionary<string, string> Bodies,
    ConceptGraph Graph,
    IReadOnlyList<string> TopologicalClaims,
    IReadOnlyList<string>? PublicationErrors = null)
{
    public bool IsSuccess =>
        OkfResult.ErrorCount == 0 &&
        SortPurityErrors.Count == 0 &&
        (PublicationErrors?.Count ?? 0) == 0;
}

public static class OsnValidator
{
    public static OsnValidationResult Validate(string baseDir, OsnProfileConfig config, bool updateBundleIndex = false)
    {
        var researchRoot = Path.GetFullPath(Path.Combine(baseDir, config.ResearchDir));
        var scan = BundleScanner.Default.Scan(researchRoot);

        if (updateBundleIndex)
        {
            var sectionNames = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["theories"] = "Theories",
                ["entities"] = "Entities",
                ["definitions"] = "Definitions",
                ["operators"] = "Operators",
                ["claims"] = "Claims",
                ["proofs"] = "Proofs",
                ["plans"] = "Experiment Plans",
                ["problems"] = "Problems",
                ["statements"] = "Statements",
                ["solutions"] = "Solutions",
                ["publications"] = "Publications",
                ["next-steps"] = "Next Steps (Hypotheses)",
                ["diary"] = "Research Diary"
            };
            var sections = BundleIndex.BuildSections(
                scan.Concepts,
                groupBy: c =>
                {
                    var norm = NormalizeRel(c.RelativePath);
                    var slash = norm.IndexOf('/');
                    var dir = slash > 0 ? norm[..slash] : "General";
                    return sectionNames.TryGetValue(dir, out var label) ? label : dir;
                },
                includeDescriptions: true);

            var rootIndexPath = Path.Combine(researchRoot, "index.md");
            var existingRootIndex = File.Exists(rootIndexPath) ? File.ReadAllText(rootIndexPath, Encoding.UTF8) : null;
            var renderedRootIndex = BundleIndex.Render(sections, isBundleRoot: true, existingRootIndexText: existingRootIndex);
            File.WriteAllText(rootIndexPath, renderedRootIndex, new UTF8Encoding(false));
        }

        var profile = OsnBundleProfile.CreateV1();
        var okfResult = new BundleValidator(profiles: [profile]).Validate(researchRoot);

        var docs = new Dictionary<string, ConceptDocument>(StringComparer.Ordinal);
        var bodies = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in scan.Concepts)
        {
            var relNorm = NormalizeRel(c.RelativePath);
            var fullPath = Path.Combine(researchRoot, relNorm.Replace('/', Path.DirectorySeparatorChar));
            var text = File.ReadAllText(fullPath, Encoding.UTF8);
            docs[relNorm] = ConceptFormatReader.Default.Read(text);
            bodies[relNorm] = ExtractBody(text);
        }

        var graph = ConceptGraph.Build(docs, dependencyKey: "depends_on");
        var sortErrors = new List<string>();
        foreach (var (path, doc) in docs)
        {
            var docSort = GetExt(doc, "sort");
            if (string.IsNullOrWhiteSpace(docSort)) continue;
            foreach (var guard in config.SortPurityGuards)
            {
                if (!string.Equals(docSort, guard.SourceSort, StringComparison.Ordinal)) continue;
                foreach (var dep in graph.GetDependencies(path))
                {
                    if (docs.TryGetValue(dep, out var depDoc))
                    {
                        var depSort = GetExt(depDoc, "sort");
                        if (depSort is not null && guard.ForbiddenDependencySorts.Contains(depSort))
                        {
                            sortErrors.Add($"Sort purity error: '{path}' (sort: {docSort}) cannot depend on '{dep}' (sort: {depSort}).");
                        }
                    }
                }
            }
        }

        var pubErrors = new List<string>();
        foreach (var (path, doc) in docs)
        {
            if (string.Equals(doc.Frontmatter?.Type, "Publication", StringComparison.Ordinal))
            {
                pubErrors.AddRange(OsnPublicationRenderer.ValidatePublicationNodes(path, doc, docs));
            }
        }

        var topoClaims = graph.TopologicalOrder((path, _) => path.StartsWith("claims/", StringComparison.Ordinal));
        return new OsnValidationResult(okfResult, sortErrors, docs, bodies, graph, topoClaims, pubErrors);
    }

    internal static string NormalizeRel(string p) => p.Replace('\\', '/').TrimStart('/');

    internal static string ExtractBody(string text)
    {
        var norm = text.Replace("\r\n", "\n");
        if (!norm.StartsWith("---\n", StringComparison.Ordinal)) return norm;
        var end = norm.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        return end >= 0 ? norm[(end + 5)..].TrimStart('\n') : norm;
    }

    internal static string? GetExt(ConceptDocument doc, string key) =>
        doc.Frontmatter?.Extensions is not null && doc.Frontmatter.Extensions.TryGetValue(key, out var val)
            ? val?.ToString()
            : null;

    internal static IReadOnlyList<string> GetExtList(ConceptDocument doc, string key)
    {
        if (doc.Frontmatter?.Extensions is null || !doc.Frontmatter.Extensions.TryGetValue(key, out var val) || val is null)
            return [];
        if (val is string s)
            return string.IsNullOrWhiteSpace(s) ? [] : [s];
        if (val is System.Collections.IEnumerable seq)
        {
            var items = new List<string>();
            foreach (var item in seq)
            {
                var str = item?.ToString();
                if (!string.IsNullOrWhiteSpace(str)) items.Add(str);
            }
            return items;
        }
        var fallback = val.ToString();
        return string.IsNullOrWhiteSpace(fallback) ? [] : [fallback];
    }
}
