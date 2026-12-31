using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-10939: the saves of a pipeline under a name another tenant has.</summary>
public sealed class PipelineTenantSaveTests() : TenantSaveTestsBase<IPipelineImplementationConfiguration, PipelineDomainConfiguration>("Pipeline")
{
    private protected override DomainConfigurationProviderBase<IPipelineImplementationConfiguration, PipelineDomainConfiguration> Provider(TenantRows<PipelineDomainConfiguration> rows)
    {
        var placement = new Mock<IConfigurationPlacement>();
        placement.SetReturnsDefault(Task.FromResult(Result.Succeeded()));
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(Result.Succeeded()));
        return new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, rows.Gateways, TenantRows<PipelineDomainConfiguration>.Store, TenantRows<PipelineDomainConfiguration>.Schema,
            "Pipeline", placement.Object, writer.Object, Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>(), [], new UnavailableAppLinks(),
            Mock.Of<Fdw.Services.Pipelines.IPipelineChangeRight>(right =>
                right.MayCreate(It.IsAny<Fdw.Services.Configuration.IConfigurationPlacement>(), It.IsAny<Fdw.Services.Configuration.PlacementRequest>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())
                && right.MayChange(It.IsAny<System.Guid>(), It.IsAny<string>(), It.IsAny<System.Collections.Generic.IReadOnlyCollection<string?>>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())));
    }

    private protected override IPipelineImplementationConfiguration Record() => new GraphPipelineConfiguration();
}
