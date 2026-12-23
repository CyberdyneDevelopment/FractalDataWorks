using System.Collections.Generic;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Configuration;

namespace Fdw.Services.Multitenancy;

/// <summary>A tenant as the rest of the system reads it, made from its stored record and what its implementation means (FDW-9987).</summary>
public sealed class StoredTenant : TenantTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="StoredTenant"/> class.</summary>
    /// <param name="record">The tenant's stored record.</param>
    /// <param name="implementation">What the tenant is.</param>
    /// <param name="features">The features switched on for the tenant.</param>
    /// <param name="roles">The roles the tenant offers.</param>
    public StoredTenant(ITenantImplementationConfiguration record, ITenantImplementation implementation, IEnumerable<string> features, IReadOnlyList<string> roles)
        : base(
            record.Id, record.Name, record.Slug, ThemeOf(record), implementation.IsSelectable, implementation.Name, implementation.IsPermanent,
            record.OrgPrefix, record.ConnectionName, OptionsOf(record, features), roles, implementation.IsGlobal)
    {
        IsActive = record.IsActive;
    }

    private static TenantTheme ThemeOf(ITenantImplementationConfiguration record) => new()
    {
        PrimaryColor = record.PrimaryColor,
        SecondaryColor = record.SecondaryColor,
        AccentColor = record.AccentColor,
        BackgroundColor = record.BackgroundColor,
        SurfaceColor = record.SurfaceColor,
        OverlayColor = record.OverlayColor,
        SuccessColor = record.SuccessColor,
        WarningColor = record.WarningColor,
        ErrorColor = record.ErrorColor,
        InfoColor = record.InfoColor,
        TextMainColor = record.TextMainColor,
        TextMutedColor = record.TextMutedColor,
        LogoUrl = record.LogoUrl,
        FaviconUrl = record.FaviconUrl,
        CustomCssUrl = record.CustomCssUrl,
        DarkModeDefault = record.DarkModeDefault,
    };

    private static TenantOptions OptionsOf(ITenantImplementationConfiguration record, IEnumerable<string> features)
    {
        var options = new TenantOptions
        {
            MaxUsers = record.MaxUsers,
            StorageQuotaBytes = record.StorageQuotaBytes,
            ApiRateLimitPerMinute = record.ApiRateLimitPerMinute,
        };
        foreach (var feature in features)
            options.AddFeature(feature);

        return options;
    }
}
