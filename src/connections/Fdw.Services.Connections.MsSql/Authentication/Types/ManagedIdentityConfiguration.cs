using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Authentication.Types;

/// <summary>
/// Azure Managed Identity Authentication: the host's own identity (Active Directory Default), or the managed identity an optional client id names.
/// KVP keys: ClientId, optional.
/// </summary>
[TypeOption(typeof(MsSqlAuthenticationTypes), "ManagedIdentity")]
public sealed class ManagedIdentityConfiguration : MsSqlAuthenticationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="ManagedIdentityConfiguration"/> class.</summary>
    public ManagedIdentityConfiguration()
        : base("ManagedIdentity",
               "Managed Identity",
               "Authenticate using Azure Managed Identity",
               [ManagedIdentityClientId.Key], [], requiresSecret: false)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger) => ValidateNames(values, logger);

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger) => ManagedIdentityClientId.Validate(values, logger);

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result ApplyAuthentication(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)
    {
        var names = ValidateNames(values, logger);
        if (!names.IsSuccess)
            return names;

        if (!ManagedIdentityClientId.Apply(builder, values))
            builder.Authentication = SqlAuthenticationMethod.ActiveDirectoryDefault;

        return Result.Succeeded();
    }

    /// <inheritdoc />
    /// <remarks>Carries no stored credential.</remarks>
    public override IReadOnlyList<ConnectionCredentialField> Credentials { get; } = [];

    /// <inheritdoc/>
    /// <remarks>Every managed identity is assigned to the host, also the one a client id names, so the connection carries no credential of its own.</remarks>
    public override bool UsesHostIdentity(IReadOnlyDictionary<string, string?> values) => true;
}
