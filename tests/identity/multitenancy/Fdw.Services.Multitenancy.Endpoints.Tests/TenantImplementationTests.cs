using System;
using System.Linq;
using System.Reflection;
using Shouldly;
using Xunit;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>FDW-9986: what a tenant is, is its implementation. Each carries the meaning of the flags every tenant row stored before.</summary>
[Trait("Category", "Security")]
[Trait("Priority", "P0")]
public sealed class TenantImplementationTests
{
    [Theory]
    [InlineData("Global", true, true)]
    [InlineData("Normal", false, true)]
    [InlineData("System", false, false)]
    public void EachImplementationSaysWhetherItIsTheHomeTenantAndWhetherAUserMaySwitchIntoIt(string name, bool isGlobal, bool isSelectable)
    {
        var implementation = TenantTypes.ByName(name);

        implementation.ShouldNotBeSameAs(TenantTypes.NotFound);
        implementation.IsGlobal.ShouldBe(isGlobal);
        implementation.IsSelectable.ShouldBe(isSelectable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sql")]
    public void ANameThatIsNoImplementationIsNotFoundAndNoneIsAssumed(string name)
        => TenantTypes.ByName(name).ShouldBeSameAs(TenantTypes.NotFound);

    [Fact]
    public void OnlyOneImplementationIsTheHomeTenant()
        => TenantTypes.All().Values.Count(implementation => implementation.IsGlobal).ShouldBe(1);

    [Fact]
    public void ATypeOfAnotherPackageHasNoWayToSayItIsTheHomeTenant()
        => typeof(TenantType).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(constructor => constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly)
            .SelectMany(constructor => constructor.GetParameters())
            .ShouldAllBe(parameter => parameter.Name != "isGlobal");

    [Fact]
    public void ATenantWithItsWholePaletteIsAccepted()
        => new TenantConfigurationValidator().Validate(Tenant()).IsValid.ShouldBeTrue();

    [Fact]
    public void ATenantThatLeavesOutAColorIsRefusedAndNoneIsFilledIn()
    {
        var tenant = Tenant();
        tenant.OverlayColor = string.Empty;

        var result = new TenantConfigurationValidator().Validate(tenant);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldHaveSingleItem().PropertyName.ShouldBe(nameof(tenant.OverlayColor));
    }

    [Fact]
    public void ATenantWithoutANameOrASlugIsRefused()
    {
        var tenant = Tenant();
        tenant.Name = string.Empty;
        tenant.Slug = string.Empty;

        new TenantConfigurationValidator().Validate(tenant).Errors.Select(error => error.PropertyName).Distinct(StringComparer.Ordinal)
            .ShouldBe([nameof(tenant.Name), nameof(tenant.Slug)], ignoreOrder: true);
    }

    [Fact]
    public void ALimitThatIsNotPositiveIsRefusedAndOneLeftOutIsNoLimit()
    {
        var tenant = Tenant();
        new TenantConfigurationValidator().Validate(tenant).IsValid.ShouldBeTrue();

        tenant.MaxUsers = 0;

        new TenantConfigurationValidator().Validate(tenant).Errors.ShouldHaveSingleItem().PropertyName.ShouldBe(nameof(tenant.MaxUsers));
    }

    private static NormalTenantConfiguration Tenant() => new()
    {
        Name = "AFC Conference",
        Slug = "afc",
        IsActive = true,
        PrimaryColor = "221 83% 53%",
        SecondaryColor = "215 16% 47%",
        AccentColor = "262 83% 58%",
        BackgroundColor = "222 47% 11%",
        SurfaceColor = "217 33% 17%",
        OverlayColor = "215 28% 23%",
        SuccessColor = "142 71% 45%",
        WarningColor = "38 92% 50%",
        ErrorColor = "0 84% 60%",
        InfoColor = "199 89% 48%",
        TextMainColor = "210 40% 98%",
        TextMutedColor = "215 20% 65%",
        DarkModeDefault = true,
    };
}
