using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// The kinds of API key (FDW-8372): each option owns its format, its service, the permission it is held to and its own claims. A kind is
/// found by its name (<see cref="ByNameInAnyCase"/>, against <c>NotFound</c>) or by the format of a presented key; adding a kind is adding one option.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ApiKeyKindBase), typeof(IApiKeyKind), typeof(ApiKeyKinds))]
public abstract partial class ApiKeyKinds : TypeCollectionBase<ApiKeyKindBase, IApiKeyKind>
{
    /// <summary>
    /// Looks up the kind whose name is the given value in any case, as the key routes have always taken it; the generated <c>ByName</c>
    /// matches a name's case exactly. Returns <c>NotFound</c> if there is none.
    /// </summary>
    /// <param name="value">The kind's name: user, agent.</param>
    /// <returns>The kind, or <c>NotFound</c>.</returns>
    public static IApiKeyKind ByNameInAnyCase(string? value)
    {
        foreach (var kind in All())
        {
            if (string.Equals(kind.Name, value, StringComparison.OrdinalIgnoreCase))
            {
                return kind;
            }
        }

        return NotFound;
    }
}
