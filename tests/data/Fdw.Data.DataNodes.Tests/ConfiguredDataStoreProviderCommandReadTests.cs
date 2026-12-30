using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Builders;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataNodes.Tests;

/// <summary>
/// The reads a command makes of its data store fill no descriptions (FDW-10476).
/// </summary>
public sealed class ConfiguredDataStoreProviderCommandReadTests
{
    private readonly Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> _configurations = new();

    private ConfiguredDataStoreProvider CreateSut()
        => new(new Mock<ILogger<ConfiguredDataStoreProvider>>().Object, _configurations.Object, new Mock<IDataStoreBuilderSelector>().Object);

    private void Answers(string name, Guid connectionId)
        => _configurations
            .Setup(p => p.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(
                new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = name, ConnectionId = connectionId }));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task ARunOfCommandsOnOneStoreReadsItsRowWithoutDescriptions()
    {
        Answers("Rig", Guid.NewGuid());
        var sut = CreateSut();

        for (var i = 0; i < 4; i++)
            (await sut.GetReference("Rig", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _configurations.Verify(
            p => p.Get("Rig", ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()),
            Times.Exactly(4));
        _configurations.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeToTheStoreIsSeenOnTheNextCommand()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var sut = CreateSut();

        Answers("Rig", first);
        var before = await sut.GetReference("Rig", TestContext.Current.CancellationToken);
        Answers("Rig", second);
        var after = await sut.GetReference("Rig", TestContext.Current.CancellationToken);

        before.ShouldHaveSucceeded().ConnectionId.ShouldBe(first);
        after.ShouldHaveSucceeded().ConnectionId.ShouldBe(second);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASecondCallerIsAnsweredByItsOwnReadAndNotByTheFirstCallers()
    {
        var sut = CreateSut();

        Answers("Rig", Guid.NewGuid());
        (await sut.GetReference("Rig", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        // The second caller cannot see the store: the read, made as that caller, finds none.
        _configurations
            .Setup(p => p.Get("Rig", ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.NoValue());
        var second = await sut.GetReference("Rig", TestContext.Current.CancellationToken);

        second.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task TheLookupByIdReadsTheRecordWithoutDescriptions()
    {
        var id = Guid.NewGuid();
        _configurations
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(
                new DataStoreImplementationConfiguration { Id = id, Name = "Rig" }));

        var name = await ConfiguredDataStoreProvider.NameOf(
            _configurations.Object, id, new Mock<ILogger<ConfiguredDataStoreProvider>>().Object, TestContext.Current.CancellationToken);

        name.ShouldHaveSucceeded().ShouldBe("Rig");
        _configurations.Verify(
            p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()),
            Times.Once);
        _configurations.VerifyNoOtherCalls();
    }
}
