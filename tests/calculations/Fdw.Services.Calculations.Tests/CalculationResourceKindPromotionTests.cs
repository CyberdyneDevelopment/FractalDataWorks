using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests;

/// <summary>FDW-8982: a calculation cannot be promoted; its kind states it, so a promotion of one is refused PromotionKindNotPromotable.</summary>
public sealed class CalculationResourceKindPromotionTests
{
    [Fact]
    [Trait("Priority", "P1")]
    public void ACalculationCannotBePromoted()
    {
        new CalculationResourceKind().CanBePromoted.ShouldBeFalse();
    }
}
