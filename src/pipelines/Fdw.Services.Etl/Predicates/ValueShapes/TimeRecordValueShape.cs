using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data;

namespace Fdw.Services.Etl.Predicates;

/// <summary>A DateTime.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RecordValueShapes), "Time")]
public sealed class TimeRecordValueShape : RecordValueShapeBase
{
    /// <summary>Initializes a new instance of the <see cref="TimeRecordValueShape"/> class.</summary>
    public TimeRecordValueShape()
        : base("Time")
    {
    }

    /// <inheritdoc />
    public override bool Matches(object value) => value is DateTime;

    /// <inheritdoc />
    /// <remarks>A DateTime of no kind carries no offset, and none is assumed for it (FDW-10370).</remarks>
    public override bool TryMoment(object value, out FilterMoment moment)
    {
        moment = FilterMomentKinds.OfValue(value).ToMoment(value);
        return true;
    }
}
