using System;
using System.Linq;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// A pipeline's organization is on its domain row, where a list is narrowed by it (FDW-9999). The domain provider stamps it onto the pipeline it reads and takes it from the one it
/// saves, so every pipeline type has to carry it.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Configuration")]
public sealed class PipelineDomainConfigurationTests
{
    [Fact]
    public void TheDomainRecordHoldsTheOrganizationBesideWhatEveryDomainHas()
        => PocoMapperCollection.ByName(nameof(PipelineDomainConfiguration)).GetPropertyNames()
            .Except(PocoMapperCollection.ByName(nameof(DomainConfiguration)).GetPropertyNames(), StringComparer.Ordinal)
            .ShouldBe([nameof(PipelineDomainConfiguration.OrganizationId)]);

    [Fact]
    public void AGraphPipelineCarriesIt()
        => PocoMapperCollection.ByName(nameof(GraphPipelineConfiguration)).GetPropertyNames().ShouldContain(nameof(PipelineDomainConfiguration.OrganizationId));

    [Fact]
    public void TheProviderKeepsReadingPlainDomainRecords()
    {
        // The map, the lineage and the lists read pipelines as plain domain records and keep doing so.
        typeof(PipelineServiceConfigurationProvider).GetInterfaces().ShouldContain(typeof(IDomainRecordProvider<DomainConfiguration>));
        typeof(PipelineServiceConfigurationProvider).GetInterfaces().ShouldContain(typeof(IDomainRecordProvider<PipelineDomainConfiguration>));
    }
}
