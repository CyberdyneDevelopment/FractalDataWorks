using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW013: a check of a success deals with the other path as well: by an else, an exit on the failure, a return in the success branch, or a
/// later check. A success branch that goes on without one is reported.
/// </summary>
public class UnhandledFailurePathAnalyzerTests : ResultCodeAnalyzerTestBase<UnhandledFailurePathAnalyzer>
{
    private const string Rule = UnhandledFailurePathAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AFailurePathThatIsDealtWithIsNotReported()
    {
        await Verify("""
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result ByAnElse(Result result)
                {
                    if (result.IsSuccess)
                    {
                        Use("ok");
                    }
                    else
                    {
                        return Refused();
                    }

                    return Result.Succeeded();
                }

                public Result ByAFailureExit(Result result)
                {
                    if (result.IsFailure)
                    {
                        return Refused();
                    }

                    return Result.Succeeded();
                }

                public Result ByANotSuccessExit(Result result)
                {
                    if (!result.IsSuccess)
                    {
                        return Refused();
                    }

                    return Result.Succeeded();
                }

                public Result ByASuccessBranchThatReturns(Result result)
                {
                    if (result.IsSuccess)
                    {
                        return Result.Succeeded();
                    }

                    return Refused();
                }

                public Result ByALaterCheck(Result result)
                {
                    if (result.IsSuccess)
                    {
                        Use("ok");
                    }

                    if (result.IsFailure)
                    {
                        return Refused();
                    }

                    return Result.Succeeded();
                }

                private static Result Refused() => new Result(Failure.From(new GenericMessage("refused")));

                private static void Use(object value) { }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchThatGoesOnReports()
    {
        await Verify("""
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result Alone(Result result)
                {
                    {|FDW013:if|} (result.IsSuccess)
                    {
                        Use("ok");
                    }

                    return Result.Succeeded();
                }

                public Result<string> InACompoundCondition(Result<string> result)
                {
                    {|FDW013:if|} (result.HasSucceeded(out var text) && text != null)
                    {
                        Use(text);
                    }

                    return Result<string>.Succeeded("done");
                }

                private static Result Refused() => new Result(Failure.From(new GenericMessage("refused")));

                private static void Use(object value) { }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACheckOfSomethingElseIsNotReported()
    {
        await Verify("""
            public class Test
            {
                public void Run(bool ready)
                {
                    if (ready)
                    {
                        System.Console.WriteLine("ok");
                    }
                }
            }
            """, Rule);
    }
}
