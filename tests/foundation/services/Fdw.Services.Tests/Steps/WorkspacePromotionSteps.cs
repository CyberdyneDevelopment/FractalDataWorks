using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of WorkspacePromotion.feature (FDW-8982, plan FDW-8975 section 4): the real <see cref="WorkspacePromotion"/> promotes items between two workspaces over
/// the unit store of <see cref="WorkspacePromotionScenario"/>, and each scenario reads what the store holds and what the service answered, by code.
/// </summary>
/// <remarks>
/// The decisions the data movers make of a data set (the stored owner pair, the update permission) are stated by the scenario as the refusals a mover answers, with the
/// real codes: what is judged here is that the service lists them, writes nothing, and passes every other answer up unchanged.
/// </remarks>
[Binding]
internal sealed class WorkspacePromotionSteps(WorkspacePromotionScenario scenario)
{
    private Result? _expected;

    [Given("a Data Development workspace {string} that the caller may write")]
    public void ADevelopmentWorkspace(string name) => scenario.Add(name, holdsDevelopmentWork: true);

    [Given("a Data workspace {string} that is Active, in the same tenant, and that the caller may write")]
    public void APermanentWorkspace(string name) => scenario.Add(name, holdsDevelopmentWork: false);

    [Given("{string} owns the data set {string} and the data store {string}")]
    public void OwnsADataSetAndAStore(string workspace, string dataSet, string store)
    {
        scenario.Owns(workspace, "DataSet", dataSet);
        scenario.Owns(workspace, "DataStore", store);
    }

    [Given("{string} does not own the data store {string}")]
    public void DoesNotOwnTheStore(string workspace, string store) => scenario.Item("DataStore", store);

    [Given("{string} does not own the data set {string}")]
    public void DoesNotOwnTheDataSet(string workspace, string dataSet) => scenario.Item("DataSet", dataSet);

    [Given("the data set {string} is owned by {string} and reads the data set {string}")]
    public void ADataSetThatReads(string dataSet, string workspace, string reads)
    {
        var reached = scenario.Stated("DataSet", reads);
        scenario.Owns(workspace, "DataSet", dataSet).Reaches.Add(new PromotionDependency(reached.Kind, reached.Id, reached.Name));
    }

    [Given("the data sets {string} and {string} are owned by {string} and read each other")]
    public void TwoDataSetsThatReadEachOther(string first, string second, string workspace)
    {
        var one = scenario.Owns(workspace, "DataSet", first);
        var other = scenario.Owns(workspace, "DataSet", second);
        one.Reaches.Add(new PromotionDependency(other.Kind, other.Id, other.Name));
        other.Reaches.Add(new PromotionDependency(one.Kind, one.Id, one.Name));
    }

    [Given("{string} owns the pipeline {string}")]
    public void OwnsAPipeline(string workspace, string pipeline) => scenario.Owns(workspace, "Pipeline", pipeline);

    [Given("{string} owns the data container {string}, a kind this host registers no mover for")]
    public void OwnsAContainerWithoutAMover(string workspace, string container) => scenario.Owns(workspace, "DataContainer", container);

    [Given("this host registers the movers of data paths and data containers")]
    public void TheHostRegistersTheItemMovers() => scenario.RegistersItemMovers = true;

    [Given("{string} owns the data path {string} of the data store {string}")]
    public void OwnsAPathOfAStore(string workspace, string path, string store)
    {
        var reached = scenario.Stated("DataStore", store);
        scenario.Owns(workspace, "DataPath", path).Reaches.Add(new PromotionDependency(reached.Kind, reached.Id, reached.Name));
    }

    [Given("{string} owns the data path {string} in a data store it does not own")]
    public void OwnsAPathOfAStoreItDoesNotOwn(string workspace, string path)
    {
        var reached = scenario.Item("DataStore", "ForeignStore");
        scenario.Owns(workspace, "DataPath", path).Reaches.Add(new PromotionDependency(reached.Kind, reached.Id, reached.Name));
    }

    [Given("{string} does not own the data container {string}")]
    public void DoesNotOwnTheContainer(string workspace, string container) => scenario.Item("DataContainer", container);

    [Given("{string} does not own the data path {string}")]
    public void DoesNotOwnThePath(string workspace, string path) => scenario.Item("DataPath", path);

    [Given("{string} owns the data container {string} of the data path {string}")]
    public void OwnsAContainerOfAPath(string workspace, string container, string path)
    {
        var reached = scenario.Item("DataPath", path);
        scenario.Owns(workspace, "DataContainer", container).Reaches.Add(new PromotionDependency(reached.Kind, reached.Id, reached.Name));
    }

    [Given("the data set {string} is owned by {string} and reads the data container {string}")]
    public void ADataSetThatReadsAContainer(string dataSet, string workspace, string container)
    {
        var reached = scenario.Stated("DataContainer", container);
        scenario.Owns(workspace, "DataSet", dataSet).Reaches.Add(new PromotionDependency(reached.Kind, reached.Id, reached.Name));
    }

    [Given("the caller may not change the data container {string}")]
    public void MayNotChangeTheContainer(string container)
    {
        _expected = Coded("the owner of the data container refuses the change", "LEND-100301");
        scenario.Stated("DataContainer", container).Refusals.Add(_expected.GetValueOrDefault());
    }

    [Given("a second caller promoted the data container {string} out of {string} after this caller read it")]
    public void ASecondCallerPromotedTheContainer(string container, string workspace) => scenario.TakenAfterTheRead("DataContainer", container);

    [Given("{string} is a workspace that holds no development work")]
    public void HoldsNoDevelopmentWork(string workspace) => scenario.Workspace(workspace).HoldsDevelopmentWork = false;

    [Given("{string} is a workspace that accepts no promotions")]
    public void AcceptsNoPromotions(string workspace) => scenario.Workspace(workspace).AcceptsPromotions = false;

    [Given("{string} is closed, not Active")]
    public void IsClosed(string workspace) => scenario.Workspace(workspace).Status = "Archived";

    [Given("{string} belongs to another tenant")]
    public void BelongsToAnotherTenant(string workspace) => scenario.MoveToAnotherTenant(workspace);

    [Given("{string} belongs to another organization")]
    public void BelongsToAnotherOrganization(string workspace) => scenario.MoveToAnotherOrganization(workspace);

    [Given("the target is the source workspace itself")]
    public void TheTargetIsTheSource() => scenario.Alias("Production", "Sandbox");

    [Given("the data set {string} holds the Owns row of {string} but its stored owner is another workspace")]
    public void AStoredOwnerThatIsNotTheSource(string dataSet, string workspace) =>
        scenario.Stated("DataSet", dataSet).Refusals.Add(Failure.From(
            WorkspacesResultCodes.ByName("PromotionOwnerNotReconciled"),
            ResultDetails.Create("kind", "DataSet", "label", dataSet, "name", workspace).With("owner", Guid.CreateVersion7().ToString("D"))));

    [Given("the caller may see but not write {string}")]
    public void MaySeeButNotWrite(string workspace)
    {
        _expected = Failure.From(WorkspacesResultCodes.ByName("WorkspaceWriteNotPermitted"), ResultDetails.Create("name", workspace));
        scenario.RefuseWrite(workspace, _expected.GetValueOrDefault());
    }

    [Given("the caller may not see {string}")]
    public void MayNotSee(string workspace)
    {
        _expected = Failure.From(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), ResultDetails.Create("name", workspace, "reason", "no such workspace"));
        scenario.RefuseWrite(workspace, _expected.GetValueOrDefault());
    }

    [Given("the owner gate of the kind refuses the release of the data store {string}")]
    public void TheGateRefuses(string store)
    {
        _expected = Coded("the owner of the data store refuses its release", "GATE-90001");
        scenario.RefuseRelease(scenario.Stated("DataStore", store), _expected.GetValueOrDefault());
    }

    [Given("the caller holds no update permission on the data set {string}")]
    public void NoUpdatePermission(string dataSet) =>
        scenario.Stated("DataSet", dataSet).Refusals.Add(Failure.From(
            WorkspacesResultCodes.ByName("DataSetUpdateNotPermitted"), ResultDetails.Create("label", dataSet, "name", "Sandbox")));

    [Given("the read of the workspace {string} fails")]
    public void TheReadFails(string workspace)
    {
        _expected = Coded("the store refused the read of the workspace", "READ-90001");
        scenario.FailRead(workspace, _expected.GetValueOrDefault());
    }

    [Given("the write of the data store {string} fails")]
    public void TheWriteFails(string store)
    {
        _expected = Coded("the store refused the write of the data store", "STORE-90001");
        scenario.Stated("DataStore", store).MoveFailure = _expected;
    }

    [Given("a second caller promoted the data set {string} out of {string} after this caller read it")]
    public void ASecondCallerPromotedIt(string dataSet, string workspace) => scenario.TakenAfterTheRead("DataSet", dataSet);

    [When("the caller promotes the data set {string} from {string} to {string}")]
    public Task PromoteADataSet(string dataSet, string source, string target) => Promote(source, target, ("DataSet", dataSet));

    [When("the caller promotes the data store {string} from {string} to {string}")]
    public Task PromoteAStore(string store, string source, string target) => Promote(source, target, ("DataStore", store));

    [When("the caller promotes the data set {string} and the data store {string} from {string} to {string}")]
    public Task PromoteADataSetAndAStore(string dataSet, string store, string source, string target) =>
        Promote(source, target, ("DataSet", dataSet), ("DataStore", store));

    [When("the caller promotes the data store {string} and the data set {string} from {string} to {string}")]
    public Task PromoteAStoreAndADataSet(string store, string dataSet, string source, string target) =>
        Promote(source, target, ("DataStore", store), ("DataSet", dataSet));

    [When("the caller promotes the data sets {string} and {string} from {string} to {string}")]
    public Task PromoteTwoDataSets(string first, string second, string source, string target) =>
        Promote(source, target, ("DataSet", first), ("DataSet", second));

    [When("the caller promotes the pipeline {string} from {string} to {string}")]
    public Task PromoteAPipeline(string pipeline, string source, string target) => Promote(source, target, ("Pipeline", pipeline));

    [When("the caller promotes the data path {string} from {string} to {string}")]
    public Task PromoteAPath(string path, string source, string target) => Promote(source, target, ("DataPath", path));

    [When("the caller promotes the data path {string} and the data container {string} from {string} to {string}")]
    public Task PromoteAPathAndAContainer(string path, string container, string source, string target) =>
        Promote(source, target, ("DataPath", path), ("DataContainer", container));

    [When("the caller promotes the data path {string} and the data store {string} from {string} to {string}")]
    public Task PromoteAPathAndAStore(string path, string store, string source, string target) =>
        Promote(source, target, ("DataPath", path), ("DataStore", store));

    [When("the caller promotes the data set {string} and the data container {string} from {string} to {string}")]
    public Task PromoteADataSetAndAContainer(string dataSet, string container, string source, string target) =>
        Promote(source, target, ("DataSet", dataSet), ("DataContainer", container));

    [When("the caller promotes the data container {string} from {string} to {string}")]
    public Task PromoteAContainer(string container, string source, string target) => Promote(source, target, ("DataContainer", container));

    [When("the caller promotes an item of the kind {string} from {string} to {string}")]
    public Task PromoteAnItemOfAnUnknownKind(string kind, string source, string target) =>
        scenario.Promote(source, target, [new PromotionItemRequest(kind, Guid.CreateVersion7())], TestContext.Current.CancellationToken);

    [When("the caller promotes no item from {string} to {string}")]
    public Task PromoteNothing(string source, string target) => scenario.Promote(source, target, [], TestContext.Current.CancellationToken);

    [Then("the promotion succeeds")]
    public void ThePromotionSucceeds() => Answer.IsSuccess.ShouldBeTrue(Answer.CurrentMessage);

    [Then("{string} owns the data set {string} and {string} does not")]
    public void OwnsTheDataSetAndTheOtherDoesNot(string owner, string dataSet, string other)
    {
        Owns(owner, "DataSet", dataSet).ShouldBeTrue();
        Owns(other, "DataSet", dataSet).ShouldBeFalse();
    }

    [Then("{string} owns the data store {string} and {string} does not")]
    public void OwnsTheStoreAndTheOtherDoesNot(string owner, string store, string other)
    {
        Owns(owner, "DataStore", store).ShouldBeTrue();
        Owns(other, "DataStore", store).ShouldBeFalse();
    }

    [Then("{string} owns the data set {string} and the data set {string}")]
    public void OwnsTwoDataSets(string owner, string first, string second)
    {
        Owns(owner, "DataSet", first).ShouldBeTrue();
        Owns(owner, "DataSet", second).ShouldBeTrue();
    }

    [Then("{string} owns the data path {string} and the data container {string}")]
    public void OwnsAPathAndAContainer(string owner, string path, string container)
    {
        Owns(owner, "DataPath", path).ShouldBeTrue();
        Owns(owner, "DataContainer", container).ShouldBeTrue();
    }

    [Then("{string} owns the data path {string} and {string} does not")]
    public void OwnsThePathAndTheOtherDoesNot(string owner, string path, string other)
    {
        Owns(owner, "DataPath", path).ShouldBeTrue();
        Owns(other, "DataPath", path).ShouldBeFalse();
    }

    [Then("{string} owns the data container {string} and {string} does not")]
    public void OwnsTheContainerAndTheOtherDoesNot(string owner, string container, string other)
    {
        Owns(owner, "DataContainer", container).ShouldBeTrue();
        Owns(other, "DataContainer", container).ShouldBeFalse();
    }

    [Then("{string} owns neither the data path {string} nor the data container {string}")]
    public void OwnsNeither(string owner, string path, string container)
    {
        Owns(owner, "DataPath", path).ShouldBeFalse();
        Owns(owner, "DataContainer", container).ShouldBeFalse();
    }

    [Then("{string} still owns the data container {string}")]
    public void StillOwnsTheContainer(string owner, string container) => Owns(owner, "DataContainer", container).ShouldBeTrue();

    [Then("{string} owns the data set {string} and the data container {string}")]
    public void OwnsADataSetAndAContainer(string owner, string dataSet, string container)
    {
        Owns(owner, "DataSet", dataSet).ShouldBeTrue();
        Owns(owner, "DataContainer", container).ShouldBeTrue();
    }

    [Then("the data path {string} was written before the data container {string}")]
    public void ThePathWasWrittenFirst(string path, string container) => WrittenBefore(("DataPath", path), ("DataContainer", container));

    [Then("the data store {string} was written before the data path {string}")]
    public void TheStoreWasWrittenFirst(string store, string path) => WrittenBefore(("DataStore", store), ("DataPath", path));

    [Then("the data set {string} was written before the data set {string}")]
    public void TheDataSetWasWrittenFirst(string first, string second) => WrittenBefore(("DataSet", first), ("DataSet", second));

    [Then("the data store {string} was written before the data set {string}")]
    public void TheStoreWasWrittenBeforeTheDataSet(string store, string dataSet) => WrittenBefore(("DataStore", store), ("DataSet", dataSet));

    [Then("the data container {string} was written before the data set {string}")]
    public void TheContainerWasWrittenFirst(string container, string dataSet) => WrittenBefore(("DataContainer", container), ("DataSet", dataSet));

    [Then("the promotion is refused with the refusal of the lend rule, unchanged")]
    public void RefusedWithTheLendRule() => PassedUp();

    [Then("{string} still owns the data path {string} and the data container {string} and no record exists")]
    public void StillOwnsThePathAndTheContainer(string source, string path, string container)
    {
        Owns(source, "DataPath", path).ShouldBeTrue();
        Owns(source, "DataContainer", container).ShouldBeTrue();
        NothingWasWritten();
    }

    [Then("the data set {string} keeps its id")]
    public void TheDataSetKeepsItsId(string dataSet)
    {
        var id = scenario.Stated("DataSet", dataSet).Id;
        Answer.ShouldHaveSucceeded().ShouldNotBeNull().ShouldContain(record => record.ResourceId == id && record.ResourceType == "DataSet");
        Owns(scenario.LastTarget, "DataSet", dataSet).ShouldBeTrue();
    }

    [Then("{string} holds one promotion record for {string} and one for {string}, each stating the source workspace, the kind, the id, the label, the caller and when")]
    public void TheRecordsAreHeld(string target, string dataSet, string store)
    {
        scenario.SavedWorkspace.ShouldBe(scenario.Workspace(target).Id);
        scenario.SavedPromotions.Count.ShouldBe(2);
        Recorded(dataSet, "DataSet");
        Recorded(store, "DataStore");
    }

    [Then("the records and the moves were written in one unit that committed")]
    public void OneUnitThatCommitted()
    {
        var unit = scenario.Unit.ShouldNotBeNull();
        unit.Committed.ShouldBeTrue();
        unit.RolledBack.ShouldBeFalse();
        unit.Kept.Count(container => container == PromotionUnitStore.WorkspaceContainer).ShouldBe(1);
        unit.Kept.Count(container => container == PromotionUnitStore.OwnsContainer).ShouldBe(2);
        unit.Kept.Count(container => container == PromotionUnitStore.MovedContainer).ShouldBe(2);
    }

    [Then("the promotions of {string} list both as arrived, and the promotions of {string} list both as left")]
    public async Task TheListingsSayArrivedAndLeft(string target, string source)
    {
        var arrived = await scenario.List(target, TestContext.Current.CancellationToken);
        var left = await scenario.List(source, TestContext.Current.CancellationToken);
        var promoted = scenario.SavedPromotions.Select(saved => saved.Name).OrderBy(label => label, StringComparer.Ordinal).ToList();
        promoted.Count.ShouldBe(2);
        arrived.Arrived.Select(record => record.Label).OrderBy(label => label, StringComparer.Ordinal).ShouldBe(promoted);
        left.Left.Select(record => record.Label).OrderBy(label => label, StringComparer.Ordinal).ShouldBe(promoted);
        arrived.Left.ShouldBeEmpty();
        left.Arrived.ShouldBeEmpty();
    }

    [Then("the promotion fails with the failure of that write, passed up unchanged")]
    public void TheFailureOfTheWrite() => PassedUp();

    [Then("the promotion fails with the failure of that read, passed up unchanged")]
    public void TheFailureOfTheRead() => PassedUp();

    [Then("the unit rolled back and {string} still owns the data set {string} and the data store {string} and no record exists")]
    public void RolledBackAndStillOwnsBoth(string source, string dataSet, string store)
    {
        var unit = scenario.Unit.ShouldNotBeNull();
        unit.RolledBack.ShouldBeTrue();
        unit.Committed.ShouldBeFalse();
        unit.Kept.ShouldBeEmpty();
        Owns(source, "DataSet", dataSet).ShouldBeTrue();
        Owns(source, "DataStore", store).ShouldBeTrue();
        Owns(scenario.LastTarget, "DataSet", dataSet).ShouldBeFalse();
        Owns(scenario.LastTarget, "DataStore", store).ShouldBeFalse();
    }

    [Then("the unit rolled back and nothing was kept")]
    public void RolledBackAndNothingKept()
    {
        var unit = scenario.Unit.ShouldNotBeNull();
        unit.RolledBack.ShouldBeTrue();
        unit.Committed.ShouldBeFalse();
        unit.Kept.ShouldBeEmpty();
    }

    [Then("the promotion is refused with {string} naming {string}")]
    public void RefusedNaming(string code, string item) => Refused(code, item);

    [Then("the promotion is refused with {string} naming {string} and with {string} naming {string}")]
    public void RefusedNamingTwice(string firstCode, string firstItem, string secondCode, string secondItem)
    {
        Refused(firstCode, firstItem);
        Refused(secondCode, secondItem);
    }

    [Then("the promotion is refused with {string}")]
    public void RefusedWith(string code)
    {
        Answer.IsFailure.ShouldBeTrue("the promotion should have been refused");
        var expected = WorkspacesResultCodes.ByName(code).Code;
        Answer.Messages.ShouldContain(message => string.Equals(message.Code, expected, StringComparison.Ordinal), $"no message carries {expected} ({code})");
    }

    [Then("the promotion is refused with the 403 of the access policy, unchanged")]
    public void RefusedWithThe403() => PassedUp();

    [Then("the promotion is refused with the 404 of the access policy, unchanged")]
    public void RefusedWithThe404() => PassedUp();

    [Then("the promotion is refused with the refusal of the gate, unchanged")]
    public void RefusedWithTheGate() => PassedUp();

    [Then("the promotion is refused with the refusal of the data set's update permission, unchanged")]
    public void RefusedWithTheUpdatePermission() => RefusedWith("DataSetUpdateNotPermitted");

    [Then("nothing was written")]
    public void NothingWasWritten()
    {
        var unit = scenario.Unit.ShouldNotBeNull();
        unit.Made.ShouldBeEmpty();
        unit.Kept.ShouldBeEmpty();
        unit.Committed.ShouldBeFalse();
        scenario.SavedPromotions.ShouldBeEmpty();
    }

    [Then("{string} still owns the data set {string} and no record exists")]
    public void StillOwnsTheDataSet(string source, string dataSet)
    {
        Owns(source, "DataSet", dataSet).ShouldBeTrue();
        NothingWasWritten();
    }

    [Then("the refusals carry the codes and numbers of the plan")]
    public static void TheCodesCarryTheNumbers(Table table)
    {
        foreach (var row in table.Rows)
            WorkspacesResultCodes.ByName(row["code"]).Code.ShouldBe($"Workspaces-{row["number"]}", row["code"]);
    }

    private Result<IReadOnlyList<WorkspacePromotionRecord>> Answer =>
        scenario.Answer ?? throw new InvalidOperationException("No promotion has been made yet.");

    private static Result Coded(string text, string code) => Failure.From(new GenericMessage(MessageSeverity.Error, text, code));

    private Task Promote(string source, string target, params (string Kind, string Name)[] items) =>
        scenario.Promote(source, target, [.. items.Select(item => new PromotionItemRequest(item.Kind, scenario.Stated(item.Kind, item.Name).Id))], TestContext.Current.CancellationToken);

    // The movers wrote the first item before the second: an item the set carries is written before the item that reaches it.
    private void WrittenBefore((string Kind, string Name) first, (string Kind, string Name) second)
    {
        var written = scenario.Unit.ShouldNotBeNull().Arrived;
        var firstAt = written.IndexOf(scenario.Stated(first.Kind, first.Name).Id);
        var secondAt = written.IndexOf(scenario.Stated(second.Kind, second.Name).Id);
        firstAt.ShouldBeGreaterThanOrEqualTo(0, $"the {first.Kind} '{first.Name}' was not written");
        secondAt.ShouldBeGreaterThanOrEqualTo(0, $"the {second.Kind} '{second.Name}' was not written");
        firstAt.ShouldBeLessThan(secondAt);
    }

    // What the store holds: whether the workspace holds a current Owns row for the item.
    private bool Owns(string workspace, string kind, string item) =>
        scenario.Unit.ShouldNotBeNull().Owns(scenario.Workspace(workspace).Id, kind, scenario.Stated(kind, item).Id);

    // A refusal carries the code, and a message of that code names the item by its label or by its id, as the code's own message does.
    private void Refused(string code, string item)
    {
        Answer.IsFailure.ShouldBeTrue("the promotion should have been refused");
        var expected = WorkspacesResultCodes.ByName(code).Code;
        var found = Answer.Messages.Where(message => string.Equals(message.Code, expected, StringComparison.Ordinal)).ToList();
        found.ShouldNotBeEmpty($"no message carries {expected} ({code})");
        var named = scenario.Named(item).Select(spec => spec.Id.ToString("D")).Append(item).ToList();
        found.ShouldContain(message => named.Any(name => message.Message.Contains(name, StringComparison.Ordinal)), $"no {code} message names '{item}'");
    }

    // The answer carries every message of the failure a double gave, with its code and its text: nothing was invented or dropped on the way up.
    private void PassedUp()
    {
        var expected = _expected.ShouldNotBeNull();
        Answer.IsFailure.ShouldBeTrue("the promotion should have failed");
        foreach (var message in expected.Messages)
        {
            Answer.Messages.ShouldContain(
                answered => string.Equals(answered.Code, message.Code, StringComparison.Ordinal) && string.Equals(answered.Message, message.Message, StringComparison.Ordinal),
                $"the answer lacks the message '{message.Message}' ({message.Code})");
        }
    }

    // One record of the target's save: the source workspace, the kind, the item's id and label, the caller and a time.
    private void Recorded(string item, string kind)
    {
        var spec = scenario.Stated(kind, item);
        var record = scenario.SavedPromotions.Single(saved => saved.ResourceId == spec.Id);
        record.Name.ShouldBe(item);
        record.ResourceType.ShouldBe(kind);
        record.FromWorkspaceId.ShouldBe(scenario.Workspace(scenario.LastSource).Id);
        record.PromotedByUserId.ShouldBe(scenario.CallerId);
        record.PromotedAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-5));
    }
}
