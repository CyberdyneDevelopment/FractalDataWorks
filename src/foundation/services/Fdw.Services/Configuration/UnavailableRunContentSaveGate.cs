using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The gate of a host that registers none: every change is refused.</summary>
public sealed class UnavailableRunContentSaveGate : IRunContentSaveGate
{
    private readonly ILogger<UnavailableRunContentSaveGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnavailableRunContentSaveGate"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UnavailableRunContentSaveGate(ILogger<UnavailableRunContentSaveGate>? logger = null)
        => _logger = logger ?? NullLogger<UnavailableRunContentSaveGate>.Instance;

    /// <inheritdoc />
    [ReturnsResultCodes(61980)]
    public Task<Result> Admits(RunContentChange change, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(RunContentGateLog<UnavailableRunContentSaveGate>.GateUnavailable(_logger, change.Kind)));
}
