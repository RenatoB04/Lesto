namespace OrchestratorService.Models;

public sealed record ClusterAction(string Action, string? Target = null, int? Replicas = null,
    string? CpuRequest = null, string? CpuLimit = null,
    string? MemoryRequest = null, string? MemoryLimit = null, string? Reason = null);

public static class ActionTypes
{
    public const string Scale = "scale", SetResources = "set_resources", Unsupported = "unsupported";
}

public sealed record ResourceSpec(string? CpuRequest, string? CpuLimit, string? MemoryRequest, string? MemoryLimit);

public sealed record GuardrailResult(bool IsAllowed, string Reason)
{
    public static GuardrailResult Allow() => new(true, "");
    public static GuardrailResult Deny(string reason) => new(false, reason);
}
