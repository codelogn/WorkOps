using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.UI.Help;

public sealed class HelpTopicInfo
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string File { get; init; } = "";
    public string Body { get; set; } = "";
}

internal sealed class HelpIndexDto
{
    [JsonPropertyName("topics")]
    public List<HelpTopicDto> Topics { get; set; } = new();
}

internal sealed class HelpTopicDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = new();

    [JsonPropertyName("file")]
    public string File { get; set; } = "";
}

/// <summary>
/// Loads embedded help topics from Help/topics (copied next to the exe).
/// </summary>
public sealed class HelpTopicService
{
    private static readonly Lazy<HelpTopicService> Shared = new(() => new HelpTopicService());
    private readonly List<HelpTopicInfo> _topics = new();
    private bool _loaded;

    public static HelpTopicService Instance => Shared.Value;

    public static string TopicsDirectory =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Help", "topics");

    public IReadOnlyList<HelpTopicInfo> Topics
    {
        get
        {
            EnsureLoaded();
            return _topics;
        }
    }

    public HelpTopicInfo? GetById(string? topicId)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(topicId)) return null;
        return _topics.FirstOrDefault(t =>
            t.Id.Equals(topicId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<HelpTopicInfo> Search(string? query)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(query))
            return _topics;

        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return _topics
            .Select(t => (Topic: t, Score: Score(t, terms)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Topic.Title, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Topic)
            .ToList();
    }

    private static int Score(HelpTopicInfo topic, string[] terms)
    {
        var score = 0;
        foreach (var term in terms)
        {
            var hit = 0;
            if (topic.Id.Contains(term, StringComparison.OrdinalIgnoreCase)) hit += 8;
            if (topic.Title.Contains(term, StringComparison.OrdinalIgnoreCase)) hit += 6;
            if (topic.Tags.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase))) hit += 4;
            if (topic.Body.Contains(term, StringComparison.OrdinalIgnoreCase)) hit += 1;
            if (hit == 0) return 0;
            score += hit;
        }
        return score;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _topics.Clear();

        try
        {
            var indexPath = Path.Combine(TopicsDirectory, "index.json");
            if (!File.Exists(indexPath))
                return;

            var json = File.ReadAllText(indexPath);
            var index = JsonSerializer.Deserialize<HelpIndexDto>(json);
            if (index?.Topics == null) return;

            foreach (var dto in index.Topics)
            {
                var bodyPath = Path.Combine(TopicsDirectory, dto.File);
                var body = File.Exists(bodyPath) ? File.ReadAllText(bodyPath) : "";
                _topics.Add(new HelpTopicInfo
                {
                    Id = dto.Id,
                    Title = dto.Title,
                    Tags = dto.Tags ?? new List<string>(),
                    File = dto.File,
                    Body = body
                });
            }
        }
        catch
        {
            // Best-effort; Help window will show empty list
        }
    }

    /// <summary>For tests — reload from disk.</summary>
    public void Reload()
    {
        _loaded = false;
        EnsureLoaded();
    }
}
