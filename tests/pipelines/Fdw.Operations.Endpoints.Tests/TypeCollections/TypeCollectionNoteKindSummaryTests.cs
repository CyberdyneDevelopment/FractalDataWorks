using System;
using System.Linq;
using System.Text.Json;
using Fdw.Operations.Endpoints.TypeCollections;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Workspaces.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.TypeCollections;

/// <summary>
/// FDW-9047: the type-collection value listing gives a workspace note kind's two facts, whether a note of the kind can be marked answered and whether it
/// names the note it answers, so a console offers Comment, Question and Reply without switching on a name; an option that is not a note kind lists neither.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Operations")]
public class TypeCollectionNoteKindSummaryTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(typeof(CommentWorkspaceNoteKindOption), false)]
    [InlineData(typeof(QuestionWorkspaceNoteKindOption), true)]
    [InlineData(typeof(ReplyWorkspaceNoteKindOption), false)]
    public void ANoteKindListsWhetherItCanBeAnswered(Type kind, bool expected)
    {
        TypeCollectionResolver.ToSummary((IWorkspaceNoteKind)Activator.CreateInstance(kind)!).CanBeAnswered.ShouldBe(expected);
    }

    [Theory]
    [InlineData(typeof(CommentWorkspaceNoteKindOption), false)]
    [InlineData(typeof(QuestionWorkspaceNoteKindOption), false)]
    [InlineData(typeof(ReplyWorkspaceNoteKindOption), true)]
    public void ANoteKindListsWhetherItNeedsAParent(Type kind, bool expected)
    {
        TypeCollectionResolver.ToSummary((IWorkspaceNoteKind)Activator.CreateInstance(kind)!).NeedsParent.ShouldBe(expected);
    }

    [Fact]
    public void EveryRegisteredNoteKindListsWhatItStates()
    {
        // Why the options are read first: the resolver scans the loaded assemblies, and reading them loads this one.
        WorkspaceNoteKinds.All().Select(kind => kind.Name).Order().ShouldBe(["Comment", "Question", "Reply"]);

        foreach (var kind in WorkspaceNoteKinds.All())
        {
            var summary = TypeCollectionResolver.ToSummary(kind);

            summary.CanBeAnswered.ShouldBe(kind.CanBeAnswered);
            summary.NeedsParent.ShouldBe(kind.NeedsParent);
        }
    }

    [Fact]
    public void AnOptionOfAnotherWorkspaceCollectionListsNeither()
    {
        var summary = TypeCollectionResolver.ToSummary(new ActiveWorkspaceStatusOption());

        summary.CanBeAnswered.ShouldBeNull();
        summary.NeedsParent.ShouldBeNull();
    }

    [Fact]
    public void AnOptionOfAnotherPackageListsNeither()
    {
        var summary = TypeCollectionResolver.ToSummary(new MergeJoinComponentType());

        summary.CanBeAnswered.ShouldBeNull();
        summary.NeedsParent.ShouldBeNull();
    }

    [Fact]
    public void TheFactsAreListedUnderTheNamesTheConsoleReads()
    {
        var json = JsonSerializer.Serialize(TypeCollectionResolver.ToSummary(new ReplyWorkspaceNoteKindOption()), Web);

        json.ShouldContain("\"canBeAnswered\":false");
        json.ShouldContain("\"needsParent\":true");
    }

    [Fact]
    public void TheCollectionIsFoundByName()
    {
        WorkspaceNoteKinds.All().ShouldNotBeEmpty();

        TypeCollectionResolver.FindCollectionType("WorkspaceNoteKinds").ShouldNotBeNull();
    }
}
