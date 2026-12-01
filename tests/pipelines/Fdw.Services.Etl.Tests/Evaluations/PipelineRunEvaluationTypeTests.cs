using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Services.Etl.Execution;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// FDW-4278: a PipelineRun evaluation states which outcomes of a run it counts, as a required list parameter, so an evaluation that does not state it is refused where
/// the parameters are read.
/// </summary>
public sealed class PipelineRunEvaluationTypeTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void TheTypeDeclaresCountedOutcomesAsARequiredListOfText()
    {
        var declared = new PipelineRunEvaluationType().Parameters.ShouldHaveSingleItem();

        declared.Name.ShouldBe("CountedOutcomes");
        declared.IsRequired.ShouldBeTrue();
        declared.IsList.ShouldBeTrue();
        declared.ValueType.ShouldBe(typeof(string));
    }
}
