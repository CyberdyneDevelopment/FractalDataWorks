using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.ScheduleFails;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Content;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Rights;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The pipeline provider a host saves through, over the real store, with the real save gate, closure reader and change right (FDW-11040). Its neighbours are stated:
/// who owns a pipeline, whom a workspace lets manage it, the grants, and the schedules and webhooks that hold rights.
/// </summary>
internal sealed class PipelineRightsRig
{
    private readonly ServiceProvider _services;
    private PipelineServiceConfigurationProvider? _pipelines;

    private PipelineRightsRig(SqlServerConfigurationGateway gateway, Guid tenant)
    {
        Tenant = tenant;
        Accessor = new RigCaller();

        var placement = new Mock<IConfigurationPlacement>();
        placement.SetReturnsDefault(Task.FromResult(Result.Succeeded()));
        placement.Setup(p => p.JudgeDefaultPlace(It.IsAny<PlacementRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<bool>.Succeeded(MayAdd));

        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owners(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, Guid resource, Guid _, CancellationToken _) => Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(
                IsOwned ? [new WorkspaceResourceOwner(Guid.CreateVersion7(), resource, Workspace)] : []));
        var workspace = new Mock<IWorkspaceImplementationConfiguration>();
        workspace.SetupGet(w => w.Id).Returns(Workspace);
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([workspace.Object]));
        var access = new Mock<IWorkspaceAccessPolicy>();
        access.Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Manages ? Result.Succeeded() : Failure.From(new GenericMessage("not a manager of the workspace")));

        var grants = new Mock<IRunGrants>();
        grants.Setup(g => g.Read(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Result<RunGrant>.Succeeded(Grants[id]));
        grants.Setup(g => g.Revoke(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
            {
                Grants[id].IsRevoked = true;
                return Result.Succeeded();
            });
        var roles = new Mock<IRoleGrants>();
        roles.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded([]));

        var services = new ServiceCollection()
            .AddSingleton(Accessor)
            .AddSingleton(owners.Object).AddSingleton(workspaces.Object).AddSingleton(access.Object).AddSingleton(grants.Object).AddSingleton(roles.Object)
            .AddSingleton(Holders(RunRightsHolderKinds.Schedule)).AddSingleton(Holders(RunRightsHolderKinds.Webhook))
            .AddSingleton<IPipelineContentForm>(new PipelineContentForm())
            .AddSingleton<IPipelineConfigurationProvider>(_ => Pipelines)
            .AddSingleton<IPipelineClosures>(provider => Closures(new PipelineClosures(
                Pipelines, Mock.Of<ITransformationConfigurationProvider>(), provider.GetRequiredService<IPipelineContentForm>(), Mock.Of<IDataSetConfigurationProvider>())))
            .AddSingleton<ICitedConfigurations>(_ => new CitedConfigurations([Pipelines]))
            .AddSingleton<IEvaluationSubjectChangeRight>(provider => new PipelineEvaluationChangeRight(
                SeenPipelines(), new PipelineChangeRight(provider.GetRequiredService<IServiceScopeFactory>(), Accessor)))
            .AddSingleton<IEvaluationLinks>(provider => new EvaluationLinks(
                gateway, Mock.Of<IEvaluationConfigurationProvider>(), provider.GetRequiredService<ICitedConfigurations>(), ScopedDomainsFixture.StoreName, []));
        _services = services.BuildServiceProvider();

        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        ChangeRight = new PipelineChangeRight(scopes, Accessor);
        Removal = new RunRightsRemoval(_services, ChangeRight, Accessor);
        var saveGate = new RunContentSaveGate(scopes, Accessor, TimeProvider.System);
        Transformations = new TransformationConfigurationProvider(
            NullLogger<TransformationConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "transform", "Transformation",
            ScopedDomains.Writer(), ScopedDomains.Queries(), saveGate);
        Transformations.Register(FilterTransformationConfiguration.ImplementationName, new FilterTransformationConfigurationProvider(
            NullLogger<FilterTransformationConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "transform", "FilterTransformationConfiguration"));
        var pipelines = new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "pipe", "Pipeline", placement.Object,
            ScopedDomains.Writer(), ScopedDomains.Reader(), ScopedDomains.Queries(), [], ScopedDomains.Answering<IConfigurationAppLinks>(),
            ChangeRight, saveGate);
        pipelines.Register("Graph", new GraphPipelineConfigurationProvider(
            NullLogger<GraphPipelineConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "pipe", "GraphPipelineConfiguration"));
        _pipelines = pipelines;
        Evaluations = new EvaluationConfigurationProvider(
            NullLogger<EvaluationConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "workflow", "Evaluation",
            ScopedDomains.Writer(), ScopedDomains.Reader(), ScopedDomains.Queries(), scopes);
        Evaluations.Register("ScheduleFails", new EvaluationTypeConfigurationProvider<ScheduleFailsEvaluationConfiguration>(
            NullLogger<EvaluationTypeConfigurationProvider<ScheduleFailsEvaluationConfiguration>>.Instance, gateway, ScopedDomainsFixture.StoreName,
            "workflow", "ScheduleFailsEvaluationConfiguration"));
    }

    public Guid Tenant { get; }

    public Guid Workspace { get; } = Guid.CreateVersion7();

    public Guid Person { get; } = Guid.CreateVersion7();

    public IAuthenticationContextAccessor Accessor { get; }

    /// <summary>The provider under test, which the services registered before it was made read on first use.</summary>
    public PipelineServiceConfigurationProvider Pipelines
        => _pipelines ?? throw new InvalidOperationException("The rig's pipeline provider is read before the rig made it.");

    public PipelineChangeRight ChangeRight { get; }

    public EvaluationConfigurationProvider Evaluations { get; }

    public TransformationConfigurationProvider Transformations { get; }

    /// <summary>The transformations every pipeline of the rig applies, as the closure reader states them.</summary>
    public List<Guid> Applied { get; } = [];

    public RunRightsRemoval Removal { get; }

    public bool MayAdd { get; set; } = true;

    public bool Manages { get; set; } = true;

    public bool IsOwned { get; set; } = true;

    public bool HidesPipelines { get; set; }

    /// <summary>The kind of holder this host registers no reader of.</summary>
    public string? MissingHolders { get; set; }

    public bool HoldersFail { get; set; }

    public Dictionary<Guid, RunGrant> Grants { get; } = [];

    public List<RunRightsHolder> Held { get; } = [];

    /// <summary>The holders whose rights were taken off, which a real contributor also switches off.</summary>
    public List<Guid> RightsRemoved { get; } = [];

    public static async Task<PipelineRightsRig> Create(ScopedDomainsFixture fixture)
    {
        fixture.RequireDatabase();
        var tenant = Guid.CreateVersion7();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenIn(tenant)) { ActiveTenant = tenant };
        var rig = new PipelineRightsRig(gateway, tenant);
        rig.ActAs(rig.Person, [], []);
        return rig;
    }

    public void ActAs(Guid person, IReadOnlyList<string> roles, IReadOnlyList<string> permissions)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.UserId).Returns(person.ToString("D"));
        caller.SetupGet(c => c.Roles).Returns([.. roles]);
        caller.SetupGet(c => c.Permissions).Returns([.. permissions]);
        Accessor.Current = caller.Object;
    }

    public async Task<GraphPipelineConfiguration> Stored(string name, CancellationToken cancellationToken)
    {
        var read = await Pipelines.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken);
        read.HasSucceeded(out var found).ShouldBeTrue(read.CurrentMessage);
        return found.ShouldBeOfType<GraphPipelineConfiguration>();
    }

    /// <summary>A schedule of another person that runs the pipeline with that person's grant.</summary>
    public RunRightsHolder ScheduleWithGrant(Guid pipeline, Guid person, DateTimeOffset expiresAt)
    {
        var grant = new RunGrant { Id = Guid.CreateVersion7(), PersonId = person, ExpiresAt = expiresAt, Permissions = ["pipelines:execute"] };
        Grants[grant.Id] = grant;
        var holder = new RunRightsHolder(RunRightsHolderKinds.Schedule, Guid.CreateVersion7(), Tenant, "nightly", pipeline, grant.Id, []);
        Held.Add(holder);
        return holder;
    }

    /// <summary>A webhook that runs the pipeline with stored run roles.</summary>
    public RunRightsHolder WebhookWithRoles(Guid pipeline, Guid? tenant, params string[] roles)
    {
        var holder = new RunRightsHolder(RunRightsHolderKinds.Webhook, Guid.CreateVersion7(), tenant, "on-arrival", pipeline, null, roles);
        Held.Add(holder);
        return holder;
    }

    // The pipelines as the evaluation right reads them. The scratch database has no row policy, so what the caller does not see is stated here: the system still does.
    private IPipelineConfigurationProvider SeenPipelines()
    {
        var seen = new Mock<IPipelineConfigurationProvider>();
        seen.Setup(p => p.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns(async (int levels, ConfigurationReadOptions options, CancellationToken token) =>
                HidesPipelines && Accessor.Current is not SystemAuthenticationContext
                    ? Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([])
                    : await Pipelines.Get(levels, options, token));
        return seen.Object;
    }

    // The closure as it is read, with the transformations stated as applied.
    private IPipelineClosures Closures(PipelineClosures read)
    {
        var closures = new Mock<IPipelineClosures>();
        closures.Setup(c => c.Of(It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns(async (IPipelineImplementationConfiguration pipeline, CancellationToken token) =>
            {
                var closure = await read.Of(pipeline, token);
                return !closure.HasSucceeded(out var found) || found is null
                    ? closure
                    : Result<PipelineClosure>.Succeeded(new PipelineClosure(
                        [.. found.Content, .. Applied.Select(id => new RunContentEntry(RunContentKinds.Transformation, id, "applied", new string('a', 64)))], found.CalledNames));
            });
        return closures.Object;
    }

    private IRunRightsHolders Holders(string kind)
    {
        var holders = new Mock<IRunRightsHolders>();
        holders.SetupGet(h => h.Kind).Returns(() => string.Equals(MissingHolders, kind, StringComparison.Ordinal) ? "none" : kind);
        holders.Setup(h => h.Holders(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => HoldersFail
                ? Failure.From(new GenericMessage("the holder store refused the read"))
                : Result<IReadOnlyList<RunRightsHolder>>.Succeeded([.. Held.Where(holder => string.Equals(holder.Kind, kind, StringComparison.Ordinal))]));
        holders.Setup(h => h.RemoveRights(It.IsAny<RunRightsHolder>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RunRightsHolder holder, CancellationToken _) =>
            {
                RightsRemoved.Add(holder.Id);
                Held.Remove(holder);
                if (holder.RunGrantId is not null)
                    Held.Add(holder with { RunRoles = [] });
                return Result.Succeeded();
            });
        return holders.Object;
    }

    // The rig's caller is held by the rig. The product's accessor is an AsyncLocal, which loses a caller set in an async helper when that helper returns.
    private sealed class RigCaller : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }
}
