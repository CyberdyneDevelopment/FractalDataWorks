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
/// FDW-10742: a tag that cannot be read passes the read's failure up, and one that is not there is no value.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Tags")]
public sealed class GetTagFailedReadTests
{
    private sealed class Probe(ITagConfigurationProvider provider)
        : GetTagEndpointBase(NullLogger<GetTagEndpointBase>.Instance, provider)
    {
        public Task<Result<TagResponse?>> Find(string name, CancellationToken ct) => FindByIdentifier(new TagNameRequest { Name = name }, ct);
    }

    private static Probe Reading(Result<ITagImplementationConfiguration> answer)
    {
        var provider = new Mock<ITagConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("urgent", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return new Probe(provider.Object);
    }

    [Fact]
    public async Task AFailedReadIsPassedUpAndNotAnsweredAsNotThere()
    {
        var found = await Reading(Failure.From(new GenericMessage("the store is down"))).Find("urgent", TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ATagThatIsNotThereIsNoValue()
    {
        var none = await Reading(Result<ITagImplementationConfiguration>.NoValue()).Find("urgent", TestContext.Current.CancellationToken);
        var missing = await Reading(Failure.From(new GenericMessage(MessageSeverity.Error, "no such tag", "TEST-31001")))
            .Find("urgent", TestContext.Current.CancellationToken);

        none.IsNone.ShouldBeTrue();
        missing.IsNone.ShouldBeTrue();
    }
}
