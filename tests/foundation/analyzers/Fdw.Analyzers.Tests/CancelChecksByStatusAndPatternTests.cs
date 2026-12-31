using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW070 reads two more checks by what they leave (FDW-6674): the status option's own answer, <c>r.IsFailure</c> (false for a cancel),
/// and the false side of a property pattern (<c>r is { IsSuccess: false }</c> is false only for a success). A check of either kind that leaves no
/// cancel is not reported. A Value read is FDW082's, not this rule's.
/// </summary>
public class CancelChecksByStatusAndPatternTests : ResultCodeAnalyzerTestBase<CancelPassesCheckAnalyzer>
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
    public async Task AReasonReadAfterTheStatusSaysItFailedIsNotReported()
    {
        await VerifyWithLibrary(Header + """
                public string Reason()
                {
                    var placed = _orders.Place("x");
                    if (!placed.IsSuccess)
                    {
                        if (!placed.IsFailure)
                        {
                            return "cancelled";
                        }

                        return placed.FailureReason().Message;
                    }

                    return "placed";
                }

                public string Branch()
                {
                    var placed = _orders.Place("x");
                    if (placed.IsFailure)
                    {
                        return placed.FailureReason().Message;
                    }

                    return "placed or cancelled";
                }
            }
            """, ResultCodeSources.Library, Rule);
    }
}
