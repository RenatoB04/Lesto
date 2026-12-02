using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services.Stubs;

// Substituído na Task 9
public sealed class StubActionInterpreter : IActionInterpreter
{
    public Task<ClusterAction> InterpretAsync(string instruction, CancellationToken ct)
        => throw new DependencyUnavailableException("not configured");
}
