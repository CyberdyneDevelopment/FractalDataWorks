using Fdw.Services.LanguageModels.Abstractions;

namespace Fdw.Services.LanguageModels.Tests;

/// <summary>The tokens of a call: the cached and the reasoning tokens are stated only by a provider that reports them.</summary>
public sealed class LanguageModelUsageTests
{
    [Fact]
    public void AUsageOfAProviderThatReportsNoCachedOrReasoningTokensStatesNeither()
    {
        var usage = new LanguageModelUsage(300, 30);

        usage.InputTokens.ShouldBe(300);
        usage.OutputTokens.ShouldBe(30);
        usage.CachedInputTokens.ShouldBeNull();
        usage.ReasoningTokens.ShouldBeNull();
    }

    [Fact]
    public void AUsageCarriesTheCachedAndTheReasoningTokensAsPartsOfTheInputAndTheOutput()
    {
        var usage = new LanguageModelUsage(300, 30) { CachedInputTokens = 200, ReasoningTokens = 12 };

        usage.InputTokens.ShouldBe(300);
        usage.OutputTokens.ShouldBe(30);
        usage.CachedInputTokens.ShouldBe(200);
        usage.ReasoningTokens.ShouldBe(12);
    }
}
