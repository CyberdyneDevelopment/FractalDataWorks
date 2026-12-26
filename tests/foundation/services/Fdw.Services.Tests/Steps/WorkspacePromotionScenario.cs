using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// What one scenario of WorkspacePromotion.feature (FDW-8982) states, and the real <see cref="WorkspacePromotion"/> built over it: the workspaces and what they
/// own, what each item's mover reads, refuses or fails, what the access policy and the owner gate answer, and the unit store the unit's writes land in.
/// </summary>
/// <remarks>
/// Only what is outside the service is a double: the workspaces' reads, the access policy, the owner gate, the caller, the reader of the records, and the movers of
/// the kinds (the data movers are internal to <c>Fdw.Services.Data</c>). The service, its refusals, its owning-row claim, the registry of movers and the workspace
/// provider's own unit of work (<see cref="WorkspaceConfigurationProvider.UpdateAlongside"/>) are the real ones, so a commit, a rollback and a retire are the store's.
/// </remarks>
internal sealed class WorkspacePromotionScenario
{
    /// <summary>The configuration connection the workspace rows live on.</summary>
    public const string Store = "PlatformConfiguration";

    /// <summary>The schema the workspace rows live in.</summary>
    public const string Path = "workspace";

    private static readonly Guid TenantId = Guid.Parse("0193f200-0000-7000-8000-0000000000a1");
    private static readonly Guid OtherTenantId = Guid.Parse("0193f200-0000-7000-8000-0000000000a2");
    private static readonly Guid OrganizationId = Guid.Parse("0193f200-0000-7000-8000-0000000000b1");
    private static readonly Guid OtherOrganizationId = Guid.Parse("0193f200-0000-7000-8000-0000000000b2");

    private readonly Dictionary<string, IWorkspaceImplementationConfiguration> _workspaces = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, PromotionItemSpec> _specs = [];
    private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IGenericResult> _writeRefusals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IGenericResult> _readFailures = new(StringComparer.Ordinal);
    private readonly List<(Guid Workspace, string ResourceType, Guid ResourceId)> _held = [];
    private readonly List<(string ResourceType, Guid ResourceId)> _lost = [];
    private IGenericResult? _gateRefusal;
    private Guid _gateRefusedItem;
    private WorkspacePromotion? _service;

    /// <summary>Gets or sets a value indicating whether the host registers the movers of data paths and data containers (FDW-8983).</summary>
    public bool RegistersItemMovers { get; set; }

    /// <summary>Gets the caller, recorded as the one who promoted.</summary>
    public Guid CallerId { get; } = Guid.Parse("0193f200-0000-7000-8000-0000000000c1");

    /// <summary>Gets the unit's store once the service is built.</summary>
    public PromotionUnitStore? Unit { get; private set; }

    /// <summary>Gets the answer of the last promotion.</summary>
    public IGenericResult<IReadOnlyList<WorkspacePromotionRecord>>? Answer { get; private set; }

    /// <summary>Gets the name of the workspace the last promotion moved items out of.</summary>
    public string LastSource { get; private set; } = string.Empty;

    /// <summary>Gets the name of the workspace the last promotion moved items into.</summary>
    public string LastTarget { get; private set; } = string.Empty;

    /// <summary>Gets the promotions the unit's save of the target held, as the save saw them.</summary>
    public List<WorkspacePromotionConfiguration> SavedPromotions { get; } = [];

    /// <summary>Gets the id of the workspace the unit's save wrote, when it wrote one.</summary>
    public Guid? SavedWorkspace { get; private set; }

    /// <summary>Finds a workspace the scenario stated.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The workspace.</returns>
    public IWorkspaceImplementationConfiguration Workspace(string name) =>
        _workspaces.TryGetValue(name, out var found) ? found : throw new InvalidOperationException($"The scenario states no workspace named '{name}'.");

    /// <summary>States a workspace, Active, in the one tenant and organization: one that holds development work, or one that accepts promotions.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="holdsDevelopmentWork">Whether it holds development work; one that does not accepts promotions.</param>
    /// <returns>The workspace.</returns>
    public IWorkspaceImplementationConfiguration Add(string name, bool holdsDevelopmentWork)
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
            TenantId = TenantId,
            OrganizationId = OrganizationId,
        }.WithDataContents();
        return _workspaces[name] = workspace;
    }

    /// <summary>Makes a workspace belong to another tenant.</summary>
    /// <param name="name">Its name.</param>
    public void MoveToAnotherTenant(string name) => Workspace(name).TenantId = OtherTenantId;

    /// <summary>Makes a workspace belong to another organization.</summary>
    /// <param name="name">Its name.</param>
    public void MoveToAnotherOrganization(string name) => Workspace(name).OrganizationId = OtherOrganizationId;

    /// <summary>Makes a name stand for a workspace another name already stands for.</summary>
    /// <param name="name">The name that is added.</param>
    /// <param name="existing">The workspace it stands for.</param>
    public void Alias(string name, string existing) => _workspaces[name] = Workspace(existing);

    /// <summary>States an item of a kind, owned by nobody.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The item's label.</param>
    /// <returns>What the scenario states about it.</returns>
    public PromotionItemSpec Item(string kind, string name)
    {
        if (_ids.TryGetValue(Key(kind, name), out var known))
            return _specs[known];

        var spec = new PromotionItemSpec(name, WorkspaceItemTypes.ByName(kind), Guid.CreateVersion7());
        _ids[Key(kind, name)] = spec.Id;
        _specs[spec.Id] = spec;
        return spec;
    }

    /// <summary>Finds an item the scenario stated.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The item's label.</param>
    /// <returns>What the scenario states about it.</returns>
    public PromotionItemSpec Stated(string kind, string name) =>
        _ids.TryGetValue(Key(kind, name), out var known) ? _specs[known] : throw new InvalidOperationException($"The scenario states no {kind} '{name}'.");

    /// <summary>Finds the items the scenario stated under a label, of any kind.</summary>
    /// <param name="name">The item's label.</param>
    /// <returns>What the scenario states about each.</returns>
    public IEnumerable<PromotionItemSpec> Named(string name) => _specs.Values.Where(spec => string.Equals(spec.Name, name, StringComparison.Ordinal));

    /// <summary>States that a workspace owns an item: its <c>Owns</c> row, as the workspace was read and as the store holds it.</summary>
    /// <param name="workspace">The workspace's name.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The item's label.</param>
    /// <returns>What the scenario states about the item.</returns>
    public PromotionItemSpec Owns(string workspace, string kind, string name)
    {
        var spec = Item(kind, name);
        var owner = Workspace(workspace);
        owner.Resources.Add(new WorkspaceResourceConfiguration
        {
            Id = Guid.CreateVersion7(), Name = name, ResourceType = kind, ResourceId = spec.Id, Relationship = "Owns",
        });
        _held.Add((owner.Id, kind, spec.Id));
        return spec;
    }

    /// <summary>States that another caller's promotion took the item's owning row after this caller read the workspace.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The item's label.</param>
    public void TakenAfterTheRead(string kind, string name) => _lost.Add((kind, Stated(kind, name).Id));

    /// <summary>States that the caller may not write a workspace, with the refusal the access policy gives.</summary>
    /// <param name="workspace">The workspace's name.</param>
    /// <param name="refusal">The policy's refusal.</param>
    public void RefuseWrite(string workspace, IGenericResult refusal) => _writeRefusals[workspace] = refusal;

    /// <summary>States that the read of a workspace fails.</summary>
    /// <param name="workspace">The workspace's name.</param>
    /// <param name="failure">The failure the read answers.</param>
    public void FailRead(string workspace, IGenericResult failure) => _readFailures[workspace] = failure;

    /// <summary>States that the owner gate refuses the release of an item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="refusal">The gate's refusal.</param>
    public void RefuseRelease(PromotionItemSpec item, IGenericResult refusal)
    {
        _gateRefusedItem = item.Id;
        _gateRefusal = refusal;
    }

    /// <summary>Promotes the items from one workspace into another with the real service.</summary>
    /// <param name="source">The name of the workspace the items leave.</param>
    /// <param name="target">The name of the workspace they move into.</param>
    /// <param name="items">The items, by kind and id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the answer is kept.</returns>
    public async Task Promote(string source, string target, IReadOnlyList<PromotionItemRequest> items, CancellationToken cancellationToken)
    {
        LastSource = source;
        LastTarget = target;
        var service = Built(target);
        Answer = await service.Promote(source, new PromotionRequest(target, items), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists what a workspace received by promotion and handed on, with the real service.</summary>
    /// <param name="workspace">The workspace's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The listing the service answers.</returns>
    public async Task<PromotionListing> List(string workspace, CancellationToken cancellationToken)
    {
        var listed = await (_service ?? throw new InvalidOperationException("A listing follows a promotion.")).List(workspace, cancellationToken).ConfigureAwait(false);
        return listed.IsSuccess && listed.Value is { } listing ? listing : throw new InvalidOperationException($"The listing of '{workspace}' failed: {listed.CurrentMessage}");
    }

    // The service over everything the scenario stated, built once, when the caller first acts: the store needs the workspace the unit updates.
    private WorkspacePromotion Built(string targetName)
    {
        var target = Workspace(targetName);
        var unit = new PromotionUnitStore(target.Id, target.Name, target.TenantId!.Value);
        foreach (var (workspace, resourceType, resourceId) in _held)
            unit.Hold(workspace, resourceType, resourceId);

        foreach (var (resourceType, resourceId) in _lost)
            unit.Lose(resourceType, resourceId);

        Unit = unit;
        _service = new WorkspacePromotion(
            Workspaces(unit), Access(), Gate(), new WorkspaceResourceMovers(Movers(unit)), Caller(), Records(), new ServiceCollection().AddSingleton(new PromotionSettings(false)).BuildServiceProvider(),
            Store, Path);
        return _service;
    }

    // The provider the service reads the workspaces through, and whose unit of work it writes in: the read is the scenario's, the unit is the real provider's.
    private IWorkspaceConfigurationProvider Workspaces(PromotionUnitStore unit)
    {
        var real = RealProvider(unit);
        var provider = new Mock<IWorkspaceConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) => Task.FromResult(Read(name)));
        provider.Setup(p => p.UpdateAlongside(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration record, string domain, string implementation, string name,
                Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>> alongside, CancellationToken token) =>
                real.UpdateAlongside(record, domain, implementation, name, alongside, token));
        return provider.Object;
    }

    private IGenericResult<IWorkspaceImplementationConfiguration> Read(string name)
    {
        if (_readFailures.TryGetValue(name, out var failure))
            return failure.ToNewResult<IWorkspaceImplementationConfiguration>();

        return GenericResult<IWorkspaceImplementationConfiguration>.Success(_workspaces.TryGetValue(name, out var found) ? found : null!);
    }

    // The real workspace provider over the unit store, with the implementation provider stood in by one write into the unit: it keeps what the save was given.
    private WorkspaceConfigurationProvider RealProvider(PromotionUnitStore unit)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([WorkspaceStore()]);
        gateway.Setup(g => g.BeginTransaction(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(unit));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(Store)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var implementation = new Mock<IConfigurationWriteParticipant<IWorkspaceImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(WorkspaceConfiguration));
        implementation.Setup(p => p.Save(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope scope, CancellationToken token) =>
            {
                SavedWorkspace = record.Id;
                SavedPromotions.Clear();
                SavedPromotions.AddRange(record.Promotions);
                return scope.Write(
                    new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [record.Id], markDeleted: false),
                    new DataStoreTarget(Store, Path, PromotionUnitStore.WorkspaceContainer), token);
            });

        var provider = new WorkspaceConfigurationProvider(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<WorkspaceConfigurationProvider>.Instance, gateways.Object, Store, Path, "Workspace", writer.Object,
            Mock.Of<IDescriptionQueries>());
        provider.Register(WorkspaceConfigurationProvider.ImplementationName, implementation.Object);
        return provider;
    }

    private static IDataStore WorkspaceStore()
    {
        var domain = new Mock<IDataContainer>();
        domain.SetupGet(c => c.Name).Returns("Workspace");
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("Workspace")).Returns(GenericResult<IDataContainer>.Success(domain.Object));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path(Path)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        return store.Object;
    }

    // The caller may write each workspace unless the scenario states the policy's refusal; viewing is always allowed.
    private IWorkspaceAccessPolicy Access()
    {
        var policy = new Mock<IWorkspaceAccessPolicy>();
        policy.Setup(p => p.MayWrite(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration workspace, CancellationToken _) =>
                Task.FromResult(_writeRefusals.TryGetValue(workspace.Name, out var refusal) ? refusal : GenericResult.Success()));
        policy.Setup(p => p.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult(GenericResult.Success()));
        policy.Setup(p => p.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult(GenericResult.Success()));
        policy.Setup(p => p.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult(GenericResult.Success()));
        return policy.Object;
    }

    // The decision of who may release an owned item: the release is refused when the scenario says so for an item in it, and otherwise the change runs.
    private IWorkspaceOwnedItemGate Gate()
    {
        var gate = new Mock<IWorkspaceOwnedItemGate>();
        gate.Setup(g => g.Release(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<IReadOnlyList<WorkspaceResourceConfiguration>>(),
                It.IsAny<Func<CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration _, IReadOnlyList<WorkspaceResourceConfiguration> released,
                Func<CancellationToken, Task<IGenericResult>> change, CancellationToken token) =>
                _gateRefusal is { } refusal && released.Any(row => row.ResourceId == _gateRefusedItem) ? Task.FromResult(refusal) : change(token));
        return gate.Object;
    }

    private IAuthenticationContextAccessor Caller()
    {
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.UserId).Returns(CallerId.ToString("D"));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(context.Object);
        return accessor.Object;
    }

    // The records of the promotions a committed unit saved under a target, read back by the target or the source.
    private IWorkspacePromotionRecords Records()
    {
        var records = new Mock<IWorkspacePromotionRecords>();
        records.Setup(r => r.Into(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid workspace, CancellationToken _) => Task.FromResult(Committed(record => record.ToWorkspaceId == workspace)));
        records.Setup(r => r.From(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid workspace, CancellationToken _) => Task.FromResult(Committed(record => record.FromWorkspaceId == workspace)));
        return records.Object;
    }

    private IGenericResult<IReadOnlyList<WorkspacePromotionRecord>> Committed(Func<WorkspacePromotionRecord, bool> wanted)
    {
        if (Unit is not { Committed: true } || SavedWorkspace is not { } target)
            return GenericResult<IReadOnlyList<WorkspacePromotionRecord>>.Success([]);

        return GenericResult<IReadOnlyList<WorkspacePromotionRecord>>.Success(
            [.. SavedPromotions
                .Select(saved => new WorkspacePromotionRecord(
                    saved.Id, saved.Name, saved.FromWorkspaceId, target, saved.ResourceType, saved.ResourceId, saved.PromotedByUserId, saved.PromotedAt))
                .Where(wanted)]);
    }

    // A mover for the data set kind and one for the data store kind; the kinds that are promotable and have no mover here (the data container) are left without.
    private List<IWorkspaceResourceMover> Movers(PromotionUnitStore unit)
    {
        List<IWorkspaceResourceMover> movers =
        [
            new PromotionTestMover(WorkspaceItemTypes.ByName("DataSet"), _specs, unit),
            new PromotionTestMover(WorkspaceItemTypes.ByName("DataStore"), _specs, unit),
        ];
        if (RegistersItemMovers)
        {
            movers.Add(new PromotionTestMover(WorkspaceItemTypes.ByName("DataPath"), _specs, unit));
            movers.Add(new PromotionTestMover(WorkspaceItemTypes.ByName("DataContainer"), _specs, unit));
        }

        return movers;
    }

    private static string Key(string kind, string name) => $"{kind}:{name}";
}
