using System;
using System.Linq;
using System.Reflection;
using Fdw.CodeFixes;
using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The provisional list of a method is the fix's alone (FDW-5766): the solver of the code fix works out a method's list from the lists it
/// is about to write for its callees, while an analyzer judges the code as it stands, where a callee with no list is unknown. The
/// lookup that lets a callee have a provisional list is compiled only into the code-fix assembly.
/// </summary>
public class ProvisionalListsAreTheFixsOnlyTests
{
    private const string ReturnReader = "Fdw.Analyzers.ResultReturnCodes";

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void NoConstructorOfTheAnalyzersTakesAProvisionalLookup()
    {
        var reader = typeof(UndeclaredResultCodesAnalyzer).Assembly.GetType(ReturnReader);
        Assert.NotNull(reader);
        Assert.Empty(LookupConstructors(reader));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CodeFix")]
    public void TheCodeFixAssemblyHasExactlyOneConstructorThatTakesIt()
    {
        var reader = typeof(ResultCodeFixProvider).Assembly.GetType(ReturnReader);
        Assert.NotNull(reader);
        Assert.Single(LookupConstructors(reader));
    }

    private static ConstructorInfo[] LookupConstructors(Type reader) =>
        reader.GetConstructors(Any)
            .Where(constructor => constructor.GetParameters().Any(parameter =>
                parameter.ParameterType.IsGenericType && parameter.ParameterType.GetGenericTypeDefinition() == typeof(Func<,>)))
            .ToArray();
}
