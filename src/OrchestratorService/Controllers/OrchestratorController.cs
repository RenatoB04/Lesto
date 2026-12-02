using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchestratorService.DTOs;
using OrchestratorService.Services;

namespace OrchestratorService.Controllers;

[ApiController, Route("api/orchestrator"), Authorize(Roles = "Administrador")]
public class OrchestratorController(CommandOrchestrator orchestrator) : ControllerBase
{
    [HttpPost("commands")]
    public async Task<IActionResult> Post([FromBody] CommandRequest req, CancellationToken ct)
    {
        var user = User.FindFirstValue(ClaimTypes.Email)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "unknown";
        var outcome = await orchestrator.ExecuteAsync(req.Instruction, user, ct);
        return StatusCode(outcome.StatusCode, outcome.Body);
    }
}
