using System;
using System.Collections.Generic;
using Fdw.Configuration;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A stand-in row for SlotValuesWhereUsed.feature: it declares its address as a field that may state a placeholder, and not its note.</summary>
/// <remarks>Public because the steps mock provider interfaces closed over it, and the mocking library can only reach a public type.</remarks>
public sealed class SlotTestConfiguration : IImplementationConfiguration, ISlotPlaceholderConfiguration
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Domain { get; set; } = string.Empty;

    public string Implementation { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    public IReadOnlyList<SlotPlaceholderField> SlotPlaceholderFields =>
        [new SlotPlaceholderField(nameof(Address), () => Address, value => Address = value)];

    public ISlotPlaceholderConfiguration CopyForSlotValues() => (SlotTestConfiguration)MemberwiseClone();
}
