using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.ServiceTypes;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Endpoints.Logging;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints;

/// <summary>
/// Asks a configured identity to prove itself against the real identity provider, and reports what
/// happened without returning the token.
/// </summary>
/// <remarks>
/// <para>
/// This is the endpoint an operator actually needs. A managed identity fails in ways that are
/// invisible until the call it was meant to authorize fails somewhere else — a rotated client secret,
/// a revoked service account, an assertion the provider stopped trusting, a scope quietly narrowed.
/// This turns all of that into one answer at the moment of asking.
/// </para>
/// <para>
/// <b>It never returns the token.</b> Issuer, audience, granted scopes and expiry are what diagnose a
/// failure; the token itself would let anyone who can call this endpoint impersonate the service, and
/// a diagnostic that hands out credentials is a worse problem than the one it diagnoses. The failure
/// reasons stay distinct for the same reason — "no such configuration", "provider rejected our
/// credential" and "provider unreachable" need different fixes.
/// </para>
/// <para>
/// It deliberately goes through the acquisition path rather than a bespoke probe, so what it verifies
/// is the same code an outbound call uses. A probe that tested something adjacent would pass while
/// the real path failed.
/// </para>
/// </remarks>
public abstract class VerifyIdentityEndpointBase : Endpoint<VerifyIdentityRequest, VerifyIdentityResponse>
{
    /// <summary>Gets the provider identities are resolved through.</summary>
    protected abstract IIdentityServiceProvider Identities { get; }

    /// <summary>Gets the route this endpoint is served at.</summary>
    protected virtual string Route => "/identities/{Name}/verify";

    /// <summary>Gets the authorization policy required to verify an identity.</summary>
    /// <remarks>
    /// Why the write policy and not the read one: verifying causes a real token to be minted at the
    /// provider, which is an action with a rate limit, an audit trail and a cost — not a read.
    /// </remarks>
    protected virtual string VerifyPolicy => "identities:write";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post(Route);
        Policies(VerifyPolicy);
        Summary(s =>
        {
            s.Summary = "Verify a managed identity can obtain a token";
            s.Description =
                "Asks the identity to authenticate against its configured provider and reports the "
                + "issuer, audience, granted scopes and expiry. Never returns the token itself. "
                + "When no token can be had it answers 200 with succeeded false and the failure text; "
                + "an identity that is not configured answers 404.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(VerifyIdentityRequest req, CancellationToken ct)
    {
        if (req.Name is not { Length: > 0 })
        {
            IdentityEndpointLog<VerifyIdentityEndpointBase>.VerifyRequestIncomplete(Logger.ForOwner<VerifyIdentityEndpointBase>(), nameof(req.Name));
            await Send.ResponseAsync(Failed(req, nameof(req.Name)), 400, ct).ConfigureAwait(false);
            return;
        }

        if (req.Audience is not { Length: > 0 })
        {
            // NO FALLBACKS: an audience is what bounds the token, so there is nothing sensible to
            // assume when one is not supplied.
            IdentityEndpointLog<VerifyIdentityEndpointBase>.VerifyRequestIncomplete(Logger.ForOwner<VerifyIdentityEndpointBase>(), nameof(req.Audience));
            await Send.ResponseAsync(Failed(req, nameof(req.Audience)), 400, ct).ConfigureAwait(false);
            return;
        }

        IdentityEndpointLog<VerifyIdentityEndpointBase>.VerifyingIdentity(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name, req.Audience);

        // The identity is looked for among the tenants the caller reaches (FDW-9266): one of another tenant answers as a name that is not here, and
        // its credential is not used. The service is then composed from the row found, so a name two tenants hold cannot pick the other's.
        var reach = await IdentityReach.Of(HttpContext.RequestServices, Logger.ForOwner<VerifyIdentityEndpointBase>(), ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(reach.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var held = await reachValue!.Find(req.Name, ct).ConfigureAwait(false);
        if (held.IsNone)
        {
            var absent = IdentityEndpointLog<VerifyIdentityEndpointBase>.IdentityNotInReach(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name);
            await Send.ResponseAsync(
                new VerifyIdentityResponse
                {
                    Succeeded = false,
                    Name = req.Name,
                    Audience = req.Audience,
                    Failure = absent.Message,
                },
                404, ct).ConfigureAwait(false);
            return;
        }

        var identity = held.HasSucceeded(out var heldValue) ? await Identities.Get(heldValue!.Id, ct).ConfigureAwait(false) : held.PassUp<IIdentityService>();
        if (!identity.HasSucceeded(out var identityValue) || identityValue is not { } service)
        {
            IdentityEndpointLog<VerifyIdentityEndpointBase>.IdentityVerificationFailed(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name, req.Audience, identity.CurrentMessage);
            await Send.ResponseAsync(
                new VerifyIdentityResponse
                {
                    Succeeded = false,
                    Name = req.Name,
                    Audience = req.Audience,
                    Failure = identity.CurrentMessage,
                },
                identity.IsNone ? StatusCodes.Status404NotFound : ResultHttpStatusMapper.Map(identity, HttpContext).StatusCode, ct).ConfigureAwait(false);
            return;
        }

        var acquired = await service
            .Acquire(new IdentityTokenRequest(req.Audience, SplitScopes(req.Scopes)), ct)
            .ConfigureAwait(false);

        if (!acquired.HasSucceeded(out var acquiredValue) || acquiredValue is not { } token)
        {
            // Why 200 and not a 5xx: this is a diagnostic, and "the provider refused" is its answer, not
            // a fault of this server. A 502 is also replaced by the gateway in front of the API with its own
            // body, so the failure text this endpoint exists to deliver would never reach the caller.
            if (!acquired.IsNone)
                acquired.LogAndEnd(reason => IdentityEndpointLog<VerifyIdentityEndpointBase>.IdentityVerificationFailed(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name, req.Audience, reason.Message));
            else
                IdentityEndpointLog<VerifyIdentityEndpointBase>.IdentityVerificationFailed(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name, req.Audience, acquired.CurrentMessage);
            await Send.OkAsync(Unverified(req, service.ServiceType, acquired.CurrentMessage), ct).ConfigureAwait(false);
            return;
        }

        IdentityEndpointLog<VerifyIdentityEndpointBase>.IdentityVerified(Logger.ForOwner<VerifyIdentityEndpointBase>(), req.Name, token.Issuer, token.Audience);

        // token.Value is deliberately not read here.
        await Send.OkAsync(
            new VerifyIdentityResponse
            {
                Succeeded = true,
                Name = req.Name,
                Mechanism = service.ServiceType,
                Issuer = token.Issuer,
                Audience = token.Audience,
                GrantedScopes = token.Scopes,
                ExpiresAt = token.ExpiresAt,
            },
            ct).ConfigureAwait(false);
    }

    private static VerifyIdentityResponse Failed(VerifyIdentityRequest req, string missing)
        => new()
        {
            Succeeded = false,
            Name = req.Name,
            Audience = req.Audience,
            Failure = $"Required value '{missing}' was not provided.",
        };

    private static VerifyIdentityResponse Unverified(VerifyIdentityRequest req, string mechanism, string? reason)
        => new()
        {
            Succeeded = false,
            Name = req.Name,
            Mechanism = mechanism,
            Audience = req.Audience,
            Failure = reason,
        };

    private static string[] SplitScopes(string? scopes)
        => scopes is { Length: > 0 }
            ? scopes.Split([' '], StringSplitOptions.RemoveEmptyEntries)
            : [];
}
