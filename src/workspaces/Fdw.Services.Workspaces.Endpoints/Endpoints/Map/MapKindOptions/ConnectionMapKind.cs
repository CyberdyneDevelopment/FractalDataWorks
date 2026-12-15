using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A connection, counted from its domain table by the summary.</summary>
[TypeOption(typeof(MapKindOptions), "Connection")]
[ExcludeFromCodeCoverage]
public sealed class ConnectionMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionMapKind"/> class.</summary>
    public ConnectionMapKind()
        : base("Connection")
    {
    }

    /// <inheritdoc />
    public override Task<IGenericResult<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.Connections, cancellationToken);
}
