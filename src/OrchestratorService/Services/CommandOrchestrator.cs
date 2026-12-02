using OrchestratorService.DTOs;
using OrchestratorService.Exceptions;
using OrchestratorService.Models;

namespace OrchestratorService.Services;

public sealed record CommandOutcome(int StatusCode, CommandResponse Body);

public sealed class CommandOrchestrator(IActionInterpreter interpreter, IGuardrails guardrails,
    IClusterClient cluster, ILogger<CommandOrchestrator> logger)
{
    public async Task<CommandOutcome> ExecuteAsync(string instruction, string user, CancellationToken ct)
    {
        ClusterAction? action = null;
        var outcome = await RunAsync();

        logger.LogInformation(
            "Orchestrator user={User} instruction={Instruction} action={@Action} decision={Decision} result={Result}",
            user, instruction, action, outcome.Body.Decision, outcome.Body.Result ?? outcome.Body.Reason);
        return outcome;

        async Task<CommandOutcome> RunAsync()
        {
            if (string.IsNullOrWhiteSpace(instruction))
                return Rejected(400, null, "Instruction is required");

            try
            {
                action = await interpreter.InterpretAsync(instruction, ct);

                if (action.Action == ActionTypes.Unsupported)
                    return Rejected(400, action, action.Reason);

                var verdict = await guardrails.ValidateAsync(action, ct);
                if (!verdict.IsAllowed)
                    return Rejected(422, action, verdict.Reason);

                var result = action.Action switch
                {
                    ActionTypes.Scale => await cluster.ScaleAsync(action.Target!, action.Replicas!.Value, ct),
                    ActionTypes.SetResources => await cluster.SetResourcesAsync(action.Target!,
                        new ResourceSpec(action.CpuRequest, action.CpuLimit, action.MemoryRequest, action.MemoryLimit), ct),
                    _ => throw new InterpretationException($"Unknown action '{action.Action}'")
                };
                return new CommandOutcome(200, new CommandResponse(action, "approved", null, result));
            }
            catch (InterpretationException ex)
            {
                return Rejected(400, null, ex.Message);
            }
            catch (DependencyUnavailableException ex)
            {
                return Rejected(503, action, ex.Message);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
            {
                logger.LogError(ex, "Unexpected error executing orchestrator command");
                return Rejected(500, action, "Internal error");
            }
        }
    }

    private static CommandOutcome Rejected(int status, ClusterAction? action, string? reason)
        => new(status, new CommandResponse(action, "rejected", reason, null));
}
