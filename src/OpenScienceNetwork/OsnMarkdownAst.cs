using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Normalize;
using Markdig.Renderers.Normalize.Inlines;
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
    public static MarkdownPipeline Pipeline { get; } =
        new MarkdownPipelineBuilder()
            .UseYamlFrontMatter()
            .UsePipeTables()
            .UseFootnotes()
            .UseAutoLinks()
            .UseTaskLists()
            .UseEmphasisExtras()
            .UseMathematics()
            .Build();

    public static string RenderNormalized(MarkdownDocument document)
    {
        ClearEmptyLinkTitles(document);
        using var writer = new StringWriter { NewLine = "\n" };
        var renderer = new NormalizeRenderer(writer);
        Pipeline.Setup(renderer);
        InstallOsnNormalizeRenderers(renderer);
        renderer.Render(document);
        return writer.ToString().TrimEnd() + "\n";
    }

    public static void AppendMarkdown(MarkdownDocument target, string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return;
        var parsed = Markdown.Parse(markdown, Pipeline);
        while (parsed.Count > 0)
        {
            var block = parsed[0];
            parsed.RemoveAt(0);
            if (block is YamlFrontMatterBlock) continue;
            target.Add(block);
        }
    }

    private static void ClearEmptyLinkTitles(MarkdownObject node)
    {
        foreach (var link in node.Descendants<LinkInline>())
        {
            if (link.Title is { Length: 0 })
            {
                link.Title = null;
            }
        }
    }

    private static void InstallOsnNormalizeRenderers(NormalizeRenderer renderer)
    {
        var listRenderer = renderer.ObjectRenderers.Find<ListRenderer>();
        if (listRenderer is not null)
        {
            var idx = renderer.ObjectRenderers.IndexOf(listRenderer);
            renderer.ObjectRenderers[idx] = new OsnFourSpaceListNormalizeRenderer();
        }
        else
        {
            renderer.ObjectRenderers.AddIfNotAlready<OsnFourSpaceListNormalizeRenderer>();
        }

        renderer.ObjectRenderers.Insert(0, new OsnMathBlockNormalizeRenderer());
        renderer.ObjectRenderers.Insert(0, new OsnMathInlineNormalizeRenderer());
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

internal sealed class OsnMathBlockNormalizeRenderer : NormalizeObjectRenderer<MathBlock>
{
    protected override void Write(NormalizeRenderer renderer, MathBlock obj)
    {
        renderer.EnsureLine();
        var fenceChar = obj.FencedChar == '\0' ? '$' : obj.FencedChar;
        var openCount = obj.OpeningFencedCharCount > 0 ? obj.OpeningFencedCharCount : 2;
        var closeCount = obj.ClosingFencedCharCount > 0 ? obj.ClosingFencedCharCount : openCount;

        renderer.Write(new string(fenceChar, openCount));
        renderer.WriteLine();
        for (var i = 0; i < obj.Lines.Count; i++)
        {
            renderer.Write(obj.Lines.Lines[i].Slice.ToString().Trim());
            renderer.WriteLine();
        }
        renderer.Write(new string(fenceChar, closeCount));
        renderer.FinishBlock(true);
    }
}

internal sealed class OsnMathInlineNormalizeRenderer : NormalizeObjectRenderer<MathInline>
{
    protected override void Write(NormalizeRenderer renderer, MathInline obj)
    {
        var delimChar = obj.Delimiter == '\0' ? '$' : obj.Delimiter;
        var count = obj.DelimiterCount > 0 ? obj.DelimiterCount : 1;
        var delim = new string(delimChar, count);
        var text = obj.Content.ToString();
        if (count >= 2 && text.Contains('\n'))
        {
            var lines = text.Replace("\r\n", "\n").Split('\n');
            renderer.Write(delim);
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) renderer.WriteLine();
                renderer.Write(lines[i].Trim());
            }
            renderer.Write(delim);
            return;
        }

        renderer.Write(delim);
        renderer.Write(obj.Content);
        renderer.Write(delim);
    }
}

internal sealed class OsnFourSpaceListNormalizeRenderer : NormalizeObjectRenderer<ListBlock>
{
    private static bool NeedsBlankLineSeparation(ListBlock listBlock)
    {
        if (listBlock.IsLoose) return true;
        foreach (var child in listBlock)
        {
            if (child is ListItemBlock item)
            {
                if (item.Count > 1) return true;
                if (item.Count == 1 && item[0] is MathBlock) return true;
                if (item.Descendants<MathInline>().Any(m => m.DelimiterCount >= 2)) return true;
            }
        }
        return false;
    }

    protected override void Write(NormalizeRenderer renderer, ListBlock listBlock)
    {
        renderer.EnsureLine();

        var isLoose = NeedsBlankLineSeparation(listBlock);
        var compact = renderer.CompactParagraph;
        renderer.CompactParagraph = !isLoose;

        if (listBlock.IsOrdered)
        {
            var index = 1;
            if (listBlock.OrderedStart is not null && int.TryParse(listBlock.OrderedStart, out var parsedStart))
            {
                index = parsedStart;
            }

            var delimiter = listBlock.OrderedDelimiter == '\0' ? '.' : listBlock.OrderedDelimiter;
            for (var i = 0; i < listBlock.Count; i++)
            {
                var item = (ListItemBlock)listBlock[i];
                var marker = $"{index}{delimiter} ";
                var indentWidth = Math.Max(4, ((marker.Length + 3) / 4) * 4);
                var paddedMarker = marker.PadRight(indentWidth, ' ');

                renderer.EnsureLine();
                renderer.Write(paddedMarker);
                renderer.PushIndent(new string(' ', indentWidth));
                renderer.WriteChildren(item);
                renderer.PopIndent();

                if (isLoose && i + 1 < listBlock.Count)
                {
                    renderer.EnsureLine();
                    renderer.WriteLine();
                }

                index++;
            }
        }
        else
        {
            var bullet = listBlock.BulletType == '\0' ? '-' : listBlock.BulletType;
            for (var i = 0; i < listBlock.Count; i++)
            {
                var item = (ListItemBlock)listBlock[i];
                renderer.EnsureLine();
                renderer.Write(bullet).Write(' ');
                renderer.PushIndent("    ");
                renderer.WriteChildren(item);
                renderer.PopIndent();

                if (isLoose && i + 1 < listBlock.Count)
                {
                    renderer.EnsureLine();
                    renderer.WriteLine();
                }
            }
        }

        renderer.CompactParagraph = compact;
        renderer.FinishBlock(!renderer.CompactParagraph);
    }
}
