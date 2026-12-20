using System.Text;
using OpenScienceNetwork;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: osn <validate|build|publish|wikidata> <profile.json> [publication-rel-path] [-o <output.md>] [--refresh]");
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
if (result.PublicationErrors is not null)
{
    foreach (var pe in result.PublicationErrors)
    {
        Console.Error.WriteLine($"  {pe}");
    }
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

if (command == "publish")
{
    string? pubPathArg = null;
    string? outFileArg = null;
    for (var i = 2; i < args.Length; i++)
    {
        if (args[i] == "-o" && i + 1 < args.Length)
        {
            outFileArg = args[++i];
        }
        else if (pubPathArg is null)
        {
            pubPathArg = args[i].Replace('\\', '/').TrimStart('/');
        }
    }

    var pubKeys = result.Documents
        .Where(kv => string.Equals(kv.Value.Frontmatter?.Type, "Publication", StringComparison.Ordinal))
        .Select(kv => kv.Key)
        .OrderBy(k => k, StringComparer.Ordinal)
        .ToList();

    if (pubPathArg is not null)
    {
        if (!result.Documents.ContainsKey(pubPathArg))
        {
            Console.Error.WriteLine($"Publication not found: {pubPathArg}");
            return 1;
        }
        pubKeys = [pubPathArg];
    }
    else if (pubKeys.Count == 0)
    {
        Console.Error.WriteLine("No Publication documents found in bundle.");
        return 1;
    }

    foreach (var key in pubKeys)
    {
        var rendered = OsnPublicationRenderer.Render(key, result, config);
        if (outFileArg is not null && pubKeys.Count == 1)
        {
            var fullOut = Path.GetFullPath(outFileArg);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, rendered, new UTF8Encoding(false));
            Console.WriteLine($"Published {key} -> {fullOut}");
        }
        else
        {
            var defaultOut = Path.Combine(baseDir, "_published", Path.GetFileName(key));
            Directory.CreateDirectory(Path.GetDirectoryName(defaultOut)!);
            File.WriteAllText(defaultOut, rendered, new UTF8Encoding(false));
            Console.WriteLine($"Published {key} -> {defaultOut}");
        }
    }
    return 0;
}

if (command == "wikidata")
{
    var refreshAll = args.Skip(2).Any(a => string.Equals(a, "--refresh", StringComparison.OrdinalIgnoreCase));
    var sync = await OsnWikidataSync.SyncAsync(baseDir, config, result, refreshAll);
    Console.WriteLine($"Wikidata sync: TotalQids={sync.TotalQids}, Fetched={sync.FetchedQids}, Cache={sync.CachePath}");
    return 0;
}

Console.Error.WriteLine($"Unknown command: {command}");
return 1;
