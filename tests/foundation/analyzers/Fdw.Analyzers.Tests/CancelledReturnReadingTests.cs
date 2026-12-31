using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The return-code reader follows a return of <c>Cancelled.From(...)</c> as carrying no failure code (FDW-6062): a cancel is not a
/// failure, so a method that can return one declares nothing for it, and the rest of the method's returns are still read. Proved through
/// FDW065, which reports only what the reader follows.
/// </summary>
public class CancelledReturnReadingTests : ResultCodeAnalyzerTestBase<ReturnedCodeOutsideListAnalyzer>
{
    private const string Rule = ReturnedCodeOutsideListAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelBesideAFailureOutsideTheListIsFollowedSoTheFailureReports()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool stopped, ILogger logger) =>
                    {|FDW065:stopped ? new Result<int>(Cancelled.From(OrderLog.Silent(logger))) : new Result<int>(Failure.From(OrderLog.Missing(logger)))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelFromTheCancelledCodeBesideAFailureOutsideTheListIsFollowedToo()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool stopped, ILogger logger) =>
                    {|FDW065:stopped ? Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<int>() : new Result<int>(Failure.From(OrderLog.Missing(logger)))|};
            }
            """, ResultCodeSources.Library, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACancelNeedsNothingInTheList()
    {
        await VerifyWithLibrary("""
            using Fdw.Results;
            using Microsoft.Extensions.Logging;
            using Orders;

            public class Service
            {
                [ReturnsResultCodes]
                public Result Stop(ILogger logger) => new Result(Cancelled.From(OrderLog.Silent(logger)));

                [ReturnsResultCodes(21001)]
                public Result<int> Place(bool stopped, ILogger logger) =>
                    stopped ? new Result<int>(Cancelled.From(OrderLog.Silent(logger))) : new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, ResultCodeSources.Library, Rule);
    }
}
