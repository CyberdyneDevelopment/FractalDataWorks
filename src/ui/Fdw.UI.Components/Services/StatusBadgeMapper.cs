namespace Fdw.UI.Components.Services;

using System;
using Fdw.UI.Components.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// Maps health/status values to display properties (color, label, CSS class hints).
/// Framework-agnostic — returns semantic values that consumers map to their styling system.
/// </summary>
public static class StatusBadgeMapper
{
    /// <summary>
    /// Gets a <see cref="StatusBadge"/> for the given health state.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="isHealthy">Whether the entity is healthy.</param>
    /// <param name="logger">Optional logger. Falls back to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>A status badge with label, color, and variant.</returns>
    public static StatusBadge FromHealth<TOwner>(bool isHealthy, ILogger<TOwner>? logger = null)
    {
        var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
        StatusBadgeMapperLog<TOwner>.MappingHealth(effectiveLogger, isHealthy);

        var badge = isHealthy
            ? new StatusBadge("Healthy", StatusColors.Green, StatusVariants.Success)
            : new StatusBadge("Unhealthy", StatusColors.Red, StatusVariants.Error);

        StatusBadgeMapperLog<TOwner>.MappedHealth(effectiveLogger, isHealthy, badge.Label);
        return badge;
    }

    /// <summary>
    /// Gets a <see cref="StatusBadge"/> for the given pipeline status.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="status">The pipeline execution status.</param>
    /// <param name="logger">Optional logger. Falls back to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>A status badge with label, color, and variant.</returns>
    public static StatusBadge FromPipelineStatus<TOwner>(string? status, ILogger<TOwner>? logger = null)
    {
        var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
        StatusBadgeMapperLog<TOwner>.MappingPipelineStatus(effectiveLogger, status);

        var badge = ResolvePipelineStatusBadge(status);

        StatusBadgeMapperLog<TOwner>.MappedPipelineStatus(effectiveLogger, status, badge.Label);
        return badge;
    }

    private static StatusBadge ResolvePipelineStatusBadge(string? status)
    {
        if (string.IsNullOrEmpty(status))
        {
            return new StatusBadge("Unknown", StatusColors.Gray, StatusVariants.Neutral);
        }

        if (string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Running", StatusColors.Blue, StatusVariants.Info);
        }

        if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Completed", StatusColors.Green, StatusVariants.Success);
        }

        if (string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Failed", StatusColors.Red, StatusVariants.Error);
        }

        if (string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Cancelled", StatusColors.Yellow, StatusVariants.Warning);
        }

        if (string.Equals(status, "Interrupted", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Interrupted", StatusColors.Yellow, StatusVariants.Warning);
        }

        if (string.Equals(status, "TimedOut", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Timed out", StatusColors.Yellow, StatusVariants.Warning);
        }

        if (string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Queued", StringComparison.OrdinalIgnoreCase))
        {
            return new StatusBadge("Pending", StatusColors.Gray, StatusVariants.Neutral);
        }

        return new StatusBadge(status, StatusColors.Gray, StatusVariants.Neutral);
    }

    /// <summary>
    /// Gets a <see cref="StatusBadge"/> for a schedule enabled/disabled state.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="isEnabled">Whether the schedule is enabled.</param>
    /// <param name="logger">Optional logger. Falls back to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>A status badge with label, color, and variant.</returns>
    public static StatusBadge FromScheduleState<TOwner>(bool isEnabled, ILogger<TOwner>? logger = null)
    {
        var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
        StatusBadgeMapperLog<TOwner>.MappingScheduleState(effectiveLogger, isEnabled);

        var badge = isEnabled
            ? new StatusBadge("Active", StatusColors.Green, StatusVariants.Success)
            : new StatusBadge("Disabled", StatusColors.Gray, StatusVariants.Neutral);

        StatusBadgeMapperLog<TOwner>.MappedScheduleState(effectiveLogger, isEnabled, badge.Label);
        return badge;
    }
}
