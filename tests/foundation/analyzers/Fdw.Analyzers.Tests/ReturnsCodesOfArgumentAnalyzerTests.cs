using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW068 (FDW-5881): a <c>[ReturnsCodesOfArgument]</c> names parameters of its own method that are a result or a delegate returning a
/// result, and names at least one. The rule ships enabled.
/// </summary>
public class ReturnsCodesOfArgumentAnalyzerTests : ResultCodeAnalyzerTestBase<ReturnsCodesOfArgumentAnalyzer>
{
    private const string Rule = ReturnsCodesOfArgumentAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public void TheRuleShipsEnabledAsAnError()
    {
        var descriptor = new ReturnsCodesOfArgumentAnalyzer().SupportedDiagnostics.Single();

        Assert.Equal(Rule, descriptor.Id);
        Assert.True(descriptor.IsEnabledByDefault);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
    }

    // Why the unions (FDW-8212): a 2.0 reader such as ResultReasons.FailureReason(this Result result) returns what the union it is handed
    // carries, so it names that parameter. r627 refused it with FDW068.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultUnionOrAnUnsuccessfulCaseCanBeNamed()
    {
        await Verify("""
            using Fdw.Results;

            public static class Readers
            {
                [ReturnsCodesOfArgument(nameof(result))]
                public static int Plain(Result result) => 0;

                [ReturnsCodesOfArgument(nameof(result))]
                public static int Valued(Result<string> result) => 0;

                [ReturnsCodesOfArgument(nameof(result))]
                public static int OfUnsuccessful(Unsuccessful result) => 0;

                [ReturnsCodesOfArgument(nameof(failure), nameof(cancel))]
                public static int Cases(Failure failure, Cancelled cancel) => 0;
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANameThatIsNotAParameterOfTheMethodReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument({|FDW068:"missing"|})]
                public Result<int> Run(Result<int> received) => received;
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADelegateThatReturnsABooleanIsNeverNamed()
    {
        await Verify("""
            using System;
            using Fdw.Results;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument({|FDW068:nameof(keep)|})]
                public Result<int> Run(Func<bool> keep) => Result<int>.Succeeded(keep() ? 1 : 0);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AParameterThatIsAPlainValueIsNeverNamed()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument({|FDW068:nameof(count)|})]
                public Result<int> Run(int count) => Result<int>.Succeeded(count);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task OnlyTheBadNameOfSeveralReports()
    {
        await Verify("""
            using System;
            using Fdw.Results;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run), {|FDW068:nameof(count)|})]
                public Result<int> Run(Func<Result<int>> run, int count) => count > 0 ? run() : Result<int>.Succeeded(count);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AnAttributeThatNamesNothingReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [{|FDW068:ReturnsCodesOfArgument()|}]
                public Result<int> Run(Result<int> received) => received;
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultADelegateOfAResultAndADelegateOfATaskOfOneAreFollowable()
    {
        await Verify("""
            using System;
            using System.Threading.Tasks;
            using Fdw.Results;

            public delegate Result<int> Step();

            public class Service
            {
                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(received))]
                public Result<int> Pass(Result<int> received) => received;

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run))]
                public Result<int> Run(Func<Result<int>> run) => run();

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run))]
                public Result<int> RunWithInput(Func<int, Result<int>> run) => run(1);

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run))]
                public Task<Result<int>> RunTask(Func<Task<Result<int>>> run) => run();

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(run))]
                public ValueTask<Result<int>> RunValueTask(Func<ValueTask<Result<int>>> run) => run();

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(nameof(step))]
                public Result<int> RunStep(Step step) => step();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANameThatIsAConstantIsReadByItsValue()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                private const string Received = "received";

                [ReturnsResultCodes(21001)]
                [ReturnsCodesOfArgument(Received)]
                public Result<int> Pass(Result<int> received) => received;
            }
            """, Rule);
    }
}
