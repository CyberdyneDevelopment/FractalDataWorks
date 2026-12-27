using Fdw.Results;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.Services.Scheduling;
using Fdw.Services.Scheduling.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>
/// FDW-10803: <see cref="SchedulerServiceProvider"/> reads the configuration it builds a service from without filling
/// members another domain supplies, so resolving a scheduler at a host's start costs no description query and needs no
/// DescriptionLanguage setting. Before, it read the configuration whole, which a scheduler host could not do when the
/// setting was absent.
/// </summary>
public sealed class SchedulerServiceProviderReadOptionsTests
{
    private const string Implementation = "ReadOptionsTestImplementation";

    [Fact]
    public async Task AServiceIsResolvedReadingTheConfigurationWithoutFilledMembers()
    {
        var configuration = new Mock<ISchedulerImplementationConfiguration>();
        configuration.SetupProperty(c => c.Name, "nightly");
        configuration.SetupProperty(c => c.Implementation, Implementation);

        var store = new Mock<IDomainConfigurationProvider<ISchedulerImplementationConfiguration>>();
        // Both overloads answer the same configuration, so the resolution succeeds whichever one the provider calls;
        // only the Verify tells a record-only read (the new 4-argument overload) from a filling one (the 2-argument).
        store
            .Setup(s => s.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ISchedulerImplementationConfiguration>.Success(configuration.Object));
        store
            .Setup(s => s.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ISchedulerImplementationConfiguration>.Success(configuration.Object));

        var service = new Mock<IFrameworkSchedulingService>().Object;
        var implementation = new Mock<IImplementationServiceProvider<IFrameworkSchedulingService, ISchedulerImplementationConfiguration>>();
        implementation
            .Setup(i => i.Create(It.IsAny<ISchedulerImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IFrameworkSchedulingService>.Success(service));

        var provider = new SchedulerServiceProvider(NullLogger<SchedulerServiceProvider>.Instance);
        provider.Register(store.Object).IsSuccess.ShouldBeTrue();
        provider.Register(Implementation, () => implementation.Object).IsSuccess.ShouldBeTrue();

        var result = await provider.Get("nightly", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        store.Verify(
            s => s.Get(
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.Is<ConfigurationReadOptions>(o => !o.FillsMembers),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
