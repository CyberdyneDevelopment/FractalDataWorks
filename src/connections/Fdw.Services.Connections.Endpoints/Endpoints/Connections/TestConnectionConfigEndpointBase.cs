using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging;
using Fdw.Services.Connections.Results;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Tests a connection configuration without saving it: builds a connection of whatever type the request
/// names and asks it to connect. Used by the connection wizard to check connectivity before saving.
/// </summary>
/// <remarks>
/// Type-agnostic. The request's <c>ServiceType</c> picks the connection type, whose
/// <see cref="IConnectionType.EndpointBehavior"/> binds the body exactly as a create would; the
/// configuration's <c>Implementation</c> then selects the factory through <see cref="IAdministeredConnectionProvider"/>.
/// No connection type is named here, so a type added later can be tested with no change.
/// </remarks>
public abstract class TestConnectionConfigEndpointBase : Endpoint<CreateConnectionRequest, TestConnectionResponse>
{
    private readonly IAdministeredConnectionProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="TestConnectionConfigEndpointBase"/> class.</summary>
    /// <param name="logger">The endpoint's logger.</param>
    /// <param name="connectionProvider">Builds a connection from a configuration.</param>
    protected TestConnectionConfigEndpointBase(ILogger<TestConnectionConfigEndpointBase> logger, IAdministeredConnectionProvider connectionProvider)
    {
        EndpointLogger = logger;
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<TestConnectionConfigEndpointBase> EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/connections/test-config");
#if DEVELOP
        AllowAnonymous();
#else
        // Why write and not read: testing builds a live connection from caller-supplied settings and
        // probes a network endpoint with them -- the same privilege as creating a connection.
        Policies("connections:write");
#endif
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (summary, tags, etc.).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CreateConnectionRequest req, CancellationToken ct)
    {
        ConnectionEndpointLog<TestConnectionConfigEndpointBase>.TestingConnectionConfig(EndpointLogger, req.Name);

        var tested = await Test(req, ct).ConfigureAwait(false);
        var response = new TestConnectionResponse
        {
            Name = req.Name,
            Success = tested.IsSuccess,
            Message = tested.IsSuccess ? "Connection successful" : Reason(tested),
            Code = tested.IsSuccess ? null : ResultHttpStatusMapper.Map(tested, HttpContext).Response.Extensions["code"] as string,
        };

        if (response.Success)
            ConnectionEndpointLog<TestConnectionConfigEndpointBase>.ConnectionConfigTestSucceeded(EndpointLogger, req.Name);
        else
            ConnectionEndpointLog<TestConnectionConfigEndpointBase>.ConnectionConfigTestFailed(EndpointLogger, req.Name, response.Message);

        await Send.ResponseAsync(response, response.Success ? StatusCodes.Status200OK : ResultHttpStatusMapper.Map(tested, HttpContext).StatusCode, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Test(CreateConnectionRequest request, CancellationToken ct)
    {
        var connectionType = ConnectionTypes.ByName(request.ServiceType);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
            return Failure.From(ConnectionEndpointLog<TestConnectionConfigEndpointBase>.ConnectionTypeNotFound(EndpointLogger, request.ServiceType));

        // What the request leaves out takes the caller's tenant's setting, as a create does (FDW-3580).
        var body = await ConnectionCreateDefaults.Fill(
            ConnectionRequestBody.ForCreate(request), connectionType.EndpointBehavior, connectionType, Resolve<Lazy<IEffectiveSettingsProvider>>(),
            new ClaimsPrincipalAuthenticationContext(User).ActiveTenantId, request.Name, EndpointLogger, ct).ConfigureAwait(false);
        if (!body.HasSucceeded(out var bodyValue))
            return body.PassUp();

        var bound = connectionType.EndpointBehavior.Bind(bodyValue, EndpointLogger);
        if (!bound.HasSucceeded(out var boundValue))
            return bound.PassUp();

        // Why stamp these: nothing is saved, so no save stamps them, and Implementation is what selects
        // the factory that builds the connection.
        var configuration = boundValue!;
        configuration.Name = request.Name;
        configuration.Implementation = connectionType.Name;

        // Testing opens the connection, so a connection that acts as the host would sign in as the host to whatever
        // the body names. The same rule as saving one applies (FDW-1068).
        var admitted = HostIdentityGate.Admit(
            connectionType, configuration, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), EndpointLogger);
        if (!admitted.IsSuccess)
            return admitted;

        // Testing calls the address the body states from the host: only one the platform administrator allows (FDW-9221).
        var reachable = await OutboundAddressGate.Admit(connectionType, configuration, Resolve<IOutboundAddressPolicy>(), EndpointLogger, ct).ConfigureAwait(false);
        if (!reachable.IsSuccess)
            return reachable;

        // An unsaved connection has no stored credentials, and its body may not name one unless the caller is a platform
        // administrator: a caller who could name a secret could test-open a connection with any secret the platform holds
        // (FDW-1086, FDW-1327).
        if (request.Credentials is { Count: > 0 })
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialTestNotSupported"), EndpointLogger, ResultDetails.Create("name", request.Name));
        }

        var references = ConnectionCredentialStore.RefuseCallerReferences(
            connectionType, before: null, configuration, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), EndpointLogger);
        if (!references.IsSuccess)
            return references;

        // The body's own stamp is never trusted: an administrator who names an external reference tests it as stated by them; no one else may name one (FDW-9302).
        var stamped = ConnectionCredentialStore.Stamp(
            request.Name, connectionType, before: null, beforeStatedBy: null, configuration, statedByRequest: true,
            Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), SecretReferenceRoute.CallerId(User), EndpointLogger);
        if (!stamped.IsSuccess)
            return stamped;

        var built = await _connectionProvider.Get(configuration, ct).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue))
            return built.PassUp();

        using var connection = builtValue!;
        return await connection.TestConnection(ct).ConfigureAwait(false);
    }

    // The failure's own messages, most recent last: every failure here carries at least one.
    private static string Reason(Result result) =>
        string.Join("; ", result.Messages.Select(message => message.Message));
}
