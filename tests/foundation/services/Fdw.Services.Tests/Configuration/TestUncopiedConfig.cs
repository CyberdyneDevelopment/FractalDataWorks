using System;

namespace Fdw.Services.Tests.Configuration;

/// <summary>A record its mapper cannot copy (FDW-8366); see <see cref="TestUncopiedConfigMapper"/>.</summary>
public sealed class TestUncopiedConfig : ITestDualConfigImplementationConfiguration
{
    /// <inheritdoc/>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <inheritdoc/>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string Implementation { get; set; } = "Default";

    /// <summary>Gets or sets a value indicating whether the copy fails; otherwise it is a record of another type.</summary>
    public bool CopyFails { get; set; }
}
