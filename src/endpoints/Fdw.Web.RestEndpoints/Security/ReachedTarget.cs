using System.Collections.Generic;
using Fdw.Claims.Abstractions;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// One declared target of a request that the target check (<see cref="AuthorizationTargetPreProcessor"/>) let through (FDW-9790): what the request
/// stated, what that came to, and the details of the token that reached it. A handler reads these through <see cref="ReachedTargets"/> instead of
/// looking the grants up again, so it never reads a different answer than the one the check judged.
/// </summary>
/// <param name="Type">The detail type the target was declared with (<c>tenant</c>, <c>project</c>).</param>
/// <param name="Value">The value the request stated for the target.</param>
/// <param name="Resolved">What the target's kind resolved <paramref name="Value"/> to; the value itself when the target declares no kind.</param>
/// <param name="Details">The details of the declared type that reached the target, for every value in <paramref name="Resolved"/>, each listed once.</param>
public sealed record ReachedTarget(string Type, string Value, IReadOnlyList<string> Resolved, IReadOnlyList<AuthorizationDetail> Details);
