using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The message inside a <c>Failure</c> is followed through a method that makes a message with no number of its own (FDW-6005): its codes are
/// the list it declares on itself, united with what each argument it names in <c>[ReturnsCodesOfArgument]</c> carries. FDW065 holds such a
/// method's own returns inside that list, a <c>null</c> return carrying nothing. Proved through FDW065, which reports only what the reader
/// follows; compiled against the real Fdw assemblies, so <c>NoValueReason</c> and <c>FailureReason</c> are read as Fdw.Results declares them.
/// </summary>
public class MessageHelperReadingTests : ResultCodeAnalyzerTestBase<ReturnedCodeOutsideListAnalyzer>
{
    private const string Rule = ReturnedCodeOutsideListAnalyzer.DiagnosticId;

    private const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;
        using Orders.Checks;

        """;

    // A check in another assembly that picks one of two coded messages, read from metadata as SetBasedColumns.Problem is by the translators.
    private const string Library = ResultCodeSources.Library + """

        namespace Orders.Checks
        {
            public static class OrderChecks
            {
                [ReturnsResultCodes(21001, 22001)]
                public static IGenericMessage Problem(bool first, ILogger logger) => first ? OrderLog.Refused(logger) : OrderLog.Missing(logger);
            }
        }
        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfACheckFromAnotherAssemblyCarriesTheChecksList()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool first, ILogger logger)
                {
                    var problem = OrderChecks.Problem(first, logger);
                    if (problem is not null)
                    {
                        return {|FDW065:new Result<int>(Failure.From(problem))|};
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfTheMessageAPatternMatchedCarriesTheChecksList()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool first, ILogger logger)
                {
                    if (OrderChecks.Problem(first, logger) is { } problem)
                    {
                        return {|FDW065:new Result<int>(Failure.From(problem))|};
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfTheMessageANegatedPatternMatchedCarriesTheChecksList()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool first, ILogger logger)
                {
                    if (OrderChecks.Problem(first, logger) is not { } problem)
                    {
                        return Result<int>.Succeeded(1);
                    }

                    return {|FDW065:new Result<int>(Failure.From(problem))|};
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACallerWhoseListHoldsTheChecksCodesIsNotReported()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result<int> Place(bool first, ILogger logger)
                {
                    var problem = OrderChecks.Problem(first, logger);
                    if (problem is not null)
                    {
                        return new Result<int>(Failure.From(problem));
                    }

                    return Result<int>.Succeeded(1);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckInTheSameAssemblyThatReturnsNullWhenNothingIsWrongIsReadThroughItsList()
    {
        await VerifyWithLibrary("#nullable enable\n" + Header + """
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result<int> Place(bool first, ILogger logger)
                {
                    var problem = Problem(first, logger);
                    if (problem is not null)
                    {
                        return {|FDW065:new Result<int>(Failure.From(problem))|};
                    }

                    return Result<int>.Succeeded(1);
                }

                [ReturnsResultCodes(21001)]
                private static IGenericMessage? Problem(bool first, ILogger logger)
                {
                    if (first)
                    {
                        return OrderLog.Refused(logger);
                    }

                    return null;
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckThatReturnsAMessageOutsideItsOwnListIsReported()
    {
        await VerifyWithLibrary(Header + """
            public static class Checks
            {
                [ReturnsResultCodes(21001)]
                public static IGenericMessage Problem(bool first, bool second, ILogger logger)
                {
                    if (first)
                    {
                        return OrderLog.Refused(logger);
                    }

                    return {|FDW065:second ? OrderLog.Missing(logger) : null|};
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckIsNotGivenTheListOfItsType()
    {
        // Why nothing is reported: the type's list is the default of its members that return a result, so the check declares nothing, its
        // caller cannot be followed, and FDW065 reports only what it follows. Read through the type's list, Place would report.
        await VerifyWithLibrary(Header + """
            [ReturnsResultCodeRange(20000, 99999)]
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result<int> Place(ILogger logger)
                {
                    var problem = Problem(logger);
                    return new Result<int>(Failure.From(problem));
                }

                private static IGenericMessage Problem(ILogger logger) => OrderLog.Refused(logger);
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task NoValueReasonCarriesTheCodesOfItsResultAndItsOwn()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result<int> Place(IOrderService orders)
                {
                    var placed = orders.Place("order");
                    if (!placed.HasSucceeded(out var value))
                    {
                        return {|FDW065:new Result<int>(Failure.From(placed.NoValueReason()))|};
                    }

                    return Result<int>.Succeeded(value);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task NoValueReasonIsNotReportedWhenTheListHoldsEveryCode()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(10010, 21001, 22001, 90001, 90002)]
                public Result<int> Place(IOrderService orders)
                {
                    var placed = orders.Place("order");
                    if (!placed.HasSucceeded(out var value))
                    {
                        return new Result<int>(Failure.From(placed.NoValueReason()));
                    }

                    return Result<int>.Succeeded(value);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailureReasonCarriesTheCodesOfItsResultAndTheUnstatedFailure()
    {
        await VerifyWithLibrary(Header + """
            public class Service
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result Place(IOrderService orders)
                {
                    var placed = orders.Place("order");
                    if (!placed.IsSuccess)
                    {
                        return {|FDW065:new Result(Failure.From(placed.FailureReason()))|};
                    }

                    return Result.Succeeded();
                }
            }
            """, Library, Rule);
    }
}
