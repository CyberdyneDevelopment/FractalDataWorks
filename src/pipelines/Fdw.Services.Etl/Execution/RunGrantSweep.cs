using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Slots;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Removes the run grants that are past the time they are kept, once an hour, on the live copy of the host (<see cref="RunGrantCleanup"/>).</summary>
public sealed class RunGrantSweep : RoleGatedBackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<RunGrantSweep> _logger;

    /// <summary>Initializes a new instance of the <see cref="RunGrantSweep"/> class.</summary>
    /// <param name="role">Says whether this copy of the host is the live one.</param>
    /// <param name="scopes">Opens the scope each pass runs in.</param>
    /// <param name="logger">The logger.</param>
    public RunGrantSweep(ISlotRole role, IServiceScopeFactory scopes, ILogger<RunGrantSweep>? logger = null)
        : base(role, logger)
    {
        _scopes = scopes;
        _logger = logger ?? NullLogger<RunGrantSweep>.Instance;
    }

    /// <inheritdoc/>
    /// <remarks>An hour: how long a grant is kept is a setting, and a grant that stays an hour longer than it says allows nothing more.</remarks>
    protected override TimeSpan Interval => TimeSpan.FromHours(1);

    /// <inheritdoc/>
    protected override async Task Pass(CancellationToken cancellationToken)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var removed = await scope.ServiceProvider.GetRequiredService<RunGrantCleanup>().Remove(cancellationToken).ConfigureAwait(false);

            // A sweep has no caller; the next pass removes what is left.
            removed.LogAndEnd(reason => RunGrantLog<RunGrantSweep>.CleanupFailed(_logger, "the pass ended early", reason.Message));
        }
    }
}
