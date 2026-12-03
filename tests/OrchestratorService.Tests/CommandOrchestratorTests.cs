using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchestratorService.Exceptions;
using OrchestratorService.Models;
using OrchestratorService.Services;

namespace OrchestratorService.Tests;

public class CommandOrchestratorTests
{
    private readonly Mock<IActionInterpreter> _interpreter = new();
    private readonly Mock<IGuardrails> _guardrails = new();
    private readonly Mock<IClusterClient> _cluster = new();

    private CommandOrchestrator Sut() =>
        new(_interpreter.Object, _guardrails.Object, _cluster.Object, NullLogger<CommandOrchestrator>.Instance);

    private void Interprets(ClusterAction a) =>
        _interpreter.Setup(i => i.InterpretAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(a);

    [Fact]
    public async Task Approved_Scale_CallsClusterOnce()
    {
        Interprets(new ClusterAction(ActionTypes.Scale, "order", 3));
        _guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Allow());
        _cluster.Setup(c => c.ScaleAsync("order", 3, It.IsAny<CancellationToken>())).ReturnsAsync("scaled");

        var o = await Sut().ExecuteAsync("scale order to 3", "u", CancellationToken.None);

        Assert.Equal(200, o.StatusCode);
        Assert.Equal("approved", o.Body.Decision);
        Assert.Equal("scaled", o.Body.Result);
        _cluster.Verify(c => c.ScaleAsync("order", 3, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Rejected_ByGuardrails_NeverCallsCluster()
    {
        Interprets(new ClusterAction(ActionTypes.Scale, "order", 99));
        _guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Deny("too many"));

        var o = await Sut().ExecuteAsync("scale order to 99", "u", CancellationToken.None);

        Assert.Equal(422, o.StatusCode);
        Assert.Equal("rejected", o.Body.Decision);
        Assert.Equal("too many", o.Body.Reason);
        _cluster.Verify(c => c.ScaleAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _cluster.Verify(c => c.SetResourcesAsync(It.IsAny<string>(), It.IsAny<ResourceSpec>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Unsupported_Returns400_NeverCallsGuardrailsOrCluster()
    {
        Interprets(new ClusterAction(ActionTypes.Unsupported, Reason: "cannot do that"));

        var o = await Sut().ExecuteAsync("delete everything", "u", CancellationToken.None);

        Assert.Equal(400, o.StatusCode);
        Assert.Equal("rejected", o.Body.Decision);
        Assert.Equal("cannot do that", o.Body.Reason);
        _guardrails.VerifyNoOtherCalls();
        _cluster.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InterpretationError_Returns400()
    {
        _interpreter.Setup(i => i.InterpretAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InterpretationException("bad output"));

        var o = await Sut().ExecuteAsync("???", "u", CancellationToken.None);

        Assert.Equal(400, o.StatusCode);
        Assert.Equal("bad output", o.Body.Reason);
        Assert.Null(o.Body.InterpretedAction);
    }

    [Fact]
    public async Task LlmUnavailable_Returns503()
    {
        _interpreter.Setup(i => i.InterpretAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DependencyUnavailableException("llm down"));

        var o = await Sut().ExecuteAsync("scale order to 3", "u", CancellationToken.None);

        Assert.Equal(503, o.StatusCode);
        Assert.Equal("rejected", o.Body.Decision);
        Assert.Equal("llm down", o.Body.Reason);
    }

    [Fact]
    public async Task ClusterUnavailable_Returns503()
    {
        Interprets(new ClusterAction(ActionTypes.Scale, "order", 3));
        _guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Allow());
        _cluster.Setup(c => c.ScaleAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DependencyUnavailableException("cluster down"));

        var o = await Sut().ExecuteAsync("scale order to 3", "u", CancellationToken.None);

        Assert.Equal(503, o.StatusCode);
        Assert.Equal("cluster down", o.Body.Reason);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public async Task UnexpectedClusterException_Returns500_AndLogsOnce()
    {
        var logger = new RecordingLogger<CommandOrchestrator>();
        Interprets(new ClusterAction(ActionTypes.Scale, "order", 3));
        _guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Allow());
        _cluster.Setup(c => c.ScaleAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var sut = new CommandOrchestrator(_interpreter.Object, _guardrails.Object, _cluster.Object, logger);

        var o = await sut.ExecuteAsync("scale order to 3", "u", CancellationToken.None);

        Assert.Equal(500, o.StatusCode);
        Assert.Equal("rejected", o.Body.Decision);
        Assert.Equal("Internal error", o.Body.Reason);
        Assert.Single(logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task RequestCancelled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        Interprets(new ClusterAction(ActionTypes.Scale, "order", 3));
        _guardrails.Setup(g => g.ValidateAsync(It.IsAny<ClusterAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GuardrailResult.Allow());
        _cluster.Setup(c => c.ScaleAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(() => { cts.Cancel(); throw new OperationCanceledException(cts.Token); });

        await Assert.ThrowsAsync<OperationCanceledException>(() => Sut().ExecuteAsync("x", "u", cts.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BlankInstruction_Returns400(string instruction)
    {
        var o = await Sut().ExecuteAsync(instruction, "u", CancellationToken.None);

        Assert.Equal(400, o.StatusCode);
        Assert.Equal("Instruction is required", o.Body.Reason);
        _interpreter.VerifyNoOtherCalls();
    }
}
