using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services.Stubs;

// Substituído na Task 11
public sealed class StubClusterClient : IClusterClient
{
    public Task<bool> ExistsAsync(string target, CancellationToken ct) => throw new DependencyUnavailableException("not configured");
    public Task<ResourceSpec?> GetResourcesAsync(string target, CancellationToken ct) => throw new DependencyUnavailableException("not configured");
    public Task<string> ScaleAsync(string target, int replicas, CancellationToken ct) => throw new DependencyUnavailableException("not configured");
    public Task<string> SetResourcesAsync(string target, ResourceSpec changes, CancellationToken ct) => throw new DependencyUnavailableException("not configured");
}
