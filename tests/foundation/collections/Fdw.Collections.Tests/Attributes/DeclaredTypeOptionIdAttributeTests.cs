using System.Reflection;
using Fdw.Collections.Attributes;

namespace Fdw.Collections.Tests.Attributes;

/// <summary>
/// The shape of the attribute every type option publishes its Id through (FDW-5893): a reader that has only metadata finds the
/// collection and name in the constructor arguments and the Id in the named argument, so none of them moves without the reader.
/// </summary>
/// <remarks>
/// The type is found by name: these tests were written before it, and a test that names a missing type breaks the build of every
/// other test in the project.
/// </remarks>
public class DeclaredTypeOptionIdAttributeTests
{
    private const string AttributeName = "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute";

    private static Type Subject => typeof(TypeOptionAttribute).Assembly.GetType(AttributeName)
        ?? throw new InvalidOperationException($"{AttributeName} does not exist in Fdw.Collections.");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IsAPublicSealedAttributeOfFdwCollections()
    {
        Subject.IsPublic.ShouldBeTrue();
        Subject.IsSealed.ShouldBeTrue();
        Subject.IsSubclassOf(typeof(System.Attribute)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IsOnAnAssemblyMoreThanOnceAndNotInherited()
    {
        var usage = Subject.GetCustomAttribute<AttributeUsageAttribute>();

        usage.ShouldNotBeNull();
        usage.ValidOn.ShouldBe(AttributeTargets.Assembly);
        usage.AllowMultiple.ShouldBeTrue();
        usage.Inherited.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TakesTheCollectionAndTheNameAndReadsThemBack()
    {
        var constructor = Subject.GetConstructors().ShouldHaveSingleItem();

        constructor.GetParameters().Select(parameter => (parameter.Name, parameter.ParameterType))
            .ShouldBe([("collection", typeof(Type)), ("name", typeof(string))]);

        var instance = constructor.Invoke([typeof(string), "One"]);
        Subject.GetProperty("Collection")?.GetValue(instance).ShouldBe(typeof(string));
        Subject.GetProperty("Name")?.GetValue(instance).ShouldBe("One");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void StatesTheIdAsOptionalInvariantTextInANamedArgument()
    {
        var id = Subject.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);

        id.ShouldNotBeNull();
        id.PropertyType.ShouldBe(typeof(string));
        id.CanWrite.ShouldBeTrue("a named argument needs a setter");

        var instance = Subject.GetConstructors().Single().Invoke([typeof(string), "One"]);
        id.GetValue(instance).ShouldBeNull("an option whose Id cannot be read states none");
        id.SetValue(instance, "60002");
        id.GetValue(instance).ShouldBe("60002");
    }
}
