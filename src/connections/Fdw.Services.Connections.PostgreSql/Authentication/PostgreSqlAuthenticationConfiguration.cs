using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.Authentication;

/// <summary>
/// Base class for PostgreSql authentication TypeOptions. Each concrete type
/// (None, Password) is a singleton behavior carrier — no mutable state, no prototype/clone.
/// Values are passed in as an <see cref="IReadOnlyDictionary{TKey,TValue}"/>
/// loaded from the <c>conn.PostgreSqlConnectionAuthentication</c> KVP table.
/// </summary>
public abstract class PostgreSqlAuthenticationConfiguration
    : ConnectionAuthenticationTypeBase<PostgreSqlAuthenticationConfiguration>
{
    /// <summary>
    /// Parameterless constructor for the Empty/NotFound sentinel (source-generated).
    /// </summary>
    protected PostgreSqlAuthenticationConfiguration()
        : base(string.Empty, string.Empty, string.Empty, string.Empty, null, requiresSecret: false)
    {
    }

    /// <summary>
    /// Constructor for concrete TypeOptions.
    /// </summary>
    protected PostgreSqlAuthenticationConfiguration(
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

    /// <summary>Sets the authentication settings of the PostgreSQL connection string on <paramref name="builder"/> from the connection's properties and, for a type that needs one, the secret the provider fetched.</summary>
    /// <param name="builder">The builder the connection string is made by; every value is set as a typed property, which quotes it.</param>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="resolvedPassword">The secret the provider fetched, or null for a type that needs none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the failure that refused a value.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result ApplyAuthentication(NpgsqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger);

    /// <summary>Refuses a name this type reads from the connection (a user name) that is not plain text.</summary>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or an <c>AuthenticationValidationFailed</c> failure that names the property and never repeats the value.</returns>
    /// <remarks>Asked when the connection is saved or tested, before anything is built, so a refused connection is never built or opened. A type that reads no name keeps this answer.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger) => Result.Succeeded();

    /// <remarks>
    /// Takes both a manager that may have been supplied directly and the provider that resolves one
    /// by name, because which of the two applies is this type's own decision: SecretManagerName is
    /// one of its properties. A type with no secret-bearing properties ignores both arguments.
    /// </remarks>
    /// <summary>Reports the secret this authentication type needs fetched before it can build.</summary>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The manager and key to read, or <see cref="SecretRequirement.None"/> when this type needs no
    /// secret — the default, since most authentication types carry no password.
    /// </returns>
    /// <remarks>
    /// This type decides; the provider fetches and hands the value back to
    /// <c>ApplyAuthentication(builder, values, resolvedPassword, logger)</c>, which is where the secret is set on the
    /// connection string is built. Deciding stays here, awaiting moved out.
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
