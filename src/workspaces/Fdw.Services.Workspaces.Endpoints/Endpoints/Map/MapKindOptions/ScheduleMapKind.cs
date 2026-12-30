using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A schedule, counted from its domain table by the summary.</summary>
[TypeOption(typeof(MapKindOptions), "Schedule")]
[ExcludeFromCodeCoverage]
public sealed class ScheduleMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleMapKind"/> class.</summary>
    public ScheduleMapKind()
        : base("Schedule")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.Schedules, cancellationToken);
}
