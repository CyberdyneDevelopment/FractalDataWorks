using System.Linq;
using System.Text.Json;
using Fdw.Operations.Endpoints.TypeCollections;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Workspaces.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.TypeCollections;

/// <summary>
/// FDW-9069: the type-collection value listing says of a workspace item type whether it can be promoted, so a console offers Promote for the right things without switching
/// on a name; an option of another collection lists nothing.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Operations")]
public class TypeCollectionPromotionShapeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void EveryRegisteredWorkspaceItemTypeListsWhetherItCanBePromoted()
    {
        WorkspaceItemTypes.All().ShouldNotBeEmpty();

        foreach (var itemType in WorkspaceItemTypes.All())
            TypeCollectionResolver.ToSummary(itemType).CanBePromoted.ShouldBe(itemType.CanBePromoted);
    }

    [Fact]
    public void AnOptionOfAnotherCollectionListsNone()
        => TypeCollectionResolver.ToSummary(new MergeJoinComponentType()).CanBePromoted.ShouldBeNull();

    [Fact]
    public void TheFactIsListedUnderTheNameTheConsoleReads()
        => WorkspaceItemTypes.All().Select(itemType => JsonSerializer.Serialize(TypeCollectionResolver.ToSummary(itemType), Web))
            .ShouldAllBe(json => json.Contains("\"canBePromoted\":"));
}
