using Fdw.Services.Etl.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using static Fdw.Services.Etl.Tests.Evaluations.WaitEvaluationKit;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// Tests for choosing the owner whose attached evaluations apply to a run (FDW-3161, FDW-3975): the schedule's level when it does not inherit, else the pipeline's, else the
/// server's; and a server that inherits has no level above it and fails.
/// </summary>
public sealed class WaitEvaluationResolverTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AScheduleThatDoesNotInheritIsTheOwnerWhateverThePipelineStates()
    {
        var owner = WaitEvaluationResolver.Owner(Layer("Server", "Own"), Layer("Pipeline:P", "Own"), Layer("Schedule:S", "None"), NullLogger<WaitEvaluationResolverTests>.Instance);

        owner.HasSucceeded(out var ownerValue).ShouldBeTrue();
        ownerValue!.Owner.ShouldBe("Schedule:S");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void APipelineThatDoesNotInheritIsTheOwnerWhenTheScheduleInheritsOrThereIsNone()
    {
        var withSchedule = WaitEvaluationResolver.Owner(Layer("Server", "Own"), Layer("Pipeline:P", "None"), Layer("Schedule:S", "Inherit"), NullLogger<WaitEvaluationResolverTests>.Instance);
        var without = WaitEvaluationResolver.Owner(Layer("Server", "Own"), Layer("Pipeline:P", "Own"), null, NullLogger<WaitEvaluationResolverTests>.Instance);

        withSchedule.ShouldHaveSucceeded()!.Owner.ShouldBe("Pipeline:P");
        without.ShouldHaveSucceeded()!.Owner.ShouldBe("Pipeline:P");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void TheServerIsTheOwnerWhenEveryLevelBelowItInherits()
    {
        var owner = WaitEvaluationResolver.Owner(Layer("Server", "Own"), Layer("Pipeline:P", "Inherit"), Layer("Schedule:S", "Inherit"), NullLogger<WaitEvaluationResolverTests>.Instance);

        owner.ShouldHaveSucceeded()!.Owner.ShouldBe("Server");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AServerThatInheritsHasNoLevelAboveItAndFailsNamingTheMode()
    {
        var owner = WaitEvaluationResolver.Owner(Layer("Server", "Inherit"), Layer("Pipeline:P", "Inherit"), null, NullLogger<WaitEvaluationResolverTests>.Instance);

        owner.IsFailure.ShouldBeTrue();
        owner.CurrentMessage.ShouldNotBeNull().ShouldContain("Inherit");
    }
}
