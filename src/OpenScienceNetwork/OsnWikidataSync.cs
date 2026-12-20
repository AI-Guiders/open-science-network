using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenScienceNetwork;

public sealed record OsnWikidataSyncResult(int TotalQids, int FetchedQids, string CachePath);

public sealed record WikidataCacheEntry(
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("qid")] string Qid,
    [property: JsonPropertyName("label_ru")] string LabelRu,
    [property: JsonPropertyName("label_en")] string LabelEn,
    [property: JsonPropertyName("aliases_ru")] List<string> AliasesRu,
    [property: JsonPropertyName("aliases_en")] List<string> AliasesEn,
    [property: JsonPropertyName("mathworld_id")] string MathWorldId,
    [property: JsonPropertyName("eom_id")] string EomId,
    [property: JsonPropertyName("proofwiki_id")] string ProofWikiId,
    [property: JsonPropertyName("nlab_id")] string NlabId,
    [property: JsonPropertyName("bre_id")] string BreId,
    [property: JsonPropertyName("qudt_dimension")] string QudtDimension,
    [property: JsonPropertyName("did_you_mean")] List<string> DidYouMean);

internal sealed record WikidataApiResponse(
    [property: JsonPropertyName("entities")] Dictionary<string, WikidataEntityDto>? Entities);

internal sealed record WikidataEntityDto(
    [property: JsonPropertyName("missing")] JsonElement? Missing,
    [property: JsonPropertyName("labels")] Dictionary<string, WikidataValueDto>? Labels,
    [property: JsonPropertyName("aliases")] Dictionary<string, List<WikidataValueDto>>? Aliases,
    [property: JsonPropertyName("claims")] Dictionary<string, List<WikidataClaimDto>>? Claims);

internal sealed record WikidataValueDto(
    [property: JsonPropertyName("value")] string? Value);

internal sealed record WikidataClaimDto(
    [property: JsonPropertyName("mainsnak")] WikidataSnakDto? MainSnak);

internal sealed record WikidataSnakDto(
    [property: JsonPropertyName("datavalue")] WikidataDataValueDto? DataValue);

internal sealed record WikidataDataValueDto(
    [property: JsonPropertyName("value")] JsonElement Value);

public static class OsnWikidataSync
{
    private const string DefaultUserAgent = "OpenScienceNetwork/1.0 (+https://github.com/AI-Guiders/open-science-network)";
    private const string WikidataApiBase = "https://www.wikidata.org/w/api.php";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static async Task<OsnWikidataSyncResult> SyncAsync(
        string baseDir,
        OsnProfileConfig config,
        OsnValidationResult validation,
        bool refreshAll = false,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(config.WikidataCache))
        {
            throw new InvalidOperationException("profile.json does not configure 'wikidata_cache'.");
        }

        var cachePath = Path.Combine(baseDir, config.WikidataCache.Replace('/', Path.DirectorySeparatorChar));
        var cache = LoadOrCreateCache(cachePath);

        var existingQids = cache.Values
            .Select(v => v.Qid)
            .Where(q => !string.IsNullOrWhiteSpace(q))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var bundleQids = validation.Documents.Values
            .Select(d => d.GetProfile<OsnNodeMeta>()?.Wikidata ?? "")
            .Where(q => !string.IsNullOrWhiteSpace(q))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(q => q, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var toFetch = refreshAll
            ? bundleQids
            : bundleQids.Where(q => !existingQids.Contains(q)).ToList();

        if (toFetch.Count == 0)
        {
            return new OsnWikidataSyncResult(bundleQids.Count, 0, cachePath);
        }

        var ownsClient = httpClient is null;
        var client = httpClient ?? CreateHttpClient();
        var fetched = 0;

        try
        {
            foreach (var batch in toFetch.Chunk(50))
            {
                var ids = string.Join("|", batch);
                var url = $"{WikidataApiBase}?action=wbgetentities&ids={Uri.EscapeDataString(ids)}&props=labels|aliases|claims&languages=ru|en&format=json";
                using var resp = await client.GetAsync(url, cancellationToken);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync(cancellationToken);
                fetched += MergeApiResponse(cache, json);
            }
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }

        var parentDir = Path.GetDirectoryName(cachePath);
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        await File.WriteAllTextAsync(cachePath, JsonSerializer.Serialize(cache, WriteOptions) + Environment.NewLine, Encoding.UTF8, cancellationToken);
        return new OsnWikidataSyncResult(bundleQids.Count, fetched, cachePath);
    }

    public static int MergeApiResponse(IDictionary<string, WikidataCacheEntry> cache, string apiJson)
    {
        var response = JsonSerializer.Deserialize<WikidataApiResponse>(apiJson);
        if (response?.Entities is null) return 0;

        var count = 0;
        foreach (var (qid, entity) in response.Entities)
        {
            if (entity.Missing.HasValue) continue;

            var labelRu = entity.Labels?.GetValueOrDefault("ru")?.Value ?? "";
            var labelEn = entity.Labels?.GetValueOrDefault("en")?.Value ?? "";
            var key = !string.IsNullOrWhiteSpace(labelRu) ? labelRu : (!string.IsNullOrWhiteSpace(labelEn) ? labelEn : qid);

            var aliasesRu = entity.Aliases?.GetValueOrDefault("ru")?.Select(a => a.Value ?? "").Where(s => s.Length > 0).ToList() ?? [];
            var aliasesEn = entity.Aliases?.GetValueOrDefault("en")?.Select(a => a.Value ?? "").Where(s => s.Length > 0).ToList() ?? [];

            var entry = new WikidataCacheEntry(
                Query: key,
                Ok: true,
                Source: "wikidata",
                Qid: qid,
                LabelRu: labelRu,
                LabelEn: labelEn,
                AliasesRu: aliasesRu,
                AliasesEn: aliasesEn,
                MathWorldId: ReadClaimString(entity.Claims, "P2812"),
                EomId: ReadClaimString(entity.Claims, "P7554"),
                ProofWikiId: ReadClaimString(entity.Claims, "P6781"),
                NlabId: ReadClaimString(entity.Claims, "P4215"),
                BreId: ReadClaimString(entity.Claims, "P11514"),
                QudtDimension: ReadClaimString(entity.Claims, "P13625"),
                DidYouMean: []);

            foreach (var oldKey in cache.Where(kv => string.Equals(kv.Value.Qid, qid, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
            {
                cache.Remove(oldKey);
            }

            cache[key] = entry;
            count++;
        }

        return count;
    }

    private static Dictionary<string, WikidataCacheEntry> LoadOrCreateCache(string cachePath)
    {
        if (!File.Exists(cachePath)) return new Dictionary<string, WikidataCacheEntry>(StringComparer.Ordinal);
        var raw = File.ReadAllText(cachePath, Encoding.UTF8);
        return JsonSerializer.Deserialize<Dictionary<string, WikidataCacheEntry>>(raw)
            ?? new Dictionary<string, WikidataCacheEntry>(StringComparer.Ordinal);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(DefaultUserAgent);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    private static string ReadClaimString(Dictionary<string, List<WikidataClaimDto>>? claims, string propertyId)
    {
        if (claims is null || !claims.TryGetValue(propertyId, out var list)) return "";
        foreach (var c in list)
        {
            var val = c.MainSnak?.DataValue?.Value;
            if (val is { ValueKind: JsonValueKind.String } s)
            {
                return s.GetString() ?? "";
            }
        }
        return "";
    }
}
