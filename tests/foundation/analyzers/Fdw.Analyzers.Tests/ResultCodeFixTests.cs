using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The result-code fix (FDW-5478): it writes the dispatch through ResultTypes at a failure branch and adds what the dispatch carries to
/// the method's declared list, adds the codes a return carries to the list, and writes the list of a method that declares none. Each test
/// applies the fix and Fix All and compiles the result against the real Fdw assemblies.
/// </summary>
public class ResultCodeFixTests
{
    // The codes a dispatch through ResultTypes carries beyond what it is handed, as named constants so a renumbering changes no test: the
    // list of IResultType.Process, which holds every option's list, CancelledResultType's NotACancelledResult among them (FDW-6060).
    private const string DispatchExtras = "SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode";

    private const string Preamble = """
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public class SERVICE
        {
            private readonly IOrderOperations _orders;

            public SERVICE(IOrderOperations orders)
            {
                _orders = orders;
            }

        """;

    private static string Service(string name, string body) => Preamble.Replace("SERVICE", name, System.StringComparison.Ordinal) + body;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ThenBranchBecomesTheDispatchAndItsMessageIsKeptAsTheContext()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders1", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        {|FDW064:if|} (result.IsFailure)
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                        return result.PassUp<int>();
                    }
                }
                """),
            Service("Orders1", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode, 22001)]
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        if (result.IsFailure)
                            return ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Refused(logger)));
                        return result.PassUp<int>();
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AReceivedResultWithAValueIsHandedToTheDispatchWithoutItsValue()
    {
        // FDW-8863: ResultCode() and Process take a Result, so a received Result<T> written as it is did not compile.
        await ResultCodeFixHarness.Verify(
            Service("Orders1", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                    public Result<int> Count(ILogger logger)
                    {
                        var label = _orders.Label("x");
                        {|FDW064:if|} (label.IsFailure)
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                        return label.PassUp<int>();
                    }
                }
                """),
            Service("Orders1", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode, 22001)]
                    public Result<int> Count(ILogger logger)
                    {
                        var label = _orders.Label("x");
                        if (label.IsFailure)
                            return ResultTypes.ByCode(label.WithoutValue().ResultCode()).Process<int>(label.WithoutValue(), new ResultContext(OrderLog.Refused(logger)));
                        return label.PassUp<int>();
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ElseBranchOfAMethodWithoutAListBecomesTheDispatchAndTheListIsLeftAlone()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders2", """
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        {|FDW064:if|} (result.IsSuccess)
                            return Result<int>.Succeeded(1);
                        else
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    }
                }
                """),
            Service("Orders2", """
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        if (result.IsSuccess)
                            return Result<int>.Succeeded(1);
                        else
                            return ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Refused(logger)));
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ArmOfAConditionalBecomesTheDispatch()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders3", """
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        return {|FDW064:result.IsSuccess ? Result<int>.Succeeded(1) : new Result<int>(Failure.From(OrderLog.Refused(logger)))|};
                    }
                }
                """),
            Service("Orders3", """
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        return result.IsSuccess ? Result<int>.Succeeded(1) : ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Refused(logger)));
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ReturnAfterAGuardThatReturnsOnSuccessBecomesTheDispatch()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders4", """
                    public Result<int> Place(ILogger logger)
                    {
                        var {|FDW064:result|} = _orders.Place("x");
                        if (result.IsSuccess)
                        {
                            return Result<int>.Succeeded(1);
                        }

                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    }
                }
                """),
            Service("Orders4", """
                    public Result<int> Place(ILogger logger)
                    {
                        var result = _orders.Place("x");
                        if (result.IsSuccess)
                        {
                            return Result<int>.Succeeded(1);
                        }

                        return ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Refused(logger)));
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ManySitesInOneMethodWriteTheDispatchEachAndTheListOnce()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders5", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                    public Result<int> Place(ILogger logger)
                    {
                        var first = _orders.Place("a");
                        {|FDW064:if|} (first.IsFailure)
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                        var second = _orders.Place("b");
                        {|FDW064:if|} (second.IsFailure)
                            return new Result<int>(Failure.From(OrderLog.Missing(logger)));
                        return second.PassUp<int>();
                    }
                }
                """),
            Service("Orders5", """
                    [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode, 22001)]
                    public Result<int> Place(ILogger logger)
                    {
                        var first = _orders.Place("a");
                        if (first.IsFailure)
                            return ResultTypes.ByCode(first.ResultCode()).Process<int>(first, new ResultContext(OrderLog.Refused(logger)));
                        var second = _orders.Place("b");
                        if (second.IsFailure)
                            return ResultTypes.ByCode(second.ResultCode()).Process<int>(second, new ResultContext(OrderLog.Missing(logger)));
                        return second.PassUp<int>();
                    }
                }
                """),
            ResultCodeSources.Library,
            "FDW064");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task SitesInSeveralDocumentsOfAProjectAreAllFixed()
    {
        await ResultCodeFixHarness.Verify(
            [
                Service("Orders6", """
                        [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                        public Result<int> Place(ILogger logger)
                        {
                            var result = _orders.Place("x");
                            {|FDW064:if|} (result.IsFailure)
                                return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                            return result.PassUp<int>();
                        }
                    }
                    """),
                Service("Orders7", """
                        [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                        public Result<int> Place(ILogger logger)
                        {
                            var result = _orders.Place("y");
                            {|FDW064:if|} (result.IsFailure)
                                return new Result<int>(Failure.From(OrderLog.Missing(logger)));
                            return result.PassUp<int>();
                        }
                    }
                    """),
            ],
            [
                Service("Orders6", """
                        [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode, 22001)]
                        public Result<int> Place(ILogger logger)
                        {
                            var result = _orders.Place("x");
                            if (result.IsFailure)
                                return ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Refused(logger)));
                            return result.PassUp<int>();
                        }
                    }
                    """),
                Service("Orders7", """
                        [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode, 22001)]
                        public Result<int> Place(ILogger logger)
                        {
                            var result = _orders.Place("y");
                            if (result.IsFailure)
                                return ResultTypes.ByCode(result.ResultCode()).Process<int>(result, new ResultContext(OrderLog.Missing(logger)));
                            return result.PassUp<int>();
                        }
                    }
                    """),
            ],
            ResultCodeSources.Library,
            ["FDW064"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task BranchThatDoesNotEndInAReturnGetsNoFix()
    {
        const string Source = """
            using Fdw.Results;
            using Orders;

            public class Orders8
            {
                private readonly IOrderService _orders;

                public Orders8(IOrderService orders)
                {
                    _orders = orders;
                }

                public Result<int> Place()
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (result.IsFailure)
                    {
                        throw new System.InvalidOperationException();
                    }

                    return result;
                }
            }
            """;

        await ResultCodeFixHarness.VerifyNoFix(Source, ResultCodeSources.Library, "FDW064");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ReturnOutsideTheListAddsItsCodesToTheList()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders9", """
                    [ReturnsResultCodes(21001)]
                    public Result<int> Place(ILogger logger) => {|FDW065:new Result<int>(Failure.From(OrderLog.Missing(logger)))|};
                }
                """),
            Service("Orders9", """
                    [ReturnsResultCodes(21001, 22001)]
                    public Result<int> Place(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
                }
                """),
            ResultCodeSources.Library,
            "FDW065");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task MethodWithoutAListGetsOneWithTheCodesItReturns()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders10", """
                    public Result<int> {|FDW066:Place|}(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """),
            Service("Orders10", """
                    [ReturnsResultCodes(21001)]
                    public Result<int> Place(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
                """),
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task MethodThatFailsWithNoCodeGetsAnEmptyList()
    {
        await ResultCodeFixHarness.Verify(
            Service("Orders11", """
                    public Result<int> {|FDW066:Place|}() => Result<int>.Succeeded(1);
                }
                """),
            Service("Orders11", """
                    [ReturnsResultCodes]
                    public Result<int> Place() => Result<int>.Succeeded(1);
                }
                """),
            ResultCodeSources.Library,
            "FDW066");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task MethodWhoseReturnsCannotBeFollowedGetsNoList()
    {
        const string Source = """
            using Fdw.Results;
            using Orders;

            public class Orders12
            {
                private readonly IOrderService _orders;

                public Orders12(IOrderService orders)
                {
                    _orders = orders;
                }

                public Result<int> {|FDW066:Place|}() => _orders.Undeclared();
            }
            """;

        await ResultCodeFixHarness.VerifyNoFix(Source, ResultCodeSources.Library, "FDW066");
    }
}
