using Fdw.Messages;
using Fdw.Results.Abstractions;

namespace Fdw.Results.Tests;

/// <summary>A success holds the status it was made with, and <c>Success</c> when it was given none; only a success and a None hold a status.</summary>
public sealed class ResultStatusTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ASuccessHoldsTheStatusItWasMadeWith()
    {
        var partial = ResultStatuses.ByName("PartialSuccess");
        var message = new GenericMessage("Some items failed during batch processing");

        StatusOf(Result.Succeeded()).Name.ShouldBe("Success");
        StatusOf(Result.Succeeded(partial, message)).ShouldBeSameAs(partial);
        StatusOf(Result<int>.Succeeded(42, partial, message).WithoutValue()).ShouldBeSameAs(partial);
    }

    private static IResultStatus StatusOf(Result result) =>
        result is Success success ? success.Status : throw new InvalidOperationException("The result is not a success.");
}
