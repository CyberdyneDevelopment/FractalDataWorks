using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8978: a subject kind has one label source and a source labels only a kind a note may be about (refused at Initialize); the labels of a list of notes are
/// read once for each kind, whatever the number of subjects, and a kind with no source, a subject that is gone and a failed read each answer as they state.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Workspaces")]
public class WorkspaceSubjectLabelsTests
{
    [Fact]
    public void TwoSourcesOfOneKindAreRefusedNamingBoth()
    {
        var result = WorkspaceSubjectLabelSources.Check([new FirstSource("DataSet"), new SecondSource("DataSet")], NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<WorkspaceSubjectLabelKindClaimedTwiceCode>();
    }

    [Fact]
    public void ASourceOfAKindNoNoteMayBeAboutIsRefused()
    {
        var result = WorkspaceSubjectLabelSources.Check([new FirstSource("NotAItemType")], NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<WorkspaceSubjectLabelKindUnknownCode>();
    }

    [Fact]
    public void OneSourceForEachKindIsAccepted()
    {
        WorkspaceSubjectLabelSources.Check([new FirstSource(WorkspaceNoteSubjects.WorkspaceKind), new SecondSource("DataSet")], NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task TheLabelsOfManySubjectsOfOneKindAreOneRead()
    {
        var source = new FirstSource("DataSet");
        var ids = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToList();
        source.Known = ids.ToDictionary(id => id, id => $"set {id}");

        var labels = await new WorkspaceSubjectLabels([source], NullLogger<WorkspaceSubjectLabels>.Instance)
            .Of(ids.Select(id => ("DataSet", id)).Concat(ids.Select(id => ("DataSet", id))), TestContext.Current.CancellationToken);

        labels.HasSucceeded(out var labelsValue).ShouldBeTrue();
        labelsValue.ShouldNotBeNull("a list read that succeeded answers its labels");
        source.Reads.ShouldBe(1);
        source.IdsRead.ShouldBe(50);
        labelsValue.Count.ShouldBe(50);
        labelsValue.Values.ShouldAllBe(label => label.State == WorkspaceSubjectLabelStates.Resolved);
    }

    [Fact]
    public async Task ASubjectThatIsGoneAnswersSubjectNotFoundAndAKindWithNoSourceAnswersKindStatesNoLabel()
    {
        var present = Guid.NewGuid();
        var gone = Guid.NewGuid();
        var source = new FirstSource("DataSet") { Known = new Dictionary<Guid, string> { [present] = "Orders" } };

        var labels = await new WorkspaceSubjectLabels([source], NullLogger<WorkspaceSubjectLabels>.Instance)
            .Of([("DataSet", present), ("DataSet", gone), ("Pipeline", gone)], TestContext.Current.CancellationToken);

        labels.ShouldHaveSucceeded().ShouldNotBeNull("a list read that succeeded answers its labels");

        labels.ShouldHaveSucceeded()[("DataSet", present)].Label.ShouldBe("Orders");
        labels.ShouldHaveSucceeded()[("DataSet", present)].State.ShouldBe(WorkspaceSubjectLabelStates.Resolved);
        labels.ShouldHaveSucceeded()[("DataSet", gone)].Label.ShouldBeNull();
        labels.ShouldHaveSucceeded()[("DataSet", gone)].State.ShouldBe(WorkspaceSubjectLabelStates.SubjectNotFound);
        labels.ShouldHaveSucceeded()[("Pipeline", gone)].Label.ShouldBeNull();
        labels.ShouldHaveSucceeded()[("Pipeline", gone)].State.ShouldBe(WorkspaceSubjectLabelStates.KindStatesNoLabel);
    }

    [Fact]
    public async Task AFailedReadIsPassedUpAndNoLabelIsInvented()
    {
        var source = new FirstSource("DataSet") { Fails = true };

        var one = await new WorkspaceSubjectLabels([source], NullLogger<WorkspaceSubjectLabels>.Instance).Of("DataSet", Guid.NewGuid(), TestContext.Current.CancellationToken);

        one.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task OneSubjectIsAskedAsABatchOfOne()
    {
        var id = Guid.NewGuid();
        var source = new FirstSource("DataSet") { Known = new Dictionary<Guid, string> { [id] = "Orders" } };

        var one = await new WorkspaceSubjectLabels([source], NullLogger<WorkspaceSubjectLabels>.Instance).Of("DataSet", id, TestContext.Current.CancellationToken);

        one.ShouldHaveSucceeded().ShouldNotBeNull("a read of one subject that succeeded answers its label");
        one.ShouldHaveSucceeded().Label.ShouldBe("Orders");
        source.Reads.ShouldBe(1);
    }

    private class FirstSource(string kind) : IWorkspaceSubjectLabelSource
    {
        public string Kind => kind;

        public Dictionary<Guid, string> Known { get; set; } = [];

        public bool Fails { get; set; }

        public int Reads { get; private set; }

        public int IdsRead { get; private set; }

        public Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
        {
            Reads++;
            IdsRead += subjectIds.Count;
            if (Fails)
                return Task.FromResult<Result<IReadOnlyDictionary<Guid, string>>>(
                    Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), NullLogger.Instance));

            return Task.FromResult<Result<IReadOnlyDictionary<Guid, string>>>(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
                subjectIds.Where(Known.ContainsKey).ToDictionary(id => id, id => Known[id])));
        }
    }

    private sealed class SecondSource(string kind) : FirstSource(kind);
}
