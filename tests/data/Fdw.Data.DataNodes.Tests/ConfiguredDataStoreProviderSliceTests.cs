using System;
using System.Collections.Generic;
using System.Linq;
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
/// A container is got by reading the containers a command names and the ones their keys refer to, and no other (FDW-4328).
/// </summary>
public sealed class ConfiguredDataStoreProviderSliceTests
{
    private readonly Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> _configurations = new();
    private readonly Mock<IDataStoreBuilderSelector> _selector = new();

    private ConfiguredDataStoreProvider CreateSut()
    {
        _selector
            .Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(() => Result<IDataStoreBuilder>.Succeeded(new GenericDataStoreBuilder(FormatTypes.NotFound)));
        return new ConfiguredDataStoreProvider(new Mock<ILogger<ConfiguredDataStoreProvider>>().Object, _configurations.Object, _selector.Object);
    }

    // The id of the key a container is cited by: a foreign key states its target by this id and by nothing else (FDW-9984).
    private static Guid KeyIdOf(string container) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"Surrogate_{container}")));

    private static DataStoreImplementationConfiguration StoreHolding(string container, string? pointsAt)
    {
        var keys = new List<DataContainerKeyConfiguration>
        {
            new()
            {
                Id = KeyIdOf(container), Name = $"Surrogate_{container}", TypeId = "Surrogate",
                KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
            },
        };
        if (pointsAt is not null)
        {
            keys.Add(new DataContainerKeyConfiguration
            {
                Id = Guid.NewGuid(), Name = $"FK_{container}", TypeId = "Foreign", ReferencedKeyId = KeyIdOf(pointsAt),
                KeyFields = [new DataContainerKeyFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }],
            });
        }

        return new DataStoreImplementationConfiguration
        {
            ConnectionId = Guid.NewGuid(),
            Id = Guid.NewGuid(),
            Name = "Rig",
            Paths =
            [
                new DataPathConfiguration
                {
                    Id = Guid.NewGuid(),
                    Name = "dsperf",
                    PathValue = "dsperf",
                    Containers =
                    [
                        new DataContainerConfiguration
                        {
                            Id = Guid.NewGuid(), Name = container, TypeId = "Endpoint", Fields = [new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", Ordinal = 0 }], Keys = keys,
                        },
                    ],
                },
            ],
        };
    }

    private void Answers(string names, DataStoreImplementationConfiguration store)
        => _configurations
            .Setup(p => p.Get("Rig", ConfigurationLevels.WholeAggregate, It.Is<ChildNarrowing>(n => string.Join(",", n.Values) == names), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task TheNamedContainerIsReadThenTheOnesItsKeysReferToAndNoWholeStoreIsComposed()
    {
        Answers("A", StoreHolding("A", pointsAt: "B"));
        Answers(KeyIdOf("B").ToString(), StoreHolding("B", pointsAt: null));

        var result = await CreateSut().Get("Rig", "dsperf", "A", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Name.ShouldBe("A");
        resultValue.Keys.Single(key => key.KeyName == "FK_A").ReferencedContainer!.Name.ShouldBe("B");
        _configurations.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _configurations.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _configurations.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()), Times.Never);
        _configurations.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task AChainOfContainersIsFollowedOneKeyFarAndReadsNoOtherStore()
    {
        Answers("A", StoreHolding("A", pointsAt: "B"));
        Answers(KeyIdOf("B").ToString(), StoreHolding("B", pointsAt: "C"));

        var result = await CreateSut().Get("Rig", "dsperf", "A", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var container).ShouldBeTrue(result.CurrentMessage);
        container!.Keys.Single(key => key.KeyName == "FK_A").ReferencedContainer!.Name.ShouldBe("B");
        _configurations.Verify(p => p.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()), Times.Never);
        _configurations.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task AContainerThatPointsAtNoOtherIsReadOnce()
    {
        Answers("A", StoreHolding("A", pointsAt: null));

        var result = await CreateSut().Get("Rig", "dsperf", "A", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        _configurations.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AJoinedContainerIsNamedWithTheContainerTheCommandRunsOn()
    {
        Answers("A,C", StoreHolding("A", pointsAt: null));
        // The store holds no C, so the other data stores of its connection are read for it (FDW-9967); here there are none.
        _configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([]));

        var result = await CreateSut().Get("Rig", "dsperf", "A", ["C"], TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        _configurations.Verify(
            p => p.Get("Rig", ConfigurationLevels.WholeAggregate, It.Is<ChildNarrowing>(n => n.Values.SequenceEqual(new[] { "A", "C" })), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AContainerTheStoreDoesNotHoldIsNotFoundAndNothingIsSubstituted()
    {
        Answers("Missing", StoreHolding("A", pointsAt: null));

        var result = await CreateSut().Get("Rig", "dsperf", "Missing", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadThatBrokeKeepsItsOwnFailure()
    {
        _configurations
            .Setup(p => p.Get("Rig", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the configuration read broke")));

        var result = await CreateSut().Get("Rig", "dsperf", "A", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        FailureCategory.IsMissing(result).ShouldBeFalse();
        _selector.Verify(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger>()), Times.Never);
    }
}
