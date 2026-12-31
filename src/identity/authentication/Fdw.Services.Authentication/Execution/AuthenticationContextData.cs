using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Execution;

/// <summary>
/// The JSON-serializable shape of an <see cref="AuthenticationContext"/> — what gets encrypted into
/// <see cref="AuthenticationExecutionEntity.ContextData"/>.
/// </summary>
/// <remarks>
/// <see cref="AchievedMethods"/>/<see cref="AchievedAcr"/> mirror <c>AuthenticationContext</c>'s own
/// internal-init properties. Rebuilding them requires the internal object-initializer access
/// <c>Fdw.Services.Authentication</c> already has via <c>InternalsVisibleTo</c> on
/// <c>Fdw.Services.Authentication.Abstractions</c> — see <see cref="ToContext"/>. Everything else on
/// <c>AuthenticationContext</c> (<c>Subject</c>/<c>Principal</c>/<c>Decision</c>) is a plain public
/// record and serializes directly; only <c>Claim.Source</c> (an interface) needs the
/// <see cref="ClaimData"/> translation.
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed class AuthenticationContextData
{
    /// <summary>Gets or sets the proved subject, if any.</summary>
    public Subject? Subject { get; set; }

    /// <summary>Gets or sets the resolved local principal, if any.</summary>
    public Principal? Principal { get; set; }

    /// <summary>Gets or sets the claims gathered so far.</summary>
    public ClaimData[] Claims { get; set; } = [];

    /// <summary>Gets or sets the issuance decision, if any.</summary>
    public Decision? Decision { get; set; }

    /// <summary>Gets or sets the authentication methods proved so far — RFC 8176 values.</summary>
    public string[] AchievedMethods { get; set; } = [];

    /// <summary>Gets or sets the assurance level the achieved methods amount to.</summary>
    public string? AchievedAcr { get; set; }

    /// <summary>Gets or sets when the claims gathered so far stop being true.</summary>
    public DateTimeOffset? ClaimsValidUntil { get; set; }

    /// <summary>
    /// Gets or sets the moment from which the user's access in the context was read; null when none was, or when the execution was stored
    /// before the moment was recorded (FDW-8503).
    /// </summary>
    public DateTimeOffset? AccessReadAt { get; set; }

    /// <summary>Gets or sets the RFC 8707 resources the sign-in asked for (FDW-9648); none for an execution stored before it.</summary>
    public string[] RequestedResources { get; set; } = [];

    /// <summary>
    /// Gets or sets the RFC 9396 authorization details the sign-in asked for, each one detail's JSON object (FDW-9648); none for an execution
    /// stored before it.
    /// </summary>
    public string[] RequestedAuthorizationDetails { get; set; } = [];

    /// <summary>Builds the serializable shape of <paramref name="context"/>.</summary>
    /// <param name="context">The context to translate.</param>
    public static AuthenticationContextData FromContext(AuthenticationContext context)
        => new()
        {
            Subject = context.Subject,
            Principal = context.Principal,
            Claims = [.. context.Claims.Claims.Select(c => new ClaimData
            {
                Type = c.Type,
                Value = c.Value,
                Source = c.Source.Name,
                Issuer = c.Issuer,
            })],
            Decision = context.Decision,
            AchievedMethods = [.. context.AchievedMethods],
            AchievedAcr = context.AchievedAcr,
            ClaimsValidUntil = context.ClaimsValidUntil,
            AccessReadAt = context.AccessReadAt,
            RequestedResources = [.. context.Requested.Resources],
            RequestedAuthorizationDetails = [.. AuthorizationDetailClaims.Values(context.Requested.AuthorizationDetails)],
        };

    /// <summary>Rebuilds the real <see cref="AuthenticationContext"/> this data represents.</summary>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(91136, 91010)]
    [ReturnsResultCodeRange(21300, 21304)]
    public Result<AuthenticationContext> ToContext(ILogger<AuthenticationContextData>? logger = null)
    {
        var log = logger ?? NullLogger<AuthenticationContextData>.Instance;

        var claims = new Claim[Claims.Length];
        for (var i = 0; i < Claims.Length; i++)
        {
            var source = ClaimSources.ByName(Claims[i].Source);
            if (source == ClaimSources.NotFound)
                return Failure.From(ExecutionStoreLog<AuthenticationContextData>.UnknownClaimSource(log, Claims[i].Source));

            claims[i] = new Claim
            {
                Type = Claims[i].Type,
                Value = Claims[i].Value,
                Source = (IClaimSource)source,
                Issuer = Claims[i].Issuer,
            };
        }

        // Read as they were written when the sign-in began; a detail that no longer reads (its type was removed since) fails the resume rather
        // than resuming a sign-in that asks for less than it did.
        var requested = AuthorizationDetailClaims.Read(RequestedAuthorizationDetails, log);
        if (!requested.HasSucceeded(out var requestedDetails))
            return requested.PassUp<AuthenticationContext>();

        return Result<AuthenticationContext>.Succeeded(new AuthenticationContext
        {
            Subject = Subject,
            Principal = Principal,
            Claims = ClaimSet.Empty.Add(claims),
            Decision = Decision,
            AchievedMethods = [.. AchievedMethods],
            AchievedAcr = AchievedAcr,
            ClaimsValidUntil = ClaimsValidUntil,
            AccessReadAt = AccessReadAt,
            Requested = new AccessRequest { Resources = RequestedResources, AuthorizationDetails = requestedDetails! },
        });
    }
}
