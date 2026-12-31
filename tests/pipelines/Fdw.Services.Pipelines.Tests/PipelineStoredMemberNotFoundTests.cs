using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>A stored pipeline the unit does not find.</summary>
[Trait("Category", "RunContent")]
public sealed class PipelineStoredMemberNotFoundTests
{
    private static readonly ConfigurationStoredMember Stored = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), "nightly", "Graph");

    private readonly Mock<IRunContentSaveGate> _saveGate = new(MockBehavior.Strict);

    private PipelineServiceConfigurationProvider Provider()
    {
        var changeRight = new Mock<IPipelineChangeRight>(MockBehavior.Strict);
        changeRight
            .Setup(r => r.MayChange(Stored.Id, Stored.Name, It.IsAny<IReadOnlyCollection<string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        return new(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "pipe", "Pipeline",
            new UnavailablePlacement(), Mock.Of<IDescriptionWriter>(), Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>(), [], new UnavailableAppLinks(),
            changeRight.Object, _saveGate.Object);
    }

    private static async Task<ConfigurationWriteScope> UnitWithoutRows()
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<IEnumerable<PipelineDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<PipelineDomainConfiguration>>.Succeeded([]));
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.BeginTransaction("PlatformConfiguration", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));
        var begun = await ConfigurationWriteScope.Begin(
            gateway.Object, "PlatformConfiguration", NullLogger<PipelineStoredMemberNotFoundTests>.Instance, TestContext.Current.CancellationToken);
        begun.HasSucceeded(out var unit).ShouldBeTrue(begun.CurrentMessage);
        return unit.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AChangeOfAPipelineTheUnitDoesNotFindFailsAndIsNotAdmitted()
    {
        var admitted = await Provider().AdmitsChange(
            Stored, Mock.Of<IPipelineImplementationConfiguration>(p => p.Implementation == "Graph"), await UnitWithoutRows(), TestContext.Current.CancellationToken);

        admitted.IsFailure.ShouldBeTrue();
        _saveGate.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeleteOfAPipelineTheUnitDoesNotFindFailsAndIsNotAdmitted()
    {
        var admitted = await Provider().AdmitsDelete(Stored, await UnitWithoutRows(), TestContext.Current.CancellationToken);

        admitted.IsFailure.ShouldBeTrue();
        _saveGate.VerifyNoOtherCalls();
    }
}
