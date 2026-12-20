using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Normalize;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat;
using OpenKnowledgeFormat.Serialization;

namespace OpenScienceNetwork;

public sealed class PublicationSectionMeta
{
    public string Heading { get; set; } = "";
    public string? Intro { get; set; }
    public string? Outro { get; set; }
    public bool IncludeProofs { get; set; } = true;
    public List<string> Nodes { get; set; } = [];
}

public sealed class OsnPublicationMeta
{
    public List<string> Authors { get; set; } = [];
    public string? Venue { get; set; }
    public string? Date { get; set; }
    public string? Abstract { get; set; }
    public string? Acknowledgments { get; set; }
    public string? Language { get; set; }
    public List<PublicationSectionMeta> Sections { get; set; } = [];
}

public sealed class OsnNodeMeta
{
    public string? OsnKind { get; set; }
    public string? Kind { get; set; }
    public string? Prover { get; set; }
    public string? Theorem { get; set; }
    public List<string> File { get; set; } = [];
}

public static class OsnPublicationRenderer
{
    public static IReadOnlyList<string> ValidatePublicationNodes(
        string publicationRelPath,
        ConceptDocument doc,
        IReadOnlyDictionary<string, ConceptDocument> allDocs)
    {
        var meta = doc.GetProfile<OsnPublicationMeta>();
        if (meta is null) return [];

        var errors = new List<string>();
        foreach (var sec in meta.Sections)
        {
            foreach (var node in sec.Nodes)
            {
                var norm = OsnValidator.NormalizeRel(node);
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
        var pubMeta = doc.GetProfile<OsnPublicationMeta>() ?? new OsnPublicationMeta();
        var title = doc.Frontmatter?.Title ?? publicationRelPath;
        var description = doc.Frontmatter?.Description;
        var isRu = (pubMeta.Language ?? "").StartsWith("ru", StringComparison.OrdinalIgnoreCase);

        var proofGraph = ConceptGraph.Build(validation.Documents, dependencyKey: "proves");
        var solutionGraph = ConceptGraph.Build(validation.Documents, dependencyKey: "solves");

        var ast = new MarkdownDocument();
        ast.Add(MakeHeading(1, title));

        var metaParts = new List<string>();
        if (pubMeta.Authors.Count > 0) metaParts.Add(string.Join(", ", pubMeta.Authors));
        if (!string.IsNullOrWhiteSpace(pubMeta.Venue)) metaParts.Add(pubMeta.Venue);
        if (!string.IsNullOrWhiteSpace(pubMeta.Date)) metaParts.Add(pubMeta.Date);
        if (metaParts.Count > 0)
        {
            ast.Add(MakeParagraph(MakeEmphasis(string.Join(" · ", metaParts), isDouble: false)));
        }

        var abstractText = !string.IsNullOrWhiteSpace(pubMeta.Abstract) ? pubMeta.Abstract : description;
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
        foreach (var sec in pubMeta.Sections)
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
                var nodeRel = OsnValidator.NormalizeRel(rawNode);
                if (!validation.Documents.TryGetValue(nodeRel, out var nodeDoc)) continue;

                var nodeMeta = nodeDoc.GetProfile<OsnNodeMeta>();
                var nodeTitle = nodeDoc.Frontmatter?.Title ?? nodeRel;
                var nodeKind = nodeMeta?.OsnKind ?? nodeDoc.Frontmatter?.Type ?? "";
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
                    var cleanTitle = StripNodeCodePrefix(nodeTitle);
                    ast.Add(MakeHeading(3, $"{roleLabel} {n}. {cleanTitle}"));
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

                if (sec.IncludeProofs)
                {
                    foreach (var pRel in proofGraph.GetDependents(nodeRel))
                    {
                        var pMeta = validation.Documents[pRel].GetProfile<OsnNodeMeta>();
                        var pKind = pMeta?.Kind ?? "Text";
                        if (string.Equals(pKind, "Machine", StringComparison.OrdinalIgnoreCase))
                        {
                            ast.Add(MakeMachineProofList(pRel, pMeta, config, isRu));
                        }
                        else if (!string.IsNullOrWhiteSpace(validation.Bodies[pRel]))
                        {
                            var suffix = string.Equals(pKind, "Text", StringComparison.OrdinalIgnoreCase) ? "" : $" ({pKind})";
                            var label = isRu ? $"Доказательство{suffix}:" : $"Proof{suffix}:";
                            ast.Add(MakeParagraph(MakeEmphasis(label, isDouble: true)));
                            AppendAstBody(ast, validation.Bodies[pRel]);
                        }
                    }

                    foreach (var sRel in solutionGraph.GetDependents(nodeRel))
                    {
                        var sMeta = validation.Documents[sRel].GetProfile<OsnNodeMeta>();
                        var sKind = sMeta?.Kind ?? "Text";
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

        if (!string.IsNullOrWhiteSpace(pubMeta.Acknowledgments))
        {
            ast.Add(MakeHeading(2, isRu ? "Благодарности" : "Acknowledgments"));
            AppendAstBody(ast, pubMeta.Acknowledgments);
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
        OsnNodeMeta? pMeta,
        OsnProfileConfig config,
        bool isRu)
    {
        var prover = pMeta?.Prover ?? "Formal";
        var thm = pMeta?.Theorem ?? "";
        var files = pMeta?.File ?? [];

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

    private static string StripNodeCodePrefix(string title)
    {
        var dot = title.IndexOf(". ", StringComparison.Ordinal);
        if (dot > 0 && dot <= 6 && char.IsDigit(title[0]))
        {
            return title[(dot + 2)..];
        }
        return title;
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
}
