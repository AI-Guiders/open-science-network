using System.Collections;
using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Normalize;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat;
using OpenKnowledgeFormat.Serialization;

namespace OpenScienceNetwork;

public sealed record PublicationSection(
    string Heading,
    string? Intro,
    string? Outro,
    bool IncludeProofs,
    IReadOnlyList<string> Nodes);

public static class OsnPublicationRenderer
{
    public static IReadOnlyList<PublicationSection> ParseSections(ConceptDocument doc)
    {
        if (doc.Frontmatter?.Extensions is null ||
            !doc.Frontmatter.Extensions.TryGetValue("sections", out var raw) ||
            raw is not IEnumerable seq || raw is string)
        {
            return [];
        }

        var result = new List<PublicationSection>();
        foreach (var item in seq)
        {
            if (item is not IDictionary dict) continue;
            var heading = ReadString(dict, "heading") ?? "";
            var intro = ReadString(dict, "intro");
            var outro = ReadString(dict, "outro");
            var includeProofs = ReadBool(dict, "include_proofs", defaultValue: true);
            var nodes = ReadStringList(dict, "nodes");
            result.Add(new PublicationSection(heading, intro, outro, includeProofs, nodes));
        }
        return result;
    }

    public static IReadOnlyList<string> ValidatePublicationNodes(
        string publicationRelPath,
        ConceptDocument doc,
        IReadOnlyDictionary<string, ConceptDocument> allDocs)
    {
        var errors = new List<string>();
        var sections = ParseSections(doc);
        foreach (var sec in sections)
        {
            foreach (var node in sec.Nodes)
            {
                var norm = node.Replace('\\', '/').TrimStart('/');
                if (!allDocs.ContainsKey(norm))
                {
                    errors.Add($"Publication '{publicationRelPath}' references missing node '{norm}' in section '{sec.Heading}'.");
                }
            }
        }
        return errors;
    }

    public static string Render(
        string publicationRelPath,
        OsnValidationResult validation,
        OsnProfileConfig config)
    {
        var doc = validation.Documents[publicationRelPath];
        var title = doc.Frontmatter?.Title ?? publicationRelPath;
        var description = doc.Frontmatter?.Description;
        var authors = GetExtList(doc, "authors");
        var venue = GetExt(doc, "venue");
        var date = GetExt(doc, "date");
        var abs = GetExt(doc, "abstract");
        var ack = GetExt(doc, "acknowledgments");
        var sections = ParseSections(doc);
        var isRu = (GetExt(doc, "language") ?? "").StartsWith("ru", StringComparison.OrdinalIgnoreCase);

        var proofsByTarget = IndexByExtension(validation.Documents, "proves");
        var solutionsByTarget = IndexByExtension(validation.Documents, "solves");

        var ast = new MarkdownDocument();
        ast.Add(MakeHeading(1, title));

        var metaParts = new List<string>();
        if (authors.Count > 0) metaParts.Add(string.Join(", ", authors));
        if (!string.IsNullOrWhiteSpace(venue)) metaParts.Add(venue);
        if (!string.IsNullOrWhiteSpace(date)) metaParts.Add(date);
        if (metaParts.Count > 0)
        {
            ast.Add(MakeParagraph(MakeEmphasis(string.Join(" · ", metaParts), isDouble: false)));
        }

        var abstractText = !string.IsNullOrWhiteSpace(abs) ? abs : description;
        if (!string.IsNullOrWhiteSpace(abstractText))
        {
            var quote = new QuoteBlock(null!) { QuoteChar = '>' };
            var p = new ParagraphBlock();
            var inline = new ContainerInline();
            inline.AppendChild(MakeEmphasis(isRu ? "Аннотация." : "Abstract.", isDouble: true));
            inline.AppendChild(new LiteralInline(" " + abstractText.Trim()));
            p.Inline = inline;
            quote.Add(p);
            ast.Add(quote);
        }

        AppendAstBody(ast, validation.Bodies[publicationRelPath]);

        var kindCounters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in sections)
        {
            if (!string.IsNullOrWhiteSpace(sec.Heading))
            {
                ast.Add(MakeHeading(2, sec.Heading));
            }
            if (!string.IsNullOrWhiteSpace(sec.Intro))
            {
                AppendAstBody(ast, sec.Intro);
            }

            foreach (var rawNode in sec.Nodes)
            {
                var nodeRel = rawNode.Replace('\\', '/').TrimStart('/');
                if (!validation.Documents.TryGetValue(nodeRel, out var nodeDoc)) continue;
                var nodeTitle = nodeDoc.Frontmatter?.Title ?? nodeRel;
                var nodeKind = GetExt(nodeDoc, "osn_kind") ?? nodeDoc.Frontmatter?.Type ?? "";
                var roleLabel = FormatRoleLabel(nodeKind, isRu);
                var isBoxedDefinition = string.Equals(nodeKind, "Definition", StringComparison.OrdinalIgnoreCase);

                if (isBoxedDefinition)
                {
                    ast.Add(new ThematicBreakBlock(null!));
                }

                if (!string.IsNullOrWhiteSpace(roleLabel))
                {
                    kindCounters.TryGetValue(roleLabel, out var n);
                    n++;
                    kindCounters[roleLabel] = n;
                    ast.Add(MakeHeading(3, $"{roleLabel} {n}. {nodeTitle}"));
                }
                else
                {
                    ast.Add(MakeHeading(3, nodeTitle));
                }

                AppendAstBody(ast, validation.Bodies[nodeRel]);

                if (isBoxedDefinition)
                {
                    ast.Add(new ThematicBreakBlock(null!));
                }

                if (sec.IncludeProofs && proofsByTarget.TryGetValue(nodeRel, out var proofRels))
                {
                    foreach (var pRel in proofRels.OrderBy(p => p, StringComparer.Ordinal))
                    {
                        var pDoc = validation.Documents[pRel];
                        var pKind = GetExt(pDoc, "kind") ?? "Text";
                        if (string.Equals(pKind, "Machine", StringComparison.OrdinalIgnoreCase))
                        {
                            ast.Add(MakeMachineProofList(pRel, pDoc, config, isRu));
                        }
                        else if (!string.IsNullOrWhiteSpace(validation.Bodies[pRel]))
                        {
                            var suffix = string.Equals(pKind, "Text", StringComparison.OrdinalIgnoreCase) ? "" : $" ({pKind})";
                            var label = isRu ? $"Доказательство{suffix}:" : $"Proof{suffix}:";
                            ast.Add(MakeParagraph(MakeEmphasis(label, isDouble: true)));
                            AppendAstBody(ast, validation.Bodies[pRel]);
                        }
                    }
                }

                if (sec.IncludeProofs && solutionsByTarget.TryGetValue(nodeRel, out var solRels))
                {
                    foreach (var sRel in solRels.OrderBy(s => s, StringComparer.Ordinal))
                    {
                        var sDoc = validation.Documents[sRel];
                        var sKind = GetExt(sDoc, "kind") ?? "Text";
                        if (!string.IsNullOrWhiteSpace(validation.Bodies[sRel]))
                        {
                            var suffix = string.Equals(sKind, "Text", StringComparison.OrdinalIgnoreCase) ? "" : $" ({sKind})";
                            var label = isRu ? $"Решение{suffix}:" : $"Solution{suffix}:";
                            ast.Add(MakeParagraph(MakeEmphasis(label, isDouble: true)));
                            AppendAstBody(ast, validation.Bodies[sRel]);
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(sec.Outro))
            {
                AppendAstBody(ast, sec.Outro);
            }
        }

        if (!string.IsNullOrWhiteSpace(ack))
        {
            ast.Add(MakeHeading(2, isRu ? "Благодарности" : "Acknowledgments"));
            AppendAstBody(ast, ack);
        }

        return RenderNormalized(ast);
    }

    private static string RenderNormalized(MarkdownDocument document)
    {
        using var writer = new StringWriter { NewLine = "\n" };
        var renderer = new NormalizeRenderer(writer);
        OkfMarkdownPipeline.Default.Setup(renderer);
        renderer.Render(document);
        return writer.ToString().TrimEnd() + "\n";
    }

    private static void AppendAstBody(MarkdownDocument target, string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return;
        var parsed = Markdown.Parse(markdown, OkfMarkdownPipeline.Default);
        while (parsed.Count > 0)
        {
            var block = parsed[0];
            parsed.RemoveAt(0);
            if (block is YamlFrontMatterBlock) continue;
            target.Add(block);
        }
    }

    private static HeadingBlock MakeHeading(int level, string text)
    {
        var heading = new HeadingBlock(null!) { Level = level, HeaderChar = '#' };
        var inline = new ContainerInline();
        inline.AppendChild(new LiteralInline(text));
        heading.Inline = inline;
        return heading;
    }

    private static ParagraphBlock MakeParagraph(Inline child)
    {
        var p = new ParagraphBlock();
        var inline = new ContainerInline();
        inline.AppendChild(child);
        p.Inline = inline;
        return p;
    }

    private static EmphasisInline MakeEmphasis(string text, bool isDouble)
    {
        var emp = new EmphasisInline { DelimiterChar = '*', DelimiterCount = isDouble ? 2 : 1 };
        emp.AppendChild(new LiteralInline(text));
        return emp;
    }

    private static ListBlock MakeMachineProofList(
        string pRel,
        ConceptDocument pDoc,
        OsnProfileConfig config,
        bool isRu)
    {
        var prover = GetExt(pDoc, "prover") ?? "Formal";
        var thm = GetExt(pDoc, "theorem") ?? "";
        var files = GetExtList(pDoc, "file");

        var p = new ParagraphBlock();
        var inline = new ContainerInline();
        var label = isRu ? $"Формальная верификация ({prover}):" : $"Formal verification ({prover}):";
        inline.AppendChild(MakeEmphasis(label, isDouble: true));
        inline.AppendChild(new LiteralInline(" "));

        if (files.Count > 0)
        {
            var link = new LinkInline { Url = ResolveSourceUrl(files[0], config) };
            link.AppendChild(new CodeInline(files[0]) { Delimiter = '`', DelimiterCount = 1 });
            inline.AppendChild(link);
        }
        else
        {
            inline.AppendChild(new LiteralInline(pRel));
        }

        if (!string.IsNullOrWhiteSpace(thm))
        {
            inline.AppendChild(new LiteralInline(" ("));
            inline.AppendChild(new CodeInline(thm) { Delimiter = '`', DelimiterCount = 1 });
            inline.AppendChild(new LiteralInline(")"));
        }
        p.Inline = inline;

        var list = new ListBlock(null!) { BulletType = '-', IsOrdered = false };
        var item = new ListItemBlock(null!);
        item.Add(p);
        list.Add(item);
        return list;
    }

    private static Dictionary<string, List<string>> IndexByExtension(
        IReadOnlyDictionary<string, ConceptDocument> docs,
        string key)
    {
        var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (rel, d) in docs)
        {
            var target = GetExt(d, key)?.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrWhiteSpace(target)) continue;
            if (!index.TryGetValue(target, out var list))
            {
                list = [];
                index[target] = list;
            }
            list.Add(rel);
        }
        return index;
    }

    private static string FormatRoleLabel(string osnKind, bool isRu) => osnKind switch
    {
        "Definition" => isRu ? "Определение" : "Definition",
        "Axiom" => isRu ? "Аксиома" : "Axiom",
        "Lemma" => isRu ? "Лемма" : "Lemma",
        "Theorem" => isRu ? "Теорема" : "Theorem",
        "Corollary" => isRu ? "Следствие" : "Corollary",
        "Claim" => isRu ? "Утверждение" : "Claim",
        "Problem" => isRu ? "Задача" : "Problem",
        _ => osnKind
    };

    private static string ResolveSourceUrl(string fileRef, OsnProfileConfig config)
    {
        foreach (var m in config.FilePrefixMappings)
        {
            if (fileRef.StartsWith(m.Prefix, StringComparison.Ordinal))
            {
                var rel = m.StripPrefix ? fileRef[m.Prefix.Length..] : fileRef;
                return $"{m.BaseUrl}{rel}";
            }
        }
        return string.IsNullOrWhiteSpace(config.DefaultFileBase) ? fileRef : $"{config.DefaultFileBase}{fileRef}";
    }

    private static string? ReadString(IDictionary dict, string key)
    {
        foreach (DictionaryEntry entry in dict)
        {
            if (string.Equals(entry.Key?.ToString(), key, StringComparison.Ordinal))
            {
                return entry.Value?.ToString();
            }
        }
        return null;
    }

    private static bool ReadBool(IDictionary dict, string key, bool defaultValue)
    {
        var raw = ReadString(dict, key);
        return raw is null ? defaultValue : bool.TryParse(raw, out var b) ? b : defaultValue;
    }

    private static IReadOnlyList<string> ReadStringList(IDictionary dict, string key)
    {
        foreach (DictionaryEntry entry in dict)
        {
            if (!string.Equals(entry.Key?.ToString(), key, StringComparison.Ordinal)) continue;
            if (entry.Value is string s) return string.IsNullOrWhiteSpace(s) ? [] : [s];
            if (entry.Value is IEnumerable seq)
            {
                var items = new List<string>();
                foreach (var item in seq)
                {
                    var str = item?.ToString();
                    if (!string.IsNullOrWhiteSpace(str)) items.Add(str);
                }
                return items;
            }
        }
        return [];
    }

    private static string? GetExt(ConceptDocument doc, string key) =>
        doc.Frontmatter?.Extensions is not null && doc.Frontmatter.Extensions.TryGetValue(key, out var val)
            ? val?.ToString()
            : null;

    private static IReadOnlyList<string> GetExtList(ConceptDocument doc, string key)
    {
        if (doc.Frontmatter?.Extensions is null || !doc.Frontmatter.Extensions.TryGetValue(key, out var val) || val is null)
        {
            return [];
        }
        if (val is string s) return string.IsNullOrWhiteSpace(s) ? [] : [s];
        if (val is IEnumerable seq)
        {
            var items = new List<string>();
            foreach (var item in seq)
            {
                var str = item?.ToString();
                if (!string.IsNullOrWhiteSpace(str)) items.Add(str);
            }
            return items;
        }
        return [];
    }
}
