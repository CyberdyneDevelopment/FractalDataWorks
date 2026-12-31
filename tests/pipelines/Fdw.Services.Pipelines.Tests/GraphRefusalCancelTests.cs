using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Pipelines.Endpoints;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-7831: <see cref="GraphRefusal.From{TValue}"/> turns a check's failure into the 400 refusal that carries its reason. A cancel is not a refusal:
/// it passes up as the cancel, even when it carries a message.
/// </summary>
public sealed class GraphRefusalCancelTests
{
    [Fact]
    public void ACancelThatCarriesAMessagePassesUpAsTheCancel()
    {
        var refused = GraphRefusal.From<bool>(Cancelled.From(new GenericMessage("the read was stopped")), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

        refused.HasSucceeded(out _).ShouldBeFalse();
        refused.IsFailure.ShouldBeFalse();
        refused.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // Why a failure's refusal is checked too: the change is for a cancel only; a failure with a reason is still the graph's refusal.
    [Fact]
    public void AFailureThatCarriesAMessageIsStillTheGraphsRefusal()
    {
        var refused = GraphRefusal.From<bool>(Failure.From(new GenericMessage("the setting is not a number")), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

        refused.IsFailure.ShouldBeTrue();
        refused.ResultCode().ShouldBe(20003);
    }
}
