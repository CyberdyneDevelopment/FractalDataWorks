using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Links;

namespace Fdw.Documents.Records.Abstractions.Tests;

/// <summary>Tests for the target of a link in the commands that take one (FDW-10692): its id may be of any version and may not be empty.</summary>
public sealed class LinkTargetCommandTests
{
    private const string DatabaseMadeId = "7f0c2a51-3b7e-4d0a-9c55-0d2f6a1b8e34";
    private const string ApplicationMadeId = "01939f3e-7c10-7a2b-8f00-5a1c2d3e4f50";

    private static readonly Guid Organization = Guid.CreateVersion7();

    private sealed record Link(Guid Id, string TargetKind, Guid TargetId) : IDocumentLink
    {
        public Guid OrganizationId => Organization;
        public Guid DocumentId { get; } = Guid.CreateVersion7();
        public string LinkKind => "BelongsToWorkspace";
    }

    [Theory]
    [InlineData(DatabaseMadeId)]
    [InlineData(ApplicationMadeId)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ATargetIdOfAnyVersionHasNoProblem(string id)
    {
        new ListLinksToCommand(Organization, "Workspace", Guid.Parse(id)).FirstProblem().ShouldBeNull();
        new LinkTargetExistsCommand(Organization, "Workspace", Guid.Parse(id)).FirstProblem().ShouldBeNull();
        new AddDocumentLinkCommand(Organization, new Link(Guid.CreateVersion7(), "Workspace", Guid.Parse(id)), 0).FirstProblem().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void AnEmptyTargetIdIsRefused()
    {
        new ListLinksToCommand(Organization, "Workspace", Guid.Empty).FirstProblem().ShouldBe("the target id is empty");
        new LinkTargetExistsCommand(Organization, "Workspace", Guid.Empty).FirstProblem().ShouldBe("the target id is empty");
        new AddDocumentLinkCommand(Organization, new Link(Guid.CreateVersion7(), "Workspace", Guid.Empty), 0).FirstProblem().ShouldBe("the target id is empty");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void ATargetWithNoKindIsRefused()
    {
        new ListLinksToCommand(Organization, " ", Guid.NewGuid()).FirstProblem().ShouldBe("the target kind is not given");
        new LinkTargetExistsCommand(Organization, " ", Guid.NewGuid()).FirstProblem().ShouldBe("the target kind is not given");
        new AddDocumentLinkCommand(Organization, new Link(Guid.CreateVersion7(), " ", Guid.NewGuid()), 0).FirstProblem().ShouldBe("the target kind is not given");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public void TheIdsOfTheLinkAndOfADocumentMustStillBeUuidV7()
    {
        new AddDocumentLinkCommand(Organization, new Link(Guid.Parse(DatabaseMadeId), "Workspace", Guid.Parse(DatabaseMadeId)), 0).FirstProblem().ShouldNotBeNull();
        new RemoveDocumentLinkCommand(Organization, Guid.Parse(DatabaseMadeId), 0).FirstProblem().ShouldNotBeNull();
        new ListLinksFromCommand(Organization, Guid.Parse(DatabaseMadeId)).FirstProblem().ShouldNotBeNull();
    }
}
