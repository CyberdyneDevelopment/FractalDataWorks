using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8978, clauses 1 and 5 of its plan: a note kind states by property whether it can be answered and whether it needs a parent (a Reply is never answered, only a
/// Question is), and the write rules refuse a missing or unknown kind, a parent a kind does not take, a parent it needs and does not name, and a parent of another subject.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Workspaces")]
public class WorkspaceNoteKindsTests
{
    private static readonly Guid SubjectId = Guid.NewGuid();

    private static INoteImplementationConfiguration Parent(string subjectKind, Guid subjectId)
    {
        var parent = new Mock<INoteImplementationConfiguration>();
        parent.SetupGet(p => p.SubjectType).Returns(subjectKind);
        parent.SetupGet(p => p.SubjectId).Returns(subjectId);
        return parent.Object;
    }

    [Theory]
    [InlineData("Comment", false, false)]
    [InlineData("Question", true, false)]
    [InlineData("Reply", false, true)]
    public void EachKindStatesWhetherItCanBeAnsweredAndWhetherItNeedsAParent(string name, bool canBeAnswered, bool needsParent)
    {
        var kind = WorkspaceNoteKinds.ByName(name);

        ReferenceEquals(kind, WorkspaceNoteKinds.NotFound).ShouldBeFalse(name);
        kind.CanBeAnswered.ShouldBe(canBeAnswered, name);
        kind.NeedsParent.ShouldBe(needsParent, name);
    }

    [Fact]
    public void TheKindsAreCommentQuestionAndReplyAndOnlyAQuestionCanBeAnswered()
    {
        WorkspaceNoteKinds.All().Select(kind => kind.Name).Order(StringComparer.Ordinal).ShouldBe(["Comment", "Question", "Reply"]);
        WorkspaceNoteKinds.All().Where(kind => kind.CanBeAnswered).Select(kind => kind.Name).ShouldBe(["Question"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ANoteThatStatesNoKindIsRefusedNamingTheKinds(string? stated)
    {
        var kind = WorkspaceNoteRules.Kind("Quakes", stated, NullLogger.Instance);

        kind.IsFailure.ShouldBeTrue();
        kind.Code.ShouldBeOfType<WorkspaceNoteKindNotStatedCode>();
    }

    [Fact]
    public void ANoteThatStatesAKindThereIsNotIsRefused()
    {
        var kind = WorkspaceNoteRules.Kind("Quakes", "Rant", NullLogger.Instance);

        kind.IsFailure.ShouldBeTrue();
        kind.Code.ShouldBeOfType<WorkspaceNoteKindUnknownCode>();
    }

    [Fact]
    public void AKindThatIsStatedIsAnswered()
    {
        var kind = WorkspaceNoteRules.Kind("Quakes", "Question", NullLogger.Instance);

        kind.IsSuccess.ShouldBeTrue();
        kind.ShouldHaveSucceeded().ShouldNotBeNull().Name.ShouldBe("Question");
    }

    [Theory]
    [InlineData("Comment")]
    [InlineData("Question")]
    public void AKindThatTakesNoParentRefusesOneAndAcceptsNone(string name)
    {
        var kind = WorkspaceNoteKinds.ByName(name);

        WorkspaceNoteRules.Parent("Quakes", kind, Guid.NewGuid(), Parent("DataSet", SubjectId), "DataSet", SubjectId, NullLogger.Instance)
            .Code.ShouldBeOfType<WorkspaceNoteParentNotAllowedCode>();
        WorkspaceNoteRules.Parent("Quakes", kind, null, null, "DataSet", SubjectId, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AReplyThatNamesNoParentIsRefused()
    {
        WorkspaceNoteRules.Parent("Quakes", WorkspaceNoteKinds.ByName("Reply"), null, null, "DataSet", SubjectId, NullLogger.Instance)
            .Code.ShouldBeOfType<WorkspaceNoteParentRequiredCode>();
    }

    [Fact]
    public void AReplyWhoseParentIsNotAnotherNoteOfTheWorkspaceIsRefusedAsNotFound()
    {
        WorkspaceNoteRules.Parent("Quakes", WorkspaceNoteKinds.ByName("Reply"), Guid.NewGuid(), null, "DataSet", SubjectId, NullLogger.Instance)
            .Code.ShouldBeOfType<WorkspaceChildNotFoundCode>();
    }

    [Theory]
    [InlineData("DataSet", false)]
    [InlineData("Workspace", true)]
    public void AReplyWhoseParentIsAboutAnotherSubjectIsRefused(string parentKind, bool sameId)
    {
        WorkspaceNoteRules.Parent(
                "Quakes", WorkspaceNoteKinds.ByName("Reply"), Guid.NewGuid(), Parent(parentKind, sameId ? SubjectId : Guid.NewGuid()), "DataSet", SubjectId, NullLogger.Instance)
            .Code.ShouldBeOfType<WorkspaceNoteParentMismatchCode>();
    }

    [Fact]
    public void AReplyWhoseParentIsAboutTheSameSubjectIsAccepted()
    {
        WorkspaceNoteRules.Parent(
                "Quakes", WorkspaceNoteKinds.ByName("Reply"), Guid.NewGuid(), Parent("DataSet", SubjectId), "DataSet", SubjectId, NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Comment", false)]
    [InlineData("Reply", false)]
    [InlineData("Question", true)]
    public void OnlyAQuestionCanBeMarkedAnswered(string name, bool allowed)
    {
        var answerable = WorkspaceNoteRules.Answerable("Quakes", Guid.NewGuid(), WorkspaceNoteKinds.ByName(name), NullLogger.Instance);

        answerable.IsSuccess.ShouldBe(allowed, name);
        if (!allowed)
            answerable.Code.ShouldBeOfType<WorkspaceNoteCannotBeAnsweredCode>();
    }
}
