using System;
using System.Globalization;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Results;
using Fdw.Conventions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections;

/// <summary>
/// The one definition of the name a connection credential is stored under in the credential secret manager (FDW-1185).
/// </summary>
/// <remarks>
/// <para>
/// A name is the connection prefix, a fresh id and the credential field's name, joined by hyphens:
/// <c>Connection-{id}-{field}</c>. Hyphens, letters and digits are the only characters every secret manager accepts (Azure
/// Key Vault refuses a dot, an underscore or anything else with a <c>BadParameter</c> answer), and a name may not pass
/// <see cref="MaxLength"/> characters.
/// </para>
/// <para>
/// Nothing reads a secret's value by parsing its name. A connection keeps the full name it was given and the secret
/// manager looks it up by that name, so a credential stored under an older name (<c>Connection.{id}.{field}</c>) is still
/// read. The one thing the shape decides is ownership (<see cref="IsMinted"/>): the store deletes only the secrets it
/// minted, and leaves any other name a connection points at.
/// </para>
/// </remarks>
public static class ConnectionCredentialSecretName
{
    /// <summary>The longest secret name every secret manager accepts, in characters.</summary>
    [FormatLimit("The shortest secret name limit among the secret managers FDW writes to: Azure Key Vault takes 127 characters")]
    public const int MaxLength = 127;

    private const string Prefix = "Connection";
    private const char Separator = '-';
    private const char OlderSeparator = '.';
    private const int IdLength = 32;

    /// <summary>Mints a fresh secret name for one credential field of a connection.</summary>
    /// <param name="connectionName">The connection the credential belongs to, for the refusal.</param>
    /// <param name="field">The credential field the secret holds, as the connection type declares it.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The name, or a <c>CredentialFieldNameRefused</c> failure when the field cannot be part of a storable name.</returns>
    public static IGenericResult<string> Mint(string connectionName, string field, ILogger logger)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{Separator}{Guid.NewGuid():N}{Separator}{field}");
        return IsStorable(name)
            ? GenericResult<string>.Success(name)
            : GenericResult<string>.Failure(
                ConnectionsResultCodes.ByName("CredentialFieldNameRefused"),
                logger,
                ResultDetails.Create("name", connectionName, "field", field).With("limit", MaxLength.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Tells whether the credential store minted a secret name, so the store may delete the secret it holds.</summary>
    /// <param name="name">The secret name.</param>
    /// <returns>
    /// <see langword="true"/> for <c>Connection-{id}-{field}</c> and the older <c>Connection.{id}.{field}</c>, where
    /// <c>{id}</c> is a lowercase 32-digit hexadecimal id; <see langword="false"/> for any other name, such as a secret an
    /// operator keeps and a connection only points at.
    /// </returns>
    public static bool IsMinted(string name) =>
        name.StartsWith(Prefix, StringComparison.Ordinal)
        && name.Length > Prefix.Length + IdLength + 2
        && name[Prefix.Length] is Separator or OlderSeparator
        && name[Prefix.Length + 1 + IdLength] == name[Prefix.Length]
        && name.Skip(Prefix.Length + 1).Take(IdLength).All(IsLowercaseHex);

    /// <summary>Tells whether a connection's credentials are kept outside the platform's credential store: it names a secret manager and at least one set secret whose name the store did not mint (FDW-1327).</summary>
    /// <param name="slots">The connection's credential slots.</param>
    /// <returns><see langword="true"/> when a person named where a credential is kept.</returns>
    /// <remarks>Derived from the names and nothing else: the store mints every name it writes, so a name in another form was named by a person. A reference of this kind is read only when a platform administrator stated it (FDW-9302).</remarks>
    public static bool IsExternal(ConnectionCredentialSlots slots) => slots.SecretManagerName is not null && slots.Fields.Any(field => IsExternal(slots, field));

    /// <summary>Tells whether one credential field of a connection is kept outside the platform's credential store.</summary>
    /// <param name="slots">The connection's credential slots.</param>
    /// <param name="field">The credential field.</param>
    /// <returns><see langword="true"/> when the field names a secret the store did not mint.</returns>
    public static bool IsExternal(ConnectionCredentialSlots slots, string field)
        => slots.IsSet(field) && slots.References.TryGetValue(field, out var reference) && !string.IsNullOrEmpty(reference) && !IsMinted(reference!);

    /// <summary>Tells whether a secret name uses only characters every secret manager accepts and fits the length limit.</summary>
    /// <param name="name">The secret name.</param>
    /// <returns><see langword="true"/> when every secret manager would accept the name.</returns>
    public static bool IsStorable(string name) => name.Length > 0 && name.Length <= MaxLength && name.All(IsPermitted);

    private static bool IsLowercaseHex(char character) => character is >= '0' and <= '9' or >= 'a' and <= 'f';

    private static bool IsPermitted(char character) =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or Separator;
}
