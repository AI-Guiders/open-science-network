using OpenScienceNetwork;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: osn <validate|build> <profile.json>");
    return 1;
}

var command = args[0].Trim().ToLowerInvariant();
var profilePath = Path.GetFullPath(args[1]);
if (!File.Exists(profilePath))
{
    Console.Error.WriteLine($"Profile not found: {profilePath}");
    return 1;
}

var baseDir = Path.GetDirectoryName(profilePath)!;
if (string.Equals(Path.GetFileName(baseDir), "research", StringComparison.OrdinalIgnoreCase))
{
    baseDir = Path.GetDirectoryName(baseDir)!;
}

var config = OsnProfileConfig.Load(profilePath);
var updateIndex = command == "build";
var result = OsnValidator.Validate(baseDir, config, updateBundleIndex: updateIndex);

var okf = result.OkfResult;
Console.WriteLine($"OSN / OKF v{okf.OkfVersion}: Files={okf.FilesChecked}, Concepts={okf.ConceptCount}, Errors={okf.ErrorCount}, Warnings={okf.WarningCount}");
foreach (var f in okf.Findings)
{
    Console.WriteLine($"  {f.Severity} {f.Code} [{f.RelativePath}:{f.Line}]: {f.Message}");
}
foreach (var se in result.SortPurityErrors)
{
    Console.Error.WriteLine($"  {se}");
}

if (!result.IsSuccess)
{
    return 1;
}

if (command == "build")
{
    OsnPortalGenerator.BuildOutputs(baseDir, config, result);
    Console.WriteLine($"Built {result.Documents.Count} pages into {string.Join(", ", config.Outputs.Select(o => o.Dir))} (DAG: {result.TopologicalClaims.Count} claims).");
    return 0;
}

if (command == "validate")
{
    Console.WriteLine($"Validation passed (DAG: {result.TopologicalClaims.Count} claims).");
    return 0;
}

Console.Error.WriteLine($"Unknown command: {command}");
return 1;
