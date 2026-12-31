using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A caller of a member that names parameters in <c>[ReturnsCodesOfArgument]</c> carries the member's list united with what each named
/// argument carries (FDW-5881): a lambda by its returns, a method group by its declared list, a result by its codes. The reading is
/// proved through FDW065, which reports a caller whose declared list lacks a code it can carry. Compiled against the real Fdw assemblies.
/// </summary>
public class ReturnsCodesOfArgumentReadingTests : ResultCodeAnalyzerTestBase<ReturnedCodeOutsideListAnalyzer>
{
    private const string Rule = ReturnedCodeOutsideListAnalyzer.DiagnosticId;

    private const string Header = """
        using System;
        using System.Threading.Tasks;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public static class Runner
        {
            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(run))]
            public static Result<int> Run(Func<Result<int>> run) => run();

            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(run))]
            public static Task<Result<int>> RunTask(Func<Task<Result<int>>> run) => run();

            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(received))]
            public static Result<int> Pass(Result<int> received) => received;

            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(received), nameof(run))]
            public static Result<int> Both(Result<int> received, Func<Result<int>> run) => received.IsSuccess ? run() : received;

            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(first))]
            [ReturnsCodesOfArgument(nameof(second))]
            public static Result<int> Two(Func<Result<int>> first, Func<Result<int>> second) => first().IsSuccess ? second() : first();

            [ReturnsResultCodes(21001)]
            [ReturnsCodesOfArgument(nameof(run))]
            public static Result<int> Keep(Func<Result<int>> run, Func<Result<int>> other) => run();
        }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ALambdaArgumentAddsTheCodesItReturns()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Go(ILogger logger) =>
                    {|FDW065:Runner.Run(() => new Result<int>(Failure.From(OrderLog.Missing(logger))))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACallerWhoseListHoldsTheMembersCodesAndTheLambdasIsNotReported()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result<int> Go(ILogger logger) =>
                    Runner.Run(() => new Result<int>(Failure.From(OrderLog.Missing(logger))));
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ABlockBodiedLambdaAddsTheCodesOfEveryReturn()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Go(ILogger logger, bool first) =>
                    {|FDW065:Runner.Run(() =>
                    {
                        if (first)
                        {
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                        }

                        return new Result<int>(Failure.From(OrderLog.Missing(logger)));
                    })|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnAsyncLambdaAddsTheCodesItReturns()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001)]
                public async Task<Result<int>> Go(ILogger logger)
                {
                    return {|FDW065:await Runner.RunTask(async () =>
                    {
                        await Task.Yield();
                        return new Result<int>(Failure.From(OrderLog.Missing(logger)));
                    })|};
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMethodGroupAddsTheListItsMethodDeclares()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                private readonly ILogger _logger;

                public Caller(ILogger logger)
                {
                    _logger = logger;
                }

                [ReturnsResultCodes(21001)]
                public Result<int> Go() => {|FDW065:Runner.Run(Inner)|};

                [ReturnsResultCodes(22001)]
                private Result<int> Inner() => new Result<int>(Failure.From(OrderLog.Missing(_logger)));
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultArgumentAddsTheCodesItCarries()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                private readonly IOrderService _orders;

                public Caller(IOrderService orders)
                {
                    _orders = orders;
                }

                [ReturnsResultCodes(21001)]
                public Result<int> Go() => {|FDW065:Runner.Pass(_orders.Place("x"))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADelegateAndAResultNamedTogetherAddBothTheirCodes()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                private readonly IOwnRangeService _ranged;

                public Caller(IOwnRangeService ranged)
                {
                    _ranged = ranged;
                }

                [ReturnsResultCodes(21001, 161001, 22001)]
                public Result<int> Go(ILogger logger) =>
                    Runner.Both(_ranged.OwnRange(), () => new Result<int>(Failure.From(OrderLog.Missing(logger))));

                [ReturnsResultCodes(21001, 161001)]
                public Result<int> LacksTheLambdasCode(ILogger logger) =>
                    {|FDW065:Runner.Both(_ranged.OwnRange(), () => new Result<int>(Failure.From(OrderLog.Missing(logger))))|};

                [ReturnsResultCodes(21001, 22001)]
                public Result<int> LacksTheResultsCode(ILogger logger) =>
                    {|FDW065:Runner.Both(_ranged.OwnRange(), () => new Result<int>(Failure.From(OrderLog.Missing(logger))))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TwoAttributesOnOneMemberAddUp()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Go(ILogger logger) =>
                    {|FDW065:Runner.Two(
                        () => new Result<int>(Failure.From(OrderLog.Refused(logger))),
                        () => new Result<int>(Failure.From(OrderLog.Missing(logger))))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnArgumentToAParameterThatIsNotNamedAddsNothing()
    {
        await VerifyWithLibrary(Header + """
            public class Caller
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Go(ILogger logger) =>
                    Runner.Keep(
                        () => new Result<int>(Failure.From(OrderLog.Refused(logger))),
                        () => new Result<int>(Failure.From(OrderLog.Missing(logger))));
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AMemberReturningWhatANamedParameterGivesItIsInsideItsOwnDeclaration()
    {
        await Verify("""
            using System;
            using Fdw.Results;

            public static class Runner
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run), nameof(received))]
                public static Result<int> Run(Func<Result<int>> run, Result<int> received) => received.IsSuccess ? run() : received;
            }
            """, Rule);
    }
}
