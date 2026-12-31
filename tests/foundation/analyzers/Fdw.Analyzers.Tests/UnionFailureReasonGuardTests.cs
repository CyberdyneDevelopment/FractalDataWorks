using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW057 on the result unions (FDW-8212): a union's <c>FailureReason()</c> (ResultReasons) throws for a success as the 1.x reader did, so a read
/// with no check is reported. The guards the move writes prove a result is no success: <c>!x.HasSucceeded(out ...)</c>, an early exit on
/// <c>x.HasSucceeded(out ...)</c>, <c>x.IsFailure</c> and a cancel check, <c>x.IsCancelled</c>. An <c>Unsuccessful</c> holds no success, so its reads need no check.
/// </summary>
public class UnionFailureReasonGuardTests : ResultCodeAnalyzerTestBase<UncheckedFailureReasonAnalyzer>
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionReasonReadWithNoCheckIsReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Reader
            {
                public object Valued(Result<string> read) => {|FDW057:read.FailureReason()|};

                public object Plain(Result read) => {|FDW057:read.FailureReason()|};

                public object NotCancelled(Result read) => !read.IsCancelled ? {|FDW057:read.FailureReason()|} : "done";

                public object NotMissing(Result<int> read) => read.IsNone ? {|FDW057:read.FailureReason()|} : "done";

                public object Through(Result<string> read) => {|FDW057:ResultReasons.FailureReason(read)|};
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionReasonReadBehindTheGuardsTheMoveWritesIsNotReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Reader
            {
                public object Guarded(Result<string> read)
                {
                    if (!read.HasSucceeded(out var value))
                    {
                        return read.FailureReason();
                    }

                    return value!;
                }

                public object Exited(Result<string> read)
                {
                    if (read.HasSucceeded(out var value))
                    {
                        return value!;
                    }

                    return read.FailureReason();
                }

                public object Discarded(Result read) => read.IsSuccess ? "done" : read.FailureReason();

                public object Cancelled(Result read) => read.IsCancelled ? read.FailureReason() : "done";

                public object Failed(Result<int> read) => read.IsFailure ? read.FailureReason() : "done";

                public object FromUnsuccessful(Unsuccessful read) => read.FailureReason();
            }
            """);
    }
}
