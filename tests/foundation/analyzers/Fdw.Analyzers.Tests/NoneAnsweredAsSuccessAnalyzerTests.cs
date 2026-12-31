using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW086 (FDW-8859): a method that answers WithoutValue() where a read gave no value says that its work is done, and is refused.
/// </summary>
public class NoneAnsweredAsSuccessAnalyzerTests : ResultCodeAnalyzerTestBase<NoneAnsweredAsSuccessAnalyzer>
{
    [Theory]
    [InlineData("!r.HasSucceeded(out var v)")]
    [InlineData("!r.HasSucceeded(out var v) || v is null")]
    [InlineData("!r.HasSucceeded(out var v) || v is not { Length: > 0 }")]
    [InlineData("!r.IsSuccess")]
    [InlineData("!(r.IsSuccess)")]
    [InlineData("stop || !r.IsSuccess")]
    [InlineData("!(r.IsSuccess && !stop)")]
    public Task AGuardThatANoneReachesIsReported(string condition) => Verify($$"""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result Save(Result<string> r, bool stop)
            {
                if ({{condition}})
                {
                    return r.{|FDW086:WithoutValue|}();
                }

                return Result.Succeeded();
            }
        }
        """);

    [Fact]
    public Task TheOtherSideOfASuccessCheckIsReported() => Verify("""
        #nullable enable
        using System.Threading.Tasks;
        using Fdw.Results;

        public class Sample
        {
            public Result Exists(Result<string> r) => r.IsSuccess ? Result.Succeeded() : r.{|FDW086:WithoutValue|}();

            public Task<Result> Later(Result<int> r) => Task.FromResult(r.HasSucceeded(out _) ? Result.Succeeded() : r.{|FDW086:WithoutValue|}());

            public Result Otherwise(Result<string> r)
            {
                if (r.HasSucceeded(out var v) && v is not null)
                    return Result.Succeeded();
                else
                    return r.{|FDW086:WithoutValue|}();
            }
        }
        """);

    [Theory]
    [InlineData("r.IsCancelled")]
    [InlineData("r.IsFailure || r.IsCancelled")]
    [InlineData("!r.IsSuccess && !r.IsNone")]
    [InlineData("r.IsSuccess")]
    [InlineData("!other.IsSuccess")]
    public Task AGuardThatLeavesANoneOutIsNotReported(string condition) => Verify($$"""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result Save(Result<string> r, Result<string> other)
            {
                if ({{condition}})
                    return r.WithoutValue();

                return Result.Succeeded();
            }
        }
        """);

    [Fact]
    public Task ANearerCheckThatLeavesANoneOutIsNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result Save(Result<string> r)
            {
                if (!r.HasSucceeded(out _))
                    return r.IsNone ? Result.Succeeded() : r.WithoutValue();

                return Result.Succeeded();
            }
        }
        """);

    [Fact]
    public Task FinishedWorkAndAResultHandedOnAreNotReported() => Verify("""
        #nullable enable
        using Fdw.Results;

        public class Sample
        {
            public Result Done(Result<int> written) => written.WithoutValue();

            public Result Passed(Result<string> r) => r.IsSuccess ? Result.Succeeded() : r.PassUp();

            public Result Handed(Result<string> r) => r.IsSuccess ? Result.Succeeded() : Explained(r.WithoutValue());

            private static Result Explained(Result read) => read;
        }
        """);
}
