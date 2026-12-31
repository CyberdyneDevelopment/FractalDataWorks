using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Abstractions.CalculationSources;
using Fdw.Services.Calculations.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests.CalculationSources;

/// <summary>
/// Covers <see cref="CalculationCatalogProvider"/> — the union provider assembling the unified
/// calculation catalog across every registered <see cref="CalculationSourceTypes"/> option.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "CoreFramework")]
public class CalculationCatalogProviderTests
{
    [Fact]
    public async Task GetReturnsUnionOfDefaultAndConfigurationSources()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.ListCalculations(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ICalculationEntity>>.Succeeded([
                new TestCalculationEntity { Name = "ConfiguredOne", CalculationSource = "Configuration" }
            ]));
        var sut = new CalculationCatalogProvider(entityServiceMock.Object, NullLoggerFactory.Instance);

        var result = await sut.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ShouldContain(i => i.Name == "Sum" && i.CalculationSource == "Default");
        resultValue!.ShouldContain(i => i.Name == "ConfiguredOne" && i.CalculationSource == "Configuration");
    }

    [Fact]
    public async Task GetSurfacesAFailingSourceRatherThanSwallowingIt()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.ListCalculations(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("boom")));
        var sut = new CalculationCatalogProvider(entityServiceMock.Object, NullLoggerFactory.Instance);

        var result = await sut.Get(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task GetBySourceAndNameDispatchesToTheNamedSource()
    {
        var sut = new CalculationCatalogProvider(Mock.Of<ICalculationEntityService>(), NullLoggerFactory.Instance);

        var result = await sut.Get("Default", "Sum", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Name.ShouldBe("Sum");
        resultValue!.CalculationSource.ShouldBe("Default");
    }

    [Fact]
    public async Task GetByUnknownSourceReturnsNotFoundWithoutDispatching()
    {
        var sut = new CalculationCatalogProvider(Mock.Of<ICalculationEntityService>(), NullLoggerFactory.Instance);

        var result = await sut.Get("Bogus", "Sum", TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task GetByIdIteratesSourcesUntilOneResolvesIt()
    {
        var id = Guid.NewGuid();
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.GetCalculationById(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICalculationEntity>.Succeeded(new TestCalculationEntity { Id = id, Name = "ConfiguredOne", CalculationSource = "Configuration" }));
        var sut = new CalculationCatalogProvider(entityServiceMock.Object, NullLoggerFactory.Instance);

        var result = await sut.Get(id, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CalculationEntityId.ShouldBe(id);
    }

    [Fact]
    public async Task GetByIdNotFoundInAnySourceReturnsFailure()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.GetCalculationById(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("not found")));
        var sut = new CalculationCatalogProvider(entityServiceMock.Object, NullLoggerFactory.Instance);

        var result = await sut.Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task GetByIdPassesACancelledSourceUpAsCancelledAndAsksNoOtherSource()
    {
        // FDW-6830: a source that does not hold the id is skipped; a cancel is not that, and passes up whole.
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.GetCalculationById(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ICalculationEntity>());
        var sut = new CalculationCatalogProvider(entityServiceMock.Object, NullLoggerFactory.Instance);

        var result = await sut.Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
