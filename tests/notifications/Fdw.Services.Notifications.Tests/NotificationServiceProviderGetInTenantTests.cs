using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests;

/// <summary>Tests for <see cref="NotificationServiceProvider.GetInTenant"/> (FDW-10864): the channel its configuration provider chose within the tenant is the one that is built.</summary>
[Trait("Category", "Notifications")]
public sealed class NotificationServiceProviderGetInTenantTests
{
    private const string Implementation = "GetInTenantTestImplementation";
    private static readonly Guid Tenant = Guid.Parse("0a000000-0000-7000-8000-000000000001");

    private readonly NotificationServiceProvider _provider = new(NullLogger<NotificationServiceProvider>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheChannelOfTheTenantIsBuilt()
    {
        var configuration = new Mock<INotificationImplementationConfiguration>();
        configuration.SetupProperty(c => c.Name, "ops-hook");
        configuration.SetupProperty(c => c.Implementation, Implementation);
        var built = new Mock<IPlatformNotification>().Object;
        var implementation = new Mock<IImplementationServiceProvider<IPlatformNotification, INotificationImplementationConfiguration>>();
        implementation.Setup(i => i.Create(configuration.Object, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IPlatformNotification>.Success(built));
        Holds(GenericResult<INotificationImplementationConfiguration>.Success(configuration.Object));
        _provider.Register(Implementation, () => implementation.Object).IsSuccess.ShouldBeTrue();

        (await _provider.GetInTenant("ops-hook", Tenant, TestContext.Current.CancellationToken)).Value.ShouldBeSameAs(built);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARefusedNameIsPassedUp()
    {
        Holds(GenericResult<INotificationImplementationConfiguration>.Failure(new GenericMessage("not in the tenant")));

        var refused = await _provider.GetInTenant("ops-hook", Tenant, TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("not in the tenant");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AConfigurationProviderThatCannotLookWithinATenantIsAFailure()
    {
        _provider.Register(new Mock<IDomainConfigurationProvider<INotificationImplementationConfiguration>>().Object).IsSuccess.ShouldBeTrue();

        (await _provider.GetInTenant("ops-hook", Tenant, TestContext.Current.CancellationToken))
            .Code.ShouldBe(ServicesResultCodes.ByName("NoDomainConfigurationProvider"));
    }

    private void Holds(IGenericResult<INotificationImplementationConfiguration> answer)
    {
        var channels = new Mock<INotificationConfigurationProvider>();
        channels.Setup(c => c.GetInTenant("ops-hook", Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        _provider.Register(channels.Object).IsSuccess.ShouldBeTrue();
    }
}
