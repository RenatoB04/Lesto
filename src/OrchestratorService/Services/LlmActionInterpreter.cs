using OrchestratorService.Models;

namespace OrchestratorService.Services;

public sealed class LlmActionInterpreter(ILlmCompletion llm) : IActionInterpreter
{
    public const string SystemPrompt = """
        You translate an operator's instruction about a Kubernetes cluster into exactly one JSON object.
        Reply only with that JSON object: no prose, no markdown, no code fence.
        Instructions may arrive in Portuguese.

        Use one of these three shapes:
        {"action":"scale","target":"<component>","replicas":<integer>}
        {"action":"set_resources","target":"<component>","cpuRequest":"500m","cpuLimit":"500m","memoryRequest":"256Mi","memoryLimit":"512Mi"}  (include only the resource fields the user mentioned)
        {"action":"unsupported","reason":"<short reason>"}

        Rules:
        - The only allowed actions are "scale" and "set_resources".
        - "target" is the component the user named, lowercased (for example gateway, identity, order, postgres, orchestrator). Do not refuse an unknown component: a separate guardrail layer decides that.
        - CPU values use millicores (for example 500m). Memory values use Mi (for example 256Mi).
        - Never include a namespace or any field not listed above.
        - Anything else (delete, exec, create, change namespace, or unrelated requests) must return {"action":"unsupported","reason":"<short reason>"}.
        """;

    public async Task<ClusterAction> InterpretAsync(string instruction, CancellationToken ct)
    {
        var reply = await llm.CompleteAsync(SystemPrompt, instruction, ct);
        return ActionParser.Parse(reply);
    }
}
