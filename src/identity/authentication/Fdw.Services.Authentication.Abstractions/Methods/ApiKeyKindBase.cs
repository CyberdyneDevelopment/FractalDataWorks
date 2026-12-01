using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>The base of an <see cref="ApiKeyKinds"/> option (FDW-8372): its name is the kind's, as the key routes and stored keys give it.</summary>
public abstract class ApiKeyKindBase : TypeOptionBase<ApiKeyKindBase>, IApiKeyKind
{
    /// <summary>Initializes a new instance of the <see cref="ApiKeyKindBase"/> class.</summary>
    /// <param name="name">The kind's name: user, agent.</param>
    protected ApiKeyKindBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract string Credential { get; }

    /// <inheritdoc />
    public abstract Task<IGenericResult<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IGenericResult<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration);

    /// <inheritdoc />
    public abstract Task<IGenericResult<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IGenericResult<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IGenericResult> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default);
}
