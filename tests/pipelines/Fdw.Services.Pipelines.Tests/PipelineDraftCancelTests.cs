using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-7144: a cancelled read of a graph draft's name passes up as the cancel, never as a free name that lets the create go ahead.
/// </summary>
public sealed class PipelineDraftCancelTests
{
    [Fact]
    public async Task ACancelledReadOfTheNamePassesUpAsCancelledNotAsAFreeName()
    {
        var provider = new Mock<IPipelineConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("nightly-load", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IPipelineImplementationConfiguration>());

        var taken = await PipelineDraft.NameTaken(provider.Object, "nightly-load", TestContext.Current.CancellationToken);

        taken.HasSucceeded(out _).ShouldBeFalse();
        taken.IsFailure.ShouldBeFalse();
        taken.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // Why a failed read is passed up: FDW-7144's later fix (a01ba27a34) reads a store that is down as a failure, never as a free name; this test
    // still held the earlier answer when the 1.8.0 work came into the 2.0 line (internal no longer has it).
    [Fact]
    public async Task AFailedReadOfTheNameIsPassedUp()
    {
        var provider = new Mock<IPipelineConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("nightly-load", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("no row")));

        var taken = await PipelineDraft.NameTaken(provider.Object, "nightly-load", TestContext.Current.CancellationToken);

        taken.IsFailure.ShouldBeTrue();
        taken.CurrentMessage.ShouldBe("no row");
    }
}
