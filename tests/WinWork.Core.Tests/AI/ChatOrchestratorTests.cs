using System.Text.Json;
using Moq;
using WinWork.Core.AI;
using WinWork.Core.AI.Providers;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.AI;

public class ChatOrchestratorTests
{
    private readonly Mock<ISettingsService> _settings = new(MockBehavior.Strict);
    private readonly Mock<ILlmProviderFactory> _llmFactory = new(MockBehavior.Strict);
    private readonly Mock<IChatToolBackendFactory> _backendFactory = new(MockBehavior.Strict);
    private readonly Mock<IChatToolBackend> _backend = new(MockBehavior.Strict);
    private readonly Mock<ILlmProvider> _llm = new(MockBehavior.Strict);
    private readonly Mock<ILinkService> _links = new(MockBehavior.Strict);
    private readonly ChatOrchestratorService _sut;

    public ChatOrchestratorTests()
    {
        _sut = new ChatOrchestratorService(_settings.Object, _llmFactory.Object, _backendFactory.Object, _links.Object);
    }

    [Fact]
    public async Task SendAsync_WhenDisabled_ReturnsError()
    {
        _settings.Setup(s => s.GetSettingAsync<bool>("AiChat.Enabled")).ReturnsAsync(false);

        var result = await _sut.SendAsync(Array.Empty<ChatMessage>(), "hello");

        Assert.Equal("AI Chat is disabled. Enable it in Settings > Advanced > AI Chat.", result.Error);
    }

    [Fact]
    public async Task SendAsync_DeleteWithoutConfirmation_ReturnsPendingConfirmation()
    {
        SetupEnabledOrchestrator();
        _settings.Setup(s => s.GetSettingAsync<bool>("AiChat.ConfirmDestructiveActions")).ReturnsAsync(true);

        _llm.Setup(l => l.CompleteAsync(It.IsAny<ChatCompletionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatCompletionResult
            {
                ToolCalls = new[]
                {
                    new LlmToolCall
                    {
                        Id = "tc1",
                        Name = "delete_link",
                        ArgumentsJson = """{"id":9}"""
                    }
                }
            });

        _links.Setup(s => s.GetLinkAsync(9)).ReturnsAsync(new Link { Id = 9, Name = "Old", Type = LinkType.WebUrl });

        var result = await _sut.SendAsync(Array.Empty<ChatMessage>(), "delete old link");

        Assert.NotNull(result.PendingConfirmation);
        Assert.Contains("Old", result.PendingConfirmation!.Summary);
        _backend.Verify(b => b.ExecuteAsync("delete_link", It.IsAny<JsonElement>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendAsync_WithConfirmationToken_ExecutesDelete()
    {
        _settings.Setup(s => s.GetSettingAsync<bool>("AiChat.Enabled")).ReturnsAsync(true);
        _backendFactory.Setup(f => f.CreateAsync()).ReturnsAsync(_backend.Object);
        _backend.Setup(b => b.ExecuteAsync("delete_link", It.IsAny<JsonElement>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ToolExecutionResult.Ok(new { success = true }));

        var token = """CONFIRM:delete_link:{"id":9}""";
        var result = await _sut.SendAsync(Array.Empty<ChatMessage>(), "confirm", new ChatContext { ConfirmationToken = token });

        Assert.Null(result.PendingConfirmation);
        Assert.True(string.IsNullOrEmpty(result.Error));
        _backend.Verify(b => b.ExecuteAsync("delete_link", It.IsAny<JsonElement>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private void SetupEnabledOrchestrator()
    {
        _settings.Setup(s => s.GetSettingAsync<bool>("AiChat.Enabled")).ReturnsAsync(true);
        _settings.Setup(s => s.GetSettingAsync("AiChat.Model")).ReturnsAsync("gpt-4o-mini");
        _settings.Setup(s => s.GetSettingAsync("AiChat.BaseUrl")).ReturnsAsync((string?)null);
        _settings.Setup(s => s.GetSettingAsync<int>("AiChat.MaxToolIterations")).ReturnsAsync(8);
        _settings.Setup(s => s.GetSettingAsync("AiChat.SystemPromptExtra")).ReturnsAsync("");
        _llmFactory.Setup(f => f.CreateAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_llm.Object);
        _backendFactory.Setup(f => f.CreateAsync()).ReturnsAsync(_backend.Object);
        _backend.Setup(b => b.GetToolDefinitionsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(WinWorkToolDefinitions.All);
    }
}
