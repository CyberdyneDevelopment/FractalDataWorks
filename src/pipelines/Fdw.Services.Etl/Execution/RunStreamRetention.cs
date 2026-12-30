using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Graphs.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads how long a run's stream keeps its pieces (RunStreamRetentionSeconds) once, when a graph run starts (FDW-9639): the run carries it on its identity, so
/// its steps' pieces read no setting.
/// </summary>
public static class RunStreamRetention
{
    /// <summary>Reads the retention for a run of a tenant.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings it is read from.</param>
    /// <param name="tenantId">The run's tenant, whose own value overrides the server's.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The retention, the read's own failure, or the refusal of a run whose retention is not set to a positive number; no retention is assumed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<TimeSpan>> Read<TOwner>(IEffectiveSettingsProvider settings, Guid tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.RunStreamRetentionSeconds, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<TimeSpan>();
        }

        return readValue is { } stated && stated.TryGetValue(out var seconds) && seconds > 0
            ? Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(seconds))
            : Failure.From(GraphLog<TOwner>.RunStreamRetentionNotSet(logger, SettingDefinitions.RunStreamRetentionSeconds));
    }
}
