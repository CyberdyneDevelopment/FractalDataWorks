using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// Keeps the RFC 9396 authorization details of API keys in <c>auth.ApiKeyAuthorizationDetails</c> (AuthDb, FDW-9649), one row per key that was given
/// any, as the JSON array <see cref="AuthorizationDetailsJson"/> writes. It reaches the table only through the configuration gateway of the
/// connection the host declares as <see cref="AuthConnection"/>, as the revocation store does.
/// </summary>
/// <remarks>
/// Every read and write runs under <see cref="SystemAuthenticationContextScope"/>: the key tables and the AuthDb connection are platform rows, so no
/// caller's own context resolves them, and a key's details are read while its presenter is not yet a principal. A row is read back through
/// <see cref="AuthorizationDetailsJson.Read"/>, so a stored detail of a type the host no longer declares is refused, never read as reaching nothing
/// or everything.
/// </remarks>
public sealed class ApiKeyAuthorizationDetailStore : IApiKeyAuthorizationDetailStore
{
    private const string PathName = "auth";
    private const string ContainerName = "ApiKeyAuthorizationDetails";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly ILogger<ApiKeyAuthorizationDetailStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="ApiKeyAuthorizationDetailStore"/> class.</summary>
    /// <param name="gateways">Holds the gateway for the host-declared AuthDb connection, the only path to the table.</param>
    /// <param name="authContextAccessor">Lets each call run as the system principal.</param>
    /// <param name="logger">The logger.</param>
    public ApiKeyAuthorizationDetailStore(
        IConfigurationGatewayProvider gateways,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<ApiKeyAuthorizationDetailStore>? logger = null)
    {
        _gateways = gateways;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<ApiKeyAuthorizationDetailStore>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Store(Guid keyId, IReadOnlyList<AuthorizationDetail> details, CancellationToken cancellationToken = default)
    {
        // A key given no details has no row: that is what every key made before FDW-9649 is.
        if (details.Count == 0)
            return Result.Succeeded();

        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var call = Insert.Into<ApiKeyAuthorizationDetailsEntry>(ContainerName)
            .DataStore(AuthConnection.Name)
            .Path(PathName)
            .Value(new ApiKeyAuthorizationDetailsEntry { KeyId = keyId, AuthorizationDetails = AuthorizationDetailsJson.Write(details) });

        var result = await _gateways.Execute<int>(AuthConnection.Name, call, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out _))
            return result.Caused(ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.StoreFailed(_logger, keyId)).WithoutValue();

        ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.Stored(_logger, keyId, details.Count);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AuthorizationDetail>>> Read(Guid keyId, CancellationToken cancellationToken = default)
    {
        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);

        var call = Query.From<ApiKeyAuthorizationDetailsEntry>(AuthConnection.Name, PathName, ContainerName)
            .Where(r => r.KeyId).Equal(keyId)
            .Build();

        var rows = await _gateways.Execute<IEnumerable<ApiKeyAuthorizationDetailsEntry>>(AuthConnection.Name, call, cancellationToken)
            .ConfigureAwait(false);
        if (!rows.HasSucceeded(out var storedRows))
            return rows.Caused(ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.ReadFailed(_logger, keyId)).PassUp<IReadOnlyList<AuthorizationDetail>>();

        var stored = storedRows!.ToList();
        if (stored.Count == 0)
        {
            ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.DetailsRead(_logger, keyId, 0);
            return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded([]);
        }

        if (stored.Count > 1)
            return Failure.From(ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.MoreThanOneRow(_logger, keyId, stored.Count));

        // Why its own code and not the reader's: the reader's refusal says what a caller sent wrong (400); a stored row that no longer reads is
        // this host's fault (500). The reader's messages stay under it.
        var details = AuthorizationDetailsJson.Read(stored[0].AuthorizationDetails, _logger);
        if (details.IsCancelled)
            return details;

        if (!details.HasSucceeded(out var detailValues))
        {
            ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.StoredUnreadable(_logger, keyId);
            return details.Chain(AuthenticationResultCodes.ByName("AuthorizationDetailsUnreadable"), _logger).PassUp<IReadOnlyList<AuthorizationDetail>>();
        }

        ApiKeyAuthorizationDetailsLog<ApiKeyAuthorizationDetailStore>.DetailsRead(_logger, keyId, detailValues!.Count);
        return details;
    }
}
