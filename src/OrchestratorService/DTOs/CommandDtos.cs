using OrchestratorService.Models;

namespace OrchestratorService.DTOs;

public sealed class CommandRequest { public string Instruction { get; set; } = ""; }

// Decision is "approved" or "rejected"
public sealed record CommandResponse(ClusterAction? InterpretedAction, string Decision, string? Reason, string? Result);
