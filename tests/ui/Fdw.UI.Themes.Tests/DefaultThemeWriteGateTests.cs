using System;
using System.Collections.Generic;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.UI.Themes.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.UI.Themes.Tests;

/// <summary>
/// FDW-8232: the default theme is one for the whole server, so setting it (and any write that keeps a theme the default) is admitted only from a caller
/// acting in the global tenant or a system context working for no tenant. Any other theme write is the tenant's, unchanged.
/// </summary>
public sealed class DefaultThemeWriteGateTests
{
    private static readonly Guid NamedTenant = Guid.CreateVersion7();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Themes.FDW8232")]
    public async System.Threading.Tasks.Task SettingTheDefaultFromANamedTenantIsRefusedWithItsCodeBeforeAnythingIsRead()
    {
        // The gateway is strict and set up for nothing: SetDefault reads every theme first, so a refusal after that read would fail on the call.
        var provider = Provider(Caller(globalTenant: false, tenant: NamedTenant));

        var set = await provider.SetDefault("Dark", TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.Messages[^1].Code.ShouldBe("THEMES-102951");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Themes.FDW8232")]
    [InlineData(true, false, true)]    // the default theme, written from the global tenant
    [InlineData(true, true, false)]    // the default theme, written from a named tenant
    [InlineData(false, true, true)]    // a theme that is not the default, from a named tenant: the tenant's own rules apply
    public void OnlyTheGlobalTenantWritesTheDefaultTheme(bool isDefault, bool fromANamedTenant, bool admitted)
    {
        var provider = Provider(Caller(globalTenant: !fromANamedTenant, tenant: fromANamedTenant ? NamedTenant : null));

        provider.Admits(new ThemeImplementationConfiguration { Name = "Dark", IsDefault = isDefault }).IsSuccess.ShouldBe(admitted);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Themes.FDW8232")]
    public void AProviderBuiltWithoutTheAccessorRefusesADefaultWriteNeverLetsOneThrough()
    {
        var provider = new ThemeConfigurationProvider(
            NullLogger<ThemeConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "Theme", new Mock<IDescriptionWriter>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object);

        var admitted = provider.Admits(new ThemeImplementationConfiguration { Name = "Dark", IsDefault = true });

        admitted.IsFailure.ShouldBeTrue();
        admitted.Messages[^1].Code.ShouldBe("THEMES-60389");
    }

    private static ThemeConfigurationProvider Provider(IAuthenticationContext caller)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller);
        return new ThemeConfigurationProvider(
            NullLogger<ThemeConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "Theme", new Mock<IDescriptionWriter>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, accessor.Object);
    }

    private static IAuthenticationContext Caller(bool globalTenant, Guid? tenant)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal);
        if (globalTenant)
            claims["globalTenant"] = "true";

        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.Claims).Returns(claims);
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        return caller.Object;
    }
}
