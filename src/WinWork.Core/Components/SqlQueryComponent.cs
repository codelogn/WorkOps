using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Execute SQL queries using DbProviderFactory (SQLite/MySQL/PostgreSQL when available).
/// </summary>
public class SqlQueryComponent : IAppComponent
{
    private class Config
    {
        public string? Provider { get; set; }
        public string? ConnectionString { get; set; }
        public string? Query { get; set; }
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var providerName = MapProvider(config.Provider);
        var connectionString = config.ConnectionString ?? string.Empty;
        var query = config.Query ?? string.Empty;

        if (string.IsNullOrWhiteSpace(providerName))
        {
            throw new InvalidOperationException("Provider is required for sql_query component.");
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionString is required for sql_query component.");
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            throw new InvalidOperationException("Query is required for sql_query component.");
        }

        var rows = new List<Dictionary<string, object?>>();
        DbProviderFactory? factory = null;
        try
        {
            factory = DbProviderFactories.GetFactory(providerName);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Provider '{providerName}' not found. Ensure the provider package is referenced and registered. {ex.Message}");
        }

        await using var connection = factory.CreateConnection();
        if (connection == null)
        {
            throw new InvalidOperationException("Failed to create database connection.");
        }

        connection.ConnectionString = connectionString;
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = query;

        if (inputs.TryGetValue("parameters", out var parameters) && parameters is IDictionary<string, object> dict)
        {
            foreach (var kvp in dict)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = kvp.Key.StartsWith("@", StringComparison.Ordinal) ? kvp.Key : "@" + kvp.Key;
                parameter.Value = kvp.Value ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var name = reader.GetName(i);
                var value = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
                row[name] = value ?? string.Empty;
            }
            rows.Add(row);
        }

        return new Dictionary<string, object>
        {
            ["rows"] = rows,
            ["count"] = rows.Count
        };
    }

    private static string MapProvider(string? provider)
    {
        return (provider ?? "sqlite").ToLowerInvariant() switch
        {
            "sqlite" => "System.Data.SQLite",
            "mysql" => "MySql.Data.MySqlClient",
            "postgres" => "Npgsql",
            _ => provider ?? string.Empty
        };
    }
}
