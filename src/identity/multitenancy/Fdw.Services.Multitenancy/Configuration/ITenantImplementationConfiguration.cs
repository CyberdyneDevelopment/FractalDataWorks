using Fdw.Configuration;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>The contract every tenant implementation carries: the tenant's list fields, its theme, its connection and its limits (FDW-9986).</summary>
public interface ITenantImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the tenant's slug, unique among current tenants. Held by the domain row.</summary>
    string Slug { get; set; }

    /// <summary>Gets or sets whether the tenant is active. Held by the domain row.</summary>
    bool IsActive { get; set; }

    /// <summary>Gets or sets the prefix of the tenant's permission policy names; <see langword="null"/> when it has none.</summary>
    string? OrgPrefix { get; set; }

    /// <summary>Gets or sets the connection the tenant's own data lives on; <see langword="null"/> when it has none.</summary>
    string? ConnectionName { get; set; }

    /// <summary>Gets or sets the primary brand color.</summary>
    string PrimaryColor { get; set; }

    /// <summary>Gets or sets the secondary brand color.</summary>
    string SecondaryColor { get; set; }

    /// <summary>Gets or sets the accent color.</summary>
    string AccentColor { get; set; }

    /// <summary>Gets or sets the page background color.</summary>
    string BackgroundColor { get; set; }

    /// <summary>Gets or sets the surface color.</summary>
    string SurfaceColor { get; set; }

    /// <summary>Gets or sets the overlay color.</summary>
    string OverlayColor { get; set; }

    /// <summary>Gets or sets the success color.</summary>
    string SuccessColor { get; set; }

    /// <summary>Gets or sets the warning color.</summary>
    string WarningColor { get; set; }

    /// <summary>Gets or sets the error color.</summary>
    string ErrorColor { get; set; }

    /// <summary>Gets or sets the information color.</summary>
    string InfoColor { get; set; }

    /// <summary>Gets or sets the main text color.</summary>
    string TextMainColor { get; set; }

    /// <summary>Gets or sets the muted text color.</summary>
    string TextMutedColor { get; set; }

    /// <summary>Gets or sets the URL of the tenant's logo.</summary>
    string? LogoUrl { get; set; }

    /// <summary>Gets or sets the URL of the tenant's favicon.</summary>
    string? FaviconUrl { get; set; }

    /// <summary>Gets or sets the URL of the tenant's own stylesheet.</summary>
    string? CustomCssUrl { get; set; }

    /// <summary>Gets or sets whether the dark theme is the tenant's default.</summary>
    bool DarkModeDefault { get; set; }

    /// <summary>Gets or sets the most users the tenant may have; <see langword="null"/> is no limit.</summary>
    int? MaxUsers { get; set; }

    /// <summary>Gets or sets the storage quota in bytes; <see langword="null"/> is no limit.</summary>
    long? StorageQuotaBytes { get; set; }

    /// <summary>Gets or sets the API requests allowed per minute; <see langword="null"/> is no limit.</summary>
    int? ApiRateLimitPerMinute { get; set; }
}
