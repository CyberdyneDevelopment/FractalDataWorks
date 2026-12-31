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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        return !tokens.HasSucceeded(out var tokenService)
            ? tokens.PassUp<bool>()
            : await tokenService!.IsPersonalAccessToken(rawKey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (!tokens.HasSucceeded(out var tokenService))
        {
            return tokens.PassUp<ApiKeyValidation>();
        }

        var validated = await tokenService!.ValidateToken(rawKey, cancellationToken).ConfigureAwait(false);
        if (!validated.HasSucceeded(out var validatedValue) || validatedValue is null)
        {
            return validated.PassUp<ApiKeyValidation>();
        }

        var token = validatedValue;
        var details = await ApiKeyKindServices.Details(services, Name, token.IsValid, token.StatesAuthorizationDetails, token.TokenId, cancellationToken).ConfigureAwait(false);
        return !details.HasSucceeded(out var detailValue)
            ? details.PassUp<ApiKeyValidation>()
            : Result<ApiKeyValidation>.Succeeded(new ApiKeyValidation
            {
                IsValid = token.IsValid, UserId = token.UserId, Description = Credential, Claims = [], AuthorizationDetails = detailValue!,
            });
    }

    /// <inheritdoc />
    public override string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration) => configuration.RequiredUserKeyPermission;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (!tokens.HasSucceeded(out var tokenService))
        {
            return tokens.PassUp<ApiKeyMinted>();
        }

        var created = await tokenService!.CreateToken(mint.UserId, mint.Label, mint.ExpiresAt, mint.StatesAuthorizationDetails, cancellationToken).ConfigureAwait(false);
        return !created.HasSucceeded(out var createdValue) || createdValue is null
            ? created.PassUp<ApiKeyMinted>()
            : Result<ApiKeyMinted>.Succeeded(new ApiKeyMinted
            {
                KeyId = createdValue.TokenId, RawKey = createdValue.RawToken, Prefix = createdValue.Prefix, Label = createdValue.Label,
            });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        if (!tokens.HasSucceeded(out var tokenService))
        {
            return tokens.PassUp<IReadOnlyList<ApiKeyHeld>>();
        }

        var listed = await tokenService!.ListTokens(userId, cancellationToken).ConfigureAwait(false);
        return !listed.HasSucceeded(out var listedValue) || listedValue is null
            ? listed.PassUp<IReadOnlyList<ApiKeyHeld>>()
            : Result<IReadOnlyList<ApiKeyHeld>>.Succeeded([.. listedValue.Select(token => new ApiKeyHeld
            {
                KeyId = token.TokenId, Label = token.Label, Prefix = token.Prefix, CreatedAt = token.CreatedAt, ExpiresAt = token.ExpiresAt, LastUsedAt = token.LastUsedAt,
            })]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default)
    {
        var tokens = ApiKeyKindServices.Of<IPersonalAccessTokenService>(services, Name);
        return !tokens.HasSucceeded(out var tokenService)
            ? tokens.PassUp()
            : await tokenService!.RevokeToken(userId, keyId, cancellationToken).ConfigureAwait(false);
    }
}
