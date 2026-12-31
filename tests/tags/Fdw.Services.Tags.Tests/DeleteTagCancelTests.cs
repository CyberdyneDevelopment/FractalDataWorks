using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Tags.Configuration;
using Fdw.Services.Tags.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tags.Tests;

/// <summary>
/// FDW-7144: a cancelled read in the tag delete's existence check is answered as the cancel (HTTP 499), never as the not-found (404) it used to be read as.
/// </summary>
public sealed class DeleteTagCancelTests
{
    private sealed class DeleteProbe(ITagService tags, ITagConfigurationProvider provider)
        : DeleteTagEndpointBase(NullLogger<DeleteTagEndpointBase>.Instance, tags, provider);

    [Fact]
    public async Task DeletingATagWhoseReadWasCancelledAnswers499AndDeletesNothing()
    {
        var provider = new Mock<ITagConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("finance", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ITagImplementationConfiguration>());
        var endpoint = Factory.Create<DeleteProbe>(new Mock<ITagService>(MockBehavior.Strict).Object, provider.Object);

        await endpoint.HandleAsync(new TagNameRequest { Name = "finance" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}
