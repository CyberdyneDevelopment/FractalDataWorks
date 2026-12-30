using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataNodes.Tests;

/// <summary>
/// FDW-7025: a cancel the configuration read answers to the configured data store provider comes back from its public methods as that cancel: not "no such store",
/// not another failure, and not a list with the store left out.
/// </summary>
public sealed class ConfiguredDataStoreProviderCancelTests
{
    private static Result<T> Cancel<T>() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static ConfiguredDataStoreProvider Provider(Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> configurations)
        => new(new Mock<ILogger<ConfiguredDataStoreProvider>>().Object, configurations.Object, new Mock<IDataStoreBuilderSelector>().Object);

    private static Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> ConfigurationsThatCancel()
    {
        var configurations = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        configurations.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataStoreImplementationConfiguration>());
        configurations.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataStoreImplementationConfiguration>());
        configurations
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancel<IDataStoreImplementationConfiguration>());
        configurations.Setup(p => p.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IReadOnlyList<IDataStoreImplementationConfiguration>>());
        return configurations;
    }

    [Fact]
    public async Task GetByNamePassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider(ConfigurationsThatCancel()).Get("Warehouse", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task GetReferencePassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider(ConfigurationsThatCancel()).GetReference("Warehouse", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task GetAllPassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider(ConfigurationsThatCancel()).Get(TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task GetAllPassesUpACancelledComposeInsteadOfLeavingTheStoreOut()
    {
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.SetupGet(s => s.Name).Returns("Warehouse");
        var configurations = ConfigurationsThatCancel();
        configurations
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([store.Object]));

        ShouldBeTheCancel((await Provider(configurations).Get(TestContext.Current.CancellationToken)).WithoutValue());
    }
}
