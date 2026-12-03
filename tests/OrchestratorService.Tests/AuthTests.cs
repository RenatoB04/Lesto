using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchestratorService.Models;
using OrchestratorService.Services;

namespace OrchestratorService.Tests;

public class OrchestratorFactory : WebApplicationFactory<Program>
{
    public OrchestratorFactory()
    {
        // Tem de ser definido antes de o host arrancar (DotNetEnv usa NoClobber)
        Environment.SetEnvironmentVariable("JWT_SECRET", TestJwt.Secret);
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        var interpreter = new Mock<IActionInterpreter>();
        interpreter.Setup(i => i.InterpretAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClusterAction(ActionTypes.Scale, "order", 3));
        var guardrails = new Mock<IGuardrails>();
        guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Allow());
        var cluster = new Mock<IClusterClient>();
        cluster.Setup(c => c.ScaleAsync("order", 3, It.IsAny<CancellationToken>())).ReturnsAsync("scaled");

        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton(interpreter.Object);
            s.AddSingleton(guardrails.Object);
            s.AddSingleton(cluster.Object);
        });
    }
}

public class AuthTests : IClassFixture<OrchestratorFactory>
{
    private readonly OrchestratorFactory _factory;
    public AuthTests(OrchestratorFactory factory) => _factory = factory;

    private static readonly object Body = new { instruction = "scale order to 3" };

    [Fact]
    public async Task Post_WithoutToken_Returns401()
    {
        var res = await _factory.CreateClient().PostAsJsonAsync("/api/orchestrator/commands", Body);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Post_WithClienteToken_Returns403()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Create("Cliente"));
        var res = await client.PostAsJsonAsync("/api/orchestrator/commands", Body);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Post_WithAdministradorToken_ReachesOrchestrator()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Create("Administrador"));
        var res = await client.PostAsJsonAsync("/api/orchestrator/commands", Body);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("approved", json.GetProperty("decision").GetString());
    }
}
