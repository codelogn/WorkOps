using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of IHotNavRepository.
/// </summary>
public class RemoteHotNavRepository : IHotNavRepository
{
    private readonly IRemoteApiClient _api;
    public RemoteHotNavRepository(IRemoteApiClient api) => _api = api;

    public async Task<IEnumerable<HotNav>> GetAllAsync()
    {
        var resp = await _api.GetJsonAsync("api/hotnav");
        if (!resp.Success) return Enumerable.Empty<HotNav>();
        return resp.Data!.GetProperty("hotnavs").EnumerateArray()
            .Select(DeserializeHotNav).ToList();
    }

    public async Task<HotNav?> GetByIdAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/hotnav/{id}");
        return resp.Success ? DeserializeHotNav(resp.Data!.GetProperty("hotnav")) : null;
    }

    public async Task<HotNav> CreateAsync(HotNav hotNav)
    {
        var body = new
        {
            name = hotNav.Name,
            include_files = hotNav.IncludeFiles,
            max_depth = hotNav.MaxDepth,
            sort_order = hotNav.SortOrder,
            local_id = hotNav.Id,
            roots = hotNav.Roots?.Select(r => new
            {
                path = r.Path,
                sort_order = r.SortOrder,
                local_id = r.Id,
            }).ToList(),
        };
        var resp = await _api.PostJsonAsync("api/hotnav", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create HotNav: {resp.Error}");
        return DeserializeHotNav(resp.Data!.GetProperty("hotnav"));
    }

    public async Task<HotNav> UpdateAsync(HotNav hotNav)
    {
        var body = new
        {
            name = hotNav.Name,
            include_files = hotNav.IncludeFiles,
            max_depth = hotNav.MaxDepth,
            sort_order = hotNav.SortOrder,
            roots = hotNav.Roots?.Select(r => new
            {
                path = r.Path,
                sort_order = r.SortOrder,
                local_id = r.Id,
            }).ToList(),
        };
        var resp = await _api.PutAsync<JsonElement>($"api/hotnav/{hotNav.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update HotNav: {resp.Error}");
        return DeserializeHotNav(resp.Data!.GetProperty("hotnav"));
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/hotnav/{id}");
        return resp.Success;
    }

    private static HotNav DeserializeHotNav(JsonElement el)
    {
        var hn = new HotNav
        {
            Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
            Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            IncludeFiles = el.TryGetProperty("include_files", out var inf) && inf.GetBoolean(),
            MaxDepth = el.TryGetProperty("max_depth", out var md) ? md.GetInt32() : 3,
            SortOrder = el.TryGetProperty("sort_order", out var so) ? so.GetInt32() : 0,
        };

        if (el.TryGetProperty("roots", out var roots) && roots.ValueKind == JsonValueKind.Array)
        {
            hn.Roots = roots.EnumerateArray().Select(r => new HotNavRoot
            {
                Id = r.TryGetProperty("id", out var rid) ? rid.GetInt32() : 0,
                HotNavId = hn.Id,
                Path = r.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "",
                SortOrder = r.TryGetProperty("sort_order", out var rso) ? rso.GetInt32() : 0,
            }).ToList();
        }

        return hn;
    }
}
