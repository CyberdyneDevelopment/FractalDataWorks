using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW015 (FDW-8868): <c>Failure.From</c> built from another result's messages or its failure reason breaks its
/// chain; a union passes a result up with PassUp, WithoutValue or Caused.
/// </summary>
public class BrokenResultChainUnionTests : ResultCodeAnalyzerTestBase<BrokenResultChainAnalyzer>
{
    private const string Rule = BrokenResultChainAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionFailureBuiltFromAnotherResultsPartsReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result FromMessages(Result<int> made) => new Result({|FDW015:Failure.From(made.Messages)|});

                public Result FromReason(Result<int> made) => new Result({|FDW015:Failure.From(made.FailureReason())|});
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionPassedUpOrAFailureOfItsOwnIsNotReported()
    {
        await Verify("""
            using Fdw.Messages;
            using Fdw.Results;

            public class Service
            {
                public Result Passed(Result<int> made) => made.WithoutValue();

                public Result<string> Converted(Result<int> made) => made.PassUp<string>();

                public Result Own() => new Result(Failure.From(new GenericMessage("refused")));
            }
            """, Rule);
    }
}
