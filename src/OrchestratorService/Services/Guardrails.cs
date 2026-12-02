using k8s.Models;
using Microsoft.Extensions.Options;
using OrchestratorService.Models;

namespace OrchestratorService.Services;

/// <summary>
/// Validates a ClusterAction before it touches the cluster. One small method per rule.
/// Order: 1, 2, 9 (existence, needs the cluster), then 3-8; the first Deny wins.
/// The namespace is never an input: ClusterAction has no namespace field, ActionParser rejects one,
/// and the cluster client only operates in the application namespace.
/// </summary>
public sealed class Guardrails(IOptions<GuardrailOptions> options, IClusterClient cluster) : IGuardrails
{
    private readonly GuardrailOptions _opt = options.Value;

    public async Task<GuardrailResult> ValidateAsync(ClusterAction action, CancellationToken ct)
    {
        // Rules 1-2 are pure: a disallowed action/target never reaches the cluster.
        var denied = ActionIsAllowed(action) ?? TargetIsAllowed(action);
        if (denied is not null) return denied;

        // Rule 9 (needs the cluster); for set_resources it also yields the current spec used by rules 7-8.
        var target = action.Target!;
        ResourceSpec? current = null;
        if (action.Action == ActionTypes.Scale)
        {
            denied = await TargetExistsForScale(target, ct);
        }
        else
        {
            current = await cluster.GetResourcesAsync(target, ct);
            denied = TargetExists(target, current is not null);
        }
        if (denied is not null) return denied;

        if (action.Action == ActionTypes.Scale)
            return ReplicasAtLeastMin(action) ?? ReplicasAtMostMax(action) ?? GuardrailResult.Allow();

        return AtLeastOneResourceValue(action)
            ?? QuantitiesAreValid(action)
            ?? RequestNotAboveLimit(target, Effective(action, current))
            ?? LimitsWithinCeiling(target, Effective(action, current))
            ?? GuardrailResult.Allow();
    }

    // Rule 1 (hard-coded, not configurable)
    private static GuardrailResult? ActionIsAllowed(ClusterAction a) =>
        a.Action is ActionTypes.Scale or ActionTypes.SetResources
            ? null : GuardrailResult.Deny($"Action '{a.Action}' is not allowed");

    // Rule 2
    private GuardrailResult? TargetIsAllowed(ClusterAction a) =>
        a.Target is not null && _opt.EffectiveAllowedTargets.Contains(a.Target)
            ? null : GuardrailResult.Deny($"Target '{a.Target}' is not allowed");

    // Rule 9
    private async Task<GuardrailResult?> TargetExistsForScale(string target, CancellationToken ct) =>
        TargetExists(target, await cluster.ExistsAsync(target, ct));

    private static GuardrailResult? TargetExists(string target, bool exists) =>
        exists ? null : GuardrailResult.Deny($"Deployment '{target}' was not found");

    // Rule 3
    private GuardrailResult? ReplicasAtLeastMin(ClusterAction a) =>
        a.Replicas >= _opt.MinReplicas ? null : GuardrailResult.Deny($"Minimum {_opt.MinReplicas} replica(s) allowed");

    // Rule 4
    private GuardrailResult? ReplicasAtMostMax(ClusterAction a) =>
        a.Replicas <= _opt.MaxReplicas ? null : GuardrailResult.Deny($"Maximum {_opt.MaxReplicas} replicas allowed");

    // Rule 5
    private static GuardrailResult? AtLeastOneResourceValue(ClusterAction a) =>
        a.CpuRequest is null && a.CpuLimit is null && a.MemoryRequest is null && a.MemoryLimit is null
            ? GuardrailResult.Deny("set_resources requires at least one value") : null;

    // Rule 6
    private static GuardrailResult? QuantitiesAreValid(ClusterAction a)
    {
        foreach (var (field, value) in new[]
                 { ("cpuRequest", a.CpuRequest), ("cpuLimit", a.CpuLimit),
                   ("memoryRequest", a.MemoryRequest), ("memoryLimit", a.MemoryLimit) })
        {
            if (value is not null && TryParse(value) is null)
                return GuardrailResult.Deny($"Invalid quantity '{value}' for {field}");
        }
        return null;
    }

    // Rule 7: effective spec = given fields override current ones; compare only when both sides exist.
    // Given values were validated by rule 6, so an unparseable value here came from the cluster: fail closed.
    private static GuardrailResult? RequestNotAboveLimit(string target, ResourceSpec e)
    {
        if (Unreadable(e.CpuRequest, e.CpuLimit) || Unreadable(e.MemoryRequest, e.MemoryLimit))
            return CurrentUnreadable(target);
        return Exceeds(e.CpuRequest, e.CpuLimit) ? GuardrailResult.Deny("cpuRequest must be less than or equal to cpuLimit")
            : Exceeds(e.MemoryRequest, e.MemoryLimit) ? GuardrailResult.Deny("memoryRequest must be less than or equal to memoryLimit")
            : null;
    }

    // Rule 8: fails closed when the configured ceiling (or a current limit from the cluster) cannot be parsed.
    private GuardrailResult? LimitsWithinCeiling(string target, ResourceSpec e)
    {
        if (TryParse(_opt.MaxCpuLimit) is null || TryParse(_opt.MaxMemoryLimit) is null)
            return GuardrailResult.Deny("Guardrail configuration is invalid");
        if (Unreadable(e.CpuLimit, _opt.MaxCpuLimit) || Unreadable(e.MemoryLimit, _opt.MaxMemoryLimit))
            return CurrentUnreadable(target);
        return Exceeds(e.CpuLimit, _opt.MaxCpuLimit) ? GuardrailResult.Deny($"cpuLimit exceeds the maximum of {_opt.MaxCpuLimit}")
            : Exceeds(e.MemoryLimit, _opt.MaxMemoryLimit) ? GuardrailResult.Deny($"memoryLimit exceeds the maximum of {_opt.MaxMemoryLimit}")
            : null;
    }

    private static GuardrailResult CurrentUnreadable(string target) =>
        GuardrailResult.Deny($"Current resources of '{target}' could not be read");

    // True when both sides exist but at least one cannot be parsed.
    private static bool Unreadable(string? a, string? b) =>
        a is not null && b is not null && (TryParse(a) is null || TryParse(b) is null);

    private static ResourceSpec Effective(ClusterAction a, ResourceSpec? cur) => new(
        a.CpuRequest ?? cur?.CpuRequest, a.CpuLimit ?? cur?.CpuLimit,
        a.MemoryRequest ?? cur?.MemoryRequest, a.MemoryLimit ?? cur?.MemoryLimit);

    private static bool Exceeds(string? smaller, string? larger) =>
        smaller is not null && larger is not null
        && TryParse(smaller) is { } s && TryParse(larger) is { } l && s > l;

    /// <summary>
    /// Parses with k8s ResourceQuantity (no regex of our own). Returns null when invalid:
    /// the constructor throws on malformed text, and we additionally reject negative values
    /// and strings whose canonical form is empty.
    /// </summary>
    internal static decimal? TryParse(string value)
    {
        try
        {
            var q = new ResourceQuantity(value);
            if (string.IsNullOrWhiteSpace(q.ToString())) return null;
            var d = q.ToDecimal();
            return d < 0 ? null : d;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
