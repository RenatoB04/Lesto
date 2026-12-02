using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services.Stubs;

// Substituído na Task 10
public sealed class StubGuardrails : IGuardrails
{
    public Task<GuardrailResult> ValidateAsync(ClusterAction action, CancellationToken ct)
        => throw new DependencyUnavailableException("not configured");
}
