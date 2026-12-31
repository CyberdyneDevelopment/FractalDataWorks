using Fdw.Services.Identity;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Identity.Endpoints.Logging;
using Fdw.Services.Outbound;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints;

/// <summary>
/// Creates a managed identity backed by <typeparamref name="TConfig"/>.
/// </summary>
/// <typeparam name="TConfig">The typed body for the mechanism this endpoint creates.</typeparam>
/// <typeparam name="TRequest">The request carrying that mechanism's own fields.</typeparam>
/// <remarks>
/// One derived endpoint per mechanism, each on its own route, because the fields differ: client
/// credentials needs a client id and token endpoint, JWT federation needs an assertion source and
/// location. A single route taking a union of both would accept combinations that cannot work.
/// </remarks>
public abstract class CreateIdentityEndpointBase<TConfig, TRequest>
    : CrudCreateEndpointBase<TRequest, IdentityDetailResponse>
    where TConfig : class, IIdentityServiceImplementationConfiguration, IIdentityTokenAddress, ISecretReference
    where TRequest : CreateIdentityRequest, new()
{
    private const string IdentityServiceDomain = "IdentityService";

    /// <summary>Initializes a new instance of the <see cref="CreateIdentityEndpointBase{TConfig, TRequest}"/> class.</summary>
    protected CreateIdentityEndpointBase(ILogger<CreateIdentityEndpointBase<TConfig, TRequest>> logger) : base(logger)
    {
    }

    /// <summary>Gets the provider that reads and writes identity configuration.</summary>
    protected abstract IIdentityServiceConfigurationProvider Identities { get; }

    /// <inheritdoc />
    protected override string ResourceName => "identities";

    /// <inheritdoc />
    protected override string WritePolicy => "identities:write";

    /// <inheritdoc />
    protected override string GetResourceName(TRequest request) => request?.Name ?? string.Empty;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(TRequest request, CancellationToken ct)
    {
        // The name is asked among the tenants the caller reaches: a name another tenant holds is not 'already exists' (FDW-9266).
        var reach = await IdentityReach.Of(HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<bool>();

        var existing = await reachValue!.Find(request.Name, ct).ConfigureAwait(false);
        return !existing.HasSucceeded(out var existingValue) ? existing.PassUp<bool>() : Result<bool>.Succeeded(existingValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<IdentityDetailResponse>> Create(
        TRequest request,
        CancellationToken ct)
    {
        if (request.SecretManagerName is not { Length: > 0 })
        {
            return Failure.From(IdentityEndpointLog<CrudCreateEndpointBase<TRequest, IdentityDetailResponse>>.CreateRequestIncomplete(Logger, request.Name, nameof(request.SecretManagerName)));
        }

        if (request.SecretKeyName is not { Length: > 0 })
        {
            // NO FALLBACKS: without a key there is nothing to resolve the credential by, and an
            // identity that cannot acquire a token is a row that fails at first use rather than here.
            return Failure.From(IdentityEndpointLog<CrudCreateEndpointBase<TRequest, IdentityDetailResponse>>.CreateRequestIncomplete(Logger, request.Name, nameof(request.SecretKeyName)));
        }

        // Only a platform administrator states which secret an identity reads: whoever could would make the identity send any secret the
        // platform holds (FDW-9223). The administrator's id is recorded with the reference; a reference without one is not read.
        var stated = SecretReferenceRoute.Admit(
            request.Name, before: null, beforeStatedBy: null, new SecretReference(request.SecretManagerName, request.SecretKeyName),
            User, Resolve<ISystemRoleConfiguration>(), Logger);
        if (!stated.HasSucceeded(out var statedBy))
        {
            return stated.PassUp<IdentityDetailResponse>();
        }

        var identityId = Guid.CreateVersion7();
        var typedBody = CreateTypedBody(request, identityId);

        typedBody.Name = request.Name;
        typedBody.SecretReferenceStatedBy = statedBy;

        // The identity posts its credentials to the token address it states, so the address is one the platform administrator allows the host to call (FDW-9226).
        if (!Uri.TryCreate(typedBody.TokenEndpoint, UriKind.Absolute, out var tokenAddress))
        {
            return Failure.From(
                IdentityEndpointLog<CrudCreateEndpointBase<TRequest, IdentityDetailResponse>>.CreateRequestIncomplete(Logger, request.Name, nameof(IIdentityTokenAddress.TokenEndpoint)));
        }

        var reachable = await Resolve<IOutboundAddressPolicy>().Check(tokenAddress, ct).ConfigureAwait(false);
        if (!reachable.IsSuccess)
        {
            return reachable.PassUp<IdentityDetailResponse>();
        }

        // The implementation is what is written; the domain provider writes its row alongside and
        // hands the write to the provider registered under the named implementation.
        var saved = await Identities
            .Save(typedBody, IdentityServiceDomain, request.Implementation, request.Name, ct)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<IdentityDetailResponse>();
        }

        IdentityEndpointLog<CrudCreateEndpointBase<TRequest, IdentityDetailResponse>>.IdentityCreated(Logger, request.Name, request.Implementation);
        return Result<IdentityDetailResponse>.Succeeded(MapToDetail(typedBody));
    }

    /// <summary>Builds the mechanism's typed body from the request.</summary>
    /// <param name="request">The create request.</param>
    /// <param name="identityId">The id minted for the header, which the body joins on.</param>
    /// <returns>The typed body to persist beneath the header.</returns>
    protected abstract TConfig CreateTypedBody(TRequest request, Guid identityId);

    /// <summary>Maps the saved implementation to the response.</summary>
    /// <param name="typedBody">The implementation row that was written.</param>
    /// <returns>The detail returned to the caller.</returns>
    protected abstract IdentityDetailResponse MapToDetail(TConfig typedBody);
}
