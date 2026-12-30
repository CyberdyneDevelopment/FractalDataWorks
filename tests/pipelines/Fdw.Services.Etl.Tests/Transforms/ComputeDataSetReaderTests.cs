using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Tests.Pipelines;
using Fdw.Services.Etl.Transforms;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Transforms;

/// <summary>
/// Tests for the Compute stage's data set read (FDW-4911): it reads through the gateway's stable read of the data set, with no page size
/// of its own, and a refusal names the stage, the data set and why.
/// </summary>
public sealed class ComputeDataSetReaderTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task EveryRowOfTheDataSetIsReadThroughOneStableReadAndReleased()
    {
        var events = new List<string>();
        IDataCommand? asked = null;
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataSetTarget target, CancellationToken _) =>
            {
                asked = command;
                target.DataSet.ShouldBe("Devices");
                return Task.FromResult<Result<IRecordSource<DataRecord>>>(
                    Result<IRecordSource<DataRecord>>.Succeeded(new CountingRecordSource([.. PagedSourceGateway.Rows(2500)], events)));
            });

        var read = await ComputeDataSetReader.ReadAll(gateway.Object, "compute", "devices", "Devices", NullLogger<ComputeTransformType>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.Count.ShouldBe(2500);
        readValue[2499]["Id"].ShouldBe(2499);
        asked.ShouldBeAssignableTo<IQueryCommand>().ShouldNotBeNull().Paging.ShouldBeNull();
        events.ShouldBe(["closed after 2500"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADataSetTheGatewayRefusesIsUnreadableNamingTheStageTheDataSetAndTheReason()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("declares no key")));

        var read = await ComputeDataSetReader.ReadAll(gateway.Object, "compute", "devices", "Devices", NullLogger<ComputeTransformType>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        var message = read.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("compute");
        message.ShouldContain("Devices");
        message.ShouldContain("declares no key");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnOpenThatSucceedsWithNoSourceIsUnreadable()
    {
        // FDW-7926: Unreadable passes up a cancel whole; an open that succeeded with no source is still the stage's refusal, never a success.
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IRecordSource<DataRecord>>.NoValue());

        var read = await ComputeDataSetReader.ReadAll(gateway.Object, "compute", "devices", "Devices", NullLogger<ComputeTransformType>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("Devices");
    }
}
