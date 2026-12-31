using Fdw.Commands.Data.Updates;

namespace Fdw.Commands.Data.Tests.Loads;

/// <summary>
/// FDW-6637: each thing wrong with a bulk update's options answers its own coded message, in the Validation band. Before, every reason was the
/// text of one message, CMDDATA-62025.
/// </summary>
public sealed class BulkUpdateOptionsReasonCodeTests
{
    [Fact]
    public void ConsistentOptionsHaveNoProblem() => new BulkUpdateOptions(["Code"], ["Name"]).FirstProblem().ShouldBeNull();

    [Fact]
    public void NoKeyColumnAnswersItsOwnCode() =>
        new BulkUpdateOptions([], ["Name"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22070");

    [Fact]
    public void AnUnnamedColumnAnswersItsOwnCode() =>
        new BulkUpdateOptions(["Code"], [" "]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22071");

    [Fact]
    public void AColumnListedTwiceAnswersItsOwnCode() =>
        new BulkUpdateOptions(["Code"], ["Name", "name"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22072");

    [Fact]
    public void NoColumnToSetAnswersItsOwnCode() =>
        new BulkUpdateOptions(["Code"], ["Code"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22073");
}
