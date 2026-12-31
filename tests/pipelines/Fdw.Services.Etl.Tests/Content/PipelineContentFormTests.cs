using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fdw.Configuration;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Etl.Content;
using Fdw.Services.Etl.Graphs;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Content;

/// <summary>FDW-11040: every public property of a pipeline or a transformation is in its content form, or is declared out.</summary>
public sealed class PipelineContentFormTests
{
    private static readonly PipelineContentForm Target = new();

    public static TheoryData<Type> Types()
    {
        var data = new TheoryData<Type>();
        var roots = typeof(BuiltTransformationConfiguration).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ITransformationImplementationConfiguration).IsAssignableFrom(type))
            .Append(typeof(GraphPipelineConfiguration));
        foreach (var type in Reachable(roots))
        {
            data.Add(type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void EveryPropertyChangesTheFormUnlessItIsDeclaredOut(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            var changed = (IGenericConfiguration)Activator.CreateInstance(type)!;
            var baseline = Form(changed);
            if (!property.CanWrite)
            {
                PipelineContentForm.IsOut(changed, property.Name).ShouldBeTrue($"{type.Name}.{property.Name} cannot be set, so it has to be declared out");
                continue;
            }

            property.SetValue(changed, Sample(property.PropertyType, property.GetValue(changed)));

            var differs = !string.Equals(Form(changed), baseline, StringComparison.Ordinal);
            differs.ShouldBe(!PipelineContentForm.IsOut(changed, property.Name), $"{type.Name}.{property.Name}");
        }
    }

    [Fact]
    public void RowsMadeAgainInAnotherOrderGiveTheSameFingerprint()
    {
        var first = Pipeline(("read", Guid.NewGuid()), ("write", Guid.NewGuid()));
        var again = Pipeline(("write", Guid.NewGuid()), ("read", Guid.NewGuid()));

        Fingerprint(again).ShouldBe(Fingerprint(first));
    }

    [Fact]
    public void AChangedComponentGivesAnotherFingerprint()
    {
        var first = Pipeline(("read", Guid.NewGuid()));
        var changed = Pipeline(("read", Guid.NewGuid()));
        changed.Components[0].DataSetName = "Payroll";

        Fingerprint(changed).ShouldNotBe(Fingerprint(first));
    }

    private static GraphPipelineConfiguration Pipeline(params (string Name, Guid Id)[] components) => new()
    {
        Name = "Nightly",
        Components = [.. components.Select(component => new PipelineComponentConfiguration { Id = component.Id, Name = component.Name })],
    };

    private static string Fingerprint(GraphPipelineConfiguration pipeline)
    {
        Target.Fingerprint(pipeline).HasSucceeded(out var value).ShouldBeTrue();
        return value!;
    }

    private static string Form(IGenericConfiguration configuration)
    {
        Target.Form(configuration).HasSucceeded(out var value).ShouldBeTrue();
        return value!;
    }

    // Each configuration type reached through the lists of the roots, each once.
    private static HashSet<Type> Reachable(IEnumerable<Type> roots)
    {
        var seen = new HashSet<Type>();
        var waiting = new Queue<Type>(roots);
        while (waiting.Count > 0)
        {
            var type = waiting.Dequeue();
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var item in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.CanWrite)
                         .Select(property => ItemOf(property.PropertyType)).OfType<Type>())
            {
                waiting.Enqueue(item);
            }
        }

        return seen;
    }

    private static Type? ItemOf(Type type) =>
        type.IsGenericType && type.GetGenericArguments() is [var item] && typeof(IGenericConfiguration).IsAssignableFrom(item) ? item : null;

    private static object Sample(Type type, object? current)
    {
        if (ItemOf(type) is { } item)
        {
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(item))!;
            list.Add(Activator.CreateInstance(item));
            return list;
        }

        var actual = Nullable.GetUnderlyingType(type);
        if (actual is null)
        {
            actual = type;
        }

        if (actual == typeof(string))
        {
            return "changed";
        }

        if (actual == typeof(bool))
        {
            return current is not true;
        }

        if (actual == typeof(int))
        {
            return 7;
        }

        if (actual == typeof(decimal))
        {
            return 7m;
        }

        if (actual == typeof(Guid))
        {
            return Guid.NewGuid();
        }

        return actual == typeof(DateTimeOffset)
            ? DateTimeOffset.UnixEpoch.AddDays(7)
            : throw new InvalidOperationException($"No sample value for {type.Name}");
    }
}
