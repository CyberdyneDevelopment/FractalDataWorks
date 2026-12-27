using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// A run reads the pipeline's last successful run only when the pipeline may use it. The name counts wherever it stands, so a text somebody adds to a pipeline's configuration later is covered
/// too: the cases are every text the configuration has.
/// </summary>
public sealed class RunFactsMayNameTests
{
    public static TheoryData<string, string> Texts
    {
        get
        {
            var texts = new TheoryData<string, string>();
            foreach (var property in TextsOf(typeof(GraphPipelineConfiguration)))
                texts.Add(string.Empty, property.Name);
            foreach (var part in PartsOfThePipeline())
            {
                foreach (var property in TextsOf(part.PropertyType.GetGenericArguments()[0]))
                    texts.Add(part.Name, property.Name);
            }

            return texts;
        }
    }

    private static IEnumerable<PropertyInfo> TextsOf(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.PropertyType == typeof(string) && property is { CanRead: true, CanWrite: true });

    private static IEnumerable<PropertyInfo> PartsOfThePipeline() =>
        typeof(GraphPipelineConfiguration).GetProperties().Where(property => property.CanWrite && property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(IList<>));

    [Theory]
    [MemberData(nameof(Texts))]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheNameCountsInEveryTextOfAPipeline(string part, string text)
    {
        var pipeline = new GraphPipelineConfiguration { Name = "Load" };
        object holder = pipeline;
        if (part.Length > 0)
        {
            var parts = (IList)typeof(GraphPipelineConfiguration).GetProperty(part)!.GetValue(pipeline)!;
            holder = Activator.CreateInstance(typeof(GraphPipelineConfiguration).GetProperty(part)!.PropertyType.GetGenericArguments()[0])!;
            if (parts.IsFixedSize)
            {
                parts = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(holder.GetType()))!;
                typeof(GraphPipelineConfiguration).GetProperty(part)!.SetValue(pipeline, parts);
            }

            parts.Add(holder);
        }

        RunFacts.MayName(pipeline, RunFacts.LastSuccessfulRun).ShouldBeFalse();
        holder.GetType().GetProperty(text)!.SetValue(holder, "since lastsuccessfulrun <>&");

        RunFacts.MayName(pipeline, RunFacts.LastSuccessfulRun).ShouldBeTrue();
        RunFacts.MayName(pipeline, RunFacts.RunStarted).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnyOtherPipelineMayUseEveryFact() =>
        RunFacts.MayName(new Mock<IPipelineImplementationConfiguration>().Object, RunFacts.LastSuccessfulRun).ShouldBeTrue();
}
