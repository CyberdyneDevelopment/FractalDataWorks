using Fdw.Services.Connections.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Fdw.Services.Connections.Abstractions.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Authentication.Types;

/// <summary>
/// SQL Server Authentication — username and password.
/// KVP keys: Username, SecretKeyName, SecretManagerName.
/// </summary>
[TypeOption(typeof(MsSqlAuthenticationTypes), "SqlAuth")]
public sealed class SqlAuthConfiguration : MsSqlAuthenticationConfiguration
{
    private static readonly string[] Expected = ["Username", "SecretKeyName", "SecretManagerName"];
    private static readonly string[] Required = ["Username", "SecretKeyName"];

    /// <summary>Initializes a new instance of the <see cref="SqlAuthConfiguration"/> class.</summary>
    public SqlAuthConfiguration()
        : base("SqlAuth",
               "SQL Server Authentication",
               "Username and password authentication",
               Expected, Required, requiresSecret: true)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)
    {
        var errors = new List<string>();
        values.TryGetValue("Username", out var username);
        values.TryGetValue("SecretKeyName", out var secretKeyName);
        if (string.IsNullOrEmpty(username))
            errors.Add("Username is required for SqlAuth");
        if (string.IsNullOrEmpty(secretKeyName))
            errors.Add("SecretKeyName is required for SqlAuth");

        return errors.Count == 0
            ? ValidateNames(values, logger)
            : Failure.From(
                MsSqlResultCodes.ByName("AuthenticationValidationFailed"), logger,
                ResultDetails.Create("ValidationErrors", string.Join("; ", errors)));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger)
        => ConnectionValueSyntax.RefuseUnlessPlainName(values, "Username", MsSqlResultCodes.ByName("AuthenticationValidationFailed"), logger);

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    public override Result ApplyAuthentication(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)
    {
        // Only the name is checked here: the key that names the password is set by the server after a save, so a connection asked about before then
        // has none yet, and the factory validates the whole set before it builds.
        var names = ValidateNames(values, logger);
        if (!names.IsSuccess)
            return names;

        // Typed properties: the builder quotes each value, so neither the login nor the password can add a setting.
        if (values.TryGetValue("Username", out var username) && !string.IsNullOrEmpty(username))
            builder.UserID = username;
        if (!string.IsNullOrEmpty(resolvedPassword))
            builder.Password = resolvedPassword;

        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// SecretManagerName and SecretKeyName are this type's own properties, so naming the store and
    /// the key belongs here rather than in whatever builds the connection. Naming the manager rather
    /// than accepting one is also what makes a silent credential substitution impossible: the
    /// provider reads the store this connection declared and has no way to prefer a different one.
    /// </remarks>
    [ReturnsResultCodes(21037, 60010, 91010)]
    public override Result<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)
    {
        var validation = Validate(values, logger);
        if (!validation.IsSuccess)
            return validation.PassUp<SecretRequirement>();

        // A login with no password is never built (FDW-6360): this method requires a secret, so a connection that names no key is refused. Validate
        // above refuses it first; this refusal states the same rule where the answer is given, so it does not depend on the order of the two.
        values.TryGetValue("SecretKeyName", out var secretKeyName);
        if (string.IsNullOrEmpty(secretKeyName))
        {
            return Failure.From(
                MsSqlResultCodes.ByName("AuthenticationValidationFailed"), logger,
                ResultDetails.Create("ValidationErrors", "SecretKeyName is required for SqlAuth"));
        }

        // A declared key with no store to read it from is a configuration defect, not "no secret".
        var declared = GetValue(values, "SecretManagerName", logger);
        return declared.HasSucceeded(out var declaredValue)
            ? Result<SecretRequirement>.Succeeded(new SecretRequirement(declaredValue!, secretKeyName!))
            : declared.PassUp<SecretRequirement>();
    }

    /// <inheritdoc />
    public override IReadOnlyList<ConnectionCredentialField> Credentials { get; } = [new("SecretKeyName", "Password", secret: true)];

    /// <inheritdoc/>
    public override IReadOnlyList<ConnectionSettingField> Settings { get; } = [new("Username", "User name")];

    /// <inheritdoc/>
    /// <remarks>The connection carries its own login and the password it names.</remarks>
    public override bool UsesHostIdentity(IReadOnlyDictionary<string, string?> values) => false;
}
