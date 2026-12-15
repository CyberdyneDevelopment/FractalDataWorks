using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;
using Reqnroll;

namespace Fdw.Web.Api.Tests.Endpoints.Evaluations;

/// <summary>
/// The steps of EvaluationChildRows.feature (FDW-9492): the generated mappers of every evaluation configuration, and the ConfigurationCommands options the save
/// and read cascade looks a child's table up in.
/// </summary>
[Binding]
internal sealed class EvaluationChildRowSteps
{
    private static IReadOnlyList<(string Collection, Type Child)> ChildCollections() =>
        [.. PocoMapperCollection.All()
            .Where(mapper => typeof(IEvaluationImplementationConfiguration).IsAssignableFrom(mapper.TargetType))
            .SelectMany(mapper => mapper.CascadeChildren
                .Where(child => !child.IsPropertyCollection)
                .Select(child => ($"{mapper.TargetType.Name}.{child.BoundPropertyName} -> {child.ChildTypeName}", child.ChildType)))];

    [Then("every typed child collection of an evaluation configuration has a registered command")]
    public static void EveryChildHasACommand()
    {
        var commanded = ConfigurationCommands.All().Select(command => command.ConfigType).ToHashSet();
        Assert.Empty(ChildCollections().Where(pair => !commanded.Contains(pair.Child)).Select(pair => pair.Collection));
    }

    [Then("the walk of evaluation child collections reaches {string}")]
    public static void TheWalkReaches(string collection) => Assert.Contains(collection, ChildCollections().Select(pair => pair.Collection));
}
