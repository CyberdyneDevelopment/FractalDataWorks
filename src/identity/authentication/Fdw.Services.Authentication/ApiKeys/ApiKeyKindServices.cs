using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// How an API key kind finds its own service among the request's services for one call (FDW-8372): the service, or a failure saying it
/// is not registered. The credential services are scoped, so a kind takes them from the request and keeps none.
/// </summary>
internal static class ApiKeyKindServices
{
    /// <summary>The kind's service, or the failure that it is not registered on this host.</summary>
    /// <typeparam name="TService">The service the kind needs.</typeparam>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind's name, for the message.</param>
    /// <returns>The service.</returns>
    public static IGenericResult<TService> Of<TService>(IServiceProvider services, string kind)
        where TService : class
        => services.GetService(typeof(TService)) is TService service
            ? GenericResult<TService>.Success(service)
            : GenericResult<TService>.Failure(AuthenticationValidationLog.CredentialServiceNotRegistered(Logger(services), typeof(TService).Name, $"{kind} API key"));

    /// <summary>
    /// The authorization details a key was created with (FDW-9649), which its validation carries so the handler can narrow them to the owner's
    /// grant (FDW-9648). A key that is not valid authenticates nothing, so nothing is read for it.
    /// </summary>
    /// <remarks>
    /// Why the key row's marker decides and not the details alone: no details asks for everything the owner is granted. A key created with
    /// details whose row is missing (its store failed after the mint, and the revoke failed too) would otherwise carry the owner's whole grant.
    /// So a key that states details and has none stored is refused, by structure, whatever became of the revoke.
    /// </remarks>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind's name, for the messages.</param>
    /// <param name="isValid">Whether the key is valid.</param>
    /// <param name="statesDetails">Whether the key's row says it was created with details.</param>
    /// <param name="keyId">The key's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The key's details, none for a key that states none; or the failure that refuses the key: its details could not be read, or it states
    /// details and none are stored.
    /// </returns>
    public static async Task<IGenericResult<IReadOnlyList<AuthorizationDetail>>> Details(
        IServiceProvider services, string kind, bool isValid, bool statesDetails, Guid keyId, CancellationToken cancellationToken = default)
    {
        if (!isValid)
            return GenericResult<IReadOnlyList<AuthorizationDetail>>.Success([]);

        var store = Of<IApiKeyAuthorizationDetailStore>(services, kind);
        if (store.IsFailure)
            return store.ToNewResult<IReadOnlyList<AuthorizationDetail>>();

        var details = await store.Value!.Read(keyId, cancellationToken).ConfigureAwait(false);
        return details.IsSuccess && statesDetails && details.Value!.Count == 0
            ? GenericResult<IReadOnlyList<AuthorizationDetail>>.Failure(ApiKeyAuthorizationDetailsLog.StatedDetailsMissing(Logger(services), kind, keyId))
            : details;
    }

    /// <summary>The logger the kinds' messages go to.</summary>
    /// <param name="services">The request's services.</param>
    /// <returns>The logger, or the null logger when the host registered no logger factory.</returns>
    public static ILogger Logger(IServiceProvider services)
        => (services.GetService(typeof(ILoggerFactory)) as ILoggerFactory)?.CreateLogger("Fdw.Services.Authentication.ApiKeys") ?? NullLogger.Instance;
}
