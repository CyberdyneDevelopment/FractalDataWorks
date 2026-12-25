using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-8982: a pipeline cannot be promoted; its kind states it, so a promotion of one is refused PromotionKindNotPromotable.</summary>
public sealed class PipelineItemTypePromotionTests
{
    [Fact]
    [Trait("Priority", "P1")]
    public void APipelineCannotBePromoted()
    {
        new PipelineItemType().CanBePromoted.ShouldBeFalse();
    }
}
