using System.Text;
using System.Text.Json;
using OpenKnowledgeFormat;

namespace OpenScienceNetwork;

public sealed record WikidataEntry(string Label, string MathWorld, string Eom, string ProofWiki, string Nlab, string Bre);

public static class OsnPortalGenerator
{
    public static void BuildOutputs(string baseDir, OsnProfileConfig config, OsnValidationResult validation)
    {
        var wikidataPath = string.IsNullOrWhiteSpace(config.WikidataCache)
            ? ""
            : Path.GetFullPath(Path.Combine(baseDir, config.WikidataCache));
        var wikidataByQid = LoadWikidataCache(wikidataPath);

        foreach (var outputTarget in config.Outputs)
        {
            var outRoot = Path.GetFullPath(Path.Combine(baseDir, outputTarget.Dir));
            if (Directory.Exists(outRoot))
            {
                foreach (var existing in Directory.GetFiles(outRoot, "*.md", SearchOption.AllDirectories))
                {
                    File.Delete(existing);
                }
            }

            for (var i = 0; i < validation.TopologicalClaims.Count; i++)
            {
                RenderConceptPage(
                    outRoot,
                    validation.TopologicalClaims[i],
                    validation.Documents,
                    validation.Bodies,
                    validation.Graph,
                    validation.TopologicalClaims,
                    i,
                    wikidataByQid,
                    config);
            }

            foreach (var rel in validation.Documents.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                if (rel.StartsWith("claims/", StringComparison.Ordinal)) continue;
                RenderConceptPage(
                    outRoot,
                    rel,
                    validation.Documents,
                    validation.Bodies,
                    validation.Graph,
                    validation.TopologicalClaims,
                    null,
                    wikidataByQid,
                    config);
            }

            RenderPortalIndex(outRoot, outputTarget.Lang, validation.Documents, validation.TopologicalClaims);
        }
    }

    private static string RelLink(string fromRel, string toRel)
    {
        var fromDir = Path.GetDirectoryName(fromRel.Replace('/', Path.DirectorySeparatorChar)) ?? "";
        var rel = Path.GetRelativePath(
            string.IsNullOrEmpty(fromDir) ? "." : fromDir,
            toRel.Replace('/', Path.DirectorySeparatorChar));
        return rel.Replace('\\', '/');
    }

    private static Dictionary<string, WikidataEntry> LoadWikidataCache(string path)
    {
        var map = new Dictionary<string, WikidataEntry>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return map;
        using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var el = prop.Value;
            var qid = el.TryGetProperty("qid", out var q) ? q.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(qid) || map.ContainsKey(qid)) continue;
            var labelRu = el.TryGetProperty("label_ru", out var lr) ? lr.GetString() ?? "" : "";
            var labelEn = el.TryGetProperty("label_en", out var le) ? le.GetString() ?? "" : "";
            var label = !string.IsNullOrWhiteSpace(labelRu) ? labelRu : labelEn;
            var mw = el.TryGetProperty("mathworld_id", out var m) ? m.GetString() ?? "" : "";
            var eom = el.TryGetProperty("eom_id", out var e) ? e.GetString() ?? "" : "";
            var pw = el.TryGetProperty("proofwiki_id", out var p) ? p.GetString() ?? "" : "";
            var nl = el.TryGetProperty("nlab_id", out var n) ? n.GetString() ?? "" : "";
            var bre = el.TryGetProperty("bre_id", out var b) ? b.GetString() ?? "" : "";
            map[qid] = new WikidataEntry(label, mw, eom, pw, nl, bre);
        }
        return map;
    }

    private static string StripLeadingH1(string body)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[0].StartsWith("# ", StringComparison.Ordinal))
        {
            lines.RemoveAt(0);
            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
            {
                lines.RemoveAt(0);
            }
        }
        return string.Join("\n", lines);
    }

    private static void RenderConceptPage(
        string outRoot,
        string rel,
        IReadOnlyDictionary<string, ConceptDocument> docs,
        IReadOnlyDictionary<string, string> bodies,
        ConceptGraph graph,
        IReadOnlyList<string> topoClaims,
        int? topoIndex,
        IReadOnlyDictionary<string, WikidataEntry> wikidataByQid,
        OsnProfileConfig config)
    {
        var doc = docs[rel];
        var fm = doc.Frontmatter!;
        var title = fm.Title ?? rel;
        var kind = OsnValidator.GetExt(doc, "osn_kind") ?? fm.Type ?? "Note";
        var domain = OsnValidator.GetExt(doc, "domain");
        var sort = OsnValidator.GetExt(doc, "sort");
        var status = fm.Status ?? "draft";
        var lang = OsnValidator.GetExt(doc, "language") ?? "ru-RU";

        var lines = new List<string> { $"# {title}", "" };
        var domStr = string.IsNullOrWhiteSpace(domain) ? "" : $" · **Домен:** `{domain}`";
        var sortStr = string.IsNullOrWhiteSpace(sort) ? "" : $" · **Сорт:** `{sort}`";
        var orderStr = topoIndex is int idx ? $" · **Порядок в DAG:** `{idx + 1}/{topoClaims.Count}`" : "";

        lines.Add($"!!! info \"{config.PassportTitle}\"");
        lines.Add($"    - **Тип:** `{fm.Type}` (`{kind}`){domStr}{sortStr} · **Статус:** `{status}`{orderStr} · **Язык:** `{lang}`");

        AddPassportField(lines, "Сигнатура", OsnValidator.GetExt(doc, "signature"), backtick: true);
        AddPassportLink(lines, "Доказывает", OsnValidator.GetExt(doc, "proves"), rel, docs);
        AddPassportLink(lines, "Формулирует", OsnValidator.GetExt(doc, "states"), rel, docs);
        AddPassportLink(lines, "Решает", OsnValidator.GetExt(doc, "solves"), rel, docs);
        AddPassportLink(lines, "Проверяет", OsnValidator.GetExt(doc, "verifies"), rel, docs);
        AddPassportLink(lines, "План эксперимента", OsnValidator.GetExt(doc, "plan"), rel, docs);

        var proofKind = OsnValidator.GetExt(doc, "kind");
        if (!string.IsNullOrWhiteSpace(proofKind))
        {
            var kindLabel = !string.IsNullOrWhiteSpace(OsnValidator.GetExt(doc, "solves"))
                ? "Вид решения"
                : (!string.IsNullOrWhiteSpace(OsnValidator.GetExt(doc, "states")) ? "Вид постановки" : "Вид доказательства");
            lines.Add($"    - **{kindLabel}:** `{proofKind}`");
        }

        AddPassportField(lines, "Прувер / верификатор", OsnValidator.GetExt(doc, "prover") ?? OsnValidator.GetExt(doc, "verifier"), backtick: true);

        var fileRefs = OsnValidator.GetExtList(doc, "file");
        if (fileRefs.Count == 1)
        {
            var f = fileRefs[0];
            lines.Add($"    - **Файл:** [`{f}`]({config.ResolveSourceUrl(f)})");
        }
        else if (fileRefs.Count > 1)
        {
            var links = string.Join(" · ", fileRefs.Select(f => $"[`{f}`]({config.ResolveSourceUrl(f)})"));
            lines.Add($"    - **Файлы:** {links}");
        }

        AddPassportField(lines, "Теорема", OsnValidator.GetExt(doc, "theorem"), backtick: true);
        AddPassportField(lines, "Публикация", OsnValidator.GetExt(doc, "citation"), backtick: false);

        var extUrl = OsnValidator.GetExt(doc, "url");
        if (!string.IsNullOrWhiteSpace(extUrl)) lines.Add($"    - **Внешняя ссылка:** [{extUrl}]({extUrl})");

        AddPassportField(lines, "Критерий фальсификации", OsnValidator.GetExt(doc, "falsification"), backtick: false);
        AddPassportField(lines, "Дизайн (DoE)", OsnValidator.GetExt(doc, "study_design"), backtick: true);
        AddPassportField(lines, "Оборудование", OsnValidator.GetExt(doc, "equipment"), backtick: false);
        AddPassportField(lines, "Погрешность / мера согласия", OsnValidator.GetExt(doc, "uncertainty"), backtick: false);
        AddPassportField(lines, "Набор данных", OsnValidator.GetExt(doc, "dataset"), backtick: true);
        AddPassportField(lines, "Сид / старт", OsnValidator.GetExt(doc, "seed"), backtick: true);
        AddPassportField(lines, "Параметры прогона", OsnValidator.GetExt(doc, "run_parameters"), backtick: true);

        var entityRef = OsnValidator.GetExt(doc, "entity");
        if (!string.IsNullOrWhiteSpace(entityRef) && docs.TryGetValue(entityRef, out var entityDoc))
        {
            lines.Add($"    - **Сущность:** [{entityDoc.Frontmatter!.Title}]({RelLink(rel, entityRef)})");
            var twinKey = string.Equals(sort, "M", StringComparison.Ordinal) ? "sort_t"
                : string.Equals(sort, "T", StringComparison.Ordinal) ? "sort_m" : null;
            var twinRef = twinKey is not null ? OsnValidator.GetExt(entityDoc, twinKey) : null;
            if (!string.IsNullOrWhiteSpace(twinRef) && docs.TryGetValue(twinRef, out var twinDoc))
            {
                var twinSortLabel = string.Equals(sort, "M", StringComparison.Ordinal) ? "T" : "M";
                lines.Add($"    - **Парный сорт ({twinSortLabel}):** [{twinDoc.Frontmatter!.Title}]({RelLink(rel, twinRef)})");
            }
        }

        AddPassportLink(lines, "Представление в сорте M", OsnValidator.GetExt(doc, "sort_m"), rel, docs);
        AddPassportLink(lines, "Представление в сорте T", OsnValidator.GetExt(doc, "sort_t"), rel, docs);

        var wikidata = OsnValidator.GetExt(doc, "wikidata");
        if (!string.IsNullOrWhiteSpace(wikidata))
        {
            var refs = new List<string>();
            if (wikidataByQid.TryGetValue(wikidata, out var wd))
            {
                var wdLabel = string.IsNullOrWhiteSpace(wd.Label) ? wikidata : $"{wd.Label} (`{wikidata}`)";
                refs.Add($"[{wdLabel}](https://www.wikidata.org/wiki/{wikidata})");
                if (!string.IsNullOrWhiteSpace(wd.MathWorld)) refs.Add($"[MathWorld](https://mathworld.wolfram.com/{wd.MathWorld}.html)");
                if (!string.IsNullOrWhiteSpace(wd.Eom)) refs.Add($"[EoM](https://encyclopediaofmath.org/wiki/{wd.Eom})");
                if (!string.IsNullOrWhiteSpace(wd.ProofWiki)) refs.Add($"[ProofWiki](https://proofwiki.org/wiki/{wd.ProofWiki})");
                if (!string.IsNullOrWhiteSpace(wd.Nlab)) refs.Add($"[nLab](https://ncatlab.org/nlab/show/{wd.Nlab})");
                if (!string.IsNullOrWhiteSpace(wd.Bre)) refs.Add($"[БРЭ](https://old.bigenc.ru/text/{wd.Bre})");
            }
            else
            {
                refs.Add($"[`{wikidata}`](https://www.wikidata.org/wiki/{wikidata})");
            }
            lines.Add($"    - **Wikidata / Справочники:** {string.Join(" · ", refs)}");
        }

        AddPassportField(lines, "Предусловие `{P}`", OsnValidator.GetExt(doc, "hoare_pre"), backtick: false);
        AddPassportField(lines, "Постусловие `{Q}`", OsnValidator.GetExt(doc, "hoare_post"), backtick: false);
        lines.Add("");

        var deps = graph.GetDependencies(rel);
        if (deps.Count > 0)
        {
            lines.Add("## Предпосылки (сгенерировано из `depends_on`)");
            lines.Add("");
            foreach (var dep in deps)
            {
                lines.Add($"- [{docs[dep].Frontmatter!.Title}]({RelLink(rel, dep)})");
            }
            lines.Add("");
        }

        var bodyText = StripLeadingH1(bodies[rel]);
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            lines.Add(bodyText);
            lines.Add("");
        }

        var attachedItems = docs
            .Where(kv => string.Equals(OsnValidator.GetExt(kv.Value, "proves"), rel, StringComparison.Ordinal)
                      || string.Equals(OsnValidator.GetExt(kv.Value, "states"), rel, StringComparison.Ordinal)
                      || string.Equals(OsnValidator.GetExt(kv.Value, "solves"), rel, StringComparison.Ordinal)
                      || string.Equals(OsnValidator.GetExt(kv.Value, "verifies"), rel, StringComparison.Ordinal)
                      || string.Equals(OsnValidator.GetExt(kv.Value, "plan"), rel, StringComparison.Ordinal))
            .OrderBy(kv => !string.IsNullOrWhiteSpace(OsnValidator.GetExt(kv.Value, "states")) ? 0 : (!string.IsNullOrWhiteSpace(OsnValidator.GetExt(kv.Value, "verifies")) ? 0 : 1))
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .ToArray();

        foreach (var (pRel, pDoc) in attachedItems)
        {
            var isState = !string.IsNullOrWhiteSpace(OsnValidator.GetExt(pDoc, "states"));
            var isSol = !string.IsNullOrWhiteSpace(OsnValidator.GetExt(pDoc, "solves"));
            var isPlan = !string.IsNullOrWhiteSpace(OsnValidator.GetExt(pDoc, "verifies"));
            var pk = OsnValidator.GetExt(pDoc, "kind") ?? (isState ? "Statement" : (isSol ? "Solution" : (isPlan ? "ExperimentPlan" : "Proof")));
            var headingVerb = isState ? "Постановка" : (isSol ? "Решение" : (isPlan ? "План эксперимента" : "Доказательство"));
            var pTitle = pDoc.Frontmatter?.Title ?? pRel;
            lines.Add($"## {headingVerb} (`{pk}`): [{pTitle}]({RelLink(rel, pRel)})");
            lines.Add("");

            var pFiles = OsnValidator.GetExtList(pDoc, "file");
            var pVerifier = OsnValidator.GetExt(pDoc, "prover") ?? OsnValidator.GetExt(pDoc, "verifier");
            var pTheorem = OsnValidator.GetExt(pDoc, "theorem");
            if (pFiles.Count > 0)
            {
                var verPrefix = !string.IsNullOrWhiteSpace(pVerifier) ? pVerifier : config.ResolveSourceLabel(pFiles[0]);
                var thmSuffix = string.IsNullOrWhiteSpace(pTheorem) ? "" : $" · `{pTheorem}`";
                var fileLinks = string.Join(" · ", pFiles.Select(f => $"[`{f}`]({config.ResolveSourceUrl(f)})"));
                lines.Add($"*{verPrefix}:* {fileLinks}{thmSuffix}");
                lines.Add("");
            }
            else if (!string.IsNullOrWhiteSpace(pVerifier) || !string.IsNullOrWhiteSpace(pTheorem))
            {
                var metaParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(pVerifier)) metaParts.Add($"*{pVerifier}*");
                if (!string.IsNullOrWhiteSpace(pTheorem)) metaParts.Add($"`{pTheorem}`");
                lines.Add(string.Join(" · ", metaParts));
                lines.Add("");
            }

            var pCitation = OsnValidator.GetExt(pDoc, "citation");
            var pUrl = OsnValidator.GetExt(pDoc, "url");
            if (!string.IsNullOrWhiteSpace(pCitation))
            {
                var urlSuffix = string.IsNullOrWhiteSpace(pUrl) ? "" : $" ([источник]({pUrl}))";
                lines.Add($"*Публикация:* {pCitation}{urlSuffix}");
                lines.Add("");
            }
            else if (!string.IsNullOrWhiteSpace(pUrl))
            {
                lines.Add($"*Ссылка:* [{pUrl}]({pUrl})");
                lines.Add("");
            }

            var pFals = OsnValidator.GetExt(pDoc, "falsification");
            if (!string.IsNullOrWhiteSpace(pFals)) { lines.Add($"*Критерий фальсификации:* {pFals}"); lines.Add(""); }

            var pPlan = OsnValidator.GetExt(pDoc, "plan");
            if (!string.IsNullOrWhiteSpace(pPlan) && docs.TryGetValue(pPlan, out var pPlanDoc))
            {
                lines.Add($"*План эксперимента:* [{pPlanDoc.Frontmatter!.Title}]({RelLink(rel, pPlan)})");
                lines.Add("");
            }

            var pDesign = OsnValidator.GetExt(pDoc, "study_design");
            if (!string.IsNullOrWhiteSpace(pDesign)) { lines.Add($"*Дизайн (DoE):* `{pDesign}`"); lines.Add(""); }

            var pUncertainty = OsnValidator.GetExt(pDoc, "uncertainty");
            if (!string.IsNullOrWhiteSpace(pUncertainty)) { lines.Add($"*Погрешность / мера согласия:* {pUncertainty}"); lines.Add(""); }

            var pSeed = OsnValidator.GetExt(pDoc, "seed");
            var pParams = OsnValidator.GetExt(pDoc, "run_parameters");
            if (!string.IsNullOrWhiteSpace(pSeed) || !string.IsNullOrWhiteSpace(pParams))
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(pSeed)) parts.Add($"сид `{pSeed}`");
                if (!string.IsNullOrWhiteSpace(pParams)) parts.Add($"параметры `{pParams}`");
                lines.Add($"*Параметры:* {string.Join(" · ", parts)}");
                lines.Add("");
            }

            var pBody = StripLeadingH1(bodies[pRel]);
            if (!string.IsNullOrWhiteSpace(pBody))
            {
                lines.Add(pBody);
                lines.Add("");
            }
        }

        var dependents = graph.GetDependents(rel);
        if (dependents.Count > 0)
        {
            lines.Add("## Следствия (где используется)");
            lines.Add("");
            foreach (var dep in dependents)
            {
                lines.Add($"- [{docs[dep].Frontmatter!.Title}]({RelLink(rel, dep)})");
            }
            lines.Add("");
        }

        var outPath = Path.Combine(outRoot, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        File.WriteAllText(outPath, string.Join("\n", lines), new UTF8Encoding(false));
    }

    private static void AddPassportField(List<string> lines, string label, string? value, bool backtick)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        lines.Add(backtick ? $"    - **{label}:** `{value}`" : $"    - **{label}:** {value}");
    }

    private static void AddPassportLink(List<string> lines, string label, string? targetRel, string currentRel, IReadOnlyDictionary<string, ConceptDocument> docs)
    {
        if (!string.IsNullOrWhiteSpace(targetRel) && docs.TryGetValue(targetRel, out var targetDoc))
        {
            lines.Add($"    - **{label}:** [{targetDoc.Frontmatter!.Title}]({RelLink(currentRel, targetRel)})");
        }
    }

    private static void RenderPortalIndex(
        string outRoot,
        string langCode,
        IReadOnlyDictionary<string, ConceptDocument> docs,
        IReadOnlyList<string> topoClaims)
    {
        Directory.CreateDirectory(outRoot);
        var lines = new List<string>
        {
            langCode == "en" ? "# Research Bundle (OKF / OSN)" : "# Исследовательский бандл (OKF / OSN)",
            "",
            langCode == "en"
                ? "Generated automatically from the OKF bundle via `OpenScienceNetwork`."
                : "Сгенерировано автоматически из OKF-бандла с помощью `OpenScienceNetwork`.",
            ""
        };

        AddIndexGroup(lines, docs, "theories/", langCode == "en" ? "## Theories (`Theory`)" : "## Теории (`Theory`)", includeDomain: false);
        if (topoClaims.Count > 0)
        {
            lines.Add("");
            lines.Add(langCode == "en" ? $"## Claim Graph (topological order, {topoClaims.Count} claims)" : $"## Граф утверждений (топологический порядок, {topoClaims.Count} шт.)");
            lines.Add("");
            for (var i = 0; i < topoClaims.Count; i++)
            {
                var c = topoClaims[i];
                var doc = docs[c];
                var kind = OsnValidator.GetExt(doc, "osn_kind") ?? doc.Frontmatter!.Type ?? "Claim";
                var dom = OsnValidator.GetExt(doc, "domain") ?? "general";
                var sort = OsnValidator.GetExt(doc, "sort") ?? "";
                var sortTag = string.IsNullOrEmpty(sort) ? "" : $", `{sort}`";
                lines.Add($"{i + 1}. `{kind}` (`{dom}`{sortTag}) — [{doc.Frontmatter!.Title}]({c})");
            }
        }
        AddIndexGroup(lines, docs, "plans/", langCode == "en" ? "## Experiment Plans (`ExperimentPlan`)" : "## Планы экспериментов (`ExperimentPlan`)", includeDomain: true);
        AddIndexGroup(lines, docs, "proofs/", langCode == "en" ? "## Proofs (`Proof`)" : "## Доказательства (`Proof`)", includeDomain: false);
        AddIndexGroup(lines, docs, "problems/", langCode == "en" ? "## Problems (`Problem`)" : "## Задачи (`Problem`)", includeDomain: true);
        AddIndexGroup(lines, docs, "solutions/", langCode == "en" ? "## Solutions (`Solution`)" : "## Решения (`Solution`)", includeDomain: false);
        AddIndexGroup(lines, docs, "entities/", langCode == "en" ? "## Entities (`Entity`)" : "## Сущности (`Entity`)", includeDomain: true);
        AddIndexGroup(lines, docs, "definitions/", langCode == "en" ? "## Definitions (`Definition`)" : "## Определения (`Definition`)", includeDomain: true);
        AddIndexGroup(lines, docs, "operators/", langCode == "en" ? "## Operators (`Operator`)" : "## Операторы (`Operator`)", includeDomain: true);
        AddIndexGroup(lines, docs, "diary/", langCode == "en" ? "## Research Diary" : "## Записи исследовательского дневника", includeDomain: false);
        AddIndexGroup(lines, docs, "next-steps/", langCode == "en" ? "## Open Hypotheses (`next-steps/`)" : "## Открытые гипотезы (`next-steps/`)", includeDomain: false);

        File.WriteAllText(Path.Combine(outRoot, "index.md"), string.Join("\n", lines) + "\n", new UTF8Encoding(false));
    }

    private static void AddIndexGroup(List<string> lines, IReadOnlyDictionary<string, ConceptDocument> docs, string prefix, string heading, bool includeDomain)
    {
        var files = docs.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) return;
        lines.Add("");
        lines.Add(heading);
        lines.Add("");
        foreach (var f in files)
        {
            var doc = docs[f];
            if (includeDomain)
            {
                var dom = OsnValidator.GetExt(doc, "domain") ?? "general";
                lines.Add($"- `{dom}` — [{doc.Frontmatter!.Title}]({f})");
            }
            else
            {
                lines.Add($"- [{doc.Frontmatter!.Title}]({f})");
            }
        }
    }
}
