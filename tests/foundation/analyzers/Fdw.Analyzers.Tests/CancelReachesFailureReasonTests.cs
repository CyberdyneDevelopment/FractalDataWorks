using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW070's fourth shape (FDW-6644): a read of <c>FailureReason()</c> that FDW057 accepts and a cancel can reach. A cancel is not a success,
/// so it passes <c>!r.IsSuccess</c>, and <c>FailureReason()</c> hands back its message as if it were a failure's reason. What leaves only a
/// failure: <c>r.IsFailure</c> (once a cancel is not a failure, FDW-6067), <c>!r.IsSuccess &amp;&amp; !r.IsCancelled</c>, or an earlier exit on
/// <c>r.IsCancelled</c>. A read with no check at all is FDW057's, not this rule's.
/// </summary>
public class CancelReachesFailureReasonTests : ResultCodeAnalyzerTestBase<CancelPassesCheckAnalyzer>
{
    private const string Rule = CancelPassesCheckAnalyzer.DiagnosticId;

    private const string Header = """
        using Fdw.Results;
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
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReasonReadBehindACheckACancelPassesReports()
    {
        await VerifyWithLibrary(Header + """
                public string NotSuccess()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        return {|FDW070:placed.FailureReason()|}.Message;
                    }

                    return "placed";
                }

                public string Otherwise()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return "placed";
                    }
                    else
                    {
                        return {|FDW070:placed.FailureReason()|}.Message;
                    }
                }

                public string AfterSuccessExit()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsSuccess)
                    {
                        return "placed";
                    }

                    return {|FDW070:placed.FailureReason()|}.Message;
                }

                public string Ternary()
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? "placed" : {|FDW070:placed.FailureReason()|}.Message;
                }

                public string Static()
                {
                    var placed = _orders.Place("x");
                    return placed.IsSuccess ? "placed" : {|FDW070:ResultReasons.FailureReason(placed)|}.Message;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReasonReadOnlyAFailureReachesIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public string Failure()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        return placed.FailureReason().Message;
                    }

                    return "placed";
                }

                public string NotSuccessNorCancel()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess && !placed.IsCancelled)
                    {
                        return placed.FailureReason().Message;
                    }

                    return "placed or cancelled";
                }

                public string AfterTheCancelExits()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return "cancelled";
                    }

                    if (!placed.IsSuccess)
                    {
                        return placed.FailureReason().Message;
                    }

                    return "placed";
                }
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AReasonReadWithNoCheckAtAllIsFdw057sNotThisRules()
    {
        await VerifyWithLibrary(Header + """
                public string Run()
                {
                    var placed = _orders.Place("x");
                    return placed.FailureReason().Message;
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
