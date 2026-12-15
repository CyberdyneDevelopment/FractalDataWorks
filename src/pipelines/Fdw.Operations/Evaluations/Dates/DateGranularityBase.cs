using System;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Base class for the options of <see cref="DateGranularities"/> (FDW-9500), using the CRTP pattern. A unit compares the wall times of both moments in the zone, cut to the unit.</summary>
public abstract class DateGranularityBase : TypeOptionBase<DateGranularityBase>, IDateGranularity
{
    /// <summary>Initializes a new instance of the <see cref="DateGranularityBase"/> class.</summary>
    /// <param name="name">The option name, as the evaluation's configuration states it.</param>
    /// <param name="description">What the unit compares, as the console shows it.</param>
    protected DateGranularityBase(string name, string description)
        : base(name, name, description, "DateGranularities")
    {
    }

    /// <inheritdoc/>
    public virtual int Compare(DateTimeOffset at, DateTimeOffset moment, TimeZoneInfo zone)
        => Cut(TimeZoneInfo.ConvertTime(at, zone).DateTime).CompareTo(Cut(TimeZoneInfo.ConvertTime(moment, zone).DateTime));

    /// <summary>Cuts a wall time to the unit. Public: the generated NotFound sentinel overrides abstract members as public (CS0507).</summary>
    /// <param name="wall">The wall time in the evaluation's zone.</param>
    /// <returns>The start of the unit that holds it.</returns>
    public abstract DateTime Cut(DateTime wall);
}
