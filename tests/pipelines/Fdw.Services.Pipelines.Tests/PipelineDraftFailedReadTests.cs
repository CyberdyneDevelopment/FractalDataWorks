using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-7144: the name check of a graph draft (create and validate) passes a failed read up with its own failure, so a create does not go ahead on a
/// store that could not be read. A name nothing holds is free; a name a pipeline holds is taken.
/// </summary>
public sealed class PipelineDraftFailedReadTests
{
    private static IPipelineConfigurationProvider Reading(Result<IPipelineImplementationConfiguration> answer)
    {
        var provider = new Mock<IPipelineConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("Consolidate", ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return provider.Object;
    }

    [Fact]
    public async Task AFailedReadIsPassedUpAndTheNameIsNotReadAsFree()
    {
        var taken = await PipelineDraft.NameTaken(
            Reading(Failure.From(new GenericMessage("the store is down"))), "Consolidate", TestContext.Current.CancellationToken);

        taken.IsFailure.ShouldBeTrue();
        taken.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ANameNothingHoldsIsFree()
    {
        var taken = await PipelineDraft.NameTaken(Reading(Result<IPipelineImplementationConfiguration>.NoValue()), "Consolidate", TestContext.Current.CancellationToken);

        taken.HasSucceeded(out var takenValue).ShouldBeTrue();
        takenValue.ShouldBeFalse();
    }

    [Fact]
    public async Task ANameAPipelineHoldsIsTaken()
    {
        var taken = await PipelineDraft.NameTaken(
            Reading(Result<IPipelineImplementationConfiguration>.Succeeded(new Mock<IPipelineImplementationConfiguration>().Object)), "Consolidate", TestContext.Current.CancellationToken);

        taken.HasSucceeded(out var takenValue).ShouldBeTrue();
        takenValue.ShouldBeTrue();
    }
}
