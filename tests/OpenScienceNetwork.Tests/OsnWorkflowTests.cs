using OpenKnowledgeFormat;
using OpenScienceNetwork;
using Xunit;

namespace OpenScienceNetwork.Tests;

public sealed class OsnWorkflowTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MinimalExample_ValidatesCleanly_AndBuildsPortalPages()
    {
        var exampleDir = Path.Combine(RepoRoot, "examples", "minimal");
        var tempSite = Path.Combine(Path.GetTempPath(), "osn-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var config = OsnProfileConfig.Load(Path.Combine(exampleDir, "profile.json")) with
            {
                Outputs = [new OutputTarget(tempSite, "en")]
            };

            var result = OsnValidator.Validate(exampleDir, config, updateBundleIndex: false);

            Assert.True(result.IsSuccess);
            Assert.Equal(0, result.OkfResult.ErrorCount);
            Assert.Empty(result.SortPurityErrors);
            Assert.Single(result.TopologicalClaims);

            OsnPortalGenerator.BuildOutputs(exampleDir, config, result);

            var claimPage = File.ReadAllText(Path.Combine(tempSite, "claims", "lemma-01.md"));
            Assert.Contains("Experiment Plan", claimPage);
            Assert.Contains("Proof (`Text`)", claimPage);
            Assert.Contains("Proof (`Computational`)", claimPage);

            var problemPage = File.ReadAllText(Path.Combine(tempSite, "problems", "prob-01.md"));
            Assert.Contains("Solution (`Text`)", problemPage);
        }
        finally
        {
            if (Directory.Exists(tempSite)) Directory.Delete(tempSite, recursive: true);
        }
    }

    [Fact]
    public void SortPurityGuard_CatchesForbiddenCrossSortDependency()
    {
        var tempBundle = Path.Combine(Path.GetTempPath(), "osn-sort-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "claims"));
        try
        {
            File.WriteAllText(Path.Combine(tempBundle, "claims", "t-claim.md"), """
                ---
                type: Claim
                title: "T claim"
                description: "Macro claim."
                status: stable
                sort: T
                ---
                Macro statement.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "claims", "m-claim.md"), """
                ---
                type: Claim
                title: "M claim"
                description: "Micro claim illegally depending on T."
                status: stable
                sort: M
                depends_on:
                  - claims/t-claim.md
                ---
                Micro statement.
                """);

            var config = new OsnProfileConfig(
                ".", "", "", "Source", "Passport",
                [],
                [new SortPurityGuard("M", new HashSet<string>(StringComparer.Ordinal) { "T", "M->T" })],
                []);

            var result = OsnValidator.Validate(tempBundle, config);
            Assert.False(result.IsSuccess);
            Assert.Single(result.SortPurityErrors);
        }
        finally
        {
            if (Directory.Exists(tempBundle)) Directory.Delete(tempBundle, recursive: true);
        }
    }

    [Fact]
    public void PublicationRenderer_AssemblesSectionsAndProofsFromGraph()
    {
        var tempBundle = Path.Combine(Path.GetTempPath(), "osn-pub-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "claims"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "proofs"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "publications"));
        try
        {
            File.WriteAllText(Path.Combine(tempBundle, "claims", "lemma-01.md"), """
                ---
                type: Claim
                title: "Odd step identity"
                description: "Identity for consecutive squares."
                status: stable
                sort: M
                ---
                $(n + 1)^2 - n^2 = 2n + 1$.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "proofs", "lemma-01-text.md"), """
                ---
                type: Proof
                title: "Algebraic proof"
                description: "Direct expansion."
                status: stable
                sort: M
                kind: Text
                proves: "claims/lemma-01.md"
                ---
                Expand $(n+1)^2$.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "publications", "paper.md"), """
                ---
                type: Publication
                title: "Minimal Paper"
                description: "A paper assembled from the minimal OSN graph."
                status: stable
                authors:
                  - "D. Karataev"
                sections:
                  - heading: "1. Main Result"
                    intro: "Here is the core identity."
                    include_proofs: true
                    nodes:
                      - claims/lemma-01.md
                    outro: "End of section."
                ---
                Introduction text.
                """);

            var config = new OsnProfileConfig(".", "", "", "Source", "Passport", [], [], []);
            var validation = OsnValidator.Validate(tempBundle, config, updateBundleIndex: false);
            Assert.True(validation.IsSuccess);

            var md = OsnPublicationRenderer.Render("publications/paper.md", validation, config);
            var nulIdx = md.IndexOf('\0');
            Assert.True(nulIdx < 0, $"Found NUL at {nulIdx}: {md[Math.Max(0, nulIdx - 30)..Math.Min(md.Length, nulIdx + 30)].Replace("\0", "<NUL>")}");
            Assert.Contains("# Minimal Paper", md);
            Assert.Contains("*D. Karataev*", md);
            Assert.Contains("## 1. Main Result", md);
            Assert.Contains("Here is the core identity.", md);
            Assert.Contains("### Claim 1. Odd step identity", md);
            Assert.Contains("**Proof:**", md);
            Assert.Contains("Expand $(n+1)^2$.", md);
            Assert.Contains("End of section.", md);
        }
        finally
        {
            if (Directory.Exists(tempBundle)) Directory.Delete(tempBundle, recursive: true);
        }
    }

    [Fact]
    public void WikidataSync_MergesEntitiesIntoCache()
    {
        var cache = new Dictionary<string, WikidataCacheEntry>();
        var apiJson = """
            {
              "entities": {
                "Q3006714": {
                  "labels": {
                    "ru": { "value": "гранецентрированная кубическая решётка" },
                    "en": { "value": "face-centered cubic" }
                  },
                  "aliases": {
                    "ru": [{ "value": "ГЦК" }],
                    "en": [{ "value": "fcc" }]
                  },
                  "claims": {
                    "P2812": [{ "mainsnak": { "datavalue": { "value": "CubicClosePacking" } } }]
                  }
                }
              },
              "success": 1
            }
            """;

        var merged = OsnWikidataSync.MergeApiResponse(cache, apiJson);
        Assert.Equal(1, merged);
        Assert.True(cache.TryGetValue("гранецентрированная кубическая решётка", out var entry));
        Assert.Equal("Q3006714", entry!.Qid);
        Assert.Equal("face-centered cubic", entry.LabelEn);
        Assert.Equal("CubicClosePacking", entry.MathWorldId);
    }

    [Fact]
    public void Portal_RendersAbbreviationsFromMeta()
    {
        var tempBundle = Path.Combine(Path.GetTempPath(), $"osn-abbr-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempBundle, "theories"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "claims"));
        try
        {
            File.WriteAllText(Path.Combine(tempBundle, "theories", "dqm.md"), """
                ---
                type: Theory
                title: "DQM Theory"
                description: "Discrete Quantum Mechanics"
                status: stable
                abbr:
                  DQM: "Discrete Quantum Mechanics"
                  NLSE: "Nonlinear Schrodinger Equation"
                ---
                Core theory using DQM.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "claims", "c1.md"), """
                ---
                type: Claim
                title: "NLSE limit"
                description: "Macro limit"
                status: stable
                ---
                In DQM we obtain NLSE.
                """);

            var outEn = Path.Combine(tempBundle, "out-en");
            var outRu = Path.Combine(tempBundle, "out-ru");
            var profileAbbr = new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["ru"] = new Dictionary<string, string> { ["NLSE"] = "Нелинейное уравнение Шрёдингера" },
                ["en"] = new Dictionary<string, string> { ["NLSE"] = "Nonlinear Schrodinger Equation" }
            };
            var config = new OsnProfileConfig(".", "", "", "Source", "Passport", [new OutputTarget(outEn, "en"), new OutputTarget(outRu, "ru")], [], [], Abbr: profileAbbr);
            var validation = OsnValidator.Validate(tempBundle, config, updateBundleIndex: false);
            Assert.True(validation.IsSuccess);

            OsnPortalGenerator.BuildOutputs(tempBundle, config, validation);
            var renderedEn = File.ReadAllText(Path.Combine(outEn, "claims", "c1.md"));
            var renderedRu = File.ReadAllText(Path.Combine(outRu, "claims", "c1.md"));
            Assert.Contains("*[DQM]: Discrete Quantum Mechanics", renderedEn);
            Assert.Contains("*[NLSE]: Nonlinear Schrodinger Equation", renderedEn);
            Assert.Contains("*[NLSE]: Нелинейное уравнение Шрёдингера", renderedRu);
        }
        finally
        {
            if (Directory.Exists(tempBundle)) Directory.Delete(tempBundle, recursive: true);
        }
    }

    [Fact]
    public void PortalGenerator_PreservesDisplayMathInLists_WithFourSpaceIndent_AndRawBracketOperators()
    {
        var tempBundle = Path.Combine(Path.GetTempPath(), $"osn-math-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempBundle, "claims"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "proofs"));
        try
        {
            File.WriteAllText(Path.Combine(tempBundle, "claims", "c1.md"), """
                ---
                type: Claim
                title: "Operator commutativity"
                description: "Convolution commutes with coboundary."
                status: stable
                ---
                Statement with [self](c1.md).
                """);
            File.WriteAllText(Path.Combine(tempBundle, "proofs", "p1.md"), """
                ---
                type: Proof
                title: "Text proof"
                description: "Indented math block inside ordered list."
                status: stable
                kind: Text
                proves: "claims/c1.md"
                ---
                1. Explicit operator $\mathcal{B}_N[F](x, t)$:

                    $$
                    \mathcal{B}_N[F](x, t) = \sum_{z} W_N(z)\,F(x - z, t).
                    $$
                2. Second item immediately after display math.

                    Continuation after display math.
                """);

            var outDir = Path.Combine(tempBundle, "out");
            var config = new OsnProfileConfig(".", "", "", "Source", "Passport", [new OutputTarget(outDir, "en")], [], []);
            var validation = OsnValidator.Validate(tempBundle, config, updateBundleIndex: false);
            Assert.True(validation.IsSuccess);

            OsnPortalGenerator.BuildOutputs(tempBundle, config, validation);
            var rendered = File.ReadAllText(Path.Combine(outDir, "claims", "c1.md"));

            Assert.Contains("    $$\n    \\mathcal{B}_N[F](x, t) = \\sum_{z} W_N(z)\\,F(x - z, t).\n    $$\n\n2.  Second item", rendered);
            Assert.Contains("\n    Continuation after display math.", rendered);
            Assert.DoesNotContain("\n        Continuation after display math.", rendered);
            Assert.DoesNotContain("       $$", rendered);
            Assert.DoesNotContain("(x, t \"\")", rendered);
            Assert.DoesNotContain("(c1.md \"\")", rendered);
        }
        finally
        {
            if (Directory.Exists(tempBundle)) Directory.Delete(tempBundle, recursive: true);
        }
    }

    [Fact]
    public void PortalGenerator_RendersPredictionsAndNextStepsSeparatelyFromClaimGraph()
    {
        var tempBundle = Path.Combine(Path.GetTempPath(), $"osn-pred-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempBundle, "claims"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "predictions"));
        Directory.CreateDirectory(Path.Combine(tempBundle, "next-steps"));
        try
        {
            File.WriteAllText(Path.Combine(tempBundle, "claims", "thm-01.md"), """
                ---
                type: Claim
                title: "Proven theorem"
                description: "Strictly proved core theorem."
                status: stable
                domain: math
                sort: M
                osn_kind: Theorem
                ---
                Proven statement.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "predictions", "pred-01.md"), """
                ---
                type: Claim
                title: "Quantitative prediction"
                description: "Falsifiable laboratory prediction."
                status: draft
                domain: chemistry
                sort: "M->T"
                osn_kind: Prediction
                depends_on:
                  - claims/thm-01.md
                ---
                Prediction statement.
                """);
            File.WriteAllText(Path.Combine(tempBundle, "next-steps", "hyp-01.md"), """
                ---
                type: Claim
                title: "Working hypothesis"
                description: "Open theoretical bridge."
                status: draft
                domain: biology
                sort: "M->T"
                osn_kind: Hypothesis
                depends_on:
                  - claims/thm-01.md
                ---
                Hypothesis statement.
                """);

            var outEn = Path.Combine(tempBundle, "out-en");
            var outRu = Path.Combine(tempBundle, "out-ru");
            var config = new OsnProfileConfig(
                ".", "", "", "Source", "Passport",
                [new OutputTarget(outEn, "en"), new OutputTarget(outRu, "ru")],
                [new SortPurityGuard("M", new HashSet<string>(StringComparer.Ordinal) { "T", "M->T" })],
                []);

            var validation = OsnValidator.Validate(tempBundle, config, updateBundleIndex: true);
            Assert.True(validation.IsSuccess);
            Assert.Single(validation.TopologicalClaims);
            Assert.Equal("claims/thm-01.md", validation.TopologicalClaims[0]);

            var bundleIndex = File.ReadAllText(Path.Combine(tempBundle, "index.md"));
            Assert.Contains("# Predictions", bundleIndex);
            Assert.Contains("# Next Steps (Hypotheses)", bundleIndex);

            OsnPortalGenerator.BuildOutputs(tempBundle, config, validation);
            var indexEn = File.ReadAllText(Path.Combine(outEn, "index.md"));
            var indexRu = File.ReadAllText(Path.Combine(outRu, "index.md"));

            Assert.Contains("Claim Graph (topological order, 1 claims)", indexEn);
            Assert.Contains("## Testable Predictions (predictions/)", indexEn);
            Assert.Contains("`chemistry` — [Quantitative prediction](predictions/pred-01.md)", indexEn);
            Assert.Contains("## Open Hypotheses (next-steps/)", indexEn);
            Assert.Contains("`biology` — [Working hypothesis](next-steps/hyp-01.md)", indexEn);

            Assert.Contains("## Проверяемые предсказания (predictions/)", indexRu);
            Assert.Contains("## Открытые гипотезы (next-steps/)", indexRu);
        }
        finally
        {
            if (Directory.Exists(tempBundle)) Directory.Delete(tempBundle, recursive: true);
        }
    }
}
