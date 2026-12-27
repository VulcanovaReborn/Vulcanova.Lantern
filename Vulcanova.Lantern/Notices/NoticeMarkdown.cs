using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.TaskLists;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Vulcanova.Lantern.Notices;

public static partial class NoticeMarkdown
{
    // Text views on iOS do not draw <hr>.
    private const string Rule = "<p>────────────</p>";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoLinks()
        .UseTaskLists()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough | EmphasisExtraOptions.Subscript | EmphasisExtraOptions.Superscript)
        .UseSoftlineBreakAsHardlineBreak()
        .Build();

    public static string? ToHtml(string? markdown) =>
        string.IsNullOrWhiteSpace(markdown) ? null : Render(Markdown.Parse(markdown, Pipeline));

    public static string? ToHtmlIfFormatted(string markdown)
    {
        var document = Markdown.Parse(markdown, Pipeline);

        return document.Descendants().All(IsPlainText) ? null : Render(document);
    }

    public static bool IsTooNested(string? markdown)
    {
        try
        {
            ToHtml(markdown);

            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static string Render(MarkdownDocument document)
    {
        foreach (var link in document.Descendants<LinkInline>().Where(x => !IsAllowed(x.Url) || IsImageInLink(x)).ToArray())
        {
            link.ReplaceBy(new ContainerInline(), copyChildren: true);
        }

        foreach (var image in document.Descendants<LinkInline>().Where(x => x.IsImage).ToArray())
        {
            image.IsImage = false;

            if (image.FirstChild == null)
            {
                image.AppendChild(new LiteralInline("Obraz"));
            }
        }

        foreach (var link in document.Descendants<AutolinkInline>().Where(x => !x.IsEmail && !IsAllowed(x.Url)).ToArray())
        {
            link.ReplaceBy(new LiteralInline(link.Url));
        }

        foreach (var task in document.Descendants<TaskList>().ToArray())
        {
            task.ReplaceBy(new LiteralInline(task.Checked ? "☑" : "☐"));
        }

        foreach (var html in document.Descendants<HtmlInline>())
        {
            html.Tag = KeepSafeTags(html.Tag);
        }

        foreach (var html in document.Descendants<HtmlBlock>())
        {
            html.Lines = new StringLineGroup(KeepSafeTags(html.Lines.ToString()));
        }

        return document.ToHtml(Pipeline).Trim().Replace("<hr />", Rule).Replace("<hr>", Rule);
    }

    private static bool IsImageInLink(LinkInline link) =>
        link.IsImage && link.Parent?.FindParentOfType<LinkInline>().Any() == true;

    private static bool IsPlainText(MarkdownObject element) =>
        element is ParagraphBlock or LineBreakInline or LiteralInline { IsFirstCharacterEscaped: false }
        || element.GetType() == typeof(ContainerInline);

    private static string KeepSafeTags(string html)
    {
        var result = new StringBuilder();
        var position = 0;

        foreach (Match tag in SafeTagRegex().Matches(html))
        {
            result.Append(EscapeTags(html[position..tag.Index]));
            position = tag.Index + tag.Length;

            if (tag.Groups["name"].Success)
            {
                result.Append($"<{tag.Groups["end"].Value}{tag.Groups["name"].Value.ToLowerInvariant()}>");
            }
        }

        return result.Append(EscapeTags(html[position..])).ToString();
    }

    private static string EscapeTags(string text) => text.Replace("<", "&lt;").Replace(">", "&gt;");

    private static bool IsAllowed(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is ("https" or "http" or "mailto");

    [GeneratedRegex(@"<!--.*?-->|<(?<end>/?)(?<name>h[1-6]|p|div|center|br|hr|b|strong|i|em|u|s|del|sub|sup|small|code|pre|blockquote|ul|ol|li)(?:\s[^<>]*)?/?>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex SafeTagRegex();
}
