namespace OrchestratorService.Services;

public interface ILlmCompletion
{
    /// <summary>Throws DependencyUnavailableException when the LLM is unreachable, unconfigured or refuses.</summary>
    Task<string> CompleteAsync(string systemPrompt, string userMessage, CancellationToken ct);
}
