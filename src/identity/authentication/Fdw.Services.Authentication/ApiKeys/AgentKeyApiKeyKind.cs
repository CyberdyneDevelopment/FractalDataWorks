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
    public override async Task<IGenericResult<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        return keys.IsFailure
            ? keys.ToNewResult<bool>()
            : await keys.Value!.IsAgentKey(rawKey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (keys.IsFailure)
        {
            return keys.ToNewResult<ApiKeyValidation>();
        }

        var validated = await keys.Value!.ValidateKey(rawKey, cancellationToken).ConfigureAwait(false);
        if (validated.IsFailure || validated.Value is null)
        {
            return validated.ToNewResult<ApiKeyValidation>();
        }

        var key = validated.Value;
        var details = await ApiKeyKindServices.Details(services, Name, key.IsValid, key.StatesAuthorizationDetails, key.KeyId, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.ToNewResult<ApiKeyValidation>();
        }

        return GenericResult<ApiKeyValidation>.Success(new ApiKeyValidation
        {
            IsValid = key.IsValid,
            UserId = key.UserId,
            Description = key.Label,
            AuthorizationDetails = details.Value!,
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
    public override async Task<IGenericResult<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (keys.IsFailure)
        {
            return keys.ToNewResult<ApiKeyMinted>();
        }

        var created = await keys.Value!.CreateKey(mint.UserId, mint.UserName, mint.Label, mint.ExpiresAt, mint.StatesAuthorizationDetails, cancellationToken).ConfigureAwait(false);
        return created.IsFailure || created.Value is null
            ? created.ToNewResult<ApiKeyMinted>()
            : GenericResult<ApiKeyMinted>.Success(new ApiKeyMinted
            {
                KeyId = created.Value.KeyId, RawKey = created.Value.RawKey, Prefix = created.Value.Prefix, Label = created.Value.Label,
            });
    }

    /// <inheritdoc />
    public override async Task<IGenericResult<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        if (keys.IsFailure)
        {
            return keys.ToNewResult<IReadOnlyList<ApiKeyHeld>>();
        }

        var listed = await keys.Value!.ListKeys(userId, cancellationToken).ConfigureAwait(false);
        return listed.IsFailure || listed.Value is null
            ? listed.ToNewResult<IReadOnlyList<ApiKeyHeld>>()
            : GenericResult<IReadOnlyList<ApiKeyHeld>>.Success([.. listed.Value.Select(key => new ApiKeyHeld
            {
                KeyId = key.KeyId, Label = key.Label, Prefix = key.Prefix, CreatedAt = key.CreatedAt, ExpiresAt = key.ExpiresAt, LastUsedAt = key.LastUsedAt,
            })]);
    }

    /// <inheritdoc />
    public override async Task<IGenericResult> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default)
    {
        var keys = ApiKeyKindServices.Of<IAgentKeyService>(services, Name);
        return keys.IsFailure
            ? keys
            : await keys.Value!.DeleteKey(userId, keyId, cancellationToken).ConfigureAwait(false);
    }
}
