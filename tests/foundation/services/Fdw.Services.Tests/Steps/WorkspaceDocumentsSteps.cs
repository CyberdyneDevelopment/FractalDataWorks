using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Results;
using Fdw.Services.Tests.Workspaces;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of WorkspaceDocuments.feature (FDW-8981): the workspace document service over an organization's two stores held in memory.</summary>
[Binding]
internal sealed class WorkspaceDocumentsSteps
{
    private readonly WorkspaceDocumentsRig _rig = new();
    private readonly Guid _workspaceId = Guid.CreateVersion7();
    private readonly Guid _otherWorkspaceId = Guid.CreateVersion7();
    private readonly Guid _defaultWorkspaceId = Guid.NewGuid();
    private readonly List<Guid> _knownDataSets = [];
    private Guid? _tenantId = WorkspaceDocumentsRig.TenantId;
    private long _maxBytes;
    private IGenericResult? _outcome;
    private Guid _lastDocument;
    private IWorkspaceImplementationConfiguration Workspace() => Workspace(_workspaceId, "Quakes");

    private IWorkspaceImplementationConfiguration Workspace(Guid id, string name) => Moq.Mock.Of<IWorkspaceImplementationConfiguration>(workspace =>
        workspace.Id == id && workspace.Name == name && workspace.OrganizationId == WorkspaceDocumentsRig.OrganizationId && workspace.TenantId == _tenantId);

    private IWorkspaceImplementationConfiguration Named(string name) => name switch
    {
        "Quakes" => Workspace(),
        "Tremors" => Workspace(_otherWorkspaceId, "Tremors"),
        "AFC" => Workspace(_defaultWorkspaceId, "AFC"),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "the scenarios have three workspaces: Quakes, Tremors and AFC"),
    };

    [Given("a workspace {string} in an organization with both document stores assigned and the document definitions in force")]
    public void GivenAWorkspace(string name)
    {
        name.ShouldBe("Quakes");
        _rig.Targets.Known.Add(("Workspace", _workspaceId));
    }

    [Given("a second workspace {string} in the same organization")]
    public void GivenASecondWorkspace(string name)
    {
        name.ShouldBe("Tremors");
        _rig.Targets.Known.Add(("Workspace", _otherWorkspaceId));
    }

    [Given("the default workspace {string} of the organization, whose id the database made")]
    public void GivenADefaultWorkspace(string name)
    {
        name.ShouldBe("AFC");
        _defaultWorkspaceId.Version.ShouldBe(4);
        _rig.Targets.Known.Add(("Workspace", _defaultWorkspaceId));
    }

    [Given("a data set the organization knows")]
    public void GivenADataSet()
    {
        _knownDataSets.Add(Guid.CreateVersion7());
        _rig.Targets.Known.Add(("DataSet", _knownDataSets[0]));
    }

    [Given("the largest file is {int} bytes")]
    public void GivenALimit(int bytes) => _maxBytes = bytes;

    [Given("no largest file is stated")]
    public void GivenNoLimit() => _maxBytes = 0;

    [Given("no level defines the document type")]
    public void GivenNoDocumentType() => _rig.DocumentTypes.Items = [];

    [Given("no level defines the workflow stage")]
    public void GivenNoStage() => _rig.Stages.Items = [];

    [Given("no level defines the link kind")]
    public void GivenNoLinkKind() => _rig.LinkKinds.Items = [];

    [Given("the organization has no document records store assigned")]
    public void GivenNoRecordsStore() => _rig.RecordsAssigned = false;

    [Given("the removed stage belongs to another document type")]
    public void GivenTheRemovedStageIsOfAnotherType() =>
        _rig.Stages.Items = [.. _rig.Stages.Items.Select(stage => string.Equals(stage.Code, "WorkspaceDocumentRemoved", StringComparison.Ordinal) ? new OtherTypeStage(stage) : stage)];

    [Given("the organization has no file store assigned")]
    public void GivenNoFileStore() => _rig.FilesAssigned = false;

    [Given("the workspace states no tenant")]
    public void GivenNoTenant() => _tenantId = null;

    [Given("another writer moves the organization's revision after it was read")]
    public void GivenAConflict() => _rig.Records.BeforeSave = () => _rig.State.Revision += 5;

    [Given("{string} was uploaded")]
    public async Task GivenWasUploaded(string title) => await Upload(title, "some bytes", null);

    [When("{string} is uploaded with the content {string}")]
    public async Task WhenUploaded(string title, string content) => _outcome = await Upload(title, content, null);

    [When("{string} is uploaded with a content of {int} bytes")]
    public async Task WhenUploadedWithLength(string title, int length) => _outcome = await Upload(title, new string('a', length), null);

    [When("{string} is uploaded to {string}")]
    public async Task WhenUploadedTo(string title, string workspace) => _outcome = await Upload(title, "some bytes", null, Named(workspace));

    [When("{string} is uploaded to {string} about that data set")]
    public async Task WhenUploadedToAbout(string title, string workspace) => _outcome = await Upload(title, "some bytes", _knownDataSets[0], Named(workspace));

    [When("{string} is uploaded about that data set")]
    public async Task WhenUploadedAbout(string title) => _outcome = await Upload(title, "about the data set", _knownDataSets[0]);

    [When("{string} is uploaded about a data set nobody knows")]
    public async Task WhenUploadedAboutUnknown(string title) => _outcome = await Upload(title, "ghost", Guid.CreateVersion7());

    [When("{string} is uploaded with no subject")]
    public async Task WhenUploadedWithNoSubject(string title) => _outcome = await Upload(title, "no subject", null);

    [When("it is deleted")]
    public async Task WhenDeleted() =>
        _outcome = await _rig.Service(_maxBytes).Delete(Workspace(), _lastDocument, TestContext.Current.CancellationToken);

    [When("a document that was never uploaded is deleted")]
    public async Task WhenANeverUploadedIsDeleted() =>
        _outcome = await _rig.Service(_maxBytes).Delete(Workspace(), Guid.CreateVersion7(), TestContext.Current.CancellationToken);

    [Then("the upload succeeds")]
    public void ThenUploadSucceeds() => _outcome.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_outcome.CurrentMessage);

    [Then("the upload is refused with the code {string}")]
    [Then("the delete is refused with the code {string}")]
    public void ThenRefused(string code)
    {
        var outcome = _outcome.ShouldNotBeNull();
        outcome.IsFailure.ShouldBeTrue("expected a refusal");
        outcome.Code.ShouldNotBeNull("the refusal states no code").Name.ShouldBe(code);
    }

    [Then("reading its content is refused with the code {string}")]
    public async Task ThenReadRefused(string code)
    {
        var read = await _rig.Service(_maxBytes).Content(Workspace(), _lastDocument, null, TestContext.Current.CancellationToken);
        read.IsFailure.ShouldBeTrue("expected a refusal");
        read.Code.ShouldNotBeNull("the refusal states no code").Name.ShouldBe(code);
    }

    [Then("the workspace lists the document {string} of {int} bytes")]
    public async Task ThenListed(string title, int length)
    {
        var item = (await List(null)).ShouldHaveSingleItem();
        item.Title.ShouldBe(title);
        item.Length.ShouldBe(length);
        item.WorkspaceName.ShouldBe("Quakes");
    }

    [Then("the documents of {string} are {string}")]
    public async Task ThenDocumentsOf(string workspace, string titles)
    {
        var listed = await _rig.Service(_maxBytes).List([Named(workspace)], null, TestContext.Current.CancellationToken);
        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        listed.Value.ShouldNotBeNull().Select(item => item.Title).ShouldBe(titles.Split(", "));
    }

    [Then("the listed content hash is the SHA-256 of {string}")]
    public async Task ThenHash(string content) =>
        (await List(null)).Single().ContentHash.ShouldBe("sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))));

    [Then("reading the document's content returns {string}")]
    public async Task ThenContent(string content)
    {
        var read = await _rig.Service(_maxBytes).Content(Workspace(), (await List(null)).Single().Id, null, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        using var opened = read.Value.ShouldNotBeNull();
        using var reader = new StreamReader(opened.Content, Encoding.UTF8);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).ShouldBe(content);
        opened.TotalLength.ShouldBe(Encoding.UTF8.GetByteCount(content));
    }

    [Then("the file is stored under the workspace's id and the document's id")]
    public async Task ThenPath() =>
        _rig.Files.Stored.Keys.ShouldHaveSingleItem().ShouldBe(string.Concat("workspaces/", _workspaceId.ToString("D"), "/", (await List(null)).Single().Id.ToString("D")));

    [Then("the record, the media row and the workspace link are written in that order, each at the revision the write before returned")]
    public void ThenOrder() =>
        _rig.Written.ShouldBe(["Save WorkspaceDocumentActive at 0", "Media at 1", "Link BelongsToWorkspace at 2"]);

    [Then("listing by that data set shows only {string}")]
    public async Task ThenListedBySubject(string title) =>
        (await List(new WorkspaceDocumentSubject("DataSet", _knownDataSets[0]))).ShouldHaveSingleItem().Title.ShouldBe(title);

    [Then("listing by another data set shows nothing")]
    public async Task ThenNothingByAnother() => (await List(new WorkspaceDocumentSubject("DataSet", Guid.CreateVersion7()))).ShouldBeEmpty();

    [Then("listing both workspaces reads {string}")]
    public async Task ThenBothListed(string titles) =>
        (await ListBoth(null)).Select(item => item.Title).ShouldBe(titles.Split(", "));

    [Then("listing both workspaces by that data set reads {string}")]
    public async Task ThenBothListedBySubject(string titles) =>
        (await ListBoth(new WorkspaceDocumentSubject("DataSet", _knownDataSets[0]))).Select(item => item.Title).ShouldBe(titles.Split(", "));

    [Then("a range with no start and no length over a file of {int} bytes is refused with the code {string}")]
    public static void ThenNeitherEnd(int total, string code)
    {
        var range = WorkspaceDocumentRanges.OpenEnded("Quakes", null, null, total, NullLogger.Instance);
        range.IsFailure.ShouldBeTrue("expected a refusal");
        range.Code.ShouldNotBeNull("the refusal states no code").Name.ShouldBe(code);
    }

    [Then("a range starting at {int} over a file of {int} bytes is refused with the code {string}")]
    public static void ThenStartPastEnd(int first, int total, string code)
    {
        var range = WorkspaceDocumentRanges.OpenEnded("Quakes", first, null, total, NullLogger.Instance);
        range.IsFailure.ShouldBeTrue("expected a refusal");
        range.Code.ShouldNotBeNull("the refusal states no code").Name.ShouldBe(code);
    }

    [Then("the last {int} bytes of a file of {int} bytes are read from offset {int} for {int} bytes")]
    public static void ThenLastBytes(int count, int total, int offset, int length)
    {
        var range = WorkspaceDocumentRanges.OpenEnded("Quakes", null, count, total, NullLogger.Instance);
        range.IsSuccess.ShouldBeTrue(range.CurrentMessage);
        var read = range.Value.ShouldNotBeNull();
        read.Offset.ShouldBe(offset);
        read.Length.ShouldBe(length);
    }

    [Then("the workspace's document count is {int}")]
    public async Task ThenCount(int count)
    {
        var counted = await _rig.Service(_maxBytes).Count(Workspace(), TestContext.Current.CancellationToken);
        counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        counted.Value.ShouldBe(count);
    }

    [Then("no file is stored and nothing is written")]
    public void ThenNothingStored()
    {
        _rig.Files.Stored.ShouldBeEmpty();
        _rig.Written.ShouldBeEmpty();
    }

    [Then("no document record is written")]
    public void ThenNothingWritten() => _rig.Written.ShouldBeEmpty();

    [Then("its file is removed from the store")]
    public void ThenRemoved()
    {
        _rig.Files.Stored.ShouldBeEmpty();
        _rig.Files.Deleted.ShouldHaveSingleItem();
    }

    [Then("its record is in the removed stage")]
    public void ThenRetired() => _rig.Records.Rows[_lastDocument].State.ShouldBe("WorkspaceDocumentRemoved");

    [Then("the workspace lists no documents")]
    public async Task ThenListsNone() => (await List(null)).ShouldBeEmpty();

    [Then("the record store was asked to save once")]
    public void ThenSavedOnce() => _rig.Records.Attempts.ShouldBe(1);

    [Then("the stored file was removed again")]
    public void ThenFileRemovedAgain()
    {
        _rig.Files.Stored.ShouldBeEmpty();
        _rig.Files.Deleted.ShouldHaveSingleItem();
    }

    private Task<IGenericResult> Upload(string title, string content, Guid? subjectId) => Upload(title, content, subjectId, Workspace());

    private async Task<IGenericResult> Upload(string title, string content, Guid? subjectId, IWorkspaceImplementationConfiguration workspace)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        using var stream = new MemoryStream(bytes);
        var subject = subjectId is { } id ? new WorkspaceDocumentSubject("DataSet", id) : null;
        var uploaded = await _rig.Service(_maxBytes).Upload(
            workspace, new WorkspaceDocumentUpload(title, "application/pdf", bytes.Length, stream, subject), TestContext.Current.CancellationToken);
        if (uploaded.IsSuccess)
            _lastDocument = uploaded.Value.ShouldNotBeNull().Id;

        return uploaded;
    }

    private async Task<IReadOnlyList<WorkspaceDocumentItem>> ListBoth(WorkspaceDocumentSubject? subject)
    {
        var listed = await _rig.Service(_maxBytes).List([Workspace(), Named("Tremors")], subject, TestContext.Current.CancellationToken);
        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        return listed.Value.ShouldNotBeNull();
    }

    private async Task<IReadOnlyList<WorkspaceDocumentItem>> List(WorkspaceDocumentSubject? subject)
    {
        var listed = await _rig.Service(_maxBytes).List([Workspace()], subject, TestContext.Current.CancellationToken);
        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        return listed.Value.ShouldNotBeNull();
    }

    private sealed record OtherTypeStage(IWorkflowStageDefinition Inner) : IWorkflowStageDefinition
    {
        public Guid Id => Inner.Id;

        public string Code => Inner.Code;

        public Guid? TenantId => Inner.TenantId;

        public Guid? OrganizationId => Inner.OrganizationId;

        public bool Locked => Inner.Locked;

        public string Name => Inner.Name;

        public string DocumentType => "SomethingElse";

        public int Order => Inner.Order;

        public string? Workflow => Inner.Workflow;

        public int? DaysAllowed => Inner.DaysAllowed;

        public IDefinitionPrincipal? ApprovedBy => Inner.ApprovedBy;

        public string? Marks => Inner.Marks;
    }
}
