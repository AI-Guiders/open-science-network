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
            Assert.Contains("План эксперимента", claimPage);
            Assert.Contains("Доказательство (`Text`)", claimPage);
            Assert.Contains("Доказательство (`Computational`)", claimPage);

            var problemPage = File.ReadAllText(Path.Combine(tempSite, "problems", "prob-01.md"));
            Assert.Contains("Решение (`Text`)", problemPage);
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
}
