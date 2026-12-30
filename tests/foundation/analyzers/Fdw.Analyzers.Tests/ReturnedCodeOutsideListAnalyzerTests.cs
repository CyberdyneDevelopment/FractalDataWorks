using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW065 (FDW-5476): a method returns only the result codes it declared, and an override or implementation declares none its base
/// or interface member does not. Compiled against the real Fdw assemblies, with the callee in an assembly of its own.
/// </summary>
public class ReturnedCodeOutsideListAnalyzerTests : ResultCodeAnalyzerTestBase<ReturnedCodeOutsideListAnalyzer>
{
    private const string Rule = ReturnedCodeOutsideListAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailureWhoseMessageCodeIsOutsideTheListReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(ILogger logger) => {|FDW065:new Result<int>(Failure.From(OrderLog.Missing(logger)))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailureWhoseMessageCodeIsInsideTheListOrRangeIsNotReported()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result<int> Place(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));

                [ReturnsResultCodeRange(20000, 29999)]
                public Result<int> Ranged(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                [ReturnsResultCodes(21001)]
                public Result<int> Succeeds() => Result<int>.Succeeded(1);
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ResultPassedUpFromAnotherAssemblyCarriesTheCalleesDeclaredList()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                private readonly IOrderService _orders;

                public Service(IOrderService orders)
                {
                    _orders = orders;
                }

                [ReturnsResultCodes(21001)]
                public Result<int> Place()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return {|FDW065:result|};
                    return Result<int>.Succeeded(1);
                }

                [ReturnsResultCodes(21001, 22001, 91010)]
                public Result<string> Label()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return result.PassUp<string>();
                    return Result<string>.Succeeded("x");
                }

                [ReturnsResultCodes(21001)]
                public Result<string> Narrow()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return {|FDW065:result.PassUp<string>()|};
                    return Result<string>.Succeeded("x");
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ImplementationDeclaringACodeItsInterfaceMemberDoesNotReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Wide : IOrderService
            {
                [ReturnsResultCodes(21001, 23001)]
                public Result<int> {|FDW065:Place|}(string name) => Result<int>.Succeeded(1);

                [ReturnsResultCodes(160001)]
                public Result<int> Weird() => Result<int>.Succeeded(1);

                [ReturnsResultCodes]
                public Result<int> Undeclared() => Result<int>.Succeeded(1);
            }

            public class Narrow : IOrderService
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(string name) => Result<int>.Succeeded(1);

                [ReturnsResultCodes(160001)]
                public Result<int> Weird() => Result<int>.Succeeded(1);

                [ReturnsResultCodes]
                public Result<int> Undeclared() => Result<int>.Succeeded(1);
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task OverrideDeclaringACodeItsBaseMemberDoesNotReports()
    {
        await Verify("""
            using Fdw.Results;

            public abstract class Base
            {
                [ReturnsResultCodes(21001)]
                public abstract Result Run();
            }

            public class Wide : Base
            {
                [ReturnsResultCodes(21001, 22001)]
                public override Result {|FDW065:Run|}() => Result.Succeeded();
            }

            public class Narrow : Base
            {
                [ReturnsResultCodes(21001)]
                public override Result Run() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task HandingBackWhatWasReceivedIsOnlyAllowedWhereTheInterfaceMemberDoesSo()
    {
        await Verify("""
            using Fdw.Results;

            public interface IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                Result<int> Handle(Result received);

                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(received))]
                Result<int> PassUp(Result received);
            }

            public class Handler : IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(received))]
                public Result<int> {|FDW065:Handle|}(Result received) => received.PassUp<int>();

                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(received))]
                public Result<int> PassUp(Result received) => received.PassUp<int>();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANamedParameterIsComparedByItsPositionAndNotByItsName()
    {
        await Verify("""
            using Fdw.Results;

            public interface IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(received))]
                Result<int> Handle(Result received, Result other);
            }

            public class Renamed : IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(first))]
                public Result<int> Handle(Result first, Result other) => first.PassUp<int>();
            }

            public class OtherPosition : IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                [ReturnsCodesOfArgument(nameof(other))]
                public Result<int> {|FDW065:Handle|}(Result received, Result other) => other.PassUp<int>();
            }

            public class NamesNothing : IHandler
            {
                [ReturnsResultCodes(21001, 91010)]
                public Result<int> Handle(Result received, Result other) => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task DispatchThroughResultTypesCarriesTheInterfaceListAndTheCodesOfTheResultHandedToIt()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                private readonly IOrderOperations _orders;

                public Service(IOrderOperations orders)
                {
                    _orders = orders;
                }

                [ReturnsResultCodes(21001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                public Result<int> Missing22001()
                {
                    var result = _orders.Place("x");
                    if (result.IsFailure)
                        return {|FDW065:ResultTypes.ByCode(result.FailureResultCode()).Process<int>(result, new ResultContext())|};
                    return Result<int>.Succeeded(1);
                }

                [ReturnsResultCodes(21001, 22001, SuccessPassedUp.ResultCode, NoResultCodeDeclared.ResultCode, NoResultTypeForCode.ResultCode, NotACancelledResult.ResultCode)]
                public Result<int> Complete()
                {
                    var result = _orders.Place("x");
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
    public async Task RangeThatEndsBeforeItStartsReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                [{|FDW065:ReturnsResultCodeRange(22000, 21000)|}]
                public Result Run() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ReturnsThatCannotBeFollowedAreNotReported()
    {
        await VerifyWithLibrary("""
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

                [ReturnsResultCodes(21001)]
                public Result<int> MessageWithoutACode(ILogger logger) => new Result<int>(Failure.From(OrderLog.Silent(logger)));

                [ReturnsResultCodes(21001)]
                public Result<int> CalleeThatDeclaresNothing() => _orders.Undeclared();

                [ReturnsResultCodes(21001)]
                public Result<int> Parameter(Result<int> given) => given;
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task NothingIsReportedWhereTheRuleIsOffAndTheRepositoryTurnsItOn()
    {
        await VerifyOnInTheRepository("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(ILogger logger) => {|FDW065:new Result<int>(Failure.From(OrderLog.Missing(logger)))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionRetypedWithAsCarriesTheReceiversCodes()
    {
        // FDW-8863: As re-types a union whole and declares nothing, so a method that returns it returns the receiver's codes.
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                private readonly IOrderOperations _orders;

                public Service(IOrderOperations orders)
                {
                    _orders = orders;
                }

                [ReturnsResultCodes(21001, 22001)]
                public Result<object> Labelled() => _orders.Label("x").As<string, object>();

                [ReturnsResultCodes(21001)]
                public Result<object> Narrow() => {|FDW065:_orders.Label("x").As<string, object>()|};
            }
            """, ResultCodeSources.Library, Rule);
    }
}
