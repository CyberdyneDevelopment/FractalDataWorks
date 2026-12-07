using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// Tests for the read at the start of <see cref="UpdateGraphEndpointBase"/>'s update (FDW-8952): a pipeline that is not there answers ConfigurationNotFound,
/// and a read that failed is passed up with its own code, never answered as not found.
/// </summary>
public sealed class UpdateGraphReadTests
{
    private sealed class Probe(IPipelineConfigurationProvider provider) : UpdateGraphEndpointBase(
        NullLogger<UpdateGraphEndpointBase>.Instance, provider, new Mock<ITransformationConfigurationProvider>().Object, new Mock<IDataSetConfigurationProvider>().Object)
    {
        public Task<IGenericResult<GraphPayload>> Run(GraphPayload request, CancellationToken cancellationToken) => Update(request, request, cancellationToken);
    }

    private static Probe Reading(IGenericResult<IPipelineImplementationConfiguration> read)
    {
        var provider = new Mock<IPipelineConfigurationProvider>();
        provider.Setup(p => p.Get("Nightly", It.IsAny<CancellationToken>())).ReturnsAsync(read);
        return new Probe(provider.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineThatIsNotThereAnswersConfigurationNotFound()
    {
        var result = await Reading(GenericResult<IPipelineImplementationConfiguration>.Success(null!))
            .Run(new GraphPayload { Name = "Nightly" }, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code?.Name.ShouldBe("ConfigurationNotFound");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineWhoseReadFailsPassesTheReadsOwnCodeUpAndIsNeverAnsweredAsNotFound()
    {
        var result = await Reading(GenericResult<IPipelineImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")))
            .Run(new GraphPayload { Name = "Nightly" }, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        result.Code?.Name.ShouldNotBe("ConfigurationNotFound");
    }
}
