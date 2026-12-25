using System.Text.Json;
using Fdw.Operations.Endpoints.TypeCollections;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Workspaces.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.TypeCollections;

/// <summary>The list of the workspace join policies has the two facts a console's form reads (FDW-10585); an option of another collection has neither.</summary>
[Trait("Priority", "P1")]
[Trait("Category", "Operations")]
public class TypeCollectionJoinPolicyTests
{
    [Theory]
    [InlineData("Closed", false, false)]
    [InlineData("RequestToJoin", false, true)]
    [InlineData("AutoApprove", true, true)]
    public void AJoinPolicyListsWhetherItApprovesAndWhetherItTakesRequests(string name, bool autoApproves, bool acceptsRequests)
    {
        using var listed = JsonDocument.Parse(JsonSerializer.Serialize(TypeCollectionResolver.ToSummary(WorkspaceJoinPolicies.ByName(name)), JsonSerializerOptions.Web));

        listed.RootElement.GetProperty("autoApproves").GetBoolean().ShouldBe(autoApproves);
        listed.RootElement.GetProperty("acceptsRequests").GetBoolean().ShouldBe(acceptsRequests);
    }

    [Fact]
    public void AnOptionOfAnotherCollectionListsNeither()
    {
        var other = TypeCollectionResolver.ToSummary(new MergeJoinComponentType());

        (other.AutoApproves, other.AcceptsRequests).ShouldBe((null, null));
    }
}
