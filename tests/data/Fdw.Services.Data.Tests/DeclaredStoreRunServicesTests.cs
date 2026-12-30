using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// The services of a run over an operational store the host only declares (FDW-10434): each serves a person of the rows' tenant, and refuses a person of
/// another tenant before the store is reached. The store has no security policy, so the check in the service is the only one.
/// </summary>
public sealed class DeclaredStoreRunServicesTests
{
    private const string Operations = "OpsDb";
    private const string Host = "Reference.Etl";
    private static readonly Guid Tenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d19");
    private static readonly Guid OtherTenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d20");
    private static readonly Guid Person = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d18");
    private static readonly Guid Run = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d21");
    private static readonly PipelineRunClaimSettings Settings = new(60, 20, 5, 30000);

    private readonly List<string> _reached = [];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheOutputsOfARunAreItsTenantsOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var outputs = new PipelineRunOutputs(Gateways(caller), Runs(), Reach(caller));

        var written = await outputs.Record(Run, Tenant, null, [new PipelineOutputValue("total", "Int32", "42")], TestContext.Current.CancellationToken);
        var read = await outputs.Read(Run, Tenant, TestContext.Current.CancellationToken);

        Judge(own, [written, read.WithoutValue()], "PipelineRunOutput", "PipelineRunOutput");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheClaimOfAStepIsItsTenantsOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var claims = new PipelineStepClaims(Gateways(caller), Runs(), Reach(caller));

        var claimed = await claims.Claim(Tenant, Run, "Send", 0, Run, TestContext.Current.CancellationToken);
        var recorded = await claims.Record(Tenant, Guid.NewGuid(), "Done", TestContext.Current.CancellationToken);

        Judge(own, [claimed.WithoutValue(), recorded], "PipelineStepClaim", "PipelineStepClaim");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheStreamOfARunIsItsTenantsOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.TenantId).Returns(Tenant);
        item.SetupGet(i => i.Parameters).Returns(new Dictionary<string, object?>(StringComparer.Ordinal));
        var tracker = new Mock<IExecutionTracker>();
        tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        var settings = new Mock<IEffectiveSettingsProvider>();
        settings.Setup(s => s.Read<int>(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(100)));
        var stream = new RunStream(Gateways(caller), settings.Object, [], TimeProvider.System, tracker.Object, Runs(), Reach(caller));

        var written = await stream.Write(new FlowRunIdentity(Run, Tenant, []) { PersonId = Person }, RunStreamKinds.Text, "answer", "Hello", TestContext.Current.CancellationToken);
        var read = await stream.ReadAfter(Tenant, Person, Run, 0, null, TestContext.Current.CancellationToken);

        Judge(own, [written, read.WithoutValue()], "PipelineRunStream", "PipelineRunStream");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAnswerRequestIsAnnouncedInItsTenantOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var gateways = Gateways(caller);
        var requests = new AnswerRequests(
            gateways, caller, new Mock<IPipelineRuns>().Object, new PipelineStepClaims(gateways, Runs(), Reach(caller)), TimeProvider.System, Runs(), Reach(caller), new Mock<Fdw.Services.Pipelines.Abstractions.Content.IPipelineClosures>().Object);

        var announced = await requests.Announced(Tenant, Guid.NewGuid(), TestContext.Current.CancellationToken);

        Judge(own, [announced], "PipelineAnswerRequest");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AHoldOnAKeyIsItsTenantsOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var holds = new PipelineKeyHoldService(Gateways(caller).ByName(DataGatewayNames.HostServices), Operations, Settings, Reach(caller));

        var placed = await holds.Place(Tenant, "chat-9", Person, "waiting", TestContext.Current.CancellationToken);
        var released = await holds.Release(Tenant, "chat-9", TestContext.Current.CancellationToken);
        var listed = await holds.List(Tenant, 0, 10, TestContext.Current.CancellationToken);

        Judge(own, [placed.WithoutValue(), released.WithoutValue(), listed.WithoutValue()], "PlaceKeyHold", "ReleaseKeyHold", "PipelineKeyHold", "PipelineKeyHold");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheClaimOfARunIsItsTenantsOnly(bool own)
    {
        var caller = PersonOf(own ? Tenant : OtherTenant);
        var claims = Claims(caller);

        // A run with no key is claimed without a check or a call, so the request holds one.
        var claimed = await claims.Claim(
            new PipelineRunClaimRequest(Tenant, Run, Guid.NewGuid(), [new PipelineRunClaimKey(ClaimKeyTypes.ByName("WriteKey"), "NflDb/dbo/Teams", null)], Host, null),
            TestContext.Current.CancellationToken);
        var renewed = await claims.Renew([Run], Host, null, TestContext.Current.CancellationToken);
        var released = await claims.Release(Run, TestContext.Current.CancellationToken);

        Judge(own, [claimed.WithoutValue(), renewed.WithoutValue(), released.WithoutValue()], "ClaimPipelineRun", "RenewPipelineRunClaims", "ReleasePipelineRunClaims");
    }

    // The sweep of an ETL host's start: refused, the host does not start.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheSweepForLapsedClaimsIsTheSystemsOnly(bool system)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(system ? new SystemAuthenticationContext() : null);

        var swept = await Claims(accessor.Object).Renew([], Host, null, TestContext.Current.CancellationToken);

        Judge(system, [swept.WithoutValue()], "RenewPipelineRunClaims");
    }

    private void Judge(bool served, Result[] results, params string[] containers)
    {
        foreach (var result in results)
            result.IsSuccess.ShouldBe(served, result.CurrentMessage);

        _reached.ShouldBe(served ? containers : []);
    }

    private static IAuthenticationContextAccessor PersonOf(Guid tenant)
    {
        var person = new Mock<IAuthenticationContext>();
        person.SetupGet(c => c.IsAuthenticated).Returns(true);
        person.SetupGet(c => c.UserId).Returns(Person.ToString("D"));
        person.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        person.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(person.Object);
        return accessor.Object;
    }

    // The framework's own rule; a caller of one tenant reads no setting.
    private static RunTenantReach Reach(IAuthenticationContextAccessor caller) => new(
        new ExecutionTenantScopes(
            new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict).Object, caller, new Dictionary<string, object>(StringComparer.Ordinal), memberships: null),
        caller);

    private static IHostPipelineRuns Runs()
    {
        var runs = new Mock<IHostPipelineRuns>();
        runs.SetupGet(r => r.OperationalConnection).Returns(Operations);
        return runs.Object;
    }

    private PipelineRunClaimService Claims(IAuthenticationContextAccessor caller) =>
        new(Gateways(caller).ByName(DataGatewayNames.HostServices), Operations, Settings, Reach(caller));

    private IDataGatewayProvider Gateways(IAuthenticationContextAccessor caller)
    {
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(p => p.GetReference(Operations, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(Operations, Guid.NewGuid(), true)));
        string[] containers =
        [
            "PipelineRunOutput", "PipelineStepClaim", "PipelineRunStream", "PipelineAnswerRequest", "PipelineKeyHold", "PlaceKeyHold", "ReleaseKeyHold",
            "ClaimPipelineRun", "RenewPipelineRunClaims", "ReleasePipelineRunClaims",
        ];
        var configurationGateways = new Mock<IConfigurationGatewayProvider>();
        configurationGateways.Setup(g => g.Get(Operations)).Returns(Result<IConfigurationGateway>.Succeeded(DeclaredStoreDoubles.ConfigurationGateway(
            Operations, new DeclaredStoreDoubles.OneConnection(Connection()), caller,
            DeclaredStoreDoubles.Tree(Array.ConvertAll(containers, container => new DataStoreTarget(Operations, "etl", container))))));
        return DeclaredStoreDoubles.Provider(
            DeclaredStoreDoubles.DataGateway(etl: true, new Mock<IDataConnectionProvider>().Object, stores.Object, configurationGateways.Object, caller, Mock.Of<IPlatformConnectionProvider>(MockBehavior.Strict)));
    }

    private IDataConnection Connection()
    {
        var connection = new Mock<IDataConnection>();
        connection
            .Setup(c => c.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand _, IDataContainer container, CancellationToken _) => Reached(container, 1));
        connection
            .Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand _, IDataContainer container, CancellationToken _) => Reached<IEnumerable<Dictionary<string, object?>>>(container, Answer(container.Name)));
        NoRows<EtlPipelineRunOutputRecord>(connection);
        NoRows<EtlPipelineRunStreamRecord>(connection);
        NoRows<EtlPipelineKeyHoldRecord>(connection);
        return connection.Object;
    }

    private void NoRows<T>(Mock<IDataConnection> connection) =>
        connection
            .Setup(c => c.Execute<IEnumerable<T>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand _, IDataContainer container, CancellationToken _) => Reached<IEnumerable<T>>(container, []));

    private Result<T> Reached<T>(IDataContainer container, T value)
    {
        _reached.Add(container.Name);
        return Result<T>.Succeeded(value);
    }

    // What each procedure answers, and the count of a key's holds.
    private static Dictionary<string, object?>[] Answer(string container) => container switch
    {
        "PlaceKeyHold" => [Row(("Placed", true), ("HeldBy", Person), ("HeldAt", DateTimeOffset.UtcNow), ("Reason", "waiting"))],
        "ReleaseKeyHold" => [Row(("Released", true), ("HeldBy", Person))],
        "PipelineKeyHold" => [Row(("Total", 0))],
        "ClaimPipelineRun" => [Row(("ExecutionId", Run), ("State", "Claimed"), ("Ahead", 0))],
        _ => [],
    };

    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] values)
    {
        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (column, value) in values)
            row[column] = value;

        return row;
    }
}
