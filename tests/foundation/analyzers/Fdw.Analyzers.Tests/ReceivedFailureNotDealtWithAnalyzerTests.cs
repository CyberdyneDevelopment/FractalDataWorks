using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW064 (FDW-5476): a failure a method receives is returned, passed up or handed to ResultTypes, and a failure code a callee
/// declares has a ResultTypes option. Compiled against the real Fdw assemblies, with the callee in an assembly of its own.
/// </summary>
public class ReceivedFailureNotDealtWithAnalyzerTests : ResultCodeAnalyzerTestBase<ReceivedFailureNotDealtWithAnalyzer>
{
    private const string Rule = ReceivedFailureNotDealtWithAnalyzer.DiagnosticId;

    private const string Header = """
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public class Service
        {
            private readonly IOrderService _orders;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task NewFailureThatDropsTheCauseReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Place(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (result.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return result;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task BareCheckOfIsSuccessReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Place(ILogger logger)
                {
                    var {|FDW064:result|} = _orders.Place("x");
                    if (result.HasSucceeded(out var value))
                        return Result<int>.Succeeded(value);
                    return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ElseBranchThatDropsTheCauseReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Place(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (result.HasSucceeded(out var value))
                        return Result<int>.Succeeded(value);
                    else
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatAFailureAndANoValueBothEnterReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Then(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (!result.HasSucceeded(out var value) || value == 0)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return Result<int>.Succeeded(value);
                }

                public Result<int> Else(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (result.HasSucceeded(out var value) && value > 0)
                        return Result<int>.Succeeded(value);
                    else
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                }

                public Result<int> Arm(ILogger logger)
                {
                    var result = _orders.Place("x");
                    return {|FDW064:result.HasSucceeded(out var value) && value > 0
                        ? Result<int>.Succeeded(value)
                        : new Result<int>(Failure.From(OrderLog.Refused(logger)))|};
                }

                public Result<int> OneOfTwo()
                {
                    var first = _orders.Place("x");
                    var second = _orders.Place("y");
                    {|FDW064:if|} (!first.IsSuccess || !second.IsSuccess)
                        return first;
                    return second;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchThatAFailureAndANoValueBothEnterIsDealtWith()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> PassedUp()
                {
                    var result = _orders.Place("x");
                    if (!result.HasSucceeded(out var value) || value == 0)
                        return result.PassUp<int>();
                    return Result<int>.Succeeded(value);
                }

                public Result<int> SplitInTwo(ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (!result.HasSucceeded(out var value))
                        return result;
                    if (value == 0)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return Result<int>.Succeeded(value);
                }

                public Result<int> BothOfTwo()
                {
                    var first = _orders.Place("x");
                    var second = _orders.Place("y");
                    if (!first.IsSuccess || !second.IsSuccess)
                        return first.IsSuccess ? second : first;
                    return second;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task ABranchNoFailureCanEnterIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> AfterTheFailureLeft(ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return result;
                    if (!result.HasSucceeded(out var value) || value == 0)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return Result<int>.Succeeded(value);
                }

                public Result<int> InsideTheSuccessBranch(ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (result.HasSucceeded(out var value))
                    {
                        if (!result.IsSuccess || value == 0)
                            return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                        return Result<int>.Succeeded(value);
                    }

                    return result;
                }

                public Result<int> ThenOfASuccess(bool twice)
                {
                    var result = _orders.Place("x");
                    if (result.HasSucceeded(out var value) && twice)
                        return Result<int>.Succeeded(value * 2);
                    return result;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task FailureReturnedOrPassedUpIsDealtWith()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> PassUp()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return result.PassUp<string>();
                    return Result<string>.Succeeded("x");
                }

                public Result<string> Caused(ILogger logger)
                {
                    var result = _orders.Place("x");
                    if (!result.IsSuccess)
                        return result.Caused(OrderLog.Refused(logger)).PassUp<string>();
                    return Result<string>.Succeeded("x");
                }

                public Result<int> Returned()
                {
                    var result = _orders.Place("x");
                    return result;
                }

                public Result<int> ReturnedAfterTheSuccessBranch()
                {
                    var result = _orders.Place("x");
                    if (result.HasSucceeded(out var value))
                    {
                        return Result<int>.Succeeded(value + 1);
                    }

                    return result;
                }

                public Result<int> InAConditional()
                {
                    var result = _orders.Place("x");
                    return result.HasSucceeded(out var value) ? Result<int>.Succeeded(value) : result;
                }

                public Result<string> HandedToResultTypes(IOrderOperations orders)
                {
                    var result = orders.Place("x");
                    if (result.IsFailure)
                        return ResultTypes.ByCode(result.FailureResultCode()).Process<string>(result, new ResultContext());
                    return Result<string>.Succeeded("x");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task CodeWithoutAnOptionReports()
    {
        // 170001 is a canonical code of band 17: no option has that code, and the band options of Fdw.Results are 2 to 15.
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public Result<int> Nowhere(IOwnRangeOperations own)
                {
                    var result = own.Nowhere();
                    if (result.IsFailure)
                        return {|FDW064:ResultTypes.ByCode(result.FailureResultCode()).Process<int>(result, new ResultContext())|};
                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task CodeOfABandWithAnOptionIsCoveredByIt()
    {
        // 21001 is in band 2, which Fdw.Results has an option for.
        await VerifyWithLibrary(Header + """
                public Result<int> Place(IOrderOperations orders)
                {
                    var result = orders.Place("x");
                    if (result.IsFailure)
                        return ResultTypes.ByCode(result.FailureResultCode()).Process<int>(result, new ResultContext());
                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task SingleCodeOptionForACanonicalCodeCoversIt()
    {
        // The library holds [ResultCodeOption(160001)]: 160001 is canonical in band 16, which has no band option.
        await VerifyWithLibrary(Header + """
                public Result<int> Weird(IOrderOperations orders)
                {
                    var result = orders.Weird();
                    if (result.IsFailure)
                        return ResultTypes.ByCode(result.FailureResultCode()).Process<int>(result, new ResultContext());
                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task SingleCodeOptionInAPackagesOwnRangeDoesNotCoverItsCode()
    {
        // The library holds [ResultCodeOption(161001)]: 1001 within band 16 is a package's own range, ByCode cannot tell packages
        // apart by prefix, and band 16 has no band option, so nothing handles the code.
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public Result<int> Own(IOwnRangeOperations own)
                {
                    var result = own.OwnRange();
                    if (result.IsFailure)
                        return {|FDW064:ResultTypes.ByCode(result.FailureResultCode()).Process<int>(result, new ResultContext())|};
                    return Result<int>.Succeeded(1);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task NothingIsReportedInADomainThatHasNotSwitchedTheRuleOn()
    {
        await VerifySwitch(Header + """
                public Result<int> Place(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW064:if|} (result.IsFailure)
                        return new Result<int>(Failure.From(OrderLog.Refused(logger)));
                    return result;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
