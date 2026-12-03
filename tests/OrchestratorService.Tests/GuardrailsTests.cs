using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using OrchestratorService.Models;
using OrchestratorService.Services;

namespace OrchestratorService.Tests;

public class GuardrailsTests
{
    private static readonly ResourceSpec Current = new("100m", "300m", "128Mi", "256Mi");

    private static (Guardrails Sut, Mock<IClusterClient> Cluster) Build(GuardrailOptions? options = null)
    {
        var cluster = new Mock<IClusterClient>();
        cluster.Setup(c => c.ExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        cluster.Setup(c => c.GetResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Current);
        return (new Guardrails(Options.Create(options ?? new GuardrailOptions()), cluster.Object), cluster);
    }

    private static ClusterAction Scale(int replicas, string target = "order") =>
        new(ActionTypes.Scale, target, Replicas: replicas);

    private static async Task AssertDenied(GuardrailResult r, string reason)
    {
        await Task.CompletedTask;
        Assert.False(r.IsAllowed);
        Assert.Equal(reason, r.Reason);
    }

    [Fact]
    public async Task Scale_Order3_Allowed()
    {
        var (sut, _) = Build();
        Assert.True((await sut.ValidateAsync(Scale(3), default)).IsAllowed);
    }

    [Fact]
    public async Task Action_Delete_Denied()
    {
        var (sut, cluster) = Build();
        await AssertDenied(await sut.ValidateAsync(new ClusterAction("delete", "order"), default), "Action 'delete' is not allowed");
        cluster.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Target_Postgres_Denied()
    {
        var (sut, cluster) = Build();
        await AssertDenied(await sut.ValidateAsync(Scale(2, "postgres"), default), "Target 'postgres' is not allowed");
        cluster.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Replicas_0_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(await sut.ValidateAsync(Scale(0), default), "Minimum 1 replica(s) allowed");
    }

    [Fact]
    public async Task Replicas_6_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(await sut.ValidateAsync(Scale(6), default), "Maximum 5 replicas allowed");
    }

    [Fact]
    public async Task Replicas_5_Allowed()
    {
        var (sut, _) = Build();
        Assert.True((await sut.ValidateAsync(Scale(5), default)).IsAllowed);
    }

    [Fact]
    public async Task SetResources_Empty_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order"), default),
            "set_resources requires at least one value");
    }

    [Fact]
    public async Task SetResources_BadQuantity_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "5 cores"), default),
            "Invalid quantity '5 cores' for cpuLimit");
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1x")]
    [InlineData("-1")]
    public async Task SetResources_OtherBadQuantities_Denied(string bad)
    {
        var (sut, _) = Build();
        var r = await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", MemoryRequest: bad), default);
        Assert.False(r.IsAllowed);
        Assert.Contains("Invalid quantity", r.Reason);
    }

    [Fact]
    public async Task SetResources_LimitBelowCurrentRequest_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "50m"), default),
            "cpuRequest must be less than or equal to cpuLimit");
    }

    [Fact]
    public async Task SetResources_MemoryRequestAboveLimit_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", MemoryRequest: "300Mi"), default),
            "memoryRequest must be less than or equal to memoryLimit");
    }

    [Fact]
    public async Task SetResources_LimitAboveCeiling_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "2"), default),
            "cpuLimit exceeds the maximum of 1");
    }

    [Fact]
    public async Task SetResources_MemoryAboveCeiling_Denied()
    {
        var (sut, _) = Build();
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", MemoryLimit: "1Gi"), default),
            "memoryLimit exceeds the maximum of 512Mi");
    }

    [Fact]
    public async Task SetResources_Valid_Allowed()
    {
        var (sut, _) = Build();
        Assert.True((await sut.ValidateAsync(
            new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "500m"), default)).IsAllowed);
    }

    [Fact]
    public async Task Target_NotInCluster_Denied()
    {
        var (sut, cluster) = Build();
        cluster.Setup(c => c.ExistsAsync("order", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await AssertDenied(await sut.ValidateAsync(Scale(2), default), "Deployment 'order' was not found");
    }

    [Fact]
    public async Task SetResources_TargetNotInCluster_Denied()
    {
        var (sut, cluster) = Build();
        cluster.Setup(c => c.GetResourcesAsync("order", It.IsAny<CancellationToken>())).ReturnsAsync((ResourceSpec?)null);
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "500m"), default),
            "Deployment 'order' was not found");
    }

    [Fact]
    public async Task Ceiling_ReadFromOptions()
    {
        var (sut, _) = Build(new GuardrailOptions { MaxReplicas = 3 });
        await AssertDenied(await sut.ValidateAsync(Scale(4), default), "Maximum 3 replicas allowed");
    }

    [Fact]
    public async Task AllowedTargets_ReadFromOptions()
    {
        var (sut, _) = Build(new GuardrailOptions { AllowedTargets = ["order"] });
        await AssertDenied(await sut.ValidateAsync(Scale(2, "identity"), default), "Target 'identity' is not allowed");
        Assert.True((await sut.ValidateAsync(Scale(2, "order"), default)).IsAllowed);
    }

    [Fact]
    public async Task Options_BoundFromConfiguration_ReplaceTargetsInsteadOfAppending()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Guardrails:AllowedTargets:0"] = "order" })
            .Build();
        var opts = config.GetSection("Guardrails").Get<GuardrailOptions>()!;
        Assert.Equal(["order"], opts.EffectiveAllowedTargets);
        var sut = new Guardrails(Options.Create(opts), new Mock<IClusterClient>().Object);
        await AssertDenied(await sut.ValidateAsync(Scale(2, "identity"), default), "Target 'identity' is not allowed");
    }

    [Fact]
    public async Task Ceiling_Unparseable_DeniedFailClosed()
    {
        var (sut, _) = Build(new GuardrailOptions { MaxCpuLimit = "1 core" });
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "500m"), default),
            "Guardrail configuration is invalid");
    }

    [Fact]
    public async Task CurrentRequest_Unparseable_Denied()
    {
        var (sut, cluster) = Build();
        cluster.Setup(c => c.GetResourcesAsync("order", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResourceSpec("garbage", "300m", "128Mi", "256Mi"));
        await AssertDenied(
            await sut.ValidateAsync(new ClusterAction(ActionTypes.SetResources, "order", CpuLimit: "500m"), default),
            "Current resources of 'order' could not be read");
    }

    [Theory]
    [InlineData("1 core", "512Mi", 1, 5, false)]
    [InlineData("1", "", 1, 5, false)]
    [InlineData("1", "512Mi", 0, 5, false)]
    [InlineData("1", "512Mi", 6, 5, false)]
    [InlineData("1", "512Mi", 1, 5, true)]
    public void Options_Validation(string cpu, string mem, int min, int max, bool valid)
    {
        var o = new GuardrailOptions { MaxCpuLimit = cpu, MaxMemoryLimit = mem, MinReplicas = min, MaxReplicas = max };
        Assert.Equal(valid, GuardrailOptions.IsValid(o));
    }

    [Fact]
    public void Options_InvalidConfiguration_ThrowsOnResolve()
    {
        var services = new ServiceCollection();
        services.AddOptions<GuardrailOptions>()
            .Configure(o => o.MaxCpuLimit = "1 core")
            .Validate(GuardrailOptions.IsValid, "invalid");
        using var sp = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<GuardrailOptions>>().Value);
    }
}
