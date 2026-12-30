namespace Fdw.Results.Tests;

/// <summary>
/// FDW-6063: each ResultTypes option carries the HTTP answer for the codes it handles, so the HTTP mapper reads it from the option it looks
/// up and has no case of its own for any outcome. A band option answers as its category; the cancelled option answers 499 with the cancelled
/// text; NotFound answers what the mapper answered for a code nothing handles.
/// </summary>
public sealed class ResultTypeAnswerTests
{
    private static readonly int[] FailureBands = [2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EveryBandOptionAnswersAsItsCategory()
    {
        foreach (var band in FailureBands)
        {
            var option = ResultTypes.ById(band);
            var category = ResultCategories.ById(band);

            option.HttpStatus.ShouldBe(category.HttpStatus, $"band {band}");
            option.ClientMessage.ShouldBe(category.ClientMessage, $"band {band}");
            option.ClientAction.ShouldBe(category.ClientAction, $"band {band}");
            option.IsRetryable.ShouldBe(category.IsRetryable, $"band {band}");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheCancelledOptionAnswers499WithTheCancelledTextAndIsNotRetried()
    {
        var option = ResultTypes.ByCode(CancelledResult.ResultCode);

        option.HttpStatus.ShouldBe(499);
        option.HttpStatus.ShouldBe(CancelledResult.HttpStatus);
        option.ClientMessage.ShouldBe(CancelledResult.ClientMessage);
        option.ClientAction.ShouldBeNull();
        option.IsRetryable.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void NotFoundAnswersTheUnexpectedError()
    {
        ResultTypes.NotFound.HttpStatus.ShouldBe(500);
        ResultTypes.NotFound.ClientMessage.ShouldBe("An unexpected error occurred");
        ResultTypes.NotFound.ClientAction.ShouldBe("Contact your administrator");
        ResultTypes.NotFound.IsRetryable.ShouldBeFalse();
    }
}
