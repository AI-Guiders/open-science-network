using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Normalize;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat;
using OpenKnowledgeFormat.Serialization;

namespace OpenScienceNetwork;

public enum OsnEntityKind
{
    Equation,
    Constant,
    Field,
    Invariant,
    Object
}

public enum OsnProofKind
{
    Text,
    Machine,
    External,
    Computational,
    Empirical,
    Benchmark
}

public sealed class OsnNodeMeta
{
    public string? OsnKind { get; set; }
    public string? Domain { get; set; }
    public string? Sort { get; set; }
    public string? Language { get; set; }
    public string? Signature { get; set; }
    public string? Kind { get; set; }
    public string? Prover { get; set; }
    public string? Verifier { get; set; }
    public string? Theorem { get; set; }
    public string? Citation { get; set; }
    public string? Url { get; set; }
    public string? Falsification { get; set; }
    public string? StudyDesign { get; set; }
    public string? Equipment { get; set; }
    public string? Uncertainty { get; set; }
    public string? Dataset { get; set; }
    public string? Seed { get; set; }
    public string? RunParameters { get; set; }
    public string? Entity { get; set; }
    public string? SortM { get; set; }
    public string? SortT { get; set; }
    public string? Wikidata { get; set; }
    public string? HoarePre { get; set; }
    public string? HoarePost { get; set; }
    public string? Proves { get; set; }
    public string? States { get; set; }
    public string? Solves { get; set; }
    public string? Verifies { get; set; }
    public string? Plan { get; set; }
    public List<string> File { get; set; } = [];
    public Dictionary<string, string>? Abbr { get; set; }
}

internal static class OsnMarkdownAst
{
    public static string RenderNormalized(MarkdownDocument document)
    {
        using var writer = new StringWriter { NewLine = "\n" };
        var renderer = new NormalizeRenderer(writer);
        OkfMarkdownPipeline.Default.Setup(renderer);
        renderer.Render(document);
        return writer.ToString().TrimEnd() + "\n";
    }

    public static void AppendMarkdown(MarkdownDocument target, string markdown)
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

    public static HeadingBlock Heading(int level, params Inline[] inlines)
    {
        var heading = new HeadingBlock(null!) { Level = level, HeaderChar = '#' };
        var container = new ContainerInline();
        foreach (var inline in inlines) container.AppendChild(inline);
        heading.Inline = container;
        return heading;
    }

    public static HeadingBlock Heading(int level, string text) =>
        Heading(level, new LiteralInline(text));

    public static ParagraphBlock Paragraph(params Inline[] inlines)
    {
        var p = new ParagraphBlock();
        var container = new ContainerInline();
        foreach (var inline in inlines) container.AppendChild(inline);
        p.Inline = container;
        return p;
    }

    public static EmphasisInline Bold(string text)
    {
        var emp = new EmphasisInline { DelimiterChar = '*', DelimiterCount = 2 };
        emp.AppendChild(new LiteralInline(text));
        return emp;
    }

    public static EmphasisInline Italic(string text)
    {
        var emp = new EmphasisInline { DelimiterChar = '*', DelimiterCount = 1 };
        emp.AppendChild(new LiteralInline(text));
        return emp;
    }

    public static CodeInline Code(string text) =>
        new(text) { Delimiter = '`', DelimiterCount = 1 };

    public static LinkInline Link(string url, params Inline[] children)
    {
        var link = new LinkInline { Url = url };
        foreach (var child in children) link.AppendChild(child);
        return link;
    }

    public static LinkInline Link(string url, string label) =>
        Link(url, new LiteralInline(label));

    public static ListBlock BulletList(IEnumerable<ParagraphBlock> items, bool ordered = false)
    {
        var list = new ListBlock(null!)
        {
            BulletType = ordered ? '1' : '-',
            IsOrdered = ordered,
            OrderedStart = ordered ? "1" : null,
            OrderedDelimiter = ordered ? '.' : '\0'
        };
        foreach (var p in items)
        {
            var item = new ListItemBlock(null!);
            item.Add(p);
            list.Add(item);
        }
        return list;
    }
}
