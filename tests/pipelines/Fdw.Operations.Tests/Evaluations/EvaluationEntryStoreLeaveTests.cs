using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// Leaving an entry of a rule that fires on entry: no open entry is finished work, and a read that failed is a failure (FDW-8859).
/// </summary>
public sealed class EvaluationEntryStoreLeaveTests
{
    private static readonly EvaluationEntryKey Key = new(
        Guid.CreateVersion7(), Guid.CreateVersion7(), "late-run", 1, "PipelineRun", Guid.CreateVersion7(), string.Empty);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task LeavingAnEntryThatIsNotOpenSucceedsAndWritesNothing() =>
        (await Store(Result<IEnumerable<EvaluationEntryRow>>.Succeeded([])).Leave(Key, DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken))
            .IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnEntryThatCannotBeReadIsNotLeft() =>
        (await Store(Failure.From(MissingValue.Message("IEnumerable"))).Leave(Key, DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken))
            .IsFailure.ShouldBeTrue();

    // Strict, so a write that the test did not expect throws.
    private static EvaluationEntryStore Store(Result<IEnumerable<EvaluationEntryRow>> read)
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationEntryRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(read);
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(g => g.ByName(It.IsAny<string>())).Returns(gateway.Object);
        return new EvaluationEntryStore(gateways.Object, "OpsDb");
    }
}
