using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>The steps of DocumentLinkTargets.feature (FDW-8979): the real store, the real link rule, the real cited source and the real composition over a fake connection and fake domains.</summary>
[Binding]
internal sealed class DocumentLinkTargetsSteps(DocumentLinkTargetsState state)
{
    [Given("the organization's DocumentRecord connection answers the target kinds {string} and {string} and the link kind {string}")]
    public void TheConnectionAnswers(string first, string second, string linkKind)
    {
        linkKind.ShouldBe("Replaces");
        state.ConnectionKinds.AddRange([first, second]);
    }

    [Given("the {string} {string} is current in its domain")]
    public void IsCurrent(string kind, string name) =>
        state.Cited.Stand("probe." + kind, state.IdOf(name), CitedStates.Current, DocumentLinkTargetsState.Tenant);

    [Given("the {string} {string} is retired in its domain")]
    public void IsRetired(string kind, string name) => state.Cited.Stand("probe." + kind, state.IdOf(name), CitedStates.Retired);

    [Given("the {string} {string} is current in its domain but its row states another tenant")]
    public void BelongsToAnotherTenant(string kind, string name) =>
        state.Cited.Stand("probe." + kind, state.IdOf(name), CitedStates.Current, DocumentLinkTargetsState.OtherTenant);

    [Given("the {string} {string} stands unchecked in its domain")]
    public void StandsUnchecked(string kind, string name) => state.Cited.Stand("probe." + kind, state.IdOf(name), CitedStates.Unchecked);

    [Given("the read of the {string} domain fails")]
    public void TheReadFails(string kind) => state.Cited.Fail("probe." + kind);

    [Given("the connection finds the {string} {string}")]
    public void TheConnectionFinds(string kind, string name)
    {
        state.ConnectionKinds.ShouldContain(kind);
        state.IdOf(name);
        state.ConnectionFinds = true;
    }

    [Given("another source also claims the kind {string}")]
    public void AnotherSourceClaims(string kind) => state.OtherSources.Add(new FakeLinkTargetSource(kind));

    [Given("the connection also answers the target kind {string}")]
    public void TheConnectionAlsoAnswers(string kind) => state.ConnectionKinds.Add(kind);

    [When("a document is linked to the {string} {string}")]
    public async Task ADocumentIsLinked(string kind, string name) =>
        state.Answer = (await state.Store().Links.Add(
            DocumentLinkTargetsState.Organization, state.Link(kind, name), 7, TestContext.Current.CancellationToken)).WithoutValue();

    [When("the sources are checked")]
    public void TheSourcesAreChecked() =>
        state.Answer = LinkTargetSources.Check([new CitedLinkTargetSource(state.Cited), .. state.OtherSources], [], NullLogger.Instance);

    [Then("the link is accepted")]
    public void TheLinkIsAccepted()
    {
        var answer = state.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
    }

    [Then("the link is refused {word}")]
    public void TheLinkIsRefused(string code) => Refused(code);

    [Then("the check is refused {word} naming the kind {string} and both sources")]
    public void TheCheckIsRefused(string code, string kind)
    {
        var refused = Refused(code);
        var message = refused.FormatMessage(state.Answer.ShouldNotBeNull().Details);
        message.ShouldContain(kind);
        message.ShouldContain(nameof(CitedLinkTargetSource));
        message.ShouldContain(nameof(FakeLinkTargetSource));
    }

    [Then("the refusal lists the kinds {string} in any order")]
    public void TheRefusalLists(string kinds)
    {
        var answer = state.Answer.ShouldNotBeNull();
        var message = answer.Code.ShouldNotBeNull().FormatMessage(answer.Details.ShouldNotBeNull());
        foreach (var kind in kinds.Split(", "))
        {
            message.ShouldContain(kind);
        }
    }

    [Then("the link is refused for the target not being checked")]
    public void TheLinkIsRefusedNotChecked() => Refused("DocumentLinkTargetNotChecked");

    [Then("the link is refused with the domain's own failure")]
    public void TheLinkIsRefusedWithTheDomainsFailure()
    {
        var answer = state.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeFalse();
        answer.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
        answer.Code.ShouldNotBeSameAs(DocumentRecordResultCodes.ByName("DocumentLinkTargetNotFound"));
    }

    [Then("the domain was asked for the {string} {string}")]
    public void TheDomainWasAsked(string kind, string name) => state.Cited.Asked.ShouldContain(("probe." + kind, state.IdOf(name)));

    private IResultCode Refused(string code)
    {
        var answer = state.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeFalse();
        var expected = DocumentRecordResultCodes.ByName(code);
        answer.Code.ShouldBeSameAs(expected);
        return expected;
    }
}
