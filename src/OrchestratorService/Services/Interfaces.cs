using OrchestratorService.Models;

namespace OrchestratorService.Services;

public interface IActionInterpreter { Task<ClusterAction> InterpretAsync(string instruction, CancellationToken ct); }

public interface IGuardrails { Task<GuardrailResult> ValidateAsync(ClusterAction action, CancellationToken ct); }

public interface IClusterClient
{
    Task<bool> ExistsAsync(string target, CancellationToken ct);
    Task<ResourceSpec?> GetResourcesAsync(string target, CancellationToken ct); // null = deployment not found
    Task<string> ScaleAsync(string target, int replicas, CancellationToken ct);
    Task<string> SetResourcesAsync(string target, ResourceSpec changes, CancellationToken ct);
}
