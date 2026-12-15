using System.Linq;
using System.Text.Json;
using Fdw.Operations.Endpoints.TypeCollections;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.TypeCollections;

/// <summary>
/// FDW-9069, FDW-9443: the type-collection value listing gives a workspace type's two promotion facts and a workspace resource kind's one, so a console offers Promote
/// from, into and for the right things without switching on a name; an option that is neither lists none of them.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Operations")]
public class TypeCollectionPromotionShapeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void EveryRegisteredWorkspaceTypeListsWhatItStates()
    {
        // Why the options are read first: the resolver scans the loaded assemblies, and reading them loads this one.
        WorkspaceTypes.All().ShouldNotBeEmpty();

        foreach (var type in WorkspaceTypes.All().Values)
        {
            var summary = TypeCollectionResolver.ToSummary(type);

            summary.HoldsDevelopmentWork.ShouldBe(type.HoldsDevelopmentWork);
            summary.AcceptsPromotions.ShouldBe(type.AcceptsPromotions);
            summary.CanBePromoted.ShouldBeNull();
        }
    }

    [Fact]
    public void EveryRegisteredWorkspaceResourceKindListsWhetherItCanBePromoted()
    {
        WorkspaceResourceKinds.All().ShouldNotBeEmpty();

        foreach (var kind in WorkspaceResourceKinds.All())
        {
            var summary = TypeCollectionResolver.ToSummary(kind);

            summary.CanBePromoted.ShouldBe(kind.CanBePromoted);
            summary.HoldsDevelopmentWork.ShouldBeNull();
            summary.AcceptsPromotions.ShouldBeNull();
        }
    }

    [Fact]
    public void ADevelopmentWorkspaceHoldsWorkAndADataWorkspaceAcceptsPromotions()
    {
        TypeCollectionResolver.ToSummary(WorkspaceTypes.DataDevelopmentWorkspace).HoldsDevelopmentWork.ShouldBe(true);
        TypeCollectionResolver.ToSummary(WorkspaceTypes.DataWorkspace).AcceptsPromotions.ShouldBe(true);
    }

    [Fact]
    public void AnOptionOfAnotherCollectionListsNone()
    {
        var summary = TypeCollectionResolver.ToSummary(new MergeJoinComponentType());

        summary.HoldsDevelopmentWork.ShouldBeNull();
        summary.AcceptsPromotions.ShouldBeNull();
        summary.CanBePromoted.ShouldBeNull();
    }

    [Fact]
    public void TheFactsAreListedUnderTheNamesTheConsoleReads()
    {
        var type = JsonSerializer.Serialize(TypeCollectionResolver.ToSummary(WorkspaceTypes.DataDevelopmentWorkspace), Web);

        type.ShouldContain("\"holdsDevelopmentWork\":");
        type.ShouldContain("\"acceptsPromotions\":");
        WorkspaceResourceKinds.All().Select(resource => JsonSerializer.Serialize(TypeCollectionResolver.ToSummary(resource), Web)).ShouldAllBe(json => json.Contains("\"canBePromoted\":"));
    }
}
