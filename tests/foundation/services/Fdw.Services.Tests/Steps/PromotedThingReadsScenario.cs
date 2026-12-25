using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// What one scenario of PromotedThingReads.feature (FDW-8984) states, and the real readers built over it: the promotion reader, the discussion reader, the
/// open-question reader, the open-questions refusal and the readiness counts.
/// </summary>
/// <remarks>
/// Only what is outside those is a double: the workspaces' reads, the promotion record, the notes, the users, the access policy and the document service.
/// A thing is stated by a name, which stands for one kind and one Id for the whole scenario.
/// </remarks>
internal sealed class PromotedThingReadsScenario
{
    private readonly Dictionary<string, IWorkspaceImplementationConfiguration> _workspaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Kind, Guid Id)> _things = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _people = new(StringComparer.Ordinal);
    private readonly List<WorkspacePromotionRecord> _records = [];
    private readonly List<INoteImplementationConfiguration> _notes = [];
    private readonly Dictionary<Guid, int> _documents = [];
    private HashSet<string> _viewable = new(StringComparer.Ordinal);
    private string? _undecidable;
    private bool _mayReadDocuments = true;
    private DateTimeOffset _clock = DateTimeOffset.Parse("2026-12-02T09:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Gets or sets whether a promotion is refused while an item in it has an unanswered question.</summary>
    public bool RequiresQuestionsAnswered { get; set; } = true;

    /// <summary>Gets or sets the answer of the promoted-from read.</summary>
    public IGenericResult<WorkspacePromotedFrom?>? PromotedFrom { get; set; }

    /// <summary>Gets or sets the answer of the discussion read.</summary>
    public IGenericResult<IReadOnlyList<WorkspaceNoteAbout>>? Notes { get; set; }

    /// <summary>Gets or sets the answer of a read judged by its result alone: the half-stated subject.</summary>
    public IGenericResult? Refusal { get; set; }

    /// <summary>Gets the refusals of the last promotion judgement.</summary>
    public List<IGenericResult> Refusals { get; } = [];

    /// <summary>Gets the report of the last readiness read.</summary>
    public Fdw.Services.Workspaces.Endpoints.WorkspaceReadinessResponse Readiness { get; } = new();

    /// <summary>States a workspace: one that holds development work, or one that accepts promotions.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="holdsDevelopmentWork">Whether it holds development work.</param>
    public void AddWorkspace(string name, bool holdsDevelopmentWork)
    {
        var workspace = new WorkspaceConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            HoldsDevelopmentWork = holdsDevelopmentWork,
            AcceptsPromotions = !holdsDevelopmentWork,
            Domain = "Workspace",
            Implementation = WorkspaceConfigurationProvider.ImplementationName,
            Status = "Active",
        }.WithDataContents();
        _workspaces[name] = workspace;
    }

    /// <summary>Finds a workspace the scenario stated.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The workspace.</returns>
    public IWorkspaceImplementationConfiguration Workspace(string name) =>
        _workspaces.TryGetValue(name, out var found) ? found : throw new InvalidOperationException($"The scenario states no workspace named '{name}'.");

    /// <summary>States a thing of a kind, or finds the one the name already stands for.</summary>
    /// <param name="kind">The kind's name.</param>
    /// <param name="name">The thing's name.</param>
    /// <returns>Its kind and Id.</returns>
    public (string Kind, Guid Id) Thing(string kind, string name)
    {
        if (_things.TryGetValue(name, out var known))
            return known;

        return _things[name] = (kind, Guid.CreateVersion7());
    }

    /// <summary>Finds a thing the scenario stated.</summary>
    /// <param name="name">The thing's name.</param>
    /// <returns>Its kind and Id.</returns>
    public (string Kind, Guid Id) Thing(string name) =>
        _things.TryGetValue(name, out var found) ? found : throw new InvalidOperationException($"The scenario states no thing named '{name}'.");

    /// <summary>States a person, once, by name.</summary>
    /// <param name="name">The person's name.</param>
    /// <returns>Their user Id.</returns>
    public Guid Person(string name)
    {
        if (!_people.TryGetValue(name, out var id))
            _people[name] = id = Guid.CreateVersion7();

        return id;
    }

    /// <summary>Records that a thing was promoted.</summary>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="thing">The thing.</param>
    /// <param name="from">The workspace it left.</param>
    /// <param name="into">The workspace it entered.</param>
    /// <param name="by">Who promoted it.</param>
    /// <param name="on">The date.</param>
    public void Promote(string kind, string thing, string from, string into, string by, string on)
    {
        var (_, id) = Thing(kind, thing);
        _records.Add(new WorkspacePromotionRecord(
            Guid.CreateVersion7(), thing, Workspace(from).Id, Workspace(into).Id, kind, id, Person(by),
            DateTimeOffset.Parse(on, System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>States a note, question or reply raised in a workspace about a thing, written after every note stated before it.</summary>
    /// <param name="workspace">The workspace it was raised in.</param>
    /// <param name="noteKind">The note kind's name.</param>
    /// <param name="body">The text.</param>
    /// <param name="thing">The thing it is about.</param>
    /// <param name="answered">Whether it is marked answered.</param>
    public void Note(string workspace, string noteKind, string body, string thing, bool answered)
    {
        var (kind, id) = Thing(thing);
        _clock = _clock.AddMinutes(1);
        _notes.Add(new NoteImplementationConfiguration
        {
            Id = Guid.CreateVersion7(), WorkspaceId = Workspace(workspace).Id, SubjectType = kind, SubjectId = id, Body = body, NoteKind = noteKind,
            AuthorUserId = Person("Ada"), IsAnswered = answered, IsCurrent = true, IsDeleted = false, CreateDate = _clock,
        });
    }

    /// <summary>States how many documents a workspace holds.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="count">How many.</param>
    public void Documents(string workspace, int count) => _documents[Workspace(workspace).Id] = count;

    /// <summary>States which workspaces the reader may view and read, and none cannot be decided.</summary>
    /// <param name="names">The workspaces the reader may view; null for every workspace.</param>
    public void ReaderMayView(IEnumerable<string>? names) => _viewable = names is null ? [.. _workspaces.Keys] : [.. names];

    /// <summary>States that the reader may view every workspace but one.</summary>
    /// <param name="hidden">The workspace the reader may not view.</param>
    public void ReaderMayViewAllExcept(string hidden) => _viewable = [.. _workspaces.Keys.Where(name => !string.Equals(name, hidden, StringComparison.Ordinal))];

    /// <summary>States that whether the reader may view a workspace cannot be decided.</summary>
    /// <param name="name">The workspace.</param>
    public void ViewCannotBeDecided(string name) => _undecidable = name;

    /// <summary>States that the reader may view the workspace but not read its documents.</summary>
    public void ReaderMayNotReadDocuments() => _mayReadDocuments = false;

    /// <summary>Gets the Id of the note stating a body.</summary>
    /// <param name="body">The note's text.</param>
    /// <returns>The note's Id.</returns>
    public Guid NoteIdOf(string body) => _notes.First(note => string.Equals(note.Body, body, StringComparison.Ordinal)).Id;

    /// <summary>Builds the promotion reader over the doubles.</summary>
    /// <returns>The real reader.</returns>
    public PromotionSources Sources() =>
        new(Records(), WorkspaceReads(), Access(), Users(), NullLogger<PromotionSources>.Instance);

    /// <summary>Builds the discussion reader over the doubles.</summary>
    /// <returns>The real reader.</returns>
    public WorkspaceDiscussionReader Discussion() => new(NoteProvider(), Sources(), NullLogger<WorkspaceDiscussionReader>.Instance);

    /// <summary>Builds the services the refusal and the readiness counts ask for.</summary>
    /// <returns>A provider holding the real open-question reader and settings over the doubles.</returns>
    public ServiceProvider Services() => new ServiceCollection()
        .AddSingleton(new PromotionSettings(RequiresQuestionsAnswered))
        .AddSingleton<IWorkspaceOpenQuestions>(new WorkspaceOpenQuestions(NoteProvider(), NullLogger<WorkspaceOpenQuestions>.Instance))
        .AddSingleton(Access())
        .AddSingleton(DocumentService())
        .BuildServiceProvider();

    /// <summary>Gets the denial the access double gives for a workspace the reader may not view.</summary>
    /// <param name="name">The workspace.</param>
    /// <returns>The failure.</returns>
    private static IGenericResult Denied(string name) =>
        GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), NullLogger.Instance, ResultDetails.Create("name", name, "reason", "the scenario's reader may not"));

    private IWorkspacePromotionRecords Records()
    {
        var records = new Mock<IWorkspacePromotionRecords>(MockBehavior.Strict);
        records.Setup(r => r.Of(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string kind, Guid id, CancellationToken _) => Newest(_records.Where(r => r.ResourceType == kind && r.ResourceId == id)));
        records.Setup(r => r.Into(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid into, CancellationToken _) => Newest(_records.Where(r => r.ToWorkspaceId == into)));
        return records.Object;
    }

    private static IGenericResult<IReadOnlyList<WorkspacePromotionRecord>> Newest(IEnumerable<WorkspacePromotionRecord> found) =>
        GenericResult<IReadOnlyList<WorkspacePromotionRecord>>.Success([.. found.OrderByDescending(r => r.PromotedAt)]);

    private IWorkspaceConfigurationProvider WorkspaceReads()
    {
        var provider = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success(
                    [.. _workspaces.Values.Where(w => ids.Contains(w.Id))]));
        return provider.Object;
    }

    private IWorkspaceAccessPolicy Access()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration w, CancellationToken _) =>
                string.Equals(w.Name, _undecidable, StringComparison.Ordinal)
                    ? GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", w.Name))
                    : _viewable.Contains(w.Name) ? GenericResult.Success() : Denied(w.Name));
        access.Setup(a => a.MayReadItems(It.IsAny<IWorkspaceImplementationConfiguration>(), DocumentItemType.KindName, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration w, string _, CancellationToken _) =>
                _mayReadDocuments && _viewable.Contains(w.Name) ? GenericResult.Success() : Denied(w.Name));
        return access.Object;
    }

    private IUserConfigurationProvider Users()
    {
        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
            {
                var user = new Mock<IUserImplementationConfiguration>();
                user.SetupGet(x => x.Name).Returns(_people.First(p => p.Value == id).Key);
                return GenericResult<IUserImplementationConfiguration>.Success(user.Object);
            });
        return users.Object;
    }

    private INoteConfigurationProvider NoteProvider()
    {
        var notes = new Mock<INoteConfigurationProvider>(MockBehavior.Strict);
        notes.Setup(n => n.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<INoteImplementationConfiguration>>.Success([.. _notes]));
        return notes.Object;
    }

    private IWorkspaceDocuments DocumentService()
    {
        var documents = new Mock<IWorkspaceDocuments>(MockBehavior.Strict);
        documents.Setup(d => d.Count(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration w, CancellationToken _) =>
                GenericResult<int>.Success(_documents.TryGetValue(w.Id, out var count) ? count : 0));
        return documents.Object;
    }
}
