using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>FDW-10906: under a system context of a tenant, a scheduler is read by name among the tenant's own and the shared ones. Its configuration carries no tenant.</summary>
[Trait("Category", "DataIntegrity")]
public sealed class SystemContextSchedulerTests
{
    private const string Kind = "WithoutATenant";
    private const string Name = "Main";

    private static readonly Guid Acme = Guid.Parse("10906000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10906000-0000-0000-0000-0000000000b2");
    private static readonly Guid Scheduler = Guid.Parse("10906000-0000-0000-0000-000000000003");

    public static TheoryData<Guid> ReadableTenants => new() { Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant };

    [Theory]
    [MemberData(nameof(ReadableTenants))]
    [Trait("Priority", "P0")]
    public async Task ASchedulerOfTheTenantOrOfASharedOneIsFound(Guid holder)
    {
        var read = await Schedulers(holder).Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(Scheduler);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASchedulerOfAnotherTenantIsNotFound()
    {
        var read = await Schedulers(Beta).Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    private static SchedulerConfigurationProvider Schedulers(Guid holder)
    {
        var rows = TenantRows<DomainConfiguration>.UnderASystemContextOf(
            Acme, "Scheduler", (new DomainConfiguration { Id = Scheduler, Name = Name, Domain = "Scheduler", Implementation = Kind }, holder));

        var implementation = new Mock<IImplementationConfigurationProvider<ISchedulerImplementationConfiguration>>();
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) =>
            {
                var scheduler = new Mock<ISchedulerImplementationConfiguration>();
                scheduler.SetupAllProperties();
                scheduler.Object.Id = id;
                return GenericResult<ISchedulerImplementationConfiguration>.Success(scheduler.Object);
            });

        var provider = new SchedulerConfigurationProvider(
            NullLogger<SchedulerConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "Scheduler");
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}
