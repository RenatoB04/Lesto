using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using OrchestratorService.Exceptions;

namespace OrchestratorService.Services;

public sealed class AnthropicLlmCompletion(IConfiguration config, ILogger<AnthropicLlmCompletion> logger) : ILlmCompletion
{
    private const string Unavailable = "The language model is unavailable";

    private static readonly Dictionary<string, JsonElement> Schema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
        {
            ["action"] = new { type = "string", @enum = new[] { "scale", "set_resources", "unsupported" } },
            ["target"] = new { type = "string" },
            ["replicas"] = new { type = "integer" },
            ["cpuRequest"] = new { type = "string" },
            ["cpuLimit"] = new { type = "string" },
            ["memoryRequest"] = new { type = "string" },
            ["memoryLimit"] = new { type = "string" },
            ["reason"] = new { type = "string" },
        }),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "action" }),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
    };

    private AnthropicClient? _client;

    public async Task<string> CompleteAsync(string systemPrompt, string userMessage, CancellationToken ct)
    {
        var key = Environment.GetEnvironmentVariable("LLM_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            logger.LogError("LLM_API_KEY is not set");
            throw new DependencyUnavailableException(Unavailable);
        }

        var parameters = new MessageCreateParams
        {
            Model = config["Llm:Model"] ?? "claude-opus-5-5",
            MaxTokens = 1024,
            System = systemPrompt,
            Messages = [new UserMessageParam { Content = userMessage }],
            OutputConfig = new OutputConfig
            {
                Effort = Effort.Low,
                Format = new JsonOutputFormat { Schema = Schema },
            },
        };

        Message response;
        try
        {
            _client ??= new AnthropicClient { ApiKey = key };
            response = await _client.Messages.Create(parameters, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "LLM call failed");
            throw new DependencyUnavailableException(Unavailable);
        }

        if (response.StopReason?.ToString()?.Contains("refusal", StringComparison.OrdinalIgnoreCase) == true)
            throw new DependencyUnavailableException("The LLM declined the request");

        var text = response.Content.Select(b => b.Value).OfType<TextBlock>().FirstOrDefault()?.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            logger.LogError("LLM returned no text content");
            throw new DependencyUnavailableException(Unavailable);
        }
        return text;
    }
}
