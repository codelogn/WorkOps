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
    public static bool IsShared(object entity) => entity is not AppSettings setting || !setting.Key.StartsWith("PeerSync.", StringComparison.OrdinalIgnoreCase);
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
        var name = Value("name"); var key = Value("key");
        return type switch
        {
            "tag" when name != null => await db.Tags.FirstOrDefaultAsync(e => e.Name == name),
            "component_type" when name != null => await db.ComponentTypes.FirstOrDefaultAsync(e => e.Name == name),
            "component_instance" when name != null => await db.ComponentInstances.FirstOrDefaultAsync(e => e.Name == name),
            "app_settings" when key != null => await db.AppSettings.FirstOrDefaultAsync(e => e.Key == key),
            _ => null
        };
    }
    public static void Apply(WinWorkDbContext db, object entity, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) throw new ArgumentException("Entity data must be an object.");
        foreach (var property in db.Model.FindEntityType(entity.GetType())!.GetProperties())
        {
            if (property.IsPrimaryKey() || property.PropertyInfo?.SetMethod == null) continue;
            if (entity is Link && property.Name == nameof(Link.CreatedAt)
                && db.Entry(entity).State != EntityState.Detached) continue;
            if (data.TryGetProperty(Name(property.Name), out var value))
                property.PropertyInfo.SetValue(entity, value.Deserialize(property.ClrType));
        }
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
