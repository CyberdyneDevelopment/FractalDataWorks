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
    /// <param name="context">The call.</param>
    /// <param name="typeName">The type.</param>
    /// <param name="setting"><see cref="EvaluationPermissions.Read"/>, <see cref="EvaluationPermissions.Write"/> or <see cref="EvaluationPermissions.Delete"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the refusal that states the permission needed.</returns>
    public static async Task<IGenericResult> Require(HttpContext context, string typeName, string setting, ILogger logger)
    {
        var stated = EvaluationPermissions.Of(EvaluationTypes.ByName(typeName), setting, logger);
        if (stated.IsFailure || stated.Value is not { } permission)
        {
            return stated;
        }

        return await CallerPermission.Holds(context, permission).ConfigureAwait(false)
            ? GenericResult.Success()
            : GenericResult.Failure(EvaluationEndpointLog.PermissionRequired(
                logger, CallerClaims.UserId(context.User) ?? string.Empty, context.TraceIdentifier, typeName, permission));
    }

    /// <summary>The types, of those given, whose evaluations the caller may do one act on.</summary>
    /// <param name="context">The call.</param>
    /// <param name="types">The types asked about.</param>
    /// <param name="setting"><see cref="EvaluationPermissions.Read"/>, <see cref="EvaluationPermissions.Write"/> or <see cref="EvaluationPermissions.Delete"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Their names.</returns>
    public static async Task<IReadOnlySet<string>> TypesHeld(HttpContext context, IEnumerable<IEvaluationType> types, string setting, ILogger logger)
    {
        var held = new HashSet<string>(System.StringComparer.Ordinal);

        // One question a permission, not one a type: most types state the same one.
        var answered = new Dictionary<string, bool>(System.StringComparer.Ordinal);
        foreach (var type in types)
        {
            var stated = EvaluationPermissions.Of(type, setting, logger);
            if (stated.IsFailure)
            {
                continue;
            }

            var permission = stated.Value!;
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
