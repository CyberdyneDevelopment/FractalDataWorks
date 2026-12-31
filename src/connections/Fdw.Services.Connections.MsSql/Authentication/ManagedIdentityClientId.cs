using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Authentication;

/// <summary>
/// The optional client id of a connection that signs in as a managed identity: it names one of the identities assigned to the host. A connection that states
/// one signs in as that identity and never as another.
/// </summary>
internal static class ManagedIdentityClientId
{
    /// <summary>The authentication value that holds the client id.</summary>
    internal const string Key = "ClientId";

    /// <summary>Refuses a client id that is stated and is not one.</summary>
    /// <param name="values">The connection's authentication values.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success when none is stated or it is a client id; otherwise a failure that names the property and not its value.</returns>
    [ReturnsResultCodes(21037)]
    internal static Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)
        => !values.TryGetValue(Key, out var stated) || Guid.TryParseExact(stated, "D", out _)
            ? Result.Succeeded()
            : Failure.From(
                MsSqlResultCodes.ByName("AuthenticationValidationFailed"), logger,
                ResultDetails.Create(
                    "ValidationErrors",
                    $"{Key} is stated and is not the client id of a managed identity, a GUID like 00000000-0000-0000-0000-000000000000. Leave {Key} out to sign in as the host's own identity"));

    /// <summary>Signs in as the managed identity the values name, when they name one.</summary>
    /// <param name="builder">The builder the connection string is made by.</param>
    /// <param name="values">The connection's authentication values, which <see cref="Validate"/> let through.</param>
    /// <returns><see langword="true"/> when the values name one.</returns>
    internal static bool Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values)
    {
        if (!values.TryGetValue(Key, out var clientId) || string.IsNullOrEmpty(clientId))
            return false;

        builder.Authentication = SqlAuthenticationMethod.ActiveDirectoryManagedIdentity;
        builder.UserID = clientId;
        return true;
    }
}
