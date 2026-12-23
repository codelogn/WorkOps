using System.Text.RegularExpressions;

namespace WorkOps.Mac;

public enum HelpBlockKind { Title, Heading, Paragraph, Bullet, Number }

/// <summary>A piece of text in a help topic. A run with a <see cref="Topic"/> opens that topic.</summary>
public sealed record HelpRun(string Text, bool Bold = false, bool Code = false, string? Topic = null);

public sealed record HelpBlock(HelpBlockKind Kind, IReadOnlyList<HelpRun> Runs, int Number = 0)
{
    public string Text => string.Concat(Runs.Select(r => r.Text));
}

/// <summary>
/// Help topics shared with the Windows app: the Markdown files under WinWork.UI/Help/topics, embedded in this app.
/// Reads only the Markdown those topics use: headings, one-line paragraphs, bullets, numbered steps, bold, code
/// and links to other topics.
/// </summary>
public static class HelpTopics
{
    public const string LanSync = "sync-lan";
    public const string RemoteSync = "sync-remote";
    private const string TopicLink = "winwork:topic/";
    private static readonly Regex Inline = new(@"\*\*(?<bold>.+?)\*\*|`(?<code>[^`]+)`|\[(?<text>[^\]]+)\]\((?<url>[^)]+)\)", RegexOptions.CultureInvariant);
    private static readonly Regex Numbered = new(@"^(?<n>\d{1,3})\. ", RegexOptions.CultureInvariant);

    public static bool Exists(string id) => typeof(HelpTopics).Assembly.GetManifestResourceInfo("help/" + id + ".md") != null;

    public static IReadOnlyList<HelpBlock> Load(string id)
    {
        using var stream = typeof(HelpTopics).Assembly.GetManifestResourceStream("help/" + id + ".md")
            ?? throw new InvalidOperationException("This help topic isn't included in the Mac app.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static IReadOnlyList<HelpBlock> Parse(string markdown)
    {
        var blocks = new List<HelpBlock>();
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("# ", StringComparison.Ordinal)) blocks.Add(new(HelpBlockKind.Title, Runs(line[2..])));
            else if (line.StartsWith("## ", StringComparison.Ordinal)) blocks.Add(new(HelpBlockKind.Heading, Runs(line[3..])));
            else if (line.StartsWith("- ", StringComparison.Ordinal)) blocks.Add(new(HelpBlockKind.Bullet, Runs(line[2..])));
            else if (Numbered.Match(line) is { Success: true } n)
                blocks.Add(new(HelpBlockKind.Number, Runs(line[n.Length..]), int.Parse(n.Groups["n"].Value)));
            else blocks.Add(new(HelpBlockKind.Paragraph, Runs(line)));
        }
        return blocks;
    }

    private static IReadOnlyList<HelpRun> Runs(string text)
    {
        var runs = new List<HelpRun>();
        var at = 0;
        foreach (Match match in Inline.Matches(text))
        {
            if (match.Index > at) runs.Add(new(text[at..match.Index]));
            at = match.Index + match.Length;
            if (match.Groups["bold"].Success) runs.Add(new(match.Groups["bold"].Value, Bold: true));
            else if (match.Groups["code"].Success) runs.Add(new(match.Groups["code"].Value, Code: true));
            else
            {
                // A topic that only the Windows app has stays plain text here.
                var url = match.Groups["url"].Value;
                var id = url.StartsWith(TopicLink, StringComparison.Ordinal) ? url[TopicLink.Length..] : null;
                runs.Add(new(match.Groups["text"].Value, Topic: id != null && Exists(id) ? id : null));
            }
        }
        if (at < text.Length) runs.Add(new(text[at..]));
        return runs;
    }
}
