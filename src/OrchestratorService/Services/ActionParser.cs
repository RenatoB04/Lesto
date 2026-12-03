using System.Text.Json;
using System.Text.Json.Serialization;
using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services;

public static class ActionParser
{
    private const string Failure = "The instruction could not be mapped to a supported action";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static ClusterAction Parse(string llmText)
    {
        var json = StripFence((llmText ?? "").Trim());
        ClusterAction? action;
        try
        {
            action = JsonSerializer.Deserialize<ClusterAction>(json, Options);
        }
        catch (JsonException)
        {
            throw new InterpretationException(Failure);
        }

        if (action is null || string.IsNullOrWhiteSpace(action.Action))
            throw new InterpretationException(Failure);

        var target = action.Target?.Trim().ToLowerInvariant();
        switch (action.Action)
        {
            case ActionTypes.Scale:
                if (string.IsNullOrEmpty(target) || action.Replicas is null) throw new InterpretationException(Failure);
                break;
            case ActionTypes.SetResources:
                if (string.IsNullOrEmpty(target)) throw new InterpretationException(Failure);
                break;
            case ActionTypes.Unsupported:
                if (string.IsNullOrWhiteSpace(action.Reason)) throw new InterpretationException(Failure);
                break;
            default:
                throw new InterpretationException(Failure);
        }

        return action with { Target = string.IsNullOrEmpty(target) ? null : target };
    }

    private static string StripFence(string text)
    {
        if (!text.StartsWith("```") || !text.EndsWith("```") || text.Length < 6) return text;
        var inner = text[3..^3];
        if (inner.StartsWith("json", StringComparison.OrdinalIgnoreCase)) inner = inner[4..];
        return inner.Trim();
    }
}
