using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW012: a result a call returns is read, handed on or returned. One that is dropped, or kept in a local nothing reads, is reported.
/// </summary>
public class UncheckedResultAnalyzerTests : ResultCodeAnalyzerTestBase<UncheckedResultAnalyzer>
{
    private const string Rule = UncheckedResultAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultReadByItsStateOrItsMessagesIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result Execute() => Result.Succeeded();
            }

            public class Test
            {
                public void ByIsSuccess()
                {
                    var result = new Service().Execute();
                    if (result.IsSuccess) { }
                }

                public void ByIsFailure()
                {
                    var result = new Service().Execute();
                    if (result.IsFailure) { return; }
                }

                public object ByItsMessages()
                {
                    var result = new Service().Execute();
                    return result.Messages;
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultReturnedOrHandedOnIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result Execute() => Result.Succeeded();
            }

            public class Test
            {
                public Result Returned() => new Service().Execute();

                public Result ReturnedByAStatement()
                {
                    var service = new Service();
                    return service.Execute();
                }

                public void HandedOn()
                {
                    var result = new Service().Execute();
                    Handle(result);
                }

                private static void Handle(Result result) { }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACallThatReturnsNoResultIsNotReported()
    {
        await Verify("""
            public class Test
            {
                public void Run()
                {
                    System.Console.WriteLine("hello");
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ADroppedResultReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result Execute() => Result.Succeeded();
            }

            public class Test
            {
                public void Run()
                {
                    var service = new Service();
                    {|FDW012:service.Execute();|}
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AResultKeptInALocalNothingReadsReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result Execute() => Result.Succeeded();
            }

            public class Test
            {
                public void Run()
                {
                    var service = new Service();
                    {|FDW012:var result = service.Execute();|}
                    System.Console.WriteLine("done");
                }
            }
            """, Rule);
    }
}
