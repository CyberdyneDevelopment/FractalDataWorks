using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Data.SqlClient;

namespace Fdw.Services.Connections.MsSql.Authentication.AzureAd;

/// <summary>An Entra ID mode SqlClient takes (<c>AzureAdMode</c>) and the authentication settings it puts on the connection string builder.</summary>
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IAzureAdMode : ITypeOption<int, IAzureAdMode>
{
    /// <summary>Gets the word that names the mode, in upper case (<c>SPN</c>).</summary>
    [TypeLookup("ByWord")]
    string Word { get; }

    /// <summary>Gets a value indicating whether a managed identity signs in, so that a client id names which one.</summary>
    bool IsManagedIdentity { get; }

    /// <summary>Sets this mode's authentication settings on the connection string builder, each as a typed property, which quotes its value.</summary>
    /// <param name="builder">The builder the connection string is made by.</param>
    /// <param name="values">The connection's authentication values.</param>
    /// <param name="resolvedPassword">The resolved secret, when the mode signs in with one.</param>
    /// <returns>Success, or the failure that refused a value.</returns>
    Result Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword);
}
