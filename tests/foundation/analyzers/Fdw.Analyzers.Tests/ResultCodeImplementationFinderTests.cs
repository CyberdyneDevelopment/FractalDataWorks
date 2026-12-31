using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The solver counts every implementation of a contract member the solution holds, however the implementation is written (FDW-5806, found
/// in whole-solution run 8): IConfigurationWriteParticipant and IConfigurationSupersedeParticipant showed no implementation although
/// ImplementationProviderBase implements both explicitly, through a generic base class and a derived generic interface.
/// </summary>
public sealed class ResultCodeImplementationFinderTests : IDisposable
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
    public async Task AnImplicitImplementationOfAGenericInterfaceMemberIsCounted()
    {
        var root = await Root("""
            public interface IWriter<T>
            {
                Result<int> Save(ILogger logger);
            }

            public class Writer<T> : IWriter<T>
            {
                public Result<int> Save(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, "IWriter");

        Assert.Equal(1, root.Implementations);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnExplicitImplementationOfAGenericInterfaceMemberIsCounted()
    {
        var root = await Root("""
            public interface IWriter<T>
            {
                Result<int> Save(ILogger logger);
            }

            public class Writer<T> : IWriter<T>
            {
                Result<int> IWriter<T>.Save(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """, "IWriter");

        Assert.Equal(1, root.Implementations);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public async Task AnExplicitImplementationInAGenericBaseThroughADerivedGenericInterfaceIsCounted()
    {
        var root = await Root("""
            internal interface IParticipant<T>
            {
                Result<int> Save(ILogger logger);
            }

            internal interface IRetiring<T> : IParticipant<T>
            {
                Result<int> Retire(ILogger logger);
            }

            public abstract class ProviderBase<TConfiguration, TContract> : IRetiring<TContract>
            {
                Result<int> IParticipant<TContract>.Save(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));

                Result<int> IRetiring<TContract>.Retire(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
            }
            """, "IParticipant");

        Assert.Equal(1, root.Implementations);
    }

    // Prints the run's members and returns the interface's own Save member (an explicit implementation's name carries the interface name too, so the kind picks it); Implementations is how many implementations the solve found.
    private async Task<ResultCodeFixMember> Root(string source, string interfaceName)
    {
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var solution = await SolverFixture.Build(
            workspace,
            ("Library", "Library", ResultCodeSources.Library),
            ("Codes", "Codes", ResultCodeBandTests.Codes),
            ("App", "App", ResultCodeSolverTests.Header + source));
        var members = await SolverFixture.Members(solution, ContractMemberPolicy.Print);
        return members.Single(member => member.Kind == ResultCodeFixMemberKind.Interface && member.Name.Contains(interfaceName + "<", StringComparison.Ordinal) && member.Name.Contains(".Save(", StringComparison.Ordinal));
    }
}
