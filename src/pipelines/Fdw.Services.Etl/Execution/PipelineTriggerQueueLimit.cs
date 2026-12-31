using System.Threading.Tasks;
using System.Threading;
using System;
using Fdw.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads how many pipeline triggers the ETL host holds before it starts them (FDW-3155).
/// </summary>
/// <remarks>
/// The number is read for the host, with no tenant. A number that is not set to a positive value fails and names the setting; no number
/// is assumed.
/// </remarks>
public static class PipelineTriggerQueueLimit
{
    /// <summary>Reads the number from the platform's settings.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the number is resolved from.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The number, or the failure naming the setting.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<int>> Read<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return !stated.TryGetValue(out var capacity) || capacity <= 0
            ? Failure.From(PipelineRunSchedulerLog<TOwner>.LimitSettingMissing(logger, SettingDefinitions.MaxQueuedPipelineTriggers))
            : Result<int>.Succeeded(capacity);
    }
}
