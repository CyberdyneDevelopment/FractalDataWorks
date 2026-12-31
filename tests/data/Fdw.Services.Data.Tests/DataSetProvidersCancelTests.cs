using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7025: a cancel the configuration read or the builder answers to the data set providers comes back from their public methods as that cancel: not a
/// failure of the data set that was asked for, not a "not found", and not a shorter list of data sets.
/// </summary>
public sealed class DataSetProvidersCancelTests
{
    private static Result<T> Cancel<T>() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static Mock<IDataSetConfigurationProvider> ConfigurationsThatCancel()
    {
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration.Setup(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataSetImplementationConfiguration>());
        configuration.Setup(c => c.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataSetImplementationConfiguration>());
        configuration.Setup(c => c.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IReadOnlyList<IDataSetImplementationConfiguration>>());
        return configuration;
    }

    private static DataSetProvider Provider() => new(NullLogger<DataSetProvider>.Instance, ConfigurationsThatCancel().Object);

    private static DataSetRuntimeProvider Runtime(IDataSetBuilder? builder = null, IDataSetConfigurationProvider? configuration = null) =>
        new(configuration ?? ConfigurationsThatCancel().Object, builder ?? new Mock<IDataSetBuilder>().Object, NullLogger<DataSetRuntimeProvider>.Instance);

    [Fact]
    public async Task ProviderGetByNamePassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider().Get("Sales", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task ProviderGetByIdPassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider().Get(Guid.NewGuid(), TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task ProviderGetAllPassesUpACancelledRead() =>
        ShouldBeTheCancel((await Provider().Get(TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RuntimeGetByNamePassesUpACancelledRead() =>
        ShouldBeTheCancel((await Runtime().Get("Sales", TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RuntimeGetByIdPassesUpACancelledRead() =>
        ShouldBeTheCancel((await Runtime().Get(Guid.NewGuid(), TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RuntimeGetAllPassesUpACancelledRead() =>
        ShouldBeTheCancel((await Runtime().Get(TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RuntimeGetAllPassesUpACancelledBuildInsteadOfAnsweringAShorterList()
    {
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration
            .Setup(c => c.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded([new Mock<IDataSetImplementationConfiguration>().Object]));
        var builder = new Mock<IDataSetBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IDataSetImplementationConfiguration>())).Returns(Result.Succeeded());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataSet>());

        ShouldBeTheCancel((await Runtime(builder.Object, configuration.Object).Get(TestContext.Current.CancellationToken)).WithoutValue());
    }

    // FDW-7070: a build that answers a cancel with no message of its own is passed up as that cancel, by name and by id.
    private static (Mock<IDataSetBuilder> Builder, Mock<IDataSetConfigurationProvider> Configuration) CancelledBuild()
    {
        var found = new Mock<IDataSetImplementationConfiguration>();
        found.SetupGet(d => d.Name).Returns("Sales");
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration.Setup(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(found.Object));
        configuration.Setup(c => c.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(found.Object));
        var builder = new Mock<IDataSetBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IDataSetImplementationConfiguration>())).Returns(Result.Succeeded());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataSet>());
        return (builder, configuration);
    }

    [Fact]
    public async Task RuntimeGetByNamePassesUpACancelledBuild()
    {
        var (builder, configuration) = CancelledBuild();

        ShouldBeTheCancel((await Runtime(builder.Object, configuration.Object).Get("Sales", TestContext.Current.CancellationToken)).WithoutValue());
    }

    [Fact]
    public async Task RuntimeGetByIdPassesUpACancelledBuild()
    {
        var (builder, configuration) = CancelledBuild();

        ShouldBeTheCancel((await Runtime(builder.Object, configuration.Object).Get(Guid.NewGuid(), TestContext.Current.CancellationToken)).WithoutValue());
    }
}
