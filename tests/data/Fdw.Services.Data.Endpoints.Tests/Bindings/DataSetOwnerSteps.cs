using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the owner a data set stores and answers as a kind and an id (FDW-8784).</summary>
[Binding]
public sealed class DataSetOwnerSteps
{
    private readonly Guid _owner = Guid.NewGuid();
    private IOwnedDataSetConfiguration? _stored;
    private DataSetSummaryResponse? _summary;
    private DataSetDetailResponse? _detail;
    private GraphDataSetGraphPayload? _graph;
    private IDataSetImplementationConfiguration? _moved;
    private readonly List<DataSetDetailResponse> _variations = [];
    private Fdw.Services.Data.Clients.Models.DataOptionTreePayload? _tree;

    [Given("^a (Simple|Compound|Federated|Graph) data set owned by a (User|Workspace|Organization)$")]
    public void ADataSetOwnedBy(string implementation, string kind)
    {
        _stored = Made(implementation);
        DataSetOwners.Set(_stored, new DataSetOwner(kind, _owner));
    }

    [Given("^a (Simple|Compound|Federated|Graph) data set with no owner$")]
    public void ADataSetWithNoOwner(string implementation) => _stored = Made(implementation);

    [Given("a Scoped variation of a workspace and a data view of a user")]
    public void ATwoVariations()
    {
        _variations.Add(DataSetQueryHelper.MapToDetail(new VariationDataSetConfiguration { Name = "Scoped", OwnerWorkspaceId = _owner }));
        _variations.Add(DataSetQueryHelper.MapToDetail(new VariationDataSetConfiguration { Name = "View", OwnerUserId = _owner }));
    }

    [When("the data set is listed and read in detail")]
    public void ListedAndRead()
    {
        _summary = DataSetQueryHelper.MapToSummary(_stored!);
        _detail = DataSetQueryHelper.MapToDetail(_stored!);
    }

    [When("the graph of the data set is read")]
    public void TheGraphIsRead()
    {
        var graph = (GraphDataSetConfiguration)_stored!;
        _graph = GraphDataSetGraphPayloads.Open(graph, DataSetQueryHelper.MapToDetail(graph));
    }

    [When("^the data set moves to the (Compound|Federated) kind$")]
    public void TheDataSetMoves(string kind)
    {
        var moved = DataSetKindMove.To(_stored!, kind, NullLogger.Instance);
        moved.IsSuccess.ShouldBeTrue(moved.CurrentMessage);
        _moved = moved.ShouldHaveSucceeded();
    }

    [When("^its owner is stated as a (Workspace)$")]
    public void TheOwnerIsStated(string kind) => DataSetOwners.Set(_stored!, new DataSetOwner(kind, _owner));

    [When("the variations are read in detail")]
    public void TheVariationsAreRead() => _variations.Count.ShouldBe(2);

    [When("the option tree is read")]
    public void TheTreeIsRead() => _tree = DataOptionTreeMapping.Tree();

    [Then("the list and the detail answer the owner as that kind and id")]
    public void TheOwnerIsAnswered()
    {
        var kind = _stored!.OwnerKind;
        _summary!.Owner.ShouldNotBeNull().ShouldSatisfyAllConditions(
            owner => owner.Kind.ShouldBe(kind),
            owner => owner.Id.ShouldBe(_owner));
        _detail!.Owner.ShouldNotBeNull().ShouldSatisfyAllConditions(
            owner => owner.Kind.ShouldBe(kind),
            owner => owner.Id.ShouldBe(_owner));
    }

    [Then("^the user owner is (stated|none) and the workspace owner is (stated|none)$")]
    public void TheOlderMembersAgree(string user, string workspace)
    {
        _summary!.OwnerUserId.ShouldBe(user == "stated" ? _owner : null);
        _detail!.OwnerUserId.ShouldBe(user == "stated" ? _owner : null);
        _summary.OwnerWorkspaceId.ShouldBe(workspace == "stated" ? _owner : null);
        _detail.OwnerWorkspaceId.ShouldBe(workspace == "stated" ? _owner : null);
    }

    [Then("the list and the detail answer no owner")]
    public void NoOwner()
    {
        _summary!.Owner.ShouldBeNull();
        _detail!.Owner.ShouldBeNull();
        _detail.OwnerUserId.ShouldBeNull();
        _detail.OwnerWorkspaceId.ShouldBeNull();
    }

    [Then("the graph read answers the owner as that kind and id")]
    public void TheGraphAnswers() => _graph!.Owner.ShouldNotBeNull().ShouldSatisfyAllConditions(
        owner => owner.Kind.ShouldBe(DataOptionOwnerKinds.Workspace.Name),
        owner => owner.Id.ShouldBe(_owner));

    [Then("the moved data set stores the same owner and the same user owner")]
    public void TheMovedDataSetKeepsIt()
    {
        var moved = _moved.ShouldBeAssignableTo<IOwnedDataSetConfiguration>()!;
        moved.OwnerKind.ShouldBe(_stored!.OwnerKind);
        moved.OwnerId.ShouldBe(_stored.OwnerId);
        moved.OwnerUserId.ShouldBe(_stored.OwnerUserId);
    }

    [Then("the Scoped variation answers a Workspace owner and the data view a User owner")]
    public void TheVariationsAnswer()
    {
        _variations[0].Owner.ShouldNotBeNull().Kind.ShouldBe(DataOptionOwnerKinds.Workspace.Name);
        _variations[0].Owner!.Id.ShouldBe(_owner);
        _variations[1].Owner.ShouldNotBeNull().Kind.ShouldBe(DataOptionOwnerKinds.User.Name);
        _variations[1].Owner!.Id.ShouldBe(_owner);
    }

    [Then("the data set stores the Workspace and no user owner")]
    public void TheWorkspaceIsStored()
    {
        _stored!.OwnerKind.ShouldBe(DataOptionOwnerKinds.Workspace.Name);
        _stored.OwnerId.ShouldBe(_owner);
        _stored.OwnerUserId.ShouldBeNull();
    }

    [Then("the owner kinds a rule may have are Organization and Workspace")]
    public void TheRuleKinds() => _tree!.OwnerKinds.Select(kind => kind.Name).ShouldBe(["Organization", "Workspace"]);

    private static IOwnedDataSetConfiguration Made(string implementation) => implementation switch
    {
        "Simple" => new SimpleDataSetConfiguration { Name = "Orders" },
        "Compound" => new CompoundDataSetConfiguration { Name = "Orders" },
        "Federated" => new FederatedDataSetConfiguration { Name = "Orders" },
        _ => new GraphDataSetConfiguration { Name = "Orders" },
    };
}
