using System;
using System.Linq.Expressions;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>
/// Refuses a tenant that cannot be used: no name, no slug, a color left out, or a limit that is not positive. No color has a default: a read never fills one in (FDW-3925).
/// </summary>
public sealed class TenantConfigurationValidator : FdwConfigurationValidator<ITenantImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="TenantConfigurationValidator"/> class.</summary>
    public TenantConfigurationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required").MaximumLength(200);
        RuleFor(x => x.Slug).NotEmpty().WithMessage("Slug is required").MaximumLength(100);
        Color(x => x.PrimaryColor);
        Color(x => x.SecondaryColor);
        Color(x => x.AccentColor);
        Color(x => x.BackgroundColor);
        Color(x => x.SurfaceColor);
        Color(x => x.OverlayColor);
        Color(x => x.SuccessColor);
        Color(x => x.WarningColor);
        Color(x => x.ErrorColor);
        Color(x => x.InfoColor);
        Color(x => x.TextMainColor);
        Color(x => x.TextMutedColor);
        RuleFor(x => x.MaxUsers).GreaterThan(0).WithMessage("MaxUsers must be greater than 0 when it is stated");
        RuleFor(x => x.StorageQuotaBytes).GreaterThan(0).WithMessage("StorageQuotaBytes must be greater than 0 when it is stated");
        RuleFor(x => x.ApiRateLimitPerMinute).GreaterThan(0).WithMessage("ApiRateLimitPerMinute must be greater than 0 when it is stated");
    }

    private void Color(Expression<Func<ITenantImplementationConfiguration, string>> color)
        => RuleFor(color).NotEmpty().WithMessage("{PropertyName} is required: a tenant holds its whole palette").MaximumLength(20);
}
