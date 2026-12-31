using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW012 counts a read of <c>IsCancelled</c> as a check of the result (FDW-6062): it asks whether a received result was inspected, and a test
/// of its cancelled state is one. Compiled against the real Fdw assemblies, with the callee in an assembly of its own.
/// </summary>
public class CancelledCheckCountsAsCheckedTests : ResultCodeAnalyzerTestBase<UncheckedResultAnalyzer>
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultTestedOnlyForACancelIsChecked()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public int Run(IOrderService orders)
                {
                    var placed = orders.Place("x");
                    if (placed.IsCancelled)
                    {
                        return 0;
                    }

                    return 1;
                }
            }
            """, ResultCodeSources.Library);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultReadForNothingStillReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Orders;

            public class Service
            {
                public int Run(IOrderService orders)
                {
                    {|FDW012:var placed = orders.Place("x");|}
                    return 1;
                }
            }
            """, ResultCodeSources.Library);
    }
}
