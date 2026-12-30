using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-6135: deleting a pipeline retires its offers, after its evaluations are released and before the pipeline itself goes; an offer that cannot be retired stops the delete, so a pipeline is never left
/// gone with offers still standing. The fakes state their answers: the configuration gateway holds no wait evaluation level, and every call the delete is not expected to make is a strict mock's failure.
/// </summary>
public sealed class DeletePipelineEndpointOffersTests
{
    private static readonly Guid PipelineId = Guid.Parse("44444444-0000-0000-0000-000000000004");

    private sealed class Probe(
        IPipelineConfigurationProvider provider, IConfigurationGatewayProvider gateways, IPipelineOfferService offers)
        : DeletePipelineEndpointBase<IPipelineImplementationConfiguration>(NullLogger<DeletePipelineEndpointBase<IPipelineImplementationConfiguration>>.Instance, provider, gateways, offers)
    {
        public Task<Result> Run(string name, CancellationToken ct) => Delete(new PipelineNameRequest { Name = name }, ct);

        public Task<Result<bool>> Exists(string name, CancellationToken ct) => CheckExistsForDelete(new PipelineNameRequest { Name = name }, ct);
    }

    private readonly Mock<IPipelineConfigurationProvider> _provider = new(MockBehavior.Strict);
    private readonly Mock<IPipelineOfferService> _offers = new(MockBehavior.Strict);
    private readonly List<string> _order = [];

    private Probe Sut()
    {
        var existing = new Mock<IPipelineImplementationConfiguration>();
        existing.SetupGet(e => e.Id).Returns(PipelineId);
        _provider.Setup(p => p.Get("Consolidate",ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(existing.Object));
        _provider.Setup(p => p.MayDelete(existing.Object, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _provider.Setup(p => p.Delete(PipelineId, It.IsAny<CancellationToken>())).Returns(() =>
        {
            _order.Add("delete");
            return Task.FromResult<Result>(Result.Succeeded());
        });
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<WaitEvaluationLevelRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<WaitEvaluationLevelRecord>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new Probe(_provider.Object, gateways.Object, _offers.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task DeletingAPipelineRetiresItsOffersBeforeThePipelineGoes()
    {
        _offers.Setup(o => o.RemoveAll(PipelineId, It.IsAny<CancellationToken>())).Returns(() =>
        {
            _order.Add("offers");
            return Task.FromResult<Result>(Result.Succeeded());
        });

        var deleted = await Sut().Run("Consolidate", TestContext.Current.CancellationToken);

        deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        _order.ShouldBe(["offers", "delete"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task OffersThatCannotBeRetiredStopTheDeleteAndThePipelineStays()
    {
        _offers.Setup(o => o.RemoveAll(PipelineId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the store is down")));

        var deleted = await Sut().Run("Consolidate", TestContext.Current.CancellationToken);

        deleted.IsFailure.ShouldBeTrue();
        _order.ShouldBeEmpty();
    }

    // FDW-7144: a read that failed is the read's own failure, passed up whole; it is not "no pipeline", so nothing is released, retired or answered 404.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailedReadStopsTheDeleteAndIsNotAnsweredAsNoPipeline()
    {
        _provider.Setup(p => p.Get("Consolidate", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the store is down")));
        var sut = new Probe(_provider.Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, _offers.Object);

        var exists = await sut.Exists("Consolidate", TestContext.Current.CancellationToken);
        var deleted = await sut.Run("Consolidate", TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
        deleted.IsFailure.ShouldBeTrue();
        deleted.CurrentMessage.ShouldBe("the store is down");
        _order.ShouldBeEmpty();
    }
}
