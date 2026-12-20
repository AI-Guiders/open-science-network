using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat;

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
        ast.Add(OsnMarkdownAst.Heading(1, title));

        var metaParts = new List<string>();
        if (pubMeta.Authors.Count > 0) metaParts.Add(string.Join(", ", pubMeta.Authors));
        if (!string.IsNullOrWhiteSpace(pubMeta.Venue)) metaParts.Add(pubMeta.Venue);
        if (!string.IsNullOrWhiteSpace(pubMeta.Date)) metaParts.Add(pubMeta.Date);
        if (metaParts.Count > 0)
        {
            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Italic(string.Join(" · ", metaParts))));
        }

        var abstractText = !string.IsNullOrWhiteSpace(pubMeta.Abstract) ? pubMeta.Abstract : description;
        if (!string.IsNullOrWhiteSpace(abstractText))
        {
            var quote = new QuoteBlock(null!) { QuoteChar = '>' };
            quote.Add(OsnMarkdownAst.Paragraph(
                OsnMarkdownAst.Bold(isRu ? "Аннотация." : "Abstract."),
                new LiteralInline(" " + abstractText.Trim())));
            ast.Add(quote);
        }

        OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[publicationRelPath]);

        var kindCounters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in pubMeta.Sections)
        {
            if (!string.IsNullOrWhiteSpace(sec.Heading))
            {
                ast.Add(OsnMarkdownAst.Heading(2, sec.Heading));
            }
            if (!string.IsNullOrWhiteSpace(sec.Intro))
            {
                OsnMarkdownAst.AppendMarkdown(ast, sec.Intro);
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
                    ast.Add(OsnMarkdownAst.Heading(3, $"{roleLabel} {n}. {nodeTitle}"));
                }
                else
                {
                    ast.Add(OsnMarkdownAst.Heading(3, nodeTitle));
                }

                OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[nodeRel]);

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
                            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Bold(label)));
                            OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[pRel]);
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
                            ast.Add(OsnMarkdownAst.Paragraph(OsnMarkdownAst.Bold(label)));
                            OsnMarkdownAst.AppendMarkdown(ast, validation.Bodies[sRel]);
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(sec.Outro))
            {
                OsnMarkdownAst.AppendMarkdown(ast, sec.Outro);
            }
        }

        if (!string.IsNullOrWhiteSpace(pubMeta.Acknowledgments))
        {
            ast.Add(OsnMarkdownAst.Heading(2, isRu ? "Благодарности" : "Acknowledgments"));
            OsnMarkdownAst.AppendMarkdown(ast, pubMeta.Acknowledgments);
        }

        return OsnMarkdownAst.RenderNormalized(ast);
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

        var inlines = new List<Inline>
        {
            OsnMarkdownAst.Bold(isRu ? $"Формальная верификация ({prover}):" : $"Formal verification ({prover}):"),
            new LiteralInline(" ")
        };

        if (files.Count > 0)
        {
            inlines.Add(OsnMarkdownAst.Link(config.ResolveSourceUrl(files[0]), OsnMarkdownAst.Code(files[0])));
        }
        else
        {
            inlines.Add(new LiteralInline(pRel));
        }

        if (!string.IsNullOrWhiteSpace(thm))
        {
            inlines.Add(new LiteralInline(" ("));
            inlines.Add(OsnMarkdownAst.Code(thm));
            inlines.Add(new LiteralInline(")"));
        }

        return OsnMarkdownAst.BulletList([OsnMarkdownAst.Paragraph([.. inlines])]);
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
}
