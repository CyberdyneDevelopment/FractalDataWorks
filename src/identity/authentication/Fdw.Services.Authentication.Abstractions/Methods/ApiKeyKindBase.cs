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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default);
}
