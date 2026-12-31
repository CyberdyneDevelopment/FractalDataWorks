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
/// Covers <see cref="ConfigurationCalculationSource"/> — the source that surfaces
/// <c>calc.CalculationEntity</c> rows written through <see cref="ICalculationEntityService"/>,
/// filtered to rows this source itself wrote (CalculationSource == "Configuration").
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "CoreFramework")]
public class ConfigurationCalculationSourceTests
{
    [Fact]
    public async Task ListKeepsOnlyEntitiesTaggedConfiguration()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.ListCalculations(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ICalculationEntity>>.Succeeded([
                new TestCalculationEntity { Name = "ConfiguredOne", CalculationSource = "Configuration" },
                new TestCalculationEntity { Name = "VendorOne", CalculationSource = "Vendor" }
            ]));
        var context = new CalculationSourceContext(entityServiceMock.Object, NullLoggerFactory.Instance);
        var sut = new ConfigurationCalculationSource();

        var result = await sut.List(context, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Count.ShouldBe(1);
        resultValue![0].Name.ShouldBe("ConfiguredOne");
        resultValue![0].CalculationSource.ShouldBe("Configuration");
        resultValue![0].CalculationEntityId.ShouldNotBeNull();
        resultValue![0].OperatorId.ShouldBeNull();
    }

    [Fact]
    public async Task ListPropagatesServiceFailure()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.ListCalculations(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("boom")));
        var context = new CalculationSourceContext(entityServiceMock.Object, NullLoggerFactory.Instance);
        var sut = new ConfigurationCalculationSource();

        var result = await sut.List(context, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldBe("boom");
    }

    [Fact]
    public async Task ResolveByNameNotOwnedByThisSourceReturnsFailure()
    {
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.GetCalculation("VendorOne", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICalculationEntity>.Succeeded(new TestCalculationEntity { Name = "VendorOne", CalculationSource = "Vendor" }));
        var context = new CalculationSourceContext(entityServiceMock.Object, NullLoggerFactory.Instance);
        var sut = new ConfigurationCalculationSource();

        var result = await sut.Resolve("VendorOne", context, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task ResolveByIdOwnedByThisSourceReturnsSuccess()
    {
        var id = Guid.NewGuid();
        var entityServiceMock = new Mock<ICalculationEntityService>();
        entityServiceMock.Setup(s => s.GetCalculationById(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICalculationEntity>.Succeeded(new TestCalculationEntity { Id = id, Name = "ConfiguredOne", CalculationSource = "Configuration" }));
        var context = new CalculationSourceContext(entityServiceMock.Object, NullLoggerFactory.Instance);
        var sut = new ConfigurationCalculationSource();

        var result = await sut.Resolve(id, context, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CalculationEntityId.ShouldBe(id);
    }
}
