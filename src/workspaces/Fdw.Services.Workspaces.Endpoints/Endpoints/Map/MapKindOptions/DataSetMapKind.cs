using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A data set.</summary>
[TypeOption(typeof(MapKindOptions), "DataSet")]
[ExcludeFromCodeCoverage]
public sealed class DataSetMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetMapKind"/> class.</summary>
    public DataSetMapKind()
        : base("DataSet")
    {
    }

    /// <inheritdoc />
    public override Task<IGenericResult<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.DataSets, cancellationToken);
}
