using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW064 and a received cancel (FDW-6062): a cancel passed up needs nothing more, because every deal the rule accepts keeps it a cancel
/// (<c>return</c>, <c>PassUp</c>, <c>Caused</c> and <c>WithDetails</c> copy the status; <c>Chain</c> keeps an inner cancel cancelled;
/// <c>ResultTypes.ByCode(r.ResultCode())</c> reaches the option that passes it up). A branch that tests <c>IsCancelled</c> is not a
/// failure branch, so the rule asks nothing of it; a check that lets a cancel through is FDW070's, not this rule's.
/// </summary>
public class ReceivedCancelPassedUpTests : ResultCodeAnalyzerTestBase<ReceivedFailureNotDealtWithAnalyzer>
{
    private const string Rule = ReceivedFailureNotDealtWithAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelPassedUpBesideAFailurePassedUpIsNotReported()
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

                public Result<string> Converted()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return placed.PassUp<string>();
                    }

                    if (placed.IsFailure)
                    {
                        return placed.PassUp<string>();
                    }

                    return Result<string>.Succeeded("placed");
                }

                public Result<string> Dispatched(IOrderOperations orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return ResultTypes.ByCode(placed.ResultCode()).Process<string>(placed, new ResultContext());
                    }

                    if (placed.IsFailure)
                    {
                        return placed.PassUp<string>();
                    }

                    return Result<string>.Succeeded("placed");
                }

                public Result<int> Returned()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return placed;
                    }

                    if (!placed.HasSucceeded(out var value))
                    {
                        return placed;
                    }

                    return Result<int>.Succeeded(value);
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
