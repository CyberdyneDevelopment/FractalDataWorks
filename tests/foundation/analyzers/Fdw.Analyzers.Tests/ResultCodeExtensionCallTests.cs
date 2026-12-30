using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A call to an extension method is read in its reduced form (<c>gateway.Run(logger, 2)</c> for <c>Run(this IGateway, ILogger, int)</c>), whose
/// documentation id differs from the static method's. The solver finds a callee by that id, so a caller of an extension method stayed
/// blocked in the first pass and became derivable only in the second: whole-solution run 9 stopped on it (exit 5, FDW-5806).
/// </summary>
public sealed class ResultCodeExtensionCallTests : IDisposable
{
    private const string Range = "[ReturnsResultCodeRange(20000, 29999)]";

    private readonly List<AdhocWorkspace> _workspaces = [];

    public void Dispose()
    {
        foreach (var workspace in _workspaces)
        {
            workspace.Dispose();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAnExtensionMethodIsSolvedInTheSamePassAsTheExtensionMethod()
    {
        var text = await Fixed("""
            public interface IGateway
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Run(ILogger logger);
            }

            public static class GatewayExtensions
            {
                public static Result<int> Repeat(this IGateway gateway, ILogger logger, int times) => gateway.Run(logger);
            }

            public class Caller
            {
                public Result<int> Go(IGateway gateway, ILogger logger) => gateway.Repeat(logger, 2);
            }
            """);

        Assert.Equal(3, ResultCodeSolverTests.Count(text, Range));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAGenericExtensionMethodIsSolvedInTheSamePassAsTheExtensionMethod()
    {
        var text = await Fixed("""
            public interface IGateway
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Run(ILogger logger);
            }

            public static class GatewayExtensions
            {
                public static Result<int> Fetch<T>(this IGateway gateway, ILogger logger) => gateway.Run(logger);
            }

            public class Caller
            {
                public Result<int> Go(IGateway gateway, ILogger logger) => gateway.Fetch<string>(logger);
            }
            """);

        Assert.Equal(3, ResultCodeSolverTests.Count(text, Range));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnExtensionMethodCalledInItsStaticFormIsTheSameMemberAsInItsReducedForm()
    {
        var text = await Fixed("""
            public interface IGateway
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Run(ILogger logger);
            }

            public static class GatewayExtensions
            {
                public static Result<int> Repeat(this IGateway gateway, ILogger logger, int times) => gateway.Run(logger);
            }

            public class Caller
            {
                public Result<int> Reduced(IGateway gateway, ILogger logger) => gateway.Repeat(logger, 2);

                public Result<int> Static(IGateway gateway, ILogger logger) => GatewayExtensions.Repeat(gateway, logger, 2);
            }
            """);

        Assert.Equal(4, ResultCodeSolverTests.Count(text, Range));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CodeFix")]
    public async Task ACallerOfAnExtensionBlockMemberIsSolvedInTheSamePassAsTheMember()
    {
        var text = await Fixed("""
            public interface IGateway
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Run(ILogger logger);
            }

            public static class GatewayExtensions
            {
                extension(IGateway gateway)
                {
                    public Result<int> Repeat(ILogger logger, int times) => gateway.Run(logger);
                }
            }

            public class Caller
            {
                public Result<int> Go(IGateway gateway, ILogger logger) => gateway.Repeat(logger, 2);
            }
            """);

        Assert.Equal(3, ResultCodeSolverTests.Count(text, Range));
    }

    private async Task<string> Fixed(string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", ResultCodeSolverTests.Header + source));
        var changed = await ResultCodeSolverTests.FixAll(solution, TestContext.Current.CancellationToken);
        return await SolverFixture.TextOf(changed, "App");
    }
}
