using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.MsSql.Authentication.AzureAd;
using Fdw.Services.Connections.MsSql.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Authentication.Types;

/// <summary>
/// Microsoft Entra ID (Azure AD) Authentication.
/// KVP keys: AzureAdMode, ClientId, TenantId, SecretManagerName.
/// </summary>
[TypeOption(typeof(MsSqlAuthenticationTypes), "EntraId")]
public sealed class EntraIdConfiguration : MsSqlAuthenticationConfiguration
{
    private static readonly string[] Expected = ["AzureAdMode", "ClientId", "TenantId", "SecretManagerName"];

    /// <summary>Initializes a new instance of the <see cref="EntraIdConfiguration"/> class.</summary>
    public EntraIdConfiguration()
        : base("EntraId",
               "Microsoft Entra ID",
               "Authenticate using Microsoft Entra ID (Azure Active Directory)",
               Expected, [], requiresSecret: false)
    {
    }

    // Why a platform default: SqlClient names "Active Directory Default" as the Entra ID mode it takes when none is
    // chosen, so a connection that names no AzureAdMode asks for exactly that mode (FDW-3580).
    [PlatformDefault]
    internal const string SqlClientDefaultMode = "DEFAULT";

    /// <inheritdoc/>
    /// <remarks>Refuses an AzureAdMode SqlClient does not take, so the connection is refused when it is saved.</remarks>
    [ReturnsResultCodes(21037)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)
        => ApplyAuthentication(new SqlConnectionStringBuilder(), values, resolvedPassword: null, logger) is { IsSuccess: false } refused
            ? refused
            : Result.Succeeded();

    /// <inheritdoc/>
    /// <remarks>The client id is the one name this type reads: a service principal mode signs in with it, and a managed identity mode signs in as the identity it names.</remarks>
    [ReturnsResultCodes(21037)]
    public override Result ValidateNames(IReadOnlyDictionary<string, string?> values, ILogger logger)
    {
        values.TryGetValue("AzureAdMode", out var azureAdMode);
        return AzureAdModes.ByWord(ModeOf(azureAdMode)).IsManagedIdentity
            ? ManagedIdentityClientId.Validate(values, logger)
            : ConnectionValueSyntax.RefuseUnlessPlainName(values, "ClientId", MsSqlResultCodes.ByName("AuthenticationValidationFailed"), logger);
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21037)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result ApplyAuthentication(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)
    {
        var names = ValidateNames(values, logger);
        if (!names.IsSuccess)
            return names;

        values.TryGetValue("AzureAdMode", out var azureAdMode);

        var mode = AzureAdModes.ByWord(ModeOf(azureAdMode));
        return ReferenceEquals(mode, AzureAdModes.NotFound)
            ? Failure.From(
                MsSqlConnectionResultCodes.ByName("AzureAdModeUnknown"), logger,
                ResultDetails.Create("AzureAdMode", azureAdMode!, "AuthenticationType", Name))
            : mode.Apply(builder, values, resolvedPassword);
    }

    // No mode, or an empty one, is SqlClient's own default mode, as UsesHostIdentity reads it.
    private static string ModeOf(string? azureAdMode)
        => string.IsNullOrEmpty(azureAdMode) ? SqlClientDefaultMode : azureAdMode.ToUpperInvariant();

    /// <inheritdoc />
    /// <remarks>Carries no stored credential.</remarks>
    public override IReadOnlyList<ConnectionCredentialField> Credentials { get; } = [];

    /// <inheritdoc/>
    /// <remarks>
    /// A service principal signs in with its own client id and secret. Every other mode -- Default, Interactive,
    /// ManagedIdentity, and no mode at all, which <see cref="ApplyAuthentication"/> builds as Default -- takes the
    /// identity the host process has, so it is the host's.
    /// </remarks>
    public override bool UsesHostIdentity(IReadOnlyDictionary<string, string?> values)
    {
        if (values is null || !values.TryGetValue("AzureAdMode", out var mode) || string.IsNullOrEmpty(mode))
            return true;

        return !string.Equals(mode, "SERVICEPRINCIPAL", System.StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mode, "SPN", System.StringComparison.OrdinalIgnoreCase);
    }
}
