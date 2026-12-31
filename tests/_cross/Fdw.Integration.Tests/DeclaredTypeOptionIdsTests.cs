using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;

namespace Fdw.Integration.Tests;

/// <summary>
/// Every type option of the assemblies this project reaches publishes its collection and name, and the Id it publishes is the Id the
/// option has at run time (FDW-5893).
/// </summary>
/// <remarks>
/// <para>
/// The generator reads an Id from the constants of a constructor chain. The run-time Id is whatever the option's own <c>Id</c> property
/// answers once it is built. Where the two differ, a reader that trusts the attribute (the result-code analyzer) reads a number the
/// failure does not carry. This is the one test that compares them, over every option of every Fdw assembly in the output folder, so a
/// base that overrides the Id, or an option that computes it, shows here and not as a wrong report.
/// </para>
/// <para>
/// The attribute and the options are read by name through reflection, so the test needs no reference to the generator's package.
/// </para>
/// </remarks>
public sealed class DeclaredTypeOptionIdsTests
{
    private const string PublishedAttribute = "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute";
    private const string OptionAttribute = "Fdw.Collections.Attributes.TypeOptionAttribute";
    private const string OptionInterface = "Fdw.Collections.ITypeOption`1";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EveryOptionPublishesItsNameAndEveryPublishedIdIsTheOptionsRunTimeId()
    {
        var problems = new List<string>();
        var options = 0;
        var withId = 0;

        foreach (var assembly in FdwAssemblies(problems))
        {
            var published = Published(assembly);
            foreach (var type in TypesOf(assembly, problems))
            {
                if (OptionOf(type) is not { } option)
                {
                    continue;
                }

                options++;
                if (!published.TryGetValue(option, out var ids))
                {
                    problems.Add($"{type.FullName}: no [DeclaredTypeOptionId] for {option.Collection.FullName} \"{option.Name}\" in {assembly.GetName().Name}");
                    continue;
                }

                var stated = ids.Where(id => id is not null).ToList();
                if (stated.Count == 0)
                {
                    continue;
                }

                withId++;
                var runTime = RunTimeId(type, problems);
                if (runTime is not null && !stated.Contains(runTime, StringComparer.Ordinal))
                {
                    problems.Add($"{type.FullName}: published Id {string.Join("/", stated)}, run-time Id {runTime}");
                }
            }
        }

        problems.ShouldBeEmpty(Report(problems, options, withId));
        options.ShouldBeGreaterThan(0, "the output folder holds no type option to check");
        withId.ShouldBeGreaterThan(0, "no option published an Id");
    }

    // Every problem, once, with a count of each kind first: a report cut short hides the kind that matters (the first run showed 60
    // of 120 and no way to tell whether the rest were of the same kind).
    private static string Report(List<string> problems, int options, int withId)
    {
        var distinct = problems.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var kinds = distinct
            .GroupBy(Kind, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Count()} x {group.Key}");

        return string.Join(Environment.NewLine, kinds)
            + $"{Environment.NewLine}({problems.Count} problems, {distinct.Count} distinct, {options} options, {withId} with a published Id){Environment.NewLine}"
            + string.Join(Environment.NewLine, distinct);
    }

    private static string Kind(string problem) =>
        problem.Contains("no [DeclaredTypeOptionId] for", StringComparison.Ordinal) ? "no published entry"
        : problem.Contains("published Id", StringComparison.Ordinal) ? "published Id differs from the run-time Id"
        : problem.Contains("cannot be built", StringComparison.Ordinal) ? "publishes an Id but cannot be built"
        : problem.Contains("is not an ITypeOption", StringComparison.Ordinal) ? "publishes an Id but is not an ITypeOption<TKey>"
        : problem.Contains("building it threw", StringComparison.Ordinal) ? "building it threw"
        : "assembly or types cannot be loaded";

    private static IEnumerable<Assembly> FdwAssemblies(List<string> problems)
    {
        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "Fdw.*.dll").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith(".Tests", StringComparison.Ordinal))
            {
                continue;
            }

            var loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal));
            if (loaded is not null)
            {
                yield return loaded;
                continue;
            }

            Assembly? assembly = null;
            try
            {
                assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            }
            catch (Exception exception) when (exception is BadImageFormatException or FileLoadException)
            {
                problems.Add($"{name}: cannot be loaded ({exception.Message})");
            }

            if (assembly is not null)
            {
                yield return assembly;
            }
        }
    }

    private static IEnumerable<Type> TypesOf(Assembly assembly, List<string> problems)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            problems.Add($"{assembly.GetName().Name}: {exception.LoaderExceptions.Length} types cannot be loaded ({exception.LoaderExceptions.FirstOrDefault()?.Message})");
            return exception.Types.OfType<Type>();
        }
    }

    // The (collection, name) a type declares in its [TypeOption]; none for a type that is not an option, or whose collection is generic
    // (the generator publishes nothing for one).
    private static (Type Collection, string Name)? OptionOf(Type type)
    {
        var data = type.GetCustomAttributesData()
            .FirstOrDefault(attribute => string.Equals(attribute.AttributeType.FullName, OptionAttribute, StringComparison.Ordinal));

        return data is { ConstructorArguments: [{ Value: Type collection }, { Value: string name }, ..] } && !collection.IsGenericType
            ? (collection, name)
            : null;
    }

    // Every [assembly: DeclaredTypeOptionId(typeof(Collection), "Name", Id = "n")] of the assembly, by (collection, name); the Ids are
    // null where the attribute states none.
    private static Dictionary<(Type Collection, string Name), List<string?>> Published(Assembly assembly)
    {
        var published = new Dictionary<(Type Collection, string Name), List<string?>>();
        foreach (var data in assembly.GetCustomAttributesData()
            .Where(attribute => string.Equals(attribute.AttributeType.FullName, PublishedAttribute, StringComparison.Ordinal)))
        {
            if (data.ConstructorArguments is not [{ Value: Type collection }, { Value: string name }, ..])
            {
                continue;
            }

            var id = data.NamedArguments
                .Where(argument => string.Equals(argument.MemberName, "Id", StringComparison.Ordinal))
                .Select(argument => argument.TypedValue.Value as string)
                .FirstOrDefault();
            if (!published.TryGetValue((collection, name), out var ids))
            {
                published[(collection, name)] = ids = [];
            }

            ids.Add(id);
        }

        return published;
    }

    private static string? RunTimeId(Type type, List<string> problems)
    {
        if (type.IsAbstract || type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) is not { } constructor)
        {
            problems.Add($"{type.FullName}: publishes an Id but cannot be built with a parameterless constructor");
            return null;
        }

        var contract = type.GetInterfaces()
            .FirstOrDefault(candidate => candidate.IsGenericType
                && string.Equals(candidate.GetGenericTypeDefinition().FullName, OptionInterface, StringComparison.Ordinal));
        if (contract?.GetProperty("Id") is not { } property)
        {
            problems.Add($"{type.FullName}: publishes an Id but is not an ITypeOption<TKey>");
            return null;
        }

        try
        {
            return Convert.ToString(property.GetValue(constructor.Invoke([])), CultureInfo.InvariantCulture);
        }
        catch (TargetInvocationException exception)
        {
            problems.Add($"{type.FullName}: building it threw {exception.InnerException?.GetType().Name}: {exception.InnerException?.Message}");
            return null;
        }
    }
}
