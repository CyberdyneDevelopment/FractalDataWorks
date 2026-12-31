using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// What FDW064 takes as dealing with a failure besides returning it and passing it up (FDW-10707): handing the result whole to something that
/// takes a result, falling on to code that deals with it, and <c>LogAndEnd</c>.
/// </summary>
public class ReceivedFailureDealingTests : ResultCodeAnalyzerTestBase<ReceivedFailureNotDealtWithAnalyzer>
{
    private const string Rule = ReceivedFailureNotDealtWithAnalyzer.DiagnosticId;

    private const string Library = """
        using Fdw.Results;

        namespace Stock
        {
            public interface IStockService
            {
                [ReturnsResultCodes(30001)]
                Result<int> Count(string sku);
            }
        }

        namespace FastEndpoints
        {
            public readonly struct Void
            {
            }
        }
        """;

    private const string Header = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Fdw.Results;
        using Stock;

        public class RefusedException : Exception
        {
            public RefusedException(Result<int> refusal) => Refusal = refusal;

            public Result<int> Refusal { get; }
        }

        public class Service
        {
            private readonly IStockService _stock;

            public Service(IStockService stock)
            {
                _stock = stock;
            }

            private static object Answered(Result<int> result) => result;

            private static Task<object> AnsweredLater(Result<int> result) => Task.FromResult<object>(result);

            private static object Described(string text, Result<int> result) => result;

            private static void Send(Result<int> result) { }

            private static Task SendLater(Result<int> result) => Task.CompletedTask;

            private static Task<FastEndpoints.Void> Refused(Result<int> result) => Task.FromResult(default(FastEndpoints.Void));

            private static ValueTask<FastEndpoints.Void> RefusedAtOnce(Result<int> result) => new ValueTask<FastEndpoints.Void>(default(FastEndpoints.Void));

            private static Task<Result> Stored(Result<int> result) => Task.FromResult(result.WithoutValue());

            private static object AnsweredTogether(IEnumerable<Result<int>> results) => results;

            private static object AnsweredInOrder(Result<int>[] results) => results;

            private static bool AreKnown(IEnumerable<Result<int>> results) => results is not null;

            private static bool IsKnown(Result<int> result) => result.IsSuccess;

            private static string Text(Result<int> result) => result.ToString();

            private static void Note(string text) { }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedWholeToAMethodThatTakesAResultDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public object Passed()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        return Answered(counted);
                    return count;
                }

                public void Sent()
                {
                    var counted = _stock.Count("x");
                    if (!counted.IsSuccess)
                        Send(counted);
                }

                public async Task Awaited()
                {
                    var counted = _stock.Count("x");
                    if (!counted.IsSuccess)
                        await SendLater(counted).ConfigureAwait(false);
                }
            }
            """, Library, Rule);
    }

    // FDW-10776: FastEndpoints.Void is empty, so no answer is thrown away.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedToAMethodThatAnswersAnEmptyValueDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public async Task Sent()
                {
                    var counted = _stock.Count("x");
                    if (!counted.IsSuccess)
                    {
                        await Refused(counted).ConfigureAwait(false);
                        return;
                    }
                }

                public async Task SentAtOnce()
                {
                    var counted = _stock.Count("x");
                    if (!counted.IsSuccess)
                    {
                        await RefusedAtOnce(counted).ConfigureAwait(false);
                        return;
                    }
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedToAMethodWhoseResultIsThrownAwayReports()
    {
        await VerifyWithLibrary(Header + """
                public async Task Dropped()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                    {
                        await Stored(counted).ConfigureAwait(false);
                        return;
                    }
                }
            }
            """, Library, Rule);
    }

    // FDW-10772: Failure.Combine([first, second]) has both failures whole.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedWholeInsideACollectionDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public object Together(Result<int> other)
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        return AnsweredTogether([other, counted]);
                    return count;
                }

                public object InOrder(Result<int> other)
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        return AnsweredInOrder([counted, other]);
                    return count;
                }

                public Result Combined(Result other)
                {
                    var counted = _stock.Count("x").WithoutValue();
                    return counted.IsSuccess ? other : new Result(Failure.Combine([other, counted]));
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultInACollectionWhoseReceiverAnswersABoolReports()
    {
        await VerifyWithLibrary(Header + """
                public object Asked(Result<int> other)
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.HasSucceeded(out var count))
                        return AreKnown([other, counted]);
                    return count;
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedWholeToAConstructorDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public int Raised()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        throw new RefusedException(counted);
                    return count;
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatFallsOnToADealDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Logged()
                {
                    var counted = _stock.Count("x");
                    if (counted.IsFailure)
                        Note("not counted");
                    return counted;
                }

                public Result Nested(bool asked)
                {
                    var counted = _stock.Count("x");
                    if (asked)
                    {
                        if (!counted.IsSuccess)
                            Note("not counted");
                    }

                    Note("done");
                    if (!counted.IsSuccess)
                        return counted.PassUp();
                    return Result.Succeeded();
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ATextPickedForAFailureThatIsDealtWithAfterDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Picked()
                {
                    var counted = _stock.Count("x");
                    var text = counted.IsSuccess ? "counted" : "not counted";
                    Note(text);
                    return counted;
                }

                public object InTheSameStatement()
                {
                    var counted = _stock.Count("x");
                    return Described(counted.IsFailure ? "not counted" : "counted", counted);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureEndedWithItsLogDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public void Ended()
                {
                    var counted = _stock.Count("x");
                    counted.LogAndEnd(reason => reason);
                }

                public Result EndedInItsBranch()
                {
                    var counted = _stock.Count("x");
                    if (!counted.IsSuccess)
                        counted.LogAndEnd(reason => reason);
                    return Result.Succeeded();
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedToACheckReports()
    {
        await VerifyWithLibrary(Header + """
                public int Checked()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        return IsKnown(counted) ? 1 : 0;
                    return 2;
                }

                public string Texted()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        return Text(counted);
                    return string.Empty;
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultHandedToAMethodWhoseAnswerIsThrownAwayReports()
    {
        await VerifyWithLibrary(Header + """
                public void Dropped()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        Answered(counted);
                }

                public async Task DroppedLater()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        await AnsweredLater(counted).ConfigureAwait(false);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatFallsOnToNoDealReports()
    {
        await VerifyWithLibrary(Header + """
                public Result Forgotten()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        Note("not counted");
                    return Result.Succeeded();
                }

                public Result<int> DealtWithOnlySometimes(bool asked)
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                        Note("not counted");
                    if (asked)
                        return counted;
                    return Result<int>.Succeeded(0);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatCanLeaveBeforeTheDealReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Left(bool asked)
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.IsSuccess)
                    {
                        if (asked)
                            return Result<int>.Succeeded(0);
                    }

                    return counted;
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AChoiceOfAResultThatDropsTheFailureReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Chosen()
                {
                    var counted = _stock.Count("x");
                    return {|FDW064:counted.IsFailure ? Result<int>.Succeeded(0) : counted|};
                }
            }
            """, Library, Rule);
    }
}
