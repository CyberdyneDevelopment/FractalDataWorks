using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Authentication;

/// <summary>
/// Base class for MsSql authentication TypeOptions. Each concrete type
/// (SqlAuth, WindowsAuth, EntraId, ManagedIdentity, AzureCli) is a singleton
/// behavior carrier — no mutable state, no prototype/clone.
/// Values are passed in as an <see cref="IReadOnlyDictionary{TKey,TValue}"/>
/// loaded from the <c>conn.MsSqlConnectionAuthentication</c> KVP table.
/// </summary>
public abstract class MsSqlAuthenticationConfiguration
    : ConnectionAuthenticationTypeBase<MsSqlAuthenticationConfiguration>
{
    /// <summary>
    /// Parameterless constructor for the Empty/NotFound sentinel (source-generated).
    /// </summary>
    protected MsSqlAuthenticationConfiguration()
        : base(string.Empty, string.Empty, string.Empty, string.Empty, null, requiresSecret: false)
    {
    }

    /// <summary>
    /// Constructor for concrete TypeOptions.
    /// </summary>
    protected MsSqlAuthenticationConfiguration(
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> expectedProperties,
        IReadOnlyList<string> requiredProperties,
        bool requiresSecret)
        : base(name, $"Authentication:{name}", displayName, description, "Authentication", requiresSecret)
    {
        ExpectedProperties = expectedProperties;
        RequiredProperties = requiredProperties;
    }

    /// <inheritdoc />
    public override IReadOnlyList<string> ExpectedProperties { get; } = [];

    /// <summary>Gets the properties a connection must state for this authentication type; a connection that leaves one out is refused.</summary>
    public IReadOnlyList<string> RequiredProperties { get; } = [];

    /// <summary>Gets a value indicating whether this is the empty sentinel, which has no name.</summary>
    public bool IsEmpty => string.IsNullOrEmpty(Name);

    /// <summary>
    /// Reads one authentication property, failing loud when it is absent or empty.
    /// </summary>
    /// <param name="values">The authentication KVP values for this connection.</param>
    /// <param name="name">The property name to read.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The value, or a structured failure naming the property and this authentication type.</returns>
    [ReturnsResultCodes(60010)]
    public Result<string> GetValue(IReadOnlyDictionary<string, string?> values, string name, ILogger logger)
        => values is not null && values.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value)
            ? Result<string>.Succeeded(value)
            : Failure.From(
                MsSqlConnectionResultCodes.ByName("AuthenticationValueMissing"), logger,
                ResultDetails.Create("Property", name, "AuthenticationType", Name));

    /// <summary>Sets the authentication settings of the SQL Server connection string on <paramref name="builder"/> from the connection's properties and, for a type that needs one, the secret the provider fetched.</summary>
    /// <param name="builder">The builder the connection string is made by; every value is set as a typed property, which quotes it.</param>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="resolvedPassword">The secret the provider fetched, or null for a type that needs none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the failure that refused a value.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result ApplyAuthentication(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger);

    /// <summary>Refuses a name this type reads from the connection (a user name, a client id) that is not plain text.</summary>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or an <c>AuthenticationValidationFailed</c> failure that names the property and never repeats the value.</returns>
    /// <remarks>Asked when the connection is saved or tested, before anything is built, so a refused connection is never built or opened. A type that reads no name keeps this answer.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger) => Result.Succeeded();

    /// <summary>Reports the secret this authentication type needs fetched before it can build.</summary>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The manager and key to read, or <see cref="SecretRequirement.None"/> when this type needs no
    /// secret — which is the default, since most authentication types carry no password.
    /// </returns>
    /// <remarks>
    /// Whether a secret is needed, which manager holds it and under which key are all decided here,
    /// because this type owns the property set those answers come from — SecretManagerName and
    /// SecretKeyName are its keys, not the factory's. What changed is only that this type no longer
    /// goes and FETCHES it: the provider does that and hands the value back to
    /// <see cref="ApplyAuthentication(SqlConnectionStringBuilder, IReadOnlyDictionary{string, string}, string, ILogger)"/>, which is where
    /// this type sets the secret on the connection string builder. Deciding stays here; awaiting
    /// moved out, so a factory never has to be asynchronous.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(50000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)
        => Result<SecretRequirement>.Succeeded(SecretRequirement.None);

    /// <summary>Checks that the connection's authentication properties are complete and usable for this type, before any connection string is built.</summary>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger);
}
