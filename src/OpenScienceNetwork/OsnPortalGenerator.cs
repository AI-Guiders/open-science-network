using System.Text;
using System.Text.Json;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat;

namespace OpenScienceNetwork;

public sealed record WikidataEntry(string Label, string MathWorld, string Eom, string ProofWiki, string Nlab, string Bre);

public static class OsnPortalGenerator
{
    private sealed record RelationGraphs(
        ConceptGraph Proves,
        ConceptGraph States,
        ConceptGraph Solves,
        ConceptGraph Verifies,
        ConceptGraph Plan);

    public static void BuildOutputs(string baseDir, OsnProfileConfig config, OsnValidationResult validation)
    {
        var wikidataPath = string.IsNullOrWhiteSpace(config.WikidataCache)
            ? ""
            : Path.GetFullPath(Path.Combine(baseDir, config.WikidataCache));
        var wikidataByQid = LoadWikidataCache(wikidataPath);

        var relations = new RelationGraphs(
            Proves: ConceptGraph.Build(validation.Documents, dependencyKey: "proves"),
            States: ConceptGraph.Build(validation.Documents, dependencyKey: "states"),
            Solves: ConceptGraph.Build(validation.Documents, dependencyKey: "solves"),
            Verifies: ConceptGraph.Build(validation.Documents, dependencyKey: "verifies"),
            Plan: ConceptGraph.Build(validation.Documents, dependencyKey: "plan"));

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
                    validation,
                    relations,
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
                    validation,
                    relations,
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

    private static void RenderConceptPage(
        string outRoot,
        string rel,
        OsnValidationResult validation,
        RelationGraphs relations,
        int? topoIndex,
        IReadOnlyDictionary<string, WikidataEntry> wikidataByQid,
        OsnProfileConfig config)
    {
        var docs = validation.Documents;
        var doc = docs[rel];
        var fm = doc.Frontmatter!;
        var meta = doc.GetProfile<OsnNodeMeta>() ?? new OsnNodeMeta();
        var title = fm.Title ?? rel;
        var kind = meta.OsnKind ?? fm.Type ?? "Note";
        var status = fm.Status ?? "draft";
        var lang = meta.Language ?? "ru-RU";

        var ast = new MarkdownDocument();
        ast.Add(OsnMarkdownAst.Heading(1, title));

        // MkDocs Material admonition passport block (AST ListBlock rendered with 4-space indent)
        var passportBlock = BuildPassportAdmonition(rel, fm, meta, topoIndex, validation.TopologicalClaims.Count, docs, wikidataByQid, config);
        ast.Add(OsnMarkdownAst.Paragraph(new LiteralInline(passportBlock)));

        var deps = validation.Graph.GetDependencies(rel);
        if (deps.Count > 0)
        {
            ast.Add(OsnMarkdownAst.Heading(
                2,
                new LiteralInline("Предпосылки (сгенерировано из "),
                OsnMarkdownAst.Code("depends_on"),
                new LiteralInline(")")));
            ast.Add(OsnMarkdownAst.BulletList(deps.Select(dep =>
                OsnMarkdownAst.Paragraph(OsnMarkdownAst.Link(RelLink(rel, dep), docs[dep].Frontmatter!.Title ?? dep)))));
        }

        OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[rel]);

        var attachedItems = EnumerateAttached(rel, relations)
            .OrderBy(item => item.Priority)
            .ThenBy(item => item.Path, StringComparer.Ordinal);

        foreach (var item in attachedItems)
        {
            var pRel = item.Path;
            var pDoc = docs[pRel];
            var pMeta = pDoc.GetProfile<OsnNodeMeta>() ?? new OsnNodeMeta();
            var pk = pMeta.Kind ?? item.DefaultKind;
            var pTitle = pDoc.Frontmatter?.Title ?? pRel;

            ast.Add(OsnMarkdownAst.Heading(
                2,
                new LiteralInline($"{item.HeadingVerb} ("),
                OsnMarkdownAst.Code(pk),
                new LiteralInline("): "),
                OsnMarkdownAst.Link(RelLink(rel, pRel), pTitle)));

            AppendAttachedMetadata(ast, rel, pMeta, docs, config);
            OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[pRel]);
        }

        var dependents = validation.Graph.GetDependents(rel);
        if (dependents.Count > 0)
        {
            ast.Add(OsnMarkdownAst.Heading(2, "Следствия (где используется)"));
            ast.Add(OsnMarkdownAst.BulletList(dependents.Select(dep =>
                OsnMarkdownAst.Paragraph(OsnMarkdownAst.Link(RelLink(rel, dep), docs[dep].Frontmatter!.Title ?? dep)))));
        }

        var outPath = Path.Combine(outRoot, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        File.WriteAllText(outPath, OsnMarkdownAst.RenderNormalized(ast), new UTF8Encoding(false));
    }

    private sealed record AttachedItem(string Path, int Priority, string HeadingVerb, string DefaultKind);

    private static IEnumerable<AttachedItem> EnumerateAttached(string rel, RelationGraphs relations)
    {
        foreach (var p in relations.States.GetDependents(rel))
            yield return new AttachedItem(p, 0, "Постановка", "Statement");
        foreach (var p in relations.Verifies.GetDependents(rel))
            yield return new AttachedItem(p, 0, "План эксперимента", "ExperimentPlan");
        foreach (var p in relations.Proves.GetDependents(rel))
            yield return new AttachedItem(p, 1, "Доказательство", "Proof");
        foreach (var p in relations.Solves.GetDependents(rel))
            yield return new AttachedItem(p, 1, "Решение", "Solution");
        foreach (var p in relations.Plan.GetDependents(rel))
            yield return new AttachedItem(p, 1, "Доказательство", "Proof");
    }

    private static void AppendAttachedMetadata(
        MarkdownDocument ast,
        string currentRel,
        OsnNodeMeta pMeta,
        IReadOnlyDictionary<string, ConceptDocument> docs,
        OsnProfileConfig config)
    {
        var pVerifier = pMeta.Prover ?? pMeta.Verifier;
        if (pMeta.File.Count > 0)
        {
            var verPrefix = !string.IsNullOrWhiteSpace(pVerifier) ? pVerifier : config.ResolveSourceLabel(pMeta.File[0]);
            var inlines = new List<Inline> { OsnMarkdownAst.Italic($"{verPrefix}:"), new LiteralInline(" ") };
            for (var i = 0; i < pMeta.File.Count; i++)
            {
                if (i > 0) inlines.Add(new LiteralInline(" · "));
                var f = pMeta.File[i];
                inlines.Add(OsnMarkdownAst.Link(config.ResolveSourceUrl(f), OsnMarkdownAst.Code(f)));
            }
            if (!string.IsNullOrWhiteSpace(pMeta.Theorem))
            {
                inlines.Add(new LiteralInline(" · "));
                inlines.Add(OsnMarkdownAst.Code(pMeta.Theorem));
            }
            ast.Add(OsnMarkdownAst.Paragraph([.. inlines]));
        }
        else if (!string.IsNullOrWhiteSpace(pVerifier) || !string.IsNullOrWhiteSpace(pMeta.Theorem))
        {
            var inlines = new List<Inline>();
            if (!string.IsNullOrWhiteSpace(pVerifier)) inlines.Add(OsnMarkdownAst.Italic(pVerifier));
            if (!string.IsNullOrWhiteSpace(pVerifier) && !string.IsNullOrWhiteSpace(pMeta.Theorem)) inlines.Add(new LiteralInline(" · "));
            if (!string.IsNullOrWhiteSpace(pMeta.Theorem)) inlines.Add(OsnMarkdownAst.Code(pMeta.Theorem));
            ast.Add(OsnMarkdownAst.Paragraph([.. inlines]));
        }

        if (!string.IsNullOrWhiteSpace(pMeta.Citation))
        {
            var inlines = new List<Inline> { OsnMarkdownAst.Italic("Публикация:"), new LiteralInline($" {pMeta.Citation}") };
            if (!string.IsNullOrWhiteSpace(pMeta.Url))
            {
                inlines.Add(new LiteralInline(" ("));
                inlines.Add(OsnMarkdownAst.Link(pMeta.Url, "источник"));
                inlines.Add(new LiteralInline(")"));
            }
            ast.Add(OsnMarkdownAst.Paragraph([.. inlines]));
        }
        else if (!string.IsNullOrWhiteSpace(pMeta.Url))
        {
            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Italic("Ссылка:"), new LiteralInline(" "), OsnMarkdownAst.Link(pMeta.Url, pMeta.Url)));
        }

        if (!string.IsNullOrWhiteSpace(pMeta.Falsification))
            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Italic("Критерий фальсификации:"), new LiteralInline($" {pMeta.Falsification}")));

        if (!string.IsNullOrWhiteSpace(pMeta.Plan))
        {
            var planRel = OsnValidator.NormalizeRel(pMeta.Plan);
            if (docs.TryGetValue(planRel, out var pPlanDoc))
            {
                ast.Add(OsnMarkdownAst.Paragraph(
                    OsnMarkdownAst.Italic("План эксперимента:"),
                    new LiteralInline(" "),
                    OsnMarkdownAst.Link(RelLink(currentRel, planRel), pPlanDoc.Frontmatter!.Title ?? planRel)));
            }
        }

        if (!string.IsNullOrWhiteSpace(pMeta.StudyDesign))
            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Italic("Дизайн (DoE):"), new LiteralInline(" "), OsnMarkdownAst.Code(pMeta.StudyDesign)));

        if (!string.IsNullOrWhiteSpace(pMeta.Uncertainty))
            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Italic("Погрешность / мера согласия:"), new LiteralInline($" {pMeta.Uncertainty}")));

        if (!string.IsNullOrWhiteSpace(pMeta.Seed) || !string.IsNullOrWhiteSpace(pMeta.RunParameters))
        {
            var inlines = new List<Inline> { OsnMarkdownAst.Italic("Параметры:"), new LiteralInline(" ") };
            if (!string.IsNullOrWhiteSpace(pMeta.Seed))
            {
                inlines.Add(new LiteralInline("сид "));
                inlines.Add(OsnMarkdownAst.Code(pMeta.Seed));
            }
            if (!string.IsNullOrWhiteSpace(pMeta.Seed) && !string.IsNullOrWhiteSpace(pMeta.RunParameters))
                inlines.Add(new LiteralInline(" · "));
            if (!string.IsNullOrWhiteSpace(pMeta.RunParameters))
            {
                inlines.Add(new LiteralInline("параметры "));
                inlines.Add(OsnMarkdownAst.Code(pMeta.RunParameters));
            }
            ast.Add(OsnMarkdownAst.Paragraph([.. inlines]));
        }
    }

    private static string BuildPassportAdmonition(
        string rel,
        Frontmatter fm,
        OsnNodeMeta meta,
        int? topoIndex,
        int totalClaims,
        IReadOnlyDictionary<string, ConceptDocument> docs,
        IReadOnlyDictionary<string, WikidataEntry> wikidataByQid,
        OsnProfileConfig config)
    {
        var kind = meta.OsnKind ?? fm.Type ?? "Note";
        var status = fm.Status ?? "draft";
        var lang = meta.Language ?? "ru-RU";

        var items = new List<ParagraphBlock>();

        var firstInlines = new List<Inline>
        {
            OsnMarkdownAst.Bold("Тип:"), new LiteralInline(" "),
            OsnMarkdownAst.Code(fm.Type ?? "Note"), new LiteralInline(" ("), OsnMarkdownAst.Code(kind), new LiteralInline(")")
        };
        if (!string.IsNullOrWhiteSpace(meta.Domain))
        {
            firstInlines.Add(new LiteralInline(" · "));
            firstInlines.Add(OsnMarkdownAst.Bold("Домен:"));
            firstInlines.Add(new LiteralInline(" "));
            firstInlines.Add(OsnMarkdownAst.Code(meta.Domain));
        }
        if (!string.IsNullOrWhiteSpace(meta.Sort))
        {
            firstInlines.Add(new LiteralInline(" · "));
            firstInlines.Add(OsnMarkdownAst.Bold("Сорт:"));
            firstInlines.Add(new LiteralInline(" "));
            firstInlines.Add(OsnMarkdownAst.Code(meta.Sort));
        }
        firstInlines.Add(new LiteralInline(" · "));
        firstInlines.Add(OsnMarkdownAst.Bold("Статус:"));
        firstInlines.Add(new LiteralInline(" "));
        firstInlines.Add(OsnMarkdownAst.Code(status));
        if (topoIndex is int idx)
        {
            firstInlines.Add(new LiteralInline(" · "));
            firstInlines.Add(OsnMarkdownAst.Bold("Порядок в DAG:"));
            firstInlines.Add(new LiteralInline(" "));
            firstInlines.Add(OsnMarkdownAst.Code($"{idx + 1}/{totalClaims}"));
        }
        firstInlines.Add(new LiteralInline(" · "));
        firstInlines.Add(OsnMarkdownAst.Bold("Язык:"));
        firstInlines.Add(new LiteralInline(" "));
        firstInlines.Add(OsnMarkdownAst.Code(lang));
        items.Add(OsnMarkdownAst.Paragraph([.. firstInlines]));

        AddPassportField(items, "Сигнатура", meta.Signature, backtick: true);
        AddPassportLink(items, "Доказывает", meta.Proves, rel, docs);
        AddPassportLink(items, "Формулирует", meta.States, rel, docs);
        AddPassportLink(items, "Решает", meta.Solves, rel, docs);
        AddPassportLink(items, "Проверяет", meta.Verifies, rel, docs);
        AddPassportLink(items, "План эксперимента", meta.Plan, rel, docs);

        if (!string.IsNullOrWhiteSpace(meta.Kind))
        {
            var kindLabel = !string.IsNullOrWhiteSpace(meta.Solves)
                ? "Вид решения"
                : (!string.IsNullOrWhiteSpace(meta.States) ? "Вид постановки" : "Вид доказательства");
            AddPassportField(items, kindLabel, meta.Kind, backtick: true);
        }

        AddPassportField(items, "Прувер / верификатор", meta.Prover ?? meta.Verifier, backtick: true);

        if (meta.File.Count > 0)
        {
            var label = meta.File.Count == 1 ? "Файл:" : "Файлы:";
            var fileInlines = new List<Inline> { OsnMarkdownAst.Bold(label), new LiteralInline(" ") };
            for (var i = 0; i < meta.File.Count; i++)
            {
                if (i > 0) fileInlines.Add(new LiteralInline(" · "));
                var f = meta.File[i];
                fileInlines.Add(OsnMarkdownAst.Link(config.ResolveSourceUrl(f), OsnMarkdownAst.Code(f)));
            }
            items.Add(OsnMarkdownAst.Paragraph([.. fileInlines]));
        }

        AddPassportField(items, "Теорема", meta.Theorem, backtick: true);
        AddPassportField(items, "Публикация", meta.Citation, backtick: false);

        if (!string.IsNullOrWhiteSpace(meta.Url))
            items.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Bold("Внешняя ссылка:"), new LiteralInline(" "), OsnMarkdownAst.Link(meta.Url, meta.Url)));

        AddPassportField(items, "Критерий фальсификации", meta.Falsification, backtick: false);
        AddPassportField(items, "Дизайн (DoE)", meta.StudyDesign, backtick: true);
        AddPassportField(items, "Оборудование", meta.Equipment, backtick: false);
        AddPassportField(items, "Погрешность / мера согласия", meta.Uncertainty, backtick: false);
        AddPassportField(items, "Набор данных", meta.Dataset, backtick: true);
        AddPassportField(items, "Сид / старт", meta.Seed, backtick: true);
        AddPassportField(items, "Параметры прогона", meta.RunParameters, backtick: true);

        if (!string.IsNullOrWhiteSpace(meta.Entity))
        {
            var entityRel = OsnValidator.NormalizeRel(meta.Entity);
            if (docs.TryGetValue(entityRel, out var entityDoc))
            {
                items.Add(OsnMarkdownAst.Paragraph(
                    OsnMarkdownAst.Bold("Сущность:"),
                    new LiteralInline(" "),
                    OsnMarkdownAst.Link(RelLink(rel, entityRel), entityDoc.Frontmatter!.Title ?? entityRel)));
                var entityMeta = entityDoc.GetProfile<OsnNodeMeta>();
                var twinRef = string.Equals(meta.Sort, "M", StringComparison.Ordinal) ? entityMeta?.SortT
                    : string.Equals(meta.Sort, "T", StringComparison.Ordinal) ? entityMeta?.SortM : null;
                if (!string.IsNullOrWhiteSpace(twinRef))
                {
                    var twinRel = OsnValidator.NormalizeRel(twinRef);
                    if (docs.TryGetValue(twinRel, out var twinDoc))
                    {
                        var twinSortLabel = string.Equals(meta.Sort, "M", StringComparison.Ordinal) ? "T" : "M";
                        items.Add(OsnMarkdownAst.Paragraph(
                            OsnMarkdownAst.Bold($"Парный сорт ({twinSortLabel}):"),
                            new LiteralInline(" "),
                            OsnMarkdownAst.Link(RelLink(rel, twinRel), twinDoc.Frontmatter!.Title ?? twinRel)));
                    }
                }
            }
        }

        AddPassportLink(items, "Представление в сорте M", meta.SortM, rel, docs);
        AddPassportLink(items, "Представление в сорте T", meta.SortT, rel, docs);

        if (!string.IsNullOrWhiteSpace(meta.Wikidata))
        {
            var qid = meta.Wikidata;
            var wdInlines = new List<Inline> { OsnMarkdownAst.Bold("Wikidata / Справочники:"), new LiteralInline(" ") };
            if (wikidataByQid.TryGetValue(qid, out var wd))
            {
                var wdUrl = $"https://www.wikidata.org/wiki/{qid}";
                if (string.IsNullOrWhiteSpace(wd.Label))
                    wdInlines.Add(OsnMarkdownAst.Link(wdUrl, OsnMarkdownAst.Code(qid)));
                else
                    wdInlines.Add(OsnMarkdownAst.Link(wdUrl, new LiteralInline($"{wd.Label} ("), OsnMarkdownAst.Code(qid), new LiteralInline(")")));

                void AddRef(string id, string label, string url)
                {
                    if (string.IsNullOrWhiteSpace(id)) return;
                    wdInlines.Add(new LiteralInline(" · "));
                    wdInlines.Add(OsnMarkdownAst.Link(url, label));
                }
                AddRef(wd.MathWorld, "MathWorld", $"https://mathworld.wolfram.com/{wd.MathWorld}.html");
                AddRef(wd.Eom, "EoM", $"https://encyclopediaofmath.org/wiki/{wd.Eom}");
                AddRef(wd.ProofWiki, "ProofWiki", $"https://proofwiki.org/wiki/{wd.ProofWiki}");
                AddRef(wd.Nlab, "nLab", $"https://ncatlab.org/nlab/show/{wd.Nlab}");
                AddRef(wd.Bre, "БРЭ", $"https://old.bigenc.ru/text/{wd.Bre}");
            }
            else
            {
                wdInlines.Add(OsnMarkdownAst.Link($"https://www.wikidata.org/wiki/{qid}", OsnMarkdownAst.Code(qid)));
            }
            items.Add(OsnMarkdownAst.Paragraph([.. wdInlines]));
        }

        void AddHoare(string label, string sym, string? val)
        {
            if (string.IsNullOrWhiteSpace(val)) return;
            var emp = new EmphasisInline { DelimiterChar = '*', DelimiterCount = 2 };
            emp.AppendChild(new LiteralInline($"{label} "));
            emp.AppendChild(OsnMarkdownAst.Code(sym));
            emp.AppendChild(new LiteralInline(":"));
            items.Add(OsnMarkdownAst.Paragraph(emp, new LiteralInline($" {val}")));
        }
        AddHoare("Предусловие", "{P}", meta.HoarePre);
        AddHoare("Постусловие", "{Q}", meta.HoarePost);

        var listDoc = new MarkdownDocument();
        listDoc.Add(OsnMarkdownAst.BulletList(items));
        var renderedList = OsnMarkdownAst.RenderNormalized(listDoc).TrimEnd('\n');
        var indented = string.Join("\n", renderedList.Split('\n').Select(l => "    " + l));
        return $"!!! info \"{config.PassportTitle}\"\n{indented}";
    }

    private static void AddPassportField(List<ParagraphBlock> items, string label, string? value, bool backtick)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        items.Add(OsnMarkdownAst.Paragraph(
            OsnMarkdownAst.Bold($"{label}:"),
            new LiteralInline(" "),
            backtick ? OsnMarkdownAst.Code(value) : new LiteralInline(value)));
    }

    private static void AddPassportLink(List<ParagraphBlock> items, string label, string? targetRel, string currentRel, IReadOnlyDictionary<string, ConceptDocument> docs)
    {
        if (string.IsNullOrWhiteSpace(targetRel)) return;
        var norm = OsnValidator.NormalizeRel(targetRel);
        if (docs.TryGetValue(norm, out var targetDoc))
        {
            items.Add(OsnMarkdownAst.Paragraph(
                OsnMarkdownAst.Bold($"{label}:"),
                new LiteralInline(" "),
                OsnMarkdownAst.Link(RelLink(currentRel, norm), targetDoc.Frontmatter!.Title ?? norm)));
        }
    }

    private static void RenderPortalIndex(
        string outRoot,
        string langCode,
        IReadOnlyDictionary<string, ConceptDocument> docs,
        IReadOnlyList<string> topoClaims)
    {
        Directory.CreateDirectory(outRoot);
        var ast = new MarkdownDocument();
        var isEn = langCode == "en";

        ast.Add(OsnMarkdownAst.Heading(1, isEn ? "Research Bundle (OKF / OSN)" : "Исследовательский бандл (OKF / OSN)"));
        ast.Add(OsnMarkdownAst.Paragraph(
            new LiteralInline(isEn ? "Generated automatically from the OKF bundle via " : "Сгенерировано автоматически из OKF-бандла с помощью "),
            OsnMarkdownAst.Code("OpenScienceNetwork"),
            new LiteralInline(".")));

        AddIndexGroup(ast, docs, "theories/", isEn ? "Theories (Theory)" : "Теории (Theory)", includeDomain: false);

        if (topoClaims.Count > 0)
        {
            ast.Add(OsnMarkdownAst.Heading(
                2,
                isEn ? $"Claim Graph (topological order, {topoClaims.Count} claims)" : $"Граф утверждений (топологический порядок, {topoClaims.Count} шт.)"));

            var items = topoClaims.Select(c =>
            {
                var doc = docs[c];
                var meta = doc.GetProfile<OsnNodeMeta>();
                var kind = meta?.OsnKind ?? doc.Frontmatter!.Type ?? "Claim";
                var dom = meta?.Domain ?? "general";
                var inlines = new List<Inline>
                {
                    OsnMarkdownAst.Code(kind),
                    new LiteralInline(" ("),
                    OsnMarkdownAst.Code(dom)
                };
                if (!string.IsNullOrWhiteSpace(meta?.Sort))
                {
                    inlines.Add(new LiteralInline(", "));
                    inlines.Add(OsnMarkdownAst.Code(meta.Sort));
                }
                inlines.Add(new LiteralInline(") — "));
                inlines.Add(OsnMarkdownAst.Link(c, doc.Frontmatter!.Title ?? c));
                return OsnMarkdownAst.Paragraph([.. inlines]);
            });
            ast.Add(OsnMarkdownAst.BulletList(items, ordered: true));
        }

        AddIndexGroup(ast, docs, "publications/", isEn ? "Publications (Publication)" : "Публикации (Publication)", includeDomain: true);
        AddIndexGroup(ast, docs, "plans/", isEn ? "Experiment Plans (ExperimentPlan)" : "Планы экспериментов (ExperimentPlan)", includeDomain: true);
        AddIndexGroup(ast, docs, "proofs/", isEn ? "Proofs (Proof)" : "Доказательства (Proof)", includeDomain: false);
        AddIndexGroup(ast, docs, "problems/", isEn ? "Problems (Problem)" : "Задачи (Problem)", includeDomain: true);
        AddIndexGroup(ast, docs, "solutions/", isEn ? "Solutions (Solution)" : "Решения (Solution)", includeDomain: false);
        AddIndexGroup(ast, docs, "entities/", isEn ? "Entities (Entity)" : "Сущности (Entity)", includeDomain: true);
        AddIndexGroup(ast, docs, "definitions/", isEn ? "Definitions (Definition)" : "Определения (Definition)", includeDomain: true);
        AddIndexGroup(ast, docs, "operators/", isEn ? "Operators (Operator)" : "Операторы (Operator)", includeDomain: true);
        AddIndexGroup(ast, docs, "diary/", isEn ? "Research Diary" : "Записи исследовательского дневника", includeDomain: false);
        AddIndexGroup(ast, docs, "next-steps/", isEn ? "Open Hypotheses (next-steps/)" : "Открытые гипотезы (next-steps/)", includeDomain: false);

        File.WriteAllText(Path.Combine(outRoot, "index.md"), OsnMarkdownAst.RenderNormalized(ast), new UTF8Encoding(false));
    }

    private static void AddIndexGroup(MarkdownDocument ast, IReadOnlyDictionary<string, ConceptDocument> docs, string prefix, string heading, bool includeDomain)
    {
        var files = docs.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) return;

        ast.Add(OsnMarkdownAst.Heading(2, heading));
        ast.Add(OsnMarkdownAst.BulletList(files.Select(f =>
        {
            var doc = docs[f];
            var link = OsnMarkdownAst.Link(f, doc.Frontmatter!.Title ?? f);
            if (!includeDomain) return OsnMarkdownAst.Paragraph(link);
            var dom = doc.GetProfile<OsnNodeMeta>()?.Domain ?? "general";
            return OsnMarkdownAst.Paragraph(OsnMarkdownAst.Code(dom), new LiteralInline(" — "), link);
        })));
    }
}
