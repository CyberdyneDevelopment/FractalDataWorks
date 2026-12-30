using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW013 after FDW-5476: a failure passed up, or handed to ResultTypes, after a success check is dealt with. Compiled against the real Fdw assemblies, with the callee in an assembly of its own.
/// </summary>
public class PassUpAfterSuccessBranchTests : ResultCodeAnalyzerTestBase<UnhandledFailurePathAnalyzer>
{
    private const string Header = """
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        public class Service
        {
            private int _count;

            private readonly IOrderService _orders;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task FailurePassedUpOrHandedToResultTypesAfterTheSuccessBranchIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> PassUp()
                {
                    var result = _orders.Place("x");
                    if (result.IsSuccess)
                    {
                        _count++;
                    }

                    return result.PassUp<string>();
                }

                public Result<string> HandedToResultTypes(IOrderOperations orders)
                {
                    var result = orders.Place("x");
                    if (result.IsSuccess)
                    {
                        _count++;
                    }

                    return ResultTypes.ByCode(result.FailureResultCode()).Process<string>(result, new ResultContext());
                }

                public Result<int> Returned()
                {
                    var result = _orders.Place("x");
                    if (result.IsSuccess)
                    {
                        _count++;
                    }

                    return result;
                }
            }
            """, ResultCodeSources.Library);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task NewFailureThatDropsTheCauseAfterTheSuccessBranchStillReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> Name(ILogger logger)
                {
                    var result = _orders.Place("x");
                    {|FDW013:if|} (result.IsSuccess)
                    {
                        _count++;
                    }

                    return new Result<string>(Failure.From(OrderLog.Refused(logger)));
                }
            }
            """, ResultCodeSources.Library);
    }
}
