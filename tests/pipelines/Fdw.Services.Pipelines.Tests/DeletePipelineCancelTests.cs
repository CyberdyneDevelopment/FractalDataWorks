using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// FDW-7144: a cancelled read in the pipeline delete's existence check is answered as the cancel (HTTP 499), never as the not-found (404) it used to be read as.
/// </summary>
public sealed class DeletePipelineCancelTests
{
    private sealed class DeleteProbe(IPipelineConfigurationProvider provider, IConfigurationGatewayProvider gateways, IPipelineOfferService offers)
        : DeletePipelineEndpointBase<IPipelineImplementationConfiguration>(
            NullLogger<DeletePipelineEndpointBase<IPipelineImplementationConfiguration>>.Instance, provider, gateways, offers);

    [Fact]
    public async Task DeletingAPipelineWhoseExistenceReadWasCancelledAnswers499AndDeletesNothing()
    {
        var provider = new Mock<IPipelineConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("nightly-load", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IPipelineImplementationConfiguration>());
        var endpoint = Factory.Create<DeleteProbe>(provider.Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, new Mock<IPipelineOfferService>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new PipelineNameRequest { Name = "nightly-load" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}
