using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Results;
using Microsoft.Data.SqlClient;

namespace Fdw.Services.Connections.MsSql.Authentication.AzureAd;

/// <summary>A managed identity signs in: the one the client id names, or the host's own when the connection states none.</summary>
[ExcludeFromCodeCoverage]
public abstract class ManagedIdentityAzureAdModeBase : AzureAdModeBase
{
    /// <summary>Initializes the mode with its name and the word it is found by.</summary>
    /// <param name="name">The mode's name.</param>
    /// <param name="word">The word that names the mode, in upper case.</param>
    protected ManagedIdentityAzureAdModeBase(string name, string word)
        : base(name, word, SqlAuthenticationMethod.ActiveDirectoryManagedIdentity)
    {
    }

    /// <inheritdoc/>
    public override bool IsManagedIdentity => true;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword)
        => ManagedIdentityClientId.Apply(builder, values) ? Result.Succeeded() : base.Apply(builder, values, resolvedPassword);
}
