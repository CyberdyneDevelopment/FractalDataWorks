using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Abstractions.Logging;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>
/// One data store and the routes that write it (FDW-5598). The routes and the ownership decision are the real ones. Every stand-in is strict, so a route that asks
/// anything the scenario does not state (a connection, a source's schema, an owner, a workspace) fails there and answers a fault instead of the answer expected.
/// </summary>
public sealed class GatedStoreWorld
{
    private const string StoreName = "Crm";
    private static readonly Guid StoreId = Guid.Parse("01955598-0000-7000-8000-000000000001");
    private static readonly Guid ContainerId = Guid.Parse("01955598-0000-7000-8000-000000000020");
    private static readonly Guid OwnerTenantId = Guid.Parse("01955598-0000-7000-8000-0000000000aa");
    private static readonly Guid CallerTenantId = Guid.Parse("01955598-0000-7000-8000-0000000000bb");

    private readonly Mock<IDataStoreConfigurationProvider> _stores = new(MockBehavior.Strict);
    private readonly Mock<IConnectionConfigurationProvider> _connections = new(MockBehavior.Strict);
    private readonly Mock<ISchemaInformationService> _schema = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceAccessPolicy> _access = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceResourceOwners> _owners = new(MockBehavior.Strict);

    /// <summary>Gets the refusal the tenant gate answers a caller whose tenant may not change the store.</summary>
    public IGenericResult Refusal { get; } = GenericResult.Failure(
        CrossTenantChangeLog.Refused(NullLogger.Instance, "CrossTenantDataStoreWrite", OwnerTenantId, CallerTenantId));

    /// <summary>Gets the failure the read of a store that cannot be read answers.</summary>
    public IGenericResult<IDataStoreImplementationConfiguration> ReadFailure { get; } = GenericResult<IDataStoreImplementationConfiguration>.Failure(
        DataServiceResultCodes.ByName("CallerRightsNotDecided"), NullLogger.Instance, ResultDetails.Create("items", StoreName, "read", "the data store"));

    /// <summary>Gets what the route a scenario asked for its answer answered; null until one was asked.</summary>
    public OwnedWorkspaceAnswer? Answered { get; private set; }

    /// <summary>States that the store is read and the caller's tenant may or may not change it.</summary>
    public void Holds(bool callerMayChange)
    {
        var read = GenericResult<IDataStoreImplementationConfiguration>.Success(Store());
        Reads(read);
        _stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(callerMayChange ? GenericResult.Success() : Refusal);
    }

    /// <summary>States that the store cannot be read.</summary>
    public void CannotReadIt() => Reads(ReadFailure);

    /// <summary>Asks a route to write the store, and keeps the status and the code it answers.</summary>
    public async Task Write(string change)
    {
        using var body = new MemoryStream();
        DefaultHttpContext? asked = null;
        Action<DefaultHttpContext> context = http =>
        {
            http.AddTestServices(services => services.AddLogging());
            http.Response.Body = body;
            asked = http;
        };
        var ct = TestContext.Current.CancellationToken;
        var missing = Guid.Parse("01955598-0000-7000-8000-0000000000ff");
        var routes = new Dictionary<string, Func<Task>>(StringComparer.Ordinal)
        {
            ["updates it"] = () => Factory.Create<UpdateRoute>(context, _stores.Object, _connections.Object)
                .HandleAsync(new UpdateDataStoreRequest { Name = StoreName, ConnectionName = "nowhere" }, ct),
            ["deletes it"] = () => Factory.Create<DeleteRoute>(context, _stores.Object)
                .HandleAsync(new DataStoreNameRequest { Name = StoreName }, ct),
            ["classifies items it does not have"] = () => Factory.Create<ClassifyRoute>(context, _stores.Object)
                .HandleAsync(new ClassifyDataStoreItemsRequest { Name = StoreName, ItemIds = [missing] }, ct),
            ["types fields it does not have"] = () => Factory.Create<DataTypesRoute>(context, _stores.Object)
                .HandleAsync(new SetDataStoreFieldDataTypesRequest { Name = StoreName, FieldIds = [missing], FrameworkDataType = "String" }, ct),
            ["sets the datum type of fields it lacks"] = () => Factory.Create<DatumTypesRoute>(context, _stores.Object)
                .HandleAsync(new SetDataStoreFieldDatumTypesRequest { Name = StoreName, FieldIds = [missing] }, ct),
            ["adds a container under a path it lacks"] = () => Factory.Create<AddRoute>(context, _stores.Object, _connections.Object)
                .HandleAsync(new AddDataStoreContainerRequest { Name = StoreName, PathName = "missing", ContainerName = "invoices" }, ct),
            ["sets the paging of its container"] = () => Factory.Create<SetPagingRoute>(context, _stores.Object, _connections.Object)
                .HandleAsync(new SetDataStoreContainerPagingRequest { Name = StoreName, ContainerId = ContainerId, PagingStyle = "LinkHeader" }, ct),
            ["clears the paging of its container"] = () => Factory.Create<ClearPagingRoute>(context, _stores.Object)
                .HandleAsync(new DataStoreContainerPagingRequest { Name = StoreName, ContainerId = ContainerId }, ct),
            ["discovers it without stating a choice"] = () => Factory.Create<DiscoverRoute>(context, _stores.Object, _schema.Object)
                .HandleAsync(new DiscoverDataStoreRequest { Name = StoreName }, ct),
            ["gives a path it lacks to a workspace"] = () => Factory.Create<OwnedWorkspaceRoutes.AssignRoute>(context, Ownership())
                .HandleAsync(new AssignDataStoreItemOwnerRequest { Name = StoreName, PathName = "missing", Workspace = "VendorTeam" }, ct),
            ["releases the owner of a path it lacks"] = () => Factory.Create<ReleaseRoute>(context, Ownership())
                .HandleAsync(new DataStoreItemOwnerRouteRequest { Name = StoreName, PathName = "missing" }, ct),
        };
        await routes[change]();

        using var sent = JsonDocument.Parse(body.ToArray());
        Answered = new OwnedWorkspaceAnswer(asked!.Response.StatusCode, sent.RootElement.GetProperty("code").GetString()!);
    }

    /// <summary>Gets what a host answers a failure with: the status and the code.</summary>
    public static OwnedWorkspaceAnswer HostAnswer(IGenericResult failure)
    {
        var (status, problem) = ResultHttpStatusMapper.Map(failure, new DefaultHttpContext());
        return new OwnedWorkspaceAnswer(status, problem.Extensions["code"]!.ToString()!);
    }

    /// <summary>Checks that the data store and its tenant gate are all that was asked.</summary>
    public void OnlyTheStoreAndItsGateWereAsked()
    {
        _stores.Invocations.Select(call => call.Method.Name).Distinct(StringComparer.Ordinal).ShouldBeSubsetOf(["Get", "PermitWrite"]);
        _connections.Invocations.ShouldBeEmpty();
        _schema.Invocations.ShouldBeEmpty();
        _workspaces.Invocations.ShouldBeEmpty();
        _access.Invocations.ShouldBeEmpty();
        _owners.Invocations.ShouldBeEmpty();
    }

    private void Reads(IGenericResult<IDataStoreImplementationConfiguration> read)
    {
        _stores.Setup(s => s.Get(StoreName, It.IsAny<CancellationToken>())).ReturnsAsync(read);
        _stores.Setup(s => s.Get(StoreName, ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(read);
    }

    private static DataStoreImplementationConfiguration Store() => new()
    {
        Id = StoreId,
        Name = StoreName,
        Domain = "DataStore",
        Implementation = "MsSql",
        ConnectionId = Guid.CreateVersion7(),
        Paths = [new DataPathConfiguration { Name = "dbo", Containers = [new DataContainerConfiguration { Id = ContainerId, Name = "orders" }] }],
    };

    private DataStoreItemOwnership Ownership() => new(
        _stores.Object, _workspaces.Object, _access.Object, _owners.Object, new Mock<IFrameworkAuthorizationService>(MockBehavior.Strict).Object,
        new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict).Object, new Mock<IOrganizationConfigurationProvider>(MockBehavior.Strict).Object,
        new Mock<IAdministrativeAudit>(MockBehavior.Strict).Object, new Mock<IInheritedSettings>(MockBehavior.Strict).Object);

    public sealed class UpdateRoute(IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : UpdateDataStoreEndpointBase<IDataStoreImplementationConfiguration>(
            NullLogger<UpdateDataStoreEndpointBase<IDataStoreImplementationConfiguration>>.Instance, stores, connections)
    {
        protected override IDataStoreImplementationConfiguration UpdateConfiguration(
            IDataStoreImplementationConfiguration existing, UpdateDataStoreRequest request, Guid? resolvedConnectionId) => existing;

        protected override DataStoreDetailResponse MapToDetail(IDataStoreImplementationConfiguration savedConfig, UpdateDataStoreRequest request) =>
            new() { Name = savedConfig.Name };
    }

    public sealed class DeleteRoute(IDataStoreConfigurationProvider stores)
        : DeleteDataStoreEndpointBase<IDataStoreImplementationConfiguration>(
            NullLogger<DeleteDataStoreEndpointBase<IDataStoreImplementationConfiguration>>.Instance, stores);

    public sealed class ClassifyRoute(IDataStoreConfigurationProvider stores)
        : ClassifyDataStoreItemsEndpointBase(NullLogger<ClassifyDataStoreItemsEndpointBase>.Instance, stores);

    public sealed class DataTypesRoute(IDataStoreConfigurationProvider stores)
        : SetDataStoreFieldDataTypesEndpointBase(NullLogger<SetDataStoreFieldDataTypesEndpointBase>.Instance, stores);

    public sealed class DatumTypesRoute(IDataStoreConfigurationProvider stores)
        : SetDataStoreFieldDatumTypesEndpointBase(NullLogger<SetDataStoreFieldDatumTypesEndpointBase>.Instance, stores);

    public sealed class AddRoute(IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : AddDataStoreContainerEndpointBase(NullLogger<AddDataStoreContainerEndpointBase>.Instance, stores, connections);

    public sealed class SetPagingRoute(IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : SetDataStoreContainerPagingEndpointBase(NullLogger<SetDataStoreContainerPagingEndpointBase>.Instance, stores, connections);

    public sealed class ClearPagingRoute(IDataStoreConfigurationProvider stores)
        : ClearDataStoreContainerPagingEndpointBase(NullLogger<ClearDataStoreContainerPagingEndpointBase>.Instance, stores);

    public sealed class DiscoverRoute(IDataStoreConfigurationProvider stores, ISchemaInformationService schema)
        : DiscoverDataStoreEndpointBase(stores, schema, NullLogger.Instance);

    public sealed class ReleaseRoute(IDataStoreItemOwnership ownership)
        : ReleaseDataStoreItemOwnerEndpointBase<DataStoreItemOwnerRouteRequest>(ownership)
    {
        protected override string Route => "/datastores/{Name}/paths/{PathName}/owner";

        protected override DataStoreItemAddress Address(DataStoreItemOwnerRouteRequest req) => new(req.Name, req.PathName, null);
    }
}
