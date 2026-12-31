using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A data store.</summary>
[TypeOption(typeof(MapKindOptions), "DataStore")]
[ExcludeFromCodeCoverage]
public sealed class DataStoreMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreMapKind"/> class.</summary>
    public DataStoreMapKind()
        : base("DataStore")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.DataStores, cancellationToken);
}
