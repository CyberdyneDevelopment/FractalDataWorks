using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary>
/// FDW-4279: <c>WithDetails</c> copies a result and adds details to it, keeping the code, messages and chain.
/// </summary>
public sealed class ResultWithDetailsTests
{
    private static Result Failed() => Failure.From(new GenericMessage(MessageSeverity.Error, "boom", "MSSQL-70001"));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailureKeepsItsMessagesAndGainsTheDetailsAndTheSourceIsUnchanged()
    {
        var source = Failed();

        var copy = source.WithDetails(ResultDetails.Create("connectionId", "abc"));

        copy.IsFailure.ShouldBeTrue();
        copy.Messages.ShouldHaveSingleItem().Code.ShouldBe("MSSQL-70001");
        copy.Details.ShouldNotBeNull().Data["connectionId"].ShouldBe("abc");
        source.Details.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheGivenDetailsAreMergedOverTheSourcesAndTheSourcesOtherKeysStay()
    {
        var source = Failed().WithDetails(ResultDetails.Create("a", 1, "b", 2));

        var data = source.WithDetails(ResultDetails.Create("b", 3)).Details.ShouldNotBeNull().Data;

        data["a"].ShouldBe(1);
        data["b"].ShouldBe(3);
        source.Details.ShouldNotBeNull().Data["b"].ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheDetailsSurviveBeingPassedUp()
    {
        var typed = Failed().WithDetails(ResultDetails.Create("connectionId", "abc")).PassUp<string>();

        typed.IsFailure.ShouldBeTrue();
        typed.Messages[0].Code.ShouldBe("MSSQL-70001");
        typed.Details.ShouldNotBeNull().Data["connectionId"].ShouldBe("abc");
    }
}
