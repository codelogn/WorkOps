using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of ITagRepository.
/// </summary>
public class RemoteTagRepository : ITagRepository
{
    private readonly IRemoteApiClient _api;
    public RemoteTagRepository(IRemoteApiClient api) => _api = api;

    public async Task<IEnumerable<Tag>> GetAllAsync()
    {
        var resp = await _api.GetJsonAsync("api/tags");
        return resp.Success ? DeserializeTags(resp.Data!.GetProperty("tags")) : Enumerable.Empty<Tag>();
    }

    public async Task<Tag?> GetByIdAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/tags/{id}");
        return resp.Success ? DeserializeTag(resp.Data!.GetProperty("tag")) : null;
    }

    public async Task<Tag?> GetByNameAsync(string name)
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IEnumerable<Tag>> SearchAsync(string searchTerm)
    {
        var resp = await _api.GetJsonAsync($"api/tags?search={Uri.EscapeDataString(searchTerm)}");
        return resp.Success ? DeserializeTags(resp.Data!.GetProperty("tags")) : Enumerable.Empty<Tag>();
    }

    public async Task<Tag> CreateAsync(Tag tag)
    {
        var body = new { name = tag.Name, color = tag.Color, description = tag.Description, local_id = tag.Id };
        var resp = await _api.PostJsonAsync("api/tags", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create tag: {resp.Error}");
        return DeserializeTag(resp.Data!.GetProperty("tag"));
    }

    public async Task<Tag> UpdateAsync(Tag tag)
    {
        var body = new { name = tag.Name, color = tag.Color, description = tag.Description };
        var resp = await _api.PutAsync<JsonElement>($"api/tags/{tag.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update tag: {resp.Error}");
        return DeserializeTag(resp.Data!.GetProperty("tag"));
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/tags/{id}");
        return resp.Success;
    }

    public async Task<IEnumerable<Tag>> GetTagsForLinkAsync(int linkId)
    {
        var resp = await _api.GetJsonAsync($"api/tags/for-link/{linkId}");
        return resp.Success ? DeserializeTags(resp.Data!.GetProperty("tags")) : Enumerable.Empty<Tag>();
    }

    public async Task<bool> AddTagToLinkAsync(int linkId, int tagId)
    {
        var resp = await _api.PostAsync<JsonElement>($"api/links/{linkId}/tags/{tagId}");
        return resp.Success;
    }

    public async Task<bool> RemoveTagFromLinkAsync(int linkId, int tagId)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/links/{linkId}/tags/{tagId}");
        return resp.Success;
    }

    private static Tag DeserializeTag(JsonElement el) => new()
    {
        Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
        Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
        Color = el.TryGetProperty("color", out var c) ? c.GetString() ?? "#007ACC" : "#007ACC",
        Description = el.TryGetProperty("description", out var d) ? d.GetString() : null,
    };

    private static List<Tag> DeserializeTags(JsonElement arr) =>
        arr.EnumerateArray().Select(DeserializeTag).ToList();
}
