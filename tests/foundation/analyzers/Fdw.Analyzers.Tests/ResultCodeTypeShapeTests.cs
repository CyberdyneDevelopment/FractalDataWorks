using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The record says what a member's containing type is (FDW-5944): the per-domain files are read by the domain that decides whether a type is a
/// contract or should be sealed, and a class that reads "an interface" misleads it. Four classes of the commands domain were labelled so.
/// </summary>
public sealed class ResultCodeTypeShapeTests : IDisposable
{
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
    public async Task AnInterfaceMemberSaysItsTypeIsAnInterface()
    {
        var member = await Member("IThing.Go", """
            public interface IThing
            {
                Result<int> Go(ILogger logger);
            }
            """);

        Assert.Equal("an interface", member.TypeShape);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnAbstractMemberOfAnAbstractClassSaysItsTypeIsAnAbstractClass()
    {
        var member = await Member("TranslatorBase.Create", """
            public abstract class TranslatorBase
            {
                public abstract Result<int> Create(ILogger logger);
            }
            """);

        Assert.Equal("an abstract class", member.TypeShape);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AVirtualMemberOfAPlainClassSaysItsTypeIsAClassWithVirtualMembers()
    {
        var member = await Member("CommandBase.Expand", """
            public class CommandBase
            {
                public virtual Result<int> Expand(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """);

        Assert.Equal("a class with virtual members", member.TypeShape);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AClassMemberThatFollowsAnInterfaceSaysItsTypeIsAClassNotAnInterface()
    {
        var member = await Member("DataCommandTranslatorBase.Translate", """
            public interface IDataCommandTranslator
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Translate(ILogger logger);
            }

            public abstract class DataCommandTranslatorBase : IDataCommandTranslator
            {
                public abstract Result<int> Translate(ILogger logger);
            }
            """);

        Assert.Equal(ResultCodeFixMemberKind.InterfaceFollower, member.Kind);
        Assert.Equal("an abstract class", member.TypeShape);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AWrittenMemberCarriesTheShapeOfItsTypeToo()
    {
        var member = await Member("DataCommandTranslatorBase.Translate", """
            public interface IDataCommandTranslator
            {
                [ReturnsResultCodeRange(20000, 29999)]
                Result<int> Translate(ILogger logger);
            }

            public abstract class DataCommandTranslatorBase : IDataCommandTranslator
            {
                public abstract Result<int> Translate(ILogger logger);
            }
            """);

        Assert.True(member.Written);
        Assert.Equal("an abstract class", member.TypeShape);
    }

    private async Task<ResultCodeFixMember> Member(string name, string source)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", ResultCodeSolverTests.Header + source));
        return (await SolverFixture.Members(solution, ContractMemberPolicy.Write)).Single(member => member.Name.StartsWith(name + "(", StringComparison.Ordinal) || member.Name.Contains("." + name + "(", StringComparison.Ordinal));
    }
}
