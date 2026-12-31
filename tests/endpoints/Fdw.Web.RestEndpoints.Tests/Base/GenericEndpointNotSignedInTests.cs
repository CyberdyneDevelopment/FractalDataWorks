using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Base;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Base;

/// <summary>
/// FDW-10710: a caller whose authorization check fails is told only that they must be signed in; the reason is in the log.
/// </summary>
public sealed class GenericEndpointNotSignedInTests
{
    private const string RefusedRoute = "/refused";

    private sealed class RefusedEndpoint(ILogger<GenericEndpointBase<TestRequest, TestResponse>> logger)
        : GenericEndpointBase<TestRequest, TestResponse>(logger)
    {
        public override void Configure() => Get(RefusedRoute);

        public override Task<object> Execute(TestRequest request, CancellationToken ct) => throw new InvalidOperationException("A refused request ran.");

        // A message with a client text: the answer would list it if the check's failure were passed up.
        protected override Task<Result> CheckAuthorization(TestRequest request, CancellationToken ct)
            => Task.FromResult<Result>(Failure.From(
                AuthorizationTargetLog<RefusedEndpoint>.NotReached(NullLogger<RefusedEndpoint>.Instance, RefusedRoute, "workspace", "Finance", "ref-1")));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheAnswerDoesNotTellWhyTheCheckFailed()
    {
        var logger = new Mock<ILogger<GenericEndpointBase<TestRequest, TestResponse>>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var body = new MemoryStream();
        var endpoint = Factory.Create<RefusedEndpoint>(context => context.Response.Body = body, logger.Object);

        await endpoint.HandleAsync(new TestRequest(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(401);
        var answer = Encoding.UTF8.GetString(body.ToArray());
        answer.ShouldContain("You must be signed in");
        answer.ShouldNotContain("refusals");
        answer.ShouldNotContain("Finance");
        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => string.Concat(state).Contains("Finance", StringComparison.Ordinal)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
