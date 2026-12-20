using System.Reflection;
using System.Text.Json;

namespace OpenScienceNetwork;

internal sealed class OsnLabels
{
    private readonly IReadOnlyDictionary<string, string> _map;

    private OsnLabels(IReadOnlyDictionary<string, string> map) => _map = map;

    public string this[string key] => _map.TryGetValue(key, out var val) ? val : key;

    public string Format(string key, params object[] args) => string.Format(this[key], args);

    public string RoleLabel(string osnKind) => osnKind switch
    {
        "Definition" => this["role_definition"],
        "Axiom" => this["role_axiom"],
        "Lemma" => this["role_lemma"],
        "Theorem" => this["role_theorem"],
        "Corollary" => this["role_corollary"],
        "Claim" => this["role_claim"],
        "Problem" => this["role_problem"],
        _ => osnKind
    };

    public static OsnLabels Resolve(string? lang, OsnProfileConfig? config = null)
    {
        var isRu = (lang ?? "").StartsWith("ru", StringComparison.OrdinalIgnoreCase);
        var langKey = isRu ? "ru" : "en";
        var merged = new Dictionary<string, string>(LoadEmbedded(langKey), StringComparer.OrdinalIgnoreCase);

        if (config?.Labels is not null)
        {
            if (config.Labels.TryGetValue(langKey, out var langOverrides))
            {
                foreach (var (k, v) in langOverrides) merged[k] = v;
            }
            if (!string.IsNullOrWhiteSpace(lang) && !string.Equals(lang, langKey, StringComparison.OrdinalIgnoreCase) &&
                config.Labels.TryGetValue(lang, out var exactOverrides))
            {
                foreach (var (k, v) in exactOverrides) merged[k] = v;
            }
        }
        return new OsnLabels(merged);
    }

    private static IReadOnlyDictionary<string, string> LoadEmbedded(string langKey)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = $"OpenScienceNetwork.labels.{langKey}.json";
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded language profile '{resourceName}'.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
