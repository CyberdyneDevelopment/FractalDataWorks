using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Shouldly;
using Xunit;

namespace Fdw.Collections.SourceGenerators.Tests;

/// <summary>
/// An instance collection refuses a second factory under an id or a name it already holds (FDW-3494).
/// </summary>
public class InstanceCollectionDuplicateTests
{
    private const string TypeInstance = "TypeInstanceCollection";

    private const string ServiceTypeInstance = "ServiceTypeInstanceCollection";

    private const string TypeInstanceSource = """
        using System;
        using Fdw.Collections;
        using Fdw.Collections.Attributes;

        namespace Test;

        public abstract class WidgetBase : TypeOptionBase<int, WidgetBase>
        {
            protected WidgetBase(int id, string name) : base(id, name) { }
        }

        [TypeInstanceCollection(typeof(WidgetBase), typeof(WidgetBase), typeof(Widgets))]
        public partial class Widgets : TypeCollectionBase<WidgetBase, WidgetBase>
        {
        }

        [TypeOption(typeof(Widgets), "Gear")]
        public sealed class Gear : WidgetBase
        {
            public Gear() : base(1, "Gear") { }
        }

        public sealed class Cog : WidgetBase
        {
            public Cog() : base(2, "Cog") { }
        }
        """;

    private const string ServiceTypeInstanceSource = """
        using System;
        using Fdw.Abstractions;
        using Fdw.Collections;
        using Fdw.Collections.Attributes;
        using Fdw.Configuration;
        using Fdw.ServiceTypes;

        namespace Test;

        public interface IWidgetService : IGenericService { }
        public interface IWidgetConfiguration : IGenericConfiguration { }
        public interface IWidgetFactory : IServiceFactory<IWidgetService, IWidgetConfiguration> { }
        public interface IWidgetType : IServiceType { }

        public abstract class WidgetBase
            : ServiceTypeBase<IWidgetService, IWidgetFactory, IWidgetConfiguration>, IWidgetType
        {
            protected WidgetBase(string name) : base(name, "Widgets", name, name) { }
        }

        [ServiceTypeInstanceCollection(typeof(WidgetBase), typeof(IWidgetType), typeof(Widgets))]
        public partial class Widgets : ServiceTypeCollectionBase<WidgetBase, IWidgetType>
        {
        }

        [Implementation(typeof(Widgets), "Gear")]
        public sealed class Gear : WidgetBase
        {
            public Gear() : base("Gear") { }
        }

        public sealed class Cog : WidgetBase
        {
            public Cog() : base("Cog") { }
        }
        """;

    [Theory]
    [InlineData(TypeInstance)]
    [InlineData(ServiceTypeInstance)]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void SecondFactoryUnderAHeldNameIsRefused(string kind)
    {
        var assembly = Emit(kind);

        // "Gear" is held by the option declared in the compilation; the id is new.
        var refusal = Should.Throw<TargetInvocationException>(() => Register(assembly, "Cog", NewId(kind, 500), "Gear"))
            .InnerException.ShouldBeOfType<InvalidOperationException>();

        refusal.Message.ShouldContain("Test.Gear");
        refusal.Message.ShouldContain("Test.Cog");
        CreateByName(assembly, "Gear").GetType().FullName.ShouldBe("Test.Gear");
    }

    [Theory]
    [InlineData(TypeInstance)]
    [InlineData(ServiceTypeInstance)]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    public void SecondFactoryUnderAHeldIdIsRefused(string kind)
    {
        var assembly = Emit(kind);
        var id = NewId(kind, 600);
        Register(assembly, "Cog", id, "First");

        var refusal = Should.Throw<TargetInvocationException>(() => Register(assembly, "Gear", id, "Second"))
            .InnerException.ShouldBeOfType<InvalidOperationException>();

        refusal.Message.ShouldContain("Test.Cog");
        refusal.Message.ShouldContain("Test.Gear");

        // The refused registration wrote nothing under its new name.
        CreateByName(assembly, "Second").GetType().FullName.ShouldNotBe("Test.Gear");
    }

    private static object NewId(string kind, int number) =>
        string.Equals(kind, TypeInstance, StringComparison.Ordinal)
            ? number
            : new Guid(number, 0, 0, new byte[8]);

    private static void Register(Assembly assembly, string optionType, object id, string name) =>
        Collection(assembly)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => string.Equals(m.Name, "Register", StringComparison.Ordinal) && m.IsGenericMethodDefinition)
            .MakeGenericMethod(assembly.GetType("Test." + optionType, throwOnError: true)!)
            .Invoke(null, [id, name]);

    private static object CreateByName(Assembly assembly, string name) =>
        Collection(assembly).GetMethod("CreateByName", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [name])!;

    private static Type Collection(Assembly assembly) => assembly.GetType("Test.Widgets", throwOnError: true)!;

    private static Assembly Emit(string kind)
    {
        var isTypeInstance = string.Equals(kind, TypeInstance, StringComparison.Ordinal);
        var (output, _) = RealGeneratorHelper.Run(
            isTypeInstance ? new TypeInstanceCollectionGenerator() : new ServiceTypeInstanceCollectionGenerator(),
            isTypeInstance ? TypeInstanceSource : ServiceTypeInstanceSource);

        using var stream = new MemoryStream();
        var emit = output.Emit(stream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));

        return Assembly.Load(stream.ToArray());
    }
}
