using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW070's reason shape on the result unions (FDW-8212): a cancel answers no to <c>HasSucceeded</c>, so <c>!x.HasSucceeded(out ...)</c> lets a
/// cancel reach <c>FailureReason()</c>, which hands back its cancel message as if it were a failure's reason. <c>x.IsFailure</c>, or
/// <c>x.IsCancelled</c> checked as well, leaves no cancel; a read inside <c>if (x.IsCancelled)</c> knows it reads a cancel.
/// </summary>
public class UnionCancelReachesFailureReasonTests : ResultCodeAnalyzerTestBase<CancelPassesCheckAnalyzer>
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionReasonReadBehindHasSucceededReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Reader
            {
                public string NotSucceeded(Result<string> read)
                {
                    if (!read.HasSucceeded(out var value))
                    {
                        return {|FDW070:read.FailureReason()|}.Message;
                    }

                    return value!;
                }
            }
            """);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task AUnionReasonReadThatLeavesNoCancelDoesNotReport()
    {
        await Verify("""
            using Fdw.Results;

            public class Reader
            {
                public string Failed(Result<string> read) => read.IsFailure ? read.FailureReason().Message : "done";

                public string NotCancelled(Result<string> read)
                {
                    if (!read.HasSucceeded(out var value) && !read.IsCancelled)
                    {
                        return read.FailureReason().Message;
                    }

                    return value!;
                }

                public string Cancelled(Result<string> read) => read.IsCancelled ? read.FailureReason().Message : "done";
            }
            """);
    }
}
