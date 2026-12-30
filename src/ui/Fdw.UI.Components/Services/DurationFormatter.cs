namespace Fdw.UI.Components.Services;

using System;
using System.Globalization;
using Fdw.UI.Components.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// Formats durations as human-readable strings.
/// </summary>
public static class DurationFormatter
{
    /// <summary>
    /// Formats a duration from start and end timestamps.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="start">The start time.</param>
    /// <param name="end">The end time, or null if not completed.</param>
    /// <param name="logger">Optional logger. Falls back to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>A formatted duration string.</returns>
    public static string Format<TOwner>(DateTimeOffset start, DateTimeOffset? end, ILogger<TOwner>? logger = null)
    {
        if (!end.HasValue)
        {
            DurationFormatterLog<TOwner>.FormattingIncompleteRange(logger ?? NullLogger<TOwner>.Instance, start);
            return "\u2014"; // em dash
        }

        DurationFormatterLog<TOwner>.FormattingRange(logger ?? NullLogger<TOwner>.Instance, start, end.Value);
        var duration = end.Value - start;
        return Format(duration, logger);
    }

    /// <summary>
    /// Formats a <see cref="TimeSpan"/> as a human-readable string.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="duration">The duration to format.</param>
    /// <param name="logger">Optional logger. Falls back to <see cref="NullLogger.Instance"/> when not supplied.</param>
    /// <returns>A formatted duration string.</returns>
    public static string Format<TOwner>(TimeSpan duration, ILogger<TOwner>? logger = null)
    {
        var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
        DurationFormatterLog<TOwner>.FormattingDuration(effectiveLogger, duration);

        var result = ResolveDurationString(duration);

        DurationFormatterLog<TOwner>.FormattedDuration(effectiveLogger, duration, result);
        return result;
    }

    private static string ResolveDurationString(TimeSpan duration)
    {
        if (duration.TotalMilliseconds < 1000)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:F0}ms", duration.TotalMilliseconds);
        }

        if (duration.TotalSeconds < 60)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:F1}s", duration.TotalSeconds);
        }

        if (duration.TotalMinutes < 60)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:F1}m", duration.TotalMinutes);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0:F1}h", duration.TotalHours);
    }
}
