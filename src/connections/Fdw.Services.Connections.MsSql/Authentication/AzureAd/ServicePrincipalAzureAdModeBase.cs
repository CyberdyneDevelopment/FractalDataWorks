using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Results;
using Microsoft.Data.SqlClient;

namespace Fdw.Services.Connections.MsSql.Authentication.AzureAd;

/// <summary>A service principal signs in with its own client id and secret.</summary>
[ExcludeFromCodeCoverage]
public abstract class ServicePrincipalAzureAdModeBase : AzureAdModeBase
{
    /// <summary>Initializes the mode with its name and the word it is found by.</summary>
    /// <param name="name">The mode's name.</param>
    /// <param name="word">The word that names the mode, in upper case.</param>
    protected ServicePrincipalAzureAdModeBase(string name, string word)
        : base(name, word, SqlAuthenticationMethod.ActiveDirectoryServicePrincipal)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword)
    {
        // Typed properties: the builder quotes each value, so neither the client id nor the secret can add a setting.
        var applied = base.Apply(builder, values, resolvedPassword);
        if (values.TryGetValue("ClientId", out var clientId) && !string.IsNullOrEmpty(clientId))
            builder.UserID = clientId;
        if (!string.IsNullOrEmpty(resolvedPassword))
            builder.Password = resolvedPassword;
        return applied;
    }
}
