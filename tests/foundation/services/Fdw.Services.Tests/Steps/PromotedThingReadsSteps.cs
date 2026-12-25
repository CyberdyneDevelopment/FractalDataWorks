using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of PromotedThingReads.feature (FDW-8984).</summary>
[Binding]
internal sealed class PromotedThingReadsSteps
{
    private readonly PromotedThingReadsScenario _scenario;

    public PromotedThingReadsSteps(PromotedThingReadsScenario scenario)
    {
        _scenario = scenario;
    }

    [Given("a Data Development workspace {string} and a Data workspace {string}")]
    public void TwoWorkspaces(string development, string permanent)
    {
        _scenario.AddWorkspace(development, holdsDevelopmentWork: true);
        _scenario.AddWorkspace(permanent, holdsDevelopmentWork: false);
    }

    [Given("a Data Development workspace {string}")]
    public void ADevelopmentWorkspace(string name) => _scenario.AddWorkspace(name, holdsDevelopmentWork: true);

    [Given("the {word} {string} was promoted from {string} into {string} by {string} on {string}")]
    public void Promoted(string kind, string thing, string from, string into, string by, string on) => _scenario.Promote(kind, thing, from, into, by, on);

    [Given("the {word} {string} is owned by {string}")]
    public void Owned(string kind, string thing, string workspace)
    {
        _scenario.Workspace(workspace);
        _scenario.Thing(kind, thing);
    }

    [Given("{string} holds the note {string} about {string}")]
    public void ANote(string workspace, string body, string thing) => _scenario.Note(workspace, "Comment", body, thing, answered: false);

    [Given("{string} holds the unanswered question {string} about {string}")]
    public void AnOpenQuestion(string workspace, string body, string thing) => _scenario.Note(workspace, "Question", body, thing, answered: false);

    [Given("{string} holds the question {string} about {string} answered")]
    public void AnAnsweredQuestion(string workspace, string body, string thing) => _scenario.Note(workspace, "Question", body, thing, answered: true);

    [Given("{string} holds the reply {string} about {string}")]
    public void AReply(string workspace, string body, string thing) => _scenario.Note(workspace, "Reply", body, thing, answered: false);

    [Given("{string} holds {int} documents and {string} holds {int}")]
    public void Documents(string first, int firstCount, string second, int secondCount)
    {
        _scenario.Documents(first, firstCount);
        _scenario.Documents(second, secondCount);
    }

    [Given("the setting PromotionRequiresQuestionsAnswered is off")]
    public void QuestionsNotRequired() => _scenario.RequiresQuestionsAnswered = false;

    [When("{string} is read by someone who may view {string}")]
    public async Task ReadByViewer(string thing, string viewable)
    {
        _scenario.ReaderMayView([viewable]);
        await ReadPromotedFrom(thing);
    }

    [When("{string} is read by someone who may not view {string}")]
    public async Task ReadByNonViewer(string thing, string hidden)
    {
        _scenario.ReaderMayViewAllExcept(hidden);
        await ReadPromotedFrom(thing);
    }

    [When("the notes about {string} are read from {string} by someone who may view every workspace")]
    public async Task NotesOfEveryone(string thing, string from)
    {
        _scenario.ReaderMayView(null);
        await ReadNotes(thing, from);
    }

    [When("the notes about {string} are read from {string} by someone who may view only {string}")]
    public async Task NotesOfOne(string thing, string from, string only)
    {
        _scenario.ReaderMayView([only]);
        await ReadNotes(thing, from);
    }

    [When("the notes about {string} are read from {string} and whether the reader may view {string} cannot be decided")]
    public async Task NotesUndecided(string thing, string from, string undecided)
    {
        _scenario.ReaderMayView(null);
        _scenario.ViewCannotBeDecided(undecided);
        await ReadNotes(thing, from);
    }

    [When("the notes of {string} are asked for with a subject kind only")]
    public void KindOnly(string workspace) =>
        _scenario.Refusal = WorkspaceSubjectFilter.Stated(workspace, "DataSet", null, NullLogger.Instance);

    [When("the notes of {string} are asked for with a subject id only")]
    public void IdOnly(string workspace) =>
        _scenario.Refusal = WorkspaceSubjectFilter.Stated(workspace, null, Guid.CreateVersion7(), NullLogger.Instance);

    [When("{string} and {string} are judged for promotion from {string} into {string}")]
    public async Task JudgedTogether(string first, string second, string from, string into) => await Judge([first, second], from, into);

    [When("{string} is judged for promotion from {string} into {string}")]
    public async Task JudgedAlone(string thing, string from, string into) => await Judge([thing], from, into);

    [When("the readiness of {string} is read by someone who may view it")]
    public async Task Readiness(string workspace)
    {
        _scenario.ReaderMayView(null);
        await CountReadiness(workspace);
    }

    [When("the readiness of {string} is read by someone who may view it and may not read its documents")]
    public async Task ReadinessWithoutDocumentStanding(string workspace)
    {
        _scenario.ReaderMayView(null);
        _scenario.ReaderMayNotReadDocuments();
        await CountReadiness(workspace);
    }

    [Then("it was promoted from {string} by {string} on {string}")]
    public void PromotedFrom(string source, string by, string on)
    {
        var from = Answer();
        from.WorkspaceName.ShouldBe(source);
        from.WorkspaceId.ShouldBe(_scenario.Workspace(source).Id);
        from.PromotedByName.ShouldBe(by);
        from.PromotedAt.ShouldBe(DateTimeOffset.Parse(on, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Then("it answers no promoted-from")]
    public void NoPromotedFrom()
    {
        _scenario.PromotedFrom!.IsSuccess.ShouldBeTrue(_scenario.PromotedFrom.CurrentMessage);
        _scenario.PromotedFrom.Value.ShouldBeNull();
    }

    [Then("it answers that it was promoted and names no workspace, nobody and no time")]
    public void PromotedAndNothingMore()
    {
        var from = Answer();
        from.ShouldBe(WorkspacePromotedFrom.Hidden, "null alone means never promoted; a hidden source says only that it was promoted");
        from.WorkspaceId.ShouldBeNull();
        from.WorkspaceName.ShouldBeNull();
        from.PromotedByUserId.ShouldBeNull();
        from.PromotedByName.ShouldBeNull();
        from.PromotedAt.ShouldBeNull();
    }

    [Then("the notes are {string} from {string}")]
    public void NotesAre(string body, string workspace) => Notes().ShouldBe([(body, workspace)]);

    [Then("the notes are {string} from {string} and {string} from {string}")]
    public void NotesAreTwo(string firstBody, string firstWorkspace, string secondBody, string secondWorkspace) =>
        Notes().ShouldBe([(firstBody, firstWorkspace), (secondBody, secondWorkspace)]);

    [Then("nothing in the answer mentions {string}")]
    public void NothingMentions(string workspace)
    {
        var read = _scenario.Notes!;
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value!.Any(about => about.WorkspaceName == workspace || about.Note.WorkspaceId == _scenario.Workspace(workspace).Id).ShouldBeFalse();
    }

    // Worded apart from UnattachedRowSteps' 'the read is refused with the code {string}' (FDW-8360), which compares the full code number: this one compares the
    // code's name, and one step text binds once in the assembly (r846 AmbiguousBindingException).
    [Then("the read is refused with the code named {string}")]
    public void RefusedWith(string code)
    {
        IGenericResult refused = _scenario.Refusal is { } stated ? stated : _scenario.Notes.ShouldNotBeNull("The scenario read neither a refusal nor the notes.");
        refused.IsFailure.ShouldBeTrue("The read was expected to be refused.");
        refused.Code.ShouldNotBeNull("The refusal carries no code.").Name.ShouldBe(code);
    }

    [Then("the refusal says the {string} is not stated")]
    public void SaysMissing(string missing) => _scenario.Refusal!.CurrentMessage!.ShouldContain(missing);

    [Then("the promotion is refused with the code {string}")]
    public void PromotionRefused(string code)
    {
        _scenario.Refusals.Count.ShouldBe(1, "one refusal covers the whole set");
        _scenario.Refusals[0].Code!.Name.ShouldBe(code);
    }

    [Then("the refusal lists the questions {string} and {string} by their notes, not their text")]
    public void Lists(string first, string second)
    {
        var message = _scenario.Refusals[0].CurrentMessage!;
        message.ShouldContain(_scenario.NoteIdOf(first).ToString("D", System.Globalization.CultureInfo.InvariantCulture));
        message.ShouldContain(_scenario.NoteIdOf(second).ToString("D", System.Globalization.CultureInfo.InvariantCulture));
        message.ShouldNotContain(first);
        message.ShouldNotContain(second);
    }

    [Then("the promotion is not refused for questions")]
    public void NotRefused() => _scenario.Refusals.ShouldBeEmpty();

    [Then("it counts {int} open question(s) and {int} document(s)")]
    public void Counts(int questions, int documents)
    {
        _scenario.Readiness.OpenQuestions.ShouldBe(questions);
        _scenario.Readiness.Documents.ShouldBe(documents);
    }

    [Then("it states no documents count")]
    public void NoDocumentsCount() => _scenario.Readiness.Documents.ShouldBeNull();

    private WorkspacePromotedFrom Answer()
    {
        _scenario.PromotedFrom!.IsSuccess.ShouldBeTrue(_scenario.PromotedFrom.CurrentMessage);
        return _scenario.PromotedFrom.Value.ShouldNotBeNull();
    }

    private (string Body, string Workspace)[] Notes()
    {
        _scenario.Notes!.IsSuccess.ShouldBeTrue(_scenario.Notes.CurrentMessage);
        return [.. _scenario.Notes.Value!.Select(about => (about.Note.Body, about.WorkspaceName))];
    }

    private async Task ReadPromotedFrom(string thing)
    {
        var (kind, id) = _scenario.Thing(thing);
        _scenario.PromotedFrom = await _scenario.Sources().PromotedFrom(kind, id, TestContext.Current.CancellationToken);
    }

    private async Task ReadNotes(string thing, string from)
    {
        var (kind, id) = _scenario.Thing(thing);
        _scenario.Notes = await _scenario.Discussion().About(_scenario.Workspace(from), kind, id, TestContext.Current.CancellationToken);
    }

    private async Task Judge(string[] things, string from, string into)
    {
        using var services = _scenario.Services();
        var judgement = new PromotionJudgement(
            _scenario.Workspace(from), _scenario.Workspace(into),
            [.. things.Select(name =>
            {
                var (kind, id) = _scenario.Thing(name);
                return new PromotionItem(Fdw.Services.Workspaces.Abstractions.WorkspaceItemTypes.ByName(kind), id);
            })],
            new Mock<IWorkspaceResourceMovers>(MockBehavior.Strict).Object, NullLogger.Instance, services);

        var judged = await new OpenQuestionsPromotionRefusal().Judge(judgement, TestContext.Current.CancellationToken);
        judged.IsSuccess.ShouldBeTrue(judged.CurrentMessage);
        _scenario.Refusals.AddRange(judged.Value!);
    }

    private async Task CountReadiness(string workspace)
    {
        using var services = _scenario.Services();
        foreach (var count in WorkspaceReadinessCounts.All())
        {
            var counted = await count.Count(_scenario.Workspace(workspace), _scenario.Readiness, services, NullLogger.Instance, TestContext.Current.CancellationToken);
            counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        }
    }
}
