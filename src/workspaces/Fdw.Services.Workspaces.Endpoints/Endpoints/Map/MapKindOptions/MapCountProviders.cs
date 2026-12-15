using Fdw.Configuration;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The domain lists the summary counts each kind from, one for each kind that has a domain table.</summary>
/// <remarks>
/// <para>
/// Each list is stated by the record type its domain keeps, so a domain that changes its record fails the build here and not a request
/// (FDW-8515): nothing asks a provider at run time whether it lists.
/// </para>
/// <para>Public only because <see cref="IMapKindOption.Count"/> takes it; nothing outside the map reads its members.</para>
/// </remarks>
/// <param name="DataSets">The data set domain.</param>
/// <param name="DataStores">The data store domain.</param>
/// <param name="Pipelines">The pipeline domain.</param>
/// <param name="Connections">The connection domain.</param>
/// <param name="Evaluations">The evaluation domain, whose Quality evaluations are the quality rules (FDW-9497).</param>
/// <param name="Schedules">The schedule domain.</param>
public sealed record MapCountProviders(
    IDomainRecordProvider<DomainConfiguration> DataSets,
    IDomainRecordProvider<DataStoreDomainConfiguration> DataStores,
    IDomainRecordProvider<DomainConfiguration> Pipelines,
    IDomainRecordProvider<ConnectionDomainConfiguration> Connections,
    IDomainRecordProvider<DomainConfiguration> Evaluations,
    IDomainRecordProvider<DomainConfiguration> Schedules);
