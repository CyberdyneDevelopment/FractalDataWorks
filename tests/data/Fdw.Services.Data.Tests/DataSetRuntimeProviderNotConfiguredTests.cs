using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-3630: the domain provider answers a data set that is not configured with a success that holds nothing. The runtime provider turns that into DataSetNotFound; it used to hand the
/// nothing to the builder, which threw.
/// </summary>
public sealed class DataSetRuntimeProviderNotConfiguredTests
{
    private static DataSetRuntimeProvider Over(Mock<IDataSetConfigurationProvider> configuration)
        => new(configuration.Object, new Mock<IDataSetBuilder>().Object, NullLogger<DataSetRuntimeProvider>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets")]
    public async Task ANameNobodyConfiguredIsDataSetNotFound()
    {
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration.Setup(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.NoValue());

        var result = await Over(configuration).Get("Sales", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FailureReason().Code.ShouldBe(DataServiceResultCodes.ByName("DataSetNotFound").Code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets")]
    public async Task AnIdNobodyConfiguredIsDataSetNotFound()
    {
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration.Setup(c => c.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.NoValue());

        var result = await Over(configuration).Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FailureReason().Code.ShouldBe(DataServiceResultCodes.ByName("DataSetNotFound").Code);
    }

    // FDW-10708: the list answers the data sets that build, and says which ones it leaves out and why.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets")]
    public async Task TheListCarriesAMessageForEachDataSetItLeavesOut()
    {
        var unconfigured = Mock.Of<IDataSetImplementationConfiguration>(c => c.Name == "Sales" && c.Implementation == "Simple");
        var unbuilt = Mock.Of<IDataSetImplementationConfiguration>(c => c.Name == "Orders" && c.Implementation == "Compound");
        IReadOnlyList<IDataSetImplementationConfiguration> all = [unconfigured, unbuilt];
        var configuration = new Mock<IDataSetConfigurationProvider>();
        configuration.Setup(c => c.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded(all));
        var builder = new Mock<IDataSetBuilder>();
        builder.Setup(b => b.Configure(unconfigured)).Returns(Failure.From(new GenericMessage("no such type")));
        builder.Setup(b => b.Configure(unbuilt)).Returns(Result.Succeeded());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync((Result<IDataSet>)Failure.From(new GenericMessage("no store")));

        var result = await new DataSetRuntimeProvider(configuration.Object, builder.Object, NullLogger<DataSetRuntimeProvider>.Instance)
            .Get(TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBeEmpty();
        result.Messages.OfType<LeftOutListMemberMessage>().Select(message => (message.Member.Name, message.Member.Message))
            .ShouldBe([("Sales", "no such type"), ("Orders", "no store")]);
    }
}
