using System;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Detailed DTO for a server-level setting, including min/max bounds and description.
/// </summary>
public sealed class ServerSettingDetailDto
{
    /// <summary>Gets or sets the setting unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the setting name.</summary>
    public required string SettingName { get; set; }

    /// <summary>Gets or sets the current value.</summary>
    public required string SettingValue { get; set; }

    /// <summary>Gets or sets the data type.</summary>
    public required string DataType { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the minimum allowed value for numeric settings.</summary>
    public string? MinValue { get; set; }

    /// <summary>Gets or sets the maximum allowed value for numeric settings.</summary>
    public string? MaxValue { get; set; }

    /// <summary>Gets or sets whether the setting is active.</summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Gets or sets what the caller of an update must know about what was stored: set when a value was stored on a record that is switched off,
    /// so the value is not in force (FDW-8356), or when the setting was stored and its description could not be read for the answer (FDW-10803). Null otherwise.
    /// </summary>
    public string? Notice { get; set; }
}
