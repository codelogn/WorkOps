using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services.Components;

public class DatabaseComponent : IAppComponent
{
    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<DatabaseConfig>(configuration) ?? new DatabaseConfig();
        var outputs = new Dictionary<string, object>();

        try
        {
            // Replace variables in connection string and query
            var connectionString = ReplaceVariables(config.ConnectionString ?? "", inputs);
            var query = ReplaceVariables(config.Query ?? "", inputs);

            if (string.IsNullOrEmpty(connectionString) || string.IsNullOrEmpty(query))
            {
                outputs["Success"] = false;
                outputs["Error"] = "ConnectionString and Query are required";
                return outputs;
            }

            // Execute query based on database type
            var results = await ExecuteQueryAsync(config.DatabaseType, connectionString, query, cancellationToken);

            outputs["Success"] = true;
            outputs["Results"] = results;
            outputs["ResultCount"] = results.Count;
            outputs["ResultsJson"] = JsonSerializer.Serialize(results);
        }
        catch (Exception ex)
        {
            outputs["Success"] = false;
            outputs["Error"] = ex.Message;
        }

        return outputs;
    }

    private async Task<List<Dictionary<string, object>>> ExecuteQueryAsync(
        string dbType, 
        string connectionString, 
        string query, 
        CancellationToken cancellationToken)
    {
        var results = new List<Dictionary<string, object>>();

        switch (dbType.ToLower())
        {
            case "sqlite":
                using (var connection = new SqliteConnection(connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    using var command = connection.CreateCommand();
                    command.CommandText = query;
                    
                    using var reader = await command.ExecuteReaderAsync(cancellationToken);
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        var row = new Dictionary<string, object>();
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            row[reader.GetName(i)] = reader.IsDBNull(i) ? null! : reader.GetValue(i);
                        }
                        results.Add(row);
                    }
                }
                break;

            case "mysql":
            case "postgresql":
                throw new NotImplementedException($"{dbType} support requires additional NuGet packages. Install MySql.Data or Npgsql.");

            default:
                throw new ArgumentException($"Unsupported database type: {dbType}");
        }

        return results;
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        foreach (var kvp in variables)
        {
            text = text.Replace($"{{{kvp.Key}}}", kvp.Value?.ToString() ?? "");
        }
        return text;
    }
}

public class DatabaseConfig
{
    public string DatabaseType { get; set; } = "sqlite"; // sqlite, mysql, postgresql
    public string? ConnectionString { get; set; }
    public string? Query { get; set; }
}
