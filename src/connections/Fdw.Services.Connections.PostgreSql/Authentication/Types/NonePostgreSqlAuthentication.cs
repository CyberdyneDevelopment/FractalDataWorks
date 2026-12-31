using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Authentication;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.Authentication.Types;

/// <summary>
/// No authentication — relies on the server's own trust/peer configuration. No KVP keys required.
/// </summary>
[TypeOption(typeof(PostgreSqlAuthenticationTypes), "None")]
public sealed class NonePostgreSqlAuthentication : PostgreSqlAuthenticationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="NonePostgreSqlAuthentication"/> class.</summary>
    public NonePostgreSqlAuthentication()
        : base("None",
               "No Authentication",
               "No username/password fragment — relies on the server's trust/peer configuration",
               expectedProperties: [],
               requiredProperties: [],
               requiresSecret: false)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger) => Result.Succeeded();

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Result ApplyAuthentication(NpgsqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)
        => Result.Succeeded();

    /// <inheritdoc />
    /// <remarks>Carries no stored credential.</remarks>
    public override IReadOnlyList<ConnectionCredentialField> Credentials { get; } = [];

    /// <inheritdoc/>
    /// <remarks>With no credential the server admits the connection on trust or peer rules, which identify the host and the account it runs as.</remarks>
    public override bool UsesHostIdentity(IReadOnlyDictionary<string, string?> values) => true;
}
