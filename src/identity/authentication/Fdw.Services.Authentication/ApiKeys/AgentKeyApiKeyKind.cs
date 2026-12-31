using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// An agent key (FDW-8372): the user's agent, held to the configured <c>RequiredAgentKeyPermission</c>. Beside its owner's claims it adds
/// <c>agent</c>, <c>agentLabel</c> and <c>agentKeyId</c>, which say who is driving and never replace <c>sub</c>: the agent acts for its owner,
/// so every permission check and row policy downstream keeps seeing the person. Its service is <see cref="IAgentKeyService"/>.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ApiKeyKinds), "agent")]
public sealed class AgentKeyApiKeyKind : ApiKeyKindBase
{
    /// <summary>Initializes a new instance of the <see cref="AgentKeyApiKeyKind"/> class.</summary>
    public AgentKeyApiKeyKind()
        : base("agent")
    {
    }

    /// <inheritdoc />
    public override string Credential => "agent key";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        return !keys.HasSucceeded(out var keysValue)
            ? keys.PassUp<bool>()
            : await keysValue!.IsAgentKey(rawKey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (!keys.HasSucceeded(out var keysValue))
        {
            return keys.PassUp<ApiKeyValidation>();
        }

        var validated = await keysValue!.ValidateKey(rawKey, cancellationToken).ConfigureAwait(false);
        if (!validated.HasSucceeded(out var validatedValue) || validatedValue is null)
        {
            return validated.PassUp<ApiKeyValidation>();
        }

        var key = validatedValue;
        var details = await ApiKeyKindServices.Details(services, Name, key.IsValid, key.StatesAuthorizationDetails, key.KeyId, cancellationToken).ConfigureAwait(false);
        if (!details.HasSucceeded(out var detailValues))
        {
            return details.PassUp<ApiKeyValidation>();
        }

        return Result<ApiKeyValidation>.Succeeded(new ApiKeyValidation
        {
            IsValid = key.IsValid,
            UserId = key.UserId,
            Description = key.Label,
            AuthorizationDetails = detailValues!,
            Claims =
            [
                new Claim(ClaimDefinitions.agent.Name, "true"),
                new Claim(ClaimDefinitions.agentLabel.Name, key.Label),
                new Claim(ClaimDefinitions.agentKeyId.Name, key.AgentKeyId.ToString(CultureInfo.InvariantCulture)),
            ],
        });
    }

    /// <inheritdoc />
    public override string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration) => configuration.RequiredAgentKeyPermission;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (!keys.HasSucceeded(out var keysValue))
        {
            return keys.PassUp<ApiKeyMinted>();
        }

        var created = await keysValue!.CreateKey(mint.UserId, mint.UserName, mint.Label, mint.ExpiresAt, mint.StatesAuthorizationDetails, cancellationToken).ConfigureAwait(false);
        return !created.HasSucceeded(out var createdValue) || createdValue is null
            ? created.PassUp<ApiKeyMinted>()
            : Result<ApiKeyMinted>.Succeeded(new ApiKeyMinted
            {
                KeyId = createdValue.KeyId, RawKey = createdValue.RawKey, Prefix = createdValue.Prefix, Label = createdValue.Label,
            });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (!keys.HasSucceeded(out var keysValue))
        {
            return keys.PassUp<IReadOnlyList<ApiKeyHeld>>();
        }

        var listed = await keysValue!.ListKeys(userId, cancellationToken).ConfigureAwait(false);
        return !listed.HasSucceeded(out var listedValue) || listedValue is null
            ? listed.PassUp<IReadOnlyList<ApiKeyHeld>>()
            : Result<IReadOnlyList<ApiKeyHeld>>.Succeeded([.. listedValue.Select(key => new ApiKeyHeld
            {
                KeyId = key.KeyId, Label = key.Label, Prefix = key.Prefix, CreatedAt = key.CreatedAt, ExpiresAt = key.ExpiresAt, LastUsedAt = key.LastUsedAt,
            })]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        return !keys.HasSucceeded(out var keysValue)
            ? keys.PassUp()
            : await keysValue!.DeleteKey(userId, keyId, cancellationToken).ConfigureAwait(false);
    }
}
