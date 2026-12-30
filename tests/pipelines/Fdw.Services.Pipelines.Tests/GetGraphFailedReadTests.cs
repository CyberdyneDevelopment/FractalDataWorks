using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>The graph of a disabled pipeline is not answered when the reason it was disabled cannot be read (FDW-10711).</summary>
public sealed class GetGraphFailedReadTests
{
    private sealed class Sut(IPipelineConfigurationProvider provider) : GetGraphEndpointBase(NullLogger<GetGraphEndpointBase>.Instance, provider)
    {
        public Task<Result<GraphPayload?>> Find(string name, CancellationToken cancellationToken) =>
            FindByIdentifier(new PipelineNameRequest { Name = name }, cancellationToken);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AFailedReadOfTheDisabledPipelineIsPassedUp()
    {
        var provider = new Mock<IPipelineConfigurationProvider>();
        provider.SetupSequence(p => p.Get("Consolidate", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(new GraphPipelineConfiguration { Name = "Consolidate", IsEnabled = false }))
            .ReturnsAsync(Failure.From(new GenericMessage("the store is down")));

        var found = await new Sut(provider.Object).Find("Consolidate", TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
    }
}
