using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>A window from one stated moment to another; it states no times and no days.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateWindowKinds), "Fixed")]
public sealed class FixedDateWindowKind : DateWindowKindBase
{
    /// <summary>Initializes a new instance of the <see cref="FixedDateWindowKind"/> class.</summary>
    public FixedDateWindowKind()
        : base("Fixed", "A window from one stated moment to another; it states no times and no days.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(DateWindowEvaluationConfiguration window)
    {
        var faults = new List<string>();
        if (window.StartsAt is not { } starts || window.EndsAt is not { } ends)
        {
            faults.Add("a Fixed window states StartsAt and EndsAt");
        }
        else if (starts >= ends)
        {
            faults.Add("StartsAt is not before EndsAt");
        }

        if (window.FromTime is not null || window.ToTime is not null)
        {
            faults.Add("a Fixed window states no FromTime or ToTime");
        }

        if (window.Days.Count > 0)
        {
            faults.Add("a Fixed window states no days");
        }

        return faults;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20026)]
    public override Result<DateWindowOccurrence> Locate(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger)
        => window is { StartsAt: { } starts, EndsAt: { } ends }
            ? Result<DateWindowOccurrence>.Succeeded(new DateWindowOccurrence(starts, ends))
            : Invalid(window, "a Fixed window states StartsAt and EndsAt", logger);

    /// <inheritdoc/>
    /// <remarks>The one occurrence, once its EndsAt has passed.</remarks>
    [ReturnsResultCodes(20026, 91010)]
    public override Result<IReadOnlyList<DateWindowOccurrence>> LastEnded(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger)
        => window is { StartsAt: { } starts, EndsAt: { } ends }
            ? Result<IReadOnlyList<DateWindowOccurrence>>.Succeeded(ends <= at ? [new DateWindowOccurrence(starts, ends)] : [])
            : Invalid(window, "a Fixed window states StartsAt and EndsAt", logger).PassUp<IReadOnlyList<DateWindowOccurrence>>();
}
