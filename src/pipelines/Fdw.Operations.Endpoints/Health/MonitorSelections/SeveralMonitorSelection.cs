using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Health;

/// <summary>The domain names more than one monitor.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(MonitorSelections), "Several")]
public sealed class SeveralMonitorSelection : MonitorSelectionBase
{
    /// <summary>Initializes a new instance of the <see cref="SeveralMonitorSelection"/> class.</summary>
    public SeveralMonitorSelection()
        : base("Several")
    {
    }

    /// <inheritdoc />
    public override bool Matches(int count) => count > 1;

    /// <inheritdoc />
    [ReturnsResultCodes(60002)]
    public override Result<string> Answer(IReadOnlyList<string> names, ILogger logger) => Failure.From(OperationsEndpointLog<SeveralMonitorSelection>.HealthMonitorSeveralSelected(logger.ForOwner<SeveralMonitorSelection>(), names.Count));
}
