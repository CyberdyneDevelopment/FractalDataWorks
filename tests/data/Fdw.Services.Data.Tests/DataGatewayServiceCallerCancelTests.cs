using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-6064: a call its caller cancelled comes back from the gateway as a cancelled result (code 10010, the gateway's band 1 line 11009 as its
/// reason), not as the failure OperationCancelled (90001) it was. Every stand-in is strict: a cancelled call touches nothing.
/// </summary>
public sealed class DataGatewayServiceCallerCancelTests
{
    private static readonly DataStoreTarget Target = new("Store", "dbo", "Orders");

    private static DataGatewayService Gateway()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        return new DataGatewayService(
            NullLoggerFactory.Instance,
            new Mock<IDataConnectionProvider>(MockBehavior.Strict).Object,
            new Mock<IPlatformConnectionProvider>(MockBehavior.Strict).Object,
            new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(MockBehavior.Strict).Object,
            new Mock<IConnectionLimitResolver>(MockBehavior.Strict).Object,
            new ConnectionLimitCounterStore(),
            new FieldMappingTransformationResolver(
                gateways.Object,
                new TransformationConfigurationProvider(
                    NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                    // A caller's cancel answers before any transformation is read or written, so its descriptions are never asked (FDW-6208 added them).
                    new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())))));
    }

    private static void ShouldBeTheCallersCancel(Result result)
    {
        result.IsCancelled.ShouldBeTrue();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        result.FailureResultCode().ShouldBeNull();
        result.Messages.ShouldContain(m => m.Code != null && m.Code.EndsWith("-11009", System.StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommandItsCallerCancelledComesBackCancelled()
    {
        var result = await Gateway().Execute<int>(new Mock<IDataCommand>(MockBehavior.Strict).Object, Target, new CancellationToken(canceled: true));

        ShouldBeTheCallersCancel(result.WithoutValue());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARecordSourceItsCallerCancelledComesBackCancelled()
    {
        var result = await Gateway().OpenRecordSource(new Mock<IDataCommand>(MockBehavior.Strict).Object, Target, new CancellationToken(canceled: true));

        ShouldBeTheCallersCancel(result.WithoutValue());
    }
}
