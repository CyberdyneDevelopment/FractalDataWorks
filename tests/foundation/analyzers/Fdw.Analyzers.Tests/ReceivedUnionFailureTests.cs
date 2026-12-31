using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW064 on the result unions (FDW-8212): a call that returns a union is a received result as one that returns Result is, so after the sweep
/// the rule still follows every call. A failure branch the move writes (<c>if (!x.HasSucceeded(out var v))</c>) must deal with it: return it, or pass
/// it on through the union's own PassUp, WithoutValue, Caused, Chain or WithDetails.
/// </summary>
public class ReceivedUnionFailureTests : ResultCodeAnalyzerTestBase<ReceivedFailureNotDealtWithAnalyzer>
{
    private const string Rule = ReceivedFailureNotDealtWithAnalyzer.DiagnosticId;

    private const string Library = """
        using Fdw.Results;

        namespace Stock
        {
            public interface IStockService
            {
                [ReturnsResultCodes(30001)]
                Result<int> Count(string sku);
            }
        }
        """;

    private const string Header = """
        using Fdw.Results;
        using Stock;

        public class Service
        {
            private readonly IStockService _stock;

            public Service(IStockService stock)
            {
                _stock = stock;
            }

        """;

    // Why a success stands for the new result: the tests compile with the pinned Roslyn 5.3.0, which makes no conversion from a case to a union,
    // implicit or cast (r635, r636), so a factory that returns the union itself is used. Any result that does not carry the received one drops the
    // cause.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionFailureBranchThatDropsTheCauseReports()
    {
        await VerifyWithLibrary(Header + """
                public Result<int> Count()
                {
                    var counted = _stock.Count("x");
                    {|FDW064:if|} (!counted.HasSucceeded(out var count))
                        return Result<int>.Succeeded(0);
                    return Result<int>.Succeeded(count);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionFailurePassedOnThroughItsOwnMembersDoesNotReport()
    {
        await VerifyWithLibrary(Header + """
                public Result<string> Passed()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        return counted.PassUp<string>();
                    return Result<string>.Succeeded(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                public Result Caused()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out _))
                        return counted.Caused(UnstatedFailure.Message()).WithoutValue();
                    return Result.Succeeded();
                }

                public Result<int> Returned()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out var count))
                        return counted;
                    return Result<int>.Succeeded(count + 1);
                }
            }
            """, Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionFailureRetypedWholeWithAsDoesNotReport()
    {
        // FDW-8863: As re-types a union whole, a failure, a cancel or a None staying what it is, so it hands the received result on.
        await VerifyWithLibrary(Header + """
                public Result<object> Count()
                {
                    var counted = _stock.Count("x");
                    if (!counted.HasSucceeded(out _))
                        return counted.As<int, object>();
                    return counted.As<int, object>();
                }
            }
            """, Library, Rule);
    }
}
