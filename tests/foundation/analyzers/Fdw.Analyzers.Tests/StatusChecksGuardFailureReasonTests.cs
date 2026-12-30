using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW057 after FDW-7798: <c>x.IsFailure</c> and <c>x.IsSuccess</c> are checks of <c>x</c>, as FDW070 already reads them
/// (FDW-6674). A FailureReason() read inside <c>if (x.IsFailure)</c>, the failure check the 2.0 readers write (FDW-6064), was
/// reported because the guard was read as a check of <c>x.Status</c> (build list r300). Compiled against the real Fdw assemblies, with
/// the callee in an assembly of its own.
/// </summary>
public class StatusChecksGuardFailureReasonTests : ResultCodeAnalyzerTestBase<UncheckedFailureReasonAnalyzer>
{
    private const string Header = """
        using System.Collections.Generic;
        using Fdw.Results;
        using Orders;

        public class Service
        {
            private readonly List<string> _reasons = new List<string>();

            private readonly IOrderService _orders;

            public Service(IOrderService orders)
            {
                _orders = orders;
            }

        """;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadBehindAStatusFailureCheckIsSilent()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> InTheBranch()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        _reasons.Add(placed.FailureReason().Message);
                        return placed;
                    }

                    return placed;
                }

                public string InTheArm()
                {
                    var placed = _orders.Place("x");
                    return placed.IsFailure ? placed.FailureReason().Message : string.Empty;
                }

                public string AfterAStatusSuccessExit()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return string.Empty;
                    }

                    return placed.FailureReason().Message;
                }
            }
            """, ResultCodeSources.Library);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReadBehindAStatusSuccessCheckStillReports()
    {
        await VerifyWithLibrary(Header + """
                public string InTheSuccessBranch()
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? {|FDW057:placed.FailureReason()|}.Message : string.Empty;
                }
            }
            """, ResultCodeSources.Library);
    }
}
