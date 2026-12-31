using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW057 (FDW-3580): <c>result.FailureReason()</c> is read only where the result is known not to have succeeded.
/// </summary>
public class UncheckedFailureReasonAnalyzerTests : ResultCodeAnalyzerTestBase<UncheckedFailureReasonAnalyzer>
{
    private const string Rule = UncheckedFailureReasonAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AReadInsideAFailureCheckIsSilent()
    {
        await Verify("""
            using Fdw.Results;

            public class Test
            {
                public string InNegatedSuccess(Result r)
                {
                    if (!r.IsSuccess)
                        return r.FailureReason().Message;
                    return "ok";
                }

                public string InFailure(Result r)
                {
                    if (r.IsFailure)
                    {
                        return r.FailureReason().Message;
                    }

                    return "ok";
                }

                public string InElseOfSuccess(Result r)
                {
                    if (r.IsSuccess)
                        return "ok";
                    else
                        return r.FailureReason().Message;
                }

                public string AfterSuccessExit(Result r)
                {
                    if (r.IsSuccess)
                        return "ok";

                    return r.FailureReason().Message;
                }

                public string InPattern(Result r) => r is { IsSuccess: false } ? r.FailureReason().Message : "ok";

                public string InTernaryElse(Result r) => r.IsSuccess ? "ok" : r.FailureReason().Message;

                public bool InShortCircuitAnd(Result r) => r.IsFailure && r.FailureReason().Message.Length > 0;

                public bool InShortCircuitOr(Result r) => r.IsSuccess || r.FailureReason().Message.Length > 0;

                public string StaticForm(Result r) => r.IsFailure ? ResultReasons.FailureReason(r).Message : "ok";
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task AReadThatMayBeOnASuccessReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Test
            {
                public string Unchecked(Result r) => {|FDW057:r.FailureReason()|}.Message;

                public string BesideAnotherTest(Result<string> r, string text)
                {
                    if (!r.IsSuccess || text is null)
                        return {|FDW057:r.FailureReason()|}.Message;
                    return text;
                }

                public string InSuccess(Result r)
                {
                    if (r.IsSuccess)
                        return {|FDW057:r.FailureReason()|}.Message;
                    return "failed";
                }

                public string AfterFailureExit(Result r)
                {
                    if (!r.IsSuccess)
                        return "failed";

                    return {|FDW057:r.FailureReason()|}.Message;
                }
            }
            """, Rule);
    }
}
