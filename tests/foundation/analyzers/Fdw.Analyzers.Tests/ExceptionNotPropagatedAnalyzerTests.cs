using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW014: a catch in a member that returns a result carries the exception in what it returns, or throws it again.
/// </summary>
public class ExceptionNotPropagatedAnalyzerTests : ResultCodeAnalyzerTestBase<ExceptionNotPropagatedAnalyzer>
{
    private const string Rule = ExceptionNotPropagatedAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACatchThatCarriesOrRethrowsTheExceptionIsNotReported()
    {
        await Verify("""
            using System;
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result AsAFailure()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (Exception ex)
                    {
                        return new Result(Failure.From(new GenericMessage(ex.Message)));
                    }
                }

                public Result Rethrown()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                        throw;
                    }
                }

                public Result Chained()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (Exception ex)
                    {
                        return new Result(Failure.From(new GenericMessage(ex.Message)).Chain(null));
                    }
                }

                public Result<int> AsASuccessWithAMessage()
                {
                    try
                    {
                        Work();
                        return Result<int>.Succeeded(42);
                    }
                    catch (Exception ex)
                    {
                        return Result<int>.Succeeded(0, new GenericMessage(ex.Message));
                    }
                }

                private static void Work() => throw new InvalidOperationException("x");
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACatchInAMemberThatReturnsNoResultIsNotReported()
    {
        await Verify("""
            using System;

            public class Test
            {
                public void Run()
                {
                    try
                    {
                        Console.WriteLine("ok");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACatchThatDropsTheExceptionReports()
    {
        await Verify("""
            using System;
            using Fdw.Messages;
            using Fdw.Results;

            public class Test
            {
                public Result WithNoReturn()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    {|FDW014:catch|} (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }

                    return Result.Succeeded();
                }

                public Result<int> WithAValueAlone()
                {
                    try
                    {
                        Work();
                        return Result<int>.Succeeded(42);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                        {|FDW014:return Result<int>.Succeeded(0);|}
                    }
                }

                public Result WithABareSuccess()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                        {|FDW014:return Result.Succeeded();|}
                    }
                }

                private static void Work() => throw new InvalidOperationException("x");
            }
            """, Rule);
    }
}
