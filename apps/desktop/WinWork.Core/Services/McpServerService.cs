using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WinWork.Core.AI;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services;

/// <summary>
/// MCP (Model Context Protocol) server implementation using Kestrel.
/// Implements JSON-RPC 2.0 protocol for AI agent integration.
/// </summary>
public class McpServerService : IMcpServerService
{
    private readonly IServiceProvider _serviceProvider;
    private IHost? _host;
    private string? _apiKey;

    public bool IsRunning => _host != null;

    public McpServerService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public string GenerateApiKey()
    {
        var bytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(bytes);
        }
        return Convert.ToBase64String(bytes).Replace("+", "").Replace("/", "").Replace("=", "")[..32];
    }

    public async Task StartAsync(string host, int port, string apiKey, bool useHttps = false, string? certPath = null, string? certPassword = null)
    {
        if (IsRunning)
            await StopAsync();

        _apiKey = apiKey;

        var builder = WebApplication.CreateBuilder();

        builder.WebHost.ConfigureKestrel(options =>
        {
            if (useHttps && !string.IsNullOrEmpty(certPath) && File.Exists(certPath))
            {
                options.Listen(IPAddress.Parse(host), port, listenOptions =>
                {
                    listenOptions.UseHttps(certPath, certPassword ?? string.Empty);
                });
            }
            else
            {
                options.Listen(IPAddress.Parse(host), port);
            }
        });

        builder.Services.AddSingleton(_serviceProvider);
        builder.Services.AddSingleton(this);
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        var app = builder.Build();

        app.MapPost("/mcp", async (HttpContext context) =>
        {
            if (!IsAuthorized(context))
            {
                context.Response.StatusCode = context.Request.Headers.Authorization.Count == 0 ? 401 : 403;
                await context.Response.WriteAsJsonAsync(new { error = "Unauthorized" });
                return;
            }

            try
            {
                using var reader = new StreamReader(context.Request.Body);
                var body = await reader.ReadToEndAsync();
                var request = JsonSerializer.Deserialize<McpJsonRpcRequest>(body);

                if (request == null)
                {
                    context.Response.StatusCode = 400;
                    await context.Response.WriteAsJsonAsync(CreateErrorResponse(null, -32700, "Parse error"));
                    return;
                }

                var response = await HandleJsonRpcRequestAsync(request);
                await context.Response.WriteAsJsonAsync(response);
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = 500;
                await context.Response.WriteAsJsonAsync(CreateErrorResponse(null, -32603, $"Internal error: {ex.Message}"));
            }
        });

        app.MapGet("/health", () => new { status = "healthy", service = "WinWork MCP Server" });

        app.MapGet("/mcp/tools", async (HttpContext context) =>
        {
            if (!IsAuthorized(context))
            {
                context.Response.StatusCode = context.Request.Headers.Authorization.Count == 0 ? 401 : 403;
                return;
            }

            using var scope = _serviceProvider.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<IWinWorkToolRegistry>();
            var tools = registry.GetToolDefinitions().Select(t => new
            {
                name = t.Name,
                description = t.Description,
                parameters = t.ParametersSchema
            });
            await context.Response.WriteAsJsonAsync(new { tools });
        });

        _host = app;
        await _host.StartAsync();
    }

    public async Task StopAsync()
    {
        if (_host != null)
        {
            await _host.StopAsync();
            _host.Dispose();
            _host = null;
        }
    }

    private bool IsAuthorized(HttpContext context)
    {
        if (!context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return false;

        var token = context.Request.Headers.Authorization.ToString()["Bearer ".Length..];
        return token == _apiKey;
    }

    private async Task<McpJsonRpcResponse> HandleJsonRpcRequestAsync(McpJsonRpcRequest request)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<IWinWorkToolRegistry>();
            var args = request.Params ?? default;
            var execution = await registry.ExecuteAsync(request.Method, args);

            if (!execution.Success)
                throw new InvalidOperationException(execution.Error ?? "Tool execution failed");

            return new McpJsonRpcResponse
            {
                Jsonrpc = "2.0",
                Result = execution.Result,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            return CreateErrorResponse(request.Id, -32603, ex.Message);
        }
    }

    private static McpJsonRpcResponse CreateErrorResponse(object? id, int code, string message)
    {
        return new McpJsonRpcResponse
        {
            Jsonrpc = "2.0",
            Error = new McpJsonRpcError { Code = code, Message = message },
            Id = id
        };
    }
}

public class McpJsonRpcRequest
{
    [JsonPropertyName("jsonrpc")]
    public string Jsonrpc { get; set; } = "2.0";

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("params")]
    public JsonElement? Params { get; set; }

    [JsonPropertyName("id")]
    public object? Id { get; set; }
}

public class McpJsonRpcResponse
{
    [JsonPropertyName("jsonrpc")]
    public string Jsonrpc { get; set; } = "2.0";

    [JsonPropertyName("result")]
    public object? Result { get; set; }

    [JsonPropertyName("error")]
    public McpJsonRpcError? Error { get; set; }

    [JsonPropertyName("id")]
    public object? Id { get; set; }
}

public class McpJsonRpcError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
