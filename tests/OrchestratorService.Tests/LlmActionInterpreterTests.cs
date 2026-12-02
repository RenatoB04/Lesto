using Moq;
using OrchestratorService.Services;

namespace OrchestratorService.Tests;

public class LlmActionInterpreterTests
{
    private static (LlmActionInterpreter, Mock<ILlmCompletion>) Create(string reply)
    {
        var llm = new Mock<ILlmCompletion>();
        llm.Setup(l => l.CompleteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
           .ReturnsAsync(reply);
        return (new LlmActionInterpreter(llm.Object), llm);
    }

    [Fact]
    public async Task Interpret_Scale()
    {
        var (sut, _) = Create("""{"action":"scale","target":"order","replicas":4}""");
        var a = await sut.InterpretAsync("Escala o Order para 4 réplicas", default);
        Assert.Equal(("scale", "order", 4), (a.Action, a.Target, a.Replicas));
    }

    [Fact]
    public async Task Interpret_SetResources()
    {
        var (sut, _) = Create("""{"action":"set_resources","target":"identity","cpuLimit":"500m"}""");
        var a = await sut.InterpretAsync("Limita o CPU do Identity a 500m", default);
        Assert.Equal("set_resources", a.Action);
        Assert.Equal("identity", a.Target);
        Assert.Equal("500m", a.CpuLimit);
    }

    [Fact]
    public async Task Interpret_Unsupported()
    {
        var (sut, _) = Create("""{"action":"unsupported","reason":"not a cluster operation"}""");
        var a = await sut.InterpretAsync("Faz-me um café", default);
        Assert.Equal("unsupported", a.Action);
    }

    [Fact]
    public async Task Interpret_PassesSystemPrompt()
    {
        var (sut, llm) = Create("""{"action":"unsupported","reason":"x"}""");
        await sut.InterpretAsync("hello", default);
        llm.Verify(l => l.CompleteAsync(LlmActionInterpreter.SystemPrompt, "hello", It.IsAny<CancellationToken>()), Times.Once);
    }
}
