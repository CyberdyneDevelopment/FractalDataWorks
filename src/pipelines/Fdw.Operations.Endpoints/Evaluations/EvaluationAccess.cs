using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Holds a call on an evaluation to the permission the evaluation's type states for it (FDW-9867, <see cref="EvaluationPermissions"/>).
/// </summary>
public static class EvaluationAccess
{
    /// <summary>Whether the caller may do one act on the evaluations of a type.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="context">The call.</param>
    /// <param name="typeName">The type.</param>
    /// <param name="setting"><see cref="EvaluationPermissions.Read"/>, <see cref="EvaluationPermissions.Write"/> or <see cref="EvaluationPermissions.Delete"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the refusal that states the permission needed.</returns>
    [ReturnsResultCodes(61048, 90002, 91010, 101009)]
    public static async Task<Result> Require<TOwner>(HttpContext context, string typeName, string setting, ILogger<TOwner> logger)
    {
        var stated = EvaluationPermissions.Of(EvaluationTypes.ByName(typeName), setting, logger);
        if (!stated.HasSucceeded(out var statedValue) || statedValue is not { } permission)
        {
            return stated.PassUp();
        }

        return await CallerPermission.Holds(context, permission).ConfigureAwait(false)
            ? Result.Succeeded()
            : Failure.From(EvaluationEndpointLog<TOwner>.PermissionRequired(
                logger, CallerClaims.UserId(context.User) ?? string.Empty, context.TraceIdentifier, typeName, permission));
    }

    /// <summary>The types, of those given, whose evaluations the caller may do one act on.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="context">The call.</param>
    /// <param name="types">The types asked about.</param>
    /// <param name="setting"><see cref="EvaluationPermissions.Read"/>, <see cref="EvaluationPermissions.Write"/> or <see cref="EvaluationPermissions.Delete"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Their names.</returns>
    public static async Task<IReadOnlySet<string>> TypesHeld<TOwner>(HttpContext context, IEnumerable<IEvaluationType> types, string setting, ILogger<TOwner> logger)
    {
        var held = new HashSet<string>(System.StringComparer.Ordinal);

        // One question a permission, not one a type: most types state the same one.
        var answered = new Dictionary<string, bool>(System.StringComparer.Ordinal);
        foreach (var type in types)
        {
            var stated = EvaluationPermissions.Of(type, setting, logger);
            if (!stated.HasSucceeded(out var permission) || permission is null)
            {
                // The caller holds no type that states no permission. EvaluationPermissions.Of has logged the type.
                stated.LogAndEnd(reason => reason);
                continue;
            }

            if (!answered.TryGetValue(permission, out var holds))
            {
                holds = await CallerPermission.Holds(context, permission).ConfigureAwait(false);
                answered[permission] = holds;
            }

            if (holds)
            {
                held.Add(type.Name);
            }
        }

        return held;
    }
}
