using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.PeerSync;

internal static class PeerSql
{
    public static async Task<List<object[]>> Query(WinWorkDbContext db, string sql, params object?[] values)
    {
        await db.Database.OpenConnectionAsync();
        using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++)
        {
            var p = command.CreateParameter(); p.ParameterName = "$p" + i; p.Value = values[i] ?? DBNull.Value; command.Parameters.Add(p);
        }
        var rows = new List<object[]>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) { var row = new object[reader.FieldCount]; reader.GetValues(row); rows.Add(row); }
        return rows;
    }
    public static async Task Execute(WinWorkDbContext db, string sql, params object?[] values)
        => await Query(db, sql, values);
    public static async Task<long> Number(WinWorkDbContext db, string sql, params object?[] values)
        => (await Query(db, sql, values)).Select(r => Convert.ToInt64(r[0])).FirstOrDefault();
}

/// <summary>Only EF mapped scalar properties travel over the wire, never navigation objects.
/// Identity and foreign-key remapping are explicit: two SQLite databases can reuse the same IDs.</summary>
internal static class PeerEntityCodec
{
    public static string Name(string name) => JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
    public static Type TypeFor(string type) => PeerSyncSchema.EntityTypes.TryGetValue(type, out var t) ? t : throw new ArgumentException("Unknown sync entity type.");
    /// <summary>
    /// Settings stay on each device: they hold window positions, program paths, hotkeys, the browser extension's
    /// key and the database schema version, none of which is right on another computer.
    /// </summary>
    public static bool IsShared(object entity) => entity is not AppSettings;
    public static bool IsSharedType(string type) => type != "app_settings";
    public static int Id(object entity) => (int)entity.GetType().GetProperty("Id")!.GetValue(entity)!;
    public static void SetId(object entity, int id) => entity.GetType().GetProperty("Id")!.SetValue(entity, id);
    public static ValueTask<object?> Find(WinWorkDbContext db, string type, int id) => db.FindAsync(TypeFor(type), id);
    public static Dictionary<string, object?> Data(WinWorkDbContext db, object entity) => db.Model.FindEntityType(entity.GetType())!.GetProperties()
        .Where(p => p.PropertyInfo != null).ToDictionary(p => Name(p.Name), p =>
        {
            var value = p.PropertyInfo!.GetValue(entity);
            return value is Enum ? Convert.ToInt32(value) : value;
        });
    public static async Task<object?> FindUnique(WinWorkDbContext db, string type, JsonElement data)
    {
        string? Value(string key) => data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var name = Value("name");
        return type switch
        {
            "tag" when name != null => await db.Tags.FirstOrDefaultAsync(e => e.Name == name),
            "component_type" when name != null => await db.ComponentTypes.FirstOrDefaultAsync(e => e.Name == name),
            "component_instance" when name != null => await db.ComponentInstances.FirstOrDefaultAsync(e => e.Name == name),
            _ => null
        };
    }
    /// <summary>
    /// First sync only: the item here that is plainly the same one, because every install starts with the same
    /// folders and people keep the same bookmarks on both computers. Folders match by name and place; other items
    /// also need the same address and notes. <paramref name="entity"/> already has this device's parent ids.
    /// Items linked before are skipped, so two equal items on the other device stay two.
    /// </summary>
    public static async Task<object?> FindTwin(WinWorkDbContext db, object entity, IReadOnlySet<int> linked) => entity switch
    {
        Link l => (await db.Links.Where(e => e.Name == l.Name && e.Type == l.Type && e.ParentId == l.ParentId).ToListAsync())
            .FirstOrDefault(e => !linked.Contains(e.Id) && (l.Type == LinkType.Folder || (Same(e.Url, l.Url) && Same(e.Notes, l.Notes)))),
        HotNav h => (await db.HotNavs.Where(e => e.Name == h.Name).ToListAsync()).FirstOrDefault(e => !linked.Contains(e.Id)),
        HotNavRoot r => (await db.HotNavRoots.Where(e => e.HotNavId == r.HotNavId && e.Path == r.Path).ToListAsync()).FirstOrDefault(e => !linked.Contains(e.Id)),
        _ => null
    };
    private static bool Same(string? a, string? b) => (a ?? "") == (b ?? "");

    /// <summary>
    /// Whether an item that already exists here under the same unique name can simply be linked to the other
    /// device's one at first contact. Tags and built-in component types exist on every install; asking about each
    /// would bury the person in conflicts. Named component instances hold real configuration, so those must match.
    /// </summary>
    public static bool CanAdopt(WinWorkDbContext db, string type, object entity, JsonElement data)
    {
        if (type is "tag" or "component_type") return true;
        var mine = JsonSerializer.SerializeToElement(Data(db, entity));
        return mine.EnumerateObject().Where(p => p.Name is not ("id" or "created_at" or "updated_at"))
            .All(p => data.TryGetProperty(p.Name, out var theirs) && theirs.GetRawText() == p.Value.GetRawText());
    }
    public static void Apply(WinWorkDbContext db, object entity, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) throw new ArgumentException("Entity data must be an object.");
        foreach (var property in db.Model.FindEntityType(entity.GetType())!.GetProperties())
        {
            if (property.IsPrimaryKey() || property.PropertyInfo?.SetMethod == null) continue;
            if (entity is Link && property.Name == nameof(Link.CreatedAt)
                && db.Entry(entity).State != EntityState.Detached) continue;
            if (data.TryGetProperty(Name(property.Name), out var value) && !(value.ValueKind == JsonValueKind.Null && !property.IsNullable)) // The remote server can have fields empty that never are here.
                property.PropertyInfo.SetValue(entity, value.Deserialize(property.ClrType));
        }
        // The remote server's web page changes notes without knowing their search text.
        if (entity is Link link && data.TryGetProperty("notes", out _) && !data.TryGetProperty("notes_search_text", out _)) link.NotesSearchText = link.Notes;
        if (!IsShared(entity)) throw new ArgumentException("Machine-local peer settings cannot be synced.");
    }
    public static IEnumerable<(string Field, string Target, int Id)> References(WinWorkDbContext db, object entity)
    {
        foreach (var fk in db.Model.FindEntityType(entity.GetType())!.GetForeignKeys())
        {
            if (fk.Properties.Count != 1) continue;
            var target = PeerSyncSchema.EntityTypes.FirstOrDefault(p => p.Value == fk.PrincipalEntityType.ClrType).Key;
            if (target == null) continue;
            var p = fk.Properties[0];
            if (p.PropertyInfo?.GetValue(entity) is int id && id > 0) yield return (Name(p.Name), target, id);
        }
    }
    public static void SetReference(WinWorkDbContext db, object entity, string field, int id)
    {
        var property = db.Model.FindEntityType(entity.GetType())!.GetProperties().Single(p => Name(p.Name) == field);
        property.PropertyInfo!.SetValue(entity, id);
    }
}
