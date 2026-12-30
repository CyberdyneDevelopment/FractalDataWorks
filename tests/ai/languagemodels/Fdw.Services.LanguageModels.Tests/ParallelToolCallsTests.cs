using Fdw.Services.LanguageModels.Abstractions;

namespace Fdw.Services.LanguageModels.Tests;

/// <summary>
/// A request states whether the model may ask for several tool calls in one reply, and the switch reaches the model with the request, so the provider's adapter
/// can write the provider's own switch for calls at once.
/// </summary>
public sealed class ParallelToolCallsTests
{
    private static readonly string[] Efforts = ["Medium"];

    private static LanguageModelRequest Request(bool parallelToolCalls)
        => new(
            [new LanguageModelMessage(MessageRoles.ByName("User"), [new TextPart("What is the weather in Austin?")])],
            [LanguageModelToolDefinition.RunByHost("lookup_weather", "Finds the weather of a city", "{\"type\":\"object\"}")],
            ReasoningEfforts.ByName("Medium"),
            TestRequests.OutputLimit,
            null,
            parallelToolCalls);

    [Fact]
    public void ARequestThatTurnsOffSeveralCallsAtOnceSaysSo()
    {
        Request(parallelToolCalls: false).ParallelToolCalls.ShouldBeFalse();
        Request(parallelToolCalls: true).ParallelToolCalls.ShouldBeTrue();
    }

    [Fact]
    public void ARequestMadeWithoutTheSwitchAllowsSeveralCallsAtOnceAsAProviderDoesWhenToldNothing()
    {
        TestRequests.Text("Medium").ParallelToolCalls.ShouldBeTrue();
    }

    [Fact]
    public async Task TheSwitchReachesTheModelWithTheRequest()
    {
        var configuration = StubLanguageModelConfiguration.Carrying(["Chat"], Efforts);
        var model = StubLanguageModel.Replying(configuration, TestRequests.Plain);

        var result = await model.Reply(Request(parallelToolCalls: false), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var sent = model.LastRequest.ShouldNotBeNull();
        sent.ParallelToolCalls.ShouldBeFalse();
        sent.Tools.ShouldHaveSingleItem().Name.ShouldBe("lookup_weather");
    }

    [Fact]
    public async Task TheSwitchReachesTheModelWhenTheReplyIsStreamed()
    {
        var configuration = StubLanguageModelConfiguration.Carrying(["Chat"], Efforts);
        var model = StubLanguageModel.Streaming(configuration, []);

        await foreach (var _ in model.Stream(Request(parallelToolCalls: false), TestContext.Current.CancellationToken))
        {
        }

        model.LastRequest.ShouldNotBeNull().ParallelToolCalls.ShouldBeFalse();
    }
}
