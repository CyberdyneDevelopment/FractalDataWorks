using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// A personal access token (FDW-8372): the user acting as themselves, held to the configured <c>RequiredUserKeyPermission</c>, adding no
/// claims of its own. Its service is <see cref="IPersonalAccessTokenService"/>.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ApiKeyKinds), "user")]
public sealed class PersonalAccessTokenApiKeyKind : ApiKeyKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PersonalAccessTokenApiKeyKind"/> class.</summary>
    public PersonalAccessTokenApiKeyKind()
        : base("user")
    {
    }

    /// <inheritdoc />
    public override string Credential => "personal access token";

    /// <inheritdoc />
    public override async Task<IGenericResult<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        return tokens.IsFailure
            ? tokens.ToNewResult<bool>()
            : await tokens.Value!.IsPersonalAccessToken(rawKey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (tokens.IsFailure)
        {
            return tokens.ToNewResult<ApiKeyValidation>();
        }

        var validated = await tokens.Value!.ValidateToken(rawKey, cancellationToken).ConfigureAwait(false);
        if (validated.IsFailure || validated.Value is null)
        {
            return validated.ToNewResult<ApiKeyValidation>();
        }

        var token = validated.Value;
        var details = await ApiKeyKindServices.Details(services, Name, token.IsValid, token.StatesAuthorizationDetails, token.TokenId, cancellationToken).ConfigureAwait(false);
        return details.IsFailure
            ? details.ToNewResult<ApiKeyValidation>()
            : GenericResult<ApiKeyValidation>.Success(new ApiKeyValidation
            {
                IsValid = token.IsValid, UserId = token.UserId, Description = Credential, Claims = [], AuthorizationDetails = details.Value!,
            });
    }

    /// <inheritdoc />
    public override string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration) => configuration.RequiredUserKeyPermission;

    /// <inheritdoc />
    public override async Task<IGenericResult<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (tokens.IsFailure)
        {
            return tokens.ToNewResult<ApiKeyMinted>();
        }

        var created = await tokens.Value!.CreateToken(mint.UserId, mint.Label, mint.ExpiresAt, mint.StatesAuthorizationDetails, cancellationToken).ConfigureAwait(false);
        return created.IsFailure || created.Value is null
            ? created.ToNewResult<ApiKeyMinted>()
            : GenericResult<ApiKeyMinted>.Success(new ApiKeyMinted
            {
                KeyId = created.Value.TokenId, RawKey = created.Value.RawToken, Prefix = created.Value.Prefix, Label = created.Value.Label,
            });
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (tokens.IsFailure)
        {
            return tokens.ToNewResult<IReadOnlyList<ApiKeyHeld>>();
        }

        var listed = await tokens.Value!.ListTokens(userId, cancellationToken).ConfigureAwait(false);
        return listed.IsFailure || listed.Value is null
            ? listed.ToNewResult<IReadOnlyList<ApiKeyHeld>>()
            : GenericResult<IReadOnlyList<ApiKeyHeld>>.Success([.. listed.Value.Select(token => new ApiKeyHeld
            {
                KeyId = token.TokenId, Label = token.Label, Prefix = token.Prefix, CreatedAt = token.CreatedAt, ExpiresAt = token.ExpiresAt, LastUsedAt = token.LastUsedAt,
            })]);
    }

    /// <inheritdoc />
    public override async Task<IGenericResult> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        return tokens.IsFailure
            ? tokens
            : await tokens.Value!.RevokeToken(userId, keyId, cancellationToken).ConfigureAwait(false);
    }
}
