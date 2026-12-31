using System.Threading.Tasks;
using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Services.Etl.Projects.Abstractions.TypeCollections;
using Fdw.Services.Etl.Projects.Validation;

namespace Fdw.Services.Etl.Projects.Tests.Validation;

/// <summary>
/// Tests for the save-time prerequisite rules of <see cref="OrchestrationNodeConfigurationValidator"/>: both pipelines of a
/// prerequisite belong to the node and the prerequisites form no cycle (FDW-2083).
/// </summary>
public sealed class OrchestrationNodeConfigurationValidatorPrerequisiteTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    private readonly OrchestrationNodeConfigurationValidator _sut = new(Fdw.Services.Etl.Projects.Tests.Policy.ServerPolicyDefaultsStub.Returning().Object);

    private static OrchestrationNodeImplementationConfiguration Step(
        Guid[] members, (Guid Pipeline, Guid Needs)[] prerequisites) => new()
    {
        Name = "Load sales",
        NodeTypeId = OrchestrationNodeTypes.ByName("Step").Id,
        ParentId = Guid.NewGuid(),
        PipelineMemberships = members.Select((id, i) => new OrchestrationNodePipelineMembershipConfiguration { PipelineId = id, Name = NameOf(id), Ordinal = i }).ToList(),
        PipelinePrerequisites = prerequisites.Select(p => new OrchestrationNodePipelinePrerequisiteConfiguration
        {
            PipelineId = p.Pipeline,
            PrerequisitePipelineId = p.Needs,
            Name = $"{NameOf(p.Pipeline)} needs {NameOf(p.Needs)}"
        }).ToList()
    };

    private static string NameOf(Guid id) => id == A ? "Sales" : id == B ? "Budget" : "Forecast";

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task PrerequisitesBetweenMembersWithNoCycleAreAccepted()
    {
        // Act
        var result = await _sut.ValidateAsync(Step([A, B, C], [(C, A), (C, B)]), TestContext.Current.CancellationToken);

        // Assert
        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AFailedReadOfTheServerDefaultsTravelsWithTheValidationFailure()
    {
        // Arrange
        var sut = new OrchestrationNodeConfigurationValidator(Fdw.Services.Etl.Projects.Tests.Policy.ServerPolicyDefaultsStub.Failing().Object);

        // Act
        var result = await sut.ValidateAsync(Step([A, B, C], [(C, A), (C, B)]), TestContext.Current.CancellationToken);

        // Assert
        var refused = result.Errors.ShouldHaveSingleItem();
        refused.ErrorMessage.ShouldBe("the ServerPolicyDefault domain holds 0 current rows");
        refused.CustomState.ShouldBeOfType<Result>().IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task PrerequisiteOnAPipelineOutsideTheNodeIsRefused()
    {
        // Act
        var result = await _sut.ValidateAsync(Step([A, B], [(B, C)]), TestContext.Current.CancellationToken);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e =>
            e.ErrorMessage.Contains("Budget needs Forecast", StringComparison.Ordinal) &&
            e.ErrorMessage.Contains("does not hold", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task PipelineThatNeedsItselfIsRefused()
    {
        // Act
        var result = await _sut.ValidateAsync(Step([A], [(A, A)]), TestContext.Current.CancellationToken);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.ErrorMessage.Contains("cycle", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ALoopIsNamedByAPipelineInItNotOneThatOnlyDependsOnIt()
    {
        // Arrange: C needs A, and A and B need each other. C is listed first but is not in the loop.
        var step = Step([C, A, B], [(A, B), (B, A), (C, A)]);

        // Act
        var result = await _sut.ValidateAsync(step, TestContext.Current.CancellationToken);

        // Assert
        result.IsValid.ShouldBeFalse();
        var cycle = result.Errors.Single(e => e.ErrorMessage.Contains("cycle", StringComparison.Ordinal)).ErrorMessage;
        cycle.ShouldNotContain("Forecast");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task PrerequisitesThatLoopAreRefusedNamingAPipelineInTheLoop()
    {
        // Act
        var result = await _sut.ValidateAsync(Step([A, B, C], [(A, B), (B, A), (C, A)]), TestContext.Current.CancellationToken);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e =>
            e.ErrorMessage.Contains("cycle", StringComparison.Ordinal) &&
            e.ErrorMessage.Contains("'Sales'", StringComparison.Ordinal));
    }
}
