using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Results.Tests;

/// <summary>
/// Tests for <see cref="FailureMessageExtensions.FirstFailureMessage(Result)"/>: the one reader of which message of a failed result says why it failed (FDW-3302).
/// </summary>
public class FailureMessageExtensionsTests
{
    private static GenericMessage Coded(string code, string text) => new(MessageSeverity.Error, text, code);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FirstFailureMessageTakesTheFirstFailureCategoryMessageAndNotTheLast()
    {
        Result result = Failure.From([
            Coded("MSSQL-81010", "the command ran longer than the command timeout of connection 'Main', 30 seconds"),
            Coded("MSSQL-81001", "SQL query timeout"),
        ]);

        var found = result.FirstFailureMessage().ShouldNotBeNull();

        found.Code.ShouldBe("MSSQL-81010");
        found.Number.ShouldBe(81010);
        found.Message.Message.ShouldContain("connection 'Main'");
        result.CurrentMessage.ShouldBe("SQL query timeout");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FirstFailureMessageSkipsProgressAndSuccessCodes()
    {
        Result result = Failure.From([
            Coded("FDW-11036", "starting"),
            Coded("FDW-19999", "still progress"),
            Coded("FDW-21023", "no input rows"),
        ]);

        var found = result.FirstFailureMessage().ShouldNotBeNull();

        found.Number.ShouldBe(21023);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FirstFailureMessageSkipsMessagesWithNoCodeOrANumberItCannotRead()
    {
        Result result = Failure.From([
            new GenericMessage("script refused"),
            Coded("NODASH", "not a code"),
            Coded("FDW-abc", "no number"),
            Coded("FDW-20000", "the first failure number"),
        ]);

        var found = result.FirstFailureMessage().ShouldNotBeNull();

        found.Number.ShouldBe(20000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void FirstFailureMessageGivesNothingWhenNoMessageIsInAFailureCategory()
    {
        // Why Caused: Failure.From refuses a failure built from band-1 numbers alone (FDW-6067), so the progress message rides on a failure that states none.
        Result result = Failure.From(new GenericMessage("script refused")).Caused(Coded("FDW-11036", "starting"));

        result.FirstFailureMessage().ShouldBeNull();
    }
}
