using System;
using System.Collections.Generic;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;

namespace Fdw.Services.SecretManagers.Tests.Steps;

/// <summary>A stand-in secret manager row for SecretManagerSlotValues.feature: it declares its database as a field that may state a placeholder.</summary>
public sealed class SlotSecretManagerConfiguration : ISecretManagerImplementationConfiguration, ISlotPlaceholderConfiguration
{
    /// <inheritdoc />
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid Id { get; set; }

    /// <inheritdoc />
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid SecretManagerId { get; set; }

    /// <summary>Gets or sets the database the secrets are read from; may state a slot placeholder.</summary>
    public string Database { get; set; } = string.Empty;

    IReadOnlyList<SlotPlaceholderField> ISlotPlaceholderConfiguration.SlotPlaceholderFields =>
        [new SlotPlaceholderField(nameof(Database), () => Database, value => Database = value)];

    ISlotPlaceholderConfiguration ISlotPlaceholderConfiguration.CopyForSlotValues() => (SlotSecretManagerConfiguration)MemberwiseClone();
}
