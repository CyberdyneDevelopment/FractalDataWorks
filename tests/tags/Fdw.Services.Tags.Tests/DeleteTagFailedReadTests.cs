using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Tags.Configuration;
using Fdw.Services.Tags.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tags.Tests;

/// <summary>
/// FDW-7144: deleting a tag reads it first. A read that failed is passed up with its own failure; a tag that is not there answers not found (404),
/// as every other delete does, where it used to answer found and leave the answer to the service.
/// </summary>
[Trait("Category", "Tags")]
public sealed class DeleteTagFailedReadTests
{
    private sealed class Probe(ITagConfigurationProvider provider)
        : DeleteTagEndpointBase(NullLogger<DeleteTagEndpointBase>.Instance, new Mock<ITagService>(MockBehavior.Strict).Object, provider)
    {
        public Task<IGenericResult<bool>> Exists(string name, CancellationToken ct) => CheckExistsForDelete(new TagNameRequest { Name = name }, ct);
    }

    private static Probe Reading(IGenericResult<ITagImplementationConfiguration> answer)
    {
        var provider = new Mock<ITagConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("urgent", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return new Probe(provider.Object);
    }

    [Fact]
    public async Task AFailedReadIsPassedUpAndNotAnsweredAsNotThere()
    {
        var exists = await Reading(GenericResult<ITagImplementationConfiguration>.Failure(new GenericMessage("the store is down")))
            .Exists("urgent", TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ATagThatIsNotThereAnswersNotThere()
    {
        var exists = await Reading(GenericResult<ITagImplementationConfiguration>.Success(null!)).Exists("urgent", TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeFalse();
    }

    [Fact]
    public async Task ATagThatIsThereAnswersThere()
    {
        var exists = await Reading(GenericResult<ITagImplementationConfiguration>.Success(new Mock<ITagImplementationConfiguration>().Object))
            .Exists("urgent", TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeTrue();
    }
}
