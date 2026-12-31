using System;
using System.Collections.Concurrent;
using System.Threading;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.DataTests.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataTests.Runs;

/// <summary>The data test runs this process is running.</summary>
public sealed class DataTestRunControl : IExecutionRunHolder
{
    private readonly ConcurrentDictionary<Guid, DataTestRunHandle> _runs = new();
    private readonly ILogger<DataTestRunControl> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataTestRunControl"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public DataTestRunControl(ILogger<DataTestRunControl>? logger = null)
    {
        _logger = logger ?? NullLogger<DataTestRunControl>.Instance;
    }

    /// <summary>Holds a run until its handle is disposed.</summary>
    /// <param name="executionId">The run's execution item.</param>
    /// <param name="cancellationToken">The caller's token, which also cancels the run.</param>
    /// <returns>The run's handle.</returns>
    public DataTestRunHandle Hold(Guid executionId, CancellationToken cancellationToken)
    {
        var handle = new DataTestRunHandle(executionId, _runs, cancellationToken);
        _runs[executionId] = handle;
        return handle;
    }

    /// <inheritdoc/>
    public bool Holds(Guid executionId) => _runs.ContainsKey(executionId);

    /// <inheritdoc/>
    [ReturnsResultCodes(22210)]
    public Result Cancel(Guid executionId)
    {
        if (!_runs.TryGetValue(executionId, out var run) || !run.Cancel())
            return Failure.From(DataTestRunsLog<DataTestRunControl>.RunNotHeld(_logger, executionId, "stop"));

        DataTestRunsLog<DataTestRunControl>.CancelRequested(_logger, executionId);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(22211)]
    public Result Pause(Guid executionId) => Failure.From(DataTestRunsLog<DataTestRunControl>.RunCannotPause(_logger, executionId, "pause"));

    /// <inheritdoc/>
    [ReturnsResultCodes(22211)]
    public Result Resume(Guid executionId) => Failure.From(DataTestRunsLog<DataTestRunControl>.RunCannotPause(_logger, executionId, "resume"));
}
