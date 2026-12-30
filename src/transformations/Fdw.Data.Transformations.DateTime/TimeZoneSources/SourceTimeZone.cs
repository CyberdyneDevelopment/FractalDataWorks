using System;
using System.Collections.Generic;
using Fdw.Services.Calculations.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>The optional <c>sourceZone</c> setting: the time zone of a value that has no time zone offset (FDW-10370).</summary>
/// <remarks>Without the setting such a value is refused: which moment it is cannot be known, and neither UTC nor the zone of the host is assumed.</remarks>
internal static class SourceTimeZone
{
    /// <summary>The name of the setting.</summary>
    internal const string ParameterName = "sourceZone";

    /// <summary>The setting, as a transform declares it.</summary>
    internal static OperationParameterDefinition Definition => new()
    {
        Name = ParameterName,
        Kind = "Scalar",
        IsRequired = false,
        DisplayName = "Source time zone",
        HelpText = "Time zone of a value that has no offset (e.g., UTC, Central, Eastern, Pacific, Mountain). Without it, such a value is refused.",
    };

    /// <summary>Reads the setting.</summary>
    /// <param name="parameters">The transform's settings.</param>
    /// <returns>The zone, or null when the setting is not given.</returns>
    /// <exception cref="InvalidOperationException">The setting is not a time zone of <see cref="TimeZoneTypes"/>.</exception>
    internal static TimeZoneInfo? Of(IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue(ParameterName, out var name) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var zone = TimeZoneTypes.ByName(name);
        return ReferenceEquals(zone, TimeZoneTypes.NotFound)
            ? throw new InvalidOperationException($"Unknown source time zone '{name}'. Use TimeZoneTypes.All() for available options.")
            : zone.Resolve();
    }

    /// <summary>Gives the moment a date and time without an offset is in a zone.</summary>
    /// <param name="written">The date and time as written.</param>
    /// <param name="zone">The zone, or null when none is given.</param>
    /// <returns>The moment; null without a zone, and for a time the zone skips when its clocks go forward.</returns>
    internal static DateTimeOffset? Moment(DateTime written, TimeZoneInfo? zone) =>
        zone is null || zone.IsInvalidTime(written) ? null : new DateTimeOffset(written, zone.GetUtcOffset(written));
}
