using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>A stored transformation the unit does not find.</summary>
[Trait("Category", "RunContent")]
public sealed class TransformationStoredMemberNotFoundTests
{
    private static readonly Guid Trim = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private readonly Mock<IRunContentSaveGate> _saveGate = new(MockBehavior.Strict);

    private TransformationConfigurationProvider Provider()
        => new(
            NullLogger<TransformationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "transform", "Transformation",
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, _saveGate.Object);

    private static async Task<ConfigurationWriteScope> UnitWithoutRows()
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DomainConfiguration>>.Succeeded([]));
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.BeginTransaction("PlatformConfiguration", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));
        var begun = await ConfigurationWriteScope.Begin(
            gateway.Object, "PlatformConfiguration", NullLogger<TransformationStoredMemberNotFoundTests>.Instance, TestContext.Current.CancellationToken);
        begun.HasSucceeded(out var unit).ShouldBeTrue(begun.CurrentMessage);
        return unit.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AChangeOfATransformationTheUnitDoesNotFindFailsAndIsNotAdmitted()
    {
        var admitted = await Provider().AdmitsChange(
            new ConfigurationStoredMember(Trim, "trim", FilterTransformationConfiguration.ImplementationName),
            new FilterTransformationConfiguration { Id = Trim, Name = "trim", Implementation = FilterTransformationConfiguration.ImplementationName },
            await UnitWithoutRows(),
            TestContext.Current.CancellationToken);

        admitted.IsFailure.ShouldBeTrue();
        _saveGate.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeleteOfATransformationTheUnitDoesNotFindFailsAndIsNotAdmitted()
    {
        var admitted = await Provider().AdmitsDelete(
            new ConfigurationStoredMember(Trim, "trim", FilterTransformationConfiguration.ImplementationName),
            await UnitWithoutRows(),
            TestContext.Current.CancellationToken);

        admitted.IsFailure.ShouldBeTrue();
        _saveGate.VerifyNoOtherCalls();
    }
}
