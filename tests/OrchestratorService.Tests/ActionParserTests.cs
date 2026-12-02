using OrchestratorService.Exceptions;
using OrchestratorService.Services;

namespace OrchestratorService.Tests;

public class ActionParserTests
{
    [Fact]
    public void Parse_ValidScale_ReturnsAction()
    {
        var a = ActionParser.Parse("""{"action":"scale","target":"Order","replicas":4}""");
        Assert.Equal("scale", a.Action);
        Assert.Equal("order", a.Target);
        Assert.Equal(4, a.Replicas);
    }

    [Fact]
    public void Parse_ValidSetResources_ReturnsAction()
    {
        var a = ActionParser.Parse("""{"action":"set_resources","target":"identity","cpuLimit":"500m"}""");
        Assert.Equal("set_resources", a.Action);
        Assert.Equal("identity", a.Target);
        Assert.Equal("500m", a.CpuLimit);
    }

    [Fact]
    public void Parse_Unsupported_ReturnsReason()
    {
        var a = ActionParser.Parse("""{"action":"unsupported","reason":"not a cluster operation"}""");
        Assert.Equal("unsupported", a.Action);
        Assert.Equal("not a cluster operation", a.Reason);
    }

    [Theory]
    [InlineData("```json\n{\"action\":\"scale\",\"target\":\"order\",\"replicas\":2}\n```")]
    [InlineData("```\n{\"action\":\"scale\",\"target\":\"order\",\"replicas\":2}\n```")]
    public void Parse_MarkdownFence_IsStripped(string text)
    {
        var a = ActionParser.Parse(text);
        Assert.Equal(2, a.Replicas);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"target":"order","replicas":2}""")]
    [InlineData("""{"action":"delete","target":"order"}""")]
    [InlineData("""{"action":"scale","target":"order"}""")]
    [InlineData("""{"action":"scale","target":"order","replicas":2,"namespace":"kube-system"}""")]
    [InlineData("""Sure! {"action":"scale","target":"order","replicas":2}""")]
    public void Parse_Invalid_Throws(string text)
    {
        var ex = Assert.Throws<InterpretationException>(() => ActionParser.Parse(text));
        Assert.Equal("The instruction could not be mapped to a supported action", ex.Message);
    }

    [Fact] public void Parse_InvalidJson_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("{"));
    [Fact] public void Parse_MissingAction_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("{}"));
    [Fact] public void Parse_UnknownAction_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("""{"action":"delete"}"""));
    [Fact] public void Parse_ScaleWithoutReplicas_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("""{"action":"scale","target":"order"}"""));
    [Fact] public void Parse_ExtraNamespaceField_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("""{"action":"scale","target":"order","replicas":1,"namespace":"x"}"""));
    [Fact] public void Parse_TextAroundJson_Throws() => Assert.Throws<InterpretationException>(() => ActionParser.Parse("""Sure! {"action":"unsupported","reason":"x"}"""));
}
