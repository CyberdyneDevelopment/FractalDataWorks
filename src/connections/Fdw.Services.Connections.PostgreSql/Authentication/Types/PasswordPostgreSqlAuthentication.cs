using Fdw.Services.Connections.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Connections.PostgreSql.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Fdw.Services.Connections.Abstractions.Authentication;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.Authentication.Types;

/// <summary>
/// Username/password authentication.
/// KVP keys: Username, SecretKeyName, SecretManagerName.
/// </summary>
[TypeOption(typeof(PostgreSqlAuthenticationTypes), "Password")]
public sealed class PasswordPostgreSqlAuthentication : PostgreSqlAuthenticationConfiguration
{
    private static readonly string[] Expected = ["Username", "SecretKeyName", "SecretManagerName"];
    private static readonly string[] Required = ["Username", "SecretKeyName"];

    /// <summary>Initializes a new instance of the <see cref="PasswordPostgreSqlAuthentication"/> class.</summary>
    public PasswordPostgreSqlAuthentication()
        : base("Password",
               "Username/Password Authentication",
               "Username and password authentication",
               Expected, Required, requiresSecret: true)
    {
    }

    /// <inheritdoc/>
    public override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)
    {
        var errors = new List<string>();
        values.TryGetValue("Username", out var username);
        values.TryGetValue("SecretKeyName", out var secretKeyName);
        if (string.IsNullOrEmpty(username))
            errors.Add("Username is required for Password authentication");
        if (string.IsNullOrEmpty(secretKeyName))
            errors.Add("SecretKeyName is required for Password authentication");

        return errors.Count == 0
            ? ValidateNames(values, logger)
            : GenericResult.Failure(
                PostgreSqlResultCodes.ByName("AuthenticationValidationFailed"), logger,
                ResultDetails.Create("ValidationErrors", string.Join("; ", errors)));
    }

    /// <inheritdoc/>
    public override IGenericResult ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger)
        => ConnectionValueSyntax.RefuseUnlessPlainName(values, "Username", PostgreSqlResultCodes.ByName("AuthenticationValidationFailed"), logger);

    /// <inheritdoc/>
    public override IGenericResult ApplyAuthentication(NpgsqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)
    {
        // Only the name is checked here: the key that names the password is set by the server after a save, so a connection asked about before then
        // has none yet, and the factory validates the whole set before it builds.
        var names = ValidateNames(values, logger);
        if (!names.IsSuccess)
            return names;

        // Typed properties: the builder quotes each value, so neither the login nor the password can add a setting.
        if (values.TryGetValue("Username", out var username) && !string.IsNullOrEmpty(username))
            builder.Username = username;
        if (!string.IsNullOrEmpty(resolvedPassword))
            builder.Password = resolvedPassword;

        return GenericResult.Success();
    }



    /// <inheritdoc/>
    /// <remarks>
    /// SecretManagerName and SecretKeyName are this type's own properties, so naming the store and
    /// the key belongs here. Naming the manager rather than accepting one is what makes a silent
    /// credential substitution impossible: the provider reads the store this connection declared.
    /// </remarks>
    public override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)
    {
        var validation = Validate(values, logger);
        if (!validation.IsSuccess)
            return validation.ToNewResult<SecretRequirement>();

        values.TryGetValue("SecretKeyName", out var secretKeyName);
        if (string.IsNullOrEmpty(secretKeyName))
            return GenericResult<SecretRequirement>.Success(SecretRequirement.None);

        // A declared key with no store to read it from is a configuration defect, not "no secret".
        values.TryGetValue("SecretManagerName", out var managerName);
        return string.IsNullOrEmpty(managerName)
            ? GenericResult<SecretRequirement>.Failure(
                PostgreSqlResultCodes.ByName("SecretManagerNameMissing"), logger,
                ResultDetails.Create("AuthenticationType", Name))
            : GenericResult<SecretRequirement>.Success(new SecretRequirement(managerName!, secretKeyName!));
    }

    /// <inheritdoc />
    public override IReadOnlyList<ConnectionCredentialField> Credentials { get; } = [new("SecretKeyName", "Password", secret: true)];

    /// <inheritdoc/>
    public override IReadOnlyList<ConnectionSettingField> Settings { get; } = [new("Username", "User name")];

    /// <inheritdoc/>
    /// <remarks>The connection carries its own user name and the password it names.</remarks>
    public override bool UsesHostIdentity(IReadOnlyDictionary<string, string?> values) => false;
}
