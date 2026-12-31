using System.Threading.Tasks;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// FDW066 (FDW-5476): a method that returns a result declares the result codes it can return. Compiled against the real Fdw
/// assemblies.
/// </summary>
public class UndeclaredResultCodesAnalyzerTests : ResultCodeAnalyzerTestBase<UndeclaredResultCodesAnalyzer>
{
    private const string Rule = UndeclaredResultCodesAnalyzer.DiagnosticId;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ResultReturningMethodWithoutAListReports()
    {
        await Verify("""
            using Fdw.Results;

            public class Service
            {
                public Result {|FDW066:Run|}() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task TaskOfResultWithoutAListReports()
    {
        await Verify("""
            using System.Threading.Tasks;
            using Fdw.Results;

            public class Service
            {
                public Task<Result<int>> {|FDW066:Count|}() => Task.FromResult(Result<int>.Succeeded(1));
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task InterfaceMemberAndImplementationEachStateTheirOwnList()
    {
        await Verify("""
            using Fdw.Results;

            public interface IRunner
            {
                Result {|FDW066:Run|}();

                [ReturnsResultCodes(21001)]
                Result Stop();
            }

            public class Runner : IRunner
            {
                public Result {|FDW066:Run|}() => Result.Succeeded();

                [ReturnsResultCodes(21001)]
                public Result Stop() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task DeclaredListRangeAndClassDefaultAreNotReported()
    {
        await Verify("""
            using Fdw.Results;

            public class Single
            {
                [ReturnsResultCodes(21001, 22001)]
                public Result Run() => Result.Succeeded();

                [ReturnsResultCodes]
                public Result NeverFails() => Result.Succeeded();
            }

            public class Ranged
            {
                [ReturnsResultCodeRange(20000, 29999)]
                public Result Run() => Result.Succeeded();
            }

            [ReturnsResultCodes(21001)]
            public class Defaulted
            {
                public Result Run() => Result.Succeeded();

                public Result<int> Count() => Result<int>.Succeeded(1);
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task MethodsThatReturnNoResultAreNotReported()
    {
        await Verify("""
            using System.Threading.Tasks;
            using Fdw.Results;

            public class Service
            {
                public void Run() { }

                public string Name() => "name";

                public Task Wait() => Task.CompletedTask;

                public Result Failed { get; } = Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task WhatACaseOfTheUnionsHandsOnBehindThemIsNotReported()
    {
        await Verify("""
            namespace Fdw.Results;

            internal interface IResultCase
            {
                Result ToResult();
            }

            internal interface IValueCase : IResultCase
            {
                Result WithNoValue();
            }

            public sealed class Held : IValueCase
            {
                Result IResultCase.ToResult() => Kept();

                Result IValueCase.WithNoValue() => Result.Succeeded();

                public Result {|FDW066:Combined|}() => Result.Succeeded();

                private static Result Kept() => Result.Succeeded();
            }

            internal sealed class NotACase
            {
                internal Result {|FDW066:Run|}() => Result.Succeeded();
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Analyzer")]
    public async Task ChainAndAsAreKnownByWhatTheyAreAndNotReported()
    {
        // The two types stand in for the framework's own: a type of the source is the one a compilation finds first by its name.
        await Verify("""
            namespace Fdw.Results
            {
                public sealed class Failure
                {
                    public Failure Chain(int code) => Chained();

                    public static Failure {|FDW066:Combine|}() => new Failure();

                    private Failure Chained() => this;
                }

                public static class ResultConversions
                {
                    public static Result<TOther> As<T, TOther>(this Result<T> result) => result.PassUp<TOther>();
                }
            }

            namespace Orders
            {
                public static class ResultConversions
                {
                    public static Fdw.Results.Result {|FDW066:As|}() => Fdw.Results.Result.Succeeded();
                }
            }
            """, Rule);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public async Task NothingIsReportedWhereTheRuleIsOffAndTheRepositoryTurnsItOn()
    {
        await VerifyOnInTheRepository("""
            using Fdw.Results;

            public class Service
            {
                public Result {|FDW066:Run|}() => Result.Succeeded();
            }
            """, null, Rule);
    }
}
