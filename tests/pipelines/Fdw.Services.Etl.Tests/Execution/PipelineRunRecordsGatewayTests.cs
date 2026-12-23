using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Bindings;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The writes of a run's own history row (FDW-10431): the gateway of the host's own services serves them, which reaches a declared operational store as the
/// caller.
/// </summary>
public sealed class PipelineRunRecordsGatewayTests
{
    private static readonly Guid Run = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d31");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheStartAndTheEndOfARunAreWrittenThroughTheGatewayOfTheHostsServices()
    {
        List<DataStoreTarget> written = [];
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((_, target, _) => written.Add(target))
            .ReturnsAsync(GenericResult<int>.Success(1));
        var gateways = new Mock<IDataGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.ByName(DataGatewayNames.HostServices)).Returns(gateway.Object);
        var records = new PipelineRunRecords(new RecordLedger().Tracker.Object, gateways.Object, new StatedPipelineRuns("OpsDb"));

        await records.Running(Run, DateTimeOffset.UtcNow, isTriggered: false, TestContext.Current.CancellationToken);
        await records.Ended(new PipelineRunEnd(Run, true, "Completed", null, 1, 1, 0, 5, DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);

        var row = new DataStoreTarget("OpsDb", "etl", "PipelineExecution");
        written.ShouldBe([row, row]);
    }
}
