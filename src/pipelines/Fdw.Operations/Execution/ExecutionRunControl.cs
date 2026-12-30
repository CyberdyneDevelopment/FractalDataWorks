using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>Cancels, pauses and resumes a run of any kind, by the holder that has it in this process.</summary>
public sealed class ExecutionRunControl : IExecutionRunControl
{
    private readonly IReadOnlyList<IExecutionRunHolder> _holders;
    private readonly ILogger<ExecutionRunControl> _logger;

    /// <summary>Initializes a new instance of the <see cref="ExecutionRunControl"/> class.</summary>
    /// <param name="holders">The holders registered on this host.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionRunControl(IEnumerable<IExecutionRunHolder> holders, ILogger<ExecutionRunControl>? logger = null)
    {
        _holders = [.. holders];
        _logger = logger ?? NullLogger<ExecutionRunControl>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    public Result Cancel(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Cancel(executionId) : NotHeld(executionId, "stop");

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    public Result Pause(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Pause(executionId) : NotHeld(executionId, "pause");

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    public Result Resume(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Resume(executionId) : NotHeld(executionId, "resume");

    private IExecutionRunHolder? Holder(Guid executionId) => _holders.FirstOrDefault(holder => holder.Holds(executionId));

    [ReturnsResultCodes(41090)]
    private Result NotHeld(Guid executionId, string action)
        => Failure.From(ExecutionRunControlLog<ExecutionRunControl>.RunNotHeld(_logger, executionId, action));
}
