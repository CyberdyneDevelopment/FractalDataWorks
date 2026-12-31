using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW013 on the 2.0 result unions (FDW-8868): <c>if (x.HasSucceeded(out var v))</c> is the unions' success branch, and a union-returning
/// member that drops the other path is reported as one that checks IsSuccess is.
/// </summary>
public class UnhandledFailurePathUnionTests : ResultCodeAnalyzerTestBase<UnhandledFailurePathAnalyzer>
{
    private const string Rule = UnhandledFailurePathAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchOfAUnionWhoseOtherPathIsDroppedReports()
    {
        await Verify("""
            using System.Collections.Generic;
            using Fdw.Results;

            public class Service
            {
                public Result<int> ThroughHasSucceeded(List<int> seen)
                {
                    var made = Make();
                    {|FDW013:if|} (made.HasSucceeded(out var value))
                    {
                        seen.Add(value);
                    }

                    return Result<int>.Succeeded(seen.Count);
                }

                public Result<int> ThroughIsSuccess(List<int> seen)
                {
                    var made = Make();
                    {|FDW013:if|} (made.IsSuccess)
                    {
                        seen.Add(1);
                    }

                    return Result<int>.Succeeded(seen.Count);
                }

                private static Result<int> Make() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ANotSucceededGuardOfAUnionIsNotReported()
    {
        await Verify("""
            using System.Collections.Generic;
            using Fdw.Results;

            public class Service
            {
                public Result<int> Guarded(List<int> seen)
                {
                    var made = Make();
                    if (!made.HasSucceeded(out var value))
                        return made;

                    seen.Add(value);
                    return Result<int>.Succeeded(seen.Count);
                }

                private static Result<int> Make() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ASuccessBranchThatOnlyKeepsTheFirstFailureIsNotReported()
    {
        // FDW-8872, r756: the undo runs of OrganizationFounding and TenantFounding, and the loop of SignInMethodAdmission. The branch assigns
        // only the result it checks, so it keeps the first failure; nothing on the other path is dropped.
        await Verify("""
            using System.Collections.Generic;
            using Fdw.Results;

            public class Service
            {
                public Result Undo(Result cleared, Result removed)
                {
                    var notUndone = Result.Succeeded();
                    if (cleared.IsFailure)
                    {
                        if (notUndone.IsSuccess) notUndone = cleared;
                    }

                    if (removed.IsFailure)
                    {
                        if (notUndone.IsSuccess)
                        {
                            notUndone = removed;
                        }
                    }

                    return notUndone;
                }

                public Result<int> Proving(List<Result<bool>> proofs)
                {
                    var unreadable = Result<bool>.Succeeded(false);
                    var proving = 0;
                    foreach (var proves in proofs)
                    {
                        if (!proves.HasSucceeded(out var provesValue))
                        {
                            if (unreadable.IsSuccess) unreadable = proves;
                        }
                        else if (provesValue)
                            proving++;
                    }

                    return proving == 0 && !unreadable.IsSuccess ? unreadable.PassUp<int>() : Result<int>.Succeeded(proving);
                }
            }
            """, Rule);
    }
}
