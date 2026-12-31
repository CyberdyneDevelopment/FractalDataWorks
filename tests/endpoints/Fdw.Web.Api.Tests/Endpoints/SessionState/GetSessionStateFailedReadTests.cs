using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.SessionState;
using Fdw.Web.Endpoints.SessionState;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.SessionState;

/// <summary>
/// FDW-10742: a saved state that cannot be read answers the read's own status, and one that is not there answers 404.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Api")]
public sealed class GetSessionStateFailedReadTests
{
    private const string Person = "22222222-0000-0000-0000-000000000002";

    private sealed class Probe(ISessionStateService sessionState)
        : GetSessionStateEndpointBase(sessionState, NullLogger<GetSessionStateEndpointBase>.Instance);

    private static async Task<int> Get(Result<JsonElement> read)
    {
        var states = new Mock<ISessionStateService>(MockBehavior.Strict);
        states.Setup(s => s.GetState<JsonElement>(Person, "grid", It.IsAny<CancellationToken>())).ReturnsAsync(read);
        var endpoint = Factory.Create<Probe>(
            context => context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Person)], "test")),
            states.Object);

        await endpoint.HandleAsync(new SessionStateKeyRequest { Key = "grid" }, TestContext.Current.CancellationToken);

        return endpoint.HttpContext.Response.StatusCode;
    }

    [Fact]
    public async Task AStateThatCannotBeReadAnswersTheReadsOwnStatus()
        => (await Get(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-71001")))).ShouldBe(502);

    [Fact]
    public async Task AStateThatIsNotThereAnswersNotFound()
        => (await Get(Result<JsonElement>.NoValue())).ShouldBe(404);
}
