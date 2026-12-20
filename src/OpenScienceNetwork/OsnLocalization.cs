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
        var baseMap = isRu ? RuDefaults : EnDefaults;
        if (config?.Labels is null || config.Labels.Count == 0)
        {
            return new OsnLabels(baseMap);
        }

        var merged = new Dictionary<string, string>(baseMap, StringComparer.OrdinalIgnoreCase);
        var langKey = isRu ? "ru" : "en";
        if (config.Labels.TryGetValue(langKey, out var langOverrides))
        {
            foreach (var (k, v) in langOverrides) merged[k] = v;
        }
        if (!string.IsNullOrWhiteSpace(lang) && !string.Equals(lang, langKey, StringComparison.OrdinalIgnoreCase) &&
            config.Labels.TryGetValue(lang, out var exactOverrides))
        {
            foreach (var (k, v) in exactOverrides) merged[k] = v;
        }
        return new OsnLabels(merged);
    }

    private static readonly IReadOnlyDictionary<string, string> RuDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["bundle_title"] = "Исследовательский бандл (OKF / OSN)",
        ["bundle_subtitle_prefix"] = "Сгенерировано автоматически из OKF-бандла с помощью ",
        ["bundle_subtitle_suffix"] = ".",
        ["theories_heading"] = "Теории (Theory)",
        ["claim_graph_heading"] = "Граф утверждений (топологический порядок, {0} шт.)",
        ["publications_heading"] = "Публикации (Publication)",
        ["plans_heading"] = "Планы экспериментов (ExperimentPlan)",
        ["proofs_heading"] = "Доказательства (Proof)",
        ["problems_heading"] = "Задачи (Problem)",
        ["solutions_heading"] = "Решения (Solution)",
        ["entities_heading"] = "Сущности (Entity)",
        ["definitions_heading"] = "Определения (Definition)",
        ["operators_heading"] = "Операторы (Operator)",
        ["diary_heading"] = "Записи исследовательского дневника",
        ["hypotheses_heading"] = "Открытые гипотезы (next-steps/)",
        ["prerequisites"] = "Предпосылки",
        ["dependents"] = "Следствия",
        ["abstract"] = "Аннотация.",
        ["acknowledgments"] = "Благодарности",
        ["statement_verb"] = "Постановка",
        ["plan_verb"] = "План эксперимента",
        ["proof_verb"] = "Доказательство",
        ["solution_verb"] = "Решение",
        ["formal_verification"] = "Формальная верификация ({0}):",
        ["type"] = "Тип:",
        ["domain"] = "Домен:",
        ["sort"] = "Сорт:",
        ["status"] = "Статус:",
        ["dag_order"] = "Порядок в DAG:",
        ["language"] = "Язык:",
        ["signature"] = "Сигнатура",
        ["proves"] = "Доказывает",
        ["states"] = "Формулирует",
        ["solves"] = "Решает",
        ["verifies"] = "Проверяет",
        ["plan"] = "План эксперимента",
        ["solution_kind"] = "Вид решения",
        ["statement_kind"] = "Вид постановки",
        ["proof_kind"] = "Вид доказательства",
        ["verifier"] = "Прувер / верификатор",
        ["file"] = "Файл:",
        ["files"] = "Файлы:",
        ["theorem"] = "Теорема",
        ["citation"] = "Публикация",
        ["external_link"] = "Внешняя ссылка:",
        ["source_link"] = "источник",
        ["link"] = "Ссылка:",
        ["falsification"] = "Критерий фальсификации",
        ["study_design"] = "Дизайн (DoE)",
        ["equipment"] = "Оборудование",
        ["uncertainty"] = "Погрешность / мера согласия",
        ["dataset"] = "Набор данных",
        ["seed"] = "Сид / старт",
        ["run_parameters"] = "Параметры прогона",
        ["parameters"] = "Параметры:",
        ["seed_word"] = "сид",
        ["params_word"] = "параметры",
        ["entity"] = "Сущность:",
        ["paired_sort"] = "Парный сорт ({0}):",
        ["sort_m"] = "Представление в сорте M",
        ["sort_t"] = "Представление в сорте T",
        ["wikidata"] = "Wikidata / Справочники:",
        ["precondition"] = "Предусловие",
        ["postcondition"] = "Постусловие",
        ["passport_title"] = "Паспорт OKF / OSN",
        ["default_label"] = "Источник",
        ["role_definition"] = "Определение",
        ["role_axiom"] = "Аксиома",
        ["role_lemma"] = "Лемма",
        ["role_theorem"] = "Теорема",
        ["role_corollary"] = "Следствие",
        ["role_claim"] = "Утверждение",
        ["role_problem"] = "Задача"
    };

    private static readonly IReadOnlyDictionary<string, string> EnDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["bundle_title"] = "Research Bundle (OKF / OSN)",
        ["bundle_subtitle_prefix"] = "Generated automatically from the OKF bundle via ",
        ["bundle_subtitle_suffix"] = ".",
        ["theories_heading"] = "Theories (Theory)",
        ["claim_graph_heading"] = "Claim Graph (topological order, {0} claims)",
        ["publications_heading"] = "Publications (Publication)",
        ["plans_heading"] = "Experiment Plans (ExperimentPlan)",
        ["proofs_heading"] = "Proofs (Proof)",
        ["problems_heading"] = "Problems (Problem)",
        ["solutions_heading"] = "Solutions (Solution)",
        ["entities_heading"] = "Entities (Entity)",
        ["definitions_heading"] = "Definitions (Definition)",
        ["operators_heading"] = "Operators (Operator)",
        ["diary_heading"] = "Research Diary",
        ["hypotheses_heading"] = "Open Hypotheses (next-steps/)",
        ["prerequisites"] = "Prerequisites",
        ["dependents"] = "Dependents",
        ["abstract"] = "Abstract.",
        ["acknowledgments"] = "Acknowledgments",
        ["statement_verb"] = "Statement",
        ["plan_verb"] = "Experiment Plan",
        ["proof_verb"] = "Proof",
        ["solution_verb"] = "Solution",
        ["formal_verification"] = "Formal verification ({0}):",
        ["type"] = "Type:",
        ["domain"] = "Domain:",
        ["sort"] = "Sort:",
        ["status"] = "Status:",
        ["dag_order"] = "DAG order:",
        ["language"] = "Language:",
        ["signature"] = "Signature",
        ["proves"] = "Proves",
        ["states"] = "States",
        ["solves"] = "Solves",
        ["verifies"] = "Verifies",
        ["plan"] = "Experiment Plan",
        ["solution_kind"] = "Solution kind",
        ["statement_kind"] = "Statement kind",
        ["proof_kind"] = "Proof kind",
        ["verifier"] = "Prover / verifier",
        ["file"] = "File:",
        ["files"] = "Files:",
        ["theorem"] = "Theorem",
        ["citation"] = "Citation",
        ["external_link"] = "External link:",
        ["source_link"] = "source",
        ["link"] = "Link:",
        ["falsification"] = "Falsification",
        ["study_design"] = "Study design (DoE)",
        ["equipment"] = "Equipment",
        ["uncertainty"] = "Uncertainty / agreement",
        ["dataset"] = "Dataset",
        ["seed"] = "Seed / start",
        ["run_parameters"] = "Run parameters",
        ["parameters"] = "Parameters:",
        ["seed_word"] = "seed",
        ["params_word"] = "parameters",
        ["entity"] = "Entity:",
        ["paired_sort"] = "Paired sort ({0}):",
        ["sort_m"] = "Representation in sort M",
        ["sort_t"] = "Representation in sort T",
        ["wikidata"] = "Wikidata / References:",
        ["precondition"] = "Precondition",
        ["postcondition"] = "Postcondition",
        ["passport_title"] = "OKF / OSN Passport",
        ["default_label"] = "Source",
        ["role_definition"] = "Definition",
        ["role_axiom"] = "Axiom",
        ["role_lemma"] = "Lemma",
        ["role_theorem"] = "Theorem",
        ["role_corollary"] = "Corollary",
        ["role_claim"] = "Claim",
        ["role_problem"] = "Problem"
    };
}
