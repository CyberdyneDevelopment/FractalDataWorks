using Fdw.Results.Tests.Steps;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-9505: the code that says why is the downstream's own when the failure relays one in its details, otherwise the code of the failure's reason.
/// </summary>
public sealed class ReasonCodeTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheRelayedCodeLeadsAndTheReasonsCodeIsGivenWhenNoneIsRelayed()
    {
        Result failed = Failure.From(UnionParts.Message(70001));
        var relaying = failed.WithDetails(ResultDetails.Create(ResultDetailKeys.UpstreamCode, "ORDERS-30001"));

        failed.ReasonCode().ShouldBe("TEST-70001");
        failed.PassUp<int>().ReasonCode().ShouldBe("TEST-70001");
        relaying.ReasonCode().ShouldBe("ORDERS-30001");
        relaying.PassUp<int>().ReasonCode().ShouldBe("ORDERS-30001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessHasNoReasonToGive()
    {
        Should.Throw<InvalidOperationException>(() => Result.Succeeded().ReasonCode());
        Should.Throw<InvalidOperationException>(() => Result<int>.Succeeded(1).ReasonCode());
    }
}
