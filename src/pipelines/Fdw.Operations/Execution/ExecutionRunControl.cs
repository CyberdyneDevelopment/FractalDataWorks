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
    public IGenericResult Cancel(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Cancel(executionId) : NotHeld(executionId, "stop");

    /// <inheritdoc/>
    public IGenericResult Pause(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Pause(executionId) : NotHeld(executionId, "pause");

    /// <inheritdoc/>
    public IGenericResult Resume(Guid executionId)
        => Holder(executionId) is { } holder ? holder.Resume(executionId) : NotHeld(executionId, "resume");

    private IExecutionRunHolder? Holder(Guid executionId) => _holders.FirstOrDefault(holder => holder.Holds(executionId));

    private IGenericResult NotHeld(Guid executionId, string action)
        => GenericResult.Failure(ExecutionRunControlLog.RunNotHeld(_logger, executionId, action));
}
