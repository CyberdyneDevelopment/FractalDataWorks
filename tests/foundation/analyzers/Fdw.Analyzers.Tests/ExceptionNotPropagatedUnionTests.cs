using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW014 (FDW-8868): a catch in a member that returns a Result or Result&lt;T&gt; carries the exception in what it
/// returns. A union failure, a cancel, a success with a message and a helper that answers a union
/// carry it; a bare success does not.
/// </summary>
public class ExceptionNotPropagatedUnionTests : ResultCodeAnalyzerTestBase<ExceptionNotPropagatedAnalyzer>
{
    private const string Rule = ExceptionNotPropagatedAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACatchInAUnionMemberThatDropsTheExceptionReports()
    {
        await Verify("""
            using System;
            using Fdw.Results;

            public class Service
            {
                private int _count;

                public Result Bare()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException)
                    {
                        {|FDW014:return Result.Succeeded();|}
                    }
                }

                public Result<int> BareValue()
                {
                    try
                    {
                        Work();
                        return Result<int>.Succeeded(1);
                    }
                    catch (InvalidOperationException)
                    {
                        {|FDW014:return Result<int>.Succeeded(0);|}
                    }
                }

                public Result NoReturn()
                {
                    try
                    {
                        Work();
                    }
                    {|FDW014:catch|} (InvalidOperationException)
                    {
                        _count++;
                    }

                    return Result.Succeeded();
                }

                private static void Work() => throw new InvalidOperationException("x");
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ACatchInAUnionMemberThatCarriesTheExceptionIsNotReported()
    {
        await Verify("""
            using System;
            using Fdw.Messages;
            using Fdw.Results;

            public class Service
            {
                public Result AsAFailure()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException ex)
                    {
                        return new Result(Failure.From(new GenericMessage(ex.Message)));
                    }
                }

                public Result<int> AsAValueFailure()
                {
                    try
                    {
                        Work();
                        return Result<int>.Succeeded(1);
                    }
                    catch (InvalidOperationException ex)
                    {
                        return new Result<int>(Failure.From(new GenericMessage(ex.Message)));
                    }
                }

                public Result<int> AsASuccessWithAMessage()
                {
                    try
                    {
                        Work();
                        return Result<int>.Succeeded(1);
                    }
                    catch (InvalidOperationException ex)
                    {
                        return Result<int>.Succeeded(0, new GenericMessage(ex.Message));
                    }
                }

                public Result ThroughAHelper()
                {
                    try
                    {
                        Work();
                        return Result.Succeeded();
                    }
                    catch (InvalidOperationException ex)
                    {
                        return Refused(ex);
                    }
                }

                private static Result Refused(Exception ex) => new Result(Failure.From(new GenericMessage(ex.Message)));

                private static void Work() => throw new InvalidOperationException("x");
            }
            """, Rule);
    }
}
