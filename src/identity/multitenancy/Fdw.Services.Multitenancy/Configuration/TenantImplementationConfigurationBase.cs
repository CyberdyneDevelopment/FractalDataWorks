using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>What the tenant implementations hold alike. Each has its own class and its own table, because the implementation row alone is what the runtime reads.</summary>
[ExcludeFromCodeCoverage]
public abstract class TenantImplementationConfigurationBase : ITenantImplementationConfiguration
{
    /// <inheritdoc/>
    /// <remarks>Stamped by the provider from the domain row.</remarks>
    public Guid Id { get; set; }

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string Slug { get; set; } = string.Empty;

    /// <inheritdoc/>
    public bool IsActive { get; set; }

    /// <inheritdoc/>
    public string? OrgPrefix { get; set; }

    /// <inheritdoc/>
    public string? ConnectionName { get; set; }

    /// <inheritdoc/>
    public string PrimaryColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string SecondaryColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string AccentColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string BackgroundColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string SurfaceColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string OverlayColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string SuccessColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string WarningColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string ErrorColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string InfoColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string TextMainColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string TextMutedColor { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string? LogoUrl { get; set; }

    /// <inheritdoc/>
    public string? FaviconUrl { get; set; }

    /// <inheritdoc/>
    public string? CustomCssUrl { get; set; }

    /// <inheritdoc/>
    public bool DarkModeDefault { get; set; }

    /// <inheritdoc/>
    public int? MaxUsers { get; set; }

    /// <inheritdoc/>
    public long? StorageQuotaBytes { get; set; }

    /// <inheritdoc/>
    public int? ApiRateLimitPerMinute { get; set; }
}
