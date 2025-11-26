using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// MCP (Model Context Protocol) server implementation using Kestrel
/// Implements JSON-RPC 2.0 protocol for AI agent integration
/// </summary>
public class McpServerService : IMcpServerService
{
    private readonly IServiceProvider _serviceProvider;
    private IHost? _host;
    private string? _apiKey;
    private bool _useHttps;
    private string? _certPath;
    private string? _certPassword;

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
        {
            await StopAsync();
        }

        _apiKey = apiKey;
        _useHttps = useHttps;
        _certPath = certPath;
        _certPassword = certPassword;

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

        // Register the main service provider so we can create scopes
        builder.Services.AddSingleton(_serviceProvider);
        builder.Services.AddSingleton(this);
        
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        var app = builder.Build();

        // MCP endpoint - JSON-RPC 2.0
        app.MapPost("/mcp", async (HttpContext context) =>
        {
            // Verify API key
            if (!context.Request.Headers.Authorization.ToString().StartsWith("Bearer "))
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsJsonAsync(new { error = "Missing or invalid Authorization header" });
                return;
            }

            var token = context.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
            if (token != _apiKey)
            {
                context.Response.StatusCode = 403;
                await context.Response.WriteAsJsonAsync(new { error = "Invalid API key" });
                return;
            }

            try
            {
                using var reader = new StreamReader(context.Request.Body);
                var body = await reader.ReadToEndAsync();
                var request = JsonSerializer.Deserialize<JsonRpcRequest>(body);

                if (request == null)
                {
                    context.Response.StatusCode = 400;
                    await context.Response.WriteAsJsonAsync(CreateErrorResponse(null, -32700, "Parse error"));
                    return;
                }

                var response = await HandleJsonRpcRequest(request);
                await context.Response.WriteAsJsonAsync(response);
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = 500;
                await context.Response.WriteAsJsonAsync(CreateErrorResponse(null, -32603, $"Internal error: {ex.Message}"));
            }
        });

        // Health check endpoint
        app.MapGet("/health", () => new { status = "healthy", service = "WinWork MCP Server" });

        // Tools discovery endpoint (MCP standard)
        app.MapGet("/mcp/tools", (HttpContext context) =>
        {
            // Verify API key
            if (!context.Request.Headers.Authorization.ToString().StartsWith("Bearer "))
            {
                context.Response.StatusCode = 401;
                return Task.CompletedTask;
            }

            var token = context.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
            if (token != _apiKey)
            {
                context.Response.StatusCode = 403;
                return Task.CompletedTask;
            }

            return context.Response.WriteAsJsonAsync(new
            {
                tools = new object[]
                {
                    new { name = "list_links", description = "Get all links from WinWork", parameters = new { } },
                    new { name = "get_link", description = "Get a specific link by ID", parameters = new { id = "integer" } },
                    new { name = "search_links", description = "Search links by query", parameters = new { query = "string" } },
                    new { name = "create_link", description = "Create a new link", parameters = new { name = "string", url = "string", type = "string", description = "string" } },
                    new { name = "update_link", description = "Update an existing link", parameters = new { id = "integer", name = "string", url = "string", description = "string" } },
                    new { name = "delete_link", description = "Delete a link by ID", parameters = new { id = "integer" } },
                    new { name = "list_tags", description = "Get all tags", parameters = new { } },
                    new { name = "create_tag", description = "Create a new tag", parameters = new { name = "string", color = "string" } },
                    new { name = "export_data", description = "Export WinWork data to CSV", parameters = new { } }
                }
            });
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

    private async Task<JsonRpcResponse> HandleJsonRpcRequest(JsonRpcRequest request)
    {
        try
        {
            var result = request.Method switch
            {
                "list_links" => await HandleListLinks(),
                "get_link" => await HandleGetLink(request.Params),
                "search_links" => await HandleSearchLinks(request.Params),
                "create_link" => await HandleCreateLink(request.Params),
                "update_link" => await HandleUpdateLink(request.Params),
                "delete_link" => await HandleDeleteLink(request.Params),
                "list_tags" => await HandleListTags(),
                "create_tag" => await HandleCreateTag(request.Params),
                "export_data" => await HandleExportData(),
                _ => throw new Exception($"Method not found: {request.Method}")
            };

            return new JsonRpcResponse
            {
                Jsonrpc = "2.0",
                Result = result,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            return CreateErrorResponse(request.Id, -32603, ex.Message);
        }
    }

    private async Task<object> HandleListLinks()
    {
        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var links = await linkService.GetAllLinksAsync();
        return new
        {
            links = links.Select(l => new
            {
                l.Id,
                l.Name,
                l.Url,
                type = l.Type.ToString(),
                l.Description,
                l.Notes,
                l.ParentId,
                l.SortOrder,
                l.IsHotclick,
                l.CreatedAt,
                l.UpdatedAt
            })
        };
    }

    private async Task<object> HandleGetLink(JsonElement? paramsElement)
    {
        if (paramsElement == null || !paramsElement.Value.TryGetProperty("id", out var idElement))
        {
            throw new Exception("Missing 'id' parameter");
        }

        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var id = idElement.GetInt32();
        var link = await linkService.GetLinkAsync(id);

        if (link == null)
        {
            throw new Exception($"Link with ID {id} not found");
        }

        return new
        {
            id = link.Id,
            name = link.Name,
            url = link.Url,
            type = link.Type.ToString(),
            description = link.Description,
            notes = link.Notes,
            parentId = link.ParentId,
            sortOrder = link.SortOrder,
            isHotclick = link.IsHotclick,
            createdAt = link.CreatedAt,
            updatedAt = link.UpdatedAt
        };
    }

    private async Task<object> HandleSearchLinks(JsonElement? paramsElement)
    {
        if (paramsElement == null || !paramsElement.Value.TryGetProperty("query", out var queryElement))
        {
            throw new Exception("Missing 'query' parameter");
        }

        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
        var query = queryElement.GetString() ?? "";
        var links = await linkService.SearchLinksAsync(query);

        return new
        {
            query,
            links = links.Select(l => new
            {
                l.Id,
                l.Name,
                l.Url,
                type = l.Type.ToString(),
                l.Description,
                l.Notes,
                l.ParentId,
                l.SortOrder,
                l.IsHotclick,
                l.CreatedAt,
                l.UpdatedAt
            })
        };
    }

    private async Task<object> HandleCreateLink(JsonElement? paramsElement)
    {
        if (paramsElement == null)
        {
            throw new Exception("Missing parameters");
        }

        var name = paramsElement.Value.GetProperty("name").GetString() ?? "";
        var url = paramsElement.Value.TryGetProperty("url", out var urlElement) ? urlElement.GetString() : null;
        var typeStr = paramsElement.Value.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : "WebUrl";
        var description = paramsElement.Value.TryGetProperty("description", out var descElement) ? descElement.GetString() : null;

        if (!Enum.TryParse<LinkType>(typeStr, true, out var linkType))
        {
            linkType = LinkType.WebUrl;
        }

        var link = new Link
        {
            Name = name,
            Url = url,
            Type = linkType,
            Description = description,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var newLink = await linkService.CreateLinkAsync(link);

        return new
        {
            success = true,
            id = newLink.Id,
            message = "Link created successfully"
        };
    }

    private async Task<object> HandleUpdateLink(JsonElement? paramsElement)
    {
        if (paramsElement == null || !paramsElement.Value.TryGetProperty("id", out var idElement))
        {
            throw new Exception("Missing 'id' parameter");
        }

        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var id = idElement.GetInt32();
        var link = await linkService.GetLinkAsync(id);

        if (link == null)
        {
            throw new Exception($"Link with ID {id} not found");
        }

        if (paramsElement.Value.TryGetProperty("name", out var nameElement))
        {
            link.Name = nameElement.GetString() ?? link.Name;
        }

        if (paramsElement.Value.TryGetProperty("url", out var urlElement))
        {
            link.Url = urlElement.GetString();
        }

        if (paramsElement.Value.TryGetProperty("description", out var descElement))
        {
            link.Description = descElement.GetString();
        }

        link.UpdatedAt = DateTime.UtcNow;
        await linkService.UpdateLinkAsync(link);

        return new
        {
            success = true,
            message = "Link updated successfully"
        };
    }

    private async Task<object> HandleDeleteLink(JsonElement? paramsElement)
    {
        if (paramsElement == null || !paramsElement.Value.TryGetProperty("id", out var idElement))
        {
            throw new Exception("Missing 'id' parameter");
        }

        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var id = idElement.GetInt32();
        await linkService.DeleteLinkAsync(id);

        return new
        {
            success = true,
            message = "Link deleted successfully"
        };
    }

    private async Task<object> HandleListTags()
    {
        using var scope = _serviceProvider.CreateScope();
        var tagService = scope.ServiceProvider.GetRequiredService<ITagService>();
        var tags = await tagService.GetAllTagsAsync();
        return new
        {
            tags = tags.Select(t => new
            {
                t.Id,
                t.Name,
                t.Color,
                t.Description
            })
        };
    }

    private async Task<object> HandleCreateTag(JsonElement? paramsElement)
    {
        if (paramsElement == null)
        {
            throw new Exception("Missing parameters");
        }

        var name = paramsElement.Value.GetProperty("name").GetString() ?? "";
        var color = paramsElement.Value.TryGetProperty("color", out var colorElement) ? colorElement.GetString() : "#3B82F6";

        var tag = new Tag
        {
            Name = name,
            Color = color ?? "#3B82F6"
        };

        using var scope = _serviceProvider.CreateScope();
        var tagService = scope.ServiceProvider.GetRequiredService<ITagService>();
        var newTag = await tagService.CreateTagAsync(tag);

        return new
        {
            success = true,
            id = newTag.Id,
            message = "Tag created successfully"
        };
    }

    private async Task<object> HandleExportData()
    {
        using var scope = _serviceProvider.CreateScope();
        var linkService = scope.ServiceProvider.GetRequiredService<ILinkService>();
        var importExportService = scope.ServiceProvider.GetRequiredService<IImportExportService>();
        var links = await linkService.GetAllLinksAsync();
        var tempPath = Path.Combine(Path.GetTempPath(), $"winwork-export-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        await importExportService.ExportToCsvAsync(links, tempPath);
        
        return new
        {
            success = true,
            path = tempPath,
            message = "Data exported successfully"
        };
    }

    private static JsonRpcResponse CreateErrorResponse(object? id, int code, string message)
    {
        return new JsonRpcResponse
        {
            Jsonrpc = "2.0",
            Error = new JsonRpcError
            {
                Code = code,
                Message = message
            },
            Id = id
        };
    }
}

// JSON-RPC 2.0 data structures
public class JsonRpcRequest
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

public class JsonRpcResponse
{
    [JsonPropertyName("jsonrpc")]
    public string Jsonrpc { get; set; } = "2.0";

    [JsonPropertyName("result")]
    public object? Result { get; set; }

    [JsonPropertyName("error")]
    public JsonRpcError? Error { get; set; }

    [JsonPropertyName("id")]
    public object? Id { get; set; }
}

public class JsonRpcError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
