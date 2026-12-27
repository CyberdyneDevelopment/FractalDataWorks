using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Hosts.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Graphs;

/// <summary>The rows a run's outputs are kept in state the person the run acted as, so the database can keep them to that person.</summary>
public sealed class PipelineRunOutputsTests
{
    private static readonly Guid Run = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000001");

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("66666666-0000-0000-0000-000000000006")]
    [InlineData(null)]
    public async Task EveryOutputRowStatesThePersonTheRunActedAs(string? stated)
    {
        Guid? person = stated is null ? null : Guid.Parse(stated);
        var rows = new List<EtlPipelineRunOutputRecord>();
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => rows.AddRange(((InsertCommand<EtlPipelineRunOutputRecord>)command).Data))
            .ReturnsAsync(GenericResult<int>.Success(1));
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(g => g.ByName(DataGatewayNames.HostServices)).Returns(gateway.Object);
        var runs = new Mock<IHostPipelineRuns>();
        runs.SetupGet(r => r.OperationalConnection).Returns("OpsDb");

        var recorded = await new PipelineRunOutputs(gateways.Object, runs.Object, RunReach.System()).Record(
            Run, Tenant, person, [new PipelineOutputValue("total", "Int32", "42"), new PipelineOutputValue("label", "String", null)], TestContext.Current.CancellationToken);

        recorded.IsSuccess.ShouldBeTrue();
        rows.Select(row => row.Name).ShouldBe(["total", "label"]);
        rows.ShouldAllBe(row => row.PersonId == person && row.TenantId == Tenant && row.ExecutionId == Run);
    }
}
