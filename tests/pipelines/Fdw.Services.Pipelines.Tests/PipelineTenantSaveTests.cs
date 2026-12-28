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
        placement.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        return new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, rows.Gateways, TenantRows<PipelineDomainConfiguration>.Store, TenantRows<PipelineDomainConfiguration>.Schema,
            "Pipeline", placement.Object, writer.Object, Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>(), [], new UnavailableAppLinks());
    }

    private protected override IPipelineImplementationConfiguration Record() => new GraphPipelineConfiguration();
}
