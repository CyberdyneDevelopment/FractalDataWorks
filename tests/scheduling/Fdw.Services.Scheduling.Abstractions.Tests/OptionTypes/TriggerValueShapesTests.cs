using Fdw.Services.Scheduling.Abstractions.OptionTypes;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Abstractions.Tests.OptionTypes;

/// <summary>
/// FDW-4402: each trigger type keeps the set of configuration values it accepted before the readers became the TriggerValueShapes collection:
/// Interval reads a float, and a stored trigger's own validation reads only an int or its text.
/// (The Window read, which refused a float, went with the Window trigger type: FDW-8360.)
/// </summary>
public class TriggerValueShapesTests
{
    [Fact]
    public void IntervalReadsAFloat()
    {
        TriggerValueShapes.ReadInt(30f, out var interval).ShouldBeTrue();
        interval.ShouldBe(30);
    }

    [Fact]
    public void AStoredTriggersOwnValidationReadsOnlyAnIntOrItsText()
    {
        TriggerValueShapes.ReadNarrowInt(30, out _).ShouldBeTrue();
        TriggerValueShapes.ReadNarrowInt("30", out _).ShouldBeTrue();
        TriggerValueShapes.ReadNarrowInt(30L, out _).ShouldBeFalse();
        TriggerValueShapes.ReadNarrowInt(30.0, out _).ShouldBeFalse();
    }
}
