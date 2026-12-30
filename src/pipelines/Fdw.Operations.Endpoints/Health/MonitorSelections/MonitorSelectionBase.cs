using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Health;

/// <summary>Base class for the ways the HealthMonitor domain can answer which monitor a host reports to.</summary>
public abstract class MonitorSelectionBase : TypeOptionBase<MonitorSelectionBase>, IMonitorSelection
{
    /// <summary>Initializes a new instance of the <see cref="MonitorSelectionBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    protected MonitorSelectionBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract bool Matches(int count);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<string> Answer(IReadOnlyList<string> names, ILogger logger);
}
