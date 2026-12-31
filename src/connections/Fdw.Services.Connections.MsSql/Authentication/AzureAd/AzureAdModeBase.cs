using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Data.SqlClient;

namespace Fdw.Services.Connections.MsSql.Authentication.AzureAd;

/// <summary>The type the Entra ID mode collection is built on: a mode whose authentication method is fixed. A mode that reads the values overrides <see cref="Apply"/>.</summary>
[ExcludeFromCodeCoverage]
public abstract class AzureAdModeBase : TypeOptionBase<AzureAdModeBase>, IAzureAdMode
{
    private readonly SqlAuthenticationMethod _method;

    /// <summary>Initializes the mode with its name, the word it is found by and its fixed authentication method.</summary>
    /// <param name="name">The mode's name.</param>
    /// <param name="word">The word that names the mode, in upper case.</param>
    /// <param name="method">The authentication method the mode sets, for a mode whose settings do not depend on the values.</param>
    protected AzureAdModeBase(string name, string word, SqlAuthenticationMethod method)
        : base(name)
    {
        Word = word;
        _method = method;
    }

    /// <inheritdoc/>
    [TypeLookup("ByWord")]
    public string Word { get; }

    /// <inheritdoc/>
    public virtual bool IsManagedIdentity => false;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword)
    {
        builder.Authentication = _method;
        return Result.Succeeded();
    }
}
