using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The permissions an evaluation type states for the evaluations of its type (FDW-9867): the one that reads them, the one that creates,
/// replaces, attaches, detaches and turns them on or off, and the one that deletes them. Each is a declared default of the type, which a host changes with
/// <see cref="ServiceTypeDefaults.Override"/> before Register. Who holds a permission is the role grants.
/// Running an evaluation and reading its recorded runs and their counts are reads of data set rows: they ask <c>datasets:read</c>, not a type's permission.
/// </summary>
public static class EvaluationPermissions
{
    /// <summary>The setting that states the permission that reads.</summary>
    public const string Read = "ReadPermission";

    /// <summary>The setting that states the permission that creates, changes, attaches and detaches.</summary>
    public const string Write = "WritePermission";

    /// <summary>The setting that states the permission that deletes.</summary>
    public const string Delete = "DeletePermission";

    /// <summary>Gets what a type declares when it states no permissions of its own.</summary>
    public static IReadOnlyDictionary<string, object> Defaults { get; } = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [Read] = "evaluations:read",
        [Write] = "evaluations:write",
        [Delete] = "evaluations:write",
    };

    /// <summary>The permission a type states for a setting.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="type">The type.</param>
    /// <param name="setting"><see cref="Read"/>, <see cref="Write"/> or <see cref="Delete"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The permission, or the refusal when the type states none.</returns>
    [ReturnsResultCodes(61048)]
    public static Result<string> Of<TOwner>(IEvaluationType type, string setting, ILogger<TOwner> logger) => DeclaredSetting.Name(type, setting, logger);

    /// <summary>
    /// The policy of a route that acts on evaluations of any of these types: a caller with any one of their permissions is admitted, and the route then holds the
    /// call to the permission of the type it acts on. A type that states none adds nothing; EvaluationTypes refuses such a type at Register.
    /// </summary>
    /// <param name="types">The types.</param>
    /// <param name="setting"><see cref="Read"/>, <see cref="Write"/> or <see cref="Delete"/>.</param>
    /// <returns>The policy name.</returns>
    public static string AnyOf(IEnumerable<IEvaluationType> types, string setting)
    {
        var permissions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            var stated = Of(type, setting, NullLogger<EvaluationServiceProvider>.Instance);
            if (stated.HasSucceeded(out var statedValue) && statedValue is not null)
                permissions.Add(statedValue);
            else
                // A type that states no permission admits nobody. EvaluationTypes refuses it at Register, and logs it there.
                stated.LogAndEnd(reason => reason);
        }

        return string.Join(PermissionPolicyName.Alternative, permissions);
    }
}
