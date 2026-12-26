using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataNodes.Tests;

/// <summary>
/// Tests for <see cref="ConfiguredDataStoreProvider"/> — the pure, gateway-free DataStore provider
/// that resolves stores from an injected <see cref="IServiceConfigurationProvider{TConfig}"/> and
/// dispatches transport builds through an injected <see cref="IDataStoreBuilderSelector"/>.
/// </summary>
public sealed class ConfiguredDataStoreProviderTests
{
    private readonly Mock<ILogger<ConfiguredDataStoreProvider>> _logger = new();
    private readonly Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> _configurationProvider = new();
    private readonly Mock<IDataStoreBuilderSelector> _builderSelector = new();

    private ConfiguredDataStoreProvider CreateSut()
        => new(_logger.Object, _configurationProvider.Object, _builderSelector.Object);

    // ====================================================================
    // Constructor null-guards
    // ====================================================================

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CtorAcceptsNullLoggerAndFallsBackToNullLogger()
    {
        // Act
        var sut = new ConfiguredDataStoreProvider(null, _configurationProvider.Object, _builderSelector.Object);

        // Assert
        sut.ShouldNotBeNull();
    }

    // ====================================================================
    // Get(string name) — fail-loud validation
    // ====================================================================

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenNameIsNullOrWhitespace(string? name)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.Get(name!, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _configurationProvider.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenConfigurationProviderFails()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("not found")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _builderSelector.Verify(
            s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByNameKeepsTheCauseOfAReadThatBrokeAndDoesNotAnswerStoreNotFound()
    {
        // Why: a caller that asks whether a store is the host's (the ETL gateway's guard) must tell a store that does not exist from a lookup that
        // failed; folding the second into StoreNotFound read a broken lookup as a negative answer (FDW-4281).
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("the configuration read broke")));
        var sut = CreateSut();

        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read broke");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByNameAnswersStoreNotFoundInTheMissingCategoryForAStoreThatDoesNotExist()
    {
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(default!));
        var sut = CreateSut();

        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenConfigurationProviderReturnsNullValue()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(null!));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _builderSelector.Verify(
            s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenSelectorFails()
    {
        // Arrange
        var cfg = new DataStoreImplementationConfiguration { Name = "Store1" };
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Failure(new GenericMessage("no builder")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenConfigureFailsAndBuildIsNeverCalled()
    {
        // Arrange
        var cfg = new DataStoreImplementationConfiguration { Name = "Store1" };
        var builder = new Mock<IDataStoreBuilder>();
        builder
            .Setup(b => b.Configure(It.IsAny<IGenericConfiguration>()))
            .Returns(GenericResult.Failure(new GenericMessage("bad config")));
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        builder.Verify(b => b.Build(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsSuccessWithBuiltStoreWhenPipelineSucceeds()
    {
        // Arrange
        var cfg = new DataStoreImplementationConfiguration { Name = "Store1" };
        var builtStore = new Mock<IDataStore>().Object;
        var builder = new Mock<IDataStoreBuilder>();
        builder
            .Setup(b => b.Configure(It.IsAny<IGenericConfiguration>()))
            .Returns(GenericResult.Success());
        builder
            .Setup(b => b.Build(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStore>.Success(builtStore));
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(builtStore);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByNameReturnsFailureWhenBuildFails()
    {
        // Arrange
        var cfg = new DataStoreImplementationConfiguration { Name = "Store1" };
        var builder = new Mock<IDataStoreBuilder>();
        builder
            .Setup(b => b.Configure(It.IsAny<IGenericConfiguration>()))
            .Returns(GenericResult.Success());
        builder
            .Setup(b => b.Build(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStore>.Failure(new GenericMessage("build failed")));
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    // ====================================================================
    // Get(Guid id)
    // ====================================================================

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByIdReturnsFailureWhenConfigurationProviderFails()
    {
        // Arrange
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("not found")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _configurationProvider.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByIdReturnsFailureWhenConfigurationProviderReturnsNullValue()
    {
        // Arrange
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(null!));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByIdReturnsFailureWhenResolvedConfigurationHasWhitespaceName()
    {
        // Arrange
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(new DataStoreImplementationConfiguration { Id = id, Name = "   " }));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _configurationProvider.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByIdDelegatesToGetByNameWhenResolvedConfigurationHasName()
    {
        // Arrange
        var id = Guid.NewGuid();
        var cfg = new DataStoreImplementationConfiguration { Id = id, Name = "Store1" };
        var builtStore = new Mock<IDataStore>().Object;
        var builder = new Mock<IDataStoreBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(GenericResult.Success());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDataStore>.Success(builtStore));
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(builtStore);
        _configurationProvider.Verify(p => p.Get("Store1", It.IsAny<CancellationToken>()), Times.Once);
    }

    // ====================================================================
    // Get() — all DataStores
    // ====================================================================

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllReturnsFailureWhenConfigurationProviderFails()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Failure(new GenericMessage("load failed")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        _builderSelector.Verify(
            s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllReturnsSuccessWithEmptyListWhenNoConfigurationsExist()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Success([]));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllSkipsShallowConfigurationsWithWhitespaceName()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Success(
                [new DataStoreImplementationConfiguration { Name = "   " }]));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
        _configurationProvider.Verify(
            p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllComposesEachStoreByItsId()
    {
        // Arrange
        var shallow = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = "StoreA" };
        var composed = new DataStoreImplementationConfiguration { Name = "StoreA", Description = "composed" };
        var builtStore = new Mock<IDataStore>().Object;
        var builder = new Mock<IDataStoreBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(GenericResult.Success());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDataStore>.Success(builtStore));
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Success([shallow]));
        _configurationProvider
            .Setup(p => p.Get(shallow.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(composed));
        _builderSelector
            .Setup(s => s.Select(composed, It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldNotBeNull();
        result.Value.Count.ShouldBe(1);
        result.Value[0].ShouldBeSameAs(builtStore);
        _builderSelector.Verify(s => s.Select(composed, It.IsAny<ILogger>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllFailsWhenAStoreCannotBeRead()
    {
        // Arrange
        var shallow = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = "StoreA" };
        var builtStore = new Mock<IDataStore>().Object;
        var builder = new Mock<IDataStoreBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(GenericResult.Success());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDataStore>.Success(builtStore));
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Success([shallow]));
        _configurationProvider
            .Setup(p => p.Get(shallow.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("composed fetch failed")));
        _builderSelector
            .Setup(s => s.Select(shallow, It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages.ShouldContain(message => message.Message == "composed fetch failed");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("StoreA");
        _builderSelector.Verify(s => s.Select(shallow, It.IsAny<ILogger>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetAllExcludesStoresWhoseBuildFailsButStillReturnsSuccess()
    {
        // Arrange
        var shallow = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = "StoreA" };
        _configurationProvider
            .Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreImplementationConfiguration>>.Success([shallow]));
        _configurationProvider
            .Setup(p => p.Get(shallow.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(shallow));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Failure(new GenericMessage("no builder")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
    }

    // ====================================================================
    // Get(dataStoreName, pathName) — dot-walk
    // ====================================================================

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetPathReturnsFailureWhenStoreLookupFails()
    {
        // Arrange
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("not found")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "Path1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetPathReturnsSuccessWhenPathFoundOnBuiltStore()
    {
        // Arrange
        var pathMock = new Mock<IDataNodePath>().Object;
        var storeMock = new Mock<IDataStore>();
        storeMock.Setup(s => s.Path("Path1")).Returns(GenericResult<IDataNodePath>.Success(pathMock));
        SetupSuccessfulBuild("Store1", storeMock.Object);
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "Path1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(pathMock);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetPathReturnsFailureWhenPathNotFoundOnBuiltStore()
    {
        // Arrange
        var storeMock = new Mock<IDataStore>();
        storeMock
            .Setup(s => s.Path("MissingPath"))
            .Returns(GenericResult<IDataNodePath>.Failure(new GenericMessage("path not found")));
        SetupSuccessfulBuild("Store1", storeMock.Object);
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "MissingPath", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    // ====================================================================
    // Get(dataStoreName, pathName, containerName) — dot-walk
    // ====================================================================

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetContainerReturnsFailureWhenPathLookupFails()
    {
        // Arrange
        // FDW-4328: a container is got by reading the containers named, not by building the store.
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(new GenericMessage("not found")));
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "Path1", "Container1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetContainerReturnsSuccessWhenContainerFoundOnResolvedPath()
    {
        // Arrange
        var containerMock = new Mock<IDataContainer>().Object;
        var pathMock = new Mock<IDataNodePath>();
        pathMock.Setup(p => p.Container("Container1")).Returns(GenericResult<IDataContainer>.Success(containerMock));
        var storeMock = new Mock<IDataStore>();
        storeMock.Setup(s => s.Path("Path1")).Returns(GenericResult<IDataNodePath>.Success(pathMock.Object));
        SetupSuccessfulBuild("Store1", storeMock.Object);
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "Path1", "Container1", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(containerMock);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task GetContainerReturnsFailureWhenContainerNotFoundOnResolvedPath()
    {
        // Arrange
        var pathMock = new Mock<IDataNodePath>();
        pathMock
            .Setup(p => p.Container("MissingContainer"))
            .Returns(GenericResult<IDataContainer>.Failure(new GenericMessage("container not found")));
        var storeMock = new Mock<IDataStore>();
        storeMock.Setup(s => s.Path("Path1")).Returns(GenericResult<IDataNodePath>.Success(pathMock.Object));
        SetupSuccessfulBuild("Store1", storeMock.Object);
        var sut = CreateSut();

        // Act
        var result = await sut.Get("Store1", "Path1", "MissingContainer", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    // ====================================================================
    // Test helpers
    // ====================================================================

    private void SetupSuccessfulBuild(string storeName, IDataStore builtStore)
    {
        var cfg = new DataStoreImplementationConfiguration { Name = storeName };
        var builder = new Mock<IDataStoreBuilder>();
        builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(GenericResult.Success());
        builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDataStore>.Success(builtStore));
        _configurationProvider
            .Setup(p => p.Get(storeName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));

        // The read of a container composes only the containers named (FDW-4328).
        _configurationProvider
            .Setup(p => p.Get(storeName, It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(cfg));
        _builderSelector
            .Setup(s => s.Select(It.IsAny<DataStoreImplementationConfiguration>(), It.IsAny<ILogger>()))
            .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));
    }

    // ====================================================================
    // A read that failed is not "not found": Get(string) and Get(Guid) answer alike (FDW-5875)
    // ====================================================================

    private static GenericMessage CodedFailure(string? code)
        => code is null
            ? new GenericMessage("the configuration read failed")
            : new GenericMessage(MessageSeverity.Error, "the configuration read failed", code);

    [Theory]
    [InlineData(null)]
    [InlineData("TST-70001")]
    [InlineData("TST-80001")]
    [InlineData("TST-100001")]
    [InlineData("TST-110001")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByIdKeepsTheCauseOfAFailedReadOfAnyKindAndDoesNotAnswerStoreNotFound(string? code)
    {
        // Why: a dependency that is down (7), a transient failure (8), a denial (10) and a timeout (11) are not "no such store"; Get(string) passes them up
        // (FDW-4281) and Get(Guid) answered them all as StoreByIdNotFound (FDW-5875).
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(CodedFailure(code)));
        var sut = CreateSut();

        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read failed");
        _configurationProvider.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("TST-70001")]
    [InlineData("TST-80001")]
    [InlineData("TST-100001")]
    [InlineData("TST-110001")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByNameKeepsTheCauseOfAFailedReadOfAnyKindAndDoesNotAnswerStoreNotFound(string? code)
    {
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(CodedFailure(code)));
        var sut = CreateSut();

        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read failed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByIdAnswersStoreByIdNotFoundInTheMissingCategoryForAStoreThatDoesNotExist()
    {
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(default!));
        var sut = CreateSut();

        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByIdAnswersTheMissingCategoryWhenTheReadItselfFailedAsMissing()
    {
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(CodedFailure("TST-31100")));
        var sut = CreateSut();

        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task GetByNameAnswersTheMissingCategoryWhenTheReadItselfFailedAsMissing()
    {
        _configurationProvider
            .Setup(p => p.Get("Store1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Failure(CodedFailure("TST-31100")));
        var sut = CreateSut();

        var result = await sut.Get("Store1", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task GetByIdAnswersARowWithoutANameAsAConfigurationFaultAndNotAsMissing(string name)
    {
        // Why: the row is there. Reporting it as "not found" sends a caller looking for a store that exists; a row that cannot be used is a
        // configuration fault (band 6) and says so.
        var id = Guid.NewGuid();
        _configurationProvider
            .Setup(p => p.Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreImplementationConfiguration>.Success(new DataStoreImplementationConfiguration { Id = id, Name = name }));
        var sut = CreateSut();

        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeFalse();
        FailureCategory.Of(result).ShouldNotBeNull().Id.ShouldBe(6);
        _configurationProvider.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
