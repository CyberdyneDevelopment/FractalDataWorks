using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Authorization;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// The endpoint step that holds a call to the targets its request declares (FDW-9650), run after the permission check (see
/// <see cref="AuthorizationTargetEndpointCheck"/> in <see cref="EndpointCheckTypes"/>). When the request declares targets with <see cref="AuthorizationTargetAttribute"/>, each one (each element of a
/// collection) must be reached by a detail of the declared type in the token's RFC 9396 <c>authorization_details</c>, or the call is answered 403
/// before its handler runs, with a message that states the target and the type.
/// </summary>
/// <remarks>
/// How a request's credential is judged is stated by its kind in <see cref="CredentialKinds"/> (FDW-9787): a kind whose details are required (an API
/// key) is refused when its token carries none; a kind whose details are optional (a person's session or bearer token) is judged by the permission check
/// alone when it carries none, and by its details when it carries some; a credential of no known kind is refused. RFC 9396 asks nothing of a resource
/// server for a token without details, so this is FDW's own rule.
/// Refused, never let through: a credential of no known kind, a token of a kind that requires <c>authorization_details</c> and carries none, details that cannot be read, and a declared target the request leaves
/// empty unless it is declared <see cref="AuthorizationTargetAttribute.Optional"/>. A request that declares nothing, a request whose every declared target is optional and empty, a call already answered (by the permission check), and a call to a route that admits anonymous calls for the verb served (read from the endpoint metadata FastEndpoints writes for that verb, FDW-9803), are not checked here.
/// A call let through keeps each target it reached, with what its kind resolved and the details that reached it, for the handler to read through <see cref="ReachedTargets"/> (FDW-9790).
/// </remarks>
public sealed class AuthorizationTargetPreProcessor : IGlobalPreProcessor
{
    // The claim's wire name, read from its ClaimDefinitions option rather than written again here.
    private static readonly string ClaimName = new AuthorizationDetailsClaim().Name;

    // The member a detail states its actions in, read from its AuthorizationDetailMembers option likewise (FDW-9788).
    private static readonly string ActionsMember = new ActionsAuthorizationDetailMember().Name;

    /// <inheritdoc />
    public async Task PreProcessAsync(IPreProcessorContext context, CancellationToken ct)
    {
        var http = context.HttpContext;
        if (http.ResponseStarted() || context.Request is null)
        {
            return;
        }

        // An optional target the request leaves empty is skipped (FDW-9716); a request left with no target to check declares nothing that needs checking.
        var targets = AuthorizationTargets.Read(context.Request).Where(target => !(target.Optional && string.IsNullOrWhiteSpace(target.Value))).ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var logger = http.RequestServices.GetService<ILogger<AuthorizationTargetPreProcessor>>() ?? NullLogger<AuthorizationTargetPreProcessor>.Instance;
        var route = $"{http.Request.Method} {http.Request.Path}";
        var declared = string.Join(", ", targets.Select(target => target.Kind is null ? $"{target.Type} '{target.Value}'" : $"{target.Type} '{target.Value}' (kind {target.Kind})"));

        // A route that admits anonymous calls for the verb served lets anybody in, a caller with no credential included, so it has no caller to hold
        // to its targets: the check does not run, whatever credential the call carries and whatever the build configuration (FDW-9803). Read from the
        // routed endpoint's metadata, the mark the authorization middleware let the call in by, never from a list of routes.
        if (AnonymousRoutes.Admits(http))
        {
            AuthorizationTargetLog<AuthorizationTargetPreProcessor>.AnonymousRoute(logger, route, declared);
            return;
        }

        AuthorizationTargetLog<AuthorizationTargetPreProcessor>.Checking(logger, route, declared);
        var reached = new List<ReachedTarget>();
        if (await Refusal(http, logger, route, targets, reached, ct) is not { } refusal)
        {
            // Kept for the handler (FDW-9790), only when details were consulted: a person judged by the permission check alone keeps nothing.
            if (reached.Count > 0)
            {
                ReachedTargets.Keep(http, reached);
            }

            AuthorizationTargetLog<AuthorizationTargetPreProcessor>.Reached(logger, route, targets.Count);
            return;
        }

        // Through FastEndpoints' sender: that marks the response as sent, and a pre-processor's sent response stops the handler from running.
        var (statusCode, problem) = ResultHttpStatusMapper.Map(refusal, http);
        await http.Response.SendResultAsync(TypedResults.Json(problem, statusCode: statusCode));
    }

    // The refusal of the call, or null when a detail of its type reaches every target. Each target reached is added to `reached`, in declaration order.
    private static async Task<Result?> Refusal(
        HttpContext http, ILogger<AuthorizationTargetPreProcessor> logger, string route, List<(string Type, string Property, string Value, string? Kind, bool Optional)> targets,
        List<ReachedTarget> reached, CancellationToken ct)
    {
        var reference = http.TraceIdentifier;
        foreach (var target in targets)
        {
            if (string.IsNullOrWhiteSpace(target.Value))
            {
                return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.TargetEmpty(logger, route, target.Type, target.Property, reference));
            }
        }

        // How the credential's requests are judged is stated by its kind (FDW-9787): a kind FDW does not know is refused, never assumed to be one that is.
        var kind = CredentialKinds.Of(http.User);
        if (ReferenceEquals(kind, CredentialKinds.NotFound))
        {
            return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.CredentialKindUnknown(
                logger, route, string.Join(", ", http.User.Identities.Select(identity => identity.AuthenticationType ?? string.Empty)), reference));
        }

        var claims = http.User.FindAll(ClaimName).Select(claim => claim.Value).ToList();
        if (claims.Count == 0)
        {
            // A kind whose details are optional is judged by the permission check alone, which ran before this one (FDW-9787).
            if (!kind.DetailsRequired)
            {
                return null;
            }

            return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.NoDetails(logger, route, targets[0].Type, targets[0].Value, reference));
        }

        var details = Details(claims, logger);
        if (details.IsCancelled)
        {
            return details.WithoutValue();
        }

        if (!details.HasSucceeded(out var detailValues) || detailValues is null)
        {
            return details.Caused(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.DetailsUnreadable(logger, route, details.CurrentMessage ?? string.Empty, reference)).PassUp();
        }

        var permissions = RoutePermissions.Of(http);

        foreach (var target in targets)
        {
            var refused = await TargetRefusal(http, logger, route, target, detailValues, permissions, reached, reference, ct);
            if (refused is not null)
            {
                return refused;
            }
        }

        return null;
    }

    // The refusal of one target, or null when the credential's details reach every value its kind resolves it to; a reached target is added
    // to `reached`.
    private static async Task<Result?> TargetRefusal(
        HttpContext http, ILogger<AuthorizationTargetPreProcessor> logger, string route, (string Type, string Property, string Value, string? Kind, bool Optional) target,
        IReadOnlyList<AuthorizationDetail> details, IReadOnlyList<string> permissions, List<ReachedTarget> reached, string reference,
        CancellationToken ct)
    {
        var resolved = await Resolve(http, logger, route, target, reference, ct);
        if (!resolved.HasSucceeded(out var resolvedValues) || resolvedValues is null)
        {
            return resolved.IsNone ? Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.KindResolvedNothing(logger, route, target.Kind ?? string.Empty, target.Type, target.Value, reference)) : resolved.PassUp();
        }

        var reachedBy = new List<AuthorizationDetail>();
        foreach (var value in resolvedValues)
        {
            var reaching = Reaching(details, target.Type, value);
            if (reaching.Count == 0)
            {
                return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.NotReached(logger, route, target.Type, value, reference));
            }

            // A detail that reaches the target grants only the actions it states (FDW-9788).
            if (!Permits(reaching, target.Type, permissions))
            {
                return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.ActionNotPermitted(
                    logger, route, target.Type, value, string.Join(PermissionPolicyName.Alternative, permissions), reference));
            }

            reachedBy.AddRange(reaching.Where(detail => !reachedBy.Contains(detail)));
        }

        reached.Add(new ReachedTarget(target.Type, target.Value, resolvedValues, reachedBy));
        return null;
    }

    // The values a target is matched against: its own value when it declares no kind, else what its kind resolves it to. A kind that fails, or
    // resolves to nothing, refuses the call: nothing can then be shown reached.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<string>>> Resolve(
        HttpContext http, ILogger<AuthorizationTargetPreProcessor> logger, string route, (string Type, string Property, string Value, string? Kind, bool Optional) target, string reference, CancellationToken ct)
    {
        if (target.Kind is null)
        {
            return Result<IReadOnlyList<string>>.Succeeded([target.Value]);
        }

        // A kind no assembly registered is the collection's NotFound placeholder, which resolves nothing: refuse it, never call it.
        var kind = AuthorizationTargetKinds.ByName(target.Kind);
        if (ReferenceEquals(kind, AuthorizationTargetKinds.NotFound))
        {
            return Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.KindResolveFailed(
                logger, route, target.Kind, target.Type, target.Value, "no kind of that name is registered", reference));
        }

        var resolved = await kind.Resolve(target.Value, http.RequestServices, ct);
        if (resolved.IsCancelled)
        {
            return resolved;
        }

        if (resolved.IsFailure)
        {
            // The refusal comes first, so the status stays its own; the kind's messages follow it (FDW-10710).
            return Failure.From(
            [
                AuthorizationTargetLog<AuthorizationTargetPreProcessor>.KindResolveFailed(
                    logger, route, target.Kind, target.Type, target.Value, resolved.CurrentMessage ?? string.Empty, reference),
                .. resolved.PassUp().Messages,
            ]);
        }

        return !resolved.HasSucceeded(out var values) || values is not { Count: > 0 }
            ? Failure.From(AuthorizationTargetLog<AuthorizationTargetPreProcessor>.KindResolvedNothing(logger, route, target.Kind, target.Type, target.Value, reference))
            : resolved;
    }

    // Every detail the token carries, read from each value of the claim.
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21300, 21304)]
    private static Result<IReadOnlyList<AuthorizationDetail>> Details(List<string> values, ILogger<AuthorizationTargetPreProcessor> logger)
    {
        var details = new List<AuthorizationDetail>();
        foreach (var value in values)
        {
            var read = AuthorizationDetailsJson.Read(AsArray(value), logger);
            if (!read.HasSucceeded(out var readValues))
            {
                return read;
            }

            details.AddRange(readValues!);
        }

        return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(details);
    }

    // A JWT's array claim reaches the principal as one claim per element, each that element's JSON object; a claim that holds the whole array is
    // read as it is.
    private static string AsArray(string value) => value.TrimStart() is ['{', ..] ? $"[{value}]" : value;

    // The details of the declared type that reach the target. A type that is not declared reaches nothing.
    private static List<AuthorizationDetail> Reaching(IReadOnlyList<AuthorizationDetail> details, string typeName, string target)
    {
        var type = AuthorizationDetailTypes.ByName(typeName);
        return ReferenceEquals(type, AuthorizationDetailTypes.NotFound)
            ? []
            : [.. details.Where(detail => string.Equals(detail.Type, type.Name, StringComparison.Ordinal) && type.Reaches(detail, target))];
    }

    // Whether one of the details that reach a target grants one of the route's permissions (FDW-9788). A type that does not use the actions member
    // states nothing about actions, and a detail that carries none limits nothing: the permission check has already held the caller to the permission,
    // so an action only ever narrows a grant and never gives one. A route that asks for no permission leaves nothing to compare.
    private static bool Permits(List<AuthorizationDetail> reaching, string typeName, IReadOnlyList<string> permissions)
    {
        var type = AuthorizationDetailTypes.ByName(typeName);
        return permissions.Count == 0
            || reaching.Any(detail => !type.Uses.Contains(ActionsMember, StringComparer.Ordinal)
                || detail.Actions.Count == 0
                || permissions.Any(permission => PermissionCoverage.Covers(detail.Actions, permission)));
    }
}
