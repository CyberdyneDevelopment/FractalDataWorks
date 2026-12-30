using Fdw.Commands.Data.Deletes;

namespace Fdw.Commands.Data.Tests.Loads;

/// <summary>
/// FDW-6952: each thing wrong with a bulk delete's options answers its own coded message, in the Validation band. Before, every reason was the
/// text of one message, CMDDATA-62026.
/// </summary>
public sealed class BulkDeleteOptionsReasonCodeTests
{
    [Fact]
    public void ConsistentOptionsHaveNoProblem() => new BulkDeleteOptions(["Code"]).FirstProblem().ShouldBeNull();

    [Fact]
    public void NoKeyColumnAnswersItsOwnCode() =>
        new BulkDeleteOptions([]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22110");

    [Fact]
    public void AnUnnamedKeyColumnAnswersItsOwnCode() =>
        new BulkDeleteOptions(["Code", " "]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22111");

    [Fact]
    public void AKeyColumnListedTwiceAnswersItsOwnCode() =>
        new BulkDeleteOptions(["Code", "code"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22112");
}
