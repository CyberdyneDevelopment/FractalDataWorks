using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW015: a failure made from another result's messages, code or details drops that result's chain. The result is passed up, or a code is put
/// in front of it with Chain.
/// </summary>
public class BrokenResultChainAnalyzerTests : ResultCodeAnalyzerTestBase<BrokenResultChainAnalyzer>
{
    private const string Rule = BrokenResultChainAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureOfItsOwnOrAChainOfTheReceivedResultIsNotReported()
    {
        await Verify("""
            using System.Linq;
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result Own()
                {
                    var message = new GenericMessage("error");
                    return new Result(Failure.From(message));
                }

                public Result InPlace() => new Result(Failure.From(new GenericMessage("something went wrong")));

                public Result Chained(Result inner) => inner.IsFailure ? inner.Chain(null) : Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailureMadeFromThePartsOfAnotherResultReports()
    {
        await Verify("""
            using System.Linq;
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result FromItsMessages(Result inner) => new Result({|FDW015:Failure.From(inner.Messages)|});

                public Result FromACopyOfItsMessages(Result inner) => new Result({|FDW015:Failure.From(inner.Messages.ToArray())|});

                public Result FromItsCode(Result inner) => new Result({|FDW015:Failure.From(inner.Code)|});

                public Result WithItsDetails(Result inner, Fdw.Results.Abstractions.IResultCode code) => new Result({|FDW015:Failure.From(code, inner.Details)|});
            }
            """, Rule);
    }
}
