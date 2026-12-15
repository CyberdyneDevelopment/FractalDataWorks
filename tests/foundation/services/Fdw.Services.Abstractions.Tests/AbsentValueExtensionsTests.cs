using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Abstractions.Tests;

/// <summary>
/// Tests for <see cref="AbsentValueExtensions.WhenAbsent"/>: a failed read is told apart from a read that found nothing (FDW-8952).
/// </summary>
public class AbsentValueExtensionsTests
{
    private static GenericMessage Coded(string code, string text) => new(MessageSeverity.Error, text, code);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AFailedReadComesBackWithItsOwnCodeAndMessageAndTheNotFoundAnswerIsNeverBuilt()
    {
        var read = GenericResult<string?>.Failure(Coded("FDW-90021", "the store refused the query"));
        var built = 0;

        var answered = read.WhenAbsent(() =>
        {
            built++;
            return GenericResult<string?>.Failure(Coded("FDW-30001", "no such thing"));
        });

        answered.IsFailure.ShouldBeTrue();
        answered.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        answered.CurrentMessage.ShouldBe("the store refused the query");
        built.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AReadThatFoundNothingAnswersTheCallersNotFoundFailureBuiltOnce()
    {
        var read = GenericResult<string?>.Success(null);
        var built = 0;

        var answered = read.WhenAbsent(() =>
        {
            built++;
            return GenericResult<string?>.Failure(Coded("FDW-30001", "no such thing"));
        });

        answered.IsFailure.ShouldBeTrue();
        answered.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-30001");
        built.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AReadThatFoundTheValueComesBackAsItIsAndTheNotFoundAnswerIsNeverBuilt()
    {
        var read = GenericResult<string?>.Success("found");
        var built = 0;

        var answered = read.WhenAbsent(() =>
        {
            built++;
            return GenericResult<string?>.Failure(Coded("FDW-30001", "no such thing"));
        });

        answered.IsSuccess.ShouldBeTrue();
        answered.Value.ShouldBe("found");
        built.ShouldBe(0);
    }
}
