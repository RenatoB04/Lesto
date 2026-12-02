namespace OrchestratorService.Services;

public sealed class GuardrailOptions
{
    public static readonly string[] DefaultAllowedTargets = ["gateway", "identity", "order"];

    // Deliberately empty: .NET configuration binding APPENDS to a non-empty array initializer,
    // so a configured list would be merged with the defaults. Guardrails falls back to
    // DefaultAllowedTargets only when nothing is configured (see EffectiveAllowedTargets).
    public string[] AllowedTargets { get; set; } = [];

    public int MinReplicas { get; set; } = 1;
    public int MaxReplicas { get; set; } = 5;
    public string MaxCpuLimit { get; set; } = "1";
    public string MaxMemoryLimit { get; set; } = "512Mi";

    public string[] EffectiveAllowedTargets => AllowedTargets.Length > 0 ? AllowedTargets : DefaultAllowedTargets;

    /// <summary>Startup validation: ceilings parse as non-negative quantities and 1 &lt;= Min &lt;= Max.</summary>
    public static bool IsValid(GuardrailOptions o) =>
        Guardrails.TryParse(o.MaxCpuLimit) is not null
        && Guardrails.TryParse(o.MaxMemoryLimit) is not null
        && o.MinReplicas >= 1 && o.MinReplicas <= o.MaxReplicas;
}
